using Microsoft.Data.SqlClient;
using RigV3.Base;

// Banc des RESTES de bases jetables (Base/BaseJetable.cs, 2026-12-10).
//
// Constat mesure le 2026-12-10 sur le SQL Server Docker d'un poste : 149 bases rigv3_banc_* (13 Go), 15 instantanes et
// 4 copies de repetition faites depuis un banc, du 24/11 au 09/12. Un banc supprime sa base en fin de bloc (DisposeAsync) ;
// coupe avant (session d'agent fermee, Ctrl+C, plantage), il la laisse, et rien ne la reprenait. Une base qui porte un
// instantane ne se supprimait pas non plus en fin de bloc.
//
// Ce banc pose des leurres sur le serveur local, puis exige :
//  1. la creation d'une base jetable supprime les restes de plus de 24 h (base de banc, son instantane, copie de
//     repetition faite depuis un banc), d'apres l'instant que porte leur nom ;
//  2. elle ne touche ni un reste recent, ni un reste encore connecte, ni une copie de repetition de RIG_DEV ;
//  3. la fin de bloc supprime aussi une base qui porte un instantane ;
//  4. les SAUVEGARDES (.bak) d'une base de banc partent avec elle, et celles de plus de 24 h dont la base n'est plus la partent a la creation
//     suivante ; ni celle d'un banc recent, ni celle des donnees de dev. Mesure le 2026-12-23 : 54 fichiers de bancs (26 Go) du 21/11 au
//     23/12 sur le serveur partage, qu'aucun menage ne reprenait, et le disque C: du poste a 452 Mo.
//  6. la base d'un banc MORT part sans attendre 24 h ; celle d'un banc vivant, meme sans connexion, reste ; une copie qui en porte la marque aussi ;
//  7. une base de banc prise d'une sauvegarde deja migree (ModeleDeBanc.cs) est la meme que si ses migrations avaient ete jouees.
//  8. une copie en masse rangee (CopieRangee.cs) copie les memes lignes, sans reserver la memoire d'un tri ;
//  5. la fin de bloc aboutit meme quand un serveur de banc se reconnecte pendant la suppression.
// Il lui faut « docker compose up -d ».

const string Dossier = "CONVERT(nvarchar(400), SERVERPROPERTY('InstanceDefaultBackupPath'))";
var echecs = new List<string>();
void Exiger(bool ok, string quoi)
{
    Console.WriteLine((ok ? "OK   " : "ECHEC") + " : " + quoi);
    if (!ok) echecs.Add(quoi);
}

var serveur = BaseJetable.ServeurDesBancs();
// Sans delai : creer une base ou lire la liste des bases attend celles que les autres bancs creent, plus de 30 s serveur charge (banc coupe, 01/01/2027).
var master = new SqlConnectionStringBuilder(serveur) { InitialCatalog = "master", CommandTimeout = 0 }.ConnectionString;
var hasard = () => Guid.NewGuid().ToString("N")[..8];
string Instant(TimeSpan age) => (DateTime.UtcNow - age).ToString("yyyyMMdd_HHmmss");

var ancien = $"{BaseJetable.Prefixe}LeurreAncien_{Instant(TimeSpan.FromDays(3))}_{hasard()}";
var instantane = $"{ancien}_rigv3cmp_leurre";
var recent = $"{BaseJetable.Prefixe}LeurreRecent_{Instant(TimeSpan.FromHours(1))}_{hasard()}";
var connecte = $"{BaseJetable.Prefixe}LeurreConnecte_{Instant(TimeSpan.FromDays(3))}_{hasard()}";
var repDeBanc = $"rigv3_rep_rigv3bancLeurre{hasard()}_v3_{Instant(TimeSpan.FromDays(3))}";
var repDeDev = $"rigv3_rep_LeurreRIGDEV{hasard()}_{Instant(TimeSpan.FromDays(3))}";
string[] leurres = [ancien, recent, connecte, repDeBanc, repDeDev];

// Les sauvegardes d'une base (Outils/Repetition/CompleterCopie.cs, les bancs qui en prennent une) : le nom de la base, puis un suffixe.
var bakAncien = $"{BaseJetable.Prefixe}LeurreBak_{Instant(TimeSpan.FromDays(3))}_{hasard()}_avant_complement.bak";
var bakRecent = $"{BaseJetable.Prefixe}LeurreBak_{Instant(TimeSpan.FromHours(1))}_{hasard()}.bak";
var bakDeDev = $"rigv3_rep_LeurreBak{hasard()}_{Instant(TimeSpan.FromDays(3))}_avant_complement.bak";
string? bakCree = null;

string? nomCree = null;
var tenus = new Dictionary<string, SqlConnection>();
try
{
    foreach (var nom in leurres) await Poser(nom);
    await CreerInstantane(ancien, instantane);
    Exiger(await BaseJetable.ExisteAsync(ancien) && await BaseJetable.ExisteAsync(instantane), $"leurres poses : {string.Join(", ", leurres)} et l'instantane {instantane}");

    foreach (var f in new[] { bakAncien, bakRecent, bakDeDev }) await Sauvegarder("model", f);
    // L'ancienne n'est pas relue : BACKUP a rendu la main sans erreur, et un autre banc a le droit de l'effacer aussitot.
    Exiger(await SauvegardeLa(bakRecent) && await SauvegardeLa(bakDeDev), "sauvegardes leurres posees");

    // Seul le leurre « connecte » garde sa connexion pendant la creation : quelqu'un s'en sert encore. Les autres sortent de leur base, ce que le serveur
    // confirme ; une fermeture, il la traite apres coup, et le leurre paraitrait encore occupe.
    foreach (var nom in leurres.Where(n => n != connecte)) await tenus[nom].ChangeDatabaseAsync("master");
    await using (var b = await BaseJetable.CreerAsync("BaseJetableCheck"))
    {
        nomCree = b.Nom;
        await using (var reglage = new SqlConnection(master))
        {
            await reglage.OpenAsync();
            await using var lire = new SqlCommand("SELECT CONCAT(delayed_durability_desc, ' ', is_query_store_on) FROM sys.databases WHERE name = @n;", reglage);
            lire.Parameters.AddWithValue("@n", nomCree);
            Exiger((string?)await lire.ExecuteScalarAsync() == "FORCED 0", "la base jetable n'attend pas le disque a chaque validation (DELAYED_DURABILITY = FORCED), et ne garde pas l'historique de ses requetes");
        }
        Exiger(!await BaseJetable.ExisteAsync(ancien) && !await BaseJetable.ExisteAsync(instantane),
            "1. une base de banc de 3 jours et son instantane sont supprimes a la creation suivante");
        Exiger(!await BaseJetable.ExisteAsync(repDeBanc), "1. une copie de repetition faite depuis un banc, de 3 jours, est supprimee");
        Exiger(await BaseJetable.ExisteAsync(recent), "2. une base de banc d'une heure reste (un banc peut tourner en ce moment)");
        Exiger(await BaseJetable.ExisteAsync(connecte), "2. une base de banc de 3 jours encore connectee reste");
        Exiger(await BaseJetable.ExisteAsync(repDeDev), "2. une copie de repetition qui ne vient pas d'un banc (donnees de dev) reste");

        Exiger(!await SauvegardeLa(bakAncien), "4. la sauvegarde d'une base de banc de 3 jours, sans sa base, est supprimee a la creation suivante");
        Exiger(await SauvegardeLa(bakRecent), "4. la sauvegarde d'un banc d'une heure reste (il la restaure peut-etre en ce moment)");
        Exiger(await SauvegardeLa(bakDeDev), "4. la sauvegarde des donnees de dev reste");
        await Sauvegarder(b.Nom, bakCree = $"{b.Nom}_avant_complement.bak");
        Exiger(await SauvegardeLa(bakCree), "sauvegarde de la base jetable posee");

        await CreerInstantane(b.Nom, $"{b.Nom}_livraison_leurre");
    }
    Exiger(!await BaseJetable.ExisteAsync(nomCree) && !await BaseJetable.ExisteAsync($"{nomCree}_livraison_leurre"),
        "3. la fin de bloc supprime la base jetable meme quand elle porte un instantane, et l'instantane avec");
    Exiger(!await SauvegardeLa(bakCree!), "4. la fin de bloc supprime la sauvegarde de la base jetable avec elle");
    Exiger(await SauvegardeLa(bakRecent), "4. et ne touche pas celle d'une autre base");

    // 6. Trois bases d'il y a une heure : un banc mort (marque, sans verrou), un banc vivant (marque et verrou), une copie (marque d'une autre base).
    string[] trio = [.. new[] { "Mort", "Vivant", "Copie" }.Select(q => $"{BaseJetable.Prefixe}Leurre{q}_{Instant(TimeSpan.FromHours(1))}_{hasard()}")];
    leurres = [.. leurres, .. trio];
    await using (var vivant = new SqlConnection(new SqlConnectionStringBuilder(master) { Pooling = false }.ConnectionString))
    {
        await vivant.OpenAsync();
        await using (var verrou = new SqlCommand($"EXEC sp_getapplock @Resource = N'{trio[1]}', @LockMode = N'Exclusive', @LockOwner = N'Session';", vivant)) await verrou.ExecuteNonQueryAsync();
        foreach (var nom in trio)
            await Executer($"CREATE DATABASE [{nom}] COLLATE {BaseJetable.Collation}; EXEC [{nom}].sys.sp_addextendedproperty N'{BaseJetable.Marque}', N'{(nom == trio[2] ? trio[0] : nom)}';");
        await using var suivant = await BaseJetable.CreerAsync("BaseJetableCheck");
        Exiger(!await BaseJetable.ExisteAsync(trio[0]), "6. la base d'une heure dont le banc est mort est supprimee a la creation suivante");
        Exiger(await BaseJetable.ExisteAsync(trio[1]), "6. celle d'un banc vivant reste, meme sans connexion ouverte");
        Exiger(await BaseJetable.ExisteAsync(trio[2]), "6. une copie qui porte la marque d'une autre base reste");
    }

    // 7. Deux bases migrees par le meme appel : la seconde sort d'une sauvegarde. Meme schema, memes lignes, meme journal, ses propres noms de fichiers.
    var migrations = Path.Combine(Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../")), "Base", "migrations");
    await using (var premiere = await BaseJetable.CreerAsync("ModeleUn"))
    await using (var seconde = await BaseJetable.CreerAsync("ModeleDeux"))
    await using (var jouee = await BaseJetable.CreerAsync("ModeleJoue"))
    {
        await Migrateur.AppliquerAsync(premiere.Connexion, migrations);
        var chrono = System.Diagnostics.Stopwatch.StartNew();
        var rapport = await Migrateur.AppliquerAsync(seconde.Connexion, migrations);
        var duree = chrono.Elapsed.TotalSeconds;
        // Une table deja la : la base n'est plus vide, ses migrations sont jouees pour de vrai. C'est le temoin.
        await Dans(jouee.Connexion, "CREATE TABLE dbo.Temoin (Id int);");
        chrono.Restart();
        await Migrateur.AppliquerAsync(jouee.Connexion, migrations);
        Console.WriteLine($"      restauree en {duree:F1} s, jouee en {chrono.Elapsed.TotalSeconds:F1} s");
        await Dans(jouee.Connexion, "DROP TABLE dbo.Temoin;");

        Exiger(await Dans(seconde.Connexion, "SELECT COUNT(*) FROM msdb.dbo.restorehistory WHERE destination_database_name = DB_NAME();") == "1"
            && await Dans(jouee.Connexion, "SELECT COUNT(*) FROM msdb.dbo.restorehistory WHERE destination_database_name = DB_NAME();") == "0",
            "7. la base vide est restauree, celle qui portait deja une table joue ses migrations");
        Exiger(rapport.Jouees.SequenceEqual(await Migrateur.JoueesAsync(seconde.Connexion)) && rapport.Jouees.SequenceEqual(await Migrateur.JoueesAsync(jouee.Connexion))
            && rapport.DejaJouees.Count == 0, $"7. le rapport et le journal disent les memes migrations, dans le meme ordre ({rapport.Jouees.Count})");
        foreach (var (quoi, sql) in new[]
        {
            ("colonnes", "SELECT CONCAT(COUNT(*), ' ', CHECKSUM_AGG(CHECKSUM(OBJECT_SCHEMA_NAME(c.object_id), OBJECT_NAME(c.object_id), c.name, c.column_id, TYPE_NAME(c.user_type_id), c.max_length, c.is_nullable, c.is_identity, c.collation_name))) FROM sys.columns c JOIN sys.objects o ON o.object_id = c.object_id WHERE o.is_ms_shipped = 0;"),
            ("objets", "SELECT CONCAT(COUNT(*), ' ', CHECKSUM_AGG(CHECKSUM(SCHEMA_NAME(schema_id), type, CASE WHEN type IN ('U', 'V', 'P', 'FN', 'TF', 'IF', 'TR') THEN name END))) FROM sys.objects WHERE is_ms_shipped = 0;"),
            ("codes", "SELECT CONCAT(COUNT(*), ' ', CHECKSUM_AGG(CHECKSUM(definition))) FROM sys.sql_modules;"),
            ("lignes", "SELECT CONCAT(SUM(p.rows), ' ', CHECKSUM_AGG(CHECKSUM(OBJECT_SCHEMA_NAME(p.object_id), OBJECT_NAME(p.object_id), p.rows))) FROM sys.partitions p JOIN sys.tables t ON t.object_id = p.object_id WHERE p.index_id IN (0, 1);"),
            ("reglages", "SELECT CONCAT_WS(' ', collation_name COLLATE DATABASE_DEFAULT, compatibility_level, recovery_model_desc COLLATE DATABASE_DEFAULT, delayed_durability_desc COLLATE DATABASE_DEFAULT, is_query_store_on, is_read_committed_snapshot_on, snapshot_isolation_state_desc COLLATE DATABASE_DEFAULT, page_verify_option_desc COLLATE DATABASE_DEFAULT, SUSER_SNAME(owner_sid) COLLATE DATABASE_DEFAULT) FROM sys.databases WHERE name = DB_NAME();"),
        })
        {
            var (a, b) = (await Dans(seconde.Connexion, sql), await Dans(jouee.Connexion, sql));
            Exiger(a == b, $"7. {quoi} : restauree « {a} », jouee « {b} »");
        }
        Exiger(await Dans(seconde.Connexion, "SELECT COUNT(*) FROM sys.database_files WHERE name LIKE DB_NAME() + '%';") == "2"
            && await Dans(seconde.Connexion, $"SELECT CONVERT(nvarchar(128), value) FROM sys.extended_properties WHERE class = 0 AND name = N'{BaseJetable.Marque}';") == seconde.Nom,
            "7. la base restauree a ses propres noms de fichiers et sa propre marque");

        // 8. Une copie en masse rangee (CopieRangee.cs) face a la meme sans annonce : memes lignes, sans la memoire reservee pour trier.
        foreach (var t in new[] { "Rangee", "Brute" })
            await Dans(seconde.Connexion, $"CREATE TABLE dbo.{t} (A int NOT NULL, B int NOT NULL, T nvarchar(400) NULL, PRIMARY KEY (A, B DESC));");
        await Dans(seconde.Connexion, "CREATE TABLE dbo.EnTexte (T nvarchar(40) NOT NULL PRIMARY KEY);");
        await using var cible = new SqlConnection(seconde.Connexion);
        await cible.OpenAsync();
        async Task<int> Copier(string table, string select, bool rangee)
        {
            await using var source = new SqlConnection(seconde.Connexion);
            await source.OpenAsync();
            await using var cmd = new SqlCommand(select, source);
            await using var lecteur = await cmd.ExecuteReaderAsync();
            if (rangee) return await CopieRangee.EcrireAsync(cible, table, lecteur, SqlBulkCopyOptions.KeepNulls);
            using var brute = new SqlBulkCopy(cible, SqlBulkCopyOptions.KeepNulls, null) { DestinationTableName = table };
            await brute.WriteToServerAsync(lecteur);
            return brute.RowsCopied;
        }
        const string Melangees = """
            SELECT n % 300 AS A, n AS B, IIF(n % 2 = 0, CONCAT(N'ligne ', n), NULL) AS T
            FROM (SELECT TOP (45000) CONVERT(int, ROW_NUMBER() OVER (ORDER BY a.object_id)) AS n FROM sys.all_columns a CROSS JOIN sys.all_columns b) x ORDER BY NEWID();
            """;
        // La plus grande reserve que tient la connexion qui copie, relue sans cesse pendant la copie : SQL Server n'en garde pas trace apres.
        async Task<(int Copiees, long Reservee)> Mesurer(Task<int> enCours)
        {
            var reservee = 0L;
            while (!enCours.IsCompleted)
                reservee = Math.Max(reservee, long.Parse(await Dans(seconde.Connexion, $"SELECT ISNULL(MAX(requested_memory_kb), 0) FROM sys.dm_exec_query_memory_grants g CROSS APPLY sys.dm_exec_sql_text(g.sql_handle) t WHERE g.session_id = {cible.ServerProcessId} AND t.text LIKE 'insert bulk%';") ?? "0"));
            return (await enCours, reservee);
        }
        var (copiees, avec) = await Mesurer(Copier("dbo.Rangee", Melangees, rangee: true));
        var (_, sans) = await Mesurer(Copier("dbo.Brute", "SELECT A, B, T FROM dbo.Rangee", rangee: false));
        var communes = await Dans(seconde.Connexion, "SELECT COUNT(*) FROM (SELECT A, B, T FROM dbo.Rangee INTERSECT SELECT A, B, T FROM dbo.Brute) x WHERE (B % 2 = 0 AND T = CONCAT(N'ligne ', B)) OR (B % 2 = 1 AND T IS NULL);");
        Exiger(copiees == 45000 && communes == "45000", $"8. 45 000 lignes melangees, en trois paquets : les memes qu'une copie ordinaire ({copiees}, {communes})");
        Exiger(await Copier("dbo.EnTexte", "SELECT v AS T FROM (VALUES (N'b'), (N'E'), (N'a-b'), (N'ab'), (N'A')) x(v)", rangee: true) == 5,
            "8. une cle en texte est copiee, sans annonce d'ordre");
        Exiger(avec == 0 && 0 < sans, $"8. memoire reservee pendant la copie : {avec} Ko rangee, {sans} Ko sans annonce");
    }

    // Un serveur de banc encore vivant se reconnecte sans cesse : la suppression aboutit quand meme.
    var refus = new List<string>();
    for (var i = 0; i < 10; i++)
    {
        var b = await BaseJetable.CreerAsync("BaseJetableCheck");
        leurres = [.. leurres, b.Nom];
        using var fin = new CancellationTokenSource();
        var insistants = Enumerable.Range(0, 12).Select(_ => Task.Run(async () =>
        {
            while (!fin.IsCancellationRequested)
                try
                {
                    await using var cn = new SqlConnection(new SqlConnectionStringBuilder(b.Connexion) { Pooling = false, ConnectRetryCount = 0 }.ConnectionString);
                    await cn.OpenAsync();
                    await using var cmd = new SqlCommand("WAITFOR DELAY '00:00:00.050';", cn);
                    await cmd.ExecuteNonQueryAsync();
                }
                catch (SqlException) { }   // coupee, ou base partie : c'est le but
        })).ToArray();
        await Task.Delay(300);
        try { await b.DisposeAsync(); } catch (SqlException e) { refus.Add(e.Message.Split('\n')[0]); }
        fin.Cancel();
        await Task.WhenAll(insistants);
        if (await BaseJetable.ExisteAsync(b.Nom)) refus.Add($"{b.Nom} est restee");
    }
    Exiger(refus.Count == 0, $"5. dix bases que douze connexions rouvrent sans cesse se suppriment toutes ({refus.Count} refus{(refus.Count > 0 ? " : " + refus[0] : "")})");
}
catch (SqlException e)
{
    Exiger(false, $"le banc s'arrete sur une erreur SQL : {e.Message}");
}
finally
{
    // Les leurres qui restent (tous, si le banc a casse), instantanes d'abord : le banc ne laisse rien derriere lui.
    foreach (var cn in tenus.Values) await cn.DisposeAsync();
    SqlConnection.ClearAllPools();
    foreach (var nom in leurres.Append(nomCree).OfType<string>())
        await Executer($"""
            DECLARE @s nvarchar(max) = N'';
            SELECT @s += N'DROP DATABASE ' + QUOTENAME(name) + N'; ' FROM sys.databases WHERE source_database_id = DB_ID(N'{nom}');
            EXEC (@s);
            IF DB_ID(N'{nom}') IS NOT NULL BEGIN ALTER DATABASE [{nom}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{nom}]; END
            """);
    foreach (var f in new[] { bakAncien, bakRecent, bakDeDev, bakCree }.OfType<string>())
        await Executer($"DECLARE @f nvarchar(400) = (SELECT full_filesystem_path FROM sys.dm_os_enumerate_filesystem({Dossier}, N'{f}')); IF @f IS NOT NULL EXEC sys.xp_delete_files @f;");
}

Console.WriteLine();
Console.WriteLine(echecs.Count == 0 ? "TOUT VERT : les restes des bancs morts partent, le reste ne bouge pas ; une base restauree vaut une base migree." : $"{echecs.Count} ECHEC(S).");
return echecs.Count == 0 ? 0 : 1;

// Un leurre de 3 jours est un reste pour TOUS les bancs du serveur : celui qui demarre pendant la mise en place l'efface, et l'instantane n'a plus de
// base (01/01/2027, douze fenetres ouvertes). Le leurre prend donc son nom d'une connexion deja dedans, qui le tient jusqu'a la creation controlee.
async Task Poser(string nom)
{
    var cn = new SqlConnection(new SqlConnectionStringBuilder(master) { Pooling = false }.ConnectionString);
    tenus.Add(nom, cn);
    await cn.OpenAsync();
    var neuve = $"{BaseJetable.Prefixe}LeurreNeuf_{Instant(TimeSpan.Zero)}_{hasard()}";
    await using (var creer = new SqlCommand($"CREATE DATABASE [{neuve}] COLLATE {BaseJetable.Collation};", cn)) await creer.ExecuteNonQueryAsync();
    await cn.ChangeDatabaseAsync(neuve);
    await using var nommer = new SqlCommand($"ALTER DATABASE [{neuve}] MODIFY NAME = [{nom}];", cn);
    await nommer.ExecuteNonQueryAsync();
}

async Task Executer(string sql)
{
    await using var cn = new SqlConnection(master);
    await cn.OpenAsync();
    await using var cmd = new SqlCommand(sql, cn);
    await cmd.ExecuteNonQueryAsync();
}

async Task<string?> Dans(string connexion, string sql)
{
    await using var cn = new SqlConnection(connexion);
    await cn.OpenAsync();
    await using var cmd = new SqlCommand(sql, cn) { CommandTimeout = 0 };
    return (await cmd.ExecuteScalarAsync())?.ToString();
}

// Une vraie sauvegarde, dans le dossier par defaut du serveur : un nom sans dossier y va.
Task Sauvegarder(string source, string fichier) => Executer($"BACKUP DATABASE [{source}] TO DISK = N'{fichier}' WITH COPY_ONLY, COMPRESSION, INIT;");

async Task<bool> SauvegardeLa(string fichier)
{
    await using var cn = new SqlConnection(master);
    await cn.OpenAsync();
    await using var cmd = new SqlCommand($"SELECT COUNT(*) FROM sys.dm_os_enumerate_filesystem({Dossier}, @f);", cn);
    cmd.Parameters.AddWithValue("@f", fichier);
    return (int)(await cmd.ExecuteScalarAsync())! == 1;
}

// Un instantane (CREATE DATABASE ... AS SNAPSHOT OF) a cote des fichiers de sa base, comme Serveur/Recopie/Instantane.cs.
async Task CreerInstantane(string source, string nom)
{
    await using var cn = new SqlConnection(master);
    await cn.OpenAsync();
    var fichiers = new List<string>();
    await using (var cmd = new SqlCommand("SELECT name, physical_name FROM sys.master_files WHERE database_id = DB_ID(@b) AND type = 0;", cn))
    {
        cmd.Parameters.AddWithValue("@b", source);
        await using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync())
        {
            var chemin = r.GetString(1);
            var dossier = chemin[..(chemin.LastIndexOfAny(['/', '\\']) + 1)];
            fichiers.Add($"(NAME = [{r.GetString(0)}], FILENAME = N'{dossier}{nom}_{fichiers.Count}.ss')");
        }
    }
    await using var creer = new SqlCommand($"CREATE DATABASE [{nom}] ON {string.Join(", ", fichiers)} AS SNAPSHOT OF [{source}];", cn);
    await creer.ExecuteNonQueryAsync();
}
