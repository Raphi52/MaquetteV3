using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace RigV3.Serveur.Socle.Editions;

/// <summary>
/// LE CODE-BARRES CODE 128 DES IMPRIMES DE LA POSTE, DESSINE PAR LA V3 (lot 8 du plan-9ec7f16d, 23/12/2026). RIG v2 l'ecrit en caracteres
/// (Numero.cls:904-1008, <see cref="FluxLrar.CodeBarre"/>) dans la police « Code 128 amitel » : sans cette police sur le poste, Word la remplace par
/// Symbol et la page n'a plus de barres, ni en V2 ni en V3 (mesure du 20/12/2026, tests\EditionsCheck\ImprimeLrar.cs). Ici, les MEMES caracteres sont relus
/// en valeurs Code 128, leur cle verifiee, et les barres dessinees : une image dans le courrier Word (<see cref="DansHtml"/>, <see cref="DansDocx"/>), des traits dans le PDF
/// (RenduPdf). Motifs : ISO/IEC 15417 (table recopiee de en.wikipedia.org/wiki/Code_128) ; le banc relit la page avec sa propre table.
/// ECART NOMME : la largeur du module de la police d'origine n'est pas connue (police introuvable). Un module vaut 1/48 de la taille du texte, soit 1 point
/// (0,35 mm) pour les 48 points des maquettes : le code d'un recommande et ses zones de silence font 165 points, dans des cellules de 232.
/// </summary>
internal static class CodeBarre128
{
    /// <summary>La police des maquettes de La Poste (3801_JLRAR, 3801_JLR).</summary>
    internal const string Police = "Code 128 amitel";

    /// <summary>Les modules blancs avant et apres le code (la norme en demande dix).</summary>
    internal const int Silence = 10;

    private const int PixelsParModule = 3;

    private static readonly string[] Motifs =
        ("212222 222122 222221 121223 121322 131222 122213 122312 132212 221213 221312 231212 112232 122132 122231 113222 123122 123221 223211 221132 "
         + "221231 213212 223112 312131 311222 321122 321221 312212 322112 322211 212123 212321 232121 111323 131123 131321 112313 132113 132311 211313 "
         + "231113 231311 112133 112331 132131 113123 113321 133121 313121 211331 231131 213113 213311 213131 311123 311321 331121 312113 312311 332111 "
         + "314111 221411 431111 111224 111422 121124 121421 141122 141221 112214 112412 122114 122411 142112 142211 241211 221114 413111 241112 134111 "
         + "111242 121142 121241 114212 124112 124211 411212 421112 421211 212141 214121 412121 111143 111341 131141 114113 114311 411113 411311 113141 "
         + "114131 311141 411131 211412 211214 211232 2331112").Split(' ');

    /// <summary>Les barres noires de <paramref name="caracteres"/> (debut et largeur en modules, apres la zone de silence) et la largeur totale, silences
    /// compris ; null si ce n'est pas un code complet : depart, donnees, cle juste, arret.</summary>
    internal static (IReadOnlyList<(int Debut, int Largeur)> Barres, int Modules)? Lire(string caracteres)
        // Le flux de RIG v2 protege « | [ ] < > » pour la fusion HTML (Numero.cls:1000-1008) : la fusion .docx les recoit en « &#124; ». Les caracteres tels
        // quels d'abord : un code peut porter « & ».
        => LireCaracteres(caracteres) ?? LireCaracteres(WebUtility.HtmlDecode(caracteres));

    private static (IReadOnlyList<(int Debut, int Largeur)> Barres, int Modules)? LireCaracteres(string caracteres)
    {
        // L'inverse de FluxLrar.CodeBarre : « Ô » est l'espace (valeur 0), les valeurs 95 et plus sont decalees de 105.
        var valeurs = caracteres.Select(c => c == 'Ô' ? 0 : c <= '~' ? c - 32 : c - 105).ToArray();
        if (valeurs.Length < 4 || valeurs.Any(v => v is < 0 or > 106) || valeurs[0] is not (103 or 104 or 105) || valeurs[^1] != 106) return null;
        var cle = valeurs[..^2].Select((v, i) => v * Math.Max(i, 1)).Sum() % 103;
        if (cle != valeurs[^2]) return null;
        var barres = new List<(int, int)>();
        var x = Silence;
        foreach (var motif in valeurs.Select(v => Motifs[v]))
            for (var i = 0; i < motif.Length; i++)
            {
                var largeur = motif[i] - '0';
                if (i % 2 == 0) barres.Add((x, largeur));
                x += largeur;
            }
        return (barres, x + Silence);
    }

    /// <summary>La largeur d'un module et la hauteur des barres, en points, pour un texte de <paramref name="taille"/> points ; la hauteur est un multiple
    /// de 3 points, entier dans l'image comme dans Word, qui sinon l'arrondit en lisant le courrier.</summary>
    internal static (double Module, double Hauteur) Mesures(double taille) => (taille / 48, Math.Max(3, Math.Round(taille * 0.9 / 3) * 3));

    private static readonly Regex Course = new($"""<span\b[^>]*font-family:\s*"?{Regex.Escape(Police)}"?[^>]*>([^<]*)</span>""",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex TaillePolice = new(@"font-size:\s*([\d.]+)pt", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>Le courrier fusionne <paramref name="html"/> : chaque texte ecrit dans la police du code-barres devient son image, a la meme place ; les
    /// images s'ajoutent a <paramref name="fichiers"/>. Un texte vide reste tel quel ; un code incomplet ou dont la cle est fausse arrete la fabrication
    /// (il sortirait illisible sur le pli).</summary>
    internal static string DansHtml(string html, bool entete, List<MoteurModelesHtml.Fichier> fichiers, string dossier)
        => Course.Replace(html, m =>
        {
            var texte = WebUtility.HtmlDecode(m.Groups[1].Value).Trim();
            if (texte.Length == 0) return m.Value;
            var code = Lire(texte) ?? throw new InvalidDataException("Le code-barres du courrier est incomplet : le document n'est pas fabriqué.");
            var taille = TaillePolice.Match(m.Value) is { Success: true } t ? double.Parse(t.Groups[1].Value, CultureInfo.InvariantCulture) : 48;
            var (module, hauteur) = Mesures(taille);
            var nom = $"code128-{texte.Length}-{string.Concat(texte.Select(c => ((int)c).ToString("x2", CultureInfo.InvariantCulture)))}.png";
            if (!fichiers.Any(f => f.Nom == nom)) fichiers.Add(new MoteurModelesHtml.Fichier(nom, Png(code.Barres, code.Modules, hauteur / module)));
            string Pt(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);
            // L'attribut alt suit l'image jusqu'au .doc : ConversionCourrier y reconnait l'imprime de La Poste.
            return $"<span style='mso-no-proof:yes'><img alt=\"{Police}\" border=0 style='width:{Pt(code.Modules * module)}pt;height:{Pt(hauteur)}pt' src=\"{(entete ? nom : dossier + "/" + nom)}\"></span>";
        });

    private static readonly XNamespace W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
    private static readonly XNamespace Rel = "http://schemas.openxmlformats.org/package/2006/relationships";

    /// <summary>Le document Word fusionne <paramref name="docx"/> : le meme remplacement dans son corps, une seule image pour tous les codes egaux.</summary>
    internal static byte[] DansDocx(byte[] docx)
    {
        using var memoire = new MemoryStream();
        memoire.Write(docx);
        using (var zip = new ZipArchive(memoire, ZipArchiveMode.Update, leaveOpen: true))
        {
            XDocument Lire(string nom)
            {
                using var flux = (zip.GetEntry(nom) ?? throw new InvalidDataException($"Document Word incomplet : {nom}.")).Open();
                return XDocument.Load(flux, LoadOptions.PreserveWhitespace);
            }
            void Ecrire(string nom, Action<Stream> ecrire)
            {
                zip.GetEntry(nom)?.Delete();
                using var flux = zip.CreateEntry(nom, CompressionLevel.Optimal).Open();
                ecrire(flux);
            }
            var document = Lire("word/document.xml");
            var relations = Lire("word/_rels/document.xml.rels");
            var images = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var course in document.Descendants(W + "r").Where(r => (string?)r.Element(W + "rPr")?.Element(W + "rFonts")?.Attribute(W + "ascii") == Police).ToList())
            {
                var texte = string.Concat(course.Elements(W + "t").Select(t => t.Value)).Trim();
                if (texte.Length == 0) continue;
                var code = CodeBarre128.Lire(texte) ?? throw new InvalidDataException("Le code-barres du courrier est incomplet : le document n'est pas fabriqué.");
                var taille = double.TryParse((string?)course.Element(W + "rPr")!.Element(W + "sz")?.Attribute(W + "val"), CultureInfo.InvariantCulture, out var demis) ? demis / 2 : 48;
                var (module, hauteur) = Mesures(taille);
                if (!images.TryGetValue(texte, out var id))
                {
                    images[texte] = id = $"rIdCode128{images.Count}";
                    var nom = $"media/code128-{images.Count}.png";
                    Ecrire("word/" + nom, f => f.Write(Png(code.Barres, code.Modules, hauteur / module)));
                    relations.Root!.Add(new XElement(Rel + "Relationship", new XAttribute("Id", id),
                        new XAttribute("Type", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/image"), new XAttribute("Target", nom)));
                }
                course.Elements(W + "t").Remove();
                course.Add(new XElement(W + "drawing", Dessin(id, (long)Math.Round(code.Modules * module * 12700), (long)Math.Round(hauteur * 12700))));
            }
            if (images.Count > 0)
            {
                var types = Lire("[Content_Types].xml");
                XNamespace ct = types.Root!.Name.Namespace;
                if (!types.Root.Elements(ct + "Default").Any(d => string.Equals((string?)d.Attribute("Extension"), "png", StringComparison.OrdinalIgnoreCase)))
                    types.Root.AddFirst(new XElement(ct + "Default", new XAttribute("Extension", "png"), new XAttribute("ContentType", "image/png")));
                Ecrire("[Content_Types].xml", types.Save);
                Ecrire("word/_rels/document.xml.rels", relations.Save);
                Ecrire("word/document.xml", f => document.Save(f, SaveOptions.DisableFormatting));
            }
        }
        return memoire.ToArray();
    }

    /// <summary>Une image dans le texte (ECMA-376, 20.4.2.8), aux dimensions donnees en EMU.</summary>
    private static XElement Dessin(string relation, long largeur, long hauteur) => XElement.Parse($"""
        <wp:inline xmlns:wp="http://schemas.openxmlformats.org/drawingml/2006/wordprocessingDrawing" distT="0" distB="0" distL="0" distR="0"><wp:extent cx="{largeur}" cy="{hauteur}"/><wp:docPr id="1" name="Code 128"/><a:graphic xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main"><a:graphicData uri="http://schemas.openxmlformats.org/drawingml/2006/picture"><pic:pic xmlns:pic="http://schemas.openxmlformats.org/drawingml/2006/picture"><pic:nvPicPr><pic:cNvPr id="1" name="code128.png"/><pic:cNvPicPr/></pic:nvPicPr><pic:blipFill><a:blip xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships" r:embed="{relation}"/><a:stretch><a:fillRect/></a:stretch></pic:blipFill><pic:spPr><a:xfrm><a:off x="0" y="0"/><a:ext cx="{largeur}" cy="{hauteur}"/></a:xfrm><a:prstGeom prst="rect"><a:avLst/></a:prstGeom></pic:spPr></pic:pic></a:graphicData></a:graphic></wp:inline>
        """);

    /// <summary>Les barres en image. Trois points par module (216 par pouce) : sous le seuil au-dela duquel Word reduit les images qu'il enregistre.</summary>
    private static byte[] Png(IReadOnlyList<(int Debut, int Largeur)> barres, int modules, double hauteurEnModules)
    {
        var pixels = new bool[(int)Math.Round(hauteurEnModules * PixelsParModule), modules * PixelsParModule];
        foreach (var (debut, largeur) in barres)
            for (var y = 0; y < pixels.GetLength(0); y++)
                for (var x = debut * PixelsParModule; x < (debut + largeur) * PixelsParModule; x++) pixels[y, x] = true;
        return DataMatrix.ImagePng(pixels, 72 * PixelsParModule);
    }
}
