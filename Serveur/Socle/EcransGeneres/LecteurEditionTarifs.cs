using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Édition des tarifs » (PROC_ARTEDITTARIF) : les articles du tarif en vigueur a une date, leurs prix HT, TVA et TTC calcules comme
/// Expresso, que « Visualiser » pose dans la file des editions (EcrivainEditionTarifs.cs). Mode d'emploi : LecteurEcran.cs. Lot 15 du
/// plan-0b5d53ce (04/12/2026, conv-2364), Expresso 1/6.
///
/// SOURCE (ancien RIG) : l'outil ARTEDITTARIF d'Expresso (Source\VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:726-729 ouvre frmEditionTarif),
/// frmEditionTarif.frm : trois criteres generaux (« Date d'application », du jour par defaut, m_dtpInitialiser :685-698 ; « Filtre
/// articles », des debuts de codes separes par « ; », :345-356 ; « Type » Tous, Principaux ou Titres, :371-379), trois types d'etat
/// (Nomenclature par defaut, Processus - Articles, Articles - Processus, :157-206) et le bouton « Visualiser » (cmdImprimer_Click, :230-276).
/// RIG v2 n'a PAS de liste : la fenetre n'a que ses criteres, l'etat Crystal montre le resultat. Le lecteur rend donc une liste vide
/// (LireAsync) et les articles des criteres saisis (ChercherAsync) : RIG v3 montre ce que l'etat contiendra, avant de le poser.
///
/// LE CALCUL (m_PreparerRecordset, :300-610), ECRIT UNE FOIS ICI en SQL, et relu tel quel par l'ecrivain et par la requete de l'etat :
///   - les articles : ARTICLE en vigueur le jour choisi (ARTCL_DATE_APPLICATION &lt;= jour 23:59:59, ARTCL_STATUT « A », :380-383), du type
///     choisi (TI et PR pour « Tous »), une ligne par code greffe : la version la plus recente (ORDER BY ... PR_DATE_APPLICATION DESC,
///     :397, la premiere ligne lue d'un code ; la boucle :441-475 ignore les autres). Comme la requete de RIG v2 (WHERE sur les lignes de
///     la composition, :381-383), un article dont toute la composition est en sommeil ou future n'est pas edite ;
///   - un PRINCIPAL (ARTICLE.ChargementSQL, Bin Client Serveur Local\RIG_CliSerL_FactMet\ARTICLE.cls:79-170, puis
///     CalculerTTCArticleApresChargement, :1064-1113) : HT = prix + debours soumis a TVA (DS, :156), TVA du groupe de l'article
///     (BaseRetournerTauxTVA, :640-695 : le taux normal en vigueur s'il n'est pas nul), BODACC, INPI, debours non soumis (BO, IN, DE :
///     m_ConstruitRequete, :901-931 -- la charge la plus recente par identifiant ; DE et DS sommes code par code) ;
///     TTC = HT x (1 + TVA) + BODACC + INPI + debours, au centime ; montant de TVA = TTC - HT - BODACC - debours - INPI (:463) ;
///   - un TITRE : la somme, composant par composant (quantite comprise), du TTC et de la TVA de chaque composant charge a la date (:452-458) ;
///     ses taux de base et taux transport, la somme de ceux des composants (:456-457). ECART VOULU : RIG v2 retranche du composant le
///     BODACC et les debours du TITRE (objArticle.PRIX_TOTAL_BODACC, :454), que ChargementSQL ne charge que pour un principal (:153) :
///     des valeurs restees du principal lu juste avant. RIG v3 retranche ceux du composant, ce que le calcul vise ;
///   - les categories : « libelle - taux% » de sa ventilation (ARTICLE_VENTIL_CATEGORIE, :486-497).
/// COLONNES : Article (code greffe), Libellé, Type, Prix HT, TVA, TTC, Taux de base. GROUPES : « Principaux » (PR), « Titres » (TI).
/// Id = l'ARTICLE en vigueur (ARTCL_ID_ARTCL). REGLE D'ETAT : Validee.
/// </summary>
internal sealed class LecteurEditionTarifs : IRechercheEcran
{
    public string Procedure => "PROC_ARTEDITTARIF";

    internal const string CritereDate = "Date d'application", CritereFiltre = "Filtre articles", CritereType = "Type", CritereEtat = "Type d'état";
    internal const string TypeTous = "Tous", TypePrincipaux = "Principaux", TypeTitres = "Titres";
    internal const string EtatNomenclature = "Nomenclature", EtatProcessusArticles = "Processus - Articles", EtatArticlesProcessus = "Articles - Processus";
    internal const string GroupePrincipaux = "Principaux", GroupeTitres = "Titres";
    internal static readonly string[] Types = [TypeTous, TypePrincipaux, TypeTitres];
    internal static readonly string[] EtatsEdites = [EtatNomenclature, EtatProcessusArticles, EtatArticlesProcessus];

    public IReadOnlyCollection<string> Criteres { get; } = [CritereDate, CritereFiltre, CritereType, CritereEtat];

    /// <summary>Les criteres lus : le jour, les debuts de code du filtre, les types d'article ; un critere illisible : son refus.</summary>
    internal sealed record CriteresTarif(DateTime Jour, IReadOnlyList<string> Debuts, IReadOnlyList<string> TypesArticle, string Type, string EtatEdite);

    /// <summary>Un article du tarif : sa ligne de l'ecran et ses montants.</summary>
    internal sealed record ArticleTarif(int Id, string Code, string Libelle, string Type, decimal Ht, decimal Tva, decimal Ttc, decimal TauxBase);

    /// <summary>
    /// Les criteres de RIG v2, lus d'une saisie : la date (« 2026-12-04 », vide = aujourd'hui, m_dtpInitialiser), le filtre (debuts de code
    /// separes par « ; », vides ignores), le type (Tous par defaut, cboType.ListIndex = 0) et le type d'etat (Nomenclature par defaut,
    /// optGroupParArticle Value = True). Rend le critere refuse et son message, sinon les criteres.
    /// </summary>
    internal static (CriteresTarif? Criteres, ChampEnErreur? Refus) LireCriteres(Func<string, string?> saisie, DateTime aujourdhui)
    {
        var jour = aujourdhui.Date;
        if (saisie(CritereDate) is { Length: > 0 } d)
        {
            if (!DateTime.TryParseExact(d, ["yyyy-MM-dd", "dd/MM/yyyy"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var lu))
                return (null, new ChampEnErreur(CritereDate, $"« {CritereDate} » : une date (jj/mm/aaaa), « {d} » saisi."));
            jour = lu.Date;
        }
        var type = saisie(CritereType) is { Length: > 0 } t ? t : TypeTous;
        if (!Types.Contains(type, StringComparer.Ordinal))
            return (null, new ChampEnErreur(CritereType, $"« {CritereType} » : {string.Join(", ", Types)} (la liste de RIG v2), « {type} » saisi."));
        var etat = saisie(CritereEtat) is { Length: > 0 } e ? e : EtatNomenclature;
        if (!EtatsEdites.Contains(etat, StringComparer.Ordinal))
            return (null, new ChampEnErreur(CritereEtat, $"« {CritereEtat} » : {string.Join(", ", EtatsEdites)} (les types d'états de RIG v2), « {etat} » saisi."));
        var debuts = (saisie(CritereFiltre) ?? "").Split(';').Select(x => x.Trim()).Where(x => x.Length > 0).Distinct(StringComparer.Ordinal).ToList();
        if (debuts.FirstOrDefault(x => x.Length > 18) is { } long_)
            return (null, new ChampEnErreur(CritereFiltre, $"« {CritereFiltre} » : un début de code a 18 caractères au plus (ARTCL_CODE_ARTICLE_GREFFE), « {long_} » en a {long_.Length}."));
        string[] types = type == TypePrincipaux ? ["PR"] : type == TypeTitres ? ["TI"] : ["TI", "PR"];
        return (new CriteresTarif(jour, debuts, types, type, etat), null);
    }

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => Task.FromResult(new LignesLues([], 0));

    public async Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var (criteres, refus) = LireCriteres(recherche.Critere, aujourdhui);
        if (criteres is null) return new LignesLues([], 0);
        var articles = await ArticlesAsync(baseGreffe, null, criteres, null, ct);
        if (refus is null && !string.IsNullOrWhiteSpace(recherche.Texte))
        {
            var texte = recherche.Texte.Trim();
            articles = [.. articles.Where(a => a.Code.Contains(texte, StringComparison.CurrentCultureIgnoreCase)
                                              || a.Libelle.Contains(texte, StringComparison.CurrentCultureIgnoreCase))];
        }
        return new LignesLues([.. articles.Take(plafond).Select(Ligne)], articles.Count);
    }

    private static LigneLue Ligne(ArticleTarif a)
    {
        var titre = a.Type == "TI";
        string Montant(decimal m) => m.ToString("0.00", CultureInfo.InvariantCulture);
        return new LigneLue(a.Code, FormeLigne.Joindre(a.Libelle, titre ? "titre" : "principal", $"{CriteresConsultation.Euros(a.Ttc)} TTC"),
                            titre ? GroupeTitres : GroupePrincipaux, "Validee", [])
        {
            Id = a.Id.ToString(CultureInfo.InvariantCulture),
            Valeurs = [a.Code, a.Libelle, a.Type, Montant(a.Ht), Montant(a.Tva), Montant(a.Ttc), a.TauxBase.ToString("0.###", CultureInfo.InvariantCulture)],
        };
    }

    /// <summary>Les articles du tarif aux <paramref name="criteres"/> (la lecture de l'ecran, et le controle de l'ecrivain), limites a
    /// <paramref name="ids"/> s'il est donne ; triés par code, comme l'etat (ORDER BY PR_CODE_ARTICLE_RIG, :397 et :592).</summary>
    internal static async Task<List<ArticleTarif>> ArticlesAsync(SqlConnection cnx, SqlTransaction? tx, CriteresTarif criteres, int[]? ids,
                                                                 CancellationToken ct)
    {
        var lus = new List<ArticleTarif>();
        await using var r = await LecteurArticles.Lire(cnx, tx, RequeteArticles("v2.", criteres, ids), ct, [.. Parametres(criteres)]);
        while (await r.ReadAsync(ct))
            lus.Add(new ArticleTarif(r.GetInt32(0), FormeLigne.Texte(r, "Code"), FormeLigne.Texte(r, "Libelle"), FormeLigne.Texte(r, "Type"),
                                     Decimal(r, "Ht"), Decimal(r, "Tva"), Decimal(r, "Ttc"), Decimal(r, "TauxBase")));
        return lus;
    }

    private static decimal Decimal(SqlDataReader r, string colonne)
        => r[colonne] is DBNull ? 0m : Convert.ToDecimal(r[colonne], CultureInfo.InvariantCulture);

    /// <summary>Les parametres des requetes : le jour (23:59:59, comme RIG v2) et un debut de code par filtre (@f0, @f1...).</summary>
    internal static IEnumerable<SqlParameter> Parametres(CriteresTarif c)
    {
        yield return new SqlParameter("@le", System.Data.SqlDbType.DateTime) { Value = c.Jour.AddDays(1).AddSeconds(-1) };
        for (var i = 0; i < c.Debuts.Count; i++)
            yield return new SqlParameter($"@f{i}", System.Data.SqlDbType.VarChar, 40) { Value = Echapper(c.Debuts[i]) + "%" };
    }

    /// <summary>
    /// La requete telle que l'etat la relit (REQUETE de la file des editions, EditionsEtatsV2) : les noms de RIG v2 (sans schema) et les
    /// parametres remplaces par leurs valeurs (le jour en « aaaa-mm-jj 23:59:59 », comme :383 ; un debut de code entre quotes doublees).
    /// </summary>
    internal static string PourEtat(string requete, CriteresTarif c)
    {
        var texte = requete;
        for (var i = c.Debuts.Count - 1; i >= 0; i--)
            texte = texte.Replace($"@f{i}", "'" + (Echapper(c.Debuts[i]) + "%").Replace("'", "''", StringComparison.Ordinal) + "'", StringComparison.Ordinal);
        return texte.Replace("@le", $"'{c.Jour.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)} 23:59:59'", StringComparison.Ordinal);
    }

    /// <summary>Un debut de code cherche tel quel : les caracteres speciaux de LIKE echappes (RIG v2 les laisse jouer, DQ(code &amp; "%")).</summary>
    private static string Echapper(string debut)
        => debut.Replace("[", "[[]", StringComparison.Ordinal).Replace("%", "[%]", StringComparison.Ordinal).Replace("_", "[_]", StringComparison.Ordinal);

    // ------------------------------------------------------------------------------------------------------------------- LE CALCUL EN SQL
    // {s} = le schema des tables de RIG v2 : « v2. » dans la base V3, rien dans la requete de l'etat (les noms de RIG v2).

    /// <summary>La charge d'un type (BO, IN, DE, DS) d'un article (m_ConstruitRequete, ARTICLE.cls:901-931) : sa composition, deja appliquee
    /// et active, sans un enfant d'un autre type au meme code et d'identifiant plus grand ; la plus recente (BO, IN :
    /// BaseRetournerPrixBodacc/Inpi, :381-472) ou la somme code par code (DE, DS : BaseRetournerPrixDEBOURS/DEBOURSSoumis, :474-590).</summary>
    private static string Charge(string s, string idPere, string type, bool somme)
    {
        var enfants = $"""
            FROM {s}ARTICLE_COMPOSITION AS cc JOIN {s}ARTICLE AS cf ON cf.ARTCL_ID_ARTCL = cc.X_ARTCP_ID_ARTCL_FILS
            WHERE cc.X_ARTCP_ID_ARTCL_PERE = {idPere} AND cf.ARTCL_TYPE_ARTICLE = '{type}' AND cf.ARTCL_DATE_APPLICATION <= @le AND cf.ARTCL_STATUT = 'A'
              AND NOT EXISTS (SELECT 1 FROM {s}ARTICLE_COMPOSITION AS c2 JOIN {s}ARTICLE AS g2 ON g2.ARTCL_ID_ARTCL = c2.X_ARTCP_ID_ARTCL_FILS
                              WHERE c2.X_ARTCP_ID_ARTCL_PERE = {idPere} AND g2.ARTCL_TYPE_ARTICLE <> '{type}' AND g2.ARTCL_DATE_APPLICATION <= @le
                                AND g2.ARTCL_STATUT = 'A' AND g2.ARTCL_CODE_ARTICLE_RIG = cf.ARTCL_CODE_ARTICLE_RIG AND cf.ARTCL_ID_ARTCL < g2.ARTCL_ID_ARTCL)
            """;
        return somme
            ? $"ISNULL((SELECT SUM(x.Prix) FROM (SELECT cf.ARTCL_PRIX_UHT AS Prix, ROW_NUMBER() OVER (PARTITION BY cf.ARTCL_CODE_ARTICLE_RIG ORDER BY cf.ARTCL_ID_ARTCL DESC) AS n {enfants}) AS x WHERE x.n = 1), 0)"
            : $"ISNULL((SELECT TOP (1) cf.ARTCL_PRIX_UHT {enfants} ORDER BY cf.ARTCL_ID_ARTCL DESC), 0)";
    }

    /// <summary>Le prix d'une version chargee <paramref name="a"/> (ses colonnes ARTCL_*) : OUTER APPLY qui rend {p}.Ht, {p}.Bo, {p}.Inpi,
    /// {p}.De, {p}.Taux -- ChargementSQL ne les charge que pour un principal (ARTICLE.cls:153-159) ; sinon HT = le prix, le reste a 0.</summary>
    private static string Prix(string s, string a, string p) => $"""
        OUTER APPLY (SELECT TOP (1) tg.ARTTV_TAUX_TVA AS T FROM {s}ARTICLE_TVA AS tg JOIN {s}ARTICLE_GROUPE AS gg ON tg.ARTTV_ID_ARTTV = gg.ARTGR_ID_ARTTV
                     WHERE gg.ARTGR_ID_ARTGR = {a}.ARTCL_ID_ARTGR AND tg.ARTTV_DATE_APPLICATION <= @le ORDER BY tg.ARTTV_ID_ARTTV DESC) AS {p}g
        OUTER APPLY (SELECT TOP (1) tn.ARTTV_TAUX_TVA AS T FROM {s}ARTICLE_TVA AS tn
                     WHERE tn.ARTTV_DATE_APPLICATION <= @le AND tn.ARTTV_CODE NOT LIKE 'D%' AND tn.ARTTV_TAUX_TVA <> 0 ORDER BY tn.ARTTV_DATE_APPLICATION DESC) AS {p}n
        OUTER APPLY (SELECT
            CAST(CASE WHEN {a}.ARTCL_TYPE_ARTICLE = 'PR' THEN ROUND(ISNULL({a}.ARTCL_PRIX_UHT, 0) + {Charge(s, $"{a}.ARTCL_ID_ARTCL", "DS", true)}, 2)
                      ELSE ISNULL({a}.ARTCL_PRIX_UHT, 0) END AS decimal(19, 4)) AS Ht,
            CAST(CASE WHEN {a}.ARTCL_TYPE_ARTICLE = 'PR' THEN {Charge(s, $"{a}.ARTCL_ID_ARTCL", "BO", false)} ELSE 0 END AS decimal(19, 4)) AS Bo,
            CAST(CASE WHEN {a}.ARTCL_TYPE_ARTICLE = 'PR' THEN {Charge(s, $"{a}.ARTCL_ID_ARTCL", "IN", false)} ELSE 0 END AS decimal(19, 4)) AS Inpi,
            CAST(CASE WHEN {a}.ARTCL_TYPE_ARTICLE = 'PR' THEN {Charge(s, $"{a}.ARTCL_ID_ARTCL", "DE", true)} ELSE 0 END AS decimal(19, 4)) AS De,
            CAST(CASE WHEN {a}.ARTCL_TYPE_ARTICLE <> 'PR' THEN 0 WHEN {p}g.T > 0 THEN ROUND(ISNULL({p}n.T, {p}g.T), 2) ELSE ROUND(ISNULL({p}g.T, 0), 2) END AS decimal(9, 4)) AS Taux
        ) AS {p}
        """;

    /// <summary>CalculerTotalTTCArticleWithParam (ARTICLE.cls:1077-1113) pour une quantite <paramref name="q"/> : HT x q x (1 + TVA), 0 sans
    /// HT, plus les charges x q, au centime.</summary>
    private static string Ttc(string p, string q)
        => $"ROUND(CASE WHEN {p}.Ht <> 0 THEN {p}.Ht * {q} * (1 + {p}.Taux / 100) ELSE 0 END + ({p}.Bo + {p}.Inpi + {p}.De) * {q}, 2)";

    /// <summary>La version en vigueur d'un code greffe (ChargementSQL, ARTICLE.cls:95-100 : appliquee le jour choisi, active, la plus recente).</summary>
    private static string EnVigueur(string s, string code) => $"""
        (SELECT TOP (1) ev.ARTCL_ID_ARTCL, ev.ARTCL_TYPE_ARTICLE, ev.ARTCL_PRIX_UHT, ev.ARTCL_ID_ARTGR, ev.ARTCL_NB_TX_BASE, ev.ARTCL_NB_TX_BASE_FRAIS
         FROM {s}ARTICLE AS ev WHERE ev.ARTCL_CODE_ARTICLE_GREFFE = {code} AND ev.ARTCL_DATE_APPLICATION <= @le AND ev.ARTCL_STATUT = 'A'
         ORDER BY ev.ARTCL_DATE_APPLICATION DESC, ev.ARTCL_ID_ARTCL DESC)
        """;

    /// <summary>Les lignes de la composition d'un article retenues par la requete de RIG v2 (frmEditionTarif.frm:381-383 : enfant actif ou
    /// absent, applique le jour choisi ou absent).</summary>
    private static string CompositionRetenue(string s, string idPere) => $"""
        FROM {s}ARTICLE_COMPOSITION AS kc JOIN {s}ARTICLE AS kf ON kf.ARTCL_ID_ARTCL = kc.X_ARTCP_ID_ARTCL_FILS
        WHERE kc.X_ARTCP_ID_ARTCL_PERE = {idPere} AND (kf.ARTCL_STATUT = 'A' OR kf.ARTCL_STATUT IS NULL)
          AND (kf.ARTCL_DATE_APPLICATION <= @le OR kf.ARTCL_DATE_APPLICATION IS NULL)
        """;

    /// <summary>Les versions en vigueur editees (alias v, leurs prix pv, la somme des composants d'un titre ti, les montants x) : une par code
    /// greffe, du type et du filtre choisis, sauf un article dont la composition existe et n'a aucune ligne retenue ; limitees a
    /// <paramref name="ids"/> s'il est donne. Rend le FROM et le WHERE, pour que l'etat y ajoute ses composants.</summary>
    private static (string From, string Where) Versions(string s, CriteresTarif c, int[]? ids)
    {
        var filtre = c.Debuts.Count == 0 ? "" : "AND (" + string.Join(" OR ", c.Debuts.Select((_, i) => $"v.ARTCL_CODE_ARTICLE_GREFFE LIKE @f{i}")) + ")";
        var liste = ids is null ? "" : ids.Length == 0 ? "AND 1 = 0" : $"AND v.ARTCL_ID_ARTCL IN ({string.Join(", ", ids)})";
        var from = $"""
            (SELECT a.*, ROW_NUMBER() OVER (PARTITION BY a.ARTCL_CODE_ARTICLE_GREFFE ORDER BY a.ARTCL_DATE_APPLICATION DESC, a.ARTCL_ID_ARTCL DESC) AS Rang
             FROM {s}ARTICLE AS a WHERE a.ARTCL_DATE_APPLICATION <= @le AND a.ARTCL_STATUT = 'A') AS v
            {Prix(s, "v", "pv")}
            OUTER APPLY (SELECT SUM({Ttc("pk", "kq.Q")}) AS Ttc,
                                SUM(ROUND({Ttc("pk", "kq.Q")} - (pk.Ht + pk.Bo + pk.De + pk.Inpi) * kq.Q, 2)) AS Tva,
                                SUM(ISNULL(kv.ARTCL_NB_TX_BASE, 0) * kq.Q) AS TauxBase, SUM(ISNULL(kv.ARTCL_NB_TX_BASE_FRAIS, 0) * kq.Q) AS TauxTransport
                         FROM (SELECT kf.ARTCL_CODE_ARTICLE_GREFFE AS Code, ISNULL(kc.X_ARTCP_QUANTITE, 1) AS Q {CompositionRetenue(s, "v.ARTCL_ID_ARTCL")}) AS kq
                         CROSS APPLY {EnVigueur(s, "kq.Code")} AS kv
                         {Prix(s, "kv", "pk")}
                         WHERE v.ARTCL_TYPE_ARTICLE = 'TI') AS ti
            CROSS APPLY (SELECT {Montants}) AS x
            """;
        var where = $"""
            v.Rang = 1 AND v.ARTCL_TYPE_ARTICLE IN ({string.Join(", ", c.TypesArticle.Select(t => $"'{t}'"))}) {filtre} {liste}
              AND (NOT EXISTS (SELECT 1 FROM {s}ARTICLE_COMPOSITION AS ke WHERE ke.X_ARTCP_ID_ARTCL_PERE = v.ARTCL_ID_ARTCL)
                   OR EXISTS (SELECT 1 {CompositionRetenue(s, "v.ARTCL_ID_ARTCL")}))
            """;
        return (from, where);
    }

    /// <summary>Les montants d'une version editee (alias v, pv, ti) : HT, TVA, TTC, taux de base et taux transport (:441-475).</summary>
    private const string Montants = """
        CAST(CASE WHEN v.ARTCL_TYPE_ARTICLE = 'TI' THEN 0 ELSE ISNULL(v.ARTCL_PRIX_UHT, 0) END AS decimal(13, 3)) AS PR_PRIX_UHT,
        CAST(CASE WHEN v.ARTCL_TYPE_ARTICLE = 'TI' THEN ISNULL(ti.Tva, 0)
                  ELSE ROUND(CASE WHEN pv.Ht <> 0 THEN pv.Ht * (1 + pv.Taux / 100) ELSE 0 END + pv.Bo + pv.Inpi + pv.De, 2) - pv.Ht - pv.Bo - pv.De - pv.Inpi END AS decimal(13, 3)) AS PR_MT_TVA,
        CAST(CASE WHEN v.ARTCL_TYPE_ARTICLE = 'TI' THEN ISNULL(ti.Ttc, 0)
                  ELSE ROUND(CASE WHEN pv.Ht <> 0 THEN pv.Ht * (1 + pv.Taux / 100) ELSE 0 END + pv.Bo + pv.Inpi + pv.De, 2) END AS decimal(13, 3)) AS PR_MT_TTC,
        CAST(CASE WHEN v.ARTCL_TYPE_ARTICLE = 'TI' THEN ISNULL(ti.TauxBase, 0) ELSE ISNULL(v.ARTCL_NB_TX_BASE, 0) END AS decimal(13, 3)) AS PR_TX_BASE,
        CAST(CASE WHEN v.ARTCL_TYPE_ARTICLE = 'TI' THEN ISNULL(ti.TauxTransport, 0) ELSE ISNULL(v.ARTCL_NB_TX_BASE_FRAIS, 0) END AS decimal(13, 3)) AS PR_TX_TRANS
        """;

    /// <summary>Les articles de l'ecran : une ligne par version editee.</summary>
    internal static string RequeteArticles(string s, CriteresTarif c, int[]? ids)
    {
        var (from, where) = Versions(s, c, ids);
        return $"""
            SELECT v.ARTCL_ID_ARTCL AS Id, ISNULL(v.ARTCL_CODE_ARTICLE_GREFFE, '') AS Code, ISNULL(v.ARTCL_LIBELLE, '') AS Libelle,
                   ISNULL(v.ARTCL_TYPE_ARTICLE, '') AS Type, x.PR_PRIX_UHT AS Ht, x.PR_MT_TVA AS Tva, x.PR_MT_TTC AS Ttc, x.PR_TX_BASE AS TauxBase
            FROM {from}
            WHERE {where}
            ORDER BY Code, Id
            """;
    }

    /// <summary>
    /// LES LIGNES DE L'ETAT (la table ##EDITION_TARIF, frmEditionTarif.frm:399-424, remplie :499-575 et relue :587-592) pour les versions
    /// <paramref name="ids"/> : une ligne par composant (le code greffe d'un composant n'y est qu'une fois, :470-473), ou une seule ligne
    /// sans composant ; <paramref name="processus"/> : la meme ligne par processus qui ajoute l'article (ADD_ART, :324-343), triees par
    /// processus puis article (:592). Les colonnes que RIG v2 ecrit vides : '' (PR_DATE_APPLICATION, ARTCL_ID_ARTCL, CH_DATE_APPLICATION,
    /// :528-560, et MDPRC_* pour la nomenclature, :511). Les categories : sans table de ventilation (une base de banc), aucune.
    /// </summary>
    internal static string RequeteEtat(string s, CriteresTarif c, int[] ids, bool processus, bool categories)
    {
        var (from, where) = Versions(s, c, ids);
        var pr = processus
            ? $"JOIN (SELECT DISTINCT MDPRC_CODE_PROSS, MDPRC_LIBELLE, ARTCL_CODE_ARTICLE_RIG AS CodeRig {Modeles(s)}) AS mp ON mp.CodeRig = v.ARTCL_CODE_ARTICLE_RIG"
            : "";
        var categorie = categories
            ? $"(SELECT STRING_AGG(CONCAT(ca.ARTCA_LIBELLE, ' - ', REPLACE(CONVERT(varchar(20), CAST(vc.X_ARTVC_TAUX_IMPUTATION AS float)), '.', ','), '%'), CHAR(13) + CHAR(10)) FROM {s}ARTICLE_CATEGORIE AS ca JOIN {s}ARTICLE_VENTIL_CATEGORIE AS vc ON ca.ARTCA_ID_ARTCA = vc.X_ARTVC_ID_ARTCA WHERE vc.X_ARTVC_ID_ARTCL = v.ARTCL_ID_ARTCL)"
            : "CAST(NULL AS varchar(255))";
        return $"""
            SELECT {(processus ? "mp.MDPRC_CODE_PROSS, LEFT(mp.MDPRC_LIBELLE, 70) AS MDPRC_LIBELLE" : "'' AS MDPRC_CODE_PROSS, '' AS MDPRC_LIBELLE")},
                   v.ARTCL_CODE_ARTICLE_GREFFE AS PR_CODE_ARTICLE_RIG, LEFT(v.ARTCL_LIBELLE, 255) AS PR_LIBELLE, x.PR_PRIX_UHT, v.ARTCL_TYPE_ARTICLE AS PR_TYPE_ARTICLE,
                   CAST('19000101' AS datetime) AS PR_DATE_APPLICATION, v.ARTCL_STATUT AS PR_STATUT, x.PR_TX_BASE, x.PR_TX_TRANS, {categorie} AS PR_CATEGORIE,
                   0 AS ARTCL_ID_ARTCL, v.ARTCL_CODE_ARTICLE_GREFFE AS PR_CODE_ARTICLE_GREFFE, x.PR_MT_TVA, x.PR_MT_TTC,
                   CONCAT(ch.CodeRig, CASE WHEN ch.Q > 1 THEN CONCAT(' x ', ch.Q) ELSE '' END) AS CH_CODE_ARTICLE_RIG, LEFT(ch.Libelle, 255) AS CH_LIBELLE,
                   CAST(chv.ARTCL_PRIX_UHT * ch.Q AS decimal(13, 3)) AS CH_PRIX_UHT, ISNULL(ch.Type, '') AS CH_TYPE_ARTICLE,
                   CAST('19000101' AS datetime) AS CH_DATE_APPLICATION, ISNULL(ch.Statut, '') AS CH_STATUT, ISNULL(ch.Code, '') AS CH_CODE_ARTICLE_GREFFE
            FROM {from}
            OUTER APPLY (SELECT kf.ARTCL_CODE_ARTICLE_RIG AS CodeRig, kf.ARTCL_CODE_ARTICLE_GREFFE AS Code, kf.ARTCL_LIBELLE AS Libelle, kf.ARTCL_TYPE_ARTICLE AS Type,
                                kf.ARTCL_STATUT AS Statut, ISNULL(kc.X_ARTCP_QUANTITE, 1) AS Q, kc.X_ARTCP_CLASSEMENT AS Classement,
                                ROW_NUMBER() OVER (PARTITION BY kf.ARTCL_CODE_ARTICLE_GREFFE ORDER BY kc.X_ARTCP_CLASSEMENT, kf.ARTCL_DATE_APPLICATION DESC) AS n
                         {CompositionRetenue(s, "v.ARTCL_ID_ARTCL")}) AS ch
            OUTER APPLY {EnVigueur(s, "ch.Code")} AS chv
            {pr}
            WHERE {where}
              AND (ch.n IS NULL OR ch.n = 1)
            ORDER BY {(processus ? "mp.MDPRC_CODE_PROSS, " : "")}v.ARTCL_CODE_ARTICLE_GREFFE, ch.Classement
            """;
    }

    /// <summary>Les processus qui ajoutent un article (ULT ADD_ART : frmEditionTarif.frm:332-343 et :631-639) : le FROM et le WHERE de RIG v2.</summary>
    private static string Modeles(string s) => $"""
        FROM {s}MODELE_OPERATION INNER JOIN {s}ADAPTATEUR_OPERATION ON MDOPR_ID_MDOPR = ADPOP_ID_MDOPR
        INNER JOIN {s}ADAPTATEUR_ULT ON MDOPR_ID_MDOPR = ADPUL_ID_MDOPR
        INNER JOIN {s}MODELE_ETAPE ON ADPOP_ID_MDLTP = MDETP_ID_MDLTP
        INNER JOIN {s}MODELE_PROCESSUS INNER JOIN {s}ADAPTATEUR_ETAPE ON MDPRC_ID_MDPRC = ADPET_ID_MDPRC ON MDETP_ID_MDLTP = ADPET_ID_MDLTP
        INNER JOIN {s}ARTICLE ON ADPUL_ATTRIBUT_EN_SORTIE = ARTCL_CODE_ARTICLE_RIG
        WHERE ADPUL_CODE = 'ADD_ART'
        """;

    /// <summary>Les tables des modeles de processus que lisent les deux etats par processus (frmEditionTarif.frm:324-343, :631-639).</summary>
    internal static readonly string[] TablesModeles =
        ["MODELE_OPERATION", "ADAPTATEUR_OPERATION", "ADAPTATEUR_ULT", "MODELE_ETAPE", "MODELE_PROCESSUS", "ADAPTATEUR_ETAPE"];

    /// <summary>« Articles - Processus » (m_PreparerRecordset2, frmEditionTarif.frm:613-652) : la requete de RIG v2, limitee aux codes edites.</summary>
    internal static string RequeteArticlesProcessus(string s, IReadOnlyCollection<string> codes) => $"""
        SELECT DISTINCT ARTCL_CODE_ARTICLE_GREFFE, ARTCL_LIBELLE, MDPRC_CODE_PROSS, MDPRC_LIBELLE
        {Modeles(s)}
          AND ARTCL_CODE_ARTICLE_GREFFE IN ({string.Join(", ", codes.Select(c => "'" + c.Replace("'", "''", StringComparison.Ordinal) + "'"))})
        ORDER BY ARTCL_CODE_ARTICLE_GREFFE, MDPRC_CODE_PROSS
        """;
}
