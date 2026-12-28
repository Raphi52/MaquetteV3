using System.Globalization;
using System.Net.Http;   // HttpRequestException : un projet WPF n'importe pas System.Net.Http d'office.
using System.Text.Json;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.Socle;

namespace RigV3Desktop.Pont;

// ============================================================
// « LETTRES RECOMMANDÉES » (PROC_RECOMMANDES) : ecran NEUF de la V3, « a maquetter » (lot 8 du plan-78e3a1ea, 20/12/2026 ; mode d'emploi :
// docs/reconstruction/transverse-recommandes.md). Il reunit ce que RIG v2 repartissait sur quatre ecrans : PROC_JLR (saisir une lettre
// recommandee, TRA-009), PROC_BORDLRAR (le bordereau a remettre a La Poste, TRA-010), PROC_RETOURLRAR (le retour, TRA-011) et
// PROC_TraitementNpai (les courriers revenus NPAI, TRA-012). Aucun ecran genere proche n'existait : PROC_JLR, PROC_BORDLR et
// PROC_TRAITEMENTNPAI ont ete retires le 03/12/2026 ; « Retours LRAR » (PROC_RETOURLRAR) reste au menu, et le retour d'ici joue le meme
// ecrivain.
//
// Le SERVEUR decide de tout (Serveur/Socle/Recommandes, routes RoutesRecommandes) : les controles de RIG v2, les droits (JLR, BORDLR,
// RETOURLRAR, NPAI), les numeros, les documents (moteur commun) et le journal des gestes. Ce pont ne recopie aucune regle : il rend la
// liste du jour, ou le resultat d'un geste tel que le serveur l'a dit. Sans serveur : rien a montrer, rien ne s'ecrit (« demo »).
// ============================================================

/// <summary>La liste du jour. <paramref name="Mode"/> : « serveur » (la base du greffe), « demo » (sans serveur, aucune ligne), « refuse »,
/// « erreur » ; <paramref name="Message"/> : hors « serveur », pourquoi il n'y a pas de liste.</summary>
public sealed record VueRecommandes(string Mode, string? Message, string Jour, LettreRecommandee[] Lettres, bool PlageLrCommandee);

/// <summary>Le courrier revenu flashe, ou pourquoi il ne se lit pas (meme <paramref name="Mode"/> ; « inconnu » : 404).</summary>
public sealed record VueCourrierRevenu(string Mode, string? Message, CourrierRevenu? Courrier);

/// <summary>Le dossier RCS d'une lettre a saisir et son destinataire propose (meme <paramref name="Mode"/> ; « inconnu » : aucun dossier).</summary>
public sealed record VueDossierLettre(string Mode, string? Message, DossierDeLettre? Dossier);

/// <summary>Le retour saisi a l'ecran : numeros, modalite, date (aaaa-mm-jj), case « Date non renseignée ».</summary>
public sealed record RetourVue(string[]? Numeros, string? Modalite, string? Date, bool SansDate);

public static class EcranRecommandes
{
    /// <summary>Le code de l'ecran (sans fiche V2 : un ecran neuf qui reunit PROC_JLR, PROC_BORDLRAR, PROC_RETOURLRAR, PROC_TraitementNpai).</summary>
    public const string Code = "PROC_RECOMMANDES";

    /// <summary>Le nom de l'ecran (menu, catalogue des ecrans).</summary>
    public const string NomEcran = "Lettres recommandées";

    /// <summary>Les modes des vues (sans serveur : <see cref="LectureEcransMain.Demo"/>).</summary>
    public const string Serveur = "serveur", Refuse = "refuse", Erreur = "erreur", Inconnu = "inconnu";

    public const string MotifSansServeur =
        "Sans serveur RIG : les lettres recommandées vivent dans la base du greffe, rien à montrer ici et rien ne s'enregistre.";

    [JSInvokable("EcranRecommandes.Lire")]
    public static Task<VueRecommandes> Lire(string? jour) => LireAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, jour);

    [JSInvokable("EcranRecommandes.Saisir")]
    public static Task<ResultatGeste> Saisir(SaisieRecommande saisie)
        => GesteAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, RoutesRecommandes.Saisir, saisie);

    [JSInvokable("EcranRecommandes.Dossier")]
    public static Task<VueDossierLettre> Dossier(string numero) => DossierAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, numero);

    [JSInvokable("EcranRecommandes.SaisirDossier")]
    public static Task<ResultatGeste> SaisirDossier(SaisieLettreDossier saisie)
        => GesteAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, RoutesRecommandes.Dossier, saisie);

    [JSInvokable("EcranRecommandes.Bordereau")]
    public static Task<ResultatGeste> Bordereau(string? jour, int[]? plis) => BordereauAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, jour, plis);

    [JSInvokable("EcranRecommandes.Retour")]
    public static Task<ResultatGeste> Retour(RetourVue retour) => RetourAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, retour);

    [JSInvokable("EcranRecommandes.Courrier")]
    public static Task<VueCourrierRevenu> Courrier(string courrier) => CourrierAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, courrier);

    [JSInvokable("EcranRecommandes.Npai")]
    public static Task<ResultatGeste> Npai(string courrier, string action)
        => GesteAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, RoutesRecommandes.Npai, new TraitementNpai(courrier, action));

    /// <summary>Les lettres du jour <paramref name="jour"/> (aaaa-mm-jj ; vide : aujourd'hui) du greffe <paramref name="greffe"/>.</summary>
    public static async Task<VueRecommandes> LireAsync(ClientServeur? serveur, string? greffe, string? jour, CancellationToken ct = default)
    {
        var demande = string.IsNullOrWhiteSpace(jour) ? DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : jour.Trim();
        if (serveur is null || string.IsNullOrWhiteSpace(greffe)) return new VueRecommandes(LectureEcransMain.Demo, MotifSansServeur, demande, [], true);
        try
        {
            var lu = await serveur.LireAsync<RecommandesDuGreffe>(
                $"{RoutesRecommandes.Pour(RoutesRecommandes.Liste, greffe)}?jour={Uri.EscapeDataString(demande)}", ct);
            return new VueRecommandes(Serveur, null, lu.Jour.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), lu.Lettres, lu.PlageLrCommandee);
        }
        catch (ErreurServeur e) when (e.CodeHttp is 401 or 403)
        {
            return new VueRecommandes(Refuse, MotifDuServeur(e) ?? "Le serveur RIG ne vous reconnaît pas dans ce greffe.", demande, [], true);
        }
        catch (Exception e) when (e is ErreurServeur or HttpRequestException or TaskCanceledException)
        {
            return new VueRecommandes(Erreur, Panne(e, serveur, greffe), demande, [], true);
        }
    }

    /// <summary>Le bordereau du jour <paramref name="jour"/> (vide : aujourd'hui), des <paramref name="plis"/> coches (vide : tous).</summary>
    public static Task<ResultatGeste> BordereauAsync(ClientServeur? serveur, string? greffe, string? jour, int[]? plis)
    {
        DateOnly? date = null;
        if (!string.IsNullOrWhiteSpace(jour))
        {
            if (!DateOnly.TryParseExact(jour.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d))
                return Task.FromResult(new ResultatGeste(false, $"« {jour} » n'est pas une date."));
            date = d;
        }
        return GesteAsync(serveur, greffe, RoutesRecommandes.Bordereau, new DemandeBordereau(date, plis), plis?.Length ?? 0);
    }

    /// <summary>Le retour <paramref name="r"/> envoye au serveur.</summary>
    public static Task<ResultatGeste> RetourAsync(ClientServeur? serveur, string? greffe, RetourVue r)
    {
        DateOnly? date = null;
        if (!string.IsNullOrWhiteSpace(r.Date))
        {
            if (!DateOnly.TryParseExact(r.Date.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d))
                return Task.FromResult(new ResultatGeste(false, $"« Date de réception » n'est pas une date : {r.Date}."));
            date = d;
        }
        return GesteAsync(serveur, greffe, RoutesRecommandes.Retour, new RetourRecommande(r.Numeros, r.Modalite, date, r.SansDate),
                          r.Numeros?.Length ?? 0);
    }

    /// <summary>Le courrier revenu <paramref name="courrier"/> (numero de demande ou de recommande).</summary>
    public static async Task<VueCourrierRevenu> CourrierAsync(ClientServeur? serveur, string? greffe, string? courrier, CancellationToken ct = default)
    {
        if (serveur is null || string.IsNullOrWhiteSpace(greffe)) return new VueCourrierRevenu(LectureEcransMain.Demo, MotifSansServeur, null);
        if (string.IsNullOrWhiteSpace(courrier)) return new VueCourrierRevenu(Inconnu, "Saisissez le numéro de la demande ou du recommandé revenu.", null);
        try { return new VueCourrierRevenu(Serveur, null, await serveur.LireAsync<CourrierRevenu>(RoutesRecommandes.CourrierRevenuPour(greffe, courrier), ct)); }
        catch (ErreurServeur e) when (e.CodeHttp == 404) { return new VueCourrierRevenu(Inconnu, MotifDuServeur(e) ?? e.Message, null); }
        catch (ErreurServeur e) when (e.CodeHttp is 401 or 403) { return new VueCourrierRevenu(Refuse, MotifDuServeur(e) ?? e.Message, null); }
        catch (Exception e) when (e is ErreurServeur or HttpRequestException or TaskCanceledException)
        {
            return new VueCourrierRevenu(Erreur, Panne(e, serveur, greffe), null);
        }
    }

    /// <summary>Le dossier <paramref name="numero"/> (n° de gestion ou SIREN) d'une lettre a saisir (processus LRAR de RIG v2).</summary>
    public static async Task<VueDossierLettre> DossierAsync(ClientServeur? serveur, string? greffe, string? numero, CancellationToken ct = default)
    {
        if (serveur is null || string.IsNullOrWhiteSpace(greffe)) return new VueDossierLettre(LectureEcransMain.Demo, MotifSansServeur, null);
        if (string.IsNullOrWhiteSpace(numero)) return new VueDossierLettre(Inconnu, "Saisissez le n° de gestion ou le SIREN du dossier.", null);
        try { return new VueDossierLettre(Serveur, null, await serveur.LireAsync<DossierDeLettre>(RoutesRecommandes.DossierPour(greffe, numero), ct)); }
        catch (ErreurServeur e) when (e.CodeHttp == 404) { return new VueDossierLettre(Inconnu, MotifDuServeur(e) ?? e.Message, null); }
        catch (ErreurServeur e) when (e.CodeHttp is 401 or 403) { return new VueDossierLettre(Refuse, MotifDuServeur(e) ?? e.Message, null); }
        catch (Exception e) when (e is ErreurServeur or HttpRequestException or TaskCanceledException) { return new VueDossierLettre(Erreur, Panne(e, serveur, greffe), null); }
    }

    /// <summary>Un geste sur <paramref name="lignes"/> plis ou numeros (<see cref="ClientServeur.DelaiDuGeste"/>) : le resultat, le refus de
    /// RIG v2 (422, tel quel) ou de droit (403, son motif), ou la panne -- jamais un faux succes.</summary>
    public static async Task<ResultatGeste> GesteAsync<T>(ClientServeur? serveur, string? greffe, string route, T corps, int lignes = 0)
    {
        if (serveur is null || string.IsNullOrWhiteSpace(greffe))
            return new ResultatGeste(false, $"{EcranGenere.Demonstration} : RIG n'est pas branché sur la base d'un greffe.") { SansEcrivain = true };
        try { return await serveur.EnvoyerAsync<T, ResultatGeste>(RoutesRecommandes.Pour(route, greffe), corps, delai: ClientServeur.DelaiDuGeste(lignes)); }
        catch (ErreurServeur e) when (e.CodeHttp == 422 && Lire<ResultatGeste>(e.Corps) is { } refus) { return refus; }
        catch (Exception e) when (e is ErreurServeur or HttpRequestException or TaskCanceledException)
        {
            return new ResultatGeste(false, $"Rien n'est enregistré : {Panne(e, serveur, greffe)}");
        }
    }

    /// <summary>Pourquoi le serveur n'a pas repondu, en mots d'agent : le motif qu'il donne (403 sans la fonction...), sinon la panne.</summary>
    private static string Panne(Exception e, ClientServeur serveur, string greffe)
        => e is ErreurServeur s
            ? MotifDuServeur(s) ?? $"le serveur de RIG a répondu {s.CodeHttp} pour le greffe {greffe}."
            : $"le serveur de RIG ne répond pas ({serveur.Adresse}).";

    /// <summary>Le motif que le serveur met dans le corps d'un refus ({"motif": ...}) ; null sans corps lisible.</summary>
    private static string? MotifDuServeur(ErreurServeur e) => Lire<RefusGreffe>(e.Corps)?.Motif;

    private static T? Lire<T>(string? corps) where T : class
    {
        if (string.IsNullOrWhiteSpace(corps)) return null;
        try { return JsonSerializer.Deserialize<T>(corps, new JsonSerializerOptions(JsonSerializerDefaults.Web)); }
        catch (JsonException) { return null; }
    }
}
