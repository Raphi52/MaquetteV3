using System.Globalization;
using PdfSharp.Drawing;
using PdfSharp.Fonts;
using PdfSharp.Pdf;

namespace RigV3.Serveur.Socle.Editions;

/// <summary>
/// LA PAGE D'UNE EDITION DE RIG v2 REFAITE PAR LA V3 (lot 4 du plan-72560f4a, 19/12/2026). RIG v2 fabrique ses courriers avec Crystal Reports
/// (maquettes .rpt de D:\RigApplication\Source\Maquette Crystal) : la V3 n'a pas de moteur Crystal, elle dessine le meme document avec PDFsharp
/// (licence MIT, deja au serveur : Serveur\RigV3.Serveur.csproj), en A4 portrait et en Times New Roman comme les maquettes. Coordonnees en points
/// depuis le coin HAUT gauche (une maquette Crystal se lit ainsi) ; le texte se place par le haut de sa ligne.
/// </summary>
public sealed class DocumentPdf : IDisposable
{
    /// <summary>A4 portrait, en points.</summary>
    public const double Largeur = 595.3, Hauteur = 841.9;

    // Les polices de Windows, comme ApercuEtatV2 et TitreExecutoireV2 (le reglage est global a PDFsharp). Pose sans le lire : lire le reglage
    // non pose le fige a false, et le poser ensuite leve « Must not change UseWindowsFontsUnderWindows after it was once set or got » ; le
    // poser a la meme valeur une seconde fois est ignore (PDFsharp 6, GlobalFontSettings.cs).
    static DocumentPdf() => GlobalFontSettings.UseWindowsFontsUnderWindows = true;

    private readonly PdfDocument _doc = new();
    private XGraphics? _gfx;

    private readonly bool _couche;

    /// <param name="couche">A4 paysage.</param>
    public DocumentPdf(string titre, string sujet, bool couche = false)
    {
        _couche = couche;
        _doc.Info.Title = titre;
        _doc.Info.Subject = sujet;
        _doc.Info.Creator = "RIG v3";
    }

    /// <summary>Le nombre de pages dessinees.</summary>
    public int Pages => _doc.PageCount;

    /// <summary>Le Times New Roman des maquettes, a la taille <paramref name="taille"/>.</summary>
    public static XFont Police(double taille, bool gras = false) => new("Times New Roman", taille, gras ? XFontStyleEx.Bold : XFontStyleEx.Regular);

    public void NouvellePage()
    {
        _gfx?.Dispose();
        var page = _doc.AddPage();
        page.Width = XUnit.FromPoint(_couche ? Hauteur : Largeur);
        page.Height = XUnit.FromPoint(_couche ? Largeur : Hauteur);
        _gfx = XGraphics.FromPdfPage(page);
    }

    private XGraphics G => _gfx ?? throw new InvalidOperationException("Aucune page : NouvellePage d'abord.");

    /// <summary>Un texte sur une ligne, place par le haut, aligne a gauche (ou a droite / au centre dans la largeur donnee).</summary>
    public void Texte(double x, double y, string texte, XFont police, double largeur = 0, XStringAlignment alignement = XStringAlignment.Near)
    {
        if (string.IsNullOrEmpty(texte)) return;
        var format = new XStringFormat { Alignment = alignement, LineAlignment = XLineAlignment.Near };
        var l = largeur > 0 ? largeur : G.MeasureString(texte, police).Width + 1;
        G.DrawString(texte, police, XBrushes.Black, new XRect(x, y, l, police.Size * 1.2), format);
    }

    /// <summary>La largeur d'un texte sur la page en cours.</summary>
    public double Mesurer(string texte, XFont police) => G.MeasureString(texte, police).Width;

    /// <summary>Un paragraphe coupe aux mots dans la largeur ; rend le haut de la ligne suivante.</summary>
    public double Paragraphe(double x, double y, double largeur, string texte, XFont police, double interligne)
    {
        foreach (var ligne in Couper(texte, police, largeur))
        {
            Texte(x, y, ligne, police);
            y += interligne;
        }
        return y;
    }

    /// <summary>Les lignes du texte coupe aux mots dans la largeur (chaque retour a la ligne du texte est garde).</summary>
    public IReadOnlyList<string> Couper(string texte, XFont police, double largeur)
    {
        var lignes = new List<string>();
        foreach (var paragraphe in texte.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n'))
        {
            var courante = "";
            foreach (var mot in paragraphe.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                var essai = courante.Length == 0 ? mot : courante + " " + mot;
                if (courante.Length > 0 && G.MeasureString(essai, police).Width > largeur)
                {
                    lignes.Add(courante);
                    courante = mot;
                }
                else courante = essai;
            }
            lignes.Add(courante);
        }
        return lignes;
    }

    public void Trait(double x1, double y1, double x2, double y2, double epaisseur = 0.5) => G.DrawLine(new XPen(XColors.Black, epaisseur), x1, y1, x2, y2);

    /// <summary>Une bande de couleur cernee de noir (l'en-tete ou le total d'un tableau).</summary>
    public void Bande(double x, double y, double largeur, double hauteur, XColor fond, double epaisseur)
        => G.DrawRectangle(new XPen(XColors.Black, epaisseur), new XSolidBrush(fond), x, y, largeur, hauteur);

    /// <summary>Le trait vert qui separe la page du pied du greffe (RIG v2, maquettes « _NET »).</summary>
    public void TraitDuPied(double y) => G.DrawLine(new XPen(XColor.FromArgb(0, 128, 128), 1.5), 13.5, y, 580.2, y);

    /// <summary>Un pointille fin, un point pour trois d'ecart : le bord a decouper d'un coupon.</summary>
    public void Pointille(double x1, double y1, double x2, double y2)
        => G.DrawLine(new XPen(XColors.Black, 0.3) { DashStyle = XDashStyle.Custom, DashPattern = [3, 10] }, x1, y1, x2, y2);

    /// <summary>Un texte en couleur, cale a droite sur <paramref name="droite"/>.</summary>
    public void TexteADroite(double droite, double y, string texte, XFont police, XColor? couleur = null)
        => G.DrawString(texte, police, new XSolidBrush(couleur ?? XColors.Black), new XRect(droite - 120, y, 120, police.Size * 1.2),
            new XStringFormat { Alignment = XStringAlignment.Far, LineAlignment = XLineAlignment.Near });

    public void Cadre(double x, double y, double largeur, double hauteur, double epaisseur = 0.5)
        => G.DrawRectangle(new XPen(XColors.Black, epaisseur), x, y, largeur, hauteur);

    /// <summary>Le PDF.</summary>
    public byte[] Enregistrer()
    {
        _gfx?.Dispose();
        _gfx = null;
        using var sortie = new MemoryStream();
        _doc.Save(sortie, false);
        return sortie.ToArray();
    }

    public void Dispose()
    {
        _gfx?.Dispose();
        _doc.Dispose();
    }

    private static readonly NumberFormatInfo Montants = new()
    {
        NumberDecimalSeparator = ",", NumberGroupSeparator = " ", NumberGroupSizes = [3], NegativeSign = "-",
    };

    /// <summary>Un montant comme Crystal l'imprime dans ces maquettes : « 10 280,69 » (espace simple entre les milliers, deux decimales).</summary>
    public static string Montant(decimal m) => m.ToString("N2", Montants);
}
