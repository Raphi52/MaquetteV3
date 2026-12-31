using System.Text.RegularExpressions;

namespace RigV3.Contrats.EcransGeneres;

/// <summary>
/// LES TYPES D'INSCRIPTION D'ENDETTEMENT EN MOTS DE GREFFIER, pour l'écran et le serveur (lot 8 du plan-502d009e, 30/12/2026). Les cases d'un état : celles de la réquisition de RIG v2 (REQUI,
/// frmRechLET.cs:2739-2764 ; EcritureDocumentsRequi.Cases), au même code, en clair.
/// </summary>
public static class TypesInscription
{
    /// <summary>« Tout » de RIG v2 : toutes les cases sauf le proxénétisme, qui se coche à part.</summary>
    public const string Toutes = "Toutes les inscriptions (sauf proxénétisme)";

    /// <summary>Le code de la case de RIG v2 et son libellé, des plus demandées aux plus rares.</summary>
    public static readonly IReadOnlyList<(string Case, string Libelle)> Cases =
    [
        ("SS", "Sécurité sociale"), ("PT", "Trésor public"), ("PN", "Nantissement du fonds"), ("PV", "Privilège du vendeur"), ("PNOM", "Nantissement de l'outillage"),
        ("CB", "Crédit-bail"), ("L", "Location et réserve de propriété"), ("PECN", "Protêt et certificat de non-paiement"), ("F", "Prêt et délai"), ("W", "Warrant"), ("WA", "Warrant agricole"),
        ("IN", "Inaliénabilité"), ("D", "Déclaration de créance"), ("G", "Gage sans dépossession"), ("K", "Gage des stocks"), ("NP", "Nantissement de parts de société"),
        ("SC", "Nantissement judiciaire de parts"), ("SP", "Saisie pénale du fonds"), ("U", "Insalubrité"), ("HF", "Hypothèque fluviale"), ("JF", "Propriété d'un bateau"),
        ("SF", "Saisie d'un bateau"), ("Q", "Hypothèque maritime"), ("SM", "Saisie d'un navire"), ("X", "Proxénétisme"),
    ];

    /// <summary>Le libellé d'un type (rcs.TypeSurete.Code) ; un type inconnu : null, le greffe a le sien.</summary>
    public static string? Libelle(string code) => Types.GetValueOrDefault(code.Trim());

    /// <summary>Tous les types, « code · libellé », dans l'ordre des codes : la liste de la saisie sans serveur.</summary>
    public static string[] Choix => [.. Types.OrderBy(t => t.Key, StringComparer.Ordinal).Select(t => $"{t.Key} · {t.Value}")];

    /// <summary>Le nom qu'une demande porte en base, sans les sigles de RIG v2 : « MMA sur l'inscription 1 », « Inscription de type N (INS_FC) en date du… », « DUPONT (INS_GD) »
    /// (Inscription.NomDemande et NomDemandeValidee, que les demandes reprises de la V2 gardent). La page de saisie a la meme regle (web/src/ecrans/endettement/inscription.ts, nomDeDemande).</summary>
    public static string NomDeDemande(string nom)
    {
        // Une demande reçue par surveillance porte sa référence devant : « MO26TR00000010 - MMA sur l'inscription… ».
        nom = Regex.Replace(nom, @"\bMMA sur (?=l['’]inscription)", "Mention en marge sur ");
        nom = Regex.Replace(nom, @"\s*\((?:INS_\w*)?\)", "");
        return Regex.Replace(nom, @"Inscription de type (\w+)", m => Libelle(m.Groups[1].Value) ?? m.Value);
    }

    /// <summary>Ces types au nom que tous les écrans leur donnent, dans l'ordre alphabétique.</summary>
    public static CodeAChoisir[] Nommer(IEnumerable<CodeAChoisir> types)
        => [.. types.Select(t => t with { Libelle = Libelle(t.Code) ?? t.Libelle }).OrderBy(t => t.Libelle, StringComparer.Create(System.Globalization.CultureInfo.GetCultureInfo("fr-FR"), true))];

    private static readonly Dictionary<string, string> Types = new(StringComparer.OrdinalIgnoreCase)
    {
        ["A"] = "Nantissement de fonds artisanal", ["B"] = "Nantissement de fonds agricole", ["C"] = "Crédit-bail", ["D"] = "Déclaration de créance", ["E"] = "Certificat de non-paiement",
        ["F"] = "Prêt et délai", ["G"] = "Gage sans dépossession", ["H"] = "Hypothèque fluviale", ["I"] = "Inaliénabilité", ["J"] = "Nantissement judiciaire du fonds", ["JF"] = "Propriété d'un bateau fluvial",
        ["K"] = "Gage de stocks", ["L"] = "Location", ["M"] = "Privilège de l'ANAEM", ["N"] = "Nantissement de fonds de commerce", ["NP"] = "Nantissement de parts de sociétés",
        ["O"] = "Nantissement d'outillage", ["P"] = "Protêt", ["Q"] = "Hypothèque maritime", ["R"] = "Réserve de propriété", ["S"] = "Privilège de la Sécurité sociale", ["SF"] = "Saisie d'un bateau fluvial",
        ["SM"] = "Saisie d'un navire", ["SP"] = "Saisie pénale de fonds de commerce", ["T"] = "Privilège du Trésor", ["U"] = "Insalubrité", ["V"] = "Privilège du vendeur", ["W"] = "Warrant", ["WA"] = "Warrant agricole",
        ["X"] = "Proxénétisme", ["Y"] = "Nantissement de parts de SCI", ["Z"] = "Nantissement judiciaire de parts de SCI",
    };
}
