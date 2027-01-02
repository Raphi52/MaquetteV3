using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;
using RigV3.Base;
using RigV3.Contrats.Socle;
using RigV3.Serveur;
using RigV3.Serveur.Socle.Supervision;

/// <summary>
/// La base commune ne repond plus (2027-01-01, conv-3384) : un serveur de dev oublie, sa base de banc supprimee, avait ecrit
/// 3,3 Go de journal en une nuit : chaque traitement reessayait toutes les 2 s et redisait la meme erreur, pile comprise, deux fois.
/// Attendu : des essais de plus en plus espaces, la panne ecrite une fois, et une reprise seule quand la base revient.
/// </summary>
internal static class BancPanneDeBase
{
    private const int Traitements = 5;

    /// <summary>Sans SQL Server : un faux serveur accepte puis raccroche, et date chaque essai de connexion.</summary>
    public static async Task SansBaseAsync(Action<bool, string> exiger)
    {
        Console.WriteLine("--- Base commune injoignable (sans SQL Server)");
        using var ecoute = new TcpListener(IPAddress.Loopback, 0);
        ecoute.Start();
        var chrono = Stopwatch.StartNew();
        var essais = new ConcurrentQueue<double>();
        var accueil = Task.Run(async () =>
        {
            try
            {
                while (true)
                {
                    using var client = await ecoute.AcceptTcpClientAsync();
                    essais.Enqueue(chrono.Elapsed.TotalSeconds);
                }
            }
            catch (Exception e) when (e is SocketException or ObjectDisposedException) { /* fin du banc : l'ecoute est fermee */ }
        });
        // Sans pool : il garde l'echec quelques secondes et cacherait des essais.
        var morte = new BaseRig($"Server=127.0.0.1,{((IPEndPoint)ecoute.LocalEndpoint).Port};Database=absente;User ID=banc;Password=banc;" +
                                "Connect Timeout=5;ConnectRetryCount=0;Pooling=false;Encrypt=false");

        var lignes = new Lignes<MoteurTraitements>();
        using (var moteur = Moteur(morte, lignes, []))
        {
            await moteur.StartAsync(CancellationToken.None);
            await Task.Delay(TimeSpan.FromSeconds(5));
            await moteur.StopAsync(CancellationToken.None);
        }
        var instants = essais.ToArray();
        var ecarts = instants.Zip(instants.Skip(1), (a, b) => b - a).ToArray();
        exiger(instants.Length is >= 3 and <= 10 && ecarts[^1] > 1,
            $"base injoignable : {Traitements} traitements pendant 5 s, {instants.Length} essais de connexion (10 au plus), de plus en plus espaces " +
            $"(derniers ecarts : {string.Join(" ; ", ecarts.TakeLast(4).Select(e => e.ToString("0.0")))} s)");
        // La reprise de file du demarrage dit sa propre panne, une fois : elle ne compte pas ici.
        var pannes = lignes.Recues.Count(l => !l.Texte.Contains("au demarrage"));
        // Le faux serveur raccroche de deux facons (connexion coupee ou abandonnee, selon l'instant) : deux causes au plus.
        exiger(pannes is 1 or 2, $"base injoignable : la panne est ecrite une fois par cause, pas a chaque essai ({pannes})");

        // Le repli du journal technique : chaque erreur garde sa ligne et son suivi, la pile n'est ecrite qu'une fois par cause de panne.
        var repli = new Lignes<JournalErreurs>();
        var journal = new JournalErreurs(morte, repli);
        var suivis = Enumerable.Range(0, 10).Select(_ => Suivis.Nouveau()).ToArray();
        foreach (var suivi in suivis)
            await journal.EcrireAsync(new ErreurAEcrire(suivi, NiveauxErreur.Erreur, OriginesErreur.Serveur, null, null, "BANC", "banc", null, "erreur du banc", null, DateTime.UtcNow));
        exiger(suivis.All(s => repli.Recues.Count(l => l.Texte.Contains(s)) == 1) && repli.Recues.Count(l => l.Pile) is 1 or 2,
            $"journal technique injoignable : {repli.Recues.Count} erreurs gardees chacune avec son suivi, {repli.Recues.Count(l => l.Pile)} pile ecrite");
        ecoute.Stop();
        await accueil;
    }

    /// <summary>Avec SQL Server : la base s'arrete puis revient ; puis la file seule est en panne, la base repondant.</summary>
    public static async Task AvecBaseAsync(string migrations, Action<bool, string> exiger)
    {
        Console.WriteLine("--- Base commune arretee puis revenue");
        await using var b = await BaseJetable.CreerAsync("SSPanne");
        await Migrateur.AppliquerAsync(b.Connexion, migrations);
        var faits = new ConcurrentQueue<string>();
        var lignes = new Lignes<MoteurTraitements>();
        using var moteur = Moteur(new BaseRig(b.Connexion), lignes, faits);
        try
        {
            await moteur.StartAsync(CancellationToken.None);
            await Executer("master", $"ALTER DATABASE [{b.Nom}] SET OFFLINE WITH ROLLBACK IMMEDIATE;");
            await Task.Delay(TimeSpan.FromSeconds(3));
            var pannes = lignes.Recues.Count(l => l.Niveau == LogLevel.Error);
            await Executer("master", $"ALTER DATABASE [{b.Nom}] SET ONLINE;");
            // Depose par SQL, pas par le moteur : son depot le reveillerait, c'est la reprise SEULE qui est prouvee.
            await Executer(b.Nom, "INSERT INTO soc.FileTraitement (Traitement, Charge, DeposeLe, Etat) VALUES ('Panne 1', N'{}', SYSUTCDATETIME(), 'en attente');");
            var chrono = Stopwatch.StartNew();
            while (faits.IsEmpty && chrono.Elapsed.TotalSeconds < 15) await Task.Delay(100);
            // Une coupure peut se dire de deux facons (connexion tuee, puis base hors ligne) : deux causes, deux lignes.
            exiger(pannes is 1 or 2 && faits.SequenceEqual(["Panne 1"]) && lignes.Recues.Count(l => l.Texte.Contains("de nouveau joignable")) == 1,
                $"base revenue : {pannes} erreur(s) ecrite(s) pendant la panne, l'element en attente est fait seul en {chrono.Elapsed.TotalSeconds:0.0} s, le retour est ecrit une fois");

            lignes.Recues.Clear();
            await Executer(b.Nom, "EXEC sp_rename 'soc.FileTraitement', 'FileTraitementCachee';");
            await Task.Delay(TimeSpan.FromSeconds(3));
            exiger(lignes.Recues.Count == Traitements,
                $"la base repond mais la file est en panne : chaque traitement le dit une fois ({lignes.Recues.Count} lignes pour {Traitements} traitements)");
            await moteur.StopAsync(CancellationToken.None);
        }
        finally
        {
            await Executer("master", $"IF DB_ID(N'{b.Nom}') IS NOT NULL ALTER DATABASE [{b.Nom}] SET ONLINE;");
            SqlConnection.ClearAllPools();
        }
    }

    private static MoteurTraitements Moteur(BaseRig commune, Lignes<MoteurTraitements> lignes, ConcurrentQueue<string> faits)
        => new(Enumerable.Range(1, Traitements).Select(i => new Fond($"Panne {i}", faits)), commune,
               new JournalErreurs(commune, new Lignes<JournalErreurs>()), new ReglagesSupervision { AttenteFile = TimeSpan.FromMilliseconds(100) }, lignes);

    private static async Task Executer(string nomBase, string sql)
    {
        // Hors du pool : celui du moteur, en panne juste avant, rend quelques secondes encore son dernier echec sans rejoindre la base.
        await using var cn = new SqlConnection(new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs()) { InitialCatalog = nomBase, Pooling = false }.ConnectionString);
        await cn.OpenAsync();
        await using var cmd = new SqlCommand(sql, cn);
        await cmd.ExecuteNonQueryAsync();
    }

    private sealed class Fond(string nom, ConcurrentQueue<string> faits) : ITraitementDeFond
    {
        public string Nom => nom;
        public Task TraiterAsync(ElementFile element, CancellationToken ct) { faits.Enqueue(nom); return Task.CompletedTask; }
    }

    private sealed class Lignes<T> : ILogger<T>
    {
        public readonly ConcurrentQueue<(LogLevel Niveau, string Texte, bool Pile)> Recues = new();
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel niveau) => true;
        public void Log<TState>(LogLevel niveau, EventId evenement, TState state, Exception? exception, Func<TState, Exception?, string> formater)
            => Recues.Enqueue((niveau, formater(state, exception), exception is not null));
    }
}
