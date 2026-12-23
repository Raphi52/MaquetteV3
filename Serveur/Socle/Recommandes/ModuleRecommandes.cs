using System.Globalization;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Numerotation.Compteur;
using RigV3.Serveur.Socle.Comptes;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;
using RigV3.Serveur.Socle.Editions;
using RigV3.Serveur.Socle.Exploitation;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Identite;

namespace RigV3.Serveur.Socle.Recommandes;

/// <summary>
/// Les routes des LETTRES RECOMMANDEES d'un greffe (TRA-009 a TRA-012, lot 8 du plan-78e3a1ea) : sur la base V3 du greffe de l'adresse ouverte par
/// le catalogue commun (aucun repli), l'agent admis (PolitiquesSocle.AgentAdmis) et porteur de la fonction de RIG v2 du geste
/// (RoutesRecommandes.FonctionSaisir, FonctionDossier, FonctionBordereau, FonctionRetour, FonctionNpai). Chaque geste s'ecrit dans UNE transaction, trace au
/// journal des gestes (EcrivainsEcrans.JouerAsync) ; la liste et le courrier revenu sont des lectures.
/// </summary>
internal sealed class ModuleRecommandes : IModuleServeur
{
    public void Brancher(IEndpointRouteBuilder routes)
    {
        var groupe = routes.MapGroup(string.Empty).RequireAuthorization(PolitiquesSocle.AgentAdmis);

        groupe.MapGet(RoutesRecommandes.Liste, (string greffe, string? jour, CatalogueGreffes c, TimeProvider horloge, CancellationToken ct)
            => ModuleEcransMain.SurLaBase(c, greffe, ct, async cn =>
            {
                DateTime j;
                if (string.IsNullOrWhiteSpace(jour))
                {
                    // Sans jour, celui du greffe (SED-015 CA05), pas celui du serveur.
                    if (await HorlogeGreffe.MaintenantAsync(c, greffe, horloge, ct) is not { } maintenant) return HorlogeGreffe.SansHeure(greffe);
                    j = maintenant.Date;
                }
                else if (Jour(jour) is { } lu) j = lu;
                else return Results.BadRequest(new RefusGreffe($"« {jour} » n'est pas un jour (aaaa-mm-jj)."));
                return Results.Ok(await LettresRecommandees.DuJourAsync(cn, j, RoutesEcransMain.Plafond, ct));
            }));

        groupe.MapPost(RoutesRecommandes.Saisir, (string greffe, SaisieRecommande saisie, HttpContext http, CatalogueGreffes c, ServiceDroits droits,
                                                  BaseRig commune, DistributeurNumeros numeros, TimeProvider horloge, CancellationToken ct)
            => ModuleEcransMain.SurLaBase(c, greffe, ct, async cn =>
            {
                if (await droits.AppelantAsync(http, commune, cn, ct) is not { } moi) return Inconnu();
                if (await NonAutorise(http, droits, commune, moi, RoutesRecommandes.FonctionSaisir, ct) is { } refus) return refus;
                // La lettre est datee du jour du greffe (SED-015 CA05) : a Mayotte, 00:30 le lendemain quand le serveur de Paris est la veille.
                if (await HorlogeGreffe.MaintenantAsync(c, greffe, horloge, ct) is not { } maintenant) return HorlogeGreffe.SansHeure(greffe);
                var geste = new GesteEcran(TypeGeste.Creer, [], new Dictionary<string, string>()) { Nom = "Éditer les lettres recommandées" };
                return Rendre(await EcrivainsEcrans.JouerAsync(LettresRecommandees.Ecran, nameof(LettresRecommandees),
                    (g, jeton) => LettresRecommandees.SaisirAsync(g, greffe, saisie, jeton), cn, geste, moi, maintenant, numeros, ct));
            }));

        // LRAR : la lettre recommandee d'un dossier RCS (LettreDossier.cs), le destinataire propose puis la saisie.
        groupe.MapGet(RoutesRecommandes.DossierLu, (string greffe, string numero, HttpContext http, CatalogueGreffes c, ServiceDroits droits, BaseRig commune, CancellationToken ct)
            => ModuleEcransMain.SurLaBase(c, greffe, ct, async cn =>
            {
                if (await droits.AppelantAsync(http, commune, cn, ct) is not { } moi) return Inconnu();
                if (await NonAutorise(http, droits, commune, moi, RoutesRecommandes.FonctionDossier, ct) is { } refus) return refus;
                return await LettreDossier.ProposerAsync(cn, numero, ct) is { } lu
                    ? Results.Ok(lu) : Results.NotFound(new RefusGreffe($"Aucun dossier RCS ne porte « {numero} » dans ce greffe."));
            }));

        groupe.MapPost(RoutesRecommandes.Dossier, (string greffe, SaisieLettreDossier saisie, HttpContext http, CatalogueGreffes c, ServiceDroits droits,
                                                   BaseRig commune, DistributeurNumeros numeros, TimeProvider horloge, CancellationToken ct)
            => ModuleEcransMain.SurLaBase(c, greffe, ct, async cn =>
            {
                if (await droits.AppelantAsync(http, commune, cn, ct) is not { } moi) return Inconnu();
                if (await NonAutorise(http, droits, commune, moi, RoutesRecommandes.FonctionDossier, ct) is { } refus) return refus;
                if (await HorlogeGreffe.MaintenantAsync(c, greffe, horloge, ct) is not { } maintenant) return HorlogeGreffe.SansHeure(greffe);
                var geste = new GesteEcran(TypeGeste.Creer, [], new Dictionary<string, string>()) { Nom = "Éditer la lettre recommandée du dossier" };
                return Rendre(await EcrivainsEcrans.JouerAsync(LettreDossier.Code, nameof(LettreDossier),
                    (g, jeton) => LettreDossier.SaisirAsync(g, greffe, saisie, jeton), cn, geste, moi, maintenant, numeros, ct));
            }));

        groupe.MapPost(RoutesRecommandes.Bordereau, (string greffe, DemandeBordereau demande, HttpContext http, CatalogueGreffes c, ServiceDroits droits,
                                                     BaseRig commune, DistributeurNumeros numeros, TimeProvider horloge, CancellationToken ct)
            => ModuleEcransMain.SurLaBase(c, greffe, ct, async cn =>
            {
                if (await droits.AppelantAsync(http, commune, cn, ct) is not { } moi) return Inconnu();
                if (await NonAutorise(http, droits, commune, moi, RoutesRecommandes.FonctionBordereau, ct) is { } refus) return refus;
                if (await HorlogeGreffe.MaintenantAsync(c, greffe, horloge, ct) is not { } maintenant) return HorlogeGreffe.SansHeure(greffe);
                var jour = demande.Jour?.ToDateTime(TimeOnly.MinValue) ?? maintenant.Date;
                // Les plis et le document, lus et fabriques avant le geste (lecture seule : GreffeEditions lit hors transaction), comme le registre
                // des arrivees ; le geste range le bordereau.
                var plis = await BordereauxRecommandes.PlisAsync(cn, jour, demande.Plis, ct);
                if (BordereauxRecommandes.Refus(plis) is { } rien) return Rendre(new ResultatGeste(false, rien));
                var pdf = BordereauLrar.Pdf(plis, await GreffeEditions.ExpediteurLrarAsync(cn, null, ct), jour);
                var pages = (plis.Count + BordereauLrar.PlisParPage - 1) / BordereauLrar.PlisParPage;
                var geste = new GesteEcran(TypeGeste.Modifier, [], new Dictionary<string, string>()) { Nom = "Éditer le bordereau" };
                return Rendre(await EcrivainsEcrans.JouerAsync(BordereauxRecommandes.Ecran, nameof(BordereauxRecommandes),
                    (g, jeton) => BordereauxRecommandes.RangerAsync(g, jour, plis, pdf, pages, jeton), cn, geste, moi, maintenant, numeros, ct));
            }));

        // TRA-011 : le retour s'ecrit par l'ecrivain de l'ecran « Retours LRAR » (EcrivainRetoursLrar), les memes regles et le meme courriel a
        // la hotline : la route le joue avec la saisie de sa section « Retour », sans en recopier une regle.
        groupe.MapPost(RoutesRecommandes.Retour, (string greffe, RetourRecommande retour, HttpContext http, CatalogueGreffes c, ServiceDroits droits,
                                                  BaseRig commune, DistributeurNumeros numeros, TimeProvider horloge, CancellationToken ct)
            => ModuleEcransMain.SurLaBase(c, greffe, ct, async cn =>
            {
                if (await droits.AppelantAsync(http, commune, cn, ct) is not { } moi) return Inconnu();
                if (await NonAutorise(http, droits, commune, moi, RoutesRecommandes.FonctionRetour, ct) is { } refus) return refus;
                if (await HorlogeGreffe.MaintenantAsync(c, greffe, horloge, ct) is not { } maintenant) return HorlogeGreffe.SansHeure(greffe);
                var valeurs = new Dictionary<string, string>
                {
                    [GesteEcran.Cle(EcrivainRetoursLrar.Section, "Modalité de retour")] = retour.Modalite?.Trim() ?? "",
                    [GesteEcran.Cle(EcrivainRetoursLrar.Section, "Date de réception")] =
                        retour.Date?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "",
                    [GesteEcran.Cle(EcrivainRetoursLrar.Section, "Date non renseignée")] = retour.SansDate ? "oui" : "",
                };
                var ids = (retour.Numeros ?? []).Select(n => n.Replace(" ", "", StringComparison.Ordinal).Trim()).Where(n => n.Length > 0).ToArray();
                var geste = new GesteEcran(TypeGeste.Confirmer, ids, valeurs) { Nom = EcrivainRetoursLrar.Enregistrer };
                return Rendre(await EcrivainsEcrans.JouerAsync(new EcrivainRetoursLrar(), cn, geste, moi, maintenant, numeros, ct,
                    ModuleEcransGeneres.Courriels(http, greffe)));
            }));

        groupe.MapGet(RoutesRecommandes.CourrierRevenu, (string greffe, string courrier, HttpContext http, CatalogueGreffes c, ServiceDroits droits,
                                                         BaseRig commune, CancellationToken ct)
            => ModuleEcransMain.SurLaBase(c, greffe, ct, async cn =>
            {
                if (await droits.AppelantAsync(http, commune, cn, ct) is not { } moi) return Inconnu();
                if (await NonAutorise(http, droits, commune, moi, RoutesRecommandes.FonctionNpai, ct) is { } refus) return refus;
                return await CourriersRevenus.TrouverAsync(cn, null, courrier, ct) is { } lu
                    ? Results.Ok(await CourriersRevenus.DecrireAsync(cn, null, lu, ct))
                    : Results.NotFound(new RefusGreffe($"« {courrier} » n'est ni un numéro de demande ni un numéro de recommandé de ce greffe."));
            }));

        groupe.MapPost(RoutesRecommandes.Npai, (string greffe, TraitementNpai traitement, HttpContext http, CatalogueGreffes c, ServiceDroits droits,
                                                BaseRig commune, DistributeurNumeros numeros, TimeProvider horloge, CancellationToken ct)
            => ModuleEcransMain.SurLaBase(c, greffe, ct, async cn =>
            {
                if (await droits.AppelantAsync(http, commune, cn, ct) is not { } moi) return Inconnu();
                if (await NonAutorise(http, droits, commune, moi, RoutesRecommandes.FonctionNpai, ct) is { } refus) return refus;
                if (await HorlogeGreffe.MaintenantAsync(c, greffe, horloge, ct) is not { } maintenant) return HorlogeGreffe.SansHeure(greffe);
                var geste = new GesteEcran(TypeGeste.Agir, [], new Dictionary<string, string>()) { Nom = "Traiter le courrier revenu" };
                return Rendre(await EcrivainsEcrans.JouerAsync(CourriersRevenus.Ecran, nameof(CourriersRevenus),
                    (g, jeton) => CourriersRevenus.TraiterAsync(g, greffe, traitement, jeton), cn, geste, moi, maintenant, numeros, ct));
            }));
    }

    /// <summary>Le jour d'une adresse (aaaa-mm-jj) ; null s'il ne se lit pas.</summary>
    private static DateTime? Jour(string jour)
        => DateTime.TryParseExact(jour.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var j) ? j : null;

    private static IResult Rendre(ResultatGeste resultat)
        => resultat.Fait ? Results.Ok(resultat) : Results.Json(resultat, statusCode: StatusCodes.Status422UnprocessableEntity);

    private static async Task<IResult?> NonAutorise(HttpContext http, ServiceDroits droits, BaseRig commune, Appelant moi, string fonction, CancellationToken ct)
        => (await droits.VerifierAsync(http, commune, moi, fonction, ct)).Autorise
            ? null
            : Results.Json(new RefusGreffe(EditionsEtatsV2.NonAutorise(fonction)), statusCode: StatusCodes.Status403Forbidden);

    private static IResult Inconnu()
        => Results.Json(new RefusGreffe("Agent inconnu dans la base de ce greffe."), statusCode: StatusCodes.Status403Forbidden);
}
