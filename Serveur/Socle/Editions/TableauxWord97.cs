using System.Globalization;
using System.Text.RegularExpressions;

namespace RigV3.Serveur.Socle.Editions;

/// <summary>
/// LA PLACE DES TABLEAUX D'UN MODELE « RIG .html » (lot 36 du plan-30d57fd7, 02/01/2027). RIG v2 range un .doc, que Word ouvre dans son mode 97-2003 : un tableau y deborde a gauche de la marge
/// de ses cellules, pour que son TEXTE soit au bord de la page. La V3 range la page web elle-meme, que Word ouvre toujours dans son mode actuel : c'est le BORD du tableau qui est a la marge, et
/// son texte s'imprimait 3,5 a 5,4 points plus a droite (RPT_ETAT_FAILLITE, LOT2_ETAT_END_RSM). Le mode ne s'ecrit pas dans une page web ; le retrait du tableau, si : il recule ici de la marge de
/// ses cellules, comme Word 97 le fait tout seul. Cale a droite (le cadre de l'adresse, 3801_PRCON_ARRETREMP), un tableau n'a pas de retrait et deborde de l'autre cote : sans bord visible, son texte
/// avance d'autant quand la marge droite de ses cellules passe a gauche.
/// </summary>
internal static partial class TableauxWord97
{
    public static string Reculer(string html) => CadreADroite().Replace(Tableau().Replace(html, m =>
    {
        var balise = m.Groups["balise"].Value;
        if (Cale().IsMatch(balise) || MargeDeCellule(balise, m.Groups["cellule"].Value) is not (> 0 and var marge)) return m.Value;
        var pose = Retrait().Match(balise);
        var retrait = string.Create(CultureInfo.InvariantCulture, $"margin-left:{(pose.Success ? Points(pose) : 0) - marge:0.##}pt");
        var style = Style().Match(balise);
        balise = pose.Success ? balise.Remove(pose.Index, pose.Length).Insert(pose.Index, retrait)
            : style.Success ? balise.Insert(style.Index + style.Length, retrait + ";")
            : balise[..^1] + $" style='{retrait}'>";
        return balise + m.Value[m.Groups["balise"].Length..];
    }), cadre => MargesEgales().Replace(cadre.Value, m => string.Create(CultureInfo.InvariantCulture, $"{m.Groups["haut"].Value}0pt{m.Groups["bas"].Value}{2 * Points(m):0.##}pt")));

    /// <summary>La marge gauche de la premiere cellule : la sienne, sinon celle que le tableau donne a toutes.</summary>
    private static double? MargeDeCellule(string tableau, string cellule)
        => MargePosee().Match(cellule) is { Success: true } a ? Points(a) : MargePosee().Match(tableau) is { Success: true } b ? Points(b) : null;

    private static double Points(Match m) => double.Parse(m.Groups["pt"].Value, CultureInfo.InvariantCulture);

    [GeneratedRegex(@"(?<balise><table\b[^>]*>)(?:(?!<table\b|</table>|<td\b).)*(?<cellule><td\b[^>]*>)?", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex Tableau();

    [GeneratedRegex(@"\balign\s*=\s*[""']?(right|center)", RegexOptions.IgnoreCase)]
    private static partial Regex Cale();

    /// <summary>Un tableau cale a droite, sans bord et sans autre tableau dedans : les 32 du depot de RIG v2 le sont tous.</summary>
    [GeneratedRegex(@"<table\b(?=[^>]*\balign\s*=\s*[""']?right)(?=[^>]*\bborder\s*=\s*[""']?0)[^>]*>(?:(?!<table\b).)*?</table>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex CadreADroite();

    /// <summary>La meme marge a droite et a gauche : « padding:0cm 3.5pt 0cm 3.5pt ».</summary>
    [GeneratedRegex(@"(?<haut>(?<![\w-])padding\s*:\s*[\d.]+\w+\s+)(?<pt>\d+(?:\.\d+)?)pt(?<bas>\s+[\d.]+\w+\s+)\k<pt>pt", RegexOptions.IgnoreCase)]
    private static partial Regex MargesEgales();

    /// <summary>« padding:0cm 3.5pt 0cm 3.5pt » d'une cellule, « mso-padding-alt:… » d'un tableau : le dernier des quatre est la gauche.</summary>
    [GeneratedRegex(@"(?<![\w-])(?:mso-padding-alt|padding)\s*:\s*[\d.]+\w+\s+[\d.]+\w+\s+[\d.]+\w+\s+(?<pt>\d+(?:\.\d+)?)pt", RegexOptions.IgnoreCase)]
    private static partial Regex MargePosee();

    [GeneratedRegex(@"(?<![\w-])margin-left\s*:\s*(?<pt>-?\d+(?:\.\d+)?)pt", RegexOptions.IgnoreCase)]
    private static partial Regex Retrait();

    [GeneratedRegex(@"\bstyle\s*=\s*[""']", RegexOptions.IgnoreCase)]
    private static partial Regex Style();
}
