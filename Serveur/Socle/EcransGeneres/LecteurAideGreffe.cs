using System.Globalization;
using System.Text;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Recopie;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Aide du greffe » (PROC_WIKI, forme Document) : les articles du wiki du support d'Amitel, lus dans les tables WIKI_* de la base WIKI
/// reprises au schema commun de la base du greffe (Base\migrations\REC-001_base-commune.sql, lot 3 du plan « Copie de dev de RIG v3
/// enrichie »). Mode d'emploi : LecteurEcran.cs ; les gestes : EcrivainAideGreffe.cs. Lot 4 du meme plan, 29/11/2026.
///
/// SOURCE (ancien RIG) : D:\RigApplication\Source\RIG\DLL\Processus\PROC_WIKI, la recherche SectionSearchResults.cs (:540-641), lue par
/// LectureCommune.ArticlesWikiAsync (Serveur\Recopie\LectureCommune.cs) : le wiki est le MEME pour tous les greffes (aucun filtre de greffe),
/// les articles par identifiant decroissant. La V2 montre les articles en vigueur, ou les archives quand la case « Archives » est cochee
/// (:541-546) ; l'ecran Document de la V3 n'a pas de case : il lit les deux listes, en vigueur d'abord, et l'etat dit lequel est archive.
/// Colonnes de la grille de la V2 (:167-240) : l'article, « Publié le » (WART_DATE_CREATION), « Fiche team », l'auteur, « Mis à jour le ».
/// GROUPES : le domaine de l'article (WIKI_DOMAINE, eWikiDomaine de WikiDomaine.cs:150-155 : Exploitation, Développement, Utilisateurs,
/// Amitel), reconnu par son libelle sans accent ni casse ; un autre libelle -> « Autres domaines ».
/// ETAT : WART_DATE_ARCHIVAGE renseignee -> AFaire « Archivé » (la V2 ne l'offre plus qu'a la remise en vigueur et a la suppression,
/// SectionSearchResults.cs:386-388) ; sinon WART_ID_UTLST_EN_COURS renseigne -> EnCours « Verrouillé » (un utilisateur du wiki l'edite,
/// WikiArticle.LockArticle, WikiArticle.cs:372-393) ; sinon Validee « En vigueur ».
/// LA FICHE : l'article, sa publication et son document joint (WIKI_ARTICLE_FILE de l'article, lu ici : un SELECT seul) ; un PDF s'affiche
/// dans la visionneuse (le navigateur integre de la V2, SectionArticle.cs), un document RTF ou Word ne s'affiche pas (la V2 l'ouvre dans son
/// editeur) : la fiche le dit, son texte (WARTF_FILETEXT) reste lu.
/// NON REPRIS (nommes dans le descripteur) : le NOM de l'auteur et de qui verrouille (table UTILISATEUR de la base WIKI, non reprise par le
/// lot 3 : leur numero est rendu) ; la recherche de la V2 par domaine, categorie et auteur (l'ecran Document filtre les articles lus par leur
/// texte) ; les pages d'accueil, FAQ et forums du site.
/// </summary>
internal sealed class LecteurAideGreffe : IFicheEcran
{
    public string Procedure => "PROC_WIKI";

    internal const string Exploitation = "Exploitation", Developpement = "Développement", Utilisateurs = "Utilisateurs", Amitel = "Amitel",
                          AutresDomaines = "Autres domaines";

    internal const string SectionArticle = "Article", SectionPublication = "Publication", SectionDocument = "Document joint";

    public async Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var articles = (await LectureCommune.ArticlesWikiAsync(baseGreffe, archives: false, null, null, null, ct))
            .Concat(await LectureCommune.ArticlesWikiAsync(baseGreffe, archives: true, null, null, null, ct)).ToList();
        return new LignesLues([.. articles.Take(plafond).Select(Ligne)], articles.Count);
    }

    /// <summary>Le groupe d'un domaine du wiki, par son libelle (eWikiDomaine, WikiDomaine.cs:150-155).</summary>
    internal static string Groupe(string? libelle) => SansAccents(libelle ?? "").Trim().ToUpperInvariant() switch
    {
        "EXPLOITATION" => Exploitation,
        "DEVELOPPEMENT" => Developpement,
        "UTILISATEURS" => Utilisateurs,
        "AMITEL" => Amitel,
        _ => AutresDomaines,
    };

    private static string SansAccents(string s)
        => string.Concat(s.Normalize(NormalizationForm.FormD).Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark));

    /// <summary>La regle d'etat (en tete).</summary>
    internal static string Etat(LigneCommune a)
        => a.Date("WART_DATE_ARCHIVAGE") is not null ? "AFaire" : a.Entier("WART_ID_UTLST_EN_COURS") is not null ? "EnCours" : "Validee";

    private static LigneLue Ligne(LigneCommune a)
    {
        var etat = Etat(a);
        var groupe = Groupe(a.Texte("domaine"));
        // L'ecran Document ecrit deja le groupe (le domaine reconnu) devant la precision : le libelle du domaine n'y est repete que
        // pour un domaine que le groupe ne nomme pas (« Autres domaines »). fix-ok: mesure le 29/11/2026 sur la capture du lot 4
        // (10-aide-du-greffe-articles-lus.png) -- la ligne affichait « Développement · Developpement · sans catégorie ».
        var precisions = FormeLigne.Joindre(
            groupe == AutresDomaines ? a.Texte("domaine") : null,
            a.Texte("categories") is { Length: > 0 } c ? $"catégories {c}" : "sans catégorie",
            $"publié le {FormeLigne.Date(a.Date("WART_DATE_CREATION"))}",
            a.Date("WART_DATE_MODIFICATION") is { } m ? $"mis à jour le {FormeLigne.Date(m)}" : null,
            a.Entier("WART_FICHE_TEAM") is { } f ? $"fiche team {f.ToString(CultureInfo.InvariantCulture)}" : null,
            a.Date("WART_DATE_ARCHIVAGE") is { } archive ? $"archivé le {FormeLigne.Date(archive)}" : null,
            // Un article archive peut rester verrouille : la V2 en refuse alors la suppression (Wiki.cs:199-201) -- la ligne le dit.
            a.Entier("WART_ID_UTLST_EN_COURS") is { } verrou ? $"verrouillé par l'utilisateur n° {verrou.ToString(CultureInfo.InvariantCulture)}" : null);
        return new LigneLue(a.Texte("WART_TITRE")?.Trim() ?? "", precisions, groupe, etat, [])
        {
            Id = a.Entier("WART_ID_ARTICLE")!.Value.ToString(CultureInfo.InvariantCulture),
        };
    }

    public async Task<FicheEcran?> LireFicheAsync(SqlConnection baseGreffe, string id, DateTime maintenant, CancellationToken ct)
    {
        if (!int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var numero)) return null;
        // L'article : la lecture de l'ecran (son texte cherche par identifiant, dans les deux listes : en vigueur et archives).
        var article = (await LectureCommune.ArticlesWikiAsync(baseGreffe, archives: false, null, null, id, ct))
            .Concat(await LectureCommune.ArticlesWikiAsync(baseGreffe, archives: true, null, null, id, ct))
            .FirstOrDefault(a => a.Entier("WART_ID_ARTICLE") == numero);
        if (article is null) return null;
        var (type, fichier, texte) = await DocumentAsync(baseGreffe, numero, ct);
        static string Numero(int? n) => n is { } v ? $"n° {v.ToString(CultureInfo.InvariantCulture)}" : "";
        var fiche = new FicheEcran(Procedure, id, article.Texte("WART_TITRE")?.Trim() ?? "",
        [
            new(SectionArticle,
            [
                new ChampFiche("Titre", article.Texte("WART_TITRE")?.Trim() ?? ""),
                new ChampFiche("Mots-clés", article.Texte("WART_MOTS_CLES")?.Trim() ?? ""),
                new ChampFiche("Domaine", article.Texte("domaine") ?? ""),
                new ChampFiche("Catégories", article.Texte("categories") ?? ""),
                new ChampFiche("Fiche team", article.Entier("WART_FICHE_TEAM")?.ToString(CultureInfo.InvariantCulture) ?? ""),
            ]),
            new(SectionPublication,
            [
                new ChampFiche("Publié le", FormeLigne.DateFiche(article.Date("WART_DATE_CREATION"))),
                new ChampFiche("Mis à jour le", FormeLigne.DateFiche(article.Date("WART_DATE_MODIFICATION"))),
                new ChampFiche("Archivé le", FormeLigne.DateFiche(article.Date("WART_DATE_ARCHIVAGE"))),
                new ChampFiche("Auteur", Numero(article.Entier("WART_ID_UTLST"))),
                new ChampFiche("Verrouillé par", Numero(article.Entier("WART_ID_UTLST_EN_COURS"))),
            ]),
            new(SectionDocument,
            [
                new ChampFiche("Type", type ?? "aucun document joint"),
                new ChampFiche("Texte du document", texte ?? ""),
            ]),
        ])
        {
            Document = type is null ? null
                : type.Equals("PDF", StringComparison.OrdinalIgnoreCase) && fichier is { Length: > 0 }
                    ? new DocumentFiche("application/pdf", [fichier])
                    : new DocumentFiche("application/octet-stream", [],
                        $"Document {type} : RIG v2 l'ouvre dans son éditeur ; la visionneuse de RIG v3 ne montre qu'un PDF (son texte est dans la fiche)."),
        };
        return fiche;
    }

    /// <summary>Le document joint de l'article (WIKI_ARTICLE_FILE, le plus recent), son type et son texte ; nulls sans document.</summary>
    private static async Task<(string? Type, byte[]? Fichier, string? Texte)> DocumentAsync(SqlConnection baseGreffe, int article, CancellationToken ct)
    {
        await using var r = await LectureV2.LireAsync(baseGreffe, """
            SELECT TOP (1) f.WARTF_TYPE, f.WARTF_FILE, f.WARTF_FILETEXT FROM commun.WIKI_ARTICLE_FILE AS f
            WHERE f.WARTF_ID_ARTICLE = @id ORDER BY f.WARTF_ID_FILE DESC
            """, ct, new SqlParameter("@id", article));
        if (!await r.ReadAsync(ct)) return (null, null, null);
        return (FormeLigne.Texte(r, "WARTF_TYPE"), r["WARTF_FILE"] as byte[], r["WARTF_FILETEXT"] as string);
    }
}
