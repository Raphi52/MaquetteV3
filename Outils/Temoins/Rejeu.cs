using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace RigV3.Temoins;

/// <summary>Ce que le code a verifier a donne face aux temoins.</summary>
public sealed record Verdict(FichierTemoins Temoins, ResultatPassage Passage, IReadOnlyList<EcartInscrit> Inscrits, IReadOnlyList<Difference> Expliquees,
                             IReadOnlyList<Difference> NonInscrites, IReadOnlyList<string> Fautes, string? Details, TimeSpan Duree)
{
    public bool Vert => NonInscrites.Count == 0 && Fautes.Count == 0;
    /// <summary>Les reponses du temoin en erreur (400 et plus) : elles ne prouvent rien d'une lecture, elles ne comptent pas comme vertes.</summary>
    public IReadOnlyList<Reponse> EnErreur => [.. Temoins.Reponses.Where(r => r.Statut >= 400)];
    public int Comparees => Temoins.Reponses.Count - EnErreur.Count;
}

/// <summary>LE REJEU : les temoins du jour (enregistres s'il le faut), puis le code compile ici sur la meme base figee, reponse par reponse.</summary>
public static class Rejeu
{
    public static string FichierEcarts => Path.Combine(Passage.Racine, "docs", "reconstruction", "modele-v3", "temoins.md");

    public static async Task<Verdict> VerifierAsync(Action<string> noter)
    {
        var chrono = Stopwatch.StartNew();
        var inscrits = Comparaison.LireEcarts(File.ReadAllText(FichierEcarts));   // un tableau illisible se dit avant dix minutes de passage
        var jeu = JeuFige.Lire();
        var cles = Cles.Lire();
        var temoins = await Reference.DuJourAsync(jeu, cles, refaire: false, noter);
        var passage = await Passage.JouerAsync(jeu, cles, [.. temoins.Reponses.Select(r => r.Appel)], autrePlan: false, noter);
        if (DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) != temoins.EnTete.Jour)
            throw new ErreurTemoins("Le rejeu a passé minuit : ses réponses ne sont pas du jour des témoins. Relancer.");
        var differences = temoins.Reponses.Zip(passage.Reponses).SelectMany(p => Comparaison.Comparer(p.First, p.Second, cles.OrdreLibre)).ToList();
        var (nonInscrites, fautes) = Comparaison.Trier(differences, inscrits);
        var details = differences.Count == 0 ? null : EcrireDetails("ecarts", differences);
        return new(temoins, passage, inscrits, [.. differences.Except(nonInscrites)], nonInscrites, fautes, details, chrono.Elapsed);
    }

    /// <summary>Les valeurs avant et apres, HORS du depot et de la console : ce sont des donnees de personnes.</summary>
    public static string EcrireDetails(string quoi, IReadOnlyList<Difference> differences)
    {
        var chemin = Path.Combine(JeuFige.Dossier, $"{quoi}-{DateTime.Now:yyyyMMdd-HHmmss}.md");
        var t = new StringBuilder();
        foreach (var g in differences.GroupBy(d => d.Route))
        {
            t.AppendLine($"## {g.Key}").AppendLine();
            foreach (var d in g) t.AppendLine($"- {d.Cle} — `{d.Endroit}` : {d.Nature}\n  - avant : {Court(d.Avant)}\n  - après : {Court(d.Apres)}");
            t.AppendLine();
        }
        File.WriteAllText(chemin, t.ToString());
        return chemin;
        static string Court(string v) => v.Length <= 2000 ? v : v[..2000] + $"… ({v.Length} caractères)";
    }

    /// <summary>Route, cle et champ, sans les valeurs : une ligne par champ, avec le nombre de valeurs et le premier endroit.</summary>
    public static string Resumer(IReadOnlyList<Difference> differences, int max = 60)
    {
        var groupes = differences.GroupBy(d => (d.Route, d.Champ, d.Nature)).ToList();
        var t = new StringBuilder();
        foreach (var g in groupes.Take(max))
            t.AppendLine($"  {g.Key.Route} | {string.Join(", ", g.Select(d => d.Cle).Distinct().Take(3))}{(g.Select(d => d.Cle).Distinct().Skip(3).Any() ? "..." : "")} | {g.Key.Champ} : " +
                         $"{g.Key.Nature}, {g.Count()} fois ; d'abord en {g.First().Endroit}");
        if (groupes.Count > max) t.AppendLine($"  ... et {groupes.Count - max} autre(s) champ(s)");
        return t.ToString();
    }
}
