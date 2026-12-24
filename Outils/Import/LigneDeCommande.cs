using Microsoft.Data.SqlClient;
using RigV3.Base;
using RigV3.Serveur.Import;

namespace RigV3.Import;

/// <summary>La ligne de commande de l'outil (en tete de Program.cs), appelable par le banc sans processus a part.</summary>
public static class LigneDeCommande
{
    /// <param name="regles">Les regles d'import ; null : celles du serveur (le banc passe son domaine d'essai).</param>
    public static async Task<int> ExecuterAsync(string[] args, TextWriter sortie, IReadOnlyList<IReglesImport>? regles = null, CancellationToken ct = default)
    {
        Dictionary<string, string> options;
        try { options = Options(args); }
        catch (ArgumentException e) { sortie.WriteLine(e.Message); return 3; }
        if (options.TryGetValue("fichier-postal", out var postal)) return await FichierPostalAsync(postal, options, sortie, ct);
        if (!options.TryGetValue("v2", out var v2) || !options.TryGetValue("v3", out var v3) || v2.Length == 0 || v3.Length == 0)
        {
            sortie.WriteLine("Usage : RigV3.Import --v2 <chaine de la base V2> --v3 <chaine de la base V3> [--domaines ref,rcs] [--controle-seul] [--refaire] " +
                             "[--lot 10000] [--exploitation]");
            return 3;
        }
        try
        {
            if (string.IsNullOrWhiteSpace(new SqlConnectionStringBuilder(v2).InitialCatalog) || string.IsNullOrWhiteSpace(new SqlConnectionStringBuilder(v3).InitialCatalog))
            {
                sortie.WriteLine("Refuse : --v2 et --v3 doivent nommer leur base (Database=...).");
                return 3;
            }
        }
        catch (ArgumentException e) { sortie.WriteLine($"Chaine de connexion illisible : {e.Message}"); return 3; }
        if (!options.ContainsKey("exploitation") && !(BaseJetable.EstServeurLocal(v2) && BaseJetable.EstServeurLocal(v3)))
        {
            sortie.WriteLine($"Refuse : {new SqlConnectionStringBuilder(v2).DataSource} / {new SqlConnectionStringBuilder(v3).DataSource} n'est pas le " +
                             "serveur de ce poste. L'import d'une base de greffe se lance chez Amitel, avec --exploitation.");
            return 3;
        }
        var lot = 10_000;
        if (options.TryGetValue("lot", out var texteLot) && (!int.TryParse(texteLot, out lot) || lot < 1))
        {
            sortie.WriteLine($"--lot : un nombre de lignes positif attendu (recu « {texteLot} »).");
            return 3;
        }
        if (options.ContainsKey("controle-seul") && options.ContainsKey("refaire"))
        {
            sortie.WriteLine("--controle-seul n'ecrit rien : --refaire n'a pas de sens avec lui.");
            return 3;
        }

        var rapport = await MoteurImport.ImporterAsync(new OptionsImport(v2, v3)
        {
            Domaines = options.TryGetValue("domaines", out var d) ? [.. d.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)] : null,
            ControleSeul = options.ContainsKey("controle-seul"),
            Refaire = options.ContainsKey("refaire"),
            Regles = regles,
            TailleLot = lot,
            Suivre = m => sortie.WriteLine($"{DateTime.Now:HH:mm:ss} {m}"),
        }, ct);
        sortie.WriteLine();
        sortie.WriteLine(rapport.Texte());
        return rapport.CodeSortie;
    }

    /// <summary>« --fichier-postal » : MEDIA_POSTE, lue seulement, dans ref.CommunePostale et ref.VoiePostale. Seule la base ECRITE doit etre sur ce poste.</summary>
    private static async Task<int> FichierPostalAsync(string source, Dictionary<string, string> options, TextWriter sortie, CancellationToken ct)
    {
        if (!options.TryGetValue("v3", out var v3) || options.Keys.Any(o => o is not ("fichier-postal" or "v3" or "exploitation")))
        {
            sortie.WriteLine("Usage : RigV3.Import --fichier-postal <chaine de la base MEDIA_POSTE> --v3 <chaine de la base V3> [--exploitation]");
            return 3;
        }
        try
        {
            if (!options.ContainsKey("exploitation") && !BaseJetable.EstServeurLocal(v3))
            {
                sortie.WriteLine($"Refuse : {new SqlConnectionStringBuilder(v3).DataSource} n'est pas le serveur de ce poste (--exploitation chez Amitel).");
                return 3;
            }
            await using var de = new SqlConnection(source);
            await using var vers = new SqlConnection(v3);
            await de.OpenAsync(ct);
            await vers.OpenAsync(ct);
            var b = await FichierPostal.ReprendreAsync(de, vers, ct);
            sortie.WriteLine($"Fichier postal repris : {b.Communes} noms de commune, {b.Voies} voies, en {b.Duree.TotalSeconds:F0} s.");
            return 0;
        }
        catch (ArgumentException e) { sortie.WriteLine($"Chaine de connexion illisible : {e.Message}"); return 3; }
        catch (Exception e) when (e is SqlException or InvalidOperationException) { sortie.WriteLine($"Reprise annulee, l'ancien fichier reste : {e.Message}"); return 4; }
    }

    private static readonly string[] Drapeaux = ["controle-seul", "refaire", "exploitation"];
    private static readonly string[] AValeur = ["v2", "v3", "domaines", "lot", "fichier-postal"];

    private static Dictionary<string, string> Options(string[] args)
    {
        var options = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var i = 0; i < args.Length; i++)
        {
            var a = args[i];
            if (!a.StartsWith("--", StringComparison.Ordinal)) throw new ArgumentException($"Argument inattendu : « {a} ».");
            var cle = a[2..];
            if (Drapeaux.Contains(cle)) options[cle] = "";
            else if (AValeur.Contains(cle))
            {
                if (i + 1 >= args.Length || args[i + 1].StartsWith("--", StringComparison.Ordinal)) throw new ArgumentException($"--{cle} attend une valeur.");
                options[cle] = args[++i];
            }
            else throw new ArgumentException($"Option inconnue : --{cle} (connues : {string.Join(", ", AValeur.Concat(Drapeaux).Select(x => "--" + x))}).");
        }
        return options;
    }
}
