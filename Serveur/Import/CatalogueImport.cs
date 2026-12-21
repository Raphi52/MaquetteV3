using Microsoft.Data.SqlClient;

namespace RigV3.Serveur.Import;

/// <summary>Une colonne d'une table neuve, telle que la base V3 la porte.</summary>
/// <param name="Type">Le type d'origine (sys.types d'un type alias compris) : « decimal », « nvarchar »...</param>
/// <param name="Remplie">Remplie sans la source : identite, calculee, ou un defaut.</param>
/// <param name="Calculee">Calculee ou identite : la source ne peut pas l'ecrire.</param>
public sealed record ColonneV3(string Nom, string Type, byte Precision, byte Echelle, bool Nulle, bool Remplie, bool Calculee)
{
    /// <summary>Un montant (regles.md § 1 : decimal(19,4)) : le controle exige sa somme.</summary>
    public bool EstMontant => Type == "decimal" && Precision == 19 && Echelle == 4 && !Calculee;
}

/// <summary>Une cle etrangere d'une seule colonne : <paramref name="Colonne"/> vise <paramref name="Visee"/>(<paramref name="ColonneVisee"/>).</summary>
public sealed record CleV3(string Colonne, string Visee, string ColonneVisee);

/// <summary>Une table neuve de la base V3 : ses colonnes, ses cles etrangeres d'une colonne, et si un index unique tient son IdV2.</summary>
public sealed record TableV3(string Nom, IReadOnlyList<ColonneV3> Colonnes, IReadOnlyList<CleV3> Cles, bool IdV2Unique)
{
    public ColonneV3? Colonne(string nom) => Colonnes.FirstOrDefault(c => string.Equals(c.Nom, nom, StringComparison.OrdinalIgnoreCase));
    public bool AIdV2 => Colonne("IdV2") is not null;
    public bool ATableV2 => Colonne("TableV2") is not null;

    /// <summary>« [ref].[FormeJuridique] »</summary>
    public string NomSql => string.Join('.', Nom.Split('.').Select(Q));

    internal static string Q(string nom) => "[" + nom.Replace("]", "]]") + "]";
}

/// <summary>Le catalogue des tables neuves de la base V3 (sys.*), lu avant toute ecriture.</summary>
public static class CatalogueImport
{
    /// <summary>Les tables nommees qui existent, par nom « schema.Table » (casse ignoree) ; une absente n'y est pas.</summary>
    public static async Task<Dictionary<string, TableV3>> LireAsync(string connexionV3, IEnumerable<string> tables, CancellationToken ct)
    {
        var noms = tables.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var resultat = new Dictionary<string, TableV3>(StringComparer.OrdinalIgnoreCase);
        if (noms.Count == 0) return resultat;
        await using var cn = new SqlConnection(connexionV3);
        await cn.OpenAsync(ct);
        var liste = string.Join(", ", noms.Select((_, i) => $"@t{i}"));
        void Parametres(SqlCommand cmd) { for (var i = 0; i < noms.Count; i++) cmd.Parameters.AddWithValue($"@t{i}", noms[i]); }

        var colonnes = new Dictionary<string, List<ColonneV3>>(StringComparer.OrdinalIgnoreCase);
        await using (var cmd = new SqlCommand($"""
            SELECT s.name + N'.' + t.name, c.name, ty.name, c.precision, c.scale, c.is_nullable,
                   CAST(CASE WHEN c.is_identity = 1 OR c.is_computed = 1 OR c.default_object_id <> 0 THEN 1 ELSE 0 END AS bit),
                   CAST(CASE WHEN c.is_identity = 1 OR c.is_computed = 1 THEN 1 ELSE 0 END AS bit)
            FROM sys.tables t
            JOIN sys.schemas s ON s.schema_id = t.schema_id
            JOIN sys.columns c ON c.object_id = t.object_id
            JOIN sys.types ty ON ty.user_type_id = c.system_type_id
            WHERE s.name + N'.' + t.name IN ({liste})
            ORDER BY 1, c.column_id;
            """, cn))
        {
            Parametres(cmd);
            await using var l = await cmd.ExecuteReaderAsync(ct);
            while (await l.ReadAsync(ct))
            {
                if (!colonnes.TryGetValue(l.GetString(0), out var cs)) colonnes[l.GetString(0)] = cs = [];
                cs.Add(new ColonneV3(l.GetString(1), l.GetString(2), l.GetByte(3), l.GetByte(4), l.GetBoolean(5), l.GetBoolean(6), l.GetBoolean(7)));
            }
        }

        var cles = new Dictionary<string, List<CleV3>>(StringComparer.OrdinalIgnoreCase);
        await using (var cmd = new SqlCommand($"""
            SELECT ps.name + N'.' + pt.name, pc.name, rs.name + N'.' + rt.name, rc.name
            FROM sys.foreign_keys fk
            JOIN sys.tables pt ON pt.object_id = fk.parent_object_id
            JOIN sys.schemas ps ON ps.schema_id = pt.schema_id
            JOIN sys.tables rt ON rt.object_id = fk.referenced_object_id
            JOIN sys.schemas rs ON rs.schema_id = rt.schema_id
            JOIN sys.foreign_key_columns fc ON fc.constraint_object_id = fk.object_id
            JOIN sys.columns pc ON pc.object_id = fc.parent_object_id AND pc.column_id = fc.parent_column_id
            JOIN sys.columns rc ON rc.object_id = fc.referenced_object_id AND rc.column_id = fc.referenced_column_id
            WHERE ps.name + N'.' + pt.name IN ({liste})
              AND (SELECT COUNT(*) FROM sys.foreign_key_columns x WHERE x.constraint_object_id = fk.object_id) = 1;
            """, cn))
        {
            Parametres(cmd);
            await using var l = await cmd.ExecuteReaderAsync(ct);
            while (await l.ReadAsync(ct))
            {
                if (!cles.TryGetValue(l.GetString(0), out var ks)) cles[l.GetString(0)] = ks = [];
                ks.Add(new CleV3(l.GetString(1), l.GetString(2), l.GetString(3)));
            }
        }

        // Un index unique actif dont les colonnes de cle sont IdV2, ou TableV2 et IdV2 (regles.md § 8 : UX_<Table>_IdV2, filtre ou non).
        var uniques = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        await using (var cmd = new SqlCommand($"""
            SELECT s.name + N'.' + t.name
            FROM sys.indexes i
            JOIN sys.tables t ON t.object_id = i.object_id
            JOIN sys.schemas s ON s.schema_id = t.schema_id
            WHERE i.is_unique = 1 AND i.is_disabled = 0 AND s.name + N'.' + t.name IN ({liste})
              AND EXISTS (SELECT 1 FROM sys.index_columns ic JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
                          WHERE ic.object_id = i.object_id AND ic.index_id = i.index_id AND ic.key_ordinal > 0 AND c.name = N'IdV2')
              AND NOT EXISTS (SELECT 1 FROM sys.index_columns ic JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
                              WHERE ic.object_id = i.object_id AND ic.index_id = i.index_id AND ic.key_ordinal > 0
                                AND c.name NOT IN (N'IdV2', N'TableV2'));
            """, cn))
        {
            Parametres(cmd);
            await using var l = await cmd.ExecuteReaderAsync(ct);
            while (await l.ReadAsync(ct)) uniques.Add(l.GetString(0));
        }

        foreach (var (nom, cs) in colonnes)
            resultat[nom] = new TableV3(nom, cs, cles.TryGetValue(nom, out var ks) ? ks : [], uniques.Contains(nom));
        return resultat;
    }
}
