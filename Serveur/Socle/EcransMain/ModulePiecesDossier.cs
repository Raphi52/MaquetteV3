using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Identite;

namespace RigV3.Serveur.Socle.EcransMain;

/// <summary>Les pièces d'un dossier RCS (LecturePiecesDossier.cs) : la route, pour tout agent admis dans le greffe.</summary>
internal sealed class ModulePiecesDossier : IModuleServeur
{
    public void Brancher(IEndpointRouteBuilder routes)
        => routes.MapGet(RoutesPiecesDossier.Pieces, (string greffe, string numero, CatalogueGreffes c, CancellationToken ct)
            => ModuleEcransMain.SurLaBase(c, greffe, ct, async cn => Results.Ok(new PiecesDemandees(await LecturePiecesDossier.LireAsync(cn, numero, ct)))))
            .RequireAuthorization(PolitiquesSocle.AgentAdmis);
}
