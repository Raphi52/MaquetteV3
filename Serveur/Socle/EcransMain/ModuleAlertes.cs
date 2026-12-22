using System.Collections.Concurrent;
using System.Diagnostics;
using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Identite;

namespace RigV3.Serveur.Socle.EcransMain;

/// <summary>Les comptes de l'accueil (LectureAlertes.cs) : la route, relue chaque minute par chaque accueil ouvert.</summary>
internal sealed class ModuleAlertes : IModuleServeur
{
    public void Inscrire(IServiceCollection services, IConfiguration configuration) => services.AddSingleton<ComptesPartages>();

    public void Brancher(IEndpointRouteBuilder routes)
        => routes.MapGet(RoutesAlertes.Alertes, (string greffe, CatalogueGreffes c, ComptesPartages partages, ILogger<ModuleAlertes> journal, CancellationToken ct)
            => partages.RepondreAsync(greffe, async () =>
            {
                AlertesLues? lues = null;
                var reponse = await ModuleEcransMain.SurLaBase(c, greffe, ct, async cn => Results.Ok(lues = await LectureAlertes.LireAsync(cn, greffe, ct,
                    (code, e) => journal.LogWarning(e, "Accueil : l'alerte {Code} du greffe {Greffe} n'a pas été comptée.", code, greffe))));
                return (reponse, lues);
            }, ct))
            .RequireAuthorization(PolitiquesSocle.AgentAdmis);
}

/// <summary>
/// UNE lecture des comptes par greffe et par minute, pour tous ses accueils : les comptes sont ceux du greffe, pas de l'agent, et les lire
/// prend 13 s sur RIG_DEV entier (5 millions de demandes, 1,9 million d'actes, LectureAlertes.Delai). RIG v2 fait de même : un seul service
/// compte pour tout le greffe. Celui qui arrive pendant une lecture en attend la réponse au lieu d'en lancer une autre.
/// Depuis EXP-013 (lot 3 du plan-78e3a1ea), le calcul de fond du serveur (Serveur/Socle/Accueil/CalculAlertesGreffes.cs) y dépose les comptes
/// de chaque greffe (<see cref="Poser"/>) : un accueil les reçoit sans rien compter ; la lecture à la demande ne sert plus qu'avant son premier
/// passage, ou si un passage manque.
/// </summary>
public sealed class ComptesPartages
{
    /// <summary>Moins que la minute d'un accueil : chacune de ses relèves a des comptes neufs, ou lus par un autre depuis la précédente.</summary>
    public static readonly TimeSpan Duree = TimeSpan.FromSeconds(45);

    private sealed class ComptesDuGreffe
    {
        public readonly SemaphoreSlim Tour = new(1, 1);
        public AlertesLues? Lues;
        public long Le;
        public TimeSpan Validite = Duree;
    }

    private readonly ConcurrentDictionary<string, ComptesDuGreffe> greffes = new(StringComparer.Ordinal);

    /// <summary>Les comptes gardés, ou ceux que rend <paramref name="lire"/>. Une lecture sans comptes (greffe inconnu, base muette) rend sa
    /// réponse et ne se garde pas.</summary>
    public async Task<IResult> RepondreAsync(string greffe, Func<Task<(IResult Reponse, AlertesLues? Lues)>> lire, CancellationToken ct)
    {
        var g = greffes.GetOrAdd(greffe, _ => new());
        await g.Tour.WaitAsync(ct);
        try
        {
            if (g.Lues is not null && Stopwatch.GetElapsedTime(g.Le) < g.Validite) return Results.Ok(g.Lues);
            var (reponse, lues) = await lire();
            (g.Lues, g.Le, g.Validite) = (lues, Stopwatch.GetTimestamp(), Duree);
            return reponse;
        }
        finally { g.Tour.Release(); }
    }

    /// <summary>Les comptes que le calcul de fond vient de faire pour <paramref name="greffe"/> : servis tels quels pendant
    /// <paramref name="validite"/> (le passage suivant les remplace avant).</summary>
    public async Task Poser(string greffe, AlertesLues lues, TimeSpan validite, CancellationToken ct)
    {
        var g = greffes.GetOrAdd(greffe, _ => new());
        await g.Tour.WaitAsync(ct);
        try { (g.Lues, g.Le, g.Validite) = (lues, Stopwatch.GetTimestamp(), validite); }
        finally { g.Tour.Release(); }
    }

    /// <summary>Les comptes gardés pour <paramref name="greffe"/>, frais ou non ; null s'il n'en a aucun.</summary>
    public AlertesLues? Gardes(string greffe) => greffes.TryGetValue(greffe, out var g) ? g.Lues : null;
}
