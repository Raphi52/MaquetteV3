using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3Desktop.Pont;
using RigV3Desktop.Pont.EcransGeneres;

// ============================================================ 10. LES MAINS DE JARVITEL SUR LES ÉCRANS GÉNÉRÉS (lot 5 du plan « Jarvitel agit dans
// RIG », plan-a1f4ec4b, 18/12/2026). Sur la base jetable de ce banc et son serveur en mémoire, la VRAIE porte de Jarvitel (Pont/PorteJarvitel.cs,
// 127.0.0.1, jeton du fichier de porte) exécute les outils de l'APPLICATION (Pont/OutilsJarvitelEcrans.cs), l'agent ouvert comme au lancement
// (SessionAgent.PreparerAsync) :
//   A. le catalogue porte les cinq outils, lecture ou écriture ; docs/jarvitel-mains.md les nomme, dans sa section « Écrans générés » ;
//   B. ecran-decrire : la forme, les colonnes typées et les gestes de « Modes de paiement » (PROC_GESTMODEPAIEMENT) ; un code inconnu refusé ;
//   C. ecran-chercher, sur la base : par texte, par critère, 2 lignes et la suite ; un critère inconnu refusé ;
//   D. ecran-fiche : la fiche du mode L5JV, lue dans la base ;
//   E. ecran-geste : un geste, un nombre de lignes ou une clé que l'écran n'a pas, refusés avant tout envoi ; le libellé trop court refusé par le
//      « Vérifier » du serveur (le message de RIG v2), sans carte ; la carte « Modifier sur 1 ligne » n'écrit rien ; REFUSÉE, rien n'est écrit ;
//      CONFIRMÉE, le libellé est écrit, une ligne au journal, relu par ecran-chercher ;
//   F. ecran-lot, sur « Comptes annuels » (PROC_DCA, une saisie par lot) : un geste qui ne se joue pas par lot refusé ; une ligne refusée par le
//      « Vérifier » refuse tout le lot sans carte ; la carte (une ligne par objet) n'écrit rien ; REFUSÉE, rien ; CONFIRMÉE, deux dépôts écrits ;
//   G. la démonstration dite telle : un écran sans lecteur (la réponse de la route à une procédure sans lecteur) rend ses exemples
//      « demonstration », sans id ; un geste qu'aucun écrivain n'écrit est refusé (« démonstration — aucun écrivain »), sans carte ; sans
//      serveur, la lecture le dit et l'écriture refuse.
// L'ENTRÉE QUI REND CHAQUE PARTIE ROUGE : un Préparer qui enverrait le geste sans « Vérifier » écrirait le libellé avant la carte (E, « la carte
// n'écrit rien ») ; un Exécuter joué sans le Confirmer écrirait au refus (E et F, « refus = rien ») ; un écran sans écrivain présenté comme
// préparé laisserait une carte en attente (G).

/// <summary>Ce que Program.cs prête au banc de Jarvitel.</summary>
internal sealed record BancJarvitelEcrans(Action<bool, string> Verifier, string Connexion, ClientServeur Client, string Greffe, string Agent,
                                          string Racine, Func<string, bool> ALecteur, Func<string, string, bool> Ecrit, ClientServeur SansEcrivain)
{
    private const string Modes = "PROC_GESTMODEPAIEMENT";
    private const string Mode = "L5JV";

    private void Exiger(bool ok, string quoi) => Verifier(ok, "Jarvitel, écrans générés : " + quoi);

    private async Task<string> Valeur(string sql)
    {
        await using var cn = new SqlConnection(Connexion);
        await cn.OpenAsync();
        await using var cmd = new SqlCommand(sql, cn);
        return Convert.ToString(await cmd.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture) ?? "";
    }

    private async Task Executer(string sql)
    {
        await using var cn = new SqlConnection(Connexion);
        await cn.OpenAsync();
        await using var cmd = new SqlCommand(sql, cn);
        await cmd.ExecuteNonQueryAsync();
    }

    public async Task JouerAsync()
    {
        var ouverture = await SessionAgent.PreparerAsync(() => Client, ["/g" + Greffe], Greffe);
        Exiger(ouverture.Identite is { Admis: true } && SessionAgent.CodeGreffe == Greffe,
            $"l'agent est ouvert sur le greffe {Greffe}, comme au lancement de l'application ({SessionAgent.NomAgent}, {SessionAgent.CodeGreffe})");
        var dossierPorte = Path.Combine(Path.GetTempPath(), "ecrans-generes-jarvitel-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dossierPorte);
        OutilsJarvitelEcrans.Serveur = () => Client;
        var porte = PorteJarvitel.Ouvrir(new OptionsPorteJarvitel { Dossier = dossierPorte, Greffe = Greffe, Agent = Agent });
        try
        {
            await SurLaPorteAsync(porte);
        }
        finally
        {
            await porte.DisposeAsync();
            OutilsJarvitelEcrans.Serveur = () => ClientServeur.Actif;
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
        async Task<(int Code, JsonElement Resultat)> Lire(string outil, string corps)
        {
            var (code, c) = await Appel(HttpMethod.Post, "lire/" + outil, corps);
            return (code, c.ValueKind == JsonValueKind.Object && c.TryGetProperty("resultat", out var r) ? r : c);
        }
        Task<(int Code, JsonElement Corps)> Agir(string outil, string corps) => Appel(HttpMethod.Post, "agir/" + outil, corps);
        async Task<JsonElement> Fin(string id)
        {
            var chrono = Stopwatch.StartNew();
            JsonElement e;
            while ((e = (await Appel(HttpMethod.Get, $"demande/{id}")).Corps) is { ValueKind: JsonValueKind.Object } o
                   && o.TryGetProperty("statut", out var statut) && statut.GetString() is "en-attente" or "en-cours"
                   && chrono.Elapsed < TimeSpan.FromSeconds(60))
                await Task.Delay(50);
            return e;
        }
        static string Texte(JsonElement e, string nom)
            => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(nom, out var v) ? v.ValueKind == JsonValueKind.String ? v.GetString()! : v.ToString() : "";
        static string[] Liste(JsonElement e, string nom)
            => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(nom, out var v) && v.ValueKind == JsonValueKind.Array
                ? [.. v.EnumerateArray().Select(x => x.ValueKind == JsonValueKind.String ? x.GetString() ?? "" : x.ToString())] : [];
        static JsonElement[] Elements(JsonElement e, string nom)
            => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(nom, out var v) && v.ValueKind == JsonValueKind.Array ? [.. v.EnumerateArray()] : [];
        static JsonElement Objet(JsonElement e, string nom) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(nom, out var v) ? v : default;
        static string Cellule(JsonElement ligne, string colonne) => Texte(Objet(ligne, "valeurs"), colonne);

        // ------------------------------------------------------------ A. LE CATALOGUE ET LA DOCUMENTATION
        string[] outils = ["ecran-decrire", "ecran-chercher", "ecran-fiche", "ecran-geste", "ecran-lot"];
        var catalogue = (await Appel(HttpMethod.Get, "outils")).Corps.GetProperty("outils").EnumerateArray()
            .ToDictionary(o => o.GetProperty("nom").GetString()!, o => o.GetProperty("ecriture").GetBoolean());
        var fautifs = outils.Where(o => !catalogue.TryGetValue(o, out var ecrit) || ecrit != o is "ecran-geste" or "ecran-lot").ToArray();
        Exiger(fautifs.Length == 0, $"catalogue : les cinq outils, ecran-geste et ecran-lot en écriture, les autres en lecture (fautifs : {string.Join(", ", fautifs)})");
        var doc = await File.ReadAllTextAsync(Path.Combine(Racine, "docs", "jarvitel-mains.md"));
        var section = doc.IndexOf("## Écrans générés", StringComparison.Ordinal);
        var absents = outils.Where(o => section < 0 || doc.IndexOf($"`{o}`", section, StringComparison.Ordinal) < 0).ToArray();
        Exiger(absents.Length == 0, $"docs/jarvitel-mains.md : la section « Écrans générés » nomme les cinq outils (absents : {string.Join(", ", absents)})");

        // ------------------------------------------------------------ B. ecran-decrire
        var (codeD, decrit) = await Lire("ecran-decrire", $$$"""{"code":"{{{Modes}}}"}""");
        var gestes = Elements(decrit, "gestes").ToDictionary(g => Texte(g, "geste"), g => Texte(g, "type"));
        var colonneType = Elements(decrit, "colonnes").FirstOrDefault(c => Texte(c, "libelle") == "Type");
        Exiger(codeD == 200 && Texte(decrit, "forme") == "Referentiel" && Texte(decrit, "titre") == "Modes de paiement"
               && gestes.GetValueOrDefault("Ajouter") == "Ajouter" && gestes.GetValueOrDefault("Modifier") == "Modifier" && gestes.GetValueOrDefault("Supprimer") == "Supprimer"
               && Texte(colonneType, "type") == "Liste" && Liste(colonneType, "options").Contains("REG") && Texte(colonneType, "cle") == "Type"
               && Liste(decrit, "criteres").SequenceEqual(["Code", "Libellé", "Type"])
               && Elements(decrit, "parties").Any(p => Elements(p, "champs").Any(c => Texte(c, "cle") == "Libellé › Libellé")),
            $"ecran-decrire {Modes} : forme, gestes typés ({string.Join(", ", gestes.Select(g => $"{g.Key}={g.Value}"))}), colonne « Type » en liste, critères, clés des champs "
            + $"({codeD} « {Texte(decrit, "resume")}{Texte(decrit, "erreur")} »)");
        var inconnu = await Lire("ecran-decrire", """{"code":"PROC_INCONNU"}""");
        Exiger(inconnu.Code == 500 && Texte(inconnu.Resultat, "erreur").StartsWith("« PROC_INCONNU » n'est pas un écran généré", StringComparison.Ordinal),
            $"ecran-decrire, code inconnu : refusé ({inconnu.Code} « {Texte(inconnu.Resultat, "erreur")} »)");

        // ------------------------------------------------------------ C. ecran-chercher, SUR LA BASE
        // Le mode du banc : actif, type REG (sans banque exigée, OPE_MODEPAIEMENTDETAIL.cs:70), aucun encaissement.
        await Executer($"""
            EXEC sp_executesql N'INSERT INTO v2.MODE_PAIEMENT (R_MODEPAIEME_VALEUR, R_MODEPAIEME_LIBELLE_ECRAN, R_MODEPAIEME_ISO, R_MODEPAIEME_SYNONYME,
                R_MODEPAIEME_DATE_CREATION, R_MODEPAIEME_AUTEUR_CREATION, R_MODEPAIEME_UTILISABLE_SAISIE, R_MODEPAIEME_GROUPE, R_MODEPAIEME_REMIS_VISIBLE,
                R_MODEPAIEME_TYPE) VALUES (''{Mode}'', ''Jarvitel banc'', ''{Mode}'', ''{Mode}'', ''20240101'', ''BANC'', 1, 1, 1, ''REG'')';
            """);
        var (codeC, parTexte) = await Lire("ecran-chercher", $$$"""{"code":"{{{Modes}}}","texte":"{{{Mode}}}"}""");
        var ligneMode = Elements(parTexte, "lignes").FirstOrDefault(l => Texte(l, "id") == Mode);
        Exiger(codeC == 200 && Texte(parTexte, "mode") == "base" && Elements(parTexte, "lignes").Length == 1 && Texte(ligneMode, "nom") == "Jarvitel banc"
               && Cellule(ligneMode, "Type") == "REG" && Texte(parTexte, "suite") == ""
               && Texte(parTexte, "resume").StartsWith($"Modes de paiement, base du greffe {Greffe} : 1 ligne(s)", StringComparison.Ordinal),
            $"ecran-chercher « {Mode} » : la ligne de la base, son id, ses cellules ({codeC} « {Texte(parTexte, "resume")}{Texte(parTexte, "erreur")} »)");
        var (_, parCritere) = await Lire("ecran-chercher", $$$"""{"code":"{{{Modes}}}","criteres":{"Type":"REG"}}""");
        var ids = Elements(parCritere, "lignes").Select(l => Texte(l, "id")).ToArray();
        Exiger(Texte(parCritere, "mode") == "base" && ids.Contains(Mode) && !ids.Contains("L15CH") && Elements(parCritere, "lignes").All(l => Cellule(l, "Type") == "REG"),
            $"ecran-chercher, critère Type = REG : les modes REG seulement ({string.Join(", ", ids)})");
        var (_, premiere) = await Lire("ecran-chercher", $$$"""{"code":"{{{Modes}}}","max":2}""");
        var (_, seconde) = await Lire("ecran-chercher", $$$"""{"code":"{{{Modes}}}","max":2,"debut":{{{Texte(premiere, "suite")}}}}""");
        var lues = int.Parse(Texte(premiere, "lues"));
        Exiger(Elements(premiere, "lignes").Length == 2 && Texte(premiere, "suite") == "2" && lues > 4 && Elements(seconde, "lignes").Length == 2
               && Texte(seconde, "suite") == "4" && Texte(Elements(seconde, "lignes")[0], "id") != Texte(Elements(premiere, "lignes")[0], "id"),
            $"ecran-chercher par 2 : {lues} lignes, la suite 2 puis 4 donne les lignes suivantes (« {Texte(premiere, "resume")} »)");
        var critereInconnu = await Lire("ecran-chercher", $$$"""{"code":"{{{Modes}}}","criteres":{"Banque à associer":"oui"}}""");
        Exiger(critereInconnu.Code == 500 && Texte(critereInconnu.Resultat, "erreur").Contains("critère(s) inconnu(s) « Banque à associer »", StringComparison.Ordinal),
            $"ecran-chercher, critère inconnu : refusé, avec les critères de l'écran (« {Texte(critereInconnu.Resultat, "erreur")} »)");

        // ------------------------------------------------------------ D. ecran-fiche
        var (codeF, fiche) = await Lire("ecran-fiche", $$$"""{"code":"{{{Modes}}}","id":"{{{Mode}}}"}""");
        var champsFiche = Elements(fiche, "champs");
        Exiger(codeF == 200 && Texte(fiche, "mode") == "base" && champsFiche.Any(c => Texte(c, "valeur") == "Jarvitel banc"),
            $"ecran-fiche {Mode} : lue dans la base, champ par champ ({codeF} « {Texte(fiche, "resume")}{Texte(fiche, "erreur")} » "
            + $"[{string.Join(" | ", champsFiche.Select(c => $"{Texte(c, "cle")} = {Texte(c, "valeur")}"))}])");

        // ------------------------------------------------------------ E. ecran-geste : PRÉPARER, REFUSER, CONFIRMER
        Task<string> EtatMode() => Valeur($"""
            SELECT CONCAT((SELECT R_MODEPAIEME_LIBELLE_ECRAN FROM v2.MODE_PAIEMENT WHERE R_MODEPAIEME_VALEUR = '{Mode}'), '|', (SELECT COUNT(*) FROM soc.Journal))
            """);
        var mode0 = await EtatMode();
        foreach (var (corps, attendu, quoi) in new[]
                 {
                     ($$$"""{"code":"{{{Modes}}}","geste":"Archiver","ids":["{{{Mode}}}"]}""", "Modes de paiement n'offre pas le geste « Archiver ». Ses gestes : ", "un geste que l'écran n'a pas"),
                     ($$$"""{"code":"{{{Modes}}}","geste":"Modifier","ids":["{{{Mode}}}","L15CB"],"valeurs":{"Libellé":"Jarvitel banc bis"}}""",
                      "Modes de paiement : « Modifier » vise UNE ligne : un seul id.", "deux lignes pour un geste sur une ligne"),
                     ($$$"""{"code":"{{{Modes}}}","geste":"Modifier","ids":["{{{Mode}}}"],"valeurs":{"Libelle":"Jarvitel banc bis"}}""",
                      "Modes de paiement : clé(s) inconnue(s) « Libelle »", "une clé que l'écran n'a pas (faute de frappe)"),
                 })
        {
            var refus = await Agir("ecran-geste", corps);
            Exiger(refus.Code == 500 && Texte(refus.Corps, "erreur").StartsWith(attendu, StringComparison.Ordinal)
                   && await EtatMode() == mode0 && PorteJarvitel.EnAttente().Length == 0,
                $"ecran-geste, {quoi} : refusé avant tout envoi, sans carte (« {Texte(refus.Corps, "erreur")} »)");
        }
        var tropCourt = await Agir("ecran-geste", $$$"""{"code":"{{{Modes}}}","geste":"Modifier","ids":["{{{Mode}}}"],"valeurs":{"Libellé":"Court"}}""");
        Exiger(tropCourt.Code == 500 && Texte(tropCourt.Corps, "erreur").Contains("Le libellé saisi est trop court. Il doit faire au moins 6 caractères.", StringComparison.Ordinal)
               && await EtatMode() == mode0 && PorteJarvitel.EnAttente().Length == 0,
            $"ecran-geste, libellé de 5 caractères : refusé par le « Vérifier » du serveur (contrôle de RIG v2), sans carte ni écriture (« {Texte(tropCourt.Corps, "erreur")} »)");

        const string Nouveau = "Jarvitel banc modifié";
        var corpsGeste = $$$"""{"code":"{{{Modes}}}","geste":"modifier","ids":["{{{Mode}}}"],"valeurs":{"Libellé":"{{{Nouveau}}}"}}""";
        var carte = await Agir("ecran-geste", corpsGeste);
        var lignes = Liste(carte.Corps, "lignes");
        Exiger(carte.Code == 202 && Texte(carte.Corps, "resume") == $"Modifier sur 1 ligne — Modes de paiement, au nom de {SessionAgent.NomAgent}"
               && lignes.Length == 3 && lignes[0].StartsWith($"Jarvitel banc ({Mode})", StringComparison.Ordinal)
               && lignes[1] == $"Valeurs saisies : Libellé = {Nouveau}"
               && lignes[2].StartsWith("Contrôles de RIG v2 vérifiés par le serveur, sans rien écrire", StringComparison.Ordinal),
            $"ecran-geste Modifier : la carte « <geste> sur <n> lignes », une ligne par objet, les valeurs, les contrôles "
            + $"({carte.Code} « {Texte(carte.Corps, "resume")}{Texte(carte.Corps, "erreur")} » [{string.Join(" | ", lignes)}])");
        Exiger(await EtatMode() == mode0, $"la carte préparée n'a rien écrit : libellé et journal inchangés ({await EtatMode()} = {mode0})");
        Exiger(PorteJarvitel.Decider(Texte(carte.Corps, "id"), false), "l'agent refuse la carte de « Modifier »");
        var refusee = await Fin(Texte(carte.Corps, "id"));
        Exiger(Texte(refusee, "statut") == "refuse" && await EtatMode() == mode0,
            $"refus de l'agent : rien n'est écrit ({Texte(refusee, "statut")}, {await EtatMode()})");

        var confirmee = await Agir("ecran-geste", corpsGeste);
        Exiger(confirmee.Code == 202 && PorteJarvitel.Decider(Texte(confirmee.Corps, "id"), true), "l'agent confirme la carte de « Modifier »");
        var finGeste = await Fin(Texte(confirmee.Corps, "id"));
        var journal0 = int.Parse(mode0.Split('|')[1]);
        Exiger(Texte(finGeste, "statut") == "execute" && await EtatMode() == $"{Nouveau}|{journal0 + 1}"
               && Texte(Objet(finGeste, "resultat"), "message").Length > 0,
            $"exécutée : le libellé est écrit, une ligne au journal ({Texte(finGeste, "statut")} « {Texte(Objet(finGeste, "resultat"), "message")}{Texte(finGeste, "erreur")} », {await EtatMode()})");
        var (_, relue) = await Lire("ecran-chercher", $$$"""{"code":"{{{Modes}}}","texte":"{{{Mode}}}"}""");
        Exiger(Elements(relue, "lignes") is [var r] && Texte(r, "nom") == Nouveau, $"ecran-chercher relit le mode modifié ({Texte(relue, "resume")})");

        // ------------------------------------------------------------ F. ecran-lot, SUR « COMPTES ANNUELS » (une saisie par lot)
        const string Dca = "PROC_DCA";
        Task<string> DepotsDca() => Valeur("""
            SELECT CONCAT((SELECT COUNT(*) FROM v2.DEMANDE WHERE DMND_CODE_PROSS = 'DCA'), '|',
                          (SELECT COUNT(*) FROM v2.EXERCICE WHERE EXRCC_DATE_CLOTURE = '20221231' AND EXRCC_DEPOSE = 1), '|', (SELECT COUNT(*) FROM soc.Journal))
            """);
        static string Lot(params string[] numeros)
            => """{"code":"PROC_DCA","geste":"Créer","communes":{"Exercices › Date de clôture":"2022-12-31","Exercices › Date d'arrivée":"2026-11-02"},"lignes":["""
               + string.Join(",", numeros.Select(n => $$$"""{"valeurs":{"Dossier RCS › Numéro de gestion":"{{{n}}}"}}"""))
               + "]}";
        var dca0 = await DepotsDca();
        var pasParLot = await Agir("ecran-lot", $$$"""{"code":"{{{Modes}}}","geste":"Modifier","lignes":[{"ids":["{{{Mode}}}"]}]}""");
        Exiger(pasParLot.Code == 500 && Texte(pasParLot.Corps, "erreur").StartsWith("Modes de paiement : « Modifier » ne se joue pas par lot", StringComparison.Ordinal)
               && PorteJarvitel.EnAttente().Length == 0,
            $"ecran-lot, un geste qui ne se joue pas par lot : refusé (« {Texte(pasParLot.Corps, "erreur")} »)");
        var lotRefuse = await Agir("ecran-lot", Lot("2001B26001", "2001B26099"));
        Exiger(lotRefuse.Code == 500
               && Texte(lotRefuse.Corps, "erreur").StartsWith("Comptes annuels : les contrôles de RIG v2 refusent 1 ligne(s) sur 2, rien n'est écrit — ligne 2 : ", StringComparison.Ordinal)
               && Texte(lotRefuse.Corps, "erreur").Contains("2001B26099", StringComparison.Ordinal)
               && await DepotsDca() == dca0 && PorteJarvitel.EnAttente().Length == 0,
            $"ecran-lot, une ligne refusée par le « Vérifier » : tout le lot refusé, sans carte ni écriture (« {Texte(lotRefuse.Corps, "erreur")} »)");
        var carteLot = await Agir("ecran-lot", Lot("2001B26001", "2001B26003"));
        var lignesLot = Liste(carteLot.Corps, "lignes");
        Exiger(carteLot.Code == 202 && Texte(carteLot.Corps, "resume") == $"Créer par lot sur 2 lignes — Comptes annuels, au nom de {SessionAgent.NomAgent}"
               && lignesLot.Length == 4 && lignesLot[0] == "Ligne 1 : un nouvel objet — Dossier RCS › Numéro de gestion = 2001B26001."
               && lignesLot[2].StartsWith("Valeurs communes à tout le lot : Exercices › Date de clôture = 2022-12-31", StringComparison.Ordinal)
               && lignesLot[3] == "Contrôles de RIG v2 vérifiés par le serveur pour chacune des 2 lignes, sans rien écrire."
               && await DepotsDca() == dca0,
            $"ecran-lot : la carte, une ligne par objet, rien d'écrit ({carteLot.Code} « {Texte(carteLot.Corps, "resume")}{Texte(carteLot.Corps, "erreur")} » "
            + $"[{string.Join(" | ", lignesLot)}], {await DepotsDca()} = {dca0})");
        PorteJarvitel.Decider(Texte(carteLot.Corps, "id"), false);
        Exiger(Texte(await Fin(Texte(carteLot.Corps, "id")), "statut") == "refuse" && await DepotsDca() == dca0, "ecran-lot refusé par l'agent : rien n'est écrit");
        var lotConfirme = await Agir("ecran-lot", Lot("2001B26001", "2001B26003"));
        Exiger(lotConfirme.Code == 202 && PorteJarvitel.Decider(Texte(lotConfirme.Corps, "id"), true), "l'agent confirme le lot");
        var finLot = await Fin(Texte(lotConfirme.Corps, "id"));
        var d0 = dca0.Split('|').Select(int.Parse).ToArray();
        var d1 = (await DepotsDca()).Split('|').Select(int.Parse).ToArray();
        var resultatLot = Objet(finLot, "resultat");
        Exiger(Texte(finLot, "statut") == "execute" && Texte(resultatLot, "ecrites") == "2" && Texte(resultatLot, "refusees") == "0"
               && d1[0] == d0[0] + 2 && d1[1] == d0[1] + 2 && d1[2] >= d0[2] + 2,
            $"ecran-lot exécuté : deux dépôts écrits, deux exercices du 31/12/2022 déposés, au journal ({Texte(finLot, "statut")} « {Texte(resultatLot, "resume")}{Texte(finLot, "erreur")} », "
            + $"{dca0} -> {string.Join('|', d1)})");

        // ------------------------------------------------------------ G. LA DÉMONSTRATION, DITE TELLE
        // Sans lecteur : chaque descripteur a aujourd'hui le sien (mesuré le 18/12/2026, ALecteur vrai partout). La route répond alors,
        // pour toute procédure, ce qu'elle répond à une procédure sans lecteur (Branchee = faux, section 2 : PROC_SANS_LECTEUR) : le
        // répondeur de la section 3 (RepondeurVide), qui la rend pour tout code.
        var sansLecteur = CatalogueGenere.Tous.FirstOrDefault(d => !ALecteur(d.Code))?.Code ?? Modes;
        if (sansLecteur == Modes) OutilsJarvitelEcrans.Serveur = () => new ClientServeur(new Uri("http://localhost/"), new RepondeurVide("aucun"));
        try
        {
            var (_, exemples) = await Lire("ecran-chercher", $$$"""{"code":"{{{sansLecteur}}}"}""");
            Exiger(Texte(exemples, "mode") == OutilsJarvitelEcrans.Demonstration && Elements(exemples, "lignes").Length > 0
                   && Elements(exemples, "lignes").All(l => Texte(l, "id") == "")
                   && Texte(exemples, "resume").Contains("démonstration", StringComparison.Ordinal)
                   && Texte(exemples, "resume").Contains("pas la base du greffe", StringComparison.Ordinal)
                   && Texte(exemples, "resume").Contains("pas de lecteur", StringComparison.Ordinal),
                $"ecran-chercher {sansLecteur}, sans lecteur : ses exemples, dits « demonstration », sans id (« {Texte(exemples, "resume")} »)");
        }
        finally { OutilsJarvitelEcrans.Serveur = () => Client; }

        // Sans écrivain : chaque geste qu'offre un écran généré a aujourd'hui son écrivain, type compris (mesuré le 18/12/2026 : aucun
        // descripteur n'offre un geste dont l'écrivain de sa procédure n'écrit pas le type). Les gestes partent donc à la route d'une
        // procédure sans écrivain (PROC_SANS_ECRIVAIN, section 3c), qui rend sa vraie réponse « Demonstration » : le geste le dit, sans carte.
        var ecritsPartout = CatalogueGenere.Tous.All(d => OutilsJarvitelEcrans.Decrire(new ParametresDecrireEcranGenere(d.Code)).Gestes.All(g => Ecrit(d.Code, g.Type)));
        OutilsJarvitelEcrans.Serveur = () => SansEcrivain;
        try
        {
            var modes0 = await EtatMode();
            var demoGeste = await Agir("ecran-geste", corpsGeste);
            Exiger(demoGeste.Code == 500 && Texte(demoGeste.Corps, "erreur").StartsWith("Modes de paiement : démonstration — aucun écrivain ne joue « Modifier »", StringComparison.Ordinal)
                   && PorteJarvitel.EnAttente().Length == 0 && await EtatMode() == modes0,
                $"ecran-geste sur une procédure sans écrivain : la démonstration est dite, rien n'est préparé ni écrit (« {Texte(demoGeste.Corps, "erreur")} » ; "
                + $"tout geste offert a son écrivain : {ecritsPartout})");
        }
        finally { OutilsJarvitelEcrans.Serveur = () => Client; }

        OutilsJarvitelEcrans.Serveur = () => null;
        try
        {
            var (_, demo) = await Lire("ecran-chercher", $$$"""{"code":"{{{Modes}}}"}""");
            var ecrireDemo = await Agir("ecran-geste", corpsGeste);
            Exiger(Texte(demo, "mode") == OutilsJarvitelEcrans.Demonstration && Texte(demo, "resume").Contains("aucun serveur", StringComparison.Ordinal)
                   && ecrireDemo.Code == 500 && Texte(ecrireDemo.Corps, "erreur").StartsWith("Modes de paiement : démonstration", StringComparison.Ordinal)
                   && PorteJarvitel.EnAttente().Length == 0,
                $"sans serveur : la lecture dit la démonstration (« {Texte(demo, "resume")} »), l'écriture refuse (« {Texte(ecrireDemo.Corps, "erreur")} »)");
        }
        finally { OutilsJarvitelEcrans.Serveur = () => Client; }
    }
}

/// <summary>Envoie les gestes (unitaires et par lot) à la route d'une procédure SANS écrivain, PROC_SANS_ECRIVAIN : le serveur y rend sa vraie
/// réponse « Demonstration » (section 3c). Les lectures gardent leur route.</summary>
internal sealed class GestesSansEcrivain(HttpMessageHandler serveur) : DelegatingHandler(serveur)
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage requete, CancellationToken jeton)
    {
        var segments = requete.RequestUri!.AbsolutePath.Split('/');
        if (segments is [.., _, "gestes" or "lots"])
        {
            segments[^2] = "PROC_SANS_ECRIVAIN";
            requete.RequestUri = new UriBuilder(requete.RequestUri) { Path = string.Join('/', segments) }.Uri;
        }
        return base.SendAsync(requete, jeton);
    }
}
