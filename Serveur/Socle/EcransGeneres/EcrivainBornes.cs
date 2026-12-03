using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Bornes d'accueil » (PROC_BORNE, forme Operation) : les trois boutons que RIG v2 offre pour essayer le service des bornes --
/// « Calculer un prix », « Rechercher sur la borne » et « Lancer la commande de test ». Le journal qu'ils remplissent est lu par
/// LecteurJournalBornes.cs. Mode d'emploi : EcrivainEcran.cs. Lot 4 du plan « Copie de dev de RIG v3 enrichie », 29/11/2026.
///
/// SOURCE (ancien RIG) : D:\RigApplication\Source\RIG\DLL\Processus\PROC_BORNE.
///   - « Calculer un prix » (OPE_BORNE.cs:38-50) : le greffe choisi (6901, 3102, 9995, 9999, par defaut le greffe ouvert, :20-33) et
///     l'article (par defaut « TARIF#211/TTC+822/TTC », :32) partent au service SOAP (ServiceKbis.CalculPrixArticle, WebserviceKbisClientRPC\
///     App_Code\ServiceKbis.cs:106-133), qui les passe au serveur des bornes du greffe (RemoteOperation.PrixArticleLyon, Webservice
///     KbisServeurRPC\RemoteOperation.cs:87-119 : un code sans « TARIF# » devient « TARIF#<code>/TTC », :109-113), lequel calcule par
///     le moteur de facturation, FactService.PrixMultiArticleSansBatch (RIG_FactExterne\FactService.cs:154-268). Le bouton affiche
///     « Résultat : <prix> » (-1 : prix impossible). RIG v3 n'a pas de service des bornes : LE SERVEUR V3 FAIT CE CALCUL LUI-MEME, sur
///     les articles du greffe (v2.ARTICLE et ses tables), regle par regle (CalculerAsync, plus bas) ;
///   - « Rechercher sur la borne » (OPE_BORNE_AUTRE.cs:25-71, trois boutons : entreprise, dossier, bilans) et « Lancer la commande de
///     test » (OPE_BORNE_CMD.cs:31-120, deux boutons : commande en plusieurs appels, commande multi-appel) : refuses hors des greffes de
///     developpement, « Interdit hors environnements de dev » (:28-31, :36-39), refus repris au mot pres ; sur 9995 ou 9999, ils appellent
///     le service des bornes, qui cree la demande du greffe (FactService.Commande) : NON REPRIS, refuse avec le nom de la cause.
/// CE QUE LA V3 CHANGE (nomme a l'ecran, dans les consignes du descripteur) :
///   - le JOURNAL : la V2 note chaque appel de prix journalise dans BORNE_LOG / BORNE_LOG_PARAMETRE (FactService.PrixKbis, :37-91, et
///     FactService.PrixArticleLyon, :313-350 : la fonction, « COMMO » -- la base COMMON tronquee a 5 caracteres, BorneLog.CreateLog,
///     RigMetier\Borne\BorneLog.cs:18-30 --, puis « codeGreffe », « <fonction> = <prix> » et « réponse = Ok ») ; l'appel de son bouton
///     (CalculPrixArticle -> PrixMultiArticleSansBatch) ne l'y note pas, il ne laisse qu'une ligne au journal technique du serveur
///     des bornes (RIG.Common.LogWrite). RIG v3, qui fait le calcul a la place du service, le note au journal des bornes, sous la
///     fonction « CalculPrixArticle » (le nom de l'appel du bouton), avec l'article demande : l'essai se relit a l'ecran ;
///   - le GREFFE : le serveur V3 calcule sur les articles du greffe ouvert ; un autre greffe de la liste de la V2 est refuse (la V2
///     appelait le serveur des bornes de ce greffe-la) ;
///   - les CORRESPONDANCES d'articles : la V2 remplace un code par son correspondant de la periode tarifaire en cours
///     (FactService.GetNouveauCodeArticle -> Article.GetArticleCorrespondanceV2, RigMetier\Facture\Article.cs:278-321, par
///     ARTICLE_CORRESP et ARTICLE_CORRESP_PERIODE) : NON REPRIS ; un code qui a une correspondance est refuse plutot que calcule
///     sur un autre article que celui de la V2 ;
///   - les objets choisis dans la liste : la forme Operation fait choisir une ligne du journal ; le calcul ne la lit pas (la V2 n'en a
///     pas : elle calcule l'article saisi).
/// Trace : famille « reglage » (l'essai du service des bornes, comme l'aide du greffe), l'essai ecrit, « a cree ».
/// </summary>
internal sealed class EcrivainBornes : IEcrivainEcran
{
    public string Procedure => "PROC_BORNE";
    public string Ecran => "Bornes d'accueil";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Confirmer];

    /// <summary>Les gestes du descripteur (Configurer.cs), les boutons de la V2.</summary>
    internal const string CalculerUnPrix = "Calculer un prix", RechercherSurLaBorne = "Rechercher sur la borne",
                          CommandeDeTest = "Lancer la commande de test";

    /// <summary>La section du descripteur qui porte le greffe et l'article (les champs d'OPE_BORNE).</summary>
    internal const string SectionCalcul = "Calcul de prix";

    /// <summary>ult_tbxCodeArticle d'OPE_BORNE (:32), quand l'ecran n'envoie pas d'article.</summary>
    internal const string ArticleParDefaut = "TARIF#211/TTC+822/TTC";

    /// <summary>La fonction notee au journal des bornes : l'appel SOAP du bouton (OPE_BORNE.cs:44).</summary>
    internal const string Fonction = "CalculPrixArticle";

    /// <summary>OPE_BORNE_AUTRE.cs:28-31 et OPE_BORNE_CMD.cs:36-39, au mot pres.</summary>
    internal const string InterditHorsDev = "Interdit hors environnements de dev";

    internal static string NonRepris(string geste)
        => $"« {geste} » n'est pas repris dans RIG v3 : RIG v2 l'envoie au service SOAP des bornes, qui interroge ou crée la demande du greffe ; RIG v3 n'appelle aucun service externe.";

    internal static string AutreGreffe(string choisi, string ouvert)
        => $"RIG v3 calcule le prix sur les articles du greffe ouvert ({ouvert}) : ouvrez le greffe {choisi} pour calculer le sien (RIG v2 interrogeait son serveur des bornes).";

    internal static string Correspondance(string code)
        => $"L'article « {code} » a une correspondance (ARTICLE_CORRESP) : RIG v3 ne reprend pas le choix de l'article de la période tarifaire de RIG v2, le prix n'est pas calculé.";

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        var nom = geste.Demande.Nom ?? "";
        // Le greffe ouvert : celui de la reprise commune, lu dans la transaction du geste (comme EcrivainRequetesMetier).
        string? greffe;
        await using (var r = await geste.LireAsync("SELECT TOP (1) CodeGreffe FROM commun.Reprise ORDER BY ReprisLe DESC, Id DESC", ct))
            greffe = await r.ReadAsync(ct) ? r.GetString(0).Trim() : null;

        switch (nom)
        {
            case RechercherSurLaBorne or CommandeDeTest:
                return IssueGeste.Refuser(greffe is "9995" or "9999" ? NonRepris(nom) : InterditHorsDev);

            case CalculerUnPrix:
                var choisi = geste.Valeur(SectionCalcul, "Greffe")?.Trim();
                if (!string.IsNullOrEmpty(choisi) && choisi != greffe) return IssueGeste.Refuser(AutreGreffe(choisi, greffe ?? "inconnu"));
                var article = geste.Valeur(SectionCalcul, "Article")?.Trim();
                if (string.IsNullOrEmpty(article)) article = ArticleParDefaut;
                return await CalculerAsync(geste, greffe ?? "", article, ct);

            default:
                return IssueGeste.Refuser($"« {nom} » : ce geste n'existe pas dans « Bornes d'accueil ».");
        }
    }

    private static async Task<IssueGeste> CalculerAsync(GesteEnCours geste, string greffe, string article, CancellationToken ct)
    {
        // RemoteOperation.PrixArticle (:105-116) : nombreArticles 1, isTtc vrai (OPE_BORNE.cs:44).
        var liste = article.StartsWith("TARIF#", StringComparison.Ordinal) ? article : $"TARIF#{article}/TTC";
        var termes = liste.Split('#')[1].Split('+');
        foreach (var code in termes.Select(t => t.Split('/')[0]).Distinct(StringComparer.Ordinal))
            if (await ACorrespondanceAsync(geste, code, ct)) return IssueGeste.Refuser(Correspondance(code));

        var prix = await PrixAsync(geste, termes, ct);
        // ServiceKbis.CalculPrixArticle (:112-115) relit le texte « prix » en decimal ; le bouton l'affiche tel quel.
        var affiche = prix.ToString(CultureInfo.GetCultureInfo("fr-FR"));

        // Le journal des bornes (FactService.PrixArticleLyon, :314-342) : l'essai, puis ses parametres, dates du geste.
        var id = await geste.InsererAsync("commun.BORNE_LOG", "BRNLG_ID", new Dictionary<string, object?>
        {
            ["BRNLG_FONCTION"] = Fonction, ["BRNLG_CODE_GREFFE"] = "COMMO", ["BRNLG_DATE_CREATION"] = geste.Maintenant,
        }, ct);
        foreach (var (nomParametre, valeur) in new[] { ("codeGreffe", greffe), ("codeArticle", article), (Fonction, affiche), ("réponse", "Ok") })
            await geste.InsererAsync("commun.BORNE_LOG_PARAMETRE", "BRNLP_ID", new Dictionary<string, object?>
            {
                ["BRNLP_BORNE_LOG_ID"] = id, ["BRNLP_NOM_PARAMETRE"] = nomParametre, ["BRNLP_VALEUR_PARAMETRE"] = valeur,
                ["BRNLP_DATE_CREATION"] = geste.Maintenant,
            }, ct);
        var essai = id.ToString(CultureInfo.InvariantCulture);
        return IssueGeste.Ecrit($"Résultat : {affiche}", [essai],
            new TraceGeste("reglage", $"l'essai {essai} du service des bornes « {CalculerUnPrix} »", essai, "a cree", null,
                new { Greffe = greffe, Article = article, Prix = affiche }));
    }

    /// <summary>ArticleCorresp.GetArticleCorrespByCodeArticle (RigMetier\Facture\ArticleCorresp.cs:27-32) : le code est la base ou le
    /// correspondant d'une famille. Une base sans la table (elle vient de la recopie de RIG v2) n'a pas de correspondance.</summary>
    private static async Task<bool> ACorrespondanceAsync(GesteEnCours geste, string code, CancellationToken ct)
    {
        await using (var t = await geste.LireAsync("SELECT OBJECT_ID(N'v2.ARTICLE_CORRESP')", ct))
            if (!await t.ReadAsync(ct) || t.IsDBNull(0)) return false;
        await using var r = await geste.LireAsync("""
            SELECT COUNT(*) FROM v2.ARTICLE_CORRESP WHERE ARTCO_CODE_ARTICLE_CORRESP = @code OR ARTCO_CODE_ARTICLE_BASE = @code
            """, ct, new SqlParameter("@code", code));
        return await r.ReadAsync(ct) && r.GetInt32(0) > 0;
    }

    /// <summary>
    /// FactService.PrixMultiArticleSansBatch (:154-268), terme par terme (« code/TTC », « code/HT », « code/TVA ») :
    ///   - l'article : Article.GetArticle(code, maintenant) (Article.cs:185-199), sa version la plus recente deja appliquee, active ;
    ///     introuvable -> le terme est saute (:177-180) ;
    ///   - le taux de TVA : celui du premier article trouve (:181-183, Article.BaseRetournerTauxTVA, Article.cs:669-693) ;
    ///   - TTC : le prix HT (PrixArticleSansBatchExact, :130-152 -> Article.PrixHT, Article.cs:502-523) entre dans la base TTC, et les
    ///     charges de l'article (debours exoneres, INPI, BODACC : Article.cs:378-400, ConstruitRequete :655-667) s'ajoutent telles quelles ;
    ///     HT : le prix HT s'ajoute tel quel ; TVA : seule sa TVA s'ajoute ; un autre type ne compte pas (:189-202) ;
    ///   - un prix negatif annule tout (-1, :204-236) ; aucun taux, ou un total nul -> -1 (:237-258) ;
    ///   - le total : base TTC x (1 + taux) + HT + base TVA x taux, arrondi a 2 decimales (Math.Round, :251-263).
    /// Un terme sans « / » leve dans la V2, dont le catch rend -1 (:264-267) : idem.
    /// </summary>
    private static async Task<decimal> PrixAsync(GesteEnCours geste, IReadOnlyList<string> termes, CancellationToken ct)
    {
        double horsTaxePourTtc = 0, horsTaxe = 0, horsTaxePourTva = 0, taux = -1;
        foreach (var terme in termes)
        {
            var parties = terme.Split('/');
            if (parties.Length < 2) return -1;
            var lu = await ArticleAsync(geste, parties[0], ct);
            if (lu is not { } a) continue;
            if (taux <= 0) taux = await TauxTvaAsync(geste, a.Id, ct);

            double pourTtc = 0, ht = 0, pourTva = 0;
            switch (parties[1])
            {
                case "TTC":
                    pourTtc = await PrixHtAsync(geste, a, ct);
                    ht = await ChargeAsync(geste, a.Id, "DE", ct) + await ChargeAsync(geste, a.Id, "IN", ct) + await ChargeAsync(geste, a.Id, "BO", ct);
                    break;
                case "HT":
                    ht = await PrixHtAsync(geste, a, ct);
                    break;
                case "TVA":
                    pourTva = await PrixHtAsync(geste, a, ct);
                    break;
            }

            if (pourTtc > 0 && horsTaxePourTtc >= 0) horsTaxePourTtc += pourTtc;
            else if (pourTtc < 0) horsTaxe = horsTaxePourTtc = horsTaxePourTva = -1;
            if (ht > 0 && horsTaxe >= 0) horsTaxe += ht;
            else if (ht < 0) horsTaxe = horsTaxePourTtc = horsTaxePourTva = -1;
            if (pourTva > 0 && horsTaxePourTva >= 0) horsTaxePourTva += pourTva;
            // :228-235 : la V2 teste ici « prixHT < 0 », pas la base TVA -- repris tel quel.
            else if (ht < 0) horsTaxe = horsTaxePourTtc = horsTaxePourTva = -1;
        }
        if (horsTaxe < 0 || horsTaxePourTtc < 0 || horsTaxePourTva < 0 || taux <= 0) return -1;
        var total = horsTaxePourTtc * (1 + taux / 100) + horsTaxe + horsTaxePourTva * (taux / 100);
        return total <= 0 ? -1 : (decimal)Math.Round(total, 2);
    }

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

    /// <summary>Article.PrixHT (Article.cs:502-523) : le prix unitaire ; un titre (TI) y ajoute quantite x prix de la version en vigueur
    /// de chaque article de sa composition (introuvable : rien).</summary>
    private static async Task<double> PrixHtAsync(GesteEnCours geste, ArticleLu a, CancellationToken ct)
    {
        if (a.Type != "TI") return (double)a.PrixUnitaire;
        await using var r = await geste.LireAsync("""
            SELECT ISNULL(SUM(ISNULL(c.X_ARTCP_QUANTITE, 0) * ISNULL(v.ARTCL_PRIX_UHT, 0)), 0)
            FROM v2.ARTICLE_COMPOSITION AS c INNER JOIN v2.ARTICLE AS f ON f.ARTCL_ID_ARTCL = c.X_ARTCP_ID_ARTCL_FILS
            OUTER APPLY (SELECT TOP (1) e.ARTCL_PRIX_UHT FROM v2.ARTICLE AS e
                         WHERE e.ARTCL_CODE_ARTICLE_RIG = f.ARTCL_CODE_ARTICLE_RIG AND e.ARTCL_DATE_APPLICATION <= @le AND e.ARTCL_STATUT = 'A'
                         ORDER BY e.ARTCL_DATE_APPLICATION DESC) AS v
            WHERE c.X_ARTCP_ID_ARTCL_PERE = @id
            """, ct, new SqlParameter("@id", a.Id), new SqlParameter("@le", geste.Maintenant));
        return (double)(a.PrixUnitaire + (await r.ReadAsync(ct) ? r.GetDecimal(0) : 0m));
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
