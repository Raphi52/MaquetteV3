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
Console.WriteLine(echecs.Count == 0 ? "TOUT VERT : les restes de bancs de plus de 24 h partent, le reste ne bouge pas." : $"{echecs.Count} ECHEC(S).");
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
