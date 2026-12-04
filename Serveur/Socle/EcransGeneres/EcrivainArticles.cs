using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using static RigV3.Serveur.Socle.EcransGeneres.LecteurArticles;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Articles tarifaires » (PROC_ARTICLE) : AJOUTER un article principal et MODIFIER le libelle ou le prix d'un article, dans la grille.
/// Mode d'emploi : EcrivainEcran.cs ; les lignes : LecteurArticles.cs. Plan « RIG v3 100 % fonctionnel », lot 13, 27/11/2026. Les
/// cellules arrivent par libelle de colonne (« Libellé », « Prix HT »...).
///
/// SOURCE (ancien RIG) : PROC_ARTICLE (D:\RigApplication\Source\RIG\DLL\Processus\PROC_ARTICLE), la sauvegarde DoSauveAfterEtape
/// (PROC_ARTICLE.cs:322-430) : pour chaque article sauve, l'agent et la date sont reecrits (« ARTCL_ID_UTLST = utilisateur courant,
/// ARTCL_DATE_CREATION = DateTime.Now », :361-362) puis Sauve (:363).
/// MODIFIER (la derniere version, celle que la V2 ouvre, :103) : « Libellé » (ARTCL_LIBELLE) et « Prix HT » (ARTCL_PRIX_UHT).
///   Controles, avant toute ecriture : le libelle ne peut etre vide (« Le libellé principal d'un article ne doit pas être vide »,
///   OPE_DONNEES_SPECIFIQUES.cs:94-96) ; un titre n'a pas de prix propre (SetTypeChosenTitre masque le montant UHT, proc_article.md:
///   167) ; le code ne change pas hors creation (lecture seule, proc_article.md:159), ni le type d'un article existant (combo en
///   lecture seule hors creation, OPE_DONNEES_COMMUNES_IDENTIFICATION.cs:50) ; un prix illisible ; rien de change.
/// AJOUTER (le mode creation, :109-118) : un article principal (PR) ; les valeurs de creation de la V2 : prix 0 et date
///   d'application du jour par defaut (:111-112), date de creation et agent (:113-114), groupe de TVA = le plus recent des groupes
///   des articles principaux (« select top 1 ARTGR_ID_ARTGR from ARTICLE_GROUPE inner join ARTICLE_TVA … where ARTGR_TYPE_ARTICLE =
///   'PR' order by ARTTV_DATE_APPLICATION desc », :115-117) ; le code greffe est le code saisi (OPE_DONNEES_SPECIFIQUES.cs:149) ;
///   statut A, sans frais d'huissier ni regroupement (defauts de la table). Controles : le type est obligatoire et un titre n'est pas
///   cree ici (sa composition n'est pas reprise) ; « Le code article ne doit pas être vide » (OPE_DONNEES_SPECIFIQUES.cs:98-100) ;
///   un code deja porte par un article (DoVerifyUniqueness, ProcArticleExtensions.cs:15-21) ; le libelle ; « Interdit de saisir une
///   valeur d'application passée » (OPE_DONNEES_SPECIFIQUES.cs:91-92) ; aucun groupe de TVA des articles principaux.
/// L'AGENT : son identifiant RIG v2 (soc.Compte.IdV2). Une base ou ARTCL_ID_UTLST est obligatoire refuse un agent sans identifiant V2.
/// CHARGES LIEES (lot 15 du plan-0b5d53ce, 04/12/2026, conv-2364) : la colonne « Charges liées » porte les codes des charges de la version,
///   separes par des virgules -- la grille des charges liees de la V2 (OPE_DONNEES_COMMUNES_CHARGES_LIEES : les charges disponibles sont la
///   derniere version ACTIVE de chaque code BO, IN ou D*, PROC_ARTICLE.cs:159 ; l'ajout cree un lien de quantite 1 et de rang suivant,
///   ChargesAppliquees_CollectionChanged, :445-470). A l'enregistrement (DoSauveAfterEtape, :398-408) les liens initiaux de l'article vers
///   des charges sont supprimes et les liens choisis reinseres (X_ARTCP_QUANTITE 1, X_ARTCP_CLASSEMENT dans l'ordre). Une charge inconnue
///   ou en sommeil est refusee en rouge ; un titre n'a pas de charges propres (la V2 ne montre la grille que pour un principal,
///   ETP_DONNEES_COMMUNES.cs:39-47). Les charges se creent dans « Charges » (EcrivainCharges.cs).
/// CHAMPS EN ROUGE (lot 1 du plan-0b5d53ce) : chaque controle de colonne refuse sa cellule (ChampEnErreur de la colonne), tous joues
///   avant de refuser.
/// NON REPRIS (nommes) : la demande V2 du processus, creee et cloturee d'un coup pour chaque article (« Création / Modification de
/// l'article … », :359, :367) -- une trace, que le journal des gestes remplace (decision du plan) ; les versions par periode, leurs
/// liens ARTICLE_CORRESP et le clonage (OPE_HISTORISATION_ARTICLE) ; la propagation du libelle a toutes les versions (proposee par
/// la V2, OPE_DONNEES_SPECIFIQUES.cs:157-174) : seule la derniere version change ; la composition d'un titre (le titre se compose
/// d'articles principaux, hors parametrage des tarifs du lot 15) ; la recuperation d'un code orphelin (GetUniqueCodeArticle,
/// PROC_ARTICLE.cs:552-607).
/// TRACE : famille « reglage », « a cree » / « a modifie », avant et apres.
/// </summary>
internal sealed class EcrivainArticles : IEcrivainEcran
{
    public string Procedure => "PROC_ARTICLE";
    public string Ecran => "Articles tarifaires";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Ajouter, TypeGeste.Modifier];

    internal const string LibelleVide = "Le libellé principal d'un article ne doit pas être vide";
    internal const string CodeVide = "Le code article ne doit pas être vide";
    internal const string DatePassee = "Interdit de saisir une valeur d'application passée";
    internal const string TitreSansPrix = "Un titre composé n'a pas de prix propre : son prix est la somme de ses composants.";

    public Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct) => geste.Demande.Type switch
    {
        TypeGeste.Ajouter => AjouterAsync(geste, ct),
        _ => ModifierAsync(geste, ct),
    };

    private static string? Cellule(GesteEnCours geste, string colonne) => geste.Demande.Valeurs.TryGetValue(colonne, out var v) ? v : null;

    private sealed record Article(int Id, string Code, string Libelle, string Type, decimal Prix, DateTime Application);

    /// <summary>Une charge disponible (PROC_ARTICLE.cs:159) : la derniere version active d'un code BO, IN ou D*.</summary>
    private sealed record ChargeLiee(int Id, string Code);

    private static async Task<IssueGeste> ModifierAsync(GesteEnCours geste, CancellationToken ct)
    {
        var id = geste.Demande.Ids.FirstOrDefault() ?? "";
        if (CriteresConsultation.Entier(id) is not { } n || await ArticleAsync(geste, n, ct) is not { } a)
            return IssueGeste.Refuser($"Article introuvable dans la base du greffe ({id}).");

        var erreurs = new List<ChampEnErreur>();
        if (Cellule(geste, ColCode) is { } code && code.Trim() != a.Code)
            erreurs.Add(new(ColCode, $"Le code d'un article existant ne se modifie pas : « {a.Code} » est en lecture seule hors création (RIG v2)."));
        if (Cellule(geste, ColType) is { } type && CodeType(type) != a.Type)
            erreurs.Add(new(ColType, "On ne change pas le type d'un article existant (RIG v2 : le type est en lecture seule hors création)."));
        if (Cellule(geste, ColPeriode) is { } periode && periode.Trim() != Periode(a.Application))
            erreurs.Add(new(ColPeriode, "La période de validité est celle de la version : les versions par période ne sont pas reprises dans RIG v3."));

        var libelle = Cellule(geste, ColLibelle)?.Trim() ?? a.Libelle;
        if (libelle.Length == 0) erreurs.Add(new(ColLibelle, LibelleVide));
        var prix = a.Prix;
        if (Cellule(geste, ColPrix) is { } saisie && saisie.Trim() != CriteresConsultation.MontantFiche(a.Prix))
        {
            if (a.Type == "TI") erreurs.Add(new(ColPrix, TitreSansPrix));
            else if (CriteresConsultation.Montant(saisie) is not { } lu) erreurs.Add(new(ColPrix, $"« {ColPrix} » : montant illisible ({saisie})."));
            else prix = decimal.Round(lu, 2);
        }
        var avantCharges = await ChargesLieesAsync(geste, a.Id, ct);
        ChargeLiee[]? charges = null;
        if (Cellule(geste, ColCharges) is { } saisieCharges)
        {
            if (a.Type == "TI" && saisieCharges.Trim().Length > 0) erreurs.Add(new(ColCharges, "Un titre composé n'a pas de charges liées : elles sont portées par ses articles principaux (RIG v2)."));
            else charges = await ChargesAsync(geste, saisieCharges, erreurs, ct);
        }
        if (erreurs.Count > 0) return IssueGeste.Refuser(erreurs.ToArray());
        var chargesChangent = charges is not null && !charges.Select(c => c.Code).SequenceEqual(avantCharges, StringComparer.Ordinal);
        if (libelle == a.Libelle && prix == a.Prix && !chargesChangent)
            return IssueGeste.Refuser("Rien à enregistrer : ni le libellé, ni le prix, ni les charges liées ne changent.");

        var agent = await AgentV2Async(geste, ct);
        await geste.EcrireAsync("""
            UPDATE v2.ARTICLE SET ARTCL_LIBELLE = @libelle, ARTCL_PRIX_UHT = @prix, ARTCL_DATE_CREATION = @maintenant,
                ARTCL_ID_UTLST = ISNULL(@agent, ARTCL_ID_UTLST)
            WHERE ARTCL_ID_ARTCL = @id
            """, ct, new SqlParameter("@libelle", libelle), new SqlParameter("@prix", prix), new SqlParameter("@maintenant", geste.Maintenant),
            new SqlParameter("@agent", (object?)agent ?? DBNull.Value), new SqlParameter("@id", a.Id));
        if (chargesChangent) await LierChargesAsync(geste, a.Id, charges!, remplacer: true, ct);
        var apresCharges = chargesChangent ? charges!.Select(c => c.Code).ToArray() : avantCharges;
        var trace = new TraceGeste("reglage", $"l'article tarifaire {a.Code}", id, "a modifie",
            new { Libelle = a.Libelle, PrixHt = CriteresConsultation.MontantFiche(a.Prix), Charges = string.Join(", ", avantCharges) },
            new { Libelle = libelle, PrixHt = CriteresConsultation.MontantFiche(prix), Charges = string.Join(", ", apresCharges) });
        return IssueGeste.Ecrit($"Article {a.Code} enregistré : {libelle}, {CriteresConsultation.Euros(prix)} HT"
            + (chargesChangent ? $", charges liées : {(apresCharges.Length > 0 ? string.Join(", ", apresCharges) : "aucune")}." : "."), [id], trace);
    }

    private static async Task<IssueGeste> AjouterAsync(GesteEnCours geste, CancellationToken ct)
    {
        var erreurs = new List<ChampEnErreur>();
        var type = CodeType(Cellule(geste, ColType));
        if (type is null) erreurs.Add(new(ColType, $"« {ColType} » est obligatoire : {Principal} (PR)."));
        else if (type == "TI") erreurs.Add(new(ColType, "Un titre composé se crée avec sa composition, que RIG v3 ne reprend pas : créez un article principal."));
        var code = Cellule(geste, ColCode)?.Trim() ?? "";
        if (code.Length == 0) erreurs.Add(new(ColCode, CodeVide));
        else if (code.Length > 18) erreurs.Add(new(ColCode, $"« {ColCode} » : 18 caractères au plus ({code})."));
        else
        {
            await using var r = await geste.LireAsync("SELECT COUNT(*) FROM v2.ARTICLE WHERE ARTCL_CODE_ARTICLE_RIG = @code", ct, new SqlParameter("@code", code));
            await r.ReadAsync(ct);
            if (r.GetInt32(0) > 0) erreurs.Add(new(ColCode, $"Le code article {code} existe déjà : RIG v2 le refuse (un code est unique)."));
        }
        var libelle = Cellule(geste, ColLibelle)?.Trim() ?? "";
        if (libelle.Length == 0) erreurs.Add(new(ColLibelle, LibelleVide));
        var application = geste.Maintenant.Date;
        if (Cellule(geste, ColPeriode) is { Length: > 0 } periode)
        {
            if (CriteresConsultation.Date(periode.Trim().Replace("depuis le ", "", StringComparison.Ordinal)) is not { } lue)
                erreurs.Add(new(ColPeriode, $"« {ColPeriode} » : date d'application illisible ({periode})."));
            else if (lue.Date < geste.Maintenant.Date) erreurs.Add(new(ColPeriode, DatePassee));
            else application = lue.Date;
        }
        var prix = 0m;
        if (Cellule(geste, ColPrix) is { Length: > 0 } saisie)
        {
            if (CriteresConsultation.Montant(saisie) is not { } lu) erreurs.Add(new(ColPrix, $"« {ColPrix} » : montant illisible ({saisie})."));
            else prix = decimal.Round(lu, 2);
        }
        var charges = await ChargesAsync(geste, Cellule(geste, ColCharges), erreurs, ct);

        int? groupe = null;
        await using (var r = await geste.LireAsync("""
            SELECT TOP (1) g.ARTGR_ID_ARTGR FROM v2.ARTICLE_GROUPE AS g INNER JOIN v2.ARTICLE_TVA AS t ON g.ARTGR_ID_ARTTV = t.ARTTV_ID_ARTTV
            WHERE g.ARTGR_TYPE_ARTICLE = 'PR' ORDER BY t.ARTTV_DATE_APPLICATION DESC
            """, ct))
            if (await r.ReadAsync(ct)) groupe = r.GetInt32(0);
        if (groupe is null && erreurs.Count == 0)
            return IssueGeste.Refuser("Aucun groupe de TVA des articles principaux (ARTICLE_GROUPE) : RIG v2 ne peut pas rattacher l'article à sa TVA. Créez un taux dans « Taux de TVA ».");
        var agent = await AgentV2Async(geste, ct);
        if (agent is null)
        {
            await using var r = await geste.LireAsync("SELECT COLUMNPROPERTY(OBJECT_ID('v2.ARTICLE'), 'ARTCL_ID_UTLST', 'AllowsNull')", ct);
            if (await r.ReadAsync(ct) && !r.IsDBNull(0) && r.GetInt32(0) == 0 && erreurs.Count == 0)
                return IssueGeste.Refuser("Votre compte n'a pas d'utilisateur RIG v2 : l'article ne peut pas porter son auteur (ARTCL_ID_UTLST).");
        }
        if (erreurs.Count > 0) return IssueGeste.Refuser(erreurs.ToArray());

        var nouveau = await geste.InsererAsync("v2.ARTICLE", "ARTCL_ID_ARTCL", new Dictionary<string, object?>
        {
            ["ARTCL_CODE_ARTICLE_RIG"] = code, ["ARTCL_CODE_ARTICLE_GREFFE"] = code, ["ARTCL_LIBELLE"] = libelle, ["ARTCL_PRIX_UHT"] = prix,
            ["ARTCL_TYPE_ARTICLE"] = type, ["ARTCL_DATE_APPLICATION"] = application, ["ARTCL_STATUT"] = "A",
            ["ARTCL_DATE_CREATION"] = geste.Maintenant, ["ARTCL_ID_UTLST"] = agent, ["ARTCL_ID_ARTGR"] = groupe,
            ["ARTCL_HUISSIER"] = false, ["ARTCL_REGROUPE_FACTURE"] = false,
        }, ct);
        if (charges.Length > 0) await LierChargesAsync(geste, nouveau, charges, remplacer: false, ct);
        var id = nouveau.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var codes = charges.Select(c => c.Code).ToArray();
        var trace = new TraceGeste("reglage", $"l'article tarifaire {code}", id, "a cree", null,
            new { Code = code, Libelle = libelle, PrixHt = CriteresConsultation.MontantFiche(prix), Application = FormeLigne.Date(application), Charges = string.Join(", ", codes) });
        return IssueGeste.Ecrit($"Article {code} créé : {libelle}, {CriteresConsultation.Euros(prix)} HT, applicable {Periode(application)}"
            + (codes.Length > 0 ? $", charges liées : {string.Join(", ", codes)}." : "."), [id], trace);
    }

    /// <summary>Les charges saisies (« 840, 801 ») : chacune la derniere version ACTIVE de son code BO, IN ou D* (ChargesDispo,
    /// PROC_ARTICLE.cs:159), une seule fois ; un code inconnu, en sommeil ou qui n'est pas une charge est refuse en rouge.</summary>
    private static async Task<ChargeLiee[]> ChargesAsync(GesteEnCours geste, string? saisie, List<ChampEnErreur> erreurs, CancellationToken ct)
    {
        var codes = (saisie ?? "").Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct(StringComparer.Ordinal).ToArray();
        var lues = new List<ChargeLiee>();
        var inconnues = new List<string>();
        foreach (var code in codes)
        {
            await using var r = await geste.LireAsync("""
                SELECT TOP (1) ARTCL_ID_ARTCL FROM v2.ARTICLE
                WHERE ARTCL_CODE_ARTICLE_RIG = @code AND (ARTCL_TYPE_ARTICLE IN ('BO', 'IN') OR ARTCL_TYPE_ARTICLE LIKE 'D%') AND ARTCL_STATUT = 'A'
                ORDER BY ARTCL_DATE_APPLICATION DESC, ARTCL_ID_ARTCL DESC
                """, ct, new SqlParameter("@code", code));
            if (await r.ReadAsync(ct)) lues.Add(new ChargeLiee(r.GetInt32(0), code));
            else inconnues.Add(code);
        }
        if (inconnues.Count > 0)
            erreurs.Add(new(ColCharges, $"{string.Join(", ", inconnues)} : {(inconnues.Count > 1 ? "ces codes ne sont pas des charges actives" : "ce code n'est pas une charge active")} du greffe (BODACC, INPI ou débours, « Charges »)."));
        return [.. lues.OrderBy(c => c.Code, StringComparer.Ordinal)];
    }

    /// <summary>Les codes des charges liees a la version <paramref name="id"/> (ARTICLE_COMPOSITION vers une charge), tries.</summary>
    private static async Task<string[]> ChargesLieesAsync(GesteEnCours geste, int id, CancellationToken ct)
    {
        var codes = new List<string>();
        await using var r = await geste.LireAsync("""
            SELECT DISTINCT f.ARTCL_CODE_ARTICLE_RIG FROM v2.ARTICLE_COMPOSITION AS c JOIN v2.ARTICLE AS f ON f.ARTCL_ID_ARTCL = c.X_ARTCP_ID_ARTCL_FILS
            WHERE c.X_ARTCP_ID_ARTCL_PERE = @id AND f.ARTCL_TYPE_ARTICLE NOT IN ('PR', 'TI')
            """, ct, new SqlParameter("@id", id));
        while (await r.ReadAsync(ct)) codes.Add(r.GetString(0).Trim());
        return [.. codes.Order(StringComparer.Ordinal)];
    }

    /// <summary>DoSauveAfterEtape (PROC_ARTICLE.cs:398-408) : les liens vers des charges supprimes (en modification), puis les liens choisis
    /// inseres, quantite 1, rang dans l'ordre (ChargesAppliquees_CollectionChanged, :445-470).</summary>
    private static async Task LierChargesAsync(GesteEnCours geste, int idArticle, ChargeLiee[] charges, bool remplacer, CancellationToken ct)
    {
        if (remplacer)
            await geste.EcrireAsync("""
                DELETE FROM v2.ARTICLE_COMPOSITION WHERE X_ARTCP_ID_ARTCL_PERE = @id
                    AND X_ARTCP_ID_ARTCL_FILS IN (SELECT ARTCL_ID_ARTCL FROM v2.ARTICLE WHERE ARTCL_TYPE_ARTICLE NOT IN ('PR', 'TI'))
                """, ct, new SqlParameter("@id", idArticle));
        var rang = 0;
        foreach (var c in charges)
            await geste.EcrireAsync("""
                INSERT INTO v2.ARTICLE_COMPOSITION (X_ARTCP_ID_ARTCL_PERE, X_ARTCP_ID_ARTCL_FILS, X_ARTCP_QUANTITE, X_ARTCP_CLASSEMENT) VALUES (@pere, @fils, 1, @rang)
                """, ct, new SqlParameter("@pere", idArticle), new SqlParameter("@fils", c.Id), new SqlParameter("@rang", ++rang));
    }

    private static async Task<Article?> ArticleAsync(GesteEnCours geste, int id, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT ARTCL_ID_ARTCL, ARTCL_CODE_ARTICLE_RIG, ARTCL_LIBELLE, ARTCL_TYPE_ARTICLE, ARTCL_PRIX_UHT, ARTCL_DATE_APPLICATION
            FROM v2.ARTICLE WITH (UPDLOCK) WHERE ARTCL_ID_ARTCL = @id AND ARTCL_TYPE_ARTICLE IN ('PR', 'TI')
            """, ct, new SqlParameter("@id", id));
        if (!await r.ReadAsync(ct)) return null;
        return new Article(r.GetInt32(0), FormeLigne.Texte(r, "ARTCL_CODE_ARTICLE_RIG"), FormeLigne.Texte(r, "ARTCL_LIBELLE"),
            FormeLigne.Texte(r, "ARTCL_TYPE_ARTICLE"), r.GetDecimal(4), r.GetDateTime(5));
    }

    /// <summary>L'utilisateur RIG v2 de l'agent (soc.Compte.IdV2) ; null s'il n'en a pas.</summary>
    private static async Task<int?> AgentV2Async(GesteEnCours geste, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT IdV2 FROM soc.Compte WHERE CompteWindows = @c", ct, new SqlParameter("@c", geste.Agent.CompteWindows));
        return await r.ReadAsync(ct) && !r.IsDBNull(0) ? r.GetInt32(0) : null;
    }
}
