using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net.Http;   // HttpRequestException : un projet WPF n'importe pas System.Net.Http d'office.
using RigV3.Contrats.EcransGeneres;

namespace RigV3Desktop.Pont;

/// <summary>Le document produit d'une edition, tel que l'ecran l'ouvre.</summary>
/// <param name="Mode">« pdf » : il s'affiche dans l'appli (<paramref name="Document"/>) ; « word » : il est ouvert par Windows dans son
/// logiciel (Word pour un .doc, comme RIG v2) ; « erreur » : il ne s'ouvre pas (pas encore produit, absent de la GED, sans serveur), avec
/// le motif.</param>
public sealed record VueDocumentEdition(string Mode, string? Message, DocumentFiche? Document);

/// <summary>
/// Le document d'une visionneuse : son type (« application/pdf », « image/png »...) et ses PAGES -- un PDF en a une, le fichier entier,
/// que la visionneuse PDF pagine elle-meme. Pages vide : <paramref name="Motif"/> dit pourquoi rien ne se montre. En JSON, chaque page est
/// en base64. Repris de Contrats/EcransGeneres/FicheEcran.cs (retire de main avec les visionneuses, 4beff5fb) : le document produit d'une
/// edition en est le seul lecteur (lot 5 du plan-0b5d53ce).
/// </summary>
public sealed record DocumentFiche(string Type, byte[][] Pages, string? Motif = null);

// LES EDITIONS D'UNE DEMANDE ET LEUR DOCUMENT (lot 5 du plan-0b5d53ce, 03/12/2026 ; decision du chef : « le lot 5 montre sur le DCA les
// editions de la demande (document, destinataire, file, etat) comme le tableau de RIG v2, et ouvre le document produit : PDF dans l'appli,
// .doc avec Word comme RIG v2 (Document.cs:559) »). Le serveur lit (RoutesEcransGeneres.EditionsDemande, .DocumentEdition) ; le pont
// ouvre : un PDF ou une image part a l'ecran, un autre format (le Word .doc du certificat, de la lettre d'envoi, des bordereaux) est
// ecrit dans le dossier temporaire de l'agent et ouvert par Windows, comme RigAffichageDoc ouvre le document par Word dans RIG v2.
public static partial class EcranGenere
{
    /// <summary>Les editions de la demande <paramref name="id"/> (une ligne de la liste d'une Saisie : la demande validee).</summary>
    [JSInvokable("EcranGenere.EditionsDemande")]
    public static async Task<EditionGeste[]> EditionsDemande(string id)
    {
        var serveur = ClientServeur.Actif;
        var greffe = SessionAgent.CodeGreffe;
        if (serveur is null || string.IsNullOrWhiteSpace(greffe) || !int.TryParse(id, out var demande)) return [];
        try { return await serveur.LireAsync<EditionGeste[]>(RoutesEcransGeneres.EditionsDemandePour(greffe, demande)); }
        catch (Exception e) when (e is ErreurServeur or HttpRequestException or TaskCanceledException) { return []; }
    }

    /// <summary>Ouvre le document produit de l'edition <paramref name="idEdition"/> (<see cref="VueDocumentEdition"/>).</summary>
    [JSInvokable("EcranGenere.OuvrirEdition")]
    public static Task<VueDocumentEdition> OuvrirEdition(int idEdition)
        => OuvrirEditionAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, idEdition, OuvrirParWindows);

    /// <summary>Le document lu sur <paramref name="serveur"/> ; un format qu'aucune visionneuse n'ouvre part a <paramref name="ouvrir"/>
    /// (le fichier ecrit sur le poste).</summary>
    public static Task<VueDocumentEdition> OuvrirEditionAsync(ClientServeur? serveur, string? greffe, int idEdition, Action<string> ouvrir)
        => OuvrirAsync(serveur, greffe, (s, g) => DocumentEditionAsync(s, g, idEdition), idEdition.ToString(CultureInfo.InvariantCulture), ouvrir);

    /// <summary>
    /// Le document de l'edition <paramref name="idEdition"/> tel que le poste le montre : celui du serveur, ou -- une minute REDA non produite,
    /// envoyee en paquet -- la minute que le Word du poste assemble (AssemblageMinuteReda.DocumentAssembleAsync), RENVOYEE au serveur qui la range
    /// dans la GED et la lie a l'edition, comme le service d'edition de RIG v2 (POST RoutesEcransGeneres.DocumentEdition, ProductionV3.RangerMinuteAsync ;
    /// lot 5 du plan-e7d4ca9f) : le prochain « Visualiser » la relit sans la refaire. Les deux entrees de « Visualiser » y passent (le tableau des
    /// editions et l'apercu, Pont\ApercuEditionPlan.cs). Un refus du serveur leve <see cref="ErreurServeur"/>, comme la lecture.
    /// </summary>
    internal static async Task<DocumentEdition> DocumentEditionAsync(ClientServeur serveur, string greffe, int idEdition, CancellationToken ct = default)
    {
        var route = RoutesEcransGeneres.DocumentEditionPour(greffe, idEdition);
        var lu = await serveur.LireAsync<DocumentEdition>(route, ct);
        var document = await AssemblageMinuteReda.DocumentAssembleAsync(lu, ct);
        if (lu.Type != PaquetMinuteReda.Type || document.Contenu is not { Length: > 0 }) return document;
        return await serveur.EnvoyerAsync<DocumentEdition, DocumentEdition>(route, document, ct);
    }

    /// <summary>Le fichier de la piece numerisee <paramref name="guid"/>, lu dans la GED de RIG V3 (lot 1 du plan-e7d4ca9f) ; ouvert comme
    /// le document d'une edition.</summary>
    public static Task<VueDocumentEdition> OuvrirPieceNumeriseeAsync(ClientServeur? serveur, string? greffe, Guid guid, Action<string> ouvrir)
        => OuvrirAsync(serveur, greffe, (s, g) => s.LireAsync<DocumentEdition>(RoutesEcransGeneres.DocumentNumeriseePour(g, guid)), guid.ToString("N"), ouvrir);

    private static async Task<VueDocumentEdition> OuvrirAsync(ClientServeur? serveur, string? greffe, Func<ClientServeur, string, Task<DocumentEdition>> lire,
                                                            string prefixe, Action<string> ouvrir)
    {
        if (serveur is null || string.IsNullOrWhiteSpace(greffe))
            return new VueDocumentEdition("erreur", "RIG n'est pas branché sur la base d'un greffe : aucun document à ouvrir.", null);
        DocumentEdition document;
        // Une minute REDA non produite arrive en paquet : le Word du poste l'assemble et le serveur la range (DocumentEditionAsync).
        try { document = await lire(serveur, greffe); }
        catch (ErreurServeur e) { return new VueDocumentEdition("erreur", MotifDuRefus(e) ?? Motif(e, serveur, greffe), null); }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException) { return new VueDocumentEdition("erreur", Motif(e, serveur, greffe), null); }
        if (document.Contenu is not { Length: > 0 } contenu) return new VueDocumentEdition("erreur", document.Motif ?? "Le document est vide.", null);
        if (document.Type is { } type) return new VueDocumentEdition("pdf", null, new DocumentFiche(type, [contenu]));
        var dossier = Path.Combine(Path.GetTempPath(), "RigV3", "Editions");
        Directory.CreateDirectory(dossier);
        var chemin = Path.Combine(dossier, $"{prefixe}-{Path.GetFileName(document.Nom)}");
        await File.WriteAllBytesAsync(chemin, contenu);
        ouvrir(chemin);
        return new VueDocumentEdition("word", $"« {document.Nom} » est ouvert dans son logiciel (Word pour un document .doc, comme RIG v2).", null);
    }

    /// <summary>Ouvre <paramref name="chemin"/> dans le logiciel que Windows lui associe (Word pour un .doc).</summary>
    internal static void OuvrirParWindows(string chemin) => Process.Start(new ProcessStartInfo(chemin) { UseShellExecute = true });
}
