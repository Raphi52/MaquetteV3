using PdfSharp.Drawing;
using PdfSharp.Pdf;
using RigV3.Serveur.Socle.EcransGeneres;

// LE TAMPON « COPIE CONFORME » (Serveur\Socle\EcransGeneres\TamponCopieConforme.cs, lot 25 du plan-9ec7f16d, 24/12/2026), sans base ni document reel : les reglages de RIG_DEV
// sur un PDF fabrique. Le 24/12/2026, le meme rendu a ete compare a celui de RIG v2 (AmiAspose.dll, TagPdfAllPage) sur une expedition signee, pour quatre types de copie : tout a
// moins de 3 points, sauf un mot passe a la ligne une ligne plus tot.
internal static partial class Programme
{
    private static void CopieConforme()
    {
        var certifiee = new TamponCopieConforme.Reglage("EXTRAIT DES MINUTES", 0, false, "Times New Roman", 10, "Pour copie certifiée conforme", 2, "Times New Roman", 12, -6);
        var sceau = new TitreExecutoireV2.Sceau(Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg=="), 24, 41, 0);

        var (aise, motif) = TamponCopieConforme.Poser(DeuxPages(300), certifiee, sceau, 2);
        Exiger(aise is not null && motif is null, $"copie conforme : posée ({motif})");
        var pages = Lire(aise!);
        Exiger(pages.Count == 2 && pages.TrueForAll(p => p.Texte.Contains("EXTRAIT DES MINUTES", StringComparison.Ordinal)), "copie conforme : l'entête est sur chaque page");
        Exiger(!pages[0].Texte.Contains("Pour copie", StringComparison.Ordinal) && pages[1].Texte.Contains("Pour copie certifiée conforme", StringComparison.Ordinal) && pages[0].Images == 0 && pages[1].Images == 1,
            "copie conforme : le texte et le sceau sont sur la dernière page seule");

        // Le texte finit au ras du pied : la page est reduite, et la signature electronique (une annotation) reste.
        var (serree, motifSerree) = TamponCopieConforme.Poser(Signer(DeuxPages(790)), certifiee, sceau, 2);
        Exiger(serree is not null, $"copie conforme : posée sur une page pleine ({motifSerree})");
        var pleine = Lire(serree!)[1];
        Exiger(pleine.Texte.Contains("Signe electroniquement", StringComparison.Ordinal), "copie conforme : la signature électronique reste sur la page réduite");
        Exiger(pleine.BasDuCorps > 60, $"copie conforme : la page est réduite pour laisser la place du tampon (dernière ligne à {pleine.BasDuCorps:0} points du bas)");

        var (executoire, _) = TamponCopieConforme.Poser(DeuxPages(300), certifiee with { EntetePremierePage = true, PiedPosition = 0, Emplacement = -4 }, null, 2);
        var toutes = Lire(executoire!);
        Exiger(toutes[0].Texte.Contains("EXTRAIT", StringComparison.Ordinal) && !toutes[1].Texte.Contains("EXTRAIT", StringComparison.Ordinal) && toutes.TrueForAll(p => p.Texte.Contains("Pour copie", StringComparison.Ordinal)),
            "copie conforme : entête sur la première page, pied sur toutes quand le greffe le règle ainsi");

        static List<(string Texte, int Images, double BasDuCorps)> Lire(byte[] pdf)
        {
            using var lu = UglyToad.PdfPig.PdfDocument.Open(pdf);
            return [.. lu.GetPages().Select(p => (string.Join(" ", p.GetWords().Select(m => m.Text)), p.GetImages().Count(),
                p.GetWords().Where(m => m.Text.StartsWith("ligne", StringComparison.Ordinal)).Select(m => m.BoundingBox.Bottom).DefaultIfEmpty(0).Min()))];
        }
        static byte[] DeuxPages(double bas)
        {
            using var doc = new PdfDocument();
            for (var n = 0; n < 2; n++)
            {
                var page = doc.AddPage();
                (page.Width, page.Height) = (XUnit.FromPoint(595), XUnit.FromPoint(842));
                using var g = XGraphics.FromPdfPage(page);
                for (var y = 80d; y <= bas; y += 20) g.DrawString("ligne du jugement", new XFont("Times New Roman", 11), XBrushes.Black, 100, y);
            }
            return Octets(doc);
        }
        static byte[] Signer(byte[] pdf)
        {
            using var doc = PdfSharp.Pdf.IO.PdfReader.Open(new MemoryStream(pdf), PdfSharp.Pdf.IO.PdfDocumentOpenMode.Modify);
            var page = doc.Pages[1];
            var police = new PdfDictionary(doc);
            police.Elements.SetName("/Type", "/Font");
            police.Elements.SetName("/Subtype", "/Type1");
            police.Elements.SetName("/BaseFont", "/Times-Roman");
            var polices = new PdfDictionary(doc);
            polices.Elements["/F1"] = police;
            var ressources = new PdfDictionary(doc);
            ressources.Elements["/Font"] = polices;
            var forme = new PdfDictionary(doc);
            forme.Elements.SetName("/Type", "/XObject");
            forme.Elements.SetName("/Subtype", "/Form");
            forme.Elements.SetRectangle("/BBox", new PdfRectangle(new XRect(0, 0, 300, 25)));
            forme.Elements["/Resources"] = ressources;
            forme.CreateStream("BT /F1 12 Tf 2 8 Td (Signe electroniquement par le banc) Tj ET"u8.ToArray());
            doc.Internals.AddObject(forme);
            var apparence = new PdfDictionary(doc);
            apparence.Elements["/N"] = forme.Reference;
            var signature = new PdfDictionary(doc);
            signature.Elements.SetName("/Type", "/Annot");
            signature.Elements.SetName("/Subtype", "/Widget");
            signature.Elements.SetName("/FT", "/Sig");
            signature.Elements.SetInteger("/F", 132);
            signature.Elements.SetRectangle("/Rect", new PdfRectangle(new XRect(20, 124, 300, 25)));
            signature.Elements["/AP"] = apparence;
            var annotations = new PdfArray(doc);
            annotations.Elements.Add(signature);
            page.Elements["/Annots"] = annotations;
            return Octets(doc);
        }
        static byte[] Octets(PdfDocument doc)
        {
            using var flux = new MemoryStream();
            doc.Save(flux, false);
            return flux.ToArray();
        }
    }
}
