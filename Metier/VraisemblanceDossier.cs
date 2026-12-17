using System.Globalization;
using System.Text;

namespace RigV3Desktop;

/// <summary>Ce qu'un indice dit du dossier compare : pareil que la commande, proche, ou different.</summary>
internal enum SorteIndice { Pareil, Proche, Different }

/// <summary>Une raison de croire, ou non, que ce dossier est celui de la commande (« Même SIREN », « SIREN différent »).</summary>
internal sealed record IndiceVraisemblance(string Texte, SorteIndice Sorte);

/// <summary>
/// A quel point un dossier du greffe ressemble a ce que la commande a recu : un pourcentage qui CLASSE les propositions, ses raisons, et
/// le conseil a lire avant de retenir (nul quand tout concorde). Ce n'est pas une probabilite mesuree : l'ecran l'appelle « ressemblance ».
/// </summary>
internal sealed record Vraisemblance(int Pourcent, IReadOnlyList<IndiceVraisemblance> Indices, string? Conseil)
{
    public bool Probable => Pourcent >= 60;
    public string Niveau => Pourcent >= 85 ? "Très probable" : Probable ? "Probable" : "À vérifier";
}

/// <summary>
/// LA VRAISEMBLANCE D'UN DOSSIER pour une commande web (demande du 17/12/2026, conv-2688 : un champ qui propose la valeur la plus probable
/// quand l'automate n'a rien retenu). Une seule regle pour l'ecran (Pont/EcranCommandesWeb.cs) et la recherche du serveur
/// (Serveur/Socle/EcransMain/PropositionsCommandesWeb.cs, ou ce fichier est lie comme EscalierCommande.cs, et interne comme lui : les deux programmes ont chacun le leur).
///
/// LE SIREN DECIDE, LE NOM NUANCE. Mesure du 17/12/2026 sur la copie de dev : 140 des 150 commandes que l'automate rate ont un SIREN absent
/// du greffe, et le nom le plus ressemblant y est presque toujours une autre societe. Un SIREN different plafonne donc a 30 %, meme au nom
/// identique : l'homonyme se montre, jamais comme probable. Sans SIREN recu, le nom seul ne depasse pas 70 %.
/// </summary>
internal static class VraisemblanceDossier
{
    /// <summary>En dessous de cette ressemblance des noms, et sans SIREN ni n° de gestion pour l'appuyer, un dossier ne se propose pas.</summary>
    public const double SeuilNom = .55;

    /// <summary>Les mots qui ne designent pas une societe : formes sociales, articles, civilites.</summary>
    private static readonly HashSet<string> MotsVides = new(StringComparer.Ordinal)
    {
        "SARL", "SAS", "SASU", "SA", "SCI", "SCM", "SCP", "SNC", "EURL", "EARL", "GAEC", "GIE", "SELARL", "SELAS", "SOCIETE", "STE", "ETS",
        "ETABLISSEMENTS", "ENTREPRISE", "ENT", "CIE", "COMPAGNIE", "ET", "DE", "DU", "DES", "LA", "LE", "LES", "L", "D", "AU", "AUX", "EN",
        "MONSIEUR", "MADAME", "MR", "MME", "M",
    };

    public static Vraisemblance Evaluer(string sirenRecu, string nomRecu, string gestionRecue,
                                        string siren, string nom, string gestion, bool radie)
    {
        var (recu, lu) = (Chiffres(sirenRecu), Chiffres(siren));
        bool? memeSiren = recu.Length == 0 || lu.Length == 0 ? null : recu == lu;
        var proche = memeSiren == false && SirensProches(recu).Contains(lu);
        var memeGestion = Compact(gestionRecue) is { Length: > 0 } g && g == Compact(gestion);
        double? noms = Normaliser(nomRecu).Length == 0 || Normaliser(nom).Length == 0 ? null : Ressemblance(nomRecu, nom);

        var indices = new List<IndiceVraisemblance>();
        if (memeSiren == true) indices.Add(new("Même SIREN", SorteIndice.Pareil));
        else if (proche) indices.Add(new(Inverses(recu, lu) ? "SIREN à deux chiffres inversés" : "SIREN à un chiffre près", SorteIndice.Proche));
        else if (memeSiren == false) indices.Add(new("SIREN différent", SorteIndice.Different));
        if (memeGestion) indices.Add(new("Même n° de gestion", SorteIndice.Pareil));
        if (noms is { } n) indices.Add(n >= 1 ? new("Même nom", SorteIndice.Pareil) : n >= SeuilNom ? new("Nom proche", SorteIndice.Proche) : new("Nom différent", SorteIndice.Different));
        if (radie) indices.Add(new("Radié", SorteIndice.Different));

        var points = memeSiren == true || (memeGestion && memeSiren != false) ? 60 + (noms is { } a ? 40 * a : 30)
            : proche ? 35 + 45 * (noms ?? 0)
            : memeSiren == false ? 30 * (noms ?? 0)
            : 70 * (noms ?? 0);
        var conseil = proche ? "Le SIREN ne diffère que d'un rien : sans doute une faute de frappe dans la commande."
            : memeSiren == false ? "SIREN différent : sans doute une autre société."
            : memeSiren is null && !memeGestion ? "Aucun SIREN à comparer : vérifiez l'adresse avant de retenir."
            : noms < SeuilNom ? "Même numéro, autre nom : la société a pu changer de nom."
            : null;
        return new Vraisemblance((int)Math.Round(Math.Max(0, points - (radie ? 10 : 0))), indices, conseil);
    }

    /// <summary>Ce dossier merite-t-il d'etre propose ? Un numero qui l'appuie (le meme, ou presque), ou un nom qui ressemble.</summary>
    public static bool AProposer(Vraisemblance v) => v.Indices.Any(i => i.Sorte != SorteIndice.Different);

    /// <summary>La ressemblance de deux noms, de 0 a 1 : 1 quand leurs mots utiles sont les memes, dans n'importe quel ordre ; sinon la
    /// part des mots de l'un retrouves dans l'autre (a une graphie pres), ceux de la commande comptant plus.</summary>
    public static double Ressemblance(string? recu, string? lu)
    {
        var (a, b) = (MotsUtiles(recu), MotsUtiles(lu));
        if (a.Count == 0 || b.Count == 0) return 0;
        if (a.Order(StringComparer.Ordinal).SequenceEqual(b.Order(StringComparer.Ordinal))) return 1;
        return Math.Min(.97, .6 * Couverture(a, b) + .4 * Couverture(b, a));
    }

    /// <summary>Les mots qui designent la societe, sans forme sociale ni article ; tous quand il n'en resterait aucun.</summary>
    public static List<string> MotsUtiles(string? nom)
    {
        var mots = Normaliser(nom).Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
        return mots.Where(m => !MotsVides.Contains(m)).ToList() is { Count: > 0 } utiles ? utiles : mots;
    }

    private static double Couverture(List<string> a, List<string> b)
        => a.Sum(m => m.Length * b.Max(x => MemeMot(m, x))) / a.Sum(m => m.Length);

    /// <summary>1 pour le meme mot ; sinon la part de leurs paires de lettres communes, si la moitie au moins l'est.</summary>
    private static double MemeMot(string a, string b)
    {
        if (a == b) return 1;
        var (pa, pb) = (Paires(a), Paires(b));
        var commun = 2.0 * pa.Intersect(pb).Count() / (pa.Count + pb.Count);
        return commun >= .5 ? commun : 0;
    }

    private static HashSet<string> Paires(string mot)
    {
        var borde = $" {mot} ";
        return Enumerable.Range(0, borde.Length - 1).Select(i => borde.Substring(i, 2)).ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>Les SIREN a une faute de frappe de <paramref name="siren"/> : un chiffre change, deux voisins inverses, un chiffre perdu ou en
    /// trop. Lui-meme n'y est pas ; vide s'il est trop loin de neuf chiffres.</summary>
    public static IReadOnlySet<string> SirensProches(string? siren)
    {
        var s = Chiffres(siren);
        var proches = new HashSet<string>(StringComparer.Ordinal);
        if (s.Length == 9)
            for (var i = 0; i < 9; i++)
            {
                for (var c = '0'; c <= '9'; c++) proches.Add(string.Concat(s.AsSpan(0, i), [c], s.AsSpan(i + 1)));
                if (i < 8) proches.Add(string.Concat(s.AsSpan(0, i), [s[i + 1], s[i]], s.AsSpan(i + 2)));
            }
        else if (s.Length == 8)
            for (var i = 0; i <= 8; i++)
                for (var c = '0'; c <= '9'; c++) proches.Add(s.Insert(i, c.ToString()));
        else if (s.Length == 10)
            for (var i = 0; i < 10; i++) proches.Add(s.Remove(i, 1));
        proches.Remove(s);
        return proches;
    }

    private static bool Inverses(string a, string b) => a.Length == b.Length && a.Where((c, i) => c != b[i]).Count() == 2;

    /// <summary>Neuf chiffres dont la cle de controle (Luhn) est juste : un chiffre faux se voit sans chercher le dossier.</summary>
    public static bool SirenValide(string? siren)
    {
        var s = Chiffres(siren);
        return s.Length == 9 && s.Select((c, i) => (c - '0') * (i % 2 == 1 ? 2 : 1)).Sum(v => v > 9 ? v - 9 : v) % 10 == 0;
    }

    public static string Chiffres(string? s) => new((s ?? string.Empty).Where(char.IsAsciiDigit).ToArray());

    /// <summary>Un n° de gestion sans blancs ni casse, pour comparer.</summary>
    public static string Compact(string? s) => string.Concat((s ?? string.Empty).Where(c => !char.IsWhiteSpace(c))).ToUpperInvariant();

    /// <summary>Majuscules sans accents ni ponctuation, espaces simples : pour comparer deux noms.</summary>
    public static string Normaliser(string? s)
    {
        var sb = new StringBuilder();
        foreach (var ch in (s ?? string.Empty).Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark) continue;
            sb.Append(char.IsLetterOrDigit(ch) ? char.ToUpperInvariant(ch) : ' ');
        }
        return string.Join(' ', sb.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }
}
