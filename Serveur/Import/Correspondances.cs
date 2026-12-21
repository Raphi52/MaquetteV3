using System.Data;
using Microsoft.Data.SqlClient;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Import;

/// <summary>
/// OU EST PASSEE CHAQUE LIGNE V2 : imp.Correspondance (migration IMP-002, lot 15 du plan-ed72ac5b, 21/12/2026). Ecrite DANS la transaction des
/// donnees : un domaine refuse n'y laisse rien. Les reunions d'une table sont inscrites des que ses lignes sont ecrites (les liens des tables
/// suivantes en ont besoin) ; ses reprises et ses lignes ecartees, une fois le controle passe.
/// </summary>
internal static class Correspondances
{
    /// <summary>Oublier ce qu'un import precedent en avait inscrit (--refaire), avant de retirer ses lignes.</summary>
    public static async Task OublierAsync(SqlConnection cn, SqlTransaction tx, RegleImport r, CancellationToken ct)
    {
        await using var cmd = Commande(cn, tx, "DELETE FROM imp.Correspondance WHERE TableV3 = @cible AND TableV2 = @source;", r);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    /// <summary>Les lignes V2 reunies a une autre : inscrites avec la ligne V3 qui porte la ligne gardee. Une ligne reunie a deux lignes differentes,
    /// ou a une ligne qui n'est pas dans la V3, est un refus : ses liens iraient n'importe ou.</summary>
    public static async Task ReunirAsync(SqlConnection v2, SqlConnection cn, SqlTransaction tx, RegleImport r, TableV3 t, CancellationToken ct)
    {
        foreach (var reunion in r.Table.Origine!.Reunions)
        {
            var paires = new DataTable();
            paires.Columns.Add("IdReunie", typeof(string));
            paires.Columns.Add("IdGardee", typeof(string));
            await using (var lire = CommandeV2(v2, $"SELECT DISTINCT CAST(reu.IdReunie AS nvarchar(400)), CAST(reu.IdGardee AS nvarchar(400)) FROM ({reunion.SourceV2}) AS reu (IdReunie, IdGardee)"))
            await using (var l = await lire.ExecuteReaderAsync(ct))
                while (await l.ReadAsync(ct)) paires.Rows.Add(l.GetValue(0), l.GetValue(1));
            var deuxFois = paires.Rows.Cast<DataRow>().GroupBy(p => p[0]).Where(g => g.Count() > 1).Select(g => $"{g.Key}").ToList();
            if (deuxFois.Count > 0)
                throw new RefusImport([$"{r.Table.Nom} : {deuxFois.Count} ligne(s) de {r.Table.Origine.Table} reunie(s) a deux lignes a la fois : IdV2 {ControleValeurs.Liste(deuxFois)}"]);
            await ExecuterAsync(cn, tx, "CREATE TABLE #reunion (IdReunie nvarchar(400) COLLATE DATABASE_DEFAULT NOT NULL, IdGardee nvarchar(400) COLLATE DATABASE_DEFAULT NULL);", ct);
            await EcrireAsync(cn, tx, "#reunion", paires, ct);
            var gardee = reunion.TableV2Gardee ?? r.Table.TableV2;
            await using (var cmd = Commande(cn, tx, $"""
                INSERT INTO imp.Correspondance (TableV3, TableV2, IdV2, IdV3, Sort, Raison)
                SELECT @cible, @source, d.IdReunie, e.{SqlNom.Q(t.ClePrimaire!)}, N'Reunie', @raison
                FROM #reunion AS d JOIN {t.NomSql} AS e ON CAST(e.{t.SqlReprise} AS nvarchar(400)) = d.IdGardee{(gardee is null ? "" : " AND e.TableV2 = @gardee")};
                """, r))
            {
                cmd.Parameters.Add(new SqlParameter("@raison", SqlDbType.NVarChar, 400) { Value = reunion.Raison });
                if (gardee is not null) cmd.Parameters.Add(new SqlParameter("@gardee", SqlDbType.NVarChar, 128) { Value = gardee });
                var inscrites = await cmd.ExecuteNonQueryAsync(ct);
                if (inscrites != paires.Rows.Count)
                    throw new RefusImport([$"{r.Table.Nom} : {paires.Rows.Count} ligne(s) de {r.Table.Origine.Table} a reunir, {inscrites} seulement a une ligne qui est dans {t.Nom}{(gardee is null ? "" : $" ({gardee})")} : " +
                                           "la ligne gardee doit etre ecrite, et n'etre reunie a aucune autre"]);
            }
            await ExecuterAsync(cn, tx, "DROP TABLE #reunion;", ct);
        }
    }

    /// <summary>Les lignes reprises (chaque ligne V3 dit deja sa cle V2) et les lignes ecartees avec leur raison (la premiere condition qui les prend).
    /// Rien pour une liste de codes, ni pour une table dont la cle n'est pas une seule colonne entiere : la cle V3 n'y a pas de numero a donner.</summary>
    public static async Task InscrireAsync(SqlConnection v2, SqlConnection cn, SqlTransaction tx, RegleImport r, TableV3 t, CancellationToken ct)
    {
        var o = r.Table.Origine!;
        if (t.AIdV2 && t.CleEntiere)
            await using (var cmd = Commande(cn, tx, $"""
                INSERT INTO imp.Correspondance (TableV3, TableV2, IdV2, IdV3, Sort)
                SELECT @cible, @source, CAST(e.IdV2 AS nvarchar(400)), e.{SqlNom.Q(t.ClePrimaire!)}, N'Reprise'
                FROM {t.NomSql} AS e WHERE {t.Importees(r.Table.TableV2 is not null, "e.")};
                """, r))
            {
                if (r.Table.TableV2 is { } source) cmd.Parameters.Add(new SqlParameter("@tableV2", SqlDbType.NVarChar, 128) { Value = source });
                await cmd.ExecuteNonQueryAsync(ct);
            }
        if (o.Ecartees.Count == 0) return;
        var raison = "CASE " + string.Join(" ", o.Ecartees.Select((e, i) => $"WHEN ({e.Filtre}) THEN {i}")) + " END";
        var ecartees = new DataTable();
        foreach (var (nom, type) in new[] { ("TableV3", typeof(string)), ("TableV2", typeof(string)), ("IdV2", typeof(string)), ("Sort", typeof(string)), ("Raison", typeof(string)) })
            ecartees.Columns.Add(nom, type);
        await using (var lire = CommandeV2(v2, $"SELECT CAST(x.k AS nvarchar(400)), x.rang FROM (SELECT {o.ExpressionCle} AS k, {raison} AS rang FROM {o.De} WHERE {o.Visees}) AS x WHERE x.rang IS NOT NULL"))
        await using (var l = await lire.ExecuteReaderAsync(ct))
            while (await l.ReadAsync(ct)) ecartees.Rows.Add(r.Table.Cible, r.Table.Etiquette, l.GetString(0), "Ecartee", o.Ecartees[l.GetInt32(1)].Raison);
        await EcrireAsync(cn, tx, "imp.Correspondance", ecartees, ct);
    }

    private static SqlCommand Commande(SqlConnection cn, SqlTransaction tx, string sql, RegleImport r)
    {
        var cmd = new SqlCommand(sql, cn, tx) { CommandTimeout = 0 };
        cmd.Parameters.Add(new SqlParameter("@cible", SqlDbType.NVarChar, 128) { Value = r.Table.Cible });
        cmd.Parameters.Add(new SqlParameter("@source", SqlDbType.NVarChar, 128) { Value = r.Table.Etiquette });
        return cmd;
    }

    private static SqlCommand CommandeV2(SqlConnection v2, string sql)
    {
        LectureV2.ExigerLecture(sql);
        return new SqlCommand(sql, v2) { CommandTimeout = 0 };
    }

    private static async Task ExecuterAsync(SqlConnection cn, SqlTransaction tx, string sql, CancellationToken ct)
    {
        await using var cmd = new SqlCommand(sql, cn, tx) { CommandTimeout = 0 };
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static async Task EcrireAsync(SqlConnection cn, SqlTransaction tx, string table, DataTable lignes, CancellationToken ct)
    {
        using var bulk = new SqlBulkCopy(cn, SqlBulkCopyOptions.CheckConstraints, tx) { DestinationTableName = table, BulkCopyTimeout = 0 };
        foreach (DataColumn c in lignes.Columns) bulk.ColumnMappings.Add(c.ColumnName, c.ColumnName);
        await bulk.WriteToServerAsync(lignes, ct);
    }
}
