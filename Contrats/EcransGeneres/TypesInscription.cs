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
    public static string? Libelle(string code) => Types.GetValueOrDefault(code);

    private static readonly Dictionary<string, string> Types = new(StringComparer.OrdinalIgnoreCase)
    {
        ["A"] = "Nantissement du fonds artisanal", ["B"] = "Nantissement du fonds agricole", ["C"] = "Crédit-bail", ["D"] = "Déclaration de créance", ["E"] = "Certificat de non-paiement",
        ["F"] = "Prêt et délai", ["G"] = "Gage sans dépossession", ["H"] = "Hypothèque fluviale", ["I"] = "Inaliénabilité", ["J"] = "Nantissement judiciaire du fonds", ["JF"] = "Propriété d'un bateau",
        ["K"] = "Gage des stocks", ["L"] = "Location", ["M"] = "Privilège de l'ANAEM", ["N"] = "Nantissement du fonds de commerce", ["NP"] = "Nantissement de parts de société",
        ["O"] = "Nantissement de l'outillage", ["P"] = "Protêt", ["Q"] = "Hypothèque maritime", ["R"] = "Réserve de propriété", ["S"] = "Sécurité sociale", ["SF"] = "Saisie d'un bateau",
        ["SM"] = "Saisie d'un navire", ["SP"] = "Saisie pénale du fonds", ["T"] = "Trésor public", ["U"] = "Insalubrité", ["V"] = "Privilège du vendeur", ["W"] = "Warrant", ["WA"] = "Warrant agricole",
        ["X"] = "Proxénétisme", ["Y"] = "Nantissement de parts de SCI", ["Z"] = "Nantissement judiciaire de parts de SCI",
    };
}
