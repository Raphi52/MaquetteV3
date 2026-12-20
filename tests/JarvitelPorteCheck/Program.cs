using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Builder;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;
using RigV3.Base;
using RigV3.Contrats.Jarvitel;
using RigV3.Contrats.Socle;
using RigV3.Serveur;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Jarvitel;
using RigV3Desktop.Pont;

// Banc des MAINS DE JARVITEL PAR LE SERVEUR (plan-9741df71 « Jarvitel chez les greffiers », lot 4, 19/12/2026 ; avant : la porte
// 127.0.0.1 du plan « Jarvitel agit dans RIG »). Mode d'emploi : docs/jarvitel-mains.md, « Les mains passent par le serveur ».
//
// Le VRAI serveur (ServeurRig.Construire, modules decouverts) sur un port de 127.0.0.1, avec la cle du relais et une base commune
// jetable (la boite, SOC-027) ; la base V3 jetable du greffe 9001 avec deux agents, A (banc.porteja) et B (banc.portejb). L'APPLICATION
// de A : le coeur de ses mains (Pont/PorteJarvitel.cs) et son abonnement SORTANT au serveur (Pont/AbonnementJarvitel.cs), session
// ChatJarvitel.Session. Les echanges sont ouverts par la route de l'agent, leur fil pose par la route du relais, comme en vrai.
// Le VRAI client d'Autowin, node Outils/Jarvitel/rig.mjs, avec RIGV3_SERVEUR et RIGV3_JARVITEL_CLE, vise un echange par son fil :
//   - la cle d'abord : sans elle, ou fausse, 401 sur les quatre routes ; serveur sans cle, 503 ; rig.mjs code 3, et jamais la cle ;
//   - un outil inconnu est refuse, des parametres faux aussi ; les lectures rendent des donnees ;
//   - un outil d'ECRITURE declare par ce banc seul (jamais au catalogue de l'application) n'execute RIEN avant
//     PorteJarvitel.Decider(id, true) ; un refus, un delai depasse (raccourci ici) ou une fermeture n'executent rien ;
//     aucune route ne peut confirmer a la place de l'agent ;
//   - TRACE : le fil de l'echange vise (--fil, sinon AUTOWIN_CONVERSATION_ID d'un run, sinon AUTOWIN_FIL_DU_CHAT d'un tour de chat)
//     est celui des appels au serveur de la lecture, de la preparation et de l'execution (ClientServeur.FilJarvitel), jamais au-dela ;
//   - L'APPLICATION DE L'ECHANGE, ET ELLE SEULE : l'echange d'un AUTRE agent (meme session !), ou un autre echange de A ouvert par une
//     autre session, ne la joint jamais (code 2, aucun outil joue) ; un autre agent abonne sous la meme session ne recoit rien ; un
//     resultat n'est accepte que de l'application qui a recu l'appel ; une application muette donne « delai », fermee « fermée ».

internal sealed record ParametresBanc([Description("ce que le banc ecrit ; « ! » fait refuser la preparation, « panne » l'execution")] string Valeur);

/// <summary>Les outils du banc : ils comptent leurs lectures, preparations et executions.</summary>
internal static class OutilsDuBanc
{
    public static int Lectures;
    public static int Preparations;
    public static int Executions;
    /// <summary>Le fil Jarvitel que le client du serveur portait a la derniere preparation et a la derniere execution.</summary>
    public static string? FilPreparation, FilExecution;

    [OutilJarvitel("banc-fil", Description = "Lecture du banc JarvitelPorteCheck : le fil Jarvitel que porteraient les appels au serveur.")]
    public static string FilVu()
    {
        Interlocked.Increment(ref Lectures);
        return ClientServeur.FilJarvitel ?? "aucun";
    }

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
    private const string Greffe = "9001";
    private const string A = @"AMITEL\banc.porteja", B = @"AMITEL\banc.portejb";
    /// <summary>Le delai du serveur pour un appel (Jarvitel:DelaiMains), raccourci ici : 120 s dans l'exploitation.</summary>
    private const int DelaiServeurS = 8;

    private static readonly List<string> Echecs = [];
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private static void Exiger(bool ok, string quoi)
    {
        Console.WriteLine((ok ? "OK   " : "ECHEC") + " : " + quoi);
        if (!ok) Echecs.Add(quoi);
    }

    private static async Task<int> Main()
    {
        Console.OutputEncoding = Encoding.UTF8;
        var racineDepot = RacineDepot();
        try
        {
            await Jouer(racineDepot);
        }
        finally
        {
            if (PorteJarvitel.Ouverte is { } restee) await restee.DisposeAsync();
        }
        Console.WriteLine(Echecs.Count == 0 ? "JarvitelPorteCheck : VERT" : $"JarvitelPorteCheck : ROUGE ({Echecs.Count} echec(s))");
        return Echecs.Count == 0 ? 0 : 1;
    }

    private static async Task Jouer(string racineDepot)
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

        // 2. Les bases jetables, le serveur (avec cle) et un serveur sans cle sur la meme base.
        await using var commune = await BaseJetable.CreerAsync("PorteJarvitelCommune");
        await using var v3 = await BaseJetable.CreerAsync("PorteJarvitelG1");
        var migrations = Path.Combine(racineDepot, "Base", "migrations");
        foreach (var b in new[] { commune, v3 }) await Migrateur.AppliquerAsync(b.Connexion, migrations);
        await Executer(v3.Connexion, """
            INSERT INTO soc.Service (CodeGreffe, Abrege, Nom) VALUES (@g, 'BANC', N'Banc');
            INSERT INTO soc.Role (Nom, Libelle) VALUES ('BANC_PJ', 'Banc JarvitelPorte');
            INSERT INTO soc.Compte (CompteWindows, Nom, Prenom, Abrege, Civilite, CodeGreffe, IdService, Desactive, EstAmitel, EstAdministrateur)
            SELECT v.Compte, 'PORTE', 'Banc', v.Abrege, 'M.', @g, s.Id, 0, 0, 0
            FROM (VALUES ('banc.porteja', 'BPA'), ('banc.portejb', 'BPB')) v (Compte, Abrege) CROSS JOIN soc.Service s;
            INSERT INTO soc.CompteRole (IdCompte, Role) SELECT Id, 'BANC_PJ' FROM soc.Compte;
            """, ("@g", Greffe));
        var serveurBancs = new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs());
        var authentification = new SqlConnectionStringBuilder(serveurBancs.ConnectionString);
        authentification.Remove("Data Source");
        await Executer(commune.Connexion,
            "INSERT INTO soc.Greffe (CodeGreffe, Nom, Serveur, BaseV2, BaseV3, EstBeta, EstOutreMer, Fuseau, ModifiePar, ModifieLe) " +
            "VALUES (@c, N'Greffe du banc', @s, 'RIG_BANC_9001', @v3, 0, 0, 'Romance Standard Time', 'banc', SYSDATETIME());",
            ("@c", Greffe), ("@s", serveurBancs.DataSource), ("@v3", v3.Nom));

        // La cle de service : 32 octets au hasard, en base 64, comme l'exploitation la tire. Jamais ecrite a l'ecran.
        var cle = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        var autreCle = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        var serveur = await DemarrerAsync(commune.Connexion, authentification.ConnectionString, cle);
        var sansCle = await DemarrerAsync(commune.Connexion, authentification.ConnectionString, null);
        var adresse = serveur.Urls.First();
        using var http = new HttpClient(new SocketsHttpHandler { UseProxy = false }) { BaseAddress = new Uri(adresse), Timeout = TimeSpan.FromSeconds(60) };
        using var httpSansCle = new HttpClient(new SocketsHttpHandler { UseProxy = false }) { BaseAddress = new Uri(sansCle.Urls.First()), Timeout = TimeSpan.FromSeconds(60) };
        AbonnementJarvitel? abonnement = null;
        try
        {
            async Task<(int Code, string Texte)> Appel(HttpClient client, HttpMethod verbe, string route, string? avecCle = null, string? compte = null,
                                                       string? corps = null)
            {
                using var requete = new HttpRequestMessage(verbe, route.TrimStart('/'));
                if (avecCle is not null) requete.Headers.Add(RoutesBoiteJarvitel.EnTeteCle, avecCle);
                if (compte is not null) requete.Headers.Add(RoutesIdentite.EnTeteCompte, compte);
                if (corps is not null) requete.Content = new StringContent(corps, Encoding.UTF8, "application/json");
                using var reponse = await client.SendAsync(requete);
                return ((int)reponse.StatusCode, await reponse.Content.ReadAsStringAsync());
            }
            static string Motif(string texte)
            {
                try { using var d = JsonDocument.Parse(texte); return d.RootElement.TryGetProperty("motif", out var m) ? m.GetString() ?? "" : ""; }
                catch (JsonException) { return ""; }
            }

            // Un echange ouvert par l'agent (route de l'agent, session donnee), son fil pose par le relais (cle).
            async Task<long> Echange(string compte, string session, string fil)
            {
                var (code, texte) = await Appel(http, HttpMethod.Post, RoutesBoiteJarvitel.MessagesPour(Greffe), compte: compte,
                                                corps: JsonSerializer.Serialize(new DepotJarvitel(null, session, "Message du banc."), Json));
                var recu = code == 200 ? JsonSerializer.Deserialize<DepotJarvitelRecu>(texte, Json) : null;
                var (codeFil, _) = await Appel(http, HttpMethod.Put, RoutesBoiteJarvitel.RelaisFilPour(recu?.Echange ?? 0), cle,
                                               corps: JsonSerializer.Serialize(new FilDuRelais(fil), Json));
                Exiger(code == 200 && codeFil == 204, $"échange {fil} ouvert par {compte} (session {session}) et son fil posé par le relais ({code}, {codeFil})");
                return recu?.Echange ?? 0;
            }

            // 3. L'APPLICATION DE A : le coeur de ses mains, et son abonnement sortant au serveur.
            var changements = 0;
            var porte = PorteJarvitel.Ouvrir(new OptionsPorteJarvitel { Assemblages = [app, typeof(OutilsDuBanc).Assembly], Delai = TimeSpan.FromSeconds(1.5) });
            porte.Changement += () => Interlocked.Increment(ref changements);
            // Les ecritures FAITES, telles que la fenetre les dit a ses pages pour que l'ecran ouvert se relise (lot 8).
            var ecrites = new List<string>();
            porte.Ecrit += outil => { lock (ecrites) ecrites.Add(outil); };
            ClientServeur clientA;
            Environment.SetEnvironmentVariable(ClientServeur.VariableCompte, A);
            try { clientA = new ClientServeur(new Uri(adresse)); }
            finally { Environment.SetEnvironmentVariable(ClientServeur.VariableCompte, null); }
            var session = ChatJarvitel.Session;
            Exiger(!ChatJarvitel.AvecSesMains, "avant l'abonnement, Jarvitel n'a pas ses mains (ChatJarvitel.AvecSesMains faux)");
            abonnement = AbonnementJarvitel.Demarrer(porte, clientA, Greffe);
            var chrono = Stopwatch.StartNew();
            while (!ChatJarvitel.AvecSesMains && chrono.Elapsed < TimeSpan.FromSeconds(10)) await Task.Delay(50);
            Exiger(ChatJarvitel.AvecSesMains && chrono.Elapsed < TimeSpan.FromSeconds(5),
                   $"abonnée au serveur, l'application a ses mains en {chrono.ElapsedMilliseconds} ms (sans attendre une attente longue)");

            await Echange(A, session, "conv-42");
            await Echange(A, session, "conv-43");
            await Echange(A, session, "conv-7");
            await Echange(B, session, "conv-70");                 // un AUTRE agent, sous la MEME session
            await Echange(A, "banc-autre-session", "conv-71");     // A, une autre session de l'application
            await Echange(A, "banc-manuel", "conv-72");            // A, une application jouee a la main par le banc

            var rig = Path.Combine(racineDepot, "Outils", "Jarvitel", "rig.mjs");
            var sorties = new List<string>();
            async Task<(int Code, string Sortie, string Erreur)> Rig(Tour tour, params string[] arguments)
            {
                var r = await Node(rig, tour, adresse, cle, arguments);
                lock (sorties) sorties.Add(r.Sortie + r.Erreur);
                return r;
            }
            var run42 = new Tour(Run: "conv-42");

            // 4. LA CLE D'ABORD : sans elle, ou fausse, 401 sur les quatre routes ; serveur sans cle, 503 ; la meme avec la cle : admise.
            (HttpMethod, string)[] routes =
            [
                (HttpMethod.Get, RoutesMainsJarvitel.OutilsPour("conv-42")), (HttpMethod.Post, RoutesMainsJarvitel.LirePour("conv-42", "contexte")),
                (HttpMethod.Post, RoutesMainsJarvitel.AgirPour("conv-42", "banc-ecrire")), (HttpMethod.Get, RoutesMainsJarvitel.DemandePour("conv-42", "x")),
            ];
            var refus = new List<int>();
            foreach (var (verbe, route) in routes)
            {
                refus.Add((await Appel(http, verbe, route, corps: verbe == HttpMethod.Post ? """{"valeur":"sans cle"}""" : null)).Code);
                refus.Add((await Appel(http, verbe, route, autreCle, corps: verbe == HttpMethod.Post ? """{"valeur":"sans cle"}""" : null)).Code);
                refus.Add((await Appel(httpSansCle, verbe, route, cle)).Code);
            }
            Exiger(refus.SequenceEqual(Enumerable.Range(0, 4).SelectMany(_ => new[] { 401, 401, 503 })) && OutilsDuBanc.Preparations == 0,
                   $"sans clé ou avec une autre : 401 sur outils, lire, agir et demande ; serveur sans clé : 503 ; rien n'est préparé ([{string.Join(", ", refus)}])");
            var (codeAdmis, outilsAdmis) = await Appel(http, HttpMethod.Get, RoutesMainsJarvitel.OutilsPour("conv-42"), cle);
            Exiger(codeAdmis == 200 && outilsAdmis.Contains("\"banc-ecrire\""), $"le jumeau : la même route avec la clé est admise et rend le catalogue ({codeAdmis})");
            var sansVariable = await Node(rig, run42, adresse, null, "outils");
            var fausse = await Node(rig, run42, adresse, autreCle, "outils");
            var fermees = await Node(rig, run42, sansCle.Urls.First(), cle, "outils");
            Exiger((sansVariable.Code, fausse.Code, fermees.Code) == (3, 3, 3) && sansVariable.Sortie.Contains("RIGV3_JARVITEL_CLE manque")
                   && fausse.Sortie.Contains("Clé refusée") && fermees.Sortie.Contains("fermees"),
                   $"rig.mjs sans RIGV3_JARVITEL_CLE, avec une autre clé, ou devant un serveur sans clé : code 3, dit ({sansVariable.Code}, {fausse.Code}, {fermees.Code})");
            foreach (var r in new[] { sansVariable, fausse, fermees }) lock (sorties) sorties.Add(r.Sortie + r.Erreur);

            // 5. Le catalogue par rig.mjs.
            var r1 = await Rig(run42, "outils");
            Exiger(r1.Code == 0 && r1.Sortie.Contains("\"ouvrir-ecran\"") && r1.Sortie.Contains("\"banc-ecrire\"") && r1.Sortie.Contains("\"echange\": \"conv-42\""),
                   $"rig.mjs outils : code 0, le catalogue de l'application de l'échange conv-42 (code {r1.Code})");

            // 6. Outil inconnu, parametres refuses, mauvais usage.
            var inconnu = await Rig(run42, "lire", "supprimer-tout");
            var inconnuAgir = await Rig(run42, "agir", "supprimer-tout");
            Exiger((inconnu.Code, inconnuAgir.Code) == (4, 4) && inconnu.Sortie.Contains("outil-inconnu"),
                   $"un outil inconnu est refusé, lire et agir : code 4 ({inconnu.Code}, {inconnuAgir.Code})");
            var cleInconnue = await Rig(run42, "lire", "ecrans", """{"metierr":"RCS"}""");
            var manquant = await Rig(run42, "lire", "ouvrir-ecran", "{}");
            var illisibleClient = await Rig(run42, "lire", "ecrans", "{pas du json");
            var (codeIllisible, illisible) = await Appel(http, HttpMethod.Post, RoutesMainsJarvitel.LirePour("conv-42", "ecrans"), cle, corps: "{pas du json");
            Exiger((cleInconnue.Code, manquant.Code, illisibleClient.Code) == (1, 1, 1) && codeIllisible == 400 && Motif(illisible) == "parametres"
                   && cleInconnue.Sortie.Contains("\"parametres\""),
                   $"une clé inconnue, un paramètre obligatoire absent ou un JSON illisible sont refusés : code 1 ; illisible jusqu'à l'application : 400 « parametres » "
                   + $"({cleInconnue.Code}, {manquant.Code}, {illisibleClient.Code}, {codeIllisible})");
            var preparations = OutilsDuBanc.Preparations;
            var ecritureParLire = await Rig(run42, "lire", "banc-ecrire", """{"valeur":"X"}""");
            var lectureParAgir = await Rig(run42, "agir", "contexte");
            Exiger((ecritureParLire.Code, lectureParAgir.Code) == (1, 1) && ecritureParLire.Sortie.Contains("mauvais-usage")
                   && OutilsDuBanc.Preparations == preparations && OutilsDuBanc.Executions == 0,
                   "un outil d'écriture ne passe pas par « lire » (rien n'est préparé), une lecture ne passe pas par « agir » : code 1");

            // 7. Les lectures rendent des donnees.
            var contexte = await Rig(run42, "lire", "contexte");
            var c = JsonDocument.Parse(contexte.Sortie).RootElement.GetProperty("resultat");
            Exiger(contexte.Code == 0 && c.GetProperty("date").GetString() == DateTime.Now.ToString("yyyy-MM-dd")
                   && c.GetProperty("application").GetInt32() == Environment.ProcessId && c.GetProperty("mode").GetString() == "demonstration"
                   && c.GetProperty("jour").GetString()!.Length > 10,
                   $"contexte : date du jour, l'application de l'échange (ce pid), mode ({c})");
            var ecrans = await Rig(run42, "lire", "ecrans", """{"metier":"RCS"}""");
            var rcs = JsonDocument.Parse(ecrans.Sortie).RootElement.GetProperty("resultat").EnumerateArray().ToList();
            var codesRcs = rcs.Select(e => e.GetProperty("code").GetString()).ToHashSet();
            var commandes = rcs.FirstOrDefault(e => e.GetProperty("code").GetString() == "PROC_COMMANDES_WEB");
            Exiger(ecrans.Code == 0 && commandes.ValueKind == JsonValueKind.Object && commandes.GetProperty("construit").GetBoolean()
                   && commandes.GetProperty("metiers").EnumerateArray().Any(m => m.GetString() == "RCS") && !codesRcs.Contains("PROC_AUDIENCE"),
                   $"ecrans RCS : {rcs.Count} écrans, dont Commandes web (construit), sans les audiences du judiciaire");
            // Le document de formation est genere des memes sources : chaque ecran du tableau RCS est rendu par l'outil.
            var doc = File.ReadAllText(Path.Combine(racineDepot, "docs", "formation", "ecrans-par-metier.md"));
            var sectionRcs = doc[doc.IndexOf("## RCS", StringComparison.Ordinal)..doc.IndexOf("## Judiciaire", StringComparison.Ordinal)];
            var codesDoc = Regex.Matches(sectionRcs, @"`([A-Z_]+)`").Select(m => m.Groups[1].Value).ToList();
            var absentsDoc = codesDoc.Where(x => !codesRcs.Contains(x)).ToList();
            Exiger(codesDoc.Count > 10 && absentsDoc.Count == 0,
                   $"les {codesDoc.Count} écrans RCS de docs/formation/ecrans-par-metier.md sont rendus par « ecrans » ({string.Join(", ", absentsDoc)})");
            var tous = await Rig(run42, "lire", "ecrans");
            var metierInconnu = await Rig(run42, "lire", "ecrans", """{"metier":"Cuisine"}""");
            Exiger(JsonDocument.Parse(tous.Sortie).RootElement.GetProperty("resultat").GetArrayLength() > rcs.Count && metierInconnu.Code == 6
                   && metierInconnu.Sortie.Contains("Métier inconnu"),
                   $"ecrans sans filtre rend plus ; un métier inconnu est une erreur de l'outil, dite : code 6 ({metierInconnu.Code})");
            var ecranInconnu = await Rig(run42, "lire", "ouvrir-ecran", """{"code":"PROC_NIMPORTE"}""");
            var sansFenetre = await Rig(run42, "lire", "ouvrir-ecran", """{"code":"PROC_COMMANDES_WEB"}""");
            Exiger((ecranInconnu.Code, sansFenetre.Code) == (6, 6) && ecranInconnu.Sortie.Contains("Écran inconnu") && sansFenetre.Sortie.Contains("Aucune fenêtre"),
                   "ouvrir-ecran : un code inconnu ou l'absence de fenêtre sont dits (code 6), rien n'est ouvert");

            // 8. ECRITURE : rien avant Decider(true). La commande attend l'agent ; la carte se tranche comme la barre.
            var changementsAvant = changements;
            var agirA = Rig(run42, "agir", "banc-ecrire", """{"valeur":"A"}""");
            var dA = await AttendreDemande();
            Exiger(dA is { Outil: "banc-ecrire", Resume: "Écrire « A »", Lignes.Length: 2 } && dA.Expire > dA.Depuis,
                   "rig.mjs agir : la demande attend l'agent (PorteJarvitel.EnAttente : outil, résumé, lignes, échéance)");
            var message = porte.MessagePage();
            Exiger(changements > changementsAvant && message.Contains("\"evenement\":\"jarvitel-demandes\"") && dA is not null && message.Contains(dA.Id)
                   && !message.Contains(cle, StringComparison.Ordinal),
                   "la porte prévient la page (événement jarvitel-demandes, sans la clé)");
            await Task.Delay(400);
            Exiger(OutilsDuBanc.Executions == 0 && !agirA.IsCompleted, "préparée et en attente : rien n'est exécuté, la commande attend");
            // Aucune route ne decide a la place de l'agent, meme avec la cle.
            var idA = dA?.Id ?? "x";
            var tentatives = new[]
            {
                (await Appel(http, HttpMethod.Post, RoutesMainsJarvitel.DemandePour("conv-42", idA), cle, corps: """{"accepte":true}""")).Code,
                (await Appel(http, HttpMethod.Post, $"/jarvitel/mains/conv-42/decider/{idA}", cle, corps: """{"accepte":true}""")).Code,
                (await Appel(http, HttpMethod.Get, RoutesMainsJarvitel.DemandePour("conv-42", idA) + "/confirmer", cle)).Code,
                (await Appel(http, HttpMethod.Post, RoutesMainsJarvitel.LirePour("conv-42", "decider"), cle, corps: $$"""{"id":"{{idA}}","accepte":true}""")).Code,
                (await porte.TraiterAsync("decider", idA, """{"accepte":true}""", "conv-42")).Code,
            };
            await Task.Delay(200);
            Exiger(tentatives.All(t => t is 404 or 405) && OutilsDuBanc.Executions == 0,
                   $"aucune route ni commande ne confirme à la place de l'agent : rien n'est exécuté ([{string.Join(", ", tentatives)}])");
            Exiger(PorteJarvitel.Decider(idA, true), "Decider(id, true) : la demande attendait");
            var rA = await agirA;
            Exiger(rA.Code == 0 && rA.Sortie.Contains("\"execute\"") && rA.Sortie.Contains("\"ecrit\": \"A\"") && OutilsDuBanc.Executions == 1,
                   $"rig.mjs agir confirmé : code 0, exécuté une fois, son résultat rendu (code {rA.Code})");
            Exiger(!PorteJarvitel.Decider(idA, true) && OutilsDuBanc.Executions == 1, "une demande déjà exécutée ne se rejoue pas");

            // 9. Refus : rien n'est ecrit.
            var agirB = Rig(run42, "agir", "banc-ecrire", """{"valeur":"B"}""");
            var dB = await AttendreDemande();
            Exiger(dB is not null && PorteJarvitel.Decider(dB.Id, false), "Decider(id, false) : la demande attendait");
            var rB = await agirB;
            Exiger(rB.Code == 5 && rB.Sortie.Contains("refusé par l'agent") && OutilsDuBanc.Executions == 1
                   && !PorteJarvitel.Decider(dB?.Id ?? "", true) && OutilsDuBanc.Executions == 1 && PorteJarvitel.EnAttente().Length == 0,
                   $"refusée : code 5, « refusé par l'agent », rien n'est exécuté, un Confirmer tardif ne la relance pas (code {rB.Code})");

            // 10. Delai depasse (1,5 s dans le banc, 10 min dans l'application) : rien n'est ecrit.
            var rC = await Rig(run42, "agir", "banc-ecrire", """{"valeur":"C"}""");
            Exiger(rC.Code == 5 && rC.Sortie.Contains("refusé par l'agent : aucune réponse en 1,5 s") && OutilsDuBanc.Executions == 1,
                   $"sans réponse dans le délai : code 5, refusée, rien n'est exécuté (code {rC.Code})");
            Exiger(PorteJarvitel.DelaiDeDecision == TimeSpan.FromMinutes(10) && new OptionsPorteJarvitel().Delai == TimeSpan.FromMinutes(10),
                   "le délai de l'application est de 10 minutes");

            // 11. Rien a ecrire, preparation refusee, execution en echec.
            var rien = await Rig(run42, "agir", "banc-ecrire", """{"valeur":""}""");
            Exiger(rien.Code == 0 && rien.Sortie.Contains("\"rien-a-ecrire\"") && PorteJarvitel.EnAttente().Length == 0,
                   "un plan sans ligne : rien à écrire, rien n'est demandé à l'agent");
            var controle = await Rig(run42, "agir", "banc-ecrire", """{"valeur":"!"}""");
            Exiger(controle.Code == 6 && controle.Sortie.Contains("contrôle refusé") && PorteJarvitel.EnAttente().Length == 0 && OutilsDuBanc.Executions == 1,
                   "une préparation refusée par ses contrôles : erreur de l'outil (code 6), aucune demande");
            var agirPanne = Rig(run42, "agir", "banc-ecrire", """{"valeur":"panne"}""");
            if (await AttendreDemande() is { } dPanne) PorteJarvitel.Decider(dPanne.Id, true);
            var rPanne = await agirPanne;
            Exiger(rPanne.Code == 6 && rPanne.Sortie.Contains("la base a refusé l'écriture"), $"une exécution en échec est dite : code 6 (code {rPanne.Code})");
            string[] ditesAuxPages;
            lock (ecrites) ditesAuxPages = [.. ecrites];
            Exiger(ditesAuxPages.SequenceEqual(["banc-ecrire"])
                   && PorteJarvitel.MessageEcriture("banc-ecrire") == """{"evenement":"jarvitel-ecriture","valeur":"banc-ecrire"}""",
                   $"« écriture faite » (Ecrit, « jarvitel-ecriture » aux pages) : une fois pour l'exécution confirmée, jamais pour un refus, une "
                   + $"expiration, une préparation refusée ni une exécution en échec ([{string.Join(", ", ditesAuxPages)}])");

            // 12. TRACE : le fil de l'echange vise est celui des appels au serveur de la preparation et de l'execution, rien au-dela.
            OutilsDuBanc.FilPreparation = OutilsDuBanc.FilExecution = null;
            var agirT = Rig(run42, "agir", "banc-ecrire", """{"valeur":"T"}""");
            if (await AttendreDemande() is { } dT) PorteJarvitel.Decider(dT.Id, true);
            var rT = await agirT;
            Exiger(rT.Code == 0 && OutilsDuBanc.FilPreparation == "conv-42" && OutilsDuBanc.FilExecution == "conv-42" && ClientServeur.FilJarvitel is null,
                   $"rig.mjs agir dans le run conv-42 : préparation et exécution au nom de ce fil, rien au-delà "
                   + $"(code {rT.Code}, {OutilsDuBanc.FilPreparation ?? "null"}, {OutilsDuBanc.FilExecution ?? "null"}, {ClientServeur.FilJarvitel ?? "null"})");
            // L'environnement d'un TOUR DE CHAT (objection du juge final, lot 8, 19/12/2026) : Autowin n'y pose QUE AUTOWIN_FIL_DU_CHAT
            // (D:\AutoWinOS\src\main\providers\claude.ts, codex.ts ; agy.ts efface meme AUTOWIN_CONVERSATION_ID). C'est la ou Jarvitel
            // repond a l'agent : la commande vise CET echange et l'ecriture y est marquee.
            OutilsDuBanc.FilPreparation = OutilsDuBanc.FilExecution = null;
            var dansLeChat = Rig(new Tour(Chat: "conv-43"), "agir", "banc-ecrire", """{"valeur":"C"}""");
            if (await AttendreDemande() is { } dChat) PorteJarvitel.Decider(dChat.Id, true);
            var rChat = await dansLeChat;
            Exiger(rChat.Code == 0 && rChat.Sortie.Contains("\"echange\": \"conv-43\"") && OutilsDuBanc.FilPreparation == "conv-43" && OutilsDuBanc.FilExecution == "conv-43",
                   $"rig.mjs agir dans un tour de chat (AUTOWIN_FIL_DU_CHAT seul) : l'échange conv-43, préparation et exécution à son nom "
                   + $"(code {rChat.Code}, {OutilsDuBanc.FilPreparation ?? "null"}, {OutilsDuBanc.FilExecution ?? "null"})");
            string Vu((int Code, string Sortie, string Erreur) r)
                => r.Code == 0 ? JsonDocument.Parse(r.Sortie).RootElement.GetProperty("resultat").GetString() ?? "" : $"code {r.Code}";
            // L'ordre de lecture du fil, celui de filDeLAgent (D:\AutoWinOS\scripts\bureau-cache-registre.mjs) : --fil, sinon le fil du run,
            // sinon celui du chat ; le premier LISIBLE (« conv-N ») l'emporte, un illisible ne masque pas le suivant ; sans aucun, rien ne part.
            var vus = new[]
            {
                Vu(await Rig(new Tour(Run: "conv-42"), "lire", "banc-fil")),
                Vu(await Rig(new Tour(Run: "conv-42"), "lire", "banc-fil", "--fil", "conv-7")),
                Vu(await Rig(new Tour(Run: "run-abc"), "lire", "banc-fil")),
                Vu(await Rig(new Tour(), "lire", "banc-fil")),
                Vu(await Rig(new Tour(), "lire", "banc-fil", "--fil", "pas-un-fil")),
                Vu(await Rig(new Tour(Chat: "conv-43"), "lire", "banc-fil")),
                Vu(await Rig(new Tour(Chat: "conv-43"), "lire", "banc-fil", "--fil", "conv-7")),
                Vu(await Rig(new Tour(Run: "conv-42", Chat: "conv-43"), "lire", "banc-fil")),
                Vu(await Rig(new Tour(Run: "run-abc", Chat: "conv-43"), "lire", "banc-fil")),
                Vu(await Rig(new Tour(Chat: "chat-abc"), "lire", "banc-fil")),
                JsonDocument.Parse((await porte.TraiterAsync(CommandesMainsJarvitel.Lire, "banc-fil", "{}", null)).Corps).RootElement.GetProperty("resultat").GetString() ?? "",
            };
            Exiger(vus.SequenceEqual(["conv-42", "conv-7", "code 1", "code 1", "code 1", "conv-43", "conv-7", "conv-42", "conv-43", "code 1", "aucun"]),
                   $"le fil visé : --fil, sinon celui du run, sinon celui du chat, le premier lisible ; sans fil lisible, code 1 et rien ne part ; "
                   + $"hors de rig.mjs, aucun ([{string.Join(", ", vus)}])");
            var sansFil = await Rig(new Tour(), "outils");
            var app_ = await Rig(run42, "outils", "--app", "1234");
            Exiger(sansFil.Code == 1 && sansFil.Sortie.Contains("Aucun échange visé") && app_.Code == 1 && app_.Sortie.Contains("--app n'existe plus"),
                   $"hors d'un tour sans --fil : code 1, « Aucun échange visé » ; --app n'existe plus : code 1 ({sansFil.Code}, {app_.Code})");

            // 13. « attendre » reprend l'attente d'une demande de l'echange ; un autre echange ne la voit pas.
            var agirR = Rig(run42, "agir", "banc-ecrire", """{"valeur":"R"}""");
            var dR = await AttendreDemande();
            var reprise = Rig(run42, "attendre", dR?.Id ?? "x");
            var dAilleurs = await Rig(new Tour(Chat: "conv-43"), "attendre", dR?.Id ?? "x");
            await Task.Delay(300);
            if (dR is not null) PorteJarvitel.Decider(dR.Id, true);
            var (rR, rReprise) = (await agirR, await reprise);
            Exiger(rR.Code == 0 && rReprise.Code == 0 && rReprise.Sortie.Contains("\"ecrit\": \"R\"") && dAilleurs.Code == 1 && dAilleurs.Sortie.Contains("demande-inconnue"),
                   $"rig.mjs attendre <id> rend l'écriture confirmée (code 0) ; depuis un autre échange, la demande n'existe pas (code 1) "
                   + $"({rR.Code}, {rReprise.Code}, {dAilleurs.Code})");

            // 14. L'APPLICATION DE L'ECHANGE, ET ELLE SEULE.
            var lectures = OutilsDuBanc.Lectures;
            var autreAgent = await Rig(new Tour(Run: "conv-70"), "lire", "banc-fil");
            var autreSession = await Rig(new Tour(Run: "conv-71"), "lire", "banc-fil");
            Exiger(autreAgent.Code == 2 && autreAgent.Sortie.Contains("application-fermee") && autreAgent.Sortie.Contains("banc.portejb")
                   && OutilsDuBanc.Lectures == lectures,
                   $"l'échange d'un AUTRE agent, ouvert sous la même session, ne joint jamais cette application : code 2, aucun outil joué (code {autreAgent.Code})");
            Exiger(autreSession.Code == 2 && autreSession.Sortie.Contains("application-fermee") && OutilsDuBanc.Lectures == lectures,
                   $"un échange de A ouvert par une autre session de l'application ne la joint pas non plus : code 2 (code {autreSession.Code})");
            var jumeau = await Rig(run42, "lire", "banc-fil");
            Exiger(Vu(jumeau) == "conv-42" && OutilsDuBanc.Lectures == lectures + 1, "le jumeau : l'échange de A sous sa session la joint (code 0, une lecture)");
            // Un autre agent abonne sous la meme session ne recoit pas les appels de A.
            var priseB = Appel(http, HttpMethod.Get, RoutesMainsJarvitel.AppelsPour(Greffe, session, 4), compte: B);
            await Task.Delay(300);
            var pendantB = await Rig(run42, "lire", "banc-fil");
            var (codePriseB, prisB) = await priseB;
            Exiger(codePriseB == 200 && prisB == "[]" && Vu(pendantB) == "conv-42",
                   $"un autre agent abonné sous la même session ne reçoit rien ; l'appel de A va à l'application de A ({codePriseB}, {prisB}, {Vu(pendantB)})");
            var inconnuFil = await Rig(new Tour(Run: "conv-999"), "outils");
            var muet = await Node(rig, run42, "http://127.0.0.1:1", cle, "outils");
            Exiger(inconnuFil.Code == 2 && inconnuFil.Sortie.Contains("echange-inconnu") && muet.Code == 2 && muet.Sortie.Contains("ne répond pas"),
                   $"un fil sans échange, ou un serveur injoignable : code 2 ({inconnuFil.Code}, {muet.Code})");

            // 15. Une application jouee a la main (A, session « banc-manuel ») : le resultat n'est accepte que d'elle ; muette, « delai ».
            var (codeAbonne, _) = await Appel(http, HttpMethod.Get, RoutesMainsJarvitel.AppelsPour(Greffe, "banc-manuel", 0), compte: A);
            var lu72 = Rig(new Tour(Run: "conv-72"), "lire", "contexte");
            var (codePris, pris) = await Appel(http, HttpMethod.Get, RoutesMainsJarvitel.AppelsPour(Greffe, "banc-manuel", 10), compte: A);
            var appel = codePris == 200 ? JsonSerializer.Deserialize<AppelMainsJarvitel[]>(pris, Json) : null;
            Exiger(codeAbonne == 200 && appel is [{ Commande: "lire", Nom: "contexte", Fil: "conv-72", Parametres: "{}" }],
                   $"l'appel de conv-72 est remis à l'application de cet échange, telle quelle ({codePris}, {pris})");
            var id = appel is [var a0] ? a0.Appel : "x";
            string Resultat(string s, string corps) => JsonSerializer.Serialize(new ResultatMainsJarvitel(s, 200, corps), Json);
            var parB = (await Appel(http, HttpMethod.Post, RoutesMainsJarvitel.ResultatPour(Greffe, id), compte: B, corps: Resultat("banc-manuel", """{"resultat":"faux de B"}"""))).Code;
            var parAutre = (await Appel(http, HttpMethod.Post, RoutesMainsJarvitel.ResultatPour(Greffe, id), compte: A, corps: Resultat(session, """{"resultat":"faux d'une autre session"}"""))).Code;
            var (parLaBonne, recu) = await Appel(http, HttpMethod.Post, RoutesMainsJarvitel.ResultatPour(Greffe, id), compte: A, corps: Resultat("banc-manuel", """{"outil":"contexte","resultat":"rendu par le banc"}"""));
            var r72 = await lu72;
            Exiger((parB, parAutre, parLaBonne) == (404, 404, 200) && recu.Contains("\"attendu\":true") && r72.Code == 0 && r72.Sortie.Contains("rendu par le banc")
                   && !r72.Sortie.Contains("faux"),
                   $"un résultat d'un autre agent ou d'une autre session est refusé (404) ; celui de l'application qui a reçu l'appel arrive à rig.mjs "
                   + $"({parB}, {parAutre}, {parLaBonne}, code {r72.Code})");
            chrono.Restart();
            var muet72 = Rig(new Tour(Run: "conv-72"), "lire", "contexte");
            var (_, prisMuet) = await Appel(http, HttpMethod.Get, RoutesMainsJarvitel.AppelsPour(Greffe, "banc-manuel", 10), compte: A);
            var rMuet = await muet72;
            Exiger(prisMuet.Contains("\"contexte\"") && rMuet.Code == 2 && rMuet.Sortie.Contains("\"delai\"") && chrono.Elapsed >= TimeSpan.FromSeconds(DelaiServeurS - 1)
                   && chrono.Elapsed < TimeSpan.FromSeconds(DelaiServeurS + 10),
                   $"une application qui prend l'appel sans le rendre : « delai » au bout du délai du serveur ({DelaiServeurS} s), code 2 "
                   + $"(code {rMuet.Code}, {chrono.Elapsed.TotalSeconds:0.0} s)");
            var (codeFin, _) = await Appel(http, HttpMethod.Post, RoutesMainsJarvitel.FinPour(Greffe), compte: A, corps: JsonSerializer.Serialize(new FinMainsJarvitel("banc-manuel"), Json));
            chrono.Restart();
            var apresFin = await Rig(new Tour(Run: "conv-72"), "outils");
            Exiger(codeFin == 200 && apresFin.Code == 2 && apresFin.Sortie.Contains("application-fermee") && chrono.Elapsed < TimeSpan.FromSeconds(3),
                   $"l'application dit sa fermeture : l'appel suivant échoue aussitôt, « fermée », code 2 ({apresFin.Code}, {chrono.ElapsedMilliseconds} ms)");

            // 16. FERMETURE de l'application de A : la commande en attente sort « fermée », la demande est refusee, rien n'est ecrit.
            var executeesAvantFermeture = OutilsDuBanc.Executions;
            var agirF = Rig(run42, "agir", "banc-ecrire", """{"valeur":"F"}""");
            var dF = await AttendreDemande();
            await abonnement.DisposeAsync();
            abonnement = null;
            var rF = await agirF;
            await porte.DisposeAsync();
            Exiger(!ChatJarvitel.AvecSesMains && rF.Code == 2 && rF.Sortie.Contains("application-fermee") && PorteJarvitel.Ouverte is null
                   && !PorteJarvitel.Decider(dF?.Id ?? "", true) && OutilsDuBanc.Executions == executeesAvantFermeture,
                   $"fermée : plus de mains, la commande en attente sort « fermée » (code {rF.Code}), la demande n'est plus exécutable");
            var apres = await Rig(run42, "outils");
            Exiger(apres.Code == 2 && apres.Sortie.Contains("application-fermee"), $"rig.mjs après fermeture : application fermée, code 2 (code {apres.Code})");

            // 17. La cle ne sort jamais.
            string[] toutes;
            lock (sorties) toutes = [.. sorties];
            Exiger(toutes.Length > 40 && toutes.All(s => !s.Contains(cle, StringComparison.Ordinal) && !s.Contains(autreCle, StringComparison.Ordinal)),
                   $"rig.mjs n'écrit jamais la clé, ni sur stdout ni sur stderr ({toutes.Length} sorties lues)");
        }
        finally
        {
            if (abonnement is not null) await abonnement.DisposeAsync();
            await serveur.StopAsync();
            await sansCle.StopAsync();
            await serveur.DisposeAsync();
            await sansCle.DisposeAsync();
        }
    }

    private static async Task<WebApplication> DemarrerAsync(string commune, string authentification, string? cle)
    {
        var app = ServeurRig.Construire(["--environment", "Development", "--urls", "http://127.0.0.1:0"], s =>
        {
            s.Logging.SetMinimumLevel(LogLevel.Warning);
            s.Configuration[$"ConnectionStrings:{BaseRig.NomConnexion}"] = commune;
            s.Configuration[CatalogueGreffes.CleAuthentification] = authentification;
            // La cle du poste (variable Jarvitel__CleRelais) ne compte pas : le serveur sans cle n'en a vraiment pas.
            s.Configuration[CleRelaisJarvitel.Reglage] = cle ?? "";
            s.Configuration[RoutesMainsJarvitel.ReglageDelai] = DelaiServeurS.ToString(System.Globalization.CultureInfo.InvariantCulture);
        });
        await app.StartAsync();
        return app;
    }

    private static async Task Executer(string connexion, string sql, params (string Nom, object Valeur)[] p)
    {
        await using var cn = new SqlConnection(connexion);
        await cn.OpenAsync();
        await using var cmd = new SqlCommand(sql, cn);
        foreach (var (nom, valeur) in p) cmd.Parameters.AddWithValue(nom, valeur);
        await cmd.ExecuteNonQueryAsync();
    }

    /// <summary>La premiere demande en attente, des qu'elle apparait (20 s au plus).</summary>
    private static async Task<DemandeJarvitelVue?> AttendreDemande()
    {
        var chrono = Stopwatch.StartNew();
        while (chrono.Elapsed < TimeSpan.FromSeconds(20))
        {
            if (PorteJarvitel.EnAttente() is [var d, ..]) return d;
            await Task.Delay(50);
        }
        return null;
    }

    /// <summary>Ce qu'Autowin pose dans l'environnement de l'agent qui lance rig.mjs : le fil d'un RUN dans AUTOWIN_CONVERSATION_ID, celui
    /// d'un TOUR DE CHAT dans AUTOWIN_FIL_DU_CHAT seul. Null : la variable est absente.</summary>
    private sealed record Tour(string? Run = null, string? Chat = null);

    /// <summary>rig.mjs tel qu'Autowin le lance dans le tour <paramref name="tour"/>, devant le serveur <paramref name="serveur"/> avec la cle
    /// <paramref name="cle"/> (null : RIGV3_JARVITEL_CLE absente) : rien d'herite du banc.</summary>
    private static async Task<(int Code, string Sortie, string Erreur)> Node(string script, Tour tour, string serveur, string? cle, params string[] arguments)
    {
        var info = new ProcessStartInfo("node")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        info.ArgumentList.Add(script);
        foreach (var a in arguments) info.ArgumentList.Add(a);
        foreach (var (variable, valeur) in new[]
                 {
                     ("AUTOWIN_CONVERSATION_ID", tour.Run), ("AUTOWIN_FIL_DU_CHAT", tour.Chat),
                     ("RIGV3_SERVEUR", serveur), (RoutesBoiteJarvitel.VariableCle, cle),
                 })
        {
            if (valeur is null) info.Environment.Remove(variable);
            else info.Environment[variable] = valeur;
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
