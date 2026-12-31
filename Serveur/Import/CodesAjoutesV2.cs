using System.Data;
using Microsoft.Data.SqlClient;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Import;

/// <summary>Un code ajoute a une liste neuve sans ligne dans la liste V2, et pourquoi.</summary>
internal sealed record CodeAjoute(string Code, string Libelle, bool EstActif, string Raison);

/// <summary>
/// Les codes que l'import ajoute a une liste neuve (<see cref="CodesHorsListe"/>) : releves dans la base V2, ecrits dans la transaction du domaine,
/// juste apres les lignes de la liste, avant toute ligne qui les porte.
/// </summary>
internal static class CodesAjoutesV2
{
    public static async Task<IReadOnlyList<CodeAjoute>> LireAsync(SqlConnection v2, OrigineV2 o, CancellationToken ct)
    {
        var h = o.HorsListe!;
        // La table seule : une liste qui a une jointure (les modes de paiement et leur banque) ne s'aliase pas d'un bloc.
        var liste = $"FROM dbo.{SqlNom.Q(o.Table)} AS l WHERE l.{SqlNom.Q(o.Cle)}";
        var ajoutes = new List<CodeAjoute>();
        foreach (var connu in h.Connus)
        {
            var sql = $"SELECT COUNT(*) {liste} = @code";
            LectureV2.ExigerLecture(sql);
            await using var cmd = new SqlCommand(sql, v2) { CommandTimeout = 0 };
            cmd.Parameters.Add(new SqlParameter("@code", SqlDbType.NVarChar, 100) { Value = connu.Code });
            if ((int)(await cmd.ExecuteScalarAsync(ct))! == 0) ajoutes.Add(new CodeAjoute(connu.Code, connu.Libelle, true, connu.Raison));
        }
        foreach (var (table, colonne, condition) in h.Portes)
        {
            var c = "p." + SqlNom.Q(colonne);
            var sql = $"SELECT CAST(MIN({c}) AS nvarchar(100)), COUNT(*) FROM dbo.{SqlNom.Q(table)} AS p WHERE {c} IS NOT NULL{(condition is null ? "" : $" AND ({condition})")} AND NOT EXISTS (SELECT 1 {liste} = {c}) GROUP BY {c}";
            LectureV2.ExigerLecture(sql);
            await using var cmd = new SqlCommand(sql, v2) { CommandTimeout = 0 };
            await using var l = await cmd.ExecuteReaderAsync(ct);
            while (await l.ReadAsync(ct))
            {
                // Compare comme SQL Server joindra : casse et blancs de fin ignores.
                var code = l.GetString(0).TrimEnd(' ');
                if (!ajoutes.Any(a => string.Equals(a.Code, code, StringComparison.OrdinalIgnoreCase)))
                    ajoutes.Add(new CodeAjoute(code, code, false, $"porte par {l.GetInt32(1)} ligne(s) de {table}.{colonne}, absent de {o.Table}"));
            }
        }
        return ajoutes;
    }

    /// <summary>Un code que la liste a deja n'est pas ecrit deux fois : une liste importee avant la table qui la vise se complete ainsi (lot 17).</summary>
    public static async Task EcrireAsync(SqlConnection cn, SqlTransaction tx, TableV3 t, JournalImport journal, CancellationToken ct)
    {
        foreach (var a in t.CodesAjoutes)
        {
            await using var cmd = new SqlCommand($"INSERT INTO {t.NomSql} (Code, Libelle, EstActif) SELECT @code, @libelle, @actif WHERE NOT EXISTS (SELECT 1 FROM {t.NomSql} WHERE Code = @code);", cn, tx);
            cmd.Parameters.Add(new SqlParameter("@code", SqlDbType.NVarChar, 100) { Value = a.Code });
            cmd.Parameters.Add(new SqlParameter("@libelle", SqlDbType.NVarChar, 200) { Value = a.Libelle });
            cmd.Parameters.Add(new SqlParameter("@actif", SqlDbType.Bit) { Value = a.EstActif });
            if (await cmd.ExecuteNonQueryAsync(ct) == 0) continue;
            journal.Dire("hors liste", $"{t.Nom} : « {a.Code} » ajoute ({(a.EstActif ? "actif" : "inactif")}) : {a.Raison}");
        }
    }
}
