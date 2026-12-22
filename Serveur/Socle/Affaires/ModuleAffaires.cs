using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Numerotation.Compteur;
using RigV3.Serveur.Socle.Comptes;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.Exploitation;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Identite;

namespace RigV3.Serveur.Socle.Affaires;

/// <summary>
/// LES AFFAIRES DU GREFFE (plan « Reconstruction de RIG — phase 3 », lot 7 : TRA-006, TRA-007, TRA-008) : les routes de
/// <see cref="RoutesSocleAffaires"/>, dans la base V3 du greffe de l'adresse (CatalogueGreffes.OuvrirBaseV3Async), pour un agent admis
/// (PolitiquesSocle.AgentAdmis) identifie dans CETTE base.
///   - RECHERCHER et RATTACHER exigent la fonction RECHAFF de RIG v2 (« Recherche Affaire », le processus qui fait les deux) ; rattacher une
///     demande d'une affaire liee a l'INPI exige en plus EXPCOMPTA (sinon le refus de frmFusion, 422) ;
///   - les affaires TENUES se lisent sans fonction (comme les dossiers verrouilles) ; les LIBERER exige LIBAFFAIRE (« Libération d'affaire ») et
///     passe par l'ecrivain de l'ecran « Libérer une affaire » (EcrivainAffairesVerrouillees, PROC_LIBAFFAIRE) : une seule regle de liberation ;
///   - TROUVER (la palette) se lit sans fonction, comme la palette.
/// Un geste ecrit va au journal des gestes dans sa transaction (EcrivainsEcrans.JouerAsync) ; un refus de RIG v2 = 422 avec son motif, rien
/// d'ecrit ; une fonction manquante = 403 « Vous n'êtes pas autorisé à exécuter le processus 'X'. » (FormRigClientAccueil.cs:1946).
/// </summary>
internal sealed class ModuleAffaires : IModuleServeur
{
    /// <summary>La procedure de l'ecran « Libérer une affaire », dont l'ecrivain libere (Serveur/Socle/EcransGeneres/EcrivainEncaissementsExpresso.cs).</summary>
    internal const string ProcedureLiberer = "PROC_LIBAFFAIRE";

    public void Brancher(IEndpointRouteBuilder routes)
    {
        var groupe = routes.MapGroup(string.Empty).RequireAuthorization(PolitiquesSocle.AgentAdmis);

        groupe.MapPost(RoutesSocleAffaires.Rechercher, (string greffe, CriteresAffaire q, HttpContext http, CatalogueGreffes c, ServiceDroits droits,
                                                         BaseRig commune, TimeProvider horloge, CancellationToken ct)
            => SurLaBase(c, greffe, ct, async cn =>
            {
                if (await droits.AppelantAsync(http, commune, cn, ct) is not { } moi) return Inconnu();
                if (await NonAutorise(http, droits, commune, moi, RoutesSocleAffaires.FonctionRecherche, ct) is { } refus) return refus;
                // « Aujourd'hui » est le jour du greffe (SED-015 CA05), pas celui du serveur.
                if (await HorlogeGreffe.MaintenantAsync(c, greffe, horloge, ct) is not { } maintenant) return HorlogeGreffe.SansHeure(greffe);
                var (trouvees, motif) = await LectureAffaires.RechercherAsync(cn, q, maintenant.Date, ct);
                return trouvees is not null ? Results.Ok(trouvees) : Results.Json(new { motif }, statusCode: StatusCodes.Status422UnprocessableEntity);
            }));

        groupe.MapPost(RoutesSocleAffaires.Rattacher, (string greffe, RattachementDemande q, HttpContext http, CatalogueGreffes c, ServiceDroits droits,
                                                        BaseRig commune, DistributeurNumeros numeros, TimeProvider horloge, CancellationToken ct)
            => SurLaBase(c, greffe, ct, async cn =>
            {
                if (await droits.AppelantAsync(http, commune, cn, ct) is not { } moi) return Inconnu();
                if (await NonAutorise(http, droits, commune, moi, RoutesSocleAffaires.FonctionRecherche, ct) is { } refus) return refus;
                var inpi = (await droits.VerifierAsync(http, commune, moi, RoutesSocleAffaires.FonctionInpi, ct)).Autorise;
                if (await HorlogeGreffe.MaintenantAsync(c, greffe, horloge, ct) is not { } maintenant) return HorlogeGreffe.SansHeure(greffe);
                var geste = new GesteEcran(TypeGeste.Agir, [(q.Demande ?? "").Trim()], new Dictionary<string, string>()) { Nom = "Rattacher" };
                var resultat = await EcrivainsEcrans.JouerAsync(RattachementAffaire.Ecran, nameof(RattachementAffaire),
                    (g, t) => RattachementAffaire.JouerAsync(g, q, inpi, t), cn, geste, moi, maintenant, numeros, ct);
                return Rendre(resultat);
            }));

        groupe.MapPost(RoutesSocleAffaires.Verrouillees, (string greffe, HttpContext http, CatalogueGreffes c, ServiceDroits droits, BaseRig commune,
                                                           CancellationToken ct)
            => SurLaBase(c, greffe, ct, async cn =>
            {
                if (await droits.AppelantAsync(http, commune, cn, ct) is null) return Inconnu();
                return Results.Ok(await LectureAffaires.VerrouilleesAsync(cn, ct));
            }));

        groupe.MapPost(RoutesSocleAffaires.Liberer, (string greffe, LiberationAffaires q, HttpContext http, CatalogueGreffes c, ServiceDroits droits,
                                                      BaseRig commune, EcrivainsEcrans ecrivains, DistributeurNumeros numeros, TimeProvider horloge,
                                                      CancellationToken ct)
            => SurLaBase(c, greffe, ct, async cn =>
            {
                if (await droits.AppelantAsync(http, commune, cn, ct) is not { } moi) return Inconnu();
                if (await NonAutorise(http, droits, commune, moi, RoutesSocleAffaires.FonctionLiberer, ct) is { } refus) return refus;
                if (await HorlogeGreffe.MaintenantAsync(c, greffe, horloge, ct) is not { } maintenant) return HorlogeGreffe.SansHeure(greffe);
                var ecrivain = ecrivains.ParProcedure[ProcedureLiberer];
                var geste = new GesteEcran(TypeGeste.Agir, q.Ids ?? [], new Dictionary<string, string>()) { Nom = "Libérer" };
                return Rendre(await EcrivainsEcrans.JouerAsync(ecrivain, cn, geste, moi, maintenant, numeros, ct));
            }));

        groupe.MapPost(RoutesSocleAffaires.Trouver, (string greffe, TexteCherche q, HttpContext http, CatalogueGreffes c, ServiceDroits droits,
                                                      BaseRig commune, CancellationToken ct)
            => SurLaBase(c, greffe, ct, async cn =>
            {
                if (await droits.AppelantAsync(http, commune, cn, ct) is null) return Inconnu();
                return Results.Ok(await LectureAffaires.TrouverAsync(cn, q.Texte, ct));
            }));
    }

    private static IResult Rendre(ResultatGeste r) => r.Fait ? Results.Ok(r) : Results.Json(r, statusCode: StatusCodes.Status422UnprocessableEntity);

    /// <summary>403 si l'agent n'a pas la fonction <paramref name="fonction"/> dans la base de ce greffe ; null s'il l'a.</summary>
    private static async Task<IResult?> NonAutorise(HttpContext http, ServiceDroits droits, BaseRig commune, Appelant moi, string fonction,
                                                    CancellationToken ct)
        => (await droits.VerifierAsync(http, commune, moi, fonction, ct)).Autorise
            ? null
            : Results.Json(new { motif = $"Vous n'êtes pas autorisé à exécuter le processus '{fonction}'." }, statusCode: StatusCodes.Status403Forbidden);

    private static IResult Inconnu()
        => Results.Json(new { motif = "Agent inconnu dans la base de ce greffe." }, statusCode: StatusCodes.Status403Forbidden);

    private static async Task<IResult> SurLaBase(CatalogueGreffes c, string greffe, CancellationToken ct, Func<SqlConnection, Task<IResult>> travail)
    {
        SqlConnection cn;
        try { cn = await c.OuvrirBaseV3Async(greffe, ct); }
        catch (GreffeInconnu e) { return ReponseGreffeNonOuvert.Pour(e); }
        catch (BaseGreffeInjoignable e) { return ReponseGreffeNonOuvert.Pour(e); }
        await using (cn) return await travail(cn);
    }
}
