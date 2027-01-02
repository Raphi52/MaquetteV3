using Microsoft.Data.SqlClient;
using RigV3.Serveur.Import;

namespace RigV3.Bancs;

/// <summary>
/// Les référentiels d'une base jetable remplis PAR L'IMPORT À SENS UNIQUE (Serveur/Import/MoteurImport.cs, avec les vraies règles de
/// Serveur/Import/ReglesReferentiels.cs), à partir des lignes V2 que le jeu du banc a posées dans v2.&lt;TABLE&gt; : le banc prouve la chaîne
/// d'un greffe, v2 → import → ref → écran ou document (lot 30 du plan-78e3a1ea, 22/12/2026 ; tests/TransverseRecommandesCheck,
/// tests/TransverseAccueilCheck).
///
/// La base jetable sert aussi de base RIG v2 : chaque table V2 nommée y est posée sous dbo, avec toutes les colonnes que sa règle lit, aux
/// types et à la nullité de sa table neuve, et les défauts de celle-ci (une colonne NOT NULL que le jeu ne donne pas en prend la valeur,
/// comme RIG v2 la remplissait), plus les colonnes que la règle écarte (un secret, un nom de serveur : vides, le moteur les exige dans la
/// base V2) ; ses lignes viennent de v2.&lt;TABLE&gt;. Seules les tables nommées sont importées (une règle limitée à
/// elles, domaine « ref ») : une table visée par un lien doit être nommée aussi ; une table où la règle relève des codes hors liste,
/// si le jeu ne la nomme pas, est posée vide. Un import qui ne finit pas (écart, refus) lève une
/// exception avec le rapport du moteur.
/// </summary>
internal static class ImportReferentiels
{
    public static async Task<RapportImport> ImporterAsync(string connexion, params string[] tablesV2)
    {
        var greffe = tablesV2.Contains("CODE_GREFFE", StringComparer.OrdinalIgnoreCase);
        var informations = tablesV2.Contains("INFO_GREFFE", StringComparer.OrdinalIgnoreCase);
        var cartes = tablesV2.Select(t => Referentiels.DeV2(t) ?? throw new ArgumentException($"{t} n'est pas une table du domaine ref", nameof(tablesV2)))
                             .ToList();
        await using (var cn = new SqlConnection(connexion))
        {
            await cn.OpenAsync();
            foreach (var t in cartes)
            {
                await ExecuterAsync(cn, $"SELECT TOP (0) {t.ColonnesSousNomsV2("x")} INTO dbo.{t.V2} FROM {t.Cible} AS x");
                foreach (var (v2, defaut) in await DefautsAsync(cn, t))
                    await ExecuterAsync(cn, $"ALTER TABLE dbo.{t.V2} ADD DEFAULT {defaut} FOR [{v2}]");
                foreach (var e in t.Ecartees)
                    await ExecuterAsync(cn, $"ALTER TABLE dbo.{t.V2} ADD [{e.V2}] nvarchar(255) NULL");
                var communes = await ColonnesCommunesAsync(cn, t.V2);
                // Depuis REF-002, une table neuve dont l'Id EST l'identifiant V2 (MenuOngletSousMenu, Commune...) transmet son IDENTITY a la
                // copie SELECT INTO : l'identifiant que le jeu donne y est pose tel quel, comme la base RIG v2 le porte.
                var insertion = $"INSERT INTO dbo.{t.V2} ({communes}) SELECT {communes} FROM v2.{t.V2};";
                if (await IdentiteAsync(cn, t.V2) is { } identite && communes.Contains($"[{identite}]", StringComparison.OrdinalIgnoreCase))
                    insertion = $"SET IDENTITY_INSERT dbo.{t.V2} ON; {insertion} SET IDENTITY_INSERT dbo.{t.V2} OFF;";
                await ExecuterAsync(cn, insertion);
            }
            // Les codes hors liste d'une liste (CodesHorsListe) se relèvent dans d'autres tables V2 (CodesAjoutesV2.cs), dont des tables d'autres
            // domaines depuis RCS-003 et RCS-004 (origin d3fe8fcf : ADRESSE_BASE pour TYPE_VOIE et PAYS, ENTREPRISE pour CIVILITE et
            // FORME_JURIDIQUE). Une source que le jeu ne nomme pas est posée VIDE sous dbo avec sa colonne : aucune ligne V2 n'y porte de code
            // hors liste (lot 34 du plan-78e3a1ea). Une source nommée (CODE_GREFFE) garde ses lignes. Deux listes peuvent relever la même
            // source par deux colonnes (TYPE_VOIE et PAYS : R_CODEGREFFE_TYPE_VOIE, R_CODEGREFFE_PAYS) : la table posée vide reçoit chacune.
            foreach (var p in cartes.SelectMany(t => t.HorsListe?.Portes ?? []))
                await ExecuterAsync(cn, $"""
                    IF OBJECT_ID(N'dbo.{p.Table}') IS NULL CREATE TABLE dbo.{p.Table} ([{p.Colonne}] nvarchar(100) NULL)
                    IF COL_LENGTH(N'dbo.{p.Table}', N'{p.Colonne}') IS NULL ALTER TABLE dbo.{p.Table} ADD [{p.Colonne}] nvarchar(100) NULL
                    """);
            // Le nom du greffe sur ses documents (PARAM_EDITIONS) vit sur la ligne du greffe, que l'import de CODE_GREFFE et d'INFO_GREFFE pose et
            // refuse de trouver deja la : ce que le jeu en a dit (jeu.ParamEditionsV2) est mis de cote sous dbo, ou la regle d'INFO_GREFFE le lit.
            if (greffe || informations)
                await ExecuterAsync(cn, $"""
                    IF OBJECT_ID(N'jeu.ParamEditionsV2') IS NOT NULL EXEC (N'SELECT * INTO dbo.PARAM_EDITIONS FROM jeu.ParamEditionsV2');
                    ELSE CREATE TABLE dbo.PARAM_EDITIONS ({string.Join(", ", Maquettes.DuGreffe.Select(c => c.V2 + " nvarchar(400) NULL"))});
                    DELETE FROM ref.InformationGreffe;
                    """);
            if (greffe) await ExecuterAsync(cn, "DELETE FROM ref.Greffe;");
        }
        var cibles = cartes.Select(t => t.Cible).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var rapport = await MoteurImport.ImporterAsync(new OptionsImport(connexion, connexion)
        {
            Domaines = [Referentiels.Schema],
            Regles = [new Limitees([.. new ReglesReferentiels().Tables.Where(r => cibles.Contains(r.Cible))])],
        });
        if (rapport.Etat != "Fini") throw new InvalidOperationException("import des referentiels du jeu refuse :\n" + rapport.Texte());
        // Sans INFO_GREFFE dans le jeu, la regle n'a pas repris ce nom : il revient sur la ligne du greffe importe.
        if (greffe && !informations)
        {
            await using var cn = new SqlConnection(connexion);
            await cn.OpenAsync();
            await ExecuterAsync(cn, "IF OBJECT_ID(N'jeu.ParamEditionsV2') IS NOT NULL EXEC (N'INSERT INTO jeu.ParamEditionsV2 SELECT * FROM dbo.PARAM_EDITIONS');");
        }
        return rapport;
    }

    /// <summary>Les règles du domaine ref limitées aux tables du jeu (la classe vit dans le banc : la découverte du serveur ne la voit pas).</summary>
    private sealed class Limitees(IReadOnlyList<TableImport> tables) : IReglesImport
    {
        public string Domaine => Referentiels.Schema;
        public IEnumerable<TableImport> Tables => tables;
    }

    /// <summary>Les défauts des colonnes NOT NULL de la table neuve, sous le nom V2 de leur colonne.</summary>
    private static async Task<List<(string V2, string Defaut)>> DefautsAsync(SqlConnection cn, Referentiels.Table t)
    {
        var defauts = new List<(string, string)>();
        await using var cmd = new SqlCommand("""
            SELECT c.name, d.definition FROM sys.default_constraints AS d
            INNER JOIN sys.columns AS c ON c.object_id = d.parent_object_id AND c.column_id = d.parent_column_id
            WHERE d.parent_object_id = OBJECT_ID(@t) AND c.is_nullable = 0
            """, cn);
        cmd.Parameters.AddWithValue("@t", t.Cible);
        await using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync())
            if (t.Colonnes.FirstOrDefault(c => string.Equals(c.V3, r.GetString(0), StringComparison.OrdinalIgnoreCase)).V2 is { } v2)
                defauts.Add((v2, r.GetString(1)));
        return defauts;
    }

    /// <summary>Les colonnes de dbo.&lt;TABLE&gt; que le jeu donne dans v2.&lt;TABLE&gt;.</summary>
    private static async Task<string> ColonnesCommunesAsync(SqlConnection cn, string tableV2)
    {
        await using var cmd = new SqlCommand("""
            SELECT STRING_AGG(QUOTENAME(c.name), ', ') WITHIN GROUP (ORDER BY c.column_id) FROM sys.columns AS c
            WHERE c.object_id = OBJECT_ID(N'dbo.' + @t) AND COL_LENGTH(N'v2.' + @t, c.name) IS NOT NULL
            """, cn);
        cmd.Parameters.AddWithValue("@t", tableV2);
        return Convert.ToString(await cmd.ExecuteScalarAsync()) is { Length: > 0 } s
            ? s : throw new InvalidOperationException($"v2.{tableV2} : aucune colonne de la regle d'import dans le jeu");
    }

    /// <summary>La colonne IDENTITY de dbo.&lt;TABLE&gt;, s'il y en a une.</summary>
    private static async Task<string?> IdentiteAsync(SqlConnection cn, string tableV2)
    {
        await using var cmd = new SqlCommand("SELECT name FROM sys.identity_columns WHERE object_id = OBJECT_ID(N'dbo.' + @t)", cn);
        cmd.Parameters.AddWithValue("@t", tableV2);
        return await cmd.ExecuteScalarAsync() as string;
    }

    private static async Task ExecuterAsync(SqlConnection cn, string sql)
    {
        await using var cmd = new SqlCommand(sql, cn) { CommandTimeout = 120 };
        await cmd.ExecuteNonQueryAsync();
    }
}
