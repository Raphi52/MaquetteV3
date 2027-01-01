using Microsoft.Data.SqlClient;
using RigV3.Base;

namespace RigV3.Temoins;

/// <summary>Sauvegarder et restaurer une base entiere sur le SQL Server de ce poste (BaseJetable.ServeurDesBancs refuse tout autre) : la base
/// figee des temoins (JeuFige.cs) et le jeu propre a une copie de travail (Outils/Repetition/JeuDeCopie.cs, qui lie ce fichier). Il reste ici
/// et pas dans Base\ : les temoins se construisent aussi sur leur code de reference, plus ancien (TemoinsCheck).</summary>
internal static class Sauvegardes
{
    /// <summary>COPY_ONLY : une lecture, la chaine de sauvegarde de la source ne bouge pas. Rend le fichier, dans le dossier du serveur.</summary>
    public static async Task<string> SauvegarderAsync(string source, string nom, CancellationToken ct)
    {
        await using var master = await OuvrirAsync(ct);
        var fichier = Joindre((string)(await ScalaireAsync(master, "SELECT CONVERT(nvarchar(400), SERVERPROPERTY('InstanceDefaultBackupPath'))", ct))!, nom + ".bak");
        await using var cmd = new SqlCommand($"BACKUP DATABASE [{source.Replace("]", "]]", StringComparison.Ordinal)}] TO DISK = @f WITH COPY_ONLY, INIT, FORMAT, COMPRESSION, CHECKSUM;", master) { CommandTimeout = 0 };
        cmd.Parameters.AddWithValue("@f", fichier);
        await cmd.ExecuteNonQueryAsync(ct);
        return fichier;
    }

    /// <exception cref="InvalidOperationException">La sauvegarde ne se lit pas : disparue, ou abimee.</exception>
    public static async Task RestaurerAsync(string sauvegarde, string cible, CancellationToken ct)
    {
        await using var master = await OuvrirAsync(ct);
        var donnees = (string)(await ScalaireAsync(master, "SELECT CONVERT(nvarchar(400), SERVERPROPERTY('InstanceDefaultDataPath'))", ct))!;
        var deplacements = new List<string>();
        try
        {
            await using var liste = new SqlCommand("RESTORE FILELISTONLY FROM DISK = @f;", master) { CommandTimeout = 0 };
            liste.Parameters.AddWithValue("@f", sauvegarde);
            await using var r = await liste.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
                deplacements.Add($"MOVE N'{((string)r["LogicalName"]).Replace("'", "''", StringComparison.Ordinal)}' TO " +
                                 $"N'{Joindre(donnees, $"{cible}_{deplacements.Count}.{((string)r["Type"] == "L" ? "ldf" : "mdf")}")}'");
        }
        catch (SqlException e) when (deplacements.Count == 0)
        {
            throw new InvalidOperationException($"La sauvegarde {sauvegarde} ne se lit plus ({e.Message})", e);
        }
        await using var cmd = new SqlCommand($"RESTORE DATABASE [{cible}] FROM DISK = @f WITH {string.Join(", ", deplacements)}, RECOVERY; " +
                                             $"ALTER DATABASE [{cible}] SET RECOVERY SIMPLE; ALTER DATABASE [{cible}] SET DELAYED_DURABILITY = FORCED; ALTER DATABASE [{cible}] SET QUERY_STORE = OFF;", master) { CommandTimeout = 0 };
        cmd.Parameters.AddWithValue("@f", sauvegarde);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    /// <summary>Efface un fichier que <see cref="SauvegarderAsync"/> a rendu.</summary>
    public static async Task EffacerAsync(string sauvegarde, CancellationToken ct)
    {
        await using var master = await OuvrirAsync(ct);
        await using var cmd = new SqlCommand("EXEC sys.xp_delete_files @f;", master);
        cmd.Parameters.AddWithValue("@f", sauvegarde);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static async Task<SqlConnection> OuvrirAsync(CancellationToken ct)
    {
        var cn = new SqlConnection(new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs()) { InitialCatalog = "master" }.ConnectionString);
        await cn.OpenAsync(ct);
        return cn;
    }

    private static string Joindre(string dossier, string fichier) => dossier.Contains('/') ? $"{dossier.TrimEnd('/')}/{fichier}" : $"{dossier.TrimEnd('\\')}\\{fichier}";

    private static async Task<object?> ScalaireAsync(SqlConnection cn, string sql, CancellationToken ct)
    {
        await using var cmd = new SqlCommand(sql, cn);
        return await cmd.ExecuteScalarAsync(ct);
    }
}
