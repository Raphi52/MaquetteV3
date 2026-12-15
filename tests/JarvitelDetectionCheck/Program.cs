using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using RigV3.Base;
using RigV3.Contrats.Socle;
using RigV3.Serveur;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Identite;
using RigV3.Serveur.Socle.Supervision;
using RigV3Desktop.Pont;

const string Agent = "banc.un", Autre = "banc.deux", Greffe = "9901";
var dossier = Directory.CreateTempSubdirectory("jarvitel-").FullName;
var fichier = Path.Combine(dossier, "suivis.json");
var file = new SuivisJarvitel(dossier);
var panneObservee = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
var erreur = new ErreurEcran("EcranEssai.Exporter", "SELECT DossierFAUX123", "System.FormatException",
    @"C:\Prive\Piledutest.cs:48", Greffe, null, "POSTE-INTERDIT");
await using var commune = await BaseJetable.CreerAsync("JarvitelJournal");
await using var greffe = await BaseJetable.CreerAsync("JarvitelGreffe");
var sql = new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs());
var serveur = sql.DataSource;
sql.Remove("Data Source");
await Initialiser();

await using (var sans = Construire(actif: false))
{
    await sans.StartAsync();
    using var client = Client(sans, Agent);
    var suivi = await Poster(client, RoutesSupervision.ErreursEcran, erreur);
    Exiger((await Parcours(sans, suivi)).Count == 1 && !File.Exists(fichier)
        && sans.Services.GetRequiredService<PiloteJarvitel>().Suivis is null, "Hors pilote, le journal seul reçoit l'erreur.");
    await sans.StopAsync();
}

await using var app = Construire(actif: true);
await app.StartAsync();
using var un = Client(app, Agent);
using var deux = Client(app, Autre);
using var inconnu = Client(app, "banc.inconnu");
using var ordinaire = Client(app, "hors.pilote");
await Erreur(inconnu, erreur);
await Erreur(ordinaire, erreur);
await Erreur(un, erreur with { CodeGreffe = "9998" });
await Erreur(un, erreur with { Programme = "FilJarvitel.Completer" });
await Erreur(un, erreur with { Programme = "EcranSignalement.Envoyer" });
await Erreur(un, erreur with { Type = "System.OperationCanceledException" });
var premiere = await Erreur(un, erreur);
var lignes = await Parcours(app, premiere);
Exiger(lignes.Single() is { Message: "SELECT DossierFAUX123", Pile: not null } &&
    lignes[0].Pile == erreur.Pile && lignes[0].Compte == Agent, "Le journal RIG garde le détail de l'erreur synthétique.");
await Attendre(() => file.Lister().Length > 0, "Détection automatique avant tout signalement.");
var initial = file.Lister().Single();
Exiger(initial is { Origine: OrigineJarvitel.Detection, Etat: EtatJarvitel.Attente, Messages.Length: 0,
    Greffe: null, Compte: null, Incident.Occurrences: 1 } && (await Echanges(un)).Length == 0,
    "Travail anonyme sans dialogue ouvert. Ni compte inconnu, ni greffe absent, ni annulation, ni incident Jarvitel.");
Environment.SetEnvironmentVariable(ClientServeur.VariableCompte, Agent);
using var transport = new SocketsHttpHandler();
var pont = new ClientServeur(un.BaseAddress!, transport);
var suivante = await SignalementErreurs.SignalerAsync(pont, erreur.Programme, new FormatException("autre dossier"), Greffe);
var derniere = SignalementErreurs.DerniereErreur;
Exiger(suivante is not null && derniere == suivante && derniere.Suivi != premiere,
    "Le pont de RIG a renseigné DerniereErreur avec le nouveau reçu.");
var suiviManuel = await Signaler(un, derniere!.Suivi, "Déclaration alpha");
var lien = RoutesJarvitel.Pour(Greffe, suiviManuel);
var reouvert = new SuivisJarvitel(dossier);
var rattache = reouvert.Lister().Single();
Exiger(rattache.Suivi == initial.Suivi && rattache.Incident is { Occurrences: 2, Fils.Length: 1 } &&
    (await Echanges(un)).Single().Suivi == suiviManuel &&
    (await un.GetFromJsonAsync<EchangeJarvitel>(lien))!.Messages.Single().Texte == "Déclaration alpha",
    "Deux erreurs, un seul travail. DerniereErreur rattache le reçu SOC-022 sans compter une troisième occurrence.");
var bail = file.Reserver(TimeSpan.FromMinutes(1))!;
file.Publier(bail, "Réponse alpha");
Exiger(file.Reserver(TimeSpan.FromMinutes(1)) is null && (await deux.GetAsync(lien)).StatusCode == HttpStatusCode.NotFound
    && (await deux.PostAsJsonAsync(lien, new ComplementJarvitel(1, "interdit"))).StatusCode == HttpStatusCode.NotFound,
    "Une seule correction réservable, échange inaccessible à l'autre compte.");
var seconde = await Erreur(deux, erreur);
var autreSuivi = await Signaler(deux, seconde, "Déclaration bêta");
Exiger(file.Lister().Single() is { Incident.Occurrences: 3, Etat: EtatJarvitel.Analyse } &&
    (await Echanges(deux)).Single().Messages.Single().Texte == "Déclaration bêta"
    && (await Echanges(un)).Single().Messages.Length == 2, "Même incident pour deux agents, messages privés séparés.");
using var complement = await deux.PostAsJsonAsync(RoutesJarvitel.Pour(Greffe, autreSuivi), new ComplementJarvitel(1, "Précision bêta"));
complement.EnsureSuccessStatusCode();
var reprise = file.Reserver(TimeSpan.FromMinutes(1))!;
file.Publier(reprise, "Réponse bêta");
Exiger(reprise.Suivi == bail.Suivi && reprise.Revision == 2 &&
    (await Echanges(un)).Single().Messages.Select(m => m.Texte).SequenceEqual(["Déclaration alpha", "Réponse alpha"]) &&
    (await Echanges(deux)).Single().Messages.Select(m => m.Texte).SequenceEqual(["Déclaration bêta", "Précision bêta", "Réponse bêta"]),
    "Un complément relance le même travail et la réponse va à son auteur seul.");
var json = await File.ReadAllTextAsync(fichier);
Exiger(new[] { Agent, Autre, JsonSerializer.Serialize(Greffe), "SELECT", "DossierFAUX123", "Prive", "Piledutest", "ailleurs", "POSTE-INTERDIT",
    "EcranEssai", "FormatException", "autre dossier", premiere, derniere.Suivi }.All(x => !json.Contains(x, StringComparison.OrdinalIgnoreCase)),
    "Aucune donnée brute du journal, identité, pile, requête, poste ni chemin dans le fichier de travail.");
await Erreur(un, erreur with { Type = "System.IndexOutOfRangeException" });
await Attendre(() => file.Lister().Length == 2, "Une autre exception au même endroit ouvre un travail distinct.");
var version = VersionV3.Normaliser(typeof(ServeurRig).Assembly.GetName().Version!.ToString());
Exiger(file.Lister().Select(d => d.Incident!.Signature).Distinct().Count() == 2 &&
    file.Lister().All(d => d.Incident!.Version == version), $"Signatures distinctes sur la version de RIG {version}.");

try
{
    await pont.LireAsync<string>($"/essai/{Greffe}/panne");
    throw new InvalidOperationException("La route de test aurait dû échouer.");
}
catch (ErreurServeur panne) when (panne.CodeHttp == 500 && panne.Suivi is not null)
{
    var echo = await SignalementErreurs.SignalerAsync(pont, erreur.Programme, panne, Greffe);
    Exiger(echo?.Suivi == panne.Suivi && (await Parcours(app, panne.Suivi)).Count == 2,
        "Une vraie 500 et sa remontée par l'écran partagent le même parcours.");
}
await Attendre(() => file.Lister().Length == 3, "L'exception du serveur est détectée sans signalement.");
var avantPanne = await Journal();
string enPanne;
using (File.Open(Path.Combine(dossier, "suivis.lock"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
{
    // Le verrou interprocessus de Jarvitel attend deux secondes. L'écriture du journal ne doit pas l'attendre.
    enPanne = await Erreur(un, erreur).WaitAsync(TimeSpan.FromSeconds(1.5));
    await panneObservee.Task.WaitAsync(TimeSpan.FromSeconds(8));
    Exiger((await Parcours(app, enPanne)).Single().Message == erreur.Message,
        "Jarvitel verrouillé et échec observé, reçu de RIG immédiat et ligne SQL intacte.");
}
await Attendre(() => file.Lire(initial.Suivi)?.Incident?.Occurrences == 4, "Reprise sans nouvel envoi après déverrouillage.");
Exiger(file.Lister().Length == 3 && file.Lister().Sum(d => d.Incident!.Occurrences) == 6 &&
    (await Journal()).Count == avantPanne.Count + 1 && file.Lire(initial.Suivi)?.Reservation == reprise,
    "Pas de boucle, de seconde correction, de double compte de la 500, ni de perte de réservation.");
var etranger = await Signaler(deux, premiere, "Mon défaut indépendant");
Exiger(file.Lire(etranger) is { Origine: OrigineJarvitel.Signalement } &&
    (await deux.GetAsync(lien)).StatusCode == HttpStatusCode.NotFound && (await Echanges(un)).Length == 1,
    "Un numéro d'erreur d'autrui ne rattache aucun échange à l'incident.");
// Objection du juge final de plan-9691af36 : la question attend la réponse du déclarant, et le
// rattachement d'un autre signalement, tracé en dernier au carnet, ne doit pas rendre le travail.
file.Questionner(reprise, "Diagnostic bêta", "Quelle colonne du tableur ?");
var encore = await Erreur(un, erreur);
await Attendre(() => file.Lire(initial.Suivi)?.Incident?.Occurrences == 5, "Nouvelle occurrence après la question.");
await Signaler(un, encore, "Déclaration gamma");
Exiger(file.Lire(initial.Suivi) is { Etat: EtatJarvitel.Attente, Incident.Fils.Length: 3 } enAttente &&
    !SuivisJarvitel.APrendre(enAttente) && file.Reserver(TimeSpan.FromMinutes(1), initial.Suivi) is null,
    "Une question reste en attente de son déclarant, même après un autre signalement rattaché.");
await app.StopAsync();

Task<IReadOnlyList<ErreurTechnique>> Journal()
    => app.Services.GetRequiredService<JournalErreurs>().RechercherAsync(null, null, null, null, null, null, default);

WebApplication Construire(bool actif)
{
    var app = ServeurRig.Construire(["--environment", "Development", "--urls", "http://127.0.0.1:0"], b =>
    {
        b.Logging.SetMinimumLevel(LogLevel.Warning);
        b.Logging.AddProvider(new TemoinPanne(panneObservee));
        b.Logging.AddFilter<Microsoft.Extensions.Logging.Console.ConsoleLoggerProvider>(null, LogLevel.Critical);
        b.Configuration["ConnectionStrings:RigV3"] = commune.Connexion;
        b.Configuration[CatalogueGreffes.CleAuthentification] = sql.ConnectionString;
        b.Configuration["Supervision:Automatique"] = "false";
        b.Configuration[RoutesJarvitel.Variable] = actif ? dossier : null;
    });
    app.MapGet("/essai/{greffe}/panne", (Func<IResult>)(() => throw new FormatException("SELECT DossierFAUX123")))
        .RequireAuthorization(PolitiquesSocle.AgentAdmis);
    return app;
}

static HttpClient Client(WebApplication serveur, string compte)
{
    var client = new HttpClient { BaseAddress = new Uri(serveur.Urls.Single()) };
    client.DefaultRequestHeaders.Add(RoutesIdentite.EnTeteCompte, compte);
    return client;
}

static Task<IReadOnlyList<ErreurTechnique>> Parcours(WebApplication serveur, string suivi)
    => serveur.Services.GetRequiredService<JournalErreurs>().RechercherAsync(suivi, null, null, null, null, null, default);

static async Task<string> Poster<T>(HttpClient client, string route, T corps)
{
    using var reponse = await client.PostAsJsonAsync(route, corps);
    reponse.EnsureSuccessStatusCode();
    return (await reponse.Content.ReadFromJsonAsync<SuiviErreur>())!.Suivi;
}

static Task<string> Erreur(HttpClient client, ErreurEcran e) => Poster(client, RoutesSupervision.ErreursEcran, e);

static Task<string> Signaler(HttpClient client, string derniere, string phrase)
    => Poster(client, RoutesSupervision.Defauts, new SignalementDefaut(phrase, "Essai", null, Greffe, null, null, derniere, null));

static async Task<EchangeJarvitel[]> Echanges(HttpClient client)
    => (await client.GetFromJsonAsync<EchangeJarvitel[]>(RoutesJarvitel.Pour(Greffe)))!;

static async Task Attendre(Func<bool> satisfait, string titre)
{
    var delai = System.Diagnostics.Stopwatch.StartNew();
    while (!satisfait() && delai.Elapsed < TimeSpan.FromSeconds(8)) await Task.Delay(25);
    Exiger(satisfait(), titre);
}

static void Exiger(bool ok, string titre)
{
    if (!ok) throw new InvalidOperationException(titre);
    Console.WriteLine("OK   " + titre);
}

async Task Initialiser()
{
    var migrations = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../Base/migrations"));
    await Migrateur.AppliquerAsync(commune.Connexion, migrations);
    await Migrateur.AppliquerAsync(greffe.Connexion, migrations);
    await using var cn = new SqlConnection(greffe.Connexion);
    await cn.OpenAsync();
    await using var cmd = new SqlCommand("""
        INSERT INTO soc.Service (CodeGreffe, Abrege, Nom) VALUES (@g, 'TEST', N'Essai');
        INSERT INTO soc.Role (Nom, Libelle) VALUES ('BANC', 'Essai');
        INSERT INTO soc.Compte (CompteWindows, Nom, Prenom, Abrege, Civilite, CodeGreffe, IdService, Desactive, EstAmitel, EstAdministrateur)
        SELECT v.Compte, v.Nom, 'Essai', v.Abrege, 'Mme', @g, s.Id, 0, 0, 0
        FROM (VALUES (@un, 'ALPHA', 'JALP'), (@deux, 'BETA', 'JBET')) v (Compte, Nom, Abrege) CROSS JOIN soc.Service s;
        INSERT INTO soc.CompteRole (IdCompte, Role) SELECT Id, 'BANC' FROM soc.Compte;
        """, cn);
    cmd.Parameters.AddWithValue("@g", Greffe);
    cmd.Parameters.AddWithValue("@un", Agent);
    cmd.Parameters.AddWithValue("@deux", Autre);
    await cmd.ExecuteNonQueryAsync();
    await using var centrale = new SqlConnection(commune.Connexion);
    await centrale.OpenAsync();
    await using var fiche = new SqlCommand("""
        INSERT INTO soc.Greffe (CodeGreffe, Nom, Serveur, BaseV2, BaseV3, EstBeta, EstOutreMer, Fuseau, ModifiePar, ModifieLe)
        VALUES (@g, N'Essai', @serveur, 'RIG_ESSAI', @base, 1, 0, 'Romance Standard Time', 'banc', SYSDATETIME());
        """, centrale);
    fiche.Parameters.AddWithValue("@g", Greffe);
    fiche.Parameters.AddWithValue("@serveur", serveur);
    fiche.Parameters.AddWithValue("@base", greffe.Nom);
    await fiche.ExecuteNonQueryAsync();
}

sealed class TemoinPanne(TaskCompletionSource vu) : ILoggerProvider, ILogger
{
    public ILogger CreateLogger(string categorie) => categorie == typeof(DetectionJarvitel).FullName
        ? this : Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;
    public void Dispose() { }
    public IDisposable? BeginScope<T>(T etat) where T : notnull => null;
    public bool IsEnabled(LogLevel niveau) => niveau >= LogLevel.Warning;
    public void Log<T>(LogLevel niveau, EventId id, T etat, Exception? erreur, Func<T, Exception?, string> formater)
        => vu.TrySetResult();
}
