using System.Text;

namespace RigV3Desktop;

// Comparer ce qui est tape a ce qui est ecrit, comme un humain le lit (accents, casse,
// separateurs ignores ; mots dans n'importe quel ordre). Partie autonome de la palette
// (Metier/RecherchePalette.cs) : la recherche dans l'arbre (RechercheArbre) la partage,
// et un banc peut l'embarquer sans le reste de la palette.
public static partial class RecherchePalette
{
    // ---------------------------------------------------------------- comparer

    /// <summary>
    /// Comme un humain lit un numero ou un nom : sans accents, sans casse, sans
    /// separateurs. « 318 552 004 », « 318.552.004 » et « 318552004 » sont le
    /// meme SIREN ; « Depot » trouve « Dépôt ».
    /// </summary>
    public static string Plier(string texte)
    {
        var sb = new StringBuilder(texte.Length);
        foreach (var c in texte.Normalize(NormalizationForm.FormD))
            if (char.IsLetterOrDigit(c)) sb.Append(char.ToUpperInvariant(c));
        return sb.ToString();
    }

    /// <summary>
    /// Vrai si CHAQUE mot tape se retrouve dans l'un des champs. « transnord
    /// bilan » trouve « Depot de bilan - TRANSNORD SA » ; un mot de moins de
    /// deux caracteres utiles ne suffit pas a chercher.
    /// </summary>
    public static bool Correspond(string texte, params string[] champs)
    {
        if (Plier(texte).Length < 2) return false;
        var tout = Plier(string.Join(" ", champs));
        return Mots(texte).All(m => tout.Contains(m, StringComparison.Ordinal));
    }

    /// <summary>
    /// Les mots tapes, plies. Des groupes de chiffres qui se suivent forment UN
    /// numero : « 318 552 004 » est un SIREN, pas trois nombres qu'on
    /// trouverait chacun ailleurs (« 552 » est aussi dans un autre SIREN).
    /// </summary>
    private static List<string> Mots(string texte)
    {
        var mots = new List<string>();
        foreach (var m in texte.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(Plier).Where(m => m.Length > 0))
        {
            if (mots.Count > 0 && m.All(char.IsDigit) && mots[^1].All(char.IsDigit)) mots[^1] += m;
            else mots.Add(m);
        }
        return mots;
    }

    /// <summary>« C. BENIER » donne « CB », « R. VILAIN » donne « RV ».</summary>
    public static string Initiales(string signature)
    {
        var mots = signature.Split([' ', '.'], StringSplitOptions.RemoveEmptyEntries);
        return mots.Length == 0 ? ""
             : mots.Length == 1 ? mots[0][..Math.Min(2, mots[0].Length)].ToUpperInvariant()
             : $"{char.ToUpperInvariant(mots[0][0])}{char.ToUpperInvariant(mots[^1][0])}";
    }

    /// <summary>Un SIREN tape en entier (9 chiffres, separateurs ignores), ou null.</summary>
    public static string? SirenTape(string texte)
    {
        var p = Plier(texte);
        return p.Length == 9 && p.All(char.IsDigit) ? $"{p[..3]} {p[3..6]} {p[6..]}" : null;
    }
}
