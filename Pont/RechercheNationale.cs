using System.Net.Http;
using System.Text.Json;
using RigV3.Contrats.Socle;

namespace RigV3Desktop.Pont;

// ============================================================
// « DANS TOUS LES GREFFES » : la recherche nationale dans la palette et la page « Recherche »
// (pilote plan-d1422f81, lot 3, 10/12/2026 ; mode d'emploi : docs/recherche-nationale.md).
//
// Avec le serveur, ce qui est tape (deux caracteres au moins) part vers la route
// /recherche/nationale/{greffe de la session} (Contrats/Socle/RechercheNationale.cs), qui cherche dans
// l'index des greffes que CE greffe a le droit de voir : le serveur decide, l'ecran n'en sait rien. Le
// modele est celui des dossiers RCS de la base (PlanTravailPalette.cs, ChercherDossierRcs) : appel
// asynchrone par ClientServeur, reponse gardee par texte, la palette redessinee a son arrivee, rien
// sans serveur.
//
// La page n'envoie PAS chaque touche : elle attend que la frappe se pose (250 ms, web/src/accueil/
// RechercheNationale.tsx) puis remonte « paletteNationale » avec le texte. Entre-temps la section dit
// « recherche en cours », jamais une liste vide.
//
// Index ou serveur injoignable : la section le dit en une ligne (Etat « indisponible »), jamais une
// section vide qui ferait croire a zero fiche. Retaper le texte relance la recherche.
//
// Le choix des greffes (tous, un, quelques-uns) est retenu d'une recherche a l'autre, pour la session ;
// les greffes offerts sont ceux que la route /greffes dit visibles.
// ============================================================

/// <summary>La section « Dans tous les greffes » de la palette et de la page « Recherche ».</summary>
/// <param name="Titre">Le choix des greffes : « Dans tous les greffes », « Dans 2 greffes », « Dans le greffe DEV ».</param>
/// <param name="Etat">attente (frappe pas encore posee, ou reponse pas encore arrivee), pret, indisponible.</param>
/// <param name="Motif">Indisponible : ce qui ne repond pas, en une ligne ; null sinon.</param>
/// <param name="Cause">Indisponible : la cause donnee par le serveur ou le reseau ; null sinon.</param>
/// <param name="Greffes">Les greffes visibles, coches ou non ; vide tant que le serveur ne les a pas dits.</param>
/// <param name="Fiches">Les fiches trouvees, la plus exacte d'abord (l'ordre du serveur).</param>
public sealed record NationalePaletteVue(string Titre, string Etat, string? Motif, string? Cause,
                                         GreffeNationalVue[] Greffes, FicheNationale[] Fiches);

/// <summary>Un greffe visible et s'il est interroge.</summary>
public sealed record GreffeNationalVue(string Code, bool Coche);

public sealed partial class SessionPlanTravail
{
    /// <summary>La derniere recherche nationale partie vers le serveur : un banc l'attend avant de relire la vue.</summary>
    public Task RechercheNationaleEnCours { get; private set; } = Task.CompletedTask;

    /// <summary>Une reponse de la route : les fiches, ou ce qui n'a pas repondu.</summary>
    private sealed record ReponseNationale(ResultatRechercheNationale? Resultat, string? Motif, string? Cause);

    /// <summary>Ce que la route a rendu pour chaque recherche (cle : greffe de session, greffes choisis, texte) ; null tant
    /// que sa reponse n'est pas arrivee.</summary>
    private readonly Dictionary<string, ReponseNationale?> NationalesCherchees = new(StringComparer.Ordinal);

    /// <summary>Les greffes visibles depuis le greffe de session (cle : ce greffe) ; null tant que le serveur n'a pas
    /// repondu. Sans reponse, la cle est oubliee : la recherche suivante les redemande.</summary>
    private readonly Dictionary<string, GreffesNationaux?> GreffesNationauxLus = new(StringComparer.Ordinal);

    /// <summary>Les greffes coches ; vide = tous les greffes visibles. Retenu d'une recherche a l'autre.</summary>
    private string[] GreffesChoisis = [];

    /// <summary>Les greffes visibles, si le serveur les a dits pour le greffe de session.</summary>
    private GreffesNationaux? Visibles(string greffe) => GreffesNationauxLus.GetValueOrDefault(greffe);

    /// <summary>Le choix retenu, rapporte aux greffes visibles : vide quand il les couvre tous.</summary>
    private string[] Choisis(string greffe)
    {
        if (Visibles(greffe) is not { } v) return GreffesChoisis;
        var codes = v.Visibles.Select(g => g.Greffe).ToArray();
        var gardes = GreffesChoisis.Where(codes.Contains).ToArray();
        return gardes.Length == codes.Length ? [] : gardes;
    }

    private static string CleNationale(string greffe, string[] choisis, string texte)
        => $"{greffe}|{string.Join(",", choisis)}|{texte}";

    /// <summary>« paletteNationale » : la frappe s'est posee sur ce texte ; il part vers la route s'il n'y est pas deja
    /// parti (une reponse en panne se redemande).</summary>
    private void ChercherNationale(string texteTape)
    {
        var texte = texteTape.Trim();
        if (Base() is not (var serveur, var greffe) || texte.Length < RoutesRechercheNationale.LongueurMin) return;
        var greffes = LireGreffesNationaux(serveur, greffe);
        RechercheNationaleEnCours = greffes;
        var choisis = Choisis(greffe);
        var cle = CleNationale(greffe, choisis, texte);
        if (NationalesCherchees.TryGetValue(cle, out var deja) && deja is not { Motif: not null }) return;
        // Une reponse en panne reste affichee jusqu'a la nouvelle : la ligne dit le dernier etat connu.
        if (deja is null) NationalesCherchees[cle] = null;
        RechercheNationaleEnCours = Task.WhenAll(greffes, LireNationaleAsync(serveur, greffe, texte, choisis, cle));
    }

    /// <summary>Lit la route, puis rejoue la reponse sur le fil de la page, qui redessine la palette.</summary>
    private async Task LireNationaleAsync(ClientServeur serveur, string greffe, string texte, string[] choisis, string cle)
    {
        ReponseNationale lue;
        try
        {
            var r = await serveur.LireAsync<ResultatRechercheNationale>(
                RoutesRechercheNationale.Pour(greffe, texte, greffes: choisis.Length == 0 ? null : choisis));
            lue = new ReponseNationale(r, null, null);
        }
        catch (ErreurServeur e)
        {
            lue = new ReponseNationale(null,
                e.CodeHttp == 503 ? "Recherche dans les greffes indisponible : l index ne repond pas"
                                  : $"Recherche dans les greffes indisponible : le serveur a refuse ({e.CodeHttp})",
                MotifDuServeur(e) ?? e.Message);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            lue = new ReponseNationale(null, "Recherche dans les greffes indisponible : le serveur ne repond pas", e.Message);
        }
        Planifier(() => NationalesCherchees[cle] = lue);
    }

    /// <summary>Le motif que le serveur met dans le corps d'un refus ({"motif": ...}) ; null sans corps lisible.</summary>
    private static string? MotifDuServeur(ErreurServeur e)
    {
        if (e.Corps is not { Length: > 0 } corps) return null;
        try { return JsonSerializer.Deserialize<RefusGreffe>(corps, new JsonSerializerOptions(JsonSerializerDefaults.Web))?.Motif; }
        catch (JsonException) { return null; }
    }

    /// <summary>Demande une fois les greffes visibles depuis le greffe de session (le choix offert) ; la lecture partie,
    /// ou une tache finie s'ils sont deja lus ou demandes.</summary>
    private Task LireGreffesNationaux(ClientServeur serveur, string greffe)
    {
        if (GreffesNationauxLus.ContainsKey(greffe)) return Task.CompletedTask;
        GreffesNationauxLus[greffe] = null;
        return LireGreffesNationauxAsync(serveur, greffe);
    }

    private async Task LireGreffesNationauxAsync(ClientServeur serveur, string greffe)
    {
        GreffesNationaux? lus;
        try { lus = await serveur.LireAsync<GreffesNationaux>(RoutesRechercheNationale.GreffesPour(greffe)); }
        catch (Exception e) when (e is ErreurServeur or HttpRequestException or TaskCanceledException) { lus = null; }
        Planifier(() =>
        {
            if (lus is null) GreffesNationauxLus.Remove(greffe);
            else GreffesNationauxLus[greffe] = lus;
        });
    }

    /// <summary>« paletteGreffes » : les greffes coches (vide = tous), retenus pour les recherches suivantes ; la recherche
    /// en cours repart aussitot sur ce choix.</summary>
    private void ChoisirGreffesNationaux(string[] codes, string texteCourant)
    {
        GreffesChoisis = [.. codes.Select(c => c.Trim().ToUpperInvariant()).Where(c => c.Length > 0).Distinct().Order(StringComparer.Ordinal)];
        ChercherNationale(texteCourant);
    }

    /// <summary>La section pour ce qui est tape ; null sans serveur ou sous deux caracteres.</summary>
    private NationalePaletteVue? VueNationale(string texte)
    {
        if (Base() is not (_, var greffe) || texte.Length < RoutesRechercheNationale.LongueurMin) return null;
        var choisis = Choisis(greffe);
        var visibles = Visibles(greffe)?.Visibles.Select(v => v.Greffe).ToArray() ?? [];
        GreffeNationalVue[] greffes = [.. visibles.Select(v => new GreffeNationalVue(v, choisis.Length == 0 || choisis.Contains(v)))];
        var titre = choisis.Length switch
        {
            0 when visibles.Length == 1 => $"Dans le greffe {visibles[0]}",
            0 => "Dans tous les greffes",
            1 => $"Dans le greffe {choisis[0]}",
            var n => $"Dans {n} greffes",
        };
        return NationalesCherchees.GetValueOrDefault(CleNationale(greffe, choisis, texte)) switch
        {
            { Resultat: { } r } => new(titre, "pret", null, null, greffes, [.. r.Fiches]),
            { Motif: { } motif, Cause: var cause } => new(titre, "indisponible", motif, cause, greffes, []),
            _ => new(titre, "attente", null, null, greffes, []),
        };
    }
}
