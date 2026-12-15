using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using RigV3.Base;
using RigV3.Contrats.Socle;
using RigV3.Serveur;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Supervision;
using static RigV3.Contrats.Socle.EtatJarvitel;

// Sans argument : vrai serveur jetable, collecte et isolation de deux reçus.
// En pilote : aucun accès en écriture à la file et aucune réponse à la place du moteur.
Console.OutputEncoding = new UTF8Encoding(false);
var autonome = args.Length == 0;
if (autonome || args is ["--client"])
{
    TesterLectureVerification();
    TesterExecutionsDeLaSeance();
    await VerifierClient();
    if (!autonome) return 0;
}
if (!autonome && (args is not ["--incident" or "--lier" or "--verifier" or "--reprendre", _] ||
    !Regex.IsMatch(args[1], @"\A[a-z0-9-]{1,28}\z"))) return 2;
var rep = autonome ? Directory.CreateTempSubdirectory("jarvitel-parcours-").FullName :
    Path.Combine(Path.GetTempPath(), "jarvitel-pilote-" + args[1]);
var fichier = Path.Combine(rep, "instance.json");
using var serveur = !autonome ? null : Process.Start(new ProcessStartInfo("dotnet")
{
    UseShellExecute = false, CreateNoWindow = true,
    ArgumentList = { Path.Combine(AppContext.BaseDirectory, "JarvitelSuiviCheck.dll"), "--servir", rep }
})!;
try
{
    using var delai = new CancellationTokenSource(TimeSpan.FromMinutes(2));
    while (serveur is { HasExited: false } && !File.Exists(fichier)) await Task.Delay(100, delai.Token);
    var info = Lire<Instance>(fichier);
    Exiger(Regex.IsMatch(info.Adresse, @"\Ahttp://127\.0\.0\.1:\d+\z") &&
        info is { Compte: "banc.un", Greffe: "9901", Exploitation: "banc.exploitation" } &&
        Path.GetDirectoryName(info.Dossier) == Path.TrimEndingDirectorySeparator(Path.GetTempPath()) &&
        Regex.IsMatch(Path.GetFileName(info.Dossier), @"\Ajarvitel-[a-z0-9]{8}\.[a-z0-9]{3}\z") &&
        new DirectoryInfo(info.Dossier).LinkTarget == null && !File.Exists(Path.Combine(rep, "fin")),
        "Serveur local d’essai, comptes fictifs.");
    if (!autonome && args[0] == "--reprendre")
    {
        await Reprendre(info, rep);
        return 0;
    }
    HttpClient Client(string compte)
    {
        var c = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false })
            { BaseAddress = new Uri(info.Adresse) };
        c.DefaultRequestHeaders.Add(RoutesIdentite.EnTeteCompte, compte);
        return c;
    }
    using var un = Client(info.Compte);
    using var deux = Client("banc.deux");
    using var exploitation = Client(info.Exploitation);
    var suivis = Path.Combine(info.Dossier, "suivis.json");
    DossierJarvitel[] Relire() => File.Exists(suivis) ?
        Lire<Dictionary<string, DossierJarvitel>>(suivis).Values.ToArray() : [];
    async Task<InterventionJarvitel[]> Carnet() =>
        (await exploitation.GetFromJsonAsync<InterventionJarvitel[]>(DecisionJarvitel.Route))!;
    var avant = await Carnet();
    Exiger(avant.Select(i => i.Suivi).Order().SequenceEqual(Relire().Select(d => d.Suivi).Order()) &&
        (await un.GetAsync(DecisionJarvitel.Route)).StatusCode == HttpStatusCode.Forbidden,
        "Carnet du pilote et disque concordants, accès greffe refusé.");
    var recu = Path.Combine(rep, "incident.json");
    if (autonome || args[0] == "--incident")
    {
        if (File.Exists(recu) || avant.Any(x => x.Origine == OrigineJarvitel.Detection))
            throw new InvalidOperationException("Incident déjà présent.");
        async Task<string> SignalerErreur(HttpClient c)
        {
            try { _ = int.Parse("ESSAI_SYNTHETIQUE"); }
            catch (FormatException e)
            {
                return await Poster(c, RoutesSupervision.ErreursEcran, new ErreurEcran(
                    "Essai.LectureCellule", e.Message, e.GetType().FullName, "PILE_TEMOIN", info.Greffe, null, null));
            }
            throw new Exception("Pas d’exception.");
        }
        var a = await SignalerErreur(un);
        var b = await SignalerErreur(deux);
        using var attente = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (!Relire().Any(d => d.Incident?.Occurrences == 2)) await Task.Delay(50, attente.Token);
        var incident = Relire().Single(d => d.Origine == OrigineJarvitel.Detection);
        var brut = JsonSerializer.Serialize(incident);
        Exiger(incident is { Messages.Length: 0, Compte: null, Greffe: null, Incident.Occurrences: 2 } &&
            a != b && !new[] { a, b, "ESSAI_SYNTHETIQUE", "PILE_TEMOIN", "LectureCellule", "FormatException" }.Any(brut.Contains),
            $"{incident.Suivi} · deux erreurs, un travail sans message ni données brutes.");
        await using var sortie = File.Open(recu, FileMode.CreateNew, FileAccess.Write);
        await JsonSerializer.SerializeAsync(sortie, new Incident(incident.Suivi, a, b));
    }
    var cas = Lire<Incident>(recu);
    if (autonome || args[0] == "--lier")
    {
        var initial = Relire().Single(d => d.Suivi == cas.Travail);
        if (initial.Incident is not { Fils.Length: 0 }) throw new Exception("Déjà rattaché.");
        Task<string> Signaler(HttpClient c, string erreur, string phrase) =>
            Poster(c, RoutesSupervision.Defauts, new SignalementDefaut(phrase, "Essai", null, info.Greffe,
                null, DateTimeOffset.Now, erreur, null));
        var alpha = await Signaler(un, cas.Alpha, "Choix métier pour l’export CSV : garder les sauts de ligne dans la cellule ou créer plusieurs lignes ?");
        var beta = await Signaler(deux, cas.Beta, "Témoin privé du second essai.");
        var relu = Relire().Single(d => d.Suivi == cas.Travail);
        Exiger(relu.Incident is { Occurrences: 2, Fils.Length: 2 } && relu.Incident.Fils[0].Suivi == alpha &&
            relu.Incident.Fils[1].Suivi == beta && initial.Etat == relu.Etat,
            $"{cas.Travail} · déclarant {alpha}, second reçu {beta}, état conservé.");
    }
    if (autonome || args[0] == "--verifier")
    {
        var tous = Relire();
        var travail = tous.Single(d => d.Suivi == cas.Travail);
        var fils = travail.Incident!.Fils;
        var publicActif = RoutesJarvitel.Pour(info.Greffe, fils[0].Suivi);
        var publicAutre = RoutesJarvitel.Pour(info.Greffe, fils[1].Suivi);
        var autre = await deux.GetFromJsonAsync<EchangeJarvitel>(publicAutre);
        Exiger((await deux.GetAsync(publicActif)).StatusCode == HttpStatusCode.NotFound &&
            (await un.GetAsync(publicAutre)).StatusCode == HttpStatusCode.NotFound &&
            (await un.GetAsync(RoutesJarvitel.Pour("9902", fils[0].Suivi))).StatusCode == HttpStatusCode.NotFound &&
            autre!.Messages is [{ Texte: "Témoin privé du second essai." }],
            "Reçus inaccessibles à l’autre compte et à l’autre greffe, second échange intact.");
        var interventions = await Carnet();
        foreach (var d in tous)
        {
            var numero = d.Incident?.Fils[0].Suivi ?? d.Suivi;
            var url = RoutesJarvitel.Pour(info.Greffe, numero);
            var echange = await un.GetStringAsync(url);
            var publicLu = JsonSerializer.Deserialize<EchangeJarvitel>(echange, JsonSerializerOptions.Web)!;
            var interne = interventions.Single(i => i.Suivi == d.Suivi);
            Exiger(publicLu.Suivi == numero && publicLu.Revision == d.Revision && publicLu.Etat == d.Etat &&
                publicLu.Messages.SequenceEqual(d.Messages) && interne.Messages.SequenceEqual(d.Messages) &&
                interne.Etat == d.Etat && interne.Revision == d.Revision &&
                JsonSerializer.Serialize(interne.Carnet) == JsonSerializer.Serialize(d.Carnet) &&
                !new[] { "jeton", "reservation", "carnet", "preuve", "motif", "banc.", "Témoin privé" }.Any(echange.Contains),
                $"{numero} → {d.Suivi} · RIG, carnet et disque, révision {d.Revision} · {d.Etat}.");
        }
        if (!autonome)
        {
            try { return await VerifierParcours(rep, info.Dossier, tous, travail) ? 0 : 1; }
            catch (Exception e) when (e is InvalidOperationException or IOException or JsonException or KeyNotFoundException)
            {
                Console.Error.WriteLine($"ÉCHEC du rapprochement des preuves · {e.Message}");
                return 1;
            }
        }
    }
    return 0;
}
finally
{
    if (serveur is { HasExited: false })
    {
        await File.WriteAllTextAsync(Path.Combine(rep, "fin"), "");
        using var delai = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        await serveur.WaitForExitAsync(delai.Token);
        if (serveur.ExitCode != 0) throw new Exception("Arrêt incorrect.");
    }
}

// Une interruption du terminal peut laisser le conteneur et les suivis intacts.
// Rouvrir le serveur d'origine, sans rejouer les migrations ni créer de signalement.
static async Task Reprendre(Instance info, string rep)
{
    var sql = new SqlConnectionStringBuilder(Environment.GetEnvironmentVariable(BaseJetable.VariableServeur));
    Exiger(Regex.IsMatch(sql.DataSource, @"\A127\.0\.0\.1,\d+\z") && sql.InitialCatalog.Length == 0 &&
        sql.UserID == "sa" && !sql.IntegratedSecurity && sql.FailoverPartner.Length == 0,
        "SQL de la séance sur la boucle locale.");
    var bases = new List<string>();
    await using (var cn = new SqlConnection(sql.ConnectionString))
    {
        await cn.OpenAsync();
        await using var cmd = new SqlCommand("SELECT name FROM sys.databases WHERE database_id > 4 ORDER BY name", cn);
        await using var lignes = await cmd.ExecuteReaderAsync();
        while (await lignes.ReadAsync()) bases.Add(lignes.GetString(0));
    }
    string[] noms = ["A", "B", "Commune"];
    Exiger(bases.Count == noms.Length && bases.Zip(noms).All(b => Regex.IsMatch(b.First,
        @"\A" + Regex.Escape(BaseJetable.Prefixe + "Jarvitel" + b.Second) + @"_\d{8}_\d{6}_[a-f0-9]{8}\z")),
        "Les trois bases synthétiques du pilote sont présentes.");
    var commune = new SqlConnectionStringBuilder(sql.ConnectionString) { InitialCatalog = bases[2] };
    await using (var cn = new SqlConnection(commune.ConnectionString))
    {
        await cn.OpenAsync();
        await using var cmd = new SqlCommand("SELECT CodeGreffe, Serveur, BaseV3 FROM soc.Greffe ORDER BY CodeGreffe", cn);
        await using var lignes = await cmd.ExecuteReaderAsync();
        foreach (var (index, greffe) in new[] { (0, "9901"), (1, "9902") })
            Exiger(await lignes.ReadAsync() && lignes.GetString(0) == greffe &&
                lignes.GetString(1) == sql.DataSource && lignes.GetString(2) == bases[index], "Greffe local " + greffe);
        Exiger(!await lignes.ReadAsync(), "Aucun autre greffe.");
    }
    sql.Remove("Data Source");
    await using var app = ServeurRig.Construire(["--environment", "Development", "--urls", info.Adresse], b =>
    {
        b.Logging.SetMinimumLevel(LogLevel.Error);
        b.Configuration["ConnectionStrings:RigV3"] = commune.ConnectionString;
        b.Configuration[CatalogueGreffes.CleAuthentification] = sql.ConnectionString;
        b.Configuration["Supervision:Automatique"] = "false";
        b.Configuration[RoutesJarvitel.Variable] = info.Dossier;
    });
    Exiger(app.Services.GetRequiredService<PiloteJarvitel>().Suivis != null, "Pilote actif.");
    await app.StartAsync();
    Console.WriteLine(info.Adresse);
    while (!File.Exists(Path.Combine(rep, "fin")) && !app.Lifetime.ApplicationStopping.IsCancellationRequested)
        await Task.Delay(250);
    await app.StopAsync();
}

// Le contrôle précède la soumission unique. Aucune connexion au canal dans ce test.
static async Task VerifierClient()
{
    var temp = Directory.CreateTempSubdirectory("jarvitel-client-").FullName;
    var info = new ProcessStartInfo("dotnet")
    {
        UseShellExecute = false, RedirectStandardOutput = true, CreateNoWindow = true,
        ArgumentList = { Path.Combine(AppContext.BaseDirectory, "RigV3.Jarvitel.Autowin.dll"), "regle", new string('a', 64) }
    };
    info.Environment[RoutesJarvitel.Variable] = temp;
    info.Environment["DOTNET_ENVIRONMENT"] = "Development";
    info.Environment.Remove("RIGV3_SQL");
    using var preparation = Process.Start(info)!;
    var json = await preparation.StandardOutput.ReadToEndAsync();
    await preparation.WaitForExitAsync();
    Exiger(preparation.ExitCode == 0, "Création du client du pilote.");
    var atelier = JsonSerializer.Deserialize<JsonElement>(json).GetProperty("destination").GetProperty("category").GetString()!;
    async Task<(int Code, string Sortie)> Essayer(string commande, object contenu)
    {
        File.WriteAllText(Path.Combine(temp, "retour.json"), JsonSerializer.Serialize(contenu));
        var node = new ProcessStartInfo("node")
        {
            ArgumentList = { Path.Combine(atelier, "jarvitel.cjs"), commande },
            UseShellExecute = false, WorkingDirectory = temp, RedirectStandardOutput = true, CreateNoWindow = true
        };
        node.Environment.Remove("RIGV3_SQL");
        using var p = Process.Start(node)!;
        var statut = await p.StandardOutput.ReadToEndAsync();
        await p.WaitForExitAsync();
        return (p.ExitCode, statut);
    }
    var incomplet = new { action = "proposition", message = "Retour local." };
    foreach (var commande in new[] { "controler", "rendre" })
    {
        var (code, sortie) = await Essayer(commande, incomplet);
        Exiger(code == 3 && sortie.Contains("diagnostic") &&
            !JsonSerializer.Deserialize<JsonElement>(sortie).GetProperty("envoye").GetBoolean(),
            $"{commande} · diagnostic manquant signalé avant toute connexion.");
    }
    // Retour réel du 15/12/2026 (séance 2516b) : une décision portant aussi un message, refusée
    // par le service (Retour.cs) après avoir consommé la soumission unique.
    var decisionAvecMessage = new { action = "decision", diagnostic = "Format à choisir.", message = "Un choix est nécessaire.",
        options = new[] { "Garder la cellule entière.", "Créer plusieurs lignes." }, recommandation = 1 };
    foreach (var commande in new[] { "controler", "rendre" })
    {
        var (code, sortie) = await Essayer(commande, decisionAvecMessage);
        var lu = JsonSerializer.Deserialize<JsonElement>(sortie);
        Exiger(code == 3 && !lu.GetProperty("envoye").GetBoolean() &&
            lu.GetProperty("interdits").EnumerateArray().Select(x => x.GetString()).SequenceEqual(["message"]),
            $"{commande} · champ interdit pour l’action signalé avant toute connexion.");
    }
    // Second retour réel refusé le même jour : la recommandation écrite en texte, pas en nombre.
    var recommandationTexte = await Essayer("rendre", new { action = "decision", diagnostic = "Format à choisir.",
        options = decisionAvecMessage.options, recommandation = "1" });
    var chiffre = await Essayer("controler", new { action = "proposition", diagnostic = "Guillemets absents.",
        message = "Correction 2 prête." });
    Exiger(recommandationTexte.Code == 3 && recommandationTexte.Sortie.Contains("\"invalides\":[\"recommandation\"]") &&
        chiffre.Code == 3 && chiffre.Sortie.Contains("\"invalides\":[\"message\"]"),
        "Recommandation non numérique et phrase hors contrat signalées avant toute connexion.");
    var decision = await Essayer("controler", new { action = "decision", diagnostic = "Format à choisir.",
        options = decisionAvecMessage.options, recommandation = 1 });
    Exiger(decision.Code == 0, "Décision sans message acceptée par le contrôle local.");
    var complet = await Essayer("controler", new { action = "question", diagnostic = "Contexte absent.", question = "Quel écran ?" });
    Exiger(complet.Code == 0 && !JsonSerializer.Deserialize<JsonElement>(complet.Sortie).GetProperty("envoye").GetBoolean(),
        "Contrôle local sans soumission.");
}

static T Lire<T>(string fichier) => JsonSerializer.Deserialize<T>(File.ReadAllText(fichier), JsonSerializerOptions.Web)!;
static async Task<string> Poster<T>(HttpClient c, string route, T corps)
{
    using var r = await c.PostAsJsonAsync(route, corps);
    r.EnsureSuccessStatusCode();
    return (await r.Content.ReadFromJsonAsync<SuiviErreur>())!.Suivi;
}
static void Exiger(bool ok, string objet)
{
    if (!ok) throw new InvalidOperationException(objet);
    Console.WriteLine("OK " + objet);
}

// Le code 2 rend {etat,raison,commandes}, sans enveloppe de livraison.
// Un refus ou une sortie incomplète doit laisser vérifier les autres suivis.
static (ResultatRelu? Resultat, string? Erreur) LireVerification(int code, string texte, string recuAttendu)
{
    try
    {
        using var document = JsonDocument.Parse(texte, new JsonDocumentOptions { AllowDuplicateProperties = false });
        var retour = document.RootElement;
        if (retour.ValueKind != JsonValueKind.Object) return (null, "Réponse non structurée.");
        if (code != 0)
            return (null, retour.TryGetProperty("raison", out var raison) && raison.ValueKind == JsonValueKind.String
                ? raison.GetString() : "Vérificateur en échec sans motif.");
        if (!retour.TryGetProperty("resultat", out var resultat) || resultat.ValueKind != JsonValueKind.Object ||
            !retour.TryGetProperty("preuve", out var preuve) || preuve.ValueKind != JsonValueKind.String)
            return (null, "Résultat ou reçu absent.");
        var empreinte = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(resultat.GetRawText())));
        if (empreinte != preuve.GetString() || empreinte != recuAttendu)
            return (null, "Empreinte du résultat incorrecte.");
        var relu = resultat.Deserialize<ResultatRelu>(new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            RespectRequiredConstructorParameters = true, RespectNullableAnnotations = true
        });
        return (relu, null);
    }
    catch (JsonException)
    {
        return (null, "Réponse JSON illisible ou incomplète.");
    }
}

static void TesterLectureVerification()
{
    const string refus = """{"etat":"refuse","raison":"Source, test ou vérificateur périmé.","commandes":[]}""";
    Exiger(LireVerification(2, refus, "") is (null, "Source, test ou vérificateur périmé.") &&
        LireVerification(0, refus, "") is (null, not null) && LireVerification(0, "", "") is (null, not null) &&
        LireVerification(0, """{"resultat":{},"preuve":"invalide"}""", "invalide") is (null, not null),
        "Refus motivé sans résultat, sortie vide ou reçu invalide rejetés.");
}

// Une même règle peut être repointée d’une séance à la suivante (docs/jarvitel.md) : le relevé
// d’Autowin garde alors ses exécutions passées. Seules comptent celles que le fichier de réveil
// de CETTE séance a déclenchées ; le contexte du signal nomme ce fichier sur sa propre ligne.
static (JsonElement[] Seance, int Anciennes) ExecutionsDeLaSeance(JsonElement captures, string regle, string reveils)
{
    var toutes = captures.GetProperty("occurrences").EnumerateArray()
        .Where(e => e.GetProperty("taskId").GetString() == regle).ToArray();
    var seance = toutes.Where(e => e.TryGetProperty("watchdog", out var w) &&
        w.TryGetProperty("context", out var c) && c.ValueKind == JsonValueKind.String &&
        c.GetString()!.Split('\n').Any(l => l.TrimEnd('\r').EndsWith(" " + reveils, StringComparison.Ordinal))).ToArray();
    return (seance, toutes.Length - seance.Length);
}

static void TesterExecutionsDeLaSeance()
{
    const string nouveau = @"C:\T\jarvitel-aaaaaaaa.bbb\reveils.log";
    var captures = JsonSerializer.Deserialize<JsonElement>(JsonSerializer.Serialize(new
    {
        occurrences = new object[]
        {
            new { taskId = "r", watchdog = new { context = $"Source : fichier surveillé {nouveau}\nLigne déclenchante : JRV1 a" } },
            new { taskId = "r", watchdog = new { context = "Source : fichier surveillé C:\\T\\jarvitel-cccccccc.ddd\\reveils.log\nLigne déclenchante : JRV1 b" } },
            new { taskId = "r", watchdog = new { context = $"Source : fichier surveillé {nouveau}.old\nLigne déclenchante : JRV1 c" } },
            new { taskId = "autre", watchdog = new { context = $"Source : fichier surveillé {nouveau}\nLigne déclenchante : JRV1 d" } },
        }
    }));
    Exiger(ExecutionsDeLaSeance(captures, "r", nouveau) is ({ Length: 1 } seance, 2) &&
        seance[0].GetProperty("watchdog").GetProperty("context").GetString()!.EndsWith("JRV1 a"),
        "Règle repointée : seules les exécutions déclenchées par le fichier de la séance comptent.");
}

static void VerifierArbitrage(DossierJarvitel travail)
{
    var choix = travail.Carnet.Single(t => t.Action == DecisionJarvitel.Trancher);
    var question = travail.Carnet.Single(t => t.Action == DecisionJarvitel.Preciser);
    Exiger(travail.Incident is { Occurrences: 2, Fils.Length: 2 } &&
        travail.Carnet.Any(t => t.Etat == ADecider && t.Instant < question.Instant) &&
        travail.Messages.Any(m => m.Texte == question.Motif && m.Source == SourceJarvitel.Jarvitel) &&
        travail.Messages.Any(m => m.Source == SourceJarvitel.Declarant && m.Instant > question.Instant && m.Instant < choix.Instant) &&
        travail.Messages.All(m => m.Texte != choix.Motif) && choix.Auteur == "banc.exploitation" &&
        travail.Revision == choix.Revision && travail.Reservation == null &&
        travail.Carnet.Count(t => t.Revision == choix.Revision && t.Motif == "Prise en charge.") == 1,
        $"{travail.Suivi} · question, complément privé, choix interne et reprise unique.");
}

// Le contrôle de l'arbitrage porte toujours sur la révision du choix. Seul un échec
// déjà archivé et intégralement conservé peut précéder une nouvelle réponse d'Amitel.
static string? VerifierHistorique(string rep, DossierJarvitel travail, JsonElement regle,
    JsonElement[] executions, string[] lignes)
{
    var archive = Path.Combine(rep, "avant-reprise");
    if (!Directory.Exists(archive))
    {
        VerifierArbitrage(travail);
        return null;
    }

    var initial = Lire<Dictionary<string, DossierJarvitel>>(Path.Combine(archive, "suivis.json"))[travail.Suivi];
    VerifierArbitrage(initial);
    var avant = Lire<JsonElement>(Path.Combine(archive, "autowin.json"));
    var id = regle.GetProperty("id").GetString();
    var ancienne = avant.GetProperty("tasks").EnumerateArray().Single(t => t.GetProperty("id").GetString() == id);
    var precedentes = avant.GetProperty("occurrences").EnumerateArray()
        .Where(e => e.GetProperty("taskId").GetString() == id).ToArray();
    var echec = precedentes.Single(e => e.GetProperty("status").GetString() == "failed");
    var refus = initial.Carnet.Last();
    var signaux = File.ReadAllLines(Path.Combine(archive, ReveilJarvitel.Fichier));
    Exiger(initial is { Etat: ADecider, Preuves.Length: 0 } && initial.Suivi == travail.Suivi &&
        refus.Etat == ADecider && initial.Messages.Last() is { Source: SourceJarvitel.Jarvitel } avis &&
        avis.Instant == refus.Instant &&
        refus.Revision == initial.Revision && refus.Livraison == null && refus.Action == null &&
        refus.Instant.ToUnixTimeMilliseconds() >= echec.GetProperty("startedAt").GetInt64() &&
        refus.Instant.ToUnixTimeMilliseconds() <= echec.GetProperty("finishedAt").GetInt64() &&
        JsonSerializer.Serialize(travail.Carnet.Take(initial.Carnet.Length)) == JsonSerializer.Serialize(initial.Carnet) &&
        travail.Messages.Take(initial.Messages.Length).SequenceEqual(initial.Messages) &&
        JsonSerializer.Serialize(travail.Incident) == JsonSerializer.Serialize(initial.Incident) &&
        lignes.Take(signaux.Length).SequenceEqual(signaux) &&
        precedentes.All(p => executions.Count(e => JsonElement.DeepEquals(e, p)) == 1),
        $"{travail.Suivi} v{initial.Revision} · refus sans reçu, carnet, messages et exécutions conservés.");

    var definition = Lire<JsonElement>(Path.Combine(rep, "regle-2.json"));
    var destination = regle.GetProperty("destination");
    var attendue = definition.GetProperty("destination");
    Exiger(!ancienne.GetProperty("enabled").GetBoolean() && !definition.GetProperty("enabled").GetBoolean() &&
        JsonElement.DeepEquals(ancienne.GetProperty("watchdog"), regle.GetProperty("watchdog")) &&
        JsonElement.DeepEquals(definition.GetProperty("watchdog"), regle.GetProperty("watchdog")) &&
        definition.GetProperty("prompt").GetString() == regle.GetProperty("prompt").GetString() &&
        attendue.EnumerateObject().All(p => JsonElement.DeepEquals(p.Value, destination.GetProperty(p.Name))) &&
        !destination.TryGetProperty("dossier", out _),
        "Même règle et plafonds, destination et consigne de reprise concordantes.");
    if (travail.Revision == initial.Revision) return null;

    var suite = travail.Carnet.Skip(initial.Carnet.Length).ToArray();
    var reponse = suite.First();
    var nouvelle = executions.Single(e => !precedentes.Any(p => JsonElement.DeepEquals(e, p)));
    Exiger(travail.Revision == initial.Revision + 1 && travail.Reservation == null &&
        travail is { Etat: LivreVerifie, Preuves.Length: 1 } && travail.Preuves[0].Revision == travail.Revision &&
        reponse is { Action: DecisionJarvitel.Repondre, Auteur: "banc.exploitation", Etat: Attente } &&
        reponse.Instant > refus.Instant && travail.Messages.All(m => m.Texte != reponse.Motif) &&
        suite.All(t => t.Revision == travail.Revision) && suite.Count(t => t.Action != null) == 1 &&
        suite.Count(t => t.Motif == "Prise en charge.") == 1 &&
        nouvelle.GetProperty("status").GetString() == "completed" &&
        nouvelle.GetProperty("startedAt").GetInt64() >= reponse.Instant.ToUnixTimeMilliseconds() &&
        nouvelle.GetProperty("conversationId").GetString() == destination.GetProperty("conversationId").GetString() &&
        nouvelle.GetProperty("conversationId").GetString() != echec.GetProperty("conversationId").GetString(),
        $"{travail.Suivi} v{travail.Revision} · réponse interne, une seule nouvelle exécution terminée et un reçu.");
    return echec.GetProperty("id").GetString();
}

static async Task<bool> VerifierParcours(string rep, string dossier, DossierJarvitel[] tous, DossierJarvitel travail)
{
    var simple = tous.Single(d => d.Origine == OrigineJarvitel.Signalement);
    Exiger(tous.Length == 2 && simple is { Etat: LivreVerifie, Revision: 2, Preuves.Length: 1 } &&
        simple.Messages.Select(m => m.Source).SequenceEqual([SourceJarvitel.Declarant, SourceJarvitel.Jarvitel,
            SourceJarvitel.Declarant, SourceJarvitel.Jarvitel]) && simple.Messages[1].Texte.EndsWith('?') &&
        simple.Carnet.All(t => t.Action == null), "Question, complément et livraison sans décision.");
    var lignes = File.ReadAllLines(Path.Combine(dossier, ReveilJarvitel.Fichier));
    var captures = Lire<JsonElement>(Path.Combine(rep, "autowin.json"));
    var regle = captures.GetProperty("tasks").EnumerateArray().Single(t =>
        t.TryGetProperty("watchdog", out var w) && w.GetProperty("source").GetProperty("path").GetString() ==
            Path.Combine(dossier, ReveilJarvitel.Fichier));
    var (executions, anciennes) = ExecutionsDeLaSeance(captures, regle.GetProperty("id").GetString()!,
        Path.Combine(dossier, ReveilJarvitel.Fichier));
    if (anciennes > 0)
        Console.WriteLine($"INFO {anciennes} exécution(s) de la même règle venues d’une séance précédente, hors bilan.");
    var prises = tous.SelectMany(d => d.Carnet.Where(t => t.Motif == "Prise en charge.")
        .Select(t => (d.Suivi, t.Revision, t.Instant))).ToArray();
    Exiger(!regle.GetProperty("enabled").GetBoolean() &&
        regle.GetProperty("watchdog").GetProperty("action").GetString() == "orchestration" &&
        regle.GetProperty("watchdog").GetProperty("source").GetProperty("kind").GetString() == "file-match" &&
        regle.GetProperty("watchdog").GetProperty("source").GetProperty("pattern").GetString() == ReveilJarvitel.Motif &&
        lignes.All(l => Regex.IsMatch(l, ReveilJarvitel.Motif)) && lignes.Distinct().Count() == executions.Length &&
        executions.Length == prises.Length && executions.Length is >= 4 and <= 6,
        $"{lignes.Length} signaux opaques, {executions.Length} exécutions, règle désactivée.");
    var refusHistorique = VerifierHistorique(rep, travail, regle, executions, lignes);
    var vus = new HashSet<string>();
    var signaux = new HashSet<string>();
    bool reussi = true;
    foreach (var prise in prises)
    {
        long instant = prise.Instant.ToUnixTimeMilliseconds();
        var e = executions.Single(x => x.GetProperty("startedAt").GetInt64() <= instant &&
            x.GetProperty("finishedAt").GetInt64() >= instant);
        var signal = e.GetProperty("watchdog");
        var id = e.GetProperty("id").GetString()!;
        var statut = e.GetProperty("status").GetString();
        Exiger(signal.GetProperty("source").GetString() == "file-match" && vus.Add(id) &&
            lignes.Any(l => signal.GetProperty("context").GetString()!.EndsWith(l, StringComparison.Ordinal) && signaux.Add(l)),
            $"{prise.Suivi} v{prise.Revision} · {id} · {e.GetProperty("conversationId").GetString()}");
        if (refusHistorique != null && id == refusHistorique)
        {
            Exiger(statut == "failed" && prise.Suivi == travail.Suivi && prise.Revision == travail.Revision - 1,
                $"{prise.Suivi} v{prise.Revision} · ÉCHEC historique Autowin {statut}, conservé après reprise.");
        }
        else if (statut != "completed")
        {
            reussi = false;
            Console.Error.WriteLine($"ÉCHEC {prise.Suivi} v{prise.Revision} · exécution Autowin {statut}.");
        }
    }
    const string outil = "Outils/Jarvitel/Verification/bin/Debug/net10.0/RigV3.Verification.dll";
    var versions = new HashSet<(string Commit, string Controle, string Version)>();
    var pilotes = new HashSet<string>();
    foreach (var d in tous)
    {
        if (d.Etat != LivreVerifie || d.Preuves.Length != 1)
        {
            reussi = false;
            Console.Error.WriteLine($"ÉCHEC {d.Suivi} · {d.Etat}, {d.Preuves.Length} reçu(s), une livraison vérifiée attendue.");
            continue;
        }
        var preuve = d.Preuves.Single();
        var livraison = d.Carnet.Single(t => t.Etat == LivreVerifie);
        var trace = livraison.Livraison
            ?? throw new InvalidOperationException($"{d.Suivi} · livraison absente du carnet.");
        Exiger(livraison.Revision == d.Revision && d.Messages.Last() is { Source: SourceJarvitel.Jarvitel } avis &&
            avis.Instant == livraison.Instant && !string.IsNullOrWhiteSpace(avis.Texte),
            $"{d.Suivi} · retour public enregistré avec la livraison.");
        var cible = Lire<JsonElement>(Path.Combine(rep, d == simple ? "base.json" : "base-2.json"));
        if (!File.Exists(outil))
        {
            Console.Error.WriteLine($"ÉCHEC {d.Suivi} · vérificateur absent, lancer depuis la racine compilée de RIG.");
            return false;
        }
        using var p = Process.Start(new ProcessStartInfo("dotnet")
        {
            ArgumentList = { outil, "verifier",
                preuve.Pilote, d.Suivi, d.Revision.ToString(), preuve.Essai, preuve.Preuve },
            UseShellExecute = false, RedirectStandardOutput = true, CreateNoWindow = true
        })!;
        string texte = await p.StandardOutput.ReadToEndAsync();
        await p.WaitForExitAsync();
        var (resultat, erreur) = LireVerification(p.ExitCode, texte, preuve.Preuve);
        if (resultat == null)
        {
            reussi = false;
            Console.Error.WriteLine($"ÉCHEC {d.Suivi} · vérificateur code {p.ExitCode} · {erreur}");
            continue;
        }
        Exiger(p.ExitCode == 0 && resultat.Etat == "livre_verifie" &&
            resultat.Controle == Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(outil))) &&
            preuve.Pilote == cible.GetProperty("pilote").GetString() && pilotes.Add(preuve.Pilote) &&
            preuve.Suivi == d.Suivi && preuve.Revision == d.Revision && trace.Pilote == preuve.Pilote &&
            resultat.Suivi == d.Suivi && resultat.Revision == d.Revision &&
            resultat.Pilote == preuve.Pilote && resultat.Essai == preuve.Essai &&
            resultat.Version == trace.Version && resultat.Servie == trace.Servie && trace.Version == trace.Servie &&
            trace.Preuve == preuve.Preuve && trace.Commandes.SequenceEqual(resultat.Commandes) &&
            trace.Commandes.Select(c => c.Code).SequenceEqual([0, 10, 0, 200, 0]),
            $"{d.Suivi} · {resultat.Commit} · reçu {trace.Preuve} · version {trace.Servie}");
        versions.Add((resultat.Commit, resultat.Controle, resultat.Servie));
    }
    if (reussi) Exiger(pilotes.Count == 2 && versions.Count == 1,
        "Deux copies livrées sur la même révision Git avec le même vérificateur et la même version servie.");
    return reussi;
}

record Instance(string Adresse, string Dossier, string Compte, string Greffe, string Exploitation);
record Incident(string Travail, string Alpha, string Beta);
record ResultatRelu(string Etat, string Pilote, string Suivi, int Revision, string Essai, string Commit,
    string Controle, string Version, string Servie, ControleJarvitel[] Commandes);
