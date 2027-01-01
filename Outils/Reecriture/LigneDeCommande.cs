using System.Text;
using RigV3.Serveur.Import;

namespace RigV3.Reecriture;

/// <summary>La ligne de commande de l'outil (en tête de Program.cs), appelable par le banc sans processus à part.</summary>
public static class LigneDeCommande
{
    private const string Usage = "Usage : RigV3.Reecriture --tables T1,T2 | --domaine rcs  [--racine <dépôt>] [--migrations <dossier>] [--modele-cible <fichier.tsv>] [--fusions] [--ecrire] [--rapport <fichier.md>] [--sql <dossier>] [--detail]";

    public static int Executer(string[] args, TextWriter sortie)
    {
        Dictionary<string, string> options;
        try { options = Options(args); }
        catch (ArgumentException e) { sortie.WriteLine(e.Message); sortie.WriteLine(Usage); return 3; }
        if (options.ContainsKey("tables") == options.ContainsKey("domaine")) { sortie.WriteLine(Usage); return 3; }

        var racine = Path.GetFullPath(options.GetValueOrDefault("racine") ?? RacineDuDepot());
        if (!Directory.Exists(racine)) { sortie.WriteLine($"Dossier introuvable : {racine}"); return 3; }
        var migrations = options.GetValueOrDefault("migrations") ?? Path.Combine(racine, "Base", "migrations");
        var modeleCible = options.GetValueOrDefault("modele-cible") ?? Path.Combine(racine, "docs", "reconstruction", "modele-v3", "modele-cible.tsv");
        Correspondance correspondance;
        try
        {
            string[] tables = options.TryGetValue("tables", out var t) ? t.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                : [.. ModeleNeuf.Tables.Where(c => c.Schema.Equals(options["domaine"], StringComparison.OrdinalIgnoreCase)).Select(c => c.V2)];
            if (tables.Length == 0) { sortie.WriteLine($"Aucune table du domaine « {options.GetValueOrDefault("domaine")} » dans la correspondance (Serveur/Import, ModeleNeuf.Tables)."); return 3; }
            var cible = Correspondance.LireModeleCible(modeleCible);
            if (cible is null) sortie.WriteLine($"Modèle cible absent ({modeleCible}) : découpages et fusions sont lus dans la seule carte de l'import.");
            var neuves = Correspondance.LireMigrations(migrations);
            correspondance = Correspondance.De(ModeleNeuf.Tables, tables, neuves, cible, Correspondance.LireVues(migrations, neuves), options.ContainsKey("fusions"));
        }
        catch (ArgumentException e) { sortie.WriteLine(e.Message); return 3; }

        var bilan = Moteur.Executer(CodeCs.Lire(racine), correspondance);
        var ecrire = options.ContainsKey("ecrire");
        if (ecrire) Ecrire(bilan);
        if (options.TryGetValue("sql", out var dossier)) EcrireSql(bilan, dossier);
        var rapport = new Rapport(bilan, ecrire).Texte();
        if (options.TryGetValue("rapport", out var fichier))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(fichier))!);
            File.WriteAllText(fichier, rapport, new UTF8Encoding(false));
        }
        sortie.WriteLine(options.ContainsKey("rapport") && !options.ContainsKey("detail") ? new Rapport(bilan, ecrire).Resume() : rapport);
        // 1 : il reste du travail à la main (listé). Ce n'est pas un échec, mais un enchaînement ne doit pas le croire fini.
        return bilan.ALaMain.Count == 0 ? 0 : 1;
    }

    /// <summary>Écrit chaque fichier changé dans son encodage d'origine (marque UTF-8 comprise) ; le reste du fichier ne bouge pas d'un octet.</summary>
    private static void Ecrire(Bilan bilan)
    {
        foreach (var (arbre, texte) in bilan.Fichiers())
        {
            var marque = File.ReadAllBytes(arbre.FilePath).AsSpan().StartsWith(Encoding.UTF8.Preamble);
            File.WriteAllText(arbre.FilePath, texte, new UTF8Encoding(marque));
        }
    }

    /// <summary>Chaque requête avant et après, pour les jouer contre une base : NNN.avant.sql et NNN.apres.sql.</summary>
    private static void EcrireSql(Bilan bilan, string dossier)
    {
        Directory.CreateDirectory(dossier);
        var n = 0;
        foreach (var r in bilan.Requetes.DistinctBy(r => r.Avant))
        {
            n++;
            File.WriteAllText(Path.Combine(dossier, $"{n:000}.avant.sql"), $"-- {r.Fichier}:{r.Ligne}\r\n{r.Avant}", new UTF8Encoding(false));
            File.WriteAllText(Path.Combine(dossier, $"{n:000}.apres.sql"), $"-- {r.Fichier}:{r.Ligne}\r\n{r.Apres}", new UTF8Encoding(false));
        }
    }

    private static string RacineDuDepot()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d is not null && !Directory.Exists(Path.Combine(d.FullName, "Base", "migrations"))) d = d.Parent;
        return d?.FullName ?? Directory.GetCurrentDirectory();
    }

    private static Dictionary<string, string> Options(string[] args)
    {
        var options = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var i = 0; i < args.Length; i++)
        {
            var nom = args[i].StartsWith("--", StringComparison.Ordinal) ? args[i][2..] : throw new ArgumentException($"« {args[i]} » n'est pas une option.");
            if (nom is "ecrire" or "detail" or "fusions") options[nom] = "";
            else if (nom is "tables" or "domaine" or "racine" or "migrations" or "modele-cible" or "rapport" or "sql")
                options[nom] = i + 1 < args.Length && args[i + 1].Length > 0 ? args[++i] : throw new ArgumentException($"--{nom} : valeur attendue.");
            else throw new ArgumentException($"Option inconnue : --{nom}.");
        }
        return options;
    }
}
