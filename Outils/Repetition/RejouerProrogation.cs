using System.Globalization;
using Microsoft.Data.SqlClient;

namespace RigV3.Repetition;

/// <summary>
/// UNE PROROGATION DU DELAI D'ASSEMBLEE (DPR) REJOUEE (lot 4 du plan-30d57fd7, 28/12/2026). Dans RIG v2, les 206 DPR valides depuis 2025 naissent de la signature d'une ordonnance
/// (CreerDepotInduitOPE, OPE_LISTE_ORDONNANCES.cs:5028-5150), aucun n'est saisi. Le rejeu detache donc l'action de RIG v2 de son instance, remet l'exercice avant sa prorogation, signe
/// l'ordonnance par l'ecran « Ordonnances à signer » (<see cref="SignatureAsync"/>), puis compare le depot que la V3 a induit : demande, action, depot, evenement, pieces, exercice, arrivee, editions.
/// </summary>
internal static partial class RejouerFormalite
{
    private static readonly Table[] TablesProrogation =
    [
        Meme("DEMANDE", "DMND_ID_DMND = @d", "DMND_ID_DMND"),
        // Son dossier et son action, que RIG v2 range dans DEMANDE (compares ci-dessus), sont des objets de la demande en V3 : restent les objets judiciaires (« 2... »).
        Meme("DOSSIER_DEMANDE", "DSSDM_ID_DMND = @d AND DSSDM_CODE_SEQUENCEUR LIKE '2%'", "DSSDM_CODE_SEQUENCEUR"),
        Meme("ARRIVEE", "ARRV_ID_ARRV = (SELECT DMND_ID_ARRV FROM {DEMANDE} WHERE DMND_ID_DMND = @d)", "ARRV_ID_ARRV"),
        Meme("ACTION_RCS", "ACTRC_ID_ACTRC = @a", "ACTRC_ID_ACTRC"),
        Meme("DEPOT_RCS", "DPTRC_ID_DPTRC IN " + De(UneAction, "ACTRC_ID_DPTRC"), "DPTRC_ID_DPTRC"),
        Meme("EVENEMENT_RCS", "EVNRC_ID_ACTRC = @a", "EVNRC_NUM_ORDRE"),
        Meme("ACTE_DEPOSE", "ACTDP_ID_DPTRC IN " + De(UneAction, "ACTRC_ID_DPTRC"), "ACTDP_ABREGE_PIECE"),
        Meme("EXERCICE", "EXRCC_ID_EXRCC IN (SELECT DPTRC_ID_EXRCC FROM {DEPOT_RCS} WHERE DPTRC_ID_DPTRC IN " + De(UneAction, "ACTRC_ID_DPTRC") + ")", "EXRCC_ID_EXRCC"),
        Meme("BODACC", "BDCCR_ID_BDCRC IN " + De(UneAction, "ACTRC_ID_BDCRC"), "BDCCR_ID_BDCRC"),
        Meme("FACTURE", "FACTU_NUM_DEMANDE = @n", "FACTU_NUMERO_FACTURE"),
        Meme("LIGNE_EDITION", "LGEDT_ID_DMND = @d", "LGEDT_NUM_ORDRE, LGEDT_CODE_MODELE_DOC"),
    ];

    /// <summary>Rend 0 sans ecart, 4 avec, 1 si la V3 refuse ou n'induit pas le depot, 2 pour une demande ou un jeu inutilisable. Les ecarts de la signature elle-meme (ORDOSIGN) se disent a part.</summary>
    internal static async Task<int> ProrogationAsync(int idDemande, string adresse, string fichier, TextWriter sortie, string? source)
    {
        if (await OuvrirJeuAsync(fichier, sortie, source ?? CopieDuJeu(fichier)) is not { } jeu) return 2;
        await using var v2 = jeu.V2;
        await using var v3 = jeu.V3;
        var d = (await LireAsync(v2, "SELECT * FROM dbo.DEMANDE WHERE DMND_ID_DMND = @d AND DMND_CODE_PROSS = 'DPR' AND DMND_ETAT_DEMANDE = 'V'", ("@d", idDemande))).SingleOrDefault();
        var instance = d is null ? null : (await LireAsync(v2, "SELECT ACTRC_ID_INSTN AS i FROM dbo.ACTION_RCS WHERE ACTRC_ID_ACTRC = @a", ("@a", d["DMND_ID_ACTRC"]))).SingleOrDefault()?["i"];
        var signature = instance is null ? null : (await LireAsync(v2, """
            SELECT TOP (1) q.DMND_ID_DMND AS i FROM dbo.DOSSIER_DEMANDE AS s JOIN dbo.DEMANDE AS q ON q.DMND_ID_DMND = s.DSSDM_ID_DMND
            WHERE s.DSSDM_CODE_SEQUENCEUR = '2J' AND s.DSSDM_VALEUR_SEQUENCEUR = CONVERT(varchar(20), @i) AND q.DMND_CODE_PROSS = 'ORDOSIGN' AND q.DMND_ETAT_DEMANDE = 'V' AND q.DMND_ID_DMND < @d
            ORDER BY q.DMND_ID_DMND DESC
            """, ("@i", instance), ("@d", idDemande))).SingleOrDefault()?["i"];
        if (d is null || signature is null) { sortie.WriteLine($"Refuse : {idDemande} n'est pas une prorogation validee nee d'une signature que le jeu contient."); return 2; }
        var jour = Convert.ToDateTime(d["DMND_DATE_VALIDATION"], CultureInfo.InvariantCulture).Date;

        // L'AVANT : l'instance sans son action du registre, l'exercice avant sa prorogation (la limite legale : cloture + 6 mois pour l'assemblee, + 7 pour le depot).
        await ExecuterSqlAsync(v3, """
            UPDATE x SET EstAssembleeProrogee = 0, DateLimiteAssemblee = DATEADD(month, 6, x.DateCloture), DateLimiteDepot = DATEADD(month, 7, x.DateCloture)
            FROM rcs.Exercice AS x JOIN rcs.Depot AS p ON p.IdExercice = x.Id JOIN rcs.Action AS a ON a.IdDepot = p.Id WHERE a.IdInstance = @i;
            UPDATE rcs.Action SET IdInstance = NULL WHERE IdInstance = @i;
            """, ("@i", instance));
        var borne = (await LireAsync(v3, "SELECT ISNULL(MAX(DMND_ID_DMND), 0) AS d FROM {DEMANDE}")).Single()["d"];

        var signee = await SignatureAsync(Convert.ToInt32(signature, CultureInfo.InvariantCulture), adresse, fichier, sortie, source);
        var neuve = (await LireAsync(v3, "SELECT * FROM {DEMANDE} WHERE DMND_ID_DMND > @n AND DMND_CODE_PROSS = 'DPR' ORDER BY DMND_ID_DMND", ("@n", borne))).SingleOrDefault();
        sortie.WriteLine($"DPR {idDemande} (valide le {jour:dd/MM/yyyy}), ne de la signature {signature} (elle-meme : code {signee})");
        if (neuve is null) { sortie.WriteLine($"  DPR {idDemande} : aucun depot induit par la V3"); return 1; }

        var ecarts = await ComparerTablesAsync(v2, v3, d, neuve, TablesProrogation, jour, sortie);
        await using var rigDev = new SqlConnection(Source);
        await rigDev.OpenAsync();
        // Un depot posterieur sur le meme exercice remet dans RIG v2 le delai ordinaire : l'etat d'aujourd'hui n'est plus celui du geste. La V3 se compare alors aux dates demandees au juge (chef PROAG).
        if ((await LireAsync(v3, """
                SELECT x.DateLimiteAssemblee AS ago, x.DateLimiteDepot AS dep, c.CHFDM_DATE_2 AS voulue FROM rcs.Exercice AS x JOIN rcs.Depot AS p ON p.IdExercice = x.Id JOIN rcs.Action AS a ON a.IdDepot = p.Id
                CROSS JOIN v2.CHEF_DEMANDE AS c WHERE a.IdInstance = @i AND c.CHFDM_ID_INSTN = @i AND c.CHFDM_CODE_CHEF = 'PROAG'
                """, ("@i", instance))).SingleOrDefault() is { } x3 && x3["ago"] is DateTime ago && x3["dep"] is DateTime limite && x3["voulue"] is DateTime voulue
            && (await LireAsync(rigDev, """
                SELECT TOP (1) l.DPTRC_ID_DPTRC AS n, y.EXRCC_DATE_LIMITE_AGO AS ago, y.EXRCC_LIMITE_DEPOT AS dep FROM dbo.ACTION_RCS AS a JOIN dbo.DEPOT_RCS AS p ON p.DPTRC_ID_DPTRC = a.ACTRC_ID_DPTRC
                JOIN dbo.DEPOT_RCS AS l ON l.DPTRC_ID_EXRCC = p.DPTRC_ID_EXRCC AND l.DPTRC_ID_DPTRC > p.DPTRC_ID_DPTRC JOIN dbo.EXERCICE AS y ON y.EXRCC_ID_EXRCC = p.DPTRC_ID_EXRCC WHERE a.ACTRC_ID_ACTRC = @a
                """, ("@a", d["DMND_ID_ACTRC"]))).SingleOrDefault() is { } apres
            && ago.Date == voulue.Date && limite.Date == voulue.Date.AddMonths(2))
        {
            var changees = (Equals(apres["ago"], ago) ? 0 : 1) + (Equals(apres["dep"], limite) ? 0 : 1);
            if (changees > 0) sortie.WriteLine($"  EXPLIQUE EXERCICE : les {changees} date(s) ci-dessus, remises au delai ordinaire par le depot posterieur {apres["n"]} ; la V3 ecrit bien l'assemblee demandee au juge ({voulue:dd/MM/yyyy}) et le depot deux mois apres");
            ecarts -= changees;
        }
        // La premiere ordonnance du lot signe : la seule dont RIG v2 ouvre la ligne au tableau des editions, donc la seule dont il relit le destinataire. Un lot = des ORDOSIGN creees et validees a la suite.
        var premiereDuLot = (await LireAsync(rigDev, """
            SELECT TOP (1) 1 AS n FROM dbo.DEMANDE AS x JOIN dbo.DEMANDE AS moi ON moi.DMND_ID_DMND = @d
            WHERE x.DMND_CODE_PROSS IN ('DPR', 'ORDOSIGN') AND x.DMND_ID_DMND < @s AND x.DMND_DATE_CREATION > DATEADD(second, -30, moi.DMND_DATE_CREATION) AND x.DMND_DATE_VALIDATION > DATEADD(second, -30, moi.DMND_DATE_VALIDATION)
            """, ("@d", idDemande), ("@s", signature))).Count == 0;
        _excuserEdition = async (colonne, nee, ecrite) => colonne switch
        {
            "DMNED_BATCH_POST_EDITION" when T(nee, colonne).Length == 0 => "RIG v2 l'efface une fois le traitement lance (DemandeEdition.cs:1462)",
            "DMNED_TYPE_DESTINATAIRE" or "DMNED_REFERENCE_DESTINATAIRE" when !premiereDuLot => "ordonnance signee a la suite d'une autre : RIG v2 n'ouvre au tableau des editions que la premiere, et ne relit le destinataire que d'elle",
            _ => await ExcuserSignatureAsync(rigDev, colonne, nee, ecrite, "DPR"),
        };
        try { ecarts += await ComparerEditionsAsync(v2, v3, d, neuve, jour, sortie); }
        finally { _excuserEdition = null; }
        sortie.WriteLine($"  DPR {idDemande} : {ecarts} ecart(s)");
        return ecarts == 0 ? 0 : 4;
    }
}
