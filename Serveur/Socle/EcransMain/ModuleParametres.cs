using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Socle.Comptes;
using RigV3.Serveur.Socle.EcransGeneres;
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
///   Et, pour la recherche sur le réseau (10/12/2026) : GET rend aussi les imprimantes du greffe proposées et écartées pour l'agent
///   (LecteurEditionsAttente.ImprimantesAsync) et s'il peut activer un scanner ; POST RoutesScanners.Activer active un scanner dans
///   RIG v2 et dans la V3 (EcritureActivationScanner.cs), réservé aux agents d'Amitel (403 sinon, rien d'écrit) ; POST
///   RoutesScanners.DeclarerImprimante déclare une imprimante (sa file Windows) dans RIG v2 et dans la V3
///   (EcritureDeclarationImprimante.cs), réservé de même ; POST RoutesScanners.DeclarerScanner déclare un scanner (le nom que
///   son pilote TWAIN donne, désactivé) dans RIG v2 et dans la V3 (EcritureDeclarationScanner.cs), réservé de même.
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
                var moi = await droits.AppelantAsync(http, commune, cn, ct);
                // Les imprimantes du greffe, comme le panneau des éditions les propose et les écarte pour CET agent (10/12/2026) : la
                // recherche sur le réseau dit d'une imprimante trouvée si RIG la connaît.
                var (imprimantes, ecartees) = await LecteurEditionsAttente.ImprimantesAsync(cn, moi?.EstAmitel == true, ct);
                lus = lus with { Imprimantes = imprimantes, ImprimantesEcartees = ecartees, PeutActiver = moi?.EstAmitel == true };
                if (moi is null) return Results.Ok(lus);
                var fiche = await c.LireAsync(greffe, ct) ?? throw new GreffeInconnu(greffe);
                return Results.Ok(lus with { ScannerFicheV2 = await LectureScanners.ScannerFicheV2Async(cn, fiche.BaseV2, moi.CompteWindows, ct) });
            }))
            .RequireAuthorization(PolitiquesSocle.AgentAdmis);

        routes.MapPost(RoutesScanners.Activer, (string greffe, ActivationScanner demande, HttpContext http, CatalogueGreffes c,
                                                ServiceDroits droits, BaseRig commune, CancellationToken ct)
            => ModuleEcransMain.SurLaBase(c, greffe, ct, async cn =>
            {
                // Comme « Gestion des scanners » de RIG v2, grisée pour qui n'est pas d'Amitel (FORM_GESTION_SCANNER.cs:24-25).
                if (await droits.AppelantAsync(http, commune, cn, ct) is not { EstAmitel: true })
                    return Results.Json(new ScannerActive(false, EcritureActivationScanner.MotifReserveAmitel), statusCode: StatusCodes.Status403Forbidden);
                var fiche = await c.LireAsync(greffe, ct) ?? throw new GreffeInconnu(greffe);
                return Results.Ok(await EcritureActivationScanner.ActiverAsync(cn, fiche.BaseV2, demande.Nom, ct));
            }))
            .RequireAuthorization(PolitiquesSocle.AgentAdmis);

        routes.MapPost(RoutesScanners.DeclarerImprimante, (string greffe, DeclarationImprimante demande, HttpContext http, CatalogueGreffes c,
                                                           ServiceDroits droits, BaseRig commune, CancellationToken ct)
            => ModuleEcransMain.SurLaBase(c, greffe, ct, async cn =>
            {
                // Comme « Gestion des imprimantes » de RIG v2, console d'exploitation d'Amitel (EcritureDeclarationImprimante).
                if (await droits.AppelantAsync(http, commune, cn, ct) is not { EstAmitel: true })
                    return Results.Json(new ImprimanteDeclaree(false, EcritureDeclarationImprimante.MotifReserveAmitel), statusCode: StatusCodes.Status403Forbidden);
                var fiche = await c.LireAsync(greffe, ct) ?? throw new GreffeInconnu(greffe);
                return Results.Ok(await EcritureDeclarationImprimante.DeclarerAsync(cn, fiche.BaseV2, demande.Nom, ct));
            }))
            .RequireAuthorization(PolitiquesSocle.AgentAdmis);

        routes.MapPost(RoutesScanners.DeclarerScanner, (string greffe, DeclarationScanner demande, HttpContext http, CatalogueGreffes c,
                                                        ServiceDroits droits, BaseRig commune, CancellationToken ct)
            => ModuleEcransMain.SurLaBase(c, greffe, ct, async cn =>
            {
                // Réservé comme la déclaration d'une imprimante : l'écran écrit dans les scanners du greffe (EcritureDeclarationScanner).
                if (await droits.AppelantAsync(http, commune, cn, ct) is not { EstAmitel: true })
                    return Results.Json(new ScannerDeclare(false, EcritureDeclarationScanner.MotifReserveAmitel), statusCode: StatusCodes.Status403Forbidden);
                var fiche = await c.LireAsync(greffe, ct) ?? throw new GreffeInconnu(greffe);
                return Results.Ok(await EcritureDeclarationScanner.DeclarerAsync(cn, fiche.BaseV2, demande.Nom, ct));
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
