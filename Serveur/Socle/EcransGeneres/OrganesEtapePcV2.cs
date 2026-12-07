using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;
using static RigV3.Serveur.Socle.EcransGeneres.LecteurProceduresCollectives;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// La section « Organes » de la fiche PROC_MPC (lot 30 du plan-0b5d53ce, 07/12/2026) : les organes d'une PC ou d'une prévention (juges,
/// mandataires, administrateur), lus dans ETRE_JUGE_COMM (ETJCM_ID_PRCLL / ETJCM_ID_PREVE) et GERER_PC (GRRPC_ID_PRCLL / GRRPC_ID_PREVE), et
/// modifiés comme la grille d'organes de RIG v2 : un ajout (« FONCTION ABREGE [MISSION] ») et une fin de mission (« FONCTION ABREGE »).
///
/// SOURCE (ancien RIG) : PROC_MPC.cs:322-386 (la PC : EtapePcOrganes, MetierBase = la PC ; :387-450 : la prévention, EtapePcOrganes = la
/// prévention) ; ETP_ORGANES_PC/OPE_ORGANES_PC.cs (les juges JC, JCT, JCS et JCP, les mandataires LIQ, RDC, LQJ, MDJ, MJ, COP, ADJ, CEP, MAH,
/// CON, l'intervenant), chacun avec son ajout et sa fin de mission. La grille elle-même (ajout, fin de mission, validation des fonctions,
/// des abrégés et des missions) est DepotsPcV2.OrganesAsync et EcrireOrganesAsync, déjà au point pour un dépôt d'évènement : la fiche la
/// reprend telle quelle (même message, même trace).
///
/// LA DATE DE LA MISSION : RIG v2 saisit une date de début (GRRPC_DATE_DEBUT / ETJCM_DATE_DEBUT, à l'ajout) ou de fin (GRRPC_DATE_FIN /
/// ETJCM_DATE_FIN, à la fin de mission) ; la fiche n'a qu'un champ, qui vaut pour les deux saisies du geste.
/// </summary>
internal static class OrganesEtapePcV2
{
    /// <summary>La section de la fiche, son tableau (une ligne par organe) et ses saisies.</summary>
    internal const string Section = "Organes", ChampOrganes = "Organes de la procédure", ChampAjouter = "Ajouter un organe",
                          ChampTerminer = "Terminer la mission", ChampDate = "Date de la mission";

    /// <summary>Les trois saisies de la section, comme clés « Section › Libellé » (GesteEcran.Cle).</summary>
    internal static readonly string[] Saisies = [GesteEcran.Cle(Section, ChampAjouter), GesteEcran.Cle(Section, ChampTerminer), GesteEcran.Cle(Section, ChampDate)];

    /// <summary>Un organe de la PC ou de la prévention : son identifiant (ETJCM_ID_ETJCM ou GRRPC_ID_GRRPC), sa fonction, l'abrégé de la personne,
    /// sa mission (administrateur seulement), sa fin de mission et sa date de fin.</summary>
    internal sealed record Organe(int Id, bool Juge, string Fonction, string Abrege, string? Mission, bool FinMission, DateTime? DateFin, short? Ordre);

    /// <summary>Les organes de la PC ou de la prévention : les juges d'abord, puis les mandataires, chacun dans l'ordre de sa fonction.</summary>
    internal static async Task<IReadOnlyList<Organe>> LireAsync(SqlConnection cn, SqlTransaction? tx, ProcedureLue p, CancellationToken ct)
    {
        var porteur = p.Pc ? "PRCLL" : "PREVE";
        var organes = new List<Organe>();
        var juges = $"""
            SELECT ej.ETJCM_ID_ETJCM AS Id, ej.ETJCM_FONCTION_PC AS Fonction, j.JUG_ABREGE AS Abrege, ej.ETJCM_FIN_MISSION AS FinMission,
                   ej.ETJCM_DATE_FIN AS DateFin, ej.ETJCM_NUM_ORDRE AS Ordre
            FROM v2.ETRE_JUGE_COMM AS ej JOIN v2.JUGE AS j ON j.JUG_ID_JUG = ej.ETJCM_ID_JUG
            WHERE ej.ETJCM_ID_{porteur} = @id ORDER BY ej.ETJCM_FONCTION_PC, ej.ETJCM_NUM_ORDRE, ej.ETJCM_ID_ETJCM
            """;
        var mandataires = $"""
            SELECT g.GRRPC_ID_GRRPC AS Id, g.GRRPC_FONCTION_PC AS Fonction, m.MNDPC_ABREGE AS Abrege, g.GRRPC_CODE_MISSION AS Mission,
                   g.GRRPC_FIN_MISSION AS FinMission, g.GRRPC_DATE_FIN AS DateFin, g.GRRPC_NUM_ORDRE AS Ordre
            FROM v2.GERER_PC AS g JOIN v2.MANDATAIRE_PC AS m ON m.MNDPC_ID_MNDPC = g.GRRPC_ID_MNDPC
            WHERE g.GRRPC_ID_{porteur} = @id ORDER BY g.GRRPC_FONCTION_PC, g.GRRPC_NUM_ORDRE, g.GRRPC_ID_GRRPC
            """;
        foreach (var (sql, juge) in new[] { (juges, true), (mandataires, false) })
        {
            LectureV2.ExigerLecture(sql);
            await using var cmd = new SqlCommand(sql, cn, tx);
            cmd.Parameters.AddWithValue("@id", p.Id);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
                organes.Add(new(Convert.ToInt32(r["Id"], CultureInfo.InvariantCulture), juge, FormeLigne.Texte(r, "Fonction"), FormeLigne.Texte(r, "Abrege"),
                    juge ? null : FormeLigne.Texte(r, "Mission") is { Length: > 0 } m ? m : null, r["FinMission"] is true,
                    FormeLigne.DateDe(r, "DateFin"), r["Ordre"] is short o ? o : null));
        }
        return organes;
    }

    /// <summary>Les lignes du tableau de la fiche : n°, fonction, abrégé, mission, fin de mission (« oui »), date de fin.</summary>
    internal static string[][] Lignes(IReadOnlyList<Organe> organes)
        => [.. organes.Select((o, k) => new[]
        {
            (k + 1).ToString(CultureInfo.InvariantCulture), o.Fonction, o.Abrege, o.Mission ?? "", FormeLigne.Case(o.FinMission), FormeLigne.Date(o.DateFin),
        })];
}
