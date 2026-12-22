using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using RigV3.Base;
using RigV3.Temoins;

// ============================================================
// LES REPONSES TEMOINS DU SERVEUR (lot 13 du plan plan-ed72ac5b, 21/12/2026) : le filet du changement de base. Mode d'emploi, ecarts voulus et
// part des routes couvertes : docs/reconstruction/modele-v3/temoins.md. Le banc : .\tests.ps1 Temoins (il enregistre seul les temoins du jour).
//
//   RigV3.Temoins figer [--fichier <json de donnees-dev>] [--garder]
//       la base figee, une seule fois par poste (36 minutes) : un jeu neuf et a part, prepare par l'Outils\Repetition DU CODE DE REFERENCE
//       (donnees-dev : RIG_DEV est LUE, comme pour les donnees de dev), puis ses trois bases sauvegardees et supprimees. --fichier : trois
//       bases deja preparees par ce code (gardees) ; --garder : garder les neuves.
//   RigV3.Temoins enregistrer [--commit HEAD]
//       change LE CODE DE REFERENCE (reference.json) et enregistre ses temoins ; ecrit la liste des routes (routes.tsv).
//   RigV3.Temoins routes
//       les routes que le serveur d'ici publie, et ce que les temoins en font. Sans base.
//   RigV3.Temoins comparer <passage> <passage>
//       deux passages gardes, sans rien rejouer : les differences, avant tout ecart inscrit.
//   RigV3.Temoins passer --vers <fichier> [--comme <fichier>] [--autre-plan]
//       un passage du code compile avec cet outil (Reference.cs le lance sur le code de reference).
// Code de sortie : 0 fait ; 1 arrete, avec la raison ; 2 commande mal formee. Tout s'ecrit sur le SQL Server Docker du poste, jamais ailleurs.
// ============================================================

Console.OutputEncoding = Encoding.UTF8;
void Noter(string l) => Console.WriteLine($"{DateTime.Now:HH:mm:ss} {l}");
string? Valeur(string option) => Array.IndexOf(args, "--" + option) is var i and >= 0 && i + 1 < args.Length ? args[i + 1] : null;
bool Drapeau(string option) => args.Contains("--" + option);

try
{
    switch (args.FirstOrDefault())
    {
        case "figer": await FigerAsync(Valeur("fichier"), Drapeau("garder")); return 0;
        case "enregistrer":
        {
            var commit = await Reference.FixerCommitAsync(Valeur("commit") ?? "HEAD");
            var t = await Reference.DuJourAsync(JeuFige.Lire(), Cles.Lire(), refaire: true, Noter);
            File.WriteAllText(Path.Combine(Reference.DossierOutil, "routes.tsv"), Couverture.Tableau(t));
            Noter($"témoins de {commit[..8]} enregistrés. {Couverture.Phrase(t)}");
            return 0;
        }
        case "passer" when Valeur("vers") is { } vers:
        {
            var jeu = JeuFige.Lire();
            var appels = Valeur("comme") is { } comme ? FichierTemoins.Lire(comme).Reponses.Select(r => r.Appel).ToList() : null;
            var jour = DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            var p = await Passage.JouerAsync(jeu, Cles.Lire(), appels, Drapeau("autre-plan"), Noter);
            // Minuit passe pendant les appels : le jour de FIN, que Reference.cs refuse.
            if (DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) != jour) jour = "a cheval sur minuit";
            new FichierTemoins(new(jeu.Id, jour, p.Routes, p.MigrationsJouees, p.Import, p.DureeBases.TotalSeconds, p.DureeAppels.TotalSeconds), p.Reponses).Ecrire(vers);
            return 0;
        }
        case "comparer" when args.Length == 3:
        {
            var (avant, apres) = (FichierTemoins.Lire(args[1]), FichierTemoins.Lire(args[2]));
            var differences = avant.Reponses.Zip(apres.Reponses).SelectMany(p => Comparaison.Comparer(p.First, p.Second, Cles.Lire().OrdreLibre)).ToList();
            Console.WriteLine(differences.Count == 0 ? $"{avant.Reponses.Count} réponses identiques." : $"{differences.Count} différence(s), détails dans {Rejeu.EcrireDetails("ecarts", differences)}\n{Rejeu.Resumer(differences)}");
            return differences.Count == 0 ? 0 : 1;
        }
        case "routes":
        {
            var cles = Cles.Lire();
            foreach (var r in await Passage.RoutesSansBaseAsync(cles)) Console.WriteLine($"{(r.Lecture ? r.Raison is null ? "appelée " : "écartée " : "écriture")}  {r.Modele}{(r is { Lecture: true, Raison: { } x } ? "  — " + x : "")}");
            foreach (var c in Decouverte.CriteresSansValeur(cles)) Console.WriteLine($"critère sans valeur  {c}");
            foreach (var c in Decouverte.RecherchesInconnues(cles)) Console.WriteLine($"recherche inconnue du serveur  {c}");
            return 0;
        }
        default:
            Console.Error.WriteLine("Usage : RigV3.Temoins figer [--fichier <json>] [--garder] | enregistrer [--commit HEAD] | routes | comparer <passage> <passage> | passer --vers <fichier> [--comme <fichier>] [--autre-plan]");
            return 2;
    }
}
catch (ErreurTemoins e) { Console.Error.WriteLine("Arrêté : " + e.Message); return 1; }

// ------------------------------------------------------------ LA BASE FIGEE

async Task FigerAsync(string? fichier, bool garder)
{
    var (neuves, commit) = (fichier is null, Reference.LireCommit());
    var dev = LireDonneesDev(Environment.GetEnvironmentVariable("RIGV3_DONNEES_DEV") is { Length: > 0 } f ? f
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RigV3", "donnees-dev.json"));
    if (fichier is null)
    {
        // Pourquoi pas une sauvegarde de la base V3 de dev elle-meme : les lots y posent des migrations encore en cours, et l'application y ecrit des
        // lignes (82 tables le 21/12/2026) que la copie V2 n'a pas ; un domaine importe depuis cette copie les perdrait, et chaque lot verrait de
        // faux ecarts. Ni la copie V2 de dev : le transfert la refuse quand RIG_DEV a recu des tables depuis (reprise.md). Donc un jeu neuf, a part.
        // Par le code DE REFERENCE, pas celui d'ici : une base deja passee par une migration ou un import a verifier ne les rejouerait jamais, et
        // le code de reference ne la lirait plus. Il a aussi encore l'outil de preparation, le jour ou le depot ne l'a plus (lot 10).
        var preparation = Path.Combine(JeuFige.Dossier, "preparation");
        var code = Path.Combine(preparation, $"code-{commit[..8]}");
        await Reference.ExtraireAsync(commit, code);
        fichier = Path.Combine(preparation, $"jeu-{DateTime.Now:yyyyMMdd-HHmmss}.json");
        var (retour, sortie) = await Reference.LancerAsync("dotnet", ["run", "--project", Path.Combine(code, "Outils", "Repetition", "RigV3.Repetition.csproj"), "--",
            "donnees-dev", "--greffe", dev.GetProperty("greffe").GetString()!, "--fichier", fichier, "--rapport", preparation],
            l => { if (!l.Contains("warning", StringComparison.Ordinal)) Noter(l); });
        if (retour != 0) throw new ErreurTemoins($"La préparation de la base V3 neuve a échoué (code {retour}) :{Environment.NewLine}{sortie}");
        Directory.Delete(code, true);
    }
    var d = LireDonneesDev(fichier);
    string Lu(string nom) => d.GetProperty(nom).GetString()!;
    var id = DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
    async Task<string> Garder(string cle, string role)
    {
        var bak = await Sauvegardes.SauvegarderAsync(Lu(cle), $"rigv3_temoins_{id}_{role}", CancellationToken.None);
        Noter($"{Lu(cle)} sauvegardée : {bak}");
        return bak;
    }
    new JeuFige(id, DateTime.Now, commit, Lu("greffe"), dev.GetProperty("nomGreffe").GetString()!, Lu("compte"), Lu("copie"),
        await Garder("copie", "v2"), await Garder("baseV3", "v3"), await Garder("commune", "commune")).Ecrire();
    Noter($"base figée {id} prête, agent {Lu("compte")}");
    if (!neuves || garder) return;
    await using var master = new SqlConnection(BasesDuPassage.Connexion("master"));
    await master.OpenAsync();
    foreach (var nom in new[] { "commune", "baseV3", "copie" }) await BaseJetable.SupprimerAvecInstantanesAsync(master, Lu(nom));
    Noter("bases de préparation supprimées");
}

static JsonElement LireDonneesDev(string chemin) => File.Exists(chemin) ? JsonDocument.Parse(File.ReadAllText(chemin)).RootElement
    : throw new ErreurTemoins($"{chemin} manque : préparer les données de développement (.\\donnees-dev.ps1).");
