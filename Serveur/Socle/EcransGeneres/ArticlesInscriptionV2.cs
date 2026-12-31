using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Serveur.Socle.EcransMain;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// L'ARTICLE FACTURÉ D'UNE INSCRIPTION ET SON PALIER, calculés comme RIG v2 depuis la table commune RIG_PARAMETRE (reprise dans
/// commun.RIG_PARAMETRE : Base/migrations/REC-016_rig-parametre.sql, Serveur/Recopie/RepriseCommune.cs). Lot 39 du plan-0b5d53ce, 09/12/2026.
///
/// SOURCE (D:\RigApplication\Source\Outils\DLL\RigMetier\Inscription) :
///   - Inscription.GetCodeArticle(typeFormalite, dateReference, biensConcernes, avecCourrier), Inscription.cs:1220-1252 : le montant de la
///     créance s'il est dans la monnaie du greffe (EUR, XPF à Papeete : DeviseParDefaut, :1216-1219), sinon 0 (« considéré comme de Palier 1 ») ;
///     pour G et NP, le MEUBLE de l'unique bien concerné (incorporel ou corporel selon sa catégorie, un G sans catégorie corporel) ; puis
///     « avecCourrier » ajoute « C » au code (l'article « par courrier » : la case « Ajout frais postaux », PROC_MMA.cs:383) ; enfin
///     l'article de la période de la date de référence (Article.GetArticleCorrespondance : FacturationV2.PreparerAsync le fait) ;
///   - RigParametreInscription (Inscription.parametre.cs:538-612, :1455-1530) : la CLÉ « TypeInscr=&lt;type&gt;;TypeForma=&lt;formalité&gt;
///     [;TypeMeuble=&lt;meuble&gt;] » (_GetTypeCodeArticle, ListeParametre.ToString) ; SANS PALIER si une ligne INSCRIPTION_CODE_ARTICLE de cette
///     clé a PARAM_VALEUR_INT 0 (_IsSansPalier, tous greffes) ; sinon le PALIER du montant aux BORNES 1 à 3 (INSCRIPTION_BORNE_PALIER,
///     PARAM_NOM « BORNE_PALIER_&lt;n&gt; », celles du type si PARAM_VALEUR_STRING le nomme, celle du greffe sinon la commune, 0 sans ligne :
///     GetBorne, :597-612) -- montant &lt; borne 1 : palier 1, &lt; borne 2 : 2, &lt; borne 3 : 3, sinon 4 ; le type Q compare par « &lt;= »
///     (FDDA 17292, :1470-1479) ; l'ARTICLE de la clé et du palier, celui du greffe sinon le commun (_GetCodeArticle, :1511-1522), vide sans ligne.
/// La V3 ne devine rien : sans la table, ou sans ligne pour la clé, elle le dit (le motif rendu) et l'écrivain met le champ des articles en rouge.
/// </summary>
internal static class ArticlesInscriptionV2
{
    /// <summary>La table commune lue (le schéma commun de la base du greffe).</summary>
    internal const string Table = "commun.RIG_PARAMETRE";

    private const string SansBareme = "Le barème des articles d'inscription manque dans la base du greffe : prévenez votre informaticien.";

    /// <summary>« Aucun article au barème pour une mention en marge (type V, bien corporel) » : la clé sans ligne, dite au greffier.</summary>
    private static string Aucun(string type, string formalite, string? meuble) => $"Aucun article au barème pour {formalite switch { "C" => "une inscription", "REN" => "un renouvellement", "MM" => "une mention en marge",
        "RP" => "une radiation partielle", "SUB" => "une subrogation", "CO" => "une contestation", "R" => "une radiation", "CERT" => "un certificat", _ => $"la formalité {formalite}" }} (type {type}{(string.IsNullOrEmpty(meuble) ? "" : $", bien {meuble.ToLowerInvariant()}")})";

    /// <summary>L'article calculé : son code (avant la correspondance de période), le palier (0 = sans palier), la clé, les bornes lues
    /// (vides sans palier) et le montant retenu.</summary>
    internal sealed record ArticleCalcule(string Code, int Palier, string Cle, int[] Bornes, decimal Montant);

    /// <summary>La clé de RIG_PARAMETRE (_GetTypeCodeArticle, Inscription.parametre.cs:1503-1510) : le meuble seulement pour G et NP.</summary>
    internal static string Cle(string typeInscription, string formalite, string? meuble) =>
        $"TypeInscr={typeInscription};TypeForma={formalite}" + (string.IsNullOrEmpty(meuble) ? "" : $";TypeMeuble={meuble}");

    /// <summary>Le palier du montant aux bornes (_GetPalier, Inscription.parametre.cs:1462-1494).</summary>
    internal static int Palier(string typeInscription, decimal montant, int borne1, int borne2, int borne3) => typeInscription == "Q"
        ? montant <= borne1 ? 1 : montant <= borne2 ? 2 : montant <= borne3 ? 3 : 4
        : montant < borne1 ? 1 : montant < borne2 ? 2 : montant < borne3 ? 3 : 4;

    /// <summary>
    /// L'article d'une inscription de type <paramref name="typeInscription"/> pour la formalité <paramref name="formalite"/> (C, REN, MM, RP,
    /// SUB, CO...), le meuble <paramref name="meuble"/> (Corporel, Incorporel ; null hors G et NP) et le montant de créance retenu
    /// <paramref name="montant"/> (0 hors de la monnaie du greffe). <paramref name="avecCourrier"/> ajoute « C » (Inscription.cs:1252-1254).
    /// Rend l'article, ou le motif pour lequel RIG v2 n'en trouverait aucun (table absente ou vide, clé sans ligne).
    /// </summary>
    internal static async Task<(ArticleCalcule? Article, string? Motif)> ArticleAsync(GesteEnCours geste, string typeInscription, string formalite,
        string? meuble, decimal montant, bool avecCourrier, CancellationToken ct)
    {
        if ((await EditionsV2.ColonnesAsync(geste, Table, ct)).Count == 0)
            return (null, SansBareme);
        var greffe = await BodaccV2.CodeGreffeAsync(geste, ct);
        var cle = Cle(typeInscription, formalite, meuble);

        // Les lignes de la clé et les bornes, lues une fois (RIG v2 les tient en cache, tous greffes : GetRigParametreByType).
        var articles = new List<(string? Greffe, int? Palier, string? Code)>();
        var bornes = new List<(string Nom, string? Greffe, string? Type, int? Valeur)>();
        await using (var r = await geste.LireAsync($"""
            SELECT PARAM_TYPE, PARAM_NOM, PARAM_CODE_GREFFE, PARAM_VALEUR_STRING, PARAM_VALEUR_INT FROM {Table}
            WHERE (PARAM_TYPE = 'INSCRIPTION_CODE_ARTICLE' AND PARAM_VALEUR_TEXT = @cle) OR PARAM_TYPE = 'INSCRIPTION_BORNE_PALIER'
            ORDER BY PARAM_ID
            """, ct, new SqlParameter("@cle", cle)))
            while (await r.ReadAsync(ct))
            {
                var greffeLigne = r.IsDBNull(2) ? null : r.GetString(2);
                var valeur = r.IsDBNull(3) ? null : r.GetString(3);
                int? entier = r.IsDBNull(4) ? null : r.GetInt32(4);
                if (r.GetString(0) == "INSCRIPTION_CODE_ARTICLE") articles.Add((greffeLigne, entier, valeur ?? ""));
                else bornes.Add((r.GetString(1), greffeLigne, valeur, entier));
            }
        if (articles.Count == 0 && await ArticleDOrigineAsync(geste, typeInscription, formalite, meuble, montant, ct) is { } origine)
            return (origine with { Code = avecCourrier ? origine.Code + "C" : origine.Code }, null);
        if (articles.Count == 0)
            return (null, await TableVideAsync(geste, ct) ? SansBareme : Aucun(typeInscription, formalite, meuble) + ".");

        // Sans palier (_IsSansPalier : une ligne de la clé au palier 0, quel que soit son greffe) ; sinon le palier du montant.
        int palier;
        int[] valeursBornes = [];
        if (articles.Any(a => a.Palier == 0)) palier = 0;
        else
        {
            int Borne(int n)
            {
                var nom = $"BORNE_PALIER_{n}";
                var lignes = bornes.Where(b => b.Nom == nom).ToList();
                if (lignes.Any(b => b.Type == typeInscription)) lignes = lignes.Where(b => b.Type == typeInscription).ToList();
                var retenue = lignes.FirstOrDefault(b => b.Greffe is not null && b.Greffe == greffe);
                if (retenue.Nom is null) retenue = lignes.FirstOrDefault(b => b.Greffe is null);
                return retenue.Nom is null ? 0 : retenue.Valeur ?? 0;
            }
            valeursBornes = [Borne(1), Borne(2), Borne(3)];
            palier = Palier(typeInscription, montant, valeursBornes[0], valeursBornes[1], valeursBornes[2]);
        }
        var duPalier = articles.Where(a => a.Palier == palier).ToList();
        var code = (duPalier.FirstOrDefault(a => a.Greffe is not null && a.Greffe == greffe).Code
                    ?? duPalier.FirstOrDefault(a => a.Greffe is null).Code ?? "").Trim();
        if (code.Length == 0)
            return (null, $"{Aucun(typeInscription, formalite, meuble)}, au palier {palier}.");
        return (new ArticleCalcule(avecCourrier ? code + "C" : code, palier, cle, valeursBornes, montant), null);
    }

    /// <summary>Les bornes d'origine, avant que RIG_PARAMETRE ne les porte (Inscription.cs:2187-2196) : MONTANT_PALIER_1 à _3 ; pour une hypothèque maritime, MONTANT_PALIER_HM_1 et
    /// _HM_2 seulement, le palier 3 allant sans limite (GetCodeArticlePalier, :2221-2224 ; articles 21-136-1A à 1C du barème).</summary>
    internal static int[] BornesDOrigine(string typeInscription) => typeInscription == "Q" ? [100_000, 10_000_000, int.MaxValue] : [7800, 20800, 41600];

    /// <summary>
    /// SANS LA REPRISE DES BASES COMMUNES (aucun article d'inscription dans RIG_PARAMETRE, comme sur la base de développement) : l'article d'une inscription, d'un renouvellement, d'une mention en marge ou d'une radiation que la base DU GREFFE
    /// porte pour son type, le réglage de RIG v2 avant RIG_PARAMETRE -- TYPE_INSCRIPTION.R_TYPEINSCRI_ARTICLE_*, et pour un gage ou des parts, TYPE_CATEGORIE_BIEN (« 1 » corporel, « 9 »
    /// incorporel) -- aux bornes d'origine. Null : la base commune est reprise (elle seule compte), ou ce type n'a pas d'article (« TODO » dans RIG_DEV). Plan-502d009e, lot 2, 30/12/2026.
    /// </summary>
    private static async Task<ArticleCalcule?> ArticleDOrigineAsync(GesteEnCours geste, string type, string formalite, string? meuble, decimal montant, CancellationToken ct)
    {
        await using (var r = await geste.LireAsync($"SELECT TOP (1) 1 FROM {Table} WHERE PARAM_TYPE = 'INSCRIPTION_CODE_ARTICLE'", ct))
            if (await r.ReadAsync(ct)) return null;
        if (formalite is "MM" or "R") return await DeriveAsync();
        if (formalite is not ("C" or "REN")) return null;
        var (table, prefixe) = meuble is null ? ("v2.TYPE_INSCRIPTION", "R_TYPEINSCRI") : ("v2.TYPE_CATEGORIE_BIEN", "R_TYPECATEGO");
        var sansPalier = meuble is null ? $"{prefixe}_ARTICLE_{(formalite == "C" ? "INS" : "REN")}_SANS_PALIER" : null;
        var bornes = BornesDOrigine(type);
        var palier = Palier(type, montant, bornes[0], bornes[1], bornes[2]);
        var duPalier = formalite == "C" ? $"{prefixe}_ARTICLE_INS_PALIER{palier}" : null;
        foreach (var (colonne, retenu) in new[] { (sansPalier, 0), (duPalier, palier) })
        {
            if (colonne is null || !await DemandeClotureeV2.ColonneAsync(geste, table, colonne, ct)) continue;
            await using var r = await geste.LireAsync($"SELECT TOP (1) ISNULL(RTRIM({colonne}), '') FROM {table} WHERE {prefixe}_VALEUR = @v", ct,
                new SqlParameter("@v", meuble is null ? type : meuble == "Corporel" ? "1" : "9"));
            if (await r.ReadAsync(ct) && r.GetString(0) is { Length: > 0 } code and not "TODO")
                return new ArticleCalcule(code, retenu, Cle(type, formalite, meuble), retenu == 0 ? [] : bornes, montant);
        }
        return formalite == "REN" ? await DeriveAsync() : null;

        async Task<ArticleCalcule?> DeriveAsync() => type != "Q" && await ArticleDOrigineAsync(geste, type, "C", meuble, montant, ct) is { } inscription
            && await PremierAuCatalogueAsync(geste, DerivesDOrigine(inscription.Code, formalite), ct) is { } derive ? inscription with { Code = derive, Cle = Cle(type, formalite, meuble) } : null;
    }

    /// <summary>L'article d'une mention (MM), d'un renouvellement (REN) ou d'une radiation (R), déduit de celui de l'inscription comme le tarif du greffe les nomme : « 16-PNFC3 » donne « 16-PNFCMM » et « 16-PNFCRT3 »,
    /// « 16-PNSS2 » donne « 16-PNSSR2 », un renouvellement de N « 16-PNFCRS2 » (« Renouvellement/Subrogation », deux paliers) et de C l'article de la mention ; « Inscription ou radiation de crédit bail » (16-PNCB) sert aux deux. Lu sur les articles facturés de RIG_DEV depuis 2025
    /// (MMA, REN et RAD_INS, 31/12/2026) : les parts de société (NP) y prennent un autre article, absent d'ici, et l'agent le saisit alors.</summary>
    internal static string[] DerivesDOrigine(string inscription, string formalite)
    {
        var racine = inscription.TrimEnd('1', '2', '3', '4');
        var palier = inscription[racine.Length..];
        if (formalite == "REN")
            return palier.Length == 0 ? [racine + "RE", racine + "MM"] : palier == "1" ? [$"{racine}RS1"] : [$"{racine}RS{palier}", $"{racine}RS2"];
        return formalite == "MM" ? [racine + "MM"] : palier.Length == 0 ? [inscription] : [$"{racine}RT{palier}", $"{racine}R{palier}", inscription];
    }

    /// <summary>Le premier de ces articles que le catalogue du greffe porte (v2.ARTICLE).</summary>
    private static async Task<string?> PremierAuCatalogueAsync(GesteEnCours geste, string[] codes, CancellationToken ct)
    {
        foreach (var code in codes)
        {
            await using var r = await geste.LireAsync("SELECT TOP (1) 1 FROM v2.ARTICLE WHERE RTRIM(ARTCL_CODE_ARTICLE_RIG) = @c", ct, new SqlParameter("@c", code));
            if (await r.ReadAsync(ct)) return code;
        }
        return null;
    }

    private static async Task<bool> TableVideAsync(GesteEnCours geste, CancellationToken ct)
    {
        await using var r = await geste.LireAsync($"SELECT TOP (1) 1 FROM {Table}", ct);
        return !await r.ReadAsync(ct);
    }
}
