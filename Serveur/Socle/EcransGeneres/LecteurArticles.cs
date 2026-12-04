using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Articles tarifaires » (PROC_ARTICLE) : la grille des articles du greffe, un article par code, sa derniere version, et la FICHE
/// d'un article (toute la fenetre de PROC_ARTICLE). Mode d'emploi : LecteurEcran.cs. Plan « RIG v3 100 % fonctionnel », lot 13, 27/11/2026 ;
/// fiche : lot 15 du plan-0b5d53ce (04/12/2026, conv-2364). Ajouter, Modifier et Supprimer : EcrivainArticles.cs.
///
/// SOURCE (ancien RIG) : PROC_ARTICLE (D:\RigApplication\Source\RIG\DLL\Processus\PROC_ARTICLE ; Detail OPE de proc_article.md). La
/// V2 n'a pas de liste : elle ouvre UN article recu en parametre (« codeArticle »), sa DERNIERE version, « select * from ARTICLE where
/// ARTCL_CODE_ARTICLE_RIG = … order by ARTCL_DATE_APPLICATION desc » (PROC_ARTICLE.cs:99-105), et sans code elle en cree un (:109-
/// 118). La liste de la V3 est donc celle de ces cibles : la derniere version de chaque code (ROW_NUMBER par ARTCL_CODE_ARTICLE_RIG,
/// le meme ordre qu'a la reconstitution de la lignee, :133), des deux types que le formulaire sait ouvrir, article principal (PR) et
/// titre (TI) (OPE_DONNEES_COMMUNES_IDENTIFICATION.cs:62-69). Les charges (BO, IN, D*) n'en sont pas : la V2 ne les propose que
/// comme charges liees (PROC_ARTICLE.cs:159).
/// Le prix d'un principal est ARTCL_PRIX_UHT ; un titre n'a pas de prix propre (SetTypeChosenTitre masque le montant UHT,
/// proc_article.md:167) : son prix est la somme quantite x prix de ses composants (ARTICLE_COMPOSITION, la regle de
/// LecteurTarifs.cs).
///
/// LA LISTE A L'OUVERTURE : les articles actifs (« AND ARTCL_STATUT = 'A' » sans le parametre inclureSommeil, :100, :131), par code.
/// RECHERCHE (IRechercheEcran) : le champ cherche le code ou le libelle ; « Type d'article » (PR ou TI, ou « Article principal » /
/// « Titre composé ») ; « Statut » (A, S, ou « tous » : le parametre inclureSommeil de la V2).
///
/// GROUPES : « Articles principaux » (PR) et « Titres composés » (TI).
/// REGLE D'ETAT : en sommeil (ARTCL_STATUT = S) -> AFaire « En sommeil » ; date d'application a venir (> aujourd'hui : la V2 ne
/// lit que « ARTCL_DATE_APPLICATION <= GETDATE() », :136) -> EnCours « À venir » ; sinon Validee « En vigueur ».
/// VALEURS : dans l'ordre des Colonnes (Libellé, Code de l'article, Type d'article, Période de validité, Charges liées, Prix HT) : la
/// grille les ouvre en modification, avec les charges liees (lot 15 du plan-0b5d53ce, 04/12/2026 : les codes des charges BO, IN, D* que la version
/// porte dans ARTICLE_COMPOSITION, comme la grille des charges liees de PROC_ARTICLE, OPE_DONNEES_COMMUNES_CHARGES_LIEES). Montant en
/// decimal exact.
///
/// LA FICHE (IFicheEcran, lot 15 du plan-0b5d53ce) : les etapes de PROC_ARTICLE, une section chacune, champs modifiables comme la V2 :
///   « Identification » : type et code (lecture seule hors creation, OPE_DONNEES_COMMUNES_IDENTIFICATION.cs:50, OPE_DONNEES_SPECIFIQUES.cs:78),
///     libelle, libelle complementaire, nomenclature (un principal seul, SetTypeChosenPrincipal :266), « Actif » (ARTCL_STATUT, :65) et la
///     case « Propager à toutes les versions » (les trois questions « Voulez-vous propager … à toutes les versions de l'article ? », :181,
///     :196, :213), et « Appliquer le statut aux articles » (d'autres codes : « Désactiver / Activer les articles sélectionnés » de la liste
///     des articles d'Expresso, frmListeArticles.frm:382-407) ;
///   « Catégorie et paramètres divers » : la categorie (ARTCL_ID_ARTCA, OPE_DONNEES_COMMUNES_CATEGORIES.cs:30-61 : a defaut, la
///     ventilation ARTICLE_VENTIL_CATEGORIE de plus fort taux) et les cinq parametres divers (OPE_DONNEES_ADDITIONNELLES.cs:24-30), avec
///     « Copier les réglages de l'article » (:53-67) ;
///   « Taux de base » : les nombres de taux de base de l'article (ARTCL_NB_TX_BASE, ARTCL_NB_TX_BASE_FRAIS : la fenetre article d'Expresso,
///     RIG_Factu_Expresso\frmArticle.frm:3297-3298, que « Paramètres du greffe » multiplie par le taux de base, FrmGreffeParametre.frm:1913-1916) ;
///   « Versions et périodes » : la periode tarifaire de la version (ArticleCorrespPeriode ; « Hors-période » pour un article non versionne,
///     OPE_HISTORISATION_ARTICLE.cs:59-74), les versions de la lignee (ARTICLE_CORRESP du regroupement du code, ArticleCorresp.cs:23-25 ; la
///     periode d'une version : le lien qui la designe en CORRESP, sinon celui qui la designe en BASE moins un, PROC_ARTICLE.cs:181-209),
///     et les cases d'historisation (« Ajouter les versions », « Supprimer les versions » : _ultComboCheckBoxClone / Delete, :48-55) ; le
///     « Groupe de TVA » de la version (ARTCL_ID_ARTGR) : l'onglet « Groupe d'articles liés » de la fenetre article d'Expresso
///     (frmArticle.frm:470, grdGroupe : les groupes d'articles principaux et leur taux, :3886-3893 ; LitGroupe :6306-6330), un groupe de
///     « Groupes d'articles » nomme comme sa grille (LecteurGroupesArticles.Nom) ;
///   « Charges liées » (un principal) ; « Composition du titre » (un titre : ses composants, OPE_DONNEES_SPECIFIQUES_COMPOSITION_TITRE) ;
///   « Utilisation » (lu) : le nombre de factures et la derniere (_DoCountInvoices, OPE_DONNEES_SPECIFIQUES.cs:298-351), les titres que
///     l'article compose (SetTypeChosenPrincipal, :239-264) et les codes evenement lies (OPE_DONNEES_COMMUNES_EVENEMENTS_JUDICIAIRES.cs:50-68).
/// </summary>
internal sealed class LecteurArticles : IRechercheEcran, IFicheEcran
{
    public string Procedure => "PROC_ARTICLE";

    internal const string Principaux = "Articles principaux", Titres = "Titres composés";
    internal const string Principal = "Article principal", Titre = "Titre composé";
    internal const string CritereType = "Type d'article", CritereStatut = "Statut";

    internal const string ColLibelle = "Libellé", ColCode = "Code de l'article", ColType = "Type d'article", ColPeriode = "Période de validité",
                          ColPrix = "Prix HT", ColCharges = "Charges liées";

    // Les sections de la fiche (le descripteur, Pont/EcransGeneres/Expresso.cs, porte les memes titres) et leurs champs.
    internal const string SecIdentification = "Identification", SecStatut = "Statut et propagation", SecDivers = "Catégorie et paramètres divers",
                          SecTauxBase = "Taux de base", SecVersions = "Versions et périodes", SecHistorisation = "Historisation", SecCharges = "Charges liées",
                          SecComposition = "Composition du titre", SecUtilisation = "Utilisation";
    internal const string ChLibelleCompl = "Libellé complémentaire", ChNomenclature = "Nomenclature", ChActif = "Actif",
                          ChPropager = "Propager à toutes les versions";
    internal const string ChCategorie = "Catégorie", ChCopier = "Copier les réglages de l'article";
    internal const string ChNbTxBase = "Nombre de taux de base", ChNbTxBaseFrais = "Nombre de taux de base de transmission";
    internal const string ChGroupe = "Groupe de TVA", ChAutresArticles = "Appliquer le statut aux articles";
    internal const string ChPeriodeTarifaire = "Période tarifaire", ChVersions = "Versions", ChAjouter = "Ajouter les versions",
                          ChCodeNouvelle = "Code de la nouvelle version", ChRattacher = "Rattacher l'article existant", ChSupprimer = "Supprimer les versions";
    internal const string ChComposants = "Composants", ChComposition = "Composition";
    internal const string ChNbFactures = "Nombre de factures", ChDerniereFacture = "Dernière facture", ChTitresComposes = "Titres qu'il compose",
                          ChEvenements = "Codes événement liés";
    internal const string AucuneCategorie = "Aucune catégorie", HorsPeriode = "Hors-période";

    /// <summary>Les cinq parametres divers : libelle du champ -> colonne (OPE_DONNEES_ADDITIONNELLES.cs:24-30), varchar(50) dans RIG_DEV.</summary>
    internal static readonly (string Libelle, string Colonne)[] Divers =
    [
        ("Service", "ARTCL_SERVICE"), ("Type de réquisition", "ARTCL_TYPE_REQUISITION"), ("Type RCS", "ARTCL_TYPE_RCS"),
        ("Registre", "ARTCL_REGISTRE"), ("Type judiciaire", "ARTCL_TYPE_JUDICIAIRE"),
    ];

    public IReadOnlyCollection<string> Criteres { get; } = [CritereType, CritereStatut];

    /// <summary>« depuis le 01/01/2025 » : la periode de validite d'une version (sa date d'application).</summary>
    internal static string Periode(DateTime? application) => application is { } d ? $"depuis le {FormeLigne.Date(d)}" : "";

    /// <summary>Le code de type d'un libelle saisi (« Article principal » ou « PR ») ; null s'il n'est ni l'un ni l'autre.</summary>
    internal static string? CodeType(string? saisie) => (saisie ?? "").Trim() switch
    {
        Principal or "PR" or "pr" => "PR",
        Titre or "TI" or "ti" => "TI",
        _ => null,
    };

    private const string Requete = """
        SELECT TOP (@plafond) n.ARTCL_ID_ARTCL, n.ARTCL_CODE_ARTICLE_RIG, n.ARTCL_LIBELLE, n.ARTCL_TYPE_ARTICLE, n.ARTCL_STATUT,
               n.ARTCL_DATE_APPLICATION,
               CASE WHEN n.ARTCL_TYPE_ARTICLE <> 'TI' THEN n.ARTCL_PRIX_UHT
                    ELSE ISNULL((SELECT SUM(c.X_ARTCP_QUANTITE * p.ARTCL_PRIX_UHT) FROM v2.ARTICLE_COMPOSITION AS c
                                 JOIN v2.ARTICLE AS p ON p.ARTCL_ID_ARTCL = c.X_ARTCP_ID_ARTCL_FILS
                                 WHERE c.X_ARTCP_ID_ARTCL_PERE = n.ARTCL_ID_ARTCL), 0) END AS PrixHt,
               (SELECT STRING_AGG(x.Code, ', ') WITHIN GROUP (ORDER BY x.Code)
                FROM (SELECT DISTINCT f.ARTCL_CODE_ARTICLE_RIG AS Code FROM v2.ARTICLE_COMPOSITION AS c
                      JOIN v2.ARTICLE AS f ON f.ARTCL_ID_ARTCL = c.X_ARTCP_ID_ARTCL_FILS
                      WHERE c.X_ARTCP_ID_ARTCL_PERE = n.ARTCL_ID_ARTCL AND f.ARTCL_TYPE_ARTICLE NOT IN ('PR', 'TI')) AS x) AS Charges,
               COUNT(*) OVER () AS Total
        FROM (SELECT a.*, ROW_NUMBER() OVER (PARTITION BY a.ARTCL_CODE_ARTICLE_RIG ORDER BY a.ARTCL_DATE_APPLICATION DESC, a.ARTCL_ID_ARTCL DESC) AS Rang
              FROM v2.ARTICLE AS a) AS n
        WHERE n.Rang = 1 AND n.ARTCL_TYPE_ARTICLE IN ('PR', 'TI') /*filtres*/
        ORDER BY n.ARTCL_CODE_ARTICLE_RIG, n.ARTCL_ID_ARTCL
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
            f.Ajouter("n.ARTCL_STATUT = @statut", ("@statut", statut.ToUpperInvariant() switch { "ACTIF" => "A", "EN SOMMEIL" or "SOMMEIL" => "S", var s => s }));
        if (recherche.Critere(CritereType) is { } type)
        {
            if (CodeType(type) is { } code) f.Ajouter("n.ARTCL_TYPE_ARTICLE = @type", ("@type", code));
            else f.Ajouter("1 = 0");
        }
        return Lire(baseGreffe, f, aujourdhui, plafond, ct);
    }

    private static Task<LignesLues> Lire(SqlConnection baseGreffe, FiltresRecherche f, DateTime aujourdhui, int plafond, CancellationToken ct)
        => LectureEcran.LireAsync(baseGreffe, Requete.Replace("/*filtres*/", f.EnSuite, StringComparison.Ordinal), r => Ligne(r, aujourdhui), ct,
            f.Parametres(new SqlParameter("@plafond", plafond)));

    private static LigneLue Ligne(SqlDataReader r, DateTime aujourdhui)
    {
        var titre = FormeLigne.Texte(r, "ARTCL_TYPE_ARTICLE") == "TI";
        var code = FormeLigne.Texte(r, "ARTCL_CODE_ARTICLE_RIG");
        var libelle = FormeLigne.Texte(r, "ARTCL_LIBELLE");
        var application = FormeLigne.DateDe(r, "ARTCL_DATE_APPLICATION");
        var prix = CriteresConsultation.Decimal(r, "PrixHt");
        var charges = FormeLigne.Texte(r, "Charges");
        var (etat, libelleEtat) = FormeLigne.Texte(r, "ARTCL_STATUT") == "S" ? ("AFaire", "en sommeil")
            : application > aujourdhui.Date.AddDays(1).AddTicks(-1) ? ("EnCours", "à venir") : ("Validee", "en vigueur");
        var precisions = FormeLigne.Joindre($"Article {code}", titre ? Titre : Principal, $"{CriteresConsultation.Euros(prix)} HT",
            Periode(application), charges.Length > 0 ? $"charges {charges}" : "", libelleEtat);
        return new LigneLue(libelle, precisions, titre ? Titres : Principaux, etat, [])
        {
            Id = FormeLigne.Texte(r, "ARTCL_ID_ARTCL"),
            Valeurs = [libelle, code, titre ? Titre : Principal, Periode(application), charges, CriteresConsultation.MontantFiche(prix)],
        };
    }

    // ------------------------------------------------------------------------------------------------------------ LA FICHE

    public async Task<FicheEcran?> LireFicheAsync(SqlConnection baseGreffe, string id, DateTime maintenant, CancellationToken ct)
    {
        if (CriteresConsultation.Entier(id) is not { } n || await ArticleAsync(baseGreffe, null, n, ct) is not { } a) return null;
        var titre = a.Type == "TI";
        var lignee = await LigneeAsync(baseGreffe, null, a.Code, ct);
        var maPeriode = lignee.PeriodeDe(a.Code);
        var versions = new List<string[]>();
        foreach (var (code, periode) in lignee.Codes)
            if (await DerniereVersionAsync(baseGreffe, null, code, ct) is { } v)
                versions.Add([periode?.Libelle ?? HorsPeriode, v.Code, FormeLigne.Date(v.Application), CriteresConsultation.Euros(await PrixAsync(baseGreffe, null, v, ct)),
                              v.Statut == "S" ? "en sommeil" : v.Application > maintenant.Date.AddDays(1).AddTicks(-1) ? "à venir" : "en vigueur"]);
        var prix = await PrixAsync(baseGreffe, null, a, ct);
        var charges = await ChargesLieesAsync(baseGreffe, null, a.Id, ct);
        var composition = await CompositionAsync(baseGreffe, null, a.Id, ct);
        var (factures, derniere) = await FacturesAsync(baseGreffe, null, a.Code, ct);
        var categorie = await CategorieAsync(baseGreffe, a, ct);

        ChampFiche Champ(string libelle, string valeur, bool modifiable = true) => new(libelle, valeur) { Modifiable = modifiable };
        SectionFiche[] sections =
        [
            new(SecIdentification,
            [
                Champ(ColType, titre ? Titre : Principal, false), Champ(ColCode, a.Code, false), Champ(ColLibelle, a.Libelle),
                Champ(ChLibelleCompl, a.LibelleCompl), Champ(ChNomenclature, a.Nomenclature, !titre),
            ]),
            new(SecStatut, [Champ(ChActif, FormeLigne.Case(a.Statut != "S")), Champ(ChPropager, "", lignee.Codes.Count > 1), Champ(ChAutresArticles, "")]),
            new(SecDivers,
            [
                Champ(ChCategorie, categorie), .. Divers.Select(d => Champ(d.Libelle, a.Divers.GetValueOrDefault(d.Colonne) ?? "")), Champ(ChCopier, ""),
            ]),
            new(SecTauxBase, [Champ(ChNbTxBase, Nombre(a.NbTxBase), !titre), Champ(ChNbTxBaseFrais, Nombre(a.NbTxBaseFrais), !titre)]),
            new(SecVersions,
            [
                Champ(ColPeriode, Periode(a.Application)), Champ(ColPrix, CriteresConsultation.MontantFiche(prix), !titre),
                Champ(ChPeriodeTarifaire, maPeriode?.Libelle ?? HorsPeriode, lignee.Liens.Count == 0),
                Champ(ChGroupe, (await GroupesPrincipauxAsync(baseGreffe, null, ct)).FirstOrDefault(g => g.Id == a.IdGroupe).Nom
                                ?? (a.IdGroupe is { } ig ? LecteurGroupesArticles.Nom(ig, null) : "")),
            ]),
            new(SecHistorisation,
            [
                CriteresConsultation.Tableau(ChVersions, ["Période", "Code", "Date d'application", "Prix HT", "Statut"], [.. versions]),
                Champ(ChAjouter, ""), Champ(ChCodeNouvelle, ""), Champ(ChRattacher, ""), Champ(ChSupprimer, "", lignee.Codes.Count > 1),
            ]),
            new(SecCharges, [Champ(ColCharges, string.Join(", ", charges), !titre)]),
            new(SecComposition,
            [
                Champ(ChComposants, string.Join(", ", composition.Select(c => $"{c.Quantite} x {c.Code}")), titre),
                CriteresConsultation.Tableau(ChComposition, ["Code", "Libellé", "Quantité", "Prix HT", "Statut"],
                    [.. composition.Select(c => new[] { c.Code, c.Libelle, c.Quantite.ToString(CultureInfo.InvariantCulture), CriteresConsultation.Euros(c.Prix), c.Statut == "S" ? "en sommeil" : "actif" })]),
            ]),
            new(SecUtilisation,
            [
                Champ(ChNbFactures, factures.ToString(CultureInfo.InvariantCulture), false), Champ(ChDerniereFacture, derniere is { } d ? FormeLigne.Date(d) : "Jamais", false),
                CriteresConsultation.Tableau(ChTitresComposes, ["Code", "Libellé", "Statut"], await TitresComposesAsync(baseGreffe, a.Id, ct)),
                CriteresConsultation.Tableau(ChEvenements, ["Code", "Libellé"], await EvenementsAsync(baseGreffe, a.Code, ct)),
            ]),
        ];
        return new FicheEcran(Procedure, id, a.Libelle, sections);
    }

    /// <summary>Les groupes d'articles principaux (ARTGR_TYPE_ARTICLE = 'PR' : la grille grdGroupe de frmArticle.frm:3886-3893), nommes comme
    /// la grille de « Groupes d'articles », avec le code et le taux de leur TVA.</summary>
    internal static async Task<List<(int Id, string Nom, string Tva)>> GroupesPrincipauxAsync(SqlConnection cnx, SqlTransaction? tx, CancellationToken ct)
    {
        var groupes = new List<(int, string, string)>();
        if (!await TableAsync(cnx, tx, "v2.ARTICLE_GROUPE", ct)) return groupes;
        await using var r = await Lire(cnx, tx, """
            SELECT g.ARTGR_ID_ARTGR, g.ARTGR_LIBELLE_GROUPE, t.ARTTV_CODE, CAST(t.ARTTV_TAUX_TVA AS float) FROM v2.ARTICLE_GROUPE AS g
            LEFT JOIN v2.ARTICLE_TVA AS t ON t.ARTTV_ID_ARTTV = g.ARTGR_ID_ARTTV
            WHERE g.ARTGR_TYPE_ARTICLE = 'PR' ORDER BY g.ARTGR_LIBELLE_GROUPE, g.ARTGR_ID_ARTGR
            """, ct);
        while (await r.ReadAsync(ct))
            groupes.Add((r.GetInt32(0), LecteurGroupesArticles.Nom(r.GetInt32(0), r.IsDBNull(1) ? null : r.GetString(1)),
                         $"{(r.IsDBNull(2) ? "" : r.GetString(2).Trim())} à {LecteurTauxTva.Taux(r.IsDBNull(3) ? 0 : r.GetDouble(3)).Replace('.', ',')} %"));
        return groupes;
    }

    private static string Nombre(double? n) => n is { } v ? v.ToString("0.##", CultureInfo.InvariantCulture) : "";

    /// <summary>La categorie de l'article (OPE_DONNEES_COMMUNES_CATEGORIES.cs:36-45) : ARTCL_ID_ARTCA, a defaut la ventilation de plus fort taux.</summary>
    private static async Task<string> CategorieAsync(SqlConnection cnx, ArticleLu a, CancellationToken ct)
    {
        if (!await TableAsync(cnx, null, "v2.ARTICLE_CATEGORIE", ct)) return a.IdCategorie?.ToString(CultureInfo.InvariantCulture) ?? AucuneCategorie;
        var ventilation = await TableAsync(cnx, null, "v2.ARTICLE_VENTIL_CATEGORIE", ct);
        var sql = a.IdCategorie is null && ventilation
            ? "SELECT TOP (1) c.ARTCA_LIBELLE FROM v2.ARTICLE_VENTIL_CATEGORIE AS v JOIN v2.ARTICLE_CATEGORIE AS c ON c.ARTCA_ID_ARTCA = v.X_ARTVC_ID_ARTCA WHERE v.X_ARTVC_ID_ARTCL = @id ORDER BY v.X_ARTVC_TAUX_IMPUTATION DESC"
            : "SELECT ARTCA_LIBELLE FROM v2.ARTICLE_CATEGORIE WHERE ARTCA_ID_ARTCA = @c";
        await using var r = await Lire(cnx, null, sql, ct, new SqlParameter("@id", a.Id), new SqlParameter("@c", (object?)a.IdCategorie ?? DBNull.Value));
        return await r.ReadAsync(ct) && !r.IsDBNull(0) ? r.GetString(0).Trim() : AucuneCategorie;
    }

    private static async Task<string[][]> TitresComposesAsync(SqlConnection cnx, int id, CancellationToken ct)
        => await CriteresConsultation.SousListeAsync(cnx, """
            SELECT DISTINCT p.ARTCL_CODE_ARTICLE_GREFFE, p.ARTCL_LIBELLE, p.ARTCL_STATUT FROM v2.ARTICLE_COMPOSITION AS c
            JOIN v2.ARTICLE AS p ON p.ARTCL_ID_ARTCL = c.X_ARTCP_ID_ARTCL_PERE WHERE c.X_ARTCP_ID_ARTCL_FILS = @id AND p.ARTCL_TYPE_ARTICLE = 'TI'
            """, r => [FormeLigne.Texte(r, "ARTCL_CODE_ARTICLE_GREFFE"), FormeLigne.Texte(r, "ARTCL_LIBELLE"), FormeLigne.Texte(r, "ARTCL_STATUT") == "S" ? "en sommeil" : "actif"],
            ct, new SqlParameter("@id", id));

    /// <summary>Les codes evenement du regroupement de l'article (OPE_DONNEES_COMMUNES_EVENEMENTS_JUDICIAIRES.cs:50-61), sinon de son code.</summary>
    private static async Task<string[][]> EvenementsAsync(SqlConnection cnx, string code, CancellationToken ct)
    {
        if (!await TableAsync(cnx, null, "v2.CEP_ARTICLE", ct)) return [];
        var libelle = await TableAsync(cnx, null, "v2.CODE_EVE_PRO", ct)
            ? "(SELECT TOP (1) e.R_CODEEVEPRO_LIBELLE_ECRAN FROM v2.CODE_EVE_PRO AS e WHERE e.R_CODEEVEPRO_VALEUR = x.CEPAR_CODE_EVE_PRO)" : "''";
        var lignee = await TableAsync(cnx, null, "v2.ARTICLE_CORRESP", ct)
            ? """
              OR x.CEPAR_CODE_ARTICLE IN (SELECT l.ARTCO_CODE_ARTICLE_BASE FROM v2.ARTICLE_CORRESP AS l WHERE l.ARTCO_REGROUPEMENT IN (SELECT g.ARTCO_REGROUPEMENT FROM v2.ARTICLE_CORRESP AS g WHERE g.ARTCO_CODE_ARTICLE_BASE = @code OR g.ARTCO_CODE_ARTICLE_CORRESP = @code)
                                          UNION SELECT l.ARTCO_CODE_ARTICLE_CORRESP FROM v2.ARTICLE_CORRESP AS l WHERE l.ARTCO_REGROUPEMENT IN (SELECT g.ARTCO_REGROUPEMENT FROM v2.ARTICLE_CORRESP AS g WHERE g.ARTCO_CODE_ARTICLE_BASE = @code OR g.ARTCO_CODE_ARTICLE_CORRESP = @code))
              """ : "";
        return await CriteresConsultation.SousListeAsync(cnx, $"""
            SELECT DISTINCT x.CEPAR_CODE_EVE_PRO AS Code, ISNULL({libelle}, '') AS Libelle FROM v2.CEP_ARTICLE AS x
            WHERE x.CEPAR_CODE_EVE_PRO IS NOT NULL AND (x.CEPAR_CODE_ARTICLE = @code {lignee}) ORDER BY x.CEPAR_CODE_EVE_PRO
            """, r => [FormeLigne.Texte(r, "Code"), FormeLigne.Texte(r, "Libelle")], ct, new SqlParameter("@code", code));
    }

    // ------------------------------------------------------------------------------------------------ LES ARTICLES ET LEUR LIGNEE
    // Lus par la fiche (sans transaction) et par EcrivainArticles (dans celle du geste) : une seule lecture des memes regles.

    /// <summary>Une version d'article (une ligne de v2.ARTICLE) : ce que la fiche montre et que le geste reecrit.</summary>
    internal sealed record ArticleLu(int Id, string Code, string Libelle, string LibelleCompl, string Type, decimal Prix, DateTime Application, string Statut,
                                     string Nomenclature, int? IdCategorie, double? NbTxBase, double? NbTxBaseFrais, IReadOnlyDictionary<string, string?> Divers,
                                     int? IdGroupe);

    /// <summary>Une periode tarifaire (ARTICLE_CORRESP_PERIODE) ; son prefixe de code : les deux chiffres de l'annee de debut et un tiret,
    /// vide pour la periode d'origine (GetCodeArticlePrefix, ProcArticleExtensions.cs:100-107).</summary>
    internal sealed record PeriodeTarifaire(int Id, string Libelle, DateTime? Debut, DateTime? Fin)
    {
        public string Prefixe => Debut is { } d ? int.Parse(d.ToString("yy", CultureInfo.InvariantCulture), CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture) + "-" : "";
    }

    /// <summary>Un lien de la lignee (ARTICLE_CORRESP).</summary>
    internal sealed record LienArticle(int Id, string Base, string Corresp, string? Regroupement, int? Periode);

    /// <summary>La lignee d'un code : les liens de son regroupement (ArticleCorresp.GetArticleCorrespByCodeArticle, ArticleCorresp.cs:23-25,
    /// rangés par periode), toutes les periodes du greffe, et chaque code avec sa periode (PROC_ARTICLE.cs:181-209).</summary>
    internal sealed record Lignee(IReadOnlyList<LienArticle> Liens, IReadOnlyList<PeriodeTarifaire> Periodes, IReadOnlyList<(string Code, PeriodeTarifaire? Periode)> Codes)
    {
        public PeriodeTarifaire? PeriodeDe(string code) => Codes.FirstOrDefault(c => c.Code == code).Periode;
        public string? Regroupement => Liens.Select(l => l.Regroupement).FirstOrDefault(r => !string.IsNullOrEmpty(r));
    }

    internal static async Task<Lignee> LigneeAsync(SqlConnection cnx, SqlTransaction? tx, string code, CancellationToken ct)
    {
        var periodes = new List<PeriodeTarifaire>();
        if (await TableAsync(cnx, tx, "v2.ARTICLE_CORRESP_PERIODE", ct))
        {
            await using var r = await Lire(cnx, tx, "SELECT ARCOP_ID_ARCOP, ARCOP_LIBELLE, ARCOP_DATE_DEBUT, ARCOP_DATE_FIN FROM v2.ARTICLE_CORRESP_PERIODE ORDER BY ARCOP_ID_ARCOP", ct);
            while (await r.ReadAsync(ct))
                periodes.Add(new(r.GetInt32(0), r.GetString(1).Trim(), r.IsDBNull(2) ? null : r.GetDateTime(2), r.IsDBNull(3) ? null : r.GetDateTime(3)));
        }
        var liens = new List<LienArticle>();
        if (await TableAsync(cnx, tx, "v2.ARTICLE_CORRESP", ct))
        {
            await using var r = await Lire(cnx, tx, """
                SELECT ac.ARTCO_ID_ARTCO, ac.ARTCO_CODE_ARTICLE_BASE, ac.ARTCO_CODE_ARTICLE_CORRESP, ac.ARTCO_REGROUPEMENT, ac.ARTCO_ID_ARCOP FROM v2.ARTICLE_CORRESP AS ac
                WHERE ac.ARTCO_REGROUPEMENT = (SELECT TOP (1) x.ARTCO_REGROUPEMENT FROM v2.ARTICLE_CORRESP AS x WHERE x.ARTCO_CODE_ARTICLE_CORRESP = @c OR x.ARTCO_CODE_ARTICLE_BASE = @c)
                ORDER BY ac.ARTCO_ID_ARCOP, ac.ARTCO_ID_ARTCO
                """, ct, new SqlParameter("@c", code));
            while (await r.ReadAsync(ct))
                liens.Add(new(r.GetInt32(0), r.IsDBNull(1) ? "" : r.GetString(1).Trim(), r.IsDBNull(2) ? "" : r.GetString(2).Trim(),
                              r.IsDBNull(3) ? null : r.GetString(3), r.IsDBNull(4) ? null : r.GetInt32(4)));
        }
        if (liens.Count == 0) return new Lignee(liens, periodes, [(code, null)]);
        var codes = new List<(string, PeriodeTarifaire?)>();
        foreach (var c in liens.SelectMany(l => new[] { l.Base, l.Corresp }).Where(c => c.Length > 0).Distinct(StringComparer.Ordinal))
        {
            var id = liens.FirstOrDefault(l => l.Corresp == c)?.Periode ?? liens.FirstOrDefault(l => l.Base == c)?.Periode - 1;
            codes.Add((c, periodes.FirstOrDefault(p => p.Id == id)));
        }
        return new Lignee(liens, periodes, [.. codes.OrderBy(c => c.Item2?.Id ?? 0)]);
    }

    private const string ColonnesArticle = """
        ARTCL_ID_ARTCL, ARTCL_CODE_ARTICLE_RIG, ARTCL_LIBELLE, ARTCL_LIBELLE_COMPL, ARTCL_TYPE_ARTICLE, ARTCL_PRIX_UHT, ARTCL_DATE_APPLICATION, ARTCL_STATUT,
        ARTCL_NOMENCLATURE, ARTCL_ID_ARTCA, ARTCL_NB_TX_BASE, ARTCL_NB_TX_BASE_FRAIS, ARTCL_SERVICE, ARTCL_TYPE_REQUISITION, ARTCL_TYPE_RCS, ARTCL_REGISTRE, ARTCL_TYPE_JUDICIAIRE,
        ARTCL_ID_ARTGR
        """;

    private static ArticleLu Article(SqlDataReader r) => new(r.GetInt32(0), FormeLigne.Texte(r, "ARTCL_CODE_ARTICLE_RIG"), FormeLigne.Texte(r, "ARTCL_LIBELLE"),
        FormeLigne.Texte(r, "ARTCL_LIBELLE_COMPL"), FormeLigne.Texte(r, "ARTCL_TYPE_ARTICLE"), r.GetDecimal(5), r.GetDateTime(6), FormeLigne.Texte(r, "ARTCL_STATUT"),
        FormeLigne.Texte(r, "ARTCL_NOMENCLATURE"), r.IsDBNull(9) ? null : r.GetInt32(9), r.IsDBNull(10) ? null : Convert.ToDouble(r.GetValue(10), CultureInfo.InvariantCulture),
        r.IsDBNull(11) ? null : Convert.ToDouble(r.GetValue(11), CultureInfo.InvariantCulture),
        Divers.ToDictionary(d => d.Colonne, d => r[d.Colonne] is string s ? s.Trim() : null), r["ARTCL_ID_ARTGR"] is int groupe ? groupe : null);

    /// <summary>La version <paramref name="id"/>, un principal ou un titre ; null sinon.</summary>
    internal static async Task<ArticleLu?> ArticleAsync(SqlConnection cnx, SqlTransaction? tx, int id, CancellationToken ct)
    {
        await using var r = await Lire(cnx, tx, $"SELECT {ColonnesArticle} FROM v2.ARTICLE WHERE ARTCL_ID_ARTCL = @id AND ARTCL_TYPE_ARTICLE IN ('PR', 'TI')", ct, new SqlParameter("@id", id));
        return await r.ReadAsync(ct) ? Article(r) : null;
    }

    /// <summary>La derniere version d'un code (PROC_ARTICLE.cs:103 : « order by ARTCL_DATE_APPLICATION desc »), tout statut.</summary>
    internal static async Task<ArticleLu?> DerniereVersionAsync(SqlConnection cnx, SqlTransaction? tx, string code, CancellationToken ct)
    {
        await using var r = await Lire(cnx, tx, $"SELECT TOP (1) {ColonnesArticle} FROM v2.ARTICLE WHERE ARTCL_CODE_ARTICLE_RIG = @c ORDER BY ARTCL_DATE_APPLICATION DESC, ARTCL_ID_ARTCL DESC",
            ct, new SqlParameter("@c", code));
        return await r.ReadAsync(ct) ? Article(r) : null;
    }

    /// <summary>
    /// Les versions que PROC_ARTICLE charge avec l'article ouvert (Articles, PROC_ARTICLE.cs:121-154) : de chaque code de la lignee, la derniere
    /// version deja applicable et active (« ARTCL_DATE_APPLICATION <= GETDATE() AND ARTCL_STATUT = 'A' », :131-137), l'article ouvert a sa place ;
    /// c'est sur elles que portent la categorie, les parametres divers, les charges et la propagation.
    /// </summary>
    internal static async Task<List<ArticleLu>> VersionsChargeesAsync(SqlConnection cnx, SqlTransaction? tx, ArticleLu ouvert, Lignee lignee, DateTime maintenant, CancellationToken ct)
    {
        var versions = new List<ArticleLu>();
        foreach (var (code, _) in lignee.Codes)
        {
            if (code == ouvert.Code) { versions.Add(ouvert); continue; }
            await using var r = await Lire(cnx, tx, $"""
                SELECT TOP (1) {ColonnesArticle} FROM v2.ARTICLE WHERE ARTCL_CODE_ARTICLE_RIG = @c AND ARTCL_DATE_APPLICATION <= @m AND ARTCL_STATUT = 'A'
                ORDER BY ARTCL_DATE_APPLICATION DESC, ARTCL_ID_ARTCL DESC
                """, ct, new SqlParameter("@c", code), new SqlParameter("@m", maintenant));
            if (await r.ReadAsync(ct)) versions.Add(Article(r));
        }
        if (!versions.Contains(ouvert)) versions.Add(ouvert);
        return versions;
    }

    /// <summary>Le prix HT d'une version : le sien, ou la somme de ses composants pour un titre.</summary>
    internal static async Task<decimal> PrixAsync(SqlConnection cnx, SqlTransaction? tx, ArticleLu a, CancellationToken ct)
    {
        if (a.Type != "TI") return a.Prix;
        await using var r = await Lire(cnx, tx, """
            SELECT ISNULL(SUM(c.X_ARTCP_QUANTITE * p.ARTCL_PRIX_UHT), 0) FROM v2.ARTICLE_COMPOSITION AS c JOIN v2.ARTICLE AS p ON p.ARTCL_ID_ARTCL = c.X_ARTCP_ID_ARTCL_FILS
            WHERE c.X_ARTCP_ID_ARTCL_PERE = @id AND p.ARTCL_TYPE_ARTICLE IN ('PR', 'TI')
            """, ct, new SqlParameter("@id", a.Id));
        return await r.ReadAsync(ct) ? r.GetDecimal(0) : 0m;
    }

    /// <summary>Les codes des charges liees a la version <paramref name="id"/> (ARTICLE_COMPOSITION vers une charge), tries.</summary>
    internal static async Task<string[]> ChargesLieesAsync(SqlConnection cnx, SqlTransaction? tx, int id, CancellationToken ct)
    {
        var codes = new List<string>();
        await using var r = await Lire(cnx, tx, """
            SELECT DISTINCT f.ARTCL_CODE_ARTICLE_RIG FROM v2.ARTICLE_COMPOSITION AS c JOIN v2.ARTICLE AS f ON f.ARTCL_ID_ARTCL = c.X_ARTCP_ID_ARTCL_FILS
            WHERE c.X_ARTCP_ID_ARTCL_PERE = @id AND f.ARTCL_TYPE_ARTICLE NOT IN ('PR', 'TI')
            """, ct, new SqlParameter("@id", id));
        while (await r.ReadAsync(ct)) codes.Add(r.GetString(0).Trim());
        return [.. codes.Order(StringComparer.Ordinal)];
    }

    /// <summary>Un composant d'un titre (ARTICLE_COMPOSITION vers un article principal ou un titre), dans l'ordre de classement.</summary>
    internal sealed record Composant(int IdFils, string Code, string Libelle, int Quantite, decimal Prix, string Statut);

    internal static async Task<List<Composant>> CompositionAsync(SqlConnection cnx, SqlTransaction? tx, int id, CancellationToken ct)
    {
        var lus = new List<Composant>();
        await using var r = await Lire(cnx, tx, """
            SELECT f.ARTCL_ID_ARTCL, f.ARTCL_CODE_ARTICLE_RIG, f.ARTCL_LIBELLE, c.X_ARTCP_QUANTITE, f.ARTCL_PRIX_UHT, f.ARTCL_STATUT
            FROM v2.ARTICLE_COMPOSITION AS c JOIN v2.ARTICLE AS f ON f.ARTCL_ID_ARTCL = c.X_ARTCP_ID_ARTCL_FILS
            WHERE c.X_ARTCP_ID_ARTCL_PERE = @id AND f.ARTCL_TYPE_ARTICLE IN ('PR', 'TI') ORDER BY ISNULL(c.X_ARTCP_CLASSEMENT, 0), f.ARTCL_CODE_ARTICLE_RIG
            """, ct, new SqlParameter("@id", id));
        while (await r.ReadAsync(ct))
            lus.Add(new(r.GetInt32(0), r.GetString(1).Trim(), r.GetString(2).Trim(), r.IsDBNull(3) ? 0 : r.GetInt32(3), r.GetDecimal(4), r.IsDBNull(5) ? "" : r.GetString(5).Trim()));
        return lus;
    }

    /// <summary>Le nombre de lignes facturees du code et la date de la derniere facture (_DoCountInvoices, OPE_DONNEES_SPECIFIQUES.cs:310-325 :
    /// ARTICLE_UTILISE jointe a FACTURE) ; sans ces tables, aucune.</summary>
    internal static async Task<(int Nombre, DateTime? Derniere)> FacturesAsync(SqlConnection cnx, SqlTransaction? tx, string code, CancellationToken ct)
    {
        if (!await TableAsync(cnx, tx, "v2.ARTICLE_UTILISE", ct) || !await TableAsync(cnx, tx, "v2.FACTURE", ct)) return (0, null);
        await using var r = await Lire(cnx, tx, """
            SELECT COUNT(*), MAX(f.FACTU_DATE_CREATION) FROM v2.ARTICLE_UTILISE AS u JOIN v2.FACTURE AS f ON f.FACTU_NUMERO_FACTURE = u.ARTUT_NUMERO_FACTURE
            WHERE u.ARTUT_CODE_ARTICLE = @c
            """, ct, new SqlParameter("@c", code));
        return await r.ReadAsync(ct) ? (r.GetInt32(0), r.IsDBNull(1) ? null : r.GetDateTime(1)) : (0, null);
    }

    /// <summary>Le nombre d'utilisations du code (DoCountUsage, OPE_DONNEES_SPECIFIQUES.cs:400 : « select COUNT(*) from ARTICLE_UTILISE where
    /// ARTUT_CODE_ARTICLE = … ») : une version utilisee ne se supprime pas (:406-409).</summary>
    internal static async Task<int> UtilisationsAsync(SqlConnection cnx, SqlTransaction? tx, string code, CancellationToken ct)
    {
        if (!await TableAsync(cnx, tx, "v2.ARTICLE_UTILISE", ct)) return 0;
        await using var r = await Lire(cnx, tx, "SELECT COUNT(*) FROM v2.ARTICLE_UTILISE WHERE ARTUT_CODE_ARTICLE = @c", ct, new SqlParameter("@c", code));
        return await r.ReadAsync(ct) ? r.GetInt32(0) : 0;
    }

    /// <summary>Vrai si la base du greffe porte la table <paramref name="table"/>.</summary>
    internal static async Task<bool> TableAsync(SqlConnection cnx, SqlTransaction? tx, string table, CancellationToken ct)
    {
        await using var r = await Lire(cnx, tx, "SELECT CASE WHEN OBJECT_ID(@t) IS NULL THEN 0 ELSE 1 END", ct, new SqlParameter("@t", table));
        return await r.ReadAsync(ct) && r.GetInt32(0) == 1;
    }

    /// <summary>Une lecture (un SELECT seul) sur la base du greffe, dans la transaction <paramref name="tx"/> quand le geste en a une.</summary>
    internal static async Task<SqlDataReader> Lire(SqlConnection cnx, SqlTransaction? tx, string sql, CancellationToken ct, params SqlParameter[] parametres)
    {
        LectureV2.ExigerLecture(sql);
        var cmd = new SqlCommand(sql, cnx, tx) { CommandTimeout = 120 };
        cmd.Parameters.AddRange(parametres);
        return await cmd.ExecuteReaderAsync(ct);
    }
}
