using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Identite;

namespace RigV3.Serveur.Socle.EcransMain;

/// <summary>
/// « Coffre-fort » (PROC_COFFRE_FORT) : la route du geste « Re-transmettre » (EcritureCoffreFort.cs), la liste « À transmettre » et son geste (TransmissionCoffreFort.cs). La lecture reste
/// RoutesCoffreFort.Depots (ModuleEcransMain). Plan « RIG v3 complet, mesuré par le banc du parcours complet », lot 10, 28/11/2026.
/// </summary>
internal sealed class ModuleCoffreFort : IModuleServeur
{
    public void Brancher(IEndpointRouteBuilder routes)
    {
        GesteFaitMain.Publier(routes, RoutesCoffreFort.Retransmission, EcritureCoffreFort.Ecran, nameof(EcritureCoffreFort), EcritureCoffreFort.Gestes, EcritureCoffreFort.JouerAsync);
        routes.MapGet(RoutesCoffreFort.ATransmettre, (string greffe, DateTime? du, DateTime? au, CatalogueGreffes c, CancellationToken ct)
            => ModuleEcransMain.SurLaBase(c, greffe, ct, async cn => Results.Ok(await TransmissionCoffreFort.LireAsync(cn, du, au, DateTime.Now, ct))))
            .RequireAuthorization(PolitiquesSocle.AgentAdmis);
        GesteFaitMain.Publier(routes, RoutesCoffreFort.ATransmettre, EcritureCoffreFort.Ecran, nameof(TransmissionCoffreFort), EcritureCoffreFort.Gestes, TransmissionCoffreFort.JouerAsync);
    }
}
