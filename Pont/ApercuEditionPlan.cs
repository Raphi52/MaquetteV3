using System.Collections.Concurrent;
using System.IO;
using System.Net.Http;   // HttpRequestException : un projet WPF n'importe pas System.Net.Http d'office.
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Microsoft.CSharp.RuntimeBinder;
using RigV3.Contrats.EcransGeneres;

namespace RigV3Desktop.Pont;

// L'APERCU DU VRAI DOCUMENT D'UNE EDITION, en page entiere (plan-5f5dda2c lot 5 ; /draft conv-2693, Raphael Vilain : « quand on clique
// sur un document ça met son aperçu complet »). La vue Enveloppes (web/src/plan/enveloppes/Apercu.tsx) montre A L'ECRAN le document
// produit de la ligne lue -- LigneEdition.IdEdition, la demande d'edition DMNED_ID_DMNED de la file -- sans rien ouvrir sur le poste.
// Le serveur le lit comme RIG v2 l'affiche (RoutesEcransGeneres.DocumentEdition, EditionsV2.DocumentAsync : DMNED_NUM_DOCUMENT_EDITION
// -> GED_RIG). Un PDF ou une image part tel quel ; un document Word (.doc, .docx, .rtf : la plupart des courriers que RIG v2 produit,
// et que RigAffichageDoc ouvre dans Word) est converti en PDF par le Word du poste, sans fenetre ; sinon un MOTIF dit pourquoi rien ne
// se montre (pas encore produit, pas dans la GED, Word absent). Le bouton « Ouvrir » reste EcranGenere.OuvrirEdition
// (EcranGenereEditions.cs) : le document dans son logiciel.
// Mesure sur la copie de RIG_DEV (18/12/2026, affaire 2022B00004) : ses editions en phase P ont leur document -- des .doc OLE (lettre
// d'envoi, certificat de depot, courrier de cloture) et la facture en PDF ; celles en phase C n'en ont pas (« pas encore produit »).
public static partial class EcranGenere
{
    /// <summary>Le motif sans serveur ou sans greffe : les lignes sont celles de la demonstration, aucune n'a de document.</summary>
    internal const string ApercuSansBase = "RIG n'est pas branché sur la base d'un greffe : aucun document produit à montrer.";

    /// <summary>L'apercu en pages du document produit de l'edition <paramref name="idEdition"/> (<see cref="DocumentFiche"/>) : un PDF
    /// (le fichier entier, que la visionneuse pagine) ou une image ; Pages vide, Motif dit pourquoi.</summary>
    [JSInvokable("EcranGenere.ApercuEdition")]
    public static Task<DocumentFiche> ApercuEdition(int idEdition)
        => ApercuEditionAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, idEdition, ConversionWord.EnPdfAsync);

    /// <summary>Le document lu sur <paramref name="serveur"/> ; un document Word passe par <paramref name="convertir"/> (Word du poste).</summary>
    public static async Task<DocumentFiche> ApercuEditionAsync(ClientServeur? serveur, string? greffe, int idEdition, ConvertirEnPdf convertir,
                                                               CancellationToken ct = default)
    {
        if (serveur is null || string.IsNullOrWhiteSpace(greffe)) return SansApercu(ApercuSansBase);
        DocumentEdition document;
        try { document = await serveur.LireAsync<DocumentEdition>(RoutesEcransGeneres.DocumentEditionPour(greffe, idEdition), ct); }
        catch (ErreurServeur e) { return SansApercu(MotifDuRefus(e) ?? $"Le serveur de RIG n'a pas rendu le document ({e.CodeHttp})."); }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            return SansApercu($"Le serveur de RIG ne répond pas ({serveur.Adresse}) : le document ne se montre pas.");
        }
        if (document.Contenu is not { Length: > 0 } contenu) return SansApercu(document.Motif ?? "Le document est vide.");
        if (document.Type is { } type) return new DocumentFiche(type, [contenu]);
        if (ConversionWord.Extension(document.Nom, contenu) is not { } extension)
            return SansApercu($"« {document.Nom} » n'a pas d'aperçu : seuls un PDF, une image ou un document Word se montrent ici. « Ouvrir » le confie à son logiciel.");
        try { return new DocumentFiche("application/pdf", [await convertir(contenu, extension, ct)]); }
        catch (ErreurApercu e) { return SansApercu(e.Message); }
    }

    private static DocumentFiche SansApercu(string motif) => new("", [], motif);
}

/// <summary>Convertit un document Word (<paramref name="contenu"/>, de format <paramref name="extension"/> : « .doc », « .rtf »...) en
/// PDF ; un refus leve <see cref="ErreurApercu"/>, dont le message se montre a la place du document.</summary>
public delegate Task<byte[]> ConvertirEnPdf(byte[] contenu, string extension, CancellationToken ct);

/// <summary>Ce qui empeche un apercu : son message est le motif montre a la place du document.</summary>
public sealed class ErreurApercu(string message) : Exception(message);

/// <summary>
/// Un document Word converti en PDF par le Word installe sur le poste (Word.Application, comme RIG v2 ouvre Word), sans fenetre ni
/// boite de dialogue : le fichier est ecrit dans un dossier temporaire, ouvert en lecture seule, exporte en PDF (ExportAsFixedFormat),
/// puis Word est quitte -- seulement l'instance que la conversion a lancee, jamais une fenetre Word de l'agent -- et le dossier efface.
/// Une conversion a la fois ; un document deja converti (memes octets) ne repasse pas par Word pendant la session.
/// </summary>
public static class ConversionWord
{
    /// <summary>Au-dela, la conversion est abandonnee (Word bloque sur un document) : le motif le dit.</summary>
    private static readonly TimeSpan Delai = TimeSpan.FromSeconds(90);

    internal const string SansWord = "Word n'est pas installé sur ce poste : ce document Word ne peut pas se montrer ici.";

    private static readonly string[] FormatsWord = [".doc", ".docx", ".dot", ".dotx", ".rtf"];
    private static readonly byte[] Ole = [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1];
    private static readonly SemaphoreSlim UneALaFois = new(1, 1);
    private static readonly ConcurrentDictionary<string, Lazy<Task<byte[]>>> Converties = new(StringComparer.Ordinal);
    /// <summary>Les documents convertis gardes pendant la session ; au-dela, la reserve repart de zero.</summary>
    private const int Reserve = 40;

    /// <summary>Le format Word du document : l'extension de son nom, a defaut ses premiers octets (un .doc OLE, un RTF) ; null pour un
    /// document que Word n'ouvre pas.</summary>
    public static string? Extension(string nom, byte[] contenu)
    {
        var extension = Path.GetExtension(nom ?? "").ToLowerInvariant();
        if (FormatsWord.Contains(extension, StringComparer.Ordinal)) return extension;
        if (contenu.AsSpan().StartsWith(Ole)) return ".doc";
        if (contenu.AsSpan().StartsWith("{\\rtf"u8)) return ".rtf";
        return null;
    }

    /// <summary>Le PDF du document ; leve <see cref="ErreurApercu"/> sans Word, sur un document que Word refuse, ou apres
    /// <see cref="Delai"/>.</summary>
    public static Task<byte[]> EnPdfAsync(byte[] contenu, string extension, CancellationToken ct)
    {
        if (Converties.Count >= Reserve) Converties.Clear();
        var cle = Convert.ToHexString(SHA256.HashData(contenu)) + extension;
        var tache = Converties.GetOrAdd(cle, _ => new Lazy<Task<byte[]>>(() => ConvertirAsync(contenu, extension))).Value;
        // Un echec n'est pas garde : le prochain clic reessaie.
        _ = tache.ContinueWith(t => Converties.TryRemove(cle, out _), CancellationToken.None,
                               TaskContinuationOptions.NotOnRanToCompletion, TaskScheduler.Default);
        return tache.WaitAsync(ct);
    }

    private static async Task<byte[]> ConvertirAsync(byte[] contenu, string extension)
    {
        if (Type.GetTypeFromProgID("Word.Application") is not { } word) throw new ErreurApercu(SansWord);
        var dossier = Path.Combine(Path.GetTempPath(), "RigV3", "Apercus", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dossier);
        var source = Path.Combine(dossier, "document" + extension);
        var pdf = Path.Combine(dossier, "document.pdf");
        try
        {
            await File.WriteAllBytesAsync(source, contenu);
            if (!await UneALaFois.WaitAsync(Delai)) throw new ErreurApercu("Word est occupé par un autre aperçu : réessayez dans un instant.");
            var fin = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            // Word est un serveur COM a appartement unique : il est pilote depuis un fil STA a lui.
            var fil = new Thread(() =>
            {
                try { Exporter(word, source, pdf); fin.SetResult(); }
                catch (Exception e) { fin.SetException(e); }
                finally { UneALaFois.Release(); }
            }) { IsBackground = true, Name = "RigV3 aperçu Word" };
            fil.SetApartmentState(ApartmentState.STA);
            fil.Start();
            try
            {
                await fin.Task.WaitAsync(Delai);
                return await File.ReadAllBytesAsync(pdf);
            }
            catch (TimeoutException)
            {
                throw new ErreurApercu($"Word n'a pas converti le document en {Delai.TotalSeconds:0} secondes : « Ouvrir » le montre dans Word.");
            }
            catch (Exception e) when (e is COMException or RuntimeBinderException or InvalidCastException or IOException or UnauthorizedAccessException)
            {
                throw new ErreurApercu($"Word n'a pas converti le document ({e.Message.Trim()}) : « Ouvrir » le montre dans Word.");
            }
        }
        finally
        {
            // Un Word abandonne apres le delai tient encore le fichier : le dossier reste alors dans le dossier temporaire.
            try { Directory.Delete(dossier, recursive: true); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }

    /// <summary>Ouvre <paramref name="source"/> en lecture seule dans un Word sans fenetre et l'exporte en PDF dans <paramref name="pdf"/>.</summary>
    private static void Exporter(Type type, string source, string pdf)
    {
        dynamic word = Activator.CreateInstance(type) ?? throw new ErreurApercu(SansWord);
        // Une instance lancee par l'automation est invisible ; une fenetre Word de l'agent ne se ferme jamais d'ici.
        bool lancee = !(bool)word.Visible;
        var alertes = word.DisplayAlerts;
        dynamic? document = null;
        try
        {
            word.DisplayAlerts = 0;                                          // wdAlertsNone : aucune boite de dialogue
            document = word.Documents.Open(source, false, true, false);      // FileName, ConfirmConversions, ReadOnly, AddToRecentFiles
            document.ExportAsFixedFormat(pdf, 17);                           // wdExportFormatPDF
        }
        finally
        {
            if (document is not null)
            {
                document.Close(0);                                           // wdDoNotSaveChanges
                Marshal.FinalReleaseComObject(document);
            }
            if (lancee && (int)word.Documents.Count == 0) word.Quit();
            else word.DisplayAlerts = alertes;
            Marshal.FinalReleaseComObject(word);
        }
    }
}
