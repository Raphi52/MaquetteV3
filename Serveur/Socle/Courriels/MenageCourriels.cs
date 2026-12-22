using Microsoft.Data.SqlClient;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Socle.Courriels;

/// <summary>
/// LE MENAGE QUOTIDIEN DES TRACES D'ENVOI (SOC-006 T03, CA04). Chaque jour a <see cref="OptionsCourriels.HeureMenage"/>
/// (heure du serveur), il efface dans la base V3 de chaque greffe du catalogue les traces plus anciennes que
/// <see cref="OptionsCourriels.ConservationJours"/> (90 jours, comme la V2 : EmailEnvoiTrace.RETENTION_JOURS_DEFAUT).
/// La V2 purgeait au lancement de RIG_Send_Email, greffe par greffe ; le serveur de la V3 n'a pas de lancement par
/// envoi, il passe une fois par jour sur tous les greffes (<see cref="MenageQuotidien"/>). La duree reste un reglage : elle est
/// a valider par le delegue a la protection des donnees d'Amitel (la table garde des adresses et des objets de courriers judiciaires).
/// </summary>
public sealed class MenageCourriels(OptionsCourriels options, CatalogueGreffes catalogue, ILogger<MenageCourriels> journal)
    : MenageQuotidien("courriels", options.HeureMenage, options.ConservationJours, EvenementMenageImpossible, catalogue, journal)
{
    /// <summary>L'evenement de journal d'un greffe que le menage n'a pas pu nettoyer.</summary>
    public static readonly EventId EvenementMenageImpossible = new(51063, "MenageCourrielsImpossible");

    protected override Task<int> EffacerAsync(SqlConnection cn, int jours, CancellationToken ct) => TracesCourriels.PurgerAsync(cn, jours, ct);
}
