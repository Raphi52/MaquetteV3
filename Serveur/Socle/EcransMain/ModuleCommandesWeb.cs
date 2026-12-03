using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Socle.Comptes;
using RigV3.Serveur.Socle.Courriels;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Identite;

namespace RigV3.Serveur.Socle.EcransMain;

/// <summary>
/// « Commandes web » (PROC_COMMANDES_WEB) : les routes des gestes « Mettre en attente » et « Valider » (EcritureCommandesWeb.cs), et
/// « Rejeter » (RejetCommandesWeb.cs). La
/// lecture reste RoutesCommandesWeb.Commandes (ModuleEcransMain), la recherche du débiteur RoutesRequisitions.Entreprises. Plan « RIG v3
/// complet, mesuré par le banc du parcours complet », lot 7, 28/11/2026.
/// </summary>
internal sealed class ModuleCommandesWeb : IModuleServeur
{
    /// <summary>L'automate des commandes web (AutomateCommandesWeb.cs) : sa passe périodique, et le service de « Lancer l'automate ».</summary>
    public void Inscrire(IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton<AutomateCommandesWeb>();
        services.AddHostedService(sp => sp.GetRequiredService<AutomateCommandesWeb>());
    }

    public void Brancher(IEndpointRouteBuilder routes)
    {
        GesteFaitMain.Publier(routes, RoutesTraitementCommandesWeb.MettreEnAttente, EcritureCommandesWeb.Ecran, nameof(EcritureCommandesWeb),
                              EcritureCommandesWeb.Gestes, EcritureCommandesWeb.JouerAsync);
        GesteFaitMain.Publier(routes, RoutesTraitementCommandesWeb.Valider, EcritureCommandesWeb.Ecran, nameof(EcritureCommandesWeb),
                              EcritureCommandesWeb.Gestes, EcritureCommandesWeb.ValiderAsync);
        // Rejeter (lot 1 du plan « Commandes web : parité complète avec NéoRIG à jour ») : le courriel à Infogreffe part APRÈS le rejet validé.
        GesteFaitMain.Publier(routes, RoutesTraitementCommandesWeb.Rejeter, EcritureCommandesWeb.Ecran, nameof(RejetCommandesWeb),
                              EcritureCommandesWeb.Gestes, RejetCommandesWeb.JouerAsync, RejetCommandesWeb.NotifierAsync);
        // Les documents de la validation (lot 2 du même plan) : les réglages d'envoi lus, et « Garder par défaut » (EnvoisCommandesWeb.cs).
        routes.MapGet(RoutesEnvoisCommandesWeb.Reglages, (string greffe, CatalogueGreffes c, OptionsCourriels courriels, CancellationToken ct)
            => ModuleEcransMain.SurLaBase(c, greffe, ct, async cn => Results.Ok(await EnvoisCommandesWeb.LireAsync(cn, courriels.Production, ct))))
            .RequireAuthorization(PolitiquesSocle.AgentAdmis);
        GesteFaitMain.Publier(routes, RoutesEnvoisCommandesWeb.GarderImprimante, EcritureCommandesWeb.Ecran, nameof(EnvoisCommandesWeb),
                              [TypeGeste.Agir], EnvoisCommandesWeb.GarderAsync);
        // « Lancer l'automate » (lot 1 du plan « Commandes web : automate de traitement ») : une passe tout de suite, au nom de l'automate ;
        // l'appelant doit être un agent connu du greffe, comme pour un geste. Éteint (réglage du greffe) : 422, rien n'est fait.
        routes.MapPost(RoutesTraitementCommandesWeb.LancerAutomate, (string greffe, HttpContext http, CatalogueGreffes c, ServiceDroits droits,
                                                                      BaseRig commune, AutomateCommandesWeb automate, CancellationToken ct)
            => ModuleEcransMain.SurLaBase(c, greffe, ct, async cn =>
            {
                if (await droits.AppelantAsync(http, commune, cn, ct) is null)
                    return Results.Json(new { motif = "Agent inconnu dans la base de ce greffe." }, statusCode: StatusCodes.Status403Forbidden);
                var bilan = await automate.PasserAsync(greffe, cn, ct);
                var resultat = new ResultatGeste(bilan.Allume, bilan.Message) { Avertissement = bilan.Erreurs > 0 };
                return bilan.Allume ? Results.Ok(resultat) : Results.Json(resultat, statusCode: StatusCodes.Status422UnprocessableEntity);
            }))
            .RequireAuthorization(PolitiquesSocle.AgentAdmis);
    }
}
