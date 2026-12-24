using Microsoft.Data.SqlClient;

namespace RigV3.Serveur.Import;

/// <summary>Une colonne d'une table neuve, telle que la base V3 la porte.</summary>
/// <param name="Type">Le type d'origine (sys.types d'un type alias compris) : « decimal », « nvarchar »...</param>
/// <param name="Remplie">Remplie sans la source : identite, calculee, ou un defaut.</param>
/// <param name="Calculee">Calculee : la source ne peut pas l'ecrire.</param>
/// <param name="Identite">IDENTITY : l'identifiant automatique ; une source qui la rend y reprend l'identifiant V2 (SET IDENTITY_INSERT).</param>
public sealed record ColonneV3(string Nom, string Type, byte Precision, byte Echelle, bool Nulle, bool Remplie, bool Calculee, bool Identite)
{
    /// <summary>Un montant (regles.md § 1 : decimal(19,4)) : le controle exige sa somme.</summary>
    public bool EstMontant => Type == "decimal" && Precision == 19 && Echelle == 4 && !Calculee;

    /// <summary>La largeur declaree d'un texte, en caracteres ; null : sans borne (max), ou pas un texte.</summary>
    public int? Largeur { get; init; }
}

/// <summary>Une cle etrangere d'une seule colonne : <paramref name="Colonne"/> vise <paramref name="Visee"/>(<paramref name="ColonneVisee"/>).</summary>
public sealed record CleV3(string Colonne, string Visee, string ColonneVisee);

/// <summary>Une table neuve de la base V3 : ses colonnes, ses cles etrangeres d'une colonne, si un index unique tient son IdV2, et sa cle primaire
/// quand elle est une seule colonne (null : composee, ou aucune).</summary>
public sealed record TableV3(string Nom, IReadOnlyList<ColonneV3> Colonnes, IReadOnlyList<CleV3> Cles, bool IdV2Unique, string? ClePrimaire)
{
    /// <summary>L'identifiant automatique de la table ; null : elle n'en a pas.</summary>
    public ColonneV3? Identite => Colonnes.FirstOrDefault(c => c.Identite);

    /// <summary>La cle primaire est une seule colonne entiere.</summary>
    public bool CleEntiere => ClePrimaire is not null && Colonne(ClePrimaire) is { Type: "int" or "bigint" or "smallint" or "tinyint" };

    /// <summary>Une cle primaire entiere que rien ne numerote : ni IDENTITY, ni cle etrangere (un prolongement un-a-un porte la cle de sa table).
    /// Une ligne neuve y prendrait MAX + 1, le numero d'une ligne supprimee (regles.md § 2).</summary>
    public bool CleSansIdentite => CleEntiere && !Colonne(ClePrimaire!)!.Identite && !Cles.Any(k => string.Equals(k.Colonne, ClePrimaire, StringComparison.OrdinalIgnoreCase));

    public ColonneV3? Colonne(string nom) => Colonnes.FirstOrDefault(c => string.Equals(c.Nom, nom, StringComparison.OrdinalIgnoreCase));
    public bool AIdV2 => Colonne("IdV2") is not null;

    /// <summary>LA CLE DE REPRISE : la colonne qui porte la cle V2 de la ligne. IdV2 ; ou, pour une liste de codes (cle primaire Code, sans Id ni
    /// IdV2 : modele-cible.md § 2.3), Code lui-meme, qui EST l'identifiant V2. Null : la table ne peut pas etre importee.</summary>
    public ColonneV3? Reprise => Colonne("IdV2") ?? (string.Equals(ClePrimaire, "Code", StringComparison.OrdinalIgnoreCase) ? Colonne("Code") : null);

    /// <summary>« [IdV2] », ou « [Code] » pour une liste de codes.</summary>
    internal string SqlReprise => SqlNom.Q(Reprise!.Nom);

    /// <summary>Ce qui designe une ligne visee par <paramref name="lien"/> : sa cle de reprise ; « TABLE|cle » quand chaque ligne dit sa table V2.</summary>
    internal string SqlVisee(LienImport lien, string alias) => lien.EstSelonLaLigne ? $"{alias}.TableV2 + N'|' + CAST({alias}.{SqlReprise} AS nvarchar(400))" : $"{alias}.{SqlReprise}";

    /// <summary>La colonne de <see cref="SqlVisee"/>, pour comparer.</summary>
    internal ColonneV3 ColonneVisee(LienImport lien) => lien.EstSelonLaLigne ? Reprise! with { Type = "nvarchar", Largeur = 400 } : Reprise!;

    /// <summary>Une ligne importee : « [IdV2] IS NOT NULL », et sa source (@tableV2) quand la table en reunit plusieurs. <paramref name="alias"/> : « e. ».</summary>
    internal string Importees(bool parSource, string alias = "")
        => $"{alias}{SqlReprise} IS NOT NULL" + (parSource ? $" AND {alias}TableV2 = @tableV2" : "") +
           (CodesAjoutes.Count == 0 ? "" : $" AND {alias}{SqlReprise} NOT IN ({string.Join(", ", CodesAjoutes.Select(c => $"N'{c.Code.Replace("'", "''")}'"))})");

    /// <summary>Les codes que l'import ajoute a cette liste sans ligne V2 (<see cref="CodesHorsListe"/>) : ni des lignes importees, ni des ecarts.</summary>
    internal IReadOnlyList<CodeAjoute> CodesAjoutes { get; init; } = [];

    public bool ATableV2 => Colonne("TableV2") is not null;

    /// <summary>« [ref].[FormeJuridique] »</summary>
    public string NomSql => string.Join('.', Nom.Split('.').Select(SqlNom.Q));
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
                   c.is_computed, c.is_identity,
                   CASE WHEN c.max_length = -1 THEN NULL WHEN ty.name IN (N'nvarchar', N'nchar') THEN c.max_length / 2 WHEN ty.name IN (N'varchar', N'char') THEN CAST(c.max_length AS int) END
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
                cs.Add(new ColonneV3(l.GetString(1), l.GetString(2), l.GetByte(3), l.GetByte(4), l.GetBoolean(5), l.GetBoolean(6), l.GetBoolean(7), l.GetBoolean(8))
                    { Largeur = l.IsDBNull(9) ? null : l.GetInt32(9) });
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

        var primaires = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        await using (var cmd = new SqlCommand($"""
            SELECT s.name + N'.' + t.name, MIN(c.name)
            FROM sys.indexes i
            JOIN sys.tables t ON t.object_id = i.object_id
            JOIN sys.schemas s ON s.schema_id = t.schema_id
            JOIN sys.index_columns ic ON ic.object_id = i.object_id AND ic.index_id = i.index_id AND ic.key_ordinal > 0
            JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
            WHERE i.is_primary_key = 1 AND s.name + N'.' + t.name IN ({liste})
            GROUP BY s.name + N'.' + t.name
            HAVING COUNT(*) = 1;
            """, cn))
        {
            Parametres(cmd);
            await using var l = await cmd.ExecuteReaderAsync(ct);
            while (await l.ReadAsync(ct)) primaires[l.GetString(0)] = l.GetString(1);
        }

        foreach (var (nom, cs) in colonnes)
            resultat[nom] = new TableV3(nom, cs, cles.TryGetValue(nom, out var ks) ? ks : [], uniques.Contains(nom), primaires.GetValueOrDefault(nom));
        return resultat;
    }
}

/// <summary>Une colonne de la base V2, telle que son instantane la porte.</summary>
public sealed record ColonneV2(string Nom, string Type, byte Echelle);

/// <summary>Le catalogue des tables V2 que les origines nomment (<see cref="OrigineV2"/>), lu dans l'instantane.</summary>
internal static class CatalogueV2
{
    /// <summary>Les colonnes de chaque table V2 nommee (schema dbo, casse ignoree) ; une absente n'y est pas.</summary>
    public static async Task<Dictionary<string, Dictionary<string, ColonneV2>>> LireAsync(SqlConnection v2, IEnumerable<string> tables, CancellationToken ct)
    {
        var demandees = tables.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var resultat = new Dictionary<string, Dictionary<string, ColonneV2>>(StringComparer.OrdinalIgnoreCase);
        const string sql = "SELECT t.name, c.name, ty.name, c.scale FROM sys.tables t JOIN sys.schemas s ON s.schema_id = t.schema_id " +
                           "JOIN sys.columns c ON c.object_id = t.object_id JOIN sys.types ty ON ty.user_type_id = c.system_type_id WHERE s.name = N'dbo'";
        Socle.Greffes.LectureV2.ExigerLecture(sql);
        await using var cmd = new SqlCommand(sql, v2) { CommandTimeout = 0 };
        await using var l = await cmd.ExecuteReaderAsync(ct);
        while (await l.ReadAsync(ct))
        {
            if (!demandees.Contains(l.GetString(0))) continue;
            if (!resultat.TryGetValue(l.GetString(0), out var colonnes)) resultat[l.GetString(0)] = colonnes = new(StringComparer.OrdinalIgnoreCase);
            colonnes[l.GetString(1)] = new ColonneV2(l.GetString(1), l.GetString(2), l.GetByte(3));
        }
        return resultat;
    }
}
