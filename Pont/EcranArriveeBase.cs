using System.Globalization;
using System.Net.Http;   // HttpRequestException : un projet WPF n'importe pas System.Net.Http d'office.
using System.Text.Json;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;
using RigV3.Contrats.Socle;

namespace RigV3Desktop.Pont;

/// <summary>
/// L'entree de l'ecran « Arrivée du courrier » (web/src/ecrans/EcranArrivee.tsx) : la base du greffe de la session, lue par
/// le serveur (Serveur/Socle/EcransMain/LectureArrivees.cs, colonnes de RIG v2 citees), et la demonstration
/// (EcranArrivee.Exemple) seulement SANS serveur. Plan « RIG v3 100 % fonctionnel », lot 17 (26/11/2026).
/// Le geste « Enregistrer une arrivée » (la saisie OPE_ARRIVEE de RIG v2) s'ecrit dans la base du greffe par le serveur
/// (<see cref="EnregistrerAsync"/>, Serveur/Socle/EcransMain/EcritureArrivee.cs) ; sans serveur, rien n'est ecrit
/// (plan « RIG v3 complet, mesuré par le banc du parcours complet », lot 7, 28/11/2026).
/// ENREGISTRER UN PLI (TRA-004) et ÉDITER LE REGISTRE DES ARRIVÉES (TRA-005), lot 6 du plan-78e3a1ea (20/12/2026) : les routes du socle
/// RoutesArrivees (Serveur/Socle/Arrivees/ModuleArrivees.cs) -- la saisie PROC_ARRIVEE entière (le pli et ses demandes) et le registre en
/// PDF par le moteur commun des documents ; sans serveur, rien n'est écrit ni produit (« Démonstration »).
/// </summary>
public static partial class EcranArrivee
{
    /// <summary>Ce que la saisie d'un pli propose (types de demande, agents à désigner) ; Mode « serveur », « demo » ou « erreur » et son Message.</summary>
    [JSInvokable("EcranArrivee.Choix")]
    public static Task<VueChoixPli> Choix() => ChoixAsync(ClientServeur.Actif, SessionAgent.CodeGreffe);

    /// <summary>« Enregistrer » le pli saisi : le pli et ses demandes, écrits par le serveur ; Ids = [arrivée, demande d'arrivée, demandes...].</summary>
    [JSInvokable("EcranArrivee.EnregistrerPli")]
    public static Task<ResultatGeste> EnregistrerPli(PliVue pli) => EnregistrerPliAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, pli);

    /// <summary>« Éditer le registre » des arrivées que les critères trouvent : le PDF produit (Editions, à « Visualiser »).</summary>
    [JSInvokable("EcranArrivee.Registre")]
    public static Task<ResultatGeste> Registre(CriteresArrivee criteres) => RegistreAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, criteres);

    /// <summary>Les choix lus sur <paramref name="serveur"/> pour le greffe <paramref name="greffe"/>.</summary>
    public static async Task<VueChoixPli> ChoixAsync(ClientServeur? serveur, string? greffe)
    {
        if (serveur is null || string.IsNullOrWhiteSpace(greffe))
            return new VueChoixPli("demo", $"{EcranGenere.Demonstration} : RIG n'est pas branché sur la base d'un greffe, aucun pli ne s'enregistre.", [], []);
        try
        {
            var choix = await serveur.LireAsync<ChoixPli>(RoutesArrivees.Pour(RoutesArrivees.Choix, greffe));
            return new VueChoixPli("serveur", null, choix.Types, choix.Agents);
        }
        catch (Exception e) when (e is ErreurServeur or HttpRequestException or TaskCanceledException)
        {
            return new VueChoixPli("erreur", Panne(e, serveur, greffe), [], []);
        }
    }

    /// <summary>Le pli <paramref name="pli"/> envoyé à <paramref name="serveur"/> : ce qu'il rend, son refus tel quel, ou la panne.</summary>
    public static async Task<ResultatGeste> EnregistrerPliAsync(ClientServeur? serveur, string? greffe, PliVue pli)
    {
        if (serveur is null || string.IsNullOrWhiteSpace(greffe))
            return new ResultatGeste(false, $"{EcranGenere.Demonstration} : RIG n'est pas branché sur la base d'un greffe.") { SansEcrivain = true };
        DateOnly? date = null;
        if (!string.IsNullOrWhiteSpace(pli.Date))
        {
            if (!DateOnly.TryParseExact(pli.Date.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d))
                return new ResultatGeste(false, $"« Date d'arrivée » n'est pas une date : {pli.Date}.");
            date = d;
        }
        var demandes = (pli.Demandes ?? []).Select(d => new DemandeDuPli(d.TypeDemande?.Trim() ?? "", d.Nom?.Trim() ?? "",
            string.IsNullOrWhiteSpace(d.Dossier) ? null : d.Dossier.Trim(), d.Numerisation,
            int.TryParse(d.UtilisateurDesigne, NumberStyles.None, CultureInfo.InvariantCulture, out var u) ? u : null, d.AttestationDepot)).ToArray();
        return await EnvoyerAsync(serveur, greffe, RoutesArrivees.Pour(RoutesArrivees.Plis, greffe), new PliArrivee(pli.Mode?.Trim(), date, demandes));
    }

    /// <summary>Le registre des arrivées que <paramref name="c"/> trouve, produit par <paramref name="serveur"/>.</summary>
    public static async Task<ResultatGeste> RegistreAsync(ClientServeur? serveur, string? greffe, CriteresArrivee c)
    {
        if (serveur is null || string.IsNullOrWhiteSpace(greffe))
            return new ResultatGeste(false, $"{EcranGenere.Demonstration} : RIG n'est pas branché sur la base d'un greffe, aucun registre n'est produit.") { SansEcrivain = true };
        return await EnvoyerAsync(serveur, greffe, RoutesArrivees.Pour(RoutesArrivees.Registre, greffe),
            new RechercheArrivees(c.CritNumArrivee, c.CritNomArrivee, c.CritReferences, c.CritMode, c.CritCase, c.CritDu, c.CritAu,
                                  c.CritPaiement, c.CritNonNumerise, Math.Clamp(c.CritTopMax, 1, RoutesEcransMain.Plafond)));
    }

    /// <summary>Un geste du courrier arrivé : le résultat, le refus de RIG v2 (422) ou de droit (403, son motif), ou la panne -- jamais un faux succès.</summary>
    private static async Task<ResultatGeste> EnvoyerAsync<T>(ClientServeur serveur, string greffe, string route, T corps)
    {
        try { return await serveur.EnvoyerAsync<T, ResultatGeste>(route, corps); }
        catch (ErreurServeur e) when (e.CodeHttp == 422 && Lire<ResultatGeste>(e.Corps) is { } refus) { return refus; }
        catch (Exception e) when (e is ErreurServeur or HttpRequestException or TaskCanceledException)
        {
            return new ResultatGeste(false, $"Rien n'est enregistré : {Panne(e, serveur, greffe)}");
        }
    }

    /// <summary>Pourquoi le serveur n'a pas répondu, en mots d'agent : le motif qu'il donne (403 sans la fonction ARRIVEE...), sinon la panne.</summary>
    private static string Panne(Exception e, ClientServeur serveur, string greffe)
        => e is ErreurServeur s
            ? Lire<RefusGreffe>(s.Corps)?.Motif ?? $"le serveur de RIG a répondu {s.CodeHttp} pour le greffe {greffe}."
            : $"le serveur de RIG ne répond pas ({serveur.Adresse}).";

    private static T? Lire<T>(string? corps) where T : class
    {
        if (string.IsNullOrWhiteSpace(corps)) return null;
        try { return JsonSerializer.Deserialize<T>(corps, new JsonSerializerOptions(JsonSerializerDefaults.Web)); }
        catch (JsonException) { return null; }
    }

    [JSInvokable("EcranArrivee.Trouver")]
    public static Task<VueArrivee> Trouver(CriteresArrivee criteres)
        => TrouverAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, criteres);

    /// <summary>« Enregistrer une arrivée » : le <paramref name="mode"/> (vide : PTT, comme RIG v2) et la <paramref name="date"/>
    /// (aaaa-mm-jj, vide : aujourd'hui). Le resultat porte le numero donne (Ids).</summary>
    [JSInvokable("EcranArrivee.Enregistrer")]
    public static Task<ResultatGeste> Enregistrer(string mode, string date)
        => EnregistrerAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, mode, date);

    /// <summary>Le geste sur <paramref name="serveur"/> et le greffe <paramref name="greffe"/> : sans eux, « Démonstration ».</summary>
    public static async Task<ResultatGeste> EnregistrerAsync(ClientServeur? serveur, string? greffe, string? mode, string? date)
    {
        if (serveur is null || string.IsNullOrWhiteSpace(greffe))
            return new ResultatGeste(false, $"{EcranGenere.Demonstration} : RIG n'est pas branché sur la base d'un greffe.") { SansEcrivain = true };
        return await EcranGenere.EnvoyerGesteAsync(serveur, greffe, RoutesEcransMain.Pour(RoutesArrivee.Enregistrer, greffe),
            new GesteEcran(TypeGeste.Creer, [], new Dictionary<string, string>
            {
                [RoutesArrivee.ChampMode] = mode?.Trim() ?? "",
                [RoutesArrivee.ChampDate] = date?.Trim() ?? "",
            }));
    }

    /// <summary>Le courrier du greffe <paramref name="greffe"/> lu sur <paramref name="serveur"/> (null : la demonstration).</summary>
    public static async Task<VueArrivee> TrouverAsync(ClientServeur? serveur, string? greffe, CriteresArrivee c)
    {
        var lu = await LireAsync(serveur, greffe, "le courrier arrivé",
            new RechercheArrivees(c.CritNumArrivee, c.CritNomArrivee, c.CritReferences, c.CritMode, c.CritCase, c.CritDu, c.CritAu,
                                  c.CritPaiement, c.CritNonNumerise, Math.Clamp(c.CritTopMax, 1, RoutesEcransMain.Plafond)));
        if (lu.Mode == LectureEcransMain.Demo) return Exemple(c);
        if (lu.Valeur is not { } v) return new VueArrivee([], [], 0, 0, lu.Mode, lu.Message);
        return new VueArrivee([.. v.Modes.Select(m => new OptionArrivee(m.Code, m.Libelle))], [.. v.Lignes.Select(Ligne)],
                              v.Total, v.ANumeriser, lu.Mode);
    }

    /// <summary>La lecture du courrier, commune a « Arrivée du courrier » et « Télétransmissions ».</summary>
    internal static Task<LectureEcranMain<ArriveesLues>> LireAsync(ClientServeur? serveur, string? greffe, string quoi, RechercheArrivees r)
        => LectureEcransMain.LireAsync(serveur, greffe, quoi, (s, g) =>
            s.EnvoyerAsync<RechercheArrivees, ArriveesLues>(RoutesEcransMain.Pour(RoutesEcransMain.Arrivees, g), r));

    /// <summary>Une arrivee lue, aux colonnes de la grille (l'horodatage comme la demonstration : « 09/09/2026 09:12 »).</summary>
    internal static LigneArrivee Ligne(ArriveeLue a)
        => new(a.Numero, a.Instant?.ToString("dd/MM/yyyy HH:mm") ?? "", a.ModeLibelle, a.Nom, a.References, a.Case, a.PaiementJoint,
               a.NumDemande, a.TypeDemande, a.Utilisateur, a.Numerise, a.Attestation);
}

/// <summary>Une demande du pli telle que l'écran la saisit (l'utilisateur désigné : l'identifiant RIG v2 en texte, vide sans).</summary>
public sealed record DemandePliVue(string TypeDemande, string Nom, string Dossier, bool Numerisation, string UtilisateurDesigne, bool AttestationDepot);

/// <summary>Le pli saisi : mode (vide : PTT), date aaaa-mm-jj (vide : aujourd'hui), ses demandes.</summary>
public sealed record PliVue(string Mode, string Date, DemandePliVue[] Demandes);

/// <summary>Ce que la saisie d'un pli propose ; <paramref name="Mode"/> « serveur », « demo » ou « erreur » avec son <paramref name="Message"/>.</summary>
public sealed record VueChoixPli(string Mode, string? Message, TypeDemandePli[] Types, AgentDesignable[] Agents);
