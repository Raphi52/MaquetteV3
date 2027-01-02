extern alias copie;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using RecopieTransfertCheck;
using RigV3.Base;
using copie::RigV3.Outils.Copie;
using RigV3.Repetition;
using RigV3.Serveur.Import;
using RigV3.Serveur.Recopie;

// Banc du complement des bases de dev en place (Outils/Repetition/CompleterCopie.cs, Outils/Copie/Complement.cs ; lot 2 du plan-000b8029, 17/12/2026).
// Une source jetable tiree de RIG_DEV, sa copie reduite a 100 lignes par table et la base V3 faite depuis elle ; puis la vie continue des deux
// cotes (lignes neuves de la source, lignes creees dans l'application), et l'elargissement change.
//
//  1. Contre-epreuve : avant, la copie n'a pas toutes les actions du dossier dont une demande attend.
//  2. Un essai joue tout et ne change aucune ligne.
//  3. Le complement : les actions du dossier sont les memes dans la source, la copie et la base V3, une correspondance par ligne ; les racines
//     se lisent dans la copie ET dans la base V3 (une demande creee dans l'application) ; une ligne nee apres la photo n'entre pas, sauf le
//     parent qu'une ligne exige ; une ligne dont l'application a pris l'identifiant entre dans la copie mais pas dans la base V3, qui la note
//     rejetee ; celle qui la vise y entre avec ce lien vide et note ;
//     de meme pour un numero que l'application a donne dans une table neuve (rcs.Depot) ;
//     l'annotation d'une fiche, une demande et une preference changees dans la base V3 restent ; les cles de la copie sont toujours verifiees.
//  4. Un second passage n'ajoute rien ; sans l'imposer, il n'est meme pas joue.
//  4 bis. L'IMPORT D'UN JEU ELARGI (lot 25 du plan-ed72ac5b, 23/12/2026), avec les vraies regles du serveur : importe avant l'elargissement, complete apres ; les
//     actions ajoutees sont dans rcs.Action, ce que l'application a cree et corrige dans les tables neuves reste, le depot dont elle a pris le numero en
//     recoit un neuf ; un second passage n'importe rien. La vraie commande « donnees-dev » : code 0 ; un import refuse : code 3, sa raison dite.
//  5. Une base V3 faite avant une migration la recoit, avec les valeurs qu'elle attend de la copie (DonneesDev.MettreAJourAsync, SOC-024) ; une
//     migration refusee est dite, et rien ne change.
// Il lui faut « docker compose up -d » et l'acces en lecture a RIG_DEV (autre serveur : RIGV3_RIG_DEV).

var racine = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../"));
var migrations = Path.Combine(racine, "Base", "migrations");
var rigDev = Environment.GetEnvironmentVariable("RIGV3_RIG_DEV") is { Length: > 0 } c0 ? c0 :
    @"Server=SQL-DEV\DEV;Database=RIG_DEV;Integrated Security=True;Encrypt=True;TrustServerCertificate=True;ApplicationIntent=ReadOnly;Connect Timeout=20";
var echecs = 0;
void Exiger(bool ok, string quoi)
{
    Console.WriteLine((ok ? "OK   " : "ECHEC") + " : " + quoi);
    if (!ok) echecs++;
}
void Info(string quoi) => Console.WriteLine("        " + quoi);
async Task<List<string>> Lignes(string chaine, string sql)
{
    await using var cn = new SqlConnection(chaine);
    await cn.OpenAsync();
    await using var cmd = new SqlCommand(sql, cn) { CommandTimeout = 600 };
    await using var l = await cmd.ExecuteReaderAsync();
    var lignes = new List<string>();
    while (await l.ReadAsync()) lignes.Add(string.Join("|", Enumerable.Range(0, l.FieldCount).Select(i => Convert.ToString(l.GetValue(i)))));
    return lignes;
}
async Task<int> Nombre(string chaine, string sql) => int.Parse((await Lignes(chaine, sql)) is [{ Length: > 0 } v, ..] ? v : "0");
async Task Executer(string chaine, string sql)
{
    await using var cn = new SqlConnection(chaine);
    await cn.OpenAsync();
    await using var cmd = new SqlCommand(sql, cn) { CommandTimeout = 600 };
    await cmd.ExecuteNonQueryAsync();
}
// Une ligne de plus, pareille a une autre, sous un identifiant choisi (null : le suivant de la table). Rend son identifiant.
async Task<int> Cloner(string chaine, string table, string cle, int modele, int? id)
{
    var colonnes = await Lignes(chaine, $"SELECT QUOTENAME(name) FROM sys.columns WHERE object_id = OBJECT_ID('{table}') AND is_computed = 0 AND name <> '{cle}' ORDER BY column_id");
    var liste = string.Join(", ", colonnes);
    return await Nombre(chaine, id is { } i
        ? $"SET IDENTITY_INSERT {table} ON; INSERT INTO {table} ({cle}, {liste}) SELECT {i}, {liste} FROM {table} WHERE {cle} = {modele}; SET IDENTITY_INSERT {table} OFF; SELECT {i};"
        : $"INSERT INTO {table} ({liste}) SELECT {liste} FROM {table} WHERE {cle} = {modele}; SELECT CONVERT(int, SCOPE_IDENTITY());");
}

// ====================================================================================================
// 0. La source, sa copie reduite, la base V3 faite depuis elle
// ====================================================================================================
var regles = ReglesTransfert.Decouvrir().Regles;
// Les listes de codes du modele neuf, en entier comme dans un vrai jeu : tronquees, une ligne qui porte un code absent serait un ecart de l'import (4 bis).
var listes = ModeleNeuf.Tables.Where(t => t.EstListe || t.Schema == "ref").Select(t => t.V2)
    // fix-ok: cause mesuree le 02/01/2027 -- les types d'annonce sont des codes, mais deux tables de RIG v2 en font une (EstUneSource, ReglesAnnonces.cs) : hors des listes, TYPE_BODACC (173 codes)
    // etait coupee a 100 et 111 annonces sur 352 rejetees. La vraie preparation la prend en entier (PreparationDonneesDev.TablesDesTarifs).
    .Append("TYPE_BODACC").Append("TYPE_JAL").ToList();
var entieres = regles.Where(r => r.Sorte == SorteRegle.Reprise).Select(r => r.Table).Append("CATEGORIE").Append("REGISTRE_AUTHENTIQUE").Concat(listes).ToList();   // le registre : une inscription le vise sans cle dans RIG v2, l'extrait et la copie reduite ne le suivent pas
// Les tables que l'import lit sans les reprendre ligne a ligne, jointes a une autre : le transfert ne les nomme plus, l'extrait les oubliait (PARAM_EDITIONS, le nom du greffe sur ses documents,
// joint a INFO_GREFFE : ReglesReferentiels.cs ; import interrompu, 02/01/2027).
var deRigDev = (await Lignes(rigDev, "SELECT name FROM sys.tables WHERE schema_id = SCHEMA_ID('dbo')")).ToHashSet(StringComparer.OrdinalIgnoreCase);
var luesParLImport = DomainesImport.Lire(DomainesImport.Decouvrir()).Regles.SelectMany(r => Regex.Matches(r.Table.Source, @"\bdbo\.\[?(\w+)").Select(m => m.Groups[1].Value)).Where(deRigDev.Contains);
const string Dossiers = "SELECT TOP (60) ACTRC_ID_DSRCS FROM dbo.ACTION_RCS WHERE ACTRC_ID_DSRCS IS NOT NULL AND ACTRC_ID_DPTRC IS NOT NULL GROUP BY ACTRC_ID_DSRCS " +
                        "HAVING COUNT(*) BETWEEN 12 AND 20 ORDER BY ACTRC_ID_DSRCS";
var extraits = ExtraitRigDev.Completer(new Dictionary<string, string>
{
    ["DOSSIER_RCS"] = $"SELECT * FROM dbo.DOSSIER_RCS WHERE DSSRC_ID_DSRCS IN ({Dossiers})",
    ["ACTION_RCS"] = $"SELECT * FROM dbo.ACTION_RCS WHERE ACTRC_ID_DSRCS IN ({Dossiers})",
    ["DEMANDE"] = "SELECT TOP (300) * FROM dbo.DEMANDE WHERE DMND_ID_AFFRE IS NOT NULL ORDER BY DMND_ID_DMND DESC",
    // Le depot qui porte chaque demande de renvoi (12 dans RIG_DEV) : la V3 n'en a pas sans depot, la vraie preparation le suit aussi (Elargissement.Enfants).
    ["DEMAT_TRIBUNAL_DIGITAL_CREFO"] = "SELECT * FROM dbo.DEMAT_TRIBUNAL_DIGITAL_CREFO WHERE DTDCREFO_ID_DTDREN IS NOT NULL",
}, entieres, regles.Select(r => r.Table).Concat(luesParLImport));
// Les liens que RIG v2 ne declare pas et que la V3 verifie (l'adresse d'un creancier, lot 28 du plan-ed72ac5b) : ceux de la vraie preparation. Sans eux, l'extrait
// n'a pas l'adresse et l'import refuse le registre (18 creanciers du repertoire sur 20, 26/12/2026).
var liensSansCle = PreparationDonneesDev.Elargissement.LiensNonDeclares;
var sansCle = liensSansCle.Where(l => l.ColonnesEnfant.Length == 1).Select(l => (l.Enfant, l.ColonnesEnfant[0], l.Parent, l.ColonnesParent[0])).ToList();
await using var source = await BaseJetable.CreerAsync("CompleterCopieSource");
try
{
    var extrait = await ExtraitRigDev.ConstruireAsync(rigDev, source.Connexion, entieres, extraits, _ => { }, liensNonDeclares: sansCle);
    Info($"source jetable : {extrait.Lignes.Values.Sum()} lignes dans {extrait.Lignes.Count} tables, {extrait.Cles} cles");
}
catch (SqlException e)
{
    Exiger(false, $"RIG_DEV lisible : {e.Message} -- il faut l'acces en lecture a SQL-DEV\\DEV (ou RIGV3_RIG_DEV)");
    return 1;
}
// Les deux dossiers aux actions les plus tardives : hors des 100 premieres lignes de la copie. L'un attend dans la source, l'autre dans l'application.
var duBanc = await Lignes(source.Connexion, "SELECT TOP (2) ACTRC_ID_DSRCS FROM dbo.ACTION_RCS WHERE ACTRC_ID_DPTRC IS NOT NULL GROUP BY ACTRC_ID_DSRCS HAVING COUNT(*) >= 12 ORDER BY MIN(ACTRC_ID_ACTRC) DESC");
var (attendu, deLApplication) = (int.Parse(duBanc[0]), int.Parse(duBanc[1]));
var premieres = await Lignes(source.Connexion, "SELECT TOP (3) DMND_ID_DMND FROM dbo.DEMANDE ORDER BY DMND_ID_DMND");
await Executer(source.Connexion, "UPDATE dbo.DEMANDE SET DMND_ETAT_DEMANDE = 'T', DMND_EN_COURS = 0, DMND_ID_DSRCS = NULL; " +
                                 $"UPDATE dbo.DEMANDE SET DMND_ETAT_DEMANDE = 'Q', DMND_ID_DSRCS = {attendu} WHERE DMND_ID_DMND = {premieres[0]}; " +
                                 $"UPDATE dbo.DEMANDE SET DMND_ID_DSRCS = {deLApplication} WHERE DMND_ID_DMND = {premieres[1]};");

var dossierRapport = Path.Combine(Path.GetTempPath(), "rigv3-completer-" + Guid.NewGuid().ToString("N")[..8]);
var rep = (await Repetition.RepeterAsync(new OptionsRepetition
{
    Sources = [source.Connexion], DossierRapport = dossierRapport, DossierMigrations = migrations, MaxLignes = 100,
    TablesEntieres = [.. PreparationDonneesDev.TablesDuSocle(), "REGISTRE_AUTHENTIQUE", .. listes], Garder = true, Elargir = new() { LiensNonDeclares = liensSansCle },
})).Bases.Single();
string Chaine(string nom) => new SqlConnectionStringBuilder(source.Connexion) { InitialCatalog = nom }.ConnectionString;
try
{
    if (rep is not { Etat: "fini", Copie: { } nomCopie, BaseV3: { } nomV3 })
    {
        Exiger(false, $"la copie et la base V3 du banc sont faites ({rep.Etat} : {rep.Motif})");
        return 1;
    }
    var (copie, v3) = (Chaine(nomCopie), Chaine(nomV3));

    // L'import a sens unique du jeu tel qu'il est prepare, avant tout elargissement (4 bis).
    var suivi = new List<string>();
    async Task<string?> Importer()
    {
        suivi.Clear();
        try { await PreparationDonneesDev.ImporterAsync(copie, v3, suivi.Add, CancellationToken.None); return null; }
        catch (ImportRefuse e) { return e.Message; }
    }
    var premierImport = await Importer();
    Exiger(premierImport is null, $"le jeu du banc est importe dans les tables neuves ({premierImport ?? suivi.LastOrDefault()})");
    if (premierImport is not null) foreach (var l in suivi.Where(l => l.Contains("rejet : ")).Concat(suivi.Where(l => l.Contains("ecart : ")).DistinctBy(l => l.Split(" — ")[0])).Concat(suivi.Where(l => l.Contains("pile")))) Info(l);   // les rejets d'abord : ils disent la cause des ecarts ; puis un ecart par table

    // ====================================================================================================
    // La vie apres la photo
    // ====================================================================================================
    string Actions(string table, int dossier) => $"SELECT COUNT(*) FROM {(table == "rec" ? "rec.ActionRegistre WHERE IdDossier" : "dbo.ACTION_RCS WHERE ACTRC_ID_DSRCS")} = {dossier}";
    var avantPhoto = await Nombre(source.Connexion, Actions("dbo", attendu));
    var modele = await Nombre(source.Connexion, $"SELECT TOP (1) ACTRC_ID_ACTRC FROM dbo.ACTION_RCS WHERE ACTRC_ID_DSRCS = {attendu} AND ACTRC_ID_DPTRC IS NOT NULL ORDER BY ACTRC_ID_ACTRC DESC");
    var actionNeuve = await Cloner(source.Connexion, "dbo.ACTION_RCS", "ACTRC_ID_ACTRC", modele, null);
    // Une action d'avant la photo, rattachee depuis a un depot plus recent qu'elle : le parent entre.
    var depotNeuf = await Cloner(source.Connexion, "dbo.DEPOT_RCS", "DPTRC_ID_DPTRC", await Nombre(source.Connexion, $"SELECT ACTRC_ID_DPTRC FROM dbo.ACTION_RCS WHERE ACTRC_ID_ACTRC = {modele}"), null);
    await Executer(source.Connexion, $"UPDATE dbo.ACTION_RCS SET ACTRC_ID_DPTRC = {depotNeuf} WHERE ACTRC_ID_ACTRC = {modele}");
    // Une demande de la source que la copie n'a pas, dont l'application a pris l'identifiant, et une autre qui la vise (demande mere).
    var absentes = await Lignes(copie, $"SELECT TOP (3) s.DMND_ID_DMND FROM [{source.Nom}].dbo.DEMANDE s WHERE NOT EXISTS (SELECT 1 FROM dbo.DEMANDE c WHERE c.DMND_ID_DMND = s.DMND_ID_DMND) ORDER BY 1");
    var (prise, fille, libre) = (int.Parse(absentes[0]), int.Parse(absentes[1]), int.Parse(absentes[2]));
    await Executer(source.Connexion, $"UPDATE dbo.DEMANDE SET DMND_ID_DMND_MERE = {prise} WHERE DMND_ID_DMND = {fille}; UPDATE dbo.DEMANDE SET DMND_ID_DMND_MERE = NULL WHERE DMND_ID_DMND IN ({prise}, {libre});");
    await Cloner(v3, "v2.DEMANDE", "DMND_ID_DMND", int.Parse(premieres[1]), prise);
    // L'application : cette demande attend sur un autre dossier ; une demande, une fiche et une preference changees.
    await Executer(v3, $"""
        UPDATE v2.DEMANDE SET DMND_ETAT_DEMANDE = 'Q', DMND_ID_DSRCS = {deLApplication}, DMND_NOM = 'CREEE PAR L''APPLICATION' WHERE DMND_ID_DMND = {prise};
        UPDATE v2.DEMANDE SET DMND_NOM = 'CHANGEE PAR L''APPLICATION' WHERE DMND_ID_DMND = {premieres[2]};
        UPDATE rec.DossierRcs SET NumeroArchivage = 'BANC' WHERE Id = {attendu};
        INSERT INTO soc.Preference (IdCompte, Nom, Valeur, ModifieSur) SELECT TOP (3) Id, 'onglets', CONCAT('onglets de ', Id), 'BANC' FROM soc.Compte ORDER BY Id;
        """);
    // Les tables neuves aussi : une action corrigee, une adresse creee sur un pays, et un depot cree, qui prend le numero du depot neuf de la source.
    await Executer(v3, $"""
        UPDATE rcs.Action SET NumeroArrivee = 'BANC' WHERE Id = (SELECT MIN(Id) FROM rcs.Action);
        INSERT INTO rcs.Adresse (NomVoie, Pays) SELECT N'CREEE PAR L''APPLICATION', MIN(Code) FROM ref.Pays;
        INSERT INTO rcs.Depot (NumeroDepot, DateDepot, CategorieDepot) SELECT N'BANC', '2026-12-23', MIN(Code) FROM rcs.CategorieDepot;
        """);
    const string DeLApplication = "SELECT Id, NumeroArrivee FROM rcs.Action WHERE NumeroArrivee = 'BANC' UNION ALL SELECT Id, CONCAT(NomVoie, Pays) FROM rcs.Adresse WHERE IdV2 IS NULL UNION ALL SELECT Id, NumeroDepot FROM rcs.Depot WHERE IdV2 IS NULL";
    var neuvesDeLApplication = await Lignes(v3, DeLApplication);
    const string Preferences = "SELECT IdCompte, Nom, Valeur, CONVERT(varchar(30), ModifieLe, 126), ModifieSur FROM soc.Preference ORDER BY IdCompte, Nom";
    var preferences = await Lignes(v3, Preferences);
    const string NonVerifiees = "SELECT name FROM sys.foreign_keys WHERE is_not_trusted = 1 UNION ALL SELECT name FROM sys.check_constraints WHERE is_not_trusted = 1";
    var nonVerifieesAvant = await Lignes(copie, NonVerifiees);

    var elargir = new ElargissementCopie
    {
        Cas = [new("demandes choisies", "DEMANDE", $"DMND_ID_DMND IN ({prise}, {fille}, {libre})", 10)],
        Grappes =
        [
            new("dossiers des demandes qui attendent", "DOSSIER_RCS", "SELECT d.DMND_ID_DSRCS FROM dbo.DEMANDE AS d WHERE d.DMND_ETAT_DEMANDE = 'Q'",
                [new("actions", "ACTION_RCS", $"ACTRC_ID_DSRCS IN ({GrappeCopie.Marque})", 1000)]),
        ],
    };
    Task<BilanComplement?> Completer(bool forcer = false, bool essai = false) => CompleterCopie.CompleterAsync(new OptionsCompleter
    {
        Source = source.Connexion, Copie = copie, BaseV3 = v3, Elargir = elargir, Forcer = forcer, Essai = essai,
    });
    // Toutes les lignes de toutes les tables de donnees des deux bases : leur nombre et leur empreinte.
    async Task<List<string>> Etat(string chaine)
    {
        var tables = await Lignes(chaine, "SELECT QUOTENAME(SCHEMA_NAME(schema_id)) + '.' + QUOTENAME(name) FROM sys.tables WHERE is_ms_shipped = 0 ORDER BY 1");
        return await Lignes(chaine, string.Join(" UNION ALL ", tables.Select(t => $"SELECT '{t}', COUNT_BIG(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM {t}")) + " ORDER BY 1");
    }

    // ====================================================================================================
    // 1. et 2. Avant ; un essai
    // ====================================================================================================
    var (copieAvant, v3Avant) = (await Nombre(copie, Actions("dbo", attendu)), await Nombre(v3, Actions("rec", deLApplication)));
    Exiger(avantPhoto >= 12 && copieAvant < avantPhoto && v3Avant < await Nombre(source.Connexion, Actions("dbo", deLApplication)),
        $"contre-epreuve : avant le complement, {copieAvant} des {avantPhoto} actions du dossier {attendu} sont dans la copie ; {v3Avant} de celles du dossier {deLApplication} dans la base V3");
    var (etatCopie, etatV3) = (await Etat(copie), await Etat(v3));
    var essai = await Completer(essai: true);
    var change = (await Etat(copie)).Except(etatCopie).Concat((await Etat(v3)).Except(etatV3)).ToList();
    Exiger(essai is { Copie: > 0 } && change.Count == 0 && (await CompleterCopie.NonRecusAsync(copie, elargir, CancellationToken.None)).Count == 2
           && (await Lignes(copie, NonVerifiees)).SequenceEqual(nonVerifieesAvant),
        $"un essai joue {essai?.Copie} ajouts puis les annule : les cles de la copie sont toujours verifiees, aucune des {etatCopie.Count + etatV3.Count} tables n'a change{(change.Count == 0 ? "" : " SAUF " + string.Join(", ", change.Take(5)))}");

    // ====================================================================================================
    // 3. Le complement
    // ====================================================================================================
    var bilan = (await Completer())!;
    foreach (var t in bilan.Tables) Info($"{t.Table} : +{t.Copie} / +{t.V3}, {t.Refusees} rejetee(s)");
    foreach (var d in new[] { attendu, deLApplication })
    {
        var voulues = await Lignes(source.Connexion, $"SELECT ACTRC_ID_ACTRC, ACTRC_ID_DPTRC FROM dbo.ACTION_RCS WHERE ACTRC_ID_DSRCS = {d} AND ACTRC_ID_ACTRC <> {actionNeuve} ORDER BY 1");
        var (enCopie, enV3) = (await Lignes(copie, $"SELECT ACTRC_ID_ACTRC, ACTRC_ID_DPTRC FROM dbo.ACTION_RCS WHERE ACTRC_ID_DSRCS = {d} ORDER BY 1"),
                               await Lignes(v3, $"SELECT Id, IdDepot FROM rec.ActionRegistre WHERE IdDossier = {d} ORDER BY 1"));
        // Le numero du depot neuf est celui d'un depot que l'application a cree dans rcs.Depot : garde, le lien rattacherait l'action a ce depot-la.
        var voulues3 = voulues.Select(l => l == $"{modele}|{depotNeuf}" ? $"{modele}|" : l);
        Exiger(voulues.Count >= 12 && voulues.SequenceEqual(enCopie) && voulues3.SequenceEqual(enV3),
            $"le dossier {d}, dont une demande attend dans {(d == attendu ? "la copie" : "la base V3 seule")} : {voulues.Count} actions dans la source, {enCopie.Count} dans la copie, {enV3.Count} dans la base V3, les memes");
    }
    Exiger(await Nombre(source.Connexion, $"SELECT COUNT(*) FROM dbo.ACTION_RCS WHERE ACTRC_ID_ACTRC = {actionNeuve}") == 1
           && await Nombre(copie, $"SELECT COUNT(*) FROM dbo.ACTION_RCS WHERE ACTRC_ID_ACTRC = {actionNeuve}") == 0
           && await Nombre(copie, $"SELECT COUNT(*) FROM dbo.DEPOT_RCS WHERE DPTRC_ID_DPTRC = {depotNeuf}") == 1 && await Nombre(v3, $"SELECT COUNT(*) FROM v2.DEPOT_RCS WHERE DPTRC_ID_DPTRC = {depotNeuf}") == 1,
        $"l'action {actionNeuve}, nee dans la source apres la photo, n'entre pas ; le depot {depotNeuf}, ne apres elle mais vise par une action d'avant, entre dans les deux bases");
    var demandes = $"SELECT DMND_ID_DMND, ISNULL(DMND_ID_DMND_MERE, 0), CASE DMND_NOM WHEN 'CREEE PAR L''APPLICATION' THEN 'application' ELSE 'RIG_DEV' END FROM {{0}}.DEMANDE WHERE DMND_ID_DMND IN ({prise}, {fille}, {libre}) ORDER BY 1";
    var (demandesCopie, demandesV3) = (await Lignes(copie, string.Format(demandes, "dbo")), await Lignes(v3, string.Format(demandes, "v2")));
    var rejets = await Lignes(v3, "SELECT TableV2, IdV2 FROM rec.Rejet");
    var liensVides = await Lignes(v3, $"SELECT IdV2, Colonnes, Valeur, Cause FROM rec.LienCasse WHERE TableV2 = 'DEMANDE' AND Colonnes = 'DMND_ID_DMND_MERE'");
    Exiger(demandesCopie.SequenceEqual([$"{prise}|0|RIG_DEV", $"{fille}|{prise}|RIG_DEV", $"{libre}|0|RIG_DEV"]) && demandesV3.SequenceEqual([$"{prise}|0|application", $"{fille}|0|RIG_DEV", $"{libre}|0|RIG_DEV"])
           && rejets.SequenceEqual([$"DEMANDE|{prise}"]) && liensVides.SequenceEqual([$"{fille}|DMND_ID_DMND_MERE|{prise}|sans equivalent dans la V3"])
           // Les trois demandes choisies, et les demandes parentes qu'exigent les actions completees : depuis le lot 5 du plan-72560f4a, la source a
           // plus de 400 tables et en tient davantage (29 le 19/12/2026, contre 3 avant) ; une seule est refusee, celle dont l'application a pris l'identifiant.
           && bilan.Tables.Single(t => t.Table == "DEMANDE") is { Refusees: 1 } dem && dem.Copie == dem.V3 + 1 && dem.Copie >= 3,
        $"la demande {prise}, dont l'application a pris l'identifiant, entre dans la copie ; la base V3 garde celle de l'application et la note rejetee ({string.Join(", ", rejets)}) ; " +
        $"la {fille}, qui la visait, y entre avec ce lien vide et note ({string.Join(", ", liensVides)}) ; copie {string.Join(", ", demandesCopie)} ; " +
        $"V3 {string.Join(", ", demandesV3)} ; DEMANDE au bilan {bilan.Tables.SingleOrDefault(t => t.Table == "DEMANDE")}");
    var lienPris = await Lignes(v3, $"SELECT IdV2, Valeur, Cause FROM rec.LienCasse WHERE TableV2 = 'ACTION_RCS' AND Colonnes = 'ACTRC_ID_DPTRC' AND Valeur = N'{depotNeuf}'");
    Exiger(lienPris.SequenceEqual([$"{modele}|{depotNeuf}|sans equivalent dans la V3"]),
        $"l'action {modele} vise le depot {depotNeuf}, un numero que l'application a donne a un depot a elle dans rcs.Depot : elle entre avec ce lien vide, et note ({string.Join(", ", lienPris)})");
    var correspondances = await Nombre(v3, $"SELECT COUNT(*) FROM rec.Correspondance k JOIN rec.ActionRegistre a ON k.TableV3 = 'rec.ActionRegistre' AND k.IdV3 = CONVERT(nvarchar(200), a.Id) WHERE a.IdDossier = {attendu}");
    Exiger(correspondances == avantPhoto && bilan.Copie == bilan.V3 + 1 && bilan.V3 > 0,
        $"chaque action a sa correspondance ({correspondances} sur {avantPhoto}) ; {bilan.Copie} lignes ajoutees a la copie, {bilan.V3} a la base V3");
    var nonVerifiees = (await Lignes(copie, NonVerifiees)).Except(nonVerifieesAvant).ToList();
    Exiger((await Lignes(v3, Preferences)).SequenceEqual(preferences) && preferences.Count == 3 && nonVerifiees.Count == 0
           && (await Lignes(v3, $"SELECT NumeroArchivage FROM rec.DossierRcs WHERE Id = {attendu}"))[0] == "BANC"
           && (await Lignes(v3, $"SELECT DMND_NOM FROM v2.DEMANDE WHERE DMND_ID_DMND = {premieres[2]}"))[0] == "CHANGEE PAR L'APPLICATION",
        $"les {preferences.Count} preferences, la fiche et la demande changees dans l'application sont intactes ; cles et contraintes que la copie ne verifie plus : {(nonVerifiees.Count == 0 ? "aucune" : string.Join(", ", nonVerifiees))} ({nonVerifieesAvant.Count} ne l'etaient pas avant)");

    async Task<int> Sauvegardes(params string[] noms) => await Nombre(Chaine("master"), "SELECT COUNT(*) FROM sys.dm_os_enumerate_filesystem(CONVERT(nvarchar(400), SERVERPROPERTY('InstanceDefaultBackupPath')), N'*_avant_complement.bak') " +
        $"WHERE file_or_directory_name IN ({string.Join(", ", noms.Select(n => $"N'{n}_avant_complement.bak'"))})");
    Exiger(await Sauvegardes(nomCopie, nomV3) == 2, "les deux bases, gardees, ont chacune leur sauvegarde d'avant le complement");

    // ====================================================================================================
    // 4. Un second passage
    // ====================================================================================================
    (etatCopie, etatV3) = (await Etat(copie), await Etat(v3));
    var second = await Completer(forcer: true);
    change = [.. (await Etat(copie)).Except(etatCopie), .. (await Etat(v3)).Except(etatV3)];
    var nonJoue = await Completer();
    Exiger(second is { Copie: 0, V3: 0 } && change.Count == 0 && nonJoue is null,
        $"un second passage impose ajoute {second?.Copie} ligne a la copie et {second?.V3} a la base V3, aucune table ne change{(change.Count == 0 ? "" : " SAUF " + string.Join(", ", change.Take(5)))} ; non impose, il n'est pas joue");

    // ====================================================================================================
    // 4 bis. L'import du jeu elargi
    // ====================================================================================================
    const string ActionsCopie = "SELECT ACTRC_ID_ACTRC, ACTRC_ID_DSRCS, ACTRC_ID_DPTRC FROM dbo.ACTION_RCS ORDER BY 1";
    const string ActionsNeuves = "SELECT a.IdV2, d.IdV2, p.IdV2 FROM rcs.Action AS a LEFT JOIN rcs.Dossier AS d ON d.Id = a.IdDossier LEFT JOIN rcs.Depot AS p ON p.Id = a.IdDepot WHERE a.IdV2 IS NOT NULL ORDER BY 1";
    var manquaient = (await Lignes(copie, ActionsCopie)).Except(await Lignes(v3, ActionsNeuves)).Count();
    var importElargi = await Importer();
    Exiger(importElargi is null && manquaient >= 12 && (await Lignes(copie, ActionsCopie)).SequenceEqual(await Lignes(v3, ActionsNeuves)) && (await Lignes(v3, DeLApplication)).SequenceEqual(neuvesDeLApplication)
           && neuvesDeLApplication.Count == 3,
        $"le jeu elargi apres son import : les {manquaient} actions qui manquaient a rcs.Action y entrent avec leur dossier et leur depot, ce que l'application a cree et corrige reste ({importElargi ?? suivi.LastOrDefault()} ; {string.Join(", ", neuvesDeLApplication)})");
    foreach (var l in suivi.Where(l => l.Contains("rejet : ") || l.Contains("ecart : ") || l.Contains("complement ")).Take(12)) Info(l);
    var numeroDuDepot = await Lignes(v3, $"SELECT d.Id, d.IdV2, (SELECT x.NumeroDepot FROM rcs.Depot AS x WHERE x.Id = {depotNeuf}) FROM rcs.Depot AS d WHERE d.IdV2 = {depotNeuf}");
    Exiger(numeroDuDepot is [var depotLu] && !depotLu.StartsWith($"{depotNeuf}|", StringComparison.Ordinal) && depotLu.EndsWith($"|{depotNeuf}|BANC", StringComparison.Ordinal),
        $"le depot {depotNeuf}, dont l'application a pris le numero, entre sous un numero neuf ({string.Join(", ", numeroDuDepot)})");
    Exiger(await Importer() is null && suivi is [var rien] && rien.Contains("rien de nouveau", StringComparison.Ordinal), $"un second passage n'importe rien ({string.Join(" ; ", suivi)})");

    // La vraie commande, sur ces bases : ce que donnees-dev.ps1 lit, c'est son code de sortie.
    await using (var commune = await BaseJetable.CreerAsync("CompleterCopieCommune"))
    {
        await Migrateur.AppliquerAsync(commune.Connexion, migrations);
        Directory.CreateDirectory(dossierRapport);
        var fichier = Path.Combine(dossierRapport, "donnees-dev.json");
        await File.WriteAllTextAsync(fichier, System.Text.Json.JsonSerializer.Serialize(new DonneesDev(new SqlConnectionStringBuilder(v3).DataSource, nomCopie, nomV3, commune.Nom, "9999", "BANC", "agent.banc", "Agent Banc", "banc", 100, DateTime.Now, null), DonneesDev.Json));
        async Task<(int Code, string Sortie)> DonneesDeDev()
        {
            var d = new System.Diagnostics.ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "RigV3.Repetition.exe")) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
            foreach (var a in new[] { "donnees-dev", "--fichier", fichier }) d.ArgumentList.Add(a);
            using var p = System.Diagnostics.Process.Start(d)!;
            var (dit, erreur) = (p.StandardOutput.ReadToEndAsync(), p.StandardError.ReadToEndAsync());
            await p.WaitForExitAsync();
            return (p.ExitCode, (await dit + await erreur).Trim());
        }
        var pret = await DonneesDeDev();
        Exiger(pret.Code == 0 && pret.Sortie.Contains("Pretes : greffe 9999", StringComparison.Ordinal), $"la commande « donnees-dev » sur ce jeu : code {pret.Code} (attendu 0)");
        if (pret.Code != 0) Info(pret.Sortie);
        // Un dossier de la copie dont la fiche d'entreprise n'existe pas : rejete, le domaine est refuse, et rien de neuf ne doit etre servi.
        await Executer(copie, "ALTER TABLE dbo.DOSSIER_RCS NOCHECK CONSTRAINT ALL;");
        var orphelin = await Cloner(copie, "dbo.DOSSIER_RCS", "DSSRC_ID_DSRCS", attendu, null);
        await Executer(copie, $"UPDATE dbo.DOSSIER_RCS SET DSSRC_ID_RPRTR = 987654321, DSSRC_NUM_GESTION = '1900Z99999' WHERE DSSRC_ID_DSRCS = {orphelin};");
        var refuse = await DonneesDeDev();
        Exiger(refuse.Code == 3 && refuse.Sortie.Split('\n')[^1].StartsWith("IMPORT REFUSE", StringComparison.Ordinal) && refuse.Sortie.Contains($"rejet : rcs.Dossier", StringComparison.Ordinal) && refuse.Sortie.Contains("987654321", StringComparison.Ordinal)
               && !refuse.Sortie.Contains("Pretes :", StringComparison.Ordinal) && await Nombre(v3, $"SELECT COUNT(*) FROM rcs.Dossier WHERE IdV2 = {orphelin}") == 0,
            $"la meme commande quand l'import est refuse : code {refuse.Code} (attendu 3), la raison en dernier : « {refuse.Sortie.Split('\n')[^1].Trim()} »");
        await Executer(copie, $"DELETE FROM dbo.DOSSIER_RCS WHERE DSSRC_ID_DSRCS = {orphelin}; ALTER TABLE dbo.DOSSIER_RCS WITH CHECK CHECK CONSTRAINT ALL;");
        await using var master = new SqlConnection(Chaine("master"));
        await master.OpenAsync();
        await BaseJetable.SupprimerAvecInstantanesAsync(master, commune.Nom);
    }

    // ====================================================================================================
    // 5. Une base V3 faite avant deux migrations (SOC-024, SOC-025 : le domaine et la categorie des fonctions)
    // ====================================================================================================
    const string Migration = "SOC-024_domaine_fonction", Suivante = "SOC-025_categorie_ged_fonction";
    var dits = new List<string>();
    async Task<List<string>> MettreAJour() { dits.Clear(); await PreparationDonneesDev.MettreAJourAsync(copie, v3, null, migrations, dits.Add, CancellationToken.None); return [.. dits]; }
    const string DomainesV3 = "SELECT UPPER(Code), Domaine, CategorieGed FROM soc.Fonction WHERE TypeV2 <> 'V3' ORDER BY UPPER(Code)", DomainesCopie = "SELECT UPPER(PROCF_CODE_PROC), PROCF_DOMAINE, PROCF_NOM_CAT_VGED FROM dbo.PROCESSUS_ET_FONCTIONALITE ORDER BY UPPER(PROCF_CODE_PROC)";
    var (complete, dejaAJour) = (await Etat(v3), await MettreAJour());
    await Executer(v3, $"ALTER TABLE soc.Fonction DROP COLUMN Domaine, CategorieGed; DELETE FROM rigv3.Migration WHERE Id IN ('{Migration}', '{Suivante}');");
    var enRetard = await Etat(v3);
    var miseAJour = await MettreAJour();
    var domaines = await Lignes(copie, DomainesCopie);
    // Une colonne ajoutee change l'empreinte de sa table : soc.Fonction se compare a son etat d'avant le retrait, les autres a juste avant.
    var apres = await Etat(v3);
    var touchees = apres.Except(enRetard).Except(complete).ToList();
    Exiger(dejaAJour.Count == 0 && miseAJour.Count == 2 && miseAJour[0].Contains(Migration, StringComparison.Ordinal) && miseAJour[0].Contains(Suivante, StringComparison.Ordinal) && domaines.Count > 500 && (await Lignes(v3, DomainesV3)).SequenceEqual(domaines)
           && (await Lignes(v3, Preferences)).SequenceEqual(preferences) && touchees.Count <= 1 && touchees.All(t => t.Contains("rigv3", StringComparison.OrdinalIgnoreCase)),
        $"une base V3 sans les migrations {Migration} et {Suivante} les recoit avec le domaine et la categorie de ses {domaines.Count} fonctions, les {preferences.Count} preferences intactes ({string.Join(" ; ", miseAJour)}){(touchees.Count == 0 ? "" : " ; tables changees : " + string.Join(", ", touchees))} ; a jour, rien n'est ecrit");
    await Executer(v3, $"UPDATE rigv3.Migration SET Empreinte = REPLICATE('0', 64) WHERE Id = '{Migration}'; UPDATE soc.Fonction SET Domaine = NULL, CategorieGed = NULL;");
    var refusee = await MettreAJour();
    Exiger(refusee.Count == 1 && refusee[0].StartsWith("ATTENTION", StringComparison.Ordinal) && refusee[0].Contains(Migration, StringComparison.Ordinal) && await Nombre(v3, "SELECT COUNT(*) FROM soc.Fonction WHERE Domaine IS NOT NULL OR CategorieGed IS NOT NULL") == 0,
        $"une migration dont le texte a change est dite, rien n'est ecrit et le jeu s'ouvre quand meme ({string.Join(" ; ", refusee)})");

    // ====================================================================================================
    // 6. Les memes bases sous un nom jetable (le jeu d'une copie de travail) : completees sans sauvegarde, elles se refont
    // ====================================================================================================
    async Task Renommer(string de, string vers) => await Executer(Chaine("master"), $"ALTER DATABASE [{de}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; ALTER DATABASE [{de}] MODIFY NAME = [{vers}]; ALTER DATABASE [{vers}] SET MULTI_USER;");
    await Executer(copie, $"DELETE FROM dbo.DEMANDE WHERE DMND_ID_DMND = {libre};");
    await Executer(v3, $"DELETE FROM v2.DEMANDE WHERE DMND_ID_DMND = {libre};");
    var (jetableCopie, jetableV3) = (BaseJetable.Prefixe + nomCopie, BaseJetable.Prefixe + nomV3);
    await Executer(v3, $"UPDATE rec.Transfert SET BaseV2 = N'{jetableCopie}' WHERE BaseV2 = N'{nomCopie}';");
    await Renommer(nomCopie, jetableCopie);
    await Renommer(nomV3, jetableV3);
    try
    {
        var jetable = await CompleterCopie.CompleterAsync(new OptionsCompleter { Source = source.Connexion, Copie = Chaine(jetableCopie), BaseV3 = Chaine(jetableV3), Elargir = elargir, Forcer = true });
        Exiger(jetable is { Copie: 1, V3: 1 } && await Sauvegardes(jetableCopie, jetableV3) == 0,
            $"sous un nom jetable, la demande {libre} retiree revient (+{jetable?.Copie} / +{jetable?.V3}) et aucune sauvegarde n'est prise");
    }
    finally
    {
        await Renommer(jetableCopie, nomCopie);
        await Renommer(jetableV3, nomV3);
    }
}
finally
{
    foreach (var nom in new[] { rep.BaseV3, rep.Copie }.OfType<string>())
        await Executer(Chaine("master"), $"IF DB_ID(N'{nom}') IS NOT NULL BEGIN ALTER DATABASE [{nom}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{nom}]; END");
    // Les sauvegardes que le complement a prises des deux bases du banc.
    var dossier = (await Lignes(Chaine("master"), "SELECT CONVERT(nvarchar(400), SERVERPROPERTY('InstanceDefaultBackupPath'))"))[0];
    foreach (var nom in new[] { rep.BaseV3, rep.Copie }.OfType<string>())
        try { await Executer(Chaine("master"), $"EXEC sys.xp_delete_files N'{dossier.TrimEnd('/')}/{nom}_avant_complement.bak';"); }
        catch (SqlException e) { Info($"sauvegarde de {nom} non effacee : {e.Message}"); }
    try { Directory.Delete(dossierRapport, recursive: true); } catch (IOException) { }
}
Console.WriteLine(echecs == 0 ? "CompleterCopieCheck : VERT" : $"CompleterCopieCheck : ROUGE ({echecs} echec(s))");
return echecs == 0 ? 0 : 1;
