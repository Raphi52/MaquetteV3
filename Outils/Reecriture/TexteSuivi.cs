using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace RigV3.Reecriture;

/// <summary>
/// UN TEXTE DONT CHAQUE CARACTÈRE SAIT D'OÙ IL VIENT : le SQL tel que le serveur le recevra (constantes insérées, trous remplis), chaque
/// caractère gardant son fichier et sa position dans le C#. Une correction trouvée dans le SQL assemblé retourne ainsi à l'endroit exact du
/// source, commentaires, retraits et fins de ligne intacts. Un caractère sans origine (un nombre calculé, un échappement) ne se corrige pas.
/// </summary>
public sealed class TexteSuivi
{
    private readonly string _texte;
    private readonly SyntaxTree?[] _arbres;
    private readonly int[] _positions;

    private TexteSuivi(string texte, SyntaxTree?[] arbres, int[] positions)
    {
        _texte = texte;
        _arbres = arbres;
        _positions = positions;
    }

    public static readonly TexteSuivi Vide = new("", [], []);

    public string Texte => _texte;

    /// <summary>Un texte sans origine : il compte pour l'analyse, il ne se corrige pas.</summary>
    public static TexteSuivi SansOrigine(string texte) => new(texte, new SyntaxTree?[texte.Length], [.. Enumerable.Repeat(-1, texte.Length)]);

    public static TexteSuivi Joindre(IReadOnlyList<TexteSuivi> morceaux)
    {
        if (morceaux.Count == 1) return morceaux[0];
        var longueur = morceaux.Sum(m => m._texte.Length);
        var arbres = new SyntaxTree?[longueur];
        var positions = new int[longueur];
        var texte = new StringBuilder(longueur);
        foreach (var m in morceaux)
        {
            m._arbres.CopyTo(arbres, texte.Length);
            m._positions.CopyTo(positions, texte.Length);
            texte.Append(m._texte);
        }
        return new TexteSuivi(texte.ToString(), arbres, positions);
    }

    public TexteSuivi Extrait(int debut, int longueur)
        => new(_texte.Substring(debut, longueur), _arbres[debut..(debut + longueur)], _positions[debut..(debut + longueur)]);

    /// <summary>Le texte où chaque <paramref name="marque"/> (« /*recherche*/ ») est remplacée, comme string.Replace.</summary>
    public TexteSuivi Remplacer(string marque, TexteSuivi par)
    {
        if (marque.Length == 0) return this;
        var morceaux = new List<TexteSuivi>();
        var debut = 0;
        for (int i; (i = _texte.IndexOf(marque, debut, StringComparison.Ordinal)) >= 0; debut = i + marque.Length)
        {
            morceaux.Add(Extrait(debut, i - debut));
            morceaux.Add(par);
        }
        if (debut == 0) return this;
        morceaux.Add(Extrait(debut, _texte.Length - debut));
        return Joindre(morceaux);
    }

    /// <summary>Le même texte, sans origine (un argument passé à une méthode sert aussi ailleurs que dans le SQL : il ne se corrige pas).</summary>
    public TexteSuivi NonModifiable() => SansOrigine(_texte);

    /// <summary>
    /// L'endroit du source de <paramref name="longueur"/> caractères à partir de <paramref name="debut"/> (longueur 0 : juste après le
    /// caractère précédent) ; null s'il n'est pas d'un seul tenant dans un seul fichier.
    /// </summary>
    public (SyntaxTree Arbre, int Debut, int Longueur)? Endroit(int debut, int longueur)
    {
        if (longueur == 0)
            return debut > 0 && _arbres[debut - 1] is { } avant ? (avant, _positions[debut - 1] + 1, 0) : null;
        if (_arbres[debut] is not { } arbre) return null;
        for (var i = 1; i < longueur; i++)
            if (_arbres[debut + i] != arbre || _positions[debut + i] != _positions[debut] + i) return null;
        return (arbre, _positions[debut], longueur);
    }

    /// <summary>Le premier endroit connu à partir de <paramref name="debut"/>, sinon avant : pour nommer une ligne dans le rapport.</summary>
    public (SyntaxTree Arbre, int Position)? Pres(int debut)
    {
        for (var i = Math.Max(0, debut); i < _texte.Length; i++) if (_arbres[i] is { } a) return (a, _positions[i]);
        for (var i = Math.Min(debut, _texte.Length) - 1; i >= 0; i--) if (_arbres[i] is { } a) return (a, _positions[i]);
        return null;
    }

    // ------------------------------------------------------------ Du jeton C# au texte

    /// <summary>Le texte d'une chaîne C# (ordinaire, @"", brute sur une ou plusieurs lignes, ou un morceau de chaîne interpolée).</summary>
    public static TexteSuivi DeJeton(SyntaxToken jeton)
    {
        var source = jeton.Text;
        var valeur = jeton.ValueText;
        var debut = jeton.SpanStart;
        var arbre = jeton.SyntaxTree;
        if (arbre is null) return SansOrigine(valeur);
        var positions = jeton.Kind() switch
        {
            SyntaxKind.StringLiteralToken => source.StartsWith('@') ? Echappes(source, 2, source.Length - 1, valeur, '"') : Decoder(source, 1, source.Length - 1, valeur, interpolee: false),
            SyntaxKind.SingleLineRawStringLiteralToken => Suite(source, source.IndexOf(valeur, Guillemets(source), StringComparison.Ordinal), valeur),
            SyntaxKind.MultiLineRawStringLiteralToken => Lignes(source, source.IndexOf('\n') + 1, valeur),
            SyntaxKind.InterpolatedStringTextToken => jeton.Parent?.Parent is InterpolatedStringExpressionSyntax i ? DansInterpolee(source, valeur, i) : null,
            _ => null,
        };
        if (positions is null) return SansOrigine(valeur);
        return new TexteSuivi(valeur, [.. Enumerable.Repeat<SyntaxTree?>(arbre, valeur.Length)], [.. positions.Select(p => p < 0 ? -1 : p + debut)]);
    }

    private static int[]? DansInterpolee(string source, string valeur, InterpolatedStringExpressionSyntax i)
        => i.StringStartToken.Kind() switch
        {
            SyntaxKind.InterpolatedMultiLineRawStringStartToken or SyntaxKind.InterpolatedSingleLineRawStringStartToken => Lignes(source, 0, valeur),
            SyntaxKind.InterpolatedVerbatimStringStartToken => Echappes(source, 0, source.Length, valeur, '"', '{', '}'),
            _ => Decoder(source, 0, source.Length, valeur, interpolee: true),
        };

    private static int Guillemets(string source) => source.TakeWhile(c => c == '"').Count();

    private static int[]? Suite(string source, int debut, string valeur)
        => debut < 0 || debut + valeur.Length > source.Length || string.CompareOrdinal(source, debut, valeur, 0, valeur.Length) != 0
            ? null : [.. Enumerable.Range(debut, valeur.Length)];

    /// <summary>Une chaîne brute sur plusieurs lignes : chaque ligne du texte est la FIN de sa ligne dans le source (le retrait est ôté).</summary>
    private static int[]? Lignes(string source, int debut, string valeur)
    {
        var positions = new int[valeur.Length];
        var (v, s) = (0, debut);
        while (true)
        {
            var finV = valeur.IndexOf('\n', v);
            var finS = source.IndexOf('\n', s);
            var ligneV = finV < 0 ? valeur.Length : finV + 1;
            var ligneS = finS < 0 ? source.Length : finS + 1;
            // La dernière ligne d'une chaîne brute est suivie, dans le source, de la ligne des guillemets fermants.
            var finUtile = finV < 0 && finS >= 0 ? (finS > 0 && source[finS - 1] == '\r' ? finS - 1 : finS) : ligneS;
            var longueur = ligneV - v;
            if (finUtile - longueur < s || string.CompareOrdinal(source, finUtile - longueur, valeur, v, longueur) != 0) return null;
            for (var i = 0; i < longueur; i++) positions[v + i] = finUtile - longueur + i;
            if (finV < 0) return positions;
            if (finS < 0) return null;
            (v, s) = (ligneV, ligneS);
        }
    }

    /// <summary>Une chaîne @"" : seuls les caractères doublés (« "" », et « {{ » d'une interpolée) diffèrent du source.</summary>
    private static int[]? Echappes(string source, int debut, int fin, string valeur, params char[] doubles)
    {
        var positions = new List<int>(valeur.Length);
        for (var s = debut; s < fin; s++)
        {
            if (positions.Count >= valeur.Length || source[s] != valeur[positions.Count]) return null;
            positions.Add(s);
            if (doubles.Contains(source[s]) && s + 1 < fin && source[s + 1] == source[s]) s++;
        }
        return positions.Count == valeur.Length ? [.. positions] : null;
    }

    /// <summary>Une chaîne ordinaire : un caractère écrit par un échappement (« \n ») n'a pas d'endroit à lui, les autres gardent le leur.</summary>
    private static int[]? Decoder(string source, int debut, int fin, string valeur, bool interpolee)
    {
        var positions = new List<int>(valeur.Length);
        for (var s = debut; s < fin;)
        {
            if (source[s] == '\\')
            {
                var longueur = source[s + 1] switch { 'u' => 6, 'U' => 10, 'x' => 0, _ => 2 };
                if (longueur == 0) return null;
                positions.Add(-1);
                if (source[s + 1] == 'U' && Convert.ToInt32(source.Substring(s + 2, 8), 16) > 0xFFFF) positions.Add(-1);
                s += longueur;
                continue;
            }
            if (positions.Count >= valeur.Length || source[s] != valeur[positions.Count]) return null;
            positions.Add(s);
            s += interpolee && source[s] is '{' or '}' && s + 1 < fin && source[s + 1] == source[s] && interpolee ? 2 : 1;
        }
        return positions.Count == valeur.Length ? [.. positions] : null;
    }
}
