using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection.Extensions;
using RigV3.Contrats.Jarvitel;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Socle.Identite;

namespace RigV3.Serveur.Socle.Jarvitel;

/// <summary>
/// LES MAINS DE JARVITEL PAR LE SERVEUR (plan-9741df71, lot 4, decisions 3, 4 et 5 ; mode d'emploi : docs/jarvitel-mains.md,
/// « Les mains passent par le serveur » ; adresses : Contrats/Jarvitel/MainsJarvitel.cs).
///
/// RIG.MJS (cle du relais, <see cref="FiltreCleRelaisJarvitel.ExigerCleRelaisJarvitel{TBuilder}"/>, sans session d'agent) vise un
/// ECHANGE par son fil Autowin : outils | lire | agir | demande. Le serveur lit l'echange en base (<see cref="BoiteJarvitel.EchangeDuFilAsync"/>)
/// et remet l'appel a l'application qui l'a ouvert, et a elle seule : meme agent, meme greffe, meme session (<see cref="CleMains"/>).
/// Le corps des parametres est lu APRES la cle.
///
/// L'APPLICATION (PolitiquesSocle.AgentAdmis) s'abonne par une attente longue (25 s) a ses appels, les joue (Pont/PorteJarvitel.cs) et
/// rend chaque resultat ; le serveur le rend tel quel a rig.mjs (statut et corps JSON). Un resultat n'est accepte que de
/// l'application a qui l'appel a ete remis. A sa fermeture, elle le dit : ses appels echouent aussitot.
///
/// Les appels vivent en memoire (<see cref="MainsJarvitel"/>, decision 6). Application fermee ou absente depuis 30 s : 503
/// « application-fermee » ; appel remis sans resultat dans le delai (<see cref="RoutesMainsJarvitel.ReglageDelai"/>, 120 s) : 504
/// « delai ». Limite : un seul serveur (ou un aiguillage qui garde l'application et rig.mjs sur le meme).
/// </summary>
internal sealed class ModuleMainsJarvitel : IModuleServeur
{
    public void Inscrire(IServiceCollection services, IConfiguration configuration)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<BoiteJarvitel>();
        services.TryAddSingleton<CleRelaisJarvitel>();
        services.TryAddSingleton<MainsJarvitel>();
    }

    public void Brancher(IEndpointRouteBuilder routes)
    {
        var relais = routes.MapGroup(string.Empty).ExigerCleRelaisJarvitel();

        relais.MapGet(RoutesMainsJarvitel.Outils, (string fil, HttpContext http, BoiteJarvitel boite, MainsJarvitel mains, CancellationToken ct)
            => TransmettreAsync(http, fil, CommandesMainsJarvitel.Outils, null, avecParametres: false, boite, mains, ct));
        relais.MapPost(RoutesMainsJarvitel.Lire, (string fil, string outil, HttpContext http, BoiteJarvitel boite, MainsJarvitel mains, CancellationToken ct)
            => TransmettreAsync(http, fil, CommandesMainsJarvitel.Lire, outil, avecParametres: true, boite, mains, ct));
        relais.MapPost(RoutesMainsJarvitel.Agir, (string fil, string outil, HttpContext http, BoiteJarvitel boite, MainsJarvitel mains, CancellationToken ct)
            => TransmettreAsync(http, fil, CommandesMainsJarvitel.Agir, outil, avecParametres: true, boite, mains, ct));
        relais.MapGet(RoutesMainsJarvitel.Demande, (string fil, string demande, HttpContext http, BoiteJarvitel boite, MainsJarvitel mains, CancellationToken ct)
            => TransmettreAsync(http, fil, CommandesMainsJarvitel.Demande, demande, avecParametres: false, boite, mains, ct));

        var agent = routes.MapGroup(string.Empty).RequireAuthorization(PolitiquesSocle.AgentAdmis);

        agent.MapGet(RoutesMainsJarvitel.Appels, async (string greffe, string? session, int? attente, HttpContext http, ServiceIdentite identites,
                                                       BaseRig commune, MainsJarvitel mains, CancellationToken ct) =>
        {
            if (!RoutesBoiteJarvitel.SessionLisible(session)) return Results.BadRequest(new RefusGreffe(SessionIllisible));
            var delai = attente ?? RoutesBoiteJarvitel.AttenteAuPlus;
            if (delai is < 0 or > RoutesBoiteJarvitel.AttenteAuPlus) return Results.BadRequest(new RefusGreffe("attente : de 0 à 25 secondes."));
            if (await CompteAsync(http, identites, commune, ct) is not { } compte) return Results.Forbid();
            http.Response.Headers.CacheControl = "no-store";
            return Results.Ok(await mains.AttendreAppelsAsync(CleMains.Pour(compte, greffe, session!), TimeSpan.FromSeconds(delai), ct));
        });

        agent.MapPost(RoutesMainsJarvitel.Resultat, async (string greffe, string appel, ResultatMainsJarvitel? resultat, HttpContext http,
                                                          ServiceIdentite identites, BaseRig commune, MainsJarvitel mains, CancellationToken ct) =>
        {
            if (resultat is null || !RoutesBoiteJarvitel.SessionLisible(resultat.Session)) return Results.BadRequest(new RefusGreffe(SessionIllisible));
            if (resultat.Code is < 200 or > 599) return Results.BadRequest(new RefusGreffe("Le statut d'un résultat va de 200 à 599."));
            if (resultat.Corps is not { Length: > 0 and <= RoutesMainsJarvitel.ResultatAuPlus } corps || !EstJson(corps))
                return Results.BadRequest(new RefusGreffe($"Le corps d'un résultat est un JSON de 1 à {RoutesMainsJarvitel.ResultatAuPlus} signes."));
            if (await CompteAsync(http, identites, commune, ct) is not { } compte) return Results.Forbid();
            return mains.Rendre(CleMains.Pour(compte, greffe, resultat.Session), appel, resultat) is { } attendu
                ? Results.Ok(new ResultatMainsJarvitelRecu(attendu))
                : Results.NotFound(new RefusGreffe($"Aucun appel « {appel} » remis à cette application."));
        });

        agent.MapPost(RoutesMainsJarvitel.Fin, async (string greffe, FinMainsJarvitel? fin, HttpContext http, ServiceIdentite identites,
                                                     BaseRig commune, MainsJarvitel mains, CancellationToken ct) =>
        {
            if (fin is null || !RoutesBoiteJarvitel.SessionLisible(fin.Session)) return Results.BadRequest(new RefusGreffe(SessionIllisible));
            if (await CompteAsync(http, identites, commune, ct) is not { } compte) return Results.Forbid();
            mains.Fermer(CleMains.Pour(compte, greffe, fin.Session));
            return Results.Ok(new ResultatMainsJarvitelRecu(true));
        });
    }

    private const string SessionIllisible = "La session de l'application est illisible : 1 à 64 lettres, chiffres, « . », « _ », « : » ou « - ».";

    /// <summary>Un appel de rig.mjs : le fil, l'echange, puis l'application de l'echange et elle seule.</summary>
    private static async Task<IResult> TransmettreAsync(HttpContext http, string filBrut, string commande, string? nom, bool avecParametres,
                                                        BoiteJarvitel boite, MainsJarvitel mains, CancellationToken ct)
    {
        http.Response.Headers.CacheControl = "no-store";
        if (RoutesIdentite.FilJarvitel(filBrut) is not { } fil)
            return Refus(StatusCodes.Status400BadRequest, MotifsMainsJarvitel.Fil, "Fil d'échange illisible : « conv- » et 1 à 12 chiffres.");
        string? parametres = null;
        if (avecParametres)
        {
            if (http.Request.ContentLength > RoutesMainsJarvitel.ParametresAuPlus) return ParametresTropGros();
            using var lecteur = new StreamReader(http.Request.Body, Encoding.UTF8);
            parametres = await lecteur.ReadToEndAsync(ct);
            if (Encoding.UTF8.GetByteCount(parametres) > RoutesMainsJarvitel.ParametresAuPlus) return ParametresTropGros();
        }
        if (await boite.EchangeDuFilAsync(fil, ct) is not { } echange)
            return Refus(StatusCodes.Status404NotFound, MotifsMainsJarvitel.EchangeInconnu,
                         $"Aucun échange Jarvitel n'a le fil {fil} : un échange s'ouvre depuis la barre Jarvitel de l'application de l'agent.");

        var (issue, resultat) = await mains.AppelerAsync(CleMains.Pour(echange.Agent, echange.Greffe, echange.SessionApp),
                                                         new AppelMainsJarvitel(string.Empty, commande, nom, parametres, fil), ct);
        return issue switch
        {
            IssueMains.Rendu => Results.Text(resultat!.Corps, "application/json; charset=utf-8", Encoding.UTF8, resultat.Code),
            IssueMains.Delai => Refus(StatusCodes.Status504GatewayTimeout, MotifsMainsJarvitel.Delai,
                $"L'application RIG de l'agent {echange.Agent} (greffe {echange.Greffe}) n'a pas répondu en {mains.Delai.TotalSeconds:0} s : rien n'est sûr, relire avant de redemander."),
            _ => Refus(StatusCodes.Status503ServiceUnavailable, MotifsMainsJarvitel.ApplicationFermee,
                $"L'application RIG de l'agent {echange.Agent} (greffe {echange.Greffe}) qui a ouvert cet échange est fermée : Jarvitel ne peut pas y agir. Rien n'a été fait."),
        };
    }

    private static IResult ParametresTropGros()
        => Refus(StatusCodes.Status413PayloadTooLarge, "parametres", $"Les paramètres dépassent {RoutesMainsJarvitel.ParametresAuPlus / 1024} Ko.");

    /// <summary>Un refus du serveur, au format de ceux de l'application : { motif, erreur }.</summary>
    private static IResult Refus(int statut, string motif, string erreur) => Results.Json(new { motif, erreur }, statusCode: statut);

    private static bool EstJson(string texte)
    {
        try { using var _ = JsonDocument.Parse(texte); return true; }
        catch (JsonException) { return false; }
    }

    /// <summary>Le compte de l'agent tel que la base du greffe l'enregistre (identite deja jugee par AgentAdmis pour cette requete) :
    /// le meme que celui qui ouvre un echange (ModuleJarvitel).</summary>
    private static async Task<string?> CompteAsync(HttpContext http, ServiceIdentite identites, BaseRig commune, CancellationToken ct)
        => (await identites.DeLAppelantAsync(http, commune, ct)) is { Admis: true, Agent: { } agent } ? agent.CompteWindows : null;
}

/// <summary>
/// L'application visee : l'agent, le greffe et la session d'application d'un echange. C'est LE controle des mains : un appel n'est
/// remis qu'a l'abonnement de la meme cle, un resultat n'est accepte que d'elle. Compte et greffe sans casse (Windows), session exacte.
/// </summary>
public readonly record struct CleMains(string Agent, string Greffe, string Session)
{
    public static CleMains Pour(string agent, string greffe, string session)
        => new(agent.Trim().ToLowerInvariant(), greffe.Trim().ToUpperInvariant(), session);
}

/// <summary>Ce qu'un appel a donne.</summary>
public enum IssueMains { Rendu, Fermee, Delai }

/// <summary>
/// Les appels d'outils en cours et les applications abonnees, EN MEMOIRE (decision 6 : l'application doit etre ouverte). Une
/// application est presente tant qu'elle attend ses appels, ou qu'elle les a attendus il y a moins de
/// <see cref="RoutesMainsJarvitel.AbsenceAuPlus"/>. Les durees se mesurent a l'horloge monotone du poste (Environment.TickCount64).
/// </summary>
public sealed class MainsJarvitel(IConfiguration configuration)
{
    /// <summary>Le plus long sommeil d'un appel entre deux regards sur l'application (fermee ? partie ?).</summary>
    private static readonly TimeSpan Releve = TimeSpan.FromSeconds(1);

    /// <summary>Un abonnement sans nouvelle depuis ce delai est oublie.</summary>
    private static readonly TimeSpan Oubli = TimeSpan.FromMinutes(10);

    private readonly ConcurrentDictionary<CleMains, Abonne> abonnes = new();
    private readonly ConcurrentDictionary<string, Appel> appels = new(StringComparer.Ordinal);

    /// <summary>Le plus long qu'un appel attend le resultat de l'application (<see cref="RoutesMainsJarvitel.ReglageDelai"/>, relu a chaque appel).</summary>
    public TimeSpan Delai
        => TimeSpan.FromSeconds(int.TryParse(configuration[RoutesMainsJarvitel.ReglageDelai], out var s) && s > 0 ? s : RoutesMainsJarvitel.DelaiParDefautS);

    /// <summary>
    /// Remet l'appel a l'application <paramref name="cle"/> et attend son resultat : <see cref="IssueMains.Fermee"/> tout de suite si
    /// elle n'est pas abonnee, ou des qu'elle part sans l'avoir pris ; <see cref="IssueMains.Delai"/> si elle l'a pris sans le rendre a temps.
    /// </summary>
    public async Task<(IssueMains Issue, ResultatMainsJarvitel? Resultat)> AppelerAsync(CleMains cle, AppelMainsJarvitel demande, CancellationToken ct)
    {
        if (!abonnes.TryGetValue(cle, out var abonne) || !abonne.Present()) return (IssueMains.Fermee, null);
        var id = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
        var appel = new Appel(cle, demande with { Appel = id });
        appels[id] = appel;
        try
        {
            lock (abonne.Verrou)
            {
                if (abonne.Ferme) return (IssueMains.Fermee, null);
                abonne.ARemettre.Add(appel);
                abonne.Lever();
            }
            var limite = Environment.TickCount64 + (long)Delai.TotalMilliseconds;
            while (true)
            {
                await Task.WhenAny(appel.Fin.Task, Task.Delay(Releve, ct));
                if (appel.Fin.Task.IsCompleted) return appel.Fin.Task.Result is { } rendu ? (IssueMains.Rendu, rendu) : (IssueMains.Fermee, null);
                ct.ThrowIfCancellationRequested();
                bool remis;
                lock (abonne.Verrou) remis = appel.Remis;
                if (!remis && !abonne.Present()) return (IssueMains.Fermee, null);
                if (Environment.TickCount64 >= limite) return (IssueMains.Delai, null);
            }
        }
        finally
        {
            appels.TryRemove(id, out _);
            lock (abonne.Verrou) abonne.ARemettre.Remove(appel);
        }
    }

    /// <summary>Les appels a remettre a l'application <paramref name="cle"/>, attendus jusqu'a <paramref name="attente"/> (liste vide ensuite).
    /// Tant qu'elle attend ici, elle est presente.</summary>
    public async Task<AppelMainsJarvitel[]> AttendreAppelsAsync(CleMains cle, TimeSpan attente, CancellationToken ct)
    {
        Oublier();
        var abonne = abonnes.AddOrUpdate(cle, _ => new Abonne(), (_, a) => a.Ferme ? new Abonne() : a);
        lock (abonne.Verrou) abonne.Attentes++;
        try
        {
            var fin = Environment.TickCount64 + (long)attente.TotalMilliseconds;
            while (true)
            {
                Task reveil;
                lock (abonne.Verrou)
                {
                    if (abonne.ARemettre.Count > 0)
                    {
                        var remis = abonne.ARemettre.ToArray();
                        abonne.ARemettre.Clear();
                        foreach (var a in remis) a.Remis = true;
                        return [.. remis.Select(a => a.Demande)];
                    }
                    reveil = abonne.Reveil.Task;
                }
                var reste = fin - Environment.TickCount64;
                if (reste <= 0) return [];
                await Task.WhenAny(reveil, Task.Delay(TimeSpan.FromMilliseconds(reste), ct));
                ct.ThrowIfCancellationRequested();
            }
        }
        finally
        {
            lock (abonne.Verrou)
            {
                abonne.Attentes--;
                abonne.VuLe = Environment.TickCount64;
            }
        }
    }

    /// <summary>Le resultat de l'appel <paramref name="id"/>, rendu par l'application <paramref name="cle"/> : null si cet appel ne lui a
    /// pas ete remis (inconnu, fini, ou d'une autre application) ; sinon vrai si rig.mjs l'attendait encore.</summary>
    public bool? Rendre(CleMains cle, string id, ResultatMainsJarvitel resultat)
    {
        if (!appels.TryGetValue(id, out var appel) || appel.Cle != cle || !abonnes.TryGetValue(cle, out var abonne)) return null;
        lock (abonne.Verrou)
            if (!appel.Remis) return null;
        return appel.Fin.TrySetResult(resultat);
    }

    /// <summary>L'application <paramref name="cle"/> se ferme : ses appels, remis ou non, echouent aussitot.</summary>
    public void Fermer(CleMains cle)
    {
        if (abonnes.TryRemove(cle, out var abonne))
            lock (abonne.Verrou)
            {
                abonne.Ferme = true;
                abonne.ARemettre.Clear();
                abonne.Lever();
            }
        foreach (var appel in appels.Values.Where(a => a.Cle == cle)) appel.Fin.TrySetResult(null);
    }

    /// <summary>Oublie les abonnements muets depuis <see cref="Oubli"/> (application disparue sans dire au revoir).</summary>
    private void Oublier()
    {
        var avant = Environment.TickCount64 - (long)Oubli.TotalMilliseconds;
        foreach (var (cle, abonne) in abonnes)
            lock (abonne.Verrou)
                if (abonne.Attentes == 0 && abonne.ARemettre.Count == 0 && abonne.VuLe < avant)
                    abonnes.TryRemove(new KeyValuePair<CleMains, Abonne>(cle, abonne));
    }

    private sealed class Abonne
    {
        public readonly object Verrou = new();
        public readonly List<Appel> ARemettre = [];
        public TaskCompletionSource Reveil = Neuf();
        public int Attentes;
        public long VuLe = Environment.TickCount64;
        public bool Ferme;

        /// <summary>Abonnee : elle attend ses appels, ou les a attendus il y a moins de 30 s.</summary>
        public bool Present()
        {
            lock (Verrou) return !Ferme && (Attentes > 0 || Environment.TickCount64 - VuLe < (long)RoutesMainsJarvitel.AbsenceAuPlus.TotalMilliseconds);
        }

        /// <summary>Reveille les attentes en cours (sous <see cref="Verrou"/>).</summary>
        public void Lever()
        {
            var courant = Reveil;
            Reveil = Neuf();
            courant.TrySetResult();
        }

        private static TaskCompletionSource Neuf() => new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    /// <summary>Un appel en cours ; <see cref="Fin"/> rend le resultat, ou null quand l'application s'est fermee.</summary>
    private sealed class Appel(CleMains cle, AppelMainsJarvitel demande)
    {
        public CleMains Cle { get; } = cle;
        public AppelMainsJarvitel Demande { get; } = demande;
        public TaskCompletionSource<ResultatMainsJarvitel?> Fin { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public bool Remis { get; set; }
    }
}
