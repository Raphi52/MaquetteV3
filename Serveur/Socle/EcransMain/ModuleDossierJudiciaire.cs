using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Identite;

namespace RigV3.Serveur.Socle.EcransMain;

/// <summary>La page d'une procédure collective, d'une instance ou d'une inscription (LectureDossierJudiciaire.cs) : la route, pour tout agent admis
/// dans le greffe, comme celle d'un dossier RCS (ModuleDossier.cs).</summary>
internal sealed class ModuleDossierJudiciaire : IModuleServeur
{
    public void Brancher(IEndpointRouteBuilder routes)
        => routes.MapGet(RoutesDossierJudiciaire.Affaire, (string greffe, string numero, CatalogueGreffes c, CancellationToken ct)
            => ModuleEcransMain.SurLaBase(c, greffe, ct, async cn => Results.Ok(new AffaireDemandee(await LectureDossierJudiciaire.LireAsync(cn, numero, ct)))))
            .RequireAuthorization(PolitiquesSocle.AgentAdmis);
}
