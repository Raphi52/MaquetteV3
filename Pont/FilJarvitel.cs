using RigV3.Contrats.Socle;

namespace RigV3Desktop.Pont;

/// <summary>Le compte et le greffe ne viennent jamais du JavaScript. Le serveur contrôle les deux.</summary>
public static class FilJarvitel
{
    [JSInvokable("FilJarvitel.MesEchanges")]
    public static Task<EchangeJarvitel[]> MesEchanges()
    {
        var (client, greffe) = Session();
        return client.LireAsync<EchangeJarvitel[]>(RoutesJarvitel.Pour(greffe));
    }

    [JSInvokable("FilJarvitel.Completer")]
    public static Task<EchangeJarvitel> Completer(string suivi, int revision, string texte)
    {
        var (client, greffe) = Session();
        if (suivi is not { Length: 9 } || suivi[4] != '-' || !suivi.All(c => char.IsAsciiLetterOrDigit(c) || c == '-'))
            throw new ArgumentException("Suivi invalide.");
        return client.EnvoyerAsync<ComplementJarvitel, EchangeJarvitel>(
            RoutesJarvitel.Pour(greffe, suivi), new(revision, texte));
    }

    private static (ClientServeur, string) Session()
    {
        var client = ClientServeur.Actif;
        if (!EcranSignalement.PiloteLocal(client)) throw new InvalidOperationException("Jarvitel indisponible.");
        return (client!, SessionAgent.CodeGreffe!);
    }
}
