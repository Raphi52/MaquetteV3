using System.Collections.Concurrent;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net.Http;   // HttpRequestException : un projet WPF n'importe pas System.Net.Http d'office.
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Microsoft.CSharp.RuntimeBinder;
using RigV3.Contrats.EcransGeneres;

namespace RigV3Desktop.Pont;

// L'APERCU DU VRAI DOCUMENT D'UNE EDITION, en page entiere (plan-5f5dda2c lot 5 ; /draft conv-2693, Raphael Vilain : « quand on clique
// sur un document ça met son aperçu complet »). La vue Enveloppes (web/src/plan/enveloppes/Apercu.tsx) montre A L'ECRAN le document
// produit de la ligne lue -- LigneEdition.IdEdition, la demande d'edition DMNED_ID_DMNED de la file -- sans rien ouvrir sur le poste.
// Le serveur le lit comme RIG v2 l'affiche (RoutesEcransGeneres.DocumentEdition, EditionsV2.DocumentAsync : DMNED_NUM_DOCUMENT_EDITION
// -> GED_RIG). Un PDF ou une image part tel quel ; un document Word (.doc, .docx, .rtf : la plupart des courriers que RIG v2 produit,
// et que RigAffichageDoc ouvre dans Word) est converti en PDF par le Word du poste, sans fenetre ; sinon un MOTIF dit pourquoi rien ne
// se montre (pas encore produit, pas dans la GED, Word absent).
// Le bouton « Ouvrir » de la page entiere (plan-5f5dda2c lot 7, decision du chef conv-2693 : la page montre deja le document, « Ouvrir »
// l'ouvre dans son logiciel Windows quel que soit son type, comme RIG v2) : EcranGenere.OuvrirDansSonLogiciel ecrit le document sur le
// poste et le confie au logiciel que Windows associe a son extension -- un PDF au lecteur PDF du poste, un .doc a Word -- et dit lequel.
// EcranGenere.OuvrirEdition (EcranGenereEditions.cs, celui du DCA) montre un PDF a l'ecran au lieu de l'ouvrir : la vue ne s'en sert plus.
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
        var document = await LireDocumentAsync(serveur, greffe, idEdition, "le document ne se montre pas", ct);
        if (document.Contenu is not { Length: > 0 } contenu) return SansApercu(document.Motif ?? "Le document est vide.");
        if (document.Type is { } type) return new DocumentFiche(type, [contenu]);
        if (ConversionWord.Extension(document.Nom, contenu) is not { } extension)
            return SansApercu($"« {document.Nom} » n'a pas d'aperçu : seuls un PDF, une image ou un document Word se montrent ici. « Ouvrir » le confie à son logiciel.");
        try { return new DocumentFiche("application/pdf", [await convertir(contenu, extension, ct)]); }
        catch (ErreurApercu e) { return SansApercu(e.Message); }
    }

    private static DocumentFiche SansApercu(string motif) => new("", [], motif);

    /// <summary>Le motif de « Ouvrir » sans serveur ou sans greffe (la demonstration).</summary>
    internal const string OuvrirSansBase = "RIG n'est pas branché sur la base d'un greffe : aucun document à ouvrir.";

    /// <summary>Ou « Ouvrir » ecrit le document : le dossier temporaire de l'agent, celui d'EcranGenere.OuvrirEdition.</summary>
    private static string DossierOuverts => Path.Combine(Path.GetTempPath(), "RigV3", "Editions");

    /// <summary>« Ouvrir » : le document produit de l'edition <paramref name="idEdition"/> ouvert dans le logiciel que Windows associe a
    /// son type (<see cref="OuvertureEdition"/>).</summary>
    [JSInvokable("EcranGenere.OuvrirDansSonLogiciel")]
    public static Task<OuvertureEdition> OuvrirDansSonLogiciel(int idEdition)
        => OuvrirDansSonLogicielAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, idEdition, LogicielWindows.Ouvrir, DossierOuverts);

    /// <summary>Le document lu sur <paramref name="serveur"/>, ecrit dans <paramref name="dossier"/> sous l'extension de son contenu, puis
    /// confie a <paramref name="ouvrir"/>.</summary>
    public static async Task<OuvertureEdition> OuvrirDansSonLogicielAsync(ClientServeur? serveur, string? greffe, int idEdition, OuvrirFichier ouvrir,
                                                                           string dossier, CancellationToken ct = default)
    {
        if (serveur is null || string.IsNullOrWhiteSpace(greffe)) return new OuvertureEdition(null, OuvrirSansBase);
        var document = await LireDocumentAsync(serveur, greffe, idEdition, "le document ne s'ouvre pas", ct);
        if (document.Contenu is not { Length: > 0 } contenu) return new OuvertureEdition(null, document.Motif ?? "Le document est vide.");
        if (NomSurLePoste(document, idEdition, contenu) is not { } nom)
            return new OuvertureEdition(null, $"« {document.Nom} » n'a pas de type connu : Windows ne sait pas quel logiciel l'ouvre.");
        var chemin = Path.Combine(dossier, nom);
        try
        {
            Directory.CreateDirectory(dossier);
            // Deja ecrit tel quel (un second clic) : il n'est pas reecrit -- le logiciel qui l'a ouvert le verrouille souvent.
            if (!File.Exists(chemin) || !(await File.ReadAllBytesAsync(chemin, ct)).AsSpan().SequenceEqual(contenu))
                await File.WriteAllBytesAsync(chemin, contenu, ct);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return new OuvertureEdition(null, $"« {nom} » ne s'écrit pas sur le poste ({e.Message.Trim()}) : s'il est déjà ouvert, fermez-le puis réessayez.");
        }
        try
        {
            var logiciel = ouvrir(chemin);
            return new OuvertureEdition(logiciel, $"« {document.Nom} » est ouvert dans {logiciel}.");
        }
        catch (ErreurApercu e) { return new OuvertureEdition(null, e.Message); }
    }

    private static readonly Dictionary<string, string[]> ExtensionsDuType = new(StringComparer.OrdinalIgnoreCase)
    {
        ["application/pdf"] = [".pdf"], ["image/png"] = [".png"], ["image/jpeg"] = [".jpg", ".jpeg"], ["image/gif"] = [".gif"],
        ["image/bmp"] = [".bmp"], ["image/tiff"] = [".tif", ".tiff"],
    };

    /// <summary>Le nom du fichier ecrit sur le poste : « &lt;id&gt;-&lt;nom dans la GED&gt; », sous l'extension de son CONTENU -- c'est
    /// elle qui choisit le logiciel : celle du type lu par le serveur, sinon celle du nom, sinon celle d'un Word reconnu a ses octets ;
    /// null quand aucune ne se deduit.</summary>
    internal static string? NomSurLePoste(DocumentEdition document, int idEdition, byte[] contenu)
    {
        var interdits = Path.GetInvalidFileNameChars();
        var nom = string.Concat(Path.GetFileName(document.Nom ?? "").Select(c => interdits.Contains(c) ? '_' : c));
        var extension = Path.GetExtension(nom).ToLowerInvariant();
        if (document.Type is { } type && ExtensionsDuType.TryGetValue(type, out var siennes))
        {
            if (!siennes.Contains(extension, StringComparer.Ordinal)) extension = siennes[0];
        }
        else if (extension.Length == 0) extension = ConversionWord.Extension(nom, contenu) ?? "";
        if (extension.Length == 0) return null;
        var radical = Path.GetFileNameWithoutExtension(nom);
        return $"{idEdition}-{(radical.Length > 0 ? radical : "edition")}{extension}";
    }

    /// <summary>Le document produit de l'edition, lu sur le serveur (EditionsV2.DocumentAsync) ; un refus ou un silence du serveur rend un
    /// document sans contenu, avec son motif (<paramref name="effet"/> dit ce que le silence empeche).</summary>
    private static async Task<DocumentEdition> LireDocumentAsync(ClientServeur serveur, string greffe, int idEdition, string effet, CancellationToken ct)
    {
        // Une minute REDA que RIG v2 n'a pas produite : le serveur envoie de quoi l'assembler, le Word du poste en fait le .doc
        // (Pont\AssemblageMinuteReda.cs ; lot 4 du plan-e9308773).
        try { return await AssemblageMinuteReda.DocumentAssembleAsync(await serveur.LireAsync<DocumentEdition>(RoutesEcransGeneres.DocumentEditionPour(greffe, idEdition), ct), ct); }
        catch (ErreurServeur e) { return new DocumentEdition("", null, null, MotifDuRefus(e) ?? $"Le serveur de RIG n'a pas rendu le document ({e.CodeHttp})."); }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            return new DocumentEdition("", null, null, $"Le serveur de RIG ne répond pas ({serveur.Adresse}) : {effet}.");
        }
    }
}

/// <summary>Ce que « Ouvrir » a fait du document produit d'une edition : <paramref name="Logiciel"/>, le logiciel de Windows qui l'a recu
/// (« Word », le lecteur PDF du poste) ; null quand rien ne s'est ouvert. <paramref name="Message"/> le dit a l'agent, ou dit pourquoi.</summary>
public sealed record OuvertureEdition(string? Logiciel, string Message);

/// <summary>Ouvre le fichier <paramref name="chemin"/> du poste dans un logiciel et rend le nom de celui-ci ; un refus leve
/// <see cref="ErreurApercu"/>, dont le message dit pourquoi rien ne s'est ouvert.</summary>
public delegate string OuvrirFichier(string chemin);

/// <summary>Le logiciel que Windows associe a un fichier, comme un double-clic dans l'Explorateur : son nom, et l'ouverture.</summary>
public static class LogicielWindows
{
    private const int AssocfNoTruncate = 0x20, AssocfInitIgnoreUnknown = 0x400, AssocstrFriendlyAppName = 4;

    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
    private static extern int AssocQueryString(int flags, int quoi, string association, string? verbe, StringBuilder? sortie, ref uint taille);

    /// <summary>Le nom du logiciel qui ouvre les fichiers <paramref name="extension"/> (« .pdf ») sur ce poste -- « Word », « Adobe
    /// Acrobat », un navigateur ; null quand Windows ne leur en associe aucun.</summary>
    public static string? Nom(string extension)
    {
        uint taille = 0;
        if (AssocQueryString(AssocfInitIgnoreUnknown | AssocfNoTruncate, AssocstrFriendlyAppName, extension, null, null, ref taille) is not (0 or 1)
            || taille == 0)
            return null;
        var sortie = new StringBuilder((int)taille);
        if (AssocQueryString(AssocfInitIgnoreUnknown | AssocfNoTruncate, AssocstrFriendlyAppName, extension, null, sortie, ref taille) != 0) return null;
        return sortie.ToString().Trim() is { Length: > 0 } nom ? nom : null;
    }

    /// <summary>Ouvre <paramref name="chemin"/> dans son logiciel (le verbe par defaut de Windows) et rend le nom de celui-ci.</summary>
    public static string Ouvrir(string chemin)
    {
        var extension = Path.GetExtension(chemin);
        var logiciel = Nom(extension)
            ?? throw new ErreurApercu($"Aucun logiciel de ce poste n'ouvre les fichiers {extension} : le document n'est pas ouvert.");
        try { using var _ = Process.Start(new ProcessStartInfo(chemin) { UseShellExecute = true }); }
        catch (Win32Exception e) { throw new ErreurApercu($"Windows n'a pas ouvert le document dans {logiciel} ({e.Message.Trim()})."); }
        return logiciel;
    }
}

/// <summary>Convertit un document Word (<paramref name="contenu"/>, de format <paramref name="extension"/> : « .doc », « .rtf »...) en
/// PDF ; un refus leve <see cref="ErreurApercu"/>, dont le message se montre a la place du document.</summary>
public delegate Task<byte[]> ConvertirEnPdf(byte[] contenu, string extension, CancellationToken ct);

/// <summary>Ce qui empeche un apercu ou une ouverture : son message est le motif montre a l'agent.</summary>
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
