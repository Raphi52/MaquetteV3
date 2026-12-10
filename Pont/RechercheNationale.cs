using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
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
//
// TOUT, PAGE PAR PAGE (10/12/2026) : la route rend PageNationale lignes et le nombre total ; la page
// remonte « paletteNationaleSuite » quand le bas de la liste arrive a l'ecran, et les lignes suivantes
// (depuis = celles deja la) s'ajoutent a la fin. Une suite en panne garde les lignes deja la et le dit.
// ============================================================

/// <summary>La section « Dans tous les greffes » de la palette et de la page « Recherche ».</summary>
/// <param name="Titre">Le choix des greffes : « Dans tous les greffes », « Dans 2 greffes », « Dans le greffe DEV ».</param>
/// <param name="Etat">attente (frappe pas encore posee, ou reponse pas encore arrivee), pret, indisponible.</param>
/// <param name="Motif">Indisponible : ce qui ne repond pas, en une ligne ; null sinon.</param>
/// <param name="Cause">Indisponible : la cause donnee par le serveur ou le reseau ; null sinon.</param>
/// <param name="Greffes">Les greffes visibles, coches ou non ; vide tant que le serveur ne les a pas dits.</param>
/// <param name="Fiches">Les lignes chargees jusqu'ici, la plus exacte d'abord (l'ordre du serveur).</param>
/// <param name="Total">Pret : le nombre de lignes qui repondent, toutes pages comprises ; 0 sinon.</param>
/// <param name="TotalEstime">Le total est une estimation du moteur : l'ecran dit « environ ».</param>
/// <param name="Suite">D'autres lignes peuvent etre chargees (« paletteNationaleSuite »).</param>
/// <param name="SuiteEnCours">Elles sont demandees, pas encore arrivees.</param>
/// <param name="MotifSuite">La derniere suite n'est pas arrivee : pourquoi, en une ligne ; null sinon.</param>
public sealed record NationalePaletteVue(string Titre, string Etat, string? Motif, string? Cause,
                                         GreffeNationalVue[] Greffes, FicheNationale[] Fiches,
                                         int Total = 0, bool TotalEstime = false, bool Suite = false,
                                         bool SuiteEnCours = false, string? MotifSuite = null);

/// <summary>Un greffe visible et s'il est interroge.</summary>
public sealed record GreffeNationalVue(string Code, bool Coche);

public sealed partial class SessionPlanTravail
{
    /// <summary>La derniere recherche nationale partie vers le serveur : un banc l'attend avant de relire la vue.</summary>
    public Task RechercheNationaleEnCours { get; private set; } = Task.CompletedTask;

    /// <summary>Lignes demandees a chaque appel de la route : la premiere page, puis chaque suite.</summary>
    public const int PageNationale = 50;

    /// <summary>Une reponse de la route : les fiches (toutes les pages arrivees), ou ce qui n'a pas repondu ; et ou en est la
    /// suite.</summary>
    private sealed record ReponseNationale(ResultatRechercheNationale? Resultat, string? Motif, string? Cause,
                                           bool SuiteEnCours = false, string? MotifSuite = null);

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

    /// <summary>Lit la premiere page, puis rejoue la reponse sur le fil de la page, qui redessine la palette.</summary>
    private async Task LireNationaleAsync(ClientServeur serveur, string greffe, string texte, string[] choisis, string cle)
    {
        var lue = await LireRouteNationaleAsync(serveur, greffe, texte, choisis, 0);
        Planifier(() => NationalesCherchees[cle] = lue);
    }

    /// <summary>« paletteNationaleSuite » : le bas de la liste est a l'ecran ; les lignes suivantes de la recherche en cours
    /// partent vers la route, si elle en a et qu'elles ne sont pas deja demandees.</summary>
    private void ChargerSuiteNationale(string texteCourant)
    {
        var texte = texteCourant.Trim();
        if (Base() is not (var serveur, var greffe) || texte.Length < RoutesRechercheNationale.LongueurMin) return;
        var choisis = Choisis(greffe);
        var cle = CleNationale(greffe, choisis, texte);
        if (NationalesCherchees.GetValueOrDefault(cle) is not { Resultat: { Suite: true } avant, SuiteEnCours: false } deja) return;
        NationalesCherchees[cle] = deja with { SuiteEnCours = true, MotifSuite = null };
        RechercheNationaleEnCours = LireSuiteNationaleAsync(serveur, greffe, texte, choisis, cle, avant.Fiches.Count);
    }

    /// <summary>Lit la page qui commence a la ligne <paramref name="depuis"/> et l'ajoute aux lignes deja la ; une suite en
    /// panne les garde et dit pourquoi. Une recherche relancee entre-temps (lignes changees) ignore cette page.</summary>
    private async Task LireSuiteNationaleAsync(ClientServeur serveur, string greffe, string texte, string[] choisis, string cle, int depuis)
    {
        var lue = await LireRouteNationaleAsync(serveur, greffe, texte, choisis, depuis);
        Planifier(() =>
        {
            if (NationalesCherchees.GetValueOrDefault(cle) is not { Resultat: { } avant } deja || avant.Fiches.Count != depuis) return;
            NationalesCherchees[cle] = lue.Resultat is { } r
                ? deja with
                {
                    Resultat = avant with { Fiches = [.. avant.Fiches, .. r.Fiches], Total = r.Total, TotalEstime = r.TotalEstime, Suite = r.Suite },
                    SuiteEnCours = false,
                    MotifSuite = null,
                }
                : deja with { SuiteEnCours = false, MotifSuite = lue.Motif };
        });
    }

    /// <summary>Une page de la route : <see cref="PageNationale"/> lignes a partir de <paramref name="depuis"/>, ou ce qui n'a
    /// pas repondu.</summary>
    private static async Task<ReponseNationale> LireRouteNationaleAsync(ClientServeur serveur, string greffe, string texte, string[] choisis, int depuis)
    {
        try
        {
            var r = await serveur.LireAsync<ResultatRechercheNationale>(
                RoutesRechercheNationale.Pour(greffe, texte, PageNationale, choisis.Length == 0 ? null : choisis, depuis));
            return new ReponseNationale(r, null, null);
        }
        catch (ErreurServeur e)
        {
            return new ReponseNationale(null,
                e.CodeHttp == 503 ? "Recherche dans les greffes indisponible : l index ne repond pas"
                                  : $"Recherche dans les greffes indisponible : le serveur a refuse ({e.CodeHttp})",
                MotifDuServeur(e) ?? e.Message);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            return new ReponseNationale(null, "Recherche dans les greffes indisponible : le serveur ne repond pas", e.Message);
        }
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
            // Un total plus petit que les lignes deja la : un serveur d'avant les pages, qui ne le dit pas (0).
            { Resultat: { } r } n => new(titre, "pret", null, null, greffes, [.. r.Fiches], Math.Max(r.Total, r.Fiches.Count),
                r.TotalEstime, r.Suite, n.SuiteEnCours, n.MotifSuite),
            { Motif: { } motif, Cause: var cause } => new(titre, "indisponible", motif, cause, greffes, []),
            _ => new(titre, "attente", null, null, greffes, []),
        };
    }

    // ---- Ouvrir le dossier d'une ligne (10/12/2026) ----
    // Chercher « martin » puis cliquer la premiere ligne ne faisait que copier son SIREN : une ligne qui porte un numero
    // ouvre maintenant SON dossier (« paletteFiche », web/src/accueil/RechercheNationale.tsx, clicFiche), au nom, au
    // SIREN et au numero que la ligne montre.
    //   - Une ligne du greffe de la session avec un numero de gestion : c'est un dossier RCS de sa base, retenu comme
    //     celui que trouve un numero tape (AffairesOuvertes.OuvrirDeLaBase) ; ses editions en attente se lisent.
    //   - Une ligne d'un AUTRE greffe : le dossier s'ouvre pour la session, sans etre retenu ni rapproche de la base du
    //     greffe de la session -- ses editions sont dans un autre greffe, « Envoyer » ecrirait dans la mauvaise base.
    //     Limite : les onglets se rangent par numero ; un dossier du greffe de la session au meme numero passe devant
    //     (DossierDeNumero), et apres un redemarrage l'onglet ne connait plus que le numero.
    //   - Une partie ou un dossier judiciaire (son numero est un n° de role ou de dossier) : une AFFAIRE JUDICIAIRE (type
    //     JUD, sans dossier RCS, comme celles du fonds), jamais rapprochee d'un dossier RCS -- c'est le TYPE de la ligne
    //     qui en decide : un n° de role « 2026J00087 » a la forme d'un numero de gestion.
    // Les lignes sans numero ne viennent pas ici : la page recentre la recherche sur leur SIREN (ouvrirFiche).

    /// <summary>Les types de ligne dont le numero est un n° de role ou de dossier judiciaire (index national).</summary>
    private static readonly string[] TypesJudiciaires = ["partie", "dossier_judiciaire"];

    /// <summary>Le dossier d'une ligne de « Dans tous les greffes » : son greffe (son nom dans l'index), son numero (de
    /// gestion, ou d'affaire judiciaire), son SIREN, son nom et son type (entreprise, partie...), tels que la ligne les
    /// montre. Sans type (une page d'avant), la ligne est lue comme un dossier RCS.</summary>
    private sealed record GesteFicheNationale(string Greffe, string Numero, string? Siren, string Libelle, string? Type = null);

    /// <summary>Les dossiers d'un autre greffe ouverts depuis « Dans tous les greffes » pendant la session (cle : numero) :
    /// leur onglet les rouvre avec leur nom et leur SIREN (DossierDeNumero).</summary>
    private readonly Dictionary<string, Dossier> DossiersNationaux = new(StringComparer.Ordinal);

    /// <summary>Le dossier d'une ligne ouverte pendant la session depuis un autre greffe, s'il y en a un.</summary>
    private Dossier? DossierNational(string numero) => DossiersNationaux.GetValueOrDefault(numero);

    /// <summary>« paletteFiche » : ouvre le dossier d'une ligne de « Dans tous les greffes ».</summary>
    private void OuvrirFicheNationale(GesteFicheNationale f)
    {
        // « 2000 B 00131 » comme « 2000B00131 » : lettres et chiffres seuls, comme l'index et la base les comparent.
        var numero = new string((f.Numero ?? "").Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();
        var libelle = (f.Libelle ?? "").Trim();
        if (numero.Length == 0) return;
        var siren = AffairesOuvertes.SirenNormalise(f.Siren);
        var judiciaire = f.Type is { } type && TypesJudiciaires.Contains(type);
        var gestion = !judiciaire && Regex.IsMatch(numero, @"^\d{4}[A-Z]\d{5}$");
        if (gestion && Base() is (_, var greffe) && Visibles(greffe)?.Greffe == f.Greffe && !NumeroDeDemonstration(numero)
            && AffairesOuvertes.OuvrirDeLaBase(greffe, numero, siren, libelle) is not null)
        {
            OuvrirParNumero(numero);
            return;
        }
        DossiersNationaux[numero] = new Dossier(numero, libelle.Length > 0 ? libelle : numero, siren, judiciaire ? "JUD" : "RCS",
                                                "action", SansDossierRcs: !gestion);
        OuvrirParNumero(numero);
    }
}
