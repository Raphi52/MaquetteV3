using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Taux de TVA » (PROC_ARTTVA) : la grille des taux de TVA du greffe, un taux par ligne. Mode d'emploi : LecteurEcran.cs ; Ajouter,
/// Modifier et Supprimer : EcrivainTauxTva.cs. Lot 15 du plan-0b5d53ce (04/12/2026, conv-2364), Expresso 1/6.
///
/// SOURCE (ancien RIG) : l'outil ARTTVA d'Expresso (PROCESSUS_ET_FONCTIONALITE de RIG_DEV : « Taux de TVA », Rig_Factu_Expresso.exe ;
/// frmLeft.frm:722-725 ouvre frmArticleGestionTauxTva), Source\VB6\Exe\Rig\RIG_Factu_Expresso\frmTauxTva.frm. Form_Load lit TOUS les
/// taux (« SELECT * FROM ARTICLE_TVA », ARTICLE_TVA.DonneListeTauxTva, RIG_CliSerL_FactMet\ARTICLE_TVA.cls:180-188) dans une liste a
/// colonnes code, date d'application, libelle, taux (« #0.00 »), compte, id, usage, compte d'emoluments (frmTauxTva.frm, Form_Load) ;
/// l'usage se deduit du compte : 4456 « Achat », 4457 « Vente », sinon « Mixte » (meme Form_Load, Select Case Left(compte, 4)).
///
/// GROUPES : l'usage du compte (Vente, Achat, Mixte), comme la colonne de la V2.
/// REGLE D'ETAT : date d'application a venir -> EnCours « À venir » ; sans compte de TVA -> AFaire « À compléter » (le compte se choisit
/// dans la liste de la V2 et part en comptabilite) ; sinon Validee « Applicable ». Le taux qui s'applique a une facture est dit dans les
/// precisions : le plus recent deja applique, hors codes « D… », non nul (ArticlesTarifaires.TauxTvaAsync, Article.BaseRetournerTauxTVA).
/// VALEURS : dans l'ordre des colonnes (Code, Libellé, Taux de TVA, Date d'application, Compte de TVA, Compte d'émoluments) ; la grille
/// les ouvre en modification. Ordre : date d'application, puis identifiant.
/// </summary>
internal sealed class LecteurTauxTva : IRechercheEcran
{
    public string Procedure => "PROC_ARTTVA";

    internal const string Vente = "Vente", Achat = "Achat", Mixte = "Mixte";
    internal const string ColCode = "Code", ColLibelle = "Libellé", ColTaux = "Taux de TVA", ColDate = "Date d'application",
                          ColCompte = "Compte de TVA", ColCompteEmol = "Compte d'émoluments";
    internal const string CritereUsage = "Usage";

    public IReadOnlyCollection<string> Criteres { get; } = [CritereUsage];

    /// <summary>L'usage d'un compte de TVA, comme la colonne de la V2 (Form_Load : 4456 Achat, 4457 Vente, sinon Mixte).</summary>
    internal static string Usage(string? compte) => (compte ?? "").Trim() switch
    {
        var c when c.StartsWith("4456", StringComparison.Ordinal) => Achat,
        var c when c.StartsWith("4457", StringComparison.Ordinal) => Vente,
        _ => Mixte,
    };

    /// <summary>Un taux, comme la V2 l'affiche (« #0.00 »), en nombre invariant pour la grille (« 20.00 »).</summary>
    internal static string Taux(double taux) => Math.Round(taux, 2).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);

    private const string Requete = """
        SELECT TOP (@plafond) t.Id AS ARTTV_ID_ARTTV, t.Code AS ARTTV_CODE, t.Libelle AS ARTTV_LIBELLE, CAST(t.Taux AS float) AS Taux, t.DateApplication AS ARTTV_DATE_APPLICATION,
               t.NumeroCompteTva AS ARTTV_COMPTE, t.NumeroCompteEmolument AS ARTTV_COMPTE_EMOL,
               (SELECT COUNT(*) FROM fac.GroupeArticle AS g WHERE g.IdTauxTva = t.Id) AS Groupes,
               CASE WHEN t.Id = (SELECT TOP (1) n.Id FROM fac.TauxTva AS n
                                             WHERE n.DateApplication <= @maintenant AND n.Code NOT LIKE 'D%' AND n.Taux <> 0
                                             ORDER BY n.DateApplication DESC) THEN 1 ELSE 0 END AS Normal,
               COUNT(*) OVER () AS Total
        FROM fac.TauxTva AS t
        WHERE 1 = 1 /*filtres*/
        ORDER BY t.DateApplication, t.Id
        """;

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => Lire(baseGreffe, new FiltresRecherche(), aujourdhui, plafond, ct);

    public Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var f = new FiltresRecherche();
        if (!string.IsNullOrWhiteSpace(recherche.Texte))
            f.Ajouter("t.Code LIKE @texte OR t.Libelle LIKE @texte OR t.NumeroCompteTva LIKE @texte", ("@texte", FormeLigne.Contient(recherche.Texte)));
        switch (recherche.Critere(CritereUsage)?.Trim())
        {
            case null or "": break;
            case Achat: f.Ajouter("t.NumeroCompteTva LIKE '4456%'"); break;
            case Vente: f.Ajouter("t.NumeroCompteTva LIKE '4457%'"); break;
            case Mixte: f.Ajouter("ISNULL(t.NumeroCompteTva, '') NOT LIKE '4456%' AND ISNULL(t.NumeroCompteTva, '') NOT LIKE '4457%'"); break;
            default: f.Ajouter("1 = 0"); break;
        }
        return Lire(baseGreffe, f, aujourdhui, plafond, ct);
    }

    private static Task<LignesLues> Lire(SqlConnection baseGreffe, FiltresRecherche f, DateTime aujourdhui, int plafond, CancellationToken ct)
        => LectureEcran.LireAsync(baseGreffe, Requete.Replace("/*filtres*/", f.EnSuite, StringComparison.Ordinal), r => Ligne(r, aujourdhui), ct,
            f.Parametres(new SqlParameter("@plafond", plafond), new SqlParameter("@maintenant", aujourdhui.Date.AddDays(1).AddTicks(-1))));

    private static LigneLue Ligne(SqlDataReader r, DateTime aujourdhui)
    {
        var code = FormeLigne.Texte(r, "ARTTV_CODE");
        var libelle = FormeLigne.Texte(r, "ARTTV_LIBELLE");
        var taux = r.IsDBNull(r.GetOrdinal("Taux")) ? 0 : r.GetDouble(r.GetOrdinal("Taux"));
        var date = FormeLigne.DateDe(r, "ARTTV_DATE_APPLICATION");
        var compte = FormeLigne.Texte(r, "ARTTV_COMPTE");
        var emol = FormeLigne.Texte(r, "ARTTV_COMPTE_EMOL");
        var groupes = CriteresConsultation.EntierDe(r, "Groupes") ?? 0;
        var normal = CriteresConsultation.EntierDe(r, "Normal") == 1;
        var (etat, libelleEtat) = date > aujourdhui.Date.AddDays(1).AddTicks(-1) ? ("EnCours", "à venir")
            : compte.Length == 0 ? ("AFaire", "compte de TVA à renseigner") : ("Validee", "applicable");
        var precisions = FormeLigne.Joindre($"Code {code}", $"{Taux(taux).Replace('.', ',')} %", date is { } d ? $"depuis le {FormeLigne.Date(d)}" : "",
            compte.Length > 0 ? $"compte {compte}" : "", emol.Length > 0 ? $"émoluments {emol}" : "",
            groupes > 0 ? $"{groupes} groupe{(groupes > 1 ? "s" : "")} d'articles" : "", normal ? "taux normal des factures" : "", libelleEtat);
        return new LigneLue(libelle.Length > 0 ? libelle : code, precisions, Usage(compte), etat, [])
        {
            Id = FormeLigne.Texte(r, "ARTTV_ID_ARTTV"),
            Valeurs = [code, libelle, Taux(taux), date is { } j ? FormeLigne.Date(j) : "", compte, emol],
        };
    }
}
