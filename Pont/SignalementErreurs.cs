using System.Net.Http;
using RigV3.Contrats.Socle;

namespace RigV3Desktop.Pont;

/// <summary>
/// L'envoi des erreurs de l'ecran au journal technique du serveur (SOC-017 T03) : <see cref="SignalerAsync"/>, appele par
/// le repartiteur du pont quand une methode echoue, rend l'identifiant de suivi a montrer a l'agent ; le signalement d'un
/// defaut (Pont/EcranSignalement.cs) reprend le dernier.
///
/// Sorti de Pont/EcranSupervision.cs le 03/12/2026 (conv-2336) : l'ecran « Supervision », que seule la recherche ouvrait,
/// est retire avec les ecrans hors du menu ; cet envoi, lui, sert a toute l'application.
/// </summary>
public static class SignalementErreurs
{
    /// <summary>
    /// SOC-017 T03 : une erreur non prevue de l'ecran (une methode du pont qui leve) part au journal technique ; rend ce
    /// que l'agent doit voir (l'identifiant de suivi). Sans serveur, ou s'il ne repond pas, null : l'erreur reste dans
    /// la sortie de debogage du poste, comme avant. Ne leve jamais : signaler une erreur ne doit pas en creer une autre.
    /// Si l'erreur vient du serveur (500 avec un identifiant), elle rejoint le MEME parcours.
    /// </summary>
    public static async Task<SuiviErreur?> SignalerAsync(ClientServeur? serveur, string programme, Exception cause, string? greffe)
    {
        if (serveur is null) return null;
        try
        {
            using var delai = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            var suivi = await serveur.EnvoyerAsync<ErreurEcran, SuiviErreur>(RoutesSupervision.ErreursEcran,
                new ErreurEcran(programme, cause.Message, cause.GetType().FullName, cause.ToString(), greffe,
                    (cause as ErreurServeur)?.Suivi, Environment.MachineName), delai.Token);
            DerniereErreur = suivi;
            return suivi;
        }
        catch (Exception e) when (e is ErreurServeur or HttpRequestException or TaskCanceledException or OperationCanceledException)
        {
            System.Diagnostics.Debug.WriteLine($"[supervision] erreur de l'ecran non transmise ({programme}) : {e.Message}");
            return null;
        }
    }

    /// <summary>
    /// <see cref="SignalerAsync"/> pour le repartiteur du pont (Pont/Repartiteur.cs) : le serveur et le greffe de la
    /// session. Une adresse RIGV3_SERVEUR illisible n'est pas une seconde panne : l'erreur d'origine la dit deja.
    /// </summary>
    public static Task<SuiviErreur?> SignalerDepuisLePontAsync(string programme, Exception cause)
    {
        ClientServeur? serveur;
        try { serveur = ClientServeur.Actif; }
        catch (InvalidOperationException) { return Task.FromResult<SuiviErreur?>(null); }
        return SignalerAsync(serveur, programme, cause, SessionAgent.CodeGreffe);
    }

    /// <summary>
    /// La derniere erreur montree a l'agent dans cette session (son identifiant de suivi), posee par <see cref="SignalerAsync"/> :
    /// le signalement d'un defaut l'emporte sans saisie (SOC-022 CA06, Pont/EcranSignalement.cs). Null tant qu'aucune.
    /// </summary>
    public static SuiviErreur? DerniereErreur { get; private set; }
}
