using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.SqlClient;

namespace RigV3.Base;

// ============================================================
// LA BASE DEJA PRETE DES BANCS (conv-3394, 2027-01-02).
//
// Chaque banc rejouait les 178 migrations sur sa base vide, et souvent sur deux ou trois bases : 22 s par base sur le serveur
// partage charge, des milliers de requetes compilees qui prenaient la memoire que les autres bancs attendaient. Une sauvegarde
// de la base migree se restaure en 1 s.
//
//   1. Le premier banc d'un jeu de migrations les joue POUR DE VRAI, puis sauvegarde sa base : « rigv3_modele_<cle>.bak ».
//   2. Les suivants restaurent cette sauvegarde. La cle est l'empreinte de toutes les migrations (noms, textes, ordre) et des
//      reglages de la base : une migration ajoutee ou modifiee, et le jeu entier est rejoue pour de vrai.
//
// Seulement pour une base JETABLE (BaseJetable.CreerAsync) de ce poste, encore vide : jamais une base livree, ni une base ou un
// banc a deja pose quelque chose. Tout empechement (sauvegarde effacee entre-temps, base occupee) ramene aux migrations jouees.
// ============================================================

internal static class ModeleDeBanc
{
    private const string Debut = "rigv3_modele_";

    /// <summary>En dessous, jouer les scripts va aussi vite que restaurer : les dossiers d'essai des bancs du migrateur en ont 2 ou 3.</summary>
    private const int MigrationsMin = 20;

    private const string DossierDesSauvegardes = "CONVERT(nvarchar(400), SERVERPROPERTY('InstanceDefaultBackupPath'))";

    /// <summary>
    /// Met la base de <paramref name="connexion"/> dans l'etat ou <paramref name="jouer"/> la laisserait. Rend faux, sans avoir
    /// rien fait, si elle n'est pas une base jetable vide : l'appelant joue alors les migrations lui-meme.
    /// </summary>
    public static async Task<bool> PoserAsync(string connexion, IReadOnlyList<Migration> migrations, Func<Task> jouer, CancellationToken ct)
    {
        var nom = new SqlConnectionStringBuilder(connexion).InitialCatalog;
        if (migrations.Count < MigrationsMin || !BaseJetable.EstJetable(nom) || !BaseJetable.EstServeurLocal(connexion)) return false;

        // Pooling coupe : le verrou ci-dessous est celui de la session, il tombe avec elle.
        await using var master = new SqlConnection(new SqlConnectionStringBuilder(connexion) { InitialCatalog = "master", Pooling = false }.ConnectionString);
        await master.OpenAsync(ct);
        if (await Lire(master, $"SELECT COUNT(*) FROM [{nom}].sys.objects WHERE is_ms_shipped = 0;", ct) is not 0) return false;

        // Une base dont un banc a change un reglage avant les migrations a son propre modele : la restauration reprend ceux de la sauvegarde.
        var reglages = (string?)await Lire(master, """
            SELECT CONCAT_WS('|', collation_name, compatibility_level, recovery_model, is_read_committed_snapshot_on, snapshot_isolation_state,
                             delayed_durability, is_query_store_on, is_broker_enabled, is_trustworthy_on, is_cdc_enabled)
            FROM sys.databases WHERE name = @n;
            """, ct, ("@n", nom));
        var cle = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            string.Join('\n', migrations.Select(m => $"{m.Id} {m.Empreinte}").Prepend(reglages)))))[..32].ToLowerInvariant();
        var fichier = $"{Debut}{cle}.bak";

        // Douze bancs partis ensemble sur des migrations neuves : un seul les joue, les autres attendent sa sauvegarde.
        await Executer(master, "EXEC sp_getapplock @Resource = @r, @LockMode = N'Exclusive', @LockOwner = N'Session', @LockTimeout = -1;", ct, ("@r", fichier));
        if (await EstSauvegardee(master, fichier, ct))
        {
            await Executer(master, "EXEC sp_releaseapplock @Resource = @r, @LockOwner = N'Session';", ct, ("@r", fichier));
            try { await Restaurer(master, connexion, nom, fichier, ct); }
            catch (SqlException e)
            {
                Console.Error.WriteLine($"ModeleDeBanc : {fichier} non restaure, migrations jouees ({e.Message})");
                // 3101, 3102 : la base etait occupee, la sauvegarde n'y est pour rien. Sinon elle est coupee ou illisible : le prochain banc la refait.
                if (e.Number is not (3101 or 3102)) await Supprimer(master, fichier, ct);
                await BaseJetable.RefaireVideAsync(master, nom, ct);
                return false;
            }
            return true;
        }

        await jouer();
        try
        {
            await Executer(master, $"BACKUP DATABASE [{nom}] TO DISK = N'{fichier}' WITH COPY_ONLY, COMPRESSION, INIT;", ct);
            await SupprimerAnciens(master, fichier, ct);
        }
        catch (SqlException e) { Console.Error.WriteLine($"ModeleDeBanc : {fichier} non sauvegarde ({e.Message})"); }
        return true;
    }

    /// <summary>La sauvegarde est-elle la, et finie ? msdb ne l'inscrit qu'a la fin : un fichier laisse par un banc coupe n'y est pas.</summary>
    private static async Task<bool> EstSauvegardee(SqlConnection master, string fichier, CancellationToken ct)
        => await Lire(master, $"""
            SELECT COUNT(*) FROM sys.dm_os_enumerate_filesystem({DossierDesSauvegardes}, @f) f
            WHERE EXISTS (SELECT 1 FROM msdb.dbo.backupmediafamily m JOIN msdb.dbo.backupset s ON s.media_set_id = m.media_set_id
                          WHERE m.physical_device_name IN (@f, f.full_filesystem_path) AND s.backup_finish_date IS NOT NULL);
            """, ct, ("@f", fichier)) is > 0;

    private static async Task Restaurer(SqlConnection master, string connexion, string nom, string fichier, CancellationToken ct)
    {
        var siens = await Fichiers(master, "SELECT name, physical_name, type_desc FROM sys.master_files WHERE database_id = DB_ID(@n) ORDER BY file_id;", ct, ("@n", nom));
        var sources = await Fichiers(master, "RESTORE FILELISTONLY FROM DISK = @f;", ct, ("@f", fichier));
        using (var cn = new SqlConnection(connexion)) SqlConnection.ClearPool(cn);
        await Executer(master, $"RESTORE DATABASE [{nom}] FROM DISK = N'{fichier}' WITH REPLACE, " +
            string.Join(", ", sources.Zip(siens, (s, c) => $"MOVE N'{s.Nom}' TO N'{c.Chemin}'")) + ";", ct);
        // Les noms logiques de la sauvegarde sont ceux d'une autre base : on remet les siens.
        foreach (var (s, c) in sources.Zip(siens))
            await Executer(master, $"ALTER DATABASE [{nom}] MODIFY FILE (NAME = N'{s.Nom}', NEWNAME = N'{c.Nom}');", ct);
        await BaseJetable.MarquerTenueAsync(master, nom, ct);
    }

    private static Task Supprimer(SqlConnection master, string fichier, CancellationToken ct)
        => Executer(master, $"DECLARE @c nvarchar(400) = (SELECT full_filesystem_path FROM sys.dm_os_enumerate_filesystem({DossierDesSauvegardes}, @f)); IF @c IS NOT NULL EXEC sys.xp_delete_files @c;",
            ct, ("@f", fichier));

    /// <summary>Les modeles de plus d'un jour : ceux d'un jeu de migrations passe. Celui du jour se refait une fois par jour.</summary>
    private static async Task SupprimerAnciens(SqlConnection master, string garde, CancellationToken ct)
    {
        foreach (var f in await Fichiers(master, $"""
            SELECT file_or_directory_name, full_filesystem_path, N'' FROM sys.dm_os_enumerate_filesystem({DossierDesSauvegardes}, N'{Debut}*.bak')
            WHERE file_or_directory_name <> @g AND last_write_time < DATEADD(hour, -24, SYSDATETIME());
            """, ct, ("@g", garde)))
            await Executer(master, "EXEC sys.xp_delete_files @f;", ct, ("@f", f.Chemin));
    }

    private static async Task<List<(string Nom, string Chemin)>> Fichiers(SqlConnection cn, string sql, CancellationToken ct, params (string, object?)[] p)
    {
        await using var cmd = Commande(cn, sql, p);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        var lus = new List<(string, string)>();
        while (await r.ReadAsync(ct)) lus.Add((r.GetString(0), r.GetString(1)));
        return lus;
    }

    private static async Task<object?> Lire(SqlConnection cn, string sql, CancellationToken ct, params (string, object?)[] p)
    {
        await using var cmd = Commande(cn, sql, p);
        return await cmd.ExecuteScalarAsync(ct);
    }

    private static async Task Executer(SqlConnection cn, string sql, CancellationToken ct, params (string, object?)[] p)
    {
        await using var cmd = Commande(cn, sql, p);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static SqlCommand Commande(SqlConnection cn, string sql, (string Nom, object? Valeur)[] p)
    {
        var cmd = new SqlCommand(sql, cn) { CommandTimeout = 0 };
        foreach (var (n, v) in p) cmd.Parameters.AddWithValue(n, v ?? DBNull.Value);
        return cmd;
    }
}
