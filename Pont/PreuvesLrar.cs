using System.Net.Http;
using RigV3.Contrats.EcransGeneres;

namespace RigV3Desktop.Pont;

public static partial class EcranGenere
{
    [JSInvokable("EcranGenere.PieceLrar")]
    public static Task<DocumentFiche> PieceLrar(string id, string nature)
        => PieceLrarAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, id, nature);

    /// <summary>Le document recu au coffre-fort (PROC_DCOFFRE) de la demande <paramref name="demande"/>.</summary>
    [JSInvokable("EcranGenere.DocumentCoffre")]
    public static Task<DocumentFiche> DocumentCoffre(string demande)
        => PdfAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, g => RoutesEcransGeneres.DocumentCoffrePour(g, demande), "Le PDF du document est indisponible.");

    public static Task<DocumentFiche> PieceLrarAsync(ClientServeur? serveur, string? greffe, string id, string nature)
        => PdfAsync(serveur, greffe, g => RoutesEcransGeneres.PieceLrarPour(g, id, nature), "Le PDF du pli est indisponible.");

    private static async Task<DocumentFiche> PdfAsync(ClientServeur? serveur, string? greffe, Func<string, string> route, string indisponible)
    {
        const string pdf = "application/pdf";
        if (serveur is null || string.IsNullOrWhiteSpace(greffe))
            return new(pdf, [], "Aucun greffe connecté.");
        try
        {
            var piece = await serveur.LireAsync<DocumentEdition>(route(greffe));
            return piece.Type == pdf && piece.Contenu is { Length: > 0 } contenu
                ? new(pdf, [contenu]) : new(pdf, [], piece.Motif ?? indisponible);
        }
        catch (Exception e) when (e is ErreurServeur or HttpRequestException or TaskCanceledException)
        {
            return new(pdf, [], Motif(e, serveur, greffe));
        }
    }
}
