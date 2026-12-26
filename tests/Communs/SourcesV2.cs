using System.Diagnostics;
using System.IO;

namespace RigV3.Bancs;

/// <summary>LE CODE DE RIG v2 QU'UN BANC CITE (« fichier:ligne »), lu dans la VERSION LIVREE aux greffes et non dans les fichiers du poste.
/// Le dossier D:\RigApplication est partage : sa branche depend de qui l'a mise en place. Le 26/12/2026 il etait 1 042 commits en retard
/// (31/08/2026) et sept citations justes sortaient fausses (SocleDroitsGestesCheck). git rend la version livree sans toucher au dossier.</summary>
internal static class SourcesV2
{
    /// <summary>La version de RIG v2 livree aux greffes, que la V3 reprend (docs/reconstruction/couverture-v2/traitements.md, « Version de reference »).</summary>
    public const string VersionLivree = "origin/Release/2026.6.5";

    private const string Depot = @"D:\RigApplication";

    /// <summary>Un autre dossier « Source », lu tel quel : RIGV3_SOURCES_V2.</summary>
    private static readonly string? Dossier = Environment.GetEnvironmentVariable("RIGV3_SOURCES_V2") is { Length: > 0 } d ? d : null;

    /// <summary>D'ou les sources sont lues, pour la sortie du banc.</summary>
    public static string Origine => Dossier ?? $"{Depot}, {VersionLivree}";

    /// <summary>Les sources sont-elles la ? Faux : poste sans RIG v2. Un depot present SANS la version livree leve : il lui manque un « git fetch »,
    /// et lire les fichiers du dossier a la place rendrait le verdict d'une autre version.</summary>
    public static bool Presentes()
    {
        if (Dossier is not null) return Directory.Exists(Dossier);
        if (!Directory.Exists(Depot)) return false;
        return Git("rev-parse", "--verify", "--quiet", VersionLivree + "^{commit}") is not null ? true
            : throw new InvalidOperationException($"{Depot} ne connait pas {VersionLivree} : git -C {Depot} fetch");
    }

    /// <summary>Les octets d'un fichier, par son chemin sous « Source » (barres de Windows) ; null : il n'existe pas dans cette version.</summary>
    public static byte[]? Lire(string chemin)
    {
        if (Dossier is null) return Git("show", $"{VersionLivree}:Source/{chemin.Replace('\\', '/')}");
        var f = Path.Combine(Dossier, chemin);
        return File.Exists(f) ? File.ReadAllBytes(f) : null;
    }

    /// <summary>Les fichiers .cs qui portent <paramref name="texte"/>, par leur chemin sous « Source » (barres « / »), avec leur contenu.</summary>
    public static IEnumerable<(string Chemin, string Contenu)> Portant(string texte)
    {
        if (Dossier is not null)
            return Directory.EnumerateFiles(Dossier, "*.cs", SearchOption.AllDirectories)
                .Select(f => (Path.GetRelativePath(Dossier, f).Replace('\\', '/'), File.ReadAllText(f))).Where(f => f.Item2.Contains(texte, StringComparison.Ordinal));
        var noms = Git("-c", "core.quotepath=false", "grep", "-l", "-F", "-z", "-e", texte, VersionLivree, "--", "Source/*.cs");
        return System.Text.Encoding.UTF8.GetString(noms ?? []).Split('\0', StringSplitOptions.RemoveEmptyEntries)
            .Select(n => n[(VersionLivree.Length + ":Source/".Length)..]).Select(n => (n, System.Text.Encoding.UTF8.GetString(Lire(n) ?? [])));
    }

    private static byte[]? Git(params string[] arguments)
    {
        var info = new ProcessStartInfo("git") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
        foreach (var a in (string[])["-C", Depot, .. arguments]) info.ArgumentList.Add(a);
        using var p = Process.Start(info)!;
        p.ErrorDataReceived += (_, _) => { };
        p.BeginErrorReadLine();
        using var sortie = new MemoryStream();
        p.StandardOutput.BaseStream.CopyTo(sortie);
        p.WaitForExit();
        return p.ExitCode == 0 ? sortie.ToArray() : null;
    }
}
