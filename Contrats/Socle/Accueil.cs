namespace RigV3.Contrats.Socle;

// L'ACCUEIL DE L'AGENT (lot 3 du plan-78e3a1ea, 18/12/2026) : les chiffres clés du greffe (TRA-003), les alertes adressées à l'agent
// (TRA-018) et ce que le menu lui ouvre (TRA-019). Le serveur : Serveur/Socle/Accueil/ModuleAccueil.cs ; l'écran : Pont/ChiffresAccueil.cs.
// Les comptes des listes en attente (EXP-013) gardent leur adresse : RoutesAlertes (Contrats/EcransMain/LectureAlertes.cs).

/// <summary>Les adresses de l'accueil. Chacune porte le code du greffe : tout se lit dans la base V3 de CE greffe (404 greffe inconnu, 503
/// base muette, sans repli) ; l'agent est celui de la session (401 sans elle).</summary>
public static class RoutesAccueil
{
    /// <summary>GET -> <see cref="ChiffresAccueil"/> : le tableau de bord du jour, pour l'agent et pour le greffe.</summary>
    public const string Chiffres = "/socle/greffes/{greffe}/accueil/chiffres";

    /// <summary>GET -> <see cref="AlertesAgent"/> : les alertes adressées à l'agent qui appelle, non acquittées.</summary>
    public const string Alertes = "/socle/greffes/{greffe}/accueil/alertes";

    /// <summary>POST <see cref="MarqueAlerte"/> -> <see cref="AlerteAgent"/> : lue ou non lue (« Marquer comme lue / non lue »).</summary>
    public const string Lue = "/socle/greffes/{greffe}/accueil/alertes/{id}/lue";

    /// <summary>POST -> <see cref="AlerteAgent"/> : « Marquer comme traitée », l'alerte est acquittée et quitte la liste.</summary>
    public const string Acquitter = "/socle/greffes/{greffe}/accueil/alertes/{id}/acquitter";

    /// <summary>POST <see cref="FonctionsDuMenu"/> -> <see cref="DroitsDuMenu"/> : celles que l'agent peut ouvrir.</summary>
    public const string Menu = "/socle/greffes/{greffe}/accueil/menu";

    /// <summary>L'adresse d'une de ces routes pour le greffe <paramref name="greffe"/> et, s'il y en a une, l'alerte <paramref name="id"/>.</summary>
    public static string Pour(string route, string greffe, int? id = null)
        => route.Replace("{greffe}", Uri.EscapeDataString(greffe)).Replace("{id}", id?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "{id}");

    /// <summary>Le nom de l'écran, écrit au journal des gestes par la lecture et l'acquittement d'une alerte.</summary>
    public const string Ecran = "Accueil";
}

// ---------------------------------------------------------------- TRA-003 : les chiffres clés

/// <summary>Les familles du tableau de bord de RIG v2 (PROC_ACCUEIL, GraphiqueTableauDeBord.eGraphique), dans son ordre.</summary>
public static class FamillesChiffres
{
    public const string Formalites = "formalites", Dca = "dca", Inscriptions = "inscriptions", Radiations = "radiations", Requisitions = "requisitions";
}

/// <summary>Une jauge du tableau de bord : ce qui a été validé aujourd'hui dans une famille.</summary>
/// <param name="Code">Une valeur de <see cref="FamillesChiffres"/>.</param>
/// <param name="Libelle">Le titre de la jauge de RIG v2 (« Formalités validées »).</param>
/// <param name="Agent">Les demandes de la famille que l'agent a validées depuis minuit.</param>
/// <param name="Greffe">Celles de tout le greffe.</param>
/// <param name="EchelleAgent">Le haut de la jauge de l'agent : le réglage du greffe (MAXVALUE_ONLYUSER_GRAPH_*), sinon le défaut de RIG v2.</param>
/// <param name="EchelleGreffe">Celui de la jauge du greffe (MAXVALUE_GRAPH_*), de même.</param>
/// <param name="Tranches">Le nombre de couleurs de la jauge (5 ou 4), du rouge au vert.</param>
/// <param name="Reclamations">Réclamations du jour (formalités et DCA seulement, comme RIG v2) : null pour les autres familles.</param>
/// <param name="Refus">Refus du jour, de même.</param>
public sealed record ChiffreFamille(string Code, string Libelle, int Agent, int Greffe, int EchelleAgent, int EchelleGreffe, int Tranches,
                                    ChiffreAgentGreffe? Reclamations, ChiffreAgentGreffe? Refus);

/// <summary>Un compte pour l'agent et pour le greffe.</summary>
public sealed record ChiffreAgentGreffe(int Agent, int Greffe);

/// <summary>Une demande à traiter dont le délai est passé (liste du chiffre « Hors délai légal »).</summary>
/// <param name="Jours">Les jours depuis sa création.</param>
public sealed record DemandeHorsDelai(string Numero, string Nom, string Dossier, DateTime Creation, int Jours);

/// <summary>Le tableau de bord du jour.</summary>
/// <param name="Jour">Le jour compté (minuit du serveur).</param>
/// <param name="TousLesAgents">RIG v2 montre les chiffres de tout le greffe à cet agent (service CDG) ; sinon les siens.</param>
/// <param name="Traites">Toutes les demandes validées depuis minuit, toutes familles confondues.</param>
/// <param name="ATraiter">Les demandes que le greffe doit encore traiter (arrivées, qualifiées, interrompues, en attente).</param>
/// <param name="HorsDelai">Parmi elles, celles dont la création a plus de <see cref="ChiffresAccueil.DelaiLegalJours"/> jours.</param>
/// <param name="PlusAnciennes">Les plus anciennes de celles-ci, au plus <see cref="ChiffresAccueil.PlafondListe"/>.</param>
public sealed record ChiffresAccueil(DateTime Jour, bool TousLesAgents, ChiffreFamille[] Familles, ChiffreAgentGreffe Traites,
                                     int ATraiter, int HorsDelai, DemandeHorsDelai[] PlusAnciennes)
{
    /// <summary>Le délai de traitement d'une demande que l'accueil tient depuis la maquette (JeuDemo.DelaiLegalJours) : le même que le
    /// widget « Délais à tenir » (Pont/WidgetsAccueil.cs). RIG v2 n'en a pas : à valider (docs/reconstruction/transverse-accueil.md).</summary>
    public const int DelaiLegalJours = 7;

    /// <summary>Au-delà, une demande restée ouverte est un oubli : la même fenêtre que le widget « Délais à tenir ».</summary>
    public const int JoursRegardes = 90;

    public const int PlafondListe = 50;
}

// ---------------------------------------------------------------- TRA-018 : les alertes de l'agent

/// <summary>Les niveaux d'une alerte d'agent (ALRTUTIL_CATEGORIE, AlerteUtilisateur.EnumCategorieAlerteUtilisateur de RIG v2).</summary>
public static class CategoriesAlerteAgent
{
    public const string Information = "Information", Avertissement = "Warning", Erreur = "Erreur";
}

/// <summary>Une alerte adressée à un agent (tra.AlerteAgent ; ALERTE_UTILISATEUR de RIG v2).</summary>
/// <param name="Libelle">Sa première ligne.</param>
/// <param name="Texte">Le reste : les lignes suivantes du libellé, ou la description de l'actualité qui l'a créée ; vide sans.</param>
/// <param name="Categorie">Une valeur de <see cref="CategoriesAlerteAgent"/>.</param>
/// <param name="LueLe">Null : pas encore lue (RIG v2 l'écrit en gras).</param>
/// <param name="AcquitteeLe">Null tant qu'elle n'est pas traitée.</param>
public sealed record AlerteAgent(int Id, string Libelle, string Texte, string Categorie, DateTime CreeeLe, DateTime? LueLe, DateTime? AcquitteeLe);

/// <summary>Les alertes de l'agent, la plus récente d'abord.</summary>
public sealed record AlertesAgent(AlerteAgent[] Alertes)
{
    public int NonLues => Alertes.Count(a => a.LueLe is null);
}

/// <summary>Le corps de <see cref="RoutesAccueil.Lue"/>.</summary>
public sealed record MarqueAlerte(bool Lue);

// ---------------------------------------------------------------- TRA-019 : le menu

/// <summary>Les codes des écrans du menu de l'accueil.</summary>
public sealed record FonctionsDuMenu(string[] Codes);

/// <summary>Un écran du menu et ce qu'en dit le catalogue des fonctions du greffe.</summary>
/// <param name="Connue">Le code est une fonction de RIG v2 (soc.Fonction) ; sinon c'est un écran de la V3, ouvert à tous.</param>
/// <param name="Autorisee">L'agent peut l'ouvrir : il a la fonction (soc.Droit), ou elle n'est pas une fonction de RIG v2.</param>
public sealed record FonctionMenu(string Code, bool Connue, bool Autorisee);

public sealed record DroitsDuMenu(FonctionMenu[] Fonctions)
{
    /// <summary>Le message de RIG v2 quand on ouvre une fonction interdite (FORM_ACCUEIL._ExecuteProcessusFromMenu).</summary>
    public static string Refus(string code) => $"Vous n'êtes pas autorisé à exécuter le processus '{code}'.";
}
