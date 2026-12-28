using System.Net.Http;   // HttpRequestException : un projet WPF n'importe pas System.Net.Http d'office.
using System.Text.Json;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.Socle;

namespace RigV3Desktop.Pont;

// ============================================================
// « IMPRESSIONS » (PROC_IMPRESSIONS) : ecran NEUF de la V3, « a maquetter » (lot 13 du plan-78e3a1ea, 21/12/2026 ; mode d'emploi :
// docs/reconstruction/editions-impression.md). Quatre parties, chacune derriere la fonction de RIG v2 de l'ecran qu'elle reprend :
//   - « Files »        SED-004 : accumuler des documents dans une file differee et l'imprimer en une fois (EDT_DIFF) ;
//   - « Lots »         SED-005 : les lots et leurs groupes d'impression, suivre et relancer (RELANCELOT ; PROC_RELANCELOT, retire le 03/12) ;
//   - « Imprimantes »  SED-006 : les imprimantes du greffe et les noms que les documents utilisent (IMP_WIN ; PROC_IMP_WIN, retire) ;
//   - « En attente »   SED-007 : liberer ses impressions retenues sur l'imprimante partagee (PROC_PAPERCUT ; retire).
// Le SERVEUR decide de tout (Serveur/Socle/Impression, routes RoutesImpression) : les regles de RIG v2, les droits, le moteur commun des
// documents, l'imprimante (simulee en developpement), le journal des gestes. Ce pont ne recopie aucune regle : il rend chaque partie, ou le
// resultat d'un geste tel que le serveur l'a dit. Sans serveur : rien a montrer, rien ne s'ecrit (« demo »).
// ============================================================

/// <summary>Une partie de l'ecran : <paramref name="Mode"/> « serveur », « refuse » (sans la fonction de RIG v2 : <paramref name="Message"/>),
/// « erreur », « demo », « sans-greffe » ; <paramref name="Valeur"/> en mode « serveur ».</summary>
public sealed record PartieImpressions<T>(string Mode, string? Message, T? Valeur) where T : class;

/// <summary>L'ecran : son mode d'ensemble (« serveur » des qu'une partie se lit) et ses quatre parties.</summary>
public sealed record VueImpressions(string Mode, string? Message, PartieImpressions<FilesImpression> Files, PartieImpressions<LotsImpression> Lots,
                                    PartieImpressions<ImprimantesDuGreffe> Imprimantes, PartieImpressions<ImpressionsEnAttente> Attente);

/// <summary>Un geste de l'ecran : <paramref name="Action"/> (<see cref="EcranImpressions"/>, les constantes) et ce qu'il vise.</summary>
public sealed record GesteImpressionsVue(string Action, string? Groupe = null, string? Imprimante = null, string? Lot = null, int[]? Ids = null,
                                         bool Tout = false, string? Nom = null, string? Physique = null, string? TypesPapier = null,
                                         bool Reimprimer = false, bool Retenir = false);

public static class EcranImpressions
{
    /// <summary>Le code de l'ecran (sans fiche V2 : un ecran neuf, qui reprend PROC_EDT_DIFF, PROC_RELANCELOT, PROC_IMP_WIN et PROC_PAPERCUT).</summary>
    public const string Code = "PROC_IMPRESSIONS";

    /// <summary>Le nom de l'ecran (menu, catalogue des ecrans).</summary>
    public const string NomEcran = MessagesImpression.Ecran;

    public const string Serveur = "serveur";

    /// <summary>Les actions de <see cref="GesteImpressionsVue"/>.</summary>
    public const string MettreEnFile = "mettre-en-file", ImprimerFile = "imprimer-file", Relancer = "relancer", Declarer = "declarer",
                        SupprimerImprimante = "supprimer-imprimante", Liberer = "liberer", Retenir = "retenir";

    [JSInvokable("EcranImpressions.Lire")]
    public static Task<VueImpressions> Lire() => LireAsync(ClientServeur.Actif, SessionAgent.CodeGreffe);

    [JSInvokable("EcranImpressions.Agir")]
    public static Task<ResultatGeste> Agir(GesteImpressionsVue geste) => AgirAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, geste);

    /// <summary>Les quatre parties, chacune lue a part : une partie refusee (sans sa fonction) n'empeche pas les autres.</summary>
    public static async Task<VueImpressions> LireAsync(ClientServeur? serveur, string? greffe)
    {
        var files = await PartieAsync<FilesImpression>(serveur, greffe, "les files d'impression", RoutesImpression.Files);
        var lots = await PartieAsync<LotsImpression>(serveur, greffe, "les lots d'impression", RoutesImpression.Lots);
        var imprimantes = await PartieAsync<ImprimantesDuGreffe>(serveur, greffe, "les imprimantes du greffe", RoutesImpression.Imprimantes);
        var attente = await PartieAsync<ImpressionsEnAttente>(serveur, greffe, "vos impressions en attente", RoutesImpression.EnAttente);
        string[] modes = [files.Mode, lots.Mode, imprimantes.Mode, attente.Mode];
        var mode = modes.Contains(Serveur) ? Serveur : modes[0];
        var message = mode == Serveur ? null
            : mode == LectureEcransMain.Demo ? "Sans serveur RIG : les impressions vivent dans la base du greffe, rien à montrer ici."
            : files.Message;
        return new VueImpressions(mode, message, files, lots, imprimantes, attente);
    }

    private static async Task<PartieImpressions<T>> PartieAsync<T>(ClientServeur? serveur, string? greffe, string quoi, string route) where T : class
    {
        var lu = await LectureEcransMain.LireAsync(serveur, greffe, quoi, (s, g) => s.LireAsync<T>(RoutesImpression.Pour(route, g)));
        return new PartieImpressions<T>(lu.Mode, lu.Message, lu.Mode == Serveur ? lu.Valeur : null);
    }

    /// <summary>Un geste : le resultat, le refus de RIG v2 (422, tel quel) ou de droit (403, son motif), ou la panne -- jamais un faux succes.</summary>
    public static async Task<ResultatGeste> AgirAsync(ClientServeur? serveur, string? greffe, GesteImpressionsVue geste)
    {
        if (serveur is null || string.IsNullOrWhiteSpace(greffe))
            return new ResultatGeste(false, $"{EcranGenere.Demonstration} : RIG n'est pas branché sur la base d'un greffe.") { SansEcrivain = true };
        string Route(string r) => RoutesImpression.Pour(r, greffe);
        var delai = ClientServeur.DelaiDuGeste(geste.Ids?.Length ?? 0);
        try
        {
            return geste.Action switch
            {
                MettreEnFile => await serveur.EnvoyerAsync<MiseEnFile, ResultatGeste>(Route(RoutesImpression.MettreEnFile),
                                                                                      new MiseEnFile(geste.Lot ?? "", geste.Ids ?? []), delai: delai),
                ImprimerFile => await serveur.EnvoyerAsync<ImpressionFile, ResultatGeste>(Route(RoutesImpression.ImprimerFile),
                                                                                          new ImpressionFile(geste.Groupe ?? "", Vide(geste.Imprimante))),
                Relancer => await serveur.EnvoyerAsync<RelanceLot, ResultatGeste>(Route(RoutesImpression.Relancer), new RelanceLot(geste.Groupe ?? "", geste.Tout)),
                Declarer => await serveur.EnvoyerAsync<RedirectionImprimante, ResultatGeste>(Route(RoutesImpression.Imprimantes),
                                                                                             new RedirectionImprimante(geste.Nom ?? "", geste.Physique ?? "", Vide(geste.TypesPapier))),
                SupprimerImprimante => await serveur.EnvoyerAsync<NomImprimante, ResultatGeste>(Route(RoutesImpression.SupprimerImprimante),
                                                                                                new NomImprimante(geste.Nom ?? "")),
                Liberer => await serveur.EnvoyerAsync<LiberationImpressions, ResultatGeste>(Route(RoutesImpression.Liberer),
                                                                                            new LiberationImpressions(geste.Imprimante ?? "", geste.Ids ?? [], geste.Reimprimer), delai: delai),
                Retenir => await RetenirAsync(serveur, greffe, geste),
                _ => new ResultatGeste(false, $"« {geste.Action} » n'est pas un geste de l'écran : rien n'est enregistré."),
            };
        }
        catch (ErreurServeur e) when (e.CodeHttp == 422 && Refus(e.Corps) is { } refus) { return refus; }
        catch (ErreurServeur e) { return new ResultatGeste(false, $"Rien n'est enregistré : {LectureEcransMain.MotifDuRefus(e) ?? $"le serveur de RIG a répondu {e.CodeHttp} pour le greffe {greffe}."}"); }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            return new ResultatGeste(false, $"Rien n'est enregistré : le serveur de RIG ne répond pas ({serveur.Adresse}).");
        }
    }

    /// <summary>« Retenir mes impressions sur cette imprimante » : la preference de l'agent (RoutesImpression.PreferenceRetenue), ecrite par la
    /// route des preferences (RoutesPreferences.Preferences), comme « Mon accueil » de RIG v2 l'ecrit (FORM_SKIN_ACCUEIL_PARAM._SavePapercutParametres).</summary>
    private static async Task<ResultatGeste> RetenirAsync(ClientServeur serveur, string greffe, GesteImpressionsVue geste)
    {
        var imprimante = (geste.Imprimante ?? "").Trim();
        if (imprimante.Length == 0) return new ResultatGeste(false, MessagesImpression.SansImprimante);
        var valeurs = new Dictionary<string, string> { [RoutesImpression.PreferenceRetenue(imprimante)] = geste.Retenir ? "1" : "0" };
        await serveur.ModifierAsync<PreferencesAgent, PreferencesAgent>(RoutesPreferences.Pour(RoutesPreferences.Preferences, greffe),
                                                                         new PreferencesAgent(valeurs, Environment.MachineName));
        return new ResultatGeste(true, geste.Retenir
            ? $"Vos impressions sur « {imprimante} » seront retenues : libérez-les devant l'imprimante."
            : $"Vos impressions sur « {imprimante} » sortiront directement.");
    }

    private static string? Vide(string? texte) => string.IsNullOrWhiteSpace(texte) ? null : texte.Trim();

    private static ResultatGeste? Refus(string? corps)
    {
        if (string.IsNullOrWhiteSpace(corps)) return null;
        try { return JsonSerializer.Deserialize<ResultatGeste>(corps, new JsonSerializerOptions(JsonSerializerDefaults.Web)); }
        catch (JsonException) { return null; }
    }
}
