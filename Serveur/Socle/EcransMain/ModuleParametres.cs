using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Socle.Comptes;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Identite;

namespace RigV3.Serveur.Socle.EcransMain;

/// <summary>
/// Les routes de l'écran « Paramètres » (PROC_PARAMETRES, web/src/ecrans/EcranParametres.tsx), dans SON module comme le veut
/// ModuleEcransMain.SurLaBase (trouvé par réflexion, ServeurRig.Decouvrir) ; l'agent y est admis (PolitiquesSocle.AgentAdmis) :
///   GET  RoutesScanners.Scanners      les scanners déclarés pour le greffe, activés ou non (LectureScanners.cs, 09/12/2026), et
///                                     celui que la fiche RIG v2 de l'agent tient déjà (ScannerFicheV2, 10/12/2026) ;
///   POST RoutesScanners.ScannerDefaut le scanner choisi, écrit dans la fiche RIG v2 de l'agent (EcritureScannerDefaut.cs,
///                                     10/12/2026). Agent inconnu de la base du greffe : 403, rien d'écrit. Ce que RIG v2 n'a pas
///                                     pu retenir (base V2 absente, compte absent) est un 200 avec son motif : le choix reste celui
///                                     de l'agent dans la V3 (Pont/EcranParametres.cs).
/// </summary>
internal sealed class ModuleParametres : IModuleServeur
{
    public void Brancher(IEndpointRouteBuilder routes)
    {
        routes.MapGet(RoutesScanners.Scanners, (string greffe, HttpContext http, CatalogueGreffes c, ServiceDroits droits, BaseRig commune,
                                                CancellationToken ct)
            => ModuleEcransMain.SurLaBase(c, greffe, ct, async cn =>
            {
                var lus = await LectureScanners.LireAsync(cn, ct);
                // Le scanner que la fiche RIG v2 de l'agent tient déjà (10/12/2026) ; agent inconnu de ce greffe : la liste seule.
                if (await droits.AppelantAsync(http, commune, cn, ct) is not { } moi) return Results.Ok(lus);
                var fiche = await c.LireAsync(greffe, ct) ?? throw new GreffeInconnu(greffe);
                return Results.Ok(lus with { ScannerFicheV2 = await LectureScanners.ScannerFicheV2Async(cn, fiche.BaseV2, moi.CompteWindows, ct) });
            }))
            .RequireAuthorization(PolitiquesSocle.AgentAdmis);

        routes.MapPost(RoutesScanners.ScannerDefaut, (string greffe, ChoixScanner choix, HttpContext http, CatalogueGreffes c,
                                                      ServiceDroits droits, BaseRig commune, CancellationToken ct)
            => ModuleEcransMain.SurLaBase(c, greffe, ct, async cn =>
            {
                if (await droits.AppelantAsync(http, commune, cn, ct) is not { } moi)
                    return Results.Json(new { motif = "Agent inconnu dans la base de ce greffe." }, statusCode: StatusCodes.Status403Forbidden);
                // SurLaBase vient d'ouvrir la base V3 par cette fiche : le greffe est au catalogue.
                var fiche = await c.LireAsync(greffe, ct) ?? throw new GreffeInconnu(greffe);
                return Results.Ok(await EcritureScannerDefaut.EcrireAsync(cn, fiche.BaseV2, moi.CompteWindows, choix.Nom, ct));
            }))
            .RequireAuthorization(PolitiquesSocle.AgentAdmis);
    }
}
