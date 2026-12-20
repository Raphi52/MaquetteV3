using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Socle.Comptes;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Identite;

namespace RigV3.Serveur.Socle.EcransMain;

/// <summary>« Mes tâches du jour » (LectureTaches.cs) : la route, pour l'agent de la session Windows et lui seul.</summary>
internal sealed class ModuleTaches : IModuleServeur
{
    public void Brancher(IEndpointRouteBuilder routes)
        => routes.MapGet(RoutesTaches.Taches, (string greffe, HttpContext http, CatalogueGreffes c, ServiceDroits droits, BaseRig commune, CancellationToken ct)
            => ModuleEcransMain.SurLaBase(c, greffe, ct, async cn => await droits.AppelantAsync(http, commune, cn, ct) is { } moi
                ? Results.Ok(await LectureTaches.LireAsync(cn, moi.Id, DateTime.Today, ct, greffe: greffe))
                : Results.Json(new { motif = "Agent inconnu dans la base de ce greffe." }, statusCode: StatusCodes.Status403Forbidden)))
            .RequireAuthorization(PolitiquesSocle.AgentAdmis);
}
