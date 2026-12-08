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
    // L'adresse PAR DÉFAUT du client (rec.ClientAdresse, ParDefaut = 1 : celle que prend la facture, EcritureFactures.cs:141). Pas des colonnes de
    // rec.Client : un champ que l'écran n'envoie pas garde l'adresse de la base (EcritureClients.cs).
    public const string ChampLigneAdresse = "Ligne d'adresse";
    public const string ChampComplementAdresse = "Complément d'adresse";
    public const string ChampCodePostal = "Code postal";
    public const string ChampVille = "Ville";
    // Les AUTRES ADRESSES du client (rec.ClientAdresse, ParDefaut = 0) : la TOQUE (TypeAdresse « T ») et la BOÎTE GREFFE (« B »), frmClient.frm, lvwAdresse
    // (« Toq », « Bg »), une par type. Une LISTE dans la fiche (sous-liste SousListe, lot 21, 07/12/2026) : ajout, modification, retrait.
    public const string SectionAutresAdresses = "Autres adresses";
    public const string ChampAutresAdresses = "Liste des autres adresses";
    /// <summary>Les colonnes d'une autre adresse, dans l'ordre de l'écran : son type (une liste), puis la ligne, le complément, le code postal et la ville.</summary>
    public static readonly string[] ColonnesAutresAdresses = ["Type", "Ligne", "Complément", "Code postal", "Ville"];
    /// <summary>Les types d'une autre adresse (frmClient.frm, lvwAdresse : une seule par type) : la toque (« T ») et la boîte greffe (« B »).</summary>
    public static readonly string[] TypesAutresAdresses = ["Toque", "Boîte greffe"];
    /// <summary>Le type de compte : coché pour un compte PC (frmClient.frm, chkCptePC ; rec.Client.EstComptePc).</summary>
    public const string ChampComptePc = "Compte PC";
    /// <summary>Le numéro de la procédure collective (groupe autre que PR) ou de la prévention (groupe PR) reliée au compte (frmClient.frm, txtNumPC) ;
    /// « *NA* » : compte PC sans numéro de procédure (VB6).</summary>
    public const string ChampNumeroPc = "N° de PC";

    /// <summary>La section des contacts de la fiche, et la sous-liste qu'elle porte : les personnes à joindre chez le client (frmClient.frm,
    /// lvwContacts, rec.ClientContact). Lot 21 du plan-0b5d53ce (07/12/2026) : une SousListe saisie, editable dans la fiche.</summary>
    public const string SectionContacts = "Contacts";
    public const string ChampContacts = "Liste des contacts";

    /// <summary>Les colonnes d'un contact, dans l'ordre de l'écran : leur libellé est la propriété de la ligne dans la sous-liste, et la colonne de
    /// rec.ClientContact qu'il écrit (Serveur/Socle/EcransMain/EcritureClients.cs, EcrireContactsAsync). « Service » est une liste (cboSvcContacts).</summary>
    public static readonly string[] ColonnesContacts = ["Nom", "Prénom", "Fonction", "Service", "Téléphone", "Fax", "Courriel", "Portable"];

    /// <summary>Les services proposés pour un contact (frmClient.frm, cboSvcContacts : AddItem ; la première case, vide, est le choix par défaut, ListIndex = 0).</summary>
    // fix-ok: cause MESUREE (grep ChampContacts / SectionContacts dans Contrats : aucune occurrence avant ce lot ; la fiche ne lisait pas les contacts) :
    // les libellés partagés par le descripteur, le lecteur et l'écrivain des contacts s'ajoutent ici, une seule fois.
    public static readonly string[] ServicesContacts = ["Direction", "Comptabilité", "Juridique", "Commercial", "Achat"];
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
