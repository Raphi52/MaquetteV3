using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Socle.Comptes;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Identite;

namespace RigV3.Serveur.Socle.EcransMain;

/// <summary>
/// « Actualités » (PROC_ACTUALITES) : la lecture des actualités du greffe (LectureActualitesGreffe.cs) et la route de ses gestes « Ajouter » et
/// « Modifier une actualité » (EcritureActualites.cs). Lot 5 du plan « Copie de dev de RIG v3 enrichie » (29/11/2026).
/// </summary>
internal sealed class ModuleActualites : IModuleServeur
{
    public void Brancher(IEndpointRouteBuilder routes)
    {
        // L'agent : sa règle de modification et ses types dépendent de son profil Amitel (OPE_RESULTAT.cs:276-305).
        routes.MapGet(RoutesActualites.Actualites, (string greffe, HttpContext http, CatalogueGreffes c, ServiceDroits droits, BaseRig commune,
                                                    CancellationToken ct)
            => ModuleEcransMain.SurLaBase(c, greffe, ct, async cn => await droits.AppelantAsync(http, commune, cn, ct) is { } moi
                ? Results.Ok(await LectureActualitesGreffe.LireAsync(cn, DateTime.Now, moi.EstAmitel, ct))
                : Results.Json(new { motif = "Agent inconnu dans la base de ce greffe." }, statusCode: StatusCodes.Status403Forbidden)))
            .RequireAuthorization(PolitiquesSocle.AgentAdmis);
        GesteFaitMain.Publier(routes, RoutesActualites.Gestes, EcritureActualites.Ecran, nameof(EcritureActualites),
                              EcritureActualites.Gestes, EcritureActualites.JouerAsync);
    }
}
