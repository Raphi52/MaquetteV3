namespace RigV3.Contrats.EcransMain;

// « Commandes web » (PROC_COMMANDES_WEB) : LA SAISIE AU GUICHET écrite dans la base du greffe -- la commande créée (« Nouvelle commande »,
// « Ajouter une commande »), annulée, puis validée avec ses clients, sa facture et une demande par dossier ; le choix du client facturé et
// du destinataire. Lot 3 du plan « Commandes web : parité complète avec NéoRIG à jour » (03/12/2026). Repris de NéoRIG (origin/dev de
// D:\RIG-V3) : SaisirCommandeManuelleService, ValiderSaisieGuichetService, ChoisirClientGuichetService, RechercherClientsService ; le
// serveur : Serveur/Socle/EcransMain/GuichetCommandesWeb.cs, l'écran : Pont/EcranCommandesWebGuichet.cs et web/src/ecrans/commandesWeb/ChoixClient.tsx.

/// <summary>Les adresses de la saisie au guichet et les champs de ses gestes.</summary>
public static class RoutesGuichetCommandesWeb
{
    /// <summary>POST un geste (Type = Creer, Valeurs[<see cref="ChampFamille"/>], [<see cref="ChampGroupement"/>]) : la commande au guichet
    /// créée « à saisir » (S), sa demande REQUI ; dans un groupement, sous sa référence et sa REQUI. Ids du résultat : [id, référence].</summary>
    public const string Creer = "/ecrans-main/{greffe}/commandes-web/guichet/creer";

    /// <summary>POST un geste (Type = Supprimer, Ids = [id]) : la commande au guichet pas encore traitée disparaît, sa REQUI est abandonnée
    /// avec la dernière commande qui la porte.</summary>
    public const string Annuler = "/ecrans-main/{greffe}/commandes-web/guichet/annuler";

    /// <summary>POST un geste (Type = Decider, Ids = [la commande affichée], Valeurs[<see cref="ChampDossiers"/>], [<see cref="ChampClients"/>],
    /// [<see cref="ChampRequerant"/>]) : toute la saisie validée, sa facture écrite.</summary>
    public const string Valider = "/ecrans-main/{greffe}/commandes-web/guichet/valider";

    /// <summary>POST un geste (Type = Agir, Valeurs[<see cref="ChampMode"/>] …) : le client retenu, repris ou créé comme client divers.
    /// Ids du résultat : [id du client, son abrégé].</summary>
    public const string ChoisirClient = "/ecrans-main/{greffe}/commandes-web/guichet/client";

    /// <summary>GET <see cref="ClientsGuichetLus"/>, ?texte= : les clients actifs dont le nom commence par le texte, ou d'abrégé égal.</summary>
    public const string Clients = "/ecrans-main/{greffe}/commandes-web/guichet/clients";

    /// <summary>GET <see cref="PropositionsGuichetLues"/>, ?dossier= : l'intéressé et le dirigeant du dossier, les civilités.</summary>
    public const string Propositions = "/ecrans-main/{greffe}/commandes-web/guichet/propositions";

    /// <summary>Creer : la famille (2, 5, 11, 12, 13), celle de NéoRIG (FamilleCommandeWeb).</summary>
    public const string ChampFamille = "Famille";

    /// <summary>Creer : la référence « MAN-nnnn » du groupement dont la commande partage la référence et la REQUI.</summary>
    public const string ChampGroupement = "Groupement";

    /// <summary>Valider : les dossiers de la saisie, un <see cref="DossierGuichet"/> par commande, en JSON.</summary>
    public const string ChampDossiers = "Dossiers";

    /// <summary>Valider : le choix des clients, un <see cref="ClientsGuichet"/> en JSON.</summary>
    public const string ChampClients = "Clients";

    /// <summary>Valider : le nom du requérant écrit sur chaque commande (le client facturé, comme NéoRIG).</summary>
    public const string ChampRequerant = "Requerant";

    /// <summary>ChoisirClient : « Interesse », « Dirigeant » (Valeurs[<see cref="ChampDossier"/>]) ou « Nouveau » (les champs du client).</summary>
    public const string ChampMode = "Mode";

    /// <summary>ChoisirClient : l'identifiant du dossier RCS retenu.</summary>
    public const string ChampDossier = "Dossier";

    public const string ChampCivilite = "Civilite", ChampNom = "Nom", ChampPrenom = "Prenom", ChampVoie = "Voie", ChampComplement = "Complement",
                        ChampCodePostal = "CodePostal", ChampVille = "Ville";
}

/// <summary>
/// Un dossier de la saisie (DossierSaisi de NéoRIG) : la commande qui le porte (null : une commande sœur à créer dans le groupement), le
/// dossier RCS retenu, son nom (repris dans le nom de sa demande LPLURI), son SIREN, la famille de la commande, les codes TYPE_INSCRIPTION
/// cochés et leur quantité, la quantité de chaque certificat (« NonFaillite », « NonRcs », « NonRsac »), les adresses du dossier.
/// </summary>
public sealed record DossierGuichet(int? Commande, int Dossier, string Nom, string Siren, int Famille, string[] Types, int Quantite,
                                    Dictionary<string, int> Certificats, int NombreAdresses = 1);

/// <summary>Un client choisi (ClientChoisi de NéoRIG) : son identifiant, sa référence et son « à l'attention de ».</summary>
public sealed record ClientChoisiGuichet(int Id, string? Reference = null, string? Attention = null);

/// <summary>Le choix des clients (SaisieClientsCommandeManuelle de NéoRIG) : qui paie, qui reçoit, et les trois cases de l'envoi.</summary>
public sealed record ClientsGuichet(ClientChoisiGuichet? Facture, ClientChoisiGuichet? Destinataire, bool DestinataireDistinct, bool SansFacture,
                                   bool RemiseAuGuichet);

/// <summary>Un client trouvé (ClientTrouve de NéoRIG) : son nom, son abrégé, son adresse par défaut sur une ligne, servi par toque ou boîte
/// (sans frais postaux), client en compte ou divers.</summary>
public sealed record ClientGuichetLu(int Id, string Abrege, string Nom, string? Adresse, bool Toque, bool EnCompte);

/// <summary>Les clients d'une recherche ; <c>Message</c> : le refus (critère trop court) ou l'absence de résultat ; <c>Plafond</c> : la
/// liste est coupée à <see cref="ClientsGuichetLus.Maximum"/>.</summary>
public sealed record ClientsGuichetLus(ClientGuichetLu[] Lignes, string? Message, bool Plafond)
{
    /// <summary>RechercherClientsService.Maximum : au-delà, le greffier précise sa saisie.</summary>
    public const int Maximum = 30;
}

/// <summary>Une personne de la commande proposée comme client (PersonneProposee de NéoRIG) : son nom, sa civilité, son adresse sur une
/// ligne ; sans adresse, elle ne peut pas être retenue.</summary>
public sealed record PersonneGuichetLue(string Nom, string Civilite, string? Adresse);

/// <summary>Une civilité saisissable (CIVILITE, R_CIVILITE_UTILISABLE_SAISIE).</summary>
public sealed record CiviliteLue(string Valeur, string Libelle);

/// <summary>L'intéressé et le dirigeant du dossier (null : aucun), les civilités du nouveau client.</summary>
public sealed record PropositionsGuichetLues(PersonneGuichetLue? Interesse, PersonneGuichetLue? Dirigeant, CiviliteLue[] Civilites);
