using System.Net.Http;
using System.Text.Json;
using RigV3.Contrats.Socle;

namespace RigV3Desktop.Pont;

public sealed record VueJarvitel(string Mode, string? Message, InterventionJarvitel[] Interventions);

/// <summary>Le compte d'exploitation ouvre la base commune, sans session dans un greffe.</summary>
public sealed class EcranJarvitel(FenetreInterop fenetre) : RacineWeb
{
    private readonly string theme = AccueilEtat.Charger().Theme;
    public static bool Demande => Environment.GetCommandLineArgs().Skip(1).Contains("--jarvitel");
    public override string Composant => nameof(EcranJarvitel);
    public override string[] Rappels => ["fenetre"];
    public override bool Bords => fenetre.Redimensionnable;
    public override void Ouvrir() => fenetre.AppliquerFond(theme);
    public override IReadOnlyDictionary<string, object?> Proprietes() =>
        new Dictionary<string, object?> { ["theme"] = theme, ["limite"] = RoutesSupervision.PhraseAuPlus };

    public override Task Rappeler(string nom, JsonElement valeur)
    {
        if (nom != "fenetre") return base.Rappeler(nom, valeur);
        switch (valeur.GetString())
        {
            case "deplacer": fenetre.Deplacer(); break;
            case "reduire": fenetre.Reduire(); break;
            case "agrandir": fenetre.BasculerAgrandissement(); break;
            case "fermer": fenetre.Fermer(); break;
        }
        return Task.CompletedTask;
    }

    private static ClientServeur? Session() =>
        Demande && RoutesJarvitel.CompteDeTest(Environment.GetEnvironmentVariable(ClientServeur.VariableCompte)) &&
        !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(RoutesJarvitel.Variable))
            ? ClientServeur.Actif : null;

    [JSInvokable("EcranJarvitel.Lire")]
    public static Task<VueJarvitel> Lire() => LireAsync(Session());

    [JSInvokable("EcranJarvitel.Decider")]
    public static Task<VueJarvitel> Decider(DecisionJarvitel demande) => DeciderAsync(Session(), demande);

    public static Task<VueJarvitel> LireAsync(ClientServeur? client) =>
        Appeler(client, c => c.LireAsync<InterventionJarvitel[]>(DecisionJarvitel.Route));

    public static Task<VueJarvitel> DeciderAsync(ClientServeur? client, DecisionJarvitel demande) =>
        Appeler(client, async c => [await c.EnvoyerAsync<DecisionJarvitel, InterventionJarvitel>(DecisionJarvitel.Route, demande)]);

    private static async Task<VueJarvitel> Appeler(ClientServeur? client, Func<ClientServeur, Task<InterventionJarvitel[]>> appel)
    {
        if (client?.Adresse.IsLoopback != true) return new("erreur", "Pilote local indisponible.", []);
        try { return new("serveur", null, await appel(client)); }
        catch (ErreurServeur e) when (e.CodeHttp is 401 or 403)
        { return new("refus", "Accès réservé à l’exploitation Amitel.", []); }
        catch (ErreurServeur e) when (e.CodeHttp == 409)
        { return new("conflit", "Ce suivi a changé. Actualisez le carnet avant de décider.", []); }
        catch (ErreurServeur e) when (e.CodeHttp == 400)
        { return new("erreur", "Vérifiez votre texte et retirez toute information sensible.", []); }
        catch (Exception e) when (e is HttpRequestException or ErreurServeur or OperationCanceledException)
        { return new("erreur", "Réponse indisponible. Actualisez le carnet pour vérifier le dernier état.", []); }
    }
}
