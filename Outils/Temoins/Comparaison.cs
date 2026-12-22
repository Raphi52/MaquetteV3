using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace RigV3.Temoins;

/// <summary>Une difference. <paramref name="Champ"/> : son nom sans rang (« lignes[].nom »), celui qu'un ecart inscrit porte ;
/// <paramref name="Endroit"/> : ou, dans cette reponse (« lignes[id=4711].nom »).</summary>
public sealed record Difference(string Route, string Cle, string Champ, string Endroit, string Nature, string Avant, string Apres);

/// <summary>Un ecart VOULU, une ligne du tableau de temoins.md. <paramref name="AuPlus"/> : le nombre de valeurs qu'il couvre, pas une de plus :
/// une regression sur le meme champ, plus tard, ne se cache pas derriere lui.</summary>
public sealed record EcartInscrit(string Route, string Cle, string Champ, int AuPlus, string Raison, string Lot);

public static partial class Comparaison
{
    /// <summary>Le champ d'un changement de statut HTTP.</summary>
    public const string Statut = "(statut)";
    /// <summary>Prefixe du champ d'une liste dont seul l'ordre a change.</summary>
    public const string Ordre = "(ordre) ";

    /// <summary>« * » en fin de route d'une regle de cles.json : toutes celles qui commencent ainsi. Un ecart inscrit, lui, nomme SA route.</summary>
    public static bool RouteConvient(string motif, string route)
        => motif.EndsWith('*') ? route.StartsWith(motif[..^1], StringComparison.Ordinal) : motif == route;

    public static IReadOnlyList<Difference> Comparer(Reponse temoin, Reponse rejeu, IReadOnlyList<Cles.Regle> ordreLibre)
    {
        var trouvees = new List<Difference>();
        void Noter(string champ, string endroit, string nature, string avant, string apres)
            => trouvees.Add(new(temoin.Route, temoin.Cle, champ, endroit, nature, avant, apres));
        if (temoin.Statut != rejeu.Statut)
            Noter(Statut, Statut, "statut changé", $"{temoin.Statut} {temoin.Erreur}".Trim(), $"{rejeu.Statut} {rejeu.Erreur}".Trim());
        else
            Noeuds(temoin.Contenu, rejeu.Contenu, "", "", Noter, champ => ordreLibre.Any(r => r.Champ == champ && RouteConvient(r.Route, temoin.Route)));
        return trouvees;
    }

    private delegate void Note(string champ, string endroit, string nature, string avant, string apres);

    private static void Noeuds(JsonNode? a, JsonNode? b, string champ, string endroit, Note noter, Func<string, bool> sansOrdre)
    {
        if (a is JsonObject oa && b is JsonObject ob)
        {
            foreach (var nom in oa.Select(p => p.Key).Union(ob.Select(p => p.Key)))
            {
                var (c, e) = champ.Length == 0 ? (nom, nom) : ($"{champ}.{nom}", $"{endroit}.{nom}");
                if (!ob.ContainsKey(nom)) noter(c, e, "champ absent", Montrer(oa[nom]), "");
                else if (!oa.ContainsKey(nom)) noter(c, e, "champ ajouté", "", Montrer(ob[nom]));
                else Noeuds(oa[nom], ob[nom], c, e, noter, sansOrdre);
            }
        }
        else if (a is JsonArray ta && b is JsonArray tb) Listes(ta, tb, champ + "[]", endroit, noter, sansOrdre);
        else if (Forme(a) != Forme(b)) noter(champ.Length == 0 ? "(réponse)" : champ, endroit.Length == 0 ? "(réponse)" : endroit, "valeur changée", Montrer(a), Montrer(b));
    }

    /// <summary>
    /// Deux listes. Leurs elements s'apparient par leur identifiant (« id », « numero »... unique dans les deux), sinon par leur contenu entier,
    /// puis par leur rang pour ceux qui restent en meme nombre : une ligne perdue se dit « ligne absente », pas « tout a change apres elle ».
    /// </summary>
    private static void Listes(JsonArray a, JsonArray b, string champ, string endroit, Note noter, Func<string, bool> sansOrdre)
    {
        if (a.Count == b.Count && a.Zip(b).All(p => Forme(p.First) == Forme(p.Second))) return;
        var cle = Identifiant(a, b);
        string Repere(JsonNode? n, int rang) => cle is null ? $"{endroit}[{rang}]" : $"{endroit}[{cle}={Montrer(n![cle])}]";
        var paires = new List<(int A, int B)>();
        var libresB = Enumerable.Range(0, b.Count).GroupBy(i => cle is null ? Forme(b[i]) : Forme(b[i]![cle])).ToDictionary(g => g.Key, g => new Queue<int>(g));
        var seulsA = new List<int>();
        for (var i = 0; i < a.Count; i++)
            if (libresB.TryGetValue(cle is null ? Forme(a[i]) : Forme(a[i]![cle]), out var file) && file.Count > 0) paires.Add((i, file.Dequeue()));
            else seulsA.Add(i);
        var seulsB = libresB.Values.SelectMany(q => q).Order().ToList();
        // Sans identifiant, autant d'elements seuls de chaque cote : la meme ligne, changee.
        if (cle is null && seulsA.Count == seulsB.Count)
        {
            foreach (var (i, j) in seulsA.Zip(seulsB)) Noeuds(a[i], b[j], champ, Repere(a[i], i), noter, sansOrdre);
            paires.AddRange(seulsA.Zip(seulsB));
        }
        else
        {
            foreach (var i in seulsA) noter(champ, Repere(a[i], i), "ligne absente", Montrer(a[i]), "");
            foreach (var j in seulsB) noter(champ, Repere(b[j], j), "ligne ajoutée", "", Montrer(b[j]));
        }
        if (cle is not null) foreach (var (i, j) in paires) Noeuds(a[i], b[j], champ, Repere(a[i], i), noter, sansOrdre);
        if (sansOrdre(champ)) return;
        var rangs = paires.OrderBy(p => p.A).Select(p => p.B).ToList();
        var premier = Enumerable.Range(1, Math.Max(0, rangs.Count - 1)).FirstOrDefault(i => rangs[i] < rangs[i - 1]);
        if (premier > 0) noter(Ordre + champ, $"{endroit}[{premier}]", "ordre changé", $"{rangs.Count} lignes communes", "dans un autre ordre");
    }

    private static string? Identifiant(JsonArray a, JsonArray b)
        => new[] { "id", "guid", "numero", "code", "cle" }.FirstOrDefault(nom => new[] { a, b }.All(t => t.Count > 0
               && t.All(n => n is JsonObject o && o[nom] is JsonValue) && t.Select(n => Forme(n![nom])).Distinct().Count() == t.Count));

    private static string Forme(JsonNode? n) => n?.ToJsonString() ?? "null";

    private static string Montrer(JsonNode? n) => n is JsonValue v && v.GetValueKind() == JsonValueKind.String ? v.GetValue<string>() : Forme(n);

    // ------------------------------------------------------------ LES ECARTS INSCRITS

    /// <summary>Le titre de la section de temoins.md qui porte le tableau des ecarts voulus.</summary>
    public const string TitreEcarts = "## Écarts inscrits";

    /// <summary>Les lignes du tableau : | route | clé | champ | au plus | raison | lot |. Une ligne incomplete est une erreur, pas un ecart ignore.</summary>
    public static IReadOnlyList<EcartInscrit> LireEcarts(string markdown)
    {
        var debut = markdown.IndexOf(TitreEcarts, StringComparison.Ordinal);
        if (debut < 0) throw new ErreurTemoins($"temoins.md : la section « {TitreEcarts} » manque.");
        var section = markdown[(debut + TitreEcarts.Length)..];
        var fin = section.IndexOf("\n## ", StringComparison.Ordinal);
        if (fin >= 0) section = section[..fin];
        var lignes = section.Split('\n').Select(l => l.Trim()).Where(l => l.StartsWith('|')).Skip(2).ToList();
        return [.. lignes.Select(l =>
        {
            var c = l.Trim('|').Split(" | ").Select(x => x.Trim().Trim('`').Trim()).ToArray();
            if (c.Length != 6 || c.Any(x => x.Length == 0) || !int.TryParse(c[3], out var auPlus) || auPlus < 1)
                throw new ErreurTemoins($"temoins.md, écart inscrit illisible (route | clé | champ | au plus | raison | lot, tous remplis) : {l}");
            if (c[0].Contains('*')) throw new ErreurTemoins($"temoins.md : un écart nomme UNE route, sans « * » : {l}");
            return new EcartInscrit(c[0], c[1], c[2], auPlus, c[4], c[5]);
        })];
    }

    /// <summary>Les differences que rien n'explique, et les ecarts inscrits qui ne servent plus.</summary>
    public static (IReadOnlyList<Difference> NonInscrites, IReadOnlyList<string> Fautes) Trier(IReadOnlyList<Difference> differences, IReadOnlyList<EcartInscrit> inscrits)
    {
        var restent = differences.ToList();
        var fautes = new List<string>();
        foreach (var e in inscrits)
        {
            var siennes = restent.Where(d => d.Route == e.Route && (e.Cle == "*" || d.Cle == e.Cle) && d.Champ == e.Champ).ToList();
            if (siennes.Count == 0) fautes.Add($"écart inscrit devenu inutile, à retirer de temoins.md : {e.Route} | {e.Cle} | {e.Champ} ({e.Lot} : {e.Raison})");
            else if (siennes.Count > e.AuPlus) fautes.Add($"écart inscrit dépassé : {e.Route} | {e.Cle} | {e.Champ} couvre {e.AuPlus} valeur(s), {siennes.Count} diffèrent ({e.Lot})");
            else foreach (var d in siennes) restent.Remove(d);
        }
        return (restent, fautes);
    }
}
