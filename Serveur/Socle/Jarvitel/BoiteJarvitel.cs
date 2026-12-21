using System.Data;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.Jarvitel;

namespace RigV3.Serveur.Socle.Jarvitel;

/// <summary>Ce qu'un depot de l'agent a donne.</summary>
public enum IssueDepotJarvitel { Fait, EchangeInconnu, AutreSession }

/// <summary>Ce qu'un geste du relais (fil, reponse) a donne.</summary>
public enum IssueRelaisJarvitel { Fait, Inconnu, Conflit }

/// <summary>Un echange tel que la base le garde (pour les mains de Jarvitel, lot 4 : a quelle application parler).</summary>
public sealed record EchangeEnBase(long Id, string Agent, string Greffe, string SessionApp, string? Fil, DateTime OuvertLe);

/// <summary>
/// LA BOITE JARVITEL du serveur (plan-9741df71, lot 1) : messages de l'agent et reponses de Jarvitel, dans la base commune
/// (soc.EchangeJarvitel, soc.MessageJarvitel, migration SOC-027). Rien n'est garde en memoire que la base ne sache : un
/// serveur neuf sur la meme base reprend la ou l'autre s'est arrete.
///
/// La memoire ne sert qu'a deux choses :
///  - REVEILLER les attentes longues (prise du relais, lecture de l'agent) des qu'un depot ou une reponse arrive sur CE serveur.
///    Elles relisent aussi la base toutes les <see cref="Releve"/> : un depot fait par un autre serveur sur la meme base est vu ;
///  - le dernier SIGNE DE VIE du relais (<see cref="Vu"/>), pour « Jarvitel joignable ». Un serveur qui redemarre ne l'a plus :
///    le relais, qui revient au plus tard a la fin de son attente longue (25 s), le reprend.
///
/// Les delais de reprise (15 min) se jugent en SQL sur l'horloge de la base (SYSUTCDATETIME), la meme pour tous les serveurs.
/// </summary>
public sealed class BoiteJarvitel(BaseRig commune, TimeProvider horloge)
{
    /// <summary>Le plus long sommeil d'une attente longue entre deux lectures de la base.</summary>
    internal static readonly TimeSpan Releve = TimeSpan.FromSeconds(1);

    private const string SensAgent = "agent", SensJarvitel = "jarvitel";
    private const string Attente = "attente", Pris = "pris", Repondu = "repondu", Nouveau = "nouveau", Lu = "lu";

    private readonly Signal deposes = new(), reponses = new();
    private long dernierSigne = long.MinValue;   // ticks UTC du dernier signe de vie du relais

    // ---- Le relais : signe de vie ----------------------------------------------------------------------------------

    /// <summary>Le relais vient de se montrer (tout appel admis du relais).</summary>
    public void Vu() => Interlocked.Exchange(ref dernierSigne, horloge.GetUtcNow().UtcTicks);

    /// <summary>Jarvitel est joignable : le relais s'est montre a ce serveur depuis moins de 60 s.</summary>
    public EtatRelaisJarvitel EtatRelais()
    {
        var ticks = Interlocked.Read(ref dernierSigne);
        if (ticks == long.MinValue) return new EtatRelaisJarvitel(false, null);
        var vuLe = new DateTimeOffset(ticks, TimeSpan.Zero);
        return new EtatRelaisJarvitel(horloge.GetUtcNow() - vuLe < RoutesBoiteJarvitel.RelaisVuDepuisAuPlus, vuLe);
    }

    // ---- L'agent -----------------------------------------------------------------------------------------------

    /// <summary>
    /// Depose le message de l'agent <paramref name="agent"/> (son compte dans la base de <paramref name="greffe"/>). Sans
    /// <paramref name="echange"/>, ouvre un echange a son nom, dans ce greffe et pour cette session de l'application. Un echange
    /// d'un autre agent ou d'un autre greffe est <see cref="IssueDepotJarvitel.EchangeInconnu"/> (il n'existe pas pour lui) ;
    /// ouvert par une autre session de l'application, <see cref="IssueDepotJarvitel.AutreSession"/>.
    /// </summary>
    public async Task<(IssueDepotJarvitel Issue, long Echange, long Message)> DeposerAsync(
        string agent, string greffe, string session, long? echange, string texte, byte[]? capture, CancellationToken ct)
    {
        await using var cn = await commune.OuvrirAsync(ct);
        await using var tx = (SqlTransaction)await cn.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        long idEchange;
        if (echange is { } demande)
        {
            await using var lire = Commande(cn, tx, """
                SELECT SessionApp FROM soc.EchangeJarvitel WITH (UPDLOCK, ROWLOCK)
                WHERE Id = @e AND Agent = @agent AND Greffe = @greffe;
                """);
            lire.Parameters.Add("@e", SqlDbType.BigInt).Value = demande;
            Agent(lire, agent, greffe);
            if (await lire.ExecuteScalarAsync(ct) is not string sessionDeLEchange) return (IssueDepotJarvitel.EchangeInconnu, 0, 0);
            if (!string.Equals(sessionDeLEchange, session, StringComparison.Ordinal)) return (IssueDepotJarvitel.AutreSession, 0, 0);
            idEchange = demande;
        }
        else
        {
            await using var ouvrir = Commande(cn, tx, """
                INSERT INTO soc.EchangeJarvitel (Agent, Greffe, SessionApp) OUTPUT inserted.Id VALUES (@agent, @greffe, @session);
                """);
            Agent(ouvrir, agent, greffe);
            ouvrir.Parameters.Add("@session", SqlDbType.NVarChar, RoutesBoiteJarvitel.SessionAuPlus).Value = session;
            idEchange = (long)(await ouvrir.ExecuteScalarAsync(ct))!;
        }

        await using var poser = Commande(cn, tx, """
            INSERT INTO soc.MessageJarvitel (IdEchange, Sens, Texte, Capture, Etat) OUTPUT inserted.Id
            VALUES (@e, 'agent', @texte, @capture, 'attente');
            UPDATE soc.EchangeJarvitel SET DernierMessageLe = SYSUTCDATETIME() WHERE Id = @e;
            """);
        poser.Parameters.Add("@e", SqlDbType.BigInt).Value = idEchange;
        poser.Parameters.Add("@texte", SqlDbType.NVarChar, -1).Value = texte;
        poser.Parameters.Add("@capture", SqlDbType.VarBinary, -1).Value = (object?)capture ?? DBNull.Value;
        var idMessage = (long)(await poser.ExecuteScalarAsync(ct))!;
        await tx.CommitAsync(ct);
        deposes.Lever();
        return (IssueDepotJarvitel.Fait, idEchange, idMessage);
    }

    /// <summary>
    /// La reponse au message <paramref name="message"/> de l'agent, attendue jusqu'a <paramref name="attente"/> ; « pas encore »
    /// (<see cref="ReponseBoiteJarvitel.PasEncore"/>) passe ce delai. Null : ce message n'est pas un message de CET agent dans
    /// CE greffe (inconnu, ou d'un autre).
    /// </summary>
    public Task<ReponseBoiteJarvitel?> AttendreReponseAsync(string agent, string greffe, long message, TimeSpan attente, CancellationToken ct)
        => AttendreAsync(reponses, attente, r => r is null || !r.PasEncore, () => LireReponseAsync(agent, greffe, message, ct), ct);

    private async Task<ReponseBoiteJarvitel?> LireReponseAsync(string agent, string greffe, long message, CancellationToken ct)
    {
        await using var cn = await commune.OuvrirAsync(ct);
        await using var lire = Commande(cn, null, """
            SELECT m.IdEchange, m.Etat, e.FilAutowin, r.Id, r.Texte, r.CreeLe, r.Etat
            FROM soc.MessageJarvitel m
            JOIN soc.EchangeJarvitel e ON e.Id = m.IdEchange
            LEFT JOIN soc.MessageJarvitel r ON r.RepondA = m.Id
            WHERE m.Id = @m AND m.Sens = 'agent' AND e.Agent = @agent AND e.Greffe = @greffe;
            """);
        lire.Parameters.Add("@m", SqlDbType.BigInt).Value = message;
        Agent(lire, agent, greffe);
        ReponseBoiteJarvitel reponse;
        long? aMarquer = null;
        await using (var l = await lire.ExecuteReaderAsync(ct))
        {
            if (!await l.ReadAsync(ct)) return null;
            var etat = l.GetString(1) switch { Pris => EtatBoiteJarvitel.Pris, Repondu => EtatBoiteJarvitel.Repondu, _ => EtatBoiteJarvitel.Attente };
            var fil = l.IsDBNull(2) ? null : l.GetString(2);
            if (l.IsDBNull(3)) reponse = new ReponseBoiteJarvitel(l.GetInt64(0), message, etat, fil, null, null);
            else
            {
                reponse = new ReponseBoiteJarvitel(l.GetInt64(0), message, EtatBoiteJarvitel.Repondu, fil, l.GetString(4),
                                                   new DateTimeOffset(DateTime.SpecifyKind(l.GetDateTime(5), DateTimeKind.Utc)));
                if (l.GetString(6) == Nouveau) aMarquer = l.GetInt64(3);
            }
        }
        if (aMarquer is { } id)
        {
            await using var marquer = Commande(cn, null, "UPDATE soc.MessageJarvitel SET Etat = 'lu', FiniLe = SYSUTCDATETIME() WHERE Id = @r AND Etat = 'nouveau';");
            marquer.Parameters.Add("@r", SqlDbType.BigInt).Value = id;
            await marquer.ExecuteNonQueryAsync(ct);
        }
        return reponse;
    }

    // ---- Le relais -----------------------------------------------------------------------------------------------

    /// <summary>
    /// Prend les messages a porter a Autowin, attendus jusqu'a <paramref name="attente"/> (liste vide passe ce delai). A prendre :
    /// un message d'agent en attente, ou pris depuis plus de <see cref="RoutesBoiteJarvitel.RepriseApres"/> sans reponse (son
    /// relais est mort) ; et seulement le plus ancien non repondu de son echange : un fil Autowin ne recoit pas un message
    /// pendant qu'il travaille sur le precedent. Deux relais ne prennent jamais le meme message (UPDLOCK, READPAST).
    /// </summary>
    public Task<IReadOnlyList<MessagePourRelais>> AttendrePriseAsync(TimeSpan attente, CancellationToken ct)
        => AttendreAsync(deposes, attente, l => l.Count > 0, () => PrendreAsync(ct), ct);

    private async Task<IReadOnlyList<MessagePourRelais>> PrendreAsync(CancellationToken ct)
    {
        await using var cn = await commune.OuvrirAsync(ct);
        await using var prendre = Commande(cn, null, """
            DECLARE @pris TABLE (Id bigint PRIMARY KEY);
            WITH aPrendre AS (
                SELECT TOP (@n) m.Etat, m.PrisLe, m.Prises, m.Id
                FROM soc.MessageJarvitel m WITH (UPDLOCK, READPAST, ROWLOCK)
                WHERE m.Sens = 'agent'
                  AND (m.Etat = 'attente' OR (m.Etat = 'pris' AND m.PrisLe <= DATEADD(second, -@reprise, SYSUTCDATETIME())))
                  AND NOT EXISTS (SELECT 1 FROM soc.MessageJarvitel avant
                                  WHERE avant.IdEchange = m.IdEchange AND avant.Sens = 'agent' AND avant.Id < m.Id AND avant.Etat <> 'repondu')
                ORDER BY m.Id)
            UPDATE aPrendre SET Etat = 'pris', PrisLe = SYSUTCDATETIME(), Prises = Prises + 1 OUTPUT inserted.Id INTO @pris;
            SELECT m.Id, m.IdEchange, e.FilAutowin, e.Agent, e.Greffe, e.SessionApp, m.Texte, m.Capture, m.CreeLe, m.Prises
            FROM @pris p
            JOIN soc.MessageJarvitel m ON m.Id = p.Id
            JOIN soc.EchangeJarvitel e ON e.Id = m.IdEchange
            ORDER BY m.Id;
            """);
        prendre.Parameters.Add("@n", SqlDbType.Int).Value = RoutesBoiteJarvitel.PriseAuPlus;
        prendre.Parameters.Add("@reprise", SqlDbType.Int).Value = (int)RoutesBoiteJarvitel.RepriseApres.TotalSeconds;
        var pris = new List<MessagePourRelais>();
        await using var l = await prendre.ExecuteReaderAsync(ct);
        while (await l.ReadAsync(ct))
            pris.Add(new MessagePourRelais(l.GetInt64(0), l.GetInt64(1), l.IsDBNull(2) ? null : l.GetString(2), l.GetString(3),
                l.GetString(4), l.GetString(5), l.GetString(6), l.IsDBNull(7) ? null : (byte[])l[7],
                new DateTimeOffset(DateTime.SpecifyKind(l.GetDateTime(8), DateTimeKind.Utc)), l.GetInt32(9)));
        return pris;
    }

    /// <summary>Pose le fil Autowin de l'echange : <see cref="IssueRelaisJarvitel.Conflit"/> s'il en a deja un autre, ou si ce
    /// fil est deja celui d'un autre echange.</summary>
    public async Task<IssueRelaisJarvitel> PoserFilAsync(long echange, string fil, CancellationToken ct)
    {
        await using var cn = await commune.OuvrirAsync(ct);
        await using var poser = Commande(cn, null, """
            UPDATE soc.EchangeJarvitel SET FilAutowin = @fil WHERE Id = @e AND (FilAutowin IS NULL OR FilAutowin = @fil);
            DECLARE @poses int = @@ROWCOUNT;
            SELECT @poses, (SELECT COUNT(*) FROM soc.EchangeJarvitel WHERE Id = @e);
            """);
        poser.Parameters.Add("@e", SqlDbType.BigInt).Value = echange;
        poser.Parameters.Add("@fil", SqlDbType.NVarChar, 17).Value = fil;
        try
        {
            await using var l = await poser.ExecuteReaderAsync(ct);
            await l.ReadAsync(ct);
            return l.GetInt32(0) == 1 ? IssueRelaisJarvitel.Fait : l.GetInt32(1) == 0 ? IssueRelaisJarvitel.Inconnu : IssueRelaisJarvitel.Conflit;
        }
        catch (SqlException e) when (e.Number is 2601 or 2627) { return IssueRelaisJarvitel.Conflit; }   // fil d'un autre echange
    }

    /// <summary>Poste la reponse de Jarvitel au message d'agent <paramref name="message"/> : <see cref="IssueRelaisJarvitel.Conflit"/>
    /// s'il a deja la sienne.</summary>
    public async Task<IssueRelaisJarvitel> RepondreAsync(long message, string texte, CancellationToken ct)
    {
        await using var cn = await commune.OuvrirAsync(ct);
        await using var tx = (SqlTransaction)await cn.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        await using var lire = Commande(cn, tx, "SELECT IdEchange, Etat FROM soc.MessageJarvitel WITH (UPDLOCK, ROWLOCK) WHERE Id = @m AND Sens = 'agent';");
        lire.Parameters.Add("@m", SqlDbType.BigInt).Value = message;
        long echange;
        await using (var l = await lire.ExecuteReaderAsync(ct))
        {
            if (!await l.ReadAsync(ct)) return IssueRelaisJarvitel.Inconnu;
            if (l.GetString(1) == Repondu) return IssueRelaisJarvitel.Conflit;
            echange = l.GetInt64(0);
        }
        await using var poser = Commande(cn, tx, """
            INSERT INTO soc.MessageJarvitel (IdEchange, Sens, Texte, Etat, RepondA) VALUES (@e, 'jarvitel', @texte, 'nouveau', @m);
            UPDATE soc.MessageJarvitel SET Etat = 'repondu', FiniLe = SYSUTCDATETIME() WHERE Id = @m;
            UPDATE soc.EchangeJarvitel SET DernierMessageLe = SYSUTCDATETIME() WHERE Id = @e;
            """);
        poser.Parameters.Add("@e", SqlDbType.BigInt).Value = echange;
        poser.Parameters.Add("@m", SqlDbType.BigInt).Value = message;
        poser.Parameters.Add("@texte", SqlDbType.NVarChar, -1).Value = texte;
        await poser.ExecuteNonQueryAsync(ct);
        await tx.CommitAsync(ct);
        reponses.Lever();
        return IssueRelaisJarvitel.Fait;
    }

    /// <summary>L'echange du fil Autowin <paramref name="fil"/> ; null s'il n'y en a pas (lot 4 : a quelle application parler).</summary>
    public async Task<EchangeEnBase?> EchangeDuFilAsync(string fil, CancellationToken ct)
    {
        await using var cn = await commune.OuvrirAsync(ct);
        await using var lire = Commande(cn, null, "SELECT Id, Agent, Greffe, SessionApp, FilAutowin, OuvertLe FROM soc.EchangeJarvitel WHERE FilAutowin = @fil;");
        lire.Parameters.Add("@fil", SqlDbType.NVarChar, 17).Value = fil;
        await using var l = await lire.ExecuteReaderAsync(ct);
        return await l.ReadAsync(ct)
            ? new EchangeEnBase(l.GetInt64(0), l.GetString(1), l.GetString(2), l.GetString(3), l.GetString(4), DateTime.SpecifyKind(l.GetDateTime(5), DateTimeKind.Utc))
            : null;
    }

    // ---- Outils ----------------------------------------------------------------------------------------------------

    /// <summary>
    /// L'attente longue : relit par <paramref name="lire"/> jusqu'a ce que <paramref name="fini"/> soit vrai ou que
    /// <paramref name="attente"/> soit passee, en dormant jusqu'au prochain <paramref name="reveil"/> ou au plus <see cref="Releve"/>.
    /// Le reveil est pris AVANT la lecture : un signal leve entre la lecture et le sommeil n'est pas perdu.
    /// </summary>
    private async Task<T> AttendreAsync<T>(Signal reveil, TimeSpan attente, Func<T, bool> fini, Func<Task<T>> lire, CancellationToken ct)
    {
        var fin = horloge.GetTimestamp() + (long)(attente.TotalSeconds * horloge.TimestampFrequency);
        while (true)
        {
            var prochain = reveil.Prochain;
            var lu = await lire();
            var restant = fin - horloge.GetTimestamp();
            if (fini(lu) || restant <= 0) return lu;
            var sommeil = TimeSpan.FromSeconds(Math.Min(restant / (double)horloge.TimestampFrequency, Releve.TotalSeconds));
            await Task.WhenAny(prochain, Task.Delay(sommeil, ct));
            ct.ThrowIfCancellationRequested();
        }
    }

    private static SqlCommand Commande(SqlConnection cn, SqlTransaction? tx, string sql) => new(sql, cn, tx);

    private static void Agent(SqlCommand cmd, string agent, string greffe)
    {
        cmd.Parameters.Add("@agent", SqlDbType.NVarChar, 35).Value = agent;
        cmd.Parameters.Add("@greffe", SqlDbType.NVarChar, 20).Value = greffe;
    }

    /// <summary>Un reveil pour toutes les attentes en cours : <see cref="Lever"/> les libere, la suivante attend le prochain.</summary>
    private sealed class Signal
    {
        private TaskCompletionSource courant = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task Prochain => Volatile.Read(ref courant).Task;
        public void Lever() => Interlocked.Exchange(ref courant, new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously)).TrySetResult();
    }
}
