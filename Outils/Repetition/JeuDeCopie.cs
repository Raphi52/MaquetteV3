using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using RigV3.Base;
using RigV3.Temoins;

namespace RigV3.Repetition;

/// <summary>
/// LE JEU PROPRE A UNE COPIE DE TRAVAIL (conv-3057, 22/12/2026). Les bases de developpement servent a toutes les copies du poste et au serveur
/// partage (port 5080), chacun avec son code. Une migration qui AJOUTE ne gene personne : elle s'y joue des qu'une copie l'apporte. Une migration
/// qui RETIRE ou RENOMME casse tout code qui ne l'a pas encore.
/// fix-ok: cause mesuree le 22/12/2026 -- une copie de travail a joue PCOL-002 sur la base partagee a 2 h 27, son code n'est entre dans main qu'a
/// 3 h 57 : « Audiences du jour » repondait 500 (« Invalid column name 'LibelleEcran' ») partout ailleurs. Et la migration, recrite entre-temps,
/// n'etait plus celle du journal : la base partagee refusait toutes les suivantes.
///
/// Une copie qui apporte une telle migration recoit donc SES trois bases, restaurees d'une sauvegarde des partagees, et y joue ce qu'elle veut. La
/// base partagee ne recoit cette migration que du dossier principal (donnees-dev.ps1), qui relance dans le meme geste le serveur partage sur le
/// code qui la connait ; la copie revient alors au jeu partage, et son jeu est supprime. Ses bases portent un nom de base jetable
/// (BaseJetable) : oubliees, le premier banc lance plus de 24 h apres les supprime.
/// </summary>
public static partial class JeuDeCopie
{
    [GeneratedRegex(@"--[^\n]*|/\*.*?\*/", RegexOptions.Singleline)]
    private static partial Regex Commentaires();

    [GeneratedRegex(@"\bDROP\s+(TABLE|VIEW|SYNONYM|PROCEDURE|PROC|FUNCTION|SEQUENCE|TYPE|SCHEMA|COLUMN)\b(?!\s+(?:IF\s+EXISTS\s+)?#)|\bsp_rename\b|\bALTER\s+SCHEMA\b",
                    RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Retraits();

    /// <summary>Ce script retire-t-il, ou renomme-t-il, quelque chose que le code en place peut lire ? (une table temporaire n'est qu'a lui)</summary>
    public static bool Retire(string sql) => Retraits().IsMatch(Commentaires().Replace(sql, " "));

    /// <summary>
    /// Le jeu que la copie de travail doit prendre : null, le jeu partage ; sinon le sien, decrit dans <paramref name="fichier"/>. Un jeu propre
    /// deja la ressert, sauf si une migration qu'il a jouee a ete recrite depuis (un brouillon) : il est refait.
    /// </summary>
    public static async Task<DonneesDev?> ChoisirAsync(DonneesDev partage, string dossierMigrations, string fichier, Action<string> noter, CancellationToken ct)
    {
        var migrations = Migrateur.Lire(dossierMigrations);
        var jouees = (await Migrateur.EmpreintesAsync(Chaine(partage.BaseV3), ct)).Keys.Intersect((await Migrateur.EmpreintesAsync(Chaine(partage.Commune), ct)).Keys).ToHashSet(StringComparer.Ordinal);
        var retirent = migrations.Where(m => !jouees.Contains(m.Id) && Retire(m.Texte)).Select(m => m.Id).ToList();
        var propre = PreparationDonneesDev.Lire(fichier);

        if (retirent.Count == 0)
        {
            if (propre is null) return null;
            await SupprimerAsync(propre, fichier);
            noter("la base partagee a recu les migrations de cette copie : son jeu a part est supprime");
            return null;
        }
        if (propre is not null)
        {
            var presentes = true;
            foreach (var nom in Bases(propre)) presentes &= await BaseJetable.ExisteAsync(nom, ct);
            if (presentes)
            {
                var connues = await Migrateur.EmpreintesAsync(Chaine(propre.BaseV3), ct);
                var recrites = migrations.Where(m => connues.TryGetValue(m.Id, out var e) && !string.Equals(e, m.Empreinte, StringComparison.OrdinalIgnoreCase)).Select(m => m.Id).ToList();
                if (recrites.Count == 0) return propre;
                noter($"{string.Join(", ", recrites)} : texte change depuis que le jeu a part de cette copie l'a joue ; ce jeu est refait");
            }
            await SupprimerAsync(propre, fichier);
        }
        return await RestaurerAsync(partage, $"{string.Join(", ", retirent)} : retire ou renomme ce que le code des autres lit encore. Cette copie de travail a son jeu a part", fichier, noter, ct,
            " ; la base partagee recevra ces migrations du dossier principal, une fois leur code dans main");
    }

    /// <summary>Supprime les trois bases d'un jeu propre, puis son fichier.</summary>
    public static async Task SupprimerAsync(DonneesDev propre, string fichier)
    {
        foreach (var nom in Bases(propre)) await Repetition.SupprimerAsync(Chaine(nom));
        File.Delete(fichier);
        File.Delete(MarqueImport(fichier));
    }

    private static async Task<DonneesDev> RestaurerAsync(DonneesDev partage, string motif, string fichier, Action<string> noter, CancellationToken ct, string suite = "")
    {
        var chrono = Stopwatch.StartNew();
        string Nom(string role) => $"{BaseJetable.Prefixe}DonneesDev{role}_{DateTime.UtcNow:yyyyMMdd_HHmmss}_{Guid.NewGuid().ToString("N")[..8]}";
        var propre = partage with { Copie = Nom("V2"), BaseV3 = Nom("V3"), Commune = Nom("Commune") };
        try
        {
            await Task.WhenAll(Bases(partage).Zip(Bases(propre), (de, vers) => DupliquerAsync(de, vers, ct)));
            // Le catalogue commun et le journal d'import nomment les bases : sans cela le serveur de la copie ouvrirait les partagees.
            await ExecuterAsync(propre.Commune, "UPDATE soc.Greffe SET BaseV2 = @copie, BaseV3 = @v3, ModifiePar = N'JeuDeCopie', ModifieLe = SYSDATETIME() WHERE CodeGreffe = @greffe AND BaseV3 = @avant;", ct,
                ("@copie", propre.Copie), ("@v3", propre.BaseV3), ("@greffe", partage.Greffe), ("@avant", partage.BaseV3));
            // Chaque journal qui nomme la copie : l'import (imp.*), le transfert et ses rejets (rec.*).
            // fix-ok: cause mesuree le 23/12/2026 -- seul imp.Import etait renomme : le jeu a part ne se completait plus (« pas de transfert fini de la copie »).
            await ExecuterAsync(propre.BaseV3, """
                DECLARE @sql nvarchar(max) = (SELECT STRING_AGG(CONVERT(nvarchar(max), CONCAT('UPDATE ', QUOTENAME(SCHEMA_NAME(t.schema_id)), '.', QUOTENAME(t.name), ' SET BaseV2 = @copie WHERE BaseV2 = @avant;')), ' ')
                    FROM sys.tables AS t JOIN sys.columns AS c ON c.object_id = t.object_id AND c.name = 'BaseV2');
                EXEC sys.sp_executesql @sql, N'@copie sysname, @avant sysname', @copie, @avant;
                """, ct, ("@copie", propre.Copie), ("@avant", partage.Copie));
            Directory.CreateDirectory(Path.GetDirectoryName(fichier)!);
            await File.WriteAllTextAsync(fichier, JsonSerializer.Serialize(propre, DonneesDev.Json), ct);
        }
        catch
        {
            foreach (var nom in Bases(propre)) await Repetition.SupprimerAsync(Chaine(nom));
            throw;
        }
        noter($"{motif} ({propre.BaseV3}, pret en {chrono.Elapsed.TotalSeconds:0} s){suite}");
        return propre;
    }

    /// <summary>Une copie de <paramref name="source"/> sous le nom <paramref name="cible"/>, si elle n'y est pas deja (RejouerSurveillance.cs : l'etat d'avant le recul).</summary>
    internal static async Task DupliquerSiAbsenteAsync(string source, string cible, CancellationToken ct)
    {
        if (!await BaseJetable.ExisteAsync(cible, ct)) await DupliquerAsync(source, cible, ct);
    }

    private static async Task DupliquerAsync(string source, string cible, CancellationToken ct)
    {
        var sauvegarde = await Sauvegardes.SauvegarderAsync(source, cible, ct);
        try { await Sauvegardes.RestaurerAsync(sauvegarde, cible, ct); }
        finally { await Sauvegardes.EffacerAsync(sauvegarde, CancellationToken.None); }
    }

    private static string[] Bases(DonneesDev d) => [d.Commune, d.BaseV3, d.Copie];

    private static string Chaine(string nom) => new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs()) { InitialCatalog = nom }.ConnectionString;

    private static async Task ExecuterAsync(string nom, string sql, CancellationToken ct, params (string Nom, object Valeur)[] parametres)
    {
        await using var cn = new SqlConnection(Chaine(nom));
        await cn.OpenAsync(ct);
        await using var cmd = new SqlCommand(sql, cn) { CommandTimeout = 0 };
        foreach (var (p, valeur) in parametres) cmd.Parameters.AddWithValue(p, valeur);
        await cmd.ExecuteNonQueryAsync(ct);
    }
}
