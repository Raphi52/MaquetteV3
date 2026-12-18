using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using RigV3.Serveur.Socle.EcransMain;
using RigV3Desktop.Pont;

// ============================================================ 33. LES MAINS DE JARVITEL SUR LES ÉCRANS FAITS MAIN (lot 6 du plan « Jarvitel agit dans
// RIG », plan-a1f4ec4b, 18/12/2026). Sur la base jetable de ce banc et son serveur en mémoire, la VRAIE porte de Jarvitel (Pont/PorteJarvitel.cs,
// 127.0.0.1, jeton du fichier de porte) exécute les outils de l'APPLICATION (Pont/OutilsJarvitelEcransMain.cs), l'agent ouvert comme au lancement
// (SessionAgent.PreparerAsync) :
//   A. le catalogue porte chaque outil de l'inventaire, lecture ou écriture comme il le dit ; docs/jarvitel-mains.md nomme chaque écran et chaque outil ;
//   B. Arrivée du courrier : la lecture (mode serveur, lignes de la base, modes) ; un mode hors de la liste de l'écran refusé avant toute carte ; un
//      mode de la liste mais non utilisable en saisie refusé par le « Vérifier » du serveur, sans numéro consommé ; la carte préparée n'écrit rien ;
//      REFUSÉE, rien n'est écrit ; CONFIRMÉE, l'arrivée est écrite (numéro du jour, date saisie, journal) et relue ;
//   C. Réquisitions : la recherche ; le certificat de non-faillite d'un dossier radié ou en procédure collective refusé (contrôle de l'écran), son
//      jumeau accepté sur un dossier sans l'un ni l'autre, SIREN saisi avec ses espaces ; sans « Guichet », le refus du
//      serveur au « Vérifier » ; la carte ; REFUSÉE, rien ; CONFIRMÉE, la demande REQUI et ses COMMANDE écrites, relues comme l'écran ;
//   D. les autres lectures répondent en mode serveur ; Demandes : une demande pas en cours refusée avant la carte ;
//   E. sans serveur, la démonstration est dite telle : la lecture le dit, l'écriture refuse.
// Après ParcoursLot7.cs : ses tables d'écriture (COMMANDE, LIGNE_EDITION, compteurs ARRD et DMD, mode L7N hors saisie) servent ici.
// L'ENTRÉE QUI REND CHAQUE PARTIE ROUGE : un Préparer qui enverrait le geste sans « Vérifier » écrirait l'arrivée PTT avant la carte (B, « la carte
// n'écrit rien ») ; un Exécuter appelé sans le Confirmer écrirait au refus (B et C, « refus = rien ») ; un geste non relu laisserait « relu » vide (C).

/// <summary>Ce que Program.cs prête au banc de Jarvitel.</summary>
internal sealed record BancJarvitelMains(Action<bool, string> Verifier, string Connexion, ClientServeur Client, string Greffe, string Agent,
                                         string Racine, DateTime Jour)
{
    private void Exiger(bool ok, string quoi) => Verifier(ok, "Jarvitel, écrans faits main : " + quoi);

    private async Task<string> Valeur(string sql)
    {
        await using var cn = new SqlConnection(Connexion);
        await cn.OpenAsync();
        await using var cmd = new SqlCommand(sql, cn);
        return Convert.ToString(await cmd.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture) ?? "";
    }

    public async Task JouerAsync()
    {
        var ouverture = await SessionAgent.PreparerAsync(() => Client, ["/g" + Greffe], Greffe);
        Exiger(ouverture.Identite is { Admis: true } && SessionAgent.CodeGreffe == Greffe,
            $"l'agent est ouvert sur le greffe {Greffe}, comme au lancement de l'application ({SessionAgent.NomAgent}, {SessionAgent.CodeGreffe})");
        var dossierPorte = Path.Combine(Path.GetTempPath(), "ecrans-main-jarvitel-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dossierPorte);
        OutilsJarvitelEcransMain.Serveur = () => Client;
        var porte = PorteJarvitel.Ouvrir(new OptionsPorteJarvitel { Dossier = dossierPorte, Greffe = Greffe, Agent = Agent });
        try
        {
            await SurLaPorteAsync(porte);
        }
        finally
        {
            await porte.DisposeAsync();
            OutilsJarvitelEcransMain.Serveur = () => ClientServeur.Actif;
            await SessionAgent.PreparerAsync(() => null, [], null);
            try { Directory.Delete(dossierPorte, recursive: true); } catch (IOException) { }
        }
    }

    private async Task SurLaPorteAsync(PorteJarvitel porte)
    {
        using var fichier = JsonDocument.Parse(await File.ReadAllTextAsync(porte.Fichier));
        var jeton = fichier.RootElement.GetProperty("jeton").GetString()!;
        using var http = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{porte.Port}/"), Timeout = TimeSpan.FromSeconds(60) };
        async Task<(int Code, JsonElement Corps)> Appel(HttpMethod methode, string chemin, string? corps = null)
        {
            using var requete = new HttpRequestMessage(methode, chemin);
            requete.Headers.TryAddWithoutValidation("Authorization", $"Bearer {jeton}");
            if (corps is not null) requete.Content = new StringContent(corps, Encoding.UTF8, "application/json");
            using var reponse = await http.SendAsync(requete);
            var texte = await reponse.Content.ReadAsStringAsync();
            using var document = JsonDocument.Parse(texte.Length == 0 ? "null" : texte);
            return ((int)reponse.StatusCode, document.RootElement.Clone());
        }
        async Task<(int Code, JsonElement Resultat)> Lire(string outil, string corps = "{}")
        {
            var (code, c) = await Appel(HttpMethod.Post, "lire/" + outil, corps);
            return (code, c.ValueKind == JsonValueKind.Object && c.TryGetProperty("resultat", out var r) ? r : c);
        }
        Task<(int Code, JsonElement Corps)> Agir(string outil, string corps) => Appel(HttpMethod.Post, "agir/" + outil, corps);
        async Task<JsonElement> Fin(string id)
        {
            var chrono = Stopwatch.StartNew();
            JsonElement e;
            // Une demande inconnue (une carte qui n'a pas été montrée) rend son refus tel quel : l'Exiger qui suit le dit, sans planter le banc.
            while ((e = (await Appel(HttpMethod.Get, $"demande/{id}")).Corps) is { ValueKind: JsonValueKind.Object } o
                   && o.TryGetProperty("statut", out var statut) && statut.GetString() is "en-attente" or "en-cours"
                   && chrono.Elapsed < TimeSpan.FromSeconds(60))
                await Task.Delay(50);
            return e;
        }
        static string Texte(JsonElement e, string nom) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(nom, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";
        static string[] Liste(JsonElement e, string nom)
            => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(nom, out var v) && v.ValueKind == JsonValueKind.Array
                ? [.. v.EnumerateArray().Select(x => x.ValueKind == JsonValueKind.String ? x.GetString() ?? "" : x.ToString())] : [];
        static JsonElement[] Elements(JsonElement e, string nom)
            => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(nom, out var v) && v.ValueKind == JsonValueKind.Array ? [.. v.EnumerateArray()] : [];
        static JsonElement Objet(JsonElement e, string nom) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(nom, out var v) ? v : default;

        // ------------------------------------------------------------ A. LE CATALOGUE, L'INVENTAIRE ET LA DOCUMENTATION
        var catalogue = (await Appel(HttpMethod.Get, "outils")).Corps.GetProperty("outils").EnumerateArray()
            .ToDictionary(o => o.GetProperty("nom").GetString()!, o => o.GetProperty("ecriture").GetBoolean());
        var attendus = OutilsJarvitelEcransMain.Inventaire.SelectMany(e => e.OutilsLecture.Select(o => (o, false)).Concat(e.OutilsEcriture.Select(o => (o, true))))
                                                          .Append(("ecrans-main", false)).ToArray();
        var fautifs = attendus.Where(a => !catalogue.TryGetValue(a.Item1, out var ecrit) || ecrit != a.Item2).Select(a => a.Item1).ToArray();
        Exiger(fautifs.Length == 0 && attendus.Length == 24,
            $"catalogue : les {attendus.Length} outils de l'inventaire, lecture ou écriture comme il le dit (fautifs : {string.Join(", ", fautifs)})");
        var (codeInventaire, inventaire) = await Lire("ecrans-main");
        Exiger(codeInventaire == 200 && inventaire.GetArrayLength() == OutilsJarvitelEcransMain.Inventaire.Length,
            $"ecrans-main rend l'inventaire ({codeInventaire}, {inventaire.ValueKind})");
        var doc = await File.ReadAllTextAsync(Path.Combine(Racine, "docs", "jarvitel-mains.md"));
        var absents = OutilsJarvitelEcransMain.Inventaire.SelectMany(e => new[] { $"`{e.Code}`" }.Concat(e.OutilsLecture.Concat(e.OutilsEcriture).Select(o => $"`{o}`")))
                                                         .Where(m => !doc.Contains(m, StringComparison.Ordinal)).ToArray();
        Exiger(absents.Length == 0, $"docs/jarvitel-mains.md nomme chaque écran de l'inventaire et chaque outil (absents : {string.Join(", ", absents)})");

        // ------------------------------------------------------------ B. ARRIVÉE DU COURRIER
        Task<string> ArriveesEcrites() => Valeur("""
            SELECT CONCAT((SELECT COUNT(*) FROM v2.ARRIVEE), '|', (SELECT ISNULL(SUM(Chrono), 0) FROM num.Compteur WHERE Type = 'ARRD'), '|',
                          (SELECT COUNT(*) FROM soc.Journal))
            """);
        var arrivees0 = await ArriveesEcrites();
        var (codeA, lues) = await Lire("arrivee-lire", """{"max":2}""");
        var vueA = Objet(lues, "vue");
        var modes = Elements(lues, "modes").Select(m => Texte(m, "code")).ToArray();
        Exiger(codeA == 200 && Texte(vueA, "mode") == "serveur" && Elements(vueA, "lignes").Length == 2 && vueA.GetProperty("total").GetInt32() > 2
               && modes.Contains("PTT") && modes.Contains("L7N")
               && Texte(vueA, "resume").StartsWith($"Arrivée du courrier, base du greffe {Greffe} : ", StringComparison.Ordinal),
            $"arrivee-lire : la base du greffe, 2 lignes montrées sur {Objet(vueA, "total")}, les modes de la liste ({string.Join(",", modes)}) « {Texte(vueA, "resume")} »");

        var inconnu = await Agir("arrivee-enregistrer", """{"mode":"ZZZ"}""");
        Exiger(inconnu.Code == 500 && Texte(inconnu.Corps, "erreur").StartsWith("Mode d'arrivée inconnu « ZZZ » : l'écran propose ", StringComparison.Ordinal)
               && await ArriveesEcrites() == arrivees0 && PorteJarvitel.EnAttente().Length == 0,
            $"arrivee-enregistrer, mode hors de la liste de l'écran : refusé avant toute carte, rien d'écrit (« {Texte(inconnu.Corps, "erreur")} »)");
        var horsSaisie = await Agir("arrivee-enregistrer", """{"mode":"L7N"}""");
        Exiger(horsSaisie.Code == 500 && Texte(horsSaisie.Corps, "erreur").Contains("n'est pas dans la liste des modes utilisables en saisie", StringComparison.Ordinal)
               && await ArriveesEcrites() == arrivees0 && PorteJarvitel.EnAttente().Length == 0,
            $"arrivee-enregistrer, mode L7N non utilisable en saisie : refusé par le « Vérifier » du serveur, sans carte ni numéro consommé (« {Texte(horsSaisie.Corps, "erreur")} »)");

        var carteA = await Agir("arrivee-enregistrer", """{"mode":"PTT"}""");
        var lignesA = Liste(carteA.Corps, "lignes");
        Exiger(carteA.Code == 202 && lignesA.Length == 3 && lignesA[0].StartsWith("Une arrivée au mode « Poste » (PTT), datée de maintenant", StringComparison.Ordinal)
               && lignesA[2].StartsWith("Contrôles de RIG v2 vérifiés par le serveur, sans rien écrire", StringComparison.Ordinal)
               && Texte(carteA.Corps, "resume") == $"Enregistrer une arrivée au nom de {SessionAgent.NomAgent}",
            $"arrivee-enregistrer PTT : la carte (« {Texte(carteA.Corps, "resume")} » [{string.Join(" | ", lignesA)}])");
        Exiger(await ArriveesEcrites() == arrivees0, $"la carte préparée n'a rien écrit ni consommé de numéro ({await ArriveesEcrites()} = {arrivees0})");
        Exiger(PorteJarvitel.Decider(Texte(carteA.Corps, "id"), false), "l'agent refuse la carte de l'arrivée");
        var refusA = await Fin(Texte(carteA.Corps, "id"));
        Exiger(Texte(refusA, "statut") == "refuse" && await ArriveesEcrites() == arrivees0,
            $"refus de l'agent : aucune arrivée écrite, aucun numéro consommé ({Texte(refusA, "statut")}, {await ArriveesEcrites()})");

        var date = Jour.AddDays(-3);
        var confirmeeA = await Agir("arrivee-enregistrer", $$"""{"mode":"acc","date":"{{date:yyyy-MM-dd}}"}""");
        Exiger(confirmeeA.Code == 202 && Liste(confirmeeA.Corps, "lignes")[0] == $"Une arrivée au mode « Accueil » (ACC), datée du {date:dd/MM/yyyy}."
               && PorteJarvitel.Decider(Texte(confirmeeA.Corps, "id"), true),
            $"l'agent confirme l'arrivée en Accueil du {date:dd/MM} ([{string.Join(" | ", Liste(confirmeeA.Corps, "lignes"))}])");
        var finA = await Fin(Texte(confirmeeA.Corps, "id"));
        var numero = Liste(Objet(finA, "resultat"), "ids") is [var n] ? n : "";
        var avant = arrivees0.Split('|').Select(int.Parse).ToArray();
        Exiger(Texte(finA, "statut") == "execute" && numero.StartsWith($"A{Jour:yy}{Jour.DayOfYear:000}", StringComparison.Ordinal)
               && await ArriveesEcrites() == $"{avant[0] + 1}|{avant[1] + 1}|{avant[2] + 1}"
               && await Valeur($"SELECT CONCAT(ARRV_MODE_ARRIVEE, '|', CONVERT(char(16), ARRV_DATEHEURE, 120)) FROM v2.ARRIVEE WHERE ARRV_NUM_ARRIVEE = '{numero}'")
                  == $"ACC|{date:yyyy-MM-dd} 00:00",
            $"exécutée : l'arrivée {numero} écrite en Accueil au {date:dd/MM} à minuit, un numéro du jour, une ligne au journal "
            + $"({Texte(finA, "statut")} « {Texte(Objet(finA, "resultat"), "message")}{Texte(finA, "erreur")} »)");
        var relueA = Objet((await Lire("arrivee-lire", $$"""{"numero":"{{numero}}"}""")).Resultat, "vue");
        Exiger(Elements(relueA, "lignes") is [var la] && Texte(la, "numero") == numero && Texte(la, "mode") == "Accueil",
            $"arrivee-lire relit l'arrivée {numero} ({Texte(relueA, "resume")})");

        // ------------------------------------------------------------ C. RÉQUISITIONS
        Task<string> CommandesEcrites() => Valeur("""
            SELECT CONCAT((SELECT COUNT(*) FROM v2.COMMANDE), '|', (SELECT COUNT(*) FROM v2.LIGNE_EDITION), '|', (SELECT COUNT(*) FROM v2.DEMANDE), '|',
                          (SELECT ISNULL(SUM(Chrono), 0) FROM num.Compteur WHERE Type = 'DMD'), '|', (SELECT COUNT(*) FROM soc.Journal))
            """);
        var (codeR, trouvees) = await Lire("requisitions-chercher", """{"raisonSociale":"REQUI"}""");
        var (_, avecRadies) = await Lire("requisitions-chercher", """{"raisonSociale":"REQUI","inclureSupprimes":true}""");
        var alpha = Elements(trouvees, "lignes").FirstOrDefault(l => Texte(l, "dossier") == "1643001");
        var radiee = Elements(avecRadies, "lignes").FirstOrDefault(l => Texte(l, "dossier") == "1643003");
        Exiger(codeR == 200 && Texte(trouvees, "mode") == "serveur" && Texte(alpha, "siren") == "516 430 001" && Texte(alpha, "gestion") == "2011B64301"
               && Elements(trouvees, "lignes").All(l => Texte(l, "dossier") != "1643003")
               && Liste(radiee, "signale").Contains("Dossier radie"),
            $"requisitions-chercher : les dossiers de la base, le radié seulement avec « inclureSupprimes », signalé (« {Texte(trouvees, "resume")} »)");

        var commandes0 = await CommandesEcrites();
        var cnfRadie = await Agir("requisitions-commander", """{"guichet":true,"commandes":[{"siren":"516430003","certifNonFaillite":1}]}""");
        Exiger(cnfRadie.Code == 500 && Texte(cnfRadie.Corps, "erreur").Contains("Certificat de non faillite bloque", StringComparison.Ordinal)
               && await CommandesEcrites() == commandes0 && PorteJarvitel.EnAttente().Length == 0,
            $"requisitions-commander, certificat de non-faillite d'un dossier radié : le contrôle de l'écran refuse, rien d'écrit (« {Texte(cnfRadie.Corps, "erreur")} »)");
        var cnfPc = await Agir("requisitions-commander", """{"guichet":true,"commandes":[{"siren":"516430001","kbis":1,"certifNonFaillite":1}]}""");
        Exiger(cnfPc.Code == 500 && Texte(cnfPc.Corps, "erreur").StartsWith("REQUI ALPHA SARL (2011B64301) : Certificat de non faillite bloque", StringComparison.Ordinal)
               && await CommandesEcrites() == commandes0 && PorteJarvitel.EnAttente().Length == 0,
            $"requisitions-commander, certificat de non-faillite d'un dossier en procédure collective : refusé de même (« {Texte(cnfPc.Corps, "erreur")} »)");
        var sansGuichet = await Agir("requisitions-commander", """{"guichet":false,"commandes":[{"siren":"516430001","kbis":2}]}""");
        Exiger(sansGuichet.Code == 500 && Texte(sansGuichet.Corps, "erreur") == $"Réquisitions : {EcritureRequisitions.SansGuichet}"
               && await CommandesEcrites() == commandes0 && PorteJarvitel.EnAttente().Length == 0,
            $"requisitions-commander sans « Guichet » : le « Vérifier » du serveur refuse, sans carte ni écriture (« {Texte(sansGuichet.Corps, "erreur")} »)");
        var inconnuR = await Agir("requisitions-commander", """{"guichet":true,"commandes":[{"siren":"999999999","kbis":1}]}""");
        Exiger(inconnuR.Code == 500 && Texte(inconnuR.Corps, "erreur") == "Aucun dossier au SIREN 999999999 dans la base du greffe.",
            $"requisitions-commander, SIREN inconnu : refusé (« {Texte(inconnuR.Corps, "erreur")} »)");

        // Le jumeau accepté : BANCPP Paul (1643002), ni radié ni en procédure collective (section 9), son SIREN saisi avec ses espaces.
        const string Commande = """{"guichet":true,"commandes":[{"siren":"516 430 002","kbis":2,"certifNonFaillite":1,"dateCertifNonFaillite":"2026-11-02"}]}""";
        var carteR = await Agir("requisitions-commander", Commande);
        var lignesR = Liste(carteR.Corps, "lignes");
        Exiger(carteR.Code == 202 && lignesR.Length == 3
               && lignesR[0] == "Commande 1 : BANCPP Paul — dossier 2011A64302, SIREN 516 430 002, 4 AV DU PARC, 80480 DURY : 2 Kbis, 1 Certif. Non Faillite au 02/11/2026."
               && lignesR[1].StartsWith("Remis au guichet", StringComparison.Ordinal)
               && Texte(carteR.Corps, "resume") == $"Terminer 1 commande(s) de documents au nom de {SessionAgent.NomAgent}",
            $"requisitions-commander, SIREN saisi avec ses espaces : la carte dit la commande, ses documents, le guichet et les contrôles "
            + $"({carteR.Code} « {Texte(carteR.Corps, "resume")}{Texte(carteR.Corps, "erreur")} » [{string.Join(" | ", lignesR)}])");
        Exiger(await CommandesEcrites() == commandes0, $"la carte préparée n'a rien écrit ni consommé de numéro DMD ({await CommandesEcrites()} = {commandes0})");
        PorteJarvitel.Decider(Texte(carteR.Corps, "id"), false);
        var refusR = await Fin(Texte(carteR.Corps, "id"));
        Exiger(Texte(refusR, "statut") == "refuse" && await CommandesEcrites() == commandes0,
            $"refus de l'agent : aucune commande écrite ({Texte(refusR, "statut")}, {await CommandesEcrites()})");

        var confirmeeR = await Agir("requisitions-commander", Commande);
        Exiger(confirmeeR.Code == 202 && PorteJarvitel.Decider(Texte(confirmeeR.Corps, "id"), true), "l'agent confirme la commande de documents");
        var finR = await Fin(Texte(confirmeeR.Corps, "id"));
        var resultatR = Objet(finR, "resultat");
        var demande = Liste(resultatR, "ids") is [var d, ..] ? d : "";
        var c0 = commandes0.Split('|').Select(int.Parse).ToArray();
        var c1 = (await CommandesEcrites()).Split('|').Select(int.Parse).ToArray();
        Exiger(Texte(finR, "statut") == "execute" && demande.StartsWith('D') && c1[0] == c0[0] + 2 && c1[4] == c0[4] + 1
               && Texte(resultatR, "relu").StartsWith($"Relue en base : demande {demande} ", StringComparison.Ordinal)
               && Texte(resultatR, "relu").Contains("commande KBIS x2, CNF x1", StringComparison.Ordinal),
            $"exécutée : la demande {demande}, deux lignes de COMMANDE, une au journal, relue comme l'écran ({Texte(finR, "statut")} « {Texte(resultatR, "relu")}{Texte(finR, "erreur")} »)");
        Exiger(await Valeur($"""
                SELECT STRING_AGG(CONCAT(c.CMMDE_TYPE, ' x', c.CMMDE_QTE, ' ', c.CMMDE_ID_DSRCS, ' ', c.CMMDE_PROVENANCE, ' ', CONVERT(int, c.CMMDE_GUICHET)), ', ')
                    WITHIN GROUP (ORDER BY c.CMMDE_ID_CMMDE)
                FROM v2.COMMANDE AS c JOIN v2.DEMANDE AS d ON d.DMND_ID_DMND = c.CMMDE_ID_DMND WHERE d.DMND_NUM_DEMANDE = '{demande}'
                """) == "KBIS x2 1643002 REQUI 1, CNF x1 1643002 REQUI 1",
            "les lignes de COMMANDE écrites sont celles de la carte : 2 Kbis et 1 certificat sur le dossier 1643002, au guichet");

        // ------------------------------------------------------------ D. LES AUTRES LECTURES, ET UN CONTRÔLE DE DEMANDES
        foreach (var (outil, corps, vue) in new[]
                 {
                     ("demandes-lire", "{}", ""), ("cloture-lire", "{}", "vue"), ("cloture-enrolements", "{}", ""),
                     ("cloture-enrolements", """{"convocationsAImprimer":true}""", ""), ("depots-jud-lire", "{}", "vue"), ("audiences-lire", "{}", "vue"),
                     ("gestion-audiences-lire", "{}", ""), ("redaction-lire", "{}", "vue"),
                 })
        {
            var (code, r) = await Lire(outil, corps);
            var v = vue.Length == 0 ? r : Objet(r, vue);
            Exiger(code == 200 && Texte(v, "mode") == "serveur" && Texte(v, "resume").Length > 0,
                $"{outil} {corps} : lu dans la base du greffe ({code} {Texte(v, "mode")} « {Texte(v, "resume")}{Texte(r, "erreur")} »)");
        }
        var (codeE, encaissement) = await Lire("encaissement-lire");
        Exiger(codeE == 200 && Texte(encaissement, "mode") == "serveur" && Elements(encaissement, "ventilations").Length == 0,
            $"encaissement-lire sans dossier : l'encaissement libre de la base, sans ventilation (« {Texte(encaissement, "resume")} »)");
        var pasEnCours = await Agir("demandes-supprimer-etat-en-cours", """{"numero":"3700012"}""");
        var introuvable = await Agir("demandes-supprimer-etat-en-cours", """{"numero":"3799999"}""");
        Exiger(pasEnCours.Code == 500 && Texte(pasEnCours.Corps, "erreur") == "La demande 3700012 n'est pas en cours : il n'y a pas d'état en cours à supprimer."
               && introuvable.Code == 500 && Texte(introuvable.Corps, "erreur") == "Demande 3799999 introuvable dans la base du greffe."
               && PorteJarvitel.EnAttente().Length == 0,
            $"demandes-supprimer-etat-en-cours : une demande pas en cours (menu grisé) ou introuvable est refusée avant la carte (« {Texte(pasEnCours.Corps, "erreur")} »)");

        // ------------------------------------------------------------ E. SANS SERVEUR : LA DÉMONSTRATION, DITE TELLE
        OutilsJarvitelEcransMain.Serveur = () => null;
        try
        {
            var demo = Objet((await Lire("arrivee-lire")).Resultat, "vue");
            var ecrireDemo = await Agir("arrivee-enregistrer", "{}");
            Exiger(Texte(demo, "mode") == OutilsJarvitelEcransMain.Demonstration
                   && Texte(demo, "resume").StartsWith("Arrivée du courrier : démonstration (aucun serveur)", StringComparison.Ordinal)
                   && ecrireDemo.Code == 500 && Texte(ecrireDemo.Corps, "erreur").StartsWith("Arrivée du courrier : démonstration", StringComparison.Ordinal),
                $"sans serveur : la lecture dit la démonstration (« {Texte(demo, "resume")} »), l'écriture refuse (« {Texte(ecrireDemo.Corps, "erreur")} »)");
        }
        finally { OutilsJarvitelEcransMain.Serveur = () => Client; }
    }
}
