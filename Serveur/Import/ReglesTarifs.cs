namespace RigV3.Serveur.Import;

/// <summary>
/// LES ARTICLES ET LEURS TARIFS (lot 23 du plan-ed72ac5b, 31/12/2026). Base/migrations/FAC-002 ; modele-cible.md § 4.10. Un prix et un taux de TVA sont dates :
/// chaque changement est une ligne, et une facture passee porte ses propres montants et son taux (ARTICLE_UTILISE, au lot 7).
/// </summary>
public static class Tarifs
{
    public sealed record Table(string V2, string V3, string CleV2, (string V2, string V3)[] Colonnes) : CarteTable(V2, V3, CleV2, Colonnes)
    {
        public override string Schema => "fac";
    }

    public static readonly Table TauxTva = new("ARTICLE_TVA", "TauxTva", "ARTTV_ID_ARTTV",
    [
        ("ARTTV_ID_ARTTV", "Id"), ("ARTTV_CODE", "Code"), ("ARTTV_LIBELLE", "Libelle"), ("ARTTV_DATE_APPLICATION", "DateApplication"), ("ARTTV_TAUX_TVA", "Taux"),
        ("ARTTV_COMPTE", "NumeroCompteTva"), ("ARTTV_COMPTE_EMOL", "NumeroCompteEmolument"),
    ])
    { Conversions = new() { ["ARTTV_TAUX_TVA"] = Conversion.EnType("decimal(5, 2)"), ["ARTTV_DATE_APPLICATION"] = Conversion.JourSeul } };

    public static readonly Table Groupe = new("ARTICLE_GROUPE", "GroupeArticle", "ARTGR_ID_ARTGR",
    [
        ("ARTGR_ID_ARTGR", "Id"), ("ARTGR_LIBELLE_GROUPE", "Libelle"), ("ARTGR_TYPE_ARTICLE", "TypeArticle"), ("ARTGR_ID_ARTTV", "IdTauxTva"), ("ARTGR_COMPTE_VENTE", "NumeroCompteVente"),
        ("ARTGR_LIBELLE_COMPTE_VENTE", "LibelleCompteVente"),
    ])
    { Liens = ["IdTauxTva"] };

    public static readonly Table Categorie = new("ARTICLE_CATEGORIE", "CategorieArticle", "ARTCA_ID_ARTCA", [("ARTCA_ID_ARTCA", "Id"), ("ARTCA_LIBELLE", "Libelle")]);

    public static readonly Table Article = new("ARTICLE", "Article", "ARTCL_ID_ARTCL",
    [
        ("ARTCL_ID_ARTCL", "Id"), ("ARTCL_CODE_ARTICLE_RIG", "CodeArticle"), ("ARTCL_DATE_APPLICATION", "DateApplication"), ("ARTCL_LIBELLE", "Libelle"), ("ARTCL_LIBELLE_COMPL", "LibelleComplementaire"),
        ("ARTCL_TYPE_ARTICLE", "TypeArticle"), ("ARTCL_PRIX_UHT", "PrixUnitaire"), ("ARTCL_STATUT", "Statut"), ("ARTCL_ID_ARTGR", "IdGroupeArticle"), ("ARTCL_ID_ARTCA", "IdCategorieArticle"),
        ("ARTCL_NB_TX_BASE", "NombreTauxBase"), ("ARTCL_NB_TX_BASE_FRAIS", "NombreTauxBaseFrais"), ("ARTCL_NOMENCLATURE", "Nomenclature"), ("ARTCL_SERVICE", "Service"), ("ARTCL_TYPE_RCS", "TypeRcs"),
        ("ARTCL_REGISTRE", "Registre"), ("ARTCL_TYPE_REQUISITION", "TypeRequisition"), ("ARTCL_TYPE_JUDICIAIRE", "TypeJudiciaire"), ("ARTCL_HUISSIER", "EstHuissier"),
        ("ARTCL_REGROUPE_FACTURE", "EstRegroupeEnFacture"), ("ARTCL_DATE_CREATION", "CreeLe"), ("ARTCL_ID_UTLST", "IdCompte"),
    ])
    {
        Liens = ["IdGroupeArticle", "IdCategorieArticle", "IdCompte"], Sommes = ["PrixUnitaire"],
        // Un tarif vaut pour la journee : les 152 heures de RIG_DEV sont celles de la saisie, et jamais deux tarifs du meme jour qu'elles departageraient.
        Conversions = new()
        {
            ["ARTCL_DATE_APPLICATION"] = Conversion.JourSeul, ["ARTCL_NB_TX_BASE"] = Conversion.EnType("decimal(13, 4)"), ["ARTCL_NB_TX_BASE_FRAIS"] = Conversion.EnType("decimal(13, 4)"),
        },
        Rendues = new() { ["ARTCL_CODE_ARTICLE_GREFFE"] = "f.CodeArticle" },
        Ecartees = [new("ARTCL_CODE_ARTICLE_GREFFE", "le meme code que ARTCL_CODE_ARTICLE_RIG : RIG v2 ecrit toujours les deux ensemble", "{0} = ARTCL_CODE_ARTICLE_RIG")],
    };

    public static readonly Table Composant = new("ARTICLE_COMPOSITION", "ArticleComposant", "X_ARTCP_ID_ARTCL_PERE|X_ARTCP_ID_ARTCL_FILS",
    [("X_ARTCP_ID_ARTCL_PERE", "IdArticle"), ("X_ARTCP_ID_ARTCL_FILS", "IdArticleCompris"), ("X_ARTCP_QUANTITE", "Quantite"), ("X_ARTCP_CLASSEMENT", "Ordre")])
    { Liens = ["IdArticle", "IdArticleCompris"] };

    public static readonly Table Ventilation = new("ARTICLE_VENTIL_CATEGORIE", "ArticleVentilation", "X_ARTVC_ID_ARTCL|X_ARTVC_ID_ARTCA",
    [("X_ARTVC_ID_ARTCL", "IdArticle"), ("X_ARTVC_ID_ARTCA", "IdCategorieArticle"), ("X_ARTVC_TAUX_IMPUTATION", "Taux")])
    { Liens = ["IdArticle", "IdCategorieArticle"], Conversions = new() { ["X_ARTVC_TAUX_IMPUTATION"] = Conversion.EnType("decimal(9, 4)") } };

    public static readonly Table Periode = new("ARTICLE_CORRESP_PERIODE", "PeriodeTarif", "ARCOP_ID_ARCOP",
    [("ARCOP_ID_ARCOP", "Id"), ("ARCOP_LIBELLE", "Libelle"), ("ARCOP_DATE_DEBUT", "DateDebut"), ("ARCOP_DATE_FIN", "DateFin")]);

    public static readonly Table Correspondance = new("ARTICLE_CORRESP", "CorrespondanceArticle", "ARTCO_ID_ARTCO",
    [
        ("ARTCO_ID_ARTCO", "Id"), ("ARTCO_CODE_ARTICLE_BASE", "CodeArticleRemplace"), ("ARTCO_CODE_ARTICLE_CORRESP", "CodeArticle"), ("ARTCO_DATE_DEBUT", "DateDebut"), ("ARTCO_DATE_FIN", "DateFin"),
        ("ARTCO_REGROUPEMENT", "Regroupement"), ("ARTCO_ID_ARCOP", "IdPeriodeTarif"),
    ])
    { Liens = ["IdPeriodeTarif"] };

    /// <summary>Les codes d'evenement que ces articles portent, pour la liste qui les tient (pcol.TypeEvenement).</summary>
    internal static readonly CodePorte Evenements = new("CEP_ARTICLE", "CEPAR_CODE_EVE_PRO", "CEPAR_CODE_EVE_PRO <> ''");

    public static readonly Table ParEvenement = new("CEP_ARTICLE", "ArticleParEvenement", "CEPAR_ID_CEPAR",
    [
        ("CEPAR_ID_CEPAR", "Id"), ("CEPAR_CODE_EVE_PRO", "TypeEvenement"), ("CEPAR_TYPE_EP", "Famille"), ("CEPAR_CODE_ARTICLE", "CodeArticle"), ("CEPAR_NOMBRE", "Nombre"), ("CEPAR_CONDITION", "Condition"),
        ("CEPAR_NUM_ORDRE", "Ordre"),
    ])
    { Liens = ["TypeEvenement"], Conversions = new() { ["CEPAR_CODE_EVE_PRO"] = Conversion.VideEnNull } };

    public static readonly Table[] Tables = [TauxTva, Groupe, Categorie, Article, Composant, Ventilation, Periode, Correspondance, ParEvenement];
}

public sealed class ReglesTarifs : IReglesImport
{
    public string Domaine => "fac";

    public IEnumerable<TableImport> Tables => Tarifs.Tables.Select(t => t.Regle());
}
