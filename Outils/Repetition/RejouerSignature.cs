using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Repetition;

/// <summary>
/// REJOUER UNE VRAIE SIGNATURE D'ORDONNANCES (ORDOSIGN) DANS LA V3 et comparer (lot 33 du plan-9ec7f16d, 24/12/2026).
/// L'AVANT : la decision signee (celle de la piece numerisee que la demande joint a ses courriers, sinon la derniere avant la signature) redevient a signer, sans date ni minute ; sa date
/// prevue recule d'autant de jours avant aujourd'hui qu'elle l'etait avant la signature de RIG v2 ; les demandes en cours de l'instance sont fermees.
/// LE GESTE : « Signer la selection » par la route de l'ecran. Une demande mere (« Decisions rendues (n) ») se rejoue avec toutes les decisions de ses demandes.
/// COMPARES : la demande, ses dossiers, la date et la minute de la decision, les evenements nes de la signature, les editions. Tous les ecarts sont dits.
/// </summary>
internal static partial class RejouerFormalite
{
    /// <summary>Ce que l'emission ecrit apres une signature : le groupage (RIG v2 le pose a 0, OPE_LISTE_ORDONNANCES.cs:3138, et l'emission a 1), l'apercu, le mode et le numero du recommande, l'envoi au
    /// coffre (remis a 0 par le service, EnvoiCoffreFort.cs:104) ; le lot est celui de l'imprimante de l'agent.</summary>
    private static readonly string[] ApresLaSignature = ["GROUPAGE_AUTOMATIQUE", "AFF_AVANT_IMPRESSION", "MODE_ENVOI", "NUM_LRAR", "HAS_NUMLR", "ENVOI_AU_COFFRE", "DMNED_LOT", "MAIL_ENVOYE"];

    /// <summary>Rend 0 sans ecart, 4 avec, 1 si la V3 refuse, 2 pour une demande ou un jeu inutilisable.</summary>
    internal static async Task<int> SignatureAsync(int idDemande, string adresse, string fichier, TextWriter sortie, string? source)
    {
        if (await OuvrirJeuAsync(fichier, sortie, source ?? CopieDuJeu(fichier)) is not { } jeu) return 2;
        await using var v2 = jeu.V2;
        await using var v3 = jeu.V3;
        var d = (await LireAsync(v2, "SELECT * FROM dbo.DEMANDE WHERE DMND_ID_DMND = @d AND DMND_CODE_PROSS = 'ORDOSIGN' AND DMND_ETAT_DEMANDE = 'V'", ("@d", idDemande))).SingleOrDefault();
        if (d is null) { sortie.WriteLine($"Refuse : {idDemande} n'est pas une signature validee de la copie."); return 2; }
        var jour = Convert.ToDateTime(d["DMND_DATE_VALIDATION"], CultureInfo.InvariantCulture).Date;
        var mere = d["DMND_ID_DMND_MERE"] is null;
        var filles = mere ? await LireAsync(v2, "SELECT * FROM dbo.DEMANDE WHERE DMND_ID_DMND_MERE = @d AND DMND_CODE_PROSS = 'ORDOSIGN' ORDER BY DMND_ID_DMND", ("@d", idDemande)) : [d];

        var paires = new List<(Dictionary<string, object?> Demande, int Instance, int Decision)>();
        foreach (var f in filles)
        {
            var instance = (await LireAsync(v2, "SELECT TRY_CONVERT(int, DSSDM_VALEUR_SEQUENCEUR) AS i FROM dbo.DOSSIER_DEMANDE WHERE DSSDM_ID_DMND = @d AND DSSDM_CODE_SEQUENCEUR = '2J'", ("@d", f["DMND_ID_DMND"]))).FirstOrDefault()?["i"];
            var decision = instance is null ? null : ((await LireAsync(v2, """
                SELECT TOP (1) v.VGIDX_ID_DCJDC AS j FROM dbo.DEMANDE_EDITION AS e JOIN dbo.VIDIGED_INDEX AS v ON v.VGIDX_ID_VGIDX = TRY_CONVERT(int, e.DMNED_VALEUR_ID_SOURCE)
                WHERE e.DMNED_ID_DMND = @d AND e.DMNED_CODE_ENTITE_SOURCE = 'VIDIGED_INDEX' AND v.VGIDX_ID_DCJDC IS NOT NULL
                """, ("@d", f["DMND_ID_DMND"]))).FirstOrDefault()
                ?? (await LireAsync(v2, "SELECT TOP (1) DCJDC_ID_DCJDC AS j FROM dbo.DECISION_JUDICIAIRE WHERE DCJDC_ID_INSTN = @i AND DCJDC_DATE <= @j ORDER BY DCJDC_DATE DESC, DCJDC_ID_DCJDC DESC", ("@i", instance), ("@j", jour))).FirstOrDefault())?["j"];
            if (decision is not null) paires.Add((f, Convert.ToInt32(instance, CultureInfo.InvariantCulture), Convert.ToInt32(decision, CultureInfo.InvariantCulture)));
        }
        if (paires.Count == 0) { sortie.WriteLine($"ORDOSIGN {idDemande} (du {jour:dd/MM/yyyy}) : aucune decision retrouvee."); return 2; }

        // L'AVANT.
        foreach (var (_, instance, decision) in paires)
            await ExecuterSqlAsync(v3, """
                UPDATE v2.DECISION_JUDICIAIRE SET DCJDC_DATE = NULL, DCJDC_NUM_REPERTOIRE = NULL, DCJDC_DATE_PREVUE = DATEADD(day, DATEDIFF(day, @jour, DCJDC_DATE_PREVUE), CONVERT(date, GETDATE())) WHERE DCJDC_ID_DCJDC = @j;
                UPDATE v2.DEMANDE SET DMND_EN_COURS = 0, DMND_ETAT_DEMANDE = CASE WHEN DMND_ETAT_DEMANDE IN ('W', 'I', 'N') THEN 'V' ELSE DMND_ETAT_DEMANDE END
                WHERE DMND_ID_DMND IN (SELECT DSSDM_ID_DMND FROM v2.DOSSIER_DEMANDE WHERE DSSDM_CODE_SEQUENCEUR = '2J' AND DSSDM_VALEUR_SEQUENCEUR = CONVERT(varchar(20), @i));
                """, ("@jour", jour), ("@j", decision), ("@i", instance));
        foreach (var (f, instance, decision) in paires)
        {
            // La minute d'une decision suivante de la meme instance (le retrait du role d'une injonction, des mois apres) n'existait pas encore.
            await ExecuterSqlAsync(v3, "UPDATE v2.DECISION_JUDICIAIRE SET DCJDC_NUM_REPERTOIRE = NULL WHERE DCJDC_ID_INSTN = @i AND DCJDC_ID_DCJDC > @j", ("@i", instance), ("@j", decision));
            // Le type de la decision a perdu dans RIG_DEV sa nature de depot au coffre-fort et sa nature du Tribunal digital (NULL le 24/12/2026) : celles que RIG v2 a ecrites sur les courriers de cette signature.
            await ExecuterSqlAsync(v3, "UPDATE t SET R_TYPEDECISI_TYPE_DECISION_COFFRE = @c, R_TYPEDECISI_TRIBUNAL_DIGITAL_NATURE_DOC = @t FROM v2.TYPE_DECISION AS t JOIN v2.DECISION_JUDICIAIRE AS j ON j.DCJDC_TYPE_DECISION = t.R_TYPEDECISI_VALEUR WHERE j.DCJDC_ID_DCJDC = @j",
                ("@j", decision), ("@c", await ReglageDAlorsAsync("DMNED_CODE_CFECP", f)), ("@t", await ReglageDAlorsAsync("DMNED_TRIBUNAL_DIGITAL_NATURE_DOC", f)));
            // Un changement de juge : le changement redevient en attente, l'ancien juge en mission, le nouveau pas encore la.
            await ExecuterSqlAsync(v3, """
                DECLARE @pc int, @ancien int, @neuf int, @fonction varchar(10), @jour date = (SELECT DCJDC_DATE_PREVUE FROM v2.DECISION_JUDICIAIRE WHERE DCJDC_ID_DCJDC = @j);
                SELECT @pc = ETJCMA_ID_PRCLL, @ancien = ETJCMA_ID_JUG_A_REMPLACER, @neuf = ETJCMA_ID_JUG_NOUVEAU, @fonction = ETJCMA_TYPE_CHANGEMENT_JUGE FROM v2.ETRE_JUGE_COMM_EN_ATTENTE WHERE ETJCMA_ID_DCJDC = @j;
                IF @pc IS NOT NULL
                BEGIN
                    UPDATE v2.ETRE_JUGE_COMM_EN_ATTENTE SET ETJCMA_DATE_ORDOSIGN = NULL, ETJCMA_AUTEUR_ORDOSIGN = NULL WHERE ETJCMA_ID_DCJDC = @j;
                    DELETE FROM v2.ETRE_JUGE_COMM WHERE ETJCM_ID_PRCLL = @pc AND ETJCM_ID_JUG = @neuf AND ETJCM_FONCTION_PC = @fonction;
                    UPDATE v2.ETRE_JUGE_COMM SET ETJCM_FIN_MISSION = 0, ETJCM_DATE_FIN = NULL WHERE ETJCM_ID_PRCLL = @pc AND ETJCM_ID_JUG = @ancien AND ETJCM_FONCTION_PC = @fonction;
                END
                """, ("@j", decision));
        }
        async Task<object?> ReglageDAlorsAsync(string colonne, Dictionary<string, object?> f) =>
            (await LireAsync(v2, $"SELECT TOP (1) {colonne} AS v FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMND = @d AND {colonne} <> ''", ("@d", f["DMND_ID_DMND"]))).FirstOrDefault()?["v"];
        var borne = (await LireAsync(v3, "SELECT ISNULL(MAX(DMND_ID_DMND), 0) AS d, (SELECT ISNULL(MAX(EVNPR_ID_EVNPR), 0) FROM v2.EVENEMENT_PROCEDURE) AS e FROM v2.DEMANDE")).Single();

        // LE GESTE.
        using var http = new HttpClient { BaseAddress = new Uri(adresse), Timeout = TimeSpan.FromMinutes(5) };
        http.DefaultRequestHeaders.Add("X-RigV3-Compte", jeu.Compte);
        var ids = paires.Select(p => p.Decision.ToString(CultureInfo.InvariantCulture)).Distinct().ToArray();
        var reponse = await http.PostAsJsonAsync(RoutesEcransGeneres.GestesPour(jeu.Greffe, "PROC_ORDOSIGN"), new GesteEcran(TypeGeste.Agir, ids, new Dictionary<string, string>()) { Nom = "Signer la sélection" },
            new JsonSerializerOptions(JsonSerializerDefaults.Web));
        var texte = System.Text.RegularExpressions.Regex.Unescape(await reponse.Content.ReadAsStringAsync());
        sortie.WriteLine($"ORDOSIGN {idDemande} (validee le {jour:dd/MM/yyyy}, {ids.Length} decision(s)) : {(int)reponse.StatusCode}");
        sortie.WriteLine("  " + (texte.Length > 700 ? texte[..700] + "…" : texte));
        var neuves = await LireAsync(v3, "SELECT * FROM v2.DEMANDE WHERE DMND_ID_DMND > @n AND DMND_CODE_PROSS = 'ORDOSIGN' ORDER BY DMND_ID_DMND", ("@n", borne["d"]));
        if (!reponse.IsSuccessStatusCode || neuves.Count == 0) { sortie.WriteLine($"  ORDOSIGN {idDemande} : REFUSEE par la V3"); return 1; }

        var ecarts = 0;
        if (mere)
        {
            var neuveMere = neuves.Single(n => n["DMND_ID_DMND_MERE"] is null);
            ecarts += await ComparerTablesAsync(v2, v3, d, neuveMere, [Meme("DEMANDE", "DMND_ID_DMND = @d", "DMND_ID_DMND")], jour, sortie);
        }
        foreach (var (fille, instance, decision) in paires)
        {
            var neuve = neuves.FirstOrDefault(n => n["DMND_ID_DMND_MERE"] is not null && T(n, "DMND_NUM_INDICATIF") == T(fille, "DMND_NUM_INDICATIF") && T(n, "DMND_NOM") == T(fille, "DMND_NOM"))
                        ?? neuves.FirstOrDefault(n => n["DMND_ID_DMND_MERE"] is not null && T(n, "DMND_NUM_INDICATIF") == T(fille, "DMND_NUM_INDICATIF"));
            if (neuve is null) { ecarts++; sortie.WriteLine($"  ECART DEMANDE : {T(fille, "DMND_ID_DMND")} ({T(fille, "DMND_NUM_INDICATIF")}) sans demande en V3"); continue; }
            ecarts += await ComparerTablesAsync(v2, v3, fille, neuve,
            [
                Meme("DEMANDE", "DMND_ID_DMND = @d", "DMND_ID_DMND"),
                Meme("DOSSIER_DEMANDE", "DSSDM_ID_DMND = @d", "DSSDM_CODE_SEQUENCEUR") with { V2 = "DSSDM_CODE_SEQUENCEUR FROM dbo.DOSSIER_DEMANDE WHERE DSSDM_ID_DMND = @d", V3 = "DSSDM_CODE_SEQUENCEUR FROM v2.DOSSIER_DEMANDE WHERE DSSDM_ID_DMND = @d" },
            ], jour, sortie);
            const string colonnes = "SELECT DCJDC_DATE, DCJDC_NUM_REPERTOIRE, DCJDC_TYPE_DECISION, DCJDC_ETAT_REDACTION, DCJDC_ETAT_DIFFUSION, DCJDC_ETAT_STABILITE FROM";
            var (avant, apres) = ((await LireAsync(v2, $"{colonnes} dbo.DECISION_JUDICIAIRE WHERE DCJDC_ID_DCJDC = @j", ("@j", decision))).Single(), (await LireAsync(v3, $"{colonnes} v2.DECISION_JUDICIAIRE WHERE DCJDC_ID_DCJDC = @j", ("@j", decision))).Single());
            var (retardV2, retardV3) = ((jour - ((DateTime)avant["DCJDC_DATE"]!).Date).Days, (DateTime.Today - ((DateTime)apres["DCJDC_DATE"]!).Date).Days);
            if (retardV2 != retardV3) { ecarts++; sortie.WriteLine($"  ECART DECISION_JUDICIAIRE.DCJDC_DATE : V2 « {retardV2} jour(s) avant la signature », V3 « {retardV3} »"); }
            var (minuteV2, minuteV3) = (T(avant, "DCJDC_NUM_REPERTOIRE"), T(apres, "DCJDC_NUM_REPERTOIRE"));
            if (minuteV2.Length != minuteV3.Length) { ecarts++; sortie.WriteLine($"  ECART DECISION_JUDICIAIRE.DCJDC_NUM_REPERTOIRE : V2 « {minuteV2} », V3 « {minuteV3} »"); }
            // Les evenements de la signature : ceux que ses courriers citent, et ceux du jour lies a eux.
            var evenementsV2 = await LireAsync(v2, """
                SELECT * FROM dbo.EVENEMENT_PROCEDURE WHERE EVNPR_SURVENU = 1 AND EVNPR_NUMERO_SOURCE IN (SELECT DMNED_VALEUR_ID_SOURCE FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMND = @d AND DMNED_CODE_ENTITE_SOURCE = 'EVT_PROC')
                ORDER BY EVNPR_CODE_EVE_PRO
                """, ("@d", fille["DMND_ID_DMND"]));
            var evenementsV3 = await LireAsync(v3, "SELECT * FROM v2.EVENEMENT_PROCEDURE WHERE EVNPR_SURVENU = 1 AND EVNPR_ID_EVNPR > @e AND (EVNPR_ID_INSTN = @i OR EVNPR_NUMERO_SOURCE IN (SELECT DMNED_VALEUR_ID_SOURCE FROM v2.DEMANDE_EDITION WHERE DMNED_ID_DMND = @d AND DMNED_CODE_ENTITE_SOURCE = 'EVT_PROC')) ORDER BY EVNPR_CODE_EVE_PRO",
                ("@e", borne["e"]), ("@i", instance), ("@d", neuve["DMND_ID_DMND"]));
            if (evenementsV2.Count == 0) { sortie.WriteLine("  EVENEMENT_PROCEDURE : aucun courrier ne cite d'evenement en V2, non compare"); }
            else ecarts += await ComparerLignesAsync(v2, v3, jour, "EVENEMENT_PROCEDURE", evenementsV2, evenementsV3, sortie);
            ecarts += await ComparerEditionsAsync(v2, v3, fille, neuve, jour, sortie, ApresLaSignature);
        }
        sortie.WriteLine($"  ORDOSIGN {idDemande} : {ecarts} ecart(s)");
        return ecarts == 0 ? 0 : 4;
    }
}
