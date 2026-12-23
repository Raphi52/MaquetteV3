using System.Globalization;
using Microsoft.Data.SqlClient;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// La lecture d'un ARTICLE tarifaire de RIG v2 pour la facturation (FacturationV2.cs, EcransMain/GuichetCommandesWeb.cs) : l'article
/// en vigueur par son code, ses charges (DE, IN, BO) et son taux de TVA. Sortie le 03/12/2026 (conv-2336) d'EcrivainBornes.cs,
/// supprime avec l'ecran « Bornes d'accueil » retire de la V3.
/// </summary>
internal static class ArticlesTarifaires
{
    internal readonly record struct ArticleLu(int Id, string Type, decimal PrixUnitaire);

    /// <summary>Article.GetArticle(code, maintenant, greffe, false) (Article.cs:185-199).</summary>
    internal static Task<ArticleLu?> ArticleAsync(GesteEnCours geste, string code, CancellationToken ct)
        => ArticleAsync(geste.Base, geste.Transaction, geste.Maintenant, code, ct);

    private static async Task<ArticleLu?> ArticleAsync(SqlConnection cnx, SqlTransaction? tx, DateTime le, string code, CancellationToken ct)
    {
        await using var r = await LecteurArticles.Lire(cnx, tx, """
            SELECT TOP (1) ARTCL_ID_ARTCL, ARTCL_TYPE_ARTICLE, ARTCL_PRIX_UHT FROM v2.ARTICLE
            WHERE ARTCL_CODE_ARTICLE_RIG = @code AND ARTCL_DATE_APPLICATION <= @le AND ARTCL_STATUT = 'A'
            ORDER BY ARTCL_DATE_APPLICATION DESC
            """, ct, new SqlParameter("@code", code), new SqlParameter("@le", le));
        if (!await r.ReadAsync(ct)) return null;
        return new ArticleLu(r.GetInt32(0), r.IsDBNull(1) ? "" : r.GetString(1).Trim(), r.IsDBNull(2) ? 0m : r.GetDecimal(2));
    }

    /// <summary>Article.ConstruitRequete (Article.cs:655-667) : la charge d'un type (DE, IN, BO) de la composition, la plus recente par
    /// identifiant, deja appliquee et active ; son prix unitaire, ou 0.</summary>
    internal static Task<double> ChargeAsync(GesteEnCours geste, int id, string type, CancellationToken ct) => ChargeAsync(geste.Base, geste.Transaction, geste.Maintenant, id, type, ct);

    private static async Task<double> ChargeAsync(SqlConnection cnx, SqlTransaction? tx, DateTime le, int id, string type, CancellationToken ct)
    {
        await using var r = await LecteurArticles.Lire(cnx, tx, """
            SELECT TOP (1) a.ARTCL_PRIX_UHT FROM v2.ARTICLE AS a INNER JOIN v2.ARTICLE_COMPOSITION AS c ON a.ARTCL_ID_ARTCL = c.X_ARTCP_ID_ARTCL_FILS
            WHERE c.X_ARTCP_ID_ARTCL_PERE = @id AND a.ARTCL_TYPE_ARTICLE = @type AND a.ARTCL_DATE_APPLICATION <= @le AND a.ARTCL_STATUT = 'A'
            ORDER BY a.ARTCL_ID_ARTCL DESC
            """, ct, new SqlParameter("@id", id), new SqlParameter("@type", type), new SqlParameter("@le", le));
        return await r.ReadAsync(ct) && !r.IsDBNull(0) ? (double)r.GetDecimal(0) : 0;
    }

    /// <summary>Article.BaseRetournerTauxTVA (Article.cs:669-693) : le taux du groupe de l'article ; s'il n'est pas nul, le taux normal
    /// en vigueur le remplace (le plus recent deja applique, hors codes « D… », non nul).</summary>
    internal static Task<double> TauxTvaAsync(GesteEnCours geste, int id, CancellationToken ct) => TauxTvaAsync(geste.Base, geste.Transaction, geste.Maintenant, id, ct);

    private static async Task<double> TauxTvaAsync(SqlConnection cnx, SqlTransaction? tx, DateTime le, int id, CancellationToken ct)
    {
        double taux = 0;
        await using (var r = await LecteurArticles.Lire(cnx, tx, """
                         SELECT TOP (1) t.ARTTV_TAUX_TVA FROM v2.ARTICLE_TVA AS t
                         INNER JOIN v2.ARTICLE_GROUPE AS g ON t.ARTTV_ID_ARTTV = g.ARTGR_ID_ARTTV
                         INNER JOIN v2.ARTICLE AS a ON g.ARTGR_ID_ARTGR = a.ARTCL_ID_ARTGR
                         WHERE a.ARTCL_ID_ARTCL = @id AND t.ARTTV_DATE_APPLICATION <= @le
                         ORDER BY t.ARTTV_ID_ARTTV DESC
                         """, ct, new SqlParameter("@id", id), new SqlParameter("@le", le)))
            if (await r.ReadAsync(ct) && !r.IsDBNull(0)) taux = Convert.ToDouble(r.GetValue(0), CultureInfo.InvariantCulture);
        if (taux <= 0) return taux;
        await using (var r = await LecteurArticles.Lire(cnx, tx, """
                         SELECT TOP (1) ARTTV_TAUX_TVA FROM v2.ARTICLE_TVA
                         WHERE ARTTV_DATE_APPLICATION <= @le AND ARTTV_CODE NOT LIKE 'D%' AND ARTTV_TAUX_TVA <> 0
                         ORDER BY ARTTV_DATE_APPLICATION DESC
                         """, ct, new SqlParameter("@le", le)))
            if (await r.ReadAsync(ct) && !r.IsDBNull(0)) taux = Convert.ToDouble(r.GetValue(0), CultureInfo.InvariantCulture);
        return taux;
    }

    /// <summary>
    /// ArticleData.MontantTTC (RigMetier\Facture\ArticleData.cs:131-180), hors d'un geste : le prix toutes taxes d'une liste d'articles, chacun a la version de
    /// la periode tarifaire de <paramref name="reference"/>. Le prix d'un titre (« TI ») est la somme de ses composants, au taux de TVA du titre ; la TVA
    /// s'arrondit une fois, sur la somme ; les debours (BODACC, INPI, exoneres) s'y ajoutent hors taxe. Un article absent du tarif ne compte pas. Imprime par l'ordonnance d'injonction de payer (« Cout IP ») et la
    /// lettre d'opposition (conv-3072).
    /// </summary>
    internal static async Task<decimal> TtcAsync(SqlConnection cnx, DateTime maintenant, DateTime reference, IEnumerable<(string Code, int Quantite)> articles, CancellationToken ct)
    {
        double ht = 0, tva = 0, debours = 0;
        foreach (var (code, quantite) in articles)
        {
            if (await FacturationV2.CorrespondanceAsync(cnx, null, code, reference, ct) is not { } version || await ArticleAsync(cnx, null, maintenant, version, ct) is not { } article) continue;
            var composants = new List<(int Id, decimal Prix, int Quantite)>();
            if (article.Type == "TI")
            {
                await using var r = await LecteurArticles.Lire(cnx, null, """
                    SELECT f.ARTCL_ID_ARTCL, ISNULL(f.ARTCL_PRIX_UHT, 0), CONVERT(int, ISNULL(c.X_ARTCP_QUANTITE, 1)) FROM v2.ARTICLE_COMPOSITION AS c
                    JOIN v2.ARTICLE AS f ON f.ARTCL_ID_ARTCL = c.X_ARTCP_ID_ARTCL_FILS WHERE c.X_ARTCP_ID_ARTCL_PERE = @t AND f.ARTCL_STATUT = 'A'
                    """, ct, new SqlParameter("@t", article.Id));
                while (await r.ReadAsync(ct)) composants.Add((r.GetInt32(0), r.GetDecimal(1), r.GetInt32(2)));
            }
            else composants.Add((article.Id, article.PrixUnitaire, 1));
            var taux = await TauxTvaAsync(cnx, null, maintenant, article.Id, ct);
            foreach (var x in composants)
            {
                var n = x.Quantite * quantite;
                ht += (double)x.Prix * n;
                tva += (double)x.Prix * n * taux / 100;
                foreach (var charge in new[] { "BO", "IN", "DE" }) debours += await ChargeAsync(cnx, null, maintenant, x.Id, charge, ct) * n;
            }
        }
        return (decimal)(ht + Math.Round(tva, 2) + debours);
    }
}
