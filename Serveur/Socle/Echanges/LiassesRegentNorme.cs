using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace RigV3.Serveur.Socle.Echanges;

/// <summary>
/// La norme REGENT V2016-02 telle que RIG v2 l'applique (lot 15 du plan-9ec7f16d) : quels modules porte un évènement, et comment chaque rubrique se nettoie. Sources :
/// GestionModules.cs (_dicoEvtModule, _dicoEvtModuleObligatoire), RequetesConditionnellesEvenements.cs et Format.cs de NormeCfeV2016-02.
/// </summary>
internal static class NormeRegent
{
    // Seuls les modules que RIG v2 remplit : JGF, JGM, JQU, LIU... y sont prévus mais toujours vides (aucune des 7 370 liasses émises depuis 2025).
    private static readonly string[] Creation = ["ICE", "NDE", "ORE", "PEE", "LGE", "ACE", "CAE", "SAE", "IDE"];
    private static readonly string[] MentionEtablissement = ["CPU", "ICE", "IAE", "ORE", "PEE", "DEE", "LGE", "ACE", "CAE", "SAE"];

    // Un transfert d'établissement (56) ferme l'ancien ; une ouverture (54), non.
    private static readonly string[] Transfert = ["ICE", "NDE", "IAE", "ORE", "PEE", "DEE", "LGE", "ACE", "CAE", "SAE", "IDE"];

    private static (string[] Modules, string[] Obligatoires) M(string[] modules, string[] autres, string[] obligatoires) => ([.. modules, .. autres], obligatoires);

    private static readonly Dictionary<string, (string[] Modules, string[] Obligatoires)> Evenements = new()
    {
        ["11M"] = M(["ICM", "FJM", "IPU", "SIU", "CPU", "ICE", "IAE", "DEE"], [], ["ICM", "FJM", "IPU", "SIU", "ICE", "IAE", "DEE"]),
        ["12M"] = M(["ICM", "FJM", "IPU", "SIU", "CPU"], [], ["ICM", "FJM", "IPU", "SIU", "CPU"]),
        ["16P"] = M(["ICP", "IPU"], [], ["ICP", "IPU"]),
        ["21P"] = M(["ICP", "IPU", "SIU", "CPU", "ISU", "ICE"], [], ["ICP", "IPU", "ICE"]),
        ["27P"] = M(["ICP", "GCS", "IPU", "SIU", "CPU", "ICE", "ACE", "CAE"], [], ["ICP", "GCS", "IPU", "SIU", "CPU", "ICE", "ACE"]),
        ["29P"] = M(["ICP", "IPU", "SIU"], MentionEtablissement, ["ICP", "IPU"]),
        ["40P"] = M(["ICP", "IPU", "CPU", "GFE"], [], ["ICP", "IPU"]),
        ["41P"] = M(["ICP", "CAP", "IPU", "CPU", "GFE"], [], ["ICP", "IPU"]),
        ["54P"] = M(["ICP", "IPU", "SIU", "CPU"], Creation, ["IPU", "ICE", "ORE", "ACE", "SAE"]),
        ["56P"] = M(["ICP", "IPU", "SIU", "CPU"], Transfert, ["ICP", "IPU", "ICE", "IAE", "DEE", "ACE", "SAE"]),
        ["80P"] = M(["ICP", "IPU", "SIU", "IAE", "DEE"], [], ["ICP", "IPU", "IAE", "DEE"]),
        ["94P"] = M(["ICP", "IPU", "SIU", "ICE"], [], ["ICP", "IPU", "ICE"]),
        ["96P"] = M(["ICP", "IPU", "SIU"], [], ["ICP", "IPU", "SIU"]),
        ["29M"] = M(["ICM", "FJM", "IPU", "SIU"], MentionEtablissement, ["ICM", "FJM", "IPU", "SIU"]),
        ["40M"] = M(["ICM", "FJM", "IPU", "SIU", "CPU", "GFE"], [], ["ICM", "FJM", "IPU", "SIU"]),
        ["51M"] = M(["ICM", "FJM", "IPU", "SIU", "CPU"], Creation, ["ICM", "FJM", "IPU", "SIU", "ICE", "ORE", "ACE", "SAE"]),
        ["52M"] = M(["ICM", "FJM", "IPU", "SIU", "CPU"], Creation, ["ICM", "FJM", "IPU", "SIU", "ICE", "ORE", "ACE", "SAE"]),
        ["54M"] = M(["ICM", "FJM", "IPU", "SIU", "CPU"], Creation, ["ICM", "FJM", "IPU", "ICE", "ORE", "ACE", "SAE"]),
        ["56M"] = M(["ICM", "FJM", "IPU", "SIU", "CPU"], Transfert, ["ICM", "FJM", "IPU", "ICE", "IAE", "DEE", "ACE", "SAE"]),
        ["60M"] = M(["ICM", "FJM", "IPU", "SIU", "ICE", "IAE"], [], ["ICM", "FJM", "IPU", "ICE"]),
        ["61M"] = M(["ICM", "FJM", "IPU", "SIU", "CPU", "ICE", "ORE", "PEE", "LGE", "ACE", "CAE", "SAE"], [], ["ICM", "FJM", "IPU", "ICE", "ORE", "ACE"]),
        ["80M"] = M(["ICM", "FJM", "IPU", "SIU", "IAE", "DEE"], [], ["ICM", "FJM", "IPU", "IAE", "DEE"]),
        ["94M"] = M(["ICM", "IPU", "SIU", "ICE"], [], ["ICM", "IPU", "ICE"]),
        ["96M"] = M(["ICM", "IPU", "SIU"], [], ["ICM", "IPU", "SIU"])
    };

    public static bool Connait(string evenement) => Evenements.ContainsKey(evenement);

    /// <summary>Les modules des évènements, sans ceux que leur condition écarte (LiasseCfe._SetModulesXXX), et ceux qui sont obligatoires.</summary>
    public static (HashSet<string> Modules, HashSet<string> Obligatoires) Modules(IEnumerable<string> evenements, Func<string, IReadOnlySet<string>> ecartes)
    {
        var (modules, obligatoires) = (new HashSet<string>(), new HashSet<string>());
        foreach (var e in evenements)
        {
            modules.UnionWith(Evenements[e].Modules.Except(ecartes(e)));
            obligatoires.UnionWith(Evenements[e].Obligatoires);
        }
        // GFE, le groupe des établissements fermés, rend son module IAE obligatoire partout (_dicoGrpModuleObligatoire).
        obligatoires.Add("IAE");
        return (modules, obligatoires);
    }

    // ------------------------------------------------------------------------------------------------ LES RUBRIQUES

    // Recopié tel quel : la V2 a écrit « &quot; » et « &lt; » dans l'expression, qui interdit donc < > et " mais admet & et ;.
    private const string Alphanumerique = @"[^\p{L}\d\s\.,\[\]\{\}€@#\-\(\)/='\+:\?!&quot;%&amp;\*;&lt;&gt;]";
    private const string Alphabetique = @"[^\p{L}\s\.,\[\]\{\}€@#\-\(\)/='\+:\?!&quot;%&amp;\*;&lt;&gt;]";

    /// <summary>Format._FiltrerCaracteresInterdits : un caractère interdit devient un blanc, sinon un point, sinon rien ; une rubrique obligatoire vide vaut « . ».</summary>
    private static string Nettoyer(string? valeur, string interdits, string? motif, bool obligatoire)
    {
        var r = valeur ?? "";
        if (r != "")
        {
            var remplacant = !Regex.IsMatch(" ", interdits) ? " " : !Regex.IsMatch(".", interdits) ? "." : "";
            r = Regex.Replace(Regex.Replace(r, interdits, remplacant), @"\s+", " ").Trim();
            if (motif is not null && !Regex.IsMatch(r, motif)) r = "";
        }
        return r == "" && obligatoire ? "." : r;
    }

    private static string? Rendre(string valeur, int max, bool obligatoire)
    {
        if (valeur.Length > max) valeur = valeur[..max];
        return valeur == "" && !obligatoire ? null : valeur;
    }

    // Coupé d'abord, nettoyé ensuite : les requêtes de RIG v2 coupent à la longueur de la rubrique (left(...)), un blanc en fin de coupe tombe donc au nettoyage.
    public static string? Texte(string? valeur, int max, bool obligatoire = false) => Rendre(Nettoyer(Couper(valeur, max), Alphanumerique, null, obligatoire), max, obligatoire);
    public static string? Lettres(string? valeur, int max) => Rendre(Nettoyer(Couper(valeur, max), Alphabetique, null, false), max, false);
    public static string? Couper(string? valeur, int max) => valeur is { } v && v.Length > max ? v[..max] : valeur;
    public static string? Nom(string? valeur, int max, bool obligatoire = false) => Rendre(Nettoyer(valeur, @"[^\p{L}\s\-']", null, obligatoire), max, obligatoire);
    public static string? Code(string? valeur, string interdits, string motif, bool obligatoire) => Rendre(Nettoyer(valeur, interdits, motif, obligatoire), int.MaxValue, obligatoire);

    /// <summary>FiltrerNumLongueurMax : une rubrique obligatoire vide vaut « 0 ».</summary>
    public static string? Nombre(string? valeur, int max, bool obligatoire)
    {
        var r = Rendre(Nettoyer(valeur, @"[^\d]", null, false), max, false);
        return r ?? (obligatoire ? "0" : null);
    }

    /// <summary>Un numéro de longueur fixe complété par des zéros ; tout à zéro : « . » (FiltreSIRENObligatoireAndPointXSD, FiltrerNICObligatoireAndPointXSD).</summary>
    public static string Numero(string? valeur, int longueur)
    {
        var r = Nettoyer(valeur, @"[^\d]", null, false).PadLeft(longueur, '0')[..longueur];
        return r.Trim('0') == "" ? "." : r;
    }

    public static string? Chiffre(string? valeur, string admis, bool obligatoire = true) => Code(valeur, $"[^{admis}]", $"[{admis}]", obligatoire);
    public static string? CodeInsee(string? valeur)
        => Code(valeur, @"[^\dAB]", @"((2A|2B|[0-2]{1}[1-9]{1}|10|[3-8]{1}\d{1}|[9]{1}[0-5]{1})\d{3})|(97[1-8]{1}\d{2})|(98[4-9]\d{2})|(99[1-5]\d{2})|99998", true);
    public static string? Liasse(string? valeur) => Code(valeur, @"[^\p{Lu}\d]", @"\p{Lu}{1}[\d\p{Lu}]{11}", false);
    public static string? Centre(string? valeur) => Code(valeur, @"[^\d\p{Lu}]", @"\p{Lu}{1}[\d\p{Lu}]{4}", false);
    public static string? Courriel(string? valeur)
        => Rendre(Nettoyer(valeur, @"[^\p{L}\p{N}_\-\.@]", @"[\p{L}\p{N}_\-]+(\.[\p{L}\p{N}_\-]+)*@[\p{L}\p{N}_\-]+(\.[\p{L}\p{N}_\-]+)+", false), 80, false);

    /// <summary>FiltrerNumTel : 14 chiffres au plus.</summary>
    public static string? Telephone(string? valeur) => Rendre(Nettoyer(valeur, @"[^\d]", null, false), 14, false);

    public static string Date(DateTime? valeur) => valeur?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? ".";
    /// <summary>TraiterDateTime : une date obligatoire absente vaut le 01/01/1800.</summary>
    public static string DateObligatoire(DateTime? valeur) => Date(valeur ?? new DateTime(1800, 1, 1));

    /// <summary>TraiterPrenoms : quatre prénoms au plus, coupés au blanc, de vingt caractères au plus.</summary>
    public static IEnumerable<string?> Prenoms(string? valeur)
        => string.IsNullOrWhiteSpace(valeur) ? ["."] : valeur.Split(' ').Take(4).Select(p => Nom(p, 20, true));

    /// <summary>FiltrerNomUsage : un nom d'usage égal au nom de naissance ne s'écrit pas.</summary>
    public static string? NomUsage(string? valeur, string? naissance)
    {
        static string Plat(string s) => s.Replace(" ", "").Replace("-", "").Replace("'", "").ToUpper(CultureInfo.CurrentCulture);
        var usage = Nom(valeur, 100);
        return usage is not null && naissance is not null && Plat(usage) == Plat(naissance) ? null : usage;
    }

    public static string? OuiNon(bool? oui, bool? non) => oui == true ? "O" : non == true ? "N" : null;

    // ------------------------------------------------------------------------------------------------ LES NOEUDS

    /// <summary>Une rubrique ; null si elle n'a pas de valeur.</summary>
    public static XElement? E(string nom, string? valeur) => valeur is null ? null : new XElement(nom, valeur);

    /// <summary>Un bloc de rubriques. Vide, ou rempli des seuls « . » sans être obligatoire : null (LiasseCfe.FiltreNoeud, FiltreModule).</summary>
    public static XElement? Bloc(string nom, bool obligatoire, params object?[] contenu)
    {
        var bloc = new XElement(nom, contenu);
        if (!bloc.HasElements) return null;
        return obligatoire || bloc.Value.Replace(".", "").Trim() != "" ? bloc : null;
    }
}
