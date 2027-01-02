using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using RigV3.Base;
using RigV3.Contrats.EcransGeneres;
using RigV3.Import;
using RigV3.Serveur.Import;
using RigV3.Serveur.Numerotation.Compteur;
using RigV3.Serveur.Recopie;
using RigV3.Serveur.Socle.Comptes;
using RigV3.Serveur.Socle.EcransGeneres;

// ============================================================
// BANC DE L'IMPORT A SENS UNIQUE d'une base RIG v2 dans le modele neuf de la base V3 (lots 3 et 15 du plan plan-ed72ac5b, 21/12/2026).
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
//   C. CONTRE-EPREUVES A L'IMPORT (--refaire, une source fautive, la carte juste) : ligne perdue, montant change, numero legal change, texte
//      tronque, date decalee d'un jour, deux colonnes inversees, heure perdue, blanc de fin perdu, conversion non declaree, oui/non illisible.
//      Chacune doit donner un ECART NOMME (« ess.Facture — lignes », « ess.Client — valeurs Nom »...) et le code 1, et l'import precedent doit
//      rester intact (le retrait du --refaire est annule avec le domaine).
//   D. CONTRE-EPREUVES DU CONTROLE SEUL (la V3 alteree a la main) : les memes trois defauts, chacun un ecart nomme et le code 1.
//   E. Rejets avec motif : une facture V2 sans son client (lien vers une ligne absente) et une au montant negatif (refusee par le CHECK
//      de la V3) : rejetees au journal avec leur motif, ecart sur le nombre de lignes, import refuse.
//   F. Gardes de declaration : un montant sans controle de somme, une table sans IdV2, un domaine inconnu, le journal absent, un serveur
//      hors du poste, une commande mal formee : refuses avant toute ecriture.
//   G. Un domaine qui grandit (migre par sous-domaines, lot 5) : donnees-dev importe sa table nouvelle seule, liee a une table deja
//      importee ; puis plus rien a faire ; un import explicite sans --refaire est refuse.
//   H. Le grand volume : 25 000 lignes, une empreinte par tranche d'IdV2 ; une ligne alteree est retrouvee seule, trente le sont avec dix citees.
//   H bis. Une base V2 plus ancienne que les regles : une table et une colonne dites recentes y manquent sans refus ; non dites, elles sont refusees.
//   I. Les identifiants automatiques : l'identifiant V2 repris, le compteur apres le dernier numero de la V2 (sa ligne supprimee comprise), un
//      numero jamais redonne ; contre-epreuve : compteur ramene en arriere. Liens d'une table vers elle-meme, boucle de tables, boucle de
//      domaines : poses en second passage ; boucle de liens obligatoires : refusee. Une ligne d'ecran (EcrivainEcran.InsererAsync) ne prend plus
//      MAX + 1 dans une table du modele neuf.
//   J. Les fusions : une table V2 repartie entre deux tables neuves, deux tables V2 reunies dans une, une ligne V2 reunie a une autre (les liens
//      la suivent), une source de plus dans une table deja remplie, une ligne et une colonne ecartees avec leur raison. Contre-epreuves : ligne
//      perdue dans la fusion, ligne perdue ou comptee deux fois dans la repartition, ligne reunie ecrite quand meme, colonne laissee de cote.
//      Un lien qui vise une table V2 ou une autre selon la ligne (lot 27).
//   K. Une liste de codes (cle Code, sans Id ni IdV2), et les gardes de la carte (sans origine, colonne inconnue, source hors carte).
//   L. Les codes hors liste (CodesHorsListe) : un code porte et absent de sa liste y entre avec sa raison ; contre-epreuves : non declare, puis retire
//      de la V3. Le compteur d'une table deja importee, releve par le passage suivant.
//   M. Une liste deja importee que vise une table nouvelle : le code qui lui manque y entre. Une conversion qui lit une autre table (Jointure).
//      Contre-epreuve : la valeur de l'autre table perdue.
//   N. Un import coupe en route (processus arrete) laisse son instantane sur le serveur de la V2 : le passage suivant le supprime, et lui seul.
//   O. Les adresses (ReglesPersonnes) : seules celles qu'une fiche vise sont reprises, une fois chacune, quel que soit le nombre de fiches.
//   Q. UNE BASE DE DEV ELARGIE APRES SON IMPORT (lot 25, 23/12/2026) : la V2 a recu des lignes, les agents ont cree, corrige, supprime. Les lignes ajoutees
//      entrent dans les tables deja importees, puis la table nouvelle qui les vise ; rien de ce que les agents ont fait ne bouge. Une source fautive sur une ligne
//      ajoutee reste un ecart. Un numero V2 pris par une ligne creee en V3, une fiche ajoutee pour une personne deja la, une adresse hier ecartee.
//   R. --refaire alors que des lignes creees en dev visent des lignes importees (un pays, une personne) : elles sont gardees et reecrites sur place.
//   S. Une table fondue dans une autre (TableFondue, lot 26) : ses colonnes et ses lignes comptent comme les siennes. Contre-epreuves : une ligne qui ne rejoint
//      personne, une colonne laissee de cote. Une ligne fondue arrivee apres la sienne la complete (lot 28). Un lien pose apres coup : une table importee hier vise une table qui arrive aujourd'hui ; ce qu'un agent a pose reste.
//   T. Une societe deja connue comme dirigeante, dont la fiche arrive ensuite (rcs.Personne, lot 28) : sa personne devient celle de la fiche ; sous un autre nom, elle rend le SIREN.
//      Une carte deja la, dont l'enveloppe qui la porte arrive ensuite (la mention et sa formalite) : une seule ligne, ce que l'agent y a ecrit reste, ce qui etait vide se remplit.
//   U. Un import refuse apres des centaines de milliers de lignes : l'annulation depasse le delai de connexion, le rapport dit quand meme ses ecarts (lot 32). Un domaine
//      qui vise une table nouvelle d'un domaine deja importe : refuse en nommant ce domaine, au lieu de rejeter chaque ligne ; ce domaine complete, tout entre.
//   V. Un --refaire de 200 000 lignes tient sa table entiere, pas ses lignes une a une (VerrousRefaire.cs ; lot 44 du plan-30d57fd7).
//   P. CONTRE-EPREUVE des textes longs : 5 000 caracteres coupes a 4 000, la largeur ou le controle cesse de borner les textes (ControleValeurs.Texte).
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

// « ImportCheck.exe --verrous » : la section V seule (VerrousRefaire.cs).
if (args.Contains("--verrous"))
{
    await VerrousRefaire.JouerAsync(migrations, Exiger);
    Console.WriteLine($"ImportCheck --verrous : {controles} controles, {echecs.Count} echec(s).");
    return echecs.Count == 0 ? 0 : 1;
}

// --- La decouverte des domaines --------------------------------------------------------------------------------------------------------
var trouves = DomainesImport.Decouvrir(typeof(DomaineEssai).Assembly);
Exiger(trouves.Count == 1 && trouves[0] is DomaineEssai { Domaine: "ess" },
       $"decouverte par reflexion : le domaine d'essai « ess » declare dans le banc est trouve, sans liste ({trouves.Count} trouve(s))");
var duServeur = DomainesImport.Decouvrir();
var (_, fautesServeur) = DomainesImport.Lire(duServeur);
Console.WriteLine($"Domaines declares dans le serveur : {(duServeur.Count == 0 ? "aucun (ils arrivent avec les lots 4 a 9)" : string.Join(", ", duServeur.Select(d => d.Domaine).Distinct()))}");
// Le filtre d'une carte est recopie dans chaque requete du controle, sous un CASE : SQL Server reserve de la memoire pour chaque table qu'il y lit. Mesure le
// 22/12/2026 sur RIG_DEV (87 colonnes qui visent une adresse) : 551 Mo demandes pour 14 employes, 40 avec la jointure. Un serveur SQL charge n'a pas 551 Mo
// a donner : donnees-dev.ps1 attendait sans fin.
var filtresLents = duServeur.SelectMany(d => d.Tables).Where(t => t.Origine is { } o && o.Ecartees.Select(e => e.Filtre).Append(o.Filtre ?? "").Any(f => f.Contains("SELECT", StringComparison.OrdinalIgnoreCase)))
                            .Select(t => t.Nom).ToList();
Exiger(filtresLents.Count == 0, "le filtre d'une carte ne lit pas une autre table : cette table se joint (OrigineV2.Jointure)" + (filtresLents.Count == 0 ? "" : " : " + string.Join(", ", filtresLents)));
Exiger(fautesServeur.Count == 0, "les regles d'import du serveur sont bien declarees" + (fautesServeur.Count == 0 ? "" : " : " + string.Join(" ; ", fautesServeur)));

// --- Les deux bases jetables -----------------------------------------------------------------------------------------------------------
await using var v2 = await BaseJetable.CreerAsync("ImportCheckV2");
await using var v3 = await BaseJetable.CreerAsync("ImportCheckV3");
await Executer(v2.Connexion, """
    CREATE TABLE dbo.CLIENT (CLI_ID int NOT NULL PRIMARY KEY, CLI_NOM varchar(60) NOT NULL, CLI_VILLE varchar(40) NOT NULL, CLI_PAYS varchar(40) NOT NULL,
                             CLI_ACTIF char(1) NULL, CLI_NOTE varchar(20) NULL);
    CREATE TABLE dbo.FACTURE (FACT_ID int NOT NULL PRIMARY KEY, FACT_NUMERO varchar(20) NOT NULL, FACT_CLIENT int NULL,
                              FACT_MONTANT money NOT NULL, FACT_DATE datetime NOT NULL, FACT_ECHEANCE datetime NOT NULL);
    INSERT INTO dbo.CLIENT VALUES (1, 'Dupont SARL', 'Grenoble', 'France', 'O', 'à rappeler '), (2, 'Société Générale des Eaux', 'Lyon', 'France', 'N', ''),
                                  (3, 'Müller GmbH', 'Köln', 'Allemagne', 'O', NULL), (4, 'O''Brien & fils', 'Dublin', 'Irlande', ' ', 'vip'),
                                  (5, 'Client sans facture', 'Paris', 'France', NULL, NULL);
    CREATE TABLE dbo.NOTE (NOTE_ID int NOT NULL PRIMARY KEY, NOTE_TEXTE varchar(50) NOT NULL, NOTE_CLIENT int NULL);
    INSERT INTO dbo.NOTE VALUES (1, 'Relancé', 1), (2, 'Payé', 2), (3, 'Sans client', NULL);
    DECLARE @i int = 1;
    WHILE @i <= 20
    BEGIN
        INSERT INTO dbo.FACTURE VALUES (@i, 'F2026-' + RIGHT('0000' + CAST(@i AS varchar(4)), 4), CASE WHEN @i = 13 THEN NULL ELSE @i % 4 + 1 END,
                                        CAST(@i * 12.3456 AS money), DATEADD(millisecond, 3, DATEADD(day, @i, CAST('2026-01-01' AS datetime))), DATEADD(day, @i, CAST('2026-02-01' AS datetime)));
        SET @i += 1;
    END
    """);
await Migrateur.AppliquerAsync(v3.Connexion, migrations);
await Executer(v3.Connexion, "CREATE SCHEMA ess;");
await Executer(v3.Connexion, """
    CREATE TABLE ess.Client (
        Id    int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Client PRIMARY KEY,
        IdV2  int NULL,
        Nom   nvarchar(60) NOT NULL,
        Ville nvarchar(40) NOT NULL,
        Pays  nvarchar(40) NOT NULL,
        EstActif bit NULL,
        Note  nvarchar(20) NULL);
    CREATE UNIQUE INDEX UX_Client_IdV2 ON ess.Client (IdV2) WHERE IdV2 IS NOT NULL;
    CREATE TABLE ess.Facture (
        Id             int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Facture PRIMARY KEY,
        IdV2           int NULL,
        NumeroFacture  nvarchar(20) NOT NULL CONSTRAINT UQ_Facture_NumeroFacture UNIQUE,
        IdClient       int NULL CONSTRAINT FK_Facture_Client REFERENCES ess.Client (Id),
        MontantTtc     decimal(19, 4) NOT NULL CONSTRAINT CK_Facture_MontantTtc CHECK (MontantTtc >= 0),
        DateFacture    datetime2(3) NOT NULL,
        Echeance       date NOT NULL);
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
                  (SELECT CHECKSUM_AGG(CHECKSUM(Id, IdV2, Nom, Ville, Pays, EstActif, Note)) FROM ess.Client), '/',
                  (SELECT CHECKSUM_AGG(CHECKSUM(Id, IdV2, NumeroFacture, IdClient, MontantTtc, DateFacture, Echeance)) FROM ess.Facture));
    """);
async Task<int> DernierImport() => Convert.ToInt32(await Valeur(v3.Connexion, "SELECT MAX(Id) FROM imp.Import;"));
void Montrer(string sortie, string debut) { foreach (var l in sortie.Split('\n').Where(l => l.TrimStart().StartsWith(debut, StringComparison.Ordinal))) Console.WriteLine("      " + l.Trim()); }

// --- A. L'import --------------------------------------------------------------------------------------------------------------------------
// Controles : Client 8 (lignes, 5 colonnes, compteur, colonnes V2 toutes placees), Facture 11 (lignes, somme, numeros, liens, 5 colonnes, compteur,
// colonnes V2), Note 6 (lignes, liens, 2 colonnes, compteur, colonnes V2).
const int ControlesEssai = 19, ControlesNote = 6;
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
Exiger(await Texte(v3.Connexion, "SELECT STRING_AGG(CONCAT(IdV2, ':', ISNULL(CAST(EstActif AS nvarchar(1)), N'-'), ':', ISNULL(Note + N'.', N'-')), '|') WITHIN GROUP (ORDER BY IdV2) FROM ess.Client;")
       == "1:1:à rappeler .|2:0:-|3:1:-|4:-:vip.|5:-:-",
       "A. les conversions declarees : oui/non en bit (O, N, vide, NULL), valeur vide en NULL ; un blanc de fin est garde");
Exiger(await Texte(v3.Connexion, "SELECT STRING_AGG(CONCAT(TableV3, '<', TableV2, ':', Sort, '=', n), ',') WITHIN GROUP (ORDER BY TableV3) FROM (SELECT TableV3, TableV2, Sort, COUNT(*) AS n FROM imp.Correspondance GROUP BY TableV3, TableV2, Sort) x;")
       == "ess.Client<CLIENT:Reprise=5,ess.Facture<FACTURE:Reprise=20",
       "A. imp.Correspondance : chaque ligne V2 dit la ligne V3 qui vient d'elle (5 clients, 20 factures reprises)");
Exiger(await Texte(v3.Connexion, $"""
    SELECT CONCAT(Mode, '/', Etat, '/', CASE WHEN Debut IS NOT NULL AND Fin >= Debut THEN 'dates' END, '/', Lues, '/', Ecrites, '/', Rejetees, '/', Ecarts, '/',
                  (SELECT STRING_AGG(CONCAT(TableV3, '=', Lues, ':', Ecrites, ':', Rejetees), ',') WITHIN GROUP (ORDER BY Rang, TableV3) FROM imp.ImportTable WHERE IdImport = {id}), '/',
                  (SELECT STRING_AGG(CONCAT(Domaine, '=', Etat), ',') FROM imp.ImportDomaine WHERE IdImport = {id}), '/',
                  CASE WHEN Instantane IS NOT NULL AND InstantaneLe IS NOT NULL THEN 'instantane' END)
    FROM imp.Import WHERE Id = {id};
    """) == "Import/Fini/dates/25/25/0/0/ess.Client=5:5:0,ess.Facture=20:20:0/ess=Fini/instantane",
       "A. journal imp.Import : debut, fin, etat Fini, totaux (25 lues, 25 ecrites), totaux par table, domaine Fini, instantane nomme");
Exiger(await Valeur(v3.Connexion, "SELECT COUNT(*) FROM sys.foreign_keys WHERE name = N'FK_Facture_Client' AND parent_object_id = OBJECT_ID(N'ess.Facture') AND is_not_trusted = 0 AND is_disabled = 0;") is 1,
       "A. la cle etrangere FK_Facture_Client reste fiable apres l'ecriture par SqlBulkCopy (regles.md R3)");
Exiger(await Valeur(v2.Connexion, "SELECT COUNT(*) FROM sys.databases WHERE source_database_id = DB_ID();") is 0,
       "A. l'instantane de la base V2 est supprime a la fin");
var etatBon = await Etat();

// --- B. Deja importee, controle seul, donnees-dev ------------------------------------------------------------------------------------------
(code, sortie) = await Outil(Bases());
Exiger(code == 2 && sortie.Contains("deja importe") && sortie.Contains("--refaire") && await Etat() == etatBon,
       $"B. une base V3 deja importee est refusee sans --refaire (code {code}, attendu 2), rien ne change");
(code, sortie) = await Outil(Bases("--controle-seul"));
Exiger(code == 0 && sortie.Contains($"controles : {ControlesEssai}, ecarts : 0"),
       $"B. --controle-seul apres l'import : {ControlesEssai} controles (lignes, somme, numeros, liens, chaque colonne, compteurs), aucun ecart (code {code})");
if (code != 0) Console.WriteLine(sortie);
var avant = await DernierImport();
var nouveaux = await MoteurImport.ImporterAsync(new OptionsImport(v2.Connexion, v3.Connexion) { SeulementNouveaux = true, Regles = [new DomaineEssai()] });
Exiger(nouveaux is { Etat: "Fini", IdImport: null } && await DernierImport() == avant && await Etat() == etatBon,
       $"B. donnees-dev (SeulementNouveaux) sur une base deja importee : rien a faire, rien de journalise, rien ne change ({nouveaux.Motif})");

// --- C. Contre-epreuves a l'import -------------------------------------------------------------------------------------------------------
var rouges = new List<string>();
foreach (var (defaut, table, controle, cite, nom) in new[]
{
    (Defaut.LignePerdue, "ess.Facture", "lignes", "1 perdue(s)", "ligne perdue"),
    (Defaut.MontantChange, "ess.Facture", "somme MontantTtc", "(difference 0.01)", "montant change"),
    (Defaut.NumeroChange, "ess.Facture", "numeros NumeroFacture", "« F2026-0007B »", "numero legal change"),
    (Defaut.TexteTronque, "ess.Client", "valeurs Nom", "IdV2 2 : V2 « Société Générale des Eaux », V3 « Société Gé »", "texte tronque"),
    (Defaut.DateDecalee, "ess.Facture", "valeurs Echeance", "IdV2 7 : V2 « 2026-02-08 », V3 « 2026-02-09 »", "date decalee d'un jour"),
    (Defaut.HeurePerdue, "ess.Facture", "valeurs DateFacture", "IdV2 7 : V2 « 2026-01-08 00:00:00.003 », V3 « 2026-01-08 »", "heure perdue"),
    (Defaut.ColonnesInversees, "ess.Client", "valeurs Ville", "INVERSION : ess.Client.Ville porte les valeurs de CLIENT.CLI_PAYS", "deux colonnes inversees"),
    (Defaut.ColonnesInversees, "ess.Client", "valeurs Pays", "INVERSION : ess.Client.Pays porte les valeurs de CLIENT.CLI_VILLE", "deux colonnes inversees (l'autre)"),
    (Defaut.BlancPerdu, "ess.Client", "valeurs Note", "IdV2 1 : V2 « à rappeler  », V3 « à rappeler »", "blanc de fin perdu"),
    (Defaut.ConversionNonDeclaree, "ess.Client", "valeurs Note", "IdV2 2 : V2 «  », V3 NULL", "valeur vide en NULL sans le dire dans la carte"),
})
{
    DomaineEssai.Defaut = defaut;
    (code, sortie) = await Outil(Bases("--refaire"));
    DomaineEssai.Defaut = null;
    var ecartNomme = await Valeur(v3.Connexion, $"SELECT COUNT(*) FROM imp.ImportEcart WHERE IdImport = {await DernierImport()} AND TableV3 = N'{table}' AND Controle = N'{controle}';") is 1;
    Exiger(code == 1 && ecartNomme && sortie.Contains($"{table} — {controle} :") && sortie.Contains(cite),
           $"C. contre-epreuve « {nom} » a l'import doit etre ROUGE : code {code} (attendu 1), ecart nomme « {table} — {controle} », citant {cite}");
    Montrer(sortie, $"{table} — {controle}");
    Exiger(await Etat() == etatBon, $"C. « {nom} » : rien n'est garde, l'import precedent est intact (le retrait du --refaire est annule avec le domaine)");
    rouges.Add($"{nom} (code {code})");
}
// Un oui/non que la conversion ne sait pas lire : la carte la declare, la valeur reste un ecart (elle deviendrait NULL sans bruit).
await Executer(v2.Connexion, "UPDATE dbo.CLIENT SET CLI_ACTIF = '?' WHERE CLI_ID = 3;");
(code, sortie) = await Outil(Bases("--refaire"));
Exiger(code == 1 && sortie.Contains("ess.Client — valeurs EstActif :") && sortie.Contains("IdV2 3 : V2 « (la conversion ne sait pas lire) ? », V3 NULL") && await Etat() == etatBon,
       $"C. contre-epreuve « oui/non illisible » : ROUGE (code {code}), la valeur V2 est citee, rien n'est garde");
Montrer(sortie, "ess.Client — valeurs EstActif");
await Executer(v2.Connexion, "UPDATE dbo.CLIENT SET CLI_ACTIF = 'O' WHERE CLI_ID = 3;");

// --- D. Contre-epreuves du controle seul ---------------------------------------------------------------------------------------------------
foreach (var (alterer, retablir, controle, nom) in new[]
{
    ("UPDATE ess.Facture SET MontantTtc = MontantTtc + 0.01 WHERE IdV2 = 7;", "UPDATE ess.Facture SET MontantTtc = MontantTtc - 0.01 WHERE IdV2 = 7;", "somme MontantTtc", "montant change"),
    // Deux montants echanges : la somme, le nombre de lignes, les numeros et les liens restent justes -- seule la valeur le voit.
    ("UPDATE f SET MontantTtc = g.MontantTtc FROM ess.Facture f JOIN ess.Facture g ON g.IdV2 = 15 - f.IdV2 WHERE f.IdV2 IN (7, 8);",
     "UPDATE f SET MontantTtc = g.MontantTtc FROM ess.Facture f JOIN ess.Facture g ON g.IdV2 = 15 - f.IdV2 WHERE f.IdV2 IN (7, 8);", "valeurs MontantTtc", "deux montants echanges (somme juste)"),
    ("UPDATE ess.Facture SET DateFacture = DATEADD(day, 1, DateFacture) WHERE IdV2 = 7;", "UPDATE ess.Facture SET DateFacture = DATEADD(day, -1, DateFacture) WHERE IdV2 = 7;", "valeurs DateFacture", "un jour decale"),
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
await Executer(v2.Connexion, "INSERT INTO dbo.FACTURE VALUES (21, 'F2026-0021', 999, 10, '2026-02-01', '2026-03-01'), (22, 'F2026-0022', 1, -5, '2026-02-02', '2026-03-02');");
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
Exiger(code == 0 && sortie.Contains($"controles : {ControlesEssai + ControlesNote}, ecarts : 0"), $"G. --controle-seul : les trois tables, {ControlesEssai + ControlesNote} controles, aucun ecart (code {code})");
if (code != 0) Console.WriteLine(sortie);
// L'import attend son tour, il ne s'arrete pas au delai d'une commande : une table creee ailleurs et pas encore validee retient la lecture du catalogue,
// un serveur charge aussi. Au delai par defaut (30 s, ici 1 s), le controle du 01/01/2027 s'arretait dessus (code 4).
await using (var autre = new SqlConnection(v3.Connexion))
{
    static string UneSeconde(string connexion) => new SqlConnectionStringBuilder(connexion) { CommandTimeout = 1 }.ConnectionString;
    await autre.OpenAsync();
    await using var tenue = (SqlTransaction)await autre.BeginTransactionAsync();
    await using (var creer = new SqlCommand("CREATE TABLE ess.EnCours (Id int NOT NULL);", autre, tenue)) await creer.ExecuteNonQueryAsync();
    var controle = MoteurImport.ImporterAsync(new OptionsImport(UneSeconde(v2.Connexion), UneSeconde(v3.Connexion)) { ControleSeul = true, Regles = [new DomaineEssai()] });
    await Task.Delay(TimeSpan.FromSeconds(4));
    var attendait = !controle.IsCompletedSuccessfully;
    await tenue.RollbackAsync();
    string fin;
    try { fin = await controle is var r && r.Ecarts.Count == 0 ? r.Etat : $"{r.Etat}, {r.Ecarts.Count} ecart(s)"; } catch (SqlException ex) { fin = ex.Message; }
    Exiger(attendait && fin == "Fini", $"G. un controle retenu 4 s par un autre travail attend, puis va au bout ({fin})");
}
DomaineEssai.AvecNote = false;

// --- H. Le grand volume : une empreinte par tranche d'IdV2 -----------------------------------------------------------------------------------
await Executer(v2.Connexion, """
    CREATE TABLE dbo.MESURE (MES_ID int NOT NULL PRIMARY KEY, MES_TEXTE varchar(30) NOT NULL, MES_LE datetime NULL);
    INSERT INTO dbo.MESURE SELECT TOP (25000) n, CONCAT('mesure ', n), DATEADD(minute, n, '2020-01-01')
    FROM (SELECT ROW_NUMBER() OVER (ORDER BY (SELECT 1)) AS n FROM sys.all_columns a CROSS JOIN sys.all_columns b) x;
    """);
await Executer(v3.Connexion, "CREATE SCHEMA fus;");
await Executer(v3.Connexion, """
    CREATE TABLE fus.Mesure (Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Mesure PRIMARY KEY, IdV2 int NULL, Texte nvarchar(30) NOT NULL, Le datetime2(3) NULL);
    CREATE UNIQUE INDEX UX_Mesure_IdV2 ON fus.Mesure (IdV2) WHERE IdV2 IS NOT NULL;
    """);
async Task<(int Code, string Sortie)> Essai(IReglesImport[] regles, params string[] plus)
{
    var w = new StringWriter();
    var c = await LigneDeCommande.ExecuterAsync(Bases(plus), w, regles);
    return (c, w.ToString());
}
var mesures = new TableImport("fus.Mesure", "SELECT MES_ID AS IdV2, MES_TEXTE AS Texte, MES_LE AS Le FROM dbo.MESURE", "SELECT COUNT(*) FROM dbo.MESURE")
    { Origine = new OrigineV2("MESURE", "MES_ID", [new("MES_TEXTE", "Texte"), new("MES_LE", "Le")]) };
(code, sortie) = await Essai([new Domaine("fus", mesures)]);
Exiger(code == 0, $"H. 25 000 lignes importees et controlees valeur par valeur : code {code}");
if (code != 0) Console.WriteLine(sortie);
await Executer(v3.Connexion, "UPDATE fus.Mesure SET Texte = N'mesure 12346' WHERE IdV2 = 12345;");
(code, sortie) = await Essai([new Domaine("fus", mesures)], "--controle-seul");
Exiger(code == 1 && sortie.Contains("ecarts : 1") && sortie.Contains("fus.Mesure — valeurs Texte : MESURE.MES_TEXTE : 1 ligne(s) differente(s) sur 10000 comparee(s) : IdV2 12345 : V2 « mesure 12345 », V3 « mesure 12346 »"),
       $"H. une seule ligne alteree sur 25 000 : ROUGE (code {code}), retrouvee seule, dans la seule tranche qui differe (10 000 lignes relues)");
Montrer(sortie, "fus.Mesure — valeurs");
await Executer(v3.Connexion, "UPDATE fus.Mesure SET Texte = N'mesure 12345' WHERE IdV2 = 12345; UPDATE fus.Mesure SET Le = DATEADD(day, 1, Le) WHERE IdV2 BETWEEN 9990 AND 10019;");
(code, sortie) = await Essai([new Domaine("fus", mesures)], "--controle-seul");
var ligneEcart = sortie.Split('\n').FirstOrDefault(l => l.Contains("fus.Mesure — valeurs Le :")) ?? "";
Exiger(code == 1 && ligneEcart.Contains("30 ligne(s) differente(s)") && ligneEcart.Split("IdV2 ").Length - 1 == 10,
       $"H. trente lignes decalees d'un jour, a cheval sur deux tranches : ROUGE (code {code}), trente comptees, dix citees");
await Executer(v3.Connexion, "UPDATE fus.Mesure SET Le = DATEADD(day, -1, Le) WHERE IdV2 BETWEEN 9990 AND 10019;");
(code, sortie) = await Essai([new Domaine("fus", mesures)], "--controle-seul");
Exiger(code == 0, $"H. valeurs retablies : de nouveau aucun ecart (code {code})");

// --- H bis. Une base V2 plus ancienne que les regles (TablesRecentes, lot 7) : la colonne et la table DITES recentes peuvent y manquer, aucune autre ---------------
await Executer(v2.Connexion, "CREATE TABLE dbo.PIECE (PIE_ID int NOT NULL PRIMARY KEY, PIE_NOM varchar(20) NOT NULL); INSERT INTO dbo.PIECE VALUES (1, 'P1'), (2, 'P2');");
await Executer(v3.Connexion, """
    CREATE TABLE fus.Piece (Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Piece PRIMARY KEY, IdV2 int NULL, Nom nvarchar(20) NOT NULL, Genre nvarchar(1) NOT NULL CONSTRAINT DF_Piece_Genre DEFAULT N'F');
    CREATE UNIQUE INDEX UX_Piece_IdV2 ON fus.Piece (IdV2) WHERE IdV2 IS NOT NULL;
    CREATE TABLE fus.Avoir (Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Avoir PRIMARY KEY, IdV2 int NULL, Nom nvarchar(20) NOT NULL);
    CREATE UNIQUE INDEX UX_Avoir_IdV2 ON fus.Avoir (IdV2) WHERE IdV2 IS NOT NULL;
    """);
var piece = new CarteEssai("PIECE", "Piece", "PIE_ID", [("PIE_NOM", "Nom"), ("PIE_GENRE", "Genre")]);
var avoir = new CarteEssai("AVOIR", "Avoir", "AVO_ID", [("AVO_NOM", "Nom")]);
Task<string?> Pieces() => Texte(v3.Connexion, "SELECT CONCAT((SELECT STRING_AGG(CONCAT(Nom, ':', Genre), '|') WITHIN GROUP (ORDER BY IdV2) FROM fus.Piece), ' + ', (SELECT COUNT(*) FROM fus.Avoir));");
(code, sortie) = await Essai([new Domaine("fus", mesures, piece.Regle(), avoir.Regle())], "--refaire");
Exiger(code == 2 && sortie.Contains("la carte nomme PIECE.PIE_GENRE, absente de la base V2") && sortie.Contains("la table V2 AVOIR de sa carte n'est pas dans la base V2"),
       $"H bis. une colonne et une table absentes de la base V2, que rien ne dit recentes : refusees (code {code})");
piece = piece with { ColonnesRecentes = ["PIE_GENRE"] };
avoir = avoir with { EstRecente = true };
(code, sortie) = await Essai([new Domaine("fus", mesures, piece.Regle(), avoir.Regle())], "--refaire");
var ancienne = await Pieces();
Exiger(code == 0 && ancienne == "P1:F|P2:F + 0" && sortie.Contains("PIECE.PIE_GENRE n'y est pas encore") && sortie.Contains("AVOIR n'y est pas encore"),
       $"H bis. les memes, dites recentes : la colonne prend sa valeur par defaut, la table reste vide, et le journal nomme les deux (code {code}, {ancienne})");
if (code != 0) Console.WriteLine(sortie);
await Executer(v2.Connexion, "ALTER TABLE dbo.PIECE ADD PIE_GENRE varchar(1) NOT NULL DEFAULT 'F'; CREATE TABLE dbo.AVOIR (AVO_ID int NOT NULL PRIMARY KEY, AVO_NOM varchar(20) NOT NULL); INSERT INTO dbo.AVOIR VALUES (1, 'A1');");
await Executer(v2.Connexion, "UPDATE dbo.PIECE SET PIE_GENRE = 'A' WHERE PIE_ID = 2;");
(code, sortie) = await Essai([new Domaine("fus", mesures, piece.Regle(), avoir.Regle())], "--refaire");
var recente = await Pieces();
Exiger(code == 0 && recente == "P1:F|P2:A + 1" && !sortie.Contains("n'y est pas encore"), $"H bis. jumeau : une base V2 qui les a les reprend toutes les deux (code {code}, {recente})");
if (code != 0) Console.WriteLine(sortie);
await Executer(v2.Connexion, "DROP TABLE dbo.PIECE, dbo.AVOIR;");
await Executer(v3.Connexion, "DROP TABLE fus.Piece, fus.Avoir;");

// --- I. Identifiants automatiques, liens en second passage -------------------------------------------------------------------------------------
// La V2 a donne le numero 5 a un dossier, supprime depuis : la V3 ne doit pas le redonner. Le dossier 1 a pour parent le 3 (ecrit apres lui) ;
// chaque dossier vise son dernier acte, et chaque acte son dossier : une boucle.
await Executer(v2.Connexion, """
    CREATE TABLE dbo.DOSSIER (DOS_ID int IDENTITY(1, 1) NOT NULL PRIMARY KEY, DOS_NUM varchar(12) NOT NULL, DOS_PARENT int NULL, DOS_DERNIER_ACTE int NULL);
    CREATE TABLE dbo.ACTE (ACT_ID int IDENTITY(1, 1) NOT NULL PRIMARY KEY, ACT_DOSSIER int NOT NULL, ACT_LIBELLE varchar(40) NOT NULL);
    INSERT INTO dbo.DOSSIER VALUES ('2026B00001', 3, 11), ('2026B00002', NULL, NULL), ('2026B00003', NULL, 12), ('2026B00004', 1, NULL), ('2026B00005', NULL, NULL);
    DELETE FROM dbo.DOSSIER WHERE DOS_ID = 5;
    SET IDENTITY_INSERT dbo.ACTE ON;
    INSERT INTO dbo.ACTE (ACT_ID, ACT_DOSSIER, ACT_LIBELLE) VALUES (10, 1, 'Statuts'), (11, 1, 'PV'), (12, 3, 'Comptes');
    SET IDENTITY_INSERT dbo.ACTE OFF;
    CREATE TABLE dbo.OEUF (OEU_ID int NOT NULL PRIMARY KEY, OEU_POULE int NOT NULL);
    CREATE TABLE dbo.POULE (POU_ID int NOT NULL PRIMARY KEY, POU_OEUF int NOT NULL);
    CREATE TABLE dbo.ALPHA (ALP_ID int NOT NULL PRIMARY KEY, ALP_BETA int NULL);
    CREATE TABLE dbo.BETA (BET_ID int NOT NULL PRIMARY KEY, BET_ALPHA int NOT NULL);
    INSERT INTO dbo.ALPHA VALUES (1, 20), (2, NULL);
    INSERT INTO dbo.BETA VALUES (20, 1), (21, 2);
    CREATE TABLE dbo.GAMMA (GAM_ID int NOT NULL PRIMARY KEY, GAM_ALPHA int NOT NULL);
    INSERT INTO dbo.GAMMA VALUES (30, 2);
    """);
await Executer(v3.Connexion, "CREATE SCHEMA alph;");
await Executer(v3.Connexion, "CREATE SCHEMA beta;");
await Executer(v3.Connexion, "CREATE SCHEMA gama;");
await Executer(v3.Connexion, """
    CREATE TABLE fus.Dossier (Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Dossier PRIMARY KEY, IdV2 int NULL, Numero nvarchar(12) NOT NULL,
        IdParent int NULL CONSTRAINT FK_Dossier_Parent REFERENCES fus.Dossier (Id), IdDernierActe int NULL);
    CREATE UNIQUE INDEX UX_Dossier_IdV2 ON fus.Dossier (IdV2) WHERE IdV2 IS NOT NULL;
    CREATE TABLE fus.Acte (Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Acte PRIMARY KEY, IdV2 int NULL, IdDossier int NOT NULL CONSTRAINT FK_Acte_Dossier REFERENCES fus.Dossier (Id),
        Libelle nvarchar(40) NOT NULL);
    CREATE UNIQUE INDEX UX_Acte_IdV2 ON fus.Acte (IdV2) WHERE IdV2 IS NOT NULL;
    ALTER TABLE fus.Dossier ADD CONSTRAINT FK_Dossier_DernierActe FOREIGN KEY (IdDernierActe) REFERENCES fus.Acte (Id);
    CREATE TABLE fus.Oeuf (Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Oeuf PRIMARY KEY, IdV2 int NULL, IdPoule int NOT NULL);
    CREATE UNIQUE INDEX UX_Oeuf_IdV2 ON fus.Oeuf (IdV2) WHERE IdV2 IS NOT NULL;
    CREATE TABLE fus.Poule (Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Poule PRIMARY KEY, IdV2 int NULL, IdOeuf int NOT NULL CONSTRAINT FK_Poule_Oeuf REFERENCES fus.Oeuf (Id));
    CREATE UNIQUE INDEX UX_Poule_IdV2 ON fus.Poule (IdV2) WHERE IdV2 IS NOT NULL;
    ALTER TABLE fus.Oeuf ADD CONSTRAINT FK_Oeuf_Poule FOREIGN KEY (IdPoule) REFERENCES fus.Poule (Id);
    CREATE TABLE fus.SansNumero (Id int NOT NULL CONSTRAINT PK_SansNumero PRIMARY KEY, IdV2 int NULL, Libelle nvarchar(40) NOT NULL);
    CREATE UNIQUE INDEX UX_SansNumero_IdV2 ON fus.SansNumero (IdV2) WHERE IdV2 IS NOT NULL;
    CREATE TABLE alph.Alpha (Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Alpha PRIMARY KEY, IdV2 int NULL, IdBeta int NULL);
    CREATE UNIQUE INDEX UX_Alpha_IdV2 ON alph.Alpha (IdV2) WHERE IdV2 IS NOT NULL;
    CREATE TABLE beta.Beta (Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Beta PRIMARY KEY, IdV2 int NULL, IdAlpha int NOT NULL CONSTRAINT FK_Beta_Alpha REFERENCES alph.Alpha (Id));
    CREATE UNIQUE INDEX UX_Beta_IdV2 ON beta.Beta (IdV2) WHERE IdV2 IS NOT NULL;
    ALTER TABLE alph.Alpha ADD CONSTRAINT FK_Alpha_Beta FOREIGN KEY (IdBeta) REFERENCES beta.Beta (Id);
    CREATE TABLE gama.Gamma (Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Gamma PRIMARY KEY, IdV2 int NULL, IdAlpha int NOT NULL CONSTRAINT FK_Gamma_Alpha REFERENCES alph.Alpha (Id));
    CREATE UNIQUE INDEX UX_Gamma_IdV2 ON gama.Gamma (IdV2) WHERE IdV2 IS NOT NULL;
    CREATE TABLE rcs.EssaiNumero (Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_EssaiNumero PRIMARY KEY, Libelle nvarchar(20) NOT NULL);
    CREATE TABLE rcs.EssaiSansNumero (Id int NOT NULL CONSTRAINT PK_EssaiSansNumero PRIMARY KEY, Libelle nvarchar(20) NOT NULL);
    IF SCHEMA_ID(N'v2') IS NULL EXEC (N'CREATE SCHEMA v2');
    CREATE TABLE v2.ESSAI_SANS_NUMERO (ESS_ID int NOT NULL PRIMARY KEY, ESS_LIBELLE varchar(20) NOT NULL);
    """);
var dossiers = new TableImport("fus.Dossier", "SELECT DOS_ID AS Id, DOS_ID AS IdV2, DOS_NUM AS Numero, DOS_PARENT AS IdParent, DOS_DERNIER_ACTE AS IdDernierActe FROM dbo.DOSSIER", "SELECT COUNT(*) FROM dbo.DOSSIER")
{
    Origine = new OrigineV2("DOSSIER", "DOS_ID", [new("DOS_ID", "Id"), new("DOS_NUM", "Numero"), new("DOS_PARENT", "IdParent"), new("DOS_DERNIER_ACTE", "IdDernierActe")]),
    Numeros = [new ControleColonne("Numero", "SELECT DOS_NUM FROM dbo.DOSSIER")],
    Liens = [new LienImport("IdParent", "SELECT DOS_ID, DOS_PARENT FROM dbo.DOSSIER"), new LienImport("IdDernierActe", "SELECT DOS_ID, DOS_DERNIER_ACTE FROM dbo.DOSSIER")],
};
var actes = new TableImport("fus.Acte", "SELECT ACT_ID AS Id, ACT_ID AS IdV2, ACT_DOSSIER AS IdDossier, ACT_LIBELLE AS Libelle FROM dbo.ACTE", "SELECT COUNT(*) FROM dbo.ACTE")
{
    Origine = new OrigineV2("ACTE", "ACT_ID", [new("ACT_ID", "Id"), new("ACT_DOSSIER", "IdDossier"), new("ACT_LIBELLE", "Libelle")]),
    Liens = [new LienImport("IdDossier", "SELECT ACT_ID, ACT_DOSSIER FROM dbo.ACTE")],
};
var bouclee = new Domaine("fus", mesures, actes, dossiers);
(code, sortie) = await Essai([bouclee], "--refaire");
Exiger(code == 0 && await Texte(v3.Connexion, "SELECT STRING_AGG(CONCAT(Id, ':', Numero, ':', IdParent, ':', IdDernierActe), '|') WITHIN GROUP (ORDER BY Id) FROM fus.Dossier;")
           == "1:2026B00001:3:11|2:2026B00002::|3:2026B00003::12|4:2026B00004:1:"
       && await Texte(v3.Connexion, "SELECT STRING_AGG(CONCAT(Id, ':', IdDossier), '|') WITHIN GROUP (ORDER BY Id) FROM fus.Acte;") == "10:1|11:1|12:3",
       $"I. l'identifiant V2 est repris dans la colonne IDENTITY ; le parent (meme table) et la boucle dossier <-> dernier acte sont poses en second passage (code {code})");
if (code != 0) Console.WriteLine(sortie);
Exiger(await Valeur(v3.Connexion, "SELECT COUNT(*) FROM sys.foreign_keys WHERE SCHEMA_NAME(schema_id) = N'fus' AND (is_not_trusted = 1 OR is_disabled = 1);") is 0, "I. les cles etrangeres restent fiables apres le second passage");
var neuf = await Texte(v3.Connexion, "INSERT INTO fus.Dossier (Numero) OUTPUT inserted.Id VALUES (N'2026B00006');");
await Executer(v3.Connexion, $"DELETE FROM fus.Dossier WHERE Id = {neuf};");
var suivant = await Texte(v3.Connexion, "INSERT INTO fus.Dossier (Numero) OUTPUT inserted.Id VALUES (N'2026B00007');");
await Executer(v3.Connexion, $"DELETE FROM fus.Dossier WHERE Id = {suivant};");
Exiger(neuf == "6" && suivant == "7", $"I. la premiere ligne creee en V3 recoit 6, pas le 5 que la V2 a donne puis supprime ; supprimee, son numero n'est pas redonne ({neuf}, puis {suivant})");
(code, sortie) = await Essai([bouclee], "--controle-seul");
Exiger(code == 0, $"I. controle seul apres ces deux lignes : le compteur est devant le dernier numero, aucun ecart (code {code})");
if (code != 0) Console.WriteLine(sortie);
await Executer(v3.Connexion, "DBCC CHECKIDENT (N'fus.Dossier', RESEED, 4) WITH NO_INFOMSGS;");
(code, sortie) = await Essai([bouclee], "--controle-seul");
Exiger(code == 1 && sortie.Contains("fus.Dossier — compteur Id : la prochaine ligne de fus.Dossier recevrait le numero 5, deja donne : dernier numero de la V2 5"),
       $"I. contre-epreuve « numero redonne apres suppression » (compteur a MAX(Id)) : ROUGE (code {code}, attendu 1)");
Montrer(sortie, "fus.Dossier — compteur");
rouges.Add($"numero redonne apres suppression (code {code})");
await Executer(v3.Connexion, "DBCC CHECKIDENT (N'fus.Dossier', RESEED, 7) WITH NO_INFOMSGS;");
// Un lien differe dont la ligne visee n'existe pas : la ligne est la, son lien manque, le controle le dit.
await Executer(v2.Connexion, "UPDATE dbo.DOSSIER SET DOS_PARENT = 999 WHERE DOS_ID = 2;");
(code, sortie) = await Essai([bouclee], "--refaire");
Exiger(code == 1 && sortie.Contains("fus.Dossier — liens IdParent") && sortie.Contains("ecrite sans son lien (second passage) : lien IdParent : aucune ligne de fus.Dossier n'a l'IdV2 999"),
       $"I. un lien du second passage vers une ligne absente : ROUGE (code {code}), motif au journal, ecart sur les liens");
await Executer(v2.Connexion, "UPDATE dbo.DOSSIER SET DOS_PARENT = NULL WHERE DOS_ID = 2;");
(code, sortie) = await Essai([bouclee], "--refaire");
Exiger(code == 0, $"I. --refaire d'une boucle : ses lignes retirees puis reecrites (code {code})");
if (code != 0) Console.WriteLine(sortie);
// Un second domaine, sans lien avec le premier, refait avec lui : son retrait ne vide que ses liens a lui (25/12/2026 : il effacait le parent que le domaine d'avant venait de poser, sans ecart dit).
await Executer(v2.Connexion, "CREATE TABLE dbo.ZEDE (ZED_ID int NOT NULL PRIMARY KEY); INSERT INTO dbo.ZEDE VALUES (40);");
await Executer(v3.Connexion, "CREATE SCHEMA zede;");
await Executer(v3.Connexion, "CREATE TABLE zede.Zede (Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Zede PRIMARY KEY, IdV2 int NULL); CREATE UNIQUE INDEX UX_Zede_IdV2 ON zede.Zede (IdV2) WHERE IdV2 IS NOT NULL;");
var apart = new Domaine("zede", new TableImport("zede.Zede", "SELECT ZED_ID AS Id, ZED_ID AS IdV2 FROM dbo.ZEDE", "SELECT COUNT(*) FROM dbo.ZEDE") { Origine = new OrigineV2("ZEDE", "ZED_ID", [new("ZED_ID", "Id")]) });
(code, sortie) = await Essai([bouclee, apart], "--refaire");
Exiger(code == 0 && await Texte(v3.Connexion, "SELECT STRING_AGG(CONCAT(Id, ':', IdParent, ':', IdDernierActe), '|') WITHIN GROUP (ORDER BY Id) FROM fus.Dossier;") == "1:3:11|2::|3::12|4:1:",
       $"I. deux domaines sans lien refaits ensemble : le second garde le parent et le dernier acte que le premier a poses (code {code})");
if (code != 0) Console.WriteLine(sortie);
// Une boucle entre deux domaines : importes ensemble, dans une transaction.
IReglesImport[] deuxDomaines =
[
    new Domaine("alph", new TableImport("alph.Alpha", "SELECT ALP_ID AS IdV2, ALP_BETA AS IdBeta FROM dbo.ALPHA", "SELECT COUNT(*) FROM dbo.ALPHA")
        { Origine = new OrigineV2("ALPHA", "ALP_ID", [new("ALP_BETA", "IdBeta")]), Liens = [new LienImport("IdBeta", "SELECT ALP_ID, ALP_BETA FROM dbo.ALPHA")] }),
    new Domaine("beta", new TableImport("beta.Beta", "SELECT BET_ID AS IdV2, BET_ALPHA AS IdAlpha FROM dbo.BETA", "SELECT COUNT(*) FROM dbo.BETA")
        { Origine = new OrigineV2("BETA", "BET_ID", [new("BET_ALPHA", "IdAlpha")]), Liens = [new LienImport("IdAlpha", "SELECT BET_ID, BET_ALPHA FROM dbo.BETA")] }),
];
(code, sortie) = await Essai(deuxDomaines);
Exiger(code == 0 && await Texte(v3.Connexion, "SELECT CONCAT((SELECT STRING_AGG(CONCAT(a.IdV2, '>', b.IdV2), ',') WITHIN GROUP (ORDER BY a.IdV2) FROM alph.Alpha a LEFT JOIN beta.Beta b ON b.Id = a.IdBeta), '/', (SELECT STRING_AGG(CONCAT(b.IdV2, '>', a.IdV2), ',') WITHIN GROUP (ORDER BY b.IdV2) FROM beta.Beta b JOIN alph.Alpha a ON a.Id = b.IdAlpha));")
           == "1>20,2>/20>1,21>2" && sortie.Contains("Domaine alph : Fini") && sortie.Contains("Domaine beta : Fini"),
       $"I. deux domaines qui se visent l'un l'autre sont importes ensemble (code {code})");
if (code != 0) Console.WriteLine(sortie);
// Un troisieme domaine vise le premier : refaire l'un sans l'autre est refuse avant de rien retirer, refaire les trois passe.
IReglesImport[] troisDomaines = [.. deuxDomaines, new Domaine("gama", new TableImport("gama.Gamma", "SELECT GAM_ID AS IdV2, GAM_ALPHA AS IdAlpha FROM dbo.GAMMA", "SELECT COUNT(*) FROM dbo.GAMMA")
    { Origine = new OrigineV2("GAMMA", "GAM_ID", [new("GAM_ALPHA", "IdAlpha")]), Liens = [new LienImport("IdAlpha", "SELECT GAM_ID, GAM_ALPHA FROM dbo.GAMMA")] })];
(code, sortie) = await Essai(troisDomaines, "--domaines", "gama");
var (codeSeul, sortieSeul) = await Essai(troisDomaines, "--refaire", "--domaines", "alph,beta");
var (codeTous, sortieTous) = await Essai(troisDomaines, "--refaire");
Exiger(code == 0 && codeSeul == 2 && sortieSeul.Contains("--refaire alph : le domaine gama, deja importe, le vise (gama.Gamma.IdAlpha -> alph.Alpha)") && codeTous == 0
       && await Texte(v3.Connexion, "SELECT STRING_AGG(CONCAT(g.IdV2, '>', a.IdV2), ',') FROM gama.Gamma g JOIN alph.Alpha a ON a.Id = g.IdAlpha;") == "30>2",
       $"I. --refaire d'un domaine que vise un autre, deja importe : refuse seul (code {codeSeul}), fait avec lui (code {codeTous})");
if (codeTous != 0) Console.WriteLine(sortieTous);
(code, sortie) = await Essai([new Domaine("fus",
    new TableImport("fus.Oeuf", "SELECT OEU_ID AS IdV2, OEU_POULE AS IdPoule FROM dbo.OEUF", "SELECT COUNT(*) FROM dbo.OEUF")
        { Origine = new OrigineV2("OEUF", "OEU_ID", [new("OEU_POULE", "IdPoule")]), Liens = [new LienImport("IdPoule", "SELECT OEU_ID, OEU_POULE FROM dbo.OEUF")] },
    new TableImport("fus.Poule", "SELECT POU_ID AS IdV2, POU_OEUF AS IdOeuf FROM dbo.POULE", "SELECT COUNT(*) FROM dbo.POULE")
        { Origine = new OrigineV2("POULE", "POU_ID", [new("POU_OEUF", "IdOeuf")]), Liens = [new LienImport("IdOeuf", "SELECT POU_ID, POU_OEUF FROM dbo.POULE")] })], "--refaire");
Exiger(code == 2 && sortie.Contains("boucle de liens obligatoires entre fus.oeuf, fus.poule"), $"I. une boucle dont tous les liens sont NOT NULL : refusee avant toute ecriture, ses colonnes nommees (code {code})");
(code, sortie) = await Essai([new Domaine("fus", new TableImport("fus.SansNumero", "SELECT ACT_ID AS Id, ACT_ID AS IdV2, ACT_LIBELLE AS Libelle FROM dbo.ACTE", "SELECT COUNT(*) FROM dbo.ACTE")
    { Origine = new OrigineV2("ACTE", "ACT_ID", [new("ACT_ID", "Id"), new("ACT_LIBELLE", "Libelle")]) })], "--refaire");
Exiger(code == 2 && sortie.Contains("fus.SansNumero.Id : cle primaire entiere sans IDENTITY"), $"I. une table neuve sans identifiant automatique : refusee a l'import (code {code})");

// Une ligne creee par un ecran (EcrivainEcran.InsererAsync) : l'IDENTITY de la base, jamais MAX + 1 dans une table du modele neuf.
await using (var cn = new SqlConnection(v3.Connexion))
{
    await cn.OpenAsync();
    await using var tx = (SqlTransaction)await cn.BeginTransactionAsync();
    var geste = new GesteEnCours(cn, tx, new GesteEcran(TypeGeste.Creer, [], new Dictionary<string, string>()), new Appelant(1, "banc", "Banc", false, false, false), DateTime.Now, new DistributeurNumeros());
    async Task<int> Creer(string table, string id, string libelle) => await geste.InsererAsync(table, id, new Dictionary<string, object?> { [libelle] = "essai" }, CancellationToken.None);
    var premier = await Creer("rcs.EssaiNumero", "Id", "Libelle");
    var second = await Creer("rcs.EssaiNumero", "Id", "Libelle");
    await geste.EcrireAsync("DELETE FROM rcs.EssaiNumero WHERE Id = @id", CancellationToken.None, new SqlParameter("@id", second));
    var troisieme = await Creer("rcs.EssaiNumero", "Id", "Libelle");
    Exiger((premier, second, troisieme) == (1, 2, 3), $"I. InsererAsync sur une table neuve : 1, 2, puis 3 une fois la ligne 2 supprimee ({premier}, {second}, {troisieme}) ; MAX + 1 aurait redonne 2");
    string? refusee = null;
    try { await Creer("rcs.EssaiSansNumero", "Id", "Libelle"); } catch (InvalidOperationException e) { refusee = e.Message; }
    Exiger(refusee?.Contains("rcs.EssaiSansNumero.Id n'est pas une colonne IDENTITY") == true, $"I. InsererAsync refuse une table du modele neuf sans IDENTITY ({refusee ?? "acceptee"})");
    Exiger(await Creer("v2.ESSAI_SANS_NUMERO", "ESS_ID", "ESS_LIBELLE") == 1, "I. jumeau accepte : une ancienne table (v2) sans IDENTITY garde MAX + 1 jusqu'a son retrait");
}

// --- J. Les fusions ------------------------------------------------------------------------------------------------------------------------------
// PERSONNE se repartit : les physiques dans fus.Personne, les morales dans fus.Societe, la ligne vide (type X) ecartee ; son adresse part dans
// fus.Adresse (complement). CONTACT rejoint fus.Personne ; le contact 1 est la personne 1 (lien ecrit dans la V2) : reuni, et la fiche qui le
// visait vise cette personne.
await Executer(v2.Connexion, """
    CREATE TABLE dbo.PERSONNE (PRS_ID int IDENTITY(1, 1) NOT NULL PRIMARY KEY, PRS_TYPE char(1) NOT NULL, PRS_NOM varchar(60) NOT NULL, PRS_PRENOM varchar(40) NULL, PRS_RUE varchar(60) NULL,
                               PRS_ANCIEN varchar(10) NULL);
    INSERT INTO dbo.PERSONNE VALUES ('P', 'Martin', 'Jeanne', '1 rue du Palais', NULL), ('M', 'ACME SA', NULL, '2 quai du Drac', 'AG-12'), ('P', 'Durand', 'Paul', NULL, NULL), ('X', '', NULL, NULL, NULL);
    CREATE TABLE dbo.CONTACT (CTC_ID int NOT NULL PRIMARY KEY, CTC_NOM varchar(60) NOT NULL, CTC_PRENOM varchar(40) NULL, CTC_ID_PRS int NULL);
    INSERT INTO dbo.CONTACT VALUES (1, 'Martin', 'Jeanne', 1), (2, 'Petit', 'Luc', NULL);
    CREATE TABLE dbo.COULEUR (COU_VALEUR varchar(3) NOT NULL PRIMARY KEY, COU_LIBELLE varchar(20) NOT NULL);
    INSERT INTO dbo.COULEUR VALUES ('R', 'Rouge'), ('V', 'Vert');
    CREATE TABLE dbo.FICHE (FCH_ID int NOT NULL PRIMARY KEY, FCH_CONTACT int NOT NULL, FCH_COULEUR varchar(3) NULL);
    INSERT INTO dbo.FICHE VALUES (1, 1, 'V'), (2, 2, 'r'), (3, 1, NULL);
    """);
await Executer(v3.Connexion, """
    CREATE TABLE fus.Personne (Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Personne PRIMARY KEY, IdV2 int NULL, TableV2 nvarchar(128) NULL, Nom nvarchar(60) NOT NULL, Prenom nvarchar(40) NULL);
    CREATE UNIQUE INDEX UX_Personne_IdV2 ON fus.Personne (TableV2, IdV2) WHERE IdV2 IS NOT NULL;
    CREATE TABLE fus.Societe (Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Societe PRIMARY KEY, IdV2 int NULL, Denomination nvarchar(60) NOT NULL);
    CREATE UNIQUE INDEX UX_Societe_IdV2 ON fus.Societe (IdV2) WHERE IdV2 IS NOT NULL;
    CREATE TABLE fus.Adresse (Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Adresse PRIMARY KEY, IdV2 int NULL, TableV2 nvarchar(128) NULL, Rue nvarchar(60) NOT NULL);
    CREATE UNIQUE INDEX UX_Adresse_IdV2 ON fus.Adresse (TableV2, IdV2) WHERE IdV2 IS NOT NULL;
    CREATE TABLE fus.Couleur (Code nvarchar(3) NOT NULL CONSTRAINT PK_Couleur PRIMARY KEY, Libelle nvarchar(20) NOT NULL);
    CREATE TABLE fus.Fiche (Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Fiche PRIMARY KEY, IdV2 int NULL, IdPersonne int NOT NULL CONSTRAINT FK_Fiche_Personne REFERENCES fus.Personne (Id),
        Couleur nvarchar(3) NULL CONSTRAINT FK_Fiche_Couleur REFERENCES fus.Couleur (Code));
    CREATE UNIQUE INDEX UX_Fiche_IdV2 ON fus.Fiche (IdV2) WHERE IdV2 IS NOT NULL;
    """);
// Une source faite de son origine : ses lignes et ses colonnes. Les contre-epreuves changent l'une ou l'autre.
static TableImport Tiree(string cible, OrigineV2 o, string ou, string? tableV2 = null) => new(cible,
    $"SELECT {o.ExpressionCle} AS IdV2, {string.Join(", ", o.Colonnes.Select(c => $"{c.V2} AS {c.V3}"))} FROM dbo.{o.Table} WHERE {ou}", $"SELECT COUNT(*) FROM dbo.{o.Table} WHERE {ou}")
    { Origine = o, TableV2 = tableV2 };
ColonneEcartee ancien = new("PRS_ANCIEN", "numero de l'ancien logiciel, lu par personne", "{0} LIKE 'AG-%'");
var physiques = new OrigineV2("PERSONNE", "PRS_ID", [new("PRS_ID", "Id"), new("PRS_NOM", "Nom"), new("PRS_PRENOM", "Prenom")])
    { Filtre = "PRS_TYPE <> 'M'", Ecartees = [new("PRS_TYPE = 'X'", "ligne vide, sans nom")], ColonnesEcartees = [new("PRS_TYPE", "dit par la table neuve", ColonneEcartee.Toutes), ancien] };
var morales = new OrigineV2("PERSONNE", "PRS_ID", [new("PRS_NOM", "Denomination")]) { Filtre = "PRS_TYPE = 'M'" };
var adresses = new OrigineV2("PERSONNE", "PRS_ID", [new("PRS_RUE", "Rue")]) { Filtre = "PRS_RUE IS NOT NULL", EstComplement = true };
var contacts = new OrigineV2("CONTACT", "CTC_ID", [new("CTC_NOM", "Nom"), new("CTC_PRENOM", "Prenom")])
{
    Reunions = [new Reunion("SELECT CTC_ID, CTC_ID_PRS FROM dbo.CONTACT WHERE CTC_ID_PRS IS NOT NULL", "le contact nomme sa personne (CTC_ID_PRS)") { TableV2Gardee = "PERSONNE" }],
    ColonnesEcartees = [new("CTC_ID_PRS", "devenu la reunion", ColonneEcartee.Toutes)],
};
TableImport Physiques(OrigineV2? o = null) => Tiree("fus.Personne", o ?? physiques, "PRS_TYPE = 'P'", "PERSONNE");
TableImport Morales(string type = "= 'M'", OrigineV2? o = null) => Tiree("fus.Societe", o ?? morales with { Filtre = "PRS_TYPE " + type }, "PRS_TYPE " + type);
TableImport Contacts(string ou = "CTC_ID_PRS IS NULL") => Tiree("fus.Personne", contacts, ou, "CONTACT") with { Lignes = "SELECT COUNT(*) FROM dbo.CONTACT WHERE CTC_ID_PRS IS NULL" };
var adressesPersonne = Tiree("fus.Adresse", adresses, "PRS_RUE IS NOT NULL", "PERSONNE");
var couleurs = new TableImport("fus.Couleur", "SELECT COU_VALEUR AS Code, COU_LIBELLE AS Libelle FROM dbo.COULEUR", "SELECT COUNT(*) FROM dbo.COULEUR")
    { Origine = new OrigineV2("COULEUR", "COU_VALEUR", [new("COU_LIBELLE", "Libelle")]) };
var fiches = Tiree("fus.Fiche", new OrigineV2("FICHE", "FCH_ID", [new("FCH_CONTACT", "IdPersonne"), new("FCH_COULEUR", "Couleur")]), "1 = 1") with
{
    Liens = [new LienImport("IdPersonne", "SELECT FCH_ID, FCH_CONTACT FROM dbo.FICHE") { TableV2Visee = "CONTACT" }, new LienImport("Couleur", "SELECT FCH_ID, FCH_COULEUR FROM dbo.FICHE")],
};
(code, sortie) = await Essai([new Domaine("fus", mesures, actes, dossiers, Physiques(), Morales(), adressesPersonne)], "--refaire");
Exiger(code == 0, $"J. une table V2 repartie entre fus.Personne, fus.Societe et fus.Adresse, une ligne et une colonne ecartees : code {code}");
if (code != 0) Console.WriteLine(sortie);
// Une source de plus (CONTACT) pour fus.Personne deja remplie, une liste de codes et une table qui la vise : donnees-dev les prend seules.
TableImport[] TouteFusion(TableImport? physique = null, TableImport? morale = null, TableImport? contact = null) =>
    [mesures, actes, dossiers, physique ?? Physiques(), morale ?? Morales(), adressesPersonne, contact ?? Contacts(), couleurs, fiches];
var ajout = await MoteurImport.ImporterAsync(new OptionsImport(v2.Connexion, v3.Connexion) { SeulementNouveaux = true, Regles = [new Domaine("fus", TouteFusion())] });
Exiger(ajout.Etat == "Fini" && ajout.Tables.Select(t => t.TableV3).Order(StringComparer.Ordinal).SequenceEqual(["fus.Couleur", "fus.Fiche", "fus.Personne (CONTACT)"]),
       $"J. une source de plus pour une table deja remplie est importee seule, avec les tables nouvelles ({ajout.Etat}, {ajout.Motif})");
async Task<string> Fusion() => await Texte(v3.Connexion, """
    SELECT CONCAT((SELECT STRING_AGG(CONCAT(Id, ':', TableV2, ':', IdV2, ':', Nom), ',') WITHIN GROUP (ORDER BY Id) FROM fus.Personne), '/',
                  (SELECT STRING_AGG(CONCAT(IdV2, ':', Denomination), ',') FROM fus.Societe), '/',
                  (SELECT STRING_AGG(CONCAT(f.IdV2, '>', p.Nom, ':', f.Couleur), ',') WITHIN GROUP (ORDER BY f.IdV2) FROM fus.Fiche f JOIN fus.Personne p ON p.Id = f.IdPersonne), '/',
                  (SELECT STRING_AGG(CONCAT(TableV2, ' ', IdV2, '>', TableV3, ' ', IdV3, ' ', Sort), ',') WITHIN GROUP (ORDER BY TableV2, IdV2) FROM imp.Correspondance WHERE TableV3 = N'fus.Personne'));
    """);
var fusion = await Fusion();
Exiger(fusion == "1:PERSONNE:1:Martin,3:PERSONNE:3:Durand,5:CONTACT:2:Petit/2:ACME SA/1>Martin:V,2>Petit:R,3>Martin:/CONTACT 1>fus.Personne 1 Reunie,CONTACT 2>fus.Personne 5 Reprise,PERSONNE 1>fus.Personne 1 Reprise,PERSONNE 3>fus.Personne 3 Reprise,PERSONNE 4>fus.Personne  Ecartee",
       "J. le contact 1 est reuni a la personne 1 et ses fiches la visent ; le contact 2 recoit un numero libre (5, apres les 4 de la V2) ; la ligne vide est ecartee, avec sa raison");
Console.WriteLine("      " + fusion);
(code, sortie) = await Essai([new Domaine("fus", TouteFusion())], "--controle-seul");
Exiger(code == 0, $"J. controle seul de la fusion : aucun ecart (code {code})");
if (code != 0) Console.WriteLine(sortie);
foreach (var (tables, attendu, nom) in new (TableImport[], string, string)[]
{
    (TouteFusion(contact: Contacts("CTC_ID_PRS IS NULL AND CTC_ID <> 2")), "fus.Personne (CONTACT) — lignes par IdV2 : 1 ligne(s) de CONTACT sans ligne V3 : IdV2 2", "ligne perdue dans une fusion"),
    (TouteFusion(contact: Contacts("1 = 1")), "fus.Personne (CONTACT) — lignes par IdV2 : 1 ligne(s) V3 sans ligne de CONTACT : IdV2 1", "ligne reunie, ecrite quand meme"),
    (TouteFusion(morale: Morales("= 'Z'")), "repartition PERSONNE : 1 ligne(s) de PERSONNE PERDUE(S), qu'aucune regle ne prend ni n'ecarte (fus.Personne (PERSONNE), fus.Societe) : IdV2 2", "ligne qu'aucune table neuve ne prend"),
    (TouteFusion(morale: Morales("IN ('M', 'P')")), "repartition PERSONNE : 2 ligne(s) de PERSONNE COMPTEE(S) DEUX FOIS", "lignes comptees deux fois"),
    (TouteFusion(physique: Physiques(physiques with { ColonnesEcartees = [physiques.ColonnesEcartees[0]] })), "colonne PRS_ANCIEN : PERSONNE.PRS_ANCIEN porte 1 valeur(s) et n'est ni reprise ni ecartee", "colonne laissee de cote"),
    (TouteFusion(physique: Physiques(physiques with { ColonnesEcartees = [physiques.ColonnesEcartees[0], ancien with { Prevues = null }] })), "PERSONNE.PRS_ANCIEN est ecartee (numero de l'ancien logiciel, lu par personne), mais elle porte 1 valeur(s) que la carte n'a pas prevues", "colonne ecartee, pleine dans ce greffe"),
})
{
    (code, sortie) = await Essai([new Domaine("fus", tables)], "--refaire");
    Exiger(code == 1 && sortie.Contains(attendu) && await Fusion() == fusion, $"J. contre-epreuve « {nom} » : ROUGE (code {code}, attendu 1), « {attendu} », rien n'est garde");
    if (!sortie.Contains(attendu)) Console.WriteLine(sortie);
    rouges.Add($"{nom} (code {code})");
}
(code, sortie) = await Essai([new Domaine("fus", TouteFusion(contact: Contacts() with { Origine = contacts with { Reunions = [contacts.Reunions[0] with { TableV2Gardee = "CONTACT" }] } }))], "--refaire");
Exiger(code == 2 && sortie.Contains("1 ligne(s) de CONTACT a reunir, 0 seulement a une ligne qui est dans fus.Personne (CONTACT)") && await Fusion() == fusion,
       $"J. une reunion a une ligne qui n'est pas dans la V3 : refusee, rien n'est garde (code {code})");
if (code != 2) Console.WriteLine(sortie);
(code, sortie) = await Essai([new Domaine("fus", TouteFusion(contact: Contacts() with { Source = "SELECT CTC_ID AS Id, CTC_ID AS IdV2, CTC_NOM AS Nom, CTC_PRENOM AS Prenom FROM dbo.CONTACT WHERE CTC_ID_PRS IS NULL",
    Origine = contacts with { Colonnes = [new("CTC_ID", "Id"), .. contacts.Colonnes] } }))], "--refaire");
Exiger(code == 2 && sortie.Contains("fus.Personne : PERSONNE et CONTACT y reprennent toutes deux leur identifiant V2"), $"J. deux sources qui gardent leur identifiant V2 dans la meme table : refusees (code {code})");

// Une table encore lue dans v2, dont une regle ne prend que le suivi : la regle le dit (EstEncoreEnV2). Sans la mention, ou une fois la table reprise, elle est refusee.
await Executer(v2.Connexion, "CREATE TABLE dbo.TOURNEE (TRN_ID int NOT NULL PRIMARY KEY, TRN_RUE varchar(60) NULL, TRN_NOM varchar(20) NULL); INSERT INTO dbo.TOURNEE VALUES (1, 'Rue du suivi', 'Nord'), (2, NULL, 'Sud');");
TableImport Tournee(bool encore) => Tiree("fus.Adresse", new OrigineV2("TOURNEE", "TRN_ID", [new("TRN_RUE", "Rue")]) { EstComplement = true, EstEncoreEnV2 = encore, Filtre = "TRN_RUE IS NOT NULL" }, "TRN_RUE IS NOT NULL", "TOURNEE");
var tourneeReprise = Tiree("fus.Societe", new OrigineV2("TOURNEE", "TRN_ID", [new("TRN_NOM", "Denomination")]), "1 = 1");
foreach (var (tables, attendu) in new (TableImport[], string)[]
{
    ([.. TouteFusion(), Tournee(false)], "2 ligne(s) de TOURNEE PERDUE(S), qu'aucune regle ne prend ni n'ecarte (aucune regle)"),
    ([.. TouteFusion().Where(t => t.Cible != "fus.Societe"), Tournee(true), tourneeReprise], "TOURNEE est dite encore lue dans v2, mais fus.Societe la reprend : retirer EstEncoreEnV2"),
})
{
    (code, sortie) = await Essai([new Domaine("fus", tables)], "--refaire");
    Exiger(code == 1 && sortie.Contains(attendu) && await Fusion() == fusion, $"J. une table encore lue dans v2 : ROUGE (code {code}, attendu 1), « {attendu} », rien n'est garde");
    if (!sortie.Contains(attendu)) Console.WriteLine(sortie);
}
var tournee = await MoteurImport.ImporterAsync(new OptionsImport(v2.Connexion, v3.Connexion) { SeulementNouveaux = true, Regles = [new Domaine("fus", [.. TouteFusion(), Tournee(true)])] });
(code, sortie) = await Essai([new Domaine("fus", [.. TouteFusion(), Tournee(true)])], "--controle-seul");
Exiger(tournee.Etat == "Fini" && code == 0 && await Texte(v3.Connexion, "SELECT CONCAT(IdV2, ':', Rue) FROM fus.Adresse WHERE TableV2 = N'TOURNEE'") == "1:Rue du suivi", $"J. la meme, dite encore lue dans v2 : le suivi seul est repris ({tournee.Etat}, {tournee.Motif} ; controle : code {code})");
if (code != 0) Console.WriteLine(sortie);
await Executer(v3.Connexion, "DELETE FROM fus.Adresse WHERE TableV2 = N'TOURNEE';");

// Un lien qui vise la personne OU le contact selon la ligne (LienImport.SelonLaLigne, Conversion.LUnOuLAutre) : deux tables V2, une seule table neuve. L'envoi 3 vise le
// contact reuni a la personne 1. Contre-epreuve : une ligne visee qui n'existe pas est nommee avec sa table.
await Executer(v2.Connexion, "CREATE TABLE dbo.ENVOI (ENV_ID int NOT NULL PRIMARY KEY, ENV_PERSONNE int NULL, ENV_CONTACT int NULL); INSERT INTO dbo.ENVOI VALUES (1, 3, NULL), (2, NULL, 2), (3, NULL, 1);");
await Executer(v3.Connexion, """
    CREATE TABLE fus.Envoi (Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Envoi PRIMARY KEY, IdV2 int NULL, IdPersonne int NOT NULL CONSTRAINT FK_Envoi_Personne REFERENCES fus.Personne (Id));
    CREATE UNIQUE INDEX UX_Envoi_IdV2 ON fus.Envoi (IdV2) WHERE IdV2 IS NOT NULL;
    CREATE INDEX IX_Envoi_IdPersonne ON fus.Envoi (IdPersonne);
    """);
var quiRecoit = Conversion.LUnOuLAutre(("PERSONNE", "ENV_PERSONNE"), ("CONTACT", "ENV_CONTACT"));
var envois = new TableImport("fus.Envoi", $"SELECT ENV_ID AS IdV2, {quiRecoit.Sql("ENV_PERSONNE")} AS IdPersonne FROM dbo.ENVOI", "SELECT COUNT(*) FROM dbo.ENVOI")
{
    Origine = new OrigineV2("ENVOI", "ENV_ID", [new("ENV_PERSONNE", "IdPersonne", quiRecoit)]) { ColonnesEcartees = [new("ENV_CONTACT", "reprise dans IdPersonne", ColonneEcartee.Toutes)] },
    Liens = [new LienImport("IdPersonne", $"SELECT ENV_ID, {quiRecoit.Sql("ENV_PERSONNE")} FROM dbo.ENVOI") { TableV2Visee = LienImport.SelonLaLigne }],
};
var selon = await MoteurImport.ImporterAsync(new OptionsImport(v2.Connexion, v3.Connexion) { SeulementNouveaux = true, Regles = [new Domaine("fus", [.. TouteFusion(), envois])] });
(code, sortie) = await Essai([new Domaine("fus", [.. TouteFusion(), envois])], "--controle-seul");
var recus = await Texte(v3.Connexion, "SELECT STRING_AGG(CONCAT(e.IdV2, '>', p.Nom), ',') WITHIN GROUP (ORDER BY e.IdV2) FROM fus.Envoi AS e JOIN fus.Personne AS p ON p.Id = e.IdPersonne;");
Exiger(selon.Etat == "Fini" && code == 0 && recus == "1>Durand,2>Petit,3>Martin", $"J. un lien dont la table V2 change d'une ligne a l'autre : chaque ligne vise la sienne ({recus} ; {selon.Etat}, {selon.Motif} ; controle : code {code})");
if (code != 0) Console.WriteLine(sortie);
await Executer(v2.Connexion, "INSERT INTO dbo.ENVOI VALUES (4, 9, NULL);");
(code, sortie) = await Essai([new Domaine("fus", [.. TouteFusion(), envois])], "--refaire");
Exiger(code == 1 && sortie.Contains("aucune ligne de fus.Personne n'a l'IdV2 PERSONNE|9"), $"J. contre-epreuve « une personne visee qui n'existe pas » : ROUGE (code {code}), nommee avec sa table");
if (code != 1) Console.WriteLine(sortie);
await Executer(v3.Connexion, "DROP TABLE fus.Envoi; DELETE FROM imp.Correspondance WHERE TableV3 = N'fus.Envoi';");
await Executer(v2.Connexion, "DROP TABLE dbo.ENVOI;");

// Des identifiants neufs suivent les numeros de la V2, meme quand elle rend ses lignes dans un autre ordre (ici rangees par nom).
await Executer(v2.Connexion, "CREATE TABLE dbo.RANGEE (RNG_ID int NOT NULL PRIMARY KEY NONCLUSTERED, RNG_NOM varchar(20) NOT NULL); CREATE CLUSTERED INDEX IX_RANGEE ON dbo.RANGEE (RNG_NOM); INSERT INTO dbo.RANGEE VALUES (1, 'Zoe'), (2, 'Marc'), (3, 'Abel');");
await Executer(v3.Connexion, "CREATE TABLE fus.Rangee (Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Rangee PRIMARY KEY, IdV2 int NULL, Nom nvarchar(20) NOT NULL); CREATE UNIQUE INDEX UX_Rangee_IdV2 ON fus.Rangee (IdV2) WHERE IdV2 IS NOT NULL;");
var rangee = await MoteurImport.ImporterAsync(new OptionsImport(v2.Connexion, v3.Connexion) { SeulementNouveaux = true, Regles = [new Domaine("fus", [.. TouteFusion(), Tiree("fus.Rangee", new OrigineV2("RANGEE", "RNG_ID", [new("RNG_NOM", "Nom")]), "1 = 1")])] });
var ranges = await Texte(v3.Connexion, "SELECT STRING_AGG(Nom, ',') WITHIN GROUP (ORDER BY Id) FROM fus.Rangee;");
Exiger(rangee.Etat == "Fini" && ranges == "Zoe,Marc,Abel", $"J. des identifiants neufs dans l'ordre des numeros de la V2 ({ranges} ; {rangee.Etat}, {rangee.Motif})");
await Executer(v3.Connexion, "DROP TABLE fus.Rangee; DELETE FROM imp.Correspondance WHERE TableV3 = N'fus.Rangee';");
await Executer(v2.Connexion, "DROP TABLE dbo.RANGEE;");

// Une ligne refusee (valeur en double) par une table qui garde les numeros de la V2 : la table suivante, qui les garde aussi, ecrit sa bonne ligne
// quel que soit l'ordre des deux (IDENTITY_INSERT restait ouvert sur la premiere, et toutes ses lignes etaient refusees, lot 33).
await Executer(v2.Connexion, "CREATE TABLE dbo.GARDEE (GAR_ID int NOT NULL PRIMARY KEY, GAR_NOM varchar(20) NOT NULL); INSERT INTO dbo.GARDEE VALUES (7, 'Meme'), (8, 'Meme');");
await Executer(v3.Connexion, """
    CREATE TABLE fus.GardeeUn (Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_GardeeUn PRIMARY KEY, IdV2 int NULL, Nom nvarchar(20) NOT NULL CONSTRAINT UX_GardeeUn_Nom UNIQUE);
    CREATE UNIQUE INDEX UX_GardeeUn_IdV2 ON fus.GardeeUn (IdV2) WHERE IdV2 IS NOT NULL;
    CREATE TABLE fus.GardeeDeux (Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_GardeeDeux PRIMARY KEY, IdV2 int NULL, Nom nvarchar(20) NOT NULL CONSTRAINT UX_GardeeDeux_Nom UNIQUE);
    CREATE UNIQUE INDEX UX_GardeeDeux_IdV2 ON fus.GardeeDeux (IdV2) WHERE IdV2 IS NOT NULL;
    """);
TableImport Gardee(string table) => Tiree(table, new OrigineV2("GARDEE", "GAR_ID", [new("GAR_ID", "Id"), new("GAR_NOM", "Nom")]), "1 = 1");
var gardees = await MoteurImport.ImporterAsync(new OptionsImport(v2.Connexion, v3.Connexion) { SeulementNouveaux = true, Regles = [new Domaine("fus", [.. TouteFusion(), Gardee("fus.GardeeUn"), Gardee("fus.GardeeDeux")])] });
Exiger(gardees.Etat == "Ecart" && gardees.Rejets.Count == 2, $"J. une ligne refusee d'une table aux numeros gardes : la table suivante ecrit sa bonne ligne, un seul refus par table ({gardees.Etat}, {gardees.Motif} ; {string.Join(" ; ", gardees.Rejets.Select(x => $"{x.TableV3} {x.IdV2} : {x.Motif}"))})");
await Executer(v3.Connexion, "DROP TABLE fus.GardeeUn, fus.GardeeDeux; DELETE FROM imp.Correspondance WHERE TableV3 LIKE N'fus.Gardee%';");
await Executer(v2.Connexion, "DROP TABLE dbo.GARDEE;");

// --- K. Une liste de codes, et les gardes de la carte -------------------------------------------------------------------------------------------
Exiger(await Texte(v3.Connexion, "SELECT STRING_AGG(CONCAT(Code, '=', Libelle), ',') WITHIN GROUP (ORDER BY Code) FROM fus.Couleur;") == "R=Rouge,V=Vert"
       && await Valeur(v3.Connexion, "SELECT COUNT(*) FROM imp.Correspondance WHERE TableV3 = N'fus.Couleur';") is 0,
       "K. une liste de codes (cle Code, sans Id ni IdV2) : importee et visee par son code ; le code « r » d'une fiche rejoint « R » comme SQL Server le joint");
await Executer(v3.Connexion, "UPDATE fus.Couleur SET Libelle = N'Vert ' WHERE Code = N'V';");
(code, sortie) = await Essai([new Domaine("fus", TouteFusion())], "--controle-seul");
Exiger(code == 1 && sortie.Contains("fus.Couleur — valeurs Libelle : COULEUR.COU_LIBELLE : 1 ligne(s) differente(s) sur 1 comparee(s) : IdV2 V : V2 « Vert », V3 « Vert  »"),
       $"K. un libelle altere dans une liste de codes (cle en texte) : ROUGE (code {code}), la ligne est citee par son code");
Montrer(sortie, "fus.Couleur — valeurs");
await Executer(v3.Connexion, "UPDATE fus.Couleur SET Libelle = N'Vert' WHERE Code = N'V';");
foreach (var (table, motif, nom) in new[]
{
    (couleurs with { Origine = null }, "fus.Couleur sans origine V2 (TableImport.Origine) : ses valeurs ne seraient pas controlees", "sans origine"),
    (couleurs with { Origine = couleurs.Origine! with { Colonnes = [] } }, "la source ecrit « Libelle », que la carte ne nomme pas", "colonne ecrite, absente de la carte"),
    (couleurs with { Origine = couleurs.Origine! with { Colonnes = [new("COU_LIBELE", "Libelle")] } }, "la carte nomme COULEUR.COU_LIBELE, absente de la base V2", "colonne V2 inconnue"),
    (couleurs with { Origine = couleurs.Origine! with { Colonnes = [new("COU_LIBELLE", "Libelle"), new("COU_LIBELLE", "Abrege")] } }, "la carte remplit la colonne « Abrege », absente de fus.Couleur", "colonne V3 inconnue"),
})
{
    (code, sortie) = await Essai([new Domaine("fus", table)], "--refaire");
    Exiger(code == 2 && sortie.Contains(motif) && await Fusion() == fusion, $"K. carte « {nom} » : refusee avant toute ecriture (code {code})");
    if (!sortie.Contains(motif)) Console.WriteLine(sortie);
}

// --- L. Les codes hors liste, et le compteur d'une table deja importee ------------------------------------------------------------------------
// Quatre affaires portent un code : deux de la liste (« A », et « b » pour « B »), deux un code absent (« ZZ » suivi d'un blanc, « zz ») ; la cinquieme n'en a pas ; la
// sixieme, ecartee, porte « Q », qui n'est donc pas a ajouter. « K » n'est porte par personne, mais le programme l'ecrit : la carte le dit. L'affaire
// 7 a ete supprimee de la V2 : son numero ne se redonne pas.
await Executer(v2.Connexion, """
    CREATE TABLE dbo.NATURE (NAT_VALEUR varchar(3) NOT NULL PRIMARY KEY, NAT_LIBELLE varchar(20) NOT NULL);
    INSERT INTO dbo.NATURE VALUES ('A', 'Avis'), ('B', 'Bilan');
    CREATE TABLE dbo.AFFAIRE (AFF_ID int IDENTITY(1, 1) NOT NULL PRIMARY KEY, AFF_NATURE varchar(3) NULL, AFF_TYPE char(1) NOT NULL);
    INSERT INTO dbo.AFFAIRE VALUES ('A', 'N'), ('b', 'N'), ('ZZ ', 'N'), ('zz', 'N'), (NULL, 'N'), ('Q', 'X'), ('A', 'N');
    DELETE FROM dbo.AFFAIRE WHERE AFF_ID = 7;
    CREATE TABLE dbo.SUITE (SUI_ID int NOT NULL PRIMARY KEY, SUI_AFFAIRE int NOT NULL);
    INSERT INTO dbo.SUITE VALUES (1, 3);
    """);
await Executer(v3.Connexion, "CREATE SCHEMA lis;");
await Executer(v3.Connexion, """
    CREATE TABLE lis.Nature (Code nvarchar(3) NOT NULL CONSTRAINT PK_Nature PRIMARY KEY, Libelle nvarchar(200) NULL, EstActif bit NOT NULL CONSTRAINT DF_Nature_EstActif DEFAULT 1);
    CREATE TABLE lis.Affaire (Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Affaire PRIMARY KEY, IdV2 int NULL, Nature nvarchar(3) NULL CONSTRAINT FK_Affaire_Nature REFERENCES lis.Nature (Code));
    CREATE UNIQUE INDEX UX_Affaire_IdV2 ON lis.Affaire (IdV2) WHERE IdV2 IS NOT NULL;
    CREATE TABLE lis.Suite (Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Suite PRIMARY KEY, IdV2 int NULL, IdAffaire int NOT NULL CONSTRAINT FK_Suite_Affaire REFERENCES lis.Affaire (Id));
    CREATE UNIQUE INDEX UX_Suite_IdV2 ON lis.Suite (IdV2) WHERE IdV2 IS NOT NULL;
    """);
TableImport Natures(CodesHorsListe? horsListe) => new("lis.Nature", "SELECT NAT_VALEUR AS Code, NAT_LIBELLE AS Libelle FROM dbo.NATURE", "SELECT COUNT(*) FROM dbo.NATURE")
    { Origine = new OrigineV2("NATURE", "NAT_VALEUR", [new("NAT_LIBELLE", "Libelle")]) { HorsListe = horsListe } };
var portees = new CodesHorsListe([new CodePorte("AFFAIRE", "AFF_NATURE", "p.AFF_TYPE <> 'X'")])
    { Connus = [new CodeConnu("K", "Clos", "ecrit par le programme"), new CodeConnu("A", "Un autre libelle", "deja dans la liste")] };
var affaires = Tiree("lis.Affaire", new OrigineV2("AFFAIRE", "AFF_ID", [new("AFF_ID", "Id"), new("AFF_NATURE", "Nature")])
    { Ecartees = [new("AFF_TYPE = 'X'", "affaire d'essai")], ColonnesEcartees = [new("AFF_TYPE", "dit par le filtre", ColonneEcartee.Toutes)] }, "AFF_TYPE <> 'X'") with
    { Liens = [new LienImport("Nature", "SELECT AFF_ID, AFF_NATURE FROM dbo.AFFAIRE WHERE AFF_TYPE <> 'X'")] };
async Task<string> Listes() => await Texte(v3.Connexion, """
    SELECT CONCAT((SELECT STRING_AGG(CONCAT(Code, '=', Libelle, ':', EstActif), ',') WITHIN GROUP (ORDER BY Code) FROM lis.Nature), ' / ',
                  (SELECT STRING_AGG(CONCAT(Id, ':', Nature), ',') WITHIN GROUP (ORDER BY Id) FROM lis.Affaire));
    """);
(code, sortie) = await Essai([new Domaine("lis", Natures(portees), affaires)]);
var listes = await Listes();
Exiger(code == 0 && listes == "A=Avis:1,B=Bilan:1,K=Clos:1,ZZ=ZZ:0 / 1:A,2:B,3:ZZ,4:ZZ,5:",
       $"L. un code porte et absent de sa liste y entre, inactif, une seule fois malgre sa casse et son blanc de fin ; un code que le programme ecrit y entre, actif ; un code deja la garde son libelle ; celui d'une ligne ecartee n'entre pas (code {code}, {listes})");
if (code != 0) Console.WriteLine(sortie);
Exiger(sortie.Contains("lis.Nature : « ZZ » ajoute (inactif) : porte par 2 ligne(s) de AFFAIRE.AFF_NATURE, absent de NATURE") && sortie.Contains("« K » ajoute (actif) : ecrit par le programme"),
       "L. chaque code ajoute est dit au journal, avec sa raison");
(code, sortie) = await Essai([new Domaine("lis", Natures(null), affaires)], "--refaire");
Exiger(code == 1 && sortie.Contains("lis.Affaire — lignes") && await Listes() == listes, $"L. contre-epreuve « code hors liste non declare » : ROUGE (code {code}, attendu 1), l'ecart nomme lis.Affaire, rien n'est garde");
if (code != 1) Console.WriteLine(sortie);
rouges.Add($"code hors liste non declare (code {code})");
await Executer(v3.Connexion, "UPDATE lis.Nature SET Code = N'K ' WHERE Code = N'K';");
(code, sortie) = await Essai([new Domaine("lis", Natures(portees), affaires)], "--controle-seul");
Exiger(code == 0, $"L. un code ajoute avec un blanc de fin (chambre « Mise » de RIG_DEV) est le meme code pour une cle etrangere : aucun ecart (code {code})");
if (code != 0) Console.WriteLine(sortie);
await Executer(v3.Connexion, "DELETE FROM lis.Nature WHERE Code = N'K';");
(code, sortie) = await Essai([new Domaine("lis", Natures(portees), affaires)], "--controle-seul");
Exiger(code == 1 && sortie.Contains("lis.Nature — codes hors liste"), $"L. contre-epreuve « code ajoute retire de la V3 » : ROUGE au controle seul (code {code}, attendu 1)");
Montrer(sortie, "lis.Nature — codes");
await Executer(v3.Connexion, "INSERT INTO lis.Nature (Code, Libelle, EstActif) VALUES (N'K', N'Clos', 1);");
// Une base deja importee, dont une migration a refait la table : son compteur repart du plus grand numero EN PLACE (5), sans l'affaire 7 de la V2.
// Le prochain passage de donnees-dev (ici avec une table nouvelle) le releve ; les affaires ne bougent pas.
async Task<int> Prochain() => Convert.ToInt32(await Valeur(v3.Connexion, "SELECT IDENT_CURRENT(N'lis.Affaire') + 1;"), System.Globalization.CultureInfo.InvariantCulture);
await Executer(v3.Connexion, "DBCC CHECKIDENT (N'lis.Affaire', RESEED, 5) WITH NO_INFOMSGS;");
var suites = Tiree("lis.Suite", new OrigineV2("SUITE", "SUI_ID", [new("SUI_AFFAIRE", "IdAffaire")]), "1 = 1") with { Liens = [new LienImport("IdAffaire", "SELECT SUI_ID, SUI_AFFAIRE FROM dbo.SUITE")] };
var releve = await MoteurImport.ImporterAsync(new OptionsImport(v2.Connexion, v3.Connexion) { SeulementNouveaux = true, Regles = [new Domaine("lis", Natures(portees), affaires, suites)] });
Exiger(releve.Etat == "Fini" && releve.Tables.Select(t => t.TableV3).SequenceEqual(["lis.Suite"]) && await Prochain() == 8 && await Listes() == listes,
       $"L. le compteur d'une table deja importee est releve apres le dernier numero de la V2, sa ligne supprimee comprise ({releve.Etat}, {releve.Motif} ; prochain numero {await Prochain()}, attendu 8)");

// --- M. Une liste deja importee que vise une table nouvelle, et une conversion qui lit une autre table (lot 17) ------------------------------------
// TEINTE est importee la premiere ; LIEU arrive un lot plus tard et porte « OCR », que la liste n'a pas. La suite d'un lieu est rangee a part (SUITE) :
// remise dans le lieu quand il n'en a qu'une, laissee a l'ecart (et dite) quand il en a deux differentes.
await Executer(v2.Connexion, """
    CREATE TABLE dbo.TEINTE (TEI_VALEUR varchar(3) NOT NULL PRIMARY KEY, TEI_LIBELLE varchar(20) NOT NULL);
    INSERT INTO dbo.TEINTE VALUES ('BLE', 'Bleu');
    CREATE TABLE dbo.LIEU (LIE_ID int NOT NULL PRIMARY KEY, LIE_SUITE varchar(20) NULL, LIE_TEINTE varchar(3) NULL);
    INSERT INTO dbo.LIEU VALUES (1, 'deja la', 'BLE'), (2, NULL, 'OCR'), (3, '', NULL), (4, NULL, NULL);
    CREATE TABLE dbo.SUITE_A_PART (SUI_ID int NOT NULL PRIMARY KEY, SUI_LIEU int NOT NULL, SUI_TEXTE varchar(20) NOT NULL);
    INSERT INTO dbo.SUITE_A_PART VALUES (1, 1, 'autre'), (2, 2, 'batiment B'), (3, 3, 'BP 12'), (4, 3, 'BP 12');
    """);
await Executer(v3.Connexion, "CREATE SCHEMA cpl;");
await Executer(v3.Connexion, """
    CREATE TABLE cpl.Teinte (Code nvarchar(3) NOT NULL CONSTRAINT PK_Teinte PRIMARY KEY, Libelle nvarchar(200) NULL, EstActif bit NOT NULL CONSTRAINT DF_Teinte_EstActif DEFAULT 1);
    CREATE TABLE cpl.Lieu (Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Lieu PRIMARY KEY, IdV2 int NULL, Suite nvarchar(20) NULL,
        Teinte nvarchar(3) NULL CONSTRAINT FK_Lieu_Teinte REFERENCES cpl.Teinte (Code));
    CREATE UNIQUE INDEX UX_Lieu_IdV2 ON cpl.Lieu (IdV2) WHERE IdV2 IS NOT NULL;
    """);
TableImport Teintes(CodesHorsListe? horsListe = null) => new("cpl.Teinte", "SELECT TEI_VALEUR AS Code, TEI_LIBELLE AS Libelle FROM dbo.TEINTE", "SELECT COUNT(*) FROM dbo.TEINTE")
    { Origine = new OrigineV2("TEINTE", "TEI_VALEUR", [new("TEI_LIBELLE", "Libelle")]) { HorsListe = horsListe } };
var origineLieu = new OrigineV2("LIEU", "LIE_ID",
[
    new("LIE_SUITE", "Suite", new Conversion("completee par la suite rangee a part", "COALESCE(NULLIF({0}, ''), s.Texte)") { Vides = "{0} = ''" }), new("LIE_TEINTE", "Teinte"),
]) { Jointure = "LEFT JOIN (SELECT SUI_LIEU, CASE WHEN COUNT(DISTINCT SUI_TEXTE) = 1 THEN MIN(SUI_TEXTE) END AS Texte FROM dbo.SUITE_A_PART GROUP BY SUI_LIEU) AS s ON s.SUI_LIEU = LIE_ID" };
TableImport Lieux(string suite = "COALESCE(NULLIF(LIE_SUITE, ''), s.Texte)") => new("cpl.Lieu", $"SELECT LIE_ID AS IdV2, {suite} AS Suite, LIE_TEINTE AS Teinte FROM {origineLieu.De}", "SELECT COUNT(*) FROM dbo.LIEU")
    { Origine = origineLieu, Liens = [new LienImport("Teinte", "SELECT LIE_ID, LIE_TEINTE FROM dbo.LIEU")] };
var teintesPortees = new CodesHorsListe([new CodePorte("LIEU", "LIE_TEINTE")]);
(code, sortie) = await Essai([new Domaine("cpl", Teintes())]);
Exiger(code == 0, $"M. la liste seule, importee la premiere : code {code}");
async Task<string> Lieu() => await Texte(v3.Connexion, """
    SELECT CONCAT((SELECT STRING_AGG(CONCAT(Code, ':', CONVERT(int, EstActif)), ',') WITHIN GROUP (ORDER BY Code) FROM cpl.Teinte), ' / ',
                  (SELECT STRING_AGG(CONCAT(IdV2, ':', ISNULL(Suite, '-'), ':', ISNULL(Teinte, '-')), ',') WITHIN GROUP (ORDER BY IdV2) FROM cpl.Lieu));
    """);
var lieux = await MoteurImport.ImporterAsync(new OptionsImport(v2.Connexion, v3.Connexion) { SeulementNouveaux = true, Regles = [new Domaine("cpl", Teintes(teintesPortees), Lieux())] });
const string LieuxAttendus = "BLE:1,OCR:0 / 1:deja la:BLE,2:batiment B:OCR,3:BP 12:-,4:-:-";
Exiger(lieux.Etat == "Fini" && lieux.Tables.Select(t => t.TableV3).SequenceEqual(["cpl.Lieu"]) && await Lieu() == LieuxAttendus,
       $"M. la table nouvelle seule est importee ; la liste deja la recoit « OCR », inactif ; la suite a part complete le lieu qui n'en a pas ({lieux.Etat}, {lieux.Motif} : {await Lieu()})");
(code, sortie) = await Essai([new Domaine("cpl", Teintes(teintesPortees), Lieux())], "--controle-seul");
Exiger(code == 0, $"M. controle seul : aucun ecart, le code ajoute apres coup et la jointure compris (code {code})");
if (code != 0) Console.WriteLine(sortie);
(code, sortie) = await Essai([new Domaine("cpl", Teintes(teintesPortees), Lieux("NULLIF(LIE_SUITE, '')"))], "--refaire");
Exiger(code == 1 && sortie.Contains("cpl.Lieu — valeurs Suite") && await Lieu() == LieuxAttendus, $"M. contre-epreuve « suite a part perdue » : ROUGE (code {code}, attendu 1), rien n'est garde");
if (code != 1) Console.WriteLine(sortie);
rouges.Add($"suite a part perdue (code {code})");

// --- N. Un import coupe en route ----------------------------------------------------------------------------------------------------------------
// Ctrl+C pendant l'import : le journal reste « EnCours », l'instantane reste sur le serveur. Un instantane d'un autre usage (la comparaison de nuit)
// n'est pas au journal : il n'est pas touche.
var coupe = await Instantane.CreerAsync(v2.Connexion, default, "import");
var autreUsage = await Instantane.CreerAsync(v2.Connexion, default, "autre");
await Executer(v3.Connexion, $"INSERT INTO imp.Import (Mode, BaseV2, ServeurV2, Domaines, EstRefait, Lanceur, Etat, Instantane, InstantaneLe) VALUES (N'Import', N'{v2.Nom}', N'essai', N'ess', 0, N'essai', N'EnCours', N'{coupe.Nom}', SYSDATETIME());");
var suivi = new List<string>();
var apresCoupure = await MoteurImport.ImporterAsync(new OptionsImport(v2.Connexion, v3.Connexion) { SeulementNouveaux = true, Regles = [new DomaineEssai()], Suivre = suivi.Add });
async Task<bool> Reste(string nom) => await Valeur(v2.Connexion, $"SELECT COUNT(*) FROM sys.databases WHERE name = N'{nom}';") is 1;
var (resteCoupe, resteAutre, etatCoupe) = (await Reste(coupe.Nom), await Reste(autreUsage.Nom), await Texte(v3.Connexion, $"SELECT Etat FROM imp.Import WHERE Instantane = N'{coupe.Nom}';"));
Exiger(apresCoupure.Etat == "Fini" && !resteCoupe && resteAutre && etatCoupe == "Interrompu",
       $"N. l'instantane d'un import coupe est supprime par le passage suivant, celui d'un autre usage reste ({apresCoupure.Etat}, {apresCoupure.Motif} ; reste {resteCoupe}, autre {resteAutre}, import {etatCoupe} ; {string.Join(" ; ", suivi)})");
await coupe.DisposeAsync();
await autreUsage.DisposeAsync();

// --- O. Les adresses qu'une fiche vise ------------------------------------------------------------------------------------------------------------
// Le texte SQL est celui de la regle ; les tables qu'il lit sont creees d'apres lui. Chaque table vise les adresses 1 a 5 ; la premiere aussi la 7, deux
// fois ; la 6 n'est visee par personne.
var regleAdresses = new ReglesPersonnes().Tables.Single(t => t.Cible == "rcs.Adresse");
var visent = Regex.Matches(regleAdresses.Source, @"FROM dbo\.(\w+) AS v WHERE v\.(\w+)").Select(m => (Table: m.Groups[1].Value, Colonnes: new[] { m.Groups[2].Value }))
    .Concat(Regex.Matches(regleAdresses.Source, @"SELECT (\w+) AS Adr, (\w+) AS Ss FROM dbo\.(\w+) WHERE").Select(m => (Table: m.Groups[3].Value, Colonnes: new[] { m.Groups[1].Value, m.Groups[2].Value })))
    .GroupBy(x => x.Table, StringComparer.OrdinalIgnoreCase).Select(g => (Table: g.Key, Colonnes: g.SelectMany(x => x.Colonnes).Distinct(StringComparer.OrdinalIgnoreCase).ToList())).ToList();
await using var v2Adresses = await BaseJetable.CreerAsync("ImportCheckAdresses");
await Executer(v2Adresses.Connexion, $"""
    CREATE TABLE dbo.ADRESSE_BASE (ADRBS_ID_ADRBS int NOT NULL PRIMARY KEY, {string.Join(", ", regleAdresses.Origine!.Colonnes.Select(c => c.V2).Where(c => c.Length > 0 && c != "ADRBS_ID_ADRBS").Distinct().Select(c => $"{c} varchar(60) NULL"))});
    INSERT INTO dbo.ADRESSE_BASE (ADRBS_ID_ADRBS, ADRBS_NOM_VOIE) SELECT value, CONCAT('voie ', value) FROM GENERATE_SERIES(1, 7);
    CREATE TABLE dbo.SOUS_ADRESSE_X (SSADR_ID_SSADR int NOT NULL PRIMARY KEY, SSADR_SUITE_ADRESSE varchar(60) NULL, SSADR_BOITE_POSTALE varchar(60) NULL, SSADR_CEDEX varchar(60) NULL);
    {string.Join("\n", visent.Select(t => $"CREATE TABLE dbo.{t.Table} ({string.Join(", ", t.Colonnes.Select(c => $"{c} int NULL"))}); INSERT INTO dbo.{t.Table} ({t.Colonnes[0]}) VALUES (1), (2), (3), (4), (5), (NULL);"))}
    INSERT INTO dbo.{visent[0].Table} ({visent[0].Colonnes[0]}) VALUES (7), (7);
    """);
// La table que le moteur pose avant de lire une regle qui choisit une ligne (EnPlace) : ici vide, comme au premier import.
const string SansRienEnPlace = "CREATE TABLE #EnPlace (TableV3 nvarchar(128), TableV2 nvarchar(128), IdV2 nvarchar(400));\n";
var reprises = await Texte(v2Adresses.Connexion, $"{SansRienEnPlace}SELECT STRING_AGG(CAST(a.IdV2 AS varchar(9)), ',') WITHIN GROUP (ORDER BY a.IdV2) FROM ({regleAdresses.Source}) AS a;");
var comptees = await Texte(v2Adresses.Connexion, SansRienEnPlace + regleAdresses.Lignes);
Exiger(visent.Count > 60 && reprises == "1,2,3,4,5,7" && comptees == "6",
       $"O. seules les adresses qu'une des {visent.Count} tables vise sont reprises, une fois chacune (IdV2 {reprises}, attendu 1,2,3,4,5,7 ; {comptees} comptees)");

// --- P. Un texte plus long que la borne du controle ---------------------------------------------------------------------------------------------
await Executer(v2.Connexion, "CREATE TABLE dbo.TEXTE_LONG (TXT_ID int NOT NULL PRIMARY KEY, TXT_CORPS varchar(max) NULL); INSERT INTO dbo.TEXTE_LONG VALUES (1, 'court'), (2, REPLICATE(CAST('a' AS varchar(max)), 5000));");
await Executer(v3.Connexion, "CREATE SCHEMA txt;");
await Executer(v3.Connexion, "CREATE TABLE txt.Limite (Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Limite PRIMARY KEY, IdV2 int NULL, Corps nvarchar(4000) NULL); CREATE UNIQUE INDEX UX_Limite_IdV2 ON txt.Limite (IdV2) WHERE IdV2 IS NOT NULL;");
await Executer(v3.Connexion, "CREATE TABLE txt.Courte (Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Courte PRIMARY KEY, IdV2 int NULL, Corps nvarchar(3999) NULL); CREATE UNIQUE INDEX UX_Courte_IdV2 ON txt.Courte (IdV2) WHERE IdV2 IS NOT NULL;");
foreach (var (table, largeur) in new[] { ("Limite", 4000), ("Courte", 3999) })
{
    (code, sortie) = await Essai([new Domaine("txt", new TableImport($"txt.{table}", $"SELECT TXT_ID AS IdV2, LEFT(TXT_CORPS, {largeur}) AS Corps FROM dbo.TEXTE_LONG", "SELECT COUNT(*) FROM dbo.TEXTE_LONG")
        { Origine = new OrigineV2("TEXTE_LONG", "TXT_ID", [new("TXT_CORPS", "Corps")]) })]);
    Exiger(code == 1 && sortie.Contains($"txt.{table} — valeurs Corps") && sortie.Contains("IdV2 2"), $"P. contre-epreuve « 5 000 caracteres coupes a {largeur} » : ROUGE (code {code}, attendu 1)");
    if (code != 1) Console.WriteLine(sortie);
    rouges.Add($"texte long coupe a {largeur} (code {code})");
}

// --- Q. Une base de dev elargie apres son import -------------------------------------------------------------------------------------------------
// La forme du registre (ReglesPersonnes) : deux fiches au meme SIREN sont une personne, l'adresse que rien ne vise est ecartee. Une fiche ajoutee (5) est
// plus ancienne que celle deja importee (10) : choisie parmi toutes, elle prendrait le SIREN de la personne en place.
await Executer(v2.Connexion, """
    CREATE TABLE dbo.PAYSX (PAX_CODE varchar(3) NOT NULL PRIMARY KEY, PAX_NOM varchar(20) NOT NULL);
    INSERT INTO dbo.PAYSX VALUES ('BEL', 'Belgique'), ('FRA', 'France');
    CREATE TABLE dbo.LIEUX (LX_ID int IDENTITY(1, 1) NOT NULL PRIMARY KEY, LX_VOIE varchar(40) NOT NULL, LX_PAYS varchar(3) NULL);
    INSERT INTO dbo.LIEUX VALUES ('voie 1', 'FRA'), ('voie 2', 'BEL'), ('voie 3', NULL);
    CREATE TABLE dbo.FICHEX (FX_ID int NOT NULL PRIMARY KEY, FX_SIREN varchar(9) NULL, FX_NOM varchar(20) NOT NULL, FX_LIEU int NULL);
    INSERT INTO dbo.FICHEX VALUES (10, 'S1', 'Alpha', 1), (11, 'S3', 'Beta', 2);
    CREATE TABLE dbo.DOSX (DX_ID int NOT NULL PRIMARY KEY, DX_FICHE int NOT NULL, DX_MONTANT money NOT NULL);
    """);
await Executer(v3.Connexion, "CREATE SCHEMA cop;");
await Executer(v3.Connexion, """
    CREATE TABLE cop.Pays (Code nvarchar(3) NOT NULL CONSTRAINT PK_Pays_cop PRIMARY KEY, Nom nvarchar(200) NULL, EstActif bit NOT NULL CONSTRAINT DF_Pays_cop DEFAULT 1);
    CREATE TABLE cop.Lieu (Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Lieu_cop PRIMARY KEY, IdV2 int NULL, Voie nvarchar(40) NOT NULL, Pays nvarchar(3) NULL CONSTRAINT FK_Lieu_Pays REFERENCES cop.Pays (Code));
    CREATE UNIQUE INDEX UX_Lieu_IdV2 ON cop.Lieu (IdV2) WHERE IdV2 IS NOT NULL;
    CREATE TABLE cop.Personne (Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Personne_cop PRIMARY KEY, IdV2 int NULL, Siren nvarchar(9) NULL);
    CREATE UNIQUE INDEX UX_Personne_IdV2 ON cop.Personne (IdV2) WHERE IdV2 IS NOT NULL;
    CREATE UNIQUE INDEX UX_Personne_Siren ON cop.Personne (Siren) WHERE Siren IS NOT NULL;
    CREATE TABLE cop.Nom (Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Nom_cop PRIMARY KEY, IdV2 int NULL, IdPersonne int NOT NULL CONSTRAINT FK_Nom_Personne REFERENCES cop.Personne (Id),
        EstCourant bit NOT NULL, Libelle nvarchar(20) NOT NULL, IdLieu int NULL CONSTRAINT FK_Nom_Lieu REFERENCES cop.Lieu (Id));
    CREATE UNIQUE INDEX UX_Nom_IdV2 ON cop.Nom (IdV2) WHERE IdV2 IS NOT NULL;
    CREATE UNIQUE INDEX UX_Nom_Courant ON cop.Nom (IdPersonne) WHERE EstCourant = 1;
    CREATE TABLE cop.Dossier (Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Dossier_cop PRIMARY KEY, IdV2 int NULL, IdNom int NOT NULL CONSTRAINT FK_Dossier_Nom REFERENCES cop.Nom (Id), Montant decimal(19, 4) NOT NULL);
    CREATE UNIQUE INDEX UX_Dossier_IdV2 ON cop.Dossier (IdV2) WHERE IdV2 IS NOT NULL;
    """);
var elues = $"SELECT x.Siren, MIN(x.Rang) % 1000 AS Id FROM (SELECT FX_SIREN AS Siren, FX_ID + {EnPlace.Rang("cop.Personne", "FICHEX", "FX_ID", 1000)} AS Rang FROM dbo.FICHEX WHERE FX_SIREN IS NOT NULL) AS x GROUP BY x.Siren";
var memeSiren = $"SELECT f.FX_ID AS IdReunie, e.Id AS IdGardee FROM dbo.FICHEX AS f JOIN ({elues}) AS e ON e.Siren = f.FX_SIREN WHERE f.FX_ID <> e.Id";
static string Lues(OrigineV2 o) => string.Join(", ", o.Colonnes.Select(c => $"{c.Conversion?.Sql(c.V2) ?? c.V2} AS {c.V3}"));
var paysCop = new TableImport("cop.Pays", "SELECT PAX_CODE AS Code, PAX_NOM AS Nom FROM dbo.PAYSX", "SELECT COUNT(*) FROM dbo.PAYSX") { Origine = new OrigineV2("PAYSX", "PAX_CODE", [new("PAX_NOM", "Nom")]) };
var origineLieux = new OrigineV2("LIEUX", "LX_ID", [new("LX_ID", "Id"), new("LX_VOIE", "Voie"), new("LX_PAYS", "Pays")])
    { Jointure = "LEFT JOIN (SELECT FX_LIEU AS Id FROM dbo.FICHEX GROUP BY FX_LIEU) AS vise ON vise.Id = LX_ID", Ecartees = [new("vise.Id IS NULL", "aucune fiche ne la vise")] };
var lieuxCop = new TableImport("cop.Lieu", $"SELECT LX_ID AS IdV2, {Lues(origineLieux)} FROM {origineLieux.De} WHERE {origineLieux.Prises}", $"SELECT COUNT(*) FROM {origineLieux.De} WHERE {origineLieux.Prises}")
    { Origine = origineLieux, Liens = [new LienImport("Pays", $"SELECT LX_ID, LX_PAYS FROM {origineLieux.De} WHERE {origineLieux.Prises}")] };
var originePersonnes = new OrigineV2("FICHEX", "FX_ID", [new("FX_ID", "Id"), new("FX_SIREN", "Siren")]) { Reunions = [new Reunion(memeSiren, "le meme SIREN")] };
var personnesCop = new TableImport("cop.Personne", $"SELECT FX_ID AS IdV2, {Lues(originePersonnes)} FROM dbo.FICHEX WHERE FX_ID NOT IN (SELECT m.IdReunie FROM ({memeSiren}) AS m)",
    $"SELECT COUNT(*) FROM dbo.FICHEX WHERE FX_ID NOT IN (SELECT m.IdReunie FROM ({memeSiren}) AS m)") { Origine = originePersonnes };
var origineNoms = new OrigineV2("FICHEX", "FX_ID", [new("FX_ID", "Id"), new("FX_ID", "IdPersonne"), new("FX_NOM", "Libelle"), new("FX_LIEU", "IdLieu"),
    new("", "EstCourant", new Conversion("la fiche qui a donne sa personne", "CAST(CASE WHEN reu.IdReunie IS NULL THEN 1 ELSE 0 END AS bit)"))])
    { EstComplement = true, Jointure = $"LEFT JOIN ({memeSiren}) AS reu ON reu.IdReunie = FX_ID" };
TableImport NomsCop(string libelle = "FX_NOM") => new("cop.Nom", $"SELECT FX_ID AS IdV2, {Lues(origineNoms).Replace("FX_NOM AS", libelle + " AS")} FROM {origineNoms.De}", "SELECT COUNT(*) FROM dbo.FICHEX")
    { Origine = origineNoms, Liens = [new LienImport("IdPersonne", "SELECT FX_ID, FX_ID FROM dbo.FICHEX"), new LienImport("IdLieu", "SELECT FX_ID, FX_LIEU FROM dbo.FICHEX")] };
var dossiersCop = new TableImport("cop.Dossier", "SELECT DX_ID AS IdV2, DX_FICHE AS IdNom, DX_MONTANT AS Montant FROM dbo.DOSX", "SELECT COUNT(*) FROM dbo.DOSX")
{
    Origine = new OrigineV2("DOSX", "DX_ID", [new("DX_FICHE", "IdNom"), new("DX_MONTANT", "Montant")]), Liens = [new LienImport("IdNom", "SELECT DX_ID, DX_FICHE FROM dbo.DOSX")],
    Sommes = [new ControleColonne("Montant", "SELECT SUM(DX_MONTANT) FROM dbo.DOSX")],
};
(code, sortie) = await Essai([new Domaine("cop", paysCop, lieuxCop, personnesCop, NomsCop())]);
Exiger(code == 0, $"Q. premier import : code {code}");
if (code != 0) Console.WriteLine(sortie);
// Les agents : une adresse corrigee, une personne supprimee, une adresse creee (elle prend le numero 4), une personne creee.
await Executer(v3.Connexion, """
    UPDATE cop.Lieu SET Voie = N'corrigee en V3' WHERE Id = 1;
    DELETE FROM cop.Nom WHERE Id = 11; DELETE FROM cop.Personne WHERE Id = 11;
    INSERT INTO cop.Lieu (Voie, Pays) VALUES (N'creee en V3', N'FRA');
    INSERT INTO cop.Personne (Siren) VALUES (N'S9');
    INSERT INTO cop.Nom (IdPersonne, EstCourant, Libelle, IdLieu) SELECT Id, 1, N'Creee', 4 FROM cop.Personne WHERE Siren = N'S9';
    """);
var agents = await Texte(v3.Connexion, "SELECT CONCAT((SELECT STRING_AGG(CONCAT(Id, ':', IdV2, ':', Voie, ':', Pays), ',') WITHIN GROUP (ORDER BY Id) FROM cop.Lieu), ' / ', (SELECT STRING_AGG(CONCAT(Id, ':', IdV2, ':', Libelle, ':', IdLieu), ',') WITHIN GROUP (ORDER BY Id) FROM cop.Nom));");
Exiger(agents == "1:1:corrigee en V3:FRA,2:2:voie 2:BEL,4::creee en V3:FRA / 10:10:Alpha:1,12::Creee:4", $"Q. l'adresse que rien ne vise (3) est ecartee ; apres le passage des agents : {agents}");
// L'elargissement de la copie : deux adresses (la 4, prise en V3), quatre fiches (5 et 14 au SIREN d'une fiche deja importee ; 14 a celui de la personne supprimee ; 5 vise
// l'adresse 3, jusque-la ecartee), puis la table nouvelle, dont les dossiers visent les unes et les autres.
await Executer(v2.Connexion, """
    INSERT INTO dbo.LIEUX VALUES ('voie 4', 'FRA'), ('voie 5', NULL);
    INSERT INTO dbo.FICHEX VALUES (5, 'S1', 'Alpha', 3), (12, 'S2', 'Gamma', 4), (13, NULL, 'Delta', 5), (14, 'S3', 'Beta', 2);
    INSERT INTO dbo.DOSX VALUES (1, 10, 10.5), (2, 5, 20), (3, 12, 30), (4, 11, 40), (5, 14, 50);
    """);
const string EtatCop = """
    SELECT CONCAT((SELECT STRING_AGG(CONCAT(ISNULL(CAST(IdV2 AS varchar(9)), CONCAT('creee ', Id)), ':', Voie, ':', Pays), ',') WITHIN GROUP (ORDER BY IdV2, Id) FROM cop.Lieu), ' / ',
                  (SELECT STRING_AGG(CONCAT(ISNULL(CAST(IdV2 AS varchar(9)), 'creee'), ':', Siren), ',') WITHIN GROUP (ORDER BY IdV2) FROM cop.Personne), ' / ',
                  (SELECT STRING_AGG(CONCAT(ISNULL(CAST(n.IdV2 AS varchar(9)), 'cree'), ':', n.Libelle, ':', ISNULL(CAST(p.IdV2 AS varchar(9)), p.Siren), ':', n.EstCourant, ':', l.Voie), ',') WITHIN GROUP (ORDER BY n.IdV2)
                   FROM cop.Nom n JOIN cop.Personne p ON p.Id = n.IdPersonne LEFT JOIN cop.Lieu l ON l.Id = n.IdLieu), ' / ',
                  (SELECT STRING_AGG(CONCAT(d.IdV2, '>', n.IdV2, ':', d.Montant), ',') WITHIN GROUP (ORDER BY d.IdV2) FROM cop.Dossier d JOIN cop.Nom n ON n.Id = d.IdNom));
    """;
Domaine Elargi(string libelle = "FX_NOM") => new("cop", paysCop, lieuxCop, personnesCop, NomsCop(libelle), dossiersCop);
async Task<RapportImport> Nouveaux(IReglesImport domaine) => await MoteurImport.ImporterAsync(new OptionsImport(v2.Connexion, v3.Connexion) { SeulementNouveaux = true, Regles = [domaine] });
var avantElargi = await Texte(v3.Connexion, EtatCop);
var fautive = await Nouveaux(Elargi("CASE WHEN FX_ID = 13 THEN 'Dlt' ELSE FX_NOM END"));
Exiger(fautive.Etat == "Ecart" && fautive.Ecarts.Any(e => e.Texte.Contains("cop.Nom — valeurs Libelle") && e.Detail.Contains("IdV2 13 : V2 « Delta », V3 « Dlt »")) && await Texte(v3.Connexion, EtatCop) == avantElargi,
       $"Q. contre-epreuve « une valeur fausse sur une ligne ajoutee » : ROUGE ({fautive.Etat} ; {string.Join(" ; ", fautive.Ecarts.Select(e => e.Texte).Take(3))}), rien n'est garde");
rouges.Add($"valeur fausse sur une ligne ajoutee ({fautive.Etat})");
var elargi = await Nouveaux(Elargi());
const string ElargiAttendu = "creee 4:creee en V3:FRA,1:corrigee en V3:FRA,2:voie 2:BEL,3:voie 3:,4:voie 4:FRA,5:voie 5: / creee:S9,10:S1,12:S2,13: / " +
                             "cree:Creee:S9:1:creee en V3,5:Alpha:10:0:voie 3,10:Alpha:10:1:corrigee en V3,12:Gamma:12:1:voie 4,13:Delta:13:1:voie 5 / 1>10:10.5000,2>5:20.0000,3>12:30.0000";
var etatElargi = await Texte(v3.Connexion, EtatCop);
Exiger(elargi is { Etat: "Fini", Ecarts.Count: 0, Rejets.Count: 0 } && etatElargi == ElargiAttendu,
       $"Q. une copie elargie apres son import : les lignes ajoutees entrent dans les tables deja importees, puis la table nouvelle, sans ecart ; ce que les agents ont cree, corrige et supprime reste ({elargi.Etat}, {elargi.Motif}, {elargi.Ecarts.Count} ecart(s), {elargi.Rejets.Count} rejet(s))");
if (etatElargi != ElargiAttendu) Console.WriteLine($"      lu      : {etatElargi}\n      attendu : {ElargiAttendu}");
foreach (var e in elargi.Ecarts.Select(e => e.Texte).Concat(elargi.Rejets.Select(x => $"rejet {x.TableV3} {x.IdV2} : {x.Motif}")).Take(12)) Console.WriteLine("      " + e);
Exiger(await Texte(v3.Connexion, "SELECT STRING_AGG(CONCAT(TableV3, ' ', IdV2, ' ', Sort, ':', Raison), ' | ') WITHIN GROUP (ORDER BY TableV3, IdV2) FROM imp.Correspondance WHERE TableV3 LIKE N'cop.%' AND Sort <> N'Reprise';")
           == "cop.Dossier 4 Ecartee:vise une ligne supprimee dans la V3 depuis son import | cop.Dossier 5 Ecartee:vise une ligne supprimee dans la V3 depuis son import | cop.Nom 14 Ecartee:vise une ligne supprimee dans la V3 depuis son import | cop.Personne 14 Ecartee:vise une ligne supprimee dans la V3 depuis son import | cop.Personne 5 Reunie:le meme SIREN",
       "Q. imp.Correspondance : la fiche 5 rejoint la personne deja la ; ce qui visait la personne supprimee en V3 n'entre pas, et c'est dit");
Exiger(await Texte(v3.Connexion, "SELECT CONCAT(CASE WHEN Id > 4 THEN 'neuf' ELSE CAST(Id AS varchar(9)) END, '/', IdV2) FROM cop.Lieu WHERE IdV2 = 4;") == "neuf/4", "Q. l'adresse V2 dont une adresse creee en V3 a pris le numero recoit un numero neuf, sa cle V2 gardee");
var encore = await Nouveaux(Elargi());
Exiger(encore is { Etat: "Fini", IdImport: null } && await Texte(v3.Connexion, EtatCop) == etatElargi, $"Q. second passage : rien de nouveau, rien de journalise ({encore.Motif})");

// --- R. --refaire, des lignes creees en dev visant des lignes importees -------------------------------------------------------------------------------
// La panne (22/12/2026, imp.Import 17) : l'adresse d'un compte cree en dev tenait un pays, le retrait s'arretait sur la cle etrangere, code 4. Un pays est corrige a la main, un
// autre cree et vise par une adresse creee, un troisieme cree et vise par personne. Un nom cree vise la personne 10, que la V2 seule reunirait a la fiche 5.
await Executer(v3.Connexion, """
    UPDATE cop.Pays SET Nom = N'altere' WHERE Code = N'FRA';
    INSERT INTO cop.Pays (Code, Nom) VALUES (N'XXX', N'Cree et vise'), (N'YYY', N'Cree pour rien');
    INSERT INTO cop.Lieu (Voie, Pays) VALUES (N'autre creee', N'XXX');
    INSERT INTO cop.Nom (IdPersonne, EstCourant, Libelle) VALUES (10, 0, N'Ancien nom');
    """);
const string CreeesCop = """
    SELECT CONCAT((SELECT STRING_AGG(CONCAT(Id, ':', Voie, ':', Pays), ',') WITHIN GROUP (ORDER BY Id) FROM cop.Lieu WHERE IdV2 IS NULL), ' / ', (SELECT STRING_AGG(CONCAT(Id, ':', Siren), ',') FROM cop.Personne WHERE IdV2 IS NULL), ' / ',
                  (SELECT STRING_AGG(CONCAT(Id, ':', IdPersonne, ':', Libelle, ':', IdLieu), ',') WITHIN GROUP (ORDER BY Id) FROM cop.Nom WHERE IdV2 IS NULL));
    """;
var creees = await Texte(v3.Connexion, CreeesCop);
(code, sortie) = await Essai([Elargi()], "--refaire");
var refaits = await Texte(v3.Connexion, "SELECT CONCAT((SELECT STRING_AGG(CONCAT(Code, ':', Nom), ',') WITHIN GROUP (ORDER BY Code) FROM cop.Pays), ' / ', (SELECT STRING_AGG(CONCAT(IdV2, ':', Voie), ',') WITHIN GROUP (ORDER BY IdV2) FROM cop.Lieu WHERE IdV2 IS NOT NULL), ' / ', (SELECT STRING_AGG(CONCAT(IdV2, ':', Siren), ',') WITHIN GROUP (ORDER BY IdV2) FROM cop.Personne WHERE IdV2 IS NOT NULL), ' / ', (SELECT COUNT(*) FROM cop.Dossier));");
Exiger(code == 0 && refaits == "BEL:Belgique,FRA:France,XXX:Cree et vise / 1:voie 1,2:voie 2,3:voie 3,4:voie 4,5:voie 5 / 10:S1,11:S3,12:S2,13: / 5" && await Texte(v3.Connexion, CreeesCop) == creees,
       $"R. --refaire : code {code} ; les lignes importees redeviennent celles de la V2, le pays et la personne que visent des lignes creees en dev sont gardes et reecrits, ces lignes intactes ({refaits} ; {creees})");
if (code != 0) Console.WriteLine(sortie);
Montrer(sortie.Replace("refaire    ", "\n"), "cop.Pays");
Exiger(await Valeur(v3.Connexion, "SELECT COUNT(*) FROM sys.foreign_keys WHERE SCHEMA_NAME(schema_id) = N'cop' AND (is_not_trusted = 1 OR is_disabled = 1);") is 0, "R. les cles etrangeres restent fiables");

// --- S. Une table fondue dans une autre, et un lien pose apres coup (lot 26, 23/12/2026) ----------------------------------------------------------------
// Un jardin par villa, comme CAPITAL et INSCRIT_PM ; le jardin 3 n'est a aucune villa, et la regle dit pourquoi. Les visites sont importees avant leurs guides, comme les actions
// du registre avant leurs non-inscrits ; un agent a deja donne un guide cree en V3 a la visite 2.
await Executer(v2.Connexion, """
    CREATE TABLE dbo.VILLA (VIL_ID int NOT NULL PRIMARY KEY, VIL_NOM varchar(20) NOT NULL);
    CREATE TABLE dbo.JARDIN (JAR_ID int NOT NULL PRIMARY KEY, JAR_VILLA int NULL, JAR_SURFACE int NOT NULL, JAR_NOTE varchar(20) NULL);
    CREATE TABLE dbo.GUIDE (GUI_ID int NOT NULL PRIMARY KEY, GUI_NOM varchar(20) NOT NULL);
    CREATE TABLE dbo.VISITE (VIS_ID int NOT NULL PRIMARY KEY, VIS_VILLA int NOT NULL, VIS_GUIDE int NULL);
    INSERT INTO dbo.VILLA VALUES (1, 'Les Pins'), (2, 'Les Roses');
    INSERT INTO dbo.JARDIN VALUES (1, 1, 300, NULL), (2, 2, 120, 'a tailler'), (3, NULL, 50, NULL);
    INSERT INTO dbo.GUIDE VALUES (7, 'Anne'), (8, 'Paul');
    INSERT INTO dbo.VISITE VALUES (1, 1, 7), (2, 1, 8), (3, 2, NULL);
    """);
await Executer(v3.Connexion, "CREATE SCHEMA fon;");
await Executer(v3.Connexion, """
    CREATE TABLE fon.Villa (Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Villa PRIMARY KEY, IdV2 int NULL, Nom nvarchar(20) NOT NULL, Surface int NULL);
    CREATE UNIQUE INDEX UX_Villa_IdV2 ON fon.Villa (IdV2) WHERE IdV2 IS NOT NULL;
    CREATE TABLE fon.Guide (Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Guide PRIMARY KEY, TableV2 nvarchar(128) NULL, IdV2 int NULL, Nom nvarchar(20) NOT NULL);
    CREATE UNIQUE INDEX UX_Guide_IdV2 ON fon.Guide (TableV2, IdV2) WHERE IdV2 IS NOT NULL;
    CREATE TABLE fon.Visite (Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Visite PRIMARY KEY, IdV2 int NULL, IdVilla int NOT NULL CONSTRAINT FK_Visite_Villa REFERENCES fon.Villa (Id),
        IdGuide int NULL CONSTRAINT FK_Visite_Guide REFERENCES fon.Guide (Id));
    CREATE UNIQUE INDEX UX_Visite_IdV2 ON fon.Visite (IdV2) WHERE IdV2 IS NOT NULL;
    """);
var jardin = new TableFondue("JARDIN", "JAR_ID", "JAR_VILLA = VIL_ID") { Seules = new("JAR_VILLA IS NULL", "jardin d'aucune villa"), Ecartees = [new("JAR_NOTE", "penses-betes", ColonneEcartee.Toutes)] };
TableImport Villas(TableFondue sien) => new("fon.Villa", "SELECT VIL_ID AS Id, VIL_ID AS IdV2, VIL_NOM AS Nom, jar.JAR_SURFACE AS Surface FROM dbo.VILLA LEFT JOIN dbo.JARDIN AS jar ON jar.JAR_VILLA = VIL_ID", "SELECT COUNT(*) FROM dbo.VILLA")
    { Origine = new OrigineV2("VILLA", "VIL_ID", [new("VIL_ID", "Id"), new("VIL_NOM", "Nom"), new("", "Surface", new Conversion("celle de son jardin", "jar.JAR_SURFACE"))])
        { Jointure = "LEFT JOIN dbo.JARDIN AS jar ON jar.JAR_VILLA = VIL_ID", Jointes = [sien] } };
var visites = new OrigineV2("VISITE", "VIS_ID", [new("VIS_ID", "Id"), new("VIS_VILLA", "IdVilla")]) { ColonnesEcartees = [new("VIS_GUIDE", "les guides arrivent plus tard", ColonneEcartee.Toutes)] };
var hier = Tiree("fon.Visite", visites, "1 = 1") with { Liens = [new LienImport("IdVilla", "SELECT VIS_ID, VIS_VILLA FROM dbo.VISITE")] };
var aujourdHui = Tiree("fon.Visite", visites with { Colonnes = [.. visites.Colonnes, new("VIS_GUIDE", "IdGuide")], ColonnesEcartees = [] }, "1 = 1") with
    { Liens = [.. hier.Liens, new LienImport("IdGuide", "SELECT VIS_ID, VIS_GUIDE FROM dbo.VISITE") { TableV2Visee = "GUIDE" }] };
var guides = Tiree("fon.Guide", new OrigineV2("GUIDE", "GUI_ID", [new("GUI_NOM", "Nom")]), "1 = 1", "GUIDE");
foreach (var (sien, attendu, nom) in new[]
{
    (jardin with { Seules = null }, "1 ligne(s) de JARDIN PERDUE(S) : elles ne rejoignent aucune ligne de VILLA", "ligne d'une table fondue qui ne rejoint personne"),
    (jardin with { Ecartees = [] }, "JARDIN.JAR_NOTE porte 1 valeur(s) et n'est ni reprise ni ecartee", "colonne d'une table fondue laissee de cote"),
})
{
    (code, sortie) = await Essai([new Domaine("fon", Villas(sien), hier)]);
    Exiger(code == 1 && sortie.Contains(attendu) && await Valeur(v3.Connexion, "SELECT COUNT(*) FROM fon.Villa;") is 0, $"S. contre-epreuve « {nom} » : ROUGE (code {code}, attendu 1), rien n'est garde");
    if (!sortie.Contains(attendu)) Console.WriteLine(sortie);
    rouges.Add($"{nom} (code {code})");
}
(code, sortie) = await Essai([new Domaine("fon", Villas(jardin), hier)]);
Exiger(code == 0 && await Texte(v3.Connexion, "SELECT STRING_AGG(CONCAT(Id, ':', Nom, ':', Surface), ',') WITHIN GROUP (ORDER BY Id) FROM fon.Villa;") == "1:Les Pins:300,2:Les Roses:120",
       $"S. un jardin fondu dans sa villa, celui de personne ecarte avec sa raison : code {code}");
if (code != 0) Console.WriteLine(sortie);
await Executer(v3.Connexion, "INSERT INTO fon.Guide (Nom) VALUES (N'Zoe'); UPDATE fon.Visite SET IdGuide = SCOPE_IDENTITY() WHERE IdV2 = 2;");
var apresCoup = await MoteurImport.ImporterAsync(new OptionsImport(v2.Connexion, v3.Connexion) { SeulementNouveaux = true, Regles = [new Domaine("fon", Villas(jardin), aujourdHui, guides)] });
var guidees = await Texte(v3.Connexion, "SELECT STRING_AGG(CONCAT(v.IdV2, ':', g.Nom), ',') WITHIN GROUP (ORDER BY v.IdV2) FROM fon.Visite AS v LEFT JOIN fon.Guide AS g ON g.Id = v.IdGuide;");
// Un jardin arrive apres sa villa ; la surface qu'un agent a posee sur une autre reste la sienne.
await Executer(v2.Connexion, "INSERT INTO dbo.VILLA (VIL_ID, VIL_NOM) VALUES (3, 'Les Buis'), (4, 'Les Ifs');");
Domaine VillasGuidees() => new("fon", Villas(jardin), aujourdHui, guides);
var sansJardin = await Nouveaux(VillasGuidees());
await Executer(v3.Connexion, "UPDATE fon.Villa SET Surface = 77 WHERE IdV2 = 4;");
await Executer(v2.Connexion, "INSERT INTO dbo.JARDIN (JAR_ID, JAR_VILLA, JAR_SURFACE) VALUES (30, 3, 45), (40, 4, 60);");
var avecJardin = await Nouveaux(VillasGuidees());
var surfaces = await Texte(v3.Connexion, "SELECT STRING_AGG(CONCAT(IdV2, ':', Surface), ',') WITHIN GROUP (ORDER BY IdV2) FROM fon.Villa;");
Exiger(sansJardin.Etat == "Fini" && avecJardin.Etat == "Fini" && surfaces == "1:300,2:120,3:45,4:77",
       $"S. un jardin arrive apres sa villa la complete ; la surface posee par un agent reste ({sansJardin.Etat}, {avecJardin.Etat} {avecJardin.Motif} : {surfaces})");
Exiger(apresCoup.Etat == "Fini" && guidees == "1:Anne,2:Zoe,3:",
       $"S. les guides arrives apres les visites : la visite 1 retrouve le sien, la visite 2 garde celui que l'agent lui a donne ({apresCoup.Etat}, {apresCoup.Motif} : {guidees})");

// ------------------------------------------------------------------------------------------------ T. Une societe dirigeante, puis sa fiche
await Executer(v2.Connexion, """
    CREATE TABLE dbo.FICHEE (FE_ID int NOT NULL PRIMARY KEY, FE_SIREN varchar(9) NULL, FE_NOM varchar(40) NOT NULL);
    CREATE TABLE dbo.DIRIGE (DE_ID int NOT NULL PRIMARY KEY, DE_SIREN varchar(9) NULL, DE_NOM varchar(40) NOT NULL);
    INSERT INTO dbo.FICHEE VALUES (1, '552100554', 'Alpha');
    INSERT INTO dbo.DIRIGE VALUES (10, '732829320', 'Beta'), (11, '542065479', 'Gamma'), (12, '552100554', 'Alpha');
    """);
const string dirigeeConnue = "SELECT DE_ID AS IdReunie, FE_ID AS IdGardee FROM dbo.DIRIGE JOIN dbo.FICHEE ON FE_SIREN = DE_SIREN AND FE_NOM = DE_NOM";
var societe = new ColonneReprise("", "Nature", Conversion.Constante("Morale"));
TableImport Lue(string cible, OrigineV2 o, string ou) => new(cible, $"SELECT {o.ExpressionCle} AS IdV2, {Lues(o)} FROM {o.De} WHERE {ou}", $"SELECT COUNT(*) FROM {o.De} WHERE {ou}") { Origine = o, TableV2 = o.Table };
var fichesE = Lue("rcs.Personne", new OrigineV2("FICHEE", "FE_ID", [societe, new("FE_SIREN", "Siren")]) { ColonnesEcartees = [new("FE_NOM", "dans rcs.Identite", ColonneEcartee.Toutes)] }, "1 = 1")
    with { Adopte = true };
var dirigees = Lue("rcs.Personne", new OrigineV2("DIRIGE", "DE_ID",
    [
        societe, new("", "EstEntreprise", new Conversion("connue par sa seule fonction", "CAST(0 AS bit)")),
        new("DE_SIREN", "Siren", new Conversion("le SIREN, si aucune fiche ne le porte", "CASE WHEN NOT EXISTS (SELECT 1 FROM dbo.FICHEE WHERE FE_SIREN = DE_SIREN) THEN {0} END") { Vides = "EXISTS (SELECT 1 FROM dbo.FICHEE WHERE FE_SIREN = DE_SIREN)" }),
    ]) { Reunions = [new(dirigeeConnue, "le SIREN et le nom d'une fiche") { TableV2Gardee = "FICHEE" }], ColonnesEcartees = [new("DE_NOM", "dans rcs.Identite", ColonneEcartee.Toutes)] },
    "NOT EXISTS (SELECT 1 FROM dbo.FICHEE WHERE FE_SIREN = DE_SIREN AND FE_NOM = DE_NOM)") with { Adopte = true };
var nomsFiches = Lue("rcs.Identite", new OrigineV2("FICHEE", "FE_ID", [new("FE_ID", "IdPersonne"), new("FE_NOM", "Denomination")]) { EstComplement = true }, "1 = 1")
    with { Liens = [new LienImport("IdPersonne", "SELECT FE_ID, FE_ID FROM dbo.FICHEE") { TableV2Visee = "FICHEE" }] };
var nomsDirigees = Lue("rcs.Identite", new OrigineV2("DIRIGE", "DE_ID",
    [
        new("DE_ID", "IdPersonne"), new("DE_NOM", "Denomination"),
        new("", "EstCourante", new Conversion("le nom de sa personne, sauf si une fiche le donne", "CAST(CASE WHEN reu.IdReunie IS NULL THEN 1 ELSE 0 END AS bit)")),
    ]) { EstComplement = true, Jointure = $"LEFT JOIN ({dirigeeConnue}) AS reu ON reu.IdReunie = DE_ID" }, "1 = 1")
    with { Liens = [new LienImport("IdPersonne", "SELECT DE_ID, DE_ID FROM dbo.DIRIGE") { TableV2Visee = "DIRIGE" }] };
Domaine Societes() => new("rcs", fichesE, dirigees, nomsFiches, nomsDirigees);
// La personne, son SIREN, si elle est a la recherche des entreprises ; et sous chaque nom : la personne qui le porte, s'il est courant.
const string EtatSocietes = """
    SELECT CONCAT((SELECT STRING_AGG(CONCAT(TableV2, IdV2, ':', ISNULL(Siren, '-'), ':', EstEntreprise), ', ') WITHIN GROUP (ORDER BY TableV2 DESC, IdV2) FROM rcs.Personne WHERE TableV2 IN (N'FICHEE', N'DIRIGE')), ' / ',
                  (SELECT STRING_AGG(CONCAT(i.TableV2, i.IdV2, '=', p.TableV2, p.IdV2, ':', i.EstCourante), ', ') WITHIN GROUP (ORDER BY i.TableV2 DESC, i.IdV2) FROM rcs.Identite AS i JOIN rcs.Personne AS p ON p.Id = i.IdPersonne WHERE i.TableV2 IN (N'FICHEE', N'DIRIGE')), ' / ',
                  (SELECT STRING_AGG(CONCAT(TableV2, IdV2, ' ', Sort), ', ') WITHIN GROUP (ORDER BY TableV2 DESC, IdV2) FROM imp.Correspondance WHERE TableV3 = N'rcs.Personne' AND TableV2 IN (N'FICHEE', N'DIRIGE')))
    """;
(code, sortie) = await Essai([Societes()]);
var beta = await Valeur(v3.Connexion, "SELECT Id FROM rcs.Personne WHERE TableV2 = N'DIRIGE' AND IdV2 = 10;");
var avantFiches = await Texte(v3.Connexion, EtatSocietes);
Exiger(code == 0 && avantFiches == "FICHEE1:552100554:1, DIRIGE10:732829320:0, DIRIGE11:542065479:0 / FICHEE1=FICHEE1:1, DIRIGE10=DIRIGE10:1, DIRIGE11=DIRIGE11:1, DIRIGE12=FICHEE1:0 / FICHEE1 Reprise, DIRIGE10 Reprise, DIRIGE11 Reprise, DIRIGE12 Reunie",
       $"T. premier import : code {code} ; {avantFiches}");
if (code != 0) Console.WriteLine(sortie);
await Executer(v2.Connexion, "INSERT INTO dbo.FICHEE VALUES (2, '732829320', 'Beta'), (3, '542065479', 'Delta');");
var fichesArrivees = await Nouveaux(Societes());
var apresFiches = await Texte(v3.Connexion, EtatSocietes);
Exiger(fichesArrivees.Etat == "Fini" && apresFiches == "FICHEE1:552100554:1, FICHEE2:732829320:1, FICHEE3:542065479:1, DIRIGE11:-:0 / FICHEE1=FICHEE1:1, FICHEE2=FICHEE2:1, FICHEE3=FICHEE3:1, DIRIGE10=FICHEE2:0, DIRIGE11=DIRIGE11:1, DIRIGE12=FICHEE1:0 / "
           + "FICHEE1 Reprise, FICHEE2 Reprise, FICHEE3 Reprise, DIRIGE10 Reunie, DIRIGE11 Reprise, DIRIGE12 Reunie"
       && Equals(beta, await Valeur(v3.Connexion, "SELECT Id FROM rcs.Personne WHERE TableV2 = N'FICHEE' AND IdV2 = 2;")),
       $"T. la dirigeante Beta garde son numero et devient la societe de sa fiche ; Gamma, d'un autre nom que la fiche, rend le SIREN ({fichesArrivees.Etat}, {fichesArrivees.Motif}) : {apresFiches}");
var rienDeNeuf = await Nouveaux(Societes());
Exiger(rienDeNeuf.Etat == "Fini" && await Texte(v3.Connexion, EtatSocietes) == apresFiches, $"T. le passage suivant ne change rien ({rienDeNeuf.Etat})");

await Executer(v2.Connexion, """
    CREATE TABLE dbo.CARTE (CAR_ID int NOT NULL PRIMARY KEY, CAR_TEXTE varchar(20) NOT NULL);
    CREATE TABLE dbo.ENVELOPPE (ENV_ID int NOT NULL PRIMARY KEY, ENV_CARTE int NULL, ENV_TIMBRE varchar(20) NULL);
    INSERT INTO dbo.CARTE VALUES (1, 'Bonjour'), (2, 'Merci');
    INSERT INTO dbo.ENVELOPPE VALUES (10, 1, 'rouge');
    """);
await Executer(v3.Connexion, "CREATE SCHEMA adp;");
await Executer(v3.Connexion, """
    CREATE TABLE adp.Pli (Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Pli PRIMARY KEY, TableV2 nvarchar(128) NULL, IdV2 int NULL, Texte nvarchar(20) NULL, Timbre nvarchar(20) NULL);
    CREATE UNIQUE INDEX UX_Pli_IdV2 ON adp.Pli (TableV2, IdV2) WHERE IdV2 IS NOT NULL;
    """);
var enveloppes = Lue("adp.Pli", new OrigineV2("ENVELOPPE", "ENV_ID", [new("", "Texte", new Conversion("celui de sa carte", "car.CAR_TEXTE")), new("ENV_TIMBRE", "Timbre")])
    { Jointure = "LEFT JOIN dbo.CARTE AS car ON car.CAR_ID = ENV_CARTE", Jointes = [new TableFondue("CARTE", "CAR_ID", "CAR_ID = ENV_CARTE") { Seules = new("1 = 1", "une carte sans enveloppe a sa ligne a elle") }],
      ColonnesEcartees = [new("ENV_CARTE", "la meme ligne", ColonneEcartee.Toutes)] }, "1 = 1") with { Adopte = true };
var cartes = Lue("adp.Pli", new OrigineV2("CARTE", "CAR_ID", [new("CAR_TEXTE", "Texte")]) { Reunions = [new("SELECT ENV_CARTE AS IdReunie, ENV_ID AS IdGardee FROM dbo.ENVELOPPE WHERE ENV_CARTE IS NOT NULL", "dans son enveloppe") { TableV2Gardee = "ENVELOPPE" }] },
    "CAR_ID NOT IN (SELECT ENV_CARTE FROM dbo.ENVELOPPE WHERE ENV_CARTE IS NOT NULL)");
const string Plis = "SELECT STRING_AGG(CONCAT(Id, ' ', TableV2, IdV2, ':', Texte, ':', Timbre), ', ') WITHIN GROUP (ORDER BY Id) FROM adp.Pli;";
(code, sortie) = await Essai([new Domaine("adp", enveloppes, cartes)]);
if (code != 0) Console.WriteLine(sortie);
var plisAvant = await Texte(v3.Connexion, Plis);
await Executer(v3.Connexion, "UPDATE adp.Pli SET Texte = N'Merci bien' WHERE TableV2 = N'CARTE' AND IdV2 = 2;");
await Executer(v2.Connexion, "INSERT INTO dbo.ENVELOPPE VALUES (20, 2, 'vert');");
var enveloppee = await Nouveaux(new Domaine("adp", enveloppes, cartes));
var plisApres = await Texte(v3.Connexion, Plis);
Exiger(code == 0 && plisAvant == "1 CARTE2:Merci:, 3 ENVELOPPE10:Bonjour:rouge" && enveloppee.Etat == "Fini" && plisApres == "1 ENVELOPPE20:Merci bien:vert, 3 ENVELOPPE10:Bonjour:rouge",
       $"T. la carte deja la devient celle de son enveloppe, son texte corrige reste ({code}, {enveloppee.Etat}, {enveloppee.Motif}) : {plisAvant} / {plisApres}");

// --- U. Un import refuse apres avoir beaucoup ecrit, et une table nouvelle d'un autre domaine (lot 32, 29/12/2026) -------------------------------------
// Annuler une grosse transaction est long par nature : ici personne d'autre n'y touche. Le volume grandit jusqu'a 3 s d'annulation, sous un delai de connexion de 2 s.
await Executer(v2.Connexion, "CREATE TABLE dbo.MASSE (MAS_ID int NOT NULL PRIMARY KEY, MAS_TEXTE varchar(64) NOT NULL);");
await Executer(v3.Connexion, "CREATE SCHEMA mas;");
await Executer(v3.Connexion, """
    CREATE TABLE mas.Ligne (Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_MasLigne PRIMARY KEY, IdV2 int NULL, Texte nvarchar(64) NOT NULL);
    CREATE UNIQUE INDEX UX_Ligne_IdV2 ON mas.Ligne (IdV2) WHERE IdV2 IS NOT NULL;
    CREATE INDEX IX_Ligne_1 ON mas.Ligne (Texte); CREATE INDEX IX_Ligne_2 ON mas.Ligne (Texte DESC); CREATE INDEX IX_Ligne_3 ON mas.Ligne (Texte, IdV2); CREATE INDEX IX_Ligne_4 ON mas.Ligne (Texte DESC, IdV2);
    """);
var presse = new SqlConnectionStringBuilder(v3.Connexion) { ConnectTimeout = 2 }.ConnectionString;
async Task<SqlTransaction> Masse(SqlConnection cn)
{
    await cn.OpenAsync();
    var tx = (SqlTransaction)await cn.BeginTransactionAsync();
    await using var cmd = new SqlCommand($"INSERT INTO mas.Ligne (IdV2, Texte) SELECT MAS_ID, MAS_TEXTE FROM [{v2.Nom}].dbo.MASSE;", cn, tx) { CommandTimeout = 0 };
    await cmd.ExecuteNonQueryAsync();
    return tx;
}
var (volume, annulation) = (0, TimeSpan.Zero);
while (annulation.TotalSeconds < 3 && volume < 1_600_000)
{
    var plus = Math.Max(volume, 200_000);
    await using (var cnV2 = new SqlConnection(v2.Connexion))
    {
        await cnV2.OpenAsync();
        await using var remplir = new SqlCommand($"""
            INSERT INTO dbo.MASSE SELECT TOP ({plus}) {volume} + n, CONVERT(varchar(64), HASHBYTES('SHA2_256', CAST({volume} + n AS varchar(12))), 2)
            FROM (SELECT ROW_NUMBER() OVER (ORDER BY (SELECT 1)) AS n FROM sys.all_columns a CROSS JOIN sys.all_columns b) x;
            """, cnV2) { CommandTimeout = 0 };
        await remplir.ExecuteNonQueryAsync();
    }
    volume += plus;
    await using var cn = new SqlConnection(v3.Connexion);
    await using var tx = await Masse(cn);
    var chrono = System.Diagnostics.Stopwatch.StartNew();
    await using var annuler = new SqlCommand("ROLLBACK TRANSACTION;", cn, tx) { CommandTimeout = 0 };
    await annuler.ExecuteNonQueryAsync();
    annulation = chrono.Elapsed;
}
var delai = "aucun";
await using (var cn = new SqlConnection(presse))
    try { await (await Masse(cn)).RollbackAsync(); }
    catch (SqlException e) { delai = $"SqlException {e.Number}"; }
Exiger(annulation.TotalSeconds >= 3 && delai == "SqlException -2", $"U. temoin : {volume} lignes s'annulent en {annulation.TotalSeconds:0.0} s, seules sur leur table ; par SqlTransaction.Rollback, delai de connexion de 2 s depasse ({delai})");
var masseRefusee = await MoteurImport.ImporterAsync(new OptionsImport(v2.Connexion, presse) { Regles = [new Domaine("mas", new TableImport("mas.Ligne", "SELECT MAS_ID AS IdV2, MAS_TEXTE AS Texte FROM dbo.MASSE WHERE MAS_ID <> 7", "SELECT COUNT(*) FROM dbo.MASSE")
    { Origine = new OrigineV2("MASSE", "MAS_ID", [new("MAS_TEXTE", "Texte")]) })] });
Exiger(masseRefusee.Etat == "Ecart" && masseRefusee.Ecarts.Any(e => e.Controle == "lignes") && await Valeur(v3.Connexion, "SELECT COUNT(*) FROM mas.Ligne;") is 0,
       $"U. un import refuse apres {volume} lignes ecrites est annule jusqu'au bout et dit ses ecarts, pas un delai expire ({masseRefusee.Etat}, {masseRefusee.Ecarts.Count} ecart(s), {masseRefusee.Motif})");
await Executer(v3.Connexion, "DROP TABLE mas.Ligne;");
await Executer(v2.Connexion, "DROP TABLE dbo.MASSE;");

// Le domaine « mot » est importe, puis declare une liste de plus (MotifU) ; « gui », deja importe, se met a la viser. Refaire « gui » seul rejetait chaque ligne.
await Executer(v2.Connexion, """
    CREATE TABLE dbo.SORTEU (SOR_CODE varchar(10) NOT NULL PRIMARY KEY, SOR_LIB varchar(40) NOT NULL);
    CREATE TABLE dbo.MOTIFU (MOT_CODE varchar(10) NOT NULL PRIMARY KEY, MOT_LIB varchar(40) NOT NULL);
    CREATE TABLE dbo.GUICHETU (GUI_ID int NOT NULL PRIMARY KEY, GUI_MOTIF varchar(10) NULL);
    INSERT INTO dbo.SORTEU VALUES ('A', 'Une sorte');
    INSERT INTO dbo.MOTIFU VALUES ('RSMAUTRE', 'Autre'), ('ENJF', 'Enjoint');
    INSERT INTO dbo.GUICHETU VALUES (1, 'RSMAUTRE'), (2, 'ENJF'), (3, NULL);
    """);
await Executer(v3.Connexion, "CREATE SCHEMA mot;");
await Executer(v3.Connexion, "CREATE SCHEMA gui;");
await Executer(v3.Connexion, """
    CREATE TABLE mot.SorteU (Code nvarchar(10) NOT NULL CONSTRAINT PK_SorteU PRIMARY KEY, Libelle nvarchar(40) NOT NULL);
    CREATE TABLE mot.MotifU (Code nvarchar(10) NOT NULL CONSTRAINT PK_MotifU PRIMARY KEY, Libelle nvarchar(40) NOT NULL);
    CREATE TABLE gui.LigneU (Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_LigneU PRIMARY KEY, IdV2 int NULL, Motif nvarchar(10) NULL CONSTRAINT FK_LigneU_MotifU REFERENCES mot.MotifU (Code));
    CREATE UNIQUE INDEX UX_LigneU_IdV2 ON gui.LigneU (IdV2) WHERE IdV2 IS NOT NULL;
    """);
TableImport ListeU(string cible, string table, string p) => new(cible, $"SELECT {p}_CODE AS Code, {p}_LIB AS Libelle FROM dbo.{table}", $"SELECT COUNT(*) FROM dbo.{table}")
    { Origine = new OrigineV2(table, $"{p}_CODE", [new($"{p}_CODE", "Code"), new($"{p}_LIB", "Libelle")]) };
var guichetHier = new TableImport("gui.LigneU", "SELECT GUI_ID AS IdV2 FROM dbo.GUICHETU", "SELECT COUNT(*) FROM dbo.GUICHETU")
    { Origine = new OrigineV2("GUICHETU", "GUI_ID", []) { ColonnesEcartees = [new("GUI_MOTIF", "les motifs arrivent plus tard", ColonneEcartee.Toutes)] } };
var guichet = new TableImport("gui.LigneU", "SELECT GUI_ID AS IdV2, GUI_MOTIF AS Motif FROM dbo.GUICHETU", "SELECT COUNT(*) FROM dbo.GUICHETU")
    { Origine = new OrigineV2("GUICHETU", "GUI_ID", [new("GUI_MOTIF", "Motif")]), Liens = [new LienImport("Motif", "SELECT GUI_ID, GUI_MOTIF FROM dbo.GUICHETU")] };
(code, sortie) = await Essai([new Domaine("mot", ListeU("mot.SorteU", "SORTEU", "SOR")), new Domaine("gui", guichetHier)]);
if (code != 0) Console.WriteLine(sortie);
IReglesImport[] grandis = [new Domaine("mot", ListeU("mot.SorteU", "SORTEU", "SOR"), ListeU("mot.MotifU", "MOTIFU", "MOT")), new Domaine("gui", guichet)];
var (codeSansListe, sortieSansListe) = await Essai(grandis, "--refaire", "--domaines", "gui");
Exiger(code == 0 && codeSansListe == 2 && sortieSansListe.Contains("gui.LigneU.Motif -> mot.MotifU") && sortieSansListe.Contains("--domaines mot, sans --refaire") && !sortieSansListe.Contains("aucune ligne de mot.MotifU"),
       $"U. refaire « gui » quand « mot » n'a pas importe sa liste nouvelle : refuse avant d'ecrire, le domaine et la table manquants nommes, aucune ligne rejetee (code {codeSansListe}, attendu 2)");
Montrer(sortieSansListe, "gui.LigneU");
var aCompleter = await MoteurImport.DomainesACompleterAsync(v3.Connexion, ["gui"], grandis);
var listeArrivee = await MoteurImport.ImporterAsync(new OptionsImport(v2.Connexion, v3.Connexion) { SeulementNouveaux = true, Domaines = aCompleter, Regles = grandis });
(code, sortie) = await Essai(grandis, "--refaire", "--domaines", "gui");
if (code != 0) Console.WriteLine(sortie);
Exiger(aCompleter.SequenceEqual(["mot"]) && listeArrivee.Etat == "Fini" && listeArrivee.Tables.Select(t => t.TableV3).SequenceEqual(["mot.MotifU"]) && code == 0
       && await Texte(v3.Connexion, "SELECT STRING_AGG(CONCAT(IdV2, ':', Motif), ',') WITHIN GROUP (ORDER BY IdV2) FROM gui.LigneU;") == "1:RSMAUTRE,2:ENJF,3:"
       && (await MoteurImport.DomainesACompleterAsync(v3.Connexion, ["gui"], grandis)).Count == 0,
       $"U. le domaine a completer est trouve ({string.Join(", ", aCompleter)}), sa liste nouvelle seule importee, puis « gui » refait avec ses motifs (code {code})");
Exiger((await MoteurImport.DomainesARefaireAsync(v3.Connexion, ["mot"], grandis)).SequenceEqual(["mot", "gui"]) && (await MoteurImport.DomainesARefaireAsync(v3.Connexion, ["gui"], grandis)).SequenceEqual(["gui"]),
       "U. refaire « mot » demande aussi « gui », deja importe et qui le vise ; refaire « gui » ne demande que lui");
// Un domaine declare apres la preparation du jeu (« fac », 31/12/2026) : il n'est demande que si une table refaite le vise.
await Executer(v3.Connexion, "CREATE SCHEMA neu;");
await Executer(v3.Connexion, "CREATE TABLE neu.CaseU (Code nvarchar(10) NOT NULL CONSTRAINT PK_CaseU PRIMARY KEY, Libelle nvarchar(40) NOT NULL);");
IReglesImport[] avecNeuf = [.. grandis, new Domaine("neu", ListeU("neu.CaseU", "SORTEU", "SOR"))];
var sansVisee = await MoteurImport.DomainesARefaireAsync(v3.Connexion, ["gui"], avecNeuf);
await Executer(v3.Connexion, "ALTER TABLE gui.LigneU ADD CodeCase nvarchar(10) NULL CONSTRAINT FK_LigneU_CaseU REFERENCES neu.CaseU (Code);");
var neufVise = await MoteurImport.DomainesARefaireAsync(v3.Connexion, ["gui"], avecNeuf);
var deProche = await MoteurImport.DomainesARefaireAsync(v3.Connexion, ["mot"], avecNeuf);
Exiger(sansVisee.SequenceEqual(["gui"]) && neufVise.SequenceEqual(["gui", "neu"]) && deProche.SequenceEqual(["mot", "gui", "neu"]),
       $"U. un domaine jamais importe s'importe avec celui qui le vise, jamais sinon ({string.Join(",", sansVisee)} ; {string.Join(",", neufVise)} ; {string.Join(",", deProche)})");
await Executer(v3.Connexion, "ALTER TABLE gui.LigneU DROP CONSTRAINT FK_LigneU_CaseU; ALTER TABLE gui.LigneU DROP COLUMN CodeCase; DROP TABLE neu.CaseU;");
await Executer(v3.Connexion, "DROP SCHEMA neu;");

await VerrousRefaire.JouerAsync(migrations, Exiger);

Exiger(await Valeur(v2.Connexion, "SELECT COUNT(*) FROM sys.databases WHERE source_database_id = DB_ID();") is 0 && await Etat() == etatBon
       && (await Outil(Bases("--controle-seul"))).Code == 0,
       "fin : aucun instantane laisse, la base V3 egale a la V2 (controle seul sans ecart)");

Console.WriteLine();
Console.WriteLine($"Contre-epreuves rouges a l'import : {string.Join(", ", rouges)}.");
Console.WriteLine(echecs.Count == 0
    ? $"ImportCheck : {controles} controles, 0 echec — import, controle des ecarts, et ses contre-epreuves rouges ({string.Join(", ", rouges.Select(r => r.Split(" (code")[0]).Distinct())})."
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

/// <summary>Un domaine d'essai compose sur place (sections H a L). Une structure : la decouverte par reflexion ne prend que des classes.</summary>
public readonly record struct Domaine(string Schema, params TableImport[] Regles) : IReglesImport
{
    string IReglesImport.Domaine => Schema;
    IEnumerable<TableImport> IReglesImport.Tables => Regles;
}

/// <summary>Les defauts que le banc reinjecte dans la regle d'essai (contre-epreuves) ; null : la regle juste. Tous sont dans la SOURCE de l'import
/// (la carte reste juste), sauf SansSomme et SansIdV2.</summary>
public enum Defaut
{
    LignePerdue, MontantChange, NumeroChange, TexteTronque, DateDecalee, HeurePerdue, ColonnesInversees, BlancPerdu, ConversionNonDeclaree, SansSomme, SansIdV2,
}

/// <summary>
/// LE DOMAINE D'ESSAI « ess », declare ici et nulle part ailleurs : exemple complet d'une declaration de domaine
/// (Serveur/Import/ReglesImport.cs). La source rend les colonnes de la cible par leur nom (alias), IdV2 compris ; le lien IdClient rend
/// l'IdV2 du client, que le moteur traduit ; l'origine nomme la colonne V2 de chaque colonne, et ses conversions voulues ; chaque controle relit
/// la V2 par son propre SELECT.
/// </summary>
public sealed record CarteEssai(string V2, string V3, string CleV2, (string V2, string V3)[] Colonnes) : CarteTable(V2, V3, CleV2, Colonnes)
{
    public override string Schema => "fus";
}

public sealed class DomaineEssai : IReglesImport
{
    public static Defaut? Defaut { get; set; }

    /// <summary>Le domaine grandi (section G) : une table de plus, ess.Note.</summary>
    public static bool AvecNote { get; set; }

    public string Domaine => "ess";

    public IEnumerable<TableImport> Tables
    {
        get
        {
            static string Si(Defaut defaut, string faux, string juste) => Defaut == defaut ? faux : juste;
            var nom = Si(global::Defaut.TexteTronque, "LEFT(CLI_NOM, 10)", "CLI_NOM");
            var ville = Si(global::Defaut.ColonnesInversees, "CLI_PAYS", "CLI_VILLE");
            var pays = Si(global::Defaut.ColonnesInversees, "CLI_VILLE", "CLI_PAYS");
            var note = Si(global::Defaut.BlancPerdu, "RTRIM(NULLIF(CLI_NOTE, ''))", Conversion.VideEnNull.Sql("CLI_NOTE"));
            yield return new TableImport("ess.Client",
                $"SELECT CLI_ID AS IdV2, {nom} AS Nom, {ville} AS Ville, {pays} AS Pays, {Conversion.OuiNon.Sql("CLI_ACTIF")} AS EstActif, {note} AS Note FROM dbo.CLIENT",
                "SELECT COUNT(*) FROM dbo.CLIENT")
            {
                Origine = new OrigineV2("CLIENT", "CLI_ID",
                [
                    new("CLI_NOM", "Nom"), new("CLI_VILLE", "Ville"), new("CLI_PAYS", "Pays"), new("CLI_ACTIF", "EstActif", Conversion.OuiNon),
                    new("CLI_NOTE", "Note", Defaut == global::Defaut.ConversionNonDeclaree ? null : Conversion.VideEnNull),
                ]),
            };
            var numero = Si(global::Defaut.NumeroChange, "CASE WHEN FACT_ID = 7 THEN FACT_NUMERO + 'B' ELSE FACT_NUMERO END", "FACT_NUMERO");
            var montant = Si(global::Defaut.MontantChange, "CASE WHEN FACT_ID = 7 THEN FACT_MONTANT + 0.01 ELSE FACT_MONTANT END", "FACT_MONTANT");
            var date = Si(global::Defaut.HeurePerdue, "CAST(FACT_DATE AS date)", "FACT_DATE");
            var echeance = Si(global::Defaut.DateDecalee, "DATEADD(day, 1, FACT_ECHEANCE)", "FACT_ECHEANCE");
            yield return new TableImport("ess.Facture",
                $"SELECT FACT_ID AS IdV2, {numero} AS NumeroFacture, FACT_CLIENT AS IdClient, {montant} AS MontantTtc, {date} AS DateFacture, {echeance} AS Echeance " +
                $"FROM dbo.FACTURE{Si(global::Defaut.LignePerdue, " WHERE FACT_ID <> 7", "")}",
                "SELECT COUNT(*) FROM dbo.FACTURE")
            {
                Origine = new OrigineV2("FACTURE", "FACT_ID",
                    [new("FACT_NUMERO", "NumeroFacture"), new("FACT_CLIENT", "IdClient"), new("FACT_MONTANT", "MontantTtc"), new("FACT_DATE", "DateFacture"), new("FACT_ECHEANCE", "Echeance")]),
                Sommes = Defaut == global::Defaut.SansSomme ? [] : [new ControleColonne("MontantTtc", "SELECT SUM(FACT_MONTANT) FROM dbo.FACTURE")],
                Numeros = [new ControleColonne("NumeroFacture", "SELECT FACT_NUMERO FROM dbo.FACTURE")],
                Liens = [new LienImport("IdClient", "SELECT FACT_ID, FACT_CLIENT FROM dbo.FACTURE")],
            };
            if (AvecNote)
                yield return new TableImport("ess.Note", "SELECT NOTE_ID AS IdV2, NOTE_TEXTE AS Texte, NOTE_CLIENT AS IdClient FROM dbo.NOTE", "SELECT COUNT(*) FROM dbo.NOTE")
                {
                    Origine = new OrigineV2("NOTE", "NOTE_ID", [new("NOTE_TEXTE", "Texte"), new("NOTE_CLIENT", "IdClient")]),
                    Liens = [new LienImport("IdClient", "SELECT NOTE_ID, NOTE_CLIENT FROM dbo.NOTE")],
                };
            if (Defaut == global::Defaut.SansIdV2)
                yield return new TableImport("ess.SansIdV2", "SELECT CLI_NOM AS Nom FROM dbo.CLIENT", "SELECT COUNT(*) FROM dbo.CLIENT")
                    { Origine = new OrigineV2("CLIENT", "CLI_ID", [new("CLI_NOM", "Nom")]) { EstComplement = true } };
        }
    }
}
