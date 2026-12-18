using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace RigV3.Serveur.Socle.AnalyseDepots;

/// <summary>
/// LA GARDE DES CITATIONS DE LA LECTURE IA (lot 3 du plan-d1e0a60a ; cadrage : docs/analyse-dca/cadrage.md, « Chaque verdict porte sa
/// preuve »). Une reponse de la lecture IA n'est gardee que si la phrase qu'elle cite se retrouve SUR LA PAGE CITEE du texte lu de la piece ;
/// sinon elle est ecartee et le controle rend « Je ne sais pas : citation introuvable page n ». Jamais « Conforme » sur une phrase que
/// personne ne peut retrouver.
///
/// LA COMPARAISON (<see cref="Normaliser"/>) ne tient pas compte de ce qu'une recopie change sans changer le texte : la casse, les accents,
/// les espaces (blancs, retours a la ligne, espaces insecables : tous retires), les tirets (trait d'union, tiret demi-cadratin, cadratin, signe
/// moins : un seul « - »), les guillemets et apostrophes (retires), les ligatures (fi, fl, oe, ae) et la cesure en fin de ligne du PDF
/// (« signa-↵ture » se lit « signature »). Les chiffres et leurs separateurs (« 12 345,67 ») restent : une virgule deplacee change un montant.
///
/// CE QUI EST AUSSI ECARTE, avec sa raison : une page inexistante dans la piece, une page non transmise a la lecture (limite de pages par
/// dossier), une page sans texte (rien a quoi comparer), une citation trop courte pour prouver quoi que ce soit (moins de
/// <see cref="LettresMin"/> lettres ou chiffres : « oui » se trouve partout) ou trop longue pour etre une phrase (plus de
/// <see cref="CaracteresMax"/> caracteres : citer la page entiere ne prouve rien), et une VALEUR qui ne se lit pas dans la citation (un
/// montant, une date, un nom : la lecture IA ne peut pas citer une vraie phrase et donner un autre chiffre que celui qu'elle porte).
///
/// La garde est appelee par le lecteur IA (LecteurIa.cs) sur chaque reponse qui « sait » ; toute autre implementation de ILecteurIa qui lit
/// un vrai service doit l'appeler de meme (decision du lot 1 : le moteur verifie la page, la garde verifie la phrase).
/// </summary>
public static partial class GardeCitation
{
    /// <summary>Le nombre minimal de lettres ou chiffres d'une citation.</summary>
    public const int LettresMin = 10;

    /// <summary>La longueur maximale d'une citation, en caracteres.</summary>
    public const int CaracteresMax = 500;

    /// <summary>
    /// La reponse <paramref name="reponse"/> si sa citation est sur sa page de <paramref name="piece"/> (et sa valeur dans sa citation),
    /// sinon un « je ne sais pas » avec la raison. <paramref name="pagesLues"/> : les numeros des pages transmises a la lecture (null = toutes).
    /// Une reponse qui ne « sait » pas est rendue telle quelle.
    /// </summary>
    public static ReponseIa Verifier(QuestionIa question, PieceFlux piece, ReponseIa reponse, IReadOnlySet<int>? pagesLues = null)
        => Controler(question, piece, reponse, pagesLues).Reponse;

    /// <summary><see cref="Verifier"/>, avec l'issue en quelques mots fixes (« sait », « citation introuvable »...) : c'est elle, et jamais
    /// la citation ni la raison, qui va au journal du serveur.</summary>
    internal static (ReponseIa Reponse, string Issue) Controler(QuestionIa question, PieceFlux piece, ReponseIa reponse, IReadOnlySet<int>? pagesLues)
    {
        if (!reponse.Sait) return (reponse, "ne sait pas");
        var n = reponse.Page!.Value;
        var citation = reponse.Citation!;
        if (piece.Pages.FirstOrDefault(p => p.Numero == n) is not { } page)
            return (ReponseIa.JeNeSaisPas($"page {n} inexistante dans « {piece.Fichier} » ({piece.Pages.Count} page(s)) : citation invérifiable"), "page inexistante");
        if (pagesLues is not null && !pagesLues.Contains(n))
            return (ReponseIa.JeNeSaisPas($"page {n} non transmise à la lecture IA (limite de pages par dossier) : citation invérifiable"), "page non transmise");
        if (page.SansTexte)
            return (ReponseIa.JeNeSaisPas($"page {n} sans texte : citation invérifiable"), "page sans texte");

        var lettres = citation.Count(char.IsLetterOrDigit);
        if (lettres < LettresMin)
            return (ReponseIa.JeNeSaisPas($"citation trop courte pour servir de preuve page {n} ({lettres} lettre(s) ou chiffre(s), {LettresMin} au moins)"), "citation trop courte");
        if (citation.Length > CaracteresMax)
            return (ReponseIa.JeNeSaisPas($"citation trop longue page {n} ({citation.Length} caractères, {CaracteresMax} au plus) : une phrase est attendue"), "citation trop longue");

        if (!SurLaPage(citation, page.Texte))
        {
            // La phrase est peut-etre sur une autre page : on le dit au greffier, mais la reponse reste ecartee (la page citee est fausse).
            var ailleurs = piece.Pages.FirstOrDefault(p => p.Numero != n && !p.SansTexte && SurLaPage(citation, p.Texte));
            return (ReponseIa.JeNeSaisPas($"citation introuvable page {n}" + (ailleurs is null ? "" : $" (elle se lit page {ailleurs.Numero} : la page citée est fausse)")),
                    "citation introuvable");
        }

        if (reponse.Valeur is { Length: > 0 } valeur && !ValeurDansCitation(question.Forme, valeur, citation))
            return (ReponseIa.JeNeSaisPas($"la valeur « {valeur} » ne se lit pas dans la citation page {n}"), "valeur hors citation");
        return (reponse, "sait");
    }

    // ------------------------------------------------------------------------------------------------------------------------------
    // LA PHRASE SUR LA PAGE
    // ------------------------------------------------------------------------------------------------------------------------------

    /// <summary>Vrai si <paramref name="citation"/>, normalisee, est dans le texte normalise de la page (tel quel, ou cesures recollees).</summary>
    public static bool SurLaPage(string citation, string textePage)
    {
        var c = Normaliser(SansPonctuationAuxBords(citation));
        if (c.Length == 0) return false;
        return Normaliser(textePage).Contains(c, StringComparison.Ordinal)
               || Normaliser(Cesure().Replace(textePage, "")).Contains(c, StringComparison.Ordinal);
    }

    /// <summary>
    /// La forme comparable d'un texte : compatibilite Unicode (NFKC : ligatures fi/fl/ff, espaces insecables, points de suspension), sans
    /// accents, en minuscules, sans aucun blanc, sans guillemets ni apostrophes, chaque tiret ramene a « - », oe/ae decomposes, cesures
    /// douces et caracteres invisibles retires. Les chiffres et la ponctuation qui les separe restent.
    /// </summary>
    public static string Normaliser(string? texte)
    {
        if (string.IsNullOrEmpty(texte)) return "";
        var t = new StringBuilder(texte.Length);
        foreach (var c in texte.Normalize(NormalizationForm.FormKC).Normalize(NormalizationForm.FormD))
        {
            var categorie = CharUnicodeInfo.GetUnicodeCategory(c);
            if (categorie is UnicodeCategory.NonSpacingMark or UnicodeCategory.Format or UnicodeCategory.Control) continue; // accents, U+00AD, U+200B
            if (char.IsWhiteSpace(c)) continue;
            if (categorie is UnicodeCategory.InitialQuotePunctuation or UnicodeCategory.FinalQuotePunctuation || c is '\'' or '"' or '`' or '\u00b4' or '\u02bc' or '\u2032')
                continue;
            if (categorie == UnicodeCategory.DashPunctuation || c == '\u2212') { t.Append('-'); continue; }
            switch (c)
            {
                case 'œ' or 'Œ': t.Append("oe"); continue;
                case 'æ' or 'Æ': t.Append("ae"); continue;
                case 'ß': t.Append("ss"); continue;
            }
            t.Append(char.ToLowerInvariant(c));
        }
        return t.ToString();
    }

    /// <summary>Un tiret de cesure en fin de ligne du texte extrait du PDF, et le retour a la ligne qui le suit.</summary>
    [GeneratedRegex(@"[-\u00ad\u2010\u2011][ \t]*\r?\n\s*")]
    private static partial Regex Cesure();

    private static string SansPonctuationAuxBords(string s) => s.Trim().Trim('.', ',', ';', ':', '!', '?', '…', ' ', '«', '»', '"', '\'', '“', '”', '’');

    // ------------------------------------------------------------------------------------------------------------------------------
    // LA VALEUR DANS LA CITATION
    // ------------------------------------------------------------------------------------------------------------------------------

    /// <summary>La valeur se lit-elle dans la citation ? Montant : un nombre de la citation vaut ce montant (au signe pres : une perte
    /// s'ecrit « (12 345) », « -12 345 » ou « perte de 12 345 ») ; date : la date y est ecrite en chiffres ou en toutes lettres ; texte :
    /// chacun de ses mots y est. Une reponse oui / non n'a pas de valeur a chercher.</summary>
    public static bool ValeurDansCitation(FormeReponse forme, string valeur, string citation) => forme switch
    {
        FormeReponse.Montant => ReglesDca.LireMontant(valeur) is { } m && MontantDans(citation, m),
        FormeReponse.Date => DateTime.TryParseExact(valeur, "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) && DateDans(citation, d),
        FormeReponse.Texte => MotsDans(valeur, citation),
        _ => true,
    };

    /// <summary>Un nombre de la citation vaut <paramref name="montant"/> en valeur absolue. Un nombre est une suite de groupes de chiffres
    /// separes par des blancs (« 12 345,67 ») : toute suite de groupes CONTIGUS est essayee, une colonne N-1 voisine (« 12 345 10 234 ») ne
    /// cache donc pas celle de l'exercice.</summary>
    public static bool MontantDans(string citation, decimal montant)
    {
        var texte = citation.Normalize(NormalizationForm.FormKC);
        var groupes = GroupeChiffres().Matches(texte);
        var cible = Math.Abs(montant);
        for (var i = 0; i < groupes.Count; i++)
            for (var j = i; j < groupes.Count && j < i + 6; j++)
            {
                if (j > i)
                {
                    // Deux groupes ne forment un nombre que s'ils ne sont separes que par des blancs.
                    var entre = texte[(groupes[j - 1].Index + groupes[j - 1].Length)..groupes[j].Index];
                    if (entre.Length == 0 || !string.IsNullOrWhiteSpace(entre)) break;
                }
                var morceau = Regex.Replace(texte[groupes[i].Index..(groupes[j].Index + groupes[j].Length)], @"\s", "");
                if (ReglesDca.LireMontant(morceau) is { } m && Math.Abs(Math.Abs(m) - cible) < 0.005m) return true;
            }
        return false;
    }

    [GeneratedRegex(@"\d+(?:[.,]\d+)*")]
    private static partial Regex GroupeChiffres();

    private static readonly string[] Mois =
        ["janvier", "fevrier", "mars", "avril", "mai", "juin", "juillet", "aout", "septembre", "octobre", "novembre", "decembre"];

    /// <summary>La date est ecrite dans la citation : « 15/03/2025 », « 15.03.25 », « 15-3-2025 », « 15 mars 2025 », « 1er mars 2025 ».</summary>
    public static bool DateDans(string citation, DateTime date)
    {
        var t = Regex.Replace(ReglesDca.SansAccents(citation.Normalize(NormalizationForm.FormKC)).ToLowerInvariant(), @"\s+", " ");
        var (j, m, a) = (date.Day, date.Month, date.Year);
        var chiffres = $@"(?<!\d)0?{j}\s?[/.\-]\s?0?{m}\s?[/.\-]\s?(?:{a}|{a % 100:00})(?!\d)";
        var lettres = $@"(?<!\d)(?:0?{j}{(j == 1 ? "|1er|premier" : "")})\s{Mois[m - 1]}\s{a}(?!\d)";
        return Regex.IsMatch(t, chiffres) || Regex.IsMatch(t, lettres);
    }

    /// <summary>Chaque mot de <paramref name="valeur"/> est un mot de la citation (sans accents ni casse ; l'ordre est libre : « DUPONT
    /// Jean » se lit dans « Jean Dupont, Président »).</summary>
    public static bool MotsDans(string valeur, string citation)
    {
        var mots = Mots(valeur);
        if (mots.Count == 0) return false;
        var dans = Mots(citation).ToHashSet(StringComparer.Ordinal);
        return mots.All(dans.Contains);
    }

    /// <summary>Les mots d'un texte, sans accents, en minuscules, ligatures decomposees.</summary>
    internal static List<string> Mots(string texte)
        => [.. MotRegex().Matches(ReglesDca.SansAccents(texte.Normalize(NormalizationForm.FormKC)).Replace("œ", "oe").Replace("Œ", "OE").ToLowerInvariant())
                         .Select(x => x.Value)];

    [GeneratedRegex(@"[\p{L}\p{Nd}]+")]
    private static partial Regex MotRegex();
}
