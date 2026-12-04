using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Catégories d'articles » (PROC_ARTCAT) : les categories d'articles du greffe, une ligne par categorie. Mode d'emploi : LecteurEcran.cs ;
/// Ajouter, Modifier et Supprimer : EcrivainCategoriesArticles.cs. Lot 15 du plan-0b5d53ce (04/12/2026, conv-2364), Expresso 1/6.
///
/// SOURCE (ancien RIG) : l'outil ARTCAT d'Expresso (frmLeft.frm:708-711 ouvre frmArticleCatGestion), Source\VB6\Exe\Rig\RIG_Factu_Expresso\
/// frmArticleCatGestion.frm : Form_Load liste les categories (ARTICLE_CATEGORIE.DonneListeCategories, Bin Client Serveur Local\
/// RIG_CliSerL_FactMet\ARTICLE_CATEGORIE.cls:214-251 : « SELECT * FROM ARTICLE_CATEGORIE order by ARTCA_LIBELLE ASC »), libelle et identifiant.
/// La categorie d'un article se choisit dans « Articles tarifaires » (ARTCL_ID_ARTCA, OPE_DONNEES_COMMUNES_CATEGORIES.cs).
/// COLONNES : « Libellé » et « Articles », le nombre d'articles qui la portent, par ARTCL_ID_ARTCA ou par leur ventilation (la regle de
/// EtatSupprimable, ARTICLE_CATEGORIE.cls:253-275) : une categorie portee ne se supprime pas.
/// GROUPE : « Catégories ». REGLE D'ETAT : portee par un article -> Validee « Utilisée » ; sinon EnCours « Sans article ».
/// </summary>
internal sealed class LecteurCategoriesArticles : ILecteurEcran
{
    public string Procedure => "PROC_ARTCAT";

    internal const string Groupe = "Catégories";
    internal const string ColLibelle = "Libellé", ColArticles = "Articles";

    private const string Requete = """
        SELECT TOP (@plafond) c.ARTCA_ID_ARTCA, ISNULL(c.ARTCA_LIBELLE, '') AS ARTCA_LIBELLE,
               (SELECT COUNT(*) FROM v2.ARTICLE AS a WHERE a.ARTCL_ID_ARTCA = c.ARTCA_ID_ARTCA
                    OR /*ventilation*/ 1 = 0) AS Articles,
               COUNT(*) OVER () AS Total
        FROM v2.ARTICLE_CATEGORIE AS c
        WHERE 1 = 1 /*filtres*/
        ORDER BY c.ARTCA_LIBELLE, c.ARTCA_ID_ARTCA
        """;

    /// <summary>La ventilation (ARTICLE_VENTIL_CATEGORIE) quand la base du greffe l'a : un article qui la porte compte aussi.</summary>
    private const string Ventilation = "EXISTS (SELECT 1 FROM v2.ARTICLE_VENTIL_CATEGORIE AS v WHERE v.X_ARTVC_ID_ARTCL = a.ARTCL_ID_ARTCL AND v.X_ARTVC_ID_ARTCA = c.ARTCA_ID_ARTCA)";

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => Lire(baseGreffe, new FiltresRecherche(), plafond, ct);

    private static async Task<LignesLues> Lire(SqlConnection baseGreffe, FiltresRecherche f, int plafond, CancellationToken ct)
    {
        if (!await LecteurArticles.TableAsync(baseGreffe, null, "v2.ARTICLE_CATEGORIE", ct)) return new LignesLues([], 0);
        var ventilation = await LecteurArticles.TableAsync(baseGreffe, null, "v2.ARTICLE_VENTIL_CATEGORIE", ct);
        var sql = Requete.Replace("/*ventilation*/ 1 = 0", ventilation ? Ventilation : "1 = 0", StringComparison.Ordinal)
                         .Replace("/*filtres*/", f.EnSuite, StringComparison.Ordinal);
        return await LectureEcran.LireAsync(baseGreffe, sql, Ligne, ct, f.Parametres(new SqlParameter("@plafond", plafond)));
    }

    private static LigneLue Ligne(SqlDataReader r)
    {
        var libelle = FormeLigne.Texte(r, "ARTCA_LIBELLE");
        var articles = CriteresConsultation.EntierDe(r, "Articles") ?? 0;
        return new LigneLue(libelle, FormeLigne.Joindre($"catégorie {FormeLigne.Texte(r, "ARTCA_ID_ARTCA")}",
                                articles == 0 ? "aucun article" : $"{articles} article{(articles > 1 ? "s" : "")}"), Groupe,
                            articles > 0 ? "Validee" : "EnCours", [])
        {
            Id = FormeLigne.Texte(r, "ARTCA_ID_ARTCA"),
            Valeurs = [libelle, articles.ToString(System.Globalization.CultureInfo.InvariantCulture)],
        };
    }
}
