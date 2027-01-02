using System.Data;
using Microsoft.Data.SqlClient;

namespace RigV3.Base;

/// <summary>
/// La copie en masse d'un banc, par paquets ranges sur l'index groupe de la table et annonces comme tels.
///
/// Sans cette annonce, SQL Server prevoit de trier 10 000 lignes a chaque copie, meme pour vingt : il reserve jusqu'a 100 Mo et fait
/// attendre toutes les autres requetes du poste (RESOURCE_SEMAPHORE, releve le 02/01/2027, conv-3394). Un paquet mal range serait refuse
/// par SQL Server, jamais mal copie. Une cle en texte ou en guid, que .NET ne range pas comme lui, est copiee sans annonce.
/// </summary>
public static class CopieRangee
{
    private const int Paquet = 20_000;
    private static readonly HashSet<Type> RangesPareil = [typeof(byte), typeof(short), typeof(int), typeof(long), typeof(decimal), typeof(DateTime)];

    /// <summary>Ecrit le resultat de <paramref name="lecteur"/>, chaque colonne dans celle du meme nom. Rend le nombre de lignes copiees.</summary>
    public static async Task<int> EcrireAsync(SqlConnection cible, string table, SqlDataReader lecteur, SqlBulkCopyOptions options)
    {
        using var copie = new SqlBulkCopy(cible, options, null) { DestinationTableName = table, BulkCopyTimeout = 600 };
        using var paquet = new DataTable();
        for (var i = 0; i < lecteur.FieldCount; i++)
        {
            paquet.Columns.Add(lecteur.GetName(i), lecteur.GetFieldType(i));
            copie.ColumnMappings.Add(lecteur.GetName(i), lecteur.GetName(i));
        }

        var cle = await CleAsync(cible, table);
        var range = cle.Count > 0 && cle.All(c => paquet.Columns[c.Colonne] is { } p && RangesPareil.Contains(p.DataType));
        if (range) foreach (var c in cle) copie.ColumnOrderHints.Add(c.Colonne, c.Descendant ? SortOrder.Descending : SortOrder.Ascending);
        var ordre = range ? string.Join(", ", cle.Select(c => $"[{c.Colonne}] {(c.Descendant ? "DESC" : "ASC")}")) : "";

        var copiees = 0;
        var valeurs = new object[lecteur.FieldCount];
        for (var encore = true; encore;)
        {
            encore = await lecteur.ReadAsync();
            if (encore)
            {
                lecteur.GetValues(valeurs);
                paquet.Rows.Add(valeurs);
            }
            if (paquet.Rows.Count == 0 || (encore && paquet.Rows.Count < Paquet)) continue;
            await copie.WriteToServerAsync(paquet.Select("", ordre));
            copiees += paquet.Rows.Count;
            paquet.Clear();
        }
        return copiees;
    }

    /// <summary>La cle de l'index groupe ; vide pour une table sans index groupe ou une vue. Le type de la cible doit se ranger pareil aussi.</summary>
    private static async Task<List<(string Colonne, bool Descendant)>> CleAsync(SqlConnection cible, string table)
    {
        await using var cmd = new SqlCommand("""
            SELECT c.name, k.is_descending_key, IIF(TYPE_NAME(c.system_type_id) IN
                   ('tinyint', 'smallint', 'int', 'bigint', 'decimal', 'numeric', 'money', 'smallmoney', 'date', 'datetime', 'datetime2', 'smalldatetime'), 1, 0), CONVERT(int, k.key_ordinal)
            FROM sys.indexes i
            JOIN sys.index_columns k ON k.object_id = i.object_id AND k.index_id = i.index_id AND k.key_ordinal > 0
            JOIN sys.columns c ON c.object_id = k.object_id AND c.column_id = k.column_id
            WHERE i.type = 1 AND i.object_id = OBJECT_ID(@table, 'U');
            """, cible);
        cmd.Parameters.AddWithValue("@table", table);
        // Rangee ici et non par ORDER BY : ce tri-la reserverait lui aussi sa memoire, a chaque copie.
        var cle = new SortedList<int, (string, bool)>();
        await using var l = await cmd.ExecuteReaderAsync();
        while (await l.ReadAsync())
        {
            if (l.GetInt32(2) == 0) return [];
            cle.Add(l.GetInt32(3), (l.GetString(0), l.GetBoolean(1)));
        }
        return [.. cle.Values];
    }
}
