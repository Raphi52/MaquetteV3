namespace RigV3.Contrats.EcransMain;

// « Clients » (PROC_GCLIENT, web/src/ecrans/EcranClients.tsx) et « Fiche client » (PROC_FCLIENT, web/src/ecrans/EcranFicheClient.tsx),
// écrans faits main lus dans la base du greffe (plan « RIG v3 100 % fonctionnel », lot 14, 27/11/2026 ; marche du lot 17). Les
// lecteurs : Serveur/Socle/EcransMain/LectureClients.cs.

/// <summary>Les adresses : GET la liste des clients ; GET la fiche d'un client (<c>{id}</c>).</summary>
public static class RoutesClients
{
    public const string Clients = "/ecrans-main/{greffe}/clients";
    public const string Fiche = "/ecrans-main/{greffe}/clients/{id}";

    /// <summary>
    /// POST un geste (<c>RigV3.Contrats.EcransGeneres.GesteEcran</c>, Type = Enregistrer) : « Valider » la fiche client de RIG v2
    /// (PROC_FCLIENT.DoSauveBeforeEtape) -- Ids vide crée un client en compte (« Nouveau » de la liste), Ids = [son id] le modifie ; les
    /// champs par leur clé ci-dessous (un champ absent garde sa valeur). Rend un <c>ResultatGeste</c> dont Ids = [l'id du client] (422 :
    /// le refus de RIG v2). Plan « RIG v3 complet, mesuré par le banc du parcours complet », lot 12 ; l'écriture : EcritureClients.cs.
    /// </summary>
    public const string Enregistrer = "/ecrans-main/{greffe}/clients/enregistrer";

    // Les champs de la fiche de RIG v2 (OPE_IDENTIFICATION, OPE_ENTREPRISE, OPE_PARAMETRAGE, OPE_INFORMATIONS).
    public const string ChampAbrege = "Abrégé";
    public const string ChampNom = "Nom";
    public const string ChampPrenom = "Prénom";
    public const string ChampCompte = "N° de compte";
    /// <summary>L'état du compte : A (actif), B (bloqué), S (en sommeil).</summary>
    public const string ChampEtat = "État du compte";
    public const string ChampGroupe = "Groupe";
    public const string ChampMail = "Courriel";
    public const string ChampSiren = "SIREN";
    public const string ChampTelephone = "Téléphone";
    public const string ChampPortable = "Portable";
    public const string ChampModePaiement = "Mode de paiement";
    /// <summary>La provision (CLIEN_SEUIL_COMPTE), en euros, point décimal.</summary>
    public const string ChampProvision = "Provision";
    /// <summary>Le relevé de factures : « 1 » ou « 0 ».</summary>
    public const string ChampReleveFacture = "Relevé de factures";
    public const string ChampNotes = "Bloc-notes";
    /// <summary>Le type de compte : coché pour un compte PC (frmClient.frm, chkCptePC ; rec.Client.EstComptePc).</summary>
    public const string ChampComptePc = "Compte PC";
    /// <summary>Le numéro de la procédure collective (groupe autre que PR) ou de la prévention (groupe PR) reliée au compte (frmClient.frm, txtNumPC) ;
    /// « *NA* » : compte PC sans numéro de procédure (VB6).</summary>
    public const string ChampNumeroPc = "N° de PC";

    // L'ADRESSE PRINCIPALE (frmClient.frm, lvwAdresse, la ligne « Pr ») : rec.ClientAdresse (ParDefaut, TypeAdresse « P ») ; la facturation
    // la lit telle quelle (FacturationV2.AdresseClientAsync). Le référentiel postal (rec.Adresse) n'est pas rattaché (base MediaPoste absente).
    /// <summary>La rue ou la ligne d'adresse (CLIAD_LIGNE_ADRESSE, 255 caractères).</summary>
    public const string ChampAdresse = "Adresse";
    /// <summary>Le complément d'adresse (CLIAD_SUITE_ADRESSE, 255 caractères).</summary>
    public const string ChampComplement = "Complément";
    /// <summary>Le code postal (CLIAD_CODE_POSTAL, 32 caractères).</summary>
    public const string ChampCodePostal = "Code postal";
    /// <summary>La localité, saisie à la main : la ville ne se déduit pas du code postal (CLIAD_LOCALITE_POSTALE, 255 caractères).</summary>
    public const string ChampVille = "Ville";
    /// <summary>Le pays (CLIAD_PAYS, 32 caractères) : vide pour la France, comme la facturation le lit.</summary>
    public const string ChampPays = "Pays";

    // LE CONTACT PRINCIPAL (frmClient.frm, lvwContacts, le premier) : rec.ClientContact (CLICO_*). Les libellés portent « du contact » : les
    // coordonnées du CLIENT (Courriel, Téléphone, Portable) gardent les leurs, la fiche les lit par libellé nu.
    /// <summary>Le nom du contact (CLICO_NOM, 100 caractères).</summary>
    public const string ChampNomContact = "Nom du contact";
    /// <summary>Le prénom du contact (CLICO_PRENOM, 100 caractères).</summary>
    public const string ChampPrenomContact = "Prénom du contact";
    /// <summary>La fonction du contact (CLICO_FONCTION, 50 caractères).</summary>
    public const string ChampFonction = "Fonction";
    /// <summary>Le service du contact (CLICO_SERVICE, 50 caractères).</summary>
    public const string ChampService = "Service";
    /// <summary>Le téléphone du contact (CLICO_TELEPHONE, 20 caractères).</summary>
    public const string ChampTelephoneContact = "Téléphone du contact";
    /// <summary>Le fax du contact (CLICO_FAX, 20 caractères).</summary>
    public const string ChampFax = "Fax";
    /// <summary>Le courriel du contact (CLICO_EMAIL, 100 caractères).</summary>
    public const string ChampCourrielContact = "Courriel du contact";
    /// <summary>Le portable du contact (CLICO_PORTABLE, 20 caractères).</summary>
    public const string ChampPortableContact = "Portable du contact";
}

/// <summary>Un client en compte (la grille d'OPE_RESULTAT de PROC_GCLIENT) : id, compte, abrégé, nom, groupe, statut (A, B, S) et type.</summary>
public sealed record ClientLu(int Id, string Compte, string Abrege, string Nom, string Groupe, string Statut, string Type);

/// <summary>Les clients lus (au plus le plafond), par abrégé, et leur total.</summary>
public sealed record ClientsLus(ClientLu[] Lignes, int Total);

/// <summary>Un solde du compte (CLIENT_SOLDE : la grille _ultDataGridViewLatestBalance, date et solde) ; date aaaa-mm-jj, montant en centimes.</summary>
public sealed record SoldeClientLu(string Date, long Solde);

/// <summary>Un contact du client (CLIENT_CONTACT, OPE_CONTACT).</summary>
public sealed record ContactClientLu(string Nom, string Fonction, string Telephone, string Mail);

/// <summary>
/// La fiche d'un client (PROC_FCLIENT : identification, communication, paramétrage, informations). Dates jj/mm/aaaa ; provision en
/// centimes ; la synchronisation Infogreffe comme OPE_INFORMATIONS la dit (« En attente de transmission », une date, « Non transmis »).
/// </summary>
public sealed record FicheClientLue(int Id, string Abrege, string Nom, string Compte, string Siren, string Adresse, string Type, string EtatCompte,
                                   string Groupe, string Naissance, string Mail, string TelPrincipal, string TelPortable, string ModePaiement,
                                   long Provision, bool ReleveFacture, string FactuPremiere, string FactuDerniere, string EncaissPremier,
                                   string EncaissDernier, int NbFactures, int NbEncaissements, string DerniereModif, string SynchroInfogreffe,
                                   string Notes, SoldeClientLu[] Soldes, ContactClientLu[] Contacts);
