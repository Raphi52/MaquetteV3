using System.Data;
using System.Globalization;
using System.Text;
using Microsoft.Data.SqlClient;
using RigV3.Serveur.Socle.Chaines;
using RigV3.Serveur.Socle.Greffes;
using static RigV3.Livraison.Bases;

namespace RigV3.Livraison;

// ============================================================
// SAUVEGARDER, ET REVENIR A UNE HEURE PRECISE (lot 12 du plan-30d57fd7, 26/12/2026).
//
// Sauvegarde : une COMPLETE par nuit, le JOURNAL toutes les quinze minutes (ce qu'on accepte de perdre, au pire). Chaque
// fichier est relu (somme de controle, RESTORE VERIFYONLY). Le journal ne se vide que par sa sauvegarde : une base qui ne
// l'est jamais grossit sans fin ; la commande dit sa taille a chaque passage.
//
// Restauration : la derniere complete finie avant l'heure voulue, puis chaque journal jusqu'a elle (STOPAT). TOUJOURS sous un
// autre nom : la base en service n'est ni ecrasee ni fermee. La base rendue est controlee (chaines signees verifiees avec les
// cles publiques en base, compteurs legaux contre leur journal) ; « --remplacer » echange ensuite les noms, l'ancienne base
// reste a cote. L'heure est celle de l'horloge de l'instance SQL.
// UN SEUL OUTIL sauvegarde une base : un autre plan de sauvegarde du journal, a cote, couperait la suite des fichiers.
// ============================================================

/// <summary>Une sauvegarde faite, et ce qu'elle dit du journal de la base.</summary>
public sealed record Sauvegarde(string Base, string Type, string Fichier, double TailleMo, double JournalUtiliseMo, double JournalFichierMo, TimeSpan Duree);

/// <summary>Une base restauree a une heure, et son controle.</summary>
/// <param name="Problemes">Vide : les chaines et les compteurs sont intacts.</param>
public sealed record Restauration(string Base, string Vers, DateTime Heure, IReadOnlyList<string> Fichiers, int Maillons, int Compteurs, IReadOnlyList<string> Problemes, TimeSpan Duree);

/// <summary>Ou en sont les sauvegardes d'une base, et la place des disques ou elle ecrit.</summary>
public sealed record EtatSauvegardes(string Base, DateTime? Complete, DateTime? Journal, IReadOnlyList<VolumeDisque> Volumes, IReadOnlyList<string> Problemes);

public static class Sauvegardes
{
    public const string Complete = "complete", Journal = "journal";

    /// <summary>Une sauvegarde qui ne se fait plus, ou un disque qui se remplit, ne se voit pas dans l'application : l'exploitant le demande, a heure fixe.</summary>
    public static async Task<EtatSauvegardes> EtatAsync(string connexion, TimeSpan ageComplete, TimeSpan ageJournal, double seuilGo, CancellationToken ct = default)
    {
        var nom = new SqlConnectionStringBuilder(connexion).InitialCatalog;
        await using var cn = await OuvrirAsync(connexion, nom, ct);
        async Task<DateTime?> Derniere(string type)
            => (DateTime?)await ScalaireAsync(cn, "SELECT MAX(backup_finish_date) FROM msdb.dbo.backupset WHERE database_name = DB_NAME() AND is_copy_only = 0 AND type = @t;", ct, ("@t", type));
        var (complete, journal, la) = (await Derniere("D"), await Derniere("L"), (DateTime)(await ScalaireAsync(cn, "SELECT SYSDATETIME();", ct))!);
        var mode = (string)(await ScalaireAsync(cn, "SELECT recovery_model_desc FROM sys.databases WHERE name = DB_NAME();", ct))!;
        var volumes = await BaseGreffe.PlaceDisqueAsync(connexion, [nom], (long)(seuilGo * 1e9), ct);
        var problemes = new List<string>();
        if (mode != "FULL") problemes.Add($"mode {mode} : aucune restauration a l'heure possible.");
        if (complete is null || la - complete > ageComplete) problemes.Add($"pas de sauvegarde complete depuis {ageComplete.TotalHours:N0} h.");
        if ((journal is null || la - journal > ageJournal) && (complete is null || la - complete > ageJournal)) problemes.Add($"pas de sauvegarde du journal depuis {ageJournal.TotalMinutes:N0} min.");
        problemes.AddRange(volumes.Where(v => v.Alerte).Select(v => $"disque {v.Volume} : {v.LibreOctets / 1e9:N1} Go libres, moins que le seuil de {seuilGo} Go."));
        return new EtatSauvegardes(nom, complete, journal, volumes, problemes);
    }

    /// <param name="dossier">Un dossier vu par l'INSTANCE SQL (son disque, ou un partage ou son compte ecrit).</param>
    public static async Task<Sauvegarde> SauvegarderAsync(string connexion, string type, string dossier, CancellationToken ct = default)
    {
        if (type is not (Complete or Journal)) throw new ArgumentException($"--type {type} : complete ou journal.");
        var debut = DateTime.UtcNow;
        var nom = new SqlConnectionStringBuilder(connexion).InitialCatalog;
        await using var cn = await OuvrirAsync(connexion, nom, ct);
        var mode = (string)(await ScalaireAsync(cn, "SELECT recovery_model_desc FROM sys.databases WHERE name = DB_NAME();", ct))!;
        if (mode != "FULL")
            throw new InvalidOperationException($"{nom} est en mode {mode} : une restauration a une heure precise demande le mode FULL (ALTER DATABASE {Q(nom)} SET RECOVERY FULL, puis une sauvegarde complete).");
        var utilise = Convert.ToDouble(await ScalaireAsync(cn, "SELECT used_log_space_in_bytes / 1048576.0 FROM sys.dm_db_log_space_usage;", ct), CultureInfo.InvariantCulture);
        var taille = Convert.ToDouble(await ScalaireAsync(cn, "SELECT SUM(CONVERT(float, size)) / 128 FROM sys.database_files WHERE type = 1;", ct), CultureInfo.InvariantCulture);
        var heure = (DateTime)(await ScalaireAsync(cn, "SELECT SYSDATETIME();", ct))!;
        var separateur = dossier.Contains('/') ? "/" : "\\";
        var fichier = dossier.TrimEnd('/', '\\') + separateur + $"{nom}_{heure:yyyyMMdd-HHmmss-fff}_{type}.{(type == Complete ? "bak" : "trn")}";
        try
        {
            await ExecuterAsync(cn, $"BACKUP {(type == Complete ? "DATABASE" : "LOG")} {Q(nom)} TO DISK = @f WITH CHECKSUM, COMPRESSION, INIT;", ct, ("@f", fichier));
        }
        catch (SqlException e) when (e.Errors.Cast<SqlError>().Any(x => x.Number == 4214))
        {
            throw new InvalidOperationException($"{nom} n'a pas encore de sauvegarde complete : la faire d'abord (--type complete).", e);
        }
        await ExecuterAsync(cn, "RESTORE VERIFYONLY FROM DISK = @f WITH CHECKSUM;", ct, ("@f", fichier));
        var mo = Convert.ToDouble(await ScalaireAsync(cn, "SELECT TOP (1) ISNULL(compressed_backup_size, backup_size) / 1048576.0 FROM msdb.dbo.backupset WHERE database_name = DB_NAME() ORDER BY backup_set_id DESC;", ct), CultureInfo.InvariantCulture);
        return new Sauvegarde(nom, type, fichier, mo, utilise, taille, DateTime.UtcNow - debut);
    }

    /// <summary>Restaure la base telle qu'elle etait a <paramref name="heure"/> (horloge de l'instance) sous le nom <paramref name="vers"/>, puis la controle.</summary>
    public static async Task<Restauration> RestaurerAsync(string connexion, DateTime heure, string vers, CancellationToken ct = default)
    {
        var debut = DateTime.UtcNow;
        var nom = new SqlConnectionStringBuilder(connexion).InitialCatalog;
        await using var master = await OuvrirAsync(connexion, "master", ct);
        if (await ScalaireAsync(master, "SELECT DB_ID(@n);", ct, ("@n", vers)) is not null)
            throw new InvalidOperationException($"{vers} existe deja : une restauration ne s'ecrit pas par-dessus une base.");
        var fichiers = await ChoisirAsync(master, nom, heure, ct);

        var dossiers = ((string)(await ScalaireAsync(master, "SELECT CONVERT(nvarchar(260), SERVERPROPERTY('InstanceDefaultDataPath'));", ct))!,
                        (string)(await ScalaireAsync(master, "SELECT CONVERT(nvarchar(260), SERVERPROPERTY('InstanceDefaultLogPath'));", ct))!);
        var deplacements = new List<string>();
        await using (var cmd = Commande(master, "RESTORE FILELISTONLY FROM DISK = @f;", ("@f", fichiers[0])))
        await using (var r = await cmd.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct))
            {
                var journal = r.GetString(r.GetOrdinal("Type")) == "L";
                deplacements.Add($"MOVE {N(r.GetString(r.GetOrdinal("LogicalName")))} TO {N((journal ? dossiers.Item2 : dossiers.Item1) + vers + "_" + deplacements.Count + (journal ? ".ldf" : ".mdf"))}");
            }
        try
        {
            await ExecuterAsync(master, $"RESTORE DATABASE {Q(vers)} FROM DISK = @f WITH {string.Join(", ", deplacements)}, CHECKSUM, NORECOVERY;", ct, ("@f", fichiers[0]));
            foreach (var f in fichiers.Skip(1))
                await ExecuterAsync(master, $"RESTORE LOG {Q(vers)} FROM DISK = @f WITH CHECKSUM, NORECOVERY, STOPAT = {N(heure.ToString("yyyy-MM-ddTHH:mm:ss.fff", CultureInfo.InvariantCulture))};", ct, ("@f", f));
            await ExecuterAsync(master, $"RESTORE DATABASE {Q(vers)} WITH RECOVERY;", ct);
        }
        catch
        {
            // La base que CET appel a commencee, jamais servie : on ne laisse pas une base a moitie restauree.
            await ExecuterAsync(master, $"IF DB_ID({N(vers)}) IS NOT NULL DROP DATABASE {Q(vers)};", CancellationToken.None);
            throw;
        }
        await using var cn = await OuvrirAsync(connexion, vers, ct);
        var (maillons, compteurs, problemes) = await ControlerAsync(cn, ct);
        return new Restauration(nom, vers, heure, fichiers, maillons, compteurs, problemes, DateTime.UtcNow - debut);
    }

    /// <summary>La derniere complete finie avant l'heure, puis les journaux qui la suivent, jusqu'a celui qui porte l'heure (historique msdb de l'instance).</summary>
    private static async Task<IReadOnlyList<string>> ChoisirAsync(SqlConnection master, string nom, DateTime heure, CancellationToken ct)
    {
        var sauvegardes = new List<(string Type, DateTime Fin, decimal Premier, decimal Dernier, string Fichier)>();
        await using (var cmd = Commande(master, """
            SELECT s.type, s.backup_finish_date, s.first_lsn, s.last_lsn, m.physical_device_name
            FROM msdb.dbo.backupset s JOIN msdb.dbo.backupmediafamily m ON m.media_set_id = s.media_set_id
            WHERE s.database_name = @b AND s.type IN ('D', 'L') ORDER BY s.backup_set_id;
            """, ("@b", nom)))
        await using (var r = await cmd.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct)) sauvegardes.Add((r.GetString(0), r.GetDateTime(1), r.GetDecimal(2), r.GetDecimal(3), r.GetString(4)));
        // backup_finish_date est a la seconde : une complete finie dans la seconde voulue pourrait finir apres l'heure.
        var complete = sauvegardes.LastOrDefault(s => s.Type == "D" && s.Fin < heure.AddSeconds(-1));
        if (complete.Fichier is null)
            throw new InvalidOperationException($"{nom} : aucune sauvegarde complete finie avant le {heure:dd/MM/yyyy HH:mm:ss} sur cette instance.");
        var fichiers = new List<string> { complete.Fichier };
        var fin = complete.Dernier;
        foreach (var j in sauvegardes.Where(s => s.Type == "L" && s.Dernier > complete.Dernier).OrderBy(s => s.Dernier))
        {
            if (j.Premier > fin) throw new InvalidOperationException($"{nom} : la suite des journaux est coupee avant {j.Fichier} ({j.Fin:dd/MM/yyyy HH:mm:ss}) : un autre outil a sauvegarde le journal, ou un fichier manque.");
            fichiers.Add(j.Fichier);
            fin = j.Dernier;
            if (j.Fin > heure) return fichiers;
        }
        throw new InvalidOperationException($"{nom} : aucun journal sauvegarde ne va jusqu'au {heure:dd/MM/yyyy HH:mm:ss}. Sauvegarder d'abord le journal en cours (--type journal), puis relancer.");
    }

    /// <summary>Les chaines signees et les compteurs legaux d'une base V3, sans rien y ecrire et sans la cle privee.</summary>
    public static async Task<(int Maillons, int Compteurs, IReadOnlyList<string> Problemes)> ControlerAsync(SqlConnection cn, CancellationToken ct = default)
    {
        var problemes = new List<string>();
        var maillons = 0;
        if (await ScalaireAsync(cn, "SELECT COUNT(*) FROM soc.Certification;", ct) is > 0)
        {
            var (bilans, archives) = await ControleIntegrite.VerifierAsync(cn, ct);
            maillons = (int)bilans.Sum(b => (long)b.Maillons);
            problemes.AddRange(bilans.SelectMany(b => b.Defauts.Concat(b.Ruptures).Select(d => $"chaine {b.Libelle} : {d}")));
            problemes.AddRange(archives.Select(a => $"archive fiscale : {a}"));
        }
        // Chaque numero donne est au journal des numeros, ecrit dans la meme transaction : le compteur ne peut pas etre en arriere de lui.
        problemes.AddRange((await ListeAsync(cn, """
            SELECT CONCAT('compteur ', c.Type, ' ', c.Annee, CASE WHEN c.Jour > 0 THEN CONCAT(' jour ', c.Jour) END, ' a ', ISNULL(CONVERT(varchar(12), c.Chrono), 'rien'), ', son journal a donne ', j.Plus)
            FROM num.Compteur c JOIN (SELECT Serie, Annee, Jour, MAX(Chrono) AS Plus FROM num.Journal WHERE Evenement = 'attribution' AND Code = 0 GROUP BY Serie, Annee, Jour) j
              ON j.Serie = c.Type AND j.Annee = c.Annee AND j.Jour = c.Jour
            WHERE ISNULL(c.Chrono, -1) < j.Plus ORDER BY c.Type, c.Annee;
            """, ct)));
        return (maillons, (int)(await ScalaireAsync(cn, "SELECT COUNT(*) FROM num.Compteur;", ct))!, problemes);
    }

    /// <summary>Met la base restauree a la place de la base en service : l'ancienne garde tout, sous <c>&lt;nom&gt;_avant_&lt;date&gt;</c>. Rend ce nom.</summary>
    public static async Task<string> RemplacerAsync(string connexion, string restauree, CancellationToken ct = default)
    {
        var nom = new SqlConnectionStringBuilder(connexion).InitialCatalog;
        await using var master = await OuvrirAsync(connexion, "master", ct);
        if (await ScalaireAsync(master, "SELECT DB_ID(@n);", ct, ("@n", restauree)) is null) throw new InvalidOperationException($"{restauree} n'existe pas sur cette instance.");
        var avant = $"{nom}_avant_{DateTime.Now:yyyyMMddHHmmss}";
        SqlConnection.ClearAllPools();
        // En un lot : le serveur, qui se reconnecte tout seul, ne trouve pas de moment pour reprendre la place entre deux ordres.
        await ExecuterAsync(master, $"ALTER DATABASE {Q(nom)} SET SINGLE_USER WITH ROLLBACK IMMEDIATE; ALTER DATABASE {Q(nom)} MODIFY NAME = {Q(avant)}; ALTER DATABASE {Q(avant)} SET MULTI_USER;", ct);
        try { await ExecuterAsync(master, $"ALTER DATABASE {Q(restauree)} SET SINGLE_USER WITH ROLLBACK IMMEDIATE; ALTER DATABASE {Q(restauree)} MODIFY NAME = {Q(nom)}; ALTER DATABASE {Q(nom)} SET MULTI_USER;", ct); }
        catch
        {
            await ExecuterAsync(master, $"IF DB_ID({N(nom)}) IS NULL ALTER DATABASE {Q(avant)} MODIFY NAME = {Q(nom)};", CancellationToken.None);
            throw;
        }
        await ExecuterAsync(master, $"ALTER DATABASE {Q(nom)} SET READ_COMMITTED_SNAPSHOT ON WITH ROLLBACK IMMEDIATE;", ct);
        return avant;
    }
}
