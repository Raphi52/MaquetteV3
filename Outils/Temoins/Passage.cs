using System.Diagnostics;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RigV3.Base;
using RigV3.Contrats.Socle;
using RigV3.Serveur;
using RigV3.Serveur.Import;

namespace RigV3.Temoins;

/// <summary>Une reponse gardee. <paramref name="Erreur"/> : la premiere ligne du refus ou de l'exception (statut 400 et plus), null sinon ;
/// <paramref name="Ms"/> : sa duree, gardee pour voir une lecture devenue lente, jamais comparee.</summary>
public sealed record Reponse(string Modele, string Route, string Cle, string Adresse, string? Corps, int Statut, string? Erreur, JsonNode? Contenu, int Ms)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public Appel Appel => new(Modele, Route, Cle, Adresse, Corps);

    /// <summary>Une lecture reussie qui ne rend AUCUNE DONNEE : rien, une liste vide, ou des champs vides, nuls ou repris de la cle. Avec un champ
    /// « lignes », c'est lui qui parle, et toute autre liste d'objets : ses autres champs (motif, plafond, codes connus) sont l'habillage de l'ecran.
    /// La comparer ne prouve qu'une chose, qu'elle reste vide : une colonne echangee ne s'y voit pas. Comptee a part (Couverture.cs).</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool Vide => Statut < 400 && (Contenu is JsonObject o && o["lignes"] is JsonArray
        ? !o.Any(p => p.Value is JsonArray { Count: > 0 } a && (p.Key == "lignes" || a[0] is JsonObject)) : SansDonnee(Contenu));

    private bool SansDonnee(JsonNode? n) => n switch
    {
        null => true,
        JsonArray a => a.All(SansDonnee),
        JsonObject o => o.All(p => SansDonnee(p.Value)),
        _ => n.ToString() is "" or "0" or "false" || Cle.Contains(n.ToString(), StringComparison.Ordinal),
    };
}

/// <summary>Ce qu'un passage rend.</summary>
public sealed record ResultatPassage(IReadOnlyList<Reponse> Reponses, IReadOnlyList<RouteDuServeur> Routes, IReadOnlyList<string> MigrationsJouees,
                                     string Import, TimeSpan DureeBases, TimeSpan DureeAppels);

/// <summary>
/// UN PASSAGE du code compile AVEC CET OUTIL sur la base figee : restauration, migrations nouvelles (Migrateur), import des domaines nouveaux
/// (MoteurImport), le vrai serveur (ServeurRig.Construire, Kestrel sur un port libre), puis chaque appel, l'un apres l'autre et dans le meme
/// ordre (certaines lectures rangent un document en GED : l'ordre fait partie du resultat).
/// </summary>
public static class Passage
{
    /// <summary>La racine du depot dont le code est compile ici : ses migrations sont celles que le serveur attend.</summary>
    public static string Racine
    {
        get
        {
            for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent)
                if (Directory.Exists(Path.Combine(d.FullName, "Base", "migrations")) && Directory.Exists(Path.Combine(d.FullName, "Serveur"))) return d.FullName;
            throw new ErreurTemoins($"Aucun depot RigV3Desktop au-dessus de {AppContext.BaseDirectory}.");
        }
    }

    /// <param name="appels">Les appels a rejouer ; null : les decouvrir (l'enregistrement).</param>
    /// <param name="autrePlan">Changer les choix de SQL Server (un seul fil, ancienne estimation) : une liste sans ordre garanti change alors
    /// d'ordre, et se voit entre deux passages du meme code.</param>
    public static async Task<ResultatPassage> JouerAsync(JeuFige jeu, Cles cles, IReadOnlyList<Appel>? appels, bool autrePlan, Action<string> noter, CancellationToken ct = default)
    {
        var chrono = Stopwatch.StartNew();
        await using var bases = await BasesDuPassage.RestaurerAsync(jeu, noter, ct);
        var migrations = Path.Combine(Racine, "Base", "migrations");
        var jouees = new List<string>();
        try
        {
            foreach (var connexion in new[] { bases.ConnexionCommune, bases.ConnexionV3 })
                jouees.AddRange((await Migrateur.AppliquerAsync(connexion, migrations, ct: ct)).Jouees);
        }
        catch (Exception e) when (e is ErreurMigration or SqlException) { throw new ErreurTemoins($"Les migrations ne passent pas sur la base figee : {e.Message}"); }
        var import = await MoteurImport.ImporterAsync(new OptionsImport(bases.ConnexionCopie, bases.ConnexionV3) { SeulementNouveaux = true }, ct);
        if (import.CodeSortie != 0) throw new ErreurTemoins("L'import a sens unique refuse la base figee :" + Environment.NewLine + import.Texte());
        var bilanImport = import.IdImport is null ? "aucun domaine nouveau" : string.Join(", ", import.Domaines.Select(d => $"{d.Domaine} ({import.Tables.Count(t => t.Domaine == d.Domaine)} tables)"));
        noter($"migrations nouvelles : {(jouees.Count == 0 ? "aucune" : string.Join(", ", jouees.Distinct()))} ; import : {bilanImport}");
        if (autrePlan)
        {
            await BasesDuPassage.ExecuterAsync(bases.ConnexionV3, "ALTER DATABASE SCOPED CONFIGURATION SET MAXDOP = 1;", ct);
            await AncienneEstimationAsync(bases, true, ct);
        }
        var dureeBases = chrono.Elapsed;

        await using var app = Serveur(bases.ConnexionCommune);
        await app.StartAsync(ct);
        try
        {
            var adresse = app.Urls.Single();
            noter($"serveur du code {CommitCompile} sur {adresse}");
            using var client = new HttpClient { BaseAddress = new Uri(adresse), Timeout = TimeSpan.FromMinutes(3) };
            client.DefaultRequestHeaders.Add(RoutesIdentite.EnTeteCompte, jeu.Compte);
            var norme = new Normalisation(DateTime.Now, [(bases.V3, "<base V3>"), (bases.Copie, "<base V2>"), (bases.Commune, "<base commune>"), (adresse, "<serveur>")], cles.Neutralises);
            var routes = Decouverte.Routes(app, cles);
            var reponses = new List<Reponse>();
            if (appels is null && Decouverte.RecherchesInconnues(cles).ToList() is { Count: > 0 } inconnues)
                throw new ErreurTemoins($"cles.json (ecrans) demande ce que le serveur ne cherche pas : {string.Join(" ; ", inconnues)}.");
            chrono.Restart();
            var apprises = new HashSet<string>();
            var file = new LinkedList<Appel>(appels ?? Decouverte.Appels(routes, cles, jeu.Greffe));
            while (file.First is { } premier)
            {
                file.RemoveFirst();
                var (reponse, brute) = await AppelerAsync(client, premier.Value, norme, ct);
                // Une requete lourde peut depasser le delai de lecture du serveur (LectureV2, 120 s) sous l'ancienne estimation seulement : ce n'est pas une
                // valeur instable. Elle est redemandee avec l'estimation normale, toujours sur un seul fil ; un second echec reste une difference.
                if (autrePlan && reponse is { Statut: >= 500, Ms: >= DelaiDeLecture })
                {
                    noter($"{premier.Value.Route} : délai SQL dépassé sous l'ancienne estimation ({reponse.Ms / 1000} s), redemandée avec l'estimation normale");
                    await AncienneEstimationAsync(bases, false, ct);
                    (reponse, brute) = await AppelerAsync(client, premier.Value, norme, ct);
                    await AncienneEstimationAsync(bases, true, ct);
                }
                reponses.Add(reponse);
                // A l'enregistrement, la premiere liste non vide d'un ecran genere apprend les fiches et les textes a demander : juste apres elle.
                if (appels is null && premier.Value.Modele == Decouverte.RouteLignes && reponse is { Statut: 200, Vide: false } && apprises.Add(premier.Value.Route))
                    foreach (var suite in Decouverte.Suites(premier.Value, JsonDocument.Parse(brute).RootElement, jeu.Greffe).Reverse()) file.AddFirst(suite);
                if (reponses.Count % 250 == 0) noter($"{reponses.Count} réponses...");
            }
            noter($"{reponses.Count} réponses en {chrono.Elapsed.TotalSeconds:0} s");
            return new(reponses, routes, [.. jouees.Distinct()], bilanImport, dureeBases, chrono.Elapsed);
        }
        finally { await app.StopAsync(CancellationToken.None); }
    }

    /// <summary>Le delai d'une lecture du serveur (LectureV2 : CommandTimeout = 120), en millisecondes.</summary>
    private const int DelaiDeLecture = 120_000;

    private static Task AncienneEstimationAsync(BasesDuPassage bases, bool active, CancellationToken ct) =>
        BasesDuPassage.ExecuterAsync(bases.ConnexionV3, $"ALTER DATABASE SCOPED CONFIGURATION SET LEGACY_CARDINALITY_ESTIMATION = {(active ? "ON" : "OFF")};", ct);

    /// <summary>Les routes du serveur d'ici, sans base : rien n'est appele.</summary>
    public static async Task<IReadOnlyList<RouteDuServeur>> RoutesSansBaseAsync(Cles cles)
    {
        await using var app = Serveur(BasesDuPassage.Connexion("aucune"));
        return Decouverte.Routes(app, cles);
    }

    /// <summary>Le commit que MSBuild inscrit dans la version du serveur ; « reference » pour un code extrait sans depot git.</summary>
    private static string CommitCompile
    {
        get
        {
            var version = System.Diagnostics.FileVersionInfo.GetVersionInfo(typeof(ServeurRig).Assembly.Location).ProductVersion ?? "";
            var plus = version.IndexOf('+', StringComparison.Ordinal);
            return plus < 0 ? "de reference" : version[(plus + 1)..][..Math.Min(8, version.Length - plus - 1)];
        }
    }

    private static async Task<(Reponse, byte[])> AppelerAsync(HttpClient client, Appel a, Normalisation norme, CancellationToken ct)
    {
        using var requete = new HttpRequestMessage(new HttpMethod(a.Verbe), a.Adresse);
        requete.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("*/*"));
        if (a.Corps is not null) requete.Content = new StringContent(a.Corps, Encoding.UTF8, "application/json");
        var (chrono, ms) = (Stopwatch.StartNew(), 0);
        Reponse Rendre(int statut, string? erreur, JsonNode? contenu) => new(a.Modele, a.Route, a.Cle, a.Adresse, a.Corps, statut, erreur, contenu, ms);
        try
        {
            using var r = await client.SendAsync(requete, ct);
            var corps = await r.Content.ReadAsByteArrayAsync(ct);
            ms = (int)chrono.ElapsedMilliseconds;
            var statut = (int)r.StatusCode;
            if (statut >= 400)
            {
                var texte = Encoding.UTF8.GetString(corps);
                return (Rendre(statut, texte.Split('\n')[0].Trim() is { Length: > 0 } ligne ? ligne[..Math.Min(400, ligne.Length)] : r.ReasonPhrase, null), corps);
            }
            return (Rendre(statut, null, norme.Reponse(a.Route, r.Content.Headers.ContentType?.MediaType ?? "", corps)), corps);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            return (Rendre(599, $"sans réponse : {e.Message}", null), []);
        }
    }

    private static WebApplication Serveur(string commune)
    {
        var sql = new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs());
        sql.Remove("Data Source");   // le serveur et la base du greffe viennent du catalogue, comme chez donnees-dev.ps1
        return ServeurRig.Construire(
            ["--environment", "Development", "--contentRoot", AppContext.BaseDirectory, "--urls", "http://127.0.0.1:0"],
            b =>
            {
                b.Logging.ClearProviders();
                b.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:RigV3"] = commune, ["Greffes:Authentification"] = sql.ConnectionString,
                });
            },
            [.. ServeurRig.Decouvrir(typeof(ServeurRig).Assembly), new SansTravailDeFond()]);
    }

    /// <summary>
    /// Les services de fond du serveur (automate des commandes web, analyses, courriels, supervision, chaines) ecrivent a LEUR heure : ils sont
    /// retires, pour que deux passages lisent la meme base et que rien ne parte du poste. Dernier module inscrit : il voit tous les autres.
    /// </summary>
    private sealed class SansTravailDeFond : IModuleServeur
    {
        public void Inscrire(IServiceCollection services, IConfiguration configuration)
        {
            var serveur = typeof(ServeurRig).Assembly;
            foreach (var s in services.Where(s => s.ServiceType == typeof(IHostedService)
                         && (s.ImplementationType?.Assembly ?? s.ImplementationFactory?.Method.Module.Assembly) == serveur).ToList()) services.Remove(s);
        }

        public void Brancher(Microsoft.AspNetCore.Routing.IEndpointRouteBuilder routes) { }
    }
}
