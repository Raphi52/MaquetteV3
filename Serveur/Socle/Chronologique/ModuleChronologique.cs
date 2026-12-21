using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Numerotation.Compteur;
using RigV3.Serveur.Socle.Chaines;
using RigV3.Serveur.Socle.Comptes;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;
using RigV3.Serveur.Socle.Exploitation;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Identite;

namespace RigV3.Serveur.Socle.Chronologique;

/// <summary>
/// LE REGISTRE CHRONOLOGIQUE CERTIFIE ET LES LETTRES A FACTURER (lot 16 du plan « Reconstruction de RIG -- phase 3 » : SED-018, SED-017 ;
/// mode d'emploi : docs/reconstruction/editions-chronologique.md). Les routes de <see cref="RoutesRegistreChronologique"/> et de
/// <see cref="RoutesLettresAFacturer"/>, dans la base V3 du greffe de l'adresse (CatalogueGreffes.OuvrirBaseV3Async), pour un agent admis
/// (PolitiquesSocle.AgentAdmis) identifie dans CETTE base :
/// <list type="bullet">
/// <item>GET l'etat du registre et GET les lettres a facturer : des lectures, ouvertes a l'agent admis ;</item>
/// <item>POST editer le registre et GET le controler : la fonction de RIG v2 REGR (« Edition - Registres du RCS » ; ServiceDroits.VerifierAsync,
/// « Vous n'êtes pas autorisé à exécuter le processus 'REGR'. ») ; l'edition est UN geste (EcrivainsEcrans.JouerAsync), au journal des gestes
/// dans sa transaction, a l'heure du greffe (HorlogeGreffe, SED-015) ; un refus = 422 avec son motif, rien d'ecrit.</item>
/// </list>
/// </summary>
internal sealed class ModuleChronologique : IModuleServeur
{
    public void Brancher(IEndpointRouteBuilder routes)
    {
        var groupe = routes.MapGroup(string.Empty).RequireAuthorization(PolitiquesSocle.AgentAdmis);

        groupe.MapGet(RoutesRegistreChronologique.Etat, (string greffe, HttpContext http, CatalogueGreffes c, ServiceDroits droits, BaseRig commune,
                                                         CancellationToken ct)
            => ModuleEcransMain.SurLaBase(c, greffe, ct, async cn =>
            {
                if (await droits.AppelantAsync(http, commune, cn, ct) is null) return Inconnu();
                return Results.Ok(await RegistreChronologique.EtatAsync(cn, ct));
            }));

        groupe.MapPost(RoutesRegistreChronologique.Editions, (string greffe, EditionRegistreChronologique q, HttpContext http, CatalogueGreffes c,
                                                              ServiceDroits droits, BaseRig commune, DistributeurNumeros numeros, ServiceChaines chaines,
                                                              TimeProvider horloge, CancellationToken ct)
            => ModuleEcransMain.SurLaBase(c, greffe, ct, async cn =>
            {
                if (await droits.AppelantAsync(http, commune, cn, ct) is not { } moi) return Inconnu();
                if (await NonAutorise(http, droits, commune, moi, ct) is { } refus) return refus;
                var fiche = await c.LireAsync(greffe, ct);
                if (fiche?.Fuseau is null)
                    return Results.Json(new { motif = new SansFuseau(greffe).Message }, statusCode: StatusCodes.Status409Conflict);
                var geste = new GesteEcran(TypeGeste.Modifier, [], new Dictionary<string, string>())
                {
                    Nom = q.Brouillon ? "Éditer le registre chronologique non certifié" : "Certifier le registre chronologique",
                };
                var resultat = await EcrivainsEcrans.JouerAsync(RegistreChronologique.Ecran, nameof(RegistreChronologique),
                    (g, jeton) => RegistreChronologique.EditerAsync(g, greffe, q, chaines, jeton), cn, geste, moi,
                    HorlogeGreffe.Maintenant(fiche, horloge), numeros, ct);
                return resultat.Fait ? Results.Ok(resultat) : Results.Json(resultat, statusCode: StatusCodes.Status422UnprocessableEntity);
            }));

        groupe.MapGet(RoutesRegistreChronologique.Controle, (string greffe, HttpContext http, CatalogueGreffes c, ServiceDroits droits, BaseRig commune,
                                                            CancellationToken ct)
            => ModuleEcransMain.SurLaBase(c, greffe, ct, async cn =>
            {
                if (await droits.AppelantAsync(http, commune, cn, ct) is not { } moi) return Inconnu();
                if (await NonAutorise(http, droits, commune, moi, ct) is { } refus) return refus;
                return Results.Ok(await RegistreChronologique.ControlerAsync(cn, ct));
            }));

        groupe.MapGet(RoutesLettresAFacturer.Liste, (string greffe, string? dossier, bool? toutes, HttpContext http, CatalogueGreffes c,
                                                     ServiceDroits droits, BaseRig commune, CancellationToken ct)
            => ModuleEcransMain.SurLaBase(c, greffe, ct, async cn =>
            {
                if (await droits.AppelantAsync(http, commune, cn, ct) is null) return Inconnu();
                return Results.Ok(await LettresAFacturer.ListeAsync(cn, dossier, toutes ?? false, ct));
            }));
    }

    private static async Task<IResult?> NonAutorise(HttpContext http, ServiceDroits droits, BaseRig commune, Appelant moi, CancellationToken ct)
        => (await droits.VerifierAsync(http, commune, moi, RoutesRegistreChronologique.Fonction, ct)).Autorise
            ? null
            : Results.Json(new { motif = $"Vous n'êtes pas autorisé à exécuter le processus '{RoutesRegistreChronologique.Fonction}'." },
                           statusCode: StatusCodes.Status403Forbidden);

    private static IResult Inconnu()
        => Results.Json(new { motif = "Agent inconnu dans la base de ce greffe." }, statusCode: StatusCodes.Status403Forbidden);
}
