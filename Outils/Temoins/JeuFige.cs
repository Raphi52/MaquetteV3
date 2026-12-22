using System.Diagnostics;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using RigV3.Base;

namespace RigV3.Temoins;

/// <summary>Un arret explique : le message est pour la personne qui lance, sans pile.</summary>
public sealed class ErreurTemoins(string message) : Exception(message);

/// <summary>
/// LA BASE FIGEE : les sauvegardes de trois bases du SQL Server Docker de ce poste (la copie V2 que l'import lit, la base V3, la base
/// commune) et l'agent qui les lit. Aucun fil ne les connait ni ne les ecrit ; chaque passage en restaure SES copies, puis les supprime.
/// </summary>
/// <param name="Commit">Le code de reference dont les migrations et l'import ont prepare la base V3.</param>
/// <param name="NomCopie">Le nom qu'avait la copie V2 (imp.Import le garde : l'import refuse une autre base V2).</param>
public sealed record JeuFige(string Id, DateTime FigeLe, string Commit, string Greffe, string NomGreffe, string Compte, string NomCopie,
                             string SauvegardeCopie, string SauvegardeV3, string SauvegardeCommune)
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    /// <summary>Hors du depot : les reponses portent des noms de personnes. RIGV3_TEMOINS = un autre dossier.</summary>
    public static string Dossier => Environment.GetEnvironmentVariable("RIGV3_TEMOINS") is { Length: > 0 } d ? d
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RigV3", "temoins");

    private static string Fichier => Path.Combine(Dossier, "jeu.json");

    public static JeuFige Lire() => File.Exists(Fichier)
        ? JsonSerializer.Deserialize<JeuFige>(File.ReadAllText(Fichier), Json)!
        : throw new ErreurTemoins($"Aucune base figee sur ce poste ({Fichier}). La preparer (36 minutes, une seule fois) : " +
                                  "dotnet run --project Outils\\Temoins\\RigV3.Temoins.csproj -- figer");

    public void Ecrire()
    {
        Directory.CreateDirectory(Dossier);
        File.WriteAllText(Fichier, JsonSerializer.Serialize(this, Json));
    }
}

/// <summary>Les trois bases d'UN passage, restaurees du jeu fige sous un nom a elles, supprimees a la fin. Leur nom est celui d'une base
/// jetable (BaseJetable.NomDeReste) : un passage coupe laisse des restes que le banc suivant supprime apres 24 h.</summary>
public sealed class BasesDuPassage : IAsyncDisposable
{
    public string Copie { get; }
    public string V3 { get; }
    public string Commune { get; }
    public string ConnexionCopie => Connexion(Copie);
    public string ConnexionV3 => Connexion(V3);
    public string ConnexionCommune => Connexion(Commune);

    /// <summary>La date que le catalogue exige (SOC-007 CA06), la meme a chaque passage et loin de l'heure d'un appel : une date du jour ferait
    /// differer deux passages (mesure le 21/12/2026).</summary>
    private static readonly DateTime ModificationFixe = new(2026, 1, 1);

    private BasesDuPassage()
    {
        string Nom(string role) => $"{BaseJetable.Prefixe}Temoins{role}_{DateTime.UtcNow:yyyyMMdd_HHmmss}_{Guid.NewGuid().ToString("N")[..8]}";
        (Copie, V3, Commune) = (Nom("V2"), Nom("V3"), Nom("Commune"));
    }

    public static string Connexion(string nom) => new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs()) { InitialCatalog = nom }.ConnectionString;

    public static async Task<BasesDuPassage> RestaurerAsync(JeuFige jeu, Action<string> noter, CancellationToken ct = default)
    {
        var bases = new BasesDuPassage();
        try
        {
            var chrono = Stopwatch.StartNew();
            await Task.WhenAll(Sauvegardes.RestaurerAsync(jeu.SauvegardeCopie, bases.Copie, ct),
                               Sauvegardes.RestaurerAsync(jeu.SauvegardeV3, bases.V3, ct),
                               Sauvegardes.RestaurerAsync(jeu.SauvegardeCommune, bases.Commune, ct));
            // Le catalogue commun et le journal d'import nomment les bases du jeu : sans cela le serveur ouvrirait une base partagee.
            await ExecuterAsync(bases.ConnexionCommune, "UPDATE soc.Greffe SET Nom = @nom, BaseV2 = @copie, BaseV3 = @v3, Serveur = @serveur, ModifiePar = N'RigV3.Temoins', ModifieLe = @le WHERE CodeGreffe = @greffe;", ct,
                ("@nom", jeu.NomGreffe), ("@le", ModificationFixe), ("@copie", bases.Copie), ("@v3", bases.V3), ("@serveur", new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs()).DataSource), ("@greffe", jeu.Greffe));
            await ExecuterAsync(bases.ConnexionV3, "UPDATE imp.Import SET BaseV2 = @copie WHERE BaseV2 = @avant;", ct, ("@copie", bases.Copie), ("@avant", jeu.NomCopie));
            // L'agent des temoins lit TOUT : la fonction « Commandes web », nee dans la V3, n'est donnee a personne dans une base transferee, et
            // ses routes n'ouvrent qu'a un agent DU greffe (AdressesCommandesWeb.AutoriseAsync). Dans la copie du passage seulement.
            await ExecuterAsync(bases.ConnexionV3, """
                UPDATE soc.Compte SET CodeGreffe = @greffe WHERE CompteWindows = @compte;
                IF NOT EXISTS (SELECT 1 FROM soc.Fonction WHERE Code = 'PROC_COMMANDES_WEB') INSERT soc.Fonction (Code, Libelle, TypeV2) VALUES ('PROC_COMMANDES_WEB', 'Commandes web', 'V3');
                INSERT soc.CompteFonction (IdCompte, Fonction, Origine, Detail) SELECT c.Id, f.Code, 'ancien', 'agent des temoins' FROM soc.Compte c CROSS JOIN soc.Fonction f
                WHERE c.CompteWindows = @compte AND NOT EXISTS (SELECT 1 FROM soc.CompteFonction x WHERE x.IdCompte = c.Id AND x.Fonction = f.Code);
                """, ct, ("@greffe", jeu.Greffe), ("@compte", jeu.Compte));
            await using var cn = new SqlConnection(bases.ConnexionCommune);
            await cn.OpenAsync(ct);
            await using var cmd = new SqlCommand("SELECT COUNT(*) FROM soc.Greffe WHERE BaseV3 <> @v3 OR BaseV2 <> @copie;", cn);
            cmd.Parameters.AddWithValue("@v3", bases.V3);
            cmd.Parameters.AddWithValue("@copie", bases.Copie);
            if ((int)(await cmd.ExecuteScalarAsync(ct))! != 0)
                throw new ErreurTemoins("Le catalogue de la base figee nomme une base qui n'est pas celle du passage : rien n'est appele.");
            noter($"base figee du {jeu.FigeLe:dd/MM/yyyy HH:mm} restauree en {chrono.Elapsed.TotalSeconds:0} s ({bases.V3})");
            return bases;
        }
        catch (SqlException e)
        {
            // Le serveur ne repond pas : rien a supprimer non plus. Des bases restees sont prises par le banc suivant (BaseJetable, apres 24 h).
            try { await bases.DisposeAsync(); } catch (SqlException) { }
            throw new ErreurTemoins($"Le SQL Server Docker de ce poste refuse la base du passage ({e.Message}) : demarre ? (docker compose up -d)");
        }
        catch { await bases.DisposeAsync(); throw; }
    }

    internal static async Task ExecuterAsync(string connexion, string sql, CancellationToken ct, params (string Nom, object Valeur)[] parametres)
    {
        await using var cn = new SqlConnection(connexion);
        await cn.OpenAsync(ct);
        await using var cmd = new SqlCommand(sql, cn) { CommandTimeout = 0 };
        foreach (var (nom, valeur) in parametres) cmd.Parameters.AddWithValue(nom, valeur);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async ValueTask DisposeAsync()
    {
        SqlConnection.ClearAllPools();
        await using var master = new SqlConnection(Connexion("master"));
        await master.OpenAsync();
        foreach (var nom in new[] { Commune, V3, Copie }) await BaseJetable.SupprimerAvecInstantanesAsync(master, nom);
    }
}

/// <summary>Sauvegarder et restaurer sur le SQL Server de ce poste (BaseJetable.ServeurDesBancs refuse tout autre).</summary>
internal static class Sauvegardes
{
    /// <summary>COPY_ONLY : une lecture, la chaine de sauvegarde de la source ne bouge pas. Rend le fichier, dans le dossier du serveur.</summary>
    public static async Task<string> SauvegarderAsync(string source, string nom, CancellationToken ct)
    {
        await using var master = new SqlConnection(BasesDuPassage.Connexion("master"));
        await master.OpenAsync(ct);
        var fichier = Joindre((string)(await ScalaireAsync(master, "SELECT CONVERT(nvarchar(400), SERVERPROPERTY('InstanceDefaultBackupPath'))", ct))!, nom + ".bak");
        await using var cmd = new SqlCommand($"BACKUP DATABASE [{source.Replace("]", "]]", StringComparison.Ordinal)}] TO DISK = @f WITH COPY_ONLY, INIT, FORMAT, COMPRESSION, CHECKSUM;", master) { CommandTimeout = 0 };
        cmd.Parameters.AddWithValue("@f", fichier);
        await cmd.ExecuteNonQueryAsync(ct);
        return fichier;
    }

    public static async Task RestaurerAsync(string sauvegarde, string cible, CancellationToken ct)
    {
        await using var master = new SqlConnection(BasesDuPassage.Connexion("master"));
        await master.OpenAsync(ct);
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
            throw new ErreurTemoins($"La sauvegarde figee {sauvegarde} ne se lit plus ({e.Message}) : refaire la base figee (figer).");
        }
        await using var cmd = new SqlCommand($"RESTORE DATABASE [{cible}] FROM DISK = @f WITH {string.Join(", ", deplacements)}, RECOVERY; " +
                                             $"ALTER DATABASE [{cible}] SET RECOVERY SIMPLE;", master) { CommandTimeout = 0 };
        cmd.Parameters.AddWithValue("@f", sauvegarde);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static string Joindre(string dossier, string fichier) => dossier.Contains('/') ? $"{dossier.TrimEnd('/')}/{fichier}" : $"{dossier.TrimEnd('\\')}\\{fichier}";

    private static async Task<object?> ScalaireAsync(SqlConnection cn, string sql, CancellationToken ct)
    {
        await using var cmd = new SqlCommand(sql, cn);
        return await cmd.ExecuteScalarAsync(ct);
    }
}
