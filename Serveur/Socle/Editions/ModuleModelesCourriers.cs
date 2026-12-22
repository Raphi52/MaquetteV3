using Microsoft.Data.SqlClient;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Socle.Comptes;
using RigV3.Serveur.Socle.Exploitation;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Identite;

namespace RigV3.Serveur.Socle.Editions;

/// <summary>
/// Les routes des modeles de courriers (<see cref="RoutesModelesCourriers"/>, ecran « Modèles de courriers ») : la liste, un modele, ses passages communs, son
/// remplissage avec de vraies editions (lectures, agent admis dans le greffe) et l'enregistrement d'une version, reserve a la fonction MAQUETTE. La
/// base du greffe s'ouvre par le catalogue commun, jamais autrement.
/// </summary>
internal sealed class ModuleModelesCourriers : IModuleServeur
{
    public void Inscrire(IServiceCollection services, IConfiguration configuration) => services.AddSingleton<ModelesCourriers>();

    public void Brancher(IEndpointRouteBuilder routes)
    {
        var modeles = routes.MapGroup(string.Empty).RequireAuthorization(PolitiquesSocle.AgentAdmis);

        modeles.MapGet(RoutesModelesCourriers.Modeles, (string greffe, CatalogueGreffes c, CancellationToken ct) =>
            SurLaBase(c, greffe, ct, async cn => Results.Ok(await ModelesCourriers.ListerAsync(cn, ct))));

        modeles.MapGet(RoutesModelesCourriers.Modele, (string greffe, string code, int? version, HttpContext http, CatalogueGreffes c, ServiceDroits droits,
                                                       BaseRig commune, CancellationToken ct) =>
            SurLaBase(c, greffe, ct, async cn =>
            {
                var moi = await droits.AppelantAsync(http, commune, cn, ct);
                var peut = moi is not null && await droits.VerifierAsync(http, commune, moi, RoutesModelesCourriers.Fonction, ct) is { Autorise: true };
                if (await ModelesCourriers.OuvrirAsync(cn, code, version, peut, ct) is { } m) return Results.Ok(m);
                return Refus(StatusCodes.Status404NotFound, await MoteurModelesHtml.LibelleAsync(cn, code, ct) is { } libelle && version is (null or MoteurModelesHtml.Origine)
                    ? $"« {libelle} » ({code}) est un document Word (.docx), pas une lettre que RIG remplit : il ne se modifie pas ici."
                    : $"Le modèle « {code} »{(version is { } v ? $" (version {v})" : "")} n'est pas dans la base du greffe {greffe}.");
            }));

        modeles.MapGet(RoutesModelesCourriers.Passages, (string greffe, string code, CatalogueGreffes c, ModelesCourriers service, CancellationToken ct) =>
            SurLaBase(c, greffe, ct, async cn => Results.Ok(await service.PassagesAsync(cn, code, ct))));

        modeles.MapPost(RoutesModelesCourriers.Remplissage, (string greffe, DemandeRemplissage demande, CatalogueGreffes c, TimeProvider horloge, CancellationToken ct) =>
            SurLaBase(c, greffe, ct, async cn => await HorlogeGreffe.MaintenantAsync(c, greffe, horloge, ct) is { } maintenant
                ? Results.Ok(await ModelesCourriers.RemplirAsync(cn, demande, maintenant, ct)) : HorlogeGreffe.SansHeure(greffe)));

        modeles.MapPost(RoutesModelesCourriers.Versions, (string greffe, SaisieVersionModele saisie, HttpContext http, CatalogueGreffes c, ServiceDroits droits,
                                                          BaseRig commune, ModelesCourriers service, TimeProvider horloge, CancellationToken ct) =>
            SurLaBase(c, greffe, ct, async cn =>
            {
                if (await droits.AppelantAsync(http, commune, cn, ct) is not { } moi) return Refus(StatusCodes.Status403Forbidden, "Refusé : l'agent n'est pas admis dans ce greffe.");
                if (await droits.VerifierAsync(http, commune, moi, RoutesModelesCourriers.Fonction, ct) is not { Autorise: true })
                    return Refus(StatusCodes.Status403Forbidden, $"Refusé : le compte {moi.CompteWindows} n'a pas la fonction {RoutesModelesCourriers.Fonction} " +
                        $"(« Modification des maquettes ») dans le greffe {greffe} : il lit les modèles, il ne les modifie pas.");
                if (await HorlogeGreffe.MaintenantAsync(c, greffe, horloge, ct) is not { } maintenant) return HorlogeGreffe.SansHeure(greffe);
                return Results.Json(await service.EnregistrerAsync(cn, moi, saisie, maintenant, ct), statusCode: StatusCodes.Status201Created);
            }));
    }

    private static async Task<IResult> SurLaBase(CatalogueGreffes c, string greffe, CancellationToken ct, Func<SqlConnection, Task<IResult>> faire)
    {
        SqlConnection cn;
        try { cn = await c.OuvrirBaseV3Async(greffe, ct); }
        catch (GreffeInconnu e) { return ReponseGreffeNonOuvert.Pour(e); }
        catch (BaseGreffeInjoignable e) { return ReponseGreffeNonOuvert.Pour(e); }
        await using (cn)
        {
            try { return await faire(cn); }
            catch (RefusModeleCourrier e) { return Refus(e.Statut, e.Message); }
        }
    }

    private static IResult Refus(int statut, string motif) => Results.Json(new RefusGreffe(motif), statusCode: statut);
}
