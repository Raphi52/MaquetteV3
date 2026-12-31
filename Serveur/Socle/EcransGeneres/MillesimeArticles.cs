using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// Le tarif de l'année d'un article tapé à la main dans une facture (lot 24 du plan-30d57fd7, 31/12/2026). RIG v2 2026.6.6,
/// ArticlesDataGridView.cs ConvertirCodeSaisiAuMillesime : le code passe à la période tarifaire des articles DÉJÀ présents (un 24-2 présent : 101
/// devient 24-1), sinon, pour un compte de procédure collective ou de prévention, à celle de la date de référence de la procédure ; sinon il est
/// gardé tel quel, comme le code sans correspondance, « LIBRE », ou dont l'article converti n'existe pas ou est en sommeil.
/// </summary>
internal static class MillesimeArticles
{
    /// <summary>Les articles <paramref name="saisis"/> au tarif de l'année ; <paramref name="presents"/> : les codes que la facture porte déjà, qui ne changent pas.</summary>
    internal static async Task<List<FacturationV2.ArticleDemande>> ConvertirAsync(GesteEnCours geste, IReadOnlyList<FacturationV2.ArticleDemande> saisis,
        IReadOnlyCollection<string> presents, int? idClient, CancellationToken ct)
    {
        DateTime? reference = null;
        foreach (var code in presents)
            if ((reference = await PeriodeAsync(geste, code, ct)) is not null) break;
        reference ??= await DateProcedureAsync(geste, idClient, ct);
        var convertis = new List<FacturationV2.ArticleDemande>();
        foreach (var a in saisis)
        {
            var code = a.Code;
            if (!code.StartsWith("LIBRE", StringComparison.Ordinal) && !presents.Contains(code))
            {
                // La première ligne tapée fixe la période des suivantes : dans RIG v2 elle est déjà dans le tableau quand on tape la deuxième.
                if (reference is { } date && await FacturationV2.CorrespondanceAsync(geste, code, date, ct) is { Length: > 0 } converti
                    && await ArticlesTarifaires.ArticleAsync(geste, converti, ct) is not null) code = converti;
                else reference ??= await PeriodeAsync(geste, code, ct);
            }
            convertis.Add(a with { Code = code });
        }
        return convertis;
    }

    /// <summary>GetPeriodeDesArticlesPresents : une date de la période tarifaire de l'article -- la veille de sa fin, aujourd'hui si elle court encore ;
    /// null si le code n'a pas de correspondance. Le code « remplaçant » appartient à la période de sa ligne, le code « remplacé » à la précédente.</summary>
    private static async Task<DateTime?> PeriodeAsync(GesteEnCours geste, string code, CancellationToken ct)
    {
        if (code.StartsWith("LIBRE", StringComparison.Ordinal) || !await DemandeClotureeV2.TableAsync(geste, "fac.CorrespondanceArticle", ct)) return null;
        await using var r = await geste.LireAsync("""
            WITH periodes AS (SELECT Id, DateFin, LAG(Id) OVER (ORDER BY DateDebut) AS Precedente, LAG(DateFin) OVER (ORDER BY DateDebut) AS FinPrecedente FROM fac.PeriodeTarif)
            SELECT TOP (1) CASE WHEN c.CodeArticle = @c THEN p.DateFin ELSE p.FinPrecedente END
            FROM fac.CorrespondanceArticle AS c INNER JOIN periodes AS p ON p.Id = c.IdPeriodeTarif
            WHERE c.CodeArticle = @c OR (c.CodeArticleRemplace = @c AND p.Precedente IS NOT NULL)
            ORDER BY CASE WHEN c.CodeArticle = @c THEN 0 ELSE 1 END, c.Id
            """, ct, new SqlParameter("@c", code));
        if (!await r.ReadAsync(ct)) return null;
        return r.IsDBNull(0) ? geste.Maintenant : r.GetDateTime(0).AddDays(-1);
    }

    /// <summary>GetDateReferenceComptePC : pour un compte de procédure, la première saisine de ses instances, sinon les dates de la procédure
    /// (ProcedureCollective.DateReferenceFacturation) ; pour une prévention, la saisine de sa première instance, sinon son ouverture.</summary>
    private static async Task<DateTime?> DateProcedureAsync(GesteEnCours geste, int? idClient, CancellationToken ct)
    {
        if (idClient is not { } client) return null;
        await using (var r = await geste.LireAsync("SELECT EstComptePc FROM fac.ClientNomme WHERE Id = @c", ct, new SqlParameter("@c", client)))
            if (!await r.ReadAsync(ct) || r.IsDBNull(0) || !r.GetBoolean(0)) return null;
        await using (var r = await geste.LireAsync("""
            SELECT TOP (1) COALESCE((SELECT MIN(i.DateSaisine) FROM pcol.Instance AS i WHERE i.IdProcedure = p.Id), p.DateRetablissementProfessionnel, p.DateSauvegarde,
                                    p.DateSortieCrise, p.DateOuverture, SYSDATETIME())
            FROM pcol.ProcedureCollective AS p WHERE p.IdClient = @c ORDER BY p.Id
            """, ct, new SqlParameter("@c", client)))
            if (await r.ReadAsync(ct)) return r.GetDateTime(0);
        await using (var r = await geste.LireAsync("""
            SELECT TOP (1) COALESCE((SELECT TOP (1) i.DateSaisine FROM pcol.Instance AS i WHERE i.IdPrevention = p.Id AND i.DateSaisine IS NOT NULL ORDER BY i.Id), p.DateOuverture, SYSDATETIME())
            FROM pcol.Prevention AS p WHERE p.IdClient = @c ORDER BY p.Id
            """, ct, new SqlParameter("@c", client)))
            if (await r.ReadAsync(ct)) return r.GetDateTime(0);
        return null;
    }
}
