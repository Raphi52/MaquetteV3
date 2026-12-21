using System.Data;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.Socle;

namespace RigV3.Serveur.Socle.Preferences;

/// <summary>
/// Les documents que la partie serveur prepare pour un agent, et la session ou il travaille (SOC-013 T02, CA03, CA04).
///
/// La regle de la V2 (LigneEdition.AfficheDocument, LigneEdition.cs:810-820) : un document s'affiche sur le serveur
/// et dans la session que l'agent a notes a son ouverture (UTLST_LAST_SERVER, UTLST_LAST_SESSIONID,
/// ThreadAccueil.cs:89-94). La V2 les envoyait par file de messages Windows sur ce serveur : un agent sans
/// session ouverte n'avait rien. La V3 garde le document dans soc.DocumentAgent jusqu'a ce que LA session notee le
/// releve, ou que l'agent en ouvre une nouvelle (CA04 : rien n'est perdu).
///
/// L'ouverture et la releve annoncent les pieces. Seul l'accuse de la session courante marque la remise.
/// </summary>
public static class DocumentsAgents
{
    /// <summary>
    /// La V3 de l'agent <paramref name="idCompte"/> s'ouvre sur <paramref name="ouverture"/> : elle devient SA session
    /// (la precedente ne recoit plus rien) et recoit les documents qui l'attendaient (CA04).
    /// </summary>
    public static async Task<DocumentRecu[]> OuvrirSessionAsync(SqlConnection cn, int idCompte, OuvertureSessionAgent ouverture, CancellationToken ct)
    {
        await using var tx = (SqlTransaction)await cn.BeginTransactionAsync(ct);
        await using (var cmd = new SqlCommand("""
            UPDATE soc.SessionAgent WITH (UPDLOCK, SERIALIZABLE) SET Serveur = @serveur, Session = @session, OuverteLe = SYSDATETIME()
            WHERE IdCompte = @id;
            IF @@ROWCOUNT = 0 INSERT INTO soc.SessionAgent (IdCompte, Serveur, Session) VALUES (@id, @serveur, @session);
            """, cn, tx))
        {
            Parametres(cmd, idCompte, ouverture.Serveur, ouverture.Session);
            await cmd.ExecuteNonQueryAsync(ct);
        }
        var attente = await EnAttenteAsync(cn, tx, idCompte, ouverture.Serveur, ouverture.Session, ct);
        await tx.CommitAsync(ct);
        return attente;
    }

    /// <summary>
    /// Les documents prepares pour l'agent depuis la derniere releve, si <paramref name="serveur"/> et
    /// <paramref name="session"/> sont bien la session ou il travaille ; rien sinon (CA03 : nulle part ailleurs).
    /// </summary>
    public static Task<DocumentRecu[]> ReleverAsync(SqlConnection cn, int idCompte, string serveur, string session, CancellationToken ct)
        => EnAttenteAsync(cn, null, idCompte, serveur, session, ct);

    /// <summary>La session ne peut changer entre le controle et l'ecriture. Un rejeu par cette session
    /// retrouve la remise sans modifier la date. Aucune autre piece ne change.</summary>
    public static async Task<bool> ConfirmerAsync(SqlConnection cn, int idCompte, int id, string serveur, string session, CancellationToken ct)
    {
        await using var tx = (SqlTransaction)await cn.BeginTransactionAsync(ct);
        await using var cmd = new SqlCommand("""
            IF EXISTS (SELECT 1 FROM soc.SessionAgent WITH (UPDLOCK)
                       WHERE IdCompte = @id AND Serveur = @serveur AND Session = @session)
            BEGIN
                UPDATE soc.DocumentAgent SET RemisLe = SYSDATETIME(), RemisServeur = @serveur, RemisSession = @session
                WHERE Id = @doc AND IdCompte = @id AND RemisLe IS NULL;

                SELECT 1 FROM soc.DocumentAgent WHERE Id = @doc AND IdCompte = @id
                    AND RemisLe IS NOT NULL AND RemisServeur = @serveur AND RemisSession = @session;
            END
            """, cn, tx);
        Parametres(cmd, idCompte, serveur, session);
        cmd.Parameters.Add(new SqlParameter("@doc", SqlDbType.Int) { Value = id });
        var confirme = await cmd.ExecuteScalarAsync(ct) is int;
        await tx.CommitAsync(ct);
        return confirme;
    }

    /// <summary>
    /// Depose un document pour le compte Windows <paramref name="compte"/> (la partie serveur : une edition prete).
    /// Rend son numero ; leve si le compte n'existe pas dans la base de ce greffe. Il part a la session de l'agent a
    /// sa prochaine releve, ou attend sa prochaine ouverture.
    /// </summary>
    public static async Task<int> DeposerAsync(SqlConnection cn, string compte, string nature, string titre, string fichier,
                                               string deposePar, CancellationToken ct)
    {
        if (nature is not (NaturesDocument.Afficher or NaturesDocument.Relire))
            throw new ArgumentException($"Nature de document inconnue : « {nature} » (afficher ou relire).", nameof(nature));
        await using var cmd = new SqlCommand("""
            INSERT INTO soc.DocumentAgent (IdCompte, Nature, Titre, Fichier, DeposePar)
            OUTPUT inserted.Id
            SELECT c.Id, @nature, @titre, @fichier, @par FROM soc.Compte c WHERE c.CompteWindows = @compte;
            """, cn);
        cmd.Parameters.Add(new SqlParameter("@compte", SqlDbType.NVarChar, 35) { Value = compte });
        cmd.Parameters.Add(new SqlParameter("@nature", SqlDbType.NVarChar, 10) { Value = nature });
        cmd.Parameters.Add(new SqlParameter("@titre", SqlDbType.NVarChar, 200) { Value = titre });
        cmd.Parameters.Add(new SqlParameter("@fichier", SqlDbType.NVarChar, 400) { Value = fichier });
        cmd.Parameters.Add(new SqlParameter("@par", SqlDbType.NVarChar, 80) { Value = deposePar });
        return await cmd.ExecuteScalarAsync(ct) is int id
            ? id
            : throw new InvalidOperationException($"Aucun compte « {compte} » dans la base de ce greffe : le document n'est pas depose.");
    }

    /// <summary>
    /// Le fichier du document <paramref name="id"/> s'il est a l'agent <paramref name="idCompte"/> ; null sinon (le document
    /// d'un autre agent n'existe pas pour lui). Le chemin a ete ecrit par la partie serveur (<see cref="DeposerAsync"/>),
    /// jamais par un agent.
    /// </summary>
    public static async Task<string?> FichierAsync(SqlConnection cn, int idCompte, int id, string serveur, string session, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            SELECT d.Fichier FROM soc.DocumentAgent d JOIN soc.SessionAgent s ON s.IdCompte = d.IdCompte
            WHERE d.Id = @doc AND d.IdCompte = @id AND s.Serveur = @serveur AND s.Session = @session;
            """, cn);
        cmd.Parameters.Add(new SqlParameter("@doc", SqlDbType.Int) { Value = id });
        Parametres(cmd, idCompte, serveur, session);
        return await cmd.ExecuteScalarAsync(ct) as string;
    }

    /// <summary>Les pieces de l'agent en attente dans l'ordre de depot, sans les consommer.</summary>
    private static async Task<DocumentRecu[]> EnAttenteAsync(SqlConnection cn, SqlTransaction? tx, int idCompte, string serveur, string session,
                                                            CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            SELECT d.Id, d.Nature, d.Titre, d.Fichier, d.DeposeLe, d.DeposePar
            FROM soc.DocumentAgent d JOIN soc.SessionAgent s ON s.IdCompte = d.IdCompte
            WHERE d.IdCompte = @id AND d.RemisLe IS NULL AND s.Serveur = @serveur AND s.Session = @session
            ORDER BY d.Id;
            """, cn, tx);
        Parametres(cmd, idCompte, serveur, session);
        var attente = new List<DocumentRecu>();
        await using (var lecteur = await cmd.ExecuteReaderAsync(ct))
            while (await lecteur.ReadAsync(ct))
                attente.Add(new DocumentRecu(lecteur.GetInt32(0), lecteur.GetString(1), lecteur.GetString(2), lecteur.GetString(3),
                                           lecteur.GetDateTime(4), lecteur.GetString(5)));
        return [.. attente];
    }

    private static void Parametres(SqlCommand cmd, int idCompte, string serveur, string session)
    {
        cmd.Parameters.Add(new SqlParameter("@id", SqlDbType.Int) { Value = idCompte });
        cmd.Parameters.Add(new SqlParameter("@serveur", SqlDbType.NVarChar, 64) { Value = serveur });
        cmd.Parameters.Add(new SqlParameter("@session", SqlDbType.NVarChar, 64) { Value = session });
    }
}
