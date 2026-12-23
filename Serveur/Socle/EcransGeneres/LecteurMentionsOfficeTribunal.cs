using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Mentions d'office du tribunal » (PROC_EDI_MOF) : les mentions et radiations d'office qu'un évènement de procédure collective demande au registre
/// (v2.EDI_MOF). Lot 9 du plan-9ec7f16d, 23/12/2026. Le geste et ses sources : EcrivainMentionsOfficeTribunal.cs.
///
/// FILTRE : ce qui attend -- le plus ancien d'abord --, puis ce qui a été inscrit dans les trente derniers jours, pour le relire ; une ligne dont l'évènement
/// est supprimé (EDIMOF_EP_SUPPRIME) n'est montrée que si elle a été inscrite. GROUPES : « Radiations » (R, CR), « Mentions » (C).
/// RÈGLE D'ÉTAT : générée (EDIMOF_XML_GENERE) -> Validee « Inscrite » ; date d'effet à venir -> EnAttente « À venir » ; sinon AFaire « À inscrire ».
/// </summary>
internal sealed class LecteurMentionsOfficeTribunal : ILecteurEcran
{
    public string Procedure => "PROC_EDI_MOF";

    internal const string Radiations = "Radiations", Mentions = "Mentions";

    private const string Requete = """
        SELECT TOP (@plafond) m.EDIMOF_ID_EDIMOF, m.EDIMOF_NUM_GESTION, m.EDIMOF_NUM_PC, m.EDIMOF_DATE_EFFET, m.EDIMOF_TYPE_MOF, m.EDIMOF_XML_GENERE, m.EDIMOF_DATE_EXTRACTION,
               c.R_CODEEVEPRO_LIBELLE_ECRAN AS Evenement, e.Denomination, e.Patronyme, e.Prenom, COUNT(*) OVER () AS Total,
               CASE WHEN m.EDIMOF_DATE_EFFET > @aujourdhui THEN 1 ELSE 0 END AS AVenir
        FROM v2.EDI_MOF AS m
        LEFT JOIN v2.CODE_EVE_PRO AS c ON c.R_CODEEVEPRO_VALEUR = m.EDIMOF_CODE_EVE_PRO
        OUTER APPLY (SELECT TOP (1) i.Denomination, i.Patronyme, i.Prenom FROM rcs.Dossier AS d JOIN rcs.Identite AS i ON i.Id = d.IdIdentite
                     WHERE d.Genre = 'Rcs' AND d.NumeroGestion = m.EDIMOF_NUM_GESTION ORDER BY d.Id) AS e
        WHERE (ISNULL(m.EDIMOF_XML_GENERE, 0) = 0 AND ISNULL(m.EDIMOF_EP_SUPPRIME, 0) = 0)
           OR (m.EDIMOF_XML_GENERE = 1 AND m.EDIMOF_DATE_EXTRACTION >= DATEADD(day, -30, @aujourdhui))
        ORDER BY ISNULL(m.EDIMOF_XML_GENERE, 0), CASE WHEN m.EDIMOF_XML_GENERE = 1 THEN NULL ELSE m.EDIMOF_DATE_EFFET END, m.EDIMOF_DATE_EXTRACTION DESC, m.EDIMOF_ID_EDIMOF
        """;

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => LectureEcran.LireAsync(baseGreffe, Requete, Ligne, ct, new SqlParameter("@plafond", plafond),
            new SqlParameter("@aujourdhui", System.Data.SqlDbType.DateTime) { Value = aujourdhui });

    private static LigneLue Ligne(SqlDataReader r)
    {
        var gestion = FormeLigne.NumeroGestion(FormeLigne.Texte(r, "EDIMOF_NUM_GESTION"));
        var designation = FormeLigne.Texte(r, "Denomination") is { Length: > 0 } pm ? pm : $"{FormeLigne.Texte(r, "Patronyme")} {FormeLigne.Texte(r, "Prenom")}".Trim();
        var inscrite = r["EDIMOF_XML_GENERE"] is true;
        var effet = FormeLigne.Date(FormeLigne.DateDe(r, "EDIMOF_DATE_EFFET"));
        var type = FormeLigne.Texte(r, "EDIMOF_TYPE_MOF").Trim();
        return new LigneLue(designation.Length > 0 ? designation : $"Dossier {gestion}",
            FormeLigne.Joindre($"Dossier {gestion}", $"procédure {FormeLigne.Texte(r, "EDIMOF_NUM_PC")}", FormeLigne.Texte(r, "Evenement"),
                type == "CR" ? "mention puis radiation" : null,
                inscrite ? $"inscrite le {FormeLigne.Date(FormeLigne.DateDe(r, "EDIMOF_DATE_EXTRACTION"))}" : $"effet au {effet}"),
            type is "R" or "CR" ? Radiations : Mentions, inscrite ? "Validee" : Convert.ToInt32(r["AVenir"], CultureInfo.InvariantCulture) == 1 ? "EnAttente" : "AFaire", inscrite ? [0, 1, 2] : [])
        { Id = r.GetInt32(0).ToString(CultureInfo.InvariantCulture) };
    }
}
