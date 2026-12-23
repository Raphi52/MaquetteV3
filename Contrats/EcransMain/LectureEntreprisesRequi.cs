namespace RigV3.Contrats.EcransMain;

// « Réquisitions » (PROC_REQUI ; web/src/ecrans/EcranRequisitions.tsx), la recherche des entreprises lue dans la base du greffe
// (plan « RIG v3 100 % fonctionnel », lot 6, 26/11/2026 ; marche du lot 17). Le lecteur :
// Serveur/Socle/EcransMain/LectureEntreprisesRequi.cs.

/// <summary>L'adresse de la lecture : POST <see cref="RechercheEntreprises"/>, rend <see cref="EntreprisesLues"/>.</summary>
public static class RoutesRequisitions
{
    public const string Entreprises = "/ecrans-main/{greffe}/requisitions/entreprises";
}

/// <summary>Les criteres de OPE_REQUI_RECHERCHE que la base cherche, « Inclure les supprimes » et la limite de dossiers ; avec
/// <paramref name="NonInscrits"/>, les non-inscrits du greffe aussi, apres les dossiers (« Réquisitions »). <paramref name="Moteur"/> : le moteur de
/// recherche de RIG v2 (RechercheEntreprisesRequi.cs), seul a lire ce qui le suit -- les mots du dirigeant et de l'activite, la phonetique, le debut des
/// mots, une ligne par etablissement, et le <paramref name="Niveau"/> (1 : les meilleurs dossiers ; chaque « Approfondir » en ajoute un).</summary>
public sealed record RechercheEntreprises(string RaisonSociale, string Siren, string NumVoie, string Adresse, string CodePostal, string Ville,
                                          bool InclureRadies, int Limite, bool NonInscrits = false, bool Moteur = false, string Dirigeant = "",
                                          string Activite = "", bool Phonetique = false, bool Etendre = false, bool TousEtablissements = false, int Niveau = 1);

/// <summary>Un dossier RCS trouve : son id, SIREN, numero de gestion, designation, « PM » (une denomination) ou « PP », forme
/// juridique, adresse du siege, radie ou non, son nombre d'inscriptions (RechercheDossier.NombreInscription de la V2) et une
/// procedure collective qui bloque le certificat de non-faillite (VerifSiPC « ENTR » de la V2). <paramref name="NonInscrit"/> : un
/// NON-INSCRIT, pas un dossier RCS -- <paramref name="Id"/> est alors celui de NON_INSCRIT et <paramref name="Gestion"/> son numero
/// (« 2026NI00186 ») ; rendu au champ du dossier de « Commandes web » (PropositionsCommandesWeb.cs) et a « Réquisitions ».
/// <paramref name="IdAdresse"/> : l'adresse de la ligne ; <paramref name="TypeAdresse"/> : celle d'un autre etablissement ou d'un debiteur (« Tous les
/// etablissements »), vide pour l'adresse principale.</summary>
public sealed record EntrepriseLue(int Id, string Siren, string Gestion, string Designation, string Personne, string FormeJuridique,
                                   string Adresse, string CodePostal, string Ville, bool Radie, int NbInscriptions, bool ProcedureCollective,
                                   bool NonInscrit = false, int? IdAdresse = null, string TypeAdresse = "");

/// <summary>Les dossiers lus (au plus la limite) et leur total ; du moteur : les dossiers radies que la recherche aurait trouves sans « Inclure les
/// supprimes », et s'il reste des dossiers moins proches (« Approfondir »).</summary>
public sealed record EntreprisesLues(EntrepriseLue[] Lignes, int Total, int RadiesEcartes = 0, bool Suite = false);

/// <summary>Les actes déposés, les décisions et les navires qu'une réquisition commande (Serveur/Socle/EcransMain/PiecesRequi.cs).</summary>
public static class RoutesPiecesRequi
{
    /// <summary>POST <see cref="PiecesRequiDemandees"/> : les dépôts du dossier et leurs actes (<see cref="PiecesRequiLues"/>).</summary>
    public const string Pieces = "/ecrans-main/{greffe}/requisitions/pieces";

    /// <summary>POST <see cref="DecisionsRequiDemandees"/> : les décisions d'une affaire (<see cref="DecisionsRequiLues"/>).</summary>
    public const string Decisions = "/ecrans-main/{greffe}/requisitions/decisions";

    /// <summary>POST <see cref="NaviresRequiDemandes"/> : les navires du greffe (<see cref="NaviresRequiLus"/>).</summary>
    public const string Navires = "/ecrans-main/{greffe}/requisitions/navires";
}

public sealed record PiecesRequiDemandees(bool NonInscrit, int Id);

/// <summary>Un acte d'un dépôt (« Commande d'actes et de bilans » de RIG v2). <paramref name="Bilan"/> : la liste des bilans, dont le format se choisit ;
/// <paramref name="Refus"/> : pourquoi il ne se commande pas (confidentiel, pas numérisé...), null s'il se commande.
/// <paramref name="Type"/> : « ACTE », ou « FORM » (la liasse d'une formalité ; <paramref name="Id"/> est alors son passage au CFE).</summary>
public sealed record PieceRequiLue(int Id, string Depot, string Libelle, bool Bilan, string? Cloture, string? Refus, string Type = "ACTE");

public sealed record PiecesRequiLues(PieceRequiLue[] Pieces);

public sealed record DecisionsRequiDemandees(string NumeroRole);

/// <summary>Une décision de l'affaire ; <paramref name="Refus"/> : son état de diffusion n'est pas 3, RIG v2 ne la laisse pas choisir.</summary>
public sealed record DecisionRequiLue(int Id, string Repertoire, string Date, string Type, string? Refus);

/// <summary>L'affaire de ce numéro de rôle ; <paramref name="NumeroRole"/> vide : aucune.</summary>
public sealed record DecisionsRequiLues(string NumeroRole, string Nom, DecisionRequiLue[] Decisions);

public sealed record NaviresRequiDemandes(string Texte);

public sealed record NavireRequiLu(string Numero, string Nom);

public sealed record NaviresRequiLus(NavireRequiLu[] Navires);

/// <summary>Une pièce commandée, dans l'ordre de l'agent. <paramref name="Type"/> : « ACTE » (la copie de l'acte <paramref name="Acte"/>, un bilan au format
/// BC complet, BM moyen ou BS simplifié), « FORM » (la liasse de la formalité <paramref name="Acte"/>), « NONDCA » (certificat de non-dépôt des comptes) ou « CONFI » (certificat de confidentialité), aux clôtures
/// « jj/mm/aaaa;jj/mm/aaaa ».</summary>
public sealed record PieceCommandee(string Type, int Quantite, int Acte = 0, string Format = "BC", string Cloture = "", string Courrier = "");
