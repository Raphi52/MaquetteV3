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
    internal static async Task<ArticleLu?> ArticleAsync(GesteEnCours geste, string code, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT TOP (1) ARTCL_ID_ARTCL, ARTCL_TYPE_ARTICLE, ARTCL_PRIX_UHT FROM v2.ARTICLE
            WHERE ARTCL_CODE_ARTICLE_RIG = @code AND ARTCL_DATE_APPLICATION <= @le AND ARTCL_STATUT = 'A'
            ORDER BY ARTCL_DATE_APPLICATION DESC
            """, ct, new SqlParameter("@code", code), new SqlParameter("@le", geste.Maintenant));
        if (!await r.ReadAsync(ct)) return null;
        return new ArticleLu(r.GetInt32(0), r.IsDBNull(1) ? "" : r.GetString(1).Trim(), r.IsDBNull(2) ? 0m : r.GetDecimal(2));
    }

    /// <summary>Article.ConstruitRequete (Article.cs:655-667) : la charge d'un type (DE, IN, BO) de la composition, la plus recente par
    /// identifiant, deja appliquee et active ; son prix unitaire, ou 0.</summary>
    internal static async Task<double> ChargeAsync(GesteEnCours geste, int id, string type, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT TOP (1) a.ARTCL_PRIX_UHT FROM v2.ARTICLE AS a INNER JOIN v2.ARTICLE_COMPOSITION AS c ON a.ARTCL_ID_ARTCL = c.X_ARTCP_ID_ARTCL_FILS
            WHERE c.X_ARTCP_ID_ARTCL_PERE = @id AND a.ARTCL_TYPE_ARTICLE = @type AND a.ARTCL_DATE_APPLICATION <= @le AND a.ARTCL_STATUT = 'A'
            ORDER BY a.ARTCL_ID_ARTCL DESC
            """, ct, new SqlParameter("@id", id), new SqlParameter("@type", type), new SqlParameter("@le", geste.Maintenant));
        return await r.ReadAsync(ct) && !r.IsDBNull(0) ? (double)r.GetDecimal(0) : 0;
    }

    /// <summary>Article.BaseRetournerTauxTVA (Article.cs:669-693) : le taux du groupe de l'article ; s'il n'est pas nul, le taux normal
    /// en vigueur le remplace (le plus recent deja applique, hors codes « D… », non nul).</summary>
    internal static async Task<double> TauxTvaAsync(GesteEnCours geste, int id, CancellationToken ct)
    {
        double taux = 0;
        await using (var r = await geste.LireAsync("""
                         SELECT TOP (1) t.ARTTV_TAUX_TVA FROM v2.ARTICLE_TVA AS t
                         INNER JOIN v2.ARTICLE_GROUPE AS g ON t.ARTTV_ID_ARTTV = g.ARTGR_ID_ARTTV
                         INNER JOIN v2.ARTICLE AS a ON g.ARTGR_ID_ARTGR = a.ARTCL_ID_ARTGR
                         WHERE a.ARTCL_ID_ARTCL = @id AND t.ARTTV_DATE_APPLICATION <= @le
                         ORDER BY t.ARTTV_ID_ARTTV DESC
                         """, ct, new SqlParameter("@id", id), new SqlParameter("@le", geste.Maintenant)))
            if (await r.ReadAsync(ct) && !r.IsDBNull(0)) taux = Convert.ToDouble(r.GetValue(0), CultureInfo.InvariantCulture);
        if (taux <= 0) return taux;
        await using (var r = await geste.LireAsync("""
                         SELECT TOP (1) ARTTV_TAUX_TVA FROM v2.ARTICLE_TVA
                         WHERE ARTTV_DATE_APPLICATION <= @le AND ARTTV_CODE NOT LIKE 'D%' AND ARTTV_TAUX_TVA <> 0
                         ORDER BY ARTTV_DATE_APPLICATION DESC
                         """, ct, new SqlParameter("@le", geste.Maintenant)))
            if (await r.ReadAsync(ct) && !r.IsDBNull(0)) taux = Convert.ToDouble(r.GetValue(0), CultureInfo.InvariantCulture);
        return taux;
    }
}
