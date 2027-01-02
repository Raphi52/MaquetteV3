using System.IO;
using System.Net;
using System.Net.Http;
using Microsoft.Extensions.DependencyInjection;
using PdfSharp.Drawing;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Socle.AnalyseDepots;
using RigV3.Serveur.Socle.Editions;
using RigV3.Serveur.Socle.Impression;
using UglyToad.PdfPig;
using static EditionsMoteurCheck.MaquetteBanc;

// LA VRAIE IMPRESSION (ImprimanteWindows ; lot 8 du plan-9ec7f16d, 23/12/2026) : le service d'impression de Windows, essaye UNIQUEMENT sur « Microsoft
// Print to PDF », dont la sortie est un fichier. Aucun autre nom de file du poste n'est ecrit ici : le banc ne peut pas faire sortir une feuille.
internal static class VraieImprimante
{
    internal const string File = "Microsoft Print to PDF", Inconnue = "File qui n'existe pas (banc)";

    /// <summary>« --imprimante » : la file seule, sans base. Un envoi de quatre pages de tailles et de sens differents, relu.</summary>
    internal static async Task<bool> SeuleAsync(Action<bool, string> exiger)
    {
        var dossier = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "VraieImprimante-" + Guid.NewGuid().ToString("N")[..8])).FullName;
        try
        {
            var imprimante = new ImprimanteWindows(dossier);
            var source = Pdf((595, 842, "UN"), (842, 595, "DEUX"), (1191, 1684, "TROIS"), (595, 842, "QUATRE"));
            var chemin = await imprimante.ImprimerAsync(File, "Essai", source, new DateTime(2026, 12, 23, 10, 0, 0), default);
            var sortie = await System.IO.File.ReadAllBytesAsync(chemin);
            using var lu = PdfDocument.Open(sortie);
            var formes = string.Join(" ", lu.GetPages().Select(p => $"{Math.Round(p.Width)}x{Math.Round(p.Height)}"));
            exiger(lu.NumberOfPages == 4 && lu.GetPages().Select(p => p.Width > p.Height).SequenceEqual([false, true, false, false]),
                $"IMPRIMANTE : quatre pages, chacune dans son sens ({formes})");
            var (egales, detail) = Comparer(source, sortie);
            exiger(egales, $"IMPRIMANTE : chaque page sortie porte le dessin de la page envoyée, à sa place et à sa taille ; l'A2 est réduit à la feuille ({detail})");
            await RefusAsync(imprimante, exiger);
        }
        finally { Directory.Delete(dossier, true); }
        return true;
    }

    /// <summary>Ce qui ne part pas leve une IOException (le groupe passe en erreur) et n'ecrit rien.</summary>
    internal static async Task RefusAsync(IImprimantePhysique imprimante, Action<bool, string> exiger)
    {
        async Task<string> Motif(string file, byte[] pdf)
        {
            try { return "(sorti : " + await imprimante.ImprimerAsync(file, "Refus", pdf, DateTime.Now, default) + ")"; }
            catch (IOException e) { return e.Message; }
        }
        var inconnue = await Motif(Inconnue, Pdf((595, 842, "X")));
        var vide = await Motif(File, []);
        var abime = await Motif(File, "%PDF-abime"u8.ToArray());
        exiger(inconnue.Contains("ne trouve pas la file") && vide.Contains("vide") && abime.Contains("PDFium"),
            $"IMPRIMANTE : file inconnue, envoi vide et PDF illisible refusés ({inconnue} | {vide} | {abime})");
    }

    /// <summary>Des pages qui portent un mot et un cadre a 40 points des bords.</summary>
    internal static byte[] Pdf(params (double L, double H, string Mot)[] pages)
    {
        PdfSharp.Fonts.GlobalFontSettings.UseWindowsFontsUnderWindows = true;
        using var doc = new PdfSharp.Pdf.PdfDocument();
        foreach (var (l, h, mot) in pages)
        {
            var page = doc.AddPage();
            (page.Width, page.Height) = (XUnit.FromPoint(l), XUnit.FromPoint(h));
            using var g = XGraphics.FromPdfPage(page);
            g.DrawRectangle(new XPen(XColors.Black, 3), 40, 40, l - 80, h - 80);
            g.DrawString(mot, new XFont("Arial", h / 12), XBrushes.Black, 80, h / 3);
        }
        using var m = new MemoryStream();
        doc.Save(m);
        return m.ToArray();
    }

    /// <summary>Page a page, la part des points noirs de l'une retrouves dans l'autre (a un pixel pres), les deux rendues par PDFium a la meme taille.
    /// Une page prise pour une autre, decalee ou reduite tombe loin sous le seuil : <see cref="Egales"/> le verifie sur les pages voisines.</summary>
    internal static (bool Egales, string Detail) Comparer(byte[] envoye, byte[] sorti)
    {
        var a = Images(envoye);
        var b = Images(sorti);
        if (a.Count != b.Count) return (false, $"{a.Count} pages envoyées, {b.Count} sorties");
        var parts = a.Zip(b).Select(p => Math.Min(Part(p.First, p.Second), Part(p.Second, p.First))).ToList();
        return (parts.All(p => p > Egales), string.Join(" ", parts.Select(p => p.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture))));
    }

    internal const double Egales = 0.97;

    internal static List<OcrPages.Image> Images(byte[] pdf)
    {
        var images = new List<OcrPages.Image>();
        var (doc, raison) = OcrPages.Pdfium.Ouvrir(pdf);
        if (doc is null) throw new InvalidDataException(raison);
        using (doc)
            for (var i = 0; i < doc.Pages; i++)
                images.Add(doc.Rendre(i, 200, 2400).Image is { } image ? image : throw new InvalidDataException($"page {i + 1} illisible"));
        return images;
    }

    internal static double Part(OcrPages.Image a, OcrPages.Image b)
    {
        int noirs = 0, retrouves = 0;
        for (var y = 0; y < a.Hauteur; y++)
            for (var x = 0; x < a.Largeur; x++)
            {
                if (a.Gris[y * a.Largeur + x] >= 100) continue;
                noirs++;
                double u = x * (double)b.Largeur / a.Largeur, v = y * (double)b.Hauteur / a.Hauteur;
                var trouve = false;
                for (var dy = -1; dy <= 1 && !trouve; dy++)
                    for (var dx = -1; dx <= 1 && !trouve; dx++)
                    {
                        int px = (int)u + dx, py = (int)v + dy;
                        trouve = px >= 0 && py >= 0 && px < b.Largeur && py < b.Hauteur && b.Gris[py * b.Largeur + px] < 160;
                    }
                if (trouve) retrouves++;
            }
        return noirs == 0 ? 0 : retrouves / (double)noirs;
    }
}

internal static partial class Banc
{
    /// <summary>La meme file de trois documents, le deuxieme en deux exemplaires, imprimee par le serveur regle sur « Windows », puis relue.</summary>
    private static async Task ImprimerPourDeVraiAsync(Bases b, string dossier, Action<bool, string> exiger)
    {
        await using (var defaut = await ServeurAsync(b, dossier))
        await using (var autre = await ServeurAsync(b, dossier, "windo"))
            exiger(defaut.Services.GetRequiredService<IImprimantePhysique>() is ImprimanteFichier && autre.Services.GetRequiredService<IImprimantePhysique>() is ImprimanteFichier,
                "IMPRIMANTE : sans réglage, ou avec une valeur inconnue, l'imprimante reste simulée");

        await using var app = await ServeurAsync(b, dossier, "Windows");
        exiger(app.Services.GetRequiredService<IImprimantePhysique>() is ImprimanteWindows, "IMPRIMANTE : « Impression:Mode » = « Windows » choisit la vraie");
        using var http = Client(app, Agent);
        await Executer(b.Greffe.Connexion, """
            INSERT INTO jeu.LotV2 (LOT_NOM, LOT_NUM_ORDRE, LOT_ACTIF, LOT_NOM_IMPRIMANTE, LOT_DIRECT, LOT_VISIBLE_EDTDIFF) VALUES ('FILE_VRAIE', 7, 1, 'IMP_PDF', 0, 1), ('FILE_PERDUE', 8, 1, 'IMP_PERDUE', 0, 1);
            """);
        await Poster(http, RoutesImpression.Imprimantes, new RedirectionImprimante("IMP_PDF", VraieImprimante.File));
        await Poster(http, RoutesImpression.Imprimantes, new RedirectionImprimante("IMP_PERDUE", VraieImprimante.Inconnue));

        int[] ids = [await EditionAsync(b, "Vraie un", "DOCUMENT UN"), await EditionAsync(b, "Vraie deux", "DOCUMENT DEUX", exemplaires: 2), await EditionAsync(b, "Vraie trois", "DOCUMENT TROIS")];
        var (_, file) = await Poster(http, RoutesImpression.MettreEnFile, new MiseEnFile("FILE_VRAIE", ids));
        var (statut, r) = await Poster(http, RoutesImpression.ImprimerFile, new ImpressionFile(file?.Ids?.FirstOrDefault() ?? "", null));
        var envois = Envois(dossier, VraieImprimante.File);
        exiger(statut == HttpStatusCode.OK && r is { Fait: true, Avertissement: false } && r.Message.Contains("imprimante Windows") && envois.Length == 1,
            $"IMPRIMANTE : la file sort par le service d'impression de Windows, en un seul fichier ({r?.Message})");
        if (envois.Length != 1) return;
        var sortie = await File.ReadAllBytesAsync(envois[0]);
        // Ce qui devait sortir : les documents de la GED, dans l'ordre, le deuxieme deux fois.
        var attendues = new List<OcrPages.Image>();
        foreach (var (id, fois) in new[] { (ids[0], 1), (ids[1], 2), (ids[2], 1) })
        {
            var archive = await Octets(b.Greffe.Connexion, "SELECT CONVERT(varbinary(max), g.GDRG_FICHIER) FROM v2.GED_RIG g JOIN jeu.DemandeEditionV2 e ON e.DMNED_NUM_DOCUMENT_EDITION = g.GDRG_NUM_DOCUMENT WHERE e.DMNED_ID_DMNED = @id", ("@id", id));
            using var zip = new System.IO.Compression.ZipArchive(new MemoryStream(archive!));
            using var m = new MemoryStream();
            using (var e = zip.Entries[0].Open()) e.CopyTo(m);
            for (var n = 0; n < fois; n++) attendues.AddRange(VraieImprimante.Images(m.ToArray()));
        }
        var sorties = VraieImprimante.Images(sortie);
        double Meme(int i, int j) => Math.Min(VraieImprimante.Part(attendues[i], sorties[j]), VraieImprimante.Part(sorties[j], attendues[i]));
        exiger(attendues.Count == 4 && sorties.Count == 4 && Enumerable.Range(0, 4).All(i => Meme(i, i) > VraieImprimante.Egales),
            $"IMPRIMANTE : quatre pages relues, UN, DEUX, DEUX, TROIS, chacune égale à son document ({string.Join(" ", Enumerable.Range(0, Math.Min(attendues.Count, sorties.Count)).Select(i => Meme(i, i).ToString("0.000", System.Globalization.CultureInfo.InvariantCulture)))})");
        exiger(sorties.Count == 4 && new[] { Meme(0, 1), Meme(1, 3), Meme(3, 0) } is var autres && autres.All(m => m <= VraieImprimante.Egales),
            $"IMPRIMANTE : la comparaison distingue bien deux documents différents ({string.Join(" ", new[] { Meme(0, 1), Meme(1, 3), Meme(3, 0) }.Select(m => m.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture)))})");
        exiger(await ColonneAsync(b, ids[1], "DMNED_PHASE_TRAITEMENT") == "E", "IMPRIMANTE : les éditions sorties sont émises");

        // Une minute est un .doc de Word : elle passe en PDF au moment d'imprimer.
        var word = await RangerAsync(b, await CourrierLrar.DocxEnDocAsync(Docx(P(T("DOCUMENT WORD")), P(T("E")), P(T("E")), P(T("PIED"))), default), "doc", "DEMANDE_EDITION.DMNED_NUM_DOCUMENT_EDITION");
        var minute = await EditionAsync(b, "Vraie minute", "DOCUMENT WORD", document: word);
        var (_, fileMinute) = await Poster(http, RoutesImpression.MettreEnFile, new MiseEnFile("FILE_VRAIE", [minute]));
        var (_, rMinute) = await Poster(http, RoutesImpression.ImprimerFile, new ImpressionFile(fileMinute?.Ids?.FirstOrDefault() ?? "", null));
        var sortieMinute = Envois(dossier, VraieImprimante.File) is { Length: 2 } deux ? VraieImprimante.Images(await File.ReadAllBytesAsync(deux[1])) : [];
        exiger(rMinute is { Fait: true, Avertissement: false } && sortieMinute is [var page] && page.Gris.Count(g => g < 100) > 200 && await ColonneAsync(b, minute, "DMNED_NUM_DOCUMENT_EDITION") == word,
            $"IMPRIMANTE : un document Word (.doc, comme une minute) passe en PDF et sort ; la GED garde le .doc ({rMinute?.Message})");

        var perdue = await EditionAsync(b, "Vraie perdue", "DOCUMENT PERDU");
        var (_, filePerdue) = await Poster(http, RoutesImpression.MettreEnFile, new MiseEnFile("FILE_PERDUE", [perdue]));
        var groupe = filePerdue?.Ids?.FirstOrDefault() ?? "";
        var (_, rPerdue) = await Poster(http, RoutesImpression.ImprimerFile, new ImpressionFile(groupe, null));
        exiger(await GroupeAsync(b, groupe, "GPIMP_PHASE_TRAITEMENT") == "PZ" && rPerdue?.Message.Contains("ne trouve pas la file") == true && await ColonneAsync(b, perdue, "DMNED_PHASE_TRAITEMENT") != "E",
            $"IMPRIMANTE : une file que Windows ne connaît pas met le groupe en erreur, avec son motif ({rPerdue?.Message})");
        await VraieImprimante.RefusAsync(app.Services.GetRequiredService<IImprimantePhysique>(), exiger);
    }
}
