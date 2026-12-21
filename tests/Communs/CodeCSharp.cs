using System.Text;

namespace RigV3.Bancs;

/// <summary>Le code C# du dépôt relu par un banc (tests/LecturesV2Check, tests/ModeleV3Check) : ses commentaires retirés, ses chaînes gardées.</summary>
internal static class CodeCSharp
{
    // Une chaîne (ordinaire, verbatim @"", interpolée $"" avec ses trous, brute """ ou $$""") se recopie entière : un « // » ou un « -- »
    // dans du SQL reste du SQL. Un commentaire « // » ou « /* */ » du C# disparaît (ses retours à la ligne restent).

    public static string SansCommentaires(string s)
    {
        var o = new StringBuilder(s.Length);
        var i = 0;
        Code(s, ref i, o, dansTrou: false);
        return o.ToString();
    }

    /// <summary>Du code jusqu'à la fin, ou (dans un trou d'interpolation) jusqu'à l'accolade fermante du trou, non consommée.</summary>
    private static void Code(string s, ref int i, StringBuilder o, bool dansTrou)
    {
        var profondeur = 0;
        while (i < s.Length)
        {
            var c = s[i];
            var suivant = i + 1 < s.Length ? s[i + 1] : '\0';
            if (c == '/' && suivant == '/')
            {
                while (i < s.Length && s[i] != '\n') i++;
                continue;
            }
            if (c == '/' && suivant == '*')
            {
                i += 2;
                while (i < s.Length && !(s[i] == '*' && i + 1 < s.Length && s[i + 1] == '/'))
                {
                    if (s[i] == '\n') o.Append('\n');
                    i++;
                }
                i = Math.Min(i + 2, s.Length);
                o.Append(' ');
                continue;
            }
            if (c == '\'')
            {
                Caractere(s, ref i, o);
                continue;
            }
            if (c is '"' or '@' or '$' && Chaine(s, ref i, o)) continue;
            if (dansTrou)
            {
                if (c == '{') profondeur++;
                else if (c == '}')
                {
                    if (profondeur == 0) return;
                    profondeur--;
                }
            }
            o.Append(c);
            i++;
        }
    }

    private static void Caractere(string s, ref int i, StringBuilder o)
    {
        var debut = i++;
        i += i < s.Length && s[i] == '\\' ? 2 : 1;
        while (i < s.Length && s[i] != '\'' && s[i] != '\n') i++;
        if (i < s.Length && s[i] == '\'') i++;
        o.Append(s, debut, i - debut);
    }

    /// <summary>Une chaîne qui commence en <paramref name="i"/> (préfixe $ / @ compris) ; faux si ce n'est pas une chaîne.</summary>
    private static bool Chaine(string s, ref int i, StringBuilder o)
    {
        var j = i;
        var dollars = 0;
        var verbatim = false;
        while (j < s.Length && s[j] is '$' or '@')
        {
            if (s[j] == '$') dollars++;
            else verbatim = true;
            j++;
        }
        if (j >= s.Length || s[j] != '"') return false;
        o.Append(s, i, j - i);
        var n = 0;
        while (j + n < s.Length && s[j + n] == '"') n++;
        if (!verbatim && n >= 3)
        {
            o.Append('"', n);
            i = j + n;
            while (i < s.Length)
            {
                if (s[i] == '"')
                {
                    var q = 0;
                    while (i + q < s.Length && s[i + q] == '"') q++;
                    o.Append('"', q);
                    i += q;
                    if (q >= n) return true;
                    continue;
                }
                if (dollars > 0 && s[i] == '{')
                {
                    var b = 0;
                    while (i + b < s.Length && s[i + b] == '{') b++;
                    o.Append('{', b);
                    i += b;
                    if (b >= dollars)
                    {
                        Trou(s, ref i, o);
                        for (var k = 1; k < dollars && i < s.Length && s[i] == '}'; k++)
                        {
                            o.Append('}');
                            i++;
                        }
                    }
                    continue;
                }
                o.Append(s[i]);
                i++;
            }
            return true;
        }
        o.Append('"');
        i = j + 1;
        while (i < s.Length)
        {
            var c = s[i];
            if (verbatim && c == '"')
            {
                if (i + 1 < s.Length && s[i + 1] == '"')
                {
                    o.Append("\"\"");
                    i += 2;
                    continue;
                }
                o.Append('"');
                i++;
                return true;
            }
            if (!verbatim && c == '\\' && i + 1 < s.Length)
            {
                o.Append(s, i, 2);
                i += 2;
                continue;
            }
            if (!verbatim && c is '"' or '\n')
            {
                o.Append(c);
                i++;
                return true;
            }
            if (dollars > 0 && c == '{')
            {
                if (i + 1 < s.Length && s[i + 1] == '{')
                {
                    o.Append("{{");
                    i += 2;
                    continue;
                }
                o.Append('{');
                i++;
                Trou(s, ref i, o);
                continue;
            }
            o.Append(c);
            i++;
        }
        return true;
    }

    private static void Trou(string s, ref int i, StringBuilder o)
    {
        Code(s, ref i, o, dansTrou: true);
        if (i < s.Length)
        {
            o.Append('}');
            i++;
        }
    }
}
