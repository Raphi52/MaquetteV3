using System.Text;

namespace RigV3.Reecriture;

/// <summary>Le rapport d'un passage : ce qui est réécrit, ce qui reste à la main (fichier, ligne, raison), ce qui est à relire.</summary>
public sealed class Rapport(Bilan bilan, bool ecrit)
{
    private static string Part(int n, int total) => total == 0 ? "0 %" : $"{100.0 * n / total:0.#} %";

    public string Resume()
    {
        var reecrites = bilan.Lectures.Count(l => l.Reecrite);
        var t = new StringBuilder();
        t.AppendLine($"Tables : {bilan.Correspondance.Tables.Count} à réécrire, {bilan.Correspondance.ALaMain.Count} à la main (découpées ou fusionnées).");
        t.AppendLine($"Lectures « v2.TABLE » du périmètre : {bilan.Lectures.Count} ; réécrites seules {reecrites} ({Part(reecrites, bilan.Lectures.Count)}), listées à la main {bilan.Lectures.Count - reecrites} ({Part(bilan.Lectures.Count - reecrites, bilan.Lectures.Count)}).");
        t.AppendLine($"Fichiers {(ecrit ? "réécrits" : "à réécrire")} : {bilan.Remplacements.Select(r => r.Arbre).Distinct().Count()}, {bilan.Remplacements.Count} corrections, {bilan.Requetes.DistinctBy(r => r.Avant).Count()} requêtes relues après réécriture.");
        t.AppendLine($"À la main : {bilan.ALaMain.Count} endroits. À relire : {bilan.ARelire.Count}. Noms V2 gardés par un alias : {bilan.LecturesGardees.Count}. À vérifier (schéma v2 sans sa table, table sans son schéma) : {bilan.Dynamiques.Count}.");
        t.Append(ecrit ? "Les fichiers sont écrits." : "MODE ESSAI : rien n'est écrit (--ecrire pour appliquer).");
        return t.ToString();
    }

    public string Texte()
    {
        var t = new StringBuilder("# Réécriture V2 → V3\n\n");
        t.Append(Resume()).Append("\n\n");
        foreach (var f in bilan.Correspondance.Fautes) t.Append("- Correspondance : ").Append(f).Append('\n');
        foreach (var (table, raison) in bilan.Correspondance.ALaMain) t.Append("- ").Append(table).Append(" : ").Append(raison).Append('\n');

        t.Append("\n## Par table\n\n| Table V2 | Table V3 | Lectures | Réécrites | À la main |\n|---|---|---:|---:|---:|\n");
        foreach (var g in bilan.Lectures.GroupBy(l => l.Table).OrderBy(g => g.Key, StringComparer.Ordinal))
            t.Append($"| {g.Key} | {(bilan.Correspondance.Tables.TryGetValue(g.Key, out var v) ? v.Cible : "à la main")} | {g.Count()} | {g.Count(l => l.Reecrite)} | {g.Count(l => !l.Reecrite)} |\n");

        var laissees = bilan.Lectures.Where(l => !l.Reecrite).ToList();
        t.Append($"\n## Les lectures « v2.TABLE » laissées ({laissees.Count})\n\n");
        foreach (var l in laissees) t.Append($"- {l.Fichier}:{l.Ligne} — v2.{l.Table} : {l.Raison}\n");
        Liste(t, "À la main : rien n'y a été touché", bilan.ALaMain);
        Liste(t, "Réécrit, à relire", bilan.ARelire);
        Liste(t, "À vérifier : le schéma v2 sans sa table, une table sans son schéma", bilan.Dynamiques);
        Liste(t, "Noms V2 gardés par un alias (rien à faire pour que le code tourne)", bilan.LecturesGardees);
        t.Append("\n## Fichiers\n\n");
        foreach (var g in bilan.Remplacements.GroupBy(r => bilan.Code.Relatif(r.Arbre)).OrderBy(g => g.Key, StringComparer.Ordinal)) t.Append($"- {g.Key} : {g.Count()} corrections\n");
        return t.ToString();
    }

    private static void Liste(StringBuilder t, string titre, List<Constat> constats)
    {
        t.Append($"\n## {titre} ({constats.Count})\n\n");
        foreach (var c in constats) t.Append($"- {c.Fichier}:{c.Ligne} — {c.Raison}{(c.Noms.Length > 0 ? $" [{c.Noms}]" : "")}\n");
    }
}
