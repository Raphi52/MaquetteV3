using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;
using RigV3.Base;
using RigV3.Contrats.EcransMain;
using RigV3.Contrats.Socle;
using RigV3.Serveur;
using RigV3.Serveur.Import;
using RigV3.Serveur.Recopie;
using RigV3.Serveur.Socle.Courriels;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;
using RigV3.Serveur.Socle.Greffes;
using RigV3Desktop;
using RigV3Desktop.Pont;

// BANC « SANS V2 » (lot 6 du plan-72560f4a, 19/12/2026 : « la V3 tourne sans la base V2 »). Chaque lecture ou ecriture de la base V2
// faite par la V3 hors recopie est rangee dans docs/reconstruction/couverture-v2/dependances-v2.md : (a) la donnee est dans la base V3,
// lue et ecrite la ; (b) ajoutee a la V3 ; (c) une fonction d'un programme de RIG v2, trou de traitements. Ce banc le prouve :
//   0. LE CODE ET LE RANGEMENT : aucun fichier range (a) ou (b) ne nomme encore la base V2 (BaseV2, baseV2, OuvrirBaseV2Async) dans
//      une ligne de code ; tout fichier qui la nomme est au fichier, range (c) ou hors champ (—) ; OuvrirBaseV2Async n'a plus d'appelant
//      dans le serveur (seule la reprise au passage, Outils/Passage, l'ouvre encore).
//   1. LE SERVEUR DEMARRE AVEC LA BASE V2 DU GREFFE ABSENTE : le catalogue la nomme, l'instance ne l'a pas (DB_ID nul, avant et apres).
//   2. PARAMETRES (PROC_PARAMETRES), par les routes et le pont : la liste des scanners, activer un scanner, declarer un scanner, declarer
//      une imprimante -- dans la base V3, chaque refus avec son jumeau accepte ; le scanner de l'agent (c : la fiche UTILISATEUR que lit
//      la numerisation de RIG v2) : un 200, le choix garde dans la V3, le motif dit que RIG v2 ne l'a pas.
//   3. MESSAGERIE (PROC_GESTEMAIL) : les boites du greffe (INFO_GREFFE) et l'apercu d'un modele (adresses d'INFO_GREFFE, ville de
//      PARAM_EDITIONS dans l'habillage), lus dans la base V3, aucun manque qui parle de la base V2.
//   4. LA RECOPIE LES PORTE DANS LA V2 TANT QU'ELLE EXISTE : une base V2 jetable (SCANNER, IMPRIMANTE_EDITION aux types de RIG_DEV),
//      Base\v2\recopie-v2.sql, le transfert, la mise en service avec les regles de Serveur/Recopie/ReglesParametresGreffe.cs ; les gestes
//      de l'ecran n'ecrivent que la V3, un passage de la recopie les porte dans la V2, et un scanner que la numerisation de RIG v2 insere
//      remonte dans la V3.
//   5. LA BASE V2 HORS LIGNE (le jour J la coupe ainsi, lot 7) : Parametres vit comme sans elle -- liste et choix du scanner en 200.
// Identifiants des jeux : a partir de 2 800 000. Il lui faut le SQL Server des bancs (docker compose up -d, ou RIGV3_SQL) ; il ne lit
// pas RIG_DEV.

var racine = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../"));
var migrations = Path.Combine(racine, "Base", "migrations");
var echecs = new List<string>();
void Exiger(bool ok, string quoi)
{
    Console.WriteLine((ok ? "OK   " : "ECHEC") + " : " + quoi);
    if (!ok) echecs.Add(quoi);
}

// ============================================================ 0. LE CODE ET LE RANGEMENT (sans base)

var rangements = Rangements(Path.Combine(racine, "docs", "reconstruction", "couverture-v2", "dependances-v2.md"));
Exiger(rangements.Count >= 86 && rangements.Values.All(r => r is "a" or "b" or "c" or "—"),
    $"dependances-v2.md : chaque endroit a son rangement a, b, c ou « — » ({rangements.Count} lignes ; hors liste : " +
    string.Join(", ", rangements.Where(r => r.Value is not ("a" or "b" or "c" or "—")).Select(r => $"{r.Key} = « {r.Value} »")) + ")");
var nommeV2 = NommentLaBaseV2(racine);
var horsFichier = nommeV2.Keys.Where(f => !rangements.ContainsKey(f)).Order(StringComparer.Ordinal).ToList();
Exiger(horsFichier.Count == 0, $"tout fichier dont le code nomme la base V2 est dans dependances-v2.md ({string.Join(", ", horsFichier)})");
var rangesAouB = nommeV2.Where(p => rangements.GetValueOrDefault(p.Key) is "a" or "b").Select(p => $"{p.Key}:{p.Value}").ToList();
Exiger(rangesAouB.Count == 0,
    $"aucun endroit range (a) ou (b) ne nomme encore la base V2 dans son code ; ceux qui la nomment sont (c) ou hors champ ({nommeV2.Count} fichiers ; " +
    $"en faute : {string.Join(", ", rangesAouB)})");
string[] rebranches =
[
    "Serveur/Socle/Courriels/ValeursGreffe.cs", "Serveur/Socle/EcransMain/EcritureActivationScanner.cs",
    "Serveur/Socle/EcransMain/EcritureDeclarationScanner.cs", "Serveur/Socle/EcransMain/EcritureDeclarationImprimante.cs",
];
Exiger(rebranches.All(f => rangements.GetValueOrDefault(f) == "a" && !nommeV2.ContainsKey(f)),
    $"les quatre endroits rebranches par le lot 6 sont ranges (a) et ne nomment plus la base V2 ({string.Join(", ", rebranches.Select(f => $"{Path.GetFileName(f)} = {rangements.GetValueOrDefault(f) ?? "absent"}"))})");
var appelants = AppelantsOuvrirBaseV2(racine);
Exiger(appelants.Count == 0,
    $"OuvrirBaseV2Async n'a plus d'appelant dans le serveur hors recopie (seule la reprise au passage, Outils/Passage, ouvre la base V2) ({string.Join(", ", appelants)})");

// LE KBIS SANS LA RECOMPOSITION DE RIG v2 (lot 3 du plan-e9308773, 19/12/2026). RIG v2 imprime le dernier Kbis XML gardé (KBIS_XML), recomposé
// par son programme KBisXML2PDF quand un geste pose « Regeneration KBIS » (MessagesBatchV2) ; la V3 compose le Kbis depuis sa base à chaque
// impression (Serveur/Socle/Editions/Kbis.cs ; tests/EditionsCheck/Kbis.cs le compare mot à mot à ceux de RIG v2). Aucune ligne de code du
// Kbis ni de sa composition ne lit la base V2, la file des messages batch ou le Kbis XML de RIG v2, et « Visualiser » d'une édition KBISXML_1_PDF
// passe par lui.
string[] cheminKbis =
[
    "Serveur/Socle/Editions/Kbis.cs", "Serveur/Socle/EcransMain/LectureDossier.cs", "Serveur/Socle/EcransMain/LectureExtraitKbis.cs",
    "Serveur/Socle/EcransMain/ComposeurExtraitKbis.cs", "Serveur/Socle/EcransMain/FeuilleNationaleKbis.cs",
];
var dependancesKbis = new Regex(@"\bBaseV2\b|OuvrirBaseV2Async|MessagesBatchV2|FileMessageBatch|AMIMESSAGE|KBisXML2PDF|\bKBIS_XML\b", RegexOptions.CultureInvariant);
var lignesKbis = LignesDeCode(racine).Where(l => cheminKbis.Contains(l.Rel)).ToList();
var fautesKbis = lignesKbis.Where(l => dependancesKbis.IsMatch(l.Texte)).Select(l => $"{l.Rel}:{l.Numero}").ToList();
Exiger(cheminKbis.All(c => lignesKbis.Any(l => l.Rel == c)) && fautesKbis.Count == 0
       && LignesDeCode(racine).Any(l => l.Rel == "Serveur/Socle/Editions/MaquettesV3.cs" && l.Texte.Contains("Kbis.DocumentAsync", StringComparison.Ordinal)),
    "le Kbis se compose depuis la base V3, sans la recomposition de RIG v2 : ni Kbis.cs ni sa composition ne lisent la base V2, la file des messages " +
    $"batch (MessagesBatchV2, KBisXML2PDF) ou le Kbis XML de RIG v2 (KBIS_XML) ; « Visualiser » passe par Kbis.DocumentAsync ({string.Join(", ", fautesKbis)})");

// LES PIECES NUMERISEES SANS LA GED DE RIG v2 (lot 1 du plan-e7d4ca9f, 21/12/2026). Les 10 endroits P1 de dependances-v2.md qui passaient par
// VidiGED ne l'ouvrent plus : aucune ligne de code n'y nomme son catalogue (VIDIGED_BASE, VIDB_*), ses tables (FORMAT_DOCUMENT, CD.CHEMIN)
// ni son lecteur (ImportPiecesNumerisees, seul dans Serveur/Import/) ; chacun passe par la GED de la base V3 (sa marque). La preuve en
// marche, base de la GED de RIG v2 SUPPRIMEE, est la section 6.
var ouvreVidiged = new Regex(@"\bVIDIGED_BASE\b|\bVIDB_[A-Z_]+|\bFORMAT_DOCUMENT\b|\bCD\.CHEMIN\b|ImportPiecesNumerisees|ApplicationName\s*=\s*""Vidiged""",
                             RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
(string Fichier, string Marque)[] endroitsVidiged =
[
    ("Serveur/Socle/Echanges/InpiImr.cs", "ReprisePiecesDepot.LireAsync"),
    ("Serveur/Socle/EcransGeneres/TitreExecutoireV2.cs", "PiecesNumerisees.LireAsync"),
    ("Serveur/Socle/EcransGeneres/EcrivainSuiviIp.cs", "TitreExecutoireV2.LireAsync"),
    ("Serveur/Socle/EcransGeneres/EcrivainSurveillanceIp.cs", "TitreExecutoireV2.LireAsync"),
    ("Serveur/Socle/EcransGeneres/EcrivainOrdonnancesASigner.cs", "TitreExecutoireV2.LireAsync"),
    ("Serveur/Socle/EcransGeneres/EcrivainSuiviDematerialisation.cs", "\"GDRG_GUID_VIDIGED\""),
    ("Serveur/Socle/EcransMain/EcritureCloture.cs", "\"GDRG_GUID_VIDIGED\""),
    ("Serveur/Socle/EcransMain/LecturePiecesDossier.cs", "PiecesNumerisees.ResoudreAsync"),
    ("Serveur/Socle/EcransMain/LectureDossierJudiciaire.cs", "PiecesNumerisees.ResoudreAsync"),
    ("Pont/DossierDuGreffePieces.cs", "OuvrirPieceNumeriseeAsync"),
];
var lignesVidiged = LignesDeCode(racine).Where(l => endroitsVidiged.Any(e => e.Fichier == l.Rel)).ToList();
foreach (var (fichier, marque) in endroitsVidiged)
{
    var siennes = lignesVidiged.Where(l => l.Rel == fichier).ToList();
    var fautes = siennes.Where(l => ouvreVidiged.IsMatch(l.Texte)).Select(l => $"{l.Numero}: {l.Texte.Trim()}").ToList();
    Exiger(siennes.Count > 0 && fautes.Count == 0 && siennes.Any(l => l.Texte.Contains(marque, StringComparison.Ordinal))
           && rangements.ContainsKey(fichier),
        $"VidiGED : {fichier} n'ouvre pas la GED de RIG v2 et passe par la GED de la base V3 ({marque}) " +
        $"({(siennes.Count == 0 ? "fichier absent" : fautes.Count > 0 ? "relit VidiGED : " + string.Join(" | ", fautes) : "marque " + (siennes.Any(l => l.Texte.Contains(marque, StringComparison.Ordinal)) ? "presente" : "ABSENTE"))})");
}
// Les deux lecteurs communs de la GED V3 : l'edition qui pointe une piece numerisee la relit par PiecesNumerisees, et PiecesNumerisees
// elle-meme ne lit que v2.GED_RIG.
var lecteursGed = LignesDeCode(racine).Where(l => l.Rel is "Serveur/Socle/EcransGeneres/EditionsV2.cs" or "Serveur/Socle/EcransGeneres/PiecesNumerisees.cs").ToList();
Exiger(lecteursGed.Any(l => l.Rel.EndsWith("EditionsV2.cs") && l.Texte.Contains("PiecesNumerisees.LireAsync", StringComparison.Ordinal))
       && lecteursGed.Where(l => l.Rel.EndsWith("PiecesNumerisees.cs")).All(l => !ouvreVidiged.IsMatch(l.Texte) && !l.Texte.Contains("new SqlConnection", StringComparison.Ordinal)),
    "VidiGED : le document d'une edition qui pointe une piece numerisee se lit par PiecesNumerisees, qui n'ouvre que la base V3 (v2.GED_RIG)");

// ============================================================ 1. LES BASES : LA BASE V2 DU GREFFE EST ABSENTE

await using var commune = await BaseJetable.CreerAsync("SansV2Commune");
await using var greffe = await BaseJetable.CreerAsync("SansV2Greffe");
await Migrateur.AppliquerAsync(commune.Connexion, migrations);
await Migrateur.AppliquerAsync(greffe.Connexion, migrations);
const string Greffe = "9611", GreffeRecopie = "9612", Agent = "banc.sansv2";
const string Accueil = "DR-S150 SANSV2:10.98.0.1", Copieur = "WIA-Xerox SansV2", Neuf = "DR-S150 SANSV2-NEUF:10.98.0.9";
var baseV2 = $"RIG_SANSV2_{Guid.NewGuid():N}";
var serveurBancs = new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs());
var master = new SqlConnectionStringBuilder(serveurBancs.ConnectionString) { InitialCatalog = "master" }.ConnectionString;

async Task Executer(string connexion, string sql, params (string Nom, object? Valeur)[] p)
{
    await using var cn = new SqlConnection(connexion);
    await cn.OpenAsync();
    await using var cmd = new SqlCommand(sql, cn);
    foreach (var (nom, valeur) in p) cmd.Parameters.AddWithValue(nom, valeur ?? DBNull.Value);
    await cmd.ExecuteNonQueryAsync();
}
async Task<object?> Scalaire(string connexion, string sql, params (string Nom, object? Valeur)[] p)
{
    await using var cn = new SqlConnection(connexion);
    await cn.OpenAsync();
    await using var cmd = new SqlCommand(sql, cn);
    foreach (var (nom, valeur) in p) cmd.Parameters.AddWithValue(nom, valeur ?? DBNull.Value);
    var v = await cmd.ExecuteScalarAsync();
    return v is DBNull ? null : v;
}
async Task<bool> BaseExiste(string nom) => await Scalaire(master, "SELECT DB_ID(@b)", ("@b", nom)) is not null;
async Task<string[]> Lignes(string connexion, string sql)
{
    await using var cn = new SqlConnection(connexion);
    await cn.OpenAsync();
    await using var cmd = new SqlCommand(sql, cn);
    await using var r = await cmd.ExecuteReaderAsync();
    var l = new List<string>();
    while (await r.ReadAsync()) l.Add(r.GetString(0));
    return [.. l];
}
Task<string[]> Scanners(string connexion, string table)
    => Lignes(connexion, $"SELECT CONCAT(ISNULL(SCANR_LIBELLE, '(null)'), '|', SCANR_NOM, '|', CAST(SCANR_ENABLED AS int)) FROM {table} ORDER BY SCANR_NOM");
Task<string[]> Imprimantes(string connexion, string table)
    => Lignes(connexion, $"SELECT CONCAT(IMPED_NOM_LOGIQUE, '|', IMPED_NOM_PHYSIQUE, '|', CAST(IMPED_ONLY_AMITEL AS int)) FROM {table} ORDER BY IMPED_NOM_LOGIQUE");

// Un agent du greffe dans sa base V3 (la politique AgentAdmis l'y juge), et le greffe au catalogue.
async Task AgentEtGreffe(string code, string baseV3, string nomV2)
{
    await Executer(baseV3, """
        INSERT INTO soc.Service (CodeGreffe, Abrege, Nom) VALUES (@g, 'SV2', N'Sans V2');
        INSERT INTO soc.Role (Nom, Libelle) VALUES ('BANC', 'Banc SansV2');
        INSERT INTO soc.Compte (IdV2, CompteWindows, Nom, Prenom, Abrege, Civilite, CodeGreffe, IdService, Desactive, EstAmitel)
        SELECT 2800001, @a, 'BANC', 'SansV2', 'BSV2', 'M.', @g, Id, 0, 0 FROM soc.Service;
        INSERT INTO soc.CompteRole (IdCompte, Role) SELECT Id, 'BANC' FROM soc.Compte;
        """, ("@g", code), ("@a", Agent));
    await Executer(commune.Connexion,
        "INSERT INTO soc.Greffe (CodeGreffe, Nom, Serveur, BaseV2, BaseV3, EstBeta, EstOutreMer, Fuseau, ModifiePar, ModifieLe) " +
        "VALUES (@c, @n, @s, @v2, @v3, 0, 0, 'Romance Standard Time', 'banc', SYSDATETIME());",
        ("@c", code), ("@n", $"Greffe {code} du banc sans V2"), ("@s", serveurBancs.DataSource), ("@v2", nomV2),
        ("@v3", new SqlConnectionStringBuilder(baseV3).InitialCatalog));
}
await AgentEtGreffe(Greffe, greffe.Connexion, baseV2);

// Les tables de RIG v2 que les ecrans touches lisent, dans la base V3 du greffe (schema v2, ce que le transfert REC-001 y copie), aux
// types de RIG_DEV (sys.columns de SQL-DEV\DEV, lu le 19/12/2026). La copie V3 n'a pas les DEFAULT de RIG v2 (le transfert ne les copie pas).
const string Habillage = """
    <MailTemplate><Subject>Ignore</Subject><LogoPath></LogoPath><HtmlBody><![CDATA[<html><body><h1>Tribunal de commerce de {{VILLE_TRIBUNAL}}</h1><div>{{MESSAGE_PERSONNALISE}}</div><p>{{NOM_GREFFIER}}</p></body></html>]]></HtmlBody></MailTemplate>
    """;
await Executer(greffe.Connexion, "IF SCHEMA_ID(N'v2') IS NULL EXEC (N'CREATE SCHEMA v2');");
await Executer(greffe.Connexion, $"""
    CREATE TABLE v2.SCANNER (SCANR_ID_SCANR int IDENTITY(1,1) NOT NULL CONSTRAINT PK_v2_SCANNER PRIMARY KEY, SCANR_LIBELLE varchar(100) NULL,
                             SCANR_NOM varchar(200) NULL, SCANR_ENABLED bit NOT NULL);
    SET IDENTITY_INSERT v2.SCANNER ON;
    INSERT INTO v2.SCANNER (SCANR_ID_SCANR, SCANR_LIBELLE, SCANR_NOM, SCANR_ENABLED) VALUES (2800501, 'Accueil', '{Accueil}', 1), (2800502, 'Copieur', '{Copieur}', 0);
    SET IDENTITY_INSERT v2.SCANNER OFF;
    CREATE TABLE v2.IMPRIMANTE_EDITION (IMPED_NOM_LOGIQUE varchar(255) NOT NULL CONSTRAINT PK_v2_IMPRIMANTE_EDITION PRIMARY KEY,
                                        IMPED_NOM_PHYSIQUE varchar(255) NULL, IMPED_ONLY_AMITEL bit NOT NULL);
    INSERT INTO v2.IMPRIMANTE_EDITION VALUES ('Amitel Plieuse12', 'Amitel Plieuse12', 0);
    
    INSERT INTO ref.Greffe (Code) VALUES ('3801');
    INSERT INTO ref.InformationGreffe (CodeGreffe, CourrielRcs, CourrielJudiciaire, CourrielSansReponse)
    VALUES ('3801', 'rcs@sansv2.example', 'judiciaire@sansv2.example', 'ne-pas-repondre@sansv2.example');
    CREATE TABLE v2.PARAM_EDITIONS (PRMED_VILLE_MAJ varchar(35) NULL, PRMED_VILLE_MIN varchar(35) NULL);
    INSERT INTO v2.PARAM_EDITIONS VALUES ('GRENOBLE', 'Grenoble');
    INSERT INTO soc.ModeleMessage (Type, Sujet, Corps, CorpsHtml, Expediteur, Reponse) VALUES
        ('SANSV2', 'Banc sans V2', 'Bonjour.', 0, 'Greffe <[ADRESSE_MAIL_JUDICIAIRE]>', '[ADRESSE_MAIL_NO_REPLY]');
    INSERT INTO soc.ModeleCourriel (Code, Contenu) VALUES ('SHELL', @habillage);
    INSERT INTO soc.ParametreGreffe (Colonne, Valeur, TypeV2) VALUES ('GRPAR_TPG_NOM_GREFFIER', CAST('Maître Banc, greffier' AS varchar(80)), 'varchar(80)');
    """, ("@habillage", Habillage));

Exiger(!await BaseExiste(baseV2), $"le catalogue nomme la base RIG v2 du greffe {Greffe} ({baseV2}), que l'instance n'a pas");

// ============================================================ LE SERVEUR, EN MEMOIRE

var authentification = new SqlConnectionStringBuilder(serveurBancs.ConnectionString);
authentification.Remove("Data Source");   // le serveur et la base viennent du catalogue
await using var app = ServeurRig.Construire(["--environment", "Development"], s =>
{
    s.WebHost.UseTestServer();
    s.Logging.SetMinimumLevel(LogLevel.Warning);
    s.Configuration["ConnectionStrings:RigV3"] = commune.Connexion;
    s.Configuration[CatalogueGreffes.CleAuthentification] = authentification.ConnectionString;
});
await app.StartAsync();
var http = app.GetTestClient();
http.DefaultRequestHeaders.Add(RoutesIdentite.EnTeteCompte, Agent);
var json = new JsonSerializerOptions(JsonSerializerDefaults.Web);
Environment.SetEnvironmentVariable(ClientServeur.VariableCompte, Agent);
ClientServeur client;
try { client = new ClientServeur(new Uri("http://localhost/"), app.GetTestServer().CreateHandler()); }
finally { Environment.SetEnvironmentVariable(ClientServeur.VariableCompte, null); }

async Task<(HttpStatusCode Code, T? Reponse)> Poster<T>(string route, string code, object corps)
{
    using var r = await http.PostAsJsonAsync(RoutesEcransMain.Pour(route, code), corps, json);
    return (r.StatusCode, await r.Content.ReadFromJsonAsync<T>(json));
}
Task Amitel(string baseV3, bool oui) => Executer(baseV3, "UPDATE soc.Compte SET EstAmitel = @o WHERE CompteWindows = @a;", ("@o", oui), ("@a", Agent));

// ============================================================ 2. PARAMETRES, SANS LA BASE V2

var lus = await http.GetFromJsonAsync<ScannersGreffeLus>(RoutesEcransMain.Pour(RoutesScanners.Scanners, Greffe), json);
Exiger(lus is { Scanners.Length: 2, ScannerFicheV2: null, PeutActiver: false } && lus.Scanners[0].Nom == Accueil
       && lus.Imprimantes!.Contains("Amitel Plieuse12"),
    $"Parametres : la route des scanners rend ceux de la base V3 et ses imprimantes ; le scanner de la fiche RIG v2 : aucun, sans base V2 ({lus?.ScannerFicheV2 ?? "null"})");

var refuse = await Poster<ScannerActive>(RoutesScanners.Activer, Greffe, new ActivationScanner(Copieur));
Exiger(refuse.Code == HttpStatusCode.Forbidden && (await Scanners(greffe.Connexion, "v2.SCANNER")).Contains($"Copieur|{Copieur}|0"),
    "Parametres : activer, agent du greffe -> 403, rien d'ecrit (comme Gestion des scanners de RIG v2)");
await Amitel(greffe.Connexion, true);
var active = await Poster<ScannerActive>(RoutesScanners.Activer, Greffe, new ActivationScanner(Copieur));
Exiger(active is { Code: HttpStatusCode.OK, Reponse: { Active: true, Motif: null } }
       && (await Scanners(greffe.Connexion, "v2.SCANNER")).SequenceEqual([$"Accueil|{Accueil}|1", $"Copieur|{Copieur}|1"]),
    $"Parametres sans base V2 : activer (agent d'Amitel) -> SCANR_ENABLED = 1 dans la base V3 ({active.Reponse?.Motif ?? "aucun motif"})");
var inconnu = await Poster<ScannerActive>(RoutesScanners.Activer, Greffe, new ActivationScanner("Scanner inexistant"));
Exiger(inconnu.Reponse == new ScannerActive(false, EcritureActivationScanner.MotifInconnu),
    "Parametres sans base V2 (jumeau) : activer un nom inconnu du greffe -> rien, le motif");

var declare = await Poster<ScannerDeclare>(RoutesScanners.DeclarerScanner, Greffe, new DeclarationScanner($"  {Neuf} "));
var redeclare = await Poster<ScannerDeclare>(RoutesScanners.DeclarerScanner, Greffe, new DeclarationScanner(Neuf));
var scannersV3 = await Scanners(greffe.Connexion, "v2.SCANNER");
Exiger(declare.Reponse == new ScannerDeclare(true, null) && redeclare.Reponse == new ScannerDeclare(true, null)
       && scannersV3.Count(l => l == $"{Neuf}|{Neuf}|0") == 1 && scannersV3.Length == 3,
    $"Parametres sans base V2 : declarer un scanner -> une ligne desactivee dans la base V3, une seule redeclare ({string.Join(" ; ", scannersV3)})");
var vide = await Poster<ScannerDeclare>(RoutesScanners.DeclarerScanner, Greffe, new DeclarationScanner("  "));
Exiger(vide.Reponse == new ScannerDeclare(false, EcritureDeclarationScanner.MotifNomVide) && (await Scanners(greffe.Connexion, "v2.SCANNER")).Length == 3,
    "Parametres sans base V2 (jumeau) : declarer un nom vide -> rien d'ecrit");

var imprimante = await Poster<ImprimanteDeclaree>(RoutesScanners.DeclarerImprimante, Greffe, new DeclarationImprimante("sansv2plieuse"));
Exiger(imprimante.Reponse == new ImprimanteDeclaree(true, null)
       && (await Imprimantes(greffe.Connexion, "v2.IMPRIMANTE_EDITION")).SequenceEqual(["Amitel Plieuse12|Amitel Plieuse12|0", "sansv2plieuse|sansv2plieuse|0"]),
    "Parametres sans base V2 : declarer une imprimante -> sa ligne dans la base V3 (logique = physique = la file, non reservee)");
var longue = await Poster<ImprimanteDeclaree>(RoutesScanners.DeclarerImprimante, Greffe, new DeclarationImprimante(new string('x', EcritureDeclarationImprimante.LongueurMax + 1)));
Exiger(longue.Reponse == new ImprimanteDeclaree(false, EcritureDeclarationImprimante.MotifNomLong) && (await Imprimantes(greffe.Connexion, "v2.IMPRIMANTE_EDITION")).Length == 2,
    "Parametres sans base V2 (jumeau) : une file de plus de 255 caracteres -> rien d'ecrit");

// (c) Le scanner de la fiche RIG v2 de l'agent : la numerisation de RIG v2 le lit ; sans elle, rien a ecrire, le choix reste dans la V3.
using (var r = await http.PostAsJsonAsync(RoutesEcransMain.Pour(RoutesScanners.ScannerDefaut, Greffe), new ChoixScanner(Accueil), json))
{
    var defaut = await r.Content.ReadFromJsonAsync<ScannerDefautV2>(json);
    Exiger(r.StatusCode == HttpStatusCode.OK && defaut is { Ecrit: false, IdScanner: null } && defaut.Motif == EcritureScannerDefaut.MotifBaseAbsente(baseV2),
        $"Parametres sans base V2 (c) : le scanner choisi -> 200, rien a ecrire dans une fiche RIG v2 qui n'existe pas (« {defaut?.Motif} »)");
}

// Le pont de l'ecran, branche sur ce serveur : la liste en mode serveur, le choix retenu, activer et declarer.
var pings = new List<string>();
var vue = await EcranParametres.ScannersAsync(client, Greffe, _ => Task.FromResult(new LectureScannersPoste([], null)),
    (adresses, _) => { var a = adresses.ToArray(); pings.AddRange(a); return Task.FromResult<IReadOnlyDictionary<string, bool>>(a.ToDictionary(x => x, _ => true)); },
    "", CancellationToken.None);
Exiger(vue is { Mode: "serveur", Message: null, Choisi: "" } && vue.Scanners.Single(s => s.Nom == Copieur).Motif is null
       && vue.Scanners.Single(s => s.Nom == Neuf).Motif == EcranParametres.MotifDesactive,
    $"pont Parametres sans base V2 : la liste de la base V3 (le copieur active utilisable, le scanner declare desactive), aucun choix repris d'une fiche RIG v2 ({vue.Message ?? "aucun message"})");
var memorise = new List<string>();
var choisi = await EcranParametres.ChoisirAsync(client, Greffe, Accueil, memorise.Add, () => memorise.Last(), CancellationToken.None);
Exiger(choisi.Choisi == Accueil && memorise.SequenceEqual([Accueil]) && choisi.RigV2 == EcritureScannerDefaut.MotifBaseAbsente(baseV2),
    $"pont Parametres sans base V2 : le scanner choisi est retenu pour l'agent (sa preference V3) ; l'avertissement dit que RIG v2 ne l'a pas ({choisi.RigV2})");
var activeParPont = await EcranParametres.ActiverAsync(client, Greffe, Accueil, CancellationToken.None);
var imprimanteParPont = await EcranParametres.DemanderDeclarationAsync(client, Greffe, "sansv2plieuse2", CancellationToken.None);
var scannerParPont = await EcranParametres.DemanderDeclarationScannerAsync(client, Greffe, "DR-S150 SANSV2-PONT:10.98.0.8", CancellationToken.None);
Exiger(activeParPont.Active && imprimanteParPont.Declaree && scannerParPont.Declare
       && (await Imprimantes(greffe.Connexion, "v2.IMPRIMANTE_EDITION")).Length == 3 && (await Scanners(greffe.Connexion, "v2.SCANNER")).Length == 4,
    "pont Parametres sans base V2 : activer, declarer une imprimante, declarer un scanner -- par le serveur, dans la base V3");
await Amitel(greffe.Connexion, false);

// ============================================================ 3. MESSAGERIE, SANS LA BASE V2

var boites = await http.GetFromJsonAsync<BoitesDuGreffe>(RoutesCourriels.Pour(RoutesCourriels.Boites, Greffe), json);
Exiger(boites is not null && boites.Boites.Single(b => b.Etiquette == "ADRESSE_MAIL_JUDICIAIRE").Adresse == "judiciaire@sansv2.example"
       && boites.Boites.Single(b => b.Etiquette == "ADRESSE_MAIL_NANTISSEMENTS").Adresse == "",
    "Messagerie sans base V2 : les boites du greffe par leur adresse, lues dans ref.InformationGreffe de la base V3 ; une boite que le greffe n'a pas -> vide (jumeau)");
var apercu = await http.GetFromJsonAsync<ApercuModele>(RoutesCourriels.PourModele(Greffe, "SANSV2"), json);
Exiger(apercu is not null && apercu.Expediteur.Contains("judiciaire@sansv2.example") && apercu.Reponse == "ne-pas-repondre@sansv2.example"
       && apercu.Rendu.Contains("Tribunal de commerce de GRENOBLE") && apercu.Rendu.Contains("Maître Banc, greffier")
       && !apercu.ValeursManquantes.Any(m => m.Contains("base V2") || m.Contains("INFO_GREFFE") || m.Contains("PARAM_EDITIONS")),
    $"Messagerie sans base V2 : l'apercu d'un modele -- adresses d'INFO_GREFFE, ville de PARAM_EDITIONS dans l'habillage, lues dans la base V3 ; " +
    $"aucun manque qui parle de la base V2 ({string.Join(" ; ", apercu?.ValeursManquantes ?? [])})");
await using (var cn = new SqlConnection(greffe.Connexion))
{
    await cn.OpenAsync();
    // La table existe des la migration REF-001 ; une base que l'import n'a pas encore remplie a la table vide.
    await using var vider = new SqlCommand("DELETE FROM ref.InformationGreffe;", cn);
    await vider.ExecuteNonQueryAsync();
    var sansCopie = await LectureValeursGreffe.LireAsync(Greffe, cn, new BaseRig(commune.Connexion), CancellationToken.None);
    await using var remettre = new SqlCommand("""
        INSERT INTO ref.InformationGreffe (CodeGreffe, CourrielRcs, CourrielJudiciaire, CourrielSansReponse)
        VALUES ('3801', 'rcs@sansv2.example', 'judiciaire@sansv2.example', 'ne-pas-repondre@sansv2.example');
        """, cn);
    await remettre.ExecuteNonQueryAsync();
    Exiger(sansCopie.InfoGreffe.Count == 0 && sansCopie.Manques.Any(m => m.StartsWith("INFO_GREFFE vide", StringComparison.Ordinal)) && sansCopie.VilleTribunal == "GRENOBLE",
        "Messagerie (jumeau) : une base V3 dont ref.InformationGreffe est vide (import pas encore fait) -> aucune adresse, le manque le dit, la ville lue quand meme");
}
Exiger(!await BaseExiste(baseV2), $"apres les ecrans : la base RIG v2 du greffe ({baseV2}) n'existe toujours pas -- rien ne l'a creee ni ouverte");

// ============================================================ 4. LA RECOPIE LES PORTE DANS LA V2, TANT QU'ELLE EXISTE

await using var rigV2 = await BaseJetable.CreerAsync("SansV2RigV2");
await Executer(rigV2.Connexion, """
    CREATE TABLE dbo.SCANNER (SCANR_ID_SCANR int IDENTITY(1,1) NOT NULL CONSTRAINT PK_SCANR_ID_SCANR PRIMARY KEY, SCANR_LIBELLE varchar(100) NULL,
                              SCANR_NOM varchar(200) NULL, SCANR_ENABLED bit NOT NULL CONSTRAINT DF_SCANNER_ENABLED DEFAULT ((0)));
    SET IDENTITY_INSERT dbo.SCANNER ON;
    INSERT INTO dbo.SCANNER (SCANR_ID_SCANR, SCANR_LIBELLE, SCANR_NOM, SCANR_ENABLED) VALUES (31, 'Accueil', 'DR-S150 RECOPIE:10.97.0.1', 1), (32, 'Copieur', 'WIA-Xerox Recopie', 0);
    SET IDENTITY_INSERT dbo.SCANNER OFF;
    CREATE TABLE dbo.IMPRIMANTE_EDITION (IMPED_NOM_LOGIQUE varchar(255) NOT NULL CONSTRAINT PK_IMPRIMANTE_EDITION PRIMARY KEY,
                                         IMPED_NOM_PHYSIQUE varchar(255) NULL, IMPED_ONLY_AMITEL bit NOT NULL CONSTRAINT DF_IMPED_ONLY_AMITEL DEFAULT ((0)));
    INSERT INTO dbo.IMPRIMANTE_EDITION VALUES ('Amitel Plieuse12', 'Amitel Plieuse12', 0);
    """);
var regles = ReglesRecopie.Decouvrir().Where(r => r.TableV2 is "SCANNER" or "IMPRIMANTE_EDITION").ToList();
Exiger(regles.Count == 2 && regles.All(r => r.TableV3 == "v2." + r.TableV2 && !r.ColonneParColonne && !r.RemonteeSeule),
    $"recopie : SCANNER et IMPRIMANTE_EDITION ont chacune une regle telle quelle, dans les deux sens (ReglesParametresGreffe : {string.Join(", ", regles.Select(r => r.TableV3))})");
var script = await NumerotationV2Check.Sqlcmd.JouerAsync(rigV2.Connexion, Path.Combine(racine, "Base", "v2", "recopie-v2.sql"), new Dictionary<string, string>
{
    ["BaseV2"] = rigV2.Nom, ["RetentionJours"] = "7", ["Tables"] = "SCANNER,IMPRIMANTE_EDITION",
});
await using var greffeRecopie = await BaseJetable.CreerAsync("SansV2RecopieV3");
await Migrateur.AppliquerAsync(greffeRecopie.Connexion, migrations);
// Le transfert de ces deux tables telles quelles (leur regle definitive est celle des tables lues par la V3, lot 5) : posee ici, le banc
// ne depend pas de sa reunion.
var transfert = await MoteurTransfert.TransfererAsync(new OptionsTransfert(rigV2.Connexion, greffeRecopie.Connexion)
{
    Regles = [RegleTable.TelleQuelle("SCANNER", "REC-001", "SCANR_ID_SCANR", "SCANR_LIBELLE", "SCANR_NOM", "SCANR_ENABLED"),
              RegleTable.TelleQuelle("IMPRIMANTE_EDITION", "REC-001", "IMPED_NOM_LOGIQUE", "IMPED_NOM_PHYSIQUE", "IMPED_ONLY_AMITEL")],
    Reprises = [],
    TailleLot = 500,
});
Exiger(transfert.Etat == "fini" && transfert.VersionSuivi is not null,
    $"recopie, prealable : Base\\v2\\recopie-v2.sql ({script.Messages.LastOrDefault()}) puis le transfert des deux tables ({transfert.Etat}, version de suivi {transfert.VersionSuivi}) {transfert.Motif}");
var fiches = await FichesRecopiees.ChargerAsync(greffeRecopie.Connexion, rigV2.Nom, regles, default);
var mes = await PontRecopie.MettreEnServiceAsync(greffeRecopie.Connexion, rigV2.Nom, fiches);
Exiger(fiches.Problemes.Count == 0 && mes.Faite && mes.Declencheurs.Count == 2,
    $"recopie : mise en service des deux regles ({string.Join(", ", mes.Declencheurs)}) {string.Join(" ; ", fiches.Problemes.Concat(mes.Refus))}");
await AgentEtGreffe(GreffeRecopie, greffeRecopie.Connexion, rigV2.Nom);
await Amitel(greffeRecopie.Connexion, true);
Task<BilanPassage> Passer() => ServiceRecopie.PasserAsync(greffeRecopie.Connexion, rigV2.Nom, fiches);

var activeRecopie = await Poster<ScannerActive>(RoutesScanners.Activer, GreffeRecopie, new ActivationScanner("WIA-Xerox Recopie"));
var avantPassage = await Scanners(rigV2.Connexion, "dbo.SCANNER");
var passage1 = await Passer();
var apresPassage = await Scanners(rigV2.Connexion, "dbo.SCANNER");
Exiger(activeRecopie.Reponse == new ScannerActive(true, null) && avantPassage.Contains("Copieur|WIA-Xerox Recopie|0")
       && passage1.Erreur is null && passage1.Appliquees >= 1 && apresPassage.Contains("Copieur|WIA-Xerox Recopie|1"),
    $"recopie : activer n'ecrit que la V3 ; le passage suivant porte SCANR_ENABLED = 1 dans RIG v2 ({passage1.Appliquees} appliquee(s) {passage1.Erreur})");

var declareRecopie = await Poster<ScannerDeclare>(RoutesScanners.DeclarerScanner, GreffeRecopie, new DeclarationScanner("DR-S150 RECOPIE-NEUF:10.97.0.9"));
var imprimanteRecopie = await Poster<ImprimanteDeclaree>(RoutesScanners.DeclarerImprimante, GreffeRecopie, new DeclarationImprimante("recopieplieuse"));
var passage2 = await Passer();
var idV2 = await Scalaire(rigV2.Connexion, "SELECT SCANR_ID_SCANR FROM dbo.SCANNER WHERE SCANR_NOM = 'DR-S150 RECOPIE-NEUF:10.97.0.9'");
var correspondance = await Scalaire(greffeRecopie.Connexion,
    "SELECT COUNT(*) FROM rec.Correspondance c JOIN v2.SCANNER s ON CONVERT(nvarchar(200), s.SCANR_ID_SCANR) = c.IdV3 " +
    "WHERE c.TableV2 = 'SCANNER' AND s.SCANR_NOM = 'DR-S150 RECOPIE-NEUF:10.97.0.9' AND c.IdV2 = CONVERT(nvarchar(200), @id)", ("@id", idV2));
Exiger(declareRecopie.Reponse == new ScannerDeclare(true, null) && imprimanteRecopie.Reponse == new ImprimanteDeclaree(true, null) && passage2.Erreur is null
       && (await Scanners(rigV2.Connexion, "dbo.SCANNER")).Contains("DR-S150 RECOPIE-NEUF:10.97.0.9|DR-S150 RECOPIE-NEUF:10.97.0.9|0")
       && (await Imprimantes(rigV2.Connexion, "dbo.IMPRIMANTE_EDITION")).Contains("recopieplieuse|recopieplieuse|0")
       && Convert.ToInt32(correspondance) == 1,
    $"recopie : un scanner et une imprimante declares dans la V3 sont crees dans RIG v2 au passage suivant ; le scanner y prend son numero ({idV2}), " +
    $"relie au sien par la correspondance ({passage2.Appliquees} appliquee(s) {passage2.Erreur})");

// La numerisation de RIG v2 insere d'elle-meme un scanner que le poste trouve (CreateScanner, desactive) : il remonte dans la V3.
await Executer(rigV2.Connexion, "INSERT INTO dbo.SCANNER (SCANR_LIBELLE, SCANR_NOM) VALUES ('DR-S150 NUMERISATION:10.97.0.5', 'DR-S150 NUMERISATION:10.97.0.5');");
var passage3 = await Passer();
var remonte = await http.GetFromJsonAsync<ScannersGreffeLus>(RoutesEcransMain.Pour(RoutesScanners.Scanners, GreffeRecopie), json);
Exiger(passage3.Erreur is null && passage3.Remontees >= 1 && remonte!.Scanners.Any(s => s.Nom == "DR-S150 NUMERISATION:10.97.0.5" && !s.Actif),
    $"recopie : un scanner insere par la numerisation de RIG v2 remonte dans la V3, desactive, et l'ecran le liste ({passage3.Remontees} remontee(s) {passage3.Erreur})");

// 5. LA BASE V2 HORS LIGNE (lot 7 du plan-72560f4a, repetition du jour J sans la V2, 19/12/2026) : le jour J coupe la base V2 en la mettant
// hors ligne, pas en la supprimant. DB_ID la trouve encore, la lire leve l'erreur 942. Mesure sur la copie de dev : GET scanners -> 500
// « cannot be opened because it is offline » (EcritureScannerDefaut.EtatBaseV2Async ne testait que DB_ID). Parametres doit vivre comme sans
// elle : la liste (200, aucun scanner de fiche V2) et le choix du scanner de l'agent (200, rien d'ecrit, motif de la base absente).
await Executer(master, $"ALTER DATABASE [{rigV2.Nom}] SET OFFLINE WITH ROLLBACK IMMEDIATE;");
try
{
    using var hl = await http.GetAsync(RoutesEcransMain.Pour(RoutesScanners.Scanners, GreffeRecopie));
    var lusHl = hl.StatusCode == HttpStatusCode.OK ? await hl.Content.ReadFromJsonAsync<ScannersGreffeLus>(json) : null;
    using var choixHl = await http.PostAsJsonAsync(RoutesEcransMain.Pour(RoutesScanners.ScannerDefaut, GreffeRecopie), new ChoixScanner("WIA-Xerox Recopie"), json);
    var defautHl = choixHl.StatusCode == HttpStatusCode.OK ? await choixHl.Content.ReadFromJsonAsync<ScannerDefautV2>(json) : null;
    Exiger(lusHl is { ScannerFicheV2: null } && lusHl.Scanners.Any(s => s.Nom == "WIA-Xerox Recopie")
           && defautHl is { Ecrit: false, IdScanner: null } && defautHl.Motif == EcritureScannerDefaut.MotifBaseAbsente(rigV2.Nom),
        $"Parametres, base V2 HORS LIGNE : la liste des scanners -> {(int)hl.StatusCode} ({lusHl?.Scanners.Length} scanners, fiche V2 « {lusHl?.ScannerFicheV2} ») ; " +
        $"le scanner choisi -> {(int)choixHl.StatusCode}, rien a ecrire (« {defautHl?.Motif} »)");
}
finally { await Executer(master, $"ALTER DATABASE [{rigV2.Nom}] SET ONLINE;"); }

// 6. LES PIECES NUMERISEES SANS LA GED DE RIG v2 (lot 1 du plan-e7d4ca9f, 21/12/2026). Une base VidiGED de banc (celle de RIG v2 : CD,
// FORMAT_DOCUMENT, DOCUMENT, CODE_FORMAT_DOCUMENT et le fichier .bin de son support, lus a OFFSET + 71 sur LONGUEUR - 1 octets,
// VidiGedReadOnly.cs:57-111) porte trois PDF : l'ordonnance d'une IP (v2.VIDIGED_INDEX : titre executoire, surveillance et suivi des IP,
// signature des ordonnances), une requete que la cloture, la signature ou le suivi de la dematerialisation ont rangee en GED SANS fichier
// (une edition qui la pointe), et un acte DEPOT transmis a l'INPI (son export de greffe a cote). La reprise les copie dans la GED de la
// base V3 ; puis la base VidiGED est SUPPRIMEE et le fichier de son support efface : un endroit qui la relirait echouerait. Chaque document
// est relu par le chemin de son endroit et compare octet par octet a celui que RIG v2 lit dans VidiGED (lu AVANT la coupure).
// « Vg » : VIDB_NOMBASE_BD fait 40 caracteres, le nom d'une base jetable en ajoute 36 (meme piege que EcransGeneresBaseCheck).
await using (var vidiged = await BaseJetable.CreerAsync("Vg"))
{
    static byte[] Pdf(string titre)
    {
        using var doc = new PdfSharp.Pdf.PdfDocument();
        doc.Info.Title = titre;
        for (var n = 0; n < 2; n++)
        {
            var page = doc.AddPage();
            using var gfx = PdfSharp.Drawing.XGraphics.FromPdfPage(page);
            gfx.DrawRectangle(PdfSharp.Drawing.XBrushes.Gray, 60, 60 + 40 * n, 300, 14);
        }
        using var flux = new MemoryStream();
        doc.Save(flux, false);
        return flux.ToArray();
    }
    var ordonnance = Guid.Parse("5A0E0000-0000-4000-8000-000002800901");
    var requete = Guid.Parse("5A0E0000-0000-4000-8000-000002800902");
    var acteDepot = Guid.Parse("5A0E0000-0000-4000-8000-000002800903");
    var nonRepris = Guid.Parse("5A0E0000-0000-4000-8000-000002800999");
    var documents = new (Guid Guid, byte[] Octets)[] { (ordonnance, Pdf("ordonnance IP")), (requete, Pdf("requete numerisee")), (acteDepot, Pdf("acte DEPOT")) };
    var support = Path.Combine(Path.GetTempPath(), $"sansv2-vidiged-{Guid.NewGuid():N}.bin");
    using (var bin = new MemoryStream())
    {
        bin.Write(new byte[71]);
        var places = new List<(int Offset, int Longueur)>();
        foreach (var d in documents) { places.Add(((int)bin.Position - 71, d.Octets.Length + 1)); bin.Write(d.Octets); bin.WriteByte(0); }
        await File.WriteAllBytesAsync(support, bin.ToArray());
        await Executer(vidiged.Connexion, """
            CREATE TABLE dbo.CD (ID_CD int NOT NULL PRIMARY KEY, CHEMIN varchar(260) NOT NULL);
            CREATE TABLE dbo.CODE_FORMAT_DOCUMENT (CODE_FORMAT_DOCUMENT varchar(10) NOT NULL PRIMARY KEY, EXTENSION varchar(10) NOT NULL);
            CREATE TABLE dbo.[DOCUMENT] (ID_DOC int NOT NULL PRIMARY KEY, GUID varchar(40) NOT NULL, NOM_DOC_SOURCE varchar(260) NULL, DATE_SUPPRESSION datetime NULL);
            CREATE TABLE dbo.FORMAT_DOCUMENT (ID_DOC int NOT NULL, ID_CD int NOT NULL, CODE_FORMAT_DOCUMENT varchar(10) NOT NULL, COMPRESSION bit NOT NULL,
                OFFSET int NOT NULL, LONGUEUR int NOT NULL);
            INSERT INTO dbo.CODE_FORMAT_DOCUMENT VALUES ('PDF', '.pdf');
            """);
        await Executer(vidiged.Connexion, "INSERT INTO dbo.CD VALUES (1, @c)", ("@c", support));
        foreach (var ((guid, _), (offset, longueur), i) in documents.Zip(places, Enumerable.Range(1, documents.Length)))
            await Executer(vidiged.Connexion, """
                INSERT INTO dbo.[DOCUMENT] VALUES (@id, @g, @s, NULL);
                INSERT INTO dbo.FORMAT_DOCUMENT VALUES (@id, 1, 'PDF', 0, @o, @l);
                """, ("@id", i), ("@g", guid.ToString("D")), ("@s", $"piece{i}.pdf"), ("@o", offset), ("@l", longueur));
    }
    // Ce que RIG v2 lit dans VidiGED, AVANT la coupure : la reference de chaque comparaison.
    var deRigV2 = new Dictionary<Guid, byte[]>();
    await using (var cnVg = new SqlConnection(vidiged.Connexion))
    {
        await cnVg.OpenAsync();
        foreach (var d in documents) deRigV2[d.Guid] = (await ImportPiecesNumerisees.LireAsync(cnVg, d.Guid, CancellationToken.None)).Fichier ?? [];
    }
    Exiger(documents.All(d => deRigV2[d.Guid].AsSpan().SequenceEqual(d.Octets)),
        "VidiGED (prealable) : la base de banc rend les trois PDF tels que RIG v2 les lit (OFFSET + 71, LONGUEUR - 1)");

    // La base V3 du greffe : la GED de RIG v2, l'index des pieces judiciaires, l'edition qui pointe la requete,
    // l'acte DEPOT a transmettre (rcs.ActeDepose et son depot).
    var vcs = new SqlConnectionStringBuilder(vidiged.Connexion);
    static string Crypter(string s) => string.Concat(s.Select((c, i) => ((int)(c ^ "Az5y2b9u3j4q4z1d54f5"[i % 20])).ToString("X2")));
    // Le catalogue et ses mots de passe vivent dans la base commune de RIG v2 (ici la base du banc, supprimee a la coupure) : SOC-118.
    await Executer(vidiged.Connexion, """
        CREATE TABLE dbo.VIDIGED_BASE (VIDB_ID_VIDB int IDENTITY(1,1) NOT NULL PRIMARY KEY, VIDB_CODE_GREFFE varchar(16) NOT NULL, VIDB_NOM varchar(50) NOT NULL,
            VIDB_NOMBASE_BD varchar(40) NOT NULL, VIDB_SERVEUR_BD varchar(40) NOT NULL, VIDB_USER_BD varchar(20) NOT NULL, VIDB_PWD_BD varchar(40) NOT NULL,
            VIDB_WRITABLE bit NOT NULL, VIDB_USER_DIRECT varchar(20) NULL, VIDB_PWD_DIRECT varchar(40) NULL);
        INSERT INTO dbo.VIDIGED_BASE (VIDB_CODE_GREFFE, VIDB_NOM, VIDB_NOMBASE_BD, VIDB_SERVEUR_BD, VIDB_USER_BD, VIDB_PWD_BD, VIDB_WRITABLE,
            VIDB_USER_DIRECT, VIDB_PWD_DIRECT) VALUES (@g, 'JUDICIAIRE', @b, @s, @u, @p, 0, @u, @p);
        """, ("@g", Greffe), ("@b", vcs.InitialCatalog), ("@s", vcs.DataSource), ("@u", vcs.UserID), ("@p", Crypter(vcs.Password)));
    await Executer(greffe.Connexion, """
        CREATE TABLE v2.GED_RIG (GDRG_ID_GED_RIG int IDENTITY(1,1) NOT NULL PRIMARY KEY, GDRG_NUM_DOCUMENT varchar(40) NOT NULL,
            GDRG_GUID_VIDIGED uniqueidentifier NULL, GDRG_BASE_VIDIGED varchar(20) NULL, GDRG_EXTENSION varchar(10) NULL, GDRG_NOM_FICHIER varchar(255) NULL,
            GDRG_FICHIER image NULL, GDRG_FICHIER_PDF image NULL, GDRG_DATE_FICHIER_PDF datetime NULL, GDRG_DATE_ARCHIVAGE datetime NULL,
            GDRG_LOGIN_NT_ARCHIVAGE varchar(35) NULL, GDRG_VIDIGED_X bit NULL, GDRG_REFERENCE varchar(200) NULL, GDRG_NB_PAGE int NULL);
        CREATE TABLE v2.VIDIGED_INDEX (VGIDX_ID_VGIDX int NOT NULL PRIMARY KEY, VGIDX_GUID_DOCUMENT uniqueidentifier NULL);
        CREATE TABLE v2.DEMANDE_EDITION (DMNED_ID_DMNED int NOT NULL PRIMARY KEY, DMNED_NUM_DOCUMENT_EDITION varchar(40) NULL);
        INSERT INTO v2.VIDIGED_INDEX VALUES (2800901, @ordonnance), (2800999, @nonRepris);
        INSERT INTO v2.GED_RIG (GDRG_NUM_DOCUMENT, GDRG_GUID_VIDIGED, GDRG_BASE_VIDIGED, GDRG_EXTENSION, GDRG_DATE_ARCHIVAGE, GDRG_VIDIGED_X, GDRG_REFERENCE)
            VALUES ('SANSV2-REQUETE-2800902', @requete, 'JUDICIAIRE', 'pdf', GETDATE(), 0, 'DEMANDE_EDITION.DMNED_NUM_DOCUMENT_EDITION');
        INSERT INTO v2.DEMANDE_EDITION VALUES (2800902, 'SANSV2-REQUETE-2800902');
        INSERT INTO rcs.CategorieDepot (Code) VALUES ('A');
        INSERT INTO rcs.TypeActe (Code) VALUES ('ACTE');
        SET IDENTITY_INSERT rcs.Depot ON;
        INSERT INTO rcs.Depot (Id, NumeroDepot, DateDepot, CategorieDepot) VALUES (2800904, '2026/000001', '20260115', 'A');
        SET IDENTITY_INSERT rcs.Depot OFF;
        SET IDENTITY_INSERT rcs.ActeDepose ON;
        INSERT INTO rcs.ActeDepose (Id, IdDepot, Ordre, TypeActe, GuidDocument, EtatInpi, EstCommandable, TailleDocument, AvecPageGarde)
            VALUES (2800903, 2800904, 1, 'ACTE', @acte, '1', 1, @taille, 0);
        SET IDENTITY_INSERT rcs.ActeDepose OFF;
        """, ("@ordonnance", ordonnance), ("@nonRepris", nonRepris), ("@requete", requete), ("@acte", acteDepot), ("@taille", (long)documents[2].Octets.Length));
    var exportDepot = Path.Combine(Path.GetTempPath(), $"sansv2-depot-{Guid.NewGuid():N}");
    Directory.CreateDirectory(Path.Combine(exportDepot, Greffe, "DEPOT"));
    await File.WriteAllBytesAsync(Path.Combine(exportDepot, Greffe, "DEPOT", $"{acteDepot:D}.pdf"), deRigV2[acteDepot]);

    // La reprise (seul endroit de la V3 qui lit VidiGED), puis la COUPURE : la base supprimee, le support efface.
    ImportPiecesNumerisees.Bilan reprise;
    ReprisePiecesDepot.Bilan repriseDepot;
    await using (var cn = new SqlConnection(greffe.Connexion))
    {
        await cn.OpenAsync();
        await using var communRigV2 = new SqlConnection(vidiged.Connexion);
        await communRigV2.OpenAsync();
        reprise = await ImportPiecesNumerisees.ReprendreAsync(cn, communRigV2, Greffe, CancellationToken.None);
        repriseDepot = await ReprisePiecesDepot.ReprendreAsync(cn, Greffe, exportDepot, CancellationToken.None);
    }
    Exiger(reprise is { Ajoutees: 2, Refus.Count: 0 } && reprise.Absentes.SequenceEqual([$"JUDICIAIRE {nonRepris:D}"]) && repriseDepot.Ajoutees == 1,
        $"VidiGED : la reprise copie l'ordonnance et la requete dans la GED de la base V3, nomme la piece que VidiGED n'a pas ; l'acte DEPOT vient de l'export " +
        $"({reprise.Ajoutees} copiees, absentes : {string.Join(", ", reprise.Absentes)} ; refus : {string.Join(" ; ", reprise.Refus)} ; DEPOT : {repriseDepot.Ajoutees})");
    await vidiged.DisposeAsync();
    File.Delete(support);
    Directory.Delete(exportDepot, true);
    Exiger(!await BaseExiste(vcs.InitialCatalog) && !File.Exists(support), $"VidiGED coupee : la base {vcs.InitialCatalog} n'existe plus, son support est efface");

    bool PareilQueV2(Guid g, byte[]? lu) => lu is not null && lu.AsSpan().SequenceEqual(deRigV2[g]);
    await using (var cn = new SqlConnection(greffe.Connexion))
    {
        await cn.OpenAsync();
        // InpiImr.cs : le PDF de l'acte transmis a l'INPI (ReprisePiecesDepot.LireAsync, son seul lecteur).
        var (pdfInpi, _) = await ReprisePiecesDepot.LireAsync(cn, 2800903, acteDepot, CancellationToken.None);
        Exiger(PareilQueV2(acteDepot, pdfInpi), "VidiGED coupee, InpiImr.cs : le PDF de l'acte DEPOT se lit dans la GED de la base V3, identique a celui de RIG v2");
        // TitreExecutoireV2.cs (et par lui EcrivainSuiviIp, EcrivainSurveillanceIp, EcrivainOrdonnancesASigner) : l'ordonnance numerisee.
        var lu = await PiecesNumerisees.LireAsync(cn, null, ordonnance, CancellationToken.None);
        var jumeau = await PiecesNumerisees.LireAsync(cn, null, nonRepris, CancellationToken.None);
        Exiger(PareilQueV2(ordonnance, lu.Fichier) && jumeau.Absent,
            "VidiGED coupee, TitreExecutoireV2.cs (suivi et surveillance des IP, signature des ordonnances) : l'ordonnance se lit dans la GED de la base V3, " +
            "identique a celle de RIG v2 ; une piece non reprise est absente (l'IP se traite sans titre, comme RIG v2), sans erreur");
        // LecturePiecesDossier.cs, LectureDossierJudiciaire.cs : une piece reprise passe « Base », une autre reste nommee non reprise.
        ElementLu[] arbre = [new("rubrique", "Pieces", null, "", null,
            [new("piece-reprise", "Ordonnance", null, "", new DocumentLu(EtatDocument.VidiGed, "pdf", 2, Numerisee: ordonnance), []),
             new("piece-non-reprise", "Requete", null, "", new DocumentLu(EtatDocument.VidiGed, "pdf", 1, Numerisee: nonRepris), [])])];
        var resolu = await PiecesNumerisees.ResoudreAsync(cn, arbre, CancellationToken.None);
        Exiger(resolu[0].Elements[0].Document is { Etat: EtatDocument.Base, Numerisee: var g1 } && g1 == ordonnance
               && resolu[0].Elements[1].Document is { Etat: EtatDocument.VidiGed },
            "VidiGED coupee, LecturePiecesDossier.cs et LectureDossierJudiciaire.cs : une piece numerisee reprise s'ouvre (Base, par son GUID) ; " +
            "son jumeau non repris reste « VidiGed », nomme non repris");
    }
    // Les routes du vrai serveur : la piece par son GUID (la visionneuse) et l'edition qui pointe la requete (cloture, signature, suivi demat).
    var parGuid = await http.GetFromJsonAsync<RigV3.Contrats.EcransGeneres.DocumentEdition>(RigV3.Contrats.EcransGeneres.RoutesEcransGeneres.DocumentNumeriseePour(Greffe, ordonnance), json);
    using var inconnue = await http.GetAsync(RigV3.Contrats.EcransGeneres.RoutesEcransGeneres.DocumentNumeriseePour(Greffe, nonRepris));
    Exiger(parGuid is { Type: "application/pdf" } && PareilQueV2(ordonnance, parGuid.Contenu) && inconnue.StatusCode == HttpStatusCode.NotFound,
        $"VidiGED coupee, route de la piece numerisee : le PDF de RIG v2 octet pour octet ; jumeau non repris -> {(int)inconnue.StatusCode}");
    // LecteurDepotsCoffre.cs (PROC_DCOFFRE, lot 7 du plan-9ec7f16d) : le document recu au coffre-fort, par la demande ; jumeau : une demande dont la piece n'est pas reprise.
    await using (var cn = new SqlConnection(greffe.Connexion))
    {
        await cn.OpenAsync();
        await using var poser = new SqlCommand("""
            IF OBJECT_ID(N'v2.DEMAT_CFEC_AJMJ') IS NULL
                CREATE TABLE v2.DEMAT_CFEC_AJMJ (CFECAJ_ID_CFECAJ int NOT NULL PRIMARY KEY, CFECAJ_DATE_CREATION datetime NOT NULL, CFECAJ_ID_DMND int NOT NULL, CFECAJ_GUID_VIDIGED varchar(50) NULL);
            IF OBJECT_ID(N'v2.DEMANDE') IS NULL
                CREATE TABLE v2.DEMANDE (DMND_ID_DMND int NOT NULL PRIMARY KEY, DMND_NUM_DEMANDE varchar(11) NOT NULL, DMND_ETAT_DEMANDE varchar(1) NOT NULL, DMND_CODE_PROSS varchar(32) NOT NULL, DMND_DATE_CREATION datetime NULL);
            IF OBJECTPROPERTY(OBJECT_ID(N'v2.DEMANDE'), 'TableHasIdentity') = 1 SET IDENTITY_INSERT v2.DEMANDE ON;
            INSERT INTO v2.DEMANDE (DMND_ID_DMND, DMND_NUM_DEMANDE, DMND_ETAT_DEMANDE, DMND_CODE_PROSS, DMND_DATE_CREATION) VALUES (9720021, 'D2697200021', 'Q', 'DCOFFRE', GETDATE()), (9720022, 'D2697200022', 'Q', 'DCOFFRE', GETDATE());
            IF OBJECTPROPERTY(OBJECT_ID(N'v2.DEMANDE'), 'TableHasIdentity') = 1 SET IDENTITY_INSERT v2.DEMANDE OFF;
            EXEC sp_executesql N'INSERT INTO v2.DEMAT_CFEC_AJMJ (CFECAJ_ID_CFECAJ, CFECAJ_DATE_CREATION, CFECAJ_ID_DMND, CFECAJ_GUID_VIDIGED) VALUES (9720021, GETDATE(), 9720021, @bon), (9720022, GETDATE(), 9720022, @absent)', N'@bon varchar(50), @absent varchar(50)', @bon, @absent;
            """, cn);
        poser.Parameters.AddWithValue("@bon", ordonnance.ToString("D"));
        poser.Parameters.AddWithValue("@absent", nonRepris.ToString("D"));
        await poser.ExecuteNonQueryAsync();
    }
    // L'agent de ce banc n'a pas la fonction DCOFFRE : la route le refuse, le lecteur rend le document.
    using var recu = await http.GetAsync(RigV3.Contrats.EcransGeneres.RoutesEcransGeneres.DocumentCoffrePour(Greffe, "D2697200021"));
    await using (var cn = new SqlConnection(greffe.Connexion))
    {
        await cn.OpenAsync();
        var bon = await RigV3.Serveur.Socle.EcransGeneres.LecteurDepotsCoffre.DocumentAsync(cn, "D2697200021", CancellationToken.None);
        var absent = await RigV3.Serveur.Socle.EcransGeneres.LecteurDepotsCoffre.DocumentAsync(cn, "D2697200022", CancellationToken.None);
        Exiger(PareilQueV2(ordonnance, bon?.Contenu) && absent is null && recu.StatusCode == HttpStatusCode.Forbidden,
            $"VidiGED coupee, LecteurDepotsCoffre.cs : le document recu au coffre-fort se lit par sa demande, octet pour octet ; jumeau non repris : rien ; sans la fonction DCOFFRE, la route refuse ({(int)recu.StatusCode})");
    }
    var edition = await http.GetFromJsonAsync<RigV3.Contrats.EcransGeneres.DocumentEdition>(RigV3.Contrats.EcransGeneres.RoutesEcransGeneres.DocumentEditionPour(Greffe, 2800902), json);
    Exiger(edition is { Type: "application/pdf" } && PareilQueV2(requete, edition.Contenu),
        $"VidiGED coupee, EcritureCloture.cs, EcrivainOrdonnancesASigner.cs, EcrivainSuiviDematerialisation.cs : l'edition dont la GED pointe la requete " +
        $"numerisee s'ouvre depuis la GED de la base V3, identique a celle de RIG v2 ({edition?.Motif ?? "ouverte"})");
    // Pont/DossierDuGreffePieces.cs : l'apercu ouvre la piece par le pont, branche sur ce serveur.
    var vueNumerisee = await EcranGenere.OuvrirPieceNumeriseeAsync(client, Greffe, ordonnance, _ => { });
    var vueNonReprise = await EcranGenere.OuvrirPieceNumeriseeAsync(client, Greffe, nonRepris, _ => { });
    Exiger(vueNumerisee is { Mode: "pdf", Document.Pages: [var page] } && PareilQueV2(ordonnance, page) && vueNonReprise.Mode == "erreur",
        $"VidiGED coupee, Pont/DossierDuGreffePieces.cs : le pont ouvre la piece reprise (le PDF de RIG v2) ; la non reprise -> {vueNonReprise.Mode} ({vueNonReprise.Message})");
}

await app.StopAsync();
Console.WriteLine();
Console.WriteLine(echecs.Count == 0
    ? "SansV2Check : VERT — la V3 joue Parametres et Messagerie sans la base V2 du greffe ; la recopie porte leurs ecritures dans la V2 tant qu'elle existe."
    : $"SansV2Check : ROUGE — {echecs.Count} echec(s).");
return echecs.Count == 0 ? 0 : 1;

// ---------------------------------------------------------------------------------------------------------------------------

// Le rangement de chaque ligne du tableau « Fichiers » de dependances-v2.md : sa colonne « Rangement », par le chemin de la 1re colonne.
static Dictionary<string, string> Rangements(string chemin)
{
    var resultat = new Dictionary<string, string>(StringComparer.Ordinal);
    var lignes = File.ReadAllLines(chemin, Encoding.UTF8);
    for (var i = 0; i + 1 < lignes.Length; i++)
    {
        if (!lignes[i].StartsWith("| ", StringComparison.Ordinal) || !lignes[i + 1].StartsWith("|---", StringComparison.Ordinal)) continue;
        var entete = Cellules(lignes[i]);
        var iRang = Array.FindIndex(entete, c => c.StartsWith("Rangement", StringComparison.Ordinal));
        if (iRang < 0) continue;
        for (i += 2; i < lignes.Length && lignes[i].StartsWith("| ", StringComparison.Ordinal); i++)
        {
            var c = Cellules(lignes[i]);
            resultat[c[0]] = iRang < c.Length ? c[iRang] : "";
        }
    }
    return resultat;
}

static string[] Cellules(string ligne) => ligne.Trim().Trim('|').Split('|').Select(c => c.Trim()).ToArray();

// Les fichiers .cs de la V3 (hors recopie, comme le releve du lot 1) dont une ligne de CODE nomme la base V2 : son nom dans la fiche du
// greffe (BaseV2, baseV2) ou sa porte d'ouverture (OuvrirBaseV2Async). Rend le fichier et le numero de sa premiere ligne.
static Dictionary<string, int> NommentLaBaseV2(string racine)
{
    var rx = new Regex(@"\bBaseV2\b|\bbaseV2\b|OuvrirBaseV2Async", RegexOptions.CultureInvariant);
    var trouves = new Dictionary<string, int>(StringComparer.Ordinal);
    foreach (var (rel, numero, texte) in LignesDeCode(racine))
        if (rx.IsMatch(texte) && !trouves.ContainsKey(rel)) trouves[rel] = numero;
    return trouves;
}

// Les appels d'OuvrirBaseV2Async dans le serveur hors recopie, sa definition (CatalogueGreffes.cs) exceptee.
static List<string> AppelantsOuvrirBaseV2(string racine)
{
    var rx = new Regex(@"\.OuvrirBaseV2Async\s*\(", RegexOptions.CultureInvariant);
    var trouves = new List<string>();
    foreach (var (rel, numero, texte) in LignesDeCode(racine))
        if (rel.StartsWith("Serveur/", StringComparison.Ordinal) && rx.IsMatch(texte)) trouves.Add($"{rel}:{numero}");
    return trouves;
}

// Chaque ligne de code (hors commentaire) des .cs de Serveur, Pont, Metier, Contrats, Lanceur ; ni Serveur/Recopie/ (la recopie, gardee
// par le plan) ni bin, obj, binverif.
static IEnumerable<(string Rel, int Numero, string Texte)> LignesDeCode(string racine)
{
    var commentaire = new Regex(@"^\s*(//|\*)");
    foreach (var r in new[] { "Serveur", "Pont", "Metier", "Contrats", "Lanceur" })
    {
        var dossier = Path.Combine(racine, r);
        if (!Directory.Exists(dossier)) continue;
        foreach (var f in Directory.EnumerateFiles(dossier, "*.cs", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(racine, f).Replace('\\', '/');
            if (rel.Split('/').Any(p => p is "bin" or "obj" or "binverif" or "node_modules") || rel.StartsWith("Serveur/Recopie/", StringComparison.Ordinal))
                continue;
            var numero = 0;
            foreach (var ligne in File.ReadLines(f))
            {
                numero++;
                if (!commentaire.IsMatch(ligne)) yield return (rel, numero, ligne);
            }
        }
    }
}
