namespace RigV3.Contrats.Socle;

/// <summary>
/// Les adresses de la gestion des comptes des agents (SOC-004) et de leurs roles (SOC-002, SOC-005).
/// Toutes exigent un agent admis QUI A LE DROIT DE GERER LES DROITS (role
/// <see cref="RoutesDroits.RoleGestionDesDroits"/>) : sinon 403 (SOC-002 CA04).
/// Un refus METIER (compte deja pris, suppression d'un compte qui a agi...) n'est pas une erreur HTTP :
/// 200 avec <see cref="ResultatCompte.Fait"/> = false et le message, que l'ecran affiche.
///
/// Chaque adresse porte le code du greffe, <c>{greffe}</c> (lot 9, comme l'identite et le compteur au lot 8) :
/// les comptes sont ceux de la base V3 de CE greffe, ouverte par le catalogue commun, et l'agent y est juge.
/// 404 pour un greffe absent du catalogue, 503 si sa base ne repond pas, sans repli. L'adresse : <see cref="Pour"/>.
/// </summary>
public static class RoutesComptes
{
    /// <summary>GET : <see cref="VueComptes"/> -- les comptes, les services et les roles que l'appelant peut voir.</summary>
    public const string Comptes = "/socle/{greffe}/comptes";

    /// <summary>POST <see cref="DemandeCompte"/> (Id null) -> <see cref="ResultatCompte"/>.</summary>
    public const string Creer = "/socle/{greffe}/comptes/creer";

    /// <summary>POST <see cref="DemandeCompte"/> (Id pose) -> <see cref="ResultatCompte"/>.</summary>
    public const string Modifier = "/socle/{greffe}/comptes/modifier";

    /// <summary>POST <see cref="DemandeSurCompte"/> -> <see cref="ResultatCompte"/>.</summary>
    public const string Desactiver = "/socle/{greffe}/comptes/desactiver";

    /// <summary>POST <see cref="DemandeSurCompte"/> -> <see cref="ResultatCompte"/> ; refuse pour un compte qui a agi (CA04).</summary>
    public const string Supprimer = "/socle/{greffe}/comptes/supprimer";

    /// <summary>POST <see cref="DemandeRole"/> -> <see cref="ResultatCompte"/> : donner ou retirer un role.</summary>
    public const string Role = "/socle/{greffe}/comptes/role";

    /// <summary>L'adresse d'une de ces routes pour le greffe <paramref name="greffe"/> (son code au catalogue).</summary>
    public static string Pour(string route, string greffe) => route.Replace("{greffe}", Uri.EscapeDataString(greffe));
}

/// <summary>Un compte d'agent tel que la gestion des comptes le montre (aucun mot de passe : SOC-001 CA08).</summary>
/// <param name="Service">Le nom du service de rattachement (son abrege s'il n'a pas de nom) ; vide sans service.</param>
/// <param name="Roles">Ses roles, y compris ceux que l'appelant ne peut pas attribuer.</param>
public sealed record CompteAgent(
    int Id,
    string CompteWindows,
    string Nom,
    string Prenom,
    string Civilite,
    string Abrege,
    string? CodeGreffe,
    int? IdService,
    string Service,
    bool Desactive,
    bool EstAmitel,
    bool EstAdministrateur,
    string[] Roles);

/// <summary>Un service du greffe (V2 : SERVICE), avec ses reglages de distribution (SOC-004 CA08).</summary>
/// <param name="HeureDistribution">« HH:mm », ou null sans heure.</param>
public sealed record ServiceGreffe(
    int Id,
    string Abrege,
    string? Nom,
    string? CodeDirection,
    bool DistributionAuto,
    bool DistributionSpecifique,
    string? HeureDistribution);

/// <summary>Un role que l'appelant voit -- donc qu'il peut attribuer (SOC-002 CA03).</summary>
/// <param name="Comptabilite">Le role ouvre une fonction de facturation ou d'encaissement (SOC-005 CA02).</param>
public sealed record RoleVisible(string Nom, string Libelle, bool ReserveAmitel, bool ReserveAdministrateur, bool Comptabilite);

/// <summary>Ce que l'ecran « Comptes des agents » affiche.</summary>
/// <param name="Agent">« Prenom Nom » de l'appelant.</param>
public sealed record VueComptes(CompteAgent[] Comptes, ServiceGreffe[] Services, RoleVisible[] Roles, string Agent);

/// <summary>Creer (Id null) ou modifier (Id pose) un compte.</summary>
/// <param name="Roles">A la creation : les roles a donner d'emblee (un compte sans role n'ouvre pas RIG,
/// SOC-001 CA05). Ignore a la modification (les roles passent par <see cref="RoutesComptes.Role"/>).</param>
/// <param name="Ecran">L'ecran d'ou part le geste, pour le journal (SOC-016 CA01).</param>
/// <param name="EstAmitel">La marque « agent d'Amitel », que seul un agent d'Amitel pose (OPE_EDITION_UTILISATEUR.cs) ; null : inchangee.</param>
public sealed record DemandeCompte(
    int? Id,
    string CompteWindows,
    string Nom,
    string Prenom,
    string Civilite,
    int? IdService,
    string[]? Roles,
    string? Ecran,
    bool? EstAmitel = null);

/// <summary>Un geste sur un compte existant (desactiver, supprimer).</summary>
public sealed record DemandeSurCompte(int Id, string? Ecran);

/// <summary>Donner (<paramref name="Ajouter"/> = true) ou retirer un role a un compte.</summary>
public sealed record DemandeRole(int IdCompte, string Role, bool Ajouter, string? Ecran);

/// <summary>La reponse d'un geste sur les comptes.</summary>
/// <param name="Fait">Le geste est enregistre (et journalise).</param>
/// <param name="Message">La raison d'un refus (textes de la V2 quand elle en a un) ; null si fait.</param>
/// <param name="Compte">Le compte apres le geste ; null apres une suppression ou un refus.</param>
/// <param name="ProposerDesactivation">Suppression refusee : proposer la desactivation a la place (SOC-004 CA04).</param>
public sealed record ResultatCompte(bool Fait, string? Message, CompteAgent? Compte, bool ProposerDesactivation = false);

/// <summary>
/// TRA-016 (plan « Reconstruction de RIG — phase 3 », lot 10) : ce que l'administration des agents ajoute aux comptes de SOC-004 --
/// la liste des agents filtrée comme RIG v2, les POSTES de chaque agent (son scanner, son profil de numérisation, ses imprimantes, son
/// bac de sortie, ses initiales) et les SCANNERS du greffe (les postes de numérisation). Sources : « Gestion des utilisateurs »
/// (fonction GESTUTIL, Outils\Exe\Processus\PROC_UTILISATEUR) et « Gestion des scanners » (fonction GESTSCAN, réservée à Amitel,
/// Outils\Exe\OutilExploit\PROC_GESTION_SCANNER). Chaque adresse porte le code du greffe, <c>{greffe}</c> ; agent admis, puis la
/// fonction de RIG v2 (403 sinon). Un refus de RIG v2 = 200 avec <c>Fait</c> = false et son motif, comme <see cref="ResultatCompte"/>.
/// </summary>
public static class RoutesAgents
{
    /// <summary>POST <see cref="RechercheAgents"/> -> <see cref="AgentTrouve"/>[] (fonction <see cref="FonctionAgents"/>).</summary>
    public const string Rechercher = "/socle/{greffe}/comptes/rechercher";

    /// <summary>POST <see cref="DemandeSurCompte"/> -> <see cref="PostesAgent"/> (fonction <see cref="FonctionAgents"/>).</summary>
    public const string Postes = "/socle/{greffe}/comptes/postes";

    /// <summary>POST <see cref="DemandePostes"/> -> <see cref="ResultatPostes"/> (fonction <see cref="FonctionAgents"/>).</summary>
    public const string ModifierPostes = "/socle/{greffe}/comptes/postes/modifier";

    /// <summary>POST <see cref="RechercheScanners"/> -> <see cref="ScannerDuGreffe"/>[] (fonction <see cref="FonctionScanners"/>, Amitel).</summary>
    public const string Scanners = "/socle/{greffe}/scanners/rechercher";

    /// <summary>POST <see cref="DemandeScanner"/> -> <see cref="ResultatScanner"/> : renommer, activer ou désactiver (Amitel).</summary>
    public const string ModifierScanner = "/socle/{greffe}/scanners/modifier";

    /// <summary>POST <see cref="ScannerVise"/> -> <see cref="ResultatScanner"/> : supprimer un scanner que personne n'a par défaut (Amitel).</summary>
    public const string SupprimerScanner = "/socle/{greffe}/scanners/supprimer";

    /// <summary>RIG v2 : PROCESSUS_ET_FONCTIONALITE « GESTUTIL » (DLL), « Gestion des utilisateurs ».</summary>
    public const string FonctionAgents = "GESTUTIL";

    /// <summary>RIG v2 : « GESTSCAN » (DLL, PROCF_ONLYAMITEL = 1), « Gestion des scanners ».</summary>
    public const string FonctionScanners = "GESTSCAN";

    /// <summary>L'adresse d'une de ces routes pour le greffe <paramref name="greffe"/> (son code au catalogue).</summary>
    public static string Pour(string route, string greffe) => route.Replace("{greffe}", Uri.EscapeDataString(greffe));
}

/// <summary>Les filtres de la liste des agents (OPE_RECHERCHE_UTILISATEUR.cs) : <paramref name="Texte"/> cherche chaque mot dans le
/// compte et le prénom ; <paramref name="Etat"/> « Actif », « Inactif » ou « Tous » ; <paramref name="Origine"/> « Amitel », « Greffe »
/// ou « Tous » (pour un agent d'Amitel seulement : ignoré sinon, comme le groupe que RIG v2 masque) ; <paramref name="DerniereDemande"/>
/// ajoute la date de la dernière demande de chaque agent.</summary>
public sealed record RechercheAgents(string? Texte, string? Etat, string? Origine, bool DerniereDemande = false);

/// <summary>Un agent de la liste ; <paramref name="DerniereDemande"/> : la date de création de sa dernière demande, si demandée.</summary>
public sealed record AgentTrouve(CompteAgent Compte, DateTime? DerniereDemande);

/// <summary>Les postes d'un agent, tels que sa fiche RIG v2 les tient (UTILISATEUR, colonnes propres à la V2).</summary>
/// <param name="Disponible">La fiche RIG v2 de l'agent est lisible ; sinon <paramref name="Motif"/> dit pourquoi.</param>
/// <param name="Scanners">Les scanners ACTIFS du greffe : ceux qu'on peut lui donner par défaut.</param>
/// <param name="Profils">Les profils de numérisation qu'on peut lui donner : les siens et les partagés (PROFIL_SCANNER).</param>
public sealed record PostesAgent(
    int IdCompte,
    string CompteWindows,
    bool Disponible,
    string? Motif,
    string? Initiales,
    string? ScannerDefaut,
    string? ProfilScanner,
    string? ImprimanteRcs,
    string? ImprimanteJudiciaire,
    string? BacSortie,
    string[] Scanners,
    string[] Profils);

/// <summary>Donner ses postes à l'agent <paramref name="IdCompte"/> ; une valeur vide efface.</summary>
public sealed record DemandePostes(
    int IdCompte,
    string? Initiales,
    string? ScannerDefaut,
    string? ProfilScanner,
    string? ImprimanteRcs,
    string? ImprimanteJudiciaire,
    string? BacSortie,
    string? Ecran);

/// <summary>La réponse : <paramref name="Postes"/> relus après le geste.</summary>
public sealed record ResultatPostes(bool Fait, string? Message, PostesAgent? Postes);

/// <summary>Les filtres de la liste des scanners (OPE_SCANNER.cs) : <paramref name="Etat"/> « Actif », « Inactif » ou « Tous » ;
/// <paramref name="Texte"/> cherche chaque mot dans le libellé et le nom.</summary>
public sealed record RechercheScanners(string? Texte, string? Etat);

/// <summary>Un scanner du greffe (SCANNER) ; <paramref name="Utilisateurs"/> : les agents qui l'ont par défaut.</summary>
public sealed record ScannerDuGreffe(int Id, string Nom, string Libelle, bool Actif, int Utilisateurs);

/// <summary>Renommer (<paramref name="Libelle"/>) et activer ou désactiver le scanner <paramref name="Nom"/>.</summary>
public sealed record DemandeScanner(string Nom, string? Libelle, bool Actif, string? Ecran);

/// <summary>Le scanner <paramref name="Nom"/>.</summary>
public sealed record ScannerVise(string Nom, string? Ecran);

/// <summary>La réponse d'un geste sur un scanner ; <paramref name="Scanner"/> relu (null après une suppression).</summary>
public sealed record ResultatScanner(bool Fait, string? Message, ScannerDuGreffe? Scanner);
