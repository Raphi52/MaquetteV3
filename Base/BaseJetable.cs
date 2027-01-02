using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;

namespace RigV3.Base;

// ============================================================
// LA BASE JETABLE D'UN BANC (lot 1 du plan de reconstruction, 2026-11-20).
//
//   await using var b = await BaseJetable.CreerAsync("SocleIdentiteCheck");
//   await Migrateur.AppliquerAsync(b.Connexion, dossierMigrations);
//   ... le banc travaille sur b.Connexion ...
//   // fin du bloc : la base est supprimee
//
// Chaque banc a SA base, nommee par lui et par l'instant : plusieurs lots qui
// lancent leurs bancs en meme temps sur le meme serveur ne se voient pas.
//
// GARDE-FOU. Les bancs ecrivent : ils ne visent que le serveur LOCAL
// (docker-compose.yml du depot, ou un SQL Server installe sur ce poste).
// Toute autre adresse -- SQL-DEV, SQL-PROD, un serveur de greffe -- est
// refusee AVANT la connexion. Ce n'est pas une politesse : la regle commune
// du plan est « jamais d'ecriture sur SQL-DEV ni SQL-PROD », et c'est ce code
// qui la tient, pas la memoire de chaque lot.
//
// LES RESTES. Un banc coupe avant sa fin de bloc (session d'agent fermee,
// Ctrl+C, plantage) laisse sa base : 149 bases (13 Go), 15 instantanes et
// 4 copies de repetition faites depuis un banc, comptes le 2026-12-10 sur un
// poste, du 24/11 au 09/12. Chaque creation supprime donc d'abord les restes
// de plus de 24 h (AgeDesRestes), reconnus a leur NOM -- celui que pose
// CreerAsync, ou la copie qu'en fait Outils/Repetition -- et seulement sans
// connexion ouverte. Banc de controle : tests/BaseJetableCheck.
// ============================================================

public sealed class BaseJetable : IAsyncDisposable
{
    /// <summary>Variable d'environnement : chaine de connexion au serveur des bancs
    /// (sans base). Absente : <see cref="ServeurDeveloppement"/>.</summary>
    public const string VariableServeur = "RIGV3_SQL";

    /// <summary>Le SQL Server de docker-compose.yml avec ses valeurs par defaut
    /// (port 14330, mot de passe RIGV3_SQL_MDP par defaut) : les deux fichiers
    /// se changent ensemble.</summary>
    public const string ServeurDeveloppement =
        "Server=127.0.0.1,14330;User ID=sa;Password=RigV3_dev_2026!;Encrypt=True;TrustServerCertificate=True";

    /// <summary>Collation des bases V3 : celle de RIG_DEV (lue le 2026-11-20 sur SQL-DEV\DEV),
    /// pour que la recopie V2 &lt;-&gt; V3 compare les textes comme la V2.</summary>
    public const string Collation = "SQL_Latin1_General_CP1_CI_AS";

    /// <summary>Prefixe de toutes les bases jetables : on les reconnait d'un coup d'oeil.</summary>
    public const string Prefixe = "rigv3_banc_";

    /// <summary>Age au-dela duquel une base jetable encore la est un reste : aucun banc ne tourne si longtemps.</summary>
    public static readonly TimeSpan AgeDesRestes = TimeSpan.FromHours(24);

    /// <summary>Le nom d'une base jetable (<see cref="CreerAsync"/>) ou d'une copie de repetition faite depuis
    /// elle (Outils/Repetition : « rigv3_rep_ » + le nom sans ses « _ », coupe a 40, + « _[v3_]instant »).
    /// Le groupe « t » est l'instant de creation, en heure universelle dans les deux cas.</summary>
    private static readonly Regex NomDeReste = new(
        @"^(?:rigv3_banc_[A-Za-z0-9]{0,40}_(?<t>\d{8}_\d{6})_[0-9a-f]{8}|rigv3_rep_rigv3banc[A-Za-z0-9]{0,31}_(?:v3_)?(?<t>\d{8}_\d{6}))$",
        RegexOptions.CultureInvariant);

    /// <summary>La sauvegarde d'une base jetable : son nom, puis ce que l'outil y ajoute (« _avant_complement », « _0 »...).</summary>
    private static readonly Regex NomDeSauvegarde = new(@"^rigv3_banc_[A-Za-z0-9]{0,40}_(?<t>\d{8}_\d{6})_[0-9a-f]{8}\w*\.bak$", RegexOptions.CultureInvariant);

    /// <summary>Nom de la base creee.</summary>
    public string Nom { get; }

    /// <summary>Chaine de connexion A CETTE BASE.</summary>
    public string Connexion { get; }

    private readonly string Serveur;
    private bool Supprimee;

    private BaseJetable(string serveur, string nom)
    {
        Serveur = serveur;
        Nom = nom;
        Connexion = new SqlConnectionStringBuilder(serveur) { InitialCatalog = nom }.ConnectionString;
    }

    /// <summary>La chaine du serveur des bancs : <see cref="VariableServeur"/>, sinon
    /// <see cref="ServeurDeveloppement"/> ; refusee si elle ne vise pas ce poste.</summary>
    public static string ServeurDesBancs()
    {
        var serveur = Environment.GetEnvironmentVariable(VariableServeur);
        if (string.IsNullOrWhiteSpace(serveur)) serveur = ServeurDeveloppement;
        ExigerServeurLocal(serveur);
        return serveur;
    }

    /// <summary>Cree une base vide et neuve pour le banc <paramref name="banc"/>.</summary>
    public static async Task<BaseJetable> CreerAsync(string banc, CancellationToken ct = default)
    {
        var serveur = ServeurDesBancs();
        // Lettres et chiffres seulement : le nom entre tel quel entre crochets dans le SQL.
        var propre = new string([.. banc.Where(char.IsAsciiLetterOrDigit).Take(40)]);
        var nom = $"{Prefixe}{propre}_{DateTime.UtcNow:yyyyMMdd_HHmmss}_{Guid.NewGuid().ToString("N")[..8]}";
        await using (var cn = await OuvrirMaster(serveur, ct))
        {
            await SupprimerRestesAsync(cn, ct);
            await SupprimerSauvegardesAsync(cn, Prefixe, anciennes: true, ct);
            // Validation groupee : une base jetable n'a rien a retrouver apres une coupure. Sans elle, chaque ALTER et chaque INSERT d'un jeu d'essai
            // attend le disque : 598 attentes par seconde sur le serveur partage le 01/01/2027, 60 a 120 avec. Une base livree ne passe jamais ici.
            // L'historique des requetes (QUERY_STORE, allume d'office par SQL Server 2022) ne sert pas a une base d'une heure et prend la memoire que les
            // requetes attendent : sept en file le 01/01/2027, avec 54 bases qui le tenaient.
            // Une restauration par-dessus reprend le reglage de la sauvegarde : elle le repose elle-meme (Outils/Temoins/Sauvegardes.cs, bancs).
            await using var cmd = new SqlCommand($"CREATE DATABASE [{nom}] COLLATE {Collation}; ALTER DATABASE [{nom}] SET DELAYED_DURABILITY = FORCED; ALTER DATABASE [{nom}] SET QUERY_STORE = OFF;", cn) { CommandTimeout = 0 };   // comme la suppression : sur le serveur partage charge, plus de 30 s (24/12/2026, trois bancs coupes)
            await cmd.ExecuteNonQueryAsync(ct);
        }
        return new BaseJetable(serveur, nom);
    }

    /// <summary>Supprime les restes de bancs coupes : bases nommees comme <see cref="NomDeReste"/>, creees il y a
    /// plus de <see cref="AgeDesRestes"/>, sans connexion ouverte -- avec leurs instantanes.</summary>
    private static async Task SupprimerRestesAsync(SqlConnection master, CancellationToken ct)
    {
        var candidats = new List<string>();
        await using (var cmd = new SqlCommand("""
            SELECT d.name FROM sys.databases d
            WHERE d.source_database_id IS NULL
              AND (d.name LIKE N'rigv3[_]banc[_]%' OR d.name LIKE N'rigv3[_]rep[_]rigv3banc%')
              AND NOT EXISTS (SELECT 1 FROM sys.dm_exec_sessions s WHERE s.database_id = d.database_id);
            """, master) { CommandTimeout = 0 })   // la liste attend une base en cours de creation ou de suppression : plus de 30 s le 31/12/2026, deux bancs coupes
        await using (var r = await cmd.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct)) candidats.Add(r.GetString(0));

        var limite = DateTime.UtcNow - AgeDesRestes;
        foreach (var nom in candidats)
        {
            if (!EstAncien(NomDeReste.Match(nom), limite)) continue;
            // Un autre banc qui demarre en meme temps peut supprimer le meme reste : l'echec d'un reste ne doit pas
            // empecher CE banc de creer sa base. Il est dit sur la sortie d'erreur, et repris a la creation suivante.
            try { await SupprimerAvecInstantanesAsync(master, nom, ct); }
            catch (SqlException e) { Console.Error.WriteLine($"BaseJetable : reste {nom} non supprime ({e.Message})"); }
        }
    }

    /// <summary>Le nom reconnu porte-t-il un instant de creation d'avant <paramref name="limite"/> ?</summary>
    private static bool EstAncien(Match m, DateTime limite)
        => m.Success && DateTime.TryParseExact(m.Groups["t"].Value, "yyyyMMdd_HHmmss", CultureInfo.InvariantCulture,
               DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var creee) && creee < limite;

    /// <summary>
    /// Supprime les sauvegardes de bases jetables dont le nom commence par <paramref name="debut"/>, dans le dossier de sauvegarde du serveur ;
    /// <paramref name="anciennes"/> : seulement celles de plus de <see cref="AgeDesRestes"/>. Une sauvegarde recente dont la base n'est pas la
    /// peut etre en cours de restauration (tests/EditionsCheck/Production.cs) : elle reste. Un echec est dit, il n'arrete pas le banc.
    /// </summary>
    // fix-ok: mesure le 2026-12-23 : 54 sauvegardes de bancs (26 Go) du 21/11 au 23/12 sur le serveur partage. Le menage reprenait les bases
    // et leurs instantanes, jamais leurs .bak (1 Go par base completee, Outils/Repetition/CompleterCopie.cs) ; C: est tombe a 452 Mo.
    private static async Task SupprimerSauvegardesAsync(SqlConnection master, string debut, bool anciennes, CancellationToken ct)
    {
        var limite = DateTime.UtcNow - AgeDesRestes;
        try
        {
            var fichiers = new List<string>();
            await using (var cmd = new SqlCommand("""
                SELECT file_or_directory_name, full_filesystem_path
                FROM sys.dm_os_enumerate_filesystem(CONVERT(nvarchar(400), SERVERPROPERTY('InstanceDefaultBackupPath')), @motif);
                """, master))
            {
                cmd.Parameters.AddWithValue("@motif", debut + "*.bak");
                await using var r = await cmd.ExecuteReaderAsync(ct);
                while (await r.ReadAsync(ct))
                {
                    var m = NomDeSauvegarde.Match(r.GetString(0));
                    if (anciennes ? EstAncien(m, limite) : m.Success) fichiers.Add(r.GetString(1));
                }
            }
            foreach (var fichier in fichiers)
            {
                await using var cmd = new SqlCommand("EXEC sys.xp_delete_files @f;", master);
                cmd.Parameters.AddWithValue("@f", fichier);
                await cmd.ExecuteNonQueryAsync(ct);
            }
        }
        catch (SqlException e) { Console.Error.WriteLine($"BaseJetable : sauvegardes {debut}* non supprimees ({e.Message})"); }
    }

    /// <summary>Supprime la base <paramref name="nom"/> et ses instantanes (une base qui en porte ne se supprime pas),
    /// connexions ouvertes comprises. Rien si elle n'existe plus.</summary>
    public static async Task SupprimerAvecInstantanesAsync(SqlConnection master, string nom, CancellationToken ct = default)
    {
        await using var cmd = new SqlCommand("""
            DECLARE @s nvarchar(max) = N'';
            SELECT @s += N'DROP DATABASE ' + QUOTENAME(name) + N'; ' FROM sys.databases WHERE source_database_id = DB_ID(@n);
            EXEC (@s);
            SET DEADLOCK_PRIORITY HIGH;   -- entre la suppression et une connexion qui s'ouvre, c'est la connexion qui cede
            DECLARE @essai int = 0, @intrus nvarchar(max);
            WHILE DB_ID(@n) IS NOT NULL
            BEGIN
                BEGIN TRY
                    -- Depuis la base : la seule place permise est la notre jusqu'a la suppression. Prise depuis master, un serveur de banc qui se
                    -- reconnecte la prenait avant le DROP, et un banc de 24 minutes finissait rouge sur son menage (01/01/2027).
                    SET @s = CASE WHEN DATABASEPROPERTYEX(@n, 'Status') = 'ONLINE' THEN N'USE ' + QUOTENAME(@n) + N'; ALTER DATABASE ' + QUOTENAME(@n) + N' SET SINGLE_USER WITH ROLLBACK IMMEDIATE; USE master; ' ELSE N'' END
                           + N'DROP DATABASE ' + QUOTENAME(@n) + N';';
                    EXEC (@s);
                END TRY
                BEGIN CATCH
                    -- 3702, 5064, 5069, 924, 1205 : une connexion s'est glissee entre les deux gestes, ou s'ouvrait au meme instant. Elle est coupee et on recommence ; toute autre erreur remonte.
                    SET @essai += 1;
                    IF @essai >= 20 OR ERROR_NUMBER() NOT IN (3702, 5064, 5069, 924, 1205) THROW;
                    SET @intrus = N'';
                    SELECT @intrus += N'KILL ' + CONVERT(nvarchar(9), session_id) + N'; ' FROM sys.dm_exec_sessions WHERE database_id = DB_ID(@n) AND session_id <> @@SPID AND is_user_process = 1;
                    BEGIN TRY EXEC (@intrus); END TRY BEGIN CATCH END CATCH;   -- deja partie
                END CATCH
            END
            SET DEADLOCK_PRIORITY NORMAL;
            """, master) { CommandTimeout = 0 };   // une base de quelques Go, sur un disque charge, met plus de 30 s a s'effacer
        cmd.Parameters.AddWithValue("@n", nom);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    /// <summary>La base existe-t-elle sur le serveur des bancs ? (controle des bancs)</summary>
    public static async Task<bool> ExisteAsync(string nom, CancellationToken ct = default)
    {
        await using var cn = await OuvrirMaster(ServeurDesBancs(), ct);
        await using var cmd = new SqlCommand("SELECT COUNT(*) FROM sys.databases WHERE name = @n;", cn) { CommandTimeout = 0 };   // comme la liste des restes : attend une base en cours de creation
        cmd.Parameters.AddWithValue("@n", nom);
        return (int)(await cmd.ExecuteScalarAsync(ct))! == 1;
    }

    /// <summary>Supprime la base, ses instantanes et ses sauvegardes, connexions ouvertes comprises.</summary>
    public async ValueTask DisposeAsync()
    {
        if (Supprimee) return;
        Supprimee = true;
        // Les connexions du pool tiennent la base ouverte : on les lache d'abord.
        using (var cn = new SqlConnection(Connexion)) SqlConnection.ClearPool(cn);
        await using var master = await OuvrirMaster(Serveur, CancellationToken.None);
        await SupprimerAvecInstantanesAsync(master, Nom);
        await SupprimerSauvegardesAsync(master, Nom, anciennes: false, CancellationToken.None);
    }

    /// <summary>
    /// La chaine vise-t-elle CE poste ? localhost, 127.0.0.1, ::1, « . », (local),
    /// (localdb) ou le nom de la machine -- avec ou sans port ni instance.
    /// </summary>
    public static bool EstServeurLocal(string chaine)
    {
        string source;
        try { source = new SqlConnectionStringBuilder(chaine).DataSource; }
        catch (ArgumentException) { return false; }
        var hote = source.Trim();
        foreach (var protocole in new[] { "tcp:", "np:", "lpc:" })
            if (hote.StartsWith(protocole, StringComparison.OrdinalIgnoreCase)) hote = hote[protocole.Length..];
        if (hote.StartsWith("(localdb)", StringComparison.OrdinalIgnoreCase)) return true;
        var coupe = hote.IndexOfAny([',', '\\']);
        if (coupe >= 0) hote = hote[..coupe];
        hote = hote.Trim();
        return hote.Length > 0 && (
            hote == "." || System.Net.IPAddress.TryParse(hote, out var ip) && System.Net.IPAddress.IsLoopback(ip) ||   // 127.0.0.1, 127.1, ::1... : le poste lui-meme
            hote.Equals("localhost", StringComparison.OrdinalIgnoreCase) ||
            hote.Equals("(local)", StringComparison.OrdinalIgnoreCase) ||
            hote.Equals(Environment.MachineName, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Leve si <paramref name="chaine"/> ne vise pas ce poste (voir <see cref="EstServeurLocal"/>).</summary>
    public static void ExigerServeurLocal(string chaine)
    {
        if (EstServeurLocal(chaine)) return;
        string source;
        try { source = new SqlConnectionStringBuilder(chaine).DataSource; }
        catch (ArgumentException) { source = "(chaine illisible)"; }
        throw new InvalidOperationException(
            $"Serveur refuse : « {source} ». Un banc ou l'outil ne creent une base que sur le serveur LOCAL " +
            "(docker compose up -d, a la racine du depot) ; jamais sur SQL-DEV, SQL-PROD ni un serveur de greffe.");
    }

    /// <summary>
    /// Ouvre master. « docker compose up -d » rend la main avant que SQL Server
    /// accepte les connexions (une vingtaine de secondes au premier demarrage) :
    /// on l'attend jusqu'a 90 s, puis on dit quoi faire.
    /// </summary>
    private static async Task<SqlConnection> OuvrirMaster(string serveur, CancellationToken ct)
    {
        var chaine = new SqlConnectionStringBuilder(serveur) { InitialCatalog = "master", ConnectTimeout = 5 }.ConnectionString;
        var limite = DateTime.UtcNow.AddSeconds(90);
        while (true)
        {
            var cn = new SqlConnection(chaine);
            try
            {
                await cn.OpenAsync(ct);
                return cn;
            }
            catch (SqlException e)
            {
                await cn.DisposeAsync();
                if (DateTime.UtcNow >= limite)
                    throw new InvalidOperationException(
                        $"SQL Server des bancs injoignable ({new SqlConnectionStringBuilder(serveur).DataSource}) depuis 90 s : " +
                        $"lancer « docker compose up -d » a la racine du depot (ou poser {VariableServeur}). Derniere erreur : {e.Message}", e);
                await Task.Delay(2000, ct);
            }
        }
    }
}
