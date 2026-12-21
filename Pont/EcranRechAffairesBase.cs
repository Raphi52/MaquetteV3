using System.Net.Http;
using System.Text.Json;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.Socle;

namespace RigV3Desktop.Pont;

/// <summary>Une recherche d'affaires vue par l'ecran : les affaires, ce que l'ecran en dit, et d'ou elles viennent (« serveur », « demo »,
/// « refuse », « erreur » : Pont/LectureEcranMain.cs). <paramref name="Refus"/> : le message est un refus ou une panne, pas un resultat.</summary>
public sealed record VueRechercheAffaires(AffaireTrouvee[] Affaires, string Message, string Mode, bool Refus);

/// <summary>
/// LES AFFAIRES DE LA BASE DU GREFFE (plan « Reconstruction de RIG — phase 3 », lot 7, 18/12/2026) : le pont des routes de
/// Serveur/Socle/Affaires/ModuleAffaires.cs, ou sont les regles et leurs sources V2.
///   - TRA-006 « Recherche Affaire » : EcranRechAffaires.Rechercher, puis EcranRechAffaires.Rattacher (la demande choisie dans l'ecran
///     « Demandes », web/src/ecrans/affaires/RechercheAffaire.tsx) ;
///   - TRA-008 : EcranRechAffaires.TrouverDossiers, ce que porte un numero ou un nom tape dans la palette (web/src/composants/Palette.tsx) ;
///   - TRA-007 (liberer) passe par Pont/EcranVerrousBase.cs, sur le meme EcrireAsync.
/// Ce fichier est a part d'EcranRechAffaires.cs, que GedCheck, OuvertureCheck et TriCheck compilent seul (sans dependance). Sans serveur ni
/// greffe : « Démonstration », rien n'est lu ni ecrit -- jamais la demonstration a la place de la base.
/// </summary>
public static partial class EcranRechAffaires
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    [JSInvokable("EcranRechAffaires.Rechercher")]
    public static Task<VueRechercheAffaires> Rechercher(CriteresAffaire criteres)
        => RechercherAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, criteres);

    [JSInvokable("EcranRechAffaires.Rattacher")]
    public static Task<ResultatGeste> Rattacher(string demande, int affaire)
        => EcrireAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, RoutesSocleAffaires.Rattacher, new RattachementDemande(demande ?? "", affaire));

    [JSInvokable("EcranRechAffaires.TrouverDossiers")]
    public static Task<DossiersTrouves> TrouverDossiers(string texte)
        => TrouverDossiersAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, texte);

    /// <summary>La recherche sur <paramref name="serveur"/> : les affaires, ou le refus de RIG v2 (aucun critere : 422), le droit manquant (403),
    /// la panne -- chacun dit, sans aucune ligne.</summary>
    public static async Task<VueRechercheAffaires> RechercherAsync(ClientServeur? serveur, string? greffe, CriteresAffaire criteres)
    {
        if (serveur is null || string.IsNullOrWhiteSpace(greffe))
            return new([], $"{EcranGenere.Demonstration} : la recherche d'affaires se fait dans la base d'un greffe.", LectureEcransMain.Demo, true);
        try
        {
            var r = await serveur.EnvoyerAsync<CriteresAffaire, AffairesTrouvees>(RoutesSocleAffaires.Pour(RoutesSocleAffaires.Rechercher, greffe), criteres);
            return new(r.Affaires, r.Message, "serveur", false);
        }
        catch (ErreurServeur e) when (e.CodeHttp is 401 or 403 or 404 or 422)
        {
            return new([], Motif(e) ?? $"Vous n'avez pas accès aux affaires du greffe {greffe}.", e.CodeHttp == 422 ? "serveur" : "refuse", true);
        }
        catch (Exception e) when (e is ErreurServeur or HttpRequestException or TaskCanceledException)
        {
            return new([], $"Le serveur de RIG ne répond pas ({e.GetType().Name}) : aucune affaire n'est cherchée.", "erreur", true);
        }
    }

    /// <summary>Ce que porte <paramref name="texte"/> dans la base du greffe ; rien sans serveur, sans greffe, ou si le serveur ne repond pas
    /// (la palette garde alors ce qu'elle trouve ailleurs).</summary>
    public static async Task<DossiersTrouves> TrouverDossiersAsync(ClientServeur? serveur, string? greffe, string? texte)
    {
        if (serveur is null || string.IsNullOrWhiteSpace(greffe) || string.IsNullOrWhiteSpace(texte)) return new([]);
        try
        {
            return await serveur.EnvoyerAsync<TexteCherche, DossiersTrouves>(RoutesSocleAffaires.Pour(RoutesSocleAffaires.Trouver, greffe),
                                                                              new TexteCherche(texte.Trim()));
        }
        catch (Exception e) when (e is ErreurServeur or HttpRequestException or TaskCanceledException)
        {
            return new([]);
        }
    }

    /// <summary>
    /// Un geste des affaires sur <paramref name="serveur"/> : ce qu'il rend, le refus de RIG v2 (422) tel quel, le motif d'un droit manquant (403)
    /// ou d'un greffe inconnu (404), ou la panne -- jamais un faux succes. Sans serveur ni greffe : « Démonstration », rien d'ecrit.
    /// </summary>
    internal static async Task<ResultatGeste> EcrireAsync<TDemande>(ClientServeur? serveur, string? greffe, string route, TDemande demande)
    {
        if (serveur is null || string.IsNullOrWhiteSpace(greffe))
            return new(false, $"{EcranGenere.Demonstration} : RIG n'est pas branché sur la base d'un greffe.");
        try
        {
            return await serveur.EnvoyerAsync<TDemande, ResultatGeste>(RoutesSocleAffaires.Pour(route, greffe), demande);
        }
        catch (ErreurServeur e) when (e.CodeHttp == 422 && Lire<ResultatGeste>(e.Corps) is { } r)
        {
            return r;
        }
        catch (ErreurServeur e) when (e.CodeHttp is 401 or 403 or 404)
        {
            return new(false, Motif(e) ?? $"Vous n'avez pas accès aux données du greffe {greffe}. Rien n'est enregistré.");
        }
        catch (Exception e) when (e is ErreurServeur or HttpRequestException or TaskCanceledException)
        {
            return new(false, $"Rien n'est enregistré : le serveur de RIG ne répond pas ({e.GetType().Name}).");
        }
    }

    private static string? Motif(ErreurServeur e) => Lire<RefusGreffe>(e.Corps)?.Motif;

    private static T? Lire<T>(string? corps) where T : class
    {
        if (string.IsNullOrWhiteSpace(corps)) return null;
        try { return JsonSerializer.Deserialize<T>(corps, Json); }
        catch (JsonException) { return null; }
    }
}
