using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using ParcoursCompletCheck;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Socle.Supervision;
using RigV3Desktop.Pont;
using static RigV3.Contrats.Socle.EtatJarvitel;
using static RigV3.Contrats.Socle.DecisionJarvitel;

// Même serveur, comptes et bases jetables que le lot 1. --servir <dossier vide sous TEMP>
// [pilote essai] prépare le rendu interactif. Essai du lot 2 préparé pour 7KQ2-M9XP, révision 1.
// Attendre le fichier pret, puis créer fin dans ce dossier pour arrêter le serveur et libérer les bases.
var servir = args is ["--servir", _] or ["--servir", _, _, _];
if (args.Length != 0 && !servir) return 2;
var sortie = servir ? Path.GetFullPath(args[1]) : Directory.CreateTempSubdirectory("decisions-").FullName;
if (!sortie.StartsWith(Path.GetTempPath(), StringComparison.OrdinalIgnoreCase) || Directory.EnumerateFileSystemEntries(sortie).Any())
    throw new ArgumentException("Dossier d'essai vide attendu.");
var fin = Path.Combine(sortie, "fin");
var instance = Path.Combine(sortie, "instance.json");
using var serveur = Process.Start(new ProcessStartInfo("dotnet")
{
    UseShellExecute = false, CreateNoWindow = true,
    ArgumentList = { Path.Combine(AppContext.BaseDirectory, "JarvitelSuiviCheck.dll"), "--servir", sortie }
})!;
try
{
    using var attente = new CancellationTokenSource(TimeSpan.FromMinutes(2));
    while (!File.Exists(instance) && !serveur.HasExited) await Task.Delay(100, attente.Token);
    if (serveur.HasExited) throw new Exception($"Arrêt du banc SOC-022 ({serveur.ExitCode}).");
    var info = JsonSerializer.Deserialize<Instance>(await File.ReadAllTextAsync(instance), JsonSerializerOptions.Web)!;
    var file = new SuivisJarvitel(info.Dossier);
    HttpClient Client(string compte)
    {
        var c = new HttpClient { BaseAddress = new Uri(info.Adresse) };
        c.DefaultRequestHeaders.Add(RoutesIdentite.EnTeteCompte, compte);
        return c;
    }
    using var agent = Client(info.Compte);
    using var amitel = Client(info.Exploitation);
    var duree = TimeSpan.FromMinutes(5);
    ReservationJarvitel Prendre(string id) => file.Reserver(duree, id, 1) ?? throw new Exception("Prise impossible.");
    async Task<string> Signaler(string texte)
    {
        var defaut = new SignalementDefaut(texte, "Export de la liste", null, info.Greffe, "1.0", DateTimeOffset.Now, null, "ESSAI");
        using var reponse = await agent.PostAsJsonAsync(RoutesSupervision.Defauts, defaut);
        reponse.EnsureSuccessStatusCode();
        return (await reponse.Content.ReadFromJsonAsync<SuiviErreur>())!.Suivi;
    }
    var vide = await amitel.GetFromJsonAsync<InterventionJarvitel[]>(Route);
    Exiger(vide is { Length: 0 }, "Carnet vide sur le serveur du pilote.");
    var suivi = await Signaler("Deux lignes dans une cellule de l’export. Le total est décalé à la réouverture.");
    const string interne = "Le format attendu dépend de l’outil d’import.";
    file.Avancer(Prendre(suivi), ADecider, interne, conseil: new([
        new("Conserver les sauts de ligne", "Une cellule reste lisible sur plusieurs lignes."),
        new("Aplatir les lignes", "L’import reste simple mais la mise en forme est perdue.")],
        "Préserver le contenu de la cellule si l’import accepte les guillemets."));
    if (servir)
    {
        var erreur = file.Detecter(Suivis.Nouveau(), "9902", "Import interrompu sur une date ambiguë.");
        file.Avancer(Prendre(erreur.Suivi), Echec, "Aucune date exploitable. Aucune modification appliquée.");
        var autre = file.Detecter(Suivis.Nouveau(), "9902", "Contrôle des lignes vides à l’import.");
        var enCours = Prendre(autre.Suivi);
        file.Avancer(enCours, Correction, "Traitement des lignes blanches dans la copie d’essai.");
        file.Avancer(enCours, Tests, "Contrôle des lignes et du total en cours.");
        if (args.Length == 4)
        {
            var export = file.Detecter("7KQ2-M9XP", info.Greffe, "Export CSV · saut de ligne dans un champ.");
            var bail = Prendre(export.Suivi);
            file.Avancer(bail, Correction, "Protection des retours à la ligne dans le CSV.");
            file.Avancer(bail, Tests, "Rejouer le clic sur Exporter.");
            var livre = await file.LivrerAsync(bail, args[2], args[3]);
            var bilan = (await amitel.GetFromJsonAsync<InterventionJarvitel[]>(Route))!
                .Single(x => x.Suivi == export.Suivi).Carnet[^1].Livraison!;
            Exiger(livre.Etat == LivreVerifie && bilan.Servie == bilan.Version && bilan.Pilote == args[2] &&
                bilan.Preuve == livre.Preuves.Single().Preuve && bilan.Commandes.Any(c => c.Code == 200 && c.Empreinte == bilan.Servie) &&
                bilan.Commandes.Where(c => c.Commande.StartsWith("node")).Select(c => c.Code).SequenceEqual([10, 0, 0]),
                "Reçu servi dans le carnet, version HTTP et contrôles 10, 0, 0.");
        }
        await File.WriteAllTextAsync(Path.Combine(sortie, "pret"), suivi);
        while (!File.Exists(fin) && !serveur.HasExited) await Task.Delay(250);
        if (!File.Exists(fin)) throw new Exception("Serveur interrompu.");
        return 0;
    }

    var publicRoute = RoutesJarvitel.Pour(info.Greffe, suivi);
    var decision = new DecisionJarvitel(suivi, 1, Trancher, "Conserver les lignes.");
    Exiger((await agent.GetAsync(Route)).StatusCode == HttpStatusCode.Forbidden &&
        (await agent.PostAsJsonAsync(Route, decision)).StatusCode == HttpStatusCode.Forbidden,
        "Lecture et écriture directes interdites au greffe (403).");
    var faux = await amitel.PostAsJsonAsync(Route, new { suivi, revision = 1, action = Trancher, texte = "Oui", auteur = "autre" });
    Exiger(faux.StatusCode == HttpStatusCode.BadRequest &&
        (await amitel.PostAsJsonAsync(Route, decision with { Action = "Livrer" })).StatusCode == HttpStatusCode.BadRequest &&
        (await amitel.PostAsJsonAsync(Route, decision with { Texte = " " })).StatusCode == HttpStatusCode.BadRequest &&
        (await amitel.PostAsJsonAsync(Route, decision with { Texte = "mdp=exemple" })).StatusCode == HttpStatusCode.BadRequest &&
        file.Lire(suivi)?.Revision == 1, "Auteur fourni, action inconnue, vide et secret refusés sans écriture.");
    const string question = "Quel outil utilisez-vous pour relire le fichier ?";
    var precision = await amitel.PostAsJsonAsync(Route, decision with { Action = Preciser, Texte = question });
    var echange = await agent.GetFromJsonAsync<EchangeJarvitel>(publicRoute);
    Exiger(precision.IsSuccessStatusCode && echange is { Etat: ADecider, Revision: 2 } &&
        echange.Messages.Last().Texte == question && file.Reserver(duree) is null,
        "Seule la question explicite part au déclarant, aucune reprise.");
    var complement = await agent.PostAsJsonAsync(publicRoute, new ComplementJarvitel(2, "Un tableur."));
    Exiger(complement.IsSuccessStatusCode && file.Lire(suivi) is { Etat: ADecider, Revision: 3 } &&
        (await amitel.PostAsJsonAsync(Route, decision with { Revision = 2 })).StatusCode == HttpStatusCode.Conflict,
        "Un complément ne tranche pas et rend l'ancienne décision périmée.");

    var avant = DateTimeOffset.UtcNow;
    var choix = decision with { Revision = 3, Texte = "  Note interne\nGarder les guillemets.  " };
    // Le connecteur surveille ce nom. Seul un événement sur le fichier publié réveille les lecteurs.
    using var veille = new FileSystemWatcher(info.Dossier, "suivis.json");
    var reveil = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    veille.Renamed += (_, _) => reveil.TrySetResult();
    veille.Created += (_, _) => reveil.TrySetResult();
    veille.Changed += (_, _) => reveil.TrySetResult();
    veille.EnableRaisingEvents = true;
    var reponses = await Task.WhenAll(amitel.PostAsJsonAsync(Route, choix), amitel.PostAsJsonAsync(Route, choix));
    await reveil.Task.WaitAsync(TimeSpan.FromSeconds(5));
    veille.EnableRaisingEvents = false;
    var relu = new SuivisJarvitel(info.Dossier).Lire(suivi)!;
    var trace = relu.Carnet[^1];
    Exiger(reponses.Count(r => r.IsSuccessStatusCode) == 1 && reponses.Count(r => r.StatusCode == HttpStatusCode.Conflict) == 1 &&
        relu is { Etat: Attente, Revision: 4 } && trace.Auteur == info.Exploitation && trace.Action == Trancher &&
        trace.Instant >= avant && trace.Instant <= DateTimeOffset.UtcNow && trace.Motif == choix.Texte &&
        relu.Carnet.Single(t => t.Motif == interne).Conseil?.Options.Length == 2,
        $"{suivi} · décisions simultanées 200/409, auteur, heure, formulation exacte et options relus en révision 4.");
    var prises = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => Task.Run(() =>
        new SuivisJarvitel(info.Dossier).Reserver(duree, suivi, 4))));
    var unique = prises.OfType<ReservationJarvitel>().Single();
    var carnet = await amitel.GetAsync(Route);
    var contenu = await carnet.Content.ReadAsStringAsync();
    Exiger(unique.Suivi == suivi && unique.Revision == 4 && carnet.Headers.CacheControl?.NoStore == true &&
        !contenu.Contains(unique.Jeton.ToString()) && !contenu.Contains("reservation") && contenu.Contains("Note interne"),
        "Notification de suivis.json, cinq lecteurs, une seule reprise au même numéro. Aucun jeton dans le carnet.");
    foreach (var route in new[] { publicRoute, RoutesJarvitel.Pour(info.Greffe) })
    {
        var texte = await agent.GetStringAsync(route);
        Exiger(!texte.Contains("Note interne") && !texte.Contains("format attendu") && !texte.Contains("carnet") &&
            !texte.Contains("conseil") && !texte.Contains("exploitation") && !texte.Contains("preuves"),
            $"Notes internes absentes de {route}.");
    }

    file.Avancer(unique, ADecider, "Deuxième arbitrage.");
    var refus = await amitel.PostAsJsonAsync(Route, decision with { Revision = 4, Action = Refuser, Texte = "Note interne de refus." });
    var suite = await agent.PostAsJsonAsync(publicRoute, new ComplementJarvitel(5, "Complément."));
    Exiger(refus.IsSuccessStatusCode && suite.StatusCode == HttpStatusCode.Conflict && file.Lire(suivi) is { Etat: Refuse, Revision: 5 }
        && file.Reserver(duree) is null && !(await agent.GetStringAsync(publicRoute)).Contains("Note interne"),
        "Refus privé, sans reprise ni réouverture par le greffe.");
    var detection = file.Detecter(Suivis.Nouveau(), null, Jarvitel.Cas);
    file.Avancer(Prendre(detection.Suivi), ADecider, "Séparateur non déterminé.");
    Exiger((await amitel.PostAsJsonAsync(Route, decision with { Suivi = detection.Suivi, Action = Preciser })).StatusCode ==
        HttpStatusCode.BadRequest, "Aucun destinataire inventé pour une détection.");
    Environment.SetEnvironmentVariable(ClientServeur.VariableCompte, info.Exploitation);
    var client = ClientServeur.Depuis(info.Adresse)!;
    var sonde = await Jarvitel.JouerAsync(client);
    Exiger(sonde.Fait && sonde.Relu, sonde.Detail);
    var repris = file.Reserver(duree, detection.Suivi, 2)!;
    file.Avancer(repris, Correction, "Proposition.");
    file.Avancer(repris, Tests, "Tests en cours.");
    var tests = (await EcranJarvitel.LireAsync(client)).Interventions.Single(x => x.Suivi == detection.Suivi);
    Exiger(tests.Etat == Tests && tests.Carnet.All(t => t.Livraison == null), "Tests sans livraison.");
    file.Avancer(repris, ADecider, "Une précision interne est requise.");
    var reponse = await EcranJarvitel.DeciderAsync(client, new(detection.Suivi, 2, Repondre, "Par colonne."));
    Exiger(reponse.Interventions.Single() is { Etat: Attente, Revision: 3 } &&
        file.Reserver(duree, detection.Suivi, 3) is not null, "Réponse par le pont, reprise disponible.");
    return 0;
}
finally
{
    if (!File.Exists(fin)) await File.WriteAllTextAsync(fin, "");
    await serveur.WaitForExitAsync();
    if (serveur.ExitCode != 0) throw new Exception($"Banc du pilote en échec ({serveur.ExitCode}).");
}

static void Exiger(bool ok, string preuve)
{
    if (!ok) throw new Exception(preuve);
    Console.WriteLine("OK   " + preuve);
}

sealed record Instance(string Adresse, string Dossier, string Compte, string Greffe, string Exploitation);
