using System.Data;
using Microsoft.Data.SqlClient;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Socle.Saisies;

/// <summary>Combien de temps une saisie commencee est gardee : section « Saisies » de la configuration du serveur.</summary>
public sealed class OptionsSaisies
{
    public const string CleConservation = "Saisies:ConservationJours", CleHeure = "Saisies:Menage:Heure";

    /// <summary><c>Saisies:ConservationJours</c> : une saisie sans changement depuis plus longtemps est effacee. 30 par defaut.</summary>
    public int ConservationJours { get; init; } = 30;

    /// <summary><c>Saisies:Menage:Heure</c> : l'heure (locale du serveur) du menage quotidien, 03:30 par defaut.</summary>
    public TimeSpan HeureMenage { get; init; } = new(3, 30, 0);

    /// <summary>Lit la section ; une duree nulle ou negative, qui effacerait tout, arrete le demarrage.</summary>
    public static OptionsSaisies Lire(IConfiguration configuration)
    {
        var defaut = new OptionsSaisies();
        var options = new OptionsSaisies
        {
            ConservationJours = configuration.GetValue(CleConservation, defaut.ConservationJours),
            HeureMenage = configuration.GetValue(CleHeure, defaut.HeureMenage),
        };
        if (options.ConservationJours <= 0)
            throw new InvalidOperationException($"{CleConservation} vaut {options.ConservationJours} : une duree en jours, positive, est attendue.");
        return options;
    }
}

/// <summary>Le menage quotidien des saisies sans changement depuis <see cref="OptionsSaisies.ConservationJours"/> jours (SOC-030).</summary>
public sealed class MenageSaisies(OptionsSaisies options, CatalogueGreffes catalogue, ILogger<MenageSaisies> journal)
    : MenageQuotidien("saisies commencees", options.HeureMenage, options.ConservationJours, EvenementMenageImpossible, catalogue, journal)
{
    /// <summary>L'evenement de journal d'un greffe que le menage n'a pas pu nettoyer.</summary>
    public static readonly EventId EvenementMenageImpossible = new(51065, "MenageSaisiesImpossible");

    protected override async Task<int> EffacerAsync(SqlConnection cn, int jours, CancellationToken ct)
    {
        // En cas d'interblocage avec l'envoi d'un agent, c'est le menage qui cede : il repasse demain.
        await using var cmd = new SqlCommand("""
            SET DEADLOCK_PRIORITY LOW;
            DELETE FROM soc.SaisieEnCours WHERE ModifieeLe < DATEADD(DAY, -@jours, SYSDATETIME());
            """, cn);
        cmd.Parameters.Add(new SqlParameter("@jours", SqlDbType.Int) { Value = jours });
        return await cmd.ExecuteNonQueryAsync(ct);
    }
}
