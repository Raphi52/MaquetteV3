using Microsoft.Data.SqlClient;
using RigV3.Base;
using RigV3.Import;
using RigV3.Serveur.Import;

// ============================================================
// BANC DE L'IMPORT A SENS UNIQUE d'une base RIG v2 dans le modele neuf de la base V3 (lot 3 du plan plan-ed72ac5b, 21/12/2026).
// Le moteur : Serveur/Import/MoteurImport.cs ; l'outil : Outils/Import (appele ici par sa ligne de commande, sans processus a part).
//
// Le domaine d'essai « ess » (DomaineEssai, en bas de ce fichier) est declare DANS LE BANC : la decouverte par reflexion le trouve sans
// aucune liste. Une base V2 jetable (dbo.CLIENT, dbo.FACTURE : texte varchar avec accents, montants money, dates datetime, un lien sans
// cle etrangere, une facture sans client) et une base V3 jetable (toutes les migrations, puis les tables neuves ess.Client et ess.Facture
// aux regles du modele : IdV2 et son index unique, decimal(19,4), datetime2(3), cle etrangere indexee, CHECK).
//
//   A. import : code 0 ; lignes, montants, numeros et liens egaux a la V2 ; journal (debut, fin, etat, totaux par table) ; cle etrangere
//      restee fiable apres SqlBulkCopy ; instantane supprime.
//   B. base deja importee : refusee (code 2), rien ne change ; --controle-seul : aucun ecart (code 0) ; donnees-dev (SeulementNouveaux) :
//      rien a faire, rien de journalise.
//   C. CONTRE-EPREUVES A L'IMPORT (--refaire, une regle d'essai fautive) : ligne perdue, montant change, numero legal change. Chacune
//      doit donner un ECART NOMME (« ess.Facture — lignes », « — somme MontantTtc », « — numeros NumeroFacture ») et le code 1, et l'import
//      precedent doit rester intact (le retrait du --refaire est annule avec le domaine).
//   D. CONTRE-EPREUVES DU CONTROLE SEUL (la V3 alteree a la main) : les memes trois defauts, chacun un ecart nomme et le code 1.
//   E. Rejets avec motif : une facture V2 sans son client (lien vers une ligne absente) et une au montant negatif (refusee par le CHECK
//      de la V3) : rejetees au journal avec leur motif, ecart sur le nombre de lignes, import refuse.
//   F. Gardes de declaration : un montant sans controle de somme, une table sans IdV2, un domaine inconnu, le journal absent, un serveur
//      hors du poste, une commande mal formee : refuses avant toute ecriture.
//   G. Un domaine qui grandit (migre par sous-domaines, lot 5) : donnees-dev importe sa table nouvelle seule, liee a une table deja
//      importee ; puis plus rien a faire ; un import explicite sans --refaire est refuse.
//   H. Le controle des jours (lot 6) : chaque date relue ligne a ligne ; un jour decale et une heure perdue sont des ecarts nommes ; un
//      controle de jour sur une colonne de texte est refuse.
// Il lui faut le SQL Server de developpement : docker compose up -d (racine du depot).
// ============================================================

var echecs = new List<string>();
var controles = 0;
void Exiger(bool ok, string quoi)
{
    controles++;
    Console.WriteLine((ok ? "OK   " : "ECHEC") + " : " + quoi);
    if (!ok) echecs.Add(quoi);
}

var racine = new DirectoryInfo(AppContext.BaseDirectory);
while (racine is not null && !Directory.Exists(Path.Combine(racine.FullName, "Base", "migrations"))) racine = racine.Parent;
if (racine is null)
{
    Console.WriteLine("ECHEC : dossier Base/migrations introuvable au-dessus de " + AppContext.BaseDirectory);
    return 1;
}
var migrations = Path.Combine(racine.FullName, "Base", "migrations");

// --- La decouverte des domaines --------------------------------------------------------------------------------------------------------
var trouves = DomainesImport.Decouvrir(typeof(DomaineEssai).Assembly);
Exiger(trouves.Count == 1 && trouves[0] is DomaineEssai { Domaine: "ess" },
       $"decouverte par reflexion : le domaine d'essai « ess » declare dans le banc est trouve, sans liste ({trouves.Count} trouve(s))");
var duServeur = DomainesImport.Decouvrir();
var (_, fautesServeur) = DomainesImport.Lire(duServeur);
Console.WriteLine($"Domaines declares dans le serveur : {(duServeur.Count == 0 ? "aucun (ils arrivent avec les lots 4 a 9)" : string.Join(", ", duServeur.Select(d => d.Domaine).Distinct()))}");
Exiger(fautesServeur.Count == 0, "les regles d'import du serveur sont bien declarees" + (fautesServeur.Count == 0 ? "" : " : " + string.Join(" ; ", fautesServeur)));

// --- Les deux bases jetables -----------------------------------------------------------------------------------------------------------
await using var v2 = await BaseJetable.CreerAsync("ImportCheckV2");
await using var v3 = await BaseJetable.CreerAsync("ImportCheckV3");
await Executer(v2.Connexion, """
    CREATE TABLE dbo.CLIENT (CLI_ID int NOT NULL PRIMARY KEY, CLI_NOM varchar(60) NOT NULL);
    CREATE TABLE dbo.FACTURE (FACT_ID int NOT NULL PRIMARY KEY, FACT_NUMERO varchar(20) NOT NULL, FACT_CLIENT int NULL,
                              FACT_MONTANT money NOT NULL, FACT_DATE datetime NOT NULL);
    INSERT INTO dbo.CLIENT VALUES (1, 'Dupont SARL'), (2, 'Société Générale des Eaux'), (3, 'Müller GmbH'), (4, 'O''Brien & fils'), (5, 'Client sans facture');
    CREATE TABLE dbo.NOTE (NOTE_ID int NOT NULL PRIMARY KEY, NOTE_TEXTE varchar(50) NOT NULL, NOTE_CLIENT int NULL);
    INSERT INTO dbo.NOTE VALUES (1, 'Relancé', 1), (2, 'Payé', 2), (3, 'Sans client', NULL);
    DECLARE @i int = 1;
    WHILE @i <= 20
    BEGIN
        INSERT INTO dbo.FACTURE VALUES (@i, 'F2026-' + RIGHT('0000' + CAST(@i AS varchar(4)), 4), CASE WHEN @i = 13 THEN NULL ELSE @i % 4 + 1 END,
                                        CAST(@i * 12.3456 AS money), DATEADD(millisecond, 3, DATEADD(day, @i, CAST('2026-01-01' AS datetime))));
        SET @i += 1;
    END
    """);
await Migrateur.AppliquerAsync(v3.Connexion, migrations);
await Executer(v3.Connexion, "CREATE SCHEMA ess;");
await Executer(v3.Connexion, """
    CREATE TABLE ess.Client (
        Id    int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Client PRIMARY KEY,
        IdV2  int NULL,
        Nom   nvarchar(60) NOT NULL);
    CREATE UNIQUE INDEX UX_Client_IdV2 ON ess.Client (IdV2) WHERE IdV2 IS NOT NULL;
    CREATE TABLE ess.Facture (
        Id             int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Facture PRIMARY KEY,
        IdV2           int NULL,
        NumeroFacture  nvarchar(20) NOT NULL CONSTRAINT UQ_Facture_NumeroFacture UNIQUE,
        IdClient       int NULL CONSTRAINT FK_Facture_Client REFERENCES ess.Client (Id),
        MontantTtc     decimal(19, 4) NOT NULL CONSTRAINT CK_Facture_MontantTtc CHECK (MontantTtc >= 0),
        DateFacture    datetime2(3) NOT NULL);
    CREATE INDEX IX_Facture_IdClient ON ess.Facture (IdClient);
    CREATE UNIQUE INDEX UX_Facture_IdV2 ON ess.Facture (IdV2) WHERE IdV2 IS NOT NULL;
    CREATE TABLE ess.SansIdV2 (Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_SansIdV2 PRIMARY KEY, Nom nvarchar(60) NOT NULL);
    CREATE TABLE ess.Note (
        Id        int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Note PRIMARY KEY,
        IdV2      int NULL,
        Texte     nvarchar(50) NOT NULL,
        IdClient  int NULL CONSTRAINT FK_Note_Client REFERENCES ess.Client (Id));
    CREATE INDEX IX_Note_IdClient ON ess.Note (IdClient);
    CREATE UNIQUE INDEX UX_Note_IdV2 ON ess.Note (IdV2) WHERE IdV2 IS NOT NULL;
    """);
Console.WriteLine($"Bases : V2 {v2.Nom} (dbo.CLIENT 5, dbo.FACTURE 20), V3 {v3.Nom} (migrations jouees, schema ess)");

async Task<(int Code, string Sortie)> Outil(params string[] args)
{
    var w = new StringWriter();
    var code = await LigneDeCommande.ExecuterAsync(args, w, [new DomaineEssai()]);
    return (code, w.ToString());
}
string[] Bases(params string[] plus) => ["--v2", v2.Connexion, "--v3", v3.Connexion, .. plus];
async Task<string> Etat() => await Texte(v3.Connexion, """
    SELECT CONCAT((SELECT COUNT(*) FROM ess.Client), '/', (SELECT COUNT(*) FROM ess.Facture), '/',
                  (SELECT CHECKSUM_AGG(CHECKSUM(Id, IdV2, Nom)) FROM ess.Client), '/',
                  (SELECT CHECKSUM_AGG(CHECKSUM(Id, IdV2, NumeroFacture, IdClient, MontantTtc, DateFacture)) FROM ess.Facture));
    """);
async Task<int> DernierImport() => Convert.ToInt32(await Valeur(v3.Connexion, "SELECT MAX(Id) FROM imp.Import;"));
void Montrer(string sortie, string debut) { foreach (var l in sortie.Split('\n').Where(l => l.TrimStart().StartsWith(debut, StringComparison.Ordinal))) Console.WriteLine("      " + l.Trim()); }

// --- A. L'import --------------------------------------------------------------------------------------------------------------------------
var (code, sortie) = await Outil(Bases());
Exiger(code == 0, $"A. import du domaine d'essai : code {code} (attendu 0)");
if (code != 0) Console.WriteLine(sortie);
var id = await DernierImport();
Exiger(await Texte(v3.Connexion, "SELECT CONCAT((SELECT COUNT(*) FROM ess.Client WHERE IdV2 IS NOT NULL), '/', (SELECT COUNT(*) FROM ess.Facture WHERE IdV2 IS NOT NULL));") == "5/20",
       "A. 5 clients et 20 factures ecrits, chacun avec son IdV2");
var v2Lignes = await Texte(v2.Connexion, """
    SELECT STRING_AGG(CONCAT(f.FACT_ID, ':', f.FACT_NUMERO, ':', CONVERT(varchar(30), CAST(f.FACT_MONTANT AS decimal(19, 4))), ':',
                             CONVERT(varchar(30), f.FACT_DATE, 126), ':', ISNULL(c.CLI_NOM, '-')), '|') WITHIN GROUP (ORDER BY f.FACT_ID)
    FROM dbo.FACTURE f LEFT JOIN dbo.CLIENT c ON c.CLI_ID = f.FACT_CLIENT;
    """);
var v3Lignes = await Texte(v3.Connexion, """
    SELECT STRING_AGG(CONCAT(f.IdV2, ':', f.NumeroFacture, ':', CONVERT(nvarchar(30), f.MontantTtc), ':',
                             CONVERT(nvarchar(30), CAST(f.DateFacture AS datetime), 126), ':', ISNULL(c.Nom, N'-')), N'|') WITHIN GROUP (ORDER BY f.IdV2)
    FROM ess.Facture f LEFT JOIN ess.Client c ON c.Id = f.IdClient;
    """);
Exiger(v2Lignes == v3Lignes && v3Lignes.Contains("Société Générale des Eaux") && v3Lignes.Contains("|13:F2026-0013:160.4928:2026-01-14T00:00:00.003:-|"),
       "A. ligne par ligne, chaque facture V3 a le numero, le montant, la date et le client (lien traduit par IdV2, NULL garde) de sa facture V2");
Exiger(await Texte(v3.Connexion, $"""
    SELECT CONCAT(Mode, '/', Etat, '/', CASE WHEN Debut IS NOT NULL AND Fin >= Debut THEN 'dates' END, '/', Lues, '/', Ecrites, '/', Rejetees, '/', Ecarts, '/',
                  (SELECT STRING_AGG(CONCAT(TableV3, '=', Lues, ':', Ecrites, ':', Rejetees), ',') WITHIN GROUP (ORDER BY Rang, TableV3) FROM imp.ImportTable WHERE IdImport = {id}), '/',
                  (SELECT STRING_AGG(CONCAT(Domaine, '=', Etat), ',') FROM imp.ImportDomaine WHERE IdImport = {id}), '/',
                  CASE WHEN Instantane IS NOT NULL AND InstantaneLe IS NOT NULL THEN 'instantane' END)
    FROM imp.Import WHERE Id = {id};
    """) == "Import/Fini/dates/25/25/0/0/ess.Client=5:5:0,ess.Facture=20:20:0/ess=Fini/instantane",
       "A. journal imp.Import : debut, fin, etat Fini, totaux (25 lues, 25 ecrites), totaux par table, domaine Fini, instantane nomme");
Exiger(await Valeur(v3.Connexion, "SELECT COUNT(*) FROM sys.foreign_keys WHERE name = N'FK_Facture_Client' AND is_not_trusted = 0 AND is_disabled = 0;") is 1,
       "A. la cle etrangere FK_Facture_Client reste fiable apres l'ecriture par SqlBulkCopy (regles.md R3)");
Exiger(await Valeur(v2.Connexion, "SELECT COUNT(*) FROM sys.databases WHERE source_database_id = DB_ID();") is 0,
       "A. l'instantane de la base V2 est supprime a la fin");
var etatBon = await Etat();

// --- B. Deja importee, controle seul, donnees-dev ------------------------------------------------------------------------------------------
(code, sortie) = await Outil(Bases());
Exiger(code == 2 && sortie.Contains("deja importe") && sortie.Contains("--refaire") && await Etat() == etatBon,
       $"B. une base V3 deja importee est refusee sans --refaire (code {code}, attendu 2), rien ne change");
(code, sortie) = await Outil(Bases("--controle-seul"));
Exiger(code == 0 && sortie.Contains("controles : 5, ecarts : 0"),
       $"B. --controle-seul apres l'import : 5 controles (lignes x2, somme, numeros, liens), aucun ecart (code {code})");
if (code != 0) Console.WriteLine(sortie);
var avant = await DernierImport();
var nouveaux = await MoteurImport.ImporterAsync(new OptionsImport(v2.Connexion, v3.Connexion) { SeulementNouveaux = true, Regles = [new DomaineEssai()] });
Exiger(nouveaux is { Etat: "Fini", IdImport: null } && await DernierImport() == avant && await Etat() == etatBon,
       $"B. donnees-dev (SeulementNouveaux) sur une base deja importee : rien a faire, rien de journalise, rien ne change ({nouveaux.Motif})");

// --- C. Contre-epreuves a l'import -------------------------------------------------------------------------------------------------------
var rouges = new List<string>();
foreach (var (defaut, controle, nom) in new[] { (Defaut.LignePerdue, "lignes", "ligne perdue"), (Defaut.MontantChange, "somme MontantTtc", "montant change"),
                                               (Defaut.NumeroChange, "numeros NumeroFacture", "numero legal change") })
{
    DomaineEssai.Defaut = defaut;
    (code, sortie) = await Outil(Bases("--refaire"));
    DomaineEssai.Defaut = null;
    var ecartNomme = await Valeur(v3.Connexion, $"SELECT COUNT(*) FROM imp.ImportEcart WHERE IdImport = {await DernierImport()} AND TableV3 = N'ess.Facture' AND Controle = N'{controle}';") is 1;
    Exiger(code == 1 && ecartNomme && sortie.Contains($"ess.Facture — {controle} :"),
           $"C. contre-epreuve « {nom} » a l'import doit etre ROUGE : code {code} (attendu 1), ecart nomme « ess.Facture — {controle} » attendu");
    Montrer(sortie, $"ess.Facture — {controle}");
    Exiger(await Etat() == etatBon, $"C. « {nom} » : rien n'est garde, l'import precedent est intact (le retrait du --refaire est annule avec le domaine)");
    rouges.Add($"{nom} (code {code})");
}

// --- D. Contre-epreuves du controle seul ---------------------------------------------------------------------------------------------------
foreach (var (alterer, retablir, controle, nom) in new[]
{
    ("UPDATE ess.Facture SET MontantTtc = MontantTtc + 0.01 WHERE IdV2 = 7;", "UPDATE ess.Facture SET MontantTtc = MontantTtc - 0.01 WHERE IdV2 = 7;", "somme MontantTtc", "montant change"),
    ("UPDATE ess.Facture SET NumeroFacture = N'F2026-0007 ' WHERE IdV2 = 7;", "UPDATE ess.Facture SET NumeroFacture = N'F2026-0007' WHERE IdV2 = 7;", "numeros NumeroFacture", "numero legal change (un blanc ajoute)"),
    ("DELETE FROM ess.Facture WHERE IdV2 = 7;", null, "lignes", "ligne perdue"),
})
{
    await Executer(v3.Connexion, alterer);
    (code, sortie) = await Outil(Bases("--controle-seul"));
    Exiger(code == 1 && sortie.Contains($"ess.Facture — {controle} :"),
           $"D. contre-epreuve « {nom} » au controle seul doit etre ROUGE : code {code} (attendu 1), ecart nomme « ess.Facture — {controle} » attendu");
    Montrer(sortie, $"ess.Facture — {controle}");
    if (retablir is not null) await Executer(v3.Connexion, retablir);
}
(code, sortie) = await Outil(Bases("--refaire"));
Exiger(code == 0 && await Texte(v3.Connexion, "SELECT COUNT(*) FROM ess.Facture;") == "20" && (await Outil(Bases("--controle-seul"))).Code == 0,
       $"D. --refaire (demande explicite) remplace l'import altere : code {code}, 20 factures, controle seul de nouveau sans ecart");
if (code != 0) Console.WriteLine(sortie);
etatBon = await Etat();

// --- E. Rejets avec motif ------------------------------------------------------------------------------------------------------------------
await Executer(v2.Connexion, "INSERT INTO dbo.FACTURE VALUES (21, 'F2026-0021', 999, 10, '2026-02-01'), (22, 'F2026-0022', 1, -5, '2026-02-02');");
(code, sortie) = await Outil(Bases("--refaire"));
var idRejets = await DernierImport();
var motifs = await Texte(v3.Connexion, $"SELECT STRING_AGG(CONCAT(IdV2, ' : ', Motif), ' || ') WITHIN GROUP (ORDER BY IdV2) FROM imp.ImportRejet WHERE IdImport = {idRejets};");
Exiger(code == 1 && motifs.Contains("21 : lien IdClient : aucune ligne de ess.Client n'a l'IdV2 999") && motifs.Contains("22 : refusee par la base V3") && motifs.Contains("CK_Facture_MontantTtc")
       && await Texte(v3.Connexion, $"SELECT CONCAT(Lues, '/', Ecrites, '/', Rejetees) FROM imp.ImportTable WHERE IdImport = {idRejets} AND TableV3 = N'ess.Facture';") == "22/20/2",
       $"E. une facture sans son client et une refusee par le CHECK de la V3 : rejetees avec leur motif au journal (22 lues, 20 ecrites, 2 rejetees), code {code}");
Console.WriteLine("      " + motifs);
Exiger(sortie.Contains("ess.Facture — lignes : 22 ligne(s) dans la V2, 20 dans la V3 : 2 perdue(s)") && await Etat() == etatBon,
       "E. les deux lignes rejetees font un ecart sur le nombre de lignes : import refuse, l'import precedent intact");
await Executer(v2.Connexion, "DELETE FROM dbo.FACTURE WHERE FACT_ID IN (21, 22);");

// --- F. Gardes de declaration et de commande -------------------------------------------------------------------------------------------
DomaineEssai.Defaut = Defaut.SansSomme;
(code, sortie) = await Outil(Bases("--refaire"));
DomaineEssai.Defaut = null;
Exiger(code == 2 && sortie.Contains("ess.Facture.MontantTtc : montant (decimal(19,4)) sans controle de somme") && await Etat() == etatBon,
       $"F. un montant decimal(19,4) sans controle de somme : refuse avant toute ecriture (code {code})");
DomaineEssai.Defaut = Defaut.SansIdV2;
(code, sortie) = await Outil(Bases("--refaire"));
DomaineEssai.Defaut = null;
Exiger(code == 2 && sortie.Contains("ess.SansIdV2 : pas de colonne IdV2"), $"F. une table neuve sans IdV2 : refusee (regles.md R9, code {code})");
(code, sortie) = await Outil(Bases("--domaines", "zzz"));
Exiger(code == 2 && sortie.Contains("domaine inconnu : « zzz »"), $"F. un domaine inconnu : refuse (code {code})");
(code, sortie) = await Outil("--v2", v2.Connexion, "--v3", v2.Connexion);
Exiger(code == 2 && sortie.Contains("IMP-001"), $"F. une base V3 sans le journal (migration IMP-001) : refusee (code {code})");
(code, sortie) = await Outil("--v2", @"Server=SQL-DEV\DEV;Database=RIG_DEV;Integrated Security=true", "--v3", v3.Connexion);
Exiger(code == 3 && sortie.Contains("n'est pas le serveur de ce poste"), $"F. une base V2 hors du poste sans --exploitation : refusee sans connexion (code {code})");
(code, _) = await Outil(Bases("--inconnue"));
var (codeSans, _) = await Outil("--v2", v2.Connexion);
Exiger(code == 3 && codeSans == 3, $"F. commande mal formee (option inconnue, --v3 absent) : code 3 ({code}, {codeSans})");
// --- G. Un domaine qui grandit (migre par sous-domaines, lot 5 du plan-ed72ac5b) ----------------------------------------------------------
// Le domaine importe declare une table de plus (ess.Note, liee a ess.Client deja importe) : donnees-dev importe ELLE SEULE, sans toucher les
// autres ; un second passage n'a plus rien a faire ; un import explicite sans --refaire est refuse (tout est importe). Jumeau : le meme
// domaine sans la table nouvelle n'a rien a faire (B).
DomaineEssai.AvecNote = true;
avant = await DernierImport();
var grandi = await MoteurImport.ImporterAsync(new OptionsImport(v2.Connexion, v3.Connexion) { SeulementNouveaux = true, Regles = [new DomaineEssai()] });
Exiger(grandi is { Etat: "Fini", IdImport: not null } && grandi.Tables.Select(t => t.TableV3).SequenceEqual(["ess.Note"])
       && await Texte(v3.Connexion, "SELECT STRING_AGG(CONCAT(n.IdV2, ':', n.Texte, ':', c.IdV2), '|') WITHIN GROUP (ORDER BY n.IdV2) FROM ess.Note AS n LEFT JOIN ess.Client AS c ON c.Id = n.IdClient;")
          == "1:Relancé:1|2:Payé:2|3:Sans client:" && await Etat() == etatBon,
       $"G. donnees-dev sur un domaine qui a grandi : la table nouvelle seule est importee, ses liens vers une table deja importee traduits, le reste intact ({grandi.Etat}, {grandi.Motif})");
var rien = await MoteurImport.ImporterAsync(new OptionsImport(v2.Connexion, v3.Connexion) { SeulementNouveaux = true, Regles = [new DomaineEssai()] });
Exiger(rien is { Etat: "Fini", IdImport: null }, $"G. second passage de donnees-dev : rien de nouveau ({rien.Motif})");
(code, sortie) = await Outil(Bases());
Exiger(code == 2 && sortie.Contains("deja importe"), $"G. import explicite sans --refaire d'un domaine entierement importe : refuse (code {code}, attendu 2)");
(code, sortie) = await Outil(Bases("--controle-seul"));
Exiger(code == 0 && sortie.Contains("controles : 7, ecarts : 0"), $"G. --controle-seul : les trois tables, 7 controles, aucun ecart (code {code})");
if (code != 0) Console.WriteLine(sortie);

// --- H. Le controle des jours (lot 6 : le jour d'une audience, d'un jugement) ---------------------------------------------------------------
// TableImport.Jours relit chaque ligne : (IdV2, date). Jumeau accepte : les dates V2 (a 3 ms pres de minuit) egales dans la V3 datetime2(3).
// Rouges : un jour decale d'une ligne ; une heure perdue (la date V3 ramenee au jour, ce que ferait une colonne date sur une date V2 qui
// porte une heure) ; et la declaration d'un controle de jour sur une colonne de texte, refusee avant toute lecture.
DomaineEssai.AvecJours = true;
(code, sortie) = await Outil(Bases("--controle-seul"));
Exiger(code == 0 && sortie.Contains("controles : 8, ecarts : 0"), $"H. controle des jours sur les dates gardees (jumeau accepte) : 8 controles, aucun ecart (code {code})");
if (code != 0) Console.WriteLine(sortie);
foreach (var (alterer, retablir, nom, attendu) in new[]
{
    ("UPDATE ess.Facture SET DateFacture = DATEADD(day, 1, DateFacture) WHERE IdV2 = 7;", "UPDATE ess.Facture SET DateFacture = DATEADD(day, -1, DateFacture) WHERE IdV2 = 7;",
     "un jour decale", "« 7 -> 2026-01-09 00:00:00.0030000 »"),
    ("UPDATE ess.Facture SET DateFacture = CAST(DateFacture AS date) WHERE IdV2 = 7;", "UPDATE ess.Facture SET DateFacture = DATEADD(millisecond, 3, DateFacture) WHERE IdV2 = 7;",
     "une heure perdue (ramenee au jour)", "« 7 -> 2026-01-08 »"),
})
{
    await Executer(v3.Connexion, alterer);
    (code, sortie) = await Outil(Bases("--controle-seul"));
    Exiger(code == 1 && sortie.Contains("ess.Facture — jours DateFacture :") && sortie.Contains(attendu),
           $"H. contre-epreuve « {nom} » doit etre ROUGE : code {code} (attendu 1), ecart « ess.Facture — jours DateFacture » citant {attendu}");
    Montrer(sortie, "ess.Facture — jours DateFacture");
    await Executer(v3.Connexion, retablir);
}
DomaineEssai.Defaut = Defaut.JourSurTexte;
(code, sortie) = await Outil(Bases("--controle-seul"));
DomaineEssai.Defaut = null;
Exiger(code == 2 && sortie.Contains("ess.Facture.NumeroFacture : controle de jour sur une colonne nvarchar"),
       $"H. un controle de jour declare sur une colonne de texte : refuse avant toute lecture (code {code}, attendu 2)");
(code, sortie) = await Outil(Bases("--controle-seul"));
Exiger(code == 0 && sortie.Contains("controles : 8, ecarts : 0") && await Etat() == etatBon, $"H. dates retablies : de nouveau aucun ecart (code {code})");
DomaineEssai.AvecJours = false;

Exiger(await Valeur(v2.Connexion, "SELECT COUNT(*) FROM sys.databases WHERE source_database_id = DB_ID();") is 0 && await Etat() == etatBon
       && (await Outil(Bases("--controle-seul"))).Code == 0,
       "fin : aucun instantane laisse, la base V3 egale a la V2 (controle seul sans ecart)");

Console.WriteLine();
Console.WriteLine($"Contre-epreuves rouges a l'import : {string.Join(", ", rouges)}.");
Console.WriteLine(echecs.Count == 0
    ? $"ImportCheck : {controles} controles, 0 echec — import, controle des ecarts, et ses contre-epreuves rouges (ligne perdue, montant change, numero legal change)."
    : $"ImportCheck : {echecs.Count} ECHEC(S) sur {controles} controles.");
return echecs.Count == 0 ? 0 : 1;

static async Task Executer(string connexion, string sql)
{
    await using var cn = new SqlConnection(connexion);
    await cn.OpenAsync();
    await using var cmd = new SqlCommand(sql, cn);
    await cmd.ExecuteNonQueryAsync();
}

static async Task<object?> Valeur(string connexion, string sql)
{
    await using var cn = new SqlConnection(connexion);
    await cn.OpenAsync();
    await using var cmd = new SqlCommand(sql, cn);
    var v = await cmd.ExecuteScalarAsync();
    return v is DBNull ? null : v;
}

static async Task<string> Texte(string connexion, string sql) => Convert.ToString(await Valeur(connexion, sql), System.Globalization.CultureInfo.InvariantCulture) ?? "";

/// <summary>Les defauts que le banc reinjecte dans la regle d'essai (contre-epreuves) ; null : la regle juste.</summary>
public enum Defaut { LignePerdue, MontantChange, NumeroChange, SansSomme, SansIdV2, JourSurTexte }

/// <summary>
/// LE DOMAINE D'ESSAI « ess », declare ici et nulle part ailleurs : exemple complet d'une declaration de domaine
/// (Serveur/Import/ReglesImport.cs). La source rend les colonnes de la cible par leur nom (alias), IdV2 compris ; le lien IdClient rend
/// l'IdV2 du client, que le moteur traduit ; chaque controle relit la V2 par son propre SELECT.
/// </summary>
public sealed class DomaineEssai : IReglesImport
{
    public static Defaut? Defaut { get; set; }

    /// <summary>Le domaine grandi (section G) : une table de plus, ess.Note.</summary>
    public static bool AvecNote { get; set; }

    /// <summary>Le controle des jours de la date des factures (section H).</summary>
    public static bool AvecJours { get; set; }

    public string Domaine => "ess";

    public IEnumerable<TableImport> Tables
    {
        get
        {
            yield return new TableImport("ess.Client", "SELECT CLI_ID AS IdV2, CLI_NOM AS Nom FROM dbo.CLIENT", "SELECT COUNT(*) FROM dbo.CLIENT");
            var numero = Defaut == global::Defaut.NumeroChange ? "CASE WHEN FACT_ID = 7 THEN FACT_NUMERO + 'B' ELSE FACT_NUMERO END" : "FACT_NUMERO";
            var montant = Defaut == global::Defaut.MontantChange ? "CASE WHEN FACT_ID = 7 THEN FACT_MONTANT + 0.01 ELSE FACT_MONTANT END" : "FACT_MONTANT";
            var filtre = Defaut == global::Defaut.LignePerdue ? " WHERE FACT_ID <> 7" : "";
            yield return new TableImport("ess.Facture",
                $"SELECT FACT_ID AS IdV2, {numero} AS NumeroFacture, FACT_CLIENT AS IdClient, {montant} AS MontantTtc, FACT_DATE AS DateFacture FROM dbo.FACTURE{filtre}",
                "SELECT COUNT(*) FROM dbo.FACTURE")
            {
                Sommes = Defaut == global::Defaut.SansSomme ? [] : [new ControleColonne("MontantTtc", "SELECT SUM(FACT_MONTANT) FROM dbo.FACTURE")],
                Numeros = [new ControleColonne("NumeroFacture", "SELECT FACT_NUMERO FROM dbo.FACTURE")],
                Liens = [new LienImport("IdClient", "SELECT FACT_ID, FACT_CLIENT FROM dbo.FACTURE")],
                Jours = !AvecJours ? [] : [new ControleColonne(Defaut == global::Defaut.JourSurTexte ? "NumeroFacture" : "DateFacture", "SELECT FACT_ID, FACT_DATE FROM dbo.FACTURE")],
            };
            if (AvecNote)
                yield return new TableImport("ess.Note", "SELECT NOTE_ID AS IdV2, NOTE_TEXTE AS Texte, NOTE_CLIENT AS IdClient FROM dbo.NOTE", "SELECT COUNT(*) FROM dbo.NOTE")
                {
                    Liens = [new LienImport("IdClient", "SELECT NOTE_ID, NOTE_CLIENT FROM dbo.NOTE")],
                };
            if (Defaut == global::Defaut.SansIdV2)
                yield return new TableImport("ess.SansIdV2", "SELECT CLI_NOM AS Nom FROM dbo.CLIENT", "SELECT COUNT(*) FROM dbo.CLIENT");
        }
    }
}
