using RigV3.Contrats.Socle;
using RigV3.Serveur.Socle.Comptes;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Identite;
using RigV3.Serveur.Socle.Preferences;

namespace RigV3.Serveur.Socle.Saisies;

/// <summary>
/// SOC-030 : les saisies commencees de l'agent, gardees dans la base V3 du greffe de l'adresse. Trois routes
/// (<see cref="RoutesSaisies"/>), sous <see cref="PolitiquesSocle.AgentAdmis"/> et pour l'agent de la session Windows seulement,
/// comme ses preferences ; et leur menage quotidien (<see cref="MenageSaisies"/>).
/// </summary>
internal sealed class ModuleSaisies : IModuleServeur
{
    public void Inscrire(IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton(OptionsSaisies.Lire(configuration));
        services.AddSingleton<MenageSaisies>();
        services.AddHostedService(sp => sp.GetRequiredService<MenageSaisies>());
    }

    public void Brancher(IEndpointRouteBuilder routes)
    {
        var groupe = routes.MapGroup(string.Empty).RequireAuthorization(PolitiquesSocle.AgentAdmis);

        groupe.MapGet(RoutesSaisies.Saisies, (string greffe, HttpContext http, CatalogueGreffes c, ServiceDroits droits, BaseRig commune, CancellationToken ct) =>
            ModulePreferences.PourLAgent(http, c, droits, commune, greffe, ct, async (cn, id) =>
                Results.Ok(new SaisiesAgent(await ServiceSaisies.LireAsync(cn, id, ct)))));

        groupe.MapPut(RoutesSaisies.Saisies, (string greffe, EnvoiSaisies envoi, HttpContext http, CatalogueGreffes c, ServiceDroits droits,
                                              BaseRig commune, CancellationToken ct) =>
            ServiceSaisies.Refus(envoi) is { } motif
                ? Task.FromResult(Results.BadRequest(new RefusGreffe(motif)))
                : ModulePreferences.PourLAgent(http, c, droits, commune, greffe, ct, async (cn, id) =>
                {
                    var (changees, refus) = await ServiceSaisies.PoserAsync(cn, id, envoi, ct);
                    return refus is null ? Results.Ok(changees) : Results.BadRequest(new RefusGreffe(refus));
                }));

        groupe.MapPost(RoutesSaisies.Effacement, (string greffe, EffacementSaisies effacement, HttpContext http, CatalogueGreffes c, ServiceDroits droits,
                                                  BaseRig commune, CancellationToken ct) =>
            ServiceSaisies.Refus(effacement) is { } motif
                ? Task.FromResult(Results.BadRequest(new RefusGreffe(motif)))
                : ModulePreferences.PourLAgent(http, c, droits, commune, greffe, ct, async (cn, id) =>
                    Results.Ok(await ServiceSaisies.EffacerAsync(cn, id, effacement.Saisies, ct))));
    }
}
