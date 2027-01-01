using Microsoft.Data.SqlClient;

namespace RigV3.Serveur.Socle.Supervision;

/// <summary>
/// Une panne qui dure : des essais de plus en plus espaces, et la meme erreur ecrite une fois, puis une par heure.
/// Sans elle, un serveur dont la base avait disparu ecrivait 10 Go de journal par jour (2027-01-01, conv-3384).
/// </summary>
internal sealed class PanneSuivie(TimeSpan premiereAttente)
{
    /// <summary>L'attente la plus longue entre deux essais : une base revenue est reprise en une minute au plus.</summary>
    private static readonly TimeSpan AttenteMax = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan Rappel = TimeSpan.FromHours(1);

    private readonly Lock verrou = new();
    // Toutes les causes deja ecrites : une meme panne alterne (connexion coupee, puis refusee), sans etre neuve a chaque fois.
    private readonly Dictionary<string, long> ecrites = [];
    private int echecs;
    private long depuis, essaiLe;

    /// <summary>L'attente avant le prochain essai ; zero : il est du.</summary>
    public TimeSpan Attente
    {
        get
        {
            lock (verrou)
            {
                if (echecs == 0) return TimeSpan.Zero;
                var voulue = TimeSpan.FromTicks(Math.Min(AttenteMax.Ticks, premiereAttente.Ticks << Math.Min(echecs - 1, 10)));
                var reste = voulue - TimeProvider.System.GetElapsedTime(essaiLe);
                return reste > TimeSpan.Zero ? reste : TimeSpan.Zero;
            }
        }
    }

    /// <summary>Un essai a echoue ; vrai si l'erreur est a ecrire en entier (panne neuve, autre cause, ou rappel de l'heure).</summary>
    public bool Echec(Exception e)
    {
        // Le numero SQL, pas le message : il porte des durees et des identifiants qui changent a chaque essai.
        var vue = e is SqlException sql ? $"SQL {sql.Number}" : e.GetType().FullName!;
        lock (verrou)
        {
            var maintenant = TimeProvider.System.GetTimestamp();
            if (echecs++ == 0) depuis = maintenant;
            essaiLe = maintenant;
            if (ecrites.TryGetValue(vue, out var le) && TimeProvider.System.GetElapsedTime(le, maintenant) < Rappel) return false;
            ecrites[vue] = maintenant;
            return true;
        }
    }

    /// <summary>L'essai a reussi : la panne est finie. Rend sa duree et ses echecs ; null s'il n'y en avait pas.</summary>
    public (TimeSpan Duree, int Echecs)? Reussite()
    {
        lock (verrou)
        {
            if (echecs == 0) return null;
            var fin = (TimeProvider.System.GetElapsedTime(depuis), echecs);
            echecs = 0;
            ecrites.Clear();
            return fin;
        }
    }
}
