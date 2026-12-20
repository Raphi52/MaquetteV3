using System.Globalization;
using System.IO;
using PdfSharp.Drawing;
using PdfSharp.Fonts;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;
using RigV3.Contrats.EcransGeneres;

namespace RigV3Desktop.Pont;

/// <summary>FusionDocPdf.cs:35-61 et AmiAsposePdf.cs:856-941 de RIG v2. Le PDF issu de Word est placé en
/// premier. Le numéro est celui de la page physique du PDF final, jamais le nombre de pages déclaré en GED.</summary>
internal static class PdfMinuteReda
{
    static PdfMinuteReda() => GlobalFontSettings.UseWindowsFontsUnderWindows = true;

    internal static byte[] Assembler(byte[] minute, AnnexesMinuteReda annexes)
    {
        using var resultat = new PdfDocument();
        var police = annexes.Police.Equals("TimesNewRoman", StringComparison.OrdinalIgnoreCase) ? "Times New Roman" : annexes.Police;
        XFont fonte;
        try { fonte = new XFont(police, annexes.Taille); }
        catch (Exception e) when (e is InvalidOperationException or ArgumentException or IOException)
        {
            throw new InvalidDataException("La police de numérotation des annexes REDA est indisponible sur ce poste.", e);
        }
        Ajouter(minute, 0);
        for (var i = 0; i < annexes.Pieces.Count; i++) Ajouter(annexes.Pieces[i], i + 1);
        using var flux = new MemoryStream();
        resultat.Save(flux, false);
        return flux.ToArray();

        void Ajouter(byte[] pdf, int rang)
        {
            try
            {
                using var source = new MemoryStream(pdf, writable: false);
                using var forme = XPdfForm.FromStream(source);
                if (forme.PageCount == 0) throw new InvalidDataException("Aucune page.");
                for (var i = 1; i <= forme.PageCount; i++)
                {
                    forme.PageNumber = i;
                    var page = resultat.AddPage();
                    page.Size = PdfSharp.PageSize.A4;
                    var largeur = page.Width.Point;
                    var hauteur = page.Height.Point;
                    using var g = XGraphics.FromPdfPage(page);
                    var etat = g.Save();
                    g.TranslateTransform(largeur / 2, hauteur / 2);
                    var w = forme.PointWidth;
                    var h = forme.PointHeight;
                    var tourner = w > h && w > largeur;
                    if (tourner) g.RotateTransform(-90);
                    var zoom = Math.Min(1, Math.Min(largeur / (tourner ? h : w), hauteur / (tourner ? w : h)));
                    g.DrawImage(forme, -w * zoom / 2, -h * zoom / 2, w * zoom, h * zoom);
                    g.Restore(etat);
                    // AmiAsposePdf.CreerTextFragment positionne le bas du texte, descente comprise.
                    if (rang > 0)
                        g.DrawString(annexes.Prefixe + resultat.PageCount.ToString(CultureInfo.InvariantCulture),
                            fonte, XBrushes.Black, annexes.X, annexes.Y, XStringFormats.BottomLeft);
                }
            }
            catch (Exception e) when (e is PdfReaderException or InvalidOperationException or ArgumentException
                                          or NotSupportedException or IOException or InvalidDataException or FormatException)
            {
                var document = rang == 0 ? "de la minute" : $"de la pièce numérisée n° {rang}";
                throw new InvalidDataException($"Le PDF {document} est illisible. La minute n’a pas été assemblée.", e);
            }
        }
    }
}
