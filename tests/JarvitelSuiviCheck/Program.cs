using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RigV3.Base;
using RigV3.Contrats.Socle;
using RigV3.Serveur;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Supervision;
using static RigV3.Contrats.Socle.EtatJarvitel;

// Sans argument : le vrai POST SOC-022 sur Kestrel et des bases jetables, puis la file interprocessus.
// --file : sans SQL. --servir <répertoire temporaire existant> : la même instance pour l'essai dans RIG.
// Le fichier instance.json donne l'adresse et le dossier du pilote. Créer le fichier fin pour arrêter l'essai.
// --preuve SUIVI PILOTE ESSAI : intégration avec le vérificateur de livraison, sur un essai préparé à la révision 1.
const string Agent = "banc.un", Autre = "banc.deux", Exploitation = "banc.exploitation";
const string A = "9901", B = "9902";
var racine = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../"));
var dossier = Directory.CreateTempSubdirectory("jarvitel-").FullName;
var servir = args is ["--servir", _];
if (args is ["--preuve", var numero, var pilote, var essai])
{
    var controles = new SuivisJarvitel(dossier);
    controles.Signaler(new(1, numero, DateTime.UtcNow, A, Agent, "ESSAI", "Export", null, null, null, null, "Essai de réception."));
    var reservation = controles.Reserver(TimeSpan.FromMinutes(5))!;
    controles.Avancer(reservation, Correction, "Essai préparé.");
    controles.Avancer(reservation, Tests, "Contrôle de la proposition.");
    var fauxRecu = new PreuveJarvitel(numero, 1, pilote, essai, new string('0', 64));
    Refuser(() => controles.ConfirmerAsync(reservation, fauxRecu).GetAwaiter().GetResult());
    Exiger(controles.Lire(numero) is { Etat: Tests, Preuves.Length: 0 }, "Un reçu inventé ne valide rien.");
    var livre = await controles.LivrerAsync(reservation, pilote, essai, messageApresVerification: "Contrôle de l'export réussi.");
    var relu = new SuivisJarvitel(dossier).Lire(numero)!;
    Exiger(livre.Etat == LivreVerifie && relu is { Etat: LivreVerifie, Reservation: null, Preuves.Length: 1 }
        && relu.Preuves.Single() == livre.Preuves.Single() &&
        controles.Echange(numero, Agent, A) is { Etat: LivreVerifie, Messages.Length: 2 },
        "Reçu vérifié sur l'instance livrée, retrouvé sur disque et statut visible par le déclarant.");
    Refuser(() => controles.ConfirmerAsync(reservation, relu.Preuves.Single()).GetAwaiter().GetResult());
    return;
}
if (args is ["--file"])
{
    VerifierFile();
    return;
}

await using var commune = await BaseJetable.CreerAsync("JarvitelCommune");
await using var premier = await BaseJetable.CreerAsync("JarvitelA");
await using var second = await BaseJetable.CreerAsync("JarvitelB");
var sql = new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs());
var serveur = sql.DataSource;
sql.Remove("Data Source");
await Initialiser(commune, "9999", true);
await Initialiser(premier, A, false);
await Initialiser(second, B, false);

await using var app = ServeurRig.Construire(["--environment", "Development", "--urls", "http://127.0.0.1:0"], b =>
{
    b.Logging.SetMinimumLevel(LogLevel.Error);
    b.Configuration["ConnectionStrings:RigV3"] = commune.Connexion;
    b.Configuration[CatalogueGreffes.CleAuthentification] = sql.ConnectionString;
    b.Configuration["Supervision:Automatique"] = "false";
    b.Configuration[RoutesJarvitel.Variable] = dossier;
});
await app.StartAsync();
var adresse = app.Urls.Single();
var file = app.Services.GetRequiredService<PiloteJarvitel>().Suivis ?? throw new Exception("Pilote inactif.");
if (servir)
{
    var sortie = Path.GetFullPath(args[1]);
    if (!sortie.StartsWith(Path.GetTempPath(), StringComparison.OrdinalIgnoreCase) || !Directory.Exists(sortie))
        throw new ArgumentException("Répertoire temporaire d'essai attendu.");
    var info = new { adresse, dossier, compte = Agent, greffe = A, exploitation = Exploitation };
    // L'apparition d'instance.json est le signal de disponibilité pour les trois lecteurs.
    // Publier dans le même dossier après fermeture du flux, sans remplacer une autre séance.
    var temporaire = Path.Combine(sortie, $"instance-{Guid.NewGuid():N}.tmp");
    await using (var flux = File.Open(temporaire, FileMode.CreateNew, FileAccess.Write))
        await JsonSerializer.SerializeAsync(flux, info);
    File.Move(temporaire, Path.Combine(sortie, "instance.json"));
    Console.WriteLine(JsonSerializer.Serialize(info));
    while (!File.Exists(Path.Combine(sortie, "fin")) && !app.Lifetime.ApplicationStopping.IsCancellationRequested)
        await Task.Delay(250);
    await app.StopAsync();
    return;
}

var configuration = new ConfigurationManager { [RoutesJarvitel.Variable] = dossier };
var baseEssai = new BaseRig(commune.Connexion);
var horsBanc = new BaseRig(new SqlConnectionStringBuilder(commune.Connexion) { InitialCatalog = "hors_banc" }.ConnectionString);
var prefixeSeul = new BaseRig(new SqlConnectionStringBuilder(commune.Connexion)
    { InitialCatalog = BaseJetable.Prefixe + "JarvitelPartage" }.ConnectionString);
Exiger(new PiloteJarvitel(app.Environment, configuration, prefixeSeul).Suivis is null,
    "Un préfixe Jarvitel sans identifiant de base jetable ne suffit pas pour activer le pilote.");
Exiger(new PiloteJarvitel(new Environnement("Production"), configuration, baseEssai).Suivis is null &&
       new PiloteJarvitel(app.Environment, configuration, horsBanc).Suivis is null &&
       new PiloteJarvitel(app.Environment, new ConfigurationManager(), baseEssai).Suivis is null,
       "Pilote absent en production, sur une base ordinaire ou sans activation.");

using var un = Client(Agent);
using var deux = Client(Autre);
using var exploitation = Client(Exploitation);
var signalement = new SignalementDefaut("Le tri disparaît.", "Accueil", null, A, "1.0", DateTimeOffset.Now, null, "ESSAI");
var recu = await Envoyer(signalement);
var suivi = recu.Suivi;
var route = RoutesJarvitel.Pour(A, suivi);
var autreGreffe = RoutesJarvitel.Pour(B, suivi);
var message = new ComplementJarvitel(1, "Au retour à la liste.");
var refusCompte = await deux.PostAsJsonAsync(route, message);
var refusGreffe = await un.PostAsJsonAsync(autreGreffe, message);
var emprunt = await deux.PostAsJsonAsync(route, new { compte = Agent, greffe = A, revision = 1, texte = "Autre compte." });
Exiger(emprunt.StatusCode == HttpStatusCode.NotFound && file.Lire(suivi)?.Revision == 1,
    "Le corps de la requête ne peut pas remplacer l'identité de session.");
Exiger(refusCompte.StatusCode == HttpStatusCode.NotFound && refusGreffe.StatusCode == HttpStatusCode.NotFound &&
    (await deux.GetAsync(route)).StatusCode == HttpStatusCode.NotFound &&
    (await un.GetAsync(autreGreffe)).StatusCode == HttpStatusCode.NotFound &&
    (await deux.GetFromJsonAsync<EchangeJarvitel[]>(RoutesJarvitel.Pour(A)))!.Length == 0 &&
    (await un.GetFromJsonAsync<EchangeJarvitel[]>(RoutesJarvitel.Pour(B)))!.Length == 0,
    "Même suivi connu : lecture et complément refusés à l'autre compte et dans l'autre greffe, listes vides.");
Exiger((await un.GetAsync(RoutesSupervision.DefautsSignales)).StatusCode == HttpStatusCode.Forbidden &&
    (await exploitation.GetAsync(route)).StatusCode == HttpStatusCode.Forbidden, "Les droits d'exploitation et de greffe restent séparés.");

var reponses = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => un.PostAsJsonAsync(route, message)));
Exiger(reponses.Count(r => r.IsSuccessStatusCode) == 1 && reponses.Count(r => r.StatusCode == HttpStatusCode.Conflict) == 4,
    "Cinq requêtes sur la même révision : un seul complément, quatre conflits.");
var lecture = (await un.GetFromJsonAsync<EchangeJarvitel[]>(RoutesJarvitel.Pour(A)))!.Single();
var stockage = new SuivisJarvitel(dossier);
var historique = (await exploitation.GetFromJsonAsync<DefautSignale[]>(RoutesSupervision.DefautsSignales))!.Single();
Exiger(lecture is { Revision: 2, Etat: Attente, Messages.Length: 2 } && lecture.Suivi == suivi &&
    lecture.Messages.Select(m => m.Texte).SequenceEqual([signalement.Phrase, message.Texte]) &&
    stockage.Lire(suivi)?.Messages.Length == 2 && historique.Suivi == suivi && historique.Compte == Agent &&
    historique.CodeGreffe == A && stockage.Signaler(historique).Revision == 2,
    "Réouverture sur disque et en HTTP : un seul défaut SQL, même suivi, deux messages, aucun doublon.");
var bail = stockage.Reserver(TimeSpan.FromMinutes(1))!;
stockage.Avancer(bail, ADecider, "Carnet privé", "Précision demandée.");
var publicLu = await un.GetStringAsync(route);
Exiger(!publicLu.Contains("Carnet") && !publicLu.Contains("carnet") && !publicLu.Contains(Agent) && !publicLu.Contains("reservation")
    && !publicLu.Contains("preuves") && publicLu.Contains("ADecider") && publicLu.Contains("demandée"),
    "Statut réel et message public lus sans identité, carnet, bail ni preuves.");
var faux = await Envoyer(signalement with { CodeGreffe = "9998" });
Exiger(stockage.Lire(faux.Suivi) is null, "Un greffe déclaré sans admission n'ouvre aucun échange.");

using (File.Open(Path.Combine(dossier, "suivis.json"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
{
    var panne = await Envoyer(signalement);
    var suivis = await exploitation.GetFromJsonAsync<DefautSignale[]>(RoutesSupervision.DefautsSignales);
    Exiger(suivis!.Count(x => x.Suivi == panne.Suivi) == 1 && panne.Message.Contains(panne.Suivi),
        "Jarvitel en panne (stockage inaccessible) : reçu SOC-022 et défaut unique retrouvés en Supervision.");
}
await app.StopAsync();
VerifierFile();

HttpClient Client(string compte)
{
    var client = new HttpClient { BaseAddress = new Uri(adresse) };
    client.DefaultRequestHeaders.Add(RoutesIdentite.EnTeteCompte, compte);
    return client;
}

async Task<SuiviErreur> Envoyer(SignalementDefaut s)
{
    var reponse = await un.PostAsJsonAsync(RoutesSupervision.Defauts, s);
    reponse.EnsureSuccessStatusCode();
    var retour = (await reponse.Content.ReadFromJsonAsync<SuiviErreur>())!;
    Exiger(reponse.Headers.GetValues(RoutesSupervision.EnTeteSuivi).Single() == retour.Suivi && Suivis.Normaliser(retour.Suivi) != null,
        $"SOC-022 : suivi {retour.Suivi} identique dans le reçu et l'en-tête.");
    return retour;
}

async Task Initialiser(BaseJetable b, string greffe, bool centrale)
{
    await Migrateur.AppliquerAsync(b.Connexion, Path.Combine(racine, "Base", "migrations"));
    await using var cn = new SqlConnection(b.Connexion);
    await cn.OpenAsync();
    await using var cmd = new SqlCommand("""
        INSERT INTO soc.Service (CodeGreffe, Abrege, Nom) VALUES (@g, 'TEST', N'Essai');
        INSERT INTO soc.Role (Nom, Libelle) VALUES ('BANC', 'Essai Jarvitel');
        INSERT INTO soc.Compte (CompteWindows, Nom, Prenom, Abrege, Civilite, CodeGreffe, IdService, Desactive, EstAmitel, EstAdministrateur)
        SELECT v.Compte, v.Nom, 'Essai', v.Abrege, 'Mme', @g, s.Id, 0, v.Amitel, 0
        FROM (VALUES (@un, 'ALPHA', 'JALP', 0), (@deux, 'BETA', 'JBET', 0), (@ex, 'EXPLOITATION', 'JEXP', 1)) v (Compte, Nom, Abrege, Amitel)
        CROSS JOIN soc.Service s WHERE v.Amitel = @commun;
        INSERT INTO soc.CompteRole (IdCompte, Role) SELECT Id, 'BANC' FROM soc.Compte;
        IF @commun = 1
            INSERT INTO soc.Greffe (CodeGreffe, Nom, Serveur, BaseV2, BaseV3, EstBeta, EstOutreMer, Fuseau, ModifiePar, ModifieLe)
            VALUES (@a, N'Greffe Alpha', @serveur, 'RIG_ESSAI_A', @premier, 1, 0, 'Romance Standard Time', 'banc', SYSDATETIME()),
                   (@b, N'Greffe Bêta', @serveur, 'RIG_ESSAI_B', @second, 1, 0, 'Romance Standard Time', 'banc', SYSDATETIME());
        """, cn);
    cmd.Parameters.AddWithValue("@g", greffe);
    cmd.Parameters.AddWithValue("@commun", centrale);
    cmd.Parameters.AddWithValue("@un", Agent);
    cmd.Parameters.AddWithValue("@deux", Autre);
    cmd.Parameters.AddWithValue("@ex", Exploitation);
    cmd.Parameters.AddWithValue("@a", A);
    cmd.Parameters.AddWithValue("@b", B);
    cmd.Parameters.AddWithValue("@serveur", serveur);
    cmd.Parameters.AddWithValue("@premier", premier.Nom);
    cmd.Parameters.AddWithValue("@second", second.Nom);
    await cmd.ExecuteNonQueryAsync();
}

static void VerifierFile()
{
    var horloge = new Horloge();
    var rep = Directory.CreateTempSubdirectory("jarvitel-").FullName;
    SuivisJarvitel Ouvrir() => new(rep, horloge);
    var file = Ouvrir();
    var suivi = Suivis.Nouveau();
    var abandonne = Path.Combine(rep, "suivis.json.tmp");
    File.WriteAllText(abandonne, "Écriture inachevée");
    file.Detecter(suivi, A, "Essai de détection.");
    Exiger(File.Exists(abandonne) && File.ReadAllText(abandonne) == "Écriture inachevée",
        "Une nouvelle écriture ne réutilise ni ne tronque un fichier temporaire préexistant.");
    file.Detecter(suivi, A, "Nouvelle lecture de la même erreur.");
    var duree = TimeSpan.FromMinutes(1);
    var baux = Enumerable.Range(0, 16).AsParallel().WithDegreeOfParallelism(8)
        .Select(_ => Ouvrir().Reserver(duree)).OfType<ReservationJarvitel>().ToArray();
    Exiger(baux.Length == 1 && Ouvrir().Lister().Length == 1 && Ouvrir().Lire(suivi)!.Reservation == baux.Single() &&
        file.MesEchanges(Agent, A).Length == 0, "16 réservations concurrentes, une seule acquise et persistée, détection interne dédoublonnée.");
    var bail = baux.Single();
    Refuser(() => file.Avancer(bail, Tests, "Sans correction."));
    Refuser(() => file.Avancer(bail with { Jeton = Guid.NewGuid() }, Correction, "Faux jeton."));
    horloge.Avancer(duree / 2);
    file.Renouveler(bail, duree);
    horloge.Avancer(duree / 2);
    Exiger(Ouvrir().Reserver(duree) is null, "Le renouvellement maintient l'exclusivité après l'échéance initiale.");
    horloge.Avancer(duree);
    var reprise = Ouvrir().Reserver(duree, suivi, 1)!;
    Refuser(() => file.Publier(bail, "Ancienne réservation."));
    Exiger(reprise.Jeton != bail.Jeton && reprise.Revision == 1, "Reprise après expiration, ancien jeton et sauts d'état refusés.");
    file.Avancer(reprise, Correction, "Modification locale.");
    file.Avancer(reprise, Tests, "Vérifications.");
    Refuser(() => file.Avancer(reprise, LivreVerifie, "Simple déclaration."));
    file.Avancer(reprise, ADecider, "Choix nécessaire.");
    Refuser(() => file.Decider(suivi, 1, Exploitation, "   "));
    var decision = Ouvrir().Decider(suivi, 1, Exploitation, "Conserver le format.");
    Refuser(() => file.Decider(suivi, 1, Exploitation, "Rejeu."));
    Exiger(decision.Revision == 2 && decision.Suivi == suivi && file.Reserver(duree, suivi, 1) is null,
        "Décision motivée, même suivi, révision suivante, aucun rejeu.");
    var suivant = file.Reserver(duree, suivi, 2)!;
    file.Avancer(suivant, Echec, "Aucune livraison.");
    file.Reprendre(suivi, 2, Exploitation, "Dépendance rétablie.");
    var suite = Ouvrir().Lire(suivi)!;
    Exiger(suite is { Revision: 3, Etat: Attente } && suite.Carnet.Any(t => t.Etat == Echec) &&
        suite.Carnet.All(t => t.Instant != default), "Historique horodaté et reprise après échec.");

    var defaut = new DefautSignale(1, Suivis.Nouveau(), DateTime.UtcNow, A, Agent, "ESSAI", "Accueil",
        null, null, null, null, "Premier message.");
    file.Signaler(defaut);
    var ancien = file.Reserver(duree, defaut.Suivi, 1)!;
    file.Completer(defaut.Suivi, Agent, A, new(1, "Nouveau cas."));
    Refuser(() => file.Avancer(ancien, Correction, "Travail périmé."));
    var courant = file.Reserver(duree, defaut.Suivi, 2)!;
    file.Avancer(courant, ADecider, "Deux possibilités.");
    var complete = file.Completer(defaut.Suivi, Agent, A, new(2, "Autre précision."));
    Exiger(complete is { Revision: 3, Etat: ADecider } && file.Reserver(duree, defaut.Suivi) is null,
        "Un complément invalide le bail précédent sans trancher une décision d'exploitation.");
    Refuser(() => file.Decider(defaut.Suivi, 2, Exploitation, "Réponse périmée."));
}

static void Refuser(Action action)
{
    try { action(); }
    catch (Exception e) when (e is ConflitJarvitel or ArgumentException) { return; }
    throw new Exception("Opération interdite acceptée.");
}

static void Exiger(bool ok, string libelle)
{
    if (!ok) throw new Exception(libelle);
    Console.WriteLine("OK   " + libelle);
}

sealed class Horloge : TimeProvider
{
    private DateTimeOffset instant = DateTimeOffset.UtcNow;
    public override DateTimeOffset GetUtcNow() => instant;
    public void Avancer(TimeSpan duree) => instant += duree;
}

sealed class Environnement(string nom) : IHostEnvironment
{
    public string EnvironmentName { get; set; } = nom;
    public string ApplicationName { get; set; } = "JarvitelSuiviCheck";
    public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
    public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } =
        new Microsoft.Extensions.FileProviders.NullFileProvider();
}
