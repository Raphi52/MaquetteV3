using System.Globalization;
using System.IO.Compression;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using PdfSharp.Drawing;
using PdfSharp.Fonts;
using PdfSharp.Pdf;
using static RigV3.Serveur.Socle.Editions.FusionMaquette;

namespace RigV3.Serveur.Socle.Editions;

/// <summary>
/// LE PDF D'UN DOCUMENT WORD FUSIONNE (SED-001, lot 1 du plan-78e3a1ea, 18/12/2026), mis en page par la V3 avec PDFsharp (deja reference par le
/// serveur, licence MIT) : RIG v2 enregistrait le .doc par Aspose (AmiAsposeWord.SaveDoc) puis le passait en PDF a l'impression ou a l'envoi ;
/// la V3 n'a ni Aspose ni Word sur le serveur et produit directement le PDF.
///
/// CE QUI EST MIS EN PAGE -- mesure sur les 185 maquettes .docx de la copie de RIG_DEV le 18/12/2026 (elements comptes par maquette) : la
/// page (w:pgSz, w:pgMar) et ses en-tetes et pieds (defaut et premiere page, w:titlePg) ; les paragraphes (style et proprietes directes :
/// alignement gauche/centre/droite/justifie, retraits, premiere ligne, espacements, interligne auto/exact/au moins, taquets gauche/centre/
/// droite, saut de page avant, bordure haute et basse) ; les courses (police, taille, gras, italique, souligne, barre, petites capitales,
/// capitales, couleur, exposant/indice, masque) ; les tabulations, sauts de ligne et de page ; les tableaux (grille, fusion horizontale,
/// marges de cellule, alignement vertical, hauteur de ligne, bordures du tableau, de son style et des cellules) ; les images en ligne
/// (w:drawing/wp:inline) et ancrees (wp:anchor), les zones de texte et images VML (w:pict) a leur position ; les champs PAGE et NUMPAGES.
/// ECARTS NOMMES : les listes numerotees (une maquette sur 185) s'ecrivent sans leur puce ; une ligne de tableau ne se coupe pas entre deux
/// pages ; le texte ne contourne pas un objet flottant ; une police absente du serveur est remplacee par Arial ; les cesures ne sont pas
/// faites. La coupure des lignes mesure le texte avec PDFsharp : une ligne peut finir un mot plus tot ou plus tard que dans Word.
/// </summary>
internal static class RenduPdf
{
    static RenduPdf() => GlobalFontSettings.UseWindowsFontsUnderWindows = true;

    /// <summary>Le PDF du document <paramref name="docx"/> et son nombre de pages.</summary>
    internal static (byte[] Pdf, int Pages) Rendre(byte[] docx)
    {
        var paquet = new PaquetWord(docx);
        return new MiseEnPage(paquet).Produire();
    }
}

/// <summary>Les parties d'un .docx : le document, les styles, les relations et les fichiers (images, en-tetes).</summary>
internal sealed class PaquetWord
{
    private readonly Dictionary<string, byte[]> _fichiers = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, XElement?> _xml = new(StringComparer.OrdinalIgnoreCase);

    internal PaquetWord(byte[] docx)
    {
        using var zip = new ZipArchive(new MemoryStream(docx), ZipArchiveMode.Read);
        foreach (var e in zip.Entries)
        {
            using var flux = e.Open();
            using var copie = new MemoryStream();
            flux.CopyTo(copie);
            _fichiers[e.FullName] = copie.ToArray();
        }
        Document = Xml("word/document.xml") ?? throw new InvalidDataException("Le document Word n'a pas de word/document.xml.");
        Styles = new StylesWord(Xml("word/styles.xml"));
        var tab = Xml("word/settings.xml")?.Element(W + "defaultTabStop")?.Attribute(W + "val");
        TabDefaut = tab is null ? 36 : Math.Max(1, Twips((string)tab));
    }

    internal XElement Document { get; }
    internal StylesWord Styles { get; }
    internal double TabDefaut { get; }

    internal XElement? Xml(string nom)
    {
        if (_xml.TryGetValue(nom, out var x)) return x;
        x = _fichiers.TryGetValue(nom, out var octets) ? XDocument.Load(new MemoryStream(octets), LoadOptions.PreserveWhitespace).Root : null;
        _xml[nom] = x;
        return x;
    }

    /// <summary>Le fichier vise par la relation <paramref name="id"/> de la partie <paramref name="partie"/> (« word/document.xml »).</summary>
    internal (string Nom, byte[]? Octets) Cible(string partie, string? id)
    {
        if (string.IsNullOrEmpty(id)) return ("", null);
        var rels = Xml($"{Path.GetDirectoryName(partie)!.Replace('\\', '/')}/_rels/{Path.GetFileName(partie)}.rels");
        XNamespace pr = "http://schemas.openxmlformats.org/package/2006/relationships";
        var cible = (string?)rels?.Elements(pr + "Relationship").FirstOrDefault(r => (string?)r.Attribute("Id") == id)?.Attribute("Target");
        if (cible is null) return ("", null);
        var nom = cible.StartsWith('/') ? cible.TrimStart('/') : "word/" + cible.Replace("../", "");
        return (nom, _fichiers.TryGetValue(nom, out var o) ? o : null);
    }

    internal static double Twips(string? valeur)
        => double.TryParse(valeur, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v / 20.0 : 0;
}

/// <summary>Les styles du document : valeurs par defaut, style de paragraphe par defaut, chaines « basedOn ».</summary>
internal sealed class StylesWord
{
    private readonly Dictionary<string, XElement> _styles = new(StringComparer.Ordinal);
    private readonly XElement? _rPrDefaut, _pPrDefaut;
    private readonly string? _paragrapheDefaut, _tableauDefaut;

    internal StylesWord(XElement? styles)
    {
        if (styles is null) return;
        _rPrDefaut = styles.Element(W + "docDefaults")?.Element(W + "rPrDefault")?.Element(W + "rPr");
        _pPrDefaut = styles.Element(W + "docDefaults")?.Element(W + "pPrDefault")?.Element(W + "pPr");
        foreach (var s in styles.Elements(W + "style"))
            if ((string?)s.Attribute(W + "styleId") is { } id) _styles[id] = s;
        _paragrapheDefaut = Defaut(styles, "paragraph");
        _tableauDefaut = Defaut(styles, "table");
    }

    private static string? Defaut(XElement styles, string type)
        => (string?)styles.Elements(W + "style").FirstOrDefault(s => (string?)s.Attribute(W + "type") == type && Vrai(s.Attribute(W + "default")))
                         ?.Attribute(W + "styleId");

    private static bool Vrai(XAttribute? a) => a is not null && (string)a is "1" or "true" or "on";

    /// <summary>Les proprietes d'un paragraphe de style <paramref name="id"/> (null : le style par defaut), avant ses proprietes directes.</summary>
    internal void AppliquerParagraphe(string? id, ProprietesParagraphe pp, ProprietesTexte pt)
    {
        if (_pPrDefaut is not null) pp.Appliquer(_pPrDefaut);
        if (_rPrDefaut is not null) pt.Appliquer(_rPrDefaut);
        foreach (var s in Chaine(id ?? _paragrapheDefaut))
        {
            if (s.Element(W + "pPr") is { } pPr) pp.Appliquer(pPr);
            if (s.Element(W + "rPr") is { } rPr) pt.Appliquer(rPr);
        }
    }

    /// <summary>Le style de caractere <paramref name="id"/> applique au texte.</summary>
    internal void AppliquerCaractere(string? id, ProprietesTexte pt)
    {
        if (id is null) return;
        foreach (var s in Chaine(id))
            if (s.Element(W + "rPr") is { } rPr) pt.Appliquer(rPr);
    }

    /// <summary>Les proprietes de tableau (tblPr) du style <paramref name="id"/> et de ceux dont il herite, du plus general au plus precis.</summary>
    internal IEnumerable<XElement> ProprietesTableau(string? id)
        => Chaine(id ?? _tableauDefaut).Select(s => s.Element(W + "tblPr")).OfType<XElement>();

    private List<XElement> Chaine(string? id)
    {
        var chaine = new List<XElement>();
        var vus = new HashSet<string>();
        while (id is not null && vus.Add(id) && _styles.TryGetValue(id, out var s))
        {
            chaine.Insert(0, s);
            id = (string?)s.Element(W + "basedOn")?.Attribute(W + "val");
        }
        return chaine;
    }
}

/// <summary>La mise en forme d'une course de texte.</summary>
internal sealed class ProprietesTexte
{
    internal string Police = "Times New Roman";
    internal double Taille = 10;
    internal bool Gras, Italique, Souligne, Barre, PetitesCaps, Majuscules, Cache;
    internal XColor Couleur = XColors.Black;
    internal int Position;   // 1 exposant, -1 indice

    internal ProprietesTexte Copie() => (ProprietesTexte)MemberwiseClone();

    internal void Appliquer(XElement rPr)
    {
        if (rPr.Element(W + "rFonts") is { } f)
        {
            var police = (string?)f.Attribute(W + "ascii") ?? (string?)f.Attribute(W + "hAnsi");
            if (!string.IsNullOrWhiteSpace(police)) Police = police;
            else if ((string?)f.Attribute(W + "asciiTheme") is { } theme) Police = theme.StartsWith("major", StringComparison.Ordinal) ? "Calibri Light" : "Calibri";
        }
        if ((string?)rPr.Element(W + "sz")?.Attribute(W + "val") is { } sz && double.TryParse(sz, NumberStyles.Float, CultureInfo.InvariantCulture, out var t) && t > 0)
            Taille = t / 2;
        Bascule(rPr, "b", ref Gras);
        Bascule(rPr, "i", ref Italique);
        Bascule(rPr, "strike", ref Barre);
        Bascule(rPr, "smallCaps", ref PetitesCaps);
        Bascule(rPr, "caps", ref Majuscules);
        Bascule(rPr, "vanish", ref Cache);
        if (rPr.Element(W + "u") is { } u) Souligne = (string?)u.Attribute(W + "val") is not ("none" or "0");
        if ((string?)rPr.Element(W + "color")?.Attribute(W + "val") is { } c)
            Couleur = c.Length == 6 && int.TryParse(c, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var rgb)
                ? XColor.FromArgb((rgb >> 16) & 255, (rgb >> 8) & 255, rgb & 255) : XColors.Black;
        if ((string?)rPr.Element(W + "vertAlign")?.Attribute(W + "val") is { } va)
            Position = va switch { "superscript" => 1, "subscript" => -1, _ => 0 };
    }

    private static void Bascule(XElement rPr, string nom, ref bool valeur)
    {
        if (rPr.Element(W + nom) is { } e) valeur = (string?)e.Attribute(W + "val") is not ("0" or "false" or "off");
    }

    private static readonly Dictionary<(string, double, XFontStyleEx), XFont> Fontes = [];
    private static readonly object Verrou = new();

    /// <summary>La police PDF de cette course a la taille <paramref name="taille"/> ; Arial quand la police n'est pas sur le serveur.</summary>
    internal XFont Fonte(double? taille = null)
    {
        var style = (Gras ? XFontStyleEx.Bold : 0) | (Italique ? XFontStyleEx.Italic : 0)
                    | (Souligne ? XFontStyleEx.Underline : 0) | (Barre ? XFontStyleEx.Strikeout : 0);
        var t = taille ?? (Position != 0 ? Taille * 0.65 : Taille);
        lock (Verrou)
        {
            if (Fontes.TryGetValue((Police, t, style), out var f)) return f;
            try { f = new XFont(Police, t, style); }
            catch (Exception e) when (e is InvalidOperationException or ArgumentException or NullReferenceException) { f = new XFont("Arial", t, style); }
            Fontes[(Police, t, style)] = f;
            return f;
        }
    }
}

/// <summary>La mise en forme d'un paragraphe (en points).</summary>
internal sealed class ProprietesParagraphe
{
    internal string Alignement = "left";
    internal double Gauche, Droite, PremiereLigne, Avant, Apres;
    internal double Interligne = 240;
    internal string RegleInterligne = "auto";
    internal List<(double Position, string Type)> Taquets = [];
    internal bool SautPageAvant;
    internal double BordureHaut, BordureBas;

    internal ProprietesParagraphe Copie()
    {
        var c = (ProprietesParagraphe)MemberwiseClone();
        c.Taquets = [.. Taquets];
        return c;
    }

    internal void Appliquer(XElement pPr)
    {
        if ((string?)pPr.Element(W + "jc")?.Attribute(W + "val") is { } jc)
            Alignement = jc switch { "center" => "center", "right" or "end" => "right", "both" or "distribute" => "both", _ => "left" };
        if (pPr.Element(W + "ind") is { } ind)
        {
            if ((Att(ind, "left") ?? Att(ind, "start")) is { } g) Gauche = g;
            if ((Att(ind, "right") ?? Att(ind, "end")) is { } d) Droite = d;
            if (Att(ind, "firstLine") is { } p) PremiereLigne = p;
            if (Att(ind, "hanging") is { } h) PremiereLigne = -h;
        }
        if (pPr.Element(W + "spacing") is { } sp)
        {
            if (Att(sp, "before") is { } av) Avant = av;
            if (Att(sp, "after") is { } ap) Apres = ap;
            if ((string?)sp.Attribute(W + "beforeAutospacing") is "1" or "true") Avant = 14;
            if ((string?)sp.Attribute(W + "afterAutospacing") is "1" or "true") Apres = 14;
            if ((string?)sp.Attribute(W + "line") is { } l && double.TryParse(l, NumberStyles.Float, CultureInfo.InvariantCulture, out var lv))
            {
                Interligne = lv;
                RegleInterligne = (string?)sp.Attribute(W + "lineRule") ?? "auto";
            }
        }
        if (pPr.Element(W + "tabs") is { } tabs)
            foreach (var tab in tabs.Elements(W + "tab"))
            {
                var pos = Att(tab, "pos") ?? 0;
                var type = (string?)tab.Attribute(W + "val") ?? "left";
                Taquets.RemoveAll(x => Math.Abs(x.Position - pos) < 0.5);
                if (type != "clear") Taquets.Add((pos, type));
            }
        Taquets.Sort((a, b) => a.Position.CompareTo(b.Position));
        if (pPr.Element(W + "pageBreakBefore") is { } pb) SautPageAvant = (string?)pb.Attribute(W + "val") is not ("0" or "false");
        if (pPr.Element(W + "pBdr") is { } bdr)
        {
            BordureHaut = Trait(bdr.Element(W + "top"));
            BordureBas = Trait(bdr.Element(W + "bottom"));
        }
    }

    private static double? Att(XElement e, string nom) => (string?)e.Attribute(W + nom) is { } v ? PaquetWord.Twips(v) : null;

    /// <summary>L'epaisseur (pt) d'un trait de bordure ; 0 sans trait.</summary>
    internal static double Trait(XElement? b)
    {
        if (b is null || (string?)b.Attribute(W + "val") is null or "nil" or "none") return 0;
        return double.TryParse((string?)b.Attribute(W + "sz"), NumberStyles.Float, CultureInfo.InvariantCulture, out var sz) ? Math.Max(0.25, sz / 8) : 0.5;
    }
}

/// <summary>
/// Un morceau de mise en page : une ligne de paragraphe, une ligne de tableau, un objet flottant (hauteur 0). <see cref="Dessiner"/> le trace
/// a la position (x du bord gauche du cadre, y du haut du morceau) de la page donnee. <paramref name="SautPageApres"/> : un saut de page
/// (w:br w:type="page") finit le morceau, le suivant commence une page.
/// </summary>
// fix-ok: cause mesuree (EditionsMoteurCheck, 18/12/2026 : 1 page au lieu de 2) -- un paragraphe fait d'un seul saut de page remplacait
// sa ligne par une ligne vide sans le saut, et le saut ne passait qu'aux lignes du meme paragraphe : il est porte par le morceau (SautPageApres).
internal sealed record Morceau(double Hauteur, double EspaceAvant, double EspaceApres, bool SautPageAvant, Action<XGraphics, double, double, Pagination> Dessiner,
                               bool SautPageApres = false);

/// <summary>La page en cours de dessin : son numero (de 1) et le nombre de pages ; la marge gauche et le haut de la zone de texte.</summary>
internal sealed record Pagination(int Page, int Pages, double MargeGauche, double MargeHaut, double LargeurCadre);

internal sealed class MiseEnPage
{
    private readonly PaquetWord _paquet;
    private readonly XGraphics _mesure = XGraphics.CreateMeasureContext(new XSize(2000, 2000), XGraphicsUnit.Point, XPageDirection.Downwards);
    private double _largeurPage = 595.3, _hauteurPage = 841.9, _haut = 70.85, _bas = 70.85, _gauche = 70.85, _droite = 70.85, _entete = 35.4, _pied = 35.4;
    private bool _premiereDifferente;
    private string? _enteteDefaut, _enteteUne, _piedDefaut, _piedUne;

    internal MiseEnPage(PaquetWord paquet) => _paquet = paquet;

    private const string PartieDocument = "word/document.xml";

    internal (byte[] Pdf, int Pages) Produire()
    {
        var corps = _paquet.Document.Element(W + "body") ?? throw new InvalidDataException("Le document Word n'a pas de corps.");
        LireSection(corps.Element(W + "sectPr") ?? corps.Descendants(W + "sectPr").LastOrDefault());
        var largeur = _largeurPage - _gauche - _droite;

        // 1. Le corps, coupe en pages.
        var morceaux = Blocs(corps.Elements(), largeur, PartieDocument, _ => "1").ToList();
        var pages = new List<List<(Morceau M, double Y)>>();
        var page = new List<(Morceau, double)>();
        double hautPage(int n) => Math.Max(_haut, _entete + HauteurEnTete(n));
        var y = hautPage(0);
        var sautDemande = false;
        foreach (var m in morceaux)
        {
            var debut = hautPage(pages.Count);
            var basPage = _hauteurPage - Math.Max(_bas, _pied + HauteurPied(pages.Count));
            if ((m.SautPageAvant || sautDemande) && page.Count > 0)
            {
                pages.Add(page);
                page = [];
                y = hautPage(pages.Count);
                debut = y;
            }
            var espace = y <= debut ? 0 : m.EspaceAvant;
            if (y + espace + m.Hauteur > basPage && y > debut)
            {
                pages.Add(page);
                page = [];
                y = hautPage(pages.Count);
                espace = 0;
            }
            y += espace;
            sautDemande = m.SautPageApres;
            page.Add((m, y));
            y += m.Hauteur + m.EspaceApres;
        }
        pages.Add(page);

        // 2. Le dessin, page par page, avec l'en-tete et le pied de chaque page (le nombre de pages est connu).
        using var pdf = new PdfDocument();
        for (var n = 0; n < pages.Count; n++)
        {
            var p = pdf.AddPage();
            p.Width = XUnit.FromPoint(_largeurPage);
            p.Height = XUnit.FromPoint(_hauteurPage);
            using var g = XGraphics.FromPdfPage(p);
            var pagination = new Pagination(n + 1, pages.Count, _gauche, hautPage(n), largeur);
            DessinerEnTete(g, n, pages.Count, largeur);
            foreach (var (m, yM) in pages[n]) m.Dessiner(g, _gauche, yM, pagination);
        }
        using var sortie = new MemoryStream();
        pdf.Save(sortie, closeStream: false);
        return (sortie.ToArray(), pages.Count);
    }

    private void LireSection(XElement? sect)
    {
        if (sect is null) return;
        if (sect.Element(W + "pgSz") is { } sz)
        {
            _largeurPage = PaquetWord.Twips((string?)sz.Attribute(W + "w")) is > 0 and var w ? w : _largeurPage;
            _hauteurPage = PaquetWord.Twips((string?)sz.Attribute(W + "h")) is > 0 and var h ? h : _hauteurPage;
        }
        if (sect.Element(W + "pgMar") is { } m)
        {
            _haut = Math.Abs(PaquetWord.Twips((string?)m.Attribute(W + "top")));
            _bas = Math.Abs(PaquetWord.Twips((string?)m.Attribute(W + "bottom")));
            _gauche = PaquetWord.Twips((string?)m.Attribute(W + "left"));
            _droite = PaquetWord.Twips((string?)m.Attribute(W + "right"));
            _entete = PaquetWord.Twips((string?)m.Attribute(W + "header"));
            _pied = PaquetWord.Twips((string?)m.Attribute(W + "footer"));
        }
        _premiereDifferente = sect.Element(W + "titlePg") is { } tp && (string?)tp.Attribute(W + "val") is not ("0" or "false");
        XNamespace r = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        string? Partie(string element, string type)
            => sect.Elements(W + element).FirstOrDefault(e => (string?)e.Attribute(W + "type") == type) is { } refe
               ? _paquet.Cible(PartieDocument, (string?)refe.Attribute(r + "id")).Nom : null;
        _enteteDefaut = Partie("headerReference", "default");
        _enteteUne = Partie("headerReference", "first");
        _piedDefaut = Partie("footerReference", "default");
        _piedUne = Partie("footerReference", "first");
    }

    private string? EnTeteDe(int n) => _premiereDifferente && n == 0 ? _enteteUne : _enteteDefaut;
    private string? PiedDe(int n) => _premiereDifferente && n == 0 ? _piedUne : _piedDefaut;

    private readonly Dictionary<string, double> _hauteurs = [];

    private double Hauteur(string? partie)
    {
        if (partie is null || _paquet.Xml(partie) is not { } racine) return 0;
        if (_hauteurs.TryGetValue(partie, out var h)) return h;
        h = Boite(Blocs(racine.Elements(), _largeurPage - _gauche - _droite, partie, _ => "1"));
        _hauteurs[partie] = h;
        return h;
    }

    private double HauteurEnTete(int n) => Hauteur(EnTeteDe(n));
    private double HauteurPied(int n) => Hauteur(PiedDe(n));

    private void DessinerEnTete(XGraphics g, int n, int total, double largeur)
    {
        string Valeur(string champ) => champ == ChampPages ? total.ToString(CultureInfo.InvariantCulture) : (n + 1).ToString(CultureInfo.InvariantCulture);
        var pagination = new Pagination(n + 1, total, _gauche, _haut, largeur);
        if (EnTeteDe(n) is { } entete && _paquet.Xml(entete) is { } e)
            DessinerBoite(g, Blocs(e.Elements(), largeur, entete, Valeur).ToList(), _gauche, _entete, pagination);
        if (PiedDe(n) is { } pied && _paquet.Xml(pied) is { } p)
        {
            var morceaux = Blocs(p.Elements(), largeur, pied, Valeur).ToList();
            DessinerBoite(g, morceaux, _gauche, _hauteurPage - _pied - Boite(morceaux), pagination);
        }
    }

    /// <summary>La hauteur d'une suite de morceaux posee sans saut de page (en-tete, cellule, zone de texte).</summary>
    private static double Boite(IEnumerable<Morceau> morceaux)
    {
        double y = 0;
        var premier = true;
        foreach (var m in morceaux)
        {
            y += (premier ? 0 : m.EspaceAvant) + m.Hauteur + m.EspaceApres;
            premier = false;
        }
        return y;
    }

    private static void DessinerBoite(XGraphics g, IReadOnlyList<Morceau> morceaux, double x, double y, Pagination pagination)
    {
        var premier = true;
        foreach (var m in morceaux)
        {
            y += premier ? 0 : m.EspaceAvant;
            m.Dessiner(g, x, y, pagination);
            y += m.Hauteur + m.EspaceApres;
            premier = false;
        }
    }

    // ================================================================ LES BLOCS

    private IEnumerable<Morceau> Blocs(IEnumerable<XElement> elements, double largeur, string partie, Func<string, string> champ)
    {
        foreach (var e in elements)
        {
            if (e.Name == W + "p") foreach (var m in Paragraphe(e, largeur, partie, champ)) yield return m;
            else if (e.Name == W + "tbl") foreach (var m in Tableau(e, largeur, partie, champ)) yield return m;
            else if (e.Name == W + "sdt" && e.Element(W + "sdtContent") is { } contenu)
                foreach (var m in Blocs(contenu.Elements(), largeur, partie, champ)) yield return m;
        }
    }

    // ---------------------------------------------------------------- paragraphes

    /// <summary>Un element de ligne : du texte (mot ou espace), une tabulation, un saut, une image, un objet flottant.</summary>
    private sealed record Element(string Type, string Texte, ProprietesTexte P, double Largeur = 0, double Hauteur = 0, XImage? Image = null,
                                 Action<XGraphics, double, double, Pagination>? Flottant = null);

    private sealed class Ligne
    {
        internal readonly List<(Element E, double X, double L)> Elements = [];
        internal double Largeur, Ascendante, Descendante, HauteurTexte;
        internal bool FinForcee, SautPageApres;
    }

    private IEnumerable<Morceau> Paragraphe(XElement p, double largeur, string partie, Func<string, string> champ)
    {
        var pp = new ProprietesParagraphe();
        var marque = new ProprietesTexte();
        var pPr = p.Element(W + "pPr");
        _paquet.Styles.AppliquerParagraphe((string?)pPr?.Element(W + "pStyle")?.Attribute(W + "val"), pp, marque);
        if (pPr is not null) pp.Appliquer(pPr);
        var base_ = marque.Copie();
        if (pPr?.Element(W + "rPr") is { } rPrMarque) marque.Appliquer(rPrMarque);

        var elements = new List<Element>();
        Courses(p, base_, partie, champ, elements);
        var utile = Math.Max(10, largeur - pp.Gauche - pp.Droite);
        var lignes = Couper(elements, pp, utile);
        if (lignes.Count == 0 || lignes.All(l => l.Elements.Count == 0 && l.HauteurTexte == 0))
        {
            // Un paragraphe sans texte a la hauteur de sa marque de paragraphe ; il garde le saut de page qu'il porte.
            var vide = new Ligne { SautPageApres = lignes.Any(l => l.SautPageApres) };
            Metriques(vide, marque);
            lignes = [vide];
        }
        for (var i = 0; i < lignes.Count; i++)
        {
            var l = lignes[i];
            var naturelle = l.HauteurTexte;
            var hauteur = pp.RegleInterligne switch
            {
                "exact" => pp.Interligne / 20,
                "atLeast" => Math.Max(naturelle, pp.Interligne / 20),
                _ => naturelle * (pp.Interligne / 240),
            };
            var derniere = i == lignes.Count - 1;
            var saut = i == 0 && pp.SautPageAvant;
            var ligne = l;
            var bordureHaut = i == 0 ? pp.BordureHaut : 0;
            var bordureBas = derniere ? pp.BordureBas : 0;
            yield return new Morceau(hauteur + bordureHaut + bordureBas, i == 0 ? pp.Avant : 0, derniere ? pp.Apres : 0, saut,
                (g, x, y, pag) => DessinerLigne(g, ligne, pp, x, y + bordureHaut, largeur, utile, hauteur, derniere, bordureHaut, bordureBas, pag),
                l.SautPageApres);
        }
    }

    /// <summary>Les courses d'un paragraphe (ou d'un lien, d'un bloc de contenu) en elements de ligne.</summary>
    private void Courses(XElement parent, ProprietesTexte base_, string partie, Func<string, string> champ, List<Element> elements)
    {
        foreach (var e in parent.Elements())
        {
            if (e.Name == W + "r") Course(e, base_, partie, champ, elements);
            else if (e.Name == W + "hyperlink" || e.Name == W + "ins" || e.Name == W + "smartTag" || e.Name == W + "fldSimple")
                Courses(e, base_, partie, champ, elements);
            else if (e.Name == W + "sdt" && e.Element(W + "sdtContent") is { } c) Courses(c, base_, partie, champ, elements);
        }
    }

    private void Course(XElement r, ProprietesTexte base_, string partie, Func<string, string> champ, List<Element> elements)
    {
        var pt = base_.Copie();
        var rPr = r.Element(W + "rPr");
        _paquet.Styles.AppliquerCaractere((string?)rPr?.Element(W + "rStyle")?.Attribute(W + "val"), pt);
        if (rPr is not null) pt.Appliquer(rPr);
        if (pt.Cache) return;
        if ((string?)r.Attribute(Champ) is { } marque && marque.StartsWith('#'))
        {
            Texte(champ(marque), pt, elements);
            return;
        }
        foreach (var e in r.Elements())
        {
            var nom = e.Name.LocalName;
            if (e.Name.Namespace != W) continue;
            switch (nom)
            {
                case "t":
                    Texte(e.Value, pt, elements);
                    break;
                case "tab":
                    elements.Add(new Element("tab", "", pt));
                    break;
                case "br" or "cr":
                    elements.Add(new Element((string?)e.Attribute(W + "type") == "page" ? "page" : "br", "", pt));
                    break;
                case "noBreakHyphen":
                    Texte("-", pt, elements);
                    break;
                case "sym":
                    if (int.TryParse((string?)e.Attribute(W + "char"), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var code))
                        Texte(((char)(code >= 0xF000 ? code - 0xF000 : code)).ToString(), pt, elements);
                    break;
                case "drawing":
                    Dessin(e, pt, partie, elements);
                    break;
                case "pict" or "object":
                    Vml(e, pt, partie, champ, elements);
                    break;
            }
        }
    }

    /// <summary>Le texte en mots et espaces (les capitales appliquees).</summary>
    private static void Texte(string texte, ProprietesTexte pt, List<Element> elements)
    {
        if (pt.Majuscules) texte = texte.ToUpper(CultureInfo.GetCultureInfo("fr-FR"));
        foreach (var m in Regex.Split(texte, "( )"))
        {
            if (m.Length == 0) continue;
            elements.Add(new Element(m == " " ? "espace" : "mot", m, pt));
        }
    }

    // ---------------------------------------------------------------- images et objets flottants

    private const double EmuParPoint = 12700;
    private static readonly XNamespace Wp = "http://schemas.openxmlformats.org/drawingml/2006/wordprocessingDrawing";
    private static readonly XNamespace A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private static readonly XNamespace R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private static readonly XNamespace V = "urn:schemas-microsoft-com:vml";

    private static XImage? Image(byte[]? octets)
    {
        if (octets is null) return null;
        try { return XImage.FromStream(new MemoryStream(octets)); }
        catch (Exception e) when (e is InvalidOperationException or ArgumentException or NotSupportedException or InvalidDataException) { return null; }
    }

    private void Dessin(XElement drawing, ProprietesTexte pt, string partie, List<Element> elements)
    {
        var conteneur = drawing.Element(Wp + "inline") ?? drawing.Element(Wp + "anchor");
        if (conteneur is null) return;
        var ext = conteneur.Element(Wp + "extent");
        var l = Emu((string?)ext?.Attribute("cx"));
        var h = Emu((string?)ext?.Attribute("cy"));
        var blip = conteneur.Descendants(A + "blip").FirstOrDefault();
        var image = Image(_paquet.Cible(partie, (string?)blip?.Attribute(R + "embed")).Octets);
        if (conteneur.Name == Wp + "inline")
        {
            elements.Add(new Element("image", "", pt, l, h, image));
            return;
        }
        // Ancree : a sa position, sans prendre de place dans la ligne.
        var (rx, dx) = Position(conteneur.Element(Wp + "positionH"));
        var (ry, dy) = Position(conteneur.Element(Wp + "positionV"));
        elements.Add(new Element("flottant", "", pt, Flottant: (g, x, y, pag) =>
        {
            var px = (rx is "page" ? 0 : rx is "margin" or "column" ? pag.MargeGauche : x) + dx;
            var py = (ry is "page" ? 0 : ry is "margin" ? pag.MargeHaut : y) + dy;
            if (image is not null) g.DrawImage(image, px, py, l, h);
        }));
    }

    private static double Emu(string? v) => double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var e) ? e / EmuParPoint : 0;

    private static (string Relatif, double Decalage) Position(XElement? pos)
        => ((string?)pos?.Attribute("relativeFrom") ?? "column", Emu(pos?.Element(Wp + "posOffset")?.Value));

    /// <summary>Une forme VML (w:pict) : son image (v:imagedata) ou sa zone de texte (v:textbox), a sa position de style.</summary>
    private void Vml(XElement pict, ProprietesTexte pt, string partie, Func<string, string> champ, List<Element> elements)
    {
        var forme = pict.Elements().FirstOrDefault(e => e.Name.Namespace == V && e.Name.LocalName is "shape" or "rect" or "roundrect");
        if (forme is null) return;
        var style = Style((string?)forme.Attribute("style") ?? "");
        var largeur = Longueur(style.GetValueOrDefault("width"));
        var hauteur = Longueur(style.GetValueOrDefault("height"));
        var absolu = style.GetValueOrDefault("position") == "absolute";
        var dx = Longueur(style.GetValueOrDefault("margin-left")) + Longueur(style.GetValueOrDefault("left"));
        var dy = Longueur(style.GetValueOrDefault("margin-top")) + Longueur(style.GetValueOrDefault("top"));
        var rx = style.GetValueOrDefault("mso-position-horizontal-relative") ?? "text";
        var ry = style.GetValueOrDefault("mso-position-vertical-relative") ?? "text";
        var image = Image(_paquet.Cible(partie, (string?)forme.Element(V + "imagedata")?.Attribute(R + "id")).Octets);
        var contenu = forme.Element(V + "textbox")?.Element(W + "txbxContent");
        var morceaux = contenu is null ? [] : Blocs(contenu.Elements(), Math.Max(10, largeur - 14.4), partie, champ).ToList();
        if (!absolu && image is not null && contenu is null)
        {
            elements.Add(new Element("image", "", pt, largeur, hauteur, image));
            return;
        }
        elements.Add(new Element("flottant", "", pt, Flottant: (g, x, y, pag) =>
        {
            var px = (rx is "page" ? 0 : rx is "margin" ? pag.MargeGauche : x) + dx;
            var py = (ry is "page" ? 0 : ry is "margin" ? pag.MargeHaut : y) + dy;
            if (image is not null) g.DrawImage(image, px, py, largeur, hauteur);
            if (morceaux.Count > 0) DessinerBoite(g, morceaux, px + 7.2, py + 3.6, pag);
        }));
    }

    private static Dictionary<string, string> Style(string style)
        => style.Split(';', StringSplitOptions.RemoveEmptyEntries)
                .Select(d => d.Split(':', 2)).Where(d => d.Length == 2)
                .GroupBy(d => d[0].Trim().ToLowerInvariant()).ToDictionary(g => g.Key, g => g.Last()[1].Trim());

    /// <summary>Une longueur CSS de VML en points (pt, in, cm, mm, px ; sans unite : pixels).</summary>
    private static double Longueur(string? v)
    {
        if (string.IsNullOrWhiteSpace(v)) return 0;
        var m = Regex.Match(v.Trim(), @"^(-?[0-9.]+)\s*([a-z]*)$");
        if (!m.Success || !double.TryParse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var n)) return 0;
        return m.Groups[2].Value switch { "pt" => n, "in" => n * 72, "cm" => n * 72 / 2.54, "mm" => n * 72 / 25.4, "emu" => n / EmuParPoint, _ => n * 0.75 };
    }

    // ---------------------------------------------------------------- coupure des lignes

    private double Mesure(Element e)
    {
        if (e.Type is "image") return e.Largeur;
        if (e.Texte.Length == 0) return 0;
        if (CodeBarres(e) is { } code) return code.Modules * CodeBarre128.Mesures(e.P.Taille).Module;
        return Segments(e.Texte, e.P).Sum(s => _mesure.MeasureString(s.Texte, s.Fonte).Width);
    }

    /// <summary>Les barres d'un mot ecrit dans la police du code-barres de La Poste, que le serveur n'a pas ; null pour tout autre texte.</summary>
    private static (IReadOnlyList<(int Debut, int Largeur)> Barres, int Modules)? CodeBarres(Element e)
        => e.P.Police.Equals(CodeBarre128.Police, StringComparison.OrdinalIgnoreCase) ? CodeBarre128.Lire(e.Texte) : null;

    /// <summary>Le texte en segments de police : les petites capitales ecrivent les minuscules en capitales a 80 %.</summary>
    private static IEnumerable<(string Texte, XFont Fonte)> Segments(string texte, ProprietesTexte p)
    {
        if (!p.PetitesCaps)
        {
            yield return (texte, p.Fonte());
            yield break;
        }
        var petite = p.Fonte((p.Position != 0 ? p.Taille * 0.65 : p.Taille) * 0.8);
        var debut = 0;
        for (var i = 1; i <= texte.Length; i++)
            if (i == texte.Length || char.IsLower(texte[i]) != char.IsLower(texte[debut]))
            {
                var s = texte[debut..i];
                yield return char.IsLower(s[0]) ? (s.ToUpper(CultureInfo.GetCultureInfo("fr-FR")), petite) : (s, p.Fonte());
                debut = i;
            }
    }

    private static void Metriques(Ligne l, ProprietesTexte p, double hauteurImage = 0)
    {
        var f = p.Fonte(p.Taille);
        var interligne = f.GetHeight();
        var ascendante = interligne * f.CellAscent / Math.Max(1, f.CellAscent + f.CellDescent);
        if (hauteurImage > 0)
        {
            l.Ascendante = Math.Max(l.Ascendante, hauteurImage);
            l.HauteurTexte = Math.Max(l.HauteurTexte, l.Ascendante + l.Descendante);
            return;
        }
        l.Ascendante = Math.Max(l.Ascendante, ascendante);
        l.Descendante = Math.Max(l.Descendante, interligne - ascendante);
        l.HauteurTexte = Math.Max(l.HauteurTexte, l.Ascendante + l.Descendante);
    }

    private List<Ligne> Couper(List<Element> elements, ProprietesParagraphe pp, double utile)
    {
        var lignes = new List<Ligne>();
        var ligne = new Ligne();
        var x = pp.PremiereLigne;
        void Nouvelle(bool forcee)
        {
            // Les espaces de fin de ligne ne comptent pas.
            while (ligne.Elements.Count > 0 && ligne.Elements[^1].E.Type == "espace") ligne.Elements.RemoveAt(ligne.Elements.Count - 1);
            ligne.Largeur = ligne.Elements.Count == 0 ? 0 : ligne.Elements.Max(e => e.X + e.L);
            ligne.FinForcee = forcee;
            lignes.Add(ligne);
            ligne = new Ligne();
            x = 0;
        }
        for (var i = 0; i < elements.Count; i++)
        {
            var e = elements[i];
            switch (e.Type)
            {
                case "br":
                    Metriques(ligne, e.P);
                    Nouvelle(true);
                    continue;
                case "page":
                    ligne.SautPageApres = true;
                    Nouvelle(true);
                    continue;
                case "flottant":
                    ligne.Elements.Add((e, x, 0));
                    continue;
                case "tab":
                {
                    Metriques(ligne, e.P);
                    var suite = 0.0;
                    for (var j = i + 1; j < elements.Count && elements[j].Type is "mot" or "espace" or "image"; j++) suite += Mesure(elements[j]);
                    var (position, type) = Taquet(pp, x);
                    var nx = type switch { "right" => position - suite, "center" => position - suite / 2, _ => position };
                    nx = Math.Max(x, nx);
                    if (nx > utile && ligne.Elements.Count > 0) { Nouvelle(false); nx = 0; }
                    ligne.Elements.Add((e, x, nx - x));
                    x = nx;
                    continue;
                }
            }
            var largeur = Mesure(e);
            if (e.Type == "espace")
            {
                ligne.Elements.Add((e, x, largeur));
                x += largeur;
                Metriques(ligne, e.P);
                continue;
            }
            if (x + largeur > utile + 0.01 && ligne.Elements.Any(l => l.E.Type != "flottant"))
                Nouvelle(false);
            if (largeur > utile && e.Type == "mot")
            {
                // Un mot plus large que la ligne : coupe aux caracteres.
                var reste = e.Texte;
                while (reste.Length > 0)
                {
                    var n = reste.Length;
                    while (n > 1 && Mesure(e with { Texte = reste[..n] }) > utile - x) n--;
                    var morceau = e with { Texte = reste[..n] };
                    var lm = Mesure(morceau);
                    ligne.Elements.Add((morceau, x, lm));
                    Metriques(ligne, e.P);
                    x += lm;
                    reste = reste[n..];
                    if (reste.Length > 0) Nouvelle(false);
                }
                continue;
            }
            ligne.Elements.Add((e, x, largeur));
            if (e.Type == "image") Metriques(ligne, e.P, e.Hauteur);
            else Metriques(ligne, e.P);
            x += largeur;
        }
        if (ligne.Elements.Count > 0 || lignes.Count == 0 || ligne.HauteurTexte > 0) Nouvelle(true);
        return lignes;
    }

    /// <summary>Le prochain taquet apres <paramref name="x"/> (relatif au retrait gauche) : ceux du paragraphe, puis ceux par defaut.</summary>
    private (double Position, string Type) Taquet(ProprietesParagraphe pp, double x)
    {
        foreach (var (position, type) in pp.Taquets)
        {
            var relative = position - pp.Gauche;
            if (relative > x + 0.5) return (relative, type);
        }
        var pas = _paquet.TabDefaut;
        return (Math.Floor((x + 0.5) / pas + 1) * pas, "left");
    }

    private void DessinerLigne(XGraphics g, Ligne l, ProprietesParagraphe pp, double x, double y, double largeurCadre, double utile, double hauteur,
                               bool derniere, double bordureHaut, double bordureBas, Pagination pag)
    {
        var gauche = x + pp.Gauche;
        var libre = utile - l.Largeur;
        var decalage = pp.Alignement switch { "center" => libre / 2, "right" => libre, _ => 0 };
        var espaces = l.Elements.Count(e => e.E.Type == "espace");
        var parEspace = pp.Alignement == "both" && !derniere && !l.FinForcee && espaces > 0 && libre > 0 ? libre / espaces : 0;
        // L'interligne au-dela de la hauteur naturelle se met au-dessus du texte (Word place la ligne en bas de sa hauteur).
        var ligneDeBase = y + Math.Max(0, hauteur - l.HauteurTexte) + l.Ascendante;
        if (bordureHaut > 0) g.DrawLine(new XPen(XColors.Black, bordureHaut), x + pp.Gauche, y - bordureHaut / 2, x + largeurCadre - pp.Droite, y - bordureHaut / 2);
        var ajout = 0.0;
        foreach (var (e, ex, el) in l.Elements)
        {
            var px = gauche + decalage + ex + ajout;
            switch (e.Type)
            {
                case "espace":
                    ajout += parEspace;
                    if (e.P.Souligne) g.DrawLine(new XPen(e.P.Couleur, 0.5), px, ligneDeBase + 1.5, px + el + parEspace, ligneDeBase + 1.5);
                    break;
                case "mot":
                {
                    var brosse = new XSolidBrush(e.P.Couleur);
                    var by = ligneDeBase - (e.P.Position == 1 ? e.P.Taille * 0.33 : e.P.Position == -1 ? -e.P.Taille * 0.12 : 0);
                    var sx = px;
                    if (CodeBarres(e) is { } code)
                    {
                        var (module, haut) = CodeBarre128.Mesures(e.P.Taille);
                        foreach (var (debut, largeur) in code.Barres) g.DrawRectangle(brosse, px + debut * module, by - haut, largeur * module, haut);
                        break;
                    }
                    foreach (var (texte, fonte) in Segments(e.Texte, e.P))
                    {
                        g.DrawString(texte, fonte, brosse, sx, by, XStringFormats.BaseLineLeft);
                        sx += _mesure.MeasureString(texte, fonte).Width;
                    }
                    break;
                }
                case "image":
                    if (e.Image is not null) g.DrawImage(e.Image, px, ligneDeBase - e.Hauteur, e.Largeur, e.Hauteur);
                    break;
                case "flottant":
                    e.Flottant?.Invoke(g, x, y, pag);
                    break;
            }
        }
        if (bordureBas > 0)
        {
            var yb = y + hauteur + bordureBas / 2;
            g.DrawLine(new XPen(XColors.Black, bordureBas), x + pp.Gauche, yb, x + largeurCadre - pp.Droite, yb);
        }
    }

    // ---------------------------------------------------------------- tableaux

    private sealed record Bordures(double Haut, double Bas, double Gauche, double Droite, double DedansH, double DedansV);

    private IEnumerable<Morceau> Tableau(XElement tbl, double largeur, string partie, Func<string, string> champ)
    {
        var tblPr = tbl.Element(W + "tblPr");
        var proprietes = _paquet.Styles.ProprietesTableau((string?)tblPr?.Element(W + "tblStyle")?.Attribute(W + "val")).ToList();
        if (tblPr is not null) proprietes.Add(tblPr);
        double margeG = 5.4, margeD = 5.4, margeH = 0, margeB = 0;
        var bordures = new Bordures(0, 0, 0, 0, 0, 0);
        double retrait = 0;
        var alignement = "left";
        foreach (var pr in proprietes)
        {
            if (pr.Element(W + "tblCellMar") is { } cm)
            {
                margeG = Largeur(cm.Element(W + "left") ?? cm.Element(W + "start")) ?? margeG;
                margeD = Largeur(cm.Element(W + "right") ?? cm.Element(W + "end")) ?? margeD;
                margeH = Largeur(cm.Element(W + "top")) ?? margeH;
                margeB = Largeur(cm.Element(W + "bottom")) ?? margeB;
            }
            if (pr.Element(W + "tblBorders") is { } b)
                bordures = new Bordures(Bord(b, "top", bordures.Haut), Bord(b, "bottom", bordures.Bas), Bord(b, "left", bordures.Gauche),
                                        Bord(b, "right", bordures.Droite), Bord(b, "insideH", bordures.DedansH), Bord(b, "insideV", bordures.DedansV));
            if (Largeur(pr.Element(W + "tblInd")) is { } ind) retrait = ind;
            if ((string?)pr.Element(W + "jc")?.Attribute(W + "val") is { } jc) alignement = jc;
        }
        var grille = tbl.Element(W + "tblGrid")?.Elements(W + "gridCol").Select(c => PaquetWord.Twips((string?)c.Attribute(W + "w"))).ToList() ?? [];
        var lignes = tbl.Elements(W + "tr").ToList();
        if (grille.Count == 0 || grille.Sum() <= 0)
        {
            var colonnes = Math.Max(1, lignes.Select(r => r.Elements(W + "tc").Sum(Etendue)).DefaultIfEmpty(1).Max());
            grille = [.. Enumerable.Repeat(largeur / colonnes, colonnes)];
        }
        var total = grille.Sum();
        var decalage = alignement switch { "center" => (largeur - total) / 2, "right" or "end" => largeur - total, _ => retrait };

        var rangees = new List<(List<Cellule> Cellules, double Hauteur, bool Exacte)>();
        foreach (var tr in lignes)
        {
            var cellules = new List<Cellule>();
            var col = 0;
            foreach (var tc in tr.Elements(W + "tc"))
            {
                var etendue = Etendue(tc);
                var gx = grille.Take(col).Sum();
                var gl = grille.Skip(col).Take(etendue).Sum();
                col += etendue;
                var tcPr = tc.Element(W + "tcPr");
                var fusion = tcPr?.Element(W + "vMerge");
                var suite = fusion is not null && (string?)fusion.Attribute(W + "val") is null or "continue";
                var mg = Largeur(tcPr?.Element(W + "tcMar")?.Element(W + "left")) ?? margeG;
                var md = Largeur(tcPr?.Element(W + "tcMar")?.Element(W + "right")) ?? margeD;
                var contenu = suite ? [] : Blocs(tc.Elements(), Math.Max(5, gl - mg - md), partie, champ).ToList();
                cellules.Add(new Cellule(gx, gl, mg, contenu, (string?)tcPr?.Element(W + "vAlign")?.Attribute(W + "val") ?? "top",
                                         tcPr?.Element(W + "tcBorders"), suite, fusion is not null && !suite));
            }
            // Une cellule fusionnee vers le bas ne grandit pas sa premiere ligne : elle occupe aussi les suivantes (plus bas).
            var hauteur = cellules.Where(c => !c.Fusion).Select(c => Boite(c.Contenu)).DefaultIfEmpty(0).Max() + margeH + margeB;
            var exacte = false;
            if (tr.Element(W + "trPr")?.Element(W + "trHeight") is { } th)
            {
                var hr = PaquetWord.Twips((string?)th.Attribute(W + "val"));
                exacte = (string?)th.Attribute(W + "hRule") == "exact";
                hauteur = exacte ? hr : Math.Max(hauteur, hr);
            }
            rangees.Add((cellules, hauteur, exacte));
        }
        // fix-ok: l'imprime 3801_JLRAR sortait une seconde page blanche (23/12/2026) -- une adresse fusionnee sur trois lignes de 17, 67 et 34 points
        // agrandissait la premiere. Son contenu se compte sur toutes ses lignes ; ce qui manque s'ajoute a la derniere, comme Word.
        double Occupee(int ligne, Cellule c)
        {
            var somme = rangees[ligne].Hauteur;
            for (var j = ligne + 1; j < rangees.Count && Continue(j, c); j++) somme += rangees[j].Hauteur;
            return somme;
        }
        bool Continue(int ligne, Cellule c) => rangees[ligne].Cellules.Any(x => x.Suite && Math.Abs(x.Gx - c.Gx) < 0.5);
        for (var i = 0; i < rangees.Count; i++)
            foreach (var c in rangees[i].Cellules.Where(c => c.Fusion))
            {
                var manque = Boite(c.Contenu) + margeH + margeB - Occupee(i, c);
                var fin = i;
                while (fin + 1 < rangees.Count && Continue(fin + 1, c)) fin++;
                if (manque > 0 && !rangees[fin].Exacte) rangees[fin] = rangees[fin] with { Hauteur = rangees[fin].Hauteur + manque };
            }

        for (var i = 0; i < rangees.Count; i++)
        {
            var (cellules, hauteur, _) = rangees[i];
            var occupees = cellules.Select(c => c.Fusion ? Occupee(i, c) : hauteur).ToArray();
            var premiere = i == 0;
            var derniere = i == rangees.Count - 1;
            var h = hauteur;
            var mh = margeH;
            yield return new Morceau(h, 0, 0, false, (g, x, y, pag) =>
            {
                var x0 = x + decalage;
                for (var k = 0; k < cellules.Count; k++)
                {
                    var c = cellules[k];
                    var hc = Boite(c.Contenu);
                    var dy = c.AlignV switch { "center" => (occupees[k] - hc) / 2, "bottom" => occupees[k] - hc, _ => mh };
                    if (!c.Suite) DessinerBoite(g, c.Contenu, x0 + c.Gx + c.MargeG, y + Math.Max(0, dy), pag);
                    // Les bordures : celles du tableau (exterieures et interieures), remplacees par celles de la cellule.
                    var gx = x0 + c.Gx;
                    var dx = gx + c.Gl;
                    var haut = Bord(c.Bords, "top", premiere ? bordures.Haut : bordures.DedansH);
                    var bas = Bord(c.Bords, "bottom", derniere ? bordures.Bas : bordures.DedansH);
                    var gch = Bord(c.Bords, "left", k == 0 ? bordures.Gauche : bordures.DedansV);
                    var drt = Bord(c.Bords, "right", k == cellules.Count - 1 ? bordures.Droite : bordures.DedansV);
                    if (haut > 0 && !c.Suite) g.DrawLine(new XPen(XColors.Black, haut), gx, y, dx, y);
                    if (bas > 0) g.DrawLine(new XPen(XColors.Black, bas), gx, y + h, dx, y + h);
                    if (gch > 0) g.DrawLine(new XPen(XColors.Black, gch), gx, y, gx, y + h);
                    if (drt > 0) g.DrawLine(new XPen(XColors.Black, drt), dx, y, dx, y + h);
                }
            });
        }
    }

    /// <summary>Une cellule posee : son bord gauche et sa largeur dans la grille, sa marge gauche, son contenu ; <c>Fusion</c> : la
    /// premiere d'une fusion verticale, <c>Suite</c> : une des suivantes.</summary>
    private sealed record Cellule(double Gx, double Gl, double MargeG, List<Morceau> Contenu, string AlignV, XElement? Bords, bool Suite, bool Fusion);

    private static int Etendue(XElement tc)
        => int.TryParse((string?)tc.Element(W + "tcPr")?.Element(W + "gridSpan")?.Attribute(W + "val"), out var n) && n > 0 ? n : 1;

    private static double? Largeur(XElement? e)
        => e is null ? null : (string?)e.Attribute(W + "type") is "dxa" or null ? PaquetWord.Twips((string?)e.Attribute(W + "w")) : null;

    private static double Bord(XElement? bords, string cote, double defaut)
        => bords?.Element(W + cote) is { } b ? ProprietesParagraphe.Trait(b) : defaut;
}
