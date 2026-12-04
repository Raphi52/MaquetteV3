using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Charges » (PROC_ARTGESTION2) : la grille des charges du greffe -- BODACC, INPI, debours --, une charge par code, sa derniere version.
/// Mode d'emploi : LecteurEcran.cs ; Ajouter et Modifier : EcrivainCharges.cs. Lot 15 du plan-0b5d53ce (04/12/2026, conv-2364), Expresso 1/6.
///
/// SOURCE (ancien RIG) : l'outil ARTGESTION2 d'Expresso (PROCESSUS_ET_FONCTIONALITE de RIG_DEV : « Liste des charges » ; frmLeft.frm:717-721
/// ouvre frmListeCharges), Source\VB6\Exe\Rig\RIG_Factu_Expresso\frmListeCharges.frm : ChargeList lit les articles qui ne sont ni des
/// principaux ni des titres (« ARTCL_TYPE_ARTICLE<>'PR' AND ARTCL_TYPE_ARTICLE<>'TI' »), actifs par defaut, en sommeil ou tous au choix
/// (ChargeList : ARTCL_STATUT='A' / 'S'). Une charge est une suite de versions datees (ARTICLE.MiseAJour insere une version) : la grille en
/// montre la derniere par code, comme les charges disponibles de PROC_ARTICLE (PROC_ARTICLE.cs:159, ROW_NUMBER par code).
/// Le groupe de la charge (ARTICLE_GROUPE, non PR : frmCharges.frm Form_Load) donne son type : BO, IN, DE, DS.
///
/// GROUPES : le type de la charge -- « BODACC » (BO), « INPI » (IN), « Débours » (DE), « Débours soumis à TVA » (DS), « Autres charges ».
/// REGLE D'ETAT : en sommeil (S) -> AFaire « En sommeil » ; date d'application a venir -> EnCours « À venir » ; sinon Validee « En vigueur ».
/// VALEURS : dans l'ordre des colonnes (Code de la charge, Libellé, Groupe de charge, Prix HT, Date d'application, Active).
/// </summary>
internal sealed class LecteurCharges : IRechercheEcran
{
    public string Procedure => "PROC_ARTGESTION2";

    internal const string ColCode = "Code de la charge", ColLibelle = "Libellé", ColGroupe = "Groupe de charge", ColPrix = "Prix HT",
                          ColDate = "Date d'application", ColActive = "Active";
    internal const string CritereStatut = "Statut", CritereType = "Type";

    public IReadOnlyCollection<string> Criteres { get; } = [CritereStatut, CritereType];

    /// <summary>L'onglet d'une charge par son type (ARTCL_TYPE_ARTICLE).</summary>
    internal static string Onglet(string type) => type switch
    {
        "BO" => "BODACC", "IN" => "INPI", "DE" => "Débours", "DS" => "Débours soumis à TVA", _ => "Autres charges",
    };

    private const string Requete = """
        SELECT TOP (@plafond) n.ARTCL_ID_ARTCL, n.ARTCL_CODE_ARTICLE_RIG, n.ARTCL_LIBELLE, n.ARTCL_TYPE_ARTICLE, n.ARTCL_STATUT, n.ARTCL_PRIX_UHT,
               n.ARTCL_DATE_APPLICATION, g.ARTGR_LIBELLE_GROUPE,
               (SELECT COUNT(DISTINCT c.X_ARTCP_ID_ARTCL_PERE) FROM v2.ARTICLE_COMPOSITION AS c WHERE c.X_ARTCP_ID_ARTCL_FILS = n.ARTCL_ID_ARTCL) AS Articles,
               COUNT(*) OVER () AS Total
        FROM (SELECT a.*, ROW_NUMBER() OVER (PARTITION BY a.ARTCL_CODE_ARTICLE_RIG ORDER BY a.ARTCL_DATE_APPLICATION DESC, a.ARTCL_ID_ARTCL DESC) AS Rang
              FROM v2.ARTICLE AS a WHERE a.ARTCL_TYPE_ARTICLE NOT IN ('PR', 'TI')) AS n
        LEFT JOIN v2.ARTICLE_GROUPE AS g ON g.ARTGR_ID_ARTGR = n.ARTCL_ID_ARTGR
        WHERE n.Rang = 1 /*filtres*/
        ORDER BY n.ARTCL_TYPE_ARTICLE, n.ARTCL_CODE_ARTICLE_RIG, n.ARTCL_ID_ARTCL
        """;

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var f = new FiltresRecherche();
        f.Ajouter("n.ARTCL_STATUT = 'A'");
        return Lire(baseGreffe, f, aujourdhui, plafond, ct);
    }

    public Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var f = new FiltresRecherche();
        if (!string.IsNullOrWhiteSpace(recherche.Texte))
            f.Ajouter("n.ARTCL_CODE_ARTICLE_RIG LIKE @texte OR n.ARTCL_LIBELLE LIKE @texte", ("@texte", FormeLigne.Contient(recherche.Texte)));
        var statut = (recherche.Critere(CritereStatut) ?? "A").Trim();
        if (!statut.Equals("tous", StringComparison.OrdinalIgnoreCase))
            f.Ajouter("n.ARTCL_STATUT = @statut", ("@statut", statut.ToUpperInvariant() switch { "ACTIVE" or "ACTIF" => "A", "EN SOMMEIL" or "SOMMEIL" => "S", var s => s }));
        if (recherche.Critere(CritereType)?.Trim() is { Length: > 0 } type)
            f.Ajouter("n.ARTCL_TYPE_ARTICLE = @type", ("@type", type.ToUpperInvariant()));
        return Lire(baseGreffe, f, aujourdhui, plafond, ct);
    }

    private static Task<LignesLues> Lire(SqlConnection baseGreffe, FiltresRecherche f, DateTime aujourdhui, int plafond, CancellationToken ct)
        => LectureEcran.LireAsync(baseGreffe, Requete.Replace("/*filtres*/", f.EnSuite, StringComparison.Ordinal), r => Ligne(r, aujourdhui), ct,
            f.Parametres(new SqlParameter("@plafond", plafond)));

    private static LigneLue Ligne(SqlDataReader r, DateTime aujourdhui)
    {
        var code = FormeLigne.Texte(r, "ARTCL_CODE_ARTICLE_RIG");
        var libelle = FormeLigne.Texte(r, "ARTCL_LIBELLE");
        var type = FormeLigne.Texte(r, "ARTCL_TYPE_ARTICLE");
        var groupe = FormeLigne.Texte(r, "ARTGR_LIBELLE_GROUPE");
        var prix = CriteresConsultation.Decimal(r, "ARTCL_PRIX_UHT");
        var application = FormeLigne.DateDe(r, "ARTCL_DATE_APPLICATION");
        var articles = CriteresConsultation.EntierDe(r, "Articles") ?? 0;
        var sommeil = FormeLigne.Texte(r, "ARTCL_STATUT") == "S";
        var (etat, libelleEtat) = sommeil ? ("AFaire", "en sommeil")
            : application > aujourdhui.Date.AddDays(1).AddTicks(-1) ? ("EnCours", "à venir") : ("Validee", "en vigueur");
        var precisions = FormeLigne.Joindre($"Charge {code}", $"type {type}", groupe.Length > 0 ? $"groupe {groupe}" : "", $"{CriteresConsultation.Euros(prix)} HT",
            application is { } d ? $"depuis le {FormeLigne.Date(d)}" : "", articles > 0 ? $"liée à {articles} article{(articles > 1 ? "s" : "")}" : "", libelleEtat);
        return new LigneLue(libelle.Length > 0 ? libelle : code, precisions, Onglet(type), etat, [])
        {
            Id = FormeLigne.Texte(r, "ARTCL_ID_ARTCL"),
            Valeurs = [code, libelle, groupe, CriteresConsultation.MontantFiche(prix), application is { } j ? FormeLigne.Date(j) : "", sommeil ? "" : "oui"],
        };
    }
}
