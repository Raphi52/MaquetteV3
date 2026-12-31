using System.Globalization;
using System.IO;          // un projet WPF (net10.0-windows) n'importe pas System.IO ni System.Net.Http d'office
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;
using RigV3.Bancs;
using RigV3.Base;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.Socle;
using RigV3.Serveur;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;
using RigV3Desktop.Pont;

// Banc du LOT 20 du plan « Reconstruction de RIG — phase 3 » (plan-78e3a1ea, 20/12/2026) : le DROIT RIG v2 DE CHAQUE ECRAN sur les routes
// communes des gestes et des lots des ecrans generes (POST RoutesEcransGeneres.Gestes et .Lots, ModuleEcransGeneres.cs). Avant ce lot, ces
// routes n'exigeaient que l'agent admis du greffe : « Libérer une affaire » se jouait sans la fonction LIBAFFAIRE (mesure du lot 7).
//
// CE QU'IL PROUVE :
//   1. la TABLE (Serveur/Socle/EcransGeneres/DroitsDesGestes.cs) : chaque ecrivain trouve par le serveur a sa fonction V2 citee, ou est
//      range « sans fonction V2 » avec sa raison ; aucune entree sans ecrivain ;
//   2. les SOURCES V2 citees (version livree, tests/Communs/SourcesV2.cs) : chaque chemin:ligne existe et porte le code entre guillemets ; la
//      regle de l'accueil (FormRigClientAccueil.cs:1925, :1947) est bien la ;
//   3. le MENU de RIG v2 (dbo.PROCESSUS_ET_FONCTIONALITE de RIG_DEV, lecture seule, si joignable) : chaque fonction y est -- une fonction
//      absente du catalogue serait refusee a TOUS les agents (ServiceDroits : « fonction absente du catalogue ») ;
//   4. la REGLE (DroitsDesGestes.RefusAsync) : une fonction de l'ecran suffit, sinon le motif nomme la premiere ; ecran sans fonction V2 :
//      admis ; ecrivain sans droit decide : refuse ;
//   5. la ROUTE, par le vrai serveur en memoire sur une base jetable : sans LIBAFFAIRE, « Libérer une affaire » rend 403 avec le motif de
//      la V2, rien d'ecrit, rien au journal -- geste, « Vérifier » et lot ; avec la fonction (jumeau), le geste et le lot passent ; le pont
//      de l'ecran (Pont/EcranGenere.cs) affiche ce motif.
// Les controles citent « DROITS-GESTES CAxx » : criteres DEDUITS des sources V2 et de la demande du lot, a recaler sur le carnet
// (docs/reconstruction/socle-droits-gestes.md).
//
// OU IL ECRIT : le SQL Server LOCAL seulement (docker compose up -d), sa base jetable (BaseJetable), supprimee en sortie. RIG_DEV : lecture.

var echecs = new List<string>();
void Exiger(bool ok, string quoi)
{
    Console.WriteLine((ok ? "OK   " : "ECHEC") + " : " + quoi);
    if (!ok) echecs.Add(quoi);
}
void Info(string quoi) => Console.WriteLine("NOTE : " + quoi);

var ecrivains = EcrivainsEcrans.Decouvrir(typeof(IEcrivainEcran).Assembly).ParProcedure;
var table = DroitsDesGestes.ParProcedure;
var sans = DroitsDesGestes.SansFonctionV2;

// ============================================================ 1. LA TABLE

Console.WriteLine($"--- 1. La table : {ecrivains.Count} ecrivains, {table.Count} avec une fonction V2, {sans.Count} sans");
var nonDecides = ecrivains.Keys.Where(p => !table.ContainsKey(p) && !sans.ContainsKey(p)).Order(StringComparer.Ordinal).ToArray();
var deuxFois = table.Keys.Where(sans.ContainsKey).ToArray();
var orphelins = table.Keys.Concat(sans.Keys).Where(p => !ecrivains.ContainsKey(p)).Order(StringComparer.Ordinal).ToArray();
Exiger(nonDecides.Length == 0 && deuxFois.Length == 0 && orphelins.Length == 0,
    $"DROITS-GESTES CA01 : chaque ecrivain a sa fonction V2 OU sa raison d'en etre sans, une seule fois, et aucune entree sans ecrivain " +
    $"(sans droit decide : {string.Join(", ", nonDecides)} ; dans les deux : {string.Join(", ", deuxFois)} ; sans ecrivain : {string.Join(", ", orphelins)})");
var codeFonction = new Regex(@"^[A-Z0-9_]{1,40}$");
var sourceCitee = new Regex(@"^(menu|[^:]+\.(cs|frm|bas):\d+)$");
var malFormees = table.Where(e => e.Value.Fonctions.Length == 0 || e.Value.Fonctions.Any(f => !codeFonction.IsMatch(f))
                                  || e.Value.Fonctions.Distinct(StringComparer.Ordinal).Count() != e.Value.Fonctions.Length
                                  || !sourceCitee.IsMatch(e.Value.SourceV2)).Select(e => e.Key).ToArray();
Exiger(malFormees.Length == 0 && sans.Values.All(r => r.Length > 20),
    $"DROITS-GESTES CA01 : chaque entree porte au moins une fonction (code du menu V2, 40 caracteres au plus, sans doublon) et sa source " +
    $"(chemin:ligne ou « menu ») ; chaque ecran sans fonction dit pourquoi (mal formees : {string.Join(", ", malFormees)})");
Exiger(table.TryGetValue("PROC_LIBAFFAIRE", out var libaffaire) && libaffaire.Fonctions.SequenceEqual(["LIBAFFAIRE"]),
    "DROITS-GESTES CA01 : « Libérer une affaire » (PROC_LIBAFFAIRE) exige LIBAFFAIRE (PROC_LIBAFFAIRE.Designer.cs:44)");

// ============================================================ 2. LES SOURCES V2 CITEES

Console.WriteLine($"--- 2. Les sources V2 citees ({SourcesV2.Origine})");
if (!SourcesV2.Presentes())
    Info($"sources de RIG v2 absentes de ce poste ({SourcesV2.Origine}, autre : RIGV2_SOURCES) : controle des citations non joue");
else
{
    Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    var ansi = Encoding.GetEncoding(1252);
    string? Ligne(string chemin, int n)
    {
        if (SourcesV2.Lire(chemin) is not { } octets) return null;
        var lignes = (chemin.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) ? Encoding.UTF8 : ansi).GetString(octets).ReplaceLineEndings("\n").Split('\n');
        return n >= 1 && n <= lignes.Length ? lignes[n - 1] : null;
    }
    var fausses = new List<string>();
    foreach (var (procedure, droit) in table.Where(e => e.Value.SourceV2 != DroitsDesGestes.Menu))
    {
        var i = droit.SourceV2.LastIndexOf(':');
        var texte = Ligne(droit.SourceV2[..i], int.Parse(droit.SourceV2[(i + 1)..], CultureInfo.InvariantCulture));
        // La ligne citee pose le code de la fonction (MetierCodeProcessus = "X", Case "X") ou celui de l'ecran (Case "COMPTAFOURN").
        if (texte is null || !droit.Fonctions.Append(procedure["PROC_".Length..]).Any(c => texte.Contains($"\"{c}\"", StringComparison.Ordinal)))
            fausses.Add($"{procedure} -> {droit.SourceV2} « {texte?.Trim()} »");
    }
    var cites = table.Count(e => e.Value.SourceV2 != DroitsDesGestes.Menu);
    Exiger(fausses.Count == 0, $"DROITS-GESTES CA02 : les {cites} lignes de la V2 citees existent et portent le code (fausses : {string.Join(" ; ", fausses)})");
    var accueil = @"RIG\EXE\Accueil\RigClientAccueil\Formulaires\FormRigClientAccueil.cs";
    Exiger(Ligne(accueil, 1925)?.Contains("ALaFonctionnalite(codeProcessus)", StringComparison.Ordinal) == true
           && Ligne(accueil, 1947)?.Contains("\"Vous n'êtes pas autorisé à exécuter le processus '\" + codeProcessus + \"'.\"", StringComparison.Ordinal) == true
           && DroitsDesGestes.NonAutorise("X") == "Vous n'êtes pas autorisé à exécuter le processus 'X'.",
        "DROITS-GESTES CA02 : la regle de la V2 -- l'accueil n'execute une entree que si l'agent a sa fonction (FormRigClientAccueil.cs:1925), " +
        "sinon son refus (:1947), repris au mot pres");
}

// ============================================================ 3. LE MENU DE RIG v2 (RIG_DEV, lecture seule)

var chaineRigDev = Environment.GetEnvironmentVariable("RIGV3_RIG_DEV") is { Length: > 0 } c0 ? c0 :
    @"Server=SQL-DEV\DEV;Database=RIG_DEV;Integrated Security=True;Encrypt=True;TrustServerCertificate=True;ApplicationIntent=ReadOnly;Connect Timeout=20";
Console.WriteLine("--- 3. Le menu de RIG v2 (RIG_DEV, lecture seule)");
HashSet<string>? menuV2 = null;
try
{
    await using var cn = new SqlConnection(chaineRigDev);
    await cn.OpenAsync();
    await using var cmd = new SqlCommand("SELECT RTRIM(PROCF_CODE_PROC) FROM dbo.PROCESSUS_ET_FONCTIONALITE;", cn);
    await using var r = await cmd.ExecuteReaderAsync();
    menuV2 = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    while (await r.ReadAsync()) menuV2.Add(r.GetString(0));
}
catch (SqlException e)
{
    Info($"RIG_DEV illisible ({e.Message}, autre : RIGV3_RIG_DEV) : controle du menu non joue");
}
if (menuV2 is not null)
{
    var absentes = table.SelectMany(e => e.Value.Fonctions.Select(f => (e.Key, f))).Where(x => !menuV2.Contains(x.f)).Select(x => $"{x.Key} -> {x.f}").ToArray();
    var sansMenu = sans.Keys.Where(p => menuV2.Contains(p["PROC_".Length..])).ToArray();
    Exiger(absentes.Length == 0 && sansMenu.Length == 0,
        $"DROITS-GESTES CA03 : chaque fonction est au menu de RIG v2 ({menuV2.Count} entrees) -- absente, elle serait refusee a tous ; aucun ecran " +
        $"« sans fonction » n'y a son code (absentes : {string.Join(", ", absentes)} ; au menu malgre tout : {string.Join(", ", sansMenu)})");
}

// ============================================================ 4. LA REGLE

Console.WriteLine("--- 4. La regle (DroitsDesGestes.RefusAsync)");
async Task<string?> Refus(string procedure, params string[] fonctionsDeLAgent)
    => await DroitsDesGestes.RefusAsync(procedure, (f, _) => Task.FromResult(fonctionsDeLAgent.Contains(f, StringComparer.Ordinal)), CancellationToken.None);
Exiger(await Refus("PROC_DCA") == DroitsDesGestes.NonAutorise("DCA") && await Refus("PROC_DCA", "DCA") is null && await Refus("PROC_DCA", "DCADEMAT") is null
       && await Refus("PROC_DCA", "LIBAFFAIRE") == DroitsDesGestes.NonAutorise("DCA"),
    "DROITS-GESTES CA04 : un ecran que deux entrees du menu V2 ouvrent (DCA, DCADEMAT) : l'une ou l'autre suffit ; sans elles (ou avec une autre), " +
    "le refus nomme la premiere");
Exiger(await Refus("PROC_VERIFBASE") is null && await Refus("PROC_INCONNUE_DU_BANC", "LIBAFFAIRE") == DroitsDesGestes.SansDroitDecide("PROC_INCONNUE_DU_BANC"),
    "DROITS-GESTES CA04 : un ecran sans fonction V2 (PROC_VERIFBASE) n'exige que l'agent admis ; un ecrivain dont le droit n'est pas decide est refuse");

// ============================================================ 5. LA ROUTE : base jetable, vrai serveur en memoire

Console.WriteLine("--- 5. La route des gestes et des lots (« Libérer une affaire »)");
const string Greffe = "T001";
const string AvecDroit = @"AMITEL\banc.droits";     // DROITS Ada, IdV2 201, role AVEC : LIBAFFAIRE
const string SansDroit = @"AMITEL\banc.sansdroit";  // SANS Bob, IdV2 202, role SANS : aucune fonction (admis comme lui)
var json = new JsonSerializerOptions(JsonSerializerDefaults.Web);

await using var b = await BaseJetable.CreerAsync("SocleDroitsGestesCheck");
var racine = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../"));
await Migrateur.AppliquerAsync(b.Connexion, Path.Combine(racine, "Base", "migrations"));
await LiensDuJeu.DemandesAsync(b.Connexion);
async Task Sql(string sql, params (string Nom, object? Valeur)[] p)
{
    await using var cn = new SqlConnection(b.Connexion);
    await cn.OpenAsync();
    await using var cmd = new SqlCommand(sql, cn);
    foreach (var (nom, valeur) in p) cmd.Parameters.AddWithValue(nom, valeur ?? DBNull.Value);
    await cmd.ExecuteNonQueryAsync();
}
async Task<string> Val(string sql)
{
    await using var cn = new SqlConnection(b.Connexion);
    await cn.OpenAsync();
    await using var cmd = new SqlCommand(sql, cn);
    return Convert.ToString(await cmd.ExecuteScalarAsync(), CultureInfo.InvariantCulture) ?? "";
}
// Les comptes, la fonction LIBAFFAIRE (comme au menu de RIG_DEV : DLL) et les affaires (rcs.Affaire) : 1 a 4 tenues par 203.
await Sql("""
    INSERT INTO soc.Service (CodeGreffe, Abrege, Nom) VALUES ('T001', 'EXPL', N'Exploitation');
    INSERT INTO soc.Role (Nom, Libelle) VALUES ('AVEC', 'Banc : LIBAFFAIRE'), ('SANS', 'Banc : admis sans fonction');
    INSERT INTO soc.Compte (IdV2, CompteWindows, Nom, Prenom, Abrege, Civilite, CodeGreffe, IdService, Desactive)
    SELECT v.IdV2, v.Compte, v.Nom, v.Prenom, v.Abrege, 'M.', 'T001', s.Id, 0
    FROM (VALUES (201, 'banc.droits', 'DROITS', 'Ada', 'ADRO'), (202, 'banc.sansdroit', 'SANS', 'Bob', 'BSAN'), (203, 'banc.tient', 'TIENT', 'Paul', 'PTIE'))
         AS v (IdV2, Compte, Nom, Prenom, Abrege)
    CROSS JOIN soc.Service s;
    INSERT INTO soc.CompteRole (IdCompte, Role)
    SELECT Id, CASE CompteWindows WHEN 'banc.droits' THEN 'AVEC' ELSE 'SANS' END FROM soc.Compte;
    IF NOT EXISTS (SELECT 1 FROM soc.Fonction WHERE Code = 'LIBAFFAIRE')
        INSERT INTO soc.Fonction (Code, Libelle, TypeV2) VALUES ('LIBAFFAIRE', 'Libération d''affaire', 'DLL');
    INSERT INTO soc.RoleFonction (Role, Fonction) VALUES ('AVEC', 'LIBAFFAIRE');
    INSERT INTO jeu.Affaire (IdCompteEnCours, Libelle) VALUES (203, 'Affaire UN'), (203, 'Affaire DEUX'), (203, 'Affaire TROIS'), (203, 'Affaire QUATRE');
    """);
var instance = new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs()).DataSource;
await Sql("INSERT INTO soc.Greffe (CodeGreffe, Nom, Serveur, BaseV2, BaseV3, EstBeta, EstOutreMer, Fuseau, ModifiePar, ModifieLe) " +
          "VALUES (@c, N'Greffe du banc', @s, 'RIG_BANC_T001', @v3, 0, 0, 'Romance Standard Time', 'banc', SYSDATETIME());",
          ("@c", Greffe), ("@s", instance), ("@v3", b.Nom));
var authentification = new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs());
authentification.Remove("Data Source");

await using var app = ServeurRig.Construire(["--environment", "Development"], s =>
{
    s.WebHost.UseTestServer();
    s.Logging.SetMinimumLevel(LogLevel.Warning);
    s.Configuration[$"ConnectionStrings:{BaseRig.NomConnexion}"] = b.Connexion;
    s.Configuration[CatalogueGreffes.CleAuthentification] = authentification.ConnectionString;
});
await app.StartAsync();
var http = app.GetTestClient();
http.Timeout = TimeSpan.FromSeconds(120);

async Task<(HttpStatusCode Code, string Brut)> Poster(string route, object corps, string compte)
{
    var req = new HttpRequestMessage(HttpMethod.Post, route) { Content = JsonContent.Create(corps, options: json) };
    req.Headers.Add(RoutesIdentite.EnTeteCompte, compte);
    var r = await http.SendAsync(req);
    return (r.StatusCode, await r.Content.ReadAsStringAsync());
}
string Motif(string brut)
{
    try { return JsonDocument.Parse(brut).RootElement.GetProperty("motif").GetString() ?? ""; } catch (Exception) { return brut; }
}
T? Lu<T>(string brut) where T : class
{
    try { return JsonSerializer.Deserialize<T>(brut, json); } catch (JsonException) { return null; }
}
async Task<string> Verrous() => await Val("SELECT STRING_AGG(CONCAT(a.Id, '=', ISNULL(CONVERT(varchar(10), k.IdV2), 'libre')), ',') " +
                                          "WITHIN GROUP (ORDER BY a.Id) FROM rcs.Affaire AS a LEFT JOIN soc.Compte AS k ON k.Id = a.IdCompteEnCours");
async Task<int> Journal() => int.Parse(await Val("SELECT COUNT(*) FROM soc.Journal"), CultureInfo.InvariantCulture);
var routeGeste = RoutesEcransGeneres.GestesPour(Greffe, "PROC_LIBAFFAIRE");
var routeLot = RoutesEcransGeneres.LotsPour(Greffe, "PROC_LIBAFFAIRE");
GesteEcran Liberer(params string[] ids) => new(TypeGeste.Agir, ids, new Dictionary<string, string>()) { Nom = "Libérer" };
LotGestes LotLiberer(bool verifier, params string[] ids)
    => new(TypeGeste.Agir, new Dictionary<string, string>(), [.. ids.Select(i => new LigneLot("ligne-" + i, [i], new Dictionary<string, string>()))])
       { Nom = "Libérer", Verifier = verifier };
var motifV2 = "Vous n'êtes pas autorisé à exécuter le processus 'LIBAFFAIRE'.";

// Sans la fonction : 403, le motif de la V2, rien d'ecrit, rien au journal -- geste, « Vérifier », lot.
var verrousAvant = await Verrous();
var journalAvant = await Journal();
var (cGeste, bGeste) = await Poster(routeGeste, Liberer("1"), SansDroit);
var (cVerif, bVerif) = await Poster(routeGeste, Liberer("1") with { Verifier = true }, SansDroit);
var (cLot, bLot) = await Poster(routeLot, LotLiberer(false, "2", "3"), SansDroit);
var verrousApres = await Verrous();
var journalApres = await Journal();
Exiger(cGeste == HttpStatusCode.Forbidden && Motif(bGeste) == motifV2 && verrousApres == verrousAvant && verrousAvant == "1=203,2=203,3=203,4=203"
       && journalApres == journalAvant,
    $"DROITS-GESTES CA05 : sans LIBAFFAIRE, « Libérer une affaire » par la route des gestes rend 403 « {Motif(bGeste)} » ({(int)cGeste}), " +
    $"l'affaire reste tenue ({verrousApres}), rien au journal ({journalAvant} -> {journalApres})");
Exiger(cVerif == HttpStatusCode.Forbidden && Motif(bVerif) == motifV2,
    $"DROITS-GESTES CA05 : sans la fonction, « Vérifier » est refuse de meme (la V2 n'ouvre pas l'ecran) : {(int)cVerif} « {Motif(bVerif)} »");
Exiger(cLot == HttpStatusCode.Forbidden && Motif(bLot) == motifV2 && Lu<ResultatLot>(bLot)?.Lignes is null or [],
    $"DROITS-GESTES CA06 : sans la fonction, le LOT est refuse en entier avant toute ligne : {(int)cLot} « {Motif(bLot)} », aucune ligne jouee");

// Le pont de l'ecran (Pont/EcranGenere.cs) : le motif de la V2, pas « Vous n'avez pas accès aux données du greffe ».
Environment.SetEnvironmentVariable(ClientServeur.VariableCompte, SansDroit);
ClientServeur pontSansDroit;
try { pontSansDroit = new ClientServeur(new Uri("http://localhost/"), app.GetTestServer().CreateHandler()); }
finally { Environment.SetEnvironmentVariable(ClientServeur.VariableCompte, null); }
var parLePont = await EcranGenere.GesteAsync(pontSansDroit, Greffe, "PROC_LIBAFFAIRE", "Avec une demande", Liberer("1"));
Exiger(parLePont is { Fait: false, SansEcrivain: false } && parLePont.Message == $"Rien n'est enregistré : {motifV2}" && await Verrous() == verrousAvant,
    $"DROITS-GESTES CA05 : l'ecran dit le refus de RIG v2 (« {parLePont.Message} »), rien n'est libere");

// Avec la fonction (jumeau) : le geste et le lot passent, ecrits et traces.
var (cOk, bOk) = await Poster(routeGeste, Liberer("1"), AvecDroit);
var okGeste = Lu<ResultatGeste>(bOk);
var journalGeste = await Journal();
var (cOkLot, bOkLot) = await Poster(routeLot, LotLiberer(false, "2", "3"), AvecDroit);
var okLot = Lu<ResultatLot>(bOkLot);
var journalLot = await Journal();
Exiger(cOk == HttpStatusCode.OK && okGeste is { Fait: true } && okGeste.Message.StartsWith("Affaire n° 1 libérée", StringComparison.Ordinal)
       && journalGeste == journalAvant + 1,
    $"DROITS-GESTES CA05 : avec LIBAFFAIRE, le meme geste passe : {(int)cOk} « {okGeste?.Message} », journal +{journalGeste - journalAvant}");
Exiger(cOkLot == HttpStatusCode.OK && okLot?.Lignes is [{ Resultat.Fait: true }, { Resultat.Fait: true }] && journalLot == journalGeste + 2
       && await Verrous() == "1=libre,2=libre,3=libre,4=203",
    $"DROITS-GESTES CA06 : avec la fonction, le lot passe ligne par ligne ({(int)cOkLot}, journal +{journalLot - journalGeste}) ; " +
    $"l'affaire 4, jamais envoyee, reste tenue ({await Verrous()})");
// ============================================================ 6. LA PREVENTION, CONFIDENTIELLE (code de commerce, art. L. 611-15 ; lot 22 du plan-ed72ac5b)
//
// Ses droits de lecture sont ceux d'avant le passage au modele cible (pcol.Prevention) : la fiche et la liste exigent un agent admis dans le greffe,
// un geste exige MPC, MODPR ou MPR. Un compte refuse ne recoit ni le numero ni le nom.
Console.WriteLine("--- 6. La prevention reste fermee a qui n'a pas le droit");
const string NomSecret = "PREVENTION SECRETE DU BANC";
await Sql("""
    INSERT INTO pcol.TypePrevention (Code, Libelle) SELECT 'BD1', N'prevention du banc' WHERE NOT EXISTS (SELECT 1 FROM pcol.TypePrevention WHERE Code = 'BD1');
    DECLARE @p int; INSERT INTO rcs.Personne (Nature) VALUES (N'Morale'); SET @p = SCOPE_IDENTITY(); INSERT INTO rcs.Identite (IdPersonne, Denomination) VALUES (@p, @nom);
    SET IDENTITY_INSERT pcol.Prevention ON;
    INSERT INTO pcol.Prevention (Id, NumeroPrevention, NomAffaire, IdV2, TypePrevention, IdIdentite) SELECT 901, '2026P00901', @nom, 901, 'BD1', MAX(Id) FROM rcs.Identite WHERE Denomination = @nom;
    SET IDENTITY_INSERT pcol.Prevention OFF;
    """, ("@nom", NomSecret));
async Task<(HttpStatusCode Code, string Brut)> Lire(string route, string compte)
{
    var req = new HttpRequestMessage(HttpMethod.Get, route);
    req.Headers.Add(RoutesIdentite.EnTeteCompte, compte);
    var r = await http.SendAsync(req);
    return (r.StatusCode, await r.Content.ReadAsStringAsync());
}
const string Etranger = @"AMITEL\banc.inconnu";   // aucun compte dans la base du greffe
var ficheSecrete = RoutesEcransGeneres.FichePour(Greffe, "PROC_MPC", "R-901");
var listeSecrete = RoutesEcransGeneres.Pour(Greffe, "PROC_MPC", new RechercheEcran("2026P00901", new Dictionary<string, string>()));
foreach (var (quoi, route) in new[] { ("la fiche", ficheSecrete), ("la liste", listeSecrete) })
{
    var (cNon, bNon) = await Lire(route, Etranger);
    var (cOui, bOui) = await Lire(route, AvecDroit);
    Exiger(cNon == HttpStatusCode.Forbidden && !bNon.Contains(NomSecret, StringComparison.Ordinal) && !bNon.Contains("2026P00901", StringComparison.Ordinal),
        $"DROITS-GESTES CA07 : {quoi} d'une prevention est refusee a un compte sans droit dans le greffe ({(int)cNon}), sans son nom ni son numero");
    Exiger(cOui == HttpStatusCode.OK && bOui.Contains(NomSecret, StringComparison.Ordinal),
        $"DROITS-GESTES CA07 : jumeau, {quoi} s'ouvre a un agent admis ({(int)cOui})");
}
var (cPrv, bPrv) = await Poster(RoutesEcransGeneres.GestesPour(Greffe, "PROC_MPC"), new GesteEcran(TypeGeste.Enregistrer, ["R-901"], new Dictionary<string, string>()), SansDroit);
Exiger(cPrv == HttpStatusCode.Forbidden && Motif(bPrv) == "Vous n'êtes pas autorisé à exécuter le processus 'MPC'."
       && await Val("SELECT NomAffaire FROM pcol.Prevention WHERE Id = 901") == NomSecret,
    $"DROITS-GESTES CA07 : modifier une prevention sans MPC, MODPR ni MPR est refuse ({(int)cPrv} « {Motif(bPrv)} »), rien n'est ecrit");
await app.StopAsync();   // arreter le serveur avant de le liberer (comme EcransGeneresBaseCheck) : ses services de fond s'arretent sans erreur

Console.WriteLine();
Console.WriteLine(echecs.Count == 0 ? "SocleDroitsGestesCheck : tout est vert." : $"SocleDroitsGestesCheck : {echecs.Count} echec(s).");
return echecs.Count == 0 ? 0 : 1;
