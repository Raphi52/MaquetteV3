using System.Globalization;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Numerotation.Compteur;
using RigV3.Serveur.Socle.Comptes;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;
using RigV3.Serveur.Socle.Exploitation;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Identite;

namespace RigV3.Serveur.Socle.Editions.Suivi;

/// <summary>
/// Les routes du SUIVI DES DOCUMENTS PRODUITS d'un greffe (SED-003, SED-013 ; lot 12 du plan-78e3a1ea) : sur la base V3 du greffe de l'adresse
/// ouverte par le catalogue commun (aucun repli), l'agent admis (PolitiquesSocle.AgentAdmis), identifie dans la base du greffe et porteur de
/// la fonction de RIG v2 de la « File des éditions » (RoutesEditionsSuivi.Fonction, POOL_EDIT). Chaque geste s'ecrit dans UNE transaction et
/// trace au journal des gestes (EcrivainsEcrans.JouerAsync) ; la liste est une lecture. Le document s'ouvre par la route du document produit
/// (RoutesEcransGeneres.DocumentEdition).
/// </summary>
internal sealed class ModuleSuiviEditions : IModuleServeur
{
    public void Brancher(IEndpointRouteBuilder routes)
    {
        var groupe = routes.MapGroup(string.Empty).RequireAuthorization(PolitiquesSocle.AgentAdmis);

        groupe.MapGet(RoutesEditionsSuivi.Liste, (string greffe, string? numero, string? libelle, string? destinataire, string? du, string? au, bool? mes,
                                                  bool? supprimees, HttpContext http, CatalogueGreffes c, ServiceDroits droits, BaseRig commune,
                                                  CancellationToken ct)
            => ModuleEcransMain.SurLaBase(c, greffe, ct, async cn =>
            {
                if (await droits.AppelantAsync(http, commune, cn, ct) is not { } moi) return Inconnu();
                if (await NonAutorise(http, droits, commune, moi, ct) is { } refus) return refus;
                if (!Jour(du, out var debut)) return Results.BadRequest(new RefusGreffe($"« {du} » n'est pas une date (aaaa-mm-jj)."));
                if (!Jour(au, out var fin)) return Results.BadRequest(new RefusGreffe($"« {au} » n'est pas une date (aaaa-mm-jj)."));
                var criteres = new CriteresSuivi(numero, libelle, destinataire, debut, fin, mes == true, supprimees == true);
                return Results.Ok(await LectureDocumentsProduits.LireAsync(cn, criteres, moi.CompteWindows, RoutesEditionsSuivi.Plafond, ct));
            }));

        groupe.MapPost(RoutesEditionsSuivi.Reediter, (string greffe, ReeditionDocument demande, HttpContext http, CatalogueGreffes c, ServiceDroits droits,
                                                      BaseRig commune, DistributeurNumeros numeros, TimeProvider horloge, CancellationToken ct)
            => Geste(http, c, droits, commune, numeros, horloge, greffe, TypeGeste.Creer, "Rééditer",
                     (g, jeton) => GestesDocumentsProduits.ReediterAsync(g, greffe, demande, jeton), ct));

        groupe.MapPost(RoutesEditionsSuivi.Supprimer, (string greffe, DocumentSuivi demande, HttpContext http, CatalogueGreffes c, ServiceDroits droits,
                                                       BaseRig commune, DistributeurNumeros numeros, TimeProvider horloge, CancellationToken ct)
            => Geste(http, c, droits, commune, numeros, horloge, greffe, TypeGeste.Supprimer, "Supprimer une édition",
                     (g, jeton) => GestesDocumentsProduits.SupprimerAsync(g, demande.Id, jeton), ct));

        groupe.MapPost(RoutesEditionsSuivi.Restaurer, (string greffe, DocumentSuivi demande, HttpContext http, CatalogueGreffes c, ServiceDroits droits,
                                                       BaseRig commune, DistributeurNumeros numeros, TimeProvider horloge, CancellationToken ct)
            => Geste(http, c, droits, commune, numeros, horloge, greffe, TypeGeste.Creer, "Restaurer une édition supprimée",
                     (g, jeton) => GestesDocumentsProduits.RestaurerAsync(g, demande.Id, jeton), ct));

        groupe.MapPost(RoutesEditionsSuivi.Pivoter, (string greffe, RotationPage demande, HttpContext http, CatalogueGreffes c, ServiceDroits droits,
                                                     BaseRig commune, DistributeurNumeros numeros, TimeProvider horloge, CancellationToken ct)
            => Geste(http, c, droits, commune, numeros, horloge, greffe, TypeGeste.Modifier, "Pivoter une page",
                     (g, jeton) => GestesDocumentsProduits.PivoterAsync(g, demande, jeton), ct));
    }

    /// <summary>Un geste du suivi : l'agent, son droit, puis le geste dans sa transaction ; 200 fait, 422 refuse (rien d'ecrit), 403 sans droit.</summary>
    private static Task<IResult> Geste(HttpContext http, CatalogueGreffes c, ServiceDroits droits, BaseRig commune, DistributeurNumeros numeros,
                                       TimeProvider horloge, string greffe, TypeGeste type, string nom, Func<GesteEnCours, CancellationToken, Task<IssueGeste>> jouer,
                                       CancellationToken ct)
        => ModuleEcransMain.SurLaBase(c, greffe, ct, async cn =>
        {
            if (await droits.AppelantAsync(http, commune, cn, ct) is not { } moi) return Inconnu();
            if (await NonAutorise(http, droits, commune, moi, ct) is { } refus) return refus;
            // Le geste est date a l'heure du greffe (SED-015 CA05), pas a celle du serveur.
            if (await HorlogeGreffe.MaintenantAsync(c, greffe, horloge, ct) is not { } maintenant) return HorlogeGreffe.SansHeure(greffe);
            var geste = new GesteEcran(type, [], new Dictionary<string, string>()) { Nom = nom };
            var resultat = await EcrivainsEcrans.JouerAsync(GestesDocumentsProduits.Ecran, nameof(GestesDocumentsProduits), jouer, cn, geste, moi,
                                                            maintenant, numeros, ct);
            return resultat.Fait ? Results.Ok(resultat) : Results.Json(resultat, statusCode: StatusCodes.Status422UnprocessableEntity);
        });

    /// <summary>Une date d'adresse (aaaa-mm-jj) ; vide : aucune. Faux si elle ne se lit pas.</summary>
    private static bool Jour(string? texte, out DateOnly? jour)
    {
        jour = null;
        if (string.IsNullOrWhiteSpace(texte)) return true;
        if (!DateOnly.TryParseExact(texte.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var j)) return false;
        jour = j;
        return true;
    }

    private static async Task<IResult?> NonAutorise(HttpContext http, ServiceDroits droits, BaseRig commune, Appelant moi, CancellationToken ct)
        => (await droits.VerifierAsync(http, commune, moi, RoutesEditionsSuivi.Fonction, ct)).Autorise
            ? null
            : Results.Json(new RefusGreffe(EditionsEtatsV2.NonAutorise(RoutesEditionsSuivi.Fonction)), statusCode: StatusCodes.Status403Forbidden);

    private static IResult Inconnu()
        => Results.Json(new RefusGreffe("Agent inconnu dans la base de ce greffe."), statusCode: StatusCodes.Status403Forbidden);
}
