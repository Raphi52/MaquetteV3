using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// Le port d'un navire : le code de son quartier maritime (rcs.Navire.Port) et son nom, que RIG v2 affiche et imprime. RIG v2 le lit dans sa base commune (COMMUN_RIG.QUARTIER_MARITIME), que la V3
/// n'a pas ; sa propre copie de secours est cette liste (RigMetier\Inscription\QuartierMaritime.cs:46-94, GetQuartierMaritimeDev). Lot 7 du plan-502d009e, 30/12/2026.
/// </summary>
internal static class QuartiersMaritimes
{
    private static readonly SortedDictionary<string, string> Noms = new(StringComparer.OrdinalIgnoreCase)
    {
        ["AC"] = "Arcachon", ["AD"] = "Audierne", ["AJ"] = "Ajaccio", ["AY"] = "Auray", ["BA"] = "Bayonne", ["BI"] = "Bastia", ["BL"] = "Boulogne", ["BR"] = "Brest", ["BX"] = "Bordeaux",
        ["BY"] = "Saint-Barthélemy", ["CC"] = "Concarneau", ["CH"] = "Cherbourg", ["CM"] = "Camaret", ["CN"] = "Caen", ["CY"] = "Cayenne", ["DI"] = "Dzaoudzi", ["DK"] = "Dunkerque", ["DP"] = "Dieppe",
        ["DZ"] = "Douarnenez", ["FC"] = "Fécamp", ["FF"] = "Fort-de-France", ["GV"] = "Le Guilvinec", ["IO"] = "Oléron", ["LH"] = "Le Havre", ["LO"] = "Lorient", ["LR"] = "La Rochelle",
        ["LS"] = "Les Sables-d'Olonne", ["MA"] = "Marseille", ["MN"] = "Marennes", ["MT"] = "Martigues", ["MX"] = "Morlaix", ["NA"] = "Nantes", ["NC"] = "Nouméa", ["NI"] = "Nice", ["NO"] = "Noirmoutier",
        ["PL"] = "Paimpol", ["PP"] = "Pointe-à-Pitre", ["PV"] = "Port-Vendres", ["PY"] = "Papeete", ["RO"] = "Rouen", ["RU"] = "La Réunion", ["SB"] = "Saint-Brieuc", ["SM"] = "Saint-Malo",
        ["SN"] = "Saint-Nazaire", ["SP"] = "Saint-Pierre-et-Miquelon", ["ST"] = "Sète", ["SW"] = "Saint-Martin", ["TL"] = "Toulon", ["VA"] = "Vannes", ["YE"] = "Yeu",
    };

    /// <summary>Les mêmes, pour une lecture en base (ListeDeCodes) : l'envoi d'une hypothèque maritime y prend le nom du port.</summary>
    internal static (string Code, string Libelle)[] Valeurs => [.. Noms.Select(q => (q.Key, q.Value))];

    /// <summary>La liste à choisir, par nom de port.</summary>
    internal static CodeAChoisir[] Choix() => [.. Noms.OrderBy(q => q.Value, StringComparer.Create(System.Globalization.CultureInfo.GetCultureInfo("fr-FR"), ignoreCase: true)).Select(q => new CodeAChoisir(q.Key, q.Value))];

    internal static bool Connu(string code) => Noms.ContainsKey(code.Trim());

    /// <summary>Le nom du port ; un code hors de la liste se lit tel quel.</summary>
    internal static string Nom(string? code) => code?.Trim() is not { Length: > 0 } c ? "" : Noms.GetValueOrDefault(c, c);
}
