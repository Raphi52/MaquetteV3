namespace RigV3.Contrats.EcransMain;

// Un numéro du greffe qui n'est pas celui d'un dossier RCS : une procédure collective, une instance ou une inscription, et ce que sa page
// montre (plan-000b8029, lot 6, 17/12/2026). Le lecteur, ses sources RIG v2 et ses règles : Serveur/Socle/EcransMain/LectureDossierJudiciaire.cs.
// La page (Pont/DossierDuGreffeJudiciaire.cs) le demande quand la lecture d'un dossier RCS (RoutesDossier) n'a rien trouvé à ce numéro.

/// <summary>L'adresse de la lecture : GET, l'affaire judiciaire ou l'inscription qui porte un numéro (<see cref="AffaireDemandee"/>).</summary>
public static class RoutesDossierJudiciaire
{
    public const string Affaire = "/ecrans-main/{greffe}/affaires/{numero}";

    public static string Pour(string greffe, string numero)
        => RoutesEcransMain.Pour(Affaire, greffe).Replace("{numero}", Uri.EscapeDataString(numero), StringComparison.Ordinal);
}

/// <summary>Ce que la base dit d'un numéro, lu en base et non sur sa forme.</summary>
public static class NaturesAffaire
{
    public const string ProcedureCollective = "procedure-collective";
    public const string Instance = "instance";
    public const string Inscription = "inscription";
}

/// <summary>La réponse : <paramref name="Affaire"/> null = ni procédure collective, ni instance, ni inscription de ce greffe ne porte ce
/// numéro (ce n'est pas une panne).</summary>
public sealed record AffaireDemandee(AffaireJudiciaireLue? Affaire);

/// <summary>Une procédure collective, une instance ou une inscription lue dans la base du greffe.</summary>
/// <param name="Nature">Une des <see cref="NaturesAffaire"/>.</param>
/// <param name="Numero">Le numéro tel que la base l'écrit (« 2023RJ0021 », « 2023F00065 », « 2024G000001 »).</param>
/// <param name="Titre">Ce qu'elle est : « liquidation judiciaire après RJ », la nature de l'affaire d'une instance, le type de l'inscription.</param>
/// <param name="Nom">Le débiteur d'une procédure ou d'une inscription, le nom courant d'une instance.</param>
/// <param name="Siren">Celui du débiteur, en chiffres ; vide s'il n'en a pas.</param>
/// <param name="Dossier">Le dossier RCS du débiteur dans la base de ce greffe ; null s'il n'en a pas.</param>
/// <param name="Mention">Ce qui la termine (« clôturée le 12/03/2025 », « radiée le … », « périmée le … ») ; vide sinon.</param>
/// <param name="Champs">Ce que sa fiche montre, dans l'ordre de RIG v2 ; une valeur vide n'y est pas.</param>
/// <param name="Decisions">Ses décisions, la plus récente d'abord ; aucune pour une inscription.</param>
/// <param name="Evenements">Ses événements de procédure, survenus puis à venir ; aucun pour une inscription.</param>
/// <param name="Documents">Ses pièces de la GED judiciaire (VidiGED) ou de l'endettement, la plus récente d'abord.</param>
public sealed record AffaireJudiciaireLue(string Nature, int Id, string Numero, string Titre, string Nom, string Siren, DossierLie? Dossier, string Mention,
                                         ChampAffaireLu[] Champs, DecisionLue[] Decisions, EvenementLu[] Evenements, ElementLu[] Documents)
{
    /// <summary>Les courriers et les autres éditions des demandes d'une procédure collective ou d'une instance, les plus récents d'abord ; aucun pour une inscription.</summary>
    public ElementLu[] Editions { get; init; } = [];
}

/// <summary>Le dossier RCS d'un débiteur : la page en fait un lien.</summary>
public sealed record DossierLie(string Numero, string Designation);

/// <summary>Une ligne de la fiche : « Ouverture » « 19/01/2023 ».</summary>
/// <param name="Date">Une date ou un numéro : la page l'écrit en chiffres alignés.</param>
public sealed record ChampAffaireLu(string Libelle, string Valeur, bool Date = false);

/// <summary>Une décision judiciaire (DECISION_JUDICIAIRE) et l'instance qui la porte.</summary>
/// <param name="Cle">Son identité dans la base (« decision-123 »).</param>
/// <param name="Date">La date de la décision ; null si elle n'est que prévue (<paramref name="Prevue"/>).</param>
/// <param name="Type">Son type en clair (TYPE_DECISION, libellé de l'écran) ; vide s'il n'en a pas.</param>
/// <param name="Minute">Son numéro de minute (DCJDC_NUM_REPERTOIRE) ; vide s'il n'en a pas.</param>
/// <param name="Instance">Le numéro de rôle de son instance ; <paramref name="Nature"/>, la nature de l'affaire en clair.</param>
public sealed record DecisionLue(string Cle, DateTime? Date, DateTime? Prevue, string Type, string Minute, string Instance, string Nature, string Juge);

/// <summary>Un événement de procédure (EVENEMENT_PROCEDURE).</summary>
/// <param name="Survenu">Faux : à venir, avec ses dates fixe, mini et maxi.</param>
public sealed record EvenementLu(string Cle, string Code, string Libelle, bool Survenu, DateTime? Date, DateTime? Fixe, DateTime? Mini, DateTime? Maxi, string Texte);
