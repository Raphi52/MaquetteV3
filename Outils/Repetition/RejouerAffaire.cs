using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Repetition;

/// <summary>
/// REJOUER UNE VRAIE MODIFICATION D'AFFAIRE (MJUD) DANS LA V3 et comparer (lot 33 du plan-9ec7f16d, 24/12/2026).
/// CE QUE RIG v2 GARDE DU GESTE : la demande, et ce qu'elle nomme -- la decision ajoutee (2W), l'evenement ajoute (2V), les articles, les editions. Il ne garde ni l'ancienne valeur d'un champ,
/// ni la trace d'une partie corrigee. L'outil rejoue donc ce que la demande nomme ; quand elle ne nomme rien, il corrige la note de l'affaire (alteree d'abord dans la V3, puis ressaisie telle que
/// RIG v2 l'a laissee) : la demande et l'instance ecrites par toute modification se comparent, pas le champ que l'agent a touche ce jour-la.
/// CE QUE L'AGENT A CHOISI AU TABLEAU DES EDITIONS ET A LA FACTURATION est relu sur ce que RIG v2 a enregistre et ressaisi dans les champs de l'ecran (lot 38 du plan-9ec7f16d) : le code-barre a la
/// place de l'ordonnance, le ressort, l'impression de la facture, les articles tarifes sans facture, la composition d'un titre, les destinataires du certificat et de la piece, les courriers.
/// L'AVANT : la decision et l'evenement de la demande sont mis de cote (rattaches a une autre instance), les demandes en cours de l'instance fermees.
/// </summary>
internal static partial class RejouerFormalite
{
    /// <summary>Rend 0 sans ecart, 4 avec, 1 si la V3 refuse, 2 pour une demande ou un jeu inutilisable.</summary>
    internal static async Task<int> AffaireAsync(int idDemande, string adresse, string fichier, TextWriter sortie, string? source)
    {
        if (await OuvrirJeuAsync(fichier, sortie, source ?? CopieDuJeu(fichier)) is not { } jeu) return 2;
        await using var v2 = jeu.V2;
        await using var v3 = jeu.V3;
        var d = (await LireAsync(v2, "SELECT * FROM dbo.DEMANDE WHERE DMND_ID_DMND = @d AND DMND_CODE_PROSS = 'MJUD' AND DMND_ETAT_DEMANDE = 'V'", ("@d", idDemande))).SingleOrDefault();
        if (d is null) { sortie.WriteLine($"Refuse : {idDemande} n'est pas une modification d'affaire validee de la copie."); return 2; }
        return await ModifierInstanceAsync(jeu, d, adresse, sortie);
    }

    /// <summary>Une date que la demande a posee : autant de jours avant (ou apres) aujourd'hui qu'elle l'etait de la validation de RIG v2.</summary>
    private static string Decalee(object? date, DateTime jour) => date is DateTime x ? (DateTime.Today + (x.Date - jour)).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : "";

    /// <summary>Le geste « Enregistrer » de la fiche de l'instance (PROC_MJUD), pour une demande MJUD, ou MPC ouverte sur une instance : la fiche de la V3 est la meme.</summary>
    private static async Task<int> ModifierInstanceAsync(Jeu jeu, Dictionary<string, object?> d, string adresse, TextWriter sortie)
    {
        var (v2, v3, code, idDemande) = (jeu.V2, jeu.V3, T(d, "DMND_CODE_PROSS"), T(d, "DMND_ID_DMND"));
        var jour = Convert.ToDateTime(d["DMND_DATE_VALIDATION"], CultureInfo.InvariantCulture).Date;
        async Task<int?> Lie(string sequenceur) => (await LireAsync(v2, "SELECT TRY_CONVERT(int, DSSDM_VALEUR_SEQUENCEUR) AS i FROM dbo.DOSSIER_DEMANDE WHERE DSSDM_ID_DMND = @d AND DSSDM_CODE_SEQUENCEUR = @c", ("@d", d["DMND_ID_DMND"]), ("@c", sequenceur))).FirstOrDefault()?["i"] as int?;
        var instance = await Lie("2J");
        var i = instance is null ? null : (await LireAsync(v2, "SELECT * FROM dbo.INSTANCE WHERE INSTN_ID_INSTN = @i", ("@i", instance))).SingleOrDefault();
        if (i is null) { sortie.WriteLine($"{code} {idDemande} : son instance n'est plus dans RIG_DEV."); return 2; }

        var valeurs = new Dictionary<string, string>(StringComparer.Ordinal);
        void Saisir(string etape, string champ, string valeur) { if (valeur.Length > 0) valeurs[GesteEcran.Cle(etape, champ)] = valeur; }
        var gestes = new List<string>();
        var autres = "";
        // La decision ajoutee.
        var decision = await Lie("2W") is { } idDecision ? (await LireAsync(v2, "SELECT x.*, j.JUG_ABREGE FROM dbo.DECISION_JUDICIAIRE AS x LEFT JOIN dbo.JUGE AS j ON j.JUG_ID_JUG = x.DCJDC_ID_JUG WHERE x.DCJDC_ID_DCJDC = @j", ("@j", idDecision))).SingleOrDefault() : null;
        if (decision is not null)
        {
            await ExecuterSqlAsync(v3, "UPDATE v2.DECISION_JUDICIAIRE SET DCJDC_ID_INSTN = (SELECT TOP (1) INSTN_ID_INSTN FROM v2.INSTANCE WHERE INSTN_ID_INSTN <> @i ORDER BY INSTN_ID_INSTN) WHERE DCJDC_ID_DCJDC = @j; UPDATE v2.JUGE SET JUG_ACTIF = 1 WHERE JUG_ID_JUG = @u",
                ("@i", instance), ("@j", decision["DCJDC_ID_DCJDC"]), ("@u", decision["DCJDC_ID_JUG"]));
            Saisir("Décision judiciaire", "Type de décision", T(decision, "DCJDC_TYPE_DECISION"));
            Saisir("Décision judiciaire", "Date prévue", Decalee(decision["DCJDC_DATE_PREVUE"], jour));
            Saisir("Décision judiciaire", "Juge", T(decision, "JUG_ABREGE"));
            Saisir("Décision judiciaire", "Ressort", T(decision, "DCJDC_RESSORT"));
            // Le sens general : hors injonction de payer et refere, RIG v2 ne le deduit pas du type, l'agent l'a choisi.
            if (T(i, "INSTN_TYPE_INSTANCE") is not ("IP" or "RP") || (await LireAsync(v2, "SELECT 1 AS n FROM dbo.TYPE_DECISION WHERE R_TYPEDECISI_VALEUR = @t AND R_TYPEDECISI_ACCEPTE IS NULL", ("@t", decision["DCJDC_TYPE_DECISION"]))).Count > 0)
                Saisir("Décision judiciaire", "Sens général", T(decision, "DCJDC_SENS_GENERAL"));
            var sienne = await LireAsync(v2, "SELECT DMNED_CODE_MAQUETTE AS m FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMND = @d AND DMNED_CODE_ENTITE_SOURCE = 'DECI_JUDICIAIRE'", ("@d", d["DMND_ID_DMND"]));
            Saisir("Décision judiciaire", "Édition de la décision", sienne.Count == 0 ? "Aucune" : T(sienne[0], "m").Contains("CODE_BARRE", StringComparison.Ordinal) ? "Code barre" : "Ordonnance");
            gestes.Add($"decision {T(decision, "DCJDC_TYPE_DECISION")}");
        }
        // L'evenement ajoute, celui de la demande ou celui de son depot.
        var depot = await Lie("2D") is { } idDepot ? (await LireAsync(v2, "SELECT * FROM dbo.DEPOT_PC WHERE DPTPC_ID_DPTPC = @p", ("@p", idDepot))).SingleOrDefault() : null;
        var evenements = await EvenementsAsync(d, i["INSTN_ID_PRCLL"] as int?);
        // Le texte que l'agent a donne a la mention et a la publicite d'un evenement de la procedure.
        foreach (var e in evenements.Where(e => e["EVNPR_ID_INSTN"] is null))
        {
            Saisir("Événements", "Texte de la mention d'office", T(e, "EVNPR_TEXTE_NARRATIF"));
            if (await PubliciteDeAsync(e["EVNPR_ID_EVNPR"]) is not { } jal) continue;
            await ExecuterSqlAsync(v3, "UPDATE v2.DESTINATAIRE_INSTITUTIONNEL SET DTINS_ACTIF = 1 WHERE DTINS_TYPE = 'JAL' AND DTINS_CODE = @j", ("@j", jal["j"]));
            Saisir("Événements", "Journal d'annonces légales", T(jal, "j"));
            Saisir("Événements", "Texte de la publicité JAL", T(jal, "t"));
        }
        var evenement = Principal(evenements, await Lie("2V") ?? depot?["DPTPC_ID_EVNPR"] as int?, deLInstance: true);
        if (depot is not null && !Equals(depot["DPTPC_ID_EVNPR"], evenement?["EVNPR_ID_EVNPR"])) depot = null;
        var deLaProcedure = await AutresEvenementsAsync(v3, d, evenements, deLInstance: false, jour);
        if (deLaProcedure.Length > 0) { Saisir("Événements", "Événements de la procédure", deLaProcedure); gestes.Add($"evenement(s) de la procedure : {string.Join(", ", deLaProcedure.Split('\n').Select(l => l.Split(' ')[0]))}"); }
        // Le depot sans certificat : la demande n'en porte aucun lien (100 des 131 depots de CONVOC_LJ, CONVPLAN et CONV_SANCT), son evenement si.
        if (depot is null && evenement is not null) depot = await DepotDeAsync(evenement["EVNPR_ID_EVNPR"]);
        await RemettreAvantAsync(v2, v3, d, decision is null ? "" : T(decision, "DCJDC_TYPE_DECISION"), i["INSTN_ID_PRCLL"], sortie, instance);
        if (evenement is not null)
        {
            await MettreDeCoteAsync(v3, evenement);
            Saisir("Événements", "Code évènement de procédure", T(evenement, "EVNPR_CODE_EVE_PRO"));
            Saisir("Événements", "Date", Decalee(evenement["EVNPR_DATE"], jour));
            Saisir("Événements", "Auteur", T(evenement, "EVNPR_AUTEUR"));
            Saisir("Événements", "Texte", TexteAuJour(evenement, jour));
            if (depot is not null)
            {
                Saisir("Événements", "Catégorie de dépôt", (await LireAsync(v2, "SELECT R_CODEEVEPRO_CATEGORIE_DEPOT_INS AS c FROM dbo.CODE_EVE_PRO WHERE R_CODEEVEPRO_VALEUR = @c", ("@c", evenement["EVNPR_CODE_EVE_PRO"]))).Any(c => T(c, "c").Length > 0) ? "" : T(depot, "DPTPC_CATEGORIE_DEPOT"));
                await CertificatAsync(v2, d, depot, (champ, valeur) => Saisir("Événements", champ, valeur));
            }
            Saisir("Événements", "Destinataires des éditions", await GardesAsync(v2, d, evenement));
            autres = await AutresEvenementsAsync(v3, d, evenements.Where(e => e != evenement && Equals(e["EVNPR_ID_INSTN"], instance)), deLInstance: true, jour);
            Saisir("Événements", "Autres événements survenus", autres);
            if (autres.Length > 0) gestes.Add($"{autres.Split('\n').Length} autre(s) evenement(s)");
            gestes.Add($"evenement {T(evenement, "EVNPR_CODE_EVE_PRO")}{(depot is null ? "" : $" et son depot {T(depot, "DPTPC_CATEGORIE_DEPOT")}")}");
        }
        // Les articles, au code de la periode d'aujourd'hui ; un article compose par un titre vient avec lui.
        var articles = await LireAsync(v2, "SELECT * FROM dbo.ARTICLE_UTILISE WHERE ARTUT_NUM_DEMANDE = @n ORDER BY ARTUT_ID_ARTUT", ("@n", d["DMND_NUM_DEMANDE"]));
        if (articles.Count > 0)
        {
            Saisir("Facturation", "Articles", await ArticlesASaisirAsync(v3, articles, sortie));
            var facture = (await LireAsync(v2, "SELECT FACTU_ID_CLIEN FROM dbo.FACTURE WHERE FACTU_NUM_DEMANDE = @n", ("@n", d["DMND_NUM_DEMANDE"]))).FirstOrDefault();
            Saisir("Facturation", "Client à facturer", await ClientDuJeuAsync(v3, facture?["FACTU_ID_CLIEN"], sortie));
            Saisir("Facturation", "Mode de facturation", facture is null ? "Tarifer" : "Facturer");
            Saisir("Facturation", "Impression de la facture", await ImpressionAsync(v2, d));
            gestes.Add($"{(facture is null ? "articles tarifes, sans facture :" : "facture de")} {articles.Count} article(s)");
        }
        else if (evenement is not null) Saisir("Facturation", "Mode de facturation", "Rien à facturer");
        if (await CourriersAsync(v2, d, "INSTANCE", "PROC_COLL", T(evenement ?? [], "EVNPR_CODE_EVE_PRO")) is { Length: > 0 } courriers) { Saisir("Courrier", "Autres courriers", courriers); gestes.Add("courrier(s)"); }
        if (await PiecesAsync(v2, d) is { Length: > 0 } pieces) { Saisir("Courrier", "Pièces à envoyer", pieces); gestes.Add("piece(s) de la GED"); }
        if (gestes.Count == 0)
        {
            // La note ne se modifie que sur ces types d'instance (InstanceLue.Modifiables) ; la date de saisine, sur tous.
            var note = T(i, "INSTN_TYPE_INSTANCE") is "07" or "08" or "09" or "JC";
            await ExecuterSqlAsync(v3, note ? "UPDATE v2.INSTANCE SET INSTN_NOTE_AUDIENCE = 'rejeu' WHERE INSTN_ID_INSTN = @i"
                : "UPDATE v2.INSTANCE SET INSTN_DATE_SAISINE_GREFFE = DATEADD(day, -1, INSTN_DATE_SAISINE_GREFFE) WHERE INSTN_ID_INSTN = @i", ("@i", instance));
            if (note) valeurs[GesteEcran.Cle("Instance", "Note sur l'affaire")] = T(i, "INSTN_NOTE_AUDIENCE");
            else valeurs[GesteEcran.Cle("Instance", "Saisine tribunal")] = Convert.ToDateTime(i["INSTN_DATE_SAISINE_GREFFE"], CultureInfo.InvariantCulture).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            gestes.Add($"rien de nomme par la demande : {(note ? "la note de l'affaire" : "la date de saisine")} est ressaisie");
        }
        await ExecuterSqlAsync(v3, """
            UPDATE v2.DEMANDE SET DMND_EN_COURS = 0, DMND_ETAT_DEMANDE = CASE WHEN DMND_ETAT_DEMANDE IN ('W', 'I', 'N') THEN 'V' ELSE DMND_ETAT_DEMANDE END
            WHERE DMND_ID_DMND IN (SELECT DSSDM_ID_DMND FROM v2.DOSSIER_DEMANDE WHERE DSSDM_CODE_SEQUENCEUR = '2J' AND DSSDM_VALEUR_SEQUENCEUR = CONVERT(varchar(20), @i))
            """, ("@i", instance));
        var borne = (await LireAsync(v3, "SELECT (SELECT MAX(DMND_ID_DMND) FROM v2.DEMANDE) AS d, (SELECT MAX(EVNPR_ID_EVNPR) FROM v2.EVENEMENT_PROCEDURE) AS e, (SELECT MAX(DCJDC_ID_DCJDC) FROM v2.DECISION_JUDICIAIRE) AS j, (SELECT MAX(DPTPC_ID_DPTPC) FROM v2.DEPOT_PC) AS p")).Single();

        using var http = new HttpClient { BaseAddress = new Uri(adresse), Timeout = TimeSpan.FromMinutes(5) };
        http.DefaultRequestHeaders.Add("X-RigV3-Compte", jeu.Compte);
        var reponse = await http.PostAsJsonAsync(RoutesEcransGeneres.GestesPour(jeu.Greffe, "PROC_MJUD"), new GesteEcran(TypeGeste.Enregistrer, [instance!.Value.ToString(CultureInfo.InvariantCulture) + (code == "MPC" ? "@MPC" : "")], valeurs), new JsonSerializerOptions(JsonSerializerDefaults.Web));
        var texte = System.Text.RegularExpressions.Regex.Unescape(await reponse.Content.ReadAsStringAsync());
        sortie.WriteLine($"{code} {idDemande} (instance {T(i, "INSTN_NUM_ROLE")}, {string.Join(" + ", gestes)}, validee le {jour:dd/MM/yyyy}) : {(int)reponse.StatusCode}");
        sortie.WriteLine("  " + (texte.Length > 700 ? texte[..700] + "…" : texte));
        var neuve = (await LireAsync(v3, "SELECT TOP (1) * FROM v2.DEMANDE WHERE DMND_ID_DMND > @n AND DMND_CODE_PROSS IN ('MJUD', 'MPC') ORDER BY DMND_ID_DMND", ("@n", borne["d"]))).SingleOrDefault();
        if (!reponse.IsSuccessStatusCode) { sortie.WriteLine($"  {code} {idDemande} : REFUSEE par la V3"); return 1; }
        if (neuve is null) { sortie.WriteLine("  ECART DEMANDE : 1 ligne(s) en V2, 0 en V3"); sortie.WriteLine($"  {code} {idDemande} : 1 ecart(s)"); return 4; }

        using var excuses = await ExcuserAffaireAsync(v2, v3, d, jour, instance);
        var ecarts = await ComparerTablesAsync(v2, v3, d, neuve,
        [
            Meme("DEMANDE", "DMND_ID_DMND = @d", "DMND_ID_DMND"),
            Meme("DOSSIER_DEMANDE", "", "DSSDM_CODE_SEQUENCEUR") with { V2 = "DSSDM_CODE_SEQUENCEUR FROM dbo.DOSSIER_DEMANDE WHERE DSSDM_ID_DMND = @d", V3 = "DSSDM_CODE_SEQUENCEUR FROM v2.DOSSIER_DEMANDE WHERE DSSDM_ID_DMND = @d" },
            Meme("ARRIVEE", "ARRV_ID_ARRV = (SELECT DMND_ID_ARRV FROM {DEMANDE} WHERE DMND_ID_DMND = @d)", "ARRV_ID_ARRV"),
            FactureDuGeste(),
            Meme("ARTICLE_UTILISE", "ARTUT_NUM_DEMANDE = @n", "CASE WHEN ARTUT_CODE_ARTICLE LIKE '__-%' THEN SUBSTRING(ARTUT_CODE_ARTICLE, 4, 20) ELSE ARTUT_CODE_ARTICLE END, ARTUT_QUANTITE, ARTUT_ID_ARTUT"),
        ], jour, sortie);
        if (decision is not null)
        {
            // Ce que la redaction, la signature et la diffusion ecrivent ensuite.
            foreach (var c in decision.Keys.Where(c => c.Contains("ETAT", StringComparison.Ordinal) || c is "DCJDC_DATE" or "DCJDC_NUM_REPERTOIRE" or "JUG_ABREGE" || c.Contains("COPIE", StringComparison.Ordinal) || c.Contains("DATE_MAJ", StringComparison.Ordinal)).ToList()) decision.Remove(c);
            var neuves = await LireAsync(v3, "SELECT * FROM v2.DECISION_JUDICIAIRE WHERE DCJDC_ID_DCJDC > @j", ("@j", borne["j"]));
            foreach (var x in neuves.Append(decision)) if (x["DCJDC_DATE_PREVUE"] is DateTime p) x["DCJDC_DATE_PREVUE"] = $"JOUR{(p.Date - (x == decision ? jour : DateTime.Today)).Days:+0;-0;+0}";
            ecarts += await ComparerLignesAsync(v2, v3, jour, "DECISION_JUDICIAIRE", [decision], neuves, sortie);
        }
        if (evenement is not null) ecarts += await ComparerEvenementAsync(v2, v3, evenement, depot, borne, jour, sortie, autres.Length > 0 || deLaProcedure.Length > 0);
        ecarts += await ComparerEditionsAsync(v2, v3, d, neuve, jour, sortie, ApresLaSignature);
        sortie.WriteLine($"  {code} {idDemande} : {ecarts} ecart(s)");
        return ecarts == 0 ? 0 : 4;
    }

    /// <summary>L'evenement ajoute et son depot : la ligne du meme code nee du rejeu.</summary>
    private static async Task<int> ComparerEvenementAsync(SqlConnection v2, SqlConnection v3, Dictionary<string, object?> evenement, Dictionary<string, object?>? depot, Dictionary<string, object?> borne, DateTime jour, TextWriter sortie, bool autres = false)
    {
        var neufs = await LireAsync(v3, "SELECT * FROM v2.EVENEMENT_PROCEDURE WHERE EVNPR_ID_EVNPR > @e AND EVNPR_SURVENU = 1 AND EVNPR_CODE_EVE_PRO = @c", ("@e", borne["e"]), ("@c", evenement["EVNPR_CODE_EVE_PRO"]));
        // Les autres evenements de la meme demande : leurs editions et leurs depots se comparent, leur ligne non (le premier est celui que la demande nomme).
        if (autres && neufs.Count > 1) neufs = [.. neufs.OrderBy(x => Convert.ToInt32(x["EVNPR_ID_EVNPR"], CultureInfo.InvariantCulture)).Take(1)];
        foreach (var c in ApresIntegration) evenement.Remove(c);
        // Le texte cite la date de l'evenement : la meme des deux cotes, au decalage pres.
        foreach (var x in neufs.Append(evenement)) if (x["EVNPR_DATE"] is DateTime dite && x["EVNPR_TEXTE"] is string cite) x["EVNPR_TEXTE"] = cite.Replace(dite.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture), "DATE", StringComparison.Ordinal);
        foreach (var x in neufs.Append(evenement)) if (x["EVNPR_DATE"] is DateTime p) x["EVNPR_DATE"] = $"JOUR{(p.Date - (x == evenement ? jour : DateTime.Today)).Days:+0;-0;+0}";
        var ecarts = await ComparerLignesAsync(v2, v3, jour, "EVENEMENT_PROCEDURE", [evenement], neufs, sortie);
        if (depot is null) return ecarts;
        var depots = await LireAsync(v3, "SELECT * FROM v2.DEPOT_PC WHERE DPTPC_ID_DPTPC > @p", ("@p", borne["p"]));
        if (autres && depots.Count > 1) depots = [.. depots.OrderBy(x => Convert.ToInt32(x["DPTPC_ID_DPTPC"], CultureInfo.InvariantCulture)).Take(1)];
        // Un service les pose ensuite : l'envoi a Experian.
        foreach (var c in new[] { "DPTPC_TOP_EXPERIAN", "DPTPC_DATE_EXPERIAN" }) depot.Remove(c);
        foreach (var x in depots.Append(depot)) if (x["DPTPC_DATE"] is DateTime p) x["DPTPC_DATE"] = $"JOUR{(p.Date - (x == depot ? jour : DateTime.Today)).Days:+0;-0;+0}";
        return ecarts + await ComparerLignesAsync(v2, v3, jour, "DEPOT_PC", [depot], depots, sortie);
    }
}
