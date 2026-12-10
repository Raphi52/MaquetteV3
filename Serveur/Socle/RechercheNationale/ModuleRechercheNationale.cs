using RigV3.Contrats.Socle;
using RigV3.RechercheNationale;
using RigV3.Serveur.Socle.Comptes;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Identite;

namespace RigV3.Serveur.Socle.RechercheNationale;

/// <summary>
/// La recherche nationale (pilote, plan-d1422f81, lots 2 et 4) : une recherche souple dans les greffes que le greffe de la
/// session voit, la fiche la plus exacte d'abord, et les regles de qui voit quoi. Mode d'emploi : docs/recherche-nationale.md.
///
///  - GET /recherche/nationale/{greffe}?q=texte&amp;n=max&amp;depuis=k&amp;greffes=DEV,RECETTE : texte vide ou d'un caractere =
///    liste vide sans interroger l'index ; greffes = ceux demandes croises avec les greffes visibles
///    (<see cref="VisibiliteGreffes"/>), jamais au-dela, absent = tous les visibles, aucun visible parmi les demandes = 403 ;
///    index muet = 503 et sa cause, jamais une liste vide qui ferait croire a zero resultat ; n LIGNES a partir de la ligne
///    k, une par societe (greffe et SIREN) ou par fiche sans SIREN, regroupees par le serveur (lot 5,
///    <see cref="IndexNational.ChercherAsync"/>), avec le nombre total de lignes et s'il en reste apres (la page suivante) ;
///  - GET /recherche/nationale/{greffe}/greffes : les greffes visibles et leurs types, le choix offert a l'ecran ;
///  - GET et PUT /recherche/visibilite (lot 4) : la grille des regles, et leur modification (Amitel et administrateurs ; 403
///    sinon), chacune au journal des gestes de la base commune.
///
/// {greffe} est le greffe de la session : la politique <see cref="PolitiquesSocle.AgentAdmis"/> y juge l'agent dans la base
/// de CE greffe (403 s'il n'y est pas admis, 404 hors catalogue) ; l'ecran ne peut donc pas chercher au nom d'un autre. Les
/// routes des regles n'ont pas de greffe : l'agent y est juge dans la base commune, celle des regles.
/// </summary>
internal sealed class ModuleRechercheNationale : IModuleServeur
{
    public void Inscrire(IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton(new IndexNational(configuration));
        services.AddSingleton(new VisibiliteNationale(configuration));
        services.AddSingleton<VisibiliteGreffes>();
    }

    public void Brancher(IEndpointRouteBuilder routes)
    {
        routes.MapGet(RoutesRechercheNationale.Recherche, Chercher).RequireAuthorization(PolitiquesSocle.AgentAdmis);
        routes.MapGet(RoutesRechercheNationale.Greffes, Greffes).RequireAuthorization(PolitiquesSocle.AgentAdmis);
        routes.MapGet(RoutesRechercheNationale.Visibilite, LireRegles).RequireAuthorization(PolitiquesSocle.AgentAdmis);
        routes.MapPut(RoutesRechercheNationale.Visibilite, ModifierRegles).RequireAuthorization(PolitiquesSocle.AgentAdmis);
    }

    private static async Task<IResult> Chercher(string greffe, string? q, int? n, int? depuis, string? greffes, CatalogueGreffes catalogue,
                                                VisibiliteNationale noms, VisibiliteGreffes regles, IndexNational index, CancellationToken ct)
    {
        if (await catalogue.LireAsync(greffe, ct) is not { } fiche) return ReponseGreffeNonOuvert.Pour(new GreffeInconnu(greffe));
        var visibles = await regles.PourAsync(noms.NomDansIndex(fiche), ct);
        var demandes = (greffes ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(g => g.ToUpperInvariant()).ToHashSet();
        var interroges = demandes.Count == 0 ? visibles : [.. visibles.Where(v => demandes.Contains(v.Greffe))];
        if (interroges.Count == 0)
            return Results.Json(new RefusGreffe(
                    $"Aucun des greffes demandes ({greffes}) n'est visible depuis le greffe {visibles[0].Greffe} ; visibles : {string.Join(", ", visibles.Select(v => v.Greffe))}."),
                statusCode: StatusCodes.Status403Forbidden);
        var nomsInterroges = interroges.Select(v => v.Greffe).ToList();

        var texte = (q ?? "").Trim();
        if (texte.Length < RoutesRechercheNationale.LongueurMin) return Results.Ok(new ResultatRechercheNationale(texte, nomsInterroges, []));

        var taille = Math.Clamp(n ?? RoutesRechercheNationale.FichesParDefaut, 1, RoutesRechercheNationale.FichesMax);
        // Une ligne commence au plus tard a la derniere fiche que le moteur rend : au-dela, rien a lire.
        var premiere = Math.Clamp(depuis ?? 0, 0, IndexNational.FenetreMax);
        try
        {
            // n LIGNES a partir de la ligne « depuis », regroupees par societe (lot 5) ; le filtre des droits est dans la
            // requete, et repasse fiche par fiche avant tout regroupement (IndexNational.ChercherAsync). Le total, en meme temps.
            var page = index.ChercherAsync(texte, premiere, taille, interroges, ct);
            var total = index.CompterAsync(texte, interroges, ct);
            await Task.WhenAll(page, total);
            return Results.Ok(new ResultatRechercheNationale(texte, nomsInterroges, page.Result.Lignes,
                total.Result.Lignes, total.Result.Estime, page.Result.Suite));
        }
        catch (IndexNationalInjoignable e)
        {
            return Results.Json(new RefusGreffe(e.Message), statusCode: StatusCodes.Status503ServiceUnavailable);
        }
    }

    private static async Task<IResult> Greffes(string greffe, CatalogueGreffes catalogue, VisibiliteNationale noms, VisibiliteGreffes regles,
                                               CancellationToken ct)
    {
        if (await catalogue.LireAsync(greffe, ct) is not { } fiche) return ReponseGreffeNonOuvert.Pour(new GreffeInconnu(greffe));
        var nom = noms.NomDansIndex(fiche);
        return Results.Ok(new GreffesNationaux(nom, [.. (await regles.PourAsync(nom, ct)).Select(VisibiliteNationale.PourEcran)]));
    }

    private static async Task<IResult> LireRegles(HttpContext http, ServiceDroits droits, BaseRig b, VisibiliteGreffes regles,
                                                  IndexNational index, CancellationToken ct)
        => await MatriceAsync(await droits.AppelantAsync(http, b, ct), regles, index, ct);

    // Le droit d'abord : un refus n'interroge ni l'index ni les regles, et n'ecrit rien. Puis chaque paire, lue en entier avant
    // la premiere ecriture : une seule paire illisible refuse toute la saisie (400), rien n'est ecrit.
    private static async Task<IResult> ModifierRegles(SaisieVisibilite saisie, HttpContext http, ServiceDroits droits, BaseRig b,
                                                      VisibiliteGreffes regles, IndexNational index, CancellationToken ct)
    {
        if (await droits.AppelantAsync(http, b, ct) is not { } moi)
            return Refus(StatusCodes.Status401Unauthorized,
                "Modification refusee : la requete n'a pas d'agent reconnu dans la base commune, son auteur ne serait pas garde.");
        if (!VisibiliteGreffes.PeutModifier(moi))
            return Refus(StatusCodes.Status403Forbidden,
                $"Modification refusee : le compte {moi.CompteWindows} ne regle pas qui voit quoi (il faut etre {VisibiliteGreffes.QuiPeutModifier}).");
        if (saisie.Regles is not { Count: > 0 })
            return Refus(StatusCodes.Status400BadRequest, "Aucune regle a modifier.");

        IReadOnlyList<string> greffes;
        try { greffes = await index.GreffesAsync(ct); }
        catch (IndexNationalInjoignable e) { return Refus(StatusCodes.Status503ServiceUnavailable, e.Message); }
        var connus = greffes.Concat((await regles.ListerAsync(ct)).SelectMany(r => new[] { r.QuiCherche, r.Vu })).ToHashSet();

        var lues = new List<ReglageVisibilite>();
        foreach (var r in saisie.Regles)
        {
            var quiCherche = (r.QuiCherche ?? "").Trim().ToUpperInvariant();
            var vu = (r.Vu ?? "").Trim().ToUpperInvariant();
            var types = (r.Types ?? []).Select(t => (t ?? "").Trim().ToLowerInvariant()).Distinct().ToList();
            var paire = $"{quiCherche} -> {vu}";
            if (!connus.Contains(quiCherche) || !connus.Contains(vu))
                return Refus(StatusCodes.Status400BadRequest,
                    $"Regle {paire} : greffe inconnu de l'index ; greffes connus : {string.Join(", ", connus.Order(StringComparer.Ordinal))}.");
            if (quiCherche == vu)
                return Refus(StatusCodes.Status400BadRequest,
                    $"Regle {paire} : un greffe voit toujours le sien en entier, cette case ne se regle pas.");
            if (types.FirstOrDefault(t => !AnalyseurIndex.Types.Contains(t)) is { } inconnu)
                return Refus(StatusCodes.Status400BadRequest,
                    $"Regle {paire} : type de fiche « {inconnu} » inconnu ; types : {string.Join(", ", AnalyseurIndex.Types)}.");
            if (lues.Any(l => l.QuiCherche == quiCherche && l.Vu == vu))
                return Refus(StatusCodes.Status400BadRequest, $"Regle {paire} : donnee deux fois dans la meme saisie.");
            lues.Add(new ReglageVisibilite(quiCherche, vu, types));
        }

        await regles.ModifierAsync(moi, saisie.Ecran, lues, ct);
        return await MatriceAsync(moi, regles, index, ct);
    }

    /// <summary>La grille : les greffes de l'index (et ceux qu'une regle nomme encore), les regles, les types par groupe, et ce
    /// que l'agent <paramref name="moi"/> peut en faire. 503 si l'index ne dit pas ses greffes.</summary>
    private static async Task<IResult> MatriceAsync(Appelant? moi, VisibiliteGreffes regles, IndexNational index, CancellationToken ct)
    {
        IReadOnlyList<string> greffes;
        try { greffes = await index.GreffesAsync(ct); }
        catch (IndexNationalInjoignable e) { return Refus(StatusCodes.Status503ServiceUnavailable, e.Message); }
        var lues = await regles.ListerAsync(ct);
        var tous = greffes.Concat(lues.SelectMany(r => new[] { r.QuiCherche, r.Vu })).Distinct().Order(StringComparer.Ordinal).ToList();
        return Results.Ok(new MatriceVisibilite(tous, lues, VisibiliteGreffes.Familles,
            moi is not null && VisibiliteGreffes.PeutModifier(moi), VisibiliteGreffes.QuiPeutModifier));
    }

    private static IResult Refus(int statut, string motif) => Results.Json(new RefusGreffe(motif), statusCode: statut);
}
