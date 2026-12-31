using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;

namespace RigV3.Bancs;

/// <summary>LES SOURCES DE RIG v2 QU'UN BANC LIT, et leur version. UN seul reglage : la variable RIGV2_SOURCES, un dossier « Source ».
/// Sans elle : la version livree aux greffes, extraite dans D:\Temp\rig-v2-&lt;version&gt; par tests/Communs/preparer-sources-v2.ps1 ; sinon l'historique
/// de D:\RigApplication s'il la connait (Lire et Portant seulement) ; sinon les fichiers de ce dossier, qui suivent la branche de qui l'a mis en place.
/// Le 26/12/2026 ils avaient 1 042 commits de retard (31/08/2026) et sept citations justes sortaient fausses. Chaque banc imprime <see cref="Origine"/>.
/// Un « git archive » n'a pas de version dedans : elle se lit au nom du dossier.</summary>
internal static class SourcesV2
{
    /// <summary>La version de RIG v2 que la V3 reprend. La changer : preparer-sources-v2.ps1, puis relire ce qui a change
    /// (docs/reconstruction/couverture-v2/changements-v2.md). Lue aussi par OracleV2/Directory.Build.props et inventorier_touches_v2.py.</summary>
    public const string VersionLivree = "2026.6.6";

    private const string Depot = @"D:\RigApplication";
    private const string Etiquette = "Release/" + VersionLivree;

    /// <summary>Le dossier choisi ou prepare ; null : la version livree n'est pas extraite sur ce poste.</summary>
    private static readonly string? Prepare =
        Environment.GetEnvironmentVariable("RIGV2_SOURCES") is { Length: > 0 } choisi ? choisi
        : $@"D:\Temp\rig-v2-{VersionLivree}\Source" is var livre && Directory.Exists(livre) ? livre : null;

    /// <summary>L'historique du depot tient lieu de dossier : version livree non extraite, mais connue de git.</summary>
    private static readonly Lazy<bool> ParGit = new(() =>
        Prepare is null && Directory.Exists(Depot) && Git(Depot, "rev-parse", "--verify", "--quiet", Etiquette + "^{commit}") is not null);

    /// <summary>Le dossier « Source » des outils qui veulent de vrais fichiers (compilation d'un temoin, maquettes) ; il peut ne pas exister.</summary>
    public static string Dossier => Prepare ?? Path.Combine(Depot, "Source");

    /// <summary>La version que rend <see cref="Dossier"/>, pour la sortie du banc : « 2026.6.6 », ou la date du dernier commit d'un dossier de travail.</summary>
    public static string VersionDuDossier => Regex.Match(Dossier, @"rig-v2-([\d.]+)[\\/]Source") is { Success: true } m ? m.Groups[1].Value
        : !Directory.Exists(Dossier) ? "absente"
        : Texte(Git(Dossier, "log", "-1", "--date=format:%d/%m/%Y", "--format=%cd %h")) is { Length: > 0 } c ? $"non livrée, dernier commit du {c}" : "inconnue";

    /// <summary>La version lue et son origine, pour la sortie de tout banc qui lit RIG v2.</summary>
    public static string Origine => ParGit.Value ? $"RIG v2 {VersionLivree} (historique de {Depot})" : DuDossier;

    /// <summary>La meme phrase, pour un banc qui ne lit que <see cref="Dossier"/>.</summary>
    public static string DuDossier => $"RIG v2 {VersionDuDossier} ({Dossier})"
        + (VersionDuDossier == VersionLivree ? "" : $" ; ce n'est PAS la version de référence {VersionLivree} : tests/Communs/preparer-sources-v2.ps1");

    /// <summary>Les sources sont-elles la ? Faux : poste sans RIG v2.</summary>
    public static bool Presentes() => ParGit.Value || Directory.Exists(Dossier);

    /// <summary>La derniere etiquette Release/ : celle du serveur de RIG v2 (lecture seule, 20 s au plus), sinon celle du depot du poste, qui date de son
    /// dernier « git fetch ». Le 31/12/2026 le depot s'arretait a la 2026.6.5 ; le serveur avait la 2026.6.6 depuis deux jours. Null : aucune des deux.</summary>
    public static (Version Version, string Lue)? DerniereLivree()
    {
        if (!Directory.Exists(Depot)) return null;
        static Version? Plus(byte[]? sortie) => Regex.Matches(Texte(sortie), @"refs/tags/Release/(\d+\.\d+\.\d+(?:\.\d+)?)(?=\s|\^|$)", RegexOptions.Multiline)
            .Select(m => Version.Parse(m.Groups[1].Value)).Max();
        if (Plus(Git(Depot, "ls-remote", "--tags", "origin", "refs/tags/Release/*")) is { } serveur) return (serveur, "serveur de RIG v2");
        return Plus(Git(Depot, "for-each-ref", "--format=%(refname)", "refs/tags/Release")) is { } poste
            ? (poste, $"{Depot}, serveur injoignable : une plus récente a pu sortir depuis son dernier git fetch") : null;
    }

    /// <summary>Les octets d'un fichier, par son chemin sous « Source » (barres de Windows) ; null : il n'existe pas dans cette version.</summary>
    public static byte[]? Lire(string chemin)
    {
        if (ParGit.Value) return Git(Depot, "show", $"{Etiquette}:Source/{chemin.Replace('\\', '/')}");
        var f = Path.Combine(Dossier, chemin);
        return File.Exists(f) ? File.ReadAllBytes(f) : null;
    }

    /// <summary>Les fichiers .cs qui portent <paramref name="texte"/>, par leur chemin sous « Source » (barres « / »), avec leur contenu.</summary>
    public static IEnumerable<(string Chemin, string Contenu)> Portant(string texte)
    {
        if (!ParGit.Value)
            return Directory.EnumerateFiles(Dossier, "*.cs", SearchOption.AllDirectories)
                .Select(f => (Path.GetRelativePath(Dossier, f).Replace('\\', '/'), File.ReadAllText(f))).Where(f => f.Item2.Contains(texte, StringComparison.Ordinal));
        return Texte(Git(Depot, "-c", "core.quotepath=false", "grep", "-l", "-F", "-z", "-e", texte, Etiquette, "--", "Source/*.cs"))
            .Split('\0', StringSplitOptions.RemoveEmptyEntries)
            .Select(n => n[(Etiquette.Length + ":Source/".Length)..]).Select(n => (n, Texte(Lire(n))));
    }

    private static string Texte(byte[]? octets) => System.Text.Encoding.UTF8.GetString(octets ?? []).TrimEnd('\r', '\n');

    private static byte[]? Git(string dossier, params string[] arguments)
    {
        var info = new ProcessStartInfo("git") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
        foreach (var a in (string[])["-C", dossier, .. arguments]) info.ArgumentList.Add(a);
        // Un serveur qui demande un mot de passe ne doit pas arreter un banc.
        info.Environment["GIT_TERMINAL_PROMPT"] = "0";
        info.Environment["GCM_INTERACTIVE"] = "never";
        try
        {
            using var p = Process.Start(info)!;
            p.ErrorDataReceived += (_, _) => { };
            p.BeginErrorReadLine();
            using var garde = new Timer(_ => { try { p.Kill(true); } catch (InvalidOperationException) { } }, null,
                arguments[0] == "ls-remote" ? 20_000 : Timeout.Infinite, Timeout.Infinite);
            using var sortie = new MemoryStream();
            p.StandardOutput.BaseStream.CopyTo(sortie);
            p.WaitForExit();
            return p.ExitCode == 0 ? sortie.ToArray() : null;
        }
        catch (System.ComponentModel.Win32Exception) { return null; }   // git absent du poste
    }
}
