using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Groupes d'articles » (PROC_ARTGROUPE) : les groupes d'articles du greffe (le rattachement d'un article a son taux de TVA et a son compte
/// de vente), une ligne par groupe. Mode d'emploi : LecteurEcran.cs ; Ajouter, Modifier et Supprimer : EcrivainGroupesArticles.cs. Lot 15
/// du plan-0b5d53ce (04/12/2026, conv-2364), Expresso 1/6.
///
/// SOURCE (ancien RIG) : l'outil ARTGROUPE d'Expresso (frmLeft.frm:712-715 ouvre frmArticleGroupeGestion), Source\VB6\Exe\Rig\
/// RIG_Factu_Expresso\frmGrArticle.frm : Form_Load (:680-790) liste les groupes par ARTICLE_TVA.DonneDetailGroupeArtLie (Bin Client Serveur
/// Local\RIG_CliSerL_FactMet\ARTICLE_TVA.cls:278-302 : « SELECT * FROM ARTICLE_GROUPE INNER JOIN ARTICLE_TVA ON ARTGR_ID_ARTTV =
/// ARTTV_ID_ARTTV ») et montre, par groupe : le groupe, le code TVA, le type, le compte, son intitule, le libelle du taux et le taux
/// (lvwDonnees, :729-736). La V3 les range par libelle et ajoute le nombre d'articles qui portent le groupe (EtatSupprimable,
/// ARTICLE_GROUPE.cls:247-290 : un groupe porte ne se supprime pas).
/// LE TYPE : le code de la V2 et son libelle de la liste (cboTypeGroupe, :740-746 : « PR   Articles Principaux », « BO   Bodacc »,
/// « IN    Inpi », « DE   Débours Exonérés de la Tva », « DS   Débours soumis à Tva ») ; un type hors liste (TI de RIG_DEV) se montre tel quel.
/// GROUPE : « Groupes d'articles ». REGLE D'ETAT : porte par un article -> Validee « Utilisé » ; sinon EnCours « Sans article ».
/// </summary>
internal sealed class LecteurGroupesArticles : ILecteurEcran
{
    public string Procedure => "PROC_ARTGROUPE";

    internal const string Groupe = "Groupes d'articles";
    internal const string ColGroupe = "Groupe", ColType = "Type d'article", ColCodeTva = "Code TVA", ColLibelleTva = "Libellé du taux",
        ColTaux = "Taux de TVA", ColCompte = "Compte", ColIntitule = "Intitulé du compte", ColArticles = "Articles";

    /// <summary>Les types de la liste de la V2 (cboTypeGroupe, frmGrArticle.frm:740-746), dans son ordre.</summary>
    internal static readonly (string Code, string Libelle)[] Types =
        [("PR", "Articles principaux"), ("BO", "Bodacc"), ("IN", "Inpi"), ("DE", "Débours exonérés de la TVA"), ("DS", "Débours soumis à TVA")];

    /// <summary>« PR Articles principaux » : le code et son libelle ; un code hors liste, tel quel.</summary>
    internal static string TypeEnClair(string code) => Types.FirstOrDefault(t => t.Code == code) is { Code: not null } t ? $"{t.Code} {t.Libelle}" : code;

    /// <summary>Le nom d'un groupe, tel que la grille et la fiche d'un article le montrent : son libelle, ou « Groupe &lt;id&gt; » s'il n'en a pas.</summary>
    internal static string Nom(int id, string? libelle)
        => string.IsNullOrWhiteSpace(libelle) ? $"Groupe {id.ToString(CultureInfo.InvariantCulture)}" : libelle.Trim();

    private const string Requete = """
        SELECT TOP (@plafond) g.Id AS ARTGR_ID_ARTGR, g.Libelle AS ARTGR_LIBELLE_GROUPE, g.TypeArticle AS ARTGR_TYPE_ARTICLE, g.NumeroCompteVente AS ARTGR_COMPTE_VENTE, g.LibelleCompteVente AS ARTGR_LIBELLE_COMPTE_VENTE,
               t.Code AS ARTTV_CODE, t.Libelle AS ARTTV_LIBELLE, CAST(t.Taux AS float) AS Taux,
               (SELECT COUNT(*) FROM fac.Article AS a WHERE a.IdGroupeArticle = g.Id) AS Articles,
               COUNT(*) OVER () AS Total
        FROM fac.GroupeArticle AS g
        INNER JOIN fac.TauxTva AS t ON t.Id = g.IdTauxTva
        ORDER BY g.Libelle, g.Id
        """;

    public async Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        if (!await LecteurArticles.TableAsync(baseGreffe, null, "fac.GroupeArticle", ct)) return new LignesLues([], 0);
        return await LectureEcran.LireAsync(baseGreffe, Requete, Ligne, ct, new SqlParameter("@plafond", plafond));
    }

    private static LigneLue Ligne(SqlDataReader r)
    {
        var id = r.GetInt32(0);
        var nom = Nom(id, FormeLigne.Texte(r, "ARTGR_LIBELLE_GROUPE"));
        var type = FormeLigne.Texte(r, "ARTGR_TYPE_ARTICLE");
        var code = FormeLigne.Texte(r, "ARTTV_CODE");
        var taux = LecteurTauxTva.Taux(r.IsDBNull(r.GetOrdinal("Taux")) ? 0 : r.GetDouble(r.GetOrdinal("Taux")));
        var compte = FormeLigne.Texte(r, "ARTGR_COMPTE_VENTE");
        var articles = CriteresConsultation.EntierDe(r, "Articles") ?? 0;
        return new LigneLue(nom, FormeLigne.Joindre(TypeEnClair(type), $"TVA {code} à {taux.Replace('.', ',')} %", compte.Length > 0 ? $"compte {compte}" : "sans compte",
                                articles == 0 ? "aucun article" : $"{articles} article{(articles > 1 ? "s" : "")}"),
                            Groupe, articles > 0 ? "Validee" : "EnCours", [])
        {
            Id = id.ToString(CultureInfo.InvariantCulture),
            Valeurs = [nom, TypeEnClair(type), code, FormeLigne.Texte(r, "ARTTV_LIBELLE"), taux, compte, FormeLigne.Texte(r, "ARTGR_LIBELLE_COMPTE_VENTE"),
                       articles.ToString(CultureInfo.InvariantCulture)],
        };
    }
}
