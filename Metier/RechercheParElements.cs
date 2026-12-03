using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace RigV3Desktop;

// =============================================================================
// LA RECHERCHE PAR ELEMENTS de NéoRIG (PR 1951, US 2571 ; origin/dev de D:\RIG-V3 lu le 03/12/2026, sans y toucher) :
//   - la syntaxe : src/RIG.Application/Common/Recherche/SearchSyntax.cs -- les guillemets demandent le texte exact, « + » separe des
//     elements, un element vide est ignore, un guillemet non ferme court jusqu'a la fin ;
//   - la loupe de la liste des commandes : src/RIG.Application/Rcs/CommandesWeb/LectureSaisieCommandesWeb.cs et
//     Documentation/commandes-web-loupe-saisie-unique.md -- chaque terme donne un critere, TOUS exiges, dans n'importe quel ordre ;
//     le SIREN reconnu (9 ou 14 chiffres, trois groupes de 3, NIC ignore) ; casse et accents neutres.
// Deux ecrans s'en servent : la pilule de la liste (TraitementCommandes.Correspond) et la recherche du dossier d'une commande en base
// (Pont/EcranCommandesWebBase.cs, RechercherAsync).
// =============================================================================

/// <summary>Un terme d'un element : un mot, ou le texte exact pris entre guillemets (SearchTerm).</summary>
internal sealed record TermeRecherche(string Texte, bool Exact);

internal static class RechercheParElements
{
    private const string Guillemets = "\"«»“”";
    private static readonly CompareInfo Fr = CultureInfo.GetCultureInfo("fr-FR").CompareInfo;

    /// <summary>SearchSyntax.Parse (SearchSyntax.cs:24-68) : les elements bornes par « + » hors guillemets, chacun ses termes ; un guillemet
    /// non ferme court jusqu'a la fin ; un element vide est ignore.</summary>
    internal static List<List<TermeRecherche>> Elements(string? saisie)
    {
        var elements = new List<List<TermeRecherche>>();
        var termes = new List<TermeRecherche>();
        var courant = new StringBuilder();
        var exact = false;
        void FinTerme()
        {
            var texte = exact ? string.Join(' ', courant.ToString().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)) : courant.ToString();
            if (texte.Length > 0) termes.Add(new TermeRecherche(texte, exact));
            courant.Clear();
        }
        void FinElement()
        {
            FinTerme();
            if (termes.Count > 0) elements.Add(termes);
            termes = [];
        }
        foreach (var c in saisie ?? "")
        {
            if (Guillemets.Contains(c)) { FinTerme(); exact = !exact; }
            else if (exact) courant.Append(c);
            else if (c == '+') FinElement();
            else if (char.IsWhiteSpace(c)) FinTerme();
            else courant.Append(c);
        }
        FinElement();
        return elements;
    }

    /// <summary>SearchSyntax.AsData : une saisie sans ses guillemets ni ses « + », les blancs reduits.</summary>
    internal static string SansSyntaxe(string? saisie)
        => string.Join(' ', new string([.. (saisie ?? "").Select(c => Guillemets.Contains(c) || c == '+' ? ' ' : c)])
                               .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    /// <summary>La designation repond au terme : un mot contenu, ou le texte exact -- mots entiers, dans l'ordre, un seul separateur entre
    /// deux (commandes-web-loupe-saisie-unique.md, « Texte exact ») ; casse et accents neutres.</summary>
    internal static bool Repond(string designation, TermeRecherche terme)
    {
        if (!terme.Exact)
            return TraitementCommandes.Normaliser(terme.Texte).Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .All(m => TraitementCommandes.Normaliser(designation).Contains(m, StringComparison.Ordinal));
        // Le texte exact garde ses separateurs : « VICTIMES & PRÉJUDICES » ne repond pas a "victimes prejudices" (trois caracteres entre).
        var mots = Regex.Split(Plier(terme.Texte), "[^\\p{L}\\p{N}]+").Where(m => m.Length > 0).ToArray();
        if (mots.Length == 0) return true;
        var motif = "(?<![\\p{L}\\p{N}])" + string.Join("[^\\p{L}\\p{N}]", mots.Select(Regex.Escape)) + "(?![\\p{L}\\p{N}])";
        return Regex.IsMatch(Plier(designation), motif);
    }

    /// <summary>
    /// LA LOUPE DE LA LISTE (LectureSaisieCommandesWeb.cs:18-78) : la commande repond a CHAQUE terme de la saisie, dans n'importe quel
    /// ordre. Un texte entre guillemets de 9 ou 14 chiffres est un SIREN, egal ; tout autre texte entre guillemets est cherche EXACT dans
    /// la denomination, le n° de commande ou le n° de suivi (:30-36). Hors guillemets, un SIREN en tete -- 9 ou 14 chiffres d'un bloc,
    /// ou trois groupes de 3, suivis au besoin de leur NIC (5 chiffres commencant par 0) -- est egal au SIREN (:38-43, :54-68) ; tout
    /// autre mot est CONTENU dans la denomination, le n° de commande ou le n° de suivi, et aussi dans le SIREN s'il n'est fait que de
    /// chiffres (:45, :73-74). Saisie vide, ou reduite a « + » ou « "" » : toutes les commandes.
    /// </summary>
    internal static bool Correspond(CommandeRecue x, string? saisie)
    {
        var siren = TraitementCommandes.Chiffres(x.Siren);
        foreach (var termes in Elements(saisie))
        {
            for (var i = 0; i < termes.Count;)
            {
                var terme = termes[i];
                bool repond;
                if (terme.Exact)
                {
                    repond = SirenDe(terme.Texte.Replace(" ", "", StringComparison.Ordinal)) is { } exact
                        ? siren == exact
                        : Repond(x.Denomination, terme) || Repond(x.Reference, terme) || Repond(x.NumeroSuivi, terme);
                    i++;
                }
                else if (SirenEnTete(termes, i) is var (sirenLu, lus))
                {
                    repond = siren == sirenLu;
                    i += lus;
                }
                else
                {
                    repond = Contient(x.Denomination, terme.Texte) || Contient(x.Reference, terme.Texte) || Contient(x.NumeroSuivi, terme.Texte)
                             || (terme.Texte.All(char.IsAsciiDigit) && siren.Contains(terme.Texte, StringComparison.Ordinal));
                    i++;
                }
                if (!repond) return false;
            }
        }
        return true;
    }

    /// <summary>Le SIREN qui commence au terme <paramref name="i"/> et le nombre de termes qu'il occupe (LectureSaisieCommandesWeb.cs:54-68) ;
    /// un NIC commence presque toujours par 0, un autre nombre de 5 chiffres reste un terme (une référence 60324).</summary>
    private static (string Siren, int Lus)? SirenEnTete(List<TermeRecherche> termes, int i)
    {
        bool Chiffres(int rang, int longueur) => rang < termes.Count && !termes[rang].Exact
            && termes[rang].Texte.Length == longueur && termes[rang].Texte.All(char.IsAsciiDigit);
        if (Chiffres(i, 14)) return (termes[i].Texte[..9], 1);
        int lus;
        if (Chiffres(i, 9)) lus = 1;
        else if (Chiffres(i, 3) && Chiffres(i + 1, 3) && Chiffres(i + 2, 3)) lus = 3;
        else return null;
        var siren = string.Concat(termes.Skip(i).Take(lus).Select(t => t.Texte));
        return Chiffres(i + lus, 5) && termes[i + lus].Texte[0] == '0' ? (siren, lus + 1) : (siren, lus);
    }

    /// <summary>Le SIREN d'un nombre de 9 chiffres, ou d'un SIRET de 14 dont il est le debut (LectureSaisieCommandesWeb.cs:77-78).</summary>
    private static string? SirenDe(string texte) => texte.Length is 9 or 14 && texte.All(char.IsAsciiDigit) ? texte[..9] : null;

    /// <summary>« contient », casse et accents neutres (SQL_Latin1_General_CP1_CI_AI de NéoRIG).</summary>
    private static bool Contient(string champ, string terme)
        => Fr.IndexOf(champ ?? "", terme, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0;

    /// <summary>Casse et accents neutres (SQL_Latin1_General_CP1_CI_AI de NéoRIG), les autres caracteres gardes.</summary>
    private static string Plier(string s)
        => new([.. s.Normalize(NormalizationForm.FormD)
                    .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).Select(char.ToUpperInvariant)]);
}
