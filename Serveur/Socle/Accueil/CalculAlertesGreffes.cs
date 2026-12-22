using System.Diagnostics;
using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Socle.EcransMain;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Socle.Accueil;

/// <summary>Ce qu'un passage a fait dans un greffe : les comptes posés, ou la cause d'un échec.</summary>
/// <param name="Comptees">Les alertes qui ont un compte ; <paramref name="SansCompte"/> celles dont la requête a échoué ou traîné.</param>
public sealed record CalculGreffe(string Greffe, int Comptees, int SansCompte, TimeSpan Duree, string? Erreur);

/// <summary>
/// EXP-013 : LE SERVEUR CALCULE LES ALERTES DE CHAQUE GREFFE ET LES SERT AUX ÉCRANS (lot 3 du plan-78e3a1ea, 18/12/2026).
///
/// SOURCE (ancien RIG, D:\RigApplication\Source\Outils\Exe\SERVICES\ServiceAlertes) : un service Windows tient en mémoire, par greffe, le
/// compte de chaque alerte (GestionnaireAlertes.donnéesAlertesParGreffe, :16) ; il les recalcule sans cesse (RafraichitDonnéesAlertes,
/// :339-351 ; tous les greffes ensemble au démarrage, Parallel.ForEach, :322-337) et les postes ne font que les lire (FournitAlertes,
/// :373-379 : aucune requête au moment où un accueil demande). Une alerte qui échoue ne retient pas les autres (CalculeValeurCompteur,
/// :396-411). Une alerte limitée à des greffes (DESCALRT_GREFFE) n'est calculée que pour eux (ChargeAlertesEnMémoireCache, :240-253).
///
/// V3 : <see cref="PasserAsync"/> compte, pour chaque greffe du catalogue dont la base V3 existe, ses alertes (LectureAlertes.LireAsync : les
/// requêtes de RIG v2, les greffes de chacune, une panne par alerte) et les dépose dans le cache que la route de l'accueil sert déjà
/// (ComptesPartages, RoutesAlertes.Alertes). Le passage suivant part <see cref="Reglage"/> secondes après le début du précédent (60 par
/// défaut : la minute de relève d'un accueil) ; les comptes posés valent deux périodes, le temps qu'un passage lent finisse. Avant le premier
/// passage, ou si un greffe a manqué le sien, la route compte à la demande comme avant (une lecture par greffe et par 45 s).
/// Les greffes sont comptés <see cref="EnParallele"/> à la fois : une base muette ne retarde pas les autres.
/// </summary>
public sealed class CalculAlertesGreffes(CatalogueGreffes catalogue, ComptesPartages partages, IConfiguration configuration,
                                         ILogger<CalculAlertesGreffes> journal) : BackgroundService
{
    public const string Reglage = "Accueil:CalculAlertesSecondes";
    public const int ParDefautSecondes = 60;
    public const int EnParallele = 4;

    /// <summary>L'événement de journal d'un greffe dont les alertes n'ont pas pu être comptées.</summary>
    public static readonly EventId EvenementCalculImpossible = new(51130, "CalculAlertesImpossible");

    public TimeSpan Periode => TimeSpan.FromSeconds(
        int.TryParse(configuration[Reglage], NumberStyles.None, CultureInfo.InvariantCulture, out var s) && s > 0 ? s : ParDefautSecondes);

    /// <summary>Un passage sur tous les greffes du catalogue dont la base V3 existe ; rend ce qu'il a fait dans chacun.</summary>
    public async Task<IReadOnlyList<CalculGreffe>> PasserAsync(CancellationToken ct = default)
    {
        var fiches = (await catalogue.ListerAsync(ct)).Where(f => f.BaseV3CreeeLe is not null).ToList();
        var validite = Periode * 2;
        using var places = new SemaphoreSlim(EnParallele);
        return await Task.WhenAll(fiches.Select(async f =>
        {
            await places.WaitAsync(ct);
            try { return await CompterAsync(f.Code, validite, ct); }
            finally { places.Release(); }
        }));
    }

    private async Task<CalculGreffe> CompterAsync(string greffe, TimeSpan validite, CancellationToken ct)
    {
        var debut = Stopwatch.GetTimestamp();
        try
        {
            await using var cn = await catalogue.OuvrirBaseV3Async(greffe, ct);
            var lues = await LectureAlertes.LireAsync(cn, greffe, ct,
                (code, e) => journal.LogWarning(e, "Calcul de fond : l'alerte {Code} du greffe {Greffe} n'a pas été comptée.", code, greffe));
            await partages.Poser(greffe, lues, validite, ct);
            return new CalculGreffe(greffe, lues.Comptes.Count(c => c.Nombre is not null), lues.Comptes.Count(c => c.Nombre is null),
                                    Stopwatch.GetElapsedTime(debut), null);
        }
        catch (Exception e) when (e is BaseGreffeInjoignable or GreffeInconnu or SqlException)
        {
            // Le greffe garde ses derniers comptes jusqu'à leur fin de validité ; la route compte ensuite à la demande, et dit la panne.
            journal.LogWarning(EvenementCalculImpossible, e, "Calcul de fond des alertes du greffe {Greffe} impossible : {Cause}", greffe, e.Message);
            return new CalculGreffe(greffe, 0, 0, Stopwatch.GetElapsedTime(debut), e.Message);
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            var debut = Stopwatch.GetTimestamp();
            try { await PasserAsync(stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
            catch (Exception e) when (e is SqlException or InvalidOperationException)
            {
                // La base commune (le catalogue) ne répond pas : le passage suivant réessaie ; la cause est au journal.
                journal.LogError(EvenementCalculImpossible, e, "Calcul de fond des alertes impossible (catalogue des greffes) : {Cause}", e.Message);
            }
            var reste = Periode - Stopwatch.GetElapsedTime(debut);
            try { await Task.Delay(reste > TimeSpan.Zero ? reste : TimeSpan.Zero, stoppingToken); }
            catch (OperationCanceledException) { return; }
        }
    }
}
