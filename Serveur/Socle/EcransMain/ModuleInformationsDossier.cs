using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Socle.Comptes;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Identite;

namespace RigV3.Serveur.Socle.EcransMain;

/// <summary>« Informations du dossier » (LectureInformationsDossier.cs) : la route, pour tout agent admis dans le greffe.</summary>
internal sealed class ModuleInformationsDossier : IModuleServeur
{
    public void Brancher(IEndpointRouteBuilder routes)
    {
        routes.MapGet(RoutesInformationsDossier.Informations, (string greffe, string numero, HttpContext http, CatalogueGreffes c,
            ServiceDroits droits, BaseRig commune, CancellationToken ct)
            => ModuleEcransMain.SurLaBase(c, greffe, ct, async cn =>
            {
                if (await droits.AppelantAsync(http, commune, cn, ct) is not { } moi) return Results.Forbid();
                try { return Results.Ok(await EcritureInformationsDossier.LireAsync(cn, greffe, numero, moi, ct)); }
                catch (RefusCorrection e) { return Results.Json(new { motif = e.Message }, statusCode: e.Statut); }
            }))
            .RequireAuthorization(PolitiquesSocle.AgentAdmis);

        routes.MapPost(RoutesInformationsDossier.Informations, (string greffe, string numero, GesteDossier geste, HttpContext http,
            CatalogueGreffes c, ServiceDroits droits, BaseRig commune, CancellationToken ct)
            => ModuleEcransMain.SurLaBase(c, greffe, ct, async cn =>
            {
                if (await droits.AppelantAsync(http, commune, cn, ct) is not { } moi) return Results.Forbid();
                try { return Results.Ok(await EcritureInformationsDossier.JouerAsync(cn, greffe, numero, moi, geste, ct)); }
                catch (RefusCorrection e) { return Results.Json(new { motif = e.Message }, statusCode: e.Statut); }
            }))
            .RequireAuthorization(PolitiquesSocle.AgentAdmis);
    }
}
