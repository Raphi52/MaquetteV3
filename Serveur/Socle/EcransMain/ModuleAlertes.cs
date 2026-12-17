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
            if (g.Lues is not null && Stopwatch.GetElapsedTime(g.Le) < Duree) return Results.Ok(g.Lues);
            var (reponse, lues) = await lire();
            (g.Lues, g.Le) = (lues, Stopwatch.GetTimestamp());
            return reponse;
        }
        finally { g.Tour.Release(); }
    }
}
