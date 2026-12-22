using Microsoft.Data.SqlClient;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Socle;

/// <summary>Ce qu'un passage d'un menage a fait dans un greffe : lignes effacees, ou la cause d'un echec.</summary>
public sealed record MenageGreffe(string Greffe, int Effacees, string? Erreur);

/// <summary>
/// UN MENAGE QUOTIDIEN, GREFFE PAR GREFFE : chaque jour a <paramref name="heure"/> (heure du serveur), il efface dans la base V3 de
/// chaque greffe du catalogue ce qui a plus de <paramref name="jours"/> jours. Un greffe dont la base ne repond pas est note au journal
/// et n'arrete pas les autres. Une classe derivee dit seulement quoi effacer (courriels : SOC-006 ; saisies commencees : SOC-030).
/// </summary>
/// <param name="quoi">Ce qui est efface, pour le journal du serveur : « courriels ».</param>
/// <param name="impossible">L'evenement de journal d'un greffe que ce menage n'a pas pu nettoyer.</param>
public abstract class MenageQuotidien(string quoi, TimeSpan heure, int jours, EventId impossible, CatalogueGreffes catalogue, ILogger journal)
    : BackgroundService
{
    /// <summary>Efface dans la base d'un greffe ce qui a plus de <paramref name="jours"/> jours ; rend le nombre de lignes.</summary>
    protected abstract Task<int> EffacerAsync(SqlConnection cn, int jours, CancellationToken ct);

    /// <summary>Un passage du menage sur tous les greffes du catalogue ; rend ce qu'il a fait dans chacun.</summary>
    public async Task<IReadOnlyList<MenageGreffe>> PasserAsync(CancellationToken ct = default)
    {
        var bilan = new List<MenageGreffe>();
        foreach (var fiche in await catalogue.ListerAsync(ct))
        {
            try
            {
                await using var cn = await catalogue.OuvrirBaseV3Async(fiche.Code, ct);
                var effacees = await EffacerAsync(cn, jours, ct);
                bilan.Add(new MenageGreffe(fiche.Code, effacees, null));
                if (effacees > 0)
                    journal.LogInformation("Menage des {Quoi} du greffe {Greffe} : {Nombre} ligne(s) de plus de {Jours} jours effacee(s).",
                        quoi, fiche.Code, effacees, jours);
            }
            catch (Exception e) when (e is GreffeInconnu or BaseGreffeInjoignable or SqlException)
            {
                bilan.Add(new MenageGreffe(fiche.Code, 0, e.Message));
                journal.LogError(impossible, e, "Menage des {Quoi} du greffe {Greffe} impossible : {Cause}", quoi, fiche.Code, e.Message);
            }
        }
        return bilan;
    }

    /// <summary>Le delai jusqu'au prochain passage, a l'heure du menage (aujourd'hui si elle n'est pas passee, sinon demain).</summary>
    public static TimeSpan AttenteJusquA(TimeSpan heure, DateTime maintenant)
    {
        var prochain = maintenant.Date + heure;
        if (prochain <= maintenant) prochain = prochain.AddDays(1);
        return prochain - maintenant;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try { await Task.Delay(AttenteJusquA(heure, DateTime.Now), stoppingToken); }
            catch (OperationCanceledException) { return; }
            try { await PasserAsync(stoppingToken); }
            catch (OperationCanceledException) { return; }
            catch (Exception e) when (e is SqlException or InvalidOperationException)
            {
                // La base commune (le catalogue) ne repond pas : le passage de demain reessaiera ; la cause est au journal.
                journal.LogError(impossible, e, "Menage des {Quoi} impossible (catalogue des greffes) : {Cause}", quoi, e.Message);
            }
        }
    }
}
