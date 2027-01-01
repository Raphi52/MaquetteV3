using System.Globalization;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using Microsoft.SqlServer.TransactSql.ScriptDom;
using RigV3.Base;
using RigV3.Reecriture;
using RigV3.Serveur.Import;

/// <summary>
/// CHAQUE REQUÊTE RÉÉCRITE JOUÉE POUR DE VRAI, avant et après, sur les mêmes lignes (« ReecritureCheck base »). Une base jetable du SQL Server du
/// poste ne contient que des vues sur la base V3 de dev (%LOCALAPPDATA%\RigV3\donnees-dev.json) : chaque table telle quelle, et les 15 tables
/// v2.* du lot 5 reconstruites par leur carte sur les tables rcs.*. La requête d'avant lit v2.DILIGENCE_RCS, celle d'après rcs.Diligence : les
/// mêmes lignes. SQL Server juge : les deux se compilent, rendent les mêmes colonnes et les mêmes valeurs. Rien n'est écrit dans la base de
/// dev : une requête qui écrit n'est que compilée (SET SHOWPLAN_ALL ON : le plan, sans l'exécuter).
/// </summary>
static class ContreLaBase
{
    public static async Task JouerAsync(Action<bool, string, string> exiger, Bilan bilan, List<CarteTable> cartes)
    {
        var fiche = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RigV3", "donnees-dev.json");
        if (!File.Exists(fiche)) { exiger(false, "E. la base de dev du poste (.\\donnees-dev.ps1)", fiche + " absent"); return; }
        var dev = JsonDocument.Parse(await File.ReadAllTextAsync(fiche)).RootElement.GetProperty("baseV3").GetString()!;
        await using var jetable = await BaseJetable.CreerAsync("ReecritureCheck");
        await using var cn = new SqlConnection(jetable.Connexion);
        await cn.OpenAsync();

        var requetes = bilan.Requetes.DistinctBy(r => r.Avant).ToList();
        await VuesAsync(cn, dev, requetes.SelectMany(r => new[] { r.Avant, r.Apres }), cartes);

        var (jouees, compilees, lignes, avecLignes) = (0, 0, 0, 0);
        var fautes = new List<string>();
        var changes = bilan.Fichiers();
        var reecrit = bilan.Code.Fichiers.Select(a => changes.GetValueOrDefault(a) ?? a.ToString()).ToList();
        var jeux = await JeuxAsync(cn);
        foreach (var r in requetes)
        {
            var ou = $"{r.Fichier}:{r.Ligne}";
            try
            {
                if (Lire(r.Avant).Ecrit)
                {
                    await CompilerAsync(cn, r.Avant, jeux[0]);
                    await CompilerAsync(cn, r.Apres, jeux[0]);
                    compilees++;
                    continue;
                }
                var rendu = 0;
                foreach (var jeu in jeux)
                {
                    var (nomsAvant, lignesAvant) = await JouerAsync(cn, r.Avant, jeu);
                    var (nomsApres, lignesApres) = await JouerAsync(cn, r.Apres, jeu);
                    // Un nom rendu ne change que si le code réécrit ne lit plus la colonne par lui.
                    var perdus = nomsAvant.Zip(nomsApres).Where(n => n.First != n.Second && reecrit.Any(t => t.Contains($"\"{n.First}\"", StringComparison.Ordinal))).ToList();
                    if (nomsAvant.Count != nomsApres.Count || perdus.Count > 0) fautes.Add($"{ou} : colonnes rendues {string.Join(", ", perdus)}");
                    if (!lignesAvant.Order(StringComparer.Ordinal).SequenceEqual(lignesApres.Order(StringComparer.Ordinal)))
                        fautes.Add($"{ou} (essai {jeu.Rang}) : {lignesAvant.Count} lignes avant, {lignesApres.Count} après\n    avant {lignesAvant.Except(lignesApres).FirstOrDefault()}\n    après {lignesApres.Except(lignesAvant).FirstOrDefault()}");
                    rendu += lignesApres.Count;
                }
                jouees++;
                lignes += rendu;
                if (rendu > 0) avecLignes++;
                else Console.WriteLine($"        jouée, mais aucune ligne dans la base de dev : {ou}");
            }
            catch (SqlException e) { fautes.Add($"{ou} : SQL Server la refuse ({e.Message})\n    {string.Join(' ', r.Apres.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))}"); }
        }
        exiger(fautes.Count == 0 && jouees + compilees == requetes.Count && avecLignes > 30,
               $"E. {requetes.Count} requêtes réécrites : {jouees} lectures jouées {jeux.Count} fois avant et après, {lignes} lignes identiques ({avecLignes} requêtes avec des lignes) ; {compilees} écritures compilées",
               string.Join("\n", fautes.Take(20)));
    }

    // ------------------------------------------------------------ La base jetable : des vues sur la base de dev

    private sealed class Lues : TSqlFragmentVisitor
    {
        public HashSet<(string Schema, string Table)> Tables { get; } = [];
        public HashSet<string> Parametres { get; } = new(StringComparer.OrdinalIgnoreCase);
        public bool Ecrit { get; private set; }

        public override void Visit(NamedTableReference n) { if (n.SchemaObject.SchemaIdentifier is { } s) Tables.Add((s.Value.ToLowerInvariant(), n.SchemaObject.BaseIdentifier.Value)); }
        public override void Visit(DataModificationStatement n) => Ecrit = true;
        public override void Visit(VariableReference n) => Parametres.Add(n.Name);
    }

    private static Lues Lire(string sql)
    {
        var lues = new Lues();
        new TSql160Parser(true).Parse(new StringReader(sql), out _).Accept(lues);
        return lues;
    }

    private static async Task VuesAsync(SqlConnection cn, string dev, IEnumerable<string> requetes, List<CarteTable> cartes)
    {
        var tables = requetes.SelectMany(r => Lire(r).Tables).ToHashSet();
        // Celles que des requêtes ne nomment que dans OBJECT_ID ou COL_LENGTH.
        foreach (var c in cartes) { tables.Add(("v2", c.V2)); tables.Add((c.Schema, c.V3)); }
        foreach (var s in tables.Select(t => t.Schema).Distinct()) await ExecuterAsync(cn, $"CREATE SCHEMA [{s}]");
        foreach (var (schema, table) in tables.DistinctBy(t => $"{t.Schema}.{t.Table}".ToLowerInvariant()))
        {
            var carte = schema == "v2" ? cartes.FirstOrDefault(c => c.V2.Equals(table, StringComparison.OrdinalIgnoreCase)) : null;
            var source = carte is null ? $"SELECT * FROM [{dev}].[{schema}].[{table}]"
                : $"SELECT {string.Join(", ", carte.Colonnes.Select(c => $"f.[{c.V3}] AS [{c.V2}]"))} FROM [{dev}].[{carte.Schema}].[{carte.V3}] AS f";
            await ExecuterAsync(cn, $"CREATE VIEW [{schema}].[{table}] AS {source}");
        }
    }

    private static async Task ExecuterAsync(SqlConnection cn, string sql)
    {
        await using var cmd = new SqlCommand(sql, cn);
        await cmd.ExecuteNonQueryAsync();
    }

    // ------------------------------------------------------------ Compiler et jouer

    /// <summary>Le plan d'une écriture, sans l'exécuter : SQL Server rattache ses tables et ses colonnes, ou refuse.</summary>
    private static async Task CompilerAsync(SqlConnection cn, string sql, Jeu jeu)
    {
        await ExecuterAsync(cn, "SET SHOWPLAN_ALL ON");
        try
        {
            var declarations = Lire(sql).Parametres.Select(p => $"DECLARE {p} {jeu.Valeur(p, sql) switch { int => "int", DateTime => "datetime", bool => "bit", _ => "nvarchar(200)" }};");
            await ExecuterAsync(cn, string.Join(' ', declarations) + " " + sql);
        }
        finally { await ExecuterAsync(cn, "SET SHOWPLAN_ALL OFF"); }
    }

    private static async Task<(List<string> Noms, List<string> Lignes)> JouerAsync(SqlConnection cn, string sql, Jeu jeu)
    {
        await using var cmd = new SqlCommand(sql, cn) { CommandTimeout = 120 };
        foreach (var p in Lire(sql).Parametres)
        {
            var valeur = jeu.Valeur(p, sql);
            var parametre = cmd.Parameters.AddWithValue(p, valeur ?? DBNull.Value);
            if (valeur is null) parametre.SqlDbType = p.Contains("annees", StringComparison.OrdinalIgnoreCase) ? System.Data.SqlDbType.Int : System.Data.SqlDbType.DateTime;
        }
        await using var r = await cmd.ExecuteReaderAsync();
        var noms = Enumerable.Range(0, r.FieldCount).Select(r.GetName).ToList();
        var lignes = new List<string>();
        // « SELECT OBJECT_ID(...) » rend le numéro d'un objet : présent ou absent, c'est tout ce qui se compare.
        var numero = sql.TrimStart().StartsWith("SELECT OBJECT_ID(", StringComparison.Ordinal);
        while (await r.ReadAsync())
            lignes.Add(string.Join(" | ", Enumerable.Range(0, r.FieldCount).Select(i => r.IsDBNull(i) ? "NULL" : numero ? "présent" : Convert.ToString(r.GetValue(i), CultureInfo.InvariantCulture))));
        return (noms, lignes);
    }

    /// <summary>Un jeu de valeurs : des identifiants qui existent et se tiennent (une relance, sa diligence, son instance, son dossier, son pli).</summary>
    private sealed record Jeu(int Rang, Dictionary<string, int> Ids, string Lrar, int Edition)
    {
        private static readonly string[] Natures = ["SDCA", "SDBE", "SPERT", "SCES421", "ADCA", "SDCA"];
        private static readonly string[] Codes = ["TypeRelance", "DelaiRelance", "FileImpression", "CodeAffaire", "TypeDecision", "TypeRelance"];

        /// <summary>La valeur d'un paramètre : par son nom, et par la colonne à laquelle la requête le compare.</summary>
        public object? Valeur(string parametre, string sql)
        {
            var p = parametre.TrimStart('@').ToLowerInvariant();
            var texte = string.Join(' ', sql.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            bool Avec(string debut) => texte.Contains($"{debut} {parametre}", StringComparison.OrdinalIgnoreCase);
            if (Avec("LIKE")) return "%";
            if (Avec("NUM_LRAR =")) return Lrar;
            if (Avec("NumeroGestion =")) return "2020B00354";
            var pair = Rang % 2 == 0;
            return p switch
            {
                "plafond" or "nbmax" => 5000,
                "aujourdhui" or "lendemain" => new DateTime(2026, 12, 21),
                "jour" => new DateTime(2015, 1, 1),
                "cloturedu" or "clotureau" or "immatdu" or "immatau" => pair ? null : p.EndsWith("du", StringComparison.Ordinal) ? new DateTime(1990, 1, 1) : new DateTime(2030, 1, 1),
                "annees" => pair ? null : 30,
                "dop" or "dip" or "didbe" or "dprv" or "djc" or "didca" => new DateTime(1990, 1, 1),
                "du" => new DateTime(1990, 1, 1), "au" => new DateTime(2030, 1, 1), "m" or "quand" => new DateTime(2026, 12, 21),
                "nature" or "n" => Natures[Rang], "code" => Codes[Rang], "processus" => pair ? "RSURV" : "ISURV", "t" => pair ? "IDCA" : "IDBE",
                "crbe" or "cdca" or "cchj" => "IPDCA", "cjugecommis" => ",IPDCA,", "etat" or "mode" or "chambre" or "siren" or "numero" or "numero1" or "ecran" or "citation" or "signification" or "role" => "1",
                "critcessation" or "critdissolution" => Rang % 3, "critprovisoirement" or "critexpirees" or "criteirl" or "avantdepose" => pair ? 1 : 0,
                "edition" => Edition, "relance" => Ids["Relance"], "num" => 1 + Rang % 3, "i" or "instance" => Ids["Instance"], "p" => Ids["Parametre"], "a" => Ids["Action"],
                "dossier" => Ids["Dossier"], "diligence" or "g" => Ids["Diligence"],
                // @id, @d : ce qu'ils désignent se lit dans la requête (le dossier s ou a, sinon la diligence).
                "id" or "d" => Avec("s.Id =") || Avec("a.IdDossier =") ? Ids["Dossier"] : Ids["Diligence"],
                _ => throw new InvalidOperationException($"paramètre {parametre} sans valeur d'essai"),
            };
        }
    }

    private static async Task<List<Jeu>> JeuxAsync(SqlConnection cn)
    {
        var jeux = new List<Jeu>();
        await using var cmd = new SqlCommand("""
            SELECT TOP (6) g.Id AS Diligence, r.Id AS Relance, ISNULL(r.IdInstance, 0) AS Instance, ISNULL(a.IdDossier, 0) AS Dossier, ISNULL(g.IdParametreDiligence, 0) AS Parametre,
                   ISNULL(g.IdActionRcs, 0) AS Action, ISNULL(pli.DMNED_ID_DMNED, 0) AS Edition, ISNULL(pli.DMNED_NUM_LRAR, '') AS Lrar
            FROM rcs.Diligence AS g JOIN rcs.Relance AS r ON r.IdDiligence = g.Id LEFT JOIN rec.ActionRegistre AS a ON a.Id = g.IdActionRcs
            OUTER APPLY (SELECT TOP (1) de.DMNED_ID_DMNED, de.DMNED_NUM_LRAR FROM pcol.Evenement AS ev
                         JOIN jeu.DemandeEditionV2 AS de ON de.DMNED_VALEUR_ID_SOURCE = ev.NumeroSource AND de.DMNED_CODE_ENTITE_SOURCE = 'EVT_PROC'
                         JOIN edi.LettreRecommandee AS l ON l.Numero = de.DMNED_NUM_LRAR AND l.TypeLettre IS NOT NULL
                         WHERE ev.IdInstance = r.IdInstance ORDER BY de.DMNED_ID_DMNED) AS pli
            ORDER BY CASE WHEN pli.DMNED_NUM_LRAR IS NULL THEN 1 ELSE 0 END, CASE WHEN r.IdInstance IS NULL THEN 1 ELSE 0 END, CASE WHEN g.IdParametreDiligence IS NULL THEN 1 ELSE 0 END, g.Id DESC
            """, cn);
        await using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync())
            jeux.Add(new Jeu(jeux.Count, Enumerable.Range(0, 6).ToDictionary(r.GetName, r.GetInt32), Convert.ToString(r["Lrar"], CultureInfo.InvariantCulture)!, (int)r["Edition"]));
        return jeux;
    }
}
