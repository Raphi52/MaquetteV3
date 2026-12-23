using System.ComponentModel;
using System.Globalization;
using System.Text.Json;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;

namespace RigV3Desktop.Pont;

// ============================================================
// LES OUTILS DES ÉCRANS FAITS MAIN (lot 6 du plan « Jarvitel agit dans RIG », plan-a1f4ec4b, 18/12/2026) : ce que Jarvitel sait lire et
// écrire sur les écrans du pont qui ne sont pas générés (Pont/Ecran*.cs), au nom de l'agent, par les méthodes de ces ponts et les routes
// de leurs gestes, rien d'autre. Commandes web : Pont/OutilsJarvitelCommandesWeb.cs (lot 2) ; écrans générés : lot 5.
//
// L'INVENTAIRE (outil « ecrans-main », et la table de docs/jarvitel-mains.md que le banc compare) dit, écran par écran, ses gestes de
// lecture (filtrer, sélectionner, ouvrir) et d'écriture (ce qui part au serveur et écrit en base, repéré dans le pont de l'écran), les
// outils qui les jouent, et ce qui manque.
//
// LECTURE : la vue de l'écran, RÉSUMÉE (les lignes utiles, au plus « max », les listes de choix, le message), jamais le JSON brut de la
// vue. « mode » : « serveur » (base du greffe), « demonstration » (aucun serveur : les exemples de l'écran, dits tels), « sans-greffe »,
// « refuse », « erreur » (Pont/LectureEcranMain.cs : le motif, aucune ligne).
//
// ÉCRITURE, en deux temps (Pont/OutilJarvitel.cs) :
//   Préparer = la vue après sélection et les contrôles de l'écran (ce qu'il propose dans ses listes, ce qu'il grise), puis le MÊME geste
//              envoyé à la même route avec « Vérifier » (GesteEcran.Verifier) : le serveur joue les contrôles de RIG v2 et s'arrête
//              avant sa première écriture (GesteEnCours.ArreterSiVerification, aucun numéro consommé), la transaction est annulée. Un
//              refus sort en erreur de l'outil, sans carte ; sinon la carte dit ligne à ligne ce qui sera écrit.
//   Exécuter = ce geste, tel que vérifié, sans « Vérifier » (ExecuterAsync) : ce qui a été contrôlé est ce qui est écrit.
// Sans serveur (démonstration), un outil d'écriture le dit et ne prépare rien : il n'y a pas de base où écrire.
// Le geste est construit comme le pont de l'écran le construit (même route, mêmes clés du contrat Contrats/EcransMain) ; Réquisitions
// le tire de la session même de l'écran (SessionRequisitions.TerminerEnBase).
// ============================================================

/// <summary>Un écran fait main, tel que Jarvitel le connaît.</summary>
/// <param name="Code">Son code, celui d'« ouvrir-ecran ».</param>
/// <param name="Base">Ce qu'il lit et écrit : base du greffe, poste de l'agent, ou rien (calculé dans l'application).</param>
/// <param name="GestesLecture">Ses gestes qui n'écrivent rien (filtrer, sélectionner, ouvrir), nommés comme à l'écran.</param>
/// <param name="GestesEcriture">Ses gestes qui écrivent (en base, sauf mention), nommés comme à l'écran.</param>
/// <param name="OutilsLecture">Les outils de Jarvitel qui le lisent.</param>
/// <param name="OutilsEcriture">Les outils de Jarvitel qui écrivent par ses gestes.</param>
/// <param name="Manque">Ce que Jarvitel ne sait pas encore y faire ; « — » si rien.</param>
public sealed record EcranMainJarvitel(string Ecran, string Code, string Base, string[] GestesLecture, string[] GestesEcriture,
                                       string[] OutilsLecture, string[] OutilsEcriture, string Manque);

/// <summary>Une vue d'écran fait main, résumée pour Jarvitel.</summary>
/// <param name="Mode">« serveur », « demonstration » (aucun serveur : exemples de l'écran), « sans-greffe », « refuse » ou « erreur ».</param>
/// <param name="Message">Le motif d'une lecture impossible, ou la note de l'écran ; null sinon.</param>
/// <param name="Total">Le nombre de lignes que l'écran compte (au-delà des lignes montrées).</param>
/// <param name="Lignes">Les lignes, au plus « max ».</param>
public sealed record VueEcranMainJarvitel<T>(string Ecran, string Mode, string? Message, int Total, T[] Lignes, string Resume);

/// <summary>Un geste écrit par un outil, tel que le serveur l'a rendu.</summary>
/// <param name="Ids">Ce que le geste a créé ou modifié (le numéro d'une arrivée, d'une demande...).</param>
/// <param name="Avertissement">Écrit, mais une suite n'a pas abouti : <see cref="Message"/> dit quoi faire.</param>
/// <param name="Editions">Les éditions mises dans la file par le geste (document, destinataire, file, état).</param>
/// <param name="Relu">Ce que l'écran relit après le geste, quand il le relit ; null sinon.</param>
public sealed record GesteEcritJarvitel(string Ecran, string Message, string[] Ids, bool Avertissement, string[] Editions, string? Relu);

// ------------------------------------------------------------------ Réquisitions

public sealed record ParametresChercherRequisitions(
    [Description("la raison sociale (contient)")] string? RaisonSociale = null,
    [Description("le SIREN (9 chiffres, espaces permis)")] string? Siren = null,
    [Description("le numéro de voie du siège")] string? NumVoie = null,
    [Description("l'adresse du siège (contient)")] string? Adresse = null,
    [Description("le code postal du siège")] string? CodePostal = null,
    [Description("la ville du siège")] string? Ville = null,
    [Description("vrai = « Inclure les supprimés » (dossiers radiés)")] bool InclureSupprimes = false,
    [Description("le nombre de lignes rendues, 50 par défaut, 500 au plus")] int Max = 50);

/// <summary>Un dossier trouvé par « Rechercher » de Réquisitions.</summary>
/// <param name="Dossier">Son identifiant : « dossier » de requisitions-commander quand un SIREN a plusieurs dossiers.</param>
/// <param name="Signale">Ce que l'infobulle de l'écran signale (procédure collective en cours, dossier radié, non inscrit).</param>
public sealed record DossierRequisitionJarvitel(string Dossier, string Siren, string Gestion, string Designation, string Adresse,
                                                int Inscriptions, string[] Signale);

/// <summary>Une commande de documents sur un dossier, pour requisitions-commander.</summary>
public sealed record CommandeRequisitionJarvitel(
    [Description("le SIREN du dossier, tel que requisitions-chercher le rend")] string Siren,
    [Description("l'identifiant du dossier (« dossier » de requisitions-chercher), seulement si ce SIREN a plusieurs dossiers")] string? Dossier = null,
    [Description("nombre d'extraits Kbis")] int Kbis = 0,
    [Description("nombre d'historiques")] int Historique = 0,
    [Description("nombre de DAS")] int Das = 0,
    [Description("nombre de certificats de non-faillite")] int CertifNonFaillite = 0,
    [Description("la date du certificat de non-faillite (AAAA-MM-JJ) ; absente = aujourd'hui")] DateOnly? DateCertifNonFaillite = null,
    [Description("nombre de certificats de non-inscription au RCS")] int CertifNonRcs = 0,
    [Description("nombre de certificats de non-inscription au RSAC")] int CertifNonRsac = 0,
    [Description("la date du certificat RSAC (AAAA-MM-JJ) ; absente = aujourd'hui")] DateOnly? DateCertifNonRsac = null);

public sealed record ParametresCommanderRequisitions(
    [Description("les commandes, une par dossier : [{\"siren\":\"…\", \"kbis\":2, \"certifNonFaillite\":1, …}] (champs : siren, dossier, kbis, "
                 + "historique, das, certifNonFaillite, dateCertifNonFaillite, certifNonRcs, certifNonRsac, dateCertifNonRsac)")]
    CommandeRequisitionJarvitel[] Commandes,
    [Description("vrai = case « Guichet » : documents remis au guichet. l'outil ne choisit pas de client : sans elle, le serveur refuse")]
    bool Guichet);

// ------------------------------------------------------------------ Arrivée du courrier

public sealed record ParametresLireArrivees(
    [Description("le numéro d'arrivée ou de demande (contient)")] string? Numero = null,
    [Description("le nom de l'expéditeur (contient)")] string? Nom = null,
    [Description("les références (contient)")] string? References = null,
    [Description("le code du mode d'arrivée (PTT, EDI…), donné par « modes »")] string? Mode = null,
    [Description("la case courrier")] string? Case = null,
    [Description("arrivées à partir de ce jour (AAAA-MM-JJ)")] DateOnly? Du = null,
    [Description("arrivées jusqu'à ce jour (AAAA-MM-JJ)")] DateOnly? Au = null,
    [Description("vrai = seulement celles avec un paiement joint")] bool PaiementJoint = false,
    [Description("vrai = seulement celles pas encore numérisées")] bool NonNumerisees = false,
    [Description("le nombre de lignes rendues, 50 par défaut, 500 au plus")] int Max = 50);

public sealed record ArriveeJarvitel(string Numero, string Recue, string Mode, string Nom, string References, string Case, bool PaiementJoint,
                                     string Demande, string TypeDemande, string Utilisateur, bool Numerisee);

public sealed record ModeArriveeJarvitel(string Code, string Libelle);

/// <summary>Ce que rend « arrivee-lire » : la vue résumée, les modes de la liste de l'écran et le nombre d'arrivées à numériser.</summary>
public sealed record ArriveesJarvitel(VueEcranMainJarvitel<ArriveeJarvitel> Vue, ModeArriveeJarvitel[] Modes, int ANumeriser);

public sealed record ParametresEnregistrerArrivee(
    [Description("le code du mode d'arrivée (« modes » d'arrivee-lire) ; absent = PTT, le défaut de l'écran")] string? Mode = null,
    [Description("la date d'arrivée (AAAA-MM-JJ) ; absente = maintenant")] DateOnly? Date = null);

// ------------------------------------------------------------------ Demandes

public sealed record ParametresLireDemandes(
    [Description("le numéro de demande (contient)")] string? Numero = null,
    [Description("le client (contient)")] string? Client = null,
    [Description("le code du traitement")] string? Traitement = null,
    [Description("créées à partir de ce jour (AAAA-MM-JJ)")] DateOnly? Du = null,
    [Description("créées jusqu'à ce jour (AAAA-MM-JJ)")] DateOnly? Au = null,
    [Description("les états voulus (codes de RIG v2) ; absent = tous")] string[]? Etats = null,
    [Description("vrai = seulement les demandes en cours")] bool EnCours = false,
    [Description("le nombre de lignes rendues, 50 par défaut, 500 au plus")] int Max = 50);

public sealed record DemandeJarvitel(string Numero, string Nom, string Dossier, string Client, string Traitement, string Etat, bool EnCours,
                                     string Creation, string Validation, string Utilisateur);

public sealed record ParametresDemande([Description("le numéro de la demande")] string Numero);

// ------------------------------------------------------------------ Clôture

public sealed record ParametresLireCloture(
    [Description("limite d'examen à partir de ce jour (AAAA-MM-JJ) ; absent = la borne de l'écran")] DateOnly? Du = null,
    [Description("limite d'examen jusqu'à ce jour (AAAA-MM-JJ)")] DateOnly? Au = null,
    [Description("le nombre de lignes rendues, 50 par défaut, 500 au plus")] int Max = 50);

/// <summary>Une procédure collective de la grille « Sélection PC ».</summary>
/// <param name="Id">Son identifiant : ce que les outils de clôture attendent dans « pcs ».</param>
public sealed record PcClotureJarvitel(int Id, string NumPc, string Affaire, string Dossier, string LimiteExamen, string Liquidateurs, string Huissier,
                                       bool AFacturer, string DernierCourrier);

public sealed record HuissierJarvitel(int Id, string Nom);

/// <summary>Ce que rend « cloture-lire » : les PC dont l'examen de clôture approche, et les huissiers du répertoire.</summary>
public sealed record ClotureJarvitel(VueEcranMainJarvitel<PcClotureJarvitel> Vue, HuissierJarvitel[] Huissiers);

public sealed record ParametresLireEnrolements(
    [Description("vrai = seulement les « convocations à imprimer » (instances sur requête sans convocation) ; faux = les enrôlements")]
    bool ConvocationsAImprimer = false,
    [Description("enrôlées à partir de ce jour (AAAA-MM-JJ)")] DateOnly? Du = null,
    [Description("enrôlées jusqu'à ce jour (AAAA-MM-JJ)")] DateOnly? Au = null,
    [Description("le nombre de lignes rendues, 50 par défaut, 500 au plus")] int Max = 50);

/// <summary>Une instance de clôture enrôlée.</summary>
/// <param name="Id">Son identifiant : ce que « cloture-convoquer » attend.</param>
public sealed record InstanceClotureJarvitel(int Id, string Role, string NumPc, string Defendeur, string Enrolement, string Audience, string Chambre,
                                             string Convocation, string Huissier);

public sealed record ParametresPcsCloture(
    [Description("les identifiants des PC (« id » de cloture-lire)")] int[] Pcs,
    [Description("vrai = le bouton FACTURATION de l'écran")] bool Facturer = false,
    [Description("les bornes de la grille où les PC ont été lues (celles passées à cloture-lire)")] DateOnly? Du = null,
    [Description("voir « du »")] DateOnly? Au = null);

/// <summary>Une ligne de la grille d'enrôlement : l'audience d'un liquidateur.</summary>
public sealed record AudienceLiquidateurJarvitel(
    [Description("le liquidateur, tel que « liquidateurs » de cloture-lire le nomme")] string Liquidateur,
    [Description("la date de l'audience (AAAA-MM-JJ)")] DateOnly DateAudience,
    [Description("l'heure de l'audience (HH:MM)")] string HeureAudience,
    [Description("le type de classement ; absent = celui de l'écran")] string? Classement = null,
    [Description("l'heure d'appel (HH:MM)")] string? HeureAppel = null,
    [Description("l'identifiant d'un huissier du répertoire, pour ses PC sans huissier")] string? Huissier = null);

public sealed record ParametresEnrolerCloture(
    [Description("les identifiants des PC à enrôler (« id » de cloture-lire)")] int[] Pcs,
    [Description("une audience par liquidateur des PC choisies : [{\"liquidateur\":\"…\", \"dateAudience\":\"AAAA-MM-JJ\", \"heureAudience\":\"HH:MM\", …}]")]
    AudienceLiquidateurJarvitel[] Audiences,
    [Description("vrai = le bouton FACTURATION de l'écran")] bool Facturer = false,
    [Description("les bornes de la grille où les PC ont été lues")] DateOnly? Du = null,
    [Description("voir « du »")] DateOnly? Au = null);

public sealed record ParametresConvoquerCloture(
    [Description("les identifiants des instances (« id » de cloture-enrolements avec convocationsAImprimer)")] int[] Instances);

// ------------------------------------------------------------------ Factures et encaissements

public sealed record ParametresDossier(
    [Description("le numéro du dossier (de l'affaire)")] string Dossier);

public sealed record ArticleJarvitel(string Code, string Libelle, int Quantite, decimal Ttc);

/// <summary>Ce que rend « facture-lire » : la demande du dossier, ce qu'une facture en reprend.</summary>
/// <param name="Facture">Le numéro de sa facture, vide si elle n'est pas encore numérotée.</param>
/// <param name="Solde">Ce que le client doit (positif) ; null hors base.</param>
public sealed record FactureJarvitel(string Mode, string? Message, string Demande, string Client, string? Nom, string? Adresse, decimal? Solde,
                                     string Facture, ArticleJarvitel[] Articles, decimal? Encaisse, string Resume);

public sealed record ParametresLireEncaissement(
    [Description("le numéro du dossier : l'encaissement de départ de ses factures ; absent = encaissement libre")] string? Dossier = null);

/// <summary>Une ventilation proposée par l'écran : son affaire, son client, le montant au solde dû.</summary>
public sealed record VentilationProposeeJarvitel(int Affaire, int Client, string LibelleAffaire, string LibelleClient, decimal Montant,
                                                 decimal SoldeAffaire, decimal SoldeClient);

public sealed record EncaissementJarvitel(string Mode, string? Message, string Payeur, decimal Montant, VentilationProposeeJarvitel[] Ventilations,
                                          string Resume);

public sealed record VentilationJarvitel(
    [Description("l'identifiant de l'affaire (« affaire » d'encaissement-lire)")] int Affaire,
    [Description("l'identifiant du client (« client » d'encaissement-lire)")] int Client,
    [Description("le montant en euros")] decimal Montant);

public sealed record ParametresEnregistrerEncaissement(
    [Description("le payeur")] string Payeur,
    [Description("le code du mode de paiement (CH, VI…)")] string Mode,
    [Description("le montant en euros")] decimal Montant,
    [Description("les ventilations : [{\"affaire\":…, \"client\":…, \"montant\":…}]")] VentilationJarvitel[] Ventilations,
    [Description("le dossier d'où l'encaissement part : nomme les ventilations ; son affaire est l'affaire de départ")] string? Dossier = null,
    [Description("la date du virement (AAAA-MM-JJ) ; absente = aujourd'hui")] DateOnly? Date = null,
    [Description("la banque")] string? Banque = null,
    [Description("le numéro du titre (chèque…)")] string? Titre = null,
    [Description("un commentaire")] string? Commentaire = null);

// ------------------------------------------------------------------ Dépôts judiciaires, audiences, rédaction

public sealed record ParametresLireDepots(
    [Description("le numéro de rôle d'une instance : ajoute les codes d'événement avec dépôt qu'elle accepte")] string? Role = null,
    [Description("le nombre de lignes rendues, 50 par défaut, 500 au plus")] int Max = 50);

public sealed record InstanceDepotJarvitel(string Role, string Denomination, string Nature, string Ouverture, string DernierEvenement, string Etat,
                                           bool AFacturer);

public sealed record CodeDepotJarvitel(string Code, string Libelle);

public sealed record DepotsJarvitel(VueEcranMainJarvitel<InstanceDepotJarvitel> Vue, CodeDepotJarvitel[] Codes, string? MessageCodes);

public sealed record ParametresDeposer(
    [Description("le numéro de rôle de l'instance (depots-jud-lire)")] string Role,
    [Description("le code de l'événement survenu (« codes » de depots-jud-lire avec ce rôle)")] string Code,
    [Description("la date de l'événement (AAAA-MM-JJ) ; absente = aujourd'hui")] DateOnly? Date = null,
    [Description("vrai = éditer aussi le certificat de dépôt (case de l'écran, décochée par défaut)")] bool Certificat = false);

public sealed record ParametresLire(
    [Description("le nombre de lignes rendues, 50 par défaut, 500 au plus")] int Max = 50);

public sealed record AudienceJarvitel(string Date, string Heure, string Type, string Chambre, string Section, bool Publique, bool Web, int Affaires);

public sealed record OptionListeJarvitel(string Liste, string Code, string Libelle);

public sealed record AudiencesJarvitel(VueEcranMainJarvitel<AudienceJarvitel> Vue, OptionListeJarvitel[] Options);

public sealed record ParametresCreerAudience(
    [Description("la date de l'audience (AAAA-MM-JJ)")] DateOnly Date,
    [Description("l'heure (HH:MM)")] string Heure,
    [Description("le code du type d'audience (« options », liste type)")] string Type,
    [Description("le code de la chambre (liste chambre)")] string? Chambre = null,
    [Description("le code de la section (liste section)")] string? Section = null,
    [Description("les codes des types de classement admis (liste classement)")] string[]? Classements = null,
    [Description("audience publique (vrai par défaut)")] bool Publique = true,
    [Description("vrai = non disponible dans les choix d'audience web")] bool NonDisponibleWeb = false);

public sealed record ParametresGestionAudiences(
    [Description("la recherche de l'écran ; absente = les audiences supprimées que l'écran montre à l'ouverture. Champs : cabinets (booléen), "
                 + "audienceDu, audienceAu, suppressionDu, suppressionAu (AAAA-MM-JJ), type, chambre, section, juge, codeCabinet, typeClassement")]
    RechercheAudiencesSupprimees? Recherche = null,
    [Description("le nombre de lignes rendues, 50 par défaut, 500 au plus")] int Max = 50);

public sealed record AudienceSupprimeeJarvitel(string Date, string Heure, string Type, string Chambre, string Section, string Juge, string Greffier,
                                               string SupprimeePar, string SupprimeeLe);

public sealed record DecisionRedactionJarvitel(int Id, string Role, string Affaire, bool Delibere, string TypeDecision, string SensGeneral, string Ressort,
                                      string Date, string DatePrevue, string Prononce, int Documents);

public sealed record ListeJarvitel(string Champ, bool Obligatoire, OptionListeJarvitel[] Valeurs);

public sealed record RedactionJarvitel(VueEcranMainJarvitel<DecisionRedactionJarvitel> Vue, ListeJarvitel[] Listes);

public sealed record ParametresValiderDecision(
    [Description("l'identifiant de la décision (« id » de redaction-lire)")] int Decision,
    [Description("les champs changés, sous leur titre de l'écran (« Ressort », « Date »…) : valeur (code d'une liste, date AAAA-MM-JJ, case « 1 »/« 0 ») ; "
                 + "un champ absent garde la valeur de la base")]
    Dictionary<string, string> Champs);

public static class OutilsJarvitelEcransMain
{
    /// <summary>Le serveur de l'agent : <see cref="ClientServeur.Actif"/>. Un banc y pose son serveur en mémoire (décision du lot 2 :
    /// <see cref="ClientServeur.Actif"/> se lit une fois par processus) ; public parce que le banc EcransMainBaseCheck n'a pas l'accès aux
    /// membres internes de l'application.</summary>
    public static Func<ClientServeur?> Serveur { get; set; } = () => ClientServeur.Actif;

    /// <summary>Le mode d'une lecture sans serveur, dit à Autowin (celui de l'outil « contexte »).</summary>
    public const string Demonstration = "demonstration";

    private const string Requisitions = "Réquisitions", Arrivee = "Arrivée du courrier", Demandes = "Demandes", Cloture = "Clôture",
                         Factures = "Factures", Encaissements = "Encaissements", Depots = "Dépôts judiciaires", Audiences = "Audiences",
                         GestionAudiences = "Gestion des audiences", Redaction = "Rédaction d'une décision";

    private static readonly CultureInfo Francais = CultureInfo.GetCultureInfo("fr-FR");

    /// <summary>Le mode d'arrivée de l'écran sans choix : PTT, celui de RIG v2 (EcritureArrivee.ModeParDefaut, OPE_ARRIVEE.DoInitZoneSaisie ;
    /// ModeSaisieParDefaut de web/src/ecrans/EcranArrivee.tsx).</summary>
    private const string ModeArriveeParDefaut = "PTT";

    // ============================================================================================================ l'inventaire

    /// <summary>Les écrans faits main du pont, hors commandes web (lot 2) et écrans générés (lot 5) : ce que Jarvitel y sait faire. La table
    /// de docs/jarvitel-mains.md les reprend (le banc EcransMainBaseCheck compare).</summary>
    public static readonly EcranMainJarvitel[] Inventaire =
    [
        new(Requisitions, "PROC_REQUI", "base du greffe",
            ["Rechercher (critères)", "Ajouter au panier", "Sélectionner", "Supprimer du panier", "Valider (nouvelle commande)", "Articles", "Guichet"],
            ["Terminer (la commande de documents)"], ["requisitions-chercher"], ["requisitions-commander"],
            "les cases d'inscription par type, DJ, navire, BE, opposition (autres documents), le nom de la demande ; le choix d'un client et la facture (à l'écran)"),
        new(Arrivee, "PROC_ARRIVEE", "base du greffe", ["Trouver (filtres)", "Exporter (fichier sur le poste)"], ["Enregistrer une arrivée"],
            ["arrivee-lire"], ["arrivee-enregistrer"], "l'export (un fichier sur le poste de l'agent)"),
        new(Demandes, "PROC_DEMANDE", "base du greffe", ["Trouver (filtres)"], ["Supprimer l'état en cours"],
            ["demandes-lire"], ["demandes-supprimer-etat-en-cours"], "—"),
        new(Cloture, "PROC_CLOT", "base du greffe", ["Affaires (dates)", "Enrôlements", "Convocations à imprimer (liste)"],
            ["Enrôlement sur saisine d'office", "Enrôlement sur requête", "Courrier aux débiteurs", "Convocations à imprimer", "Liste préparatoire"],
            ["cloture-lire", "cloture-enrolements"],
            ["cloture-enroler", "cloture-courrier-debiteurs", "cloture-convoquer", "cloture-liste-preparatoire"],
            "l'enrôlement sur requête (une saisie d'instance par PC, puis le récapitulatif)"),
        new(Factures, "PROC_FACTURE", "base du greffe", ["Demande du dossier", "Date du jour"], ["Valider la facture"],
            ["facture-lire"], ["facture-valider"], "—"),
        new(Encaissements, "PROC_ENCAISS", "base du greffe", ["Départ du dossier", "Date du jour"], ["Valider l'encaissement"],
            ["encaissement-lire"], ["encaissement-enregistrer"], "—"),
        new(Depots, "PROC_DEPOTJUD", "base du greffe", ["Instances", "Codes d'événement d'une instance"], ["Nouvel événement survenu (dépôt)"],
            ["depots-jud-lire"], ["depots-jud-deposer"], "—"),
        new(Audiences, "PROC_AUDIENCE", "base du greffe", ["Listes et audiences à venir", "Date proposée"], ["Créer l'audience"],
            ["audiences-lire"], ["audiences-creer"], "—"),
        new(GestionAudiences, "PROC_GESTAUDS", "base du greffe", ["Audiences supprimées", "Rechercher"], [],
            ["gestion-audiences-lire"], [], "— (l'écran n'écrit rien)"),
        new(Redaction, "PROC_REDA", "base du greffe", ["Décisions", "Listes de la décision"], ["Valider une décision"],
            ["redaction-lire"], ["redaction-valider"], "la rédaction du document et ses états (pas repris par l'écran)"),
        new("Ancienne touche, nouvelle touche", "PROC_TOUCHES", "aucune : fiche calculée dans l'application", ["Ouvrir", "Lignes d'un écran"], [],
            [], [], "aucun outil : la fiche des raccourcis ne sert pas au travail du greffe"),
        new("Actes numérisés", "PROC_ACTES_NUM", "base du greffe", ["Trouver"], ["Modifier « sans document »"], [], [], "tout : aucun outil"),
        new("Acteurs", "PROC_ACTEUR_JUD", "base du greffe", ["Acteurs"], ["Enregistrer les coordonnées"], [], [], "tout : aucun outil"),
        new("Actualités", "PROC_ACTUALITES", "base du greffe", ["Ouvrir"], ["Gestes des actualités"], [], [], "tout : aucun outil"),
        new("Archivage / radiation", "PROC_ARCHIRAD", "base du greffe", ["Dossiers"], ["Bordereau"], [], [], "tout : aucun outil"),
        new("BODACC", "BODACC", "base du greffe", ["Annonces", "Chercher"], [], [], [], "la lecture (aucun outil)"),
        new("Coffre-fort", "PROC_COFFRE_FORT", "base du greffe", ["Dépôts"], ["Relancer la transmission"], [], [], "tout : aucun outil"),
        new("Consultation judiciaire", "PROC_CJUD", "base du greffe", ["Vue", "XML d'un flux"], ["Traiter"], [], [], "tout : aucun outil"),
        new("Contrôle VidiGED", "PROC_CONTROLE_VIDIGED", "base du greffe", ["Contrôles"], ["Reprendre de zéro"], [], [], "tout : aucun outil"),
        new("Documents dématérialisés", "PROC_DOC_DEMAT", "base du greffe", ["Pièces"], ["Modifier l'état"], [], [], "tout : aucun outil"),
        new("Fiches clients", "PROC_FCLIENT", "base du greffe", ["Clients", "Fiche"], ["Enregistrer la fiche"], [], [], "tout : aucun outil"),
        new("GED judiciaire", "PROC_GEDJUD", "base du greffe", ["Documents", "États"], ["Modifier un document"], [], [], "tout : aucun outil"),
        new("Messagerie", "PROC_GESTEMAIL", "base du greffe", ["Ouvrir", "Modèle"],
            ["Enregistrer un modèle", "Activer un modèle", "Enregistrer une liste", "Activer une liste"], [], [], "tout : aucun outil"),
        new("Paramètres", "PROC_PARAMETRES", "base du greffe et poste de l'agent", ["Scanners", "Recherche sur le réseau"],
            ["Choisir le scanner", "Activer un scanner", "Déclarer une imprimante", "Déclarer un scanner", "Installer (poste)"], [], [],
            "tout : aucun outil (réglages du poste de l'agent)"),
        new("Ouverture d'un dossier RCS", "OUVERTURE_DOSSIER", "base du greffe", ["Derniers dossiers"], ["Ouvrir (refusé en base : rien n'est écrit)"],
            [], [], "rien à écrire : un dossier naît d'une formalité d'immatriculation (écran généré, lot 5)"),
        new("Télétransmissions (EDI)", "PROC_TELETRANS", "base du greffe", ["Flux"], [], [], [], "la lecture (aucun outil)"),
        new("Dossiers verrouillés", "PROC_VERROUS", "base du greffe", ["Verrouillés"], [], [], [], "la lecture (aucun outil)"),
        new("Fiches en conflit", "PROC_FICHES_CONFLIT", "base V3 du greffe", ["Écarts", "Alerte"], ["Marquer traité"], [], [], "tout : aucun outil"),
        new("Qui voit quoi", "PROC_VISIBILITE_RECHERCHE", "base V3", ["Règles"], ["Modifier les règles"], [], [], "tout : aucun outil"),
        new("Tâches en lot", "PROC_TACHES_LOT", "état local de l'accueil (démonstration), pas la base", ["Vue"], ["Gestes du lot (état local)"],
            [], [], "tout : l'écran n'écrit pas en base"),
    ];

    [OutilJarvitel("ecrans-main", Description = "Les écrans faits main de RIG (hors commandes web et écrans générés) : leurs gestes de lecture et "
        + "d'écriture, les outils de Jarvitel qui les jouent et ce qui manque. À lire pour savoir ce que Jarvitel sait y faire.")]
    public static EcranMainJarvitel[] EcransMain() => Inventaire;

    // ============================================================================================================ Réquisitions

    [OutilJarvitel("requisitions-chercher", Description = "Réquisitions : cherche les dossiers RCS de la base (raison sociale, SIREN, adresse du siège), "
        + "comme « Rechercher » de l'écran. Rend chaque dossier avec son SIREN, ce que l'écran signale (procédure collective, radié) et la note de "
        + "la recherche. Rien n'est écrit.")]
    public static async Task<VueEcranMainJarvitel<DossierRequisitionJarvitel>> ChercherRequisitions(ParametresChercherRequisitions p)
    {
        var (serveur, greffe) = Lecture();
        var vue = EcranRequisitions.Ouvrir(serveur, greffe);
        try
        {
            async Task<VueRequisitions> Agir(string geste, object? valeur)
                => await EcranRequisitions.AgirAsync(serveur, greffe, vue.Session, geste, JsonSerializer.SerializeToElement(valeur));
            // Le SIREN en chiffres : la base le cherche égal (LectureEntreprisesRequi), « 516 430 001 » n'y trouverait rien.
            foreach (var (champ, valeur) in new[] { ("CritRaisonSociale", p.RaisonSociale), ("CritSiren", p.Siren is null ? null : Chiffres(p.Siren)), ("CritNumVoie", p.NumVoie),
                                                    ("CritAdresse", p.Adresse), ("CritCodePostal", p.CodePostal), ("CritVille", p.Ville) })
                if (!string.IsNullOrWhiteSpace(valeur)) await Agir("Critere", new { champ, valeur = valeur.Trim() });
            if (p.InclureSupprimes) await Agir("BasculerCritere", "CritSupprCompris");
            var trouvee = await Agir("Rechercher", null);
            var lignes = trouvee.Trouvees.Select(DossierRequi).ToArray();
            var mode = Mode(trouvee.ModeResultats);
            var message = string.Join(" ", new[] { trouvee.Message, trouvee.MessageResultats }.Where(m => !string.IsNullOrWhiteSpace(m)));
            return Vue(Requisitions, mode, message.Length == 0 ? null : message, lignes.Length, lignes, p.Max, "dossier(s)", greffe,
                       trouvee.Interrompue ? $"Recherche interrompue à {trouvee.LimiteRetenue} dossiers : précisez les critères." : null);
        }
        finally { EcranRequisitions.Fermer(vue.Session); }
    }

    [OutilJarvitel("requisitions-commander", Description = "Réquisitions : commande des documents (Kbis, historique, DAS, certificats) sur un ou "
        + "plusieurs dossiers et TERMINE la commande, comme le panier et « Terminer » de l'écran : la carte dit chaque commande ; confirmé, la "
        + "demande REQUI et ses éditions sont écrites au nom de l'agent.", Ecriture = true, Executer = nameof(ExecuterAsync))]
    public static async Task<PlanEcriture> CommanderRequisitions(ParametresCommanderRequisitions p)
    {
        var (serveur, greffe) = Ecriture(Requisitions);
        if (p.Commandes is not { Length: > 0 }) throw new ArgumentException("Aucune commande : « commandes » attend au moins un dossier.");
        foreach (var c in p.Commandes)
        {
            if (new[] { c.Kbis, c.Historique, c.Das, c.CertifNonFaillite, c.CertifNonRcs, c.CertifNonRsac }.Any(n => n < 0))
                throw new ArgumentException($"Commande sur le SIREN {c.Siren} : un nombre de documents est négatif.");
            if (c.Kbis + c.Historique + c.Das + c.CertifNonFaillite + c.CertifNonRcs + c.CertifNonRsac == 0)
                throw new ArgumentException($"Commande sur le SIREN {c.Siren} : aucun document demandé.");
        }

        var vue = EcranRequisitions.Ouvrir(serveur, greffe);
        var lignes = new List<string>();
        GesteEcran geste;
        try
        {
            async Task<VueRequisitions> Agir(string g, object? valeur)
                => await EcranRequisitions.AgirAsync(serveur, greffe, vue.Session, g, JsonSerializer.SerializeToElement(valeur));
            var numeros = new HashSet<int>();
            var aujourdhui = DateOnly.FromDateTime(DateTime.Today);
            foreach (var c in p.Commandes)
            {
                // Le dossier, cherché par son SIREN comme à l'écran (supprimés compris : un dossier radié reste commandable, sans CNF).
                await Agir("Effacer", null);
                await Agir("Critere", new { champ = "CritSiren", valeur = Chiffres(c.Siren) });
                await Agir("BasculerCritere", "CritSupprCompris");
                var trouvee = await Agir("Rechercher", null);
                if (trouvee.ModeResultats != "serveur")
                    throw new InvalidOperationException($"{Requisitions} : la recherche du SIREN {c.Siren} n'a pas lu la base ({trouvee.MessageResultats}).");
                if (trouvee.Message.Length > 0) throw new ArgumentException($"{Requisitions}, SIREN {c.Siren} : {trouvee.Message}");
                var siren = Chiffres(c.Siren);
                var candidats = trouvee.Trouvees.Where(t => Chiffres(t.Siren) == siren
                                                            && (c.Dossier is null ? !t.NonInscrit : t.Id == c.Dossier.Trim())).ToArray();
                var ligne = candidats switch
                {
                    [var seul] => seul,
                    [] => throw new ArgumentException(c.Dossier is null
                        ? $"Aucun dossier au SIREN {c.Siren} dans la base du greffe."
                        : $"Le dossier {c.Dossier} n'a pas le SIREN {c.Siren} : relisez requisitions-chercher."),
                    _ => throw new ArgumentException($"Le SIREN {c.Siren} a {candidats.Length} dossiers : précisez « dossier » parmi "
                                                     + string.Join(", ", candidats.Select(t => $"{t.Id} ({t.Gestion} {t.Designation})")) + "."),
                };
                var articles = (await Agir("AjouterAuPanier", ligne.Rang)).Articles
                               ?? throw new InvalidOperationException($"{Requisitions} : le dossier {ligne.Gestion} n'a pas ouvert de commande.");
                if (!numeros.Add(articles.NumCommande))
                    throw new ArgumentException($"Le dossier {ligne.Gestion} est demandé deux fois : regroupez ses documents dans une seule commande.");
                // Les contrôles de l'écran : il grise ces champs (web/src/ecrans/EcranRequisitions.tsx), avec ces phrases.
                if (c.Kbis > 0 && !articles.KBisPossible)
                    throw new ArgumentException($"{ligne.Designation} ({ligne.Gestion}) : KBIS interdit : cette ligne n est pas inscrite au registre.");
                if (c.CertifNonFaillite > 0 && !articles.CnfPossible)
                    throw new ArgumentException($"{ligne.Designation} ({ligne.Gestion}) : Certificat de non faillite bloque : procedure collective en "
                                                + "cours ou dossier radie.");
                var dateCnf = c.DateCertifNonFaillite ?? aujourdhui;
                var dateRsac = c.DateCertifNonRsac ?? aujourdhui;
                foreach (var (champ, valeur) in new (string, string)[]
                         {
                             ("NbKBis", N(c.Kbis)), ("NbHistorique", N(c.Historique)), ("NbDAS", N(c.Das)), ("NbCertifNonFaillite", N(c.CertifNonFaillite)),
                             ("DateCnf", Iso(dateCnf)), ("NbCertifNonRcs", N(c.CertifNonRcs)), ("NbCertifNonRsac", N(c.CertifNonRsac)),
                             ("DateCnRsac", Iso(dateRsac)),
                         })
                    await Agir("Article", new { champ, valeur });

                var documents = new List<string>();
                void Doc(int n, string quoi) { if (n > 0) documents.Add($"{n} {quoi}"); }
                Doc(c.Kbis, "Kbis");
                Doc(c.Historique, "Histo");
                Doc(c.Das, "DAS");
                Doc(c.CertifNonFaillite, $"Certif. Non Faillite au {Jour(dateCnf)}");
                Doc(c.CertifNonRcs, "Certif. Non RCS");
                Doc(c.CertifNonRsac, $"Certif. Non RSAC au {Jour(dateRsac)}");
                lignes.Add($"Commande {articles.NumCommande} : {ligne.Designation} — dossier {ligne.Gestion}, SIREN {ligne.Siren}"
                           + (ligne.Adresse.Length > 0 ? $", {ligne.Adresse}" : "") + " : " + string.Join(", ", documents) + ".");
            }
            if (p.Guichet) await Agir("BasculerCritere", "CritGuichet");
            // L'outil ne choisit pas de client : la commande est « Non facturable » (frmGestionImprimante.cs) ; facturée, elle se termine à l'écran.
            await Agir("GuichetCase", new { cle = nameof(ClientsEnvoi.NonFacturable), coche = true });
            lignes.Add(p.Guichet ? "Remis au guichet (case « Guichet »), non facturable : une commande facturée se termine à l'écran, qui choisit le client."
                                 : "Sans la case « Guichet ».");
            geste = EcranRequisitions.Sessions.Lire(vue.Session).TerminerEnBase()
                    ?? throw new InvalidOperationException($"{Requisitions} : le panier ne vient pas de la base du greffe, rien ne peut être écrit.");
        }
        finally { EcranRequisitions.Fermer(vue.Session); }

        return await VerifierAsync(new GestePrepare(Requisitions, serveur, greffe, RoutesTerminerRequisitions.Terminer, geste, RelireRequisitionAsync),
            $"Terminer {p.Commandes.Length} commande(s) de documents au nom de {Agent()}", lignes);
    }

    /// <summary>La commande terminée, relue comme l'écran la relit (EcranRequisitions.LireCommandeAsync, SessionRequisitions.ApresTerminer).</summary>
    private static async Task<string?> RelireRequisitionAsync(GestePrepare g, ResultatGeste r)
    {
        if (r.Ids is not [var numero, ..]) return "La commande n'a pas pu être relue : aucun numéro de demande rendu.";
        var relue = await EcranRequisitions.LireCommandeAsync(g.Serveur, g.Greffe, numero);
        return relue.Valeur is { Requi: { } requi } c
            ? $"Relue en base : demande {requi.Numero} « {requi.Nom} » {(requi.Etat == "V" ? "validée" : $"à l'état {requi.Etat}")}, commande "
              + string.Join(", ", c.Lignes.Select(l => $"{l.Type} x{l.Quantite}"))
              + string.Concat(c.Demandes.Select(d => $" ; {d.Numero} « {d.Nom} » : {string.Join(", ", d.Editions.Select(e => $"{e.Modele} x{e.Nombre}"))}"))
              + "."
            : $"La commande n'a pas pu être relue : {relue.Message}.";
    }

    private static DossierRequisitionJarvitel DossierRequi(LigneEntrepriseRequi t)
        => new(t.Id, t.Siren, t.Gestion, t.Designation, t.Adresse, t.NbInscriptions, [.. t.Infobulle.Split('\n').Skip(1).Where(x => x.Length > 0)]);

    // ============================================================================================================ Arrivée du courrier

    [OutilJarvitel("arrivee-lire", Description = "Arrivée du courrier : les arrivées de la base (filtres de l'écran : numéro, nom, références, mode, "
        + "case, dates, paiement joint, non numérisées), les modes d'arrivée de la liste et le nombre à numériser. Rien n'est écrit.")]
    public static async Task<ArriveesJarvitel> LireArrivees(ParametresLireArrivees p)
    {
        var (serveur, greffe) = Lecture();
        var vue = await EcranArrivee.TrouverAsync(serveur, greffe, new CriteresArrivee(p.Numero ?? "", p.Nom ?? "", p.References ?? "",
            p.Mode ?? "", p.Case ?? "", p.Du, p.Au, p.PaiementJoint, p.NonNumerisees, Borne(p.Max)));
        var lignes = vue.Lignes.Select(a => new ArriveeJarvitel(a.Numero, a.Horodatage, a.ModeLisible, a.Nom, a.References, a.Case, a.PaiementJoint,
                                                                a.NumDemande, a.TypeDemande, a.Utilisateur, a.Numerise)).ToArray();
        return new ArriveesJarvitel(Vue(Arrivee, Mode(vue.Mode), vue.Message, vue.Total, lignes, p.Max, "arrivée(s)", greffe,
                                        $"{vue.ANumeriser} à numériser parmi les lignes lues."),
                                    [.. vue.Modes.Select(m => new ModeArriveeJarvitel(m.Code, m.Libelle))], vue.ANumeriser);
    }

    [OutilJarvitel("arrivee-enregistrer", Description = "Arrivée du courrier : enregistre une arrivée (mode, date), comme « Enregistrer une arrivée » "
        + "de l'écran ; le numéro est donné à l'écriture.", Ecriture = true, Executer = nameof(ExecuterAsync))]
    public static async Task<PlanEcriture> EnregistrerArrivee(ParametresEnregistrerArrivee p)
    {
        var (serveur, greffe) = Ecriture(Arrivee);
        // La liste des modes de l'écran (la même lecture) : il n'offre que ceux-là, PTT par défaut.
        var vue = await EcranArrivee.TrouverAsync(serveur, greffe, new CriteresArrivee("", "", "", "", "", null, null, false, false, 1));
        if (vue.Mode != "serveur") throw new InvalidOperationException($"{Arrivee} : {vue.Message}");
        var code = string.IsNullOrWhiteSpace(p.Mode) ? ModeArriveeParDefaut : p.Mode.Trim();
        var mode = vue.Modes.FirstOrDefault(m => m.Code.Equals(code, StringComparison.OrdinalIgnoreCase))
                   ?? throw new ArgumentException($"Mode d'arrivée inconnu « {code} » : l'écran propose "
                                                  + string.Join(", ", vue.Modes.Select(m => $"{m.Code} ({m.Libelle})")) + ".");
        var geste = new GesteEcran(TypeGeste.Creer, [], new Dictionary<string, string>
        {
            [RoutesArrivee.ChampMode] = mode.Code,
            [RoutesArrivee.ChampDate] = p.Date is { } d ? Iso(d) : "",
        });
        return await VerifierAsync(new GestePrepare(Arrivee, serveur, greffe, RoutesArrivee.Enregistrer, geste),
            $"Enregistrer une arrivée au nom de {Agent()}",
            [$"Une arrivée au mode « {mode.Libelle} » ({mode.Code}), "
             + (p.Date is { } jour ? $"datée du {Jour(jour)}." : $"datée de maintenant ({DateTime.Now.ToString("dd/MM/yyyy HH:mm", Francais)})."),
             "Son numéro d'arrivée est donné à l'écriture."]);
    }

    // ============================================================================================================ Demandes

    [OutilJarvitel("demandes-lire", Description = "Demandes : les demandes de la base (filtres de l'écran : numéro, client, traitement, dates, états, en "
        + "cours seulement). Rien n'est écrit.")]
    public static async Task<VueEcranMainJarvitel<DemandeJarvitel>> LireDemandes(ParametresLireDemandes p)
    {
        var (serveur, greffe) = Lecture();
        var vue = await EcranDemandes.TrouverAsync(serveur, greffe, new CriteresDemandes(p.Numero ?? "", p.Client ?? "", p.Traitement ?? "", p.Du, p.Au,
            p.Etats ?? [], false, p.EnCours, Borne(p.Max)), []);
        var lignes = vue.Lignes.Select(DemandeVue).ToArray();
        return Vue(Demandes, Mode(vue.Mode), vue.Message, vue.Total, lignes, p.Max, "demande(s)", greffe,
                   $"{lignes.Count(d => d.EnCours)} en cours parmi les lignes lues.");
    }

    [OutilJarvitel("demandes-supprimer-etat-en-cours", Description = "Demandes : supprime l'état en cours d'une demande (elle n'est plus en cours, son "
        + "état ne change pas), comme le menu de la grille.", Ecriture = true, Executer = nameof(ExecuterAsync))]
    public static async Task<PlanEcriture> SupprimerEtatEnCours(ParametresDemande p)
    {
        var (serveur, greffe) = Ecriture(Demandes);
        var numero = p.Numero.Trim();
        var vue = await EcranDemandes.TrouverAsync(serveur, greffe, new CriteresDemandes(numero, "", "", null, null, [], false, false, 50), []);
        if (vue.Mode != "serveur") throw new InvalidOperationException($"{Demandes} : {vue.Message}");
        var d = vue.Lignes.FirstOrDefault(l => l.Numero.Equals(numero, StringComparison.OrdinalIgnoreCase))
                ?? throw new ArgumentException($"Demande {numero} introuvable dans la base du greffe.");
        // Le menu de l'écran est grisé pour une demande qui n'est pas en cours (EcranDemandes.tsx, « Supprimer l'état en cours »).
        if (!d.EnCours) throw new ArgumentException($"La demande {d.Numero} n'est pas en cours : il n'y a pas d'état en cours à supprimer.");
        var geste = new GesteEcran(TypeGeste.Agir, [d.Numero], new Dictionary<string, string>()) { Nom = "Supprimer l'état en cours" };
        return await VerifierAsync(new GestePrepare(Demandes, serveur, greffe, RoutesDemandes.SupprimerEtatEnCours, geste),
            $"Supprimer l'état en cours de la demande {d.Numero}",
            [$"Demande {d.Numero} « {d.Nom} » ({d.TraitementLibelle}, état {d.Etat}, dossier {d.Dossier}, en cours chez {d.Utilisateur}).",
             "Elle ne sera plus en cours ; son état ne change pas."]);
    }

    private static DemandeJarvitel DemandeVue(LigneDemande d)
        => new(d.Numero, d.Nom, d.Dossier, d.Client, d.TraitementLibelle.Length > 0 ? d.TraitementLibelle : d.Traitement, d.Etat, d.EnCours, d.Creation,
               d.Validation, d.Utilisateur);

    // ============================================================================================================ Clôture

    [OutilJarvitel("cloture-lire", Description = "Clôture : les procédures collectives dont l'examen de clôture approche (grille « Sélection PC », "
        + "dates de la limite d'examen), avec leurs liquidateurs, huissier, dernier courrier, et les huissiers du répertoire. Rien n'est écrit.")]
    public static async Task<ClotureJarvitel> LireCloture(ParametresLireCloture p)
    {
        var (serveur, greffe) = Lecture();
        var vue = await EcranCloture.AffairesAsync(serveur, greffe, p.Du, p.Au);
        var lignes = vue.Lignes.Select(PcVue).ToArray();
        return new ClotureJarvitel(Vue(Cloture, Mode(vue.Mode), vue.Message, vue.Total, lignes, p.Max, "procédure(s) collective(s)", greffe,
                                       vue.Mode == LectureEcransMain.Demo ? "L'écran montre alors ses affaires d'exemple, que le pont ne lit pas." : null),
                                   [.. vue.Huissiers.Select(h => new HuissierJarvitel(h.Id, h.Nom))]);
    }

    [OutilJarvitel("cloture-enrolements", Description = "Clôture : les instances de clôture enrôlées (onglet « Enrolement / requete »), ou les "
        + "« convocations à imprimer ». Rien n'est écrit.")]
    public static async Task<VueEcranMainJarvitel<InstanceClotureJarvitel>> LireEnrolements(ParametresLireEnrolements p)
    {
        var (serveur, greffe) = Lecture();
        var vue = p.ConvocationsAImprimer
            ? await EcranCloture.ConvocationsAImprimerAsync(serveur, greffe)
            : await EcranCloture.EnrolementsAsync(serveur, greffe, p.Du, p.Au);
        var lignes = vue.Lignes.Select(e => new InstanceClotureJarvitel(e.IdInstance, e.Role, e.NumPc, e.Defendeur, e.Enrolement, e.Audience,
                                                                         e.Chambre, e.Convocation, e.HuissierConvocation)).ToArray();
        return Vue(Cloture, Mode(vue.Mode), vue.Message, vue.Total, lignes, p.Max,
                   p.ConvocationsAImprimer ? "instance(s) à imprimer en convocation" : "instance(s) enrôlée(s)", greffe, null);
    }

    [OutilJarvitel("cloture-courrier-debiteurs", Description = "Clôture : « Courrier aux débiteurs » des PC choisies (mode 5 de RIG v2), avec ou "
        + "sans facturation.", Ecriture = true, Executer = nameof(ExecuterAsync))]
    public static async Task<PlanEcriture> CourrierDebiteurs(ParametresPcsCloture p)
    {
        var (serveur, greffe, pcs) = await PcsAsync(p.Pcs, p.Du, p.Au);
        var geste = new GesteEcran(TypeGeste.Agir, Ids(p.Pcs), new Dictionary<string, string> { [RoutesCloture.ChampFacturer] = OuiNon(p.Facturer) })
            { Nom = "Courrier aux débiteurs" };
        return await VerifierAsync(new GestePrepare(Cloture, serveur, greffe, RoutesCloture.CourrierDebiteurs, geste),
            $"Courrier aux débiteurs de {pcs.Length} procédure(s) collective(s)",
            [.. pcs.Select(pc => $"PC {pc.NumPc} {pc.Affaire} — liquidateur {pc.Liquidateurs}"
                                 + (pc.DernierCourrier.Length > 0 ? $", dernier courrier le {pc.DernierCourrier}." : ", aucun courrier encore.")),
             p.Facturer ? "Avec facturation." : "Sans facturation."]);
    }

    [OutilJarvitel("cloture-enroler", Description = "Clôture : « Enrôlement sur saisine d'office » des PC choisies (mode 1 de RIG v2) : une instance "
        + "de clôture par PC, appelée à l'audience donnée pour son liquidateur, sa convocation, le 4CLO de la PC.", Ecriture = true,
        Executer = nameof(ExecuterAsync))]
    public static async Task<PlanEcriture> Enroler(ParametresEnrolerCloture p)
    {
        var (serveur, greffe, pcs) = await PcsAsync(p.Pcs, p.Du, p.Au);
        // La grille d'enrôlement de l'écran : une ligne par liquidateur des PC cochées ; une PC sans liquidateur y est bloquée.
        if (pcs.FirstOrDefault(pc => pc.Liquidateurs == EcranCloture.SansLiquidateur) is { } sans)
            throw new ArgumentException($"PC {sans.NumPc} : {EcranCloture.SansLiquidateur}");
        var liquidateurs = pcs.Select(pc => pc.Liquidateurs).Distinct().ToArray();
        var parNom = (p.Audiences ?? []).ToDictionary(a => a.Liquidateur.Trim(), StringComparer.Ordinal);
        if (liquidateurs.FirstOrDefault(l => !parNom.ContainsKey(l)) is { } oublie)
            throw new ArgumentException($"Aucune audience pour le liquidateur « {oublie} » : « audiences » attend une ligne par liquidateur des PC choisies.");
        if (parNom.Keys.FirstOrDefault(l => !liquidateurs.Contains(l)) is { } etranger)
            throw new ArgumentException($"« {etranger} » n'est le liquidateur d'aucune PC choisie ({string.Join(" ; ", liquidateurs)}).");

        var valeurs = new Dictionary<string, string> { [RoutesCloture.ChampFacturer] = OuiNon(p.Facturer) };
        var lignes = new List<string>();
        foreach (var l in liquidateurs.Select(n => parNom[n]))
        {
            foreach (var (champ, valeur) in new[] { (RoutesCloture.ChampDateAudience, Iso(l.DateAudience)), (RoutesCloture.ChampHeureAudience, l.HeureAudience),
                                                    (RoutesCloture.ChampClassement, l.Classement), (RoutesCloture.ChampHeureAppel, l.HeureAppel),
                                                    (RoutesCloture.ChampHuissier, l.Huissier) })
                valeurs[GesteEcran.Cle(l.Liquidateur.Trim(), champ)] = valeur?.Trim() ?? "";
            var siennes = pcs.Where(pc => pc.Liquidateurs == l.Liquidateur.Trim()).Select(pc => $"{pc.NumPc} {pc.Affaire}");
            lignes.Add($"{l.Liquidateur} : audience du {Jour(l.DateAudience)} à {l.HeureAudience}"
                       + (string.IsNullOrWhiteSpace(l.Classement) ? "" : $", classement {l.Classement}")
                       + (string.IsNullOrWhiteSpace(l.HeureAppel) ? "" : $", appel à {l.HeureAppel}")
                       + (string.IsNullOrWhiteSpace(l.Huissier) ? "" : $", huissier {l.Huissier} pour les PC sans huissier")
                       + " — PC " + string.Join(", ", siennes) + ".");
        }
        lignes.Add(p.Facturer ? "Avec facturation." : "Sans facturation.");
        var geste = new GesteEcran(TypeGeste.Creer, Ids(p.Pcs), valeurs) { Nom = "Enrôlement sur saisine d'office" };
        return await VerifierAsync(new GestePrepare(Cloture, serveur, greffe, RoutesCloture.EnrolementSo, geste),
            $"Enrôler sur saisine d'office {pcs.Length} procédure(s) collective(s)", lignes);
    }

    [OutilJarvitel("cloture-convoquer", Description = "Clôture : « Convocations à imprimer » des instances choisies (mode 3 de RIG v2), parmi celles "
        + "que cloture-enrolements rend avec convocationsAImprimer.", Ecriture = true, Executer = nameof(ExecuterAsync))]
    public static async Task<PlanEcriture> Convoquer(ParametresConvoquerCloture p)
    {
        var (serveur, greffe) = Ecriture(Cloture);
        Choisis(p.Instances, "instance");
        var vue = await EcranCloture.ConvocationsAImprimerAsync(serveur, greffe);
        if (vue.Mode != "serveur") throw new InvalidOperationException($"{Cloture} : {vue.Message}");
        var instances = Parmi(p.Instances, vue.Lignes, i => i.IdInstance, "à imprimer en convocation");
        var geste = new GesteEcran(TypeGeste.Agir, Ids(p.Instances), new Dictionary<string, string>()) { Nom = "Convocations à imprimer" };
        return await VerifierAsync(new GestePrepare(Cloture, serveur, greffe, RoutesCloture.ConvocationsRequete, geste),
            $"Imprimer la convocation de {instances.Length} instance(s) de clôture",
            [.. instances.Select(i => $"Instance {i.Role} (PC {i.NumPc}, {i.Defendeur}) enrôlée le {i.Enrolement}"
                                      + (i.Audience.Length > 0 ? $", audience du {i.Audience}." : "."))]);
    }

    [OutilJarvitel("cloture-liste-preparatoire", Description = "Clôture : « Liste préparatoire à l'enrôlement » des PC choisies (mode 4 de RIG v2) : "
        + "une édition à imprimer par liquidateur.", Ecriture = true, Executer = nameof(ExecuterAsync))]
    public static async Task<PlanEcriture> ListePreparatoire(ParametresPcsCloture p)
    {
        var (serveur, greffe, pcs) = await PcsAsync(p.Pcs, p.Du, p.Au);
        var geste = new GesteEcran(TypeGeste.Agir, Ids(p.Pcs), new Dictionary<string, string>()) { Nom = "Liste préparatoire à l'enrôlement" };
        return await VerifierAsync(new GestePrepare(Cloture, serveur, greffe, RoutesCloture.ListePreparatoire, geste),
            $"Liste préparatoire à l'enrôlement de {pcs.Length} procédure(s) collective(s)",
            [.. pcs.GroupBy(pc => pc.Liquidateurs).Select(g => $"{g.Key} : PC {string.Join(", ", g.Select(pc => pc.NumPc))}.")]);
    }

    /// <summary>Les PC choisies, lues dans la grille de l'écran aux mêmes dates : on ne coche que ce qui est affiché.</summary>
    private static async Task<(ClientServeur, string, LigneCloture[])> PcsAsync(int[] ids, DateOnly? du, DateOnly? au)
    {
        var (serveur, greffe) = Ecriture(Cloture);
        Choisis(ids, "PC");
        var vue = await EcranCloture.AffairesAsync(serveur, greffe, du, au);
        if (vue.Mode != "serveur") throw new InvalidOperationException($"{Cloture} : {vue.Message}");
        return (serveur, greffe, Parmi(ids, vue.Lignes, pc => pc.Id ?? 0, "de la grille « Sélection PC » pour ces dates"));
    }

    private static PcClotureJarvitel PcVue(LigneCloture pc)
        => new(pc.Id ?? 0, pc.NumPc, pc.Affaire, pc.Dossier, pc.LimiteExamen, pc.Liquidateurs, pc.Huissier, pc.AFacturer, pc.DernierCourrier);

    // ============================================================================================================ Factures

    [OutilJarvitel("facture-lire", Description = "Factures : la demande d'un dossier, ce que sa facture reprend (client, solde dû, numéro de facture, "
        + "articles, déjà encaissé). Rien n'est écrit.")]
    public static async Task<FactureJarvitel> LireFacture(ParametresDossier p)
    {
        var (serveur, greffe) = Lecture();
        var d = await EcranFactures.DemandeDeAsync(serveur, greffe, p.Dossier);
        if (d is null) return new FactureJarvitel(Demonstration, null, "", "", null, null, null, "", [], null,
            $"{Factures} : démonstration (aucun serveur) — le dossier {p.Dossier} n'a pas de demande d'exemple.");
        var articles = (d.Articles ?? []).Select(a => new ArticleJarvitel(a.Code, a.Libelle, a.Quantite, a.Ttc)).ToArray();
        var mode = Mode(d.Mode);
        var resume = mode switch
        {
            Demonstration => $"{Factures} : démonstration (aucun serveur) — demande d'exemple {d.Numero}, pas la base du greffe.",
            "serveur" when d.Numero.Length == 0 => $"{Factures}, base du greffe {greffe} : le dossier {p.Dossier} n'a pas de demande à facturer.",
            "serveur" => $"{Factures}, base du greffe {greffe} : demande {d.Numero}, client {d.Client}, {articles.Length} article(s) pour "
                         + $"{Euros(articles.Sum(a => a.Ttc))} TTC"
                         + (d.Facture.Length > 0 ? $", facture {d.Facture}" : ", facture pas encore numérotée") + ".",
            _ => $"{Factures} : rien n'est lu — {d.Message}",
        };
        return new FactureJarvitel(mode, d.Message, d.Numero, d.Client, d.Nom, d.Adresse, d.Solde, d.Facture, articles, d.Encaisse, resume);
    }

    [OutilJarvitel("facture-valider", Description = "Factures : valide la facture de la demande d'un dossier (numérotée, ses articles et montants), "
        + "comme « Valider » de l'écran.", Ecriture = true, Executer = nameof(ExecuterAsync))]
    public static async Task<PlanEcriture> ValiderFacture(ParametresDossier p)
    {
        var (serveur, greffe) = Ecriture(Factures);
        var d = await EcranFactures.DemandeDeAsync(serveur, greffe, p.Dossier)
                ?? throw new InvalidOperationException($"{Factures} : le dossier {p.Dossier} n'a pas de demande.");
        if (d.Mode != "serveur") throw new InvalidOperationException($"{Factures} : {d.Message}");
        if (d.Numero.Length == 0) throw new ArgumentException($"Le dossier {p.Dossier} n'a pas de demande à facturer.");
        var articles = d.Articles ?? [];
        var geste = new GesteEcran(TypeGeste.Creer, [], new Dictionary<string, string> { [RoutesFactures.ChampDemande] = d.Numero });
        return await VerifierAsync(new GestePrepare(Factures, serveur, greffe, RoutesFactures.Facturer, geste),
            $"Valider la facture de la demande {d.Numero} (dossier {p.Dossier})",
            [$"Client {d.Client}{(d.Nom is { Length: > 0 } n ? $" — {n}" : "")}{(d.Adresse is { Length: > 0 } a ? $", {a}" : "")}.",
             .. articles.Select(a => $"{a.Quantite} × {a.Libelle} ({a.Code}) : {Euros(a.Ttc)} TTC."),
             $"Total : {Euros(articles.Sum(a => a.Ttc))} TTC.",
             d.Facture.Length > 0 ? $"Facture actuelle : {d.Facture}." : "La facture reçoit son numéro à l'écriture."]);
    }

    // ============================================================================================================ Encaissements

    [OutilJarvitel("encaissement-lire", Description = "Encaissements : l'encaissement de départ d'un dossier (payeur, montant, une ventilation par "
        + "affaire et client au solde dû), comme l'écran ouvert depuis le dossier. Rien n'est écrit.")]
    public static async Task<EncaissementJarvitel> LireEncaissement(ParametresLireEncaissement p)
    {
        var (serveur, greffe) = Lecture();
        var v = await EcranEncaissements.DepartAsync(serveur, greffe, p.Dossier);
        var ventilations = v.Ventilations.Select(Ventilation).ToArray();
        var mode = Mode(v.Mode);
        var resume = mode switch
        {
            Demonstration => $"{Encaissements} : démonstration (aucun serveur) — l'écran garde sa saisie d'exemple, pas la base du greffe.",
            "serveur" when string.IsNullOrWhiteSpace(p.Dossier) => $"{Encaissements}, base du greffe {greffe} : encaissement libre, aucune ventilation proposée.",
            "serveur" => $"{Encaissements}, base du greffe {greffe} : {Euros(Euro(v.Montant))} de {v.Payeur}, {ventilations.Length} ventilation(s) au solde dû.",
            _ => $"{Encaissements} : rien n'est lu — {v.Message}",
        };
        return new EncaissementJarvitel(mode, v.Message, v.Payeur, Euro(v.Montant), ventilations, resume);
    }

    [OutilJarvitel("encaissement-enregistrer", Description = "Encaissements : enregistre un encaissement et ses ventilations, comme « Valider » de "
        + "l'écran.", Ecriture = true, Executer = nameof(ExecuterAsync))]
    public static async Task<PlanEcriture> EnregistrerEncaissement(ParametresEnregistrerEncaissement p)
    {
        var (serveur, greffe) = Ecriture(Encaissements);
        // « Valider » est grisé tant qu'aucune ventilation n'est choisie (EcranEncaissements.tsx).
        if (p.Ventilations is not { Length: > 0 }) throw new ArgumentException("Aucune ventilation choisie : « ventilations » attend au moins une ligne.");
        VentilationProposeeJarvitel[] proposees = [];
        int? affaireInitiale = null;
        if (!string.IsNullOrWhiteSpace(p.Dossier))
        {
            var depart = await EcranEncaissements.DepartAsync(serveur, greffe, p.Dossier);
            if (depart.Mode != "serveur") throw new InvalidOperationException($"{Encaissements} : {depart.Message}");
            proposees = [.. depart.Ventilations.Select(Ventilation)];
            // L'affaire de départ de l'écran : celle de sa première ventilation (EcranEncaissements.tsx, affaireInitiale).
            affaireInitiale = proposees.FirstOrDefault()?.Affaire;
        }
        var saisie = new EncaissementSaisi(p.Payeur.Trim(), p.Mode.Trim(), p.Date is { } d ? Iso(d) : "", p.Banque?.Trim() ?? "", p.Titre?.Trim() ?? "",
            Centimes(p.Montant), p.Commentaire?.Trim() ?? "", affaireInitiale,
            [.. p.Ventilations.Select(v => new VentilationSaisie(v.Affaire, v.Client, Centimes(v.Montant)))]);
        var valeurs = new Dictionary<string, string>
        {
            [RoutesEncaissements.ChampPayeur] = saisie.Payeur,
            [RoutesEncaissements.ChampMode] = saisie.Mode,
            [RoutesEncaissements.ChampDate] = saisie.Date ?? "",
            [RoutesEncaissements.ChampBanque] = saisie.Banque,
            [RoutesEncaissements.ChampTitre] = saisie.NumTitre,
            [RoutesEncaissements.ChampMontant] = Decimal2(saisie.Montant),
            [RoutesEncaissements.ChampCommentaire] = saisie.Commentaire,
            [RoutesEncaissements.ChampAffaireInitiale] = saisie.AffaireInitiale?.ToString(CultureInfo.InvariantCulture) ?? "",
        };
        for (var i = 0; i < saisie.Ventilations.Length; i++)
        {
            var v = saisie.Ventilations[i];
            valeurs[RoutesEncaissements.ChampVentilation(i + 1)] = string.Create(CultureInfo.InvariantCulture, $"{v.IdAffaire}|{v.IdClient}|{Decimal2(v.Montant)}");
        }
        string Nom(VentilationJarvitel v)
            => proposees.FirstOrDefault(x => x.Affaire == v.Affaire && x.Client == v.Client) is { } x
                ? $"l'affaire {x.LibelleAffaire}, client {x.LibelleClient}" : $"l'affaire {v.Affaire}, client {v.Client}";
        var geste = new GesteEcran(TypeGeste.Creer, [], valeurs);
        return await VerifierAsync(new GestePrepare(Encaissements, serveur, greffe, RoutesEncaissements.Enregistrer, geste),
            $"Encaisser {Euros(p.Montant)} de {saisie.Payeur}",
            [$"{Euros(p.Montant)} de {saisie.Payeur}, mode {saisie.Mode}, " + (p.Date is { } jour ? $"le {Jour(jour)}" : "aujourd'hui")
             + (saisie.Banque.Length > 0 ? $", banque {saisie.Banque}" : "") + (saisie.NumTitre.Length > 0 ? $", titre {saisie.NumTitre}" : "") + ".",
             .. p.Ventilations.Select(v => $"Ventiler {Euros(v.Montant)} sur {Nom(v)}."),
             .. saisie.Commentaire.Length > 0 ? new[] { $"Commentaire : « {saisie.Commentaire} »." } : Array.Empty<string>()]);
    }

    private static VentilationProposeeJarvitel Ventilation(VentilationVue v)
        => new(v.IdAffaire, v.IdClient, v.Affaire, v.Client.Length > 0 ? $"{v.Abrege} — {v.Client}" : v.Abrege, Euro(v.Montant), Euro(v.SoldeAffaire),
               Euro(v.SoldeClient));

    // ============================================================================================================ Dépôts judiciaires

    [OutilJarvitel("depots-jud-lire", Description = "Dépôts judiciaires : les instances (nom, nature, ouverture, dernier événement, libre ou en "
        + "cours, à facturer) ; avec « role », les codes d'événement avec dépôt que cette instance accepte. Rien n'est écrit.")]
    public static async Task<DepotsJarvitel> LireDepots(ParametresLireDepots p)
    {
        var (serveur, greffe) = Lecture();
        var vue = await EcranDepotsJud.VueAsync(serveur, greffe);
        var lignes = vue.Lignes.Select(i => new InstanceDepotJarvitel(i.Numero, i.Denomination, i.Nature, i.Ouverture, i.DernierEvenement, i.Etat,
                                                                     i.AFacturer)).ToArray();
        VueCodesDepot? codes = string.IsNullOrWhiteSpace(p.Role) ? null : await EcranDepotsJud.CodesAsync(serveur, greffe, p.Role.Trim());
        return new DepotsJarvitel(Vue(Depots, Mode(vue.Mode), vue.Message, vue.Total, lignes, p.Max, "instance(s)", greffe, null),
                                  [.. (codes?.Codes ?? []).Select(c => new CodeDepotJarvitel(c.Code, c.Libelle))], codes?.Message);
    }

    [OutilJarvitel("depots-jud-deposer", Description = "Dépôts judiciaires : « Nouvel événement survenu » sur une instance, son dépôt numéroté et ses "
        + "éditions (et le certificat de dépôt si demandé), comme l'écran.", Ecriture = true, Executer = nameof(ExecuterAsync))]
    public static async Task<PlanEcriture> Deposer(ParametresDeposer p)
    {
        var (serveur, greffe) = Ecriture(Depots);
        var role = p.Role.Trim();
        var vue = await EcranDepotsJud.VueAsync(serveur, greffe);
        if (vue.Mode != "serveur") throw new InvalidOperationException($"{Depots} : {vue.Message}");
        var instance = vue.Lignes.FirstOrDefault(i => i.Numero == role)
                       ?? throw new ArgumentException($"L'instance {role} n'est pas dans la liste de l'écran : depots-jud-lire donne les rôles.");
        // La liste « Evénement survenu » de l'écran : seuls ces codes s'y choisissent.
        var codes = await EcranDepotsJud.CodesAsync(serveur, greffe, role);
        var code = codes.Codes.FirstOrDefault(c => c.Code.Equals(p.Code.Trim(), StringComparison.OrdinalIgnoreCase))
                   ?? throw new ArgumentException($"Le code « {p.Code} » n'est pas proposé pour l'instance {role} : "
                                                  + (codes.Codes.Length == 0 ? codes.Message ?? "aucun code." : string.Join(", ", codes.Codes.Select(c => c.Code)) + "."));
        var date = p.Date ?? DateOnly.FromDateTime(DateTime.Today);
        var geste = new GesteEcran(TypeGeste.Creer, [role], new Dictionary<string, string>
        {
            [GesteEcran.Cle(DepotEvenement.Section, DepotEvenement.Code)] = code.Code,
            [GesteEcran.Cle(DepotEvenement.Section, DepotEvenement.Date)] = Iso(date),
            [GesteEcran.Cle(DepotEvenement.Section, DepotEvenement.Certificat)] = OuiNon(p.Certificat),
        });
        return await VerifierAsync(new GestePrepare(Depots, serveur, greffe, RoutesDepotsJud.Deposer, geste),
            $"Événement survenu sur l'instance {role}",
            [$"Instance {role} — {instance.Denomination} ({instance.Nature}).",
             $"Événement {code.Code} « {code.Libelle} » du {Jour(date)}, avec son dépôt numéroté et ses éditions.",
             p.Certificat ? "Avec le certificat de dépôt." : "Sans le certificat de dépôt."]);
    }

    // ============================================================================================================ Audiences

    [OutilJarvitel("audiences-lire", Description = "Audiences : les audiences à venir (date, heure, type, chambre, section, affaires au rôle) et les "
        + "listes de la création (types, chambres, sections, classements, avec leurs codes). Rien n'est écrit.")]
    public static async Task<AudiencesJarvitel> LireAudiences(ParametresLire p)
    {
        var (serveur, greffe) = Lecture();
        var vue = await EcranAudiences.VueAsync(serveur, greffe);
        var lignes = vue.Lignes.Select(a => new AudienceJarvitel(a.Date, a.Heure, a.Type, a.Chambre, a.Section, a.Publique, a.Web, a.NbAffaires)).ToArray();
        return new AudiencesJarvitel(Vue(Audiences, Mode(vue.Mode), vue.Message, vue.Total, lignes, p.Max, "audience(s) à venir", greffe, null),
                                     [.. vue.Options.Select(o => new OptionListeJarvitel(o.Liste, o.Code, o.Libelle))]);
    }

    [OutilJarvitel("audiences-creer", Description = "Audiences : crée une audience (date, heure, type, chambre, section, classements admis), comme "
        + "« Créer l'audience » de l'écran.", Ecriture = true, Executer = nameof(ExecuterAsync))]
    public static async Task<PlanEcriture> CreerAudience(ParametresCreerAudience p)
    {
        var (serveur, greffe) = Ecriture(Audiences);
        var vue = await EcranAudiences.VueAsync(serveur, greffe);
        if (vue.Mode != "serveur") throw new InvalidOperationException($"{Audiences} : {vue.Message}");
        // Les listes de l'écran : chaque code doit y être.
        OptionAudienceVue Option(string liste, string code, string nom)
            => vue.Options.FirstOrDefault(o => o.Liste == liste && o.Code.Equals(code.Trim(), StringComparison.OrdinalIgnoreCase))
               ?? throw new ArgumentException($"{nom} « {code} » absent de la liste de l'écran : "
                                              + string.Join(", ", vue.Options.Where(o => o.Liste == liste).Select(o => $"{o.Code} ({o.Libelle})")) + ".");
        var type = Option(OptionAudience.Types, p.Type, "Type");
        var chambre = string.IsNullOrWhiteSpace(p.Chambre) ? null : Option(OptionAudience.Chambres, p.Chambre, "Chambre");
        var section = string.IsNullOrWhiteSpace(p.Section) ? null : Option(OptionAudience.Sections, p.Section, "Section");
        var classements = (p.Classements ?? []).Select(c => Option(OptionAudience.Classements, c, "Classement")).ToArray();
        var geste = new GesteEcran(TypeGeste.Creer, [], new Dictionary<string, string>
        {
            [RoutesCreationAudience.ChampDate] = Iso(p.Date),
            [RoutesCreationAudience.ChampHeure] = p.Heure.Trim(),
            [RoutesCreationAudience.ChampType] = type.Code,
            [RoutesCreationAudience.ChampChambre] = chambre?.Code ?? "",
            [RoutesCreationAudience.ChampSection] = section?.Code ?? "",
            [RoutesCreationAudience.ChampClassements] = string.Join(";", classements.Select(c => c.Code)),
            [RoutesCreationAudience.ChampPublique] = OuiNon(p.Publique),
            [RoutesCreationAudience.ChampNonDisponibleWeb] = OuiNon(p.NonDisponibleWeb),
        });
        return await VerifierAsync(new GestePrepare(Audiences, serveur, greffe, RoutesCreationAudience.Creer, geste),
            $"Créer l'audience du {Jour(p.Date)} à {p.Heure.Trim()}",
            [$"Audience « {type.Libelle} » le {Jour(p.Date)} à {p.Heure.Trim()}"
             + (chambre is null ? "" : $", chambre {chambre.Libelle}") + (section is null ? "" : $", section {section.Libelle}") + ".",
             classements.Length == 0 ? "Aucun type de classement admis." : "Classements admis : " + string.Join(", ", classements.Select(c => c.Libelle)) + ".",
             (p.Publique ? "Publique" : "Non publique") + (p.NonDisponibleWeb ? ", non disponible dans les choix d'audience web." : ", publiée sur le web.")]);
    }

    [OutilJarvitel("gestion-audiences-lire", Description = "Gestion des audiences : les audiences et cabinets supprimés (date, type, chambre, section, "
        + "juge, qui l'a supprimée et quand), à l'ouverture ou par la recherche de l'écran. Rien n'est écrit : l'écran n'écrit pas.")]
    public static async Task<VueEcranMainJarvitel<AudienceSupprimeeJarvitel>> LireGestionAudiences(ParametresGestionAudiences p)
    {
        var (serveur, greffe) = Lecture();
        var vue = p.Recherche is { } r
            ? await EcranGestionAudiences.RechercherAsync(serveur, greffe, r)
            : await EcranGestionAudiences.VueAsync(serveur, greffe);
        var lignes = vue.Lignes.Select(a => new AudienceSupprimeeJarvitel(a.Date, a.Heure, a.Type, a.Chambre, a.Section, a.Juge, a.Greffier,
                                                                         a.AuteurSuppression, a.DateSuppression)).ToArray();
        return Vue(GestionAudiences, Mode(vue.Mode), vue.Message, vue.Total, lignes, p.Max, "audience(s) supprimée(s)", greffe, null);
    }

    // ============================================================================================================ Rédaction d'une décision

    [OutilJarvitel("redaction-lire", Description = "Rédaction d'une décision : les décisions à rédiger (rôle, affaire, délibéré, type, sens, ressort, "
        + "dates, prononcé) et les listes de la fiche (champ, obligatoire, valeurs avec leur code). Rien n'est écrit.")]
    public static async Task<RedactionJarvitel> LireRedaction(ParametresLire p)
    {
        var (serveur, greffe) = Lecture();
        var vue = await EcranRedaction.DecisionsAsync(serveur, greffe);
        var listes = await EcranRedaction.ListesAsync(serveur, greffe);
        var lignes = vue.Decisions.Select(d => new DecisionRedactionJarvitel(d.Id, d.Numero, d.Affaire, d.Delibere, d.TypeDecision, d.SensGeneral, d.Ressort,
                                                                    d.Date, d.DatePrevue, d.Prononce, d.Documents)).ToArray();
        return new RedactionJarvitel(Vue(Redaction, Mode(vue.Mode), vue.Message, vue.Total, lignes, p.Max, "décision(s)", greffe, null),
            [.. listes.Listes.Select(l => new ListeJarvitel(l.Champ, l.Obligatoire, [.. l.Valeurs.Select(v => new OptionListeJarvitel(l.Champ, v.Valeur, v.Libelle))]))]);
    }

    [OutilJarvitel("redaction-valider", Description = "Rédaction d'une décision : valide une décision (ses listes, ses dates, ses cases), comme le "
        + "bouton Valider de l'écran ; un champ absent garde la valeur de la base.", Ecriture = true, Executer = nameof(ExecuterAsync))]
    public static async Task<PlanEcriture> ValiderDecision(ParametresValiderDecision p)
    {
        var (serveur, greffe) = Ecriture(Redaction);
        var vue = await EcranRedaction.DecisionsAsync(serveur, greffe);
        if (vue.Mode != "serveur") throw new InvalidOperationException($"{Redaction} : {vue.Message}");
        var d = vue.Decisions.FirstOrDefault(x => x.Id == p.Decision)
                ?? throw new ArgumentException($"La décision {p.Decision} n'est pas dans la liste de l'écran : redaction-lire donne les identifiants.");
        var listes = (await EcranRedaction.ListesAsync(serveur, greffe)).Listes.ToDictionary(l => l.Champ, StringComparer.OrdinalIgnoreCase);
        var lignes = new List<string> { $"Décision {d.Numero} — {d.Affaire} ({d.TypeDecision})." };
        var champs = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (champ, valeur) in p.Champs)
        {
            var libelle = valeur;
            if (listes.TryGetValue(champ.Trim(), out var liste))
            {
                // Une liste de l'écran : la valeur est un de ses codes.
                var v = liste.Valeurs.FirstOrDefault(x => x.Valeur.Equals(valeur.Trim(), StringComparison.OrdinalIgnoreCase))
                        ?? throw new ArgumentException($"« {valeur} » n'est pas une valeur de la liste « {liste.Champ} » : "
                                                       + string.Join(", ", liste.Valeurs.Select(x => $"{x.Valeur} ({x.Libelle})")) + ".");
                champs[liste.Champ] = v.Valeur;
                libelle = $"{v.Libelle} ({v.Valeur})";
                lignes.Add($"{liste.Champ} : {libelle}.");
                continue;
            }
            champs[champ.Trim()] = valeur.Trim();
            lignes.Add($"{champ.Trim()} : {valeur.Trim()}.");
        }
        if (champs.Count == 0) lignes.Add("Aucun champ changé : la décision est validée avec les valeurs de la base.");
        var geste = new GesteEcran(TypeGeste.Enregistrer, [d.Id.ToString(CultureInfo.InvariantCulture)],
                                   champs.ToDictionary(c => GesteEcran.Cle(ValidationDecision.Section, c.Key), c => c.Value));
        return await VerifierAsync(new GestePrepare(Redaction, serveur, greffe, ValidationDecision.Valider, geste),
            $"Valider la décision {d.Numero}", lignes);
    }

    // ============================================================================================================ la porte en deux temps

    /// <summary>Un geste préparé : où il part et ce qu'il porte, tel que le serveur l'a vérifié ; <see cref="Relire"/>, ce que l'écran relit
    /// après lui. Reste dans l'application (PlanEcriture.Donnees).</summary>
    private sealed record GestePrepare(string Ecran, ClientServeur Serveur, string Greffe, string Route, GesteEcran Geste,
                                       Func<GestePrepare, ResultatGeste, Task<string?>>? Relire = null);

    /// <summary>
    /// Le second contrôle de Préparer : le geste part avec « Vérifier » (GesteEcran.Verifier). Le serveur joue les contrôles de RIG v2 et
    /// s'arrête avant d'écrire (transaction annulée, aucun numéro consommé). Refusé : l'erreur de l'outil porte son motif, aucune carte. Passé :
    /// la carte, et le geste vérifié pour l'exécution.
    /// </summary>
    private static async Task<PlanEcriture> VerifierAsync(GestePrepare g, string resume, IEnumerable<string> lignes)
    {
        var r = await EcranGenere.EnvoyerGesteAsync(g.Serveur, g.Greffe, RoutesEcransMain.Pour(g.Route, g.Greffe), g.Geste with { Verifier = true });
        if (!r.ControlesPasses) throw new InvalidOperationException($"{g.Ecran} : {Motif(r)}");
        return new PlanEcriture(resume, [.. lignes, $"Contrôles de RIG v2 vérifiés par le serveur, sans rien écrire : {r.Message}"], g);
    }

    /// <summary>Exécuter, après le « Confirmer » de l'agent : le geste vérifié, tel quel, sans « Vérifier ». Un refus du serveur sort en erreur
    /// avec son motif (rien n'est écrit).</summary>
    private static async Task<object> ExecuterAsync(PlanEcriture plan)
    {
        var g = (GestePrepare)plan.Donnees!;
        var r = await EcranGenere.EnvoyerGesteAsync(g.Serveur, g.Greffe, RoutesEcransMain.Pour(g.Route, g.Greffe), g.Geste);
        if (!r.Fait) throw new InvalidOperationException($"{g.Ecran} : {Motif(r)}");
        var relu = g.Relire is null ? null : await g.Relire(g, r);
        return new GesteEcritJarvitel(g.Ecran, r.Message, r.Ids, r.Avertissement,
                                      [.. r.Editions.Select(e => $"{e.Document} — {e.Destinataire} ({e.File}, {e.Etat})")], relu);
    }

    /// <summary>Le motif d'un refus, avec les champs que l'écran mettrait en rouge.</summary>
    private static string Motif(ResultatGeste r)
        => r.SansEcrivain ? $"{r.Message} (rien n'est écrit)"
         : r.Erreurs.Length == 0 ? r.Message
         : r.Message + " — " + string.Join(" ; ", r.Erreurs.Select(e => $"{e.Champ} : {e.Message}"));

    // ============================================================================================================ le serveur, les vues

    /// <summary>Une lecture : le serveur de l'agent, ou aucun (la démonstration de l'écran, dite telle).</summary>
    private static (ClientServeur? Serveur, string? Greffe) Lecture() => (Serveur(), SessionAgent.CodeGreffe);

    /// <summary>Une écriture : il lui faut la base d'un greffe ; sans serveur, l'écran est en démonstration et rien ne s'écrit.</summary>
    private static (ClientServeur Serveur, string Greffe) Ecriture(string ecran)
        => (Serveur() ?? throw new InvalidOperationException(
                $"{ecran} : démonstration — RIG n'est branché sur la base d'aucun greffe (aucun serveur) : rien ne peut y être écrit."),
            SessionAgent.CodeGreffe is { Length: > 0 } g ? g
                : throw new InvalidOperationException($"{ecran} : aucun greffe n'est ouvert dans l'application de l'agent : rien ne peut être écrit."));

    private static string Agent() => SessionAgent.NomAgent ?? "l'agent";

    /// <summary>Le mode d'un pont, dit à Autowin : « demo » devient « demonstration », comme l'outil « contexte ».</summary>
    private static string Mode(string mode) => mode == LectureEcransMain.Demo ? Demonstration : mode;

    private static int Borne(int max) => Math.Clamp(max, 1, RoutesEcransMain.Plafond);

    /// <summary>La vue résumée : au plus <paramref name="max"/> lignes, et ce qu'elles sont en une phrase.</summary>
    private static VueEcranMainJarvitel<T> Vue<T>(string ecran, string mode, string? message, int total, T[] lignes, int max, string quoi, string? greffe,
                                         string? note)
    {
        var montrees = lignes.Take(Borne(max)).ToArray();
        var compte = Math.Max(total, lignes.Length);
        var resume = mode switch
        {
            Demonstration => $"{ecran} : démonstration (aucun serveur) — {lignes.Length} {quoi} d'exemple de l'écran, pas la base du greffe.",
            "serveur" => $"{ecran}, base du greffe {greffe} : {compte} {quoi}"
                         + (montrees.Length < compte ? $", les {montrees.Length} premières montrées" : "") + "."
                         + (message is { Length: > 0 } ? $" {message}" : ""),
            _ => $"{ecran} : rien n'est lu — {message}",
        };
        if (note is { Length: > 0 } && mode is "serveur" or Demonstration) resume += $" {note}";
        return new VueEcranMainJarvitel<T>(ecran, mode, message, compte, montrees, resume);
    }

    // ============================================================================================================ petites conversions

    private static string[] Ids(int[] ids) => [.. ids.Select(i => i.ToString(CultureInfo.InvariantCulture))];

    /// <summary>Une sélection : au moins un objet, sans doublon (on ne coche pas deux fois la même ligne).</summary>
    private static void Choisis(int[] ids, string quoi)
    {
        if (ids is not { Length: > 0 }) throw new ArgumentException($"Aucune {quoi} choisie.");
        if (ids.Distinct().Count() != ids.Length) throw new ArgumentException($"Une {quoi} est choisie deux fois.");
    }

    /// <summary>Les lignes choisies, prises dans la liste de l'écran ; une absente est refusée (l'écran ne coche que ce qu'il affiche).</summary>
    private static T[] Parmi<T>(int[] ids, T[] lignes, Func<T, int> id, string ou)
    {
        var absentes = ids.Where(i => lignes.All(l => id(l) != i)).ToArray();
        if (absentes.Length > 0) throw new ArgumentException($"Pas dans la liste {ou} : {string.Join(", ", absentes)}.");
        return [.. ids.Select(i => lignes.First(l => id(l) == i))];
    }

    private static string Chiffres(string texte) => new([.. texte.Where(char.IsDigit)]);

    private static string N(int n) => n.ToString(CultureInfo.InvariantCulture);

    private static string Iso(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string Jour(DateOnly d) => d.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    private static string OuiNon(bool oui) => oui ? "oui" : "non";

    private static string Euros(decimal montant) => montant.ToString("#,##0.00 €", Francais);

    /// <summary>Des centimes en euros.</summary>
    private static decimal Euro(long centimes) => centimes / 100m;

    /// <summary>Des euros en centimes, exacts (refus au-delà du centime : l'écran saisit au centime).</summary>
    private static long Centimes(decimal euros)
        => decimal.Round(euros, 2) == euros ? (long)(euros * 100m)
           : throw new ArgumentException($"Montant au-delà du centime : {euros.ToString(CultureInfo.InvariantCulture)}.");

    /// <summary>Un montant en centimes au format du serveur (« 120.50 »), comme EcranEncaissements.EnregistrerAsync.</summary>
    private static string Decimal2(long centimes) => (centimes / 100m).ToString("0.00", CultureInfo.InvariantCulture);
}
