using RigV3.Contrats.Socle;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Identite;

namespace RigV3.Serveur.Socle.RechercheNationale;

/// <summary>
/// La recherche nationale (pilote, plan-d1422f81, lot 2) : une recherche souple dans les greffes que le greffe de la session
/// voit, la fiche la plus exacte d'abord. Mode d'emploi : docs/recherche-nationale.md.
///
///  - GET /recherche/nationale/{greffe}?q=texte&amp;n=max&amp;greffes=DEV,RECETTE : texte vide ou d'un caractere = liste vide
///    sans interroger l'index ; greffes = ceux demandes croises avec les greffes visibles (<see cref="VisibiliteNationale"/>),
///    jamais au-dela, absent = tous les visibles, aucun visible parmi les demandes = 403 ; index muet = 503 et sa cause,
///    jamais une liste vide qui ferait croire a zero resultat ;
///  - GET /recherche/nationale/{greffe}/greffes : les greffes visibles et leurs types, le choix offert a l'ecran.
///
/// {greffe} est le greffe de la session : la politique <see cref="PolitiquesSocle.AgentAdmis"/> y juge l'agent dans la base
/// de CE greffe (403 s'il n'y est pas admis, 404 hors catalogue) ; l'ecran ne peut donc pas chercher au nom d'un autre.
/// </summary>
internal sealed class ModuleRechercheNationale : IModuleServeur
{
    public void Inscrire(IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton(new IndexNational(configuration));
        services.AddSingleton(new VisibiliteNationale(configuration));
    }

    public void Brancher(IEndpointRouteBuilder routes)
    {
        routes.MapGet(RoutesRechercheNationale.Recherche, Chercher).RequireAuthorization(PolitiquesSocle.AgentAdmis);
        routes.MapGet(RoutesRechercheNationale.Greffes, Greffes).RequireAuthorization(PolitiquesSocle.AgentAdmis);
    }

    private static async Task<IResult> Chercher(string greffe, string? q, int? n, string? greffes, CatalogueGreffes catalogue,
                                                VisibiliteNationale visibilite, IndexNational index, CancellationToken ct)
    {
        if (await catalogue.LireAsync(greffe, ct) is not { } fiche) return ReponseGreffeNonOuvert.Pour(new GreffeInconnu(greffe));
        var visibles = visibilite.Pour(visibilite.NomDansIndex(fiche));
        var demandes = (greffes ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(g => g.ToUpperInvariant()).ToHashSet();
        var interroges = demandes.Count == 0 ? visibles : [.. visibles.Where(v => demandes.Contains(v.Greffe))];
        if (interroges.Count == 0)
            return Results.Json(new RefusGreffe(
                    $"Aucun des greffes demandes ({greffes}) n'est visible depuis le greffe {visibles[0].Greffe} ; visibles : {string.Join(", ", visibles.Select(v => v.Greffe))}."),
                statusCode: StatusCodes.Status403Forbidden);
        var noms = interroges.Select(v => v.Greffe).ToList();

        var texte = (q ?? "").Trim();
        if (texte.Length < RoutesRechercheNationale.LongueurMin) return Results.Ok(new ResultatRechercheNationale(texte, noms, []));

        var taille = Math.Clamp(n ?? RoutesRechercheNationale.FichesParDefaut, 1, RoutesRechercheNationale.FichesMax);
        try
        {
            var resultats = await index.ChercherAsync(texte, taille, interroges, ct);
            // Le filtre est dans la requete ; celui-ci tient la promesse a la sortie du serveur, quoi que rende le moteur.
            var fiches = resultats.Where(r => VisibiliteNationale.Laisse(interroges, r.Greffe, r.Type))
                .Select(r => new FicheNationale(r.Id, r.Greffe, r.Type, r.Libelle, r.Siren, r.Numero, r.Ville, r.Correspondance))
                .ToList();
            return Results.Ok(new ResultatRechercheNationale(texte, noms, fiches));
        }
        catch (IndexNationalInjoignable e)
        {
            return Results.Json(new RefusGreffe(e.Message), statusCode: StatusCodes.Status503ServiceUnavailable);
        }
    }

    private static async Task<IResult> Greffes(string greffe, CatalogueGreffes catalogue, VisibiliteNationale visibilite, CancellationToken ct)
    {
        if (await catalogue.LireAsync(greffe, ct) is not { } fiche) return ReponseGreffeNonOuvert.Pour(new GreffeInconnu(greffe));
        var nom = visibilite.NomDansIndex(fiche);
        return Results.Ok(new GreffesNationaux(nom, [.. visibilite.Pour(nom).Select(VisibiliteNationale.PourEcran)]));
    }
}
