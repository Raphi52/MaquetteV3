using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Socle.Comptes;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Identite;

namespace RigV3.Serveur.Socle.EcransMain;

/// <summary>
/// « Acteurs » (PROC_ACTEUR_JUD) : la route du geste « Enregistrer les coordonnées » d'un acteur (EcritureActeurs.cs). La lecture reste
/// RoutesActeurs.Acteurs (ModuleEcransMain). Plan « RIG v3 complet, mesuré par le banc du parcours complet », lot 9, 28/11/2026.
/// </summary>
internal sealed class ModuleActeurs : IModuleServeur
{
    public void Brancher(IEndpointRouteBuilder routes)
    {
        GesteFaitMain.Publier(routes, RoutesCoordonneesActeur.Enregistrer, EcritureActeurs.Ecran, nameof(EcritureActeurs), EcritureActeurs.Gestes,
                              EcritureActeurs.JouerAsync);
        // La fiche d'un juge : tous ses champs, sa création, sa suppression (FichesJuge.cs, lot 25 du plan-9ec7f16d).
        GesteFaitMain.Publier(routes, RoutesFicheJuge.Gestes, FichesJuge.Ecran, nameof(FichesJuge), FichesJuge.Gestes, FichesJuge.JouerAsync);
        routes.MapGet(RoutesFicheJuge.Fiche, (string greffe, int id, CatalogueGreffes c, CancellationToken ct)
            => ModuleEcransMain.SurLaBase(c, greffe, ct, async cn => await FichesJuge.LireAsync(cn, id, ct) is { } fiche
                ? Results.Ok(fiche)
                : Results.Json(new { motif = $"Juge {id} introuvable dans la base de ce greffe." }, statusCode: StatusCodes.Status404NotFound)))
            .RequireAuthorization(PolitiquesSocle.AgentAdmis);
    }
}
