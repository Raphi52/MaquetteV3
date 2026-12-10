using System.Net.Http;
using System.Text.Json;
using RigV3.Contrats.Socle;

namespace RigV3Desktop.Pont;

// ============================================================
// « QUI VOIT QUOI » (PROC_VISIBILITE_RECHERCHE) : ecran NEUF de la V3 (pilote plan-d1422f81, lot 4, 10/12/2026 ; mode
// d'emploi : docs/recherche-nationale.md). RIG v2 n'a pas de recherche dans les autres greffes, donc pas d'ecran a lui.
//
// La grille des regles de la recherche « Dans tous les greffes » : ce que chaque greffe (en ligne) voit des autres (en
// colonne). Elle est lue et ecrite par le serveur (GET et PUT /recherche/visibilite, Contrats/Socle/RechercheNationale.cs),
// qui seul decide : qui peut modifier (Amitel et administrateurs), ce qu'une regle peut dire (jamais son propre greffe,
// des types connus), et le journal des gestes. Ce pont ne recopie aucune de ces regles : il rend la grille, ou la raison
// d'un refus telle que le serveur l'a dite. Sans serveur : rien a montrer, et l'ecran le dit.
// ============================================================

/// <summary>Ce que l'ecran montre.</summary>
/// <param name="Etat">pret (la grille est la), sans-serveur, indisponible (le serveur ou l'index ne repond pas).</param>
/// <param name="Motif">Sans serveur ou indisponible : pourquoi, en une phrase ; null sinon.</param>
/// <param name="Matrice">La grille lue (ou relue apres une modification) ; null sans elle.</param>
/// <param name="Refus">Une modification refusee par le serveur : son motif ; la grille est alors relue telle qu'elle est.</param>
public sealed record VueVisibilite(string Etat, string? Motif, MatriceVisibilite? Matrice, string? Refus);

public static class EcranVisibiliteRecherche
{
    /// <summary>Le code de l'ecran (sans fiche V2 : MenuGestesCheck le range dans ses ecrans neufs).</summary>
    public const string Code = "PROC_VISIBILITE_RECHERCHE";

    /// <summary>Le nom de l'ecran (menu, catalogue des ecrans, journal des gestes).</summary>
    public const string NomEcran = "Qui voit quoi";

    public const string Pret = "pret", SansServeur = "sans-serveur", Indisponible = "indisponible";

    public const string MotifSansServeur =
        "Sans serveur RIG : les règles de la recherche dans les greffes vivent dans la base commune, rien à montrer ici.";

    [JSInvokable("EcranVisibiliteRecherche.Lire")]
    public static Task<VueVisibilite> Lire() => LireAsync(ClientServeur.Actif);

    [JSInvokable("EcranVisibiliteRecherche.Modifier")]
    public static Task<VueVisibilite> Modifier(ReglageVisibilite[] regles) => ModifierAsync(ClientServeur.Actif, regles);

    /// <summary>La grille telle que le serveur la rend.</summary>
    public static async Task<VueVisibilite> LireAsync(ClientServeur? serveur, CancellationToken ct = default)
    {
        if (serveur is null) return new VueVisibilite(SansServeur, MotifSansServeur, null, null);
        try
        {
            return new VueVisibilite(Pret, null, await serveur.LireAsync<MatriceVisibilite>(RoutesRechercheNationale.Visibilite, ct), null);
        }
        catch (ErreurServeur e) { return new VueVisibilite(Indisponible, Indispo(e), null, null); }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            return new VueVisibilite(Indisponible, $"Le serveur RIG ne répond pas ({e.Message}).", null, null);
        }
    }

    /// <summary>Remplace les <paramref name="regles"/> (toutes, ou aucune) et rend la grille relue. Un refus du serveur (droit,
    /// regle illisible) rend la grille telle qu'elle est, avec son motif.</summary>
    public static async Task<VueVisibilite> ModifierAsync(ClientServeur? serveur, ReglageVisibilite[] regles, CancellationToken ct = default)
    {
        if (serveur is null) return new VueVisibilite(SansServeur, MotifSansServeur, null, null);
        try
        {
            var matrice = await serveur.ModifierAsync<SaisieVisibilite, MatriceVisibilite>(RoutesRechercheNationale.Visibilite,
                new SaisieVisibilite(regles, NomEcran), ct);
            return new VueVisibilite(Pret, null, matrice, null);
        }
        catch (ErreurServeur e) when (e.CodeHttp is 400 or 401 or 403)
        {
            var relue = await LireAsync(serveur, ct);
            return relue with { Refus = MotifDuServeur(e) ?? e.Message };
        }
        catch (ErreurServeur e) { return new VueVisibilite(Indisponible, Indispo(e), null, null); }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            return new VueVisibilite(Indisponible, $"Le serveur RIG ne répond pas ({e.Message}).", null, null);
        }
    }

    private static string Indispo(ErreurServeur e)
        => e.CodeHttp == 503
            ? $"L'index de la recherche dans les greffes ne répond pas : {MotifDuServeur(e) ?? e.Message}"
            : $"Le serveur a refusé ({e.CodeHttp}) : {MotifDuServeur(e) ?? e.Message}";

    /// <summary>Le motif que le serveur met dans le corps d'un refus ({"motif": ...}) ; null sans corps lisible.</summary>
    private static string? MotifDuServeur(ErreurServeur e)
    {
        if (e.Corps is not { Length: > 0 } corps) return null;
        try { return JsonSerializer.Deserialize<RefusGreffe>(corps, new JsonSerializerOptions(JsonSerializerDefaults.Web))?.Motif; }
        catch (JsonException) { return null; }
    }
}
