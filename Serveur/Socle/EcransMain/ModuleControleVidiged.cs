using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Identite;

namespace RigV3.Serveur.Socle.EcransMain;

/// <summary>
/// « Contrôle des scans » (PROC_CONTROLE_VIDIGED) : « Actualiser » (LectureControleVidiged.cs) et la route du geste « Reprendre de zéro »
/// (EcritureControleVidiged.cs). Lot 5 du plan « Copie de dev de RIG v3 enrichie » (29/11/2026).
/// </summary>
internal sealed class ModuleControleVidiged : IModuleServeur
{
    public void Brancher(IEndpointRouteBuilder routes)
    {
        routes.MapPost(RoutesControleVidiged.Controles, (string greffe, CriteresControleVidiged criteres, CatalogueGreffes c, CancellationToken ct)
            => ModuleEcransMain.SurLaBase(c, greffe, ct, async cn => Results.Ok(await LectureControleVidiged.LireAsync(cn, criteres, ct))))
            .RequireAuthorization(PolitiquesSocle.AgentAdmis);
        GesteFaitMain.Publier(routes, RoutesControleVidiged.Gestes, EcritureControleVidiged.Ecran, nameof(EcritureControleVidiged),
                              EcritureControleVidiged.Gestes, EcritureControleVidiged.JouerAsync);
    }
}
