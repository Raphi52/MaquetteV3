using System.Net.Http;
using RigV3.Contrats.EcransGeneres;

namespace RigV3Desktop.Pont;

public static partial class EcranGenere
{
    [JSInvokable("EcranGenere.PieceLrar")]
    public static Task<DocumentFiche> PieceLrar(string id, string nature)
        => PieceLrarAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, id, nature);

    public static async Task<DocumentFiche> PieceLrarAsync(ClientServeur? serveur, string? greffe, string id, string nature)
    {
        const string pdf = "application/pdf";
        if (serveur is null || string.IsNullOrWhiteSpace(greffe))
            return new(pdf, [], "Aucun greffe connecté.");
        try
        {
            var piece = await serveur.LireAsync<DocumentEdition>(RoutesEcransGeneres.PieceLrarPour(greffe, id, nature));
            return piece.Type == pdf && piece.Contenu is { Length: > 0 } contenu
                ? new(pdf, [contenu]) : new(pdf, [], "Le PDF du pli est indisponible.");
        }
        catch (Exception e) when (e is ErreurServeur or HttpRequestException or TaskCanceledException)
        {
            return new(pdf, [], Motif(e, serveur, greffe));
        }
    }
}
