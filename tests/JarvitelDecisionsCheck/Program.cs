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
// Pont/HistoriqueJarvitel.cs a aussi un EchangeJarvitel (les conversations de la barre) : ici, l'echange d'un suivi.
using EchangeJarvitel = RigV3.Contrats.Socle.EchangeJarvitel;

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
    using var autreAgent = Client("banc.deux");
    using var amitel = Client(info.Exploitation);
    var duree = TimeSpan.FromMinutes(5);
    ReservationJarvitel Prendre(string id) => file.Reserver(duree, id, 1) ?? throw new Exception("Prise impossible.");
    static async Task<string> Poster<T>(HttpClient client, string route, T corps)
    {
        using var reponse = await client.PostAsJsonAsync(route, corps);
        reponse.EnsureSuccessStatusCode();
        return (await reponse.Content.ReadFromJsonAsync<SuiviErreur>())!.Suivi;
    }
    Task<string> Signaler(HttpClient client, string texte, string? erreur = null) =>
        Poster(client, RoutesSupervision.Defauts, new SignalementDefaut(texte, "Export de la liste", null,
            info.Greffe, "1.0", DateTimeOffset.Now, erreur, "ESSAI"));
    var vide = await amitel.GetFromJsonAsync<InterventionJarvitel[]>(Route);
    Exiger(vide is { Length: 0 }, "Carnet vide sur le serveur du pilote.");
    var suivi = await Signaler(agent, "Deux lignes dans une cellule de l’export. Le total est décalé à la réouverture.");
    const string interne = "Le format attendu dépend de l’outil d’import.";
    file.Avancer(Prendre(suivi), ADecider, interne, conseil: new([
        new("Conserver les sauts de ligne", "Une cellule reste lisible sur plusieurs lignes."),
        new("Aplatir les lignes", "L’import reste simple mais la mise en forme est perdue.")],
        "Préserver le contenu de la cellule si l’import accepte les guillemets."));

    // Deux reçus privés pour une erreur du journal. Le second arrive après le blocage.
    const string premierTexte = "La date du 5 avril devient le 4 mai dans la liste.";
    const string autreTexte = "Mon import de dates est inversé.";
    const string raison = "Le fichier ne précise pas l’ordre du jour et du mois.";
    var incident = new ErreurEcran("EcranEssai.Importer", "Date ambiguë", "System.FormatException",
        null, info.Greffe, null, "ESSAI");
    var premierRecu = await Signaler(agent, premierTexte, await Poster(agent, RoutesSupervision.ErreursEcran, incident));
    var travail = file.Lister().Single(d => d.Origine == OrigineJarvitel.Detection).Suivi;
    file.Avancer(Prendre(travail), ADecider, raison, conseil: new([
        new("Jour puis mois", "05/04 désigne le 5 avril."),
        new("Mois puis jour", "05/04 désigne le 4 mai.")], "Confirmer le format du fichier source."));
    var autreRecu = await Signaler(autreAgent, autreTexte, await Poster(autreAgent, RoutesSupervision.ErreursEcran, incident));
    async Task<InterventionJarvitel> Relire() =>
        (await amitel.GetFromJsonAsync<InterventionJarvitel[]>(Route))!.Single(d => d.Suivi == travail);
    var mixte = await Relire();
    Exiger(premierRecu != travail && autreRecu != travail && premierRecu != autreRecu &&
        file.Lire(travail)?.Incident is { Fils.Length: 2, Occurrences: 2 } &&
        mixte is { Origine: OrigineJarvitel.Detection, Etat: ADecider, Revision: 1 } &&
        mixte.Messages is [{ Source: SourceJarvitel.Declarant, Texte: premierTexte }],
        $"{travail} · détection et deux SOC-022, reçu actif {premierRecu}, autre reçu {autreRecu}.");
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

    var premierLien = RoutesJarvitel.Pour(info.Greffe, premierRecu);
    var autreLien = RoutesJarvitel.Pour(info.Greffe, autreRecu);
    const string questionDate = "Dans votre fichier, le jour figure-t-il en premier ?";
    var demande = new DecisionJarvitel(travail, mixte.Revision, Preciser, questionDate);
    var envoi = await amitel.PostAsJsonAsync(Route, demande);
    var actif = await agent.GetFromJsonAsync<EchangeJarvitel>(premierLien);
    var autreFil = await autreAgent.GetFromJsonAsync<EchangeJarvitel>(autreLien);
    Exiger(envoi.StatusCode == HttpStatusCode.OK && actif is { Etat: ADecider, Revision: 2 } &&
        actif.Messages.Select(m => m.Texte).SequenceEqual([premierTexte, questionDate]) &&
        autreFil!.Messages is [{ Texte: autreTexte }] &&
        (await autreAgent.GetAsync(premierLien)).StatusCode == HttpStatusCode.NotFound &&
        (await agent.GetAsync(autreLien)).StatusCode == HttpStatusCode.NotFound && file.Reserver(duree) is null,
        $"Précision HTTP {(int)envoi.StatusCode} sur détection, reçue uniquement dans le fil actif, aucune reprise.");
    const string detail = "Oui, les dates sont au format français.";
    (await agent.PostAsJsonAsync(premierLien, new ComplementJarvitel(2, detail))).EnsureSuccessStatusCode();
    var complete = await Relire();
    Exiger(complete is { Etat: ADecider, Revision: 3 } && complete.Messages[^1].Texte == detail &&
        complete.Carnet.Single(t => t.Motif == raison).Conseil is { Options.Length: 2, Recommandation: not null } &&
        file.Reserver(duree) is null, "Motif et deux choix après rattachement et complément, toujours bloqué.");
    var trancher = new DecisionJarvitel(travail, complete.Revision, Trancher, "Jour puis mois");
    var tentatives = await Task.WhenAll(amitel.PostAsJsonAsync(Route, trancher), amitel.PostAsJsonAsync(Route, trancher));
    var rouvert = new SuivisJarvitel(info.Dossier);
    var historique = rouvert.Lire(travail)!;
    Exiger(tentatives.Count(r => r.StatusCode == HttpStatusCode.OK) == 1 &&
        tentatives.Count(r => r.StatusCode == HttpStatusCode.Conflict) == 1 &&
        historique is { Etat: Attente, Revision: 4, Origine: OrigineJarvitel.Detection } &&
        historique.Carnet[^1] is { Action: Trancher, Motif: "Jour puis mois" } &&
        historique.Carnet[^1].Auteur == info.Exploitation &&
        rouvert.Reserver(duree, travail, 4)?.Suivi == travail && file.Reserver(duree, travail) is null,
        $"{travail} · décision 200/409, historique rouvert, une seule reprise en révision 4.");
    Exiger((await agent.GetFromJsonAsync<EchangeJarvitel>(premierLien))!.Messages.Select(m => m.Texte)
        .SequenceEqual([premierTexte, questionDate, detail]) &&
        (await autreAgent.GetFromJsonAsync<EchangeJarvitel>(autreLien))!.Messages is [{ Texte: autreTexte }] &&
        !(await autreAgent.GetStringAsync(RoutesJarvitel.Pour(info.Greffe))).Contains("Jour puis mois"),
        "Aucune décision interne ni échange croisé entre les reçus.");
    // Le pont du déclarant (Pont/FilJarvitel.cs) relit cette route et rend ce qu'il a lu à l'écran, qui suit chaque fil par son
    // suivi et son état (web/src/composants/FilJarvitel.tsx). Son type de lecture doit être ce contrat : du 17 au 18/12/2026, un
    // second EchangeJarvitel dans Pont (l'historique des conversations, Pont/HistoriqueJarvitel.cs) le remplaçait sans erreur, et
    // l'écran recevait des fils sans suivi ni état (lot 19 du plan-78e3a1ea).
    var typeDuPont = typeof(FilJarvitel).GetMethod(nameof(FilJarvitel.MesEchanges))!.ReturnType.GetGenericArguments()[0];
    var luParLePont = JsonSerializer.Deserialize(await agent.GetStringAsync(RoutesJarvitel.Pour(info.Greffe)), typeDuPont, Repartiteur.Json);
    var vuParLEcran = JsonSerializer.SerializeToElement(luParLePont, typeDuPont, Repartiteur.Json);
    Exiger(vuParLEcran.ValueKind == JsonValueKind.Array && vuParLEcran.EnumerateArray().Any(e =>
            e.TryGetProperty("suivi", out var s) && s.GetString() == premierRecu &&
            e.TryGetProperty("etat", out var etat) && etat.ValueKind == JsonValueKind.String &&
            e.TryGetProperty("revision", out var revision) && revision.GetInt32() > 0),
        $"Le pont du déclarant rend à l'écran le fil {premierRecu} avec son suivi, son état et sa révision ({typeDuPont.FullName}).");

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
