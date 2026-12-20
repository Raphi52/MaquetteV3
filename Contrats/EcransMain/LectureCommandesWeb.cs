namespace RigV3.Contrats.EcransMain;

// « Commandes web » (PROC_COMMANDES_WEB, web/src/ecrans/EcranCommandesWeb.tsx), écran fait main lu dans la base du greffe
// (plan « RIG v3 100 % fonctionnel », lot 20, 27/11/2026 ; marche du lot 17). Le lecteur :
// Serveur/Socle/EcransMain/LectureCommandesWeb.cs.

/// <summary>Les adresses de la lecture : GET <see cref="Commandes"/>, les commandes web reçues, au plus le plafond, les plus anciennes
/// d'abord (<see cref="CommandesWebLues"/>) ; POST <see cref="Tableau"/>, CE QUE L'ÉCRAN MONTRE pour une <see cref="RechercheCommandesWeb"/> :
/// les lignes du tableau de sa tuile et les comptes de toute la base.</summary>
public static class RoutesCommandesWeb
{
    public const string Commandes = "/ecrans-main/{greffe}/commandes-web";
    public const string Tableau = "/ecrans-main/{greffe}/commandes-web/tableau";
    public const string Adresse = Commandes + "/destinataire";
    public const string Localites = Adresse + "/localites";
    public const string Voies = Adresse + "/voies";
    public const string Correction = Adresse + "/corriger";
    public const string Enveloppe = Commandes + "/enveloppe";
    public const string Envoyer = Enveloppe + "/envoyer";
    /// <summary>Les dossiers RCS et les non-inscrits les plus vraisemblables pour une commande que l'automate n'a pas rattachée : POST
    /// <see cref="RecherchePropositions"/>, rend <see cref="EntreprisesLues"/>, le plus vraisemblable d'abord.</summary>
    public const string Propositions = "/ecrans-main/{greffe}/commandes-web/propositions";
}

/// <summary>
/// Ce que la commande a reçu (SIREN, nom, n° de gestion), et le <paramref name="Texte"/> que l'agent tape dans le champ du dossier. Vide : les
/// dossiers qui ressemblent à la commande (Metier/VraisemblanceDossier.cs). Rempli : ceux qui portent tous ses mots -- nom, SIREN, n° de
/// gestion ou ville --, classés de la même façon.
/// </summary>
public sealed record RecherchePropositions(string Siren, string Nom, string Gestion, string Texte = "");

/// <summary>
/// Les tableaux de l'écran, que ses tuiles choisissent (TableauCommandes de Metier/TraitementCommandes.cs, du même nom) : une saisie au
/// guichet (origine MAN) dans <see cref="Manuelles"/> quel que soit son état ; une commande reçue en attente (T) dans <see cref="EnAttente"/>,
/// validée (V) dans <see cref="Validee"/>, toute autre -- à traiter, rejetée -- dans <see cref="ATraiter"/>.
/// </summary>
public static class TableauxCommandesWeb
{
    public const string ATraiter = "ATraiter", EnAttente = "EnAttente", Validee = "Validee", Manuelles = "Manuelles";
}

/// <summary>Un critère de la loupe (CritereLoupe de Metier/RechercheParElements.cs) : <c>Sorte</c> « Siren » (le SIREN égal à <c>Texte</c>),
/// « Exact » (les mots de <c>Texte</c>, sans casse ni accents, séparés par une espace : entiers, dans l'ordre, un seul caractère entre eux,
/// dans la dénomination, le n° de commande ou le n° de suivi) ou « Contient » (<c>Texte</c> contenu dans l'un des trois, et aussi dans le
/// SIREN quand <c>AussiSiren</c>).</summary>
public sealed record TermeCommandesWeb(string Sorte, string Texte, bool AussiSiren = false);

/// <summary>
/// Ce que l'écran demande (POST <see cref="RoutesCommandesWeb.Tableau"/>) : le tableau de sa tuile (<see cref="TableauxCommandesWeb"/>) ;
/// <paramref name="Famille"/>, l'étiquette posée (code CMDWB_FAMILLE) ; les critères de la recherche -- période de commande, SIREN et n° de
/// commande contenus, validées en attente d'envoi -- et les <paramref name="Termes"/> de la loupe, tous exigés ; <paramref name="Ouverte"/> :
/// la commande dont le détail est ouvert, rendue même hors du tableau, avec la réponse « le filtre la garde-t-il ? ».
/// </summary>
public sealed record RechercheCommandesWeb(string Tableau, int? Famille = null, DateTime? Du = null, DateTime? Au = null, string Siren = "",
                                           string Reference = "", TermeCommandesWeb[]? Termes = null, bool EnAttenteEnvoi = false,
                                           int? Ouverte = null);

/// <summary>
/// Un compte de la base, pour les tuiles, les étiquettes et les statistiques : <paramref name="Nombre"/> commandes du tableau
/// <paramref name="Tableau"/>, de la famille <paramref name="Famille"/> (code) et de l'état <paramref name="Etat"/> (lettre), dont le dernier
/// passage de l'automate est réussi (<paramref name="Reussi"/> vrai), raté (faux, avec sa <paramref name="Raison"/> et ses
/// <paramref name="Candidats"/> : 0, 1, ou 2 pour « plusieurs ») ou absent (nul) ; <paramref name="AutreGreffe"/> : adressées à un autre
/// greffe (<see cref="CommandeWebLue.AutreGreffe"/>).
/// </summary>
public sealed record CompteCommandesWebLu(string Tableau, int Famille, string Etat, bool? Reussi, string Raison, int Candidats, int Nombre,
                                          bool AutreGreffe = false);

/// <summary>
/// Une commande web (table COMMANDE_WEB) : identifiant, référence et numéro de suivi, date, famille (code de
/// FamilleCommandeWeb de NéoRIG), type de produit, origine (SL, IG, MAN), SIREN, dénomination, requérant, état (A, T, V, R,
/// S), motif et date de traitement ; la demande de la commande (CMDWB_ID_DMND) : son numéro et le numéro de gestion du dossier
/// qu'elle porte (DMND_NUM_INDICATIF, posé par « Valider », lot 7 du plan « RIG v3 complet »), vides sans demande.
/// LU DANS LE FLUX XML de la commande (CMDWB_FLUX, lot 19 du plan « RIG v3 complet ») : les types d'inscription commandés
/// (<paramref name="Types"/>), l'adresse de livraison (<paramref name="Livraison"/>, ses lignes non vides puis « code postal
/// ville »), la référence client, le numéro de gestion et d'affaire ; <paramref name="FluxIllisible"/> : un flux présent mais
/// mal formé (ce qui en vient manque, et l'écran le dit). <paramref name="Editions"/> : les éditions posées dans la file des
/// éditions (DEMANDE_EDITION) pour la demande d'une commande VALIDÉE, vide sinon. <paramref name="ValideePar"/> : l'agent que la demande
/// de la commande nomme (DMND_NOM_UTILISATEUR ; « Automate des commandes web » pour une validation de l'automate), vide sans demande.
/// <paramref name="NomDossier"/> : le nom du dossier que la validation a retenu (DMND_ID_DSRCS de la demande), vide sans demande -- le
/// débiteur d'une commande validée reçue sans dénomination (un certificat de non-faillite commandé par son seul SIREN) ;
/// <paramref name="DossierNonInscrit"/> : la validation a retenu un non-inscrit, <paramref name="DossierDemande"/> est son numéro.
/// <paramref name="AutreGreffe"/> : le greffe à qui la commande est ADRESSÉE (codeGreffe du flux) quand ce n'est pas celui-ci --
/// « Toulon (8305) » ; vide quand elle relève de ce greffe, ou quand le flux ou le référentiel ne permet pas de l'affirmer.
/// <paramref name="AdresseEntreprise"/> : l'adresse de l'ENTREPRISE visée, lue dans le flux (adresseRequisition), jamais la livraison --
/// celle que « Créer le non-inscrit » écrit et que sa confirmation montre (RoutesTraitementCommandesWeb.CreerNonInscrit) ; null quand le
/// flux n'en porte pas (la création est alors refusée).
/// </summary>
public sealed record CommandeWebLue(int Id, string Reference, string NumeroSuivi, DateTime? DateCommande, int Famille, string TypeProduit,
                                    string Origine, string Siren, string Denomination, string Requerant, string Etat, string Motif,
                                    DateTime? DateTraitement, string NumeroDemande = "", string DossierDemande = "",
                                    TypeInscriptionLu[]? Types = null, string[]? Livraison = null, string ReferenceClient = "",
                                    string NumeroGestion = "", string NumeroAffaire = "", bool FluxIllisible = false,
                                    EditionCommandeLue[]? Editions = null, string Email = "", string ValideePar = "",
                                    string NomDossier = "", bool DossierNonInscrit = false, string AutreGreffe = "",
                                    AdresseEntreprise? AdresseEntreprise = null, string? ProduitDuFlux = null, bool EnAttenteEnvoi = false);

/// <summary>
/// L'adresse de l'entreprise visée par une commande, telle que son flux la porte (adresseRequisition : adresse, codePostal,
/// bureauDistributeur) : AdresseEntreprise.cs de NéoRIG (src\RIG.Domain\Rcs\CommandesWeb\CreationNonInscrit\AdresseEntreprise.cs:1-19), lue
/// là où NéoRIG la lit (CommandeWebRepository.cs:284 et :315-317, DetailCommandeWebNode.cs:363-366). JAMAIS l'adresse de livraison du
/// requérant (CMDWB_ID_ADRBS, coordonneesLivraison) : une correction de la livraison ne déplace pas le non-inscrit. Les trois parties
/// peuvent manquer ; <see cref="EstVide"/> dit qu'il n'y a rien à écrire.
/// </summary>
public sealed record AdresseEntreprise(string? Voie, string? CodePostal, string? Ville)
{
    /// <summary>Vrai quand aucune des trois parties n'est renseignée.</summary>
    public bool EstVide => string.IsNullOrWhiteSpace(Voie) && string.IsNullOrWhiteSpace(CodePostal) && string.IsNullOrWhiteSpace(Ville);

    /// <summary>L'adresse en une ligne (voie, code postal, ville), telle que la confirmation la montre.</summary>
    public string EnUneLigne =>
        string.Join(" ", new[] { Voie, CodePostal, Ville }.Where(m => !string.IsNullOrWhiteSpace(m)).Select(m => m!.Trim()));
}

/// <summary>
/// Un type d'inscription commandé : le code reçu dans le flux (typePrivilege, « 01 »), les codes RIG qu'il couvre
/// (TYPE_INSCRIPTION.R_TYPEINSCRI_VALEUR dont R_TYPEINSCRI_PARIS est ce code, « N » ; « 10 » couvre Y et Z) et ce que l'écran
/// affiche (leurs R_TYPEINSCRI_LIBELLE_ECRAN). Un code sans équivalent garde <c>CodesRig</c> vide et son code pour libellé.
/// </summary>
public sealed record TypeInscriptionLu(string Code, string[] CodesRig, string Libelle);

/// <summary>Une édition de la file (DEMANDE_EDITION) : son libellé, sa maquette, son papier, ses exemplaires et sa phase (C : créée,
/// en attente du service d'édition de RIG v2) ; son imprimante, le modèle et l'adresse de son mail (DMNED_EMAIL_TYPE,
/// DMNED_ADRESSE_MAIL_DESTINATAIRE) et ses lignes DEMANDE_EDITION_EMAIL (lot 2 du plan « Commandes web : parité complète ») ; pour l'état
/// d'endettement (source CMD_ETAT_END), la valeur de sa pseudo-variable « AUTRES INSCRIPTIONS » (PSEUDO_VARIABLE), vide sinon.</summary>
public sealed record EditionCommandeLue(string Document, string Maquette, string Papier, int Exemplaires, string Phase,
                                        string Imprimante = "", string ModeleMail = "", string AdresseMail = "", int Mails = 0,
                                        string AutresInscriptions = "");

/// <summary>
/// Les commandes lues (au plus le plafond) et leur total ; <paramref name="Passages"/> : le DERNIER passage de l'automate (soc.Journal,
/// Serveur/Socle/EcransMain/AutomateCommandesWeb.cs) sur chacune des commandes rendues qui en a un -- la raison de ses ratées, ses réussies
/// (plan « Commandes web : automate de traitement + écrans réussies / ratées / manuelles », lot 2).
/// Pour l'ÉCRAN (<see cref="RoutesCommandesWeb.Tableau"/>, lot 4 du même plan) : <paramref name="Lignes"/> est le tableau demandé, dans son
/// ordre, et <paramref name="Total"/> SON nombre de commandes aux critères ; <paramref name="Comptes"/>, les comptes de TOUTE la base aux
/// critères sauf le tableau et la famille (tuiles, étiquettes, statistiques) ; <paramref name="Enveloppes"/>, les autres commandes de même
/// référence que les lignes, et la commande ouverte hors des lignes ; <paramref name="OuverteRetenue"/> : le filtre garde la commande ouverte.
/// </summary>
public sealed record CommandesWebLues(CommandeWebLue[] Lignes, int Total, PassageAutomateLu[]? Passages = null,
                                      CompteCommandesWebLu[]? Comptes = null, CommandeWebLue[]? Enveloppes = null, bool? OuverteRetenue = null);

/// <summary>Un passage de l'automate sur une commande : quand (UTC), réussi (validée par lui) ou raté, la raison mot pour mot (ce qui
/// manque à l'escalier, ou le refus de Valider), et combien de dossiers son rapprochement direct a trouvés (0 : aucun, 1 : retenu,
/// 2 et plus : plusieurs possibles).</summary>
public sealed record PassageAutomateLu(int Commande, DateTime InstantUtc, bool Reussi, string Raison, int Candidats);

/// <summary>L'automate des commandes web sur un greffe (RoutesTraitementCommandesWeb.Automate et LancerAutomate) : une passe EN COURS et
/// depuis quand (UTC) ; la dernière passe FINIE depuis le démarrage du serveur, quand, son bilan, et <paramref name="Avertissement"/>
/// quand une commande n'a pas pu être traitée ou que la passe s'est arrêtée sur une panne ; <paramref name="Lancee"/> (réponse de
/// « Lancer l'automate ») : cet appel a lancé la passe -- faux quand elle était déjà en cours.</summary>
public sealed record EtatAutomateLu(bool EnCours, DateTime? DebutUtc, DateTime? FinUtc, string? Bilan, bool Avertissement, bool Lancee = false);
