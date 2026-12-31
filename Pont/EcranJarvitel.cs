using System.Net.Http;
using System.Text.Json;
using RigV3.Contrats.Socle;

namespace RigV3Desktop.Pont;

public sealed record VueJarvitel(string Mode, string? Message, InterventionJarvitel[] Interventions);

/// <summary>Le compte d'exploitation ouvre la base commune, sans session dans un greffe.</summary>
public sealed class EcranJarvitel(FenetreInterop fenetre) : RacineWeb
{
    public static bool Demande => Environment.GetCommandLineArgs().Skip(1).Contains("--jarvitel");
    public override string Composant => nameof(EcranJarvitel);
    public override string[] Rappels => ["fenetre"];
    public override bool Bords => fenetre.Redimensionnable;
    public override void Ouvrir() => fenetre.AppliquerFond(Apparence.Theme, Apparence.FondUni);
    protected override void ActualiserApparence()
    {
        fenetre.AppliquerFond(Apparence.Theme, Apparence.FondUni);
        Changer();
    }
    public override IReadOnlyDictionary<string, object?> Proprietes() =>
        new Dictionary<string, object?>
        {
            ["theme"] = Apparence.Theme,
            ["fondUni"] = Apparence.FondUni,
            ["panneaux"] = Apparence.Panneaux,
            ["icones"] = Apparence.Icones,
            ["tailleTextes"] = Apparence.TailleTextes,
            ["limite"] = RoutesSupervision.PhraseAuPlus,
            // Le ciel du carnet (web/src/ecrans/carnet/scene.ts) ralentit au repos : chaque image traverse le reseau.
            ["distant"] = System.Windows.SystemParameters.IsRemoteSession,
        };

    public override Task Rappeler(string nom, JsonElement valeur)
    {
        // Les bandes de bord (Bords) tirent la fenetre ; agrandie entre-temps, ses bords ne se tirent plus.
        if (nom == "bord")
        {
            if (fenetre.Redimensionnable) fenetre.Redimensionner(Enum.Parse<BordFenetre>(valeur.GetString() ?? string.Empty));
            return Task.CompletedTask;
        }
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

    // Les demandes du chat Jarvitel (Pont/CarnetJarvitel.cs) : ce qui a ete demande, pourquoi, ce qui a change, et
    // les gestes d'Amitel. Pas de session serveur : le carnet est un fichier du poste, et les commits sont lus dans git.
    // Hors du fil de la fenetre : le carnet vit dans l'application ouverte (FenetreCarnet), et git (log, revert) y
    // figerait la fenetre principale -- la relecture repasse toutes les 30 s tant qu'une correction est en cours.
    [JSInvokable("EcranJarvitel.Demandes")]
    public static Task<VueCarnet> Demandes() => Task.Run(CarnetJarvitel.Lire);

    /// <summary>La capture jointe a une demande, reduite : elle habille sa planete et son panneau (conv-2629).</summary>
    [JSInvokable("EcranJarvitel.Capture")]
    public static Task<string?> Capture(string fil) => Task.Run(() => CarnetJarvitel.Capture(fil));

    [JSInvokable("EcranJarvitel.Accepter")]
    public static Task<VueCarnet> Accepter(ActionCarnet action) => Task.Run(() => CarnetJarvitel.Accepter(action));

    [JSInvokable("EcranJarvitel.Refuser")]
    public static Task<VueCarnet> Refuser(ActionCarnet action) => Task.Run(() => CarnetJarvitel.Refuser(action));

    [JSInvokable("EcranJarvitel.Annuler")]
    public static Task<VueCarnet> Annuler(ActionCarnet action) => Task.Run(() => CarnetJarvitel.Annuler(action));

    public static Task<VueJarvitel> LireAsync(ClientServeur? client) =>
        Appeler(client, c => c.LireAsync<InterventionJarvitel[]>(DecisionJarvitel.Route));

    public static Task<VueJarvitel> DeciderAsync(ClientServeur? client, DecisionJarvitel demande) =>
        Appeler(client, async c => [await c.EnvoyerAsync<DecisionJarvitel, InterventionJarvitel>(DecisionJarvitel.Route, demande)]);

    private static async Task<VueJarvitel> Appeler(ClientServeur? client, Func<ClientServeur, Task<InterventionJarvitel[]>> appel)
    {
        // Hors pilote (application normale, ouverte par la barre Jarvitel) : seul le carnet du chat est montre.
        if (client is null) return new("absent", null, []);
        if (!client.Adresse.IsLoopback) return new("erreur", "Pilote local indisponible.", []);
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
