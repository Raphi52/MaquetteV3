using System.ComponentModel;
using System.Globalization;
using System.Text.Json;

namespace RigV3Desktop.Pont;

// ============================================================
// LES PREMIERS OUTILS DE JARVITEL (lot 1 du plan « Jarvitel agit dans RIG », 18/12/2026) : lire ou se situer sans
// rien ecrire en base. Les lots suivants ajoutent leurs outils dans LEURS fichiers (Pont/OutilsJarvitel<Sujet>.cs).
//   contexte      qui est l'agent, quel greffe, quel ecran est ouvert, la date du jour
//   ecrans        les ecrans de l'application : code, titre, operation du menu, metier
//   ouvrir-ecran  ouvre un ecran dans l'application de l'agent, par le meme geste que le menu
//
// La liste des ecrans est calculee comme docs/formation/ecrans-par-metier.md (tests/SoclePassageCheck, SupportsFormation.cs) :
// les operations du menu (Pont/MenuAccueil.cs), le metier de chaque ecran (Metier/PerimetreProfil.cs) et ce qui est
// construit (Pont/CatalogueEcrans.cs). Le document est genere de ces sources ; l'outil les lit directement, il ne peut
// donc pas dire autre chose que le document regenere.
// ============================================================

/// <summary>La fenetre principale, vue des outils : posee par MainWindow quand l'application de l'agent s'ouvre.</summary>
public sealed class FenetreJarvitel(RacinePlanTravail racine, Action redessiner)
{
    /// <summary>Vrai une fois la page montee (ses onglets relus) et tant que la fenetre est ouverte.</summary>
    public bool Affichee => racine.Demarree && !racine.Fermee;

    /// <summary>L'ecran montre et les onglets ouverts, tels que la page les dessine.</summary>
    public (EcranDisponible? Montre, string? Dossier, OngletJarvitel[] Onglets) Lire()
    {
        if (!Affichee) return (null, null, []);
        var vue = racine.Plan.Vue();
        var montre = vue.Proc is { } proc ? OutilsJarvitelBase.Decrire(proc.Code, proc.Libelle) : null;
        var onglets = (vue.Onglets ?? []).Select(o => new OngletJarvitel(o.Code, o.Libelle, o.Actif)).ToArray();
        return (montre, vue.Dossier?.Numero, onglets);
    }

    /// <summary>Ouvre un ecran par le geste « ouvrir » du menu de l'accueil (Pont/Accueil.cs), puis redessine la page.</summary>
    public void Ouvrir(string code)
    {
        if (!Affichee) throw new InvalidOperationException("L'application de l'agent n'est pas encore affichée : réessaie dans un instant.");
        racine.Plan.SurGesteAccueil(new GesteIle("ouvrir", JsonSerializer.SerializeToElement(code)));
        redessiner();
    }
}

/// <summary>Un onglet ouvert dans l'application de l'agent.</summary>
public sealed record OngletJarvitel(string Code, string Titre, bool Actif);

/// <summary>L'agent connecte, tel que le serveur l'a reconnu dans la base du greffe.</summary>
public sealed record AgentJarvitel(string Compte, string Nom, string Service, bool EstAdministrateur);

/// <summary>Le greffe ouvert par la session.</summary>
public sealed record GreffeJarvitel(string Code, string? Nom, string Libelle);

/// <summary>Ce que rend l'outil « contexte ».</summary>
/// <param name="Mode">« serveur » (donnees du greffe) ou « demonstration » (aucun serveur : donnees d'exemple).</param>
/// <param name="EcranOuvert">L'ecran montre ; null sur l'accueil.</param>
/// <param name="DossierOuvert">Le numero de l'affaire ouverte ; null sinon.</param>
/// <param name="Date">La date du jour, AAAA-MM-JJ.</param>
/// <param name="Jour">La date du jour en clair (« vendredi 18 décembre 2026 »).</param>
/// <param name="Application">Le pid de l'application (celui de son fichier de porte).</param>
public sealed record ContexteJarvitel(string Mode, AgentJarvitel? Agent, GreffeJarvitel? Greffe, EcranDisponible? EcranOuvert,
                                      string? DossierOuvert, OngletJarvitel[] Onglets, string Date, string Jour, int Application);

/// <summary>Un ecran de l'application.</summary>
/// <param name="Code">Son code, celui de la procedure de RIG V2 (PROC_COMMANDES_WEB) : ce qu'« ouvrir-ecran » attend.</param>
/// <param name="Titre">Son nom au menu (sinon celui de son onglet).</param>
/// <param name="Detail">Ce qu'on y trouve, en clair.</param>
/// <param name="Operations">Les operations du menu qui le rangent ; vide = ouvert par la recherche (Ctrl K) ou un autre ecran.</param>
/// <param name="Metiers">RCS, Judiciaire, Endettement ; « Tous » pour un ecran commun.</param>
/// <param name="Construit">Vrai si l'ecran est construit dans la V3 ; faux = il s'ouvre sur « a venir ».</param>
public sealed record EcranDisponible(string Code, string Titre, string Detail, string[] Operations, string[] Metiers, bool Construit);

public sealed record ParametresEcrans(
    [Description("RCS, Judiciaire ou Endettement : les écrans de ce métier et les écrans communs ; absent = tous")]
    string? Metier = null,
    [Description("vrai = seulement les écrans déjà construits dans la V3")]
    bool SeulementConstruits = false);

public sealed record ParametresOuvrirEcran(
    [Description("le code de l'écran (ex. PROC_COMMANDES_WEB), donné par l'outil « ecrans »")]
    string Code);

public static class OutilsJarvitelBase
{
    /// <summary>La fenetre principale de l'application ; null tant qu'elle n'est pas ouverte (ou dans un banc).</summary>
    public static FenetreJarvitel? Fenetre { get; set; }

    /// <summary>Les metiers du greffe, par domaine (Metier/JeuDemo.cs, DomaineGed), nommes comme les supports de formation.</summary>
    private static readonly (string Domaine, string Nom)[] Metiers =
        [(DomaineGed.Rcs, "RCS"), (DomaineGed.Judiciaire, "Judiciaire"), (DomaineGed.Endettement, "Endettement")];

    private const string Tous = "Tous";

    [OutilJarvitel("contexte", Description = "Qui est l'agent connecté, quel greffe est ouvert, quel écran il regarde et la date du jour. À lire en premier.")]
    public static ContexteJarvitel Contexte()
    {
        var identite = SessionAgent.Identite;
        var agent = identite is { Admis: true, Agent: { } a } ? new AgentJarvitel(a.CompteWindows, a.NomAffiche, a.Service, a.EstAdministrateur) : null;
        var greffe = SessionAgent.Greffe is { } g ? new GreffeJarvitel(g.Code, g.Nom, g.Libelle) : null;
        (EcranDisponible? Montre, string? Dossier, OngletJarvitel[] Onglets) lu = Fenetre is { } fenetre ? fenetre.Lire() : (null, null, []);
        var (montre, dossier, onglets) = lu;
        var maintenant = DateTime.Now;
        return new ContexteJarvitel(agent is null ? "demonstration" : "serveur", agent, greffe, montre, dossier, onglets,
                                    maintenant.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                                    maintenant.ToString("dddd d MMMM yyyy", CultureInfo.GetCultureInfo("fr-FR")),
                                    Environment.ProcessId);
    }

    [OutilJarvitel("ecrans", Description = "Les écrans de RIG : code, titre, opération du menu, métier, et s'il est déjà construit. Le code sert à « ouvrir-ecran ».")]
    public static EcranDisponible[] Ecrans(ParametresEcrans parametres)
    {
        string? metier = null;
        if (!string.IsNullOrWhiteSpace(parametres.Metier))
        {
            metier = Metiers.FirstOrDefault(m => m.Nom.Equals(parametres.Metier.Trim(), StringComparison.OrdinalIgnoreCase)
                                                 || m.Domaine.Equals(parametres.Metier.Trim(), StringComparison.OrdinalIgnoreCase)).Nom
                     ?? throw new ArgumentException($"Métier inconnu « {parametres.Metier} » : RCS, Judiciaire ou Endettement.");
        }
        return [.. TousLesEcrans().Where(e => (metier is null || e.Metiers.Contains(metier) || e.Metiers.Contains(Tous))
                                              && (!parametres.SeulementConstruits || e.Construit))];
    }

    [OutilJarvitel("ouvrir-ecran", Description = "Ouvre un écran dans l'application de l'agent, comme son menu : l'agent le voit s'ouvrir. Rien n'est écrit en base.")]
    public static object OuvrirEcran(ParametresOuvrirEcran parametres)
    {
        var code = parametres.Code.Trim();
        var ecran = TousLesEcrans().FirstOrDefault(e => e.Code.Equals(code, StringComparison.OrdinalIgnoreCase))
                    ?? throw new ArgumentException($"Écran inconnu « {parametres.Code} » : l'outil « ecrans » donne les codes.");
        var fenetre = Fenetre ?? throw new InvalidOperationException("Aucune fenêtre principale de RIG n'est ouverte dans cette application.");
        fenetre.Ouvrir(ecran.Code);
        return new { ouvert = ecran, ecranMontre = fenetre.Lire().Montre };
    }

    /// <summary>Un ecran par son code, nomme au besoin par <paramref name="titre"/>.</summary>
    internal static EcranDisponible Decrire(string code, string titre)
        => TousLesEcrans().FirstOrDefault(e => e.Code == code) ?? new EcranDisponible(code, titre, "", [], [Tous], false);

    /// <summary>Les ecrans du menu (operations, puis hors operation), puis ceux du catalogue qu'aucun menu ne nomme.</summary>
    public static IReadOnlyList<EcranDisponible> TousLesEcrans()
    {
        var construits = CatalogueEcrans.Familles.SelectMany(f => f.Ecrans).ToDictionary(e => e.Code, e => e.Libelle, StringComparer.Ordinal);
        var parCode = new Dictionary<string, (EntreeMenu Entree, List<string> Operations)>(StringComparer.Ordinal);
        // L'entree SANS groupe d'abord (EntreeMenu.Groupe, plan-2e5c5f29 lot 1) : elle nomme l'ecran (« Modifier une instance »), les entrees a groupe
        // (« Ordonnances présidentielles ») n'ajoutent que leur operation. OrderBy est stable : l'ordre du menu reste.
        foreach (var (entree, operation) in MenuAccueil.Moments.SelectMany(m => m.Ecrans.Select(e => (e, (string?)m.Titre)))
                                            .Concat(MenuAccueil.HorsOperations.Select(e => (e, (string?)null)))
                                            .OrderBy(x => x.e.Groupe is null ? 0 : 1))
        {
            if (!parCode.TryGetValue(entree.Code, out var connu)) parCode[entree.Code] = connu = (entree, []);
            if (operation is not null && !connu.Operations.Contains(operation)) connu.Operations.Add(operation);
        }
        var ecrans = parCode.Values.Select(x => new EcranDisponible(x.Entree.Code, x.Entree.Libelle, x.Entree.Detail, [.. x.Operations],
                                                                  MetiersDe(x.Entree.Code), construits.ContainsKey(x.Entree.Code))).ToList();
        ecrans.AddRange(construits.Where(c => !parCode.ContainsKey(c.Key))
                                  .Select(c => new EcranDisponible(c.Key, c.Value, "", [], MetiersDe(c.Key), true)));
        return ecrans;
    }

    private static string[] MetiersDe(string code)
    {
        var reserve = PerimetreProfil.Reserve(code);
        return reserve.Length == 0 ? [Tous] : [.. Metiers.Where(m => reserve.Contains(m.Domaine)).Select(m => m.Nom)];
    }
}
