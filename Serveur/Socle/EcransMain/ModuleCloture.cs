using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Identite;

namespace RigV3.Serveur.Socle.EcransMain;

/// <summary>
/// « Clôture » (PROC_CLOT) : les routes de ses gestes (EcritureCloture.cs) -- l'« Enrôlement sur saisine d'office », le geste principal, et
/// le « Courrier aux débiteurs » -- et la relecture des enrôlements (LectureCloture.EnrolementsAsync, l'onglet « Enrôlement / requête »).
/// La lecture de la grille reste RoutesCloture.Affaires (ModuleEcransMain). Plan « RIG v3 complet, mesuré par le banc du parcours
/// complet », lot 11, 28/11/2026.
/// </summary>
internal sealed class ModuleCloture : IModuleServeur
{
    public void Brancher(IEndpointRouteBuilder routes)
    {
        GesteFaitMain.Publier(routes, RoutesCloture.EnrolementSo, EcritureCloture.Ecran, nameof(EcritureCloture), EcritureCloture.GestesEnrolement,
                              EcritureCloture.EnrolerAsync);
        GesteFaitMain.Publier(routes, RoutesCloture.EnrolementRequete, EcritureCloture.Ecran, nameof(EcritureCloture), EcritureCloture.GestesRequete,
                              EcritureCloture.EnrolerRequeteAsync);
        GesteFaitMain.Publier(routes, RoutesCloture.RecapitulatifRequetes, EcritureCloture.Ecran, nameof(EcritureCloture), EcritureCloture.Gestes,
                              EcritureCloture.RecapitulerRequetesAsync);
        GesteFaitMain.Publier(routes, RoutesCloture.CourrierDebiteurs, EcritureCloture.Ecran, nameof(EcritureCloture), EcritureCloture.Gestes,
                              EcritureCloture.JouerAsync);
        GesteFaitMain.Publier(routes, RoutesCloture.ConvocationsRequete, EcritureCloture.Ecran, nameof(EcritureCloture), EcritureCloture.Gestes,
                              EcritureCloture.ConvoquerRequetesAsync);
        GesteFaitMain.Publier(routes, RoutesCloture.ListePreparatoire, EcritureCloture.Ecran, nameof(EcritureCloture), EcritureCloture.Gestes,
                              EcritureCloture.ListePreparatoireAsync);
        routes.MapPost(RoutesCloture.Enrolements, (string greffe, RechercheCloture recherche, CatalogueGreffes c, CancellationToken ct)
            => ModuleEcransMain.SurLaBase(c, greffe, ct, async cn => Results.Ok(await LectureCloture.EnrolementsAsync(cn, recherche, ct))))
            .RequireAuthorization(PolitiquesSocle.AgentAdmis);
        routes.MapPost(RoutesCloture.ConvocationsAImprimer, (string greffe, CatalogueGreffes c, CancellationToken ct)
            => ModuleEcransMain.SurLaBase(c, greffe, ct, async cn =>
            {
                // Un réglage illisible (CLOT_DATE_LIV) : la liste le dit (422), elle ne se montre pas vide.
                var (lus, erreur) = await LectureCloture.ConvocationsAImprimerAsync(cn, ct);
                return erreur is null ? Results.Ok(lus) : Results.UnprocessableEntity(new { Message = erreur });
            }))
            .RequireAuthorization(PolitiquesSocle.AgentAdmis);
    }
}
