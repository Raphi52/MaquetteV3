using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Identite;

namespace RigV3.Serveur.Socle.EcransMain;

/// <summary>« Informations du dossier » (LectureInformationsDossier.cs) : la route, pour tout agent admis dans le greffe.</summary>
internal sealed class ModuleInformationsDossier : IModuleServeur
{
    public void Brancher(IEndpointRouteBuilder routes)
        => routes.MapGet(RoutesInformationsDossier.Informations, (string greffe, string numero, CatalogueGreffes c, CancellationToken ct)
            => ModuleEcransMain.SurLaBase(c, greffe, ct, async cn => Results.Ok(new InformationsDossierDemande(await LectureInformationsDossier.LireAsync(cn, numero, ct)))))
            .RequireAuthorization(PolitiquesSocle.AgentAdmis);
}
