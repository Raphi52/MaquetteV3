using System.Collections.Concurrent;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RigV3.Base;
using RigV3.Contrats.Socle;
using RigV3.Serveur;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Saisies;

// Banc de SOC-030 : les saisies commencees de l'agent, dans la base V3 de son greffe (lot 1 du plan « les saisies commencees
// survivent a la fermeture », 22/12/2026). Le vrai serveur en memoire ; greffes A et C sur deux bases jetables, un greffe muet
// (base absente) place ENTRE les deux : le menage doit passer outre.

const string GreffeA = "9301", GreffeMuet = "9302", GreffeC = "9303";
const string Agent1 = "banc.saisie1", Agent2 = "banc.saisie2";
// Aucun de ces textes ne doit sortir dans un journal, une reponse d'erreur ou le journal technique.
const string Secret = "SECRET-DOSSIER-7731", ContexteSecret = "CTX-552100554";

var racine = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../"));
var echecs = new List<string>();
void Exiger(bool ok, string quoi)
{
    Console.WriteLine((ok ? "OK   " : "ECHEC") + " : " + quoi);
    if (!ok) echecs.Add(quoi);
}

try
{
    var migrationsDuDepot = Path.Combine(racine, "Base", "migrations");
    await using var a = await BaseJetable.CreerAsync("SaisiesGardeesA");
    await using var c = await BaseJetable.CreerAsync("SaisiesGardeesC");
    await using var commune = await BaseJetable.CreerAsync("SaisiesGardeesCommune");
    var jouees = (await Migrateur.AppliquerAsync(a.Connexion, migrationsDuDepot)).Jouees;
    await Migrateur.AppliquerAsync(c.Connexion, migrationsDuDepot);
    await Migrateur.AppliquerAsync(commune.Connexion, migrationsDuDepot);
    Exiger(jouees.Contains("SOC-030_saisies-en-cours"), "la migration SOC-030_saisies-en-cours est jouee sur une base neuve");

    async Task<T> Sql<T>(string connexion, string sql, params (string Nom, object Valeur)[] p)
    {
        await using var cn = new SqlConnection(connexion);
        await cn.OpenAsync();
        await using var cmd = new SqlCommand(sql, cn);
        foreach (var (nom, valeur) in p) cmd.Parameters.AddWithValue(nom, valeur);
        var v = await cmd.ExecuteScalarAsync();
        return v is null or DBNull ? default! : (T)Convert.ChangeType(v, typeof(T));
    }
    foreach (var (b, code) in new[] { (a, GreffeA), (c, GreffeC) })
        await Sql<int>(b.Connexion, """
            INSERT INTO soc.Service (CodeGreffe, Abrege, Nom) VALUES (@greffe, 'SAIS', N'Saisies');
            INSERT INTO soc.Role (Nom, Libelle) VALUES ('BANC', 'Banc SaisiesGardees');
            INSERT INTO soc.Compte (CompteWindows, Nom, Prenom, Abrege, Civilite, CodeGreffe, IdService)
            SELECT v.Compte, 'BANC', 'Saisies', LEFT(v.Compte, 16), 'M.', @greffe, s.Id FROM (VALUES (@a1), (@a2)) v (Compte) CROSS JOIN soc.Service s;
            INSERT INTO soc.CompteRole (IdCompte, Role) SELECT Id, 'BANC' FROM soc.Compte;
            """, ("@greffe", code), ("@a1", Agent1), ("@a2", Agent2));
    var serveurBancs = new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs());
    var authentification = new SqlConnectionStringBuilder(serveurBancs.ConnectionString);
    authentification.Remove("Data Source");
    foreach (var (code, v3) in new[] { (GreffeA, a.Nom), (GreffeMuet, $"{BaseJetable.Prefixe}inexistante_{Guid.NewGuid():N}"), (GreffeC, c.Nom) })
        await Sql<int>(commune.Connexion,
            "INSERT INTO soc.Greffe (CodeGreffe, Nom, Serveur, BaseV2, BaseV3, EstBeta, EstOutreMer, Fuseau, ModifiePar, ModifieLe) " +
            "VALUES (@c, @c, @s, @v2, @v3, 0, 0, 'Romance Standard Time', 'banc', SYSDATETIME());",
            ("@c", code), ("@s", serveurBancs.DataSource), ("@v2", "RIG_BANC_" + code), ("@v3", v3));

    var journal = new CapteurJournal();
    await using var app = ServeurRig.Construire(["--environment", "Development"], s =>
    {
        s.WebHost.UseTestServer();
        s.Logging.ClearProviders();
        s.Logging.SetMinimumLevel(LogLevel.Trace);   // tout ce que le serveur pourrait ecrire, pas seulement les avertissements
        s.Logging.AddFilter<CapteurJournal>(null, LogLevel.Trace);
        s.Logging.AddProvider(journal);
        s.Configuration["ConnectionStrings:RigV3"] = commune.Connexion;
        s.Configuration[CatalogueGreffes.CleAuthentification] = authentification.ConnectionString;
    });
    await app.StartAsync();
    using var http = app.GetTestClient();
    var reponsesEnErreur = new ConcurrentQueue<string>();
    async Task<(int Statut, string Corps)> Appeler(HttpMethod verbe, string route, string? compte, HttpContent? corps, string greffe = GreffeA)
    {
        using var demande = new HttpRequestMessage(verbe, RoutesSaisies.Pour(route, greffe)) { Content = corps };
        if (compte is not null) demande.Headers.Add(RoutesIdentite.EnTeteCompte, compte);
        using var r = await http.SendAsync(demande);
        var texte = await r.Content.ReadAsStringAsync();
        if (!r.IsSuccessStatusCode) reponsesEnErreur.Enqueue(texte);
        return ((int)r.StatusCode, texte);
    }
    Task<(int Statut, string Corps)> Poser(string? compte, string serveur, params SaisieAGarder[] saisies)
        => Appeler(HttpMethod.Put, RoutesSaisies.Saisies, compte, JsonContent.Create(new EnvoiSaisies(saisies, serveur)));
    Task<(int Statut, string Corps)> Effacer(string? compte, params CleSaisie[] cles)
        => Appeler(HttpMethod.Post, RoutesSaisies.Effacement, compte, JsonContent.Create(new EffacementSaisies(cles)));
    async Task<IReadOnlyList<SaisieGardee>> Lire(string compte, string greffe = GreffeA)
    {
        var (statut, corps) = await Appeler(HttpMethod.Get, RoutesSaisies.Saisies, compte, null, greffe);
        return statut == 200 ? JsonSerializer.Deserialize<SaisiesAgent>(corps, JsonSerializerOptions.Web)!.Saisies : [];
    }
    StringContent Json(string texte) => new(texte, Encoding.UTF8, "application/json");

    Console.WriteLine("--- Poser, relire, remplacer, effacer");
    var contenu = $$"""{"nom":"{{Secret}}","ville":"Łódź"}""";
    var pose = await Poser(Agent1, "RDS-A", new("PROC_X", ContexteSecret, contenu), new("PROC_X", null, "[1]"), new("proc_x", ContexteSecret, "[2]"));
    var lues = await Lire(Agent1);
    var x = lues.SingleOrDefault(s => s.Ecran == "PROC_X" && s.Contexte == ContexteSecret);
    Exiger(pose == (200, "3") && lues.Count == 3 && x?.Contenu == contenu && x.ModifieeSur == "RDS-A"
           && Math.Abs((x.CommenceeLe - x.ModifieeLe).TotalSeconds) < 1 && lues.Any(s => s is { Ecran: "PROC_X", Contexte: "", Contenu: "[1]" }),
        $"trois saisies posees d'un coup sont relues a l'identique, contexte vide et majuscules distingues ({pose.Statut}, {lues.Count} lues)");
    if (lues.Count > 0) await Sql<int>(a.Connexion, "UPDATE soc.SaisieEnCours SET CommenceeLe = '2026-01-02', ModifieeLe = '2026-01-03';");
    var identique = await Poser(Agent1, "RDS-B", new SaisieAGarder("PROC_X", ContexteSecret, contenu));
    var memeDate = (await Lire(Agent1)).SingleOrDefault(s => s.Contenu == contenu);
    var remplace = await Poser(Agent1, "RDS-B", new SaisieAGarder("PROC_X", ContexteSecret, contenu.ToUpperInvariant()));
    var apres = (await Lire(Agent1)).SingleOrDefault(s => s.Ecran == "PROC_X" && s.Contexte == ContexteSecret);
    Exiger(identique == (200, "0") && memeDate is { ModifieeLe.Day: 3, ModifieeSur: "RDS-A" },
        "un envoi identique ne change ni la date ni le serveur : les 30 jours comptent depuis le dernier vrai changement");
    Exiger(remplace == (200, "1") && apres?.Contenu == contenu.ToUpperInvariant() && apres.ModifieeSur == "RDS-B"
           && apres.CommenceeLe == new DateTime(2026, 1, 2) && apres.ModifieeLe > new DateTime(2026, 1, 4),
        "un envoi different remplace le contenu (une majuscule suffit), garde la date de debut et note RDS-B");

    Console.WriteLine("--- Un autre agent, un autre greffe, personne");
    await Poser(Agent2, "RDS-A", new SaisieAGarder("PROC_X", ContexteSecret, "[\"agent2\"]"));
    var de2 = await Lire(Agent2);
    Exiger(de2.Count == 1 && de2[0].Contenu == "[\"agent2\"]" && (await Lire(Agent1)).All(s => s.Contenu != "[\"agent2\"]"),
        $"sur la meme cle, chaque agent ne lit que la sienne ({de2.Count} lue)");
    var statutC = (await Appeler(HttpMethod.Get, RoutesSaisies.Saisies, Agent1, null, GreffeC)).Statut;
    Exiger(statutC == 200 && (await Lire(Agent1, GreffeC)).Count == 0, $"dans un autre greffe, le meme agent ne voit rien ({statutC})");
    var effaceLaSienne = await Effacer(Agent2, new CleSaisie("PROC_X", ContexteSecret));
    Exiger(effaceLaSienne == (200, "1") && (await Lire(Agent1)).Count == 3, "un agent qui efface sa saisie ne touche pas celle d'un autre");
    int[] anonymes = [(await Appeler(HttpMethod.Get, RoutesSaisies.Saisies, null, null)).Statut, (await Poser(null, "RDS-A", new SaisieAGarder("E", "", "[]"))).Statut,
                      (await Effacer(null, new CleSaisie("E", ""))).Statut];
    Exiger(anonymes.All(s => s == 401), $"sans session Windows, ni lecture, ni envoi, ni effacement ({string.Join("/", anonymes)})");
    var muet = (await Appeler(HttpMethod.Get, RoutesSaisies.Saisies, Agent1, null, GreffeMuet)).Statut;
    Exiger(muet == 503, $"un greffe dont la base est muette repond 503 ({muet})");

    Console.WriteLine("--- Effacer");
    var plusieurs = await Effacer(Agent1, new("PROC_X", null), new("proc_x", ContexteSecret), new("JAMAIS_VUE", "1"));
    var absente = await Effacer(Agent1, new CleSaisie("JAMAIS_VUE", "1"));
    Exiger(plusieurs == (200, "2") && absente == (200, "0") && (await Lire(Agent1)).Count == 1,
        $"plusieurs saisies s'effacent d'un coup ; une saisie absente n'est pas une erreur ({plusieurs}/{absente})");

    Console.WriteLine("--- Bornes : chaque refus et son jumeau accepte");
    async Task Borne(string quoi, SaisieAGarder juste, SaisieAGarder trop, string attendu)
    {
        var oui = await Poser(Agent2, "RDS-A", juste);
        var non = await Poser(Agent2, "RDS-A", new SaisieAGarder("AVANT", "", "[]"), trop);
        Exiger(oui.Statut == 200 && non.Statut == 400 && non.Corps.Contains(attendu) && (await Lire(Agent2)).All(s => s.Ecran != "AVANT"),
            $"{quoi} : la borne passe, un de plus est refuse avec le motif, et rien de l'envoi n'est ecrit ({oui.Statut}/{non.Statut} {non.Corps})");
    }
    await Borne("ecran", new(new('e', BornesSaisies.LongueurEcran), "", "[]"), new(new('e', BornesSaisies.LongueurEcran + 1), "", "[]"), "60");
    await Borne("contexte", new("E", new('c', BornesSaisies.LongueurContexte), "[]"), new("E", ContexteSecret + new string('c', BornesSaisies.LongueurContexte), "[]"), "200");
    await Borne("contenu", new("E", "", Secret + new string('x', BornesSaisies.TailleContenu - Secret.Length)),
        new("E", "", Secret + new string('x', BornesSaisies.TailleContenu - Secret.Length + 1)), BornesSaisies.TailleContenu.ToString());
    int[] vides = [(await Poser(Agent2, "RDS-A", new SaisieAGarder(" ", "", "[]"))).Statut, (await Poser(Agent2, "RDS-A", new SaisieAGarder("E", "", null!))).Statut,
                   (await Poser(Agent2, "RDS-A", [null!])).Statut, (await Effacer(Agent2, [null!])).Statut, (await Effacer(Agent2, new CleSaisie("", ""))).Statut,
                   (await Appeler(HttpMethod.Put, RoutesSaisies.Saisies, Agent2, Json("{}"))).Statut,
                   (await Appeler(HttpMethod.Post, RoutesSaisies.Effacement, Agent2, Json("{}"))).Statut];
    Exiger(vides.All(s => s == 400), $"ecran vide, contenu absent, saisie nulle, liste absente : refuses (400), jamais une erreur du serveur ({string.Join("/", vides)})");
    await Effacer(Agent2, [.. (await Lire(Agent2)).Select(s => new CleSaisie(s.Ecran, s.Contexte))]);
    var pleines = Enumerable.Range(1, BornesSaisies.SaisiesParAgent).Select(n => new SaisieAGarder("PLEIN", n.ToString(), "[]")).ToArray();
    var plein = await Poser(Agent2, "RDS-A", pleines);
    var enTrop = await Poser(Agent2, "RDS-A", new SaisieAGarder("PLEIN", "1", "[\"change\"]"), new SaisieAGarder("DE_TROP", "", "[]"));
    var encore = await Poser(Agent2, "RDS-A", new SaisieAGarder("PLEIN", "2", "[\"change\"]"));
    var gardees = await Lire(Agent2);
    Exiger(plein.Statut == 200 && enTrop.Statut == 400 && enTrop.Corps.Contains("200") && encore == (200, "1")
           && gardees.Count == BornesSaisies.SaisiesParAgent && gardees.Single(s => s.Contexte == "1").Contenu == "[]",
        $"200 saisies par agent : la 201e est refusee sans rien ecrire, une saisie deja gardee change encore ({plein.Statut}/{enTrop.Statut}/{encore.Statut}, {gardees.Count} gardees)");

    Console.WriteLine("--- Deux envois en meme temps");
    var statuts = new List<int>();
    var avantCroises = (await Lire(Agent1)).Count;
    for (var tour = 0; tour < 25; tour++)
    {
        // Memes lignes neuves, dans l'ordre inverse : ni doublon, ni interblocage.
        SaisieAGarder[] lot = [.. Enumerable.Range(0, 5).Select(n => new SaisieAGarder("CROISE", $"{tour}-{n}", "[]"))];
        var reponses = await Task.WhenAll(Enumerable.Range(0, 6).Select(n => Task.Run(() =>
            Poser(Agent1, $"RDS-{n}", [.. (n % 2 == 0 ? lot : Enumerable.Reverse(lot)).Select(s => s with { Contenu = $"[{n}]" })]))));
        statuts.AddRange(reponses.Select(r => r.Statut));
    }
    var croisees = (await Lire(Agent1)).Count - avantCroises;
    Exiger(statuts.All(s => s == 200) && croisees == 125,
        $"150 envois croises sur les memes lignes neuves, tous acceptes ({statuts.Count(s => s != 200)} en erreur), une ligne par cle ({croisees} sur 125)");

    await Poste.Jouer(app.GetTestServer(), GreffeA, Agent1, Exiger, () => Lire(Agent1),
        async cles => await Effacer(Agent1, cles));

    Console.WriteLine("--- Menage : 30 jours sans changement");
    foreach (var b in new[] { a, c })
        await Sql<int>(b.Connexion, """
            DELETE FROM soc.SaisieEnCours;
            INSERT INTO soc.SaisieEnCours (IdCompte, Ecran, Contexte, Contenu, CommenceeLe, ModifieeLe)
            SELECT k.Id, v.Ecran, N'', N'[]', DATEADD(DAY, -90, SYSDATETIME()), DATEADD(DAY, -v.Jours, SYSDATETIME())
            FROM (VALUES (N'J29', 29), (N'J31', 31)) v (Ecran, Jours) CROSS JOIN soc.Compte k WHERE k.CompteWindows = @agent;
            """, ("@agent", Agent1));
    var menage = app.Services.GetRequiredService<MenageSaisies>();
    var passage = await menage.PasserAsync();
    Exiger((await Lire(Agent1)).Select(s => s.Ecran).SequenceEqual(["J29"]) && passage.Single(p => p.Greffe == GreffeA).Effacees == 1,
        "la saisie sans changement depuis 31 jours est effacee, celle de 29 jours reste, meme commencee il y a 90 jours");
    Exiger(passage.Select(p => p.Greffe).SequenceEqual([GreffeA, GreffeMuet, GreffeC]) && passage[1].Erreur is { Length: > 0 }
           && passage[2] is { Effacees: 1, Erreur: null } && (await Lire(Agent1, GreffeC)).Select(s => s.Ecran).SequenceEqual(["J29"])
           && journal.Lignes.Any(l => l.Id == MenageSaisies.EvenementMenageImpossible.Id && l.Texte.Contains(GreffeMuet)),
        "le greffe muet est note au journal et n'arrete pas le suivant");
    var a10 = new MenageSaisies(new OptionsSaisies { ConservationJours = 10 }, app.Services.GetRequiredService<CatalogueGreffes>(),
        app.Services.GetRequiredService<ILogger<MenageSaisies>>());
    Exiger((await a10.PasserAsync())[0].Effacees == 1, "la duree est un reglage : a 10 jours, la saisie de 29 jours part");
    OptionsSaisies Reglage(string? jours) => OptionsSaisies.Lire(new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?> { [OptionsSaisies.CleConservation] = jours }).Build());
    var refuse = false;
    try { Reglage("0"); } catch (InvalidOperationException) { refuse = true; }
    Exiger(Reglage(null).ConservationJours == 30 && Reglage("12").ConservationJours == 12 && refuse
           && app.Services.GetServices<IHostedService>().Contains(menage),
        "30 jours par defaut, Saisies:ConservationJours les change, 0 est refuse ; le menage tourne avec le serveur");

    Console.WriteLine("--- Rien du contenu dans un journal ni dans une erreur");
    // Une demande illisible, puis une panne en plein envoi : les deux chemins ou une exception pourrait porter la demande.
    var illisible = await Appeler(HttpMethod.Put, RoutesSaisies.Saisies, Agent1,
        Json($$"""{ "saisies": [ { "ecran": "E", "contexte": "{{ContexteSecret}}", "contenu": { "x": "{{Secret}}" } } ] }"""));
    await Sql<int>(a.Connexion, "EXEC sp_rename 'soc.SaisieEnCours', 'SaisieCachee';");
    var enPanne = await Poser(Agent1, "RDS-A", new SaisieAGarder("E", ContexteSecret, contenu));
    await Sql<int>(a.Connexion, "EXEC sp_rename 'soc.SaisieCachee', 'SaisieEnCours';");
    await app.StopAsync();   // vide la file du journal technique
    bool Fuite(string t) => t.Contains(Secret, StringComparison.OrdinalIgnoreCase) || t.Contains(ContexteSecret, StringComparison.OrdinalIgnoreCase);
    var technique = await Sql<int>(commune.Connexion, "SELECT COUNT(*) FROM soc.ErreurTechnique;");
    var fuitesTechniques = await Sql<int>(commune.Connexion,
        "SELECT COUNT(*) FROM soc.ErreurTechnique WHERE CONCAT(Message, Pile, Programme) LIKE @s OR CONCAT(Message, Pile, Programme) LIKE @c;",
        ("@s", $"%{Secret}%"), ("@c", $"%{ContexteSecret}%"));
    Exiger(illisible.Statut == 400 && enPanne.Statut == 500 && technique > 0 && fuitesTechniques == 0,
        $"une demande illisible ({illisible.Statut}) et une panne ({enPanne.Statut}) vont au journal technique ({technique} lignes) sans contenu ni contexte ({fuitesTechniques} fuite)");
    var fuites = journal.Lignes.Where(l => Fuite(l.Texte)).Select(l => l.Texte).ToList();
    Exiger(journal.Lignes.Count > 100 && fuites.Count == 0 && !reponsesEnErreur.Any(Fuite),
        $"ni contenu ni contexte dans les {journal.Lignes.Count} lignes du journal au niveau le plus bavard, ni dans les {reponsesEnErreur.Count} reponses d'erreur ({fuites.FirstOrDefault()})");

    // Le compte supprime emporte ses saisies (cle etrangere en cascade).
    var restantes = await Sql<int>(a.Connexion, """
        INSERT INTO soc.SaisieEnCours (IdCompte, Ecran, Contexte, Contenu) SELECT Id, N'E', N'', N'[]' FROM soc.Compte;
        DELETE FROM soc.CompteRole WHERE IdCompte = (SELECT Id FROM soc.Compte WHERE CompteWindows = @agent);
        DELETE FROM soc.Compte WHERE CompteWindows = @agent;
        SELECT COUNT(*) FROM soc.SaisieEnCours;
        """, ("@agent", Agent2));
    Exiger(restantes == 1, $"un compte supprime emporte ses saisies, pas celles des autres ({restantes} restante)");
}
catch (Exception e)
{
    Exiger(false, $"le banc s'est arrete : {e}");
}

Console.WriteLine();
Console.WriteLine(echecs.Count == 0 ? "SaisiesGardeesCheck : tout est vert." : $"SaisiesGardeesCheck : {echecs.Count} echec(s).");
return echecs.Count == 0 ? 0 : 1;

/// <summary>Garde tout ce que le serveur ecrit au journal, exception entiere comprise.</summary>
sealed class CapteurJournal : ILoggerProvider
{
    public ConcurrentQueue<(int Id, string Texte)> Lignes { get; } = new();
    public ILogger CreateLogger(string categorie) => new Journal(this);
    public void Dispose() { }

    private sealed class Journal(CapteurJournal capteur) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel niveau) => niveau != LogLevel.None;
        public void Log<TState>(LogLevel niveau, EventId id, TState etat, Exception? exception, Func<TState, Exception?, string> format)
            => capteur.Lignes.Enqueue((id.Id, format(etat, exception) + " " + exception));
    }
}
