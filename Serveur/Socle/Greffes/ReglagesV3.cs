using RigV3.Contrats.EcransMain;
using RigV3.Contrats.Socle;

namespace RigV3.Serveur.Socle.Greffes;

/// <summary>
/// Un reglage du greffe que la V3 AJOUTE : il n'existe pas dans dbo.PARAMETRAGE de la V2, donc ni la reprise ni une migration ne le
/// posent dans soc.Reglage. Sans ligne, il vaut <paramref name="ParDefaut"/> : la route des reglages le montre a cette valeur, sans
/// auteur ni date, et la premiere modification cree sa ligne (EcritureReglage).
/// </summary>
/// <param name="Code">Son code dans soc.Reglage.</param>
/// <param name="Libelle">Ce que lit l'agent.</param>
/// <param name="ParDefaut">Sa valeur tant que sa ligne n'existe pas, celle que lit la fonction qui s'en sert.</param>
/// <param name="Utilisation">Ce que fait chaque valeur, comme PARAM_UTILISATION.</param>
public sealed record ReglageV3(string Code, string Libelle, string ParDefaut, string Utilisation)
{
    /// <summary>La ligne que montre la route tant que le reglage n'a jamais ete ecrit : sa valeur par defaut, sans auteur ni date.</summary>
    public ReglageGreffe Absent => new(Code, Libelle, ParDefaut, Utilisation, null, null, null, null);
}

/// <summary>
/// LES REGLAGES PROPRES A LA V3, declares ICI et nulle part ailleurs (decision du chef, plan des commandes web, 03/12/2026). Ce que
/// chacun obtient :
///   * la route GET des reglages le montre meme absent de la base, a sa valeur par defaut (<see cref="Completer"/>) ;
///   * la route PUT (EcritureReglage.ModifierAsync) cree sa ligne a la premiere modification, auteur et date poses, geste au journal
///     comme une modification ; tout AUTRE code absent reste refuse (404), comme Parametrage.UpdateValeurParametrage ;
///   * la reprise des reglages V2 -> V3 le garde tel qu'il est -- valeur, auteur, date -- au lieu de l'effacer, et sa comparaison ne
///     le compte pas comme ecart (RepriseReglages) : la V2 n'en a pas, elle n'a rien a en dire.
/// </summary>
public static class ReglagesV3
{
    /// <summary>L'automate des commandes web (AutomateCommandesWeb) : « 1 » l'allume ; absent, « 0 » ou autre valeur, il est eteint.</summary>
    public static readonly ReglageV3 AutomateCommandesWeb = new(RoutesTraitementCommandesWeb.ReglageAutomate, "Automate des commandes web",
        RoutesTraitementCommandesWeb.AutomateEteint,
        "1 = allumé : l'automate valide seul les commandes web qui passent (à chaque passe et par « Lancer l'automate ») ; 0, absent ou autre valeur = éteint.");

    public static IReadOnlyList<ReglageV3> Tous { get; } = [AutomateCommandesWeb];

    /// <summary>Le reglage propre a la V3 de ce code ; null pour un code de la V2 ou inconnu. Sans casse, comme le classement de la base
    /// pour soc.Reglage.Code.</summary>
    public static ReglageV3? De(string code) => Tous.FirstOrDefault(r => string.Equals(r.Code, code, StringComparison.OrdinalIgnoreCase));

    /// <summary>Les reglages lus dans la base, completes de chaque reglage propre a la V3 qui n'y a pas encore de ligne, a sa valeur par
    /// defaut. Les lignes lues gardent l'ordre de la base ; un reglage absent prend sa place dans l'ordre des codes.</summary>
    public static List<ReglageGreffe> Completer(List<ReglageGreffe> lus)
    {
        foreach (var propre in Tous)
        {
            if (lus.Any(r => string.Equals(r.Code, propre.Code, StringComparison.OrdinalIgnoreCase))) continue;
            var rang = lus.FindIndex(r => string.Compare(r.Code, propre.Code, StringComparison.OrdinalIgnoreCase) > 0);
            lus.Insert(rang < 0 ? lus.Count : rang, propre.Absent);
        }
        return lus;
    }
}
