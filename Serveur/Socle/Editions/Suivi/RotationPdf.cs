using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;

namespace RigV3.Serveur.Socle.Editions.Suivi;

/// <summary>
/// PIVOTER UNE PAGE D'UN PDF (SED-013, lot 12 du plan-78e3a1ea). RIG v2 : PROC_PDF_WRITER, OPE_ROTATION.cs:49-71 (trois boutons, « 90° »
/// Rotate90FlipNone, « -90° » Rotate270FlipNone, « 180° » Rotate180FlipNone, sur les pages choisies) puis AmiAsposePdf.RotationPagesPdf
/// (PROC_PDF_WRITER.cs:89), qui ecrit la rotation dans le PDF. La V3 le fait avec PDFsharp (licence MIT, deja au serveur) : l'attribut
/// /Rotate de la page, sans toucher a son contenu -- la rotation est donc sans perte, et la rotation inverse rend le PDF d'avant.
/// </summary>
// fix-ok: cause mesuree le 20/12/2026 (banc EditionsSuiviCheck) -- PDFsharp leve « The document was already saved » quand PageCount est lu
// apres Save : lu avant. Contre-epreuve du lot : la rotation non ecrite rend SED-013 CA02 rouge.
internal static class RotationPdf
{
    /// <summary>Les rotations d'OPE_ROTATION, en degres dans le sens horaire.</summary>
    internal static readonly int[] Angles = [90, -90, 180];

    /// <summary>Le PDF pivote : ses octets, son nombre de pages, la rotation de la page avant et apres (0, 90, 180, 270).</summary>
    internal sealed record Pivote(byte[] Pdf, int Pages, int Avant, int Apres);

    /// <summary>Le message d'un angle qu'OPE_ROTATION n'offre pas.</summary>
    internal static string AngleRefuse(int angle) => $"Une page pivote de 90°, de -90° ou de 180°, pas de {angle}°.";

    /// <summary>Le message d'une page que le document n'a pas.</summary>
    internal static string PageAbsente(int page, int pages) => $"Le document a {pages} page{(pages > 1 ? "s" : "")} : la page {page} n'existe pas.";

    /// <summary>La page <paramref name="page"/> (a partir de 1) de <paramref name="pdf"/> pivotee de <paramref name="angle"/> degres ; sinon
    /// null et <paramref name="motif"/>.</summary>
    internal static Pivote? Pivoter(byte[] pdf, int page, int angle, out string? motif)
    {
        motif = null;
        if (!Angles.Contains(angle))
        {
            motif = AngleRefuse(angle);
            return null;
        }
        PdfDocument document;
        try { document = PdfReader.Open(new MemoryStream(pdf), PdfDocumentOpenMode.Modify); }
        catch (Exception e) when (e is PdfReaderException or InvalidOperationException or NotImplementedException)
        {
            motif = $"Le PDF du document ne se lit pas ({e.Message}) : ses pages ne pivotent pas.";
            return null;
        }
        using (document)
        {
            if (page < 1 || page > document.PageCount)
            {
                motif = PageAbsente(page, document.PageCount);
                return null;
            }
            var p = document.Pages[page - 1];
            var avant = ((p.Rotate % 360) + 360) % 360;
            var apres = (avant + angle + 360) % 360;
            p.Rotate = apres;
            // Lu AVANT l'enregistrement : un document enregistre ne se lit plus (PDFsharp leve « already saved »).
            var pages = document.PageCount;
            using var sortie = new MemoryStream();
            document.Save(sortie, false);
            return new Pivote(sortie.ToArray(), pages, avant, apres);
        }
    }
}
