using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// Les lignes de « Paraphe des livres » (PROC_PARAPH ; lot 7 du plan-9ec7f16d, 23/12/2026) : les demandes PARAPH, les plus récentes en tête, avec les numéros donnés aux livres et la
/// facture. L'écriture : EcrivainParaphes.cs.
/// </summary>
internal sealed class LecteurParaphes : ILecteurEcran
{
    public string Procedure => "PROC_PARAPH";

    private const string Requete = """
        SELECT TOP (@plafond) d.DMND_ID_DMND, d.DMND_NUM_DEMANDE, d.DMND_ETAT_DEMANDE, d.DMND_DATE_CREATION, d.DMND_NOM, p.Designation, p.Numeros, p.Livres, f.FACTU_NUMERO_FACTURE, COUNT(*) OVER () AS Total
        FROM v2.DEMANDE AS d
        OUTER APPLY (SELECT MAX(x.PRPH_DESIGNATION) AS Designation, STRING_AGG(x.PRPH_NUM_PARAPHE, ', ') WITHIN GROUP (ORDER BY x.PRPH_ID_PRPH) AS Numeros,
                            STRING_AGG(CONVERT(varchar(max), x.PRPH_LIBELLE), ', ') WITHIN GROUP (ORDER BY x.PRPH_ID_PRPH) AS Livres
                     FROM v2.PARAPHE AS x WHERE x.PRPH_ID_DMND = d.DMND_ID_DMND) AS p
        OUTER APPLY (SELECT TOP (1) y.FACTU_NUMERO_FACTURE FROM v2.FACTURE AS y WHERE y.FACTU_NUM_DEMANDE = d.DMND_NUM_DEMANDE) AS f
        WHERE d.DMND_CODE_PROSS = 'PARAPH' AND d.DMND_ETAT_DEMANDE <> 'X'
        ORDER BY d.DMND_DATE_CREATION DESC, d.DMND_ID_DMND DESC
        """;

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => LectureEcran.LireAsync(baseGreffe, Requete, r =>
        {
            string T(string c) => FormeLigne.Texte(r, c).Trim();
            var faite = T("DMND_ETAT_DEMANDE") is "V" or "T";
            return new LigneLue(T("Designation") is { Length: > 0 } nom ? nom : T("DMND_NOM") is { Length: > 0 } demande ? demande : $"Demande {T("DMND_NUM_DEMANDE")}",
                FormeLigne.Joindre(T("Numeros") is { Length: > 0 } n ? $"n° {n}" : null, T("Livres"), T("FACTU_NUMERO_FACTURE") is { Length: > 0 } f ? $"facture {f}" : null,
                    $"{(faite ? "paraphés" : "saisis")} le {FormeLigne.Date(FormeLigne.DateDe(r, "DMND_DATE_CREATION"))}"),
                faite ? "Paraphés" : "À reprendre", faite ? "Validee" : "EnCours", faite ? [0, 1, 2, 3] : [0]) { Id = T("DMND_ID_DMND") };
        }, ct, new SqlParameter("@plafond", plafond));
}
