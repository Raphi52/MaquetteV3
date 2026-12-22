using System.Diagnostics;
using System.Formats.Tar;
using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace RigV3.Temoins;

/// <summary>Les reponses d'un passage, gardees hors du depot (une ligne JSON par reponse, compressees).</summary>
public sealed record FichierTemoins(EnTeteTemoins EnTete, IReadOnlyList<Reponse> Reponses)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public void Ecrire(string chemin)
    {
        var provisoire = chemin + ".partiel";
        using (var f = new StreamWriter(new GZipStream(File.Create(provisoire), CompressionLevel.Fastest), new UTF8Encoding(false)))
        {
            f.WriteLine(JsonSerializer.Serialize(EnTete, Json));
            foreach (var r in Reponses) f.WriteLine(JsonSerializer.Serialize(r, Json));
        }
        File.Move(provisoire, chemin, overwrite: true);   // un passage coupe ne laisse pas un temoin tronque
    }

    public static FichierTemoins Lire(string chemin)
    {
        using var f = new StreamReader(new GZipStream(File.OpenRead(chemin), CompressionMode.Decompress), Encoding.UTF8);
        var enTete = JsonSerializer.Deserialize<EnTeteTemoins>(f.ReadLine()!, Json)!;
        var reponses = new List<Reponse>();
        while (f.ReadLine() is { } ligne) reponses.Add(JsonSerializer.Deserialize<Reponse>(ligne, Json)!);
        return new(enTete, reponses);
    }
}

/// <param name="Jour">Le jour des reponses (« 2026-12-21 ») : elles ne valent que ce jour-la (retards, listes filtrees sur la date).</param>
public sealed record EnTeteTemoins(string Jeu, string Jour, IReadOnlyList<RouteDuServeur> Routes, IReadOnlyList<string> Migrations, string Import, double SecondesBases, double SecondesAppels);

/// <summary>
/// LES TEMOINS DU JOUR. Beaucoup de lectures dependent de la date (retards, « aujourd'hui - 2 jours », audiences a venir) : une reponse gardee
/// hier est fausse aujourd'hui sans que rien n'ait change. Ce qui est garde n'est donc pas une photo unique mais LE CODE DE REFERENCE (le
/// commit de reference.json) et LA BASE FIGEE ; la photo du jour se refait seule, au premier banc du jour, a partir d'eux.
///  - Le code de reference est extrait du depot (git archive) hors de lui, avec CET outil pose dessus : les deux passages (reference et code a
///    verifier) appellent, neutralisent et comparent de la meme facon.
///  - Il est joue DEUX fois, la seconde avec d'autres choix de SQL Server : ce qui differe alors ne vient d'aucun changement. Un champ
///    instable que cles.json ne nomme pas arrete l'enregistrement.
/// </summary>
public static class Reference
{
    public static string DossierOutil => Path.Combine(Passage.Racine, "Outils", "Temoins");
    private static string FichierReference => Path.Combine(DossierOutil, "reference.json");

    private sealed record Commit(string commit);

    public static string LireCommit() => File.Exists(FichierReference)
        ? JsonSerializer.Deserialize<Commit>(File.ReadAllText(FichierReference))!.commit
        : throw new ErreurTemoins($"{FichierReference} manque : enregistrer d'abord (enregistrer).");

    public static async Task<string> FixerCommitAsync(string designation)
    {
        var (code, sortie) = await LancerAsync("git", ["-C", Passage.Racine, "rev-parse", "--verify", designation + "^{commit}"]);
        if (code != 0) throw new ErreurTemoins($"Commit inconnu du depot : {designation}.");
        var commit = sortie.Trim();
        File.WriteAllText(FichierReference, JsonSerializer.Serialize(new Commit(commit), JeuFige.Json) + Environment.NewLine);
        return commit;
    }

    /// <summary>L'empreinte de l'outil (ses sources et cles.json) : une regle changee refait les temoins, jamais comparer deux regles.</summary>
    private static string EmpreinteOutil()
    {
        var sources = Directory.GetFiles(DossierOutil).Where(f => Path.GetExtension(f) is ".cs" or ".csproj" || Path.GetFileName(f) == "cles.json").Order(StringComparer.OrdinalIgnoreCase);
        // Fins de ligne en LF : la meme empreinte quel que soit le reglage git du poste.
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Concat(sources.Select(f => File.ReadAllText(f).Replace("\r\n", "\n", StringComparison.Ordinal))))))[..8].ToLowerInvariant();
    }

    /// <summary>Les temoins du jour ; enregistres maintenant s'ils manquent (<paramref name="refaire"/> : meme s'ils sont la).</summary>
    public static async Task<FichierTemoins> DuJourAsync(JeuFige jeu, Cles cles, bool refaire, Action<string> noter)
    {
        var commit = LireCommit();
        var version = $"{commit[..8]}-{EmpreinteOutil()}";
        var jour = DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var fichier = Path.Combine(JeuFige.Dossier, $"temoins-{version}-{jour}.jsonl.gz");
        Directory.CreateDirectory(JeuFige.Dossier);
        // Deux lots qui verifient en meme temps : le second attend les temoins du premier, il ne les refait pas.
        await using var verrou = await VerrouAsync(noter);
        if (File.Exists(fichier) && !refaire && FichierTemoins.Lire(fichier) is { } prets && prets.EnTete.Jeu == jeu.Id) return prets;

        noter($"témoins du {jour} à enregistrer avec le code de référence {commit[..8]} (deux passages)");
        var outil = await ConstruireAsync(commit, version, noter);
        var essais = new[] { "a", "b" }.Select(x => Path.Combine(JeuFige.Dossier, $"passage-{version}-{x}.jsonl.gz")).ToArray();
        await PasserAsync(outil, ["passer", "--vers", essais[0]], noter);
        await PasserAsync(outil, ["passer", "--vers", essais[1], "--comme", essais[0], "--autre-plan"], noter);
        var (premier, second) = (FichierTemoins.Lire(essais[0]), FichierTemoins.Lire(essais[1]));
        if (premier.EnTete.Jour != jour || second.EnTete.Jour != jour) throw new ErreurTemoins("L'enregistrement a passé minuit : ses deux passages ne sont pas du même jour. Relancer.");
        var instables = premier.Reponses.Zip(second.Reponses).SelectMany(p => Comparaison.Comparer(p.First, p.Second, cles.OrdreLibre)).ToList();
        if (instables.Count > 0)
        {
            var details = Rejeu.EcrireDetails("instables", instables);
            throw new ErreurTemoins($"Le code de référence ne rend pas deux fois la même chose : {instables.Count} valeur(s) instable(s). Chercher pourquoi, puis nommer le champ " +
                $"dans cles.json (neutralises ou ordreLibre) avec sa raison. Détails : {details}{Environment.NewLine}" + Rejeu.Resumer(instables));
        }
        File.Move(essais[0], fichier, overwrite: true);
        File.Delete(essais[1]);
        // Des donnees de personnes : rien ne reste ici plus de sept jours, sauf la base figee (jeu.json).
        foreach (var ancien in new[] { "temoins-*.jsonl.gz", "passage-*.jsonl.gz", "ecarts-*.md", "instables-*.md" }.SelectMany(motif => Directory.GetFiles(JeuFige.Dossier, motif))
                     .Where(f => f != fichier && File.GetLastWriteTime(f) < DateTime.Now.AddDays(-7))) File.Delete(ancien);
        return FichierTemoins.Lire(fichier);
    }

    private static async Task<FileStream> VerrouAsync(Action<string> noter)
    {
        var chemin = Path.Combine(JeuFige.Dossier, "enregistrement.verrou");
        for (var essai = 0; ; essai++)
        {
            try { return new FileStream(chemin, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
            catch (IOException) when (essai < 1200)
            {
                if (essai == 0) noter("un autre fil enregistre les témoins : j'attends les siens");
                await Task.Delay(3000);
            }
        }
    }

    /// <summary>Le code du commit, extrait hors du depot, avec cet outil dessus ; construit une fois par commit et par version de l'outil.</summary>
    private static async Task<string> ConstruireAsync(string commit, string version, Action<string> noter)
    {
        var dossier = Path.Combine(JeuFige.Dossier, "code-" + version);
        var dll = Path.Combine(dossier, "sortie", "RigV3.Temoins.dll");
        if (File.Exists(dll)) return dll;
        foreach (var ancien in Directory.GetDirectories(JeuFige.Dossier, "code-*")) Directory.Delete(ancien, true);
        noter($"code de référence extrait et construit dans {dossier}");
        await ExtraireAsync(commit, dossier);
        var pose = Path.Combine(dossier, "Outils", "Temoins");
        if (Directory.Exists(pose)) Directory.Delete(pose, true);
        Directory.CreateDirectory(pose);
        foreach (var f in Directory.GetFiles(DossierOutil)) File.Copy(f, Path.Combine(pose, Path.GetFileName(f)));
        var (code, sortie) = await LancerAsync("dotnet", ["build", Path.Combine(pose, "RigV3.Temoins.csproj"), "--nologo", "-v:q", "-clp:ErrorsOnly", "-o", Path.Combine(dossier, "sortie")]);
        if (code == 0) return dll;
        Directory.Delete(dossier, true);
        throw new ErreurTemoins($"L'outil ne se construit pas sur le code de référence {commit[..8]} (l'interface du serveur a-t-elle changé ? enregistrer une nouvelle référence) :{Environment.NewLine}{sortie}");
    }

    /// <summary>Le code d'un commit, sans ce que le serveur ne compile pas : 100 Mo d'images de documentation en moins.</summary>
    internal static async Task ExtraireAsync(string commit, string dossier)
    {
        Directory.CreateDirectory(dossier);
        var archive = Path.Combine(dossier, "code.tar");
        var (code, sortie) = await LancerAsync("git", ["-C", Passage.Racine, "archive", "--format=tar", $"--output={archive}", commit, "--", ".",
            ":(exclude)docs", ":(exclude)tests", ":(exclude)web", ":(exclude)wwwroot"]);
        if (code != 0) throw new ErreurTemoins($"git archive {commit} : {sortie.Trim()}");
        await TarFile.ExtractToDirectoryAsync(archive, dossier, overwriteFiles: true);
        File.Delete(archive);
    }

    private static async Task PasserAsync(string dll, string[] arguments, Action<string> noter)
    {
        var (code, sortie) = await LancerAsync("dotnet", [dll, .. arguments], l => noter("  référence : " + l));
        if (code != 0) throw new ErreurTemoins($"Le passage de référence s'est arrêté (code {code}) :{Environment.NewLine}{sortie}");
    }

    internal static async Task<(int Code, string Sortie)> LancerAsync(string programme, string[] arguments, Action<string>? suivre = null)
    {
        var info = new ProcessStartInfo(programme) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8 };
        foreach (var a in arguments) info.ArgumentList.Add(a);
        using var p = new Process { StartInfo = info };
        var lignes = new StringBuilder();
        void Recevoir(string? l) { if (l is null) return; lock (lignes) lignes.AppendLine(l); suivre?.Invoke(l); }
        p.OutputDataReceived += (_, e) => Recevoir(e.Data);
        p.ErrorDataReceived += (_, e) => Recevoir(e.Data);
        p.Start();
        p.BeginOutputReadLine();
        p.BeginErrorReadLine();
        await p.WaitForExitAsync();
        return (p.ExitCode, lignes.ToString());
    }
}
