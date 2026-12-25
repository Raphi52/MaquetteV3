using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.CSharp.RuntimeBinder;

namespace RigV3Desktop.Pont;

/// <summary>Export sans interface, commun à l'aperçu et au poste local de préparation des recommandés.
/// Une conversion indépendante par appel. Seul l'aperçu conserve un cache.</summary>
internal static class WordProtege
{
    private static readonly TimeSpan Delai = TimeSpan.FromSeconds(90);
    internal const string SansWord = "Word n'est pas installé sur ce poste : ce document Word ne peut pas se montrer ici.";
    private static readonly SemaphoreSlim UneALaFois = new(1, 1);

    internal static Task<byte[]> ConvertirAsync(byte[] contenu, string extension)
        => ConvertirAsync(contenu, extension, ".pdf");

    internal static async Task<byte[]> FusionVersDocxAsync(byte[] fusion)
        => TaillesDeclarees(fusion, await ConvertirAsync(fusion, ".mht", ".docx"));

    /// <summary>
    /// Rend aux images la taille que le modèle déclare (« width=329 height=90 », en pixels de 1/96 de pouce). Dans une zone de texte, Word la recalcule au pixel
    /// de l'écran de la session : 246,75 pt à 96 points par pouce, 247,15 à 192 (lettre 4427122, 25/12/2026). La lettre ne dépend ainsi ni de l'écran, ni d'une session ouverte.
    /// Seule une image à moins d'un pixel d'une taille déclarée est reprise ; sous le vingtième de point, c'est l'arrondi ordinaire de Word, laissé tel quel.
    /// </summary>
    internal static byte[] TaillesDeclarees(byte[] fusion, byte[] docx)
    {
        const long Pixel = 9525, VingtiemeDePoint = 635;
        var tailles = PagesHtml(fusion).SelectMany(h => Regex.Matches(h, @"<img\b[^>]*>", RegexOptions.IgnoreCase))
            .Select(m => (L: Attribut(m.Value, "width") * Pixel, H: Attribut(m.Value, "height") * Pixel)).Where(t => t is { L: > 0, H: > 0 }).Distinct().ToArray();
        if (tailles.Length == 0) return docx;
        var change = false;
        using var flux = new MemoryStream();
        flux.Write(docx);
        using (var zip = new ZipArchive(flux, ZipArchiveMode.Update, leaveOpen: true))
            foreach (var partie in zip.Entries.Where(e => Regex.IsMatch(e.FullName, @"^word/(document|header\d*|footer\d*)\.xml$")).ToArray())
            {
                string xml;
                using (var lecture = new StreamReader(partie.Open(), Encoding.UTF8)) xml = lecture.ReadToEnd();
                // Le dessin le plus profond : une zone de texte est elle-même un dessin, et garde sa taille.
                var juste = Regex.Replace(xml, "<w:drawing>(?:(?!<w:drawing>).)*?</w:drawing>",
                    d => d.Value.Contains("<pic:pic", StringComparison.Ordinal) ? Ajuster(d.Value) : d.Value, RegexOptions.Singleline);
                if (juste == xml) continue;
                change = true;
                using var ecriture = partie.Open();
                ecriture.SetLength(0);
                ecriture.Write(Encoding.UTF8.GetBytes(juste));
            }
        return change ? flux.ToArray() : docx;

        string Ajuster(string image) => Regex.Replace(image, """\bcx="(\d+)" cy="(\d+)" """.TrimEnd(), m =>
        {
            var (l, h) = (long.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), long.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture));
            var t = tailles.Where(t => Math.Abs(t.L - l) < Pixel && Math.Abs(t.H - h) < Pixel).OrderBy(t => Math.Abs(t.L - l) + Math.Abs(t.H - h)).FirstOrDefault();
            return t.L == 0 || Math.Abs(t.L - l) < VingtiemeDePoint && Math.Abs(t.H - h) < VingtiemeDePoint ? m.Value : $"cx=\"{t.L}\" cy=\"{t.H}\"";
        });
    }

    private static long Attribut(string balise, string nom)
        => Regex.Match(balise, $@"\b{nom}\s*=\s*[""']?(\d+)", RegexOptions.IgnoreCase) is { Success: true } m ? long.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) : 0;

    /// <summary>Les pages HTML de l'archive web que la V3 écrit (MoteurModelesHtml.Mhtml) : la maquette et son en-tête, en base 64.</summary>
    private static IEnumerable<string> PagesHtml(byte[] mhtml)
    {
        foreach (Match m in Regex.Matches(Encoding.Latin1.GetString(mhtml), @"^Content-Type: text/html.*?\r?\n\r?\n([A-Za-z0-9+/=\r\n]+)", RegexOptions.Multiline | RegexOptions.Singleline))
        {
            var octets = new byte[m.Groups[1].Length];
            if (Convert.TryFromBase64String(m.Groups[1].Value, octets, out var n)) yield return Encoding.Latin1.GetString(octets, 0, n);
        }
    }

    private static async Task<byte[]> ConvertirAsync(byte[] contenu, string extension, string format)
    {
        if (!OperatingSystem.IsWindows() || Type.GetTypeFromProgID("Word.Application") is not { } word) throw new InvalidDataException(SansWord);
        var dossier = Path.Combine(Path.GetTempPath(), "RigV3", "Apercus", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dossier);
        var source = Path.Combine(dossier, "document" + extension);
        var sortie = Path.Combine(dossier, "sortie" + format);
        try
        {
            await File.WriteAllBytesAsync(source, contenu);
            if (!await UneALaFois.WaitAsync(Delai)) throw new InvalidDataException("Word est occupé par un autre aperçu : réessayez dans un instant.");
            var fin = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            // Word est un serveur COM a appartement unique : il est pilote depuis un fil STA a lui.
            var fil = new Thread(() =>
            {
                try { Exporter(word, source, sortie); fin.SetResult(); }
                catch (Exception e) { fin.SetException(e); }
                finally { UneALaFois.Release(); }
            }) { IsBackground = true, Name = "RigV3 aperçu Word" };
            fil.SetApartmentState(ApartmentState.STA);
            fil.Start();
            try
            {
                await fin.Task.WaitAsync(Delai);
                return await File.ReadAllBytesAsync(sortie);
            }
            catch (TimeoutException)
            {
                throw new InvalidDataException($"Word n'a pas converti le document en {Delai.TotalSeconds:0} secondes : « Ouvrir » le montre dans Word.");
            }
            catch (Exception e) when (e is COMException or RuntimeBinderException or InvalidCastException or IOException or UnauthorizedAccessException)
            {
                throw new InvalidDataException($"Word n'a pas converti le document ({e.Message.Trim()}) : « Ouvrir » le montre dans Word.");
            }
        }
        finally
        {
            // Un Word abandonne apres le delai tient encore le fichier : le dossier reste alors dans le dossier temporaire.
            try { Directory.Delete(dossier, recursive: true); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }

    internal static object Creer(Type type)
    {
        dynamic word = Activator.CreateInstance(type) ?? throw new InvalidDataException(SansWord);
        // Une instance lancee par l'automation est invisible ; une fenetre Word de l'agent ne se ferme jamais d'ici.
        if ((bool)word.Visible || (int)word.Documents.Count != 0)
        {
            Marshal.FinalReleaseComObject(word);
            throw new InvalidDataException("Aucune instance Word dédiée disponible.");
        }
        return word;
    }

    /// <summary><paramref name="affiche"/> : le document a sa fenetre, dans un Word qui reste invisible ; sans elle, les zones de texte d'un en-tete HTML ne se lisent pas.</summary>
    internal static object Ouvrir(object instance, string source, bool affiche = false)
    {
        dynamic word = instance;
        word.AutomationSecurity = 3; // msoAutomationSecurityForceDisable avant chaque ouverture
        word.DisplayAlerts = 0;
        bool liens = word.Options.UpdateLinksAtOpen;
        try
        {
            word.Options.UpdateLinksAtOpen = false;
            return word.Documents.Open(source, false, true, false, Visible: affiche);
        }
        finally { word.Options.UpdateLinksAtOpen = liens; }
    }

    private static void Exporter(Type type, string source, string sortie)
    {
        dynamic word = Creer(type);
        try
        {
            dynamic document = Ouvrir((object)word, source);
            try
            {
                if (Path.GetExtension(sortie) == ".docx")
                {
                    // fix-ok: Word invisible ne donne accès à aucun des quatre cadres
                    // d'adresse. ConversionCourrier les traite sur le DOCX obtenu.
                    // AmiOffice2010/Word.cs:621-628 : DOCX en compatibilité Word 2010.
                    document.SaveAs2(sortie, 12, AddToRecentFiles: false, EmbedTrueTypeFonts: false, CompatibilityMode: 14);
                }
                else document.ExportAsFixedFormat(sortie, 17); // wdExportFormatPDF
            }
            finally
            {
                document.Close(0);
                Marshal.FinalReleaseComObject(document);
            }
        }
        finally
        {
            word.Quit(0);
            Marshal.FinalReleaseComObject(word);
        }
    }

}
