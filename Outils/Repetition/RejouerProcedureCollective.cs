using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Repetition;

/// <summary>
/// REJOUER UNE VRAIE MODIFICATION DE PROCEDURE COLLECTIVE (MPC) DANS LA V3 et comparer (lot 33 du plan-9ec7f16d, 24/12/2026).
/// RIG v2 ouvre MPC sur la procedure (2P seule) ou sur une de ses instances (2J et 2P). Sur une instance, la V3 fait le meme geste dans la fiche de l'instance (PROC_MJUD, « Instances liees »,
/// LecteurProceduresCollectives.cs:95) : c'est elle qui est rejouee, et le code de la demande, MJUD au lieu de MPC, est un ecart dit.
/// Sur la procedure : l'evenement que la demande nomme (2V, ou celui de son depot 2D) ; quand elle ne nomme rien, la date de cessation des paiements, alteree d'abord puis ressaisie telle que RIG v2 l'a laissee.
/// </summary>
internal static partial class RejouerFormalite
{
    /// <summary>Rend 0 sans ecart, 4 avec, 1 si la V3 refuse, 2 pour une demande ou un jeu inutilisable.</summary>
    internal static async Task<int> ProcedureCollectiveAsync(int idDemande, string adresse, string fichier, TextWriter sortie, string? source)
    {
        if (await OuvrirJeuAsync(fichier, sortie, source ?? CopieDuJeu(fichier)) is not { } jeu) return 2;
        await using var v2 = jeu.V2;
        await using var v3 = jeu.V3;
        var d = (await LireAsync(v2, "SELECT * FROM dbo.DEMANDE WHERE DMND_ID_DMND = @d AND DMND_CODE_PROSS = 'MPC' AND DMND_ETAT_DEMANDE = 'V'", ("@d", idDemande))).SingleOrDefault();
        if (d is null) { sortie.WriteLine($"Refuse : {idDemande} n'est pas une modification de procedure validee de la copie."); return 2; }
        var jour = Convert.ToDateTime(d["DMND_DATE_VALIDATION"], CultureInfo.InvariantCulture).Date;
        async Task<int?> Lie(string sequenceur) => (await LireAsync(v2, "SELECT TRY_CONVERT(int, DSSDM_VALEUR_SEQUENCEUR) AS i FROM dbo.DOSSIER_DEMANDE WHERE DSSDM_ID_DMND = @d AND DSSDM_CODE_SEQUENCEUR = @c", ("@d", idDemande), ("@c", sequenceur))).FirstOrDefault()?["i"] as int?;
        var depot = await Lie("2D") is { } idDepot ? (await LireAsync(v2, "SELECT * FROM dbo.DEPOT_PC WHERE DPTPC_ID_DPTPC = @p", ("@p", idDepot))).SingleOrDefault() : null;
        var evenement = (await Lie("2V") ?? depot?["DPTPC_ID_EVNPR"] as int?) is { } idEvenement ? (await LireAsync(v2, "SELECT * FROM dbo.EVENEMENT_PROCEDURE WHERE EVNPR_ID_EVNPR = @e", ("@e", idEvenement))).SingleOrDefault() : null;
        // Le geste porte sur l'instance quand elle est nommee et que l'evenement, s'il y en a un, n'est pas celui de la procedure.
        if (await Lie("2J") is not null && (evenement is null || evenement["EVNPR_ID_INSTN"] is not null)) return await ModifierInstanceAsync(jeu, d, adresse, sortie);
        if (await Lie("2P") is not { } pc) { sortie.WriteLine($"MPC {idDemande} : ni instance ni procedure."); return 2; }
        var p = (await LireAsync(v2, "SELECT * FROM dbo.PROCEDURE_COLLECTIVE WHERE PRCLL_ID_PRCLL = @p", ("@p", pc))).Single();

        var valeurs = new Dictionary<string, string>(StringComparer.Ordinal);
        string quoi;
        if (evenement is not null)
        {
            await ExecuterSqlAsync(v3, "UPDATE v2.EVENEMENT_PROCEDURE SET EVNPR_ID_PRCLL = (SELECT TOP (1) PRCLL_ID_PRCLL FROM v2.PROCEDURE_COLLECTIVE WHERE PRCLL_ID_PRCLL <> @p ORDER BY PRCLL_ID_PRCLL) WHERE EVNPR_ID_EVNPR = @e", ("@p", pc), ("@e", evenement["EVNPR_ID_EVNPR"]));
            valeurs[GesteEcran.Cle("Événements", "Code de l'évènement survenu")] = T(evenement, "EVNPR_CODE_EVE_PRO");
            valeurs[GesteEcran.Cle("Événements", "Date de l'évènement survenu")] = Decalee(evenement["EVNPR_DATE"], jour);
            quoi = $"evenement {T(evenement, "EVNPR_CODE_EVE_PRO")}{(depot is null ? "" : $" et son depot {T(depot, "DPTPC_CATEGORIE_DEPOT")}")}";
        }
        else
        {
            await ExecuterSqlAsync(v3, "UPDATE v2.PROCEDURE_COLLECTIVE SET PRCLL_DATE_CESS_PAIEMENT = ISNULL(DATEADD(day, 1, PRCLL_DATE_CESS_PAIEMENT), PRCLL_DATE_OUVERTURE) WHERE PRCLL_ID_PRCLL = @p", ("@p", pc));
            valeurs[GesteEcran.Cle("Procédure", "Date de cessation des paiements")] = p["PRCLL_DATE_CESS_PAIEMENT"] is DateTime c ? c.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : "";
            quoi = "rien de nomme par la demande : la date de cessation des paiements est ressaisie";
        }
        await ExecuterSqlAsync(v3, """
            UPDATE v2.DEMANDE SET DMND_EN_COURS = 0, DMND_ETAT_DEMANDE = CASE WHEN DMND_ETAT_DEMANDE IN ('W', 'I', 'N') THEN 'V' ELSE DMND_ETAT_DEMANDE END
            WHERE DMND_ID_DMND IN (SELECT DSSDM_ID_DMND FROM v2.DOSSIER_DEMANDE WHERE DSSDM_CODE_SEQUENCEUR = '2P' AND DSSDM_VALEUR_SEQUENCEUR = CONVERT(varchar(20), @p))
            """, ("@p", pc));
        var borne = (await LireAsync(v3, "SELECT (SELECT MAX(DMND_ID_DMND) FROM v2.DEMANDE) AS d, (SELECT MAX(EVNPR_ID_EVNPR) FROM v2.EVENEMENT_PROCEDURE) AS e, (SELECT MAX(DPTPC_ID_DPTPC) FROM v2.DEPOT_PC) AS p")).Single();

        using var http = new HttpClient { BaseAddress = new Uri(adresse), Timeout = TimeSpan.FromMinutes(5) };
        http.DefaultRequestHeaders.Add("X-RigV3-Compte", jeu.Compte);
        var reponse = await http.PostAsJsonAsync(RoutesEcransGeneres.GestesPour(jeu.Greffe, "PROC_MPC"), new GesteEcran(TypeGeste.Enregistrer, [$"P-{pc}"], valeurs), new JsonSerializerOptions(JsonSerializerDefaults.Web));
        var texte = System.Text.RegularExpressions.Regex.Unescape(await reponse.Content.ReadAsStringAsync());
        sortie.WriteLine($"MPC {idDemande} (procedure {T(p, "PRCLL_NUM_PC")}, {quoi}, validee le {jour:dd/MM/yyyy}) : {(int)reponse.StatusCode}");
        sortie.WriteLine("  " + (texte.Length > 700 ? texte[..700] + "…" : texte));
        if (!reponse.IsSuccessStatusCode) { sortie.WriteLine($"  MPC {idDemande} : REFUSEE par la V3"); return 1; }
        var ecarts = 0;
        var neuve = (await LireAsync(v3, "SELECT TOP (1) * FROM v2.DEMANDE WHERE DMND_ID_DMND > @n AND DMND_CODE_PROSS = 'MPC' ORDER BY DMND_ID_DMND", ("@n", borne["d"]))).SingleOrDefault();
        if (neuve is null) { ecarts++; sortie.WriteLine("  ECART DEMANDE : 1 ligne(s) en V2, 0 en V3"); }
        else
        {
            ecarts += await ComparerTablesAsync(v2, v3, d, neuve,
            [
                Meme("DEMANDE", "DMND_ID_DMND = @d", "DMND_ID_DMND"),
                Meme("DOSSIER_DEMANDE", "", "DSSDM_CODE_SEQUENCEUR") with { V2 = "DSSDM_CODE_SEQUENCEUR FROM dbo.DOSSIER_DEMANDE WHERE DSSDM_ID_DMND = @d", V3 = "DSSDM_CODE_SEQUENCEUR FROM v2.DOSSIER_DEMANDE WHERE DSSDM_ID_DMND = @d" },
                Meme("ARRIVEE", "ARRV_ID_ARRV = (SELECT DMND_ID_ARRV FROM {DEMANDE} WHERE DMND_ID_DMND = @d)", "ARRV_ID_ARRV"),
                Meme("FACTURE", "FACTU_NUM_DEMANDE = @n", "FACTU_NUMERO_FACTURE"), Meme("ARTICLE_UTILISE", "ARTUT_NUM_DEMANDE = @n", "ARTUT_CODE_ARTICLE"),
            ], jour, sortie);
            ecarts += await ComparerEditionsAsync(v2, v3, d, neuve, jour, sortie, ApresLaSignature);
        }
        if (evenement is not null) ecarts += await ComparerEvenementAsync(v2, v3, evenement, depot, borne, jour, sortie);
        sortie.WriteLine($"  MPC {idDemande} : {ecarts} ecart(s)");
        return ecarts == 0 ? 0 : 4;
    }
}
