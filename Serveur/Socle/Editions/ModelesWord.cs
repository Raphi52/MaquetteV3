using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;

namespace RigV3.Serveur.Socle.Editions;

/// <summary>
/// LES MODELES « RIG .html » QUE RIG v2 IMPRIME AVEC LEUR VERSION WORD (MAQUETTE.MQTT_USE_DOCX ; lot 5 du plan-30d57fd7, 24/12/2026). Depuis le 28/08/2026, RIG v2 dev ne
/// fusionne plus leur archive .html mais le .docx de MQTT_NUM_DOCUMENT_DOCX : la mise en page n'est pas la meme. SOURCE : RigEditionLot2\Fusion\FusionRigAspose\FusionDocx.cs
/// (FusionnerDocx) et Fusion\ElementFusionMergingCallback.cs, commit ae2c2f5fe. La V3 fait la meme chose, sans Aspose ni Word :
///   - les donnees : le XML que <see cref="FluxModelesHtml"/> extrait de sa base, et les valeurs du greffe et du destinataire (<see cref="DonneesEdition"/>) ;
///   - la fusion : <see cref="FusionMaquette"/>, regions coupees a leurs marques (<see cref="DonneesFusion.CommeAspose"/>) ;
///   - les images du greffe (ELEMENT_FUSION, champs « --LOGO », « SCEAU »…), aux tailles de RIG v2 (<see cref="Taille"/>) ; le code carre « {# n, code #} ».
/// Le resultat est un .docx (RIG v2 : un .doc de meme contenu). Un courrier dont le greffe a change le texte dans « Modèles de courriers » garde sa version .html.
/// La V3 ne prend la version Word que pour les modeles de <see cref="Repris"/>, compares au document de RIG v2 (tests/EditionsCheck/DocumentsWordLot2.cs).
/// </summary>
internal static class ModelesWord
{
    /// <summary>Les modeles dont la version Word est comparee sans ecart a celle de RIG v2.</summary>
    internal static readonly IReadOnlySet<string> Repris = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "LOT2_RECEPISSE_INS",
    };

    /// <summary>Le document Word de l'edition <paramref name="e"/>, fait avec <paramref name="flux"/> ; null si le modele n'a pas de version Word dans la base V3.</summary>
    internal static async Task<byte[]?> DocumentAsync(SqlConnection cn, MoteurModelesHtml.Edition e, XmlDocument flux, DateTime date, CancellationToken ct)
    {
        var (maquette, _) = await DonneesEdition.MaquetteAsync(cn, null, e.Maquette, ct);
        if (maquette is null) return null;
        var simples = await DonneesEdition.GreffeAsync(cn, null, await GreffeEditions.CodeGreffeAsync(cn, ct), date, e.Designation, e.BlocAdresse, e.Reference, ct);
        return Fabriquer(maquette, simples, flux, await MoteurModelesHtml.ElementsAsync(cn, ct));
    }

    /// <summary>La maquette fusionnee, ses images et ses codes carres poses.</summary>
    internal static byte[] Fabriquer(byte[] maquette, IReadOnlyDictionary<string, string> greffe, XmlDocument flux, IReadOnlyDictionary<string, MoteurModelesHtml.ElementFusion> elements)
    {
        var simples = new Dictionary<string, string>(greffe, StringComparer.OrdinalIgnoreCase);
        // Un champ nomme une image par sa reference seule ou precedee de « -- » (ProxyImageMergingCallBack.FieldMerging).
        foreach (var reference in elements.Keys)
        {
            simples.TryAdd(reference, Marque(reference));
            simples.TryAdd("--" + reference, Marque(reference));
        }
        var donnees = new DonneesFusion(simples, XElement.Parse(flux.DocumentElement!.OuterXml)) { CommeAspose = true };
        return Poser(FusionMaquette.Fusionner(maquette, donnees), elements);
    }

    private static string Marque(string reference) => $"{{%image:{reference}%}}";

    /// <summary>Une image a poser (<see cref="Marque"/>), un code carre (AmiAsposeWord.FusionnerDatamatrix), ou une balise que RIG v2 efface a l'enregistrement (_deleteTags).</summary>
    private static readonly Regex APoser = new(@"\{%image:(?<image>[^%]+)%\}|\{#(?<code>[^#]+)#\}|\(SB3?\)|\(\$Saut_page_relatif\)|\(\$Fin_Page\)", RegexOptions.CultureInvariant);

    private static byte[] Poser(byte[] docx, IReadOnlyDictionary<string, MoteurModelesHtml.ElementFusion> elements)
    {
        var parties = FusionDocx.Lire(docx);
        var paquet = new FusionDocx.Paquet(parties);
        foreach (var nom in parties.Keys.Where(FusionDocx.EstPartieTexte).ToList())
        {
            var xml = XDocument.Parse(Encoding.UTF8.GetString(parties[nom]).TrimStart('\uFEFF'), LoadOptions.PreserveWhitespace);
            var pose = false;
            foreach (var p in xml.Descendants(FusionMaquette.W + "p").ToList())
                for (var fait = PoserUn(p, nom, paquet, elements); fait; fait = PoserUn(p, nom, paquet, elements)) pose = true;
            if (pose) parties[nom] = FusionDocx.Ecrire(xml);
        }
        return paquet.Ecrire();
    }

    /// <summary>Remplace la premiere marque du paragraphe, meme eclatee sur plusieurs courses (la valeur d'un champ a la sienne) ; faux quand il n'en a plus.</summary>
    private static bool PoserUn(XElement p, string partie, FusionDocx.Paquet paquet, IReadOnlyDictionary<string, MoteurModelesHtml.ElementFusion> elements)
    {
        var w = FusionMaquette.W;
        var textes = p.Descendants(w + "t").Where(t => t.Ancestors(w + "p").First() == p).ToList();
        if (APoser.Match(string.Concat(textes.Select(t => t.Value))) is not { Success: true } m) return false;
        var course = m.Groups["image"].Success && elements.TryGetValue(m.Groups["image"].Value, out var e) && FusionDocx.Image.De(e.Octets) is { } image
            ? paquet.RunImage(partie, image, Taille(e.Reference, image).Largeur, Taille(e.Reference, image).Hauteur, null)
            : m.Groups["code"].Success ? CodeCarre(m.Groups["code"].Value, partie, paquet) : null;
        var position = 0;
        foreach (var t in textes)
        {
            var (debut, texte) = (position, t.Value);
            position += texte.Length;
            var (de, a) = (Math.Max(m.Index - debut, 0), Math.Min(m.Index + m.Length - debut, texte.Length));
            if (de >= texte.Length || a <= 0) continue;
            t.Value = texte[..de];
            t.SetAttributeValue(XNamespace.Xml + "space", "preserve");
            if (debut + de != m.Index && a == texte.Length) continue;
            // La course qui porte le debut de la marque se coupe la : ce qui precede, l'image, ce qui suit.
            var origine = t.Parent!;
            var suite = new XElement(w + "r", origine.Element(w + "rPr") is { } rPr ? new XElement(rPr) : null,
                a < texte.Length ? new XElement(w + "t", new XAttribute(XNamespace.Xml + "space", "preserve"), texte[a..]) : null, t.ElementsAfterSelf().Select(x => new XElement(x)));
            t.ElementsAfterSelf().Remove();
            if (suite.Elements().Any(x => x.Name != w + "rPr")) origine.AddAfterSelf(suite);
            if (debut + de == m.Index && course is not null) origine.AddAfterSelf(course);
        }
        return true;
    }

    /// <summary>La taille d'une image du greffe, en pixels (ElementFusionMergingCallback.ImageFieldMergingManuel) : « SCEAU » au plus 90 de haut ; un autre sceau ou une signature 90 ;
    /// un logo au tiers (33 %) ; les autres a leur taille.</summary>
    private static (int Largeur, int Hauteur) Taille(string reference, FusionDocx.Image i)
    {
        const int hauteurSceau = 90;
        var nom = reference.ToLowerInvariant();
        if (nom == "sceau") return i.HauteurPx > hauteurSceau ? ((int)Math.Round(i.LargeurPx * (double)hauteurSceau / i.HauteurPx), hauteurSceau) : (i.LargeurPx, i.HauteurPx);
        if (nom.Contains("sceau", StringComparison.Ordinal) || nom.Contains("signature", StringComparison.Ordinal)) return (i.LargeurPx * hauteurSceau / i.HauteurPx, hauteurSceau);
        return nom.Contains("logo", StringComparison.Ordinal) ? (i.LargeurPx * 33 / 100, i.HauteurPx * 33 / 100) : (i.LargeurPx, i.HauteurPx);
    }

    /// <summary>
    /// « 40, JUDO123 » : le code carre de RIG v2 (DatamatrixReplacingCallback) ; null si la balise n'a pas de code (RIG v2 la laisse, la V3 l'efface). La taille demandee ne sert pas : l'image
    /// a celle d'AmiAsposeBarCode.GetDataMatrix(code, marge, 96) -- deux pixels par module, douze de marge a gauche et en haut, onze a droite et en bas (51 pour 14 modules, edition 4448070) --
    /// et elle flotte a droite de sa colonne, sans deplacer le texte. Le code se prend avec ses blancs (« {# 35, 2022O01234 #} ») : RIG v2 les encode, et le symbole en grandit d'un cran (4447724).
    /// </summary>
    private static XElement? CodeCarre(string balise, string partie, FusionDocx.Paquet paquet)
    {
        if (balise.Split(',', 2) is not [var demandee, var code] || !int.TryParse(demandee.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out _) || code.Trim().Length == 0) return null;
        const int pixelsParModule = 2, marge = 12;
        var taille = DataMatrix.Grille(code).GetLength(0) * pixelsParModule + 2 * marge - 1;
        var course = paquet.RunImage(partie, new FusionDocx.Image(DataMatrix.Png(code, taille, marge, pixelsParModule), "png", taille, taille), taille, taille, null);
        XNamespace wp = "http://schemas.openxmlformats.org/drawingml/2006/wordprocessingDrawing";
        var enLigne = course.Descendants(wp + "inline").Single();
        enLigne.ReplaceWith(new XElement(wp + "anchor", new XAttribute("distT", 0), new XAttribute("distB", 0), new XAttribute("distL", 0), new XAttribute("distR", 0), new XAttribute("simplePos", 0),
            new XAttribute("relativeHeight", 251657216), new XAttribute("behindDoc", 0), new XAttribute("locked", 0), new XAttribute("layoutInCell", 1), new XAttribute("allowOverlap", 1),
            new XElement(wp + "simplePos", new XAttribute("x", 0), new XAttribute("y", 0)),
            new XElement(wp + "positionH", new XAttribute("relativeFrom", "column"), new XElement(wp + "align", "right")),
            new XElement(wp + "positionV", new XAttribute("relativeFrom", "paragraph"), new XElement(wp + "posOffset", 0)),
            enLigne.Element(wp + "extent"), new XElement(wp + "wrapNone"), enLigne.Element(wp + "docPr"), new XElement(wp + "cNvGraphicFramePr"), enLigne.Elements().Last()));
        return course;
    }
}
