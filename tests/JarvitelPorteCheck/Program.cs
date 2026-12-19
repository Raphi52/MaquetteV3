using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using RigV3Desktop.Pont;

// Banc de la PORTE D'ACTION DE JARVITEL (Pont/PorteJarvitel.cs, Pont/OutilJarvitel.cs, Pont/OutilsJarvitelBase.cs et le
// client Outils/Jarvitel/rig.mjs ; lot 1 du plan « Jarvitel agit dans RIG », 18/12/2026). Une VRAIE porte est ouverte sur
// 127.0.0.1, son fichier dans un dossier temporaire (jamais %LOCALAPPDATA%\RigV3 de l'utilisateur), puis :
//   - le jeton d'abord : sans lui, ou faux, 401, meme sur une route qui n'existe pas ;
//   - un outil inconnu est refuse, des parametres faux aussi ; les lectures rendent des donnees ;
//   - un outil d'ECRITURE declare par ce banc seul (jamais au catalogue de l'application) n'execute RIEN avant
//     PorteJarvitel.Decider(id, true) ; un refus, un delai depasse (raccourci ici) ou une fermeture n'executent rien ;
//     aucune route HTTP ne peut confirmer a la place de l'agent ;
//   - rig.mjs rend ses codes de sortie distincts, et n'ecrit jamais le jeton ;
//   - TRACE (lot 7, 19/12/2026) : rig.mjs dit le fil de l'echange (--fil, sinon AUTOWIN_CONVERSATION_ID d'un run, sinon
//     AUTOWIN_FIL_DU_CHAT d'un tour de chat -- lot 8) ; la porte le pose sur les appels au serveur de la lecture, de la preparation et de
//     l'execution (ClientServeur.FilJarvitel), jamais au-dela ; un fil illisible n'est pas transmis.

internal sealed record ParametresBanc([Description("ce que le banc ecrit ; « ! » fait refuser la preparation, « panne » l'execution")] string Valeur);

/// <summary>L'outil d'ecriture du banc : il compte ses preparations et ses executions.</summary>
internal static class OutilsDuBanc
{
    public static int Preparations;
    public static int Executions;
    /// <summary>Le fil Jarvitel que le client du serveur portait a la derniere preparation et a la derniere execution.</summary>
    public static string? FilPreparation, FilExecution;

    [OutilJarvitel("banc-fil", Description = "Lecture du banc JarvitelPorteCheck : le fil Jarvitel que porteraient les appels au serveur.")]
    public static string FilVu() => ClientServeur.FilJarvitel ?? "aucun";

    [OutilJarvitel("banc-ecrire", Description = "Outil d'ecriture du banc JarvitelPorteCheck.", Ecriture = true, Executer = nameof(Ecrire))]
    public static PlanEcriture Preparer(ParametresBanc p)
    {
        Interlocked.Increment(ref Preparations);
        FilPreparation = ClientServeur.FilJarvitel;
        if (p.Valeur == "!") throw new InvalidOperationException("contrôle refusé : valeur interdite");
        return new PlanEcriture($"Écrire « {p.Valeur} »", p.Valeur.Length == 0 ? [] : [$"Ligne 1 : {p.Valeur}", "Ligne 2 : fin"], p.Valeur);
    }

    private static object Ecrire(PlanEcriture plan)
    {
        Interlocked.Increment(ref Executions);
        FilExecution = ClientServeur.FilJarvitel;
        if ((string?)plan.Donnees == "panne") throw new InvalidOperationException("la base a refusé l'écriture");
        return new { ecrit = plan.Donnees };
    }
}

internal static class Programme
{
    private static readonly List<string> Echecs = [];

    private static void Exiger(bool ok, string quoi)
    {
        Console.WriteLine((ok ? "OK   " : "ECHEC") + " : " + quoi);
        if (!ok) Echecs.Add(quoi);
    }

    private static async Task<int> Main()
    {
        var racineDepot = RacineDepot();
        var banc = Path.Combine(Path.GetTempPath(), "jarvitel-porte-check-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(banc);
        try
        {
            await Jouer(racineDepot, banc);
        }
        finally
        {
            if (PorteJarvitel.Ouverte is { } restee) await restee.DisposeAsync();
            try { Directory.Delete(banc, recursive: true); } catch (IOException) { }
        }
        Console.WriteLine(Echecs.Count == 0 ? "JarvitelPorteCheck : VERT" : $"JarvitelPorteCheck : ROUGE ({Echecs.Count} echec(s))");
        return Echecs.Count == 0 ? 0 : 1;
    }

    private static async Task Jouer(string racineDepot, string banc)
    {
        var app = typeof(PorteJarvitel).Assembly;

        // 1. Le catalogue de l'APPLICATION : les trois premiers outils, valides, sans l'outil du banc.
        var catalogueApp = CatalogueJarvitel.Recenser([app]);
        Exiger(new[] { "contexte", "ecrans", "ouvrir-ecran" }.All(catalogueApp.ContainsKey),
               $"le catalogue de l'application a contexte, ecrans, ouvrir-ecran ({string.Join(", ", catalogueApp.Keys)})");
        Exiger(!catalogueApp.ContainsKey("banc-ecrire"), "l'outil d'écriture du banc n'est jamais au catalogue de l'application");
        Exiger(catalogueApp.Values.All(o => o.Decrit.Description.Length > 10), "chaque outil de l'application se décrit");
        var ouvrir = catalogueApp["ouvrir-ecran"].Decrit;
        Exiger(ouvrir.Parametres is [{ Nom: "code", Type: "texte", Obligatoire: true } p] && p.Description.Contains("ecrans"),
               "ouvrir-ecran : paramètre « code », texte, obligatoire, décrit");
        Exiger(catalogueApp["ecrans"].Decrit.Parametres.Select(x => (x.Nom, x.Obligatoire)).SequenceEqual([("metier", false), ("seulementConstruits", false)]),
               "ecrans : deux paramètres facultatifs, dans l'ordre du record");

        // 2. La porte : un fichier par pid, port sur 127.0.0.1, jeton du lancement.
        var changements = 0;
        var porte = PorteJarvitel.Ouvrir(new OptionsPorteJarvitel
        {
            Dossier = banc,
            Greffe = "3801",
            Agent = "agent.banc",
            Assemblages = [app, typeof(OutilsDuBanc).Assembly],
            Delai = TimeSpan.FromSeconds(1.5),
        });
        porte.Changement += () => Interlocked.Increment(ref changements);
        // Les ecritures FAITES, telles que la fenetre les dit a ses pages pour que l'ecran ouvert se relise (lot 8).
        var ecrites = new List<string>();
        porte.Ecrit += outil => { lock (ecrites) ecrites.Add(outil); };
        var fichier = Path.Combine(banc, $"porte-jarvitel-{Environment.ProcessId}.json");
        Exiger(porte.Fichier == fichier && File.Exists(fichier), "le fichier de porte porte le pid de l'application");
        using var lu = JsonDocument.Parse(File.ReadAllText(fichier));
        var f = lu.RootElement;
        var jeton = f.GetProperty("jeton").GetString()!;
        Exiger(f.GetProperty("port").GetInt32() == porte.Port && f.GetProperty("pid").GetInt32() == Environment.ProcessId
               && f.GetProperty("greffe").GetString() == "3801" && f.GetProperty("agent").GetString() == "agent.banc"
               && f.TryGetProperty("depuis", out _) && Regex.IsMatch(jeton, "^[0-9A-F]{64}$"),
               "le fichier dit {port, jeton, pid, greffe, agent, depuis} ; jeton de 256 bits");

        using var http = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{porte.Port}/"), Timeout = TimeSpan.FromSeconds(20) };
        async Task<(int Code, JsonElement Corps)> Appel(HttpMethod methode, string chemin, string? corps = null, string? avecJeton = "")
        {
            using var requete = new HttpRequestMessage(methode, chemin);
            var j = avecJeton == "" ? jeton : avecJeton;
            if (j is not null) requete.Headers.TryAddWithoutValidation("Authorization", $"Bearer {j}");
            if (corps is not null) requete.Content = new StringContent(corps, Encoding.UTF8, "application/json");
            using var reponse = await http.SendAsync(requete);
            var texte = await reponse.Content.ReadAsStringAsync();
            using var document = JsonDocument.Parse(texte.Length == 0 ? "null" : texte);
            return ((int)reponse.StatusCode, document.RootElement.Clone());
        }
        static string Motif(JsonElement e) => e.TryGetProperty("motif", out var m) ? m.GetString() ?? "" : "";

        // 3. Le jeton d'abord.
        var sans = await Appel(HttpMethod.Get, "outils", avecJeton: null);
        var faux = await Appel(HttpMethod.Get, "outils", avecJeton: new string('0', 64));
        var sansRoute = await Appel(HttpMethod.Post, "nulle-part", avecJeton: null);
        var sansLire = await Appel(HttpMethod.Post, "lire/contexte", "{}", avecJeton: null);
        Exiger(sans.Code == 401 && faux.Code == 401 && sansRoute.Code == 401 && sansLire.Code == 401 && Motif(sans.Corps) == "jeton",
               "sans jeton ou avec un faux jeton : 401, même sur une route inconnue, même pour lire");

        // 4. Le catalogue par la porte.
        var outils = await Appel(HttpMethod.Get, "outils");
        var noms = outils.Corps.GetProperty("outils").EnumerateArray().Select(o => o.GetProperty("nom").GetString()).ToList();
        Exiger(outils.Code == 200 && noms.Contains("contexte") && noms.Contains("ecrans") && noms.Contains("ouvrir-ecran") && noms.Contains("banc-ecrire"),
               $"GET /outils liste les outils ({string.Join(", ", noms)})");
        Exiger(!outils.Corps.GetRawText().Contains(jeton, StringComparison.OrdinalIgnoreCase), "le catalogue ne contient pas le jeton");

        // 5. Outil inconnu, parametres refuses, mauvais usage.
        var inconnu = await Appel(HttpMethod.Post, "lire/supprimer-tout", "{}");
        var inconnuAgir = await Appel(HttpMethod.Post, "agir/supprimer-tout", "{}");
        Exiger(inconnu.Code == 404 && Motif(inconnu.Corps) == "outil-inconnu" && inconnuAgir.Code == 404 && Motif(inconnuAgir.Corps) == "outil-inconnu",
               "un outil inconnu est refusé (lire et agir)");
        var cleInconnue = await Appel(HttpMethod.Post, "lire/ecrans", """{"metierr":"RCS"}""");
        var manquant = await Appel(HttpMethod.Post, "lire/ouvrir-ecran", "{}");
        var illisible = await Appel(HttpMethod.Post, "lire/ecrans", "{pas du json");
        Exiger(cleInconnue.Code == 400 && manquant.Code == 400 && illisible.Code == 400
               && new[] { cleInconnue, manquant, illisible }.All(r => Motif(r.Corps) == "parametres"),
               "une clé inconnue, un paramètre obligatoire absent ou un JSON illisible sont refusés (400)");
        var preparations = OutilsDuBanc.Preparations;
        var ecritureParLire = await Appel(HttpMethod.Post, "lire/banc-ecrire", """{"valeur":"X"}""");
        var lectureParAgir = await Appel(HttpMethod.Post, "agir/contexte", "{}");
        Exiger(ecritureParLire.Code == 400 && Motif(ecritureParLire.Corps) == "mauvais-usage" && lectureParAgir.Code == 400
               && OutilsDuBanc.Preparations == preparations && OutilsDuBanc.Executions == 0,
               "un outil d'écriture ne passe pas par « lire » (rien n'est préparé), une lecture ne passe pas par « agir »");

        // 6. Les lectures rendent des donnees.
        var contexte = await Appel(HttpMethod.Post, "lire/contexte");
        var c = contexte.Corps.GetProperty("resultat");
        Exiger(contexte.Code == 200 && c.GetProperty("date").GetString() == DateTime.Now.ToString("yyyy-MM-dd")
               && c.GetProperty("application").GetInt32() == Environment.ProcessId && c.GetProperty("mode").GetString() == "demonstration"
               && c.GetProperty("jour").GetString()!.Length > 10,
               $"contexte : date du jour, application, mode ({c})");
        var ecrans = await Appel(HttpMethod.Post, "lire/ecrans", """{"metier":"RCS"}""");
        var rcs = ecrans.Corps.GetProperty("resultat").EnumerateArray().ToList();
        var codesRcs = rcs.Select(e => e.GetProperty("code").GetString()).ToHashSet();
        var commandes = rcs.FirstOrDefault(e => e.GetProperty("code").GetString() == "PROC_COMMANDES_WEB");
        Exiger(ecrans.Code == 200 && commandes.ValueKind == JsonValueKind.Object && commandes.GetProperty("construit").GetBoolean()
               && commandes.GetProperty("metiers").EnumerateArray().Any(m => m.GetString() == "RCS")
               && !codesRcs.Contains("PROC_AUDIENCE"),
               $"ecrans RCS : {rcs.Count} écrans, dont Commandes web (construit), sans les audiences du judiciaire");
        // Le document de formation est genere des memes sources : chaque ecran du tableau RCS est rendu par l'outil.
        var doc = File.ReadAllText(Path.Combine(racineDepot, "docs", "formation", "ecrans-par-metier.md"));
        var sectionRcs = doc[doc.IndexOf("## RCS", StringComparison.Ordinal)..doc.IndexOf("## Judiciaire", StringComparison.Ordinal)];
        var codesDoc = Regex.Matches(sectionRcs, @"`([A-Z_]+)`").Select(m => m.Groups[1].Value).ToList();
        var absentsDoc = codesDoc.Where(x => !codesRcs.Contains(x)).ToList();
        Exiger(codesDoc.Count > 10 && absentsDoc.Count == 0,
               $"les {codesDoc.Count} écrans RCS de docs/formation/ecrans-par-metier.md sont rendus par « ecrans » ({string.Join(", ", absentsDoc)})");
        var tous = await Appel(HttpMethod.Post, "lire/ecrans");
        var metierInconnu = await Appel(HttpMethod.Post, "lire/ecrans", """{"metier":"Cuisine"}""");
        Exiger(tous.Corps.GetProperty("resultat").GetArrayLength() > rcs.Count && metierInconnu.Code == 500
               && Motif(metierInconnu.Corps) == "outil" && metierInconnu.Corps.GetProperty("erreur").GetString()!.Contains("Métier inconnu"),
               "ecrans sans filtre rend plus ; un métier inconnu est une erreur de l'outil, dite");
        var ecranInconnu = await Appel(HttpMethod.Post, "lire/ouvrir-ecran", """{"code":"PROC_NIMPORTE"}""");
        var sansFenetre = await Appel(HttpMethod.Post, "lire/ouvrir-ecran", """{"code":"PROC_COMMANDES_WEB"}""");
        Exiger(ecranInconnu.Code == 500 && ecranInconnu.Corps.GetProperty("erreur").GetString()!.Contains("Écran inconnu")
               && sansFenetre.Code == 500 && sansFenetre.Corps.GetProperty("erreur").GetString()!.Contains("Aucune fenêtre"),
               "ouvrir-ecran : un code inconnu ou l'absence de fenêtre sont dits, rien n'est ouvert");

        // 7. ECRITURE : rien avant Decider(true).
        async Task<JsonElement> Etat(string id) => (await Appel(HttpMethod.Get, $"demande/{id}")).Corps;
        async Task<JsonElement> AttendreStatut(string id, string statut)
        {
            var chrono = Stopwatch.StartNew();
            JsonElement e;
            while ((e = await Etat(id)).GetProperty("statut").GetString() != statut && chrono.Elapsed < TimeSpan.FromSeconds(10)) await Task.Delay(50);
            return e;
        }
        var changementsAvant = changements;
        var a = await Appel(HttpMethod.Post, "agir/banc-ecrire", """{"valeur":"A"}""");
        var idA = a.Corps.GetProperty("id").GetString()!;
        Exiger(a.Code == 202 && a.Corps.GetProperty("statut").GetString() == "en-attente"
               && a.Corps.GetProperty("lignes").GetArrayLength() == 2 && !a.Corps.TryGetProperty("donnees", out _),
               "agir : 202, la demande attend l'agent ; résumé et lignes, sans les données internes");
        var enAttente = PorteJarvitel.EnAttente();
        Exiger(enAttente is [{ Outil: "banc-ecrire", Resume: "Écrire « A »" } d] && d.Id == idA && d.Expire > d.Depuis,
               "PorteJarvitel.EnAttente() rend la demande (outil, résumé, échéance)");
        var message = porte.MessagePage();
        Exiger(changements > changementsAvant && message.Contains("\"evenement\":\"jarvitel-demandes\"") && message.Contains(idA)
               && !message.Contains(jeton, StringComparison.OrdinalIgnoreCase),
               "la porte prévient la page (événement jarvitel-demandes, sans le jeton)");
        await Task.Delay(400);
        Exiger(OutilsDuBanc.Executions == 0 && (await Etat(idA)).GetProperty("statut").GetString() == "en-attente",
               "préparée et en attente : rien n'est exécuté");
        // Aucune route ne decide a la place de l'agent, meme avec le jeton.
        var tentatives = new[]
        {
            await Appel(HttpMethod.Post, $"demande/{idA}", """{"accepte":true}"""),
            await Appel(HttpMethod.Post, $"decider/{idA}", """{"accepte":true}"""),
            await Appel(HttpMethod.Get, $"demande/{idA}/confirmer"),
            await Appel(HttpMethod.Post, "lire/decider", $$"""{"id":"{{idA}}","accepte":true}"""),
        };
        await Task.Delay(200);
        Exiger(tentatives.All(t => t.Code is 404) && OutilsDuBanc.Executions == 0,
               "aucune route HTTP ne confirme à la place de l'agent : rien n'est exécuté");
        Exiger(PorteJarvitel.Decider(idA, true), "Decider(id, true) : la demande attendait");
        var faitA = await AttendreStatut(idA, "execute");
        Exiger(OutilsDuBanc.Executions == 1 && faitA.GetProperty("statut").GetString() == "execute"
               && faitA.GetProperty("resultat").GetProperty("ecrit").GetString() == "A",
               "après Decider(true), l'exécution a lieu une fois et rend son résultat");
        Exiger(!PorteJarvitel.Decider(idA, true) && OutilsDuBanc.Executions == 1, "une demande déjà exécutée ne se rejoue pas");

        // 8. Refus : rien n'est ecrit.
        var b = await Appel(HttpMethod.Post, "agir/banc-ecrire", """{"valeur":"B"}""");
        var idB = b.Corps.GetProperty("id").GetString()!;
        Exiger(PorteJarvitel.Decider(idB, false), "Decider(id, false) : la demande attendait");
        await Task.Delay(300);
        var refusB = await Etat(idB);
        Exiger(refusB.GetProperty("statut").GetString() == "refuse" && refusB.GetProperty("raison").GetString() == "refusé par l'agent"
               && OutilsDuBanc.Executions == 1 && !PorteJarvitel.Decider(idB, true) && OutilsDuBanc.Executions == 1
               && PorteJarvitel.EnAttente().Length == 0,
               "refusée : « refusé par l'agent », rien n'est exécuté, et un Confirmer tardif ne la relance pas");

        // 9. Delai depasse (1,5 s dans le banc, 10 min dans l'application) : rien n'est ecrit.
        var cDemande = await Appel(HttpMethod.Post, "agir/banc-ecrire", """{"valeur":"C"}""");
        var idC = cDemande.Corps.GetProperty("id").GetString()!;
        var expireC = await AttendreStatut(idC, "refuse");
        Exiger(expireC.GetProperty("statut").GetString() == "refuse"
               && expireC.GetProperty("raison").GetString()!.StartsWith("refusé par l'agent : aucune réponse en 1,5 s", StringComparison.Ordinal)
               && !PorteJarvitel.Decider(idC, true) && OutilsDuBanc.Executions == 1,
               $"sans réponse dans le délai : refusée, rien n'est exécuté, un Confirmer après l'échéance ne fait rien ({expireC.GetProperty("raison")})");
        Exiger(PorteJarvitel.DelaiDeDecision == TimeSpan.FromMinutes(10) && new OptionsPorteJarvitel().Delai == TimeSpan.FromMinutes(10),
               "le délai de l'application est de 10 minutes");

        // 10. Rien a ecrire, preparation refusee, execution en echec.
        var rien = await Appel(HttpMethod.Post, "agir/banc-ecrire", """{"valeur":""}""");
        Exiger(rien.Code == 200 && rien.Corps.GetProperty("statut").GetString() == "rien-a-ecrire" && PorteJarvitel.EnAttente().Length == 0,
               "un plan sans ligne : rien à écrire, rien n'est demandé à l'agent");
        var controle = await Appel(HttpMethod.Post, "agir/banc-ecrire", """{"valeur":"!"}""");
        Exiger(controle.Code == 500 && controle.Corps.GetProperty("erreur").GetString()!.Contains("contrôle refusé")
               && PorteJarvitel.EnAttente().Length == 0 && OutilsDuBanc.Executions == 1,
               "une préparation refusée par ses contrôles : erreur de l'outil, aucune demande");
        var panne = await Appel(HttpMethod.Post, "agir/banc-ecrire", """{"valeur":"panne"}""");
        var idPanne = panne.Corps.GetProperty("id").GetString()!;
        PorteJarvitel.Decider(idPanne, true);
        var etatPanne = await AttendreStatut(idPanne, "erreur");
        Exiger(etatPanne.GetProperty("erreur").GetString() == "la base a refusé l'écriture", "une exécution en échec est dite (statut erreur)");
        string[] ditesAuxPages;
        lock (ecrites) ditesAuxPages = [.. ecrites];
        Exiger(ditesAuxPages.SequenceEqual(["banc-ecrire"])
               && PorteJarvitel.MessageEcriture("banc-ecrire") == """{"evenement":"jarvitel-ecriture","valeur":"banc-ecrire"}""",
               $"« écriture faite » (Ecrit, « jarvitel-ecriture » aux pages) : une fois pour l'exécution confirmée, jamais pour un refus, une "
               + $"expiration, une préparation refusée ni une exécution en échec ([{string.Join(", ", ditesAuxPages)}])");
        var executions = OutilsDuBanc.Executions;

        // 11. Le client rig.mjs : codes de sortie distincts, jamais le jeton.
        var rig = Path.Combine(racineDepot, "Outils", "Jarvitel", "rig.mjs");
        var r1 = await Node(rig, banc, "outils", "--app", Environment.ProcessId.ToString());
        Exiger(r1.Code == 0 && r1.Sortie.Contains("\"ouvrir-ecran\"") && r1.Sortie.Contains("\"agent.banc\"")
               && !r1.Sortie.Contains(jeton, StringComparison.OrdinalIgnoreCase) && !r1.Erreur.Contains(jeton, StringComparison.OrdinalIgnoreCase),
               $"rig.mjs outils --app : code 0, catalogue, sans le jeton (code {r1.Code})");
        var r2 = await Node(rig, banc, "lire", "contexte");
        Exiger(r2.Code == 0 && JsonDocument.Parse(r2.Sortie).RootElement.GetProperty("resultat").GetProperty("application").GetInt32() == Environment.ProcessId,
               $"rig.mjs lire contexte (sans --app : l'application vivante la plus récente) : code 0 (code {r2.Code})");
        var r3 = await Node(rig, banc, "lire", "supprimer-tout");
        var r4 = await Node(rig, banc, "lire", "ecrans", """{"metierr":"RCS"}""");
        var r5 = await Node(rig, banc, "lire", "ouvrir-ecran", """{"code":"PROC_NIMPORTE"}""");
        var vide = Path.Combine(banc, "vide");
        Directory.CreateDirectory(vide);
        var r6 = await Node(rig, vide, "outils");
        var r7 = await Node(rig, banc, "outils", "--app", "999999");
        var fauxDossier = Path.Combine(banc, "faux");
        Directory.CreateDirectory(fauxDossier);
        File.WriteAllText(Path.Combine(fauxDossier, $"porte-jarvitel-{Environment.ProcessId}.json"),
                          JsonSerializer.Serialize(new { port = porte.Port, jeton = new string('A', 64), pid = Environment.ProcessId, depuis = DateTimeOffset.Now }));
        var r8 = await Node(rig, fauxDossier, "outils");
        Exiger((r3.Code, r4.Code, r5.Code, r6.Code, r7.Code, r8.Code) == (4, 1, 6, 2, 2, 3),
               $"rig.mjs : outil inconnu 4, paramètres refusés 1, erreur de l'outil 6, porte absente 2 (aucune / pid mort), jeton refusé 3 " +
               $"({r3.Code}, {r4.Code}, {r5.Code}, {r6.Code}, {r7.Code}, {r8.Code})");
        Exiger(new[] { r3, r4, r5, r6, r7, r8 }.All(r => JsonDocument.Parse(r.Sortie).RootElement.TryGetProperty("erreur", out _)),
               "rig.mjs : chaque échec est un objet JSON sur stdout");

        // agir : le client attend l'agent ; refus = code 5, rien ecrit ; confirme = code 0.
        var refusAgir = Node(rig, banc, "agir", "banc-ecrire", """{"valeur":"R"}""");
        var idR = await AttendreDemande();
        Exiger(idR is not null && OutilsDuBanc.Executions == executions, "rig.mjs agir : la demande attend l'agent, rien n'est exécuté");
        if (idR is not null) PorteJarvitel.Decider(idR, false);
        var r9 = await refusAgir;
        Exiger(r9.Code == 5 && r9.Sortie.Contains("refusé par l'agent") && OutilsDuBanc.Executions == executions,
               $"rig.mjs agir refusé : code 5, « refusé par l'agent », rien n'est exécuté (code {r9.Code})");
        var confirmeAgir = Node(rig, banc, "agir", "banc-ecrire", """{"valeur":"Z"}""");
        var idZ = await AttendreDemande();
        if (idZ is not null) PorteJarvitel.Decider(idZ, true);
        var r10 = await confirmeAgir;
        Exiger(r10.Code == 0 && r10.Sortie.Contains("\"execute\"") && r10.Sortie.Contains("\"Z\"") && OutilsDuBanc.Executions == executions + 1,
               $"rig.mjs agir confirmé : code 0, exécuté une fois (code {r10.Code})");

        // 11b. Le fil de l'echange : rig.mjs le lit dans AUTOWIN_CONVERSATION_ID (--fil l'emporte) et la porte le pose sur les appels au
        //      serveur de la preparation et de l'execution ; le banc, qui n'est pas dans un appel de la porte, n'en voit aucun.
        var avecFil = NodeDansLeTour(rig, banc, new Tour(Run: "conv-42"), "agir", "banc-ecrire", """{"valeur":"T"}""");
        var idT = await AttendreDemande();
        if (idT is not null) PorteJarvitel.Decider(idT, true);
        var rT = await avecFil;
        Exiger(rT.Code == 0 && OutilsDuBanc.FilPreparation == "conv-42" && OutilsDuBanc.FilExecution == "conv-42" && ClientServeur.FilJarvitel is null,
               $"rig.mjs agir dans le tour conv-42 : préparation et exécution au nom de ce fil, rien au-delà "
               + $"(code {rT.Code}, {OutilsDuBanc.FilPreparation ?? "null"}, {OutilsDuBanc.FilExecution ?? "null"}, {ClientServeur.FilJarvitel ?? "null"})");
        // 11c. L'environnement d'un TOUR DE CHAT (objection du juge final, lot 8, 19/12/2026) : Autowin n'y pose QUE AUTOWIN_FIL_DU_CHAT
        //      (D:\AutoWinOS\src\main\providers\claude.ts, codex.ts ; agy.ts efface meme AUTOWIN_CONVERSATION_ID). C'est la ou Jarvitel
        //      repond a l'agent : l'ecriture confirmee y est marquee comme dans un run. Lire le seul AUTOWIN_CONVERSATION_ID la laissait
        //      sans fil, donc sans « (par Jarvitel) » au journal ni entree dans les Conversations.
        OutilsDuBanc.FilPreparation = OutilsDuBanc.FilExecution = null;
        var dansLeChat = NodeDansLeTour(rig, banc, new Tour(Chat: "conv-43"), "agir", "banc-ecrire", """{"valeur":"C"}""");
        var idChat = await AttendreDemande();
        if (idChat is not null) PorteJarvitel.Decider(idChat, true);
        var rChat = await dansLeChat;
        Exiger(rChat.Code == 0 && OutilsDuBanc.FilPreparation == "conv-43" && OutilsDuBanc.FilExecution == "conv-43",
               $"rig.mjs agir dans un tour de chat (AUTOWIN_FIL_DU_CHAT seul) : préparation et exécution au nom de ce fil "
               + $"(code {rChat.Code}, {OutilsDuBanc.FilPreparation ?? "null"}, {OutilsDuBanc.FilExecution ?? "null"})");
        string Vu((int Code, string Sortie, string Erreur) r)
            => r.Code == 0 ? JsonDocument.Parse(r.Sortie).RootElement.GetProperty("resultat").GetString() ?? "" : $"code {r.Code}";
        // L'ordre de lecture du fil, celui de filDeLAgent (D:\AutoWinOS\scripts\bureau-cache-registre.mjs) : --fil, sinon le fil du run,
        // sinon celui du chat ; le premier LISIBLE (« conv-N ») l'emporte, un illisible ne masque pas le suivant.
        var vus = new[]
        {
            Vu(await NodeDansLeTour(rig, banc, new Tour(Run: "conv-42"), "lire", "banc-fil")),
            Vu(await NodeDansLeTour(rig, banc, new Tour(Run: "conv-42"), "lire", "banc-fil", "--fil", "conv-7")),
            Vu(await NodeDansLeTour(rig, banc, new Tour(Run: "run-abc"), "lire", "banc-fil")),
            Vu(await NodeDansLeTour(rig, banc, new Tour(), "lire", "banc-fil")),
            Vu(await NodeDansLeTour(rig, banc, new Tour(), "lire", "banc-fil", "--fil", "pas-un-fil")),
            Vu(await NodeDansLeTour(rig, banc, new Tour(Chat: "conv-43"), "lire", "banc-fil")),
            Vu(await NodeDansLeTour(rig, banc, new Tour(Chat: "conv-43"), "lire", "banc-fil", "--fil", "conv-7")),
            Vu(await NodeDansLeTour(rig, banc, new Tour(Run: "conv-42", Chat: "conv-43"), "lire", "banc-fil")),
            Vu(await NodeDansLeTour(rig, banc, new Tour(Run: "run-abc", Chat: "conv-43"), "lire", "banc-fil")),
            Vu(await NodeDansLeTour(rig, banc, new Tour(Chat: "chat-abc"), "lire", "banc-fil")),
            (await Appel(HttpMethod.Post, "lire/banc-fil", "{}")).Corps.GetProperty("resultat").GetString() ?? "",
        };
        Exiger(vus.SequenceEqual(["conv-42", "conv-7", "aucun", "aucun", "code 1", "conv-43", "conv-7", "conv-42", "conv-43", "aucun", "aucun"]),
               $"le fil lu par la porte : --fil, sinon celui du run, sinon celui du chat, le premier lisible ; un fil illisible n'est pas "
               + $"transmis, --fil illisible = code 1, sans rig.mjs aucun ([{string.Join(", ", vus)}])");

        // 12. Fermeture : la demande en attente est refusee, le fichier disparait, la porte ne repond plus.
        var executeesAvantFermeture = OutilsDuBanc.Executions;
        var derniere = await Appel(HttpMethod.Post, "agir/banc-ecrire", """{"valeur":"F"}""");
        var idF = derniere.Corps.GetProperty("id").GetString()!;
        await porte.DisposeAsync();
        Exiger(!File.Exists(fichier) && PorteJarvitel.Ouverte is null && !PorteJarvitel.Decider(idF, true)
               && OutilsDuBanc.Executions == executeesAvantFermeture,
               "fermée : fichier effacé, la demande en attente n'est plus exécutable");
        var r11 = await Node(rig, banc, "outils");
        Exiger(r11.Code == 2, $"rig.mjs après fermeture : porte absente, code 2 (code {r11.Code})");
    }

    /// <summary>L'identifiant de la premiere demande en attente, des qu'elle apparait (10 s au plus).</summary>
    private static async Task<string?> AttendreDemande()
    {
        var chrono = Stopwatch.StartNew();
        while (chrono.Elapsed < TimeSpan.FromSeconds(10))
        {
            if (PorteJarvitel.EnAttente() is [var d, ..]) return d.Id;
            await Task.Delay(50);
        }
        return null;
    }

    /// <summary>Ce qu'Autowin pose dans l'environnement de l'agent qui lance rig.mjs : le fil d'un RUN dans AUTOWIN_CONVERSATION_ID, celui
    /// d'un TOUR DE CHAT dans AUTOWIN_FIL_DU_CHAT seul. Null : la variable est absente.</summary>
    private sealed record Tour(string? Run = null, string? Chat = null);

    /// <summary>rig.mjs tel qu'Autowin le lance, ici HORS de tout tour : ni fil de run ni fil de chat (le banc peut tourner dans un tour
    /// d'Autowin, qui pose l'un ou l'autre).</summary>
    private static Task<(int Code, string Sortie, string Erreur)> Node(string script, string dossierPortes, params string[] arguments)
        => NodeDansLeTour(script, dossierPortes, new Tour(), arguments);

    /// <summary>rig.mjs dans le tour d'Autowin <paramref name="tour"/> : ses deux variables posees ou retirees, rien d'herite du banc.</summary>
    private static async Task<(int Code, string Sortie, string Erreur)> NodeDansLeTour(string script, string dossierPortes, Tour tour,
                                                                            params string[] arguments)
    {
        var info = new ProcessStartInfo("node")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        info.ArgumentList.Add(script);
        foreach (var a in arguments) info.ArgumentList.Add(a);
        info.Environment["RIGV3_PORTES"] = dossierPortes;
        foreach (var (variable, fil) in new[] { ("AUTOWIN_CONVERSATION_ID", tour.Run), ("AUTOWIN_FIL_DU_CHAT", tour.Chat) })
        {
            if (fil is null) info.Environment.Remove(variable);
            else info.Environment[variable] = fil;
        }
        using var processus = Process.Start(info)!;
        var sortie = processus.StandardOutput.ReadToEndAsync();
        var erreur = processus.StandardError.ReadToEndAsync();
        await processus.WaitForExitAsync();
        return (processus.ExitCode, await sortie, await erreur);
    }

    private static string RacineDepot()
    {
        var dossier = new DirectoryInfo(AppContext.BaseDirectory);
        while (dossier is not null && !File.Exists(Path.Combine(dossier.FullName, "RigV3Desktop.csproj"))) dossier = dossier.Parent;
        return dossier?.FullName ?? throw new DirectoryNotFoundException("RigV3Desktop.csproj introuvable au-dessus du banc.");
    }
}
