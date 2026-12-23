using System.IO;
using System.Runtime.InteropServices;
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

    internal static Task<byte[]> FusionVersDocxAsync(byte[] fusion)
        => ConvertirAsync(fusion, ".mht", ".docx");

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
