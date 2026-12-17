using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Identite;

namespace RigV3.Serveur.Socle.EcransMain;

/// <summary>La page d'un dossier RCS (LectureDossier.cs) : la route, pour tout agent admis dans le greffe.</summary>
internal sealed class ModuleDossier : IModuleServeur
{
    public void Brancher(IEndpointRouteBuilder routes)
        => routes.MapGet(RoutesDossier.Dossier, (string greffe, string numero, CatalogueGreffes c, CancellationToken ct)
            => ModuleEcransMain.SurLaBase(c, greffe, ct, async cn => Results.Ok(new DossierDemande(await LectureDossier.LireAsync(cn, greffe, numero, ct)))))
            .RequireAuthorization(PolitiquesSocle.AgentAdmis);
}
