using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Xml.Linq;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;
using RigV3.Base;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.Socle;
using RigV3.Serveur;
using RigV3.Serveur.Socle.Greffes;
using RigV3Desktop.Pont;

// Banc de TRA-026 « exporter une liste vers un tableur et lancer une requete preparee » (carnet socle-transverse.json ; lot 11 du plan
// « Reconstruction de RIG — phase 3 », 18/12/2026). Mode d'emploi : docs/reconstruction/transverse-exports.md.
//
// LES CRITERES (le carnet n'est pas sur ce poste : leur texte est celui du doc du lot, deduit des sources V2, a confronter au carnet) :
//   CA01  la liste AFFICHEE (colonnes, lignes filtrees, dans l'ordre) s'exporte en un vrai classeur .xlsx, relu ici sans le code qui
//         l'ecrit : titre en A1, entetes en ligne 3, une ligne par ligne de la liste, tableau et volets du classeur de RIG v2 ;
//   CA02  chaque cellule garde son type dans le tableur : nombre, montant, date (et heure) ; un numero a zero de tete, un numero de gestion
//         ou une date impossible restent du texte, au caractere pres ;
//   CA03  une liste vide n'est pas exportee, avec le message de RIG v2 (« Il n'y a aucune donnée à exporter. ») ; une liste sans colonne
//         ou une ligne boiteuse non plus, le motif dit ; l'ecran (le pont) dit le motif, sans fichier ;
//   CA04  seul un agent admis dans le greffe exporte : sans session 401, greffe hors catalogue 404 ;
//   CA05  une requete preparee du catalogue se lance avec ses criteres (valeur par defaut ou saisie) : son resultat revient en classeur,
//         relu, et l'execution est placee dans la file des editions et tracee au journal ;
//   CA06  une requete qui ecrit (mot-cle interdit) ou qui ne rend rien est refusee avec le message de RIG v2, et rien n'est ecrit.
// Il lui faut le SQL Server de developpement : « docker compose up -d » a la racine du depot.

var racine = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../"));
var echecs = new List<string>();
void Exiger(bool ok, string quoi)
{
    Console.WriteLine((ok ? "OK   " : "ECHEC") + " : " + quoi);
    if (!ok) echecs.Add(quoi);
}
var json = new JsonSerializerOptions(JsonSerializerDefaults.Web);

// ============================================================ 0. LES BASES, LE GREFFE, L'AGENT

await using var commune = await BaseJetable.CreerAsync("TraExportsCommune");
await using var greffe = await BaseJetable.CreerAsync("TraExportsGreffe");
await Migrateur.AppliquerAsync(commune.Connexion, Path.Combine(racine, "Base", "migrations"));
await Migrateur.AppliquerAsync(greffe.Connexion, Path.Combine(racine, "Base", "migrations"));
const string Greffe = "9261", GreffeAbsent = "9269", Agent = "banc.exports";

async Task Executer(string connexion, string sql, params (string Nom, object? Valeur)[] p)
{
    await using var cn = new SqlConnection(connexion);
    await cn.OpenAsync();
    await using var cmd = new SqlCommand(sql, cn);
    foreach (var (nom, valeur) in p) cmd.Parameters.AddWithValue(nom, valeur ?? DBNull.Value);
    await cmd.ExecuteNonQueryAsync();
}
async Task<int> Compter(string sql)
{
    await using var cn = new SqlConnection(greffe.Connexion);
    await cn.OpenAsync();
    await using var cmd = new SqlCommand(sql, cn);
    return Convert.ToInt32(await cmd.ExecuteScalarAsync());
}
Task Sql(string sql, params (string Nom, object? Valeur)[] p) => Executer(greffe.Connexion, sql, p);

await Sql("""
    INSERT INTO soc.Service (CodeGreffe, Abrege, Nom) VALUES (@g, 'EXP', N'Exports');
    INSERT INTO soc.Role (Nom, Libelle) VALUES ('BANC', 'Banc TransverseExports');
    INSERT INTO soc.Compte (CompteWindows, Nom, Prenom, Abrege, Civilite, CodeGreffe, IdService, Desactive)
    SELECT @a, 'BANC', 'Exports', 'BANCEXP', 'M.', @g, Id, 0 FROM soc.Service;
    INSERT INTO soc.CompteRole (IdCompte, Role) SELECT Id, 'BANC' FROM soc.Compte;
    -- Lancer une requete preparee (PROC_REQUETES) exige la fonction de l'ecran, LISTES (lot 20 du plan-78e3a1ea : DroitsDesGestes.cs,
    -- PROC_REQUETES.Designer.cs:57) : l'agent du banc l'a, comme un agent habilite.
    IF NOT EXISTS (SELECT 1 FROM soc.Fonction WHERE Code = 'LISTES') INSERT INTO soc.Fonction (Code, Libelle, TypeV2) VALUES ('LISTES', N'Requêtes', 'DLL');
    INSERT INTO soc.RoleFonction (Role, Fonction) VALUES ('BANC', 'LISTES');
    """, ("@g", Greffe), ("@a", Agent));
var serveurBancs = new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs());
var authentification = new SqlConnectionStringBuilder(serveurBancs.ConnectionString);
authentification.Remove("Data Source");   // le serveur et la base viennent du catalogue
await Executer(commune.Connexion,
    "INSERT INTO soc.Greffe (CodeGreffe, Nom, Serveur, BaseV2, BaseV3, EstBeta, EstOutreMer, Fuseau, ModifiePar, ModifieLe) " +
    "VALUES (@c, @n, @s, @v2, @v3, 0, 0, 'Romance Standard Time', 'banc', SYSDATETIME());",
    ("@c", Greffe), ("@n", $"Greffe {Greffe} du banc"), ("@s", serveurBancs.DataSource), ("@v2", "RIG_BANC_" + Greffe), ("@v3", greffe.Nom));

// Les tables de RIG v2 que la requete et la file des editions lisent : les colonnes utiles, aux types de RIG_DEV (jeux PROC_DAS.sql et
// PROC_EDCHQEMIS.sql du banc des ecrans generes).
await Sql("""
    CREATE TABLE v2.AFFAIRE (AFFRE_ID_AFFRE int NOT NULL PRIMARY KEY, AFFRE_LIBELLE varchar(255) NULL, AFFRE_DATE_CREATION datetime NULL);
    INSERT INTO v2.AFFAIRE VALUES (7000001, 'Affaire Alpha', '20260105'), (7000002, 'Affaire Beta', '20260210'), (7000003, 'Affaire Gamma', '20260315'),
                                  (7000009, 'Hors intervalle', '20260401');
    CREATE TABLE v2.DEMANDE_EDITION (DMNED_ID_DMNED int NOT NULL PRIMARY KEY, DMNED_ID_DMND int NULL, DMNED_PHASE_TRAITEMENT varchar(10) NOT NULL,
        DMNED_LIBELLE_DOCUMENT varchar(255) NOT NULL, DMNED_DATE_CREATION datetime NULL, DMNED_TYPE_GENERATION varchar(40) NULL,
        DMNED_CODE_PROCESSUS varchar(40) NULL, DMNED_LIBELLE_SOURCE varchar(255) NULL, DMNED_UTILISATEUR varchar(32) NULL);
    SET IDENTITY_INSERT commun.REQUETE ON;
    INSERT INTO commun.REQUETE (REQ_ID_REQ, REQ_CODE_GREFFE, REQ_NOM, REQ_DOMAINE, REQ_SQL, REQ_DESCRIPTION, REQ_DESACTIVEE, REQ_DATE_CREATION, REQ_USER_CREATION) VALUES
    (500001, NULL, 'Affaires du banc TRA-026', 'BANC',
        'SELECT #TOP# AFFRE_ID_AFFRE AS [Affaire], AFFRE_LIBELLE AS [Libellé], AFFRE_DATE_CREATION AS [Créée le] FROM AFFAIRE WHERE AFFRE_ID_AFFRE BETWEEN @Premiere AND @Derniere ORDER BY AFFRE_ID_AFFRE',
        'Les affaires d''un intervalle de numeros.', 0, GETDATE(), 'banc'),
    (500002, NULL, 'Requete qui supprime (banc TRA-026)', 'BANC',
        'SELECT AFFRE_ID_AFFRE AS [Affaire] FROM AFFAIRE WHERE AFFRE_ID_AFFRE = 0; DELETE FROM AFFAIRE WHERE AFFRE_ID_AFFRE = 7000001', NULL, 0, GETDATE(), 'banc');
    SET IDENTITY_INSERT commun.REQUETE OFF;
    SET IDENTITY_INSERT commun.REQUETE_CRITERE ON;
    INSERT INTO commun.REQUETE_CRITERE (REQCRIT_ID_REQCRIT, REQCRIT_REQUETE_ID, REQCRIT_NOM, REQCRIT_LIBELLE, REQCRIT_TYPE_DATA, REQCRIT_DEFAULT_VALUE,
        REQCRIT_DESCRIPTION, REQCRIT_NUM_ORDRE) VALUES
    (500011, 500001, 'Premiere', 'Première affaire', 'Int', '7000001', NULL, 1),
    (500012, 500001, 'Derniere', 'Dernière affaire', 'Int', '7000003', NULL, 2);
    SET IDENTITY_INSERT commun.REQUETE_CRITERE OFF;
    """);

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
var anonyme = app.GetTestClient();

// Les cellules d'une ligne du classeur, TYPEES, lues dans le XML de la feuille (ECMA-376 Part 1, 18.3.1.4 c : t="s" une chaine partagee,
// sans t un nombre, que son style rend date -- numFmtId 14 ou 22 -- ou decimal « 0.00 » -- numFmtId 2) : « texte:… », « nombre:… »,
// « decimal:… », « date:… ». ClasseurLu (banc des ecrans generes) rend les valeurs ; ceci rend leur type, qu'il ne dit pas. Un fichier qui
// n'est pas un classeur (le CSV d'avant, contre-epreuve) rend « illisible » : le controle est rouge, le banc va au bout.
static string[] CellulesTypees(byte[] octets, int rang)
{
    try { return CellulesTypeesLues(octets, rang); }
    catch (Exception e) when (e is InvalidDataException or InvalidOperationException or NullReferenceException or System.Xml.XmlException)
    {
        return [$"illisible:{e.GetType().Name}"];
    }
}
static string[] CellulesTypeesLues(byte[] octets, int rang)
{
    XNamespace s = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    using var zip = new ZipArchive(new MemoryStream(octets), ZipArchiveMode.Read);
    XDocument Lire(string chemin) { using var f = zip.GetEntry(chemin)!.Open(); return XDocument.Load(f); }
    var chaines = Lire("xl/sharedStrings.xml").Root!.Elements(s + "si").Select(si => string.Concat(si.Descendants(s + "t").Select(t => t.Value))).ToList();
    var formats = Lire("xl/styles.xml").Root!.Element(s + "cellXfs")!.Elements(s + "xf").Select(x => (int?)x.Attribute("numFmtId") ?? 0).ToList();
    var ligne = Lire("xl/worksheets/sheet1.xml").Root!.Element(s + "sheetData")!.Elements(s + "row").First(r => (int)r.Attribute("r")! == rang);
    return [.. ligne.Elements(s + "c").Select(c =>
    {
        var v = (string?)c.Element(s + "v");
        if (v is null) return "vide";
        if ((string?)c.Attribute("t") == "s") return "texte:" + chaines[int.Parse(v)];
        var n = double.Parse(v, System.Globalization.CultureInfo.InvariantCulture);
        return formats[(int?)c.Attribute("s") ?? 0] switch
        {
            14 => "date:" + DateTime.FromOADate(n).ToString("dd/MM/yyyy"),
            22 => "date:" + DateTime.FromOADate(n).ToString("dd/MM/yyyy HH:mm"),
            2 => "decimal:" + n.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture),
            _ => "nombre:" + v,
        };
    })];
}

async Task<(HttpStatusCode Code, ClasseurExporte? Classeur, string? Motif)> Exporter(HttpClient client, string greffeVise, ListeAExporter liste)
{
    var reponse = await client.PostAsJsonAsync(RoutesExports.ClasseurPour(greffeVise), liste, json);
    var corps = await reponse.Content.ReadAsStringAsync();
    if (reponse.StatusCode == HttpStatusCode.OK) return (reponse.StatusCode, JsonSerializer.Deserialize<ClasseurExporte>(corps, json), null);
    string? motif = null;
    try { motif = JsonSerializer.Deserialize<RefusGreffe>(corps, json)?.Motif; } catch (JsonException) { }
    return (reponse.StatusCode, null, motif);
}

// ============================================================ 1. CA01 : LA LISTE AFFICHEE EN VRAI CLASSEUR, RELU

// La liste telle que l'ecran l'affiche (ListeModerne : cellules en texte affiche, Intl fr-FR) : une ligne filtree n'y est deja plus.
var affichee = new ListeAExporter("Dossiers à relancer",
    ["Dossier", "Dénomination", "Montant dû", "Échéance", "Relancé le", "Nombre de relances", "Code postal"],
    [
        ["2026B00490", "SARL ALPHA", "1 234,50 €", "18/12/2026", "17/12/2026 09:30", "3", "01000"],
        ["004151", "SAS BÊTA & FILS", "0,99", "31/02/2026", "", "12", "75001"],
        ["2025A00012", "EURL « GAMMA »", "-45 000,00 €", "01/01/1899", null, "0", "1234567890123456789"],
    ]);
var (codeListe, classeur, _) = await Exporter(http, Greffe, affichee);
string[] relu = [];
try { relu = classeur is null ? [] : ClasseurLu.Lignes(classeur.Contenu); }
catch (Exception e) { Console.WriteLine($"       classeur illisible : {e.GetType().Name} {e.Message}"); }
string[] attendu =
[
    "feuilles : Resultat, Total",
    "Resultat!1 : Dossiers à relancer",
    "Resultat!3 : Dossier | Dénomination | Montant dû | Échéance | Relancé le | Nombre de relances | Code postal",
    "Resultat!4 : 2026B00490 | SARL ALPHA | 1234.50 | 18/12/2026 | 17/12/2026 09:30 | 3 | 01000",
    "Resultat!5 : 004151 | SAS BÊTA & FILS | 0.99 | 31/02/2026 |  | 12 | 75001",
    "Resultat!6 : 2025A00012 | EURL « GAMMA » | -45000.00 | 01/01/1899 |  | 0 | 1234567890123456789",
];
Exiger(codeListe == HttpStatusCode.OK && classeur is { Fichier: "Dossiers à relancer.xlsx", Lignes: 3 } && relu.Take(attendu.Length).SequenceEqual(attendu),
    "TRA-026 CA01 : la liste affichee (7 colonnes, 3 lignes) revient en classeur .xlsx « Dossiers à relancer.xlsx », RELU : titre en A1, " +
    "entetes en ligne 3, les 3 lignes dans l'ordre, chaque valeur au caractere pres" +
    $" (lu : {codeListe}, {classeur?.Fichier}, {string.Join(" / ", relu.Take(attendu.Length))})");
Exiger(relu.Contains("Resultat : volets figés en B4") && relu.Contains("Resultat : tableau Tableau1 A3:G7, ligne de total"),
    $"TRA-026 CA01 : le classeur est celui de RIG v2 (ClasseurExcel) -- volets figes en B4, tableau A3:G7 avec sa ligne de total (lu : {string.Join(" / ", relu.Skip(attendu.Length))})");
Exiger(classeur is not null && classeur.Contenu.Length > 4 && classeur.Contenu[0] == (byte)'P' && classeur.Contenu[1] == (byte)'K',
    "TRA-026 CA01 : le fichier est un paquet OOXML (zip « PK »), pas un texte CSV qu'Excel devinerait");

// ============================================================ 2. CA02 : CHAQUE CELLULE GARDE SON TYPE

if (classeur is not null)
{
    var l4 = CellulesTypees(classeur.Contenu, 4);
    Exiger(l4.SequenceEqual(["texte:2026B00490", "texte:SARL ALPHA", "decimal:1234.50", "date:18/12/2026", "date:17/12/2026 09:30", "nombre:3", "texte:01000"]),
        $"TRA-026 CA02 : un montant « 1 234,50 € » devient un nombre decimal, « 18/12/2026 » une date, « 17/12/2026 09:30 » une date et heure, « 3 » un nombre ; " +
        $"le numero de gestion et le code postal a zero de tete restent du texte (lu : {string.Join(", ", l4)})");
    var l5 = CellulesTypees(classeur.Contenu, 5);
    Exiger(l5.SequenceEqual(["texte:004151", "texte:SAS BÊTA & FILS", "decimal:0.99", "texte:31/02/2026", "vide", "nombre:12", "nombre:75001"]),
        $"TRA-026 CA02 (jumeaux) : « 004151 » reste texte et « 75001 » devient nombre ; « 31/02/2026 », date impossible, reste texte ; une cellule vide reste vide (lu : {string.Join(", ", l5)})");
    var l6 = CellulesTypees(classeur.Contenu, 6);
    Exiger(l6.SequenceEqual(["texte:2025A00012", "texte:EURL « GAMMA »", "decimal:-45000.00", "texte:01/01/1899", "vide", "nombre:0", "texte:1234567890123456789"]),
        $"TRA-026 CA02 (bornes) : un montant negatif groupe devient nombre ; une date avant 1900 et un nombre de 19 chiffres (Excel n'en garde que 15) restent texte (lu : {string.Join(", ", l6)})");
}
// Les formes que l'ecran envoie vraiment, mesurees sur la copie de dev (liste « Taux de TVA » rouverte dans Excel, 18/12/2026) : le decimal
// « 0.00 » a point des lecteurs (LecteurTauxTva.Taux), le « — » d'une cellule vide (lisible, FormeReferentiel.tsx), l'entier groupe par
// une espace fine de toLocaleString('fr-FR') (FormeEtat.tsx).
var formes = await Exporter(http, Greffe, new ListeAExporter("Formes de l'écran", ["Taux", "Code", "Vide", "Nombre", "Taux à trois"],
    [["18.60", "1.1", "—", "1 234", "18.605"]]));
var lf = formes.Classeur is null ? [] : CellulesTypees(formes.Classeur.Contenu, 4);
Exiger(lf.SequenceEqual(["decimal:18.60", "texte:1.1", "vide", "nombre:1234", "texte:18.605"]),
    $"TRA-026 CA02 (formes de l'ecran) : « 18.60 » du serveur devient un nombre, « — » une cellule vide, « 1 234 » (espace fine) un nombre ; " +
    $"jumeaux : « 1.1 » (un code) et « 18.605 » restent texte (lu : {string.Join(", ", lf)})");

// ============================================================ 3. CA03 : CE QUI NE S'EXPORTE PAS, ET POURQUOI

var vide = await Exporter(http, Greffe, new ListeAExporter("Liste vide", ["A", "B"], []));
Exiger(vide is { Code: HttpStatusCode.BadRequest, Classeur: null, Motif: RoutesExports.AucuneDonnee },
    $"TRA-026 CA03 : une liste sans ligne n'est pas exportee, avec le message de RIG v2 « {RoutesExports.AucuneDonnee} » (lu : {vide.Code}, {vide.Motif})");
var uneLigne = await Exporter(http, Greffe, new ListeAExporter("Une ligne", ["A", "B"], [["x", "y"]]));
Exiger(uneLigne is { Code: HttpStatusCode.OK, Classeur.Lignes: 1 },
    $"TRA-026 CA03 (jumeau) : une seule ligne s'exporte (lu : {uneLigne.Code}, {uneLigne.Classeur?.Lignes} ligne)");
var sansColonne = await Exporter(http, Greffe, new ListeAExporter("Sans colonne", [], [[]]));
var boiteuse = await Exporter(http, Greffe, new ListeAExporter("Boiteuse", ["A", "B"], [["x", "y"], ["z"]]));
Exiger(sansColonne is { Code: HttpStatusCode.BadRequest, Motif: RoutesExports.SansColonne }
       && boiteuse is { Code: HttpStatusCode.BadRequest, Classeur: null } && boiteuse.Motif == RoutesExports.LigneBoiteuse(2, 1, 2),
    $"TRA-026 CA03 : une liste sans colonne, ou dont une ligne n'a pas une cellule par colonne, n'est pas exportee, le motif dit (lu : {sansColonne.Motif} / {boiteuse.Motif})");

// Le pont de l'ecran (Pont/ExportListe.cs) contre ce serveur : le fichier et ses octets, ou le motif, sans fichier.
Environment.SetEnvironmentVariable(ClientServeur.VariableCompte, Agent);
ClientServeur client;
try { client = new ClientServeur(new Uri("http://localhost/"), app.GetTestServer().CreateHandler()); }
finally { Environment.SetEnvironmentVariable(ClientServeur.VariableCompte, null); }
var parLePont = await ExportListe.ExporterAsync(client, Greffe, affichee);
string[] reluPont = [];
try { reluPont = parLePont.Contenu is null ? [] : ClasseurLu.Lignes(Convert.FromBase64String(parLePont.Contenu)); } catch (Exception) { }
Exiger(parLePont is { Fichier: "Dossiers à relancer.xlsx", Motif: null } && reluPont.Take(attendu.Length).SequenceEqual(attendu),
    $"TRA-026 CA01 (pont) : Liste.ExporterClasseur rend le classeur de la liste, en base64, relu a l'identique (lu : {parLePont.Fichier}, {parLePont.Motif})");
var videPont = await ExportListe.ExporterAsync(client, Greffe, new ListeAExporter("Liste vide", ["A"], []));
var sansServeur = await ExportListe.ExporterAsync(null, null, affichee);
var sansGreffe = await ExportListe.ExporterAsync(client, null, affichee);
Exiger(videPont is { Contenu: null, Motif: RoutesExports.AucuneDonnee } && sansServeur is { Contenu: null, Motif: ExportListe.SansServeur }
       && sansGreffe is { Contenu: null, Motif: ExportListe.SansGreffe },
    $"TRA-026 CA03 (pont) : l'ecran recoit le motif et aucun fichier -- liste vide, sans serveur, sans greffe (lu : {videPont.Motif} / {sansServeur.Motif} / {sansGreffe.Motif})");

// ============================================================ 4. CA04 : SEUL UN AGENT ADMIS DANS LE GREFFE EXPORTE

var sansSession = await anonyme.PostAsJsonAsync(RoutesExports.ClasseurPour(Greffe), affichee, json);
var horsCatalogue = await Exporter(http, GreffeAbsent, affichee);
Exiger(sansSession.StatusCode == HttpStatusCode.Unauthorized && horsCatalogue is { Code: HttpStatusCode.NotFound, Classeur: null } && codeListe == HttpStatusCode.OK,
    $"TRA-026 CA04 : sans session 401 ({(int)sansSession.StatusCode}), greffe hors catalogue 404 ({(int)horsCatalogue.Code}) ; l'agent admis du greffe {Greffe} : 200 ({(int)codeListe})");

// ============================================================ 5. CA05 : LANCER UNE REQUETE PREPAREE

var journalAvant = await Compter("SELECT COUNT(*) FROM soc.Journal");
async Task<(HttpStatusCode Code, ResultatGeste? Resultat)> Lancer(int requete, string? criteres = null)
{
    var valeurs = new Dictionary<string, string>();
    if (criteres is not null) valeurs["Critères"] = criteres;
    var reponse = await http.PostAsJsonAsync(RoutesEcransGeneres.GestesPour(Greffe, "PROC_REQUETES"),
        new GesteEcran(TypeGeste.Agir, [requete.ToString()], valeurs) { Nom = "Exécuter" }, json);
    return (reponse.StatusCode, await reponse.Content.ReadFromJsonAsync<ResultatGeste>(json));
}
var parDefaut = await Lancer(500001);
string[] reluRequete = [];
try { reluRequete = parDefaut.Resultat?.Fichier is { EnBase64: true } f ? ClasseurLu.Lignes(Convert.FromBase64String(f.Contenu)) : []; } catch (Exception) { }
Exiger(parDefaut is { Code: HttpStatusCode.OK, Resultat: { Fait: true, Fichier.Nom: "Affaires du banc TRA-026.xlsx" } }
       && reluRequete.Skip(1).Take(5).SequenceEqual([
           "Resultat!1 : Affaires du banc TRA-026",
           "Resultat!3 : Affaire | Libellé | Créée le",
           "Resultat!4 : 7000001 | Affaire Alpha | 05/01/2026",
           "Resultat!5 : 7000002 | Affaire Beta | 10/02/2026",
           "Resultat!6 : 7000003 | Affaire Gamma | 15/03/2026"]),
    $"TRA-026 CA05 : la requete preparee « Affaires du banc TRA-026 », criteres a leur valeur par defaut, rend ses 3 lignes en classeur, relu " +
    $"(lu : {parDefaut.Code}, {parDefaut.Resultat?.Message}, {string.Join(" / ", reluRequete.Skip(1).Take(5))})");
var saisie = await Lancer(500001, "Première affaire = 7000002 ; Dernière affaire = 7000009");
string[] reluSaisie = [];
try { reluSaisie = saisie.Resultat?.Fichier is { EnBase64: true } f ? ClasseurLu.Lignes(Convert.FromBase64String(f.Contenu)) : []; } catch (Exception) { }
Exiger(saisie is { Code: HttpStatusCode.OK, Resultat.Fait: true }
       && reluSaisie.Where(l => l.StartsWith("Resultat!", StringComparison.Ordinal) && !l.StartsWith("Resultat!1 ", StringComparison.Ordinal)
                                && !l.StartsWith("Resultat!3 ", StringComparison.Ordinal) && !l.Contains("Total", StringComparison.Ordinal))
              .Select(l => l.Split(" : ")[1].Split(" | ")[0]).SequenceEqual(["7000002", "7000003", "7000009"]),
    $"TRA-026 CA05 : les criteres SAISIS remplacent les valeurs par defaut (7000002 a 7000009 : trois affaires) (lu : {saisie.Code}, {saisie.Resultat?.Message})");
var editions = await Compter("SELECT COUNT(*) FROM v2.DEMANDE_EDITION WHERE DMNED_TYPE_GENERATION = 'REPORT_SQL' AND DMNED_CODE_PROCESSUS = 'REQUETES' AND DMNED_LIBELLE_DOCUMENT = 'Affaires du banc TRA-026'");
var journalApres = await Compter("SELECT COUNT(*) FROM soc.Journal");
Exiger(editions == 2 && journalApres > journalAvant,
    $"TRA-026 CA05 : chaque execution est placee dans la file des editions (REPORT_SQL, processus REQUETES : {editions} sur 2) et tracee au journal des gestes ({journalAvant} -> {journalApres})");

// ============================================================ 6. CA06 : CE QU'UNE REQUETE PREPAREE NE FAIT PAS

var affairesAvant = await Compter("SELECT COUNT(*) FROM v2.AFFAIRE");
var editionsAvant = await Compter("SELECT COUNT(*) FROM v2.DEMANDE_EDITION");
var supprime = await Lancer(500002);
var rien = await Lancer(500001, "Première affaire = 1 ; Dernière affaire = 2");
Exiger(supprime is { Code: HttpStatusCode.UnprocessableEntity, Resultat: { Fait: false, Fichier: null } }
       && supprime.Resultat.Message == "La requête SQL contient le mot-clé interdit : DELETE.",
    $"TRA-026 CA06 : une requete qui supprime est refusee par le controle de securite de RIG v2 (lu : {supprime.Code}, {supprime.Resultat?.Message})");
Exiger(rien is { Code: HttpStatusCode.UnprocessableEntity, Resultat: { Fait: false, Fichier: null } }
       && rien.Resultat.Message == "« Affaires du banc TRA-026 » : Nombre de données extraites : 0. Il n'y a aucune donnée à exporter.",
    $"TRA-026 CA06 : une requete sans resultat est refusee avec le message de RIG v2 (lu : {rien.Code}, {rien.Resultat?.Message})");
Exiger(await Compter("SELECT COUNT(*) FROM v2.AFFAIRE") == affairesAvant && await Compter("SELECT COUNT(*) FROM v2.DEMANDE_EDITION") == editionsAvant,
    $"TRA-026 CA06 : refusees, rien n'est ecrit -- les {affairesAvant} affaires et les {editionsAvant} editions restent");

await app.StopAsync();
Console.WriteLine();
Console.WriteLine(echecs.Count == 0 ? "TransverseExportsCheck : VERT" : $"TransverseExportsCheck : {echecs.Count} ECHEC(S)");
return echecs.Count == 0 ? 0 : 1;
