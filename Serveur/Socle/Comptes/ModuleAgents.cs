using Microsoft.Data.SqlClient;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Identite;

namespace RigV3.Serveur.Socle.Comptes;

/// <summary>
/// TRA-016, L'ADMINISTRATION DES AGENTS (plan « Reconstruction de RIG — phase 3 », lot 10) : les routes de <see cref="RoutesAgents"/>, dans
/// la base V3 du greffe de l'adresse (CatalogueGreffes.OuvrirBaseV3Async) et, pour les colonnes propres à RIG v2, dans sa base V2 (la
/// fiche du catalogue). Agent admis (PolitiquesSocle.AgentAdmis), reconnu dans cette base, puis la fonction de RIG v2
/// (ServiceDroits.VerifierAsync) : GESTUTIL pour la liste et les postes des agents, GESTSCAN pour les scanners -- et, pour ceux-ci, un
/// agent d'Amitel (FORM_GESTION_SCANNER.cs:24-25 : l'outil se grise pour les autres). 403 sinon, rien n'est lu ni écrit. Les règles :
/// PostesAgents.cs et ScannersGreffe.cs. Les comptes eux-mêmes (créer, modifier, désactiver, supprimer, rôles) restent à SOC-004
/// (ModuleComptes.cs), inchangés.
/// </summary>
internal sealed class ModuleAgents : IModuleServeur
{
    public void Brancher(IEndpointRouteBuilder routes)
    {
        var groupe = routes.MapGroup(string.Empty).RequireAuthorization(PolitiquesSocle.AgentAdmis);

        groupe.MapPost(RoutesAgents.Rechercher, (string greffe, RechercheAgents q, HttpContext h, CatalogueGreffes c, ServiceDroits d, BaseRig b,
                                                 CancellationToken ct)
            => SurLaBase(h, c, d, b, greffe, RoutesAgents.FonctionAgents, amitel: false, ct,
                async (cn, moi, _) => Results.Ok(await PostesAgents.RechercherAsync(cn, moi, q, ct))));

        groupe.MapPost(RoutesAgents.Postes, (string greffe, DemandeSurCompte q, HttpContext h, CatalogueGreffes c, ServiceDroits d, BaseRig b,
                                             CancellationToken ct)
            => SurLaBase(h, c, d, b, greffe, RoutesAgents.FonctionAgents, amitel: false, ct, async (cn, moi, baseV2) =>
                await ServiceComptes.CompteGerableAsync(cn, null, moi, q.Id, ct) is { } compte
                    ? Results.Ok(await PostesAgents.LireAsync(cn, null, baseV2, compte, ct))
                    : Results.NotFound(new { motif = ServiceComptes.MessageIntrouvable })));

        groupe.MapPost(RoutesAgents.ModifierPostes, (string greffe, DemandePostes q, HttpContext h, CatalogueGreffes c, ServiceDroits d, BaseRig b,
                                                     CancellationToken ct)
            => SurLaBase(h, c, d, b, greffe, RoutesAgents.FonctionAgents, amitel: false, ct,
                async (cn, moi, baseV2) => Results.Ok(await PostesAgents.ModifierAsync(cn, moi, baseV2, q, ct))));

        groupe.MapPost(RoutesAgents.Scanners, (string greffe, RechercheScanners q, HttpContext h, CatalogueGreffes c, ServiceDroits d, BaseRig b,
                                               CancellationToken ct)
            => SurLaBase(h, c, d, b, greffe, RoutesAgents.FonctionScanners, amitel: true, ct,
                async (cn, _, baseV2) => Results.Ok(await ScannersGreffe.RechercherAsync(cn, baseV2, q, ct))));

        groupe.MapPost(RoutesAgents.ModifierScanner, (string greffe, DemandeScanner q, HttpContext h, CatalogueGreffes c, ServiceDroits d, BaseRig b,
                                                      CancellationToken ct)
            => SurLaBase(h, c, d, b, greffe, RoutesAgents.FonctionScanners, amitel: true, ct,
                async (cn, moi, baseV2) => Results.Ok(await ScannersGreffe.ModifierAsync(cn, moi, baseV2, q, ct))));

        groupe.MapPost(RoutesAgents.SupprimerScanner, (string greffe, ScannerVise q, HttpContext h, CatalogueGreffes c, ServiceDroits d, BaseRig b,
                                                       CancellationToken ct)
            => SurLaBase(h, c, d, b, greffe, RoutesAgents.FonctionScanners, amitel: true, ct,
                async (cn, moi, baseV2) => Results.Ok(await ScannersGreffe.SupprimerAsync(cn, moi, baseV2, q, ct))));
    }

    /// <summary>
    /// Le travail d'une route sur la base V3 de SON greffe, pour un agent reconnu dans cette base qui a <paramref name="fonction"/> (et qui
    /// est d'Amitel si <paramref name="amitel"/>) ; il reçoit aussi le nom de la base V2 du greffe (fiche du catalogue).
    /// </summary>
    private static async Task<IResult> SurLaBase(HttpContext h, CatalogueGreffes c, ServiceDroits droits, BaseRig commune, string greffe,
                                                 string fonction, bool amitel, CancellationToken ct,
                                                 Func<SqlConnection, Appelant, string, Task<IResult>> travail)
    {
        SqlConnection cn;
        try { cn = await c.OuvrirBaseV3Async(greffe, ct); }
        catch (GreffeInconnu e) { return ReponseGreffeNonOuvert.Pour(e); }
        catch (BaseGreffeInjoignable e) { return ReponseGreffeNonOuvert.Pour(e); }
        await using (cn)
        {
            if (await droits.AppelantAsync(h, commune, cn, ct) is not { } moi)
                return Results.Json(new { motif = "Agent inconnu dans la base de ce greffe." }, statusCode: StatusCodes.Status403Forbidden);
            if (amitel && !moi.EstAmitel)
                return Results.Json(new { motif = ScannersGreffe.MotifReserveAmitel }, statusCode: StatusCodes.Status403Forbidden);
            if (!(await droits.VerifierAsync(h, commune, moi, fonction, ct)).Autorise)
                return Results.Json(new { motif = $"Vous n'êtes pas autorisé à exécuter le processus '{fonction}'." }, statusCode: StatusCodes.Status403Forbidden);
            var fiche = await c.LireAsync(greffe, ct) ?? throw new GreffeInconnu(greffe);
            return await travail(cn, moi, fiche.BaseV2);
        }
    }
}
