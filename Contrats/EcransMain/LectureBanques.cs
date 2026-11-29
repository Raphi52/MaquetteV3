namespace RigV3.Contrats.EcransMain;

// « Gestion des banques » (PROC_GESTBANQ, web/src/ecrans/EcranBanques.tsx), écran fait main lu dans la base du greffe (plan « RIG v3
// 100 % fonctionnel », lot 12, 27/11/2026 ; marche du lot 17). Le lecteur : Serveur/Socle/EcransMain/LectureBanques.cs.

/// <summary>L'adresse de la lecture : GET, les banques du greffe (<see cref="BanquesLues"/>).</summary>
public static class RoutesBanques
{
    public const string Banques = "/ecrans-main/{greffe}/banques";

    /// <summary>
    /// POST un geste (<c>RigV3.Contrats.EcransGeneres.GesteEcran</c>, Type = Enregistrer) : le bouton « Valider » du détail d'une
    /// banque de RIG v2 (OPE_BANQDETAIL.Valider) -- Ids vide crée la banque (bouton « Ajouter »), Ids = [son id] la modifie ; les
    /// champs par leur clé ci-dessous. Rend un <c>ResultatGeste</c> dont Ids = [l'id de la banque] (422 : le refus de RIG v2).
    /// Plan « RIG v3 complet, mesuré par le banc du parcours complet », lot 12 (28/11/2026) ; l'écriture : EcritureBanques.cs.
    /// </summary>
    public const string Enregistrer = "/ecrans-main/{greffe}/banques/enregistrer";

    // Les champs du détail de RIG v2 (OPE_BANQIDENTITE, OPE_BANQADRESSE, OPE_PARAMCOMPTABLE, OPE_BANQCHEQUE).
    public const string ChampCode = "Code";
    public const string ChampNom = "Désignation";
    public const string ChampLigneAdresse = "Adresse";
    public const string ChampSuiteAdresse = "Complément d'adresse";
    public const string ChampCodePostal = "Code postal";
    public const string ChampLocalite = "Ville";
    public const string ChampCompte = "Compte";
    public const string ChampModeleLettreCheque = "Modèle de lettre chèque";
    public const string ChampCompteurLettreCheque = "N° de lettre chèque";
    /// <summary>Les trois émissions de lettres chèques : « 1 » ou « 0 ».</summary>
    public const string ChampPourTropPercu = "Trop perçu";
    public const string ChampPourNotification = "Notification";
    public const string ChampPourFournisseur = "Fournisseur";
}

/// <summary>
/// Une banque de RIG v2 (une ligne de BANQUE) : son code et son nom (OPE_BANQIDENTITE), son adresse (OPE_BANQADRESSE : ligne, suite,
/// code postal, localité), son compte et son journal (OPE_PARAMCOMPTABLE), les paramètres de ses lettres chèques (OPE_BANQCHEQUE :
/// modèle, compteur, et les trois émissions autorisées) et les codes des modes de paiement qui lui sont associés
/// (MODE_PAIEMENT_BANQUE, Banque.GetListeModePaiementBanque).
/// </summary>
public sealed record BanqueLue(int Id, string Code, string Nom, string LigneAdresse, string SuiteAdresse, string CodePostal, string Localite,
    string Compte, string Journal, string ModeleLettreCheque, long? CompteurLettreCheque, bool PourTropPercu, bool PourNotification,
    bool PourFournisseur, string[] Modes);

/// <summary>Les banques lues, dans l'ordre de RIG v2 (sa clé), et leur total.</summary>
public sealed record BanquesLues(BanqueLue[] Lignes, int Total);
