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
    // L'adresse PAR DÉFAUT du client (fac.AdresseDeClient, ParDefaut = 1 : celle que prend la facture, EcritureFactures.cs:141). Pas des colonnes de
    // fac.ClientNomme : un champ que l'écran n'envoie pas garde l'adresse de la base (EcritureClients.cs).
    public const string ChampLigneAdresse = "Ligne d'adresse";
    public const string ChampComplementAdresse = "Complément d'adresse";
    public const string ChampCodePostal = "Code postal";
    public const string ChampVille = "Ville";
    // Les ADRESSES SECONDAIRES du client (fac.AdresseDeClient, ParDefaut = 0, une par type) : la TOQUE (TypeAdresse « T ») et la BOÎTE GREFFE (« B »),
    // frmClient.frm, lvwAdresse (« Toq », « Bg »). « Supprimer » retire l'adresse (cmdAdresse(2)) ; elles se lisent et s'écrivent avec la fiche.
    public const string ChampLigneToque = "Ligne de la toque";
    public const string ChampComplementToque = "Complément de la toque";
    public const string ChampCodePostalToque = "Code postal de la toque";
    public const string ChampVilleToque = "Ville de la toque";
    public const string ChampSupprimerToque = "Supprimer la toque";
    public const string ChampLigneBoite = "Ligne de la boîte greffe";
    public const string ChampComplementBoite = "Complément de la boîte greffe";
    public const string ChampCodePostalBoite = "Code postal de la boîte greffe";
    public const string ChampVilleBoite = "Ville de la boîte greffe";
    // Les CONTACTS du client (fac.ClientContact ; frmClient.frm, « Informations Contacts », lvwContacts) : UNE liste de lignes saisie
    // (TypeChamp.ListeEditable). Ses colonnes, dans l'ordre de la fiche VB6 : une clé JSON par titre (EcritureClients.cs lit les mêmes titres).
    public const string ChampContacts = "Personnes de contact";
    public static readonly string[] ColonnesContacts = ["Nom", "Prénom", "Fonction", "Service", "Téléphone", "Fax", "E-mail", "Portable"];
    public const string ChampSupprimerBoite = "Supprimer la boîte greffe";
    /// <summary>Le type de compte : coché pour un compte PC (frmClient.frm, chkCptePC ; fac.ClientNomme.EstComptePc).</summary>
    public const string ChampComptePc = "Compte PC";
    /// <summary>Le compte WEB : coché pour un client WEB (frmClient.frm, chkWeb ; fac.ClientNomme.EstCompteWeb). Ni compte PC en même temps.</summary>
    public const string ChampCompteWeb = "Compte WEB";
    /// <summary>Le numéro de la procédure collective (groupe autre que PR) ou de la prévention (groupe PR) reliée au compte (frmClient.frm, txtNumPC) ;
    /// « *NA* » : compte PC sans numéro de procédure (VB6).</summary>
    public const string ChampNumeroPc = "N° de PC";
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
/// La fiche d'un client (PROC_FCLIENT : identification, communication, paramétrage, informations). Nom est le libellé de la liste.
/// L'édition prend NomBrut et Prenom séparément, sans déduire leur frontière du libellé. Dates jj/mm/aaaa ; provision en
/// centimes ; la synchronisation Infogreffe comme OPE_INFORMATIONS la dit (« En attente de transmission », une date, « Non transmis »).
/// </summary>
public sealed record FicheClientLue(int Id, string Abrege, string NomBrut, string Prenom, string Compte, string Siren, string Adresse, string Type, string EtatCompte,
                                   string Groupe, string Naissance, string Mail, string TelPrincipal, string TelPortable, string ModePaiement,
                                   long Provision, bool ReleveFacture, string FactuPremiere, string FactuDerniere, string EncaissPremier,
                                   string EncaissDernier, int NbFactures, int NbEncaissements, string DerniereModif, string SynchroInfogreffe,
                                   string Notes, SoldeClientLu[] Soldes, ContactClientLu[] Contacts)
{
    public string Nom => Libelle(NomBrut, Prenom);

    public static string Libelle(string nom, string prenom) => $"{nom} {prenom}".Trim();
}
