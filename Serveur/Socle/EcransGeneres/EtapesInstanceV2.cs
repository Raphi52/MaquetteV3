using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// LES SOUS-LISTES D'UNE INSTANCE que PROC_MJUD et PROC_XAFF saisissent par les memes etapes de RIG v2 (Rig_Etape_Instance\INSTANCE\Saisie,
/// chargees par PROC_MJUD.SetPhase, PROC_MJUD.cs:156-290, et PROC_XAFF.SetPhase, PROC_XAFF.cs:69-162), sauvees par Instance.Sauve
/// (Outils\DLL\RigMetier\JUDICIAIRE\Instance.cs:3895-4135) dans la transaction de la sauvegarde. Lot 42 du plan-0b5d53ce (09/12/2026) : le
/// « MJUD complet » que les lots 16 et 30 renvoyaient (ecrit pour EcrivainInstanceJudiciaire et EcrivainNouvelleInstance).
///
/// Un ecran genere ne saisit pas une sous-liste ligne par ligne (web/src/ecrans/formes/commun.tsx) : chaque section montre la liste, puis
/// les champs d'UN element -- n° vide pour en ajouter un, son n° (son rang dans la liste) pour le modifier ou, case cochee, le supprimer --,
/// comme la note et la reponse du defendeur du lot 16. Plusieurs sections peuvent etre saisies dans le meme geste.
///
/// 1. LES PARTIES (ETP_DEMANDEUR, ETP_DEFENDEUR, ETP_INTERVENANT ; OPE_PARTIE) :
///    - champs (OPE_PARTIE.cs:370-399, titres et obligatoires d'OPE_PARTIE.Designer.cs) : Civilité (:265, obligatoire, table CIVILITE),
///      Désignation (:185, obligatoire), N° de Siren (:167), Représentation (:389, obligatoire, MODE_PRESENTATION utilisable en saisie),
///      Qualifiant partie (:410, obligatoire, QUALIF_PARTIE utilisable en saisie, filtre sur la liste : FiltreQualifiantPartie, :270-277 ;
///      une partie neuve recoit celui de sa liste, Partie.CreatePartie, Partie.cs:428-446), Date acte (:369), Références (:195), Courriel
///      (:287), Téléphone/SMS (:295) ;
///    - une partie neuve : Partie.CreatePartie (PRT_EDITION_JUGEMENT, PRT_MANDATAIRE_EDITION_JUGEMENT et _PLAI_ a « D », :439-444), numero
///      d'ordre = rang dans sa liste (ETP_PARTIE.cs:205-214), puis Partie.Sauve (Partie.cs:1413-1428 : mode de presentation « A » si vide,
///      numero source GUID, PRT_NOM = PRT_DESIGNATION) ; une partie supprimee (DoDelete) est effacee et sa liste renumerotee 1, 2, 3...
///      (ETP_PARTIE.cs:205-214) ;
///    - XAFF n'ajoute pas de partie : « Il est impossible d'ajouter une partie en XAFF ou XAFFPR. Veuillez aller en MJUD ou MJUDPR. »
///      (OPE_PARTIE.CanDuplicate, OPE_PARTIE.cs:460-466) ; pas d'intervenant sur une IP (PROC_MJUD.cs:273-275, PROC_XAFF.cs:97-103) ;
///      demandeur et defendeur sont des etapes obligatoires (PROC_MJUD.Designer.cs:208, :219) : la derniere partie de ces listes ne se
///      supprime pas ;
///    - les autres zones d'OPE_PARTIE (DoInitZoneSaisie, OPE_PARTIE.cs:369-399 ; 2e passe du lot 42, 10/12/2026) : « Partie répertoriée »
///      (un repertorie actif par son abrege : ses zones remplacent celles de la partie, RemplirEtapeParRepertorie :1784-1812, puis l'agent
///      corrige), « Répertorier sous l'abrégé » et « avec son avocat » (Repertorie.CreateRepertorie, Repertorie.cs:121-148 ; un abrege deja
///      pris est refuse, :2158-2163), « Délivrance acte de saisine » (DELIVRANCE), l'adresse (voie, code postal et ville ensemble ->
///      rcs.Adresse, PRT_ID_ADRBS), la naissance (_VerifierNaissance :2131-2156 : commune inconnue en France, arrondissement de Paris, Lyon et
///      Marseille ; DoSauve :2296-2309 : rien pour une personne morale, ni departement ni arrondissement ne a l'etranger), l'aide
///      juridictionnelle totale ou partielle et son numero (:1698-1730), les assistants (obligatoires quand le mode en prend, vides sinon :
///      Designer :401, :2271-2273), les avocats postulant et plaidant (« Mandataire répertorié » d'OPE_MANDATAIRE.designer.cs:211 ; le
///      plaidant avec son postulant, OPE_POSTULANT.DoSauve :91-96 ; un mode sans representant les vide, OPE_PARTIE.DoSauve :2292-2296) et
///      leurs references, la copie de la decision ; une partie existante n'ecrit que ses zones changees ;
///    - apres les parties, Instance.Sauve refait le nom courant (MAJNomInstance -> RefreshNomInstance, Instance.cs:848-928 : le 1er demandeur
///      ou le 1er defendeur change et le nom courant etait celui des anciennes parties) et, pour une assignation dont la date de l'acte ou
///      la delivrance manque, pose la plus ancienne date d'acte des defendeurs et sa delivrance (Instance.cs:3955-3968, GetDateActeAssignation
///      :3878-3901).
/// 2. LES APPELS D'AFFAIRE (ETP_PROCHAIN_APP_AFFAIRE, OPE_APP_AFFAIRE_AUDIENCE) : un prochain appel a une audience EXISTANTE (« Vous devez
///    renseigner une audience ou supprimer l'étape », OPE_APP_AFFAIRE_AUDIENCE.cs:643) -- Date (:141), Chambre (:117), Heure (:128) et Type
///    de classement (:169), obligatoires ; l'heure departage deux audiences du jour. Ecrit comme AppelAffaire.CreateAppelAffaire
///    (EcrivainRetourAudience.InsererAppelAsync : etat de retour « A », composition de l'audience si elle n'en a qu'une, numero d'ordre
///    suivant) ; un appel futur sans resultat ni decision se supprime. Puis Instance.Sauve : la premiere audience de l'instance =
///    l'audience de son premier appel (Instance.cs:3937-3942) et les appels renumerotes par date (Instance.cs:4024-4049). Pas d'appel sur une
///    IP ni une DD (PROC_MJUD.cs:278-282). L'heure d'appel (« H. appel », Designer :190) et le commentaire pour l'audience (:150) se posent
///    sur l'appel neuf et se modifient sur un prochain appel, avec son type de classement (Link, OPE_APP_AFFAIRE_AUDIENCE.cs:147-149) ; un
///    appel passe reste en lecture (:152-158) et l'audience d'un appel ne change pas (supprimer puis ajouter). Le n° d'appel n'est pas
///    saisi : la preparation de l'audience le pose (AudienceCabinet.cs:1626).
/// 3. LA DECISION JUDICIAIRE (ETP_PREP_DECISION, OPE_PREP_DECISION) : Type de décision (:225, obligatoire ; la liste du code affaire,
///    CODE_AFFAIRE.GetLstCodesTypesDecisionsPossible, TableRef\CODE_AFFAIRE.cs:159-185), Date prévue (:129), Sens général (:216, table
///    SENS_GENERAL) ; une decision neuve recoit du type ce que CboTypeDecision_ChangementValeur pose (OPE_PREP_DECISION.cs:807-883 :
///    decision publique, debat public, piece numerisee et GED, ressort, avant dire droit, contradictoire, execution provisoire « 0 » ; la
///    mesure liee, :886-895 ; sens general ACCTT / REJTT pour une IP ou une RP, :817-841), le constructeur de DecisionJudiciaire
///    (EcrivainMiseAuPointChambres.CreerDecisionAsync) et un numero source (:521-526) ; son EDITION (DoGenererLesDemandesEditions, :468-495 :
///    une decision neuve ; DecisionJudiciaire.CreateDemandeEdition : EcrivainMiseAuPointChambres.EditionDecisionAsync) rattachee a la demande.
///    Une IP n'a qu'une decision (MetierCardinaliteMaximum = Minimum, PROC_MJUD.cs:274). Refus de RIG v2 repris : changer le type d'une
///    decision redigee (etat >= 3) vers un autre type de numero de minute (:713-722) ; supprimer une decision qui porte une mesure enregistree
///    (:728-735) ; la date prevue d'une decision numerotee ne se modifie pas (MAJVisibiltyDates, :1010-1012). Le juge et le greffier
///    (abreges actifs ; une decision neuve d'un type sans redaction recoit le juge principal de l'instance, :1245-1251 ; poses :452-464),
///    « Relancer les éditions » d'une decision existante dont le type a une edition (:289-291, :468-495) et une VOIE DE RECOURS ajoutee
///    a une decision existante (RecoursAsync, son en-tete : OPE_VOIE_RECOURS, controles CNG du type, evenement de creation du type).
/// 4. LE CHEF DE DEMANDE (ETP_CHEF_DEMANDE, OPE_CHEF_DEMANDE.cs:94-109) : Code chef (obligatoire, OPE_CHEF_DEMANDE.Designer.cs:171 ; la liste du
///    code affaire, CODE_AFFAIRE.GetLstCodesChefsPossibles, :202-218), Somme, Somme 1, Date 1, Date 2, Type d'intérêts, Taux d'intérêts,
///    Texte libre, Demande. Le texte vide est le modele du code chef, ses balises remplacees (ChefDemande.GetTexteDemandeInitial,
///    ChefDemande.cs:373-387, pose par Sauve, :394) ; un texte qui garde une balise est refuse (EstValide, :98-111 ; OPE_CHEF_DEMANDE.cs:163) ;
///    OPRAG et PROAG : la date de report (Date 2) a moins d'un mois dans le passe et plus de six mois apres la cloture (Date 1)
///    (OPE_CHEF_DEMANDE.cs:176-193 ; avertissement seulement si une decision de l'instance est datee).
/// 5. LE CALENDRIER DE PROCEDURE (ETP_CALENDRIER_PROCEDURE ; OPE_CALENDRIER.CreerCalendrier, OPE_CALENDRIER.cs:142-215) : Calendrier et Point
///    de départ ; ses etapes (LISTE_CODE_ETAPE_CALENDRIER, numero et code), chacune datee de la precedente + 7 x delai (OPE_ETAPE_CALENDRIER.
///    cs:119-133) ; la premiere etape a chambre et type de classement recoit l'appel de la premiere audience admise dans ses jours de
///    recherche (AudienceCabinet.GetAudienceCabinetByEtapeCalendrier, AudienceCabinet.cs:946-963 ; :136-164 : l'appel futur existant est
///    remplace, sinon un appel s'ajoute ; sans audience, RIG v2 previent et cree le calendrier sans appel) ; INSTN_NUM_ETAPE_CAL = 1 ;
///    l'evenement survenu de creation du calendrier (CodeEvenementProcedureCreation) au point de depart (:190-202), avec son futur lie
///    et ses editions. « Supprimer le calendrier » efface ses etapes et ses zones (:249-300 ; Instance.Sauve, :3982-3989).
/// 6. LES EVENEMENTS (ETP_EVENEMENT_INSTANCE_SURVENU et _FUTUR ; OPE_EVENEMENT : Code évènement de procédure obligatoire, Designer :360 ; Date
///    :169 ; Pour le :267, Au plus tôt le :278, Au plus tard le :289) : un survenu date (EvenementsProcedureV2.SurvenuAsync, avec le futur lie
///    que son code porte), un futur a ses dates, un futur passe en survenu (EvenementsProcedureV2.PasserEnSurvenuAsync), la date d'un
///    evenement modifiee, un evenement supprime ; les EDITIONS de chaque survenu ecrit (EditionsEvenement.CreerAsync, lot 20) rattachees a la
///    demande du geste ; l'auteur (EVNPR_AUTEUR) et le texte (EVNPR_TEXTE) saisis (OPE_EVENEMENT.cs:245, :250).
/// PROC_XAFF (Cible.Xaff) : RIG v2 n'y charge le prochain appel, la decision, le chef de demande d'une RP et le calendrier que s'ils existent
/// (PROC_XAFF.SetPhase, MetierNature = Entree sinon : PROC_XAFF.cs:75-131) -- le premier ne s'y cree pas (XaffSansEtape) ; ni partie neuve.
/// Chaque refus nomme son champ (IssueGeste.Champ) ; rien n'est ecrit avant que toutes les sections saisies soient controlees.
/// COMPARE A RIG_DEV (copie de dev, 09/12/2026, dernieres lignes ecrites par RIG v2) : PARTIE 1057574-1057578 -- editions « D », « D », « D »,
/// numero source de 36 caracteres, PRT_NOM = la designation, mode « A », copie de decision 1 ; APPEL_AFFAIRE 441331 -- etat de preparation
/// « 0 », etat de retour « A » ; DECISION_JUDICIAIRE 450498-450500 -- categorie « I », ressort, avant dire droit, contradictoire et execution
/// provisoire « 0 », sens general REJTT (type refuse), piece numerisee du type, numero source de 36 caracteres. Ce fichier ecrit les memes.
/// </summary>
// fix-ok: fichier neuf (lot 42 du plan-0b5d53ce, 09/12/2026), pas un correctif a l'aveugle -- cause mesuree : EcrivainInstanceJudiciaire.cs:52-67
// et EcrivainNouvelleInstance.cs:51-67 nommaient ces six etapes NON REPRIS ; les deux ecrans les partagent, d'ou un seul fichier.
internal static partial class EtapesInstanceV2
{
    // ------------------------------------------------------------------ SECTIONS ET CHAMPS (au mot pres des descripteurs)

    internal const string SectionParties = "Parties", SectionAppels = "Appels d'affaire", SectionDecision = "Décision judiciaire",
                          SectionChef = "Chef de demande", SectionCalendrier = "Calendrier de procédure", SectionEvenements = "Événements";

    internal const string ChampListePartie = "Partie", ChampNumPartie = "N° de la partie", ChampQualifiant = "Qualifiant partie",
                          ChampCivilite = "Civilité", ChampDesignation = "Désignation", ChampSiren = "N° de Siren", ChampRepresentation = "Représentation",
                          ChampDateActePartie = "Date acte", ChampReferences = "Références", ChampCourriel = "Courriel", ChampTelephone = "Téléphone/SMS",
                          ChampSupprimerPartie = "Supprimer la partie";
    // Les autres zones d'OPE_PARTIE (titres d'OPE_PARTIE.Designer.cs et d'OPE_MANDATAIRE.designer.cs).
    internal const string ChampRepertoriee = "Partie répertoriée", ChampRepertorier = "Répertorier sous l'abrégé",
                          ChampRepertorierAvocat = "Répertorier avec son avocat", ChampAdresse = "Adresse", ChampCodePostal = "Code postal",
                          ChampVille = "Ville", ChampDelivrancePartie = "Délivrance acte de saisine", ChampCopieDecision = "Copie décision",
                          ChampDateNaissance = "Date de naissance", ChampLieuNaissance = "Lieu de naissance",
                          ChampDepartementNaissance = "Département de naissance", ChampArrondissement = "Arrondissement de naissance",
                          ChampPaysNaissance = "Pays de naissance", ChampAide = "Aide juridictionnelle", ChampNumeroAj = "Numéro AJ",
                          ChampAssistants = "Assistants sans pouvoir représenter", ChampPostulant = "Avocat postulant", ChampPlaidant = "Avocat plaidant",
                          ChampReferencesAvocat = "Références de l'avocat", ChampGreffePartie = "Greffe d'immatriculation";
    internal const string AideAucune = "Aucune", AideTotale = "Totale", AidePartielle = "Partielle";
    internal const string Demandeur = "Demandeur", Defendeur = "Défendeur", Intervenant = "Intervenant";

    internal const string ChampNumAppel = "N° de l'appel", ChampDateAudience = "Date d'audience", ChampChambre = "Chambre", ChampHeure = "Heure",
                          ChampTypeClassement = "Type de classement", ChampHeureAppel = "Heure d'appel",
                          ChampCommentaireAudience = "Commentaire pour l'audience", ChampSupprimerAppel = "Supprimer l'appel";

    internal const string ChampNumDecision = "N° de la décision", ChampTypeDecision = "Type de décision", ChampDatePrevue = "Date prévue",
                          ChampSensGeneral = "Sens général", ChampJuge = "Juge", ChampGreffier = "Greffier",
                          ChampRelancerEditions = "Relancer les éditions", ChampSupprimerDecision = "Supprimer la décision",
                          ChampRessort = "Ressort", ChampEditionDecision = "Édition de la décision";

    /// <summary>L'edition d'une decision neuve (la case « Éditer le code barre », ULTChBEditCodeBarre, OPE_PREP_DECISION.cs:475-490, et le tableau des editions) : l'ordonnance du type, le seul
    /// code-barre de numerisation quand l'ordonnance est fournie signee, ou aucune. Vide : l'ordonnance si le type en a une, sinon le code-barre s'il porte une piece numerisee (:860).
    /// RIG_DEV depuis 2025 : 1 492 des 1 492 decisions prises dans MPC sortent le code-barre, 181 d'entre elles sur un type qui a une ordonnance (OJC.ACC, JCTRESACC). Lot 38, plan-9ec7f16d.</summary>
    internal const string EditionOrdonnance = "Ordonnance", EditionCodeBarre = "Code barre", EditionAucune = "Aucune";
    /// <summary>La piece scannee d'une decision neuve (OPE_SCAN, « Import. » : le n° d'un document oceriser, lot 60 du plan-0b5d53ce).</summary>
    internal const string ChampPieceDecision = "Pièce numérisée";
    // La voie de recours d'une decision (OPE_VOIE_RECOURS, titres d'OPE_VOIE_RECOURS.Designer.cs:89-187).
    internal const string ChampTypeRecours = "Type de recours", ChampJuridictionExterieure = "Juridiction extérieure",
                          ChampQualifJuridiction = "Qualifiant juridiction", ChampCodeActeRecours = "Code de l'acte du recours",
                          ChampDateActeRecours = "Date de l'acte du recours", ChampAuteurActe = "Auteur de l'acte", ChampTexteActe = "Texte sur l'acte",
                          ChampReceptionRecours = "Réception du recours", ChampEnvoiRecours = "Envoi du recours",
                          ChampDateDecisionRecours = "Décision du recours", ChampSensRecours = "Sens général du recours",
                          ChampTexteRecours = "Texte sur le recours";

    internal const string ChampNumChef = "N° du chef de demande", ChampCodeChef = "Code chef", ChampSomme = "Somme", ChampSomme1 = "Somme 1",
                          ChampDate1 = "Date 1", ChampDate2 = "Date 2", ChampTypeInterets = "Type d'intérêts", ChampTauxInterets = "Taux d'intérêts",
                          ChampTexteLibre = "Texte libre", ChampTexteDemande = "Demande", ChampSupprimerChef = "Supprimer le chef de demande";

    internal const string ChampCalendrier = "Calendrier", ChampPointDepart = "Point de départ", ChampSupprimerCalendrier = "Supprimer le calendrier";

    internal const string ChampNumEvenement = "N° de l'événement", ChampCodeEvenement = "Code évènement de procédure", ChampDateEvenement = "Date",
                          ChampPourLe = "Pour le", ChampAuPlusTot = "Au plus tôt le", ChampAuPlusTard = "Au plus tard le",
                          ChampAuteurEvenement = "Auteur", ChampTexteEvenement = "Texte", ChampSupprimerEvenement = "Supprimer l'événement", ChampAutresEvenements = "Autres événements survenus";

    /// <summary>Les evenements de la procedure ajoutes depuis l'instance, et les textes que l'agent leur donne (AutresEvenementsPcV2) ; PROC_XAFF, qui ne s'ouvre pas depuis une procedure, ne les a pas.</summary>
    internal static readonly string[] TextesProcedure = [AutresEvenementsPcV2.ChampDeLInstance, MentionsOfficeV2.ChampTexte, DepotsPcV2.ChampJournal, DepotsPcV2.ChampTexteJal];

    /// <summary>Le depot, la piece et les editions d'un evenement que le geste rend survenu (DepotsInstanceV2, lot 38 du plan-9ec7f16d).</summary>
    private static readonly string[] SuitesEvenement = [DepotsInstanceV2.ChampDestinatairesEditions, DepotsPcV2.ChampCategorie, DepotsPcV2.ChampSansCertificat, DepotsInstanceV2.ChampDestinatairesCertificat, DepotsInstanceV2.ChampPiece,
                                                        DepotsInstanceV2.ChampDestinatairesPiece];

    /// <summary>Les champs saisissables de chaque section, dans l'ordre de la fiche.</summary>
    internal static readonly IReadOnlyDictionary<string, string[]> Saisissables = new Dictionary<string, string[]>(StringComparer.Ordinal)
    {
        [SectionParties] = [ChampListePartie, ChampNumPartie, ChampRepertoriee, ChampQualifiant, ChampCivilite, ChampDesignation, ChampSiren,
                            ChampRepresentation, ChampDateActePartie, ChampDelivrancePartie, ChampReferences, ChampCourriel, ChampTelephone,
                            ChampAdresse, ChampCodePostal, ChampVille, ChampDateNaissance, ChampLieuNaissance, ChampDepartementNaissance,
                            ChampArrondissement, ChampPaysNaissance, ChampAide, ChampNumeroAj, ChampAssistants, ChampPostulant, ChampPlaidant,
                            ChampReferencesAvocat, ChampGreffePartie, ChampCopieDecision, ChampRepertorier, ChampRepertorierAvocat, ChampSupprimerPartie],
        [SectionAppels] = [ChampNumAppel, ChampDateAudience, ChampChambre, ChampHeure, ChampTypeClassement, ChampHeureAppel, ChampCommentaireAudience,
                           ChampSupprimerAppel],
        [SectionDecision] = [ChampNumDecision, ChampTypeDecision, ChampDatePrevue, ChampSensGeneral, ChampJuge, ChampGreffier, ChampRessort, ChampRelancerEditions, ChampEditionDecision, ChampPieceDecision,
                             ChampTypeRecours, ChampJuridictionExterieure, ChampQualifJuridiction, ChampCodeActeRecours, ChampDateActeRecours,
                             ChampAuteurActe, ChampTexteActe, ChampReceptionRecours, ChampEnvoiRecours, ChampDateDecisionRecours, ChampSensRecours,
                             ChampTexteRecours, ChampSupprimerDecision],
        [SectionChef] = [ChampNumChef, ChampCodeChef, ChampSomme, ChampSomme1, ChampDate1, ChampDate2, ChampTypeInterets, ChampTauxInterets,
                         ChampTexteLibre, ChampTexteDemande, ChampSupprimerChef],
        [SectionCalendrier] = [ChampCalendrier, ChampPointDepart, ChampSupprimerCalendrier],
        [SectionEvenements] = [ChampNumEvenement, ChampCodeEvenement, ChampDateEvenement, ChampPourLe, ChampAuPlusTot, ChampAuPlusTard,
                               ChampAuteurEvenement, ChampTexteEvenement, .. SuitesEvenement, ChampAutresEvenements, .. TextesProcedure, ChampSupprimerEvenement],
    };

    private static readonly HashSet<string> Cases = [ChampCopieDecision, ChampRepertorierAvocat, ChampRelancerEditions, ChampSupprimerPartie, ChampSupprimerAppel, ChampSupprimerDecision, ChampSupprimerChef,
                                                     ChampSupprimerCalendrier, ChampSupprimerEvenement, DepotsPcV2.ChampSansCertificat];

    /// <summary>L'instance saisie : ce que les etapes lisent d'elle. <paramref name="Xaff"/> : PROC_XAFF (pas d'ajout de partie).</summary>
    internal sealed record Cible(int Id, string Role, string TypeInstance, string CodeAffaire, bool Xaff);

    /// <summary>La cle « Section › Champ » d'une des six sections, sinon null.</summary>
    internal static (string Section, string Champ)? Reconnaitre(string cle)
    {
        foreach (var (section, champs) in Saisissables)
        {
            var prefixe = GesteEcran.Cle(section, "");
            if (cle.StartsWith(prefixe, StringComparison.Ordinal) && champs.Contains(cle[prefixe.Length..])) return (section, cle[prefixe.Length..]);
        }
        return null;
    }

    private static ChampEnErreur Erreur(string section, string champ, string message) => IssueGeste.Champ(section, champ, message);

    private static bool Coche(Dictionary<string, string> s, string champ) => s.GetValueOrDefault(champ) == FormeLigne.Case(true);

    /// <summary>Le n° saisi (son rang, 1 a <paramref name="total"/>) ; null si vide ; -1 s'il n'existe pas.</summary>
    private static int? Rang(Dictionary<string, string> s, string champ, int total)
    {
        if (s.GetValueOrDefault(champ, "") is not { Length: > 0 } v) return null;
        return int.TryParse(v, NumberStyles.None, CultureInfo.InvariantCulture, out var k) && k >= 1 && k <= total ? k : -1;
    }

    /// <summary>Un code saisi : son code seul (une liste lit « code · libellé »).</summary>
    private static string Code(string saisi) => saisi.Split(" · ", 2)[0].Trim();

    // ------------------------------------------------------------------ LE PLAN : tout controle avant la premiere ecriture

    /// <summary>Ce que le geste ecrira, controle ; chaque action s'ecrit par <see cref="EcrireAsync"/>.</summary>
    internal sealed class Plan
    {
        internal readonly List<Func<GesteEnCours, Ecrits, CancellationToken, Task>> Actions = [];
        internal bool PartiesChangees;
        internal bool AppelsChanges;
        internal bool Vide => Actions.Count == 0;
        /// <summary>Les codes des evenements que le geste rend SURVENUS (ajoutes dates, ou futurs passes survenus) : ceux dont RIG v2 genere
        /// les articles de facture (OPE_EVENEMENT.DoGenererLesArticles, :1780-1793), que l'ecrivain calcule avant toute ecriture (lot 60).</summary>
        internal readonly List<string> SurvenusFactures = [];
    }

    /// <summary>Ce qui a ete ecrit : les precisions du message, les traces, et ce dont les editions ont besoin apres la demande.</summary>
    internal sealed class Ecrits
    {
        internal readonly List<string> Precisions = [];
        internal readonly List<TraceGeste> Traces = [];
        internal readonly List<int> EvenementsSurvenus = [];
        /// <summary>Les decisions dont le geste pose l'edition (neuves, ou editions relancees) : leur juge et le type de l'instance decident de
        /// son impression (<see cref="EditionsAsync"/>).</summary>
        internal readonly List<(string Type, string NumeroSource, int? Juge, string TypeInstance)> DecisionsNeuves = [];
        /// <summary>Les decisions CREEES par le geste : chacune met son dossier 2W sur la demande (<see cref="EditionsAsync"/>).</summary>
        internal readonly List<int> DecisionsCreees = [];
        /// <summary>Les decisions neuves avec leur piece scannee (lot 60) : leur numero source et le document.</summary>
        internal readonly List<(string Role, string NumeroSource, EcrivainSuiviIp.DocumentScanne Document)> PiecesDecisions = [];
        /// <summary>Les decisions neuves dont le geste n'edite que le code-barre (lot 38 du plan-9ec7f16d) : leur type, numero source et libelle.</summary>
        internal readonly List<(string Type, string NumeroSource, string Libelle)> CodesBarresDecisions = [];
        /// <summary>Ce qui s'ecrit sur la demande, apres les editions de l'evenement : son certificat de depot, sa piece numerisee (DepotsInstanceV2).</summary>
        internal readonly List<Func<GesteEnCours, int, string, List<string>, CancellationToken, Task>> SuitesEvenements = [];
        /// <summary>Les evenements survenus qui ont une piece a numeriser et aucun document joint : leur code-barre s'edite (EvenementProcedure._GetEditionsCodeBarre, :3172-3215).</summary>
        internal readonly HashSet<int> ANumeriser = [];

        /// <summary>Les destinataires que l'agent garde pour les editions d'un evenement (« Destinataires des éditions », DepotsInstanceV2.ChoisisAsync).</summary>
        internal readonly Dictionary<int, IReadOnlyList<EditionsEvenementV2.Destinataire>> Choisis = [];
    }

    /// <summary>
    /// Controle les sections saisies (<paramref name="saisies"/> : section -> champ -> valeur) et rend le plan ; un champ fautif va dans
    /// <paramref name="erreurs"/> (rien n'est ecrit).
    /// </summary>
    internal static async Task<Plan> PreparerAsync(GesteEnCours geste, Cible i, IReadOnlyDictionary<string, Dictionary<string, string>> saisies,
                                                   List<ChampEnErreur> erreurs, CancellationToken ct)
    {
        var plan = new Plan();
        if (saisies.TryGetValue(SectionParties, out var p)) await PartieAsync(geste, i, p, plan, erreurs, ct);
        if (saisies.TryGetValue(SectionAppels, out var a)) await AppelAsync(geste, i, a, plan, erreurs, ct);
        if (saisies.TryGetValue(SectionDecision, out var d)) await DecisionAsync(geste, i, d, plan, erreurs, ct);
        if (saisies.TryGetValue(SectionChef, out var c)) await ChefAsync(geste, i, c, plan, erreurs, ct);
        if (saisies.TryGetValue(SectionCalendrier, out var k)) await CalendrierAsync(geste, i, k, plan, erreurs, ct);
        if (saisies.TryGetValue(SectionEvenements, out var e))
        {
            await EvenementAsync(geste, i, e.Where(x => x.Key != ChampAutresEvenements && !TextesProcedure.Contains(x.Key)).ToDictionary(x => x.Key, x => x.Value), plan, erreurs, ct);
            // Les autres evenements survenus du meme enregistrement (OPE_EVENEMENT en accepte autant que l'agent veut ; RIG_DEV : 2CONCEC et 2CONCECDEB ensemble, 4 % des MPC), une ligne chacun :
            // « code date ; destinataire ; destinataire » (sans destinataire : ceux du reglage). Lot 38 du plan-9ec7f16d.
            foreach (var ligne in AutresEvenementsPcV2.Lignes(e.GetValueOrDefault(ChampAutresEvenements, "")))
            {
                var fautes = new List<ChampEnErreur>();
                if (AutresEvenementsPcV2.Ligne(ligne) is not { } l) fautes.Add(Erreur(SectionEvenements, ChampAutresEvenements, AutresEvenementsPcV2.FormeAttendue));
                else await EvenementAsync(geste, i, new Dictionary<string, string>(StringComparer.Ordinal)
                    { [ChampCodeEvenement] = l.Code, [ChampDateEvenement] = l.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), [DepotsPcV2.ChampCategorie] = l.Categorie, [DepotsInstanceV2.ChampDestinatairesEditions] = l.Destinataires, [DepotsInstanceV2.ChampDestinatairesCertificat] = l.Certificat }, plan, fautes, ct);
                erreurs.AddRange(fautes.Select(f => Erreur(SectionEvenements, ChampAutresEvenements, $"« {ChampAutresEvenements} », ligne « {ligne} » : {f.Message}")));
            }
        }
        return plan;
    }

    /// <summary>Ecrit le plan dans la transaction du geste, puis ce qu'Instance.Sauve fait apres ses sous-listes (nom courant, date de l'acte
    /// d'une assignation, premiere audience, appels renumerotes).</summary>
    internal static async Task<Ecrits> EcrireAsync(GesteEnCours geste, Cible i, Plan plan, CancellationToken ct)
    {
        var ecrits = new Ecrits();
        var avant = plan.PartiesChangees ? await PremieresPartiesAsync(geste, i.Id, ct) : default;
        foreach (var action in plan.Actions) await action(geste, ecrits, ct);
        if (plan.PartiesChangees)
        {
            await NomCourantAsync(geste, i, avant, ecrits, ct);
            await DateActeAssignationAsync(geste, i, ecrits, ct);
        }
        if (plan.AppelsChanges) await AppelsRenumerotesAsync(geste, i.Id, ct);
        return ecrits;
    }

    /// <summary>Les editions des decisions neuves puis des evenements survenus ecrits, rattachees a la demande du geste (la decision avant
    /// les evenements, PROC_MJUDS.cs:1260-1281 ; DoGenererLesDemandesEditions des etapes). Rend leurs precisions.
    /// L'edition d'une decision n'est pas imprimee quand son juge signe en dematerialise les instances de ce type (OPE_PREP_DECISION.cs:483-487 :
    /// « JUG_SIGNATURE_DEMAT_TYPE_INSTANCES.Contains(INSTN_TYPE_INSTANCE) » -> DMNED_IMPRESSION = false) ; RIG_DEV, ordonnances KCC7 du juge-commissaire
    /// depuis 2025 : 6 225 des 6 270 editions d'un juge qui signe « JC » en dematerialise sont a 0.
    /// Chaque decision CREEE met sur la demande son dossier 2W = l'identifiant de la decision (le sequenceur de DECISION_JUDICIAIRE dans
    /// DICO_CHEMIN de RIG_DEV) : RIG_DEV, demandes validees depuis 2025, MJUD 8 511 dossiers 2W sur 15 964 demandes, 8 373 avec l'edition de leur
    /// decision ; XAFF 0 (aucune decision creee). Le code de RIG v2 qui l'ecrit n'est pas localise dans la source .NET (aucun litteral « 2W ») : la
    /// V3 suit la base (constat (b) d'EcrivainOrdonnancesJugeCommissaire.cs).</summary>
    // fix-ok: ajout mesure, pas un correctif a l'aveugle (lot 3 du plan-2e5c5f29, 21/12/2026) -- cause : RIG_DEV D2606900627 (MJUD JC) porte 2J, 2P et
    // 2W, la V3 n'ecrivait que 2J et 2P ; son edition 3801_ORDO_JC1_DR est a DMNED_IMPRESSION 0, la V3 l'ecrivait a 1.
    internal static async Task<List<string>> EditionsAsync(GesteEnCours geste, Ecrits ecrits, int idDemande, string numeroDemande, CancellationToken ct)
    {
        var precisions = new List<string>();
        foreach (var idDecision in ecrits.DecisionsCreees)
            await geste.InsererAsync("v2.DOSSIER_DEMANDE", "DSSDM_ID_DSSDM", new Dictionary<string, object?>
            {
                ["DSSDM_ID_DMND"] = idDemande, ["DSSDM_CODE_SEQUENCEUR"] = SequenceurDecision,
                ["DSSDM_VALEUR_SEQUENCEUR"] = idDecision.ToString(CultureInfo.InvariantCulture),
            }, ct);
        var deposees = 0;
        foreach (var (type, source, juge, typeInstance) in ecrits.DecisionsNeuves)
            if (await EditionDecisionAsync(geste, idDemande, numeroDemande, type, source, juge, typeInstance, ct)) deposees++;
        foreach (var (type, source, libelle) in ecrits.CodesBarresDecisions)
            if (await EcrivainMiseAuPointChambres.EditionDecisionAsync(geste, type, source, ct, ("CODE_BARRE_DJ", libelle)) is { } codeBarre)
            {
                codeBarre.LibelleSource = "Décision judiciaire"; // DecisionJudiciaire.cs:1650-1654 : sans le type (RIG_DEV : 1 661 codes barres de decision)
                codeBarre.Colonnes["DMNED_TYPE_DESTINATAIRE"] = null;
                await DeposerDecisionAsync(geste, idDemande, numeroDemande, source, codeBarre, ct);
                precisions.Add("code barre de numérisation de la décision");
            }
        if (deposees > 0) precisions.Add($"{deposees} édition{(deposees > 1 ? "s" : "")} de décision");
        foreach (var (role, source, doc) in ecrits.PiecesDecisions) precisions.Add(await PieceDecisionAsync(geste, idDemande, role, source, doc, ct));
        var bilans = new List<EditionsEvenement.Bilan>();
        foreach (var id in ecrits.EvenementsSurvenus)
            bilans.Add(await EditionsEvenement.CreerAsync(geste, idDemande, numeroDemande, id, ct, codeBarre: ecrits.ANumeriser.Contains(id), choisis: ecrits.Choisis.GetValueOrDefault(id)));
        if (bilans.Any(b => b.Editions.Count > 0 || b.NonRepris.Count > 0)) precisions.Add(EditionsEvenement.Message(bilans).TrimEnd('.'));
        foreach (var suite in ecrits.SuitesEvenements) await suite(geste, idDemande, numeroDemande, precisions, ct);
        await DepotsInstanceV2.LierAuxSourcesAsync(geste, idDemande, ct);
        return precisions;
    }

    /// <summary>L'edition de la decision neuve de source <paramref name="source"/> sur la demande (DecisionJudiciaire.CreateDemandeEdition), commune a la saisie d'une instance et au
    /// changement de juge-commissaire (PROC_CHJCM._GenererLesEditions). Faux : son type de decision n'a pas de parametre d'edition.
    /// <paramref name="codeCoffre"/> faux : sans code de depot au coffre (les trois ordonnances CHJCM de la copie de RIG_DEV n'en portent pas).</summary>
    internal static async Task<bool> EditionDecisionAsync(GesteEnCours geste, int idDemande, string numeroDemande, string type, string source, int? juge, string typeInstance,
        CancellationToken ct, bool codeCoffre = true)
    {
        if (await EcrivainMiseAuPointChambres.EditionDecisionAsync(geste, type, source, ct) is not { } edition) return false;
        if (!codeCoffre) edition.Colonnes.Remove("DMNED_CODE_CFECP");
        edition.Colonnes["DMNED_TYPE_DOCUMENT"] = null; // meme quand le reglage en porte un (ORDO_ADM_CREANCE « NOTIF ») : 0 sur 14 en MJUD dans RIG_DEV depuis 2025
        // Apres le parametre d'edition, comme RIG v2 (CreateDemandeEdition l'applique, puis :485 pose DMNED_IMPRESSION) : le parametre
        // IMPRESSION du reglage (« 1 » pour ORDO_JC1 et ORDO_JC1_DR de RIG_DEV) ne doit pas reprendre la main (DeposerAsync l'ecrit en dernier).
        if (await SigneEnDematerialiseAsync(geste, juge, typeInstance, ct))
        {
            edition.Impression = false;
            if (edition.Parametres.ContainsKey("IMPRESSION")) edition.Parametres["IMPRESSION"] = "0";
        }
        await DeposerDecisionAsync(geste, idDemande, numeroDemande, source, edition, ct);
        return true;
    }

    private static async Task DeposerDecisionAsync(GesteEnCours geste, int idDemande, string numeroDemande, string source, EditionsEvenementV2.Edition edition, CancellationToken ct)
    {
        // Une edition par destinataire coche, comme celles des evenements de la meme demande (EditionsEvenement.CreerAsync ;
        // DecouperDemandeEditionParDestinataire) : la decision n'en coche qu'un, le document interne -- RIG_DEV, D2606900627 : une edition,
        // destinataire ENTITE « Document interne » (3 785 editions 3801_ORDO_JC1_DR pour 3 782 demandes MJUD).
        // Ses numeros : le role seul (RIG_DEV, D2607700698 et les 608 editions de decision des MJUDS depuis 10/2025).
        var role = await RelancesRsurv.Scalaire(geste, """
            SELECT i.INSTN_NUM_ROLE FROM v2.DECISION_JUDICIAIRE AS d JOIN v2.INSTANCE AS i ON i.INSTN_ID_INSTN = d.DCJDC_ID_INSTN WHERE d.DCJDC_NUMERO_SOURCE = @s
            """, ct, new SqlParameter("@s", source)) as string;
        edition.Colonnes["DMNED_GROUPAGE_AUTOMATIQUE"] = true;                              // comme les editions d'evenement (EditionsEvenement.CreerAsync)
        foreach (var parDestinataire in EditionsEvenementV2.Decouper([edition]))
            await EditionsEvenementV2.EcrireParDestinataireAsync(geste, idDemande, numeroDemande, role ?? "", parDestinataire, ct);
    }

    /// <summary>Le sequenceur d'une decision judiciaire sur sa demande (DICO_CHEMIN de RIG_DEV : DECISION_JUDICIAIRE -> 2W).</summary>
    internal const string SequenceurDecision = "2W";

    /// <summary>Le juge signe-t-il en dematerialise les instances de ce type (JUG_SIGNATURE_DEMAT_TYPE_INSTANCES, « RP;JC;08; »...) ? Le test
    /// de RIG v2 tel quel, un Contains sur le texte (OPE_PREP_DECISION.cs:484). Faux sans juge, ou sur une base sans la colonne.</summary>
    internal static async Task<bool> SigneEnDematerialiseAsync(GesteEnCours geste, int? juge, string typeInstance, CancellationToken ct)
    {
        if (juge is not { } j || !(await RelancesRsurv.ColonnesAsync(geste, "v2.JUGE", ct)).Contains("JUG_SIGNATURE_DEMAT_TYPE_INSTANCES")) return false;
        return await RelancesRsurv.Scalaire(geste, "SELECT JUG_SIGNATURE_DEMAT_TYPE_INSTANCES FROM v2.JUGE WHERE JUG_ID_JUG = @j", ct,
                   new SqlParameter("@j", j)) is string types && types.Contains(typeInstance, StringComparison.Ordinal);
    }

    // fix-ok: ajout, pas un correctif a l'aveugle (lot 60 du plan-0b5d53ce, 14/12/2026) -- cause : EcrivainInstanceJudiciaire.cs:75-76 nommait
    // « impossible ici » la piece d'une decision neuve ; OPE_SCAN choisit un document oceriser de la base (« Import. », PROC_NUM mode SCAN),
    // que la file VIDIGED_INDEX_TMP_OCR fait archiver par le batch de RIG v2 (EcrivainSuiviIp.PoserEnAttenteAsync, meme voie que le suivi des IP).
    /// <summary>
    /// LA PIECE SCANNEE D'UNE DECISION NEUVE (OPE_PREP_DECISION.DoAfterSauve, :612-627 ; _TraitementDocOcDiffere, :629-647 ;
    /// VidigedTmpOCR.CreateVidigedTmpOCRFromDecision, JUDICIAIRE\VidigedTmpOCR.cs:90-121) : le PDF en GED et la ligne d'attente du batch,
    /// numero source de la decision, commentaire « Inst : role - Dec : source - Libelle : role - » (_GetCommentaire(decision), :81-86 ;
    /// Instance.LibelleEntite = le role, Instance.cs:71) ; puis l'edition de la piece a la place de celle de la decision
    /// (DoGenererLesDemandesEditions, :496-516 : EMISSION_SIMPLE, libelle « nom du fichier date de creation », non imprimee), repointee sur
    /// la ligne d'attente (source VIDI_IDX_TMP_OCR, son numero GED : :633-638). Un document non marque OCR, RIG v2 l'archive aussitot dans
    /// VidiGED (_TraitementDocOcSansOCR, :649-692, service hors de la base) : la V3 le pose dans la meme file, sans OCR, que le batch archive
    /// tel quel (EcrivainSuiviIp.DocumentScanneAsync, en-tete).
    /// </summary>
    private static async Task<string> PieceDecisionAsync(GesteEnCours geste, int idDemande, string role, string numeroSource,
        EcrivainSuiviIp.DocumentScanne doc, CancellationToken ct)
    {
        var (numeroGed, idAttente) = await EcrivainSuiviIp.PoserEnAttenteAsync(geste, doc, "VITOC_NUM_SOURCE_DECISION", numeroSource,
            $"Inst : {role} - Dec : {numeroSource} - Libelle : {role} - ", ct);
        var libelle = $"{doc.NomFichier} {(doc.Creation is { } c ? c.ToString("dd/MM/yyyy HH:mm:ss", CultureInfo.InvariantCulture) : "")}".Trim();
        await EditionsV2.DemandeEditionAsync(geste, idDemande, EditionsV2.SansParametre(libelle, "EMISSION_SIMPLE"), libelle, "VIDI_IDX_TMP_OCR",
            idAttente.ToString(CultureInfo.InvariantCulture), null, null, ct, new Dictionary<string, object?>
            {
                ["DMNED_IMPRESSION"] = false, ["DMNED_NUM_DOCUMENT_EDITION"] = numeroGed, ["DMNED_DESIGNATION_DESTINATAIRE"] = "Document interne",
                ["DMNED_LES_NUMEROS"] = role,
            });
        return $"pièce scannée n° {doc.Id} jointe à la décision, en attente d'archivage différé{(doc.Ocr ? "" : " sans OCR")} (VIDIGED_INDEX_TMP_OCR n° {idAttente})";
    }

    // ------------------------------------------------------------------ 1. LES PARTIES

    private sealed record PartieLue(int Id, string Qualifiant, int Ordre, string Civilite, string Designation, string Siren, string Representation,
                                    DateTime? DateActe, string References, string Courriel, string Telephone);

    private static char Lettre(string liste) => liste switch { Demandeur => 'D', Defendeur => 'F', _ => 'I' };

    private static async Task<List<PartieLue>> PartiesAsync(GesteEnCours geste, int idInstance, char lettre, CancellationToken ct)
    {
        var col = await RelancesRsurv.ColonnesAsync(geste, "v2.PARTIE", ct);
        string C(string c) => col.Contains(c) ? c : "NULL";
        var parties = new List<PartieLue>();
        await using var r = await geste.LireAsync($"""
            SELECT PRT_ID_PRT, PRT_QUALIF_PARTIE, PRT_NUM_ORDRE, PRT_CIVILITE, PRT_DESIGNATION, PRT_SIREN, {C("PRT_MODE_PRESENTATION")} AS Mode,
                   {C("PRT_DATE_ACTE")} AS DateActe, {C("PRT_REFERENCES")} AS Ref, {C("PRT_ADRESSE_MAIL")} AS Mail, {C("PRT_TELEPHONE")} AS Tel
            FROM v2.PARTIE WHERE PRT_ID_INSTN = @i AND LEFT(PRT_QUALIF_PARTIE, 1) = @l ORDER BY PRT_NUM_ORDRE, PRT_ID_PRT
            """, ct, new SqlParameter("@i", idInstance), new SqlParameter("@l", lettre.ToString()));
        while (await r.ReadAsync(ct))
            parties.Add(new(r.GetInt32(0), FormeLigne.Texte(r, "PRT_QUALIF_PARTIE"), Convert.ToInt32(r["PRT_NUM_ORDRE"], CultureInfo.InvariantCulture),
                FormeLigne.Texte(r, "PRT_CIVILITE"), FormeLigne.Texte(r, "PRT_DESIGNATION"), FormeLigne.Texte(r, "PRT_SIREN"), FormeLigne.Texte(r, "Mode"),
                FormeLigne.DateDe(r, "DateActe"), FormeLigne.Texte(r, "Ref"), FormeLigne.Texte(r, "Mail"), FormeLigne.Texte(r, "Tel")));
        return parties;
    }

    /// <summary>Les autres zones d'OPE_PARTIE (DoInitZoneSaisie, OPE_PARTIE.cs:369-399) d'une partie existante : delivrance, copie de la
    /// decision, naissance, aide juridictionnelle, assistance, avocats postulant et plaidant et leurs references, adresse, repertorie.</summary>
    private sealed record ZonesPartie(string Delivrance, bool? Copie, DateTime? Naissance, string Lieu, string Departement, string Arrondissement,
                                      string Pays, string Aide, string NumeroAj, string Assistance, int? Postulant, int? Plaidant, string ReferencesAvocat,
                                      int? IdAdresse, int? IdRepertorie, string Abrege)
    {
        internal static readonly ZonesPartie Vides = new("", null, null, "", "", "", "", AideAucune, "", "", null, null, "", null, null, "");
    }

    private static async Task<ZonesPartie> ZonesAsync(GesteEnCours geste, int idPartie, CancellationToken ct)
    {
        var col = await RelancesRsurv.ColonnesAsync(geste, "v2.PARTIE", ct);
        string C(string c) => col.Contains(c) ? c : "NULL";
        await using var r = await geste.LireAsync($"""
            SELECT {C("PRT_DELIVRANCE")} AS Deliv, {C("PRT_COPIE_DECISION")} AS Copie, {C("PRT_DATE_NAISSANCE")} AS Naiss, {C("PRT_LIEU_NAISSANCE")} AS Lieu,
                   {C("PRT_DEPARTEMENT_NAISS")} AS Dept, {C("PRT_ARROND_NAISSANCE")} AS Arr, {C("PRT_PAYS")} AS Pays, {C("PRT_AIDE_JURIDIC_TOTALE")} AS AjT,
                   {C("PRT_AIDE_JURIDIC_PARTIELLE")} AS AjP, {C("PRT_AIDE_JURIDIC_NUM")} AS AjN, {C("PRT_TEXTE_ASSISTANCE")} AS Assist,
                   {C("PRT_ID_MNDTR_POS")} AS Pos, {C("PRT_ID_MNDTR_PLAI")} AS Plai, {C("PRT_REFERENCES_MANDATAIRE")} AS RefAv,
                   {C("PRT_ID_ADRBS")} AS Adr, {C("PRT_ID_PRTRP")} AS Rep, {C("PRT_ABREGE")} AS Abrege
            FROM v2.PARTIE WHERE PRT_ID_PRT = @id
            """, ct, new SqlParameter("@id", idPartie));
        if (!await r.ReadAsync(ct)) return ZonesPartie.Vides;
        static int? Id(object o) => o is DBNull ? null : Convert.ToInt32(o, CultureInfo.InvariantCulture);
        static bool? B(object o) => o is DBNull ? null : Convert.ToBoolean(o, CultureInfo.InvariantCulture);
        var aide = B(r["AjT"]) == true ? AideTotale : B(r["AjP"]) == true ? AidePartielle : AideAucune;
        return new(FormeLigne.Texte(r, "Deliv"), B(r["Copie"]), FormeLigne.DateDe(r, "Naiss"), FormeLigne.Texte(r, "Lieu"), FormeLigne.Texte(r, "Dept"),
                   FormeLigne.Texte(r, "Arr"), FormeLigne.Texte(r, "Pays"), aide, FormeLigne.Texte(r, "AjN"), FormeLigne.Texte(r, "Assist"), Id(r["Pos"]),
                   Id(r["Plai"]), FormeLigne.Texte(r, "RefAv"), Id(r["Adr"]), Id(r["Rep"]), FormeLigne.Texte(r, "Abrege"));
    }

    /// <summary>Une partie repertoriee (REPERTORIE, la liste « Partie répertoriée », OPE_PARTIE.Designer.cs:277) par son abrege, active.</summary>
    internal sealed record RepertorieLu(int Id, string Abrege, string Civilite, string Designation, string Nom, string Siren, string Courriel,
                                       string Telephone, int? IdAdresse, DateTime? Naissance, string Mode, int? Postulant);

    internal static async Task<RepertorieLu?> RepertorieAsync(GesteEnCours geste, string abrege, CancellationToken ct)
    {
        if (await RelancesRsurv.Scalaire(geste, "SELECT OBJECT_ID(N'v2.REPERTORIE')", ct) is null or DBNull) return null;
        var col = await RelancesRsurv.ColonnesAsync(geste, "v2.REPERTORIE", ct);
        string C(string c) => col.Contains(c) ? c : "NULL";
        var actif = col.Contains("PRTRP_ACTIF") ? " AND PRTRP_ACTIF = 1" : "";
        await using var r = await geste.LireAsync($"""
            SELECT TOP (1) PRTRP_ID_PRTRP, PRTRP_ABREGE, PRTRP_CIVILITE, {C("PRTRP_DESIGNATION")} AS Des, {C("PRTRP_NOM")} AS Nom, {C("PRTRP_SIREN")} AS Siren,
                   {C("PRTRP_ADRESSE_MAIL")} AS Mail, {C("PRTRP_TELEPHONE")} AS Tel, {C("PRTRP_ID_ADRBS")} AS Adr, {C("PRTRP_DATE_NAISSANCE")} AS Naiss,
                   {C("PRTRP_MODE_PRESENTATION")} AS Mode, {C("PRTRP_ID_MNDTR_POS")} AS Pos
            FROM v2.REPERTORIE WHERE PRTRP_ABREGE = @a{actif} ORDER BY PRTRP_ID_PRTRP
            """, ct, new SqlParameter("@a", abrege));
        if (!await r.ReadAsync(ct)) return null;
        static int? Id(object o) => o is DBNull ? null : Convert.ToInt32(o, CultureInfo.InvariantCulture);
        return new(r.GetInt32(0), FormeLigne.Texte(r, "PRTRP_ABREGE"), FormeLigne.Texte(r, "PRTRP_CIVILITE"), FormeLigne.Texte(r, "Des"),
                   FormeLigne.Texte(r, "Nom"), FormeLigne.Texte(r, "Siren"), FormeLigne.Texte(r, "Mail"), FormeLigne.Texte(r, "Tel"), Id(r["Adr"]),
                   FormeLigne.DateDe(r, "Naiss"), FormeLigne.Texte(r, "Mode"), Id(r["Pos"]));
    }

    /// <summary>Le mode de presentation : prend-il un avocat (R_MODEPRESEN_SAISIE_REPRESENTANT, OPE_PARTIE.EstRepresente :117-122) ou des
    /// assistants (R_MODEPRESEN_SAISIE_ASSISTANT, EstAssiste :123-128) ?</summary>
    private static async Task<(bool Representant, bool Assistant)> ModeAsync(GesteEnCours geste, string mode, CancellationToken ct)
    {
        if (mode.Length == 0 || await RelancesRsurv.Scalaire(geste, "SELECT OBJECT_ID(N'v2.MODE_PRESENTATION')", ct) is null or DBNull) return (false, false);
        var col = await RelancesRsurv.ColonnesAsync(geste, "v2.MODE_PRESENTATION", ct);
        string C(string c) => col.Contains(c) ? $"CONVERT(bit, ISNULL({c}, 0))" : "CONVERT(bit, 0)";
        await using var r = await geste.LireAsync($"""
            SELECT {C("R_MODEPRESEN_SAISIE_REPRESENTANT")}, {C("R_MODEPRESEN_SAISIE_ASSISTANT")} FROM v2.MODE_PRESENTATION WHERE R_MODEPRESEN_VALEUR = @m
            """, ct, new SqlParameter("@m", mode));
        return await r.ReadAsync(ct) ? (r.GetBoolean(0), r.GetBoolean(1)) : (false, false);
    }

    /// <summary>Un avocat repertorie (la liste « Mandataire répertorié » d'OPE_MANDATAIRE.designer.cs:211 : MANDATAIRE avec un abrege, actif)
    /// par son abrege ; null s'il n'y en a pas.</summary>
    /// <summary>Le mandataire actif que la saisie designe : son abrege, sinon « n° » et son numero de fiche, sinon son nom exact s'il est le seul a le porter
    /// (35 de 200 ordonnances facturees de RIG_DEV sont celles d'un avocat sans abrege, que RIG v2 choisit dans sa liste : lot 34 du plan-9ec7f16d). Rien d'ambigu n'est
    /// choisi : <see cref="MotifMandataireAsync"/> nomme alors les fiches.</summary>
    internal static async Task<(int Id, string Abrege)?> MandataireAsync(GesteEnCours geste, string saisie, CancellationToken ct)
    {
        if (await MandataireParAbregeAsync(geste, saisie, ct) is { } parAbrege) return parAbrege;
        return await FichesMandataireAsync(geste, saisie, ct) is [var seule] ? (seule.Id, saisie) : null;
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"^n°\s*(\d{1,9})$", System.Text.RegularExpressions.RegexOptions.IgnoreCase)]
    private static partial System.Text.RegularExpressions.Regex NumeroDeFiche();

    /// <summary>Les fiches actives que designe « n° 84250 », ou un nom exact.</summary>
    private static async Task<List<(int Id, string Texte)>> FichesMandataireAsync(GesteEnCours geste, string saisie, CancellationToken ct)
    {
        var fiches = new List<(int, string)>();
        if (saisie.Length == 0 || await RelancesRsurv.Scalaire(geste, "SELECT OBJECT_ID(N'v2.MANDATAIRE')", ct) is null or DBNull) return fiches;
        var col = await RelancesRsurv.ColonnesAsync(geste, "v2.MANDATAIRE", ct);
        if (!col.Contains("MNDTR_NOM") || !col.Contains("MNDTR_ID_ADRBS")) return fiches;
        var numero = NumeroDeFiche().Match(saisie);
        await using var r = await geste.LireAsync($"""
            SELECT TOP (11) m.MNDTR_ID_MNDTR, CONCAT(RTRIM(m.MNDTR_NOM), ' ', a.CodePostal, ' ', a.Localite) FROM v2.MANDATAIRE AS m LEFT JOIN rcs.Adresse AS a ON a.Id = m.MNDTR_ID_ADRBS
            WHERE {(numero.Success ? "m.MNDTR_ID_MNDTR = @i" : "LTRIM(RTRIM(m.MNDTR_NOM)) = @n")}{(col.Contains("MNDTR_ACTIF") ? " AND m.MNDTR_ACTIF = 1" : "")} ORDER BY m.MNDTR_ID_MNDTR
            """, ct, numero.Success ? new SqlParameter("@i", int.Parse(numero.Groups[1].Value, CultureInfo.InvariantCulture)) : new SqlParameter("@n", saisie));
        while (await r.ReadAsync(ct)) fiches.Add((r.GetInt32(0), r.GetString(1).Trim()));
        return fiches;
    }

    /// <summary>Pourquoi la saisie ne designe aucun mandataire : aucun, ou plusieurs du meme nom, chacun avec son numero de fiche.</summary>
    private static async Task<string> MotifMandataireAsync(GesteEnCours geste, string champ, string saisie, CancellationToken ct)
        => await FichesMandataireAsync(geste, saisie, ct) is { Count: > 1 } fiches
            ? $"« {champ} » : {(fiches.Count > 10 ? "plus de dix" : fiches.Count)} avocats s'appellent « {saisie} » ; saisissez le numéro de sa fiche : {string.Join(" ; ", fiches.Take(10).Select(f => $"n° {f.Id} ({f.Texte})"))}."
            : $"« {champ} » : « {saisie} » n'est pas un mandataire répertorié actif (table MANDATAIRE) : son abrégé, son nom exact, ou « n° » et le numéro de sa fiche.";

    private static async Task<(int Id, string Abrege)?> MandataireParAbregeAsync(GesteEnCours geste, string abrege, CancellationToken ct)
    {
        if (await RelancesRsurv.Scalaire(geste, "SELECT OBJECT_ID(N'v2.MANDATAIRE')", ct) is null or DBNull) return null;
        var col = await RelancesRsurv.ColonnesAsync(geste, "v2.MANDATAIRE", ct);
        if (!col.Contains("MNDTR_ABREGE")) return null;
        var actif = col.Contains("MNDTR_ACTIF") ? " AND MNDTR_ACTIF = 1" : "";
        await using var r = await geste.LireAsync($"SELECT TOP (1) MNDTR_ID_MNDTR FROM v2.MANDATAIRE WHERE MNDTR_ABREGE = @a{actif} ORDER BY MNDTR_ID_MNDTR",
            ct, new SqlParameter("@a", abrege));
        return await r.ReadAsync(ct) ? (r.GetInt32(0), abrege) : null;
    }

    private static async Task PartieAsync(GesteEnCours geste, Cible i, Dictionary<string, string> s, Plan plan, List<ChampEnErreur> erreurs,
                                          CancellationToken ct)
    {
        const string S = SectionParties;
        if (!s.Keys.Any(k => !Cases.Contains(k) || Coche(s, k))) return; // les cases decochees seules : rien
        var liste = s.GetValueOrDefault(ChampListePartie, "");
        if (liste is not (Demandeur or Defendeur or Intervenant))
        {
            erreurs.Add(Erreur(S, ChampListePartie, liste.Length == 0 ? CreationV2.Obligatoire(ChampListePartie)
                : $"« {ChampListePartie} » : « {liste} » n'est pas une liste de parties (Demandeur, Défendeur ou Intervenant)."));
            return;
        }
        if (liste == Intervenant && i.TypeInstance == "IP")
        {
            erreurs.Add(Erreur(S, ChampListePartie, "Une injonction de payer n'a pas d'intervenant dans RIG v2."));
            return;
        }
        var lettre = Lettre(liste);
        var parties = await PartiesAsync(geste, i.Id, lettre, ct);
        var rang = Rang(s, ChampNumPartie, parties.Count);
        if (rang == -1) { erreurs.Add(Erreur(S, ChampNumPartie, $"L'instance {i.Role} n'a pas de {liste.ToLowerInvariant()} n° {s[ChampNumPartie]}.")); return; }
        var cible = rang is { } k ? parties[k - 1] : null;
        var role = i.Role;

        if (Coche(s, ChampSupprimerPartie))
        {
            if (cible is null) { erreurs.Add(Erreur(S, ChampNumPartie, $"« {ChampNumPartie} » : indiquez la partie à supprimer.")); return; }
            if (liste != Intervenant && parties.Count == 1)
            {
                erreurs.Add(Erreur(S, ChampSupprimerPartie, $"Le {liste.ToLowerInvariant()} est une étape obligatoire de l'instance : son dernier {liste.ToLowerInvariant()} ne se supprime pas."));
                return;
            }
            plan.PartiesChangees = true;
            plan.Actions.Add(async (g, e, c) =>
            {
                await g.EcrireAsync("DELETE FROM v2.PARTIE WHERE PRT_ID_PRT = @id", c, new SqlParameter("@id", cible.Id));
                foreach (var (x, n) in parties.Where(x => x.Id != cible.Id).Select((x, n) => (x, n + 1)))
                    if (x.Ordre != n)
                        await g.EcrireAsync("UPDATE v2.PARTIE SET PRT_NUM_ORDRE = @o WHERE PRT_ID_PRT = @id", c,
                            new SqlParameter("@o", (short)n), new SqlParameter("@id", x.Id));
                e.Precisions.Add($"{liste.ToLowerInvariant()} n° {rang} supprimé");
                e.Traces.Add(new("affaire", $"le {liste.ToLowerInvariant()} n° {rang} de l'instance {role}", cible.Id.ToString(CultureInfo.InvariantCulture),
                    "a supprime", new { cible.Qualifiant, cible.Civilite, cible.Designation }, null));
            });
            return;
        }

        if (cible is null && i.Xaff)
        {
            erreurs.Add(Erreur(S, ChampNumPartie, "Il est impossible d'ajouter une partie en XAFF ou XAFFPR. Veuillez aller en MJUD ou MJUDPR."));
            return;
        }
        var n0 = erreurs.Count;
        var z = cible is null ? ZonesPartie.Vides : await ZonesAsync(geste, cible.Id, ct);

        // La partie repertoriee choisie (cboPartieRepertorie_ChangementValeur -> RemplirEtapeParRepertorie, OPE_PARTIE.cs:1417-1432, :1784-1812) :
        // ses zones remplacent celles de la partie, puis l'agent corrige ce qu'il saisit dans le meme geste ; la vider (btnViderRepertorie) delie.
        RepertorieLu? rep = null;
        var idRepertorie = z.IdRepertorie;
        if (s.TryGetValue(ChampRepertoriee, out var abrRep))
        {
            if (abrRep.Length == 0) idRepertorie = null;
            else if ((rep = await RepertorieAsync(geste, Code(abrRep), ct)) is null)
                erreurs.Add(Erreur(S, ChampRepertoriee, $"« {ChampRepertoriee} » : « {Code(abrRep)} » n'est pas une partie répertoriée active (table REPERTORIE)."));
            else idRepertorie = rep.Id;
        }
        var repMode = rep is null ? null
            : i.TypeInstance is "RP" or "IP" or "RC" ? ((await ModeAsync(geste, rep.Mode, ct)).Representant ? "R" : "A") : rep.Mode;

        string V(string champ, string? actuel) => s.TryGetValue(champ, out var v) ? v : actuel ?? "";
        var qualifiant = Code(V(ChampQualifiant, cible?.Qualifiant ?? lettre.ToString()));
        var civilite = Code(V(ChampCivilite, rep?.Civilite ?? cible?.Civilite));
        var designation = V(ChampDesignation, rep?.Designation ?? cible?.Designation);
        var siren = V(ChampSiren, rep?.Siren ?? cible?.Siren).Replace(" ", "", StringComparison.Ordinal);
        var representation = Code(V(ChampRepresentation, repMode ?? cible?.Representation));
        var references = V(ChampReferences, cible?.References);
        var courriel = V(ChampCourriel, rep?.Courriel ?? cible?.Courriel);
        var telephone = V(ChampTelephone, rep?.Telephone ?? cible?.Telephone);
        var dateActe = cible?.DateActe;
        DateTime? Jour(string champ, DateTime? actuel)
        {
            if (!s.TryGetValue(champ, out var saisie)) return actuel;
            if (saisie.Length == 0) return null;
            if (CreationV2.Date(saisie) is { } lue) return lue;
            erreurs.Add(Erreur(S, champ, $"« {champ} » : date illisible ({saisie})."));
            return actuel;
        }
        dateActe = Jour(ChampDateActePartie, dateActe);
        var naissance = Jour(ChampDateNaissance, rep is null ? z.Naissance : rep.Naissance);
        var delivrance = Code(V(ChampDelivrancePartie, z.Delivrance));
        var copie = s.ContainsKey(ChampCopieDecision) ? Coche(s, ChampCopieDecision) : z.Copie;
        var lieu = V(ChampLieuNaissance, z.Lieu).ToUpperInvariant();
        var departement = V(ChampDepartementNaissance, z.Departement);
        var arrondissement = V(ChampArrondissement, z.Arrondissement);
        var pays = Code(V(ChampPaysNaissance, z.Pays)).ToUpperInvariant();
        var aide = V(ChampAide, z.Aide) is { Length: > 0 } a ? a : AideAucune;
        var numeroAj = V(ChampNumeroAj, z.NumeroAj);
        var assistance = V(ChampAssistants, z.Assistance);
        var referencesAvocat = V(ChampReferencesAvocat, z.ReferencesAvocat);

        // Les obligatoires d'OPE_PARTIE.Designer.cs (:185, :265, :389, :410).
        foreach (var (champ, valeur) in new[] { (ChampCivilite, civilite), (ChampDesignation, designation), (ChampRepresentation, representation),
                                                 (ChampQualifiant, qualifiant) })
            if (valeur.Length == 0) erreurs.Add(Erreur(S, champ, CreationV2.Obligatoire(champ)));
        if (civilite.Length > 0 && !await ExisteAsync(geste, "ref.Civilite", "Code", civilite, ct))
            erreurs.Add(Erreur(S, ChampCivilite, $"« {ChampCivilite} » : « {civilite} » n'est pas une civilité de la table CIVILITE."));
        // « R » (représenté par) n'est pas à la saisie dans MODE_PRESENTATION : RIG v2 le pose lui-même en choisissant l'avocat (RIG_DEV : 28 parties « R » d'ordonnance,
        // toutes avec leur postulant). Sans cette lecture, toute requête représentée était refusée (7028083 rejouée le 23/12/2026).
        var poseParLAvocat = representation == "R" && V(ChampPostulant, "").Length > 0;
        if (representation.Length > 0 && !await ExisteAsync(geste, "v2.MODE_PRESENTATION", "R_MODEPRESEN_VALEUR", representation, ct, poseParLAvocat ? null : "R_MODEPRESEN_UTILISABLE_SAISIE"))
            erreurs.Add(Erreur(S, ChampRepresentation, $"« {ChampRepresentation} » : « {representation} » n'est pas un mode de représentation proposé à la saisie (table MODE_PRESENTATION)."));
        if (qualifiant.Length > 0 && (qualifiant[0] != lettre
                                      || !await ExisteAsync(geste, "v2.QUALIF_PARTIE", "R_QUALIFPART_VALEUR", qualifiant, ct, "R_QUALIFPART_UTILISABLE_SAISIE")))
            erreurs.Add(Erreur(S, ChampQualifiant, $"« {ChampQualifiant} » : « {qualifiant} » n'est pas un qualifiant de {liste.ToLowerInvariant()} proposé à la saisie (table QUALIF_PARTIE)."));
        if (siren.Length > 0 && (siren.Length != 9 || !siren.All(char.IsAsciiDigit)))
            erreurs.Add(Erreur(S, ChampSiren, $"« {ChampSiren} » : 9 chiffres ({siren})."));
        if (designation.Length > 512) erreurs.Add(Erreur(S, ChampDesignation, $"« {ChampDesignation} » : 512 caractères au plus ({designation.Length} saisis)."));

        // Le greffe ou la partie est immatriculee, hors du ressort (cboCodeGreffe, OPE_PARTIE.cs:369, que RIG v2 recoit avec la recherche nationale du SIREN, :1944) : l'agent le saisit ;
        // une partie liee a un dossier du greffe n'en a pas (489 sur 489, RIG_DEV).
        string? greffePartie = null;
        if (s.TryGetValue(ChampGreffePartie, out var greffeSaisi))
        {
            greffePartie = Code(greffeSaisi);
            if (greffePartie.Length > 0 && !await ExisteAsync(geste, "ref.Greffe", "Code", greffePartie, ct))
                erreurs.Add(Erreur(S, ChampGreffePartie, $"« {ChampGreffePartie} » : « {greffePartie} » n'est pas un code de greffe (6901 pour Lyon)."));
        }

        // La delivrance de l'acte de saisine (ultCBDelivrance, OPE_PARTIE.Designer.cs:379 ; table DELIVRANCE).
        if (delivrance.Length > 0 && s.ContainsKey(ChampDelivrancePartie) && !await ExisteAsync(geste, "v2.DELIVRANCE", "R_DELIVRANCE_VALEUR", delivrance, ct))
            erreurs.Add(Erreur(S, ChampDelivrancePartie, $"« {ChampDelivrancePartie} » : « {delivrance} » n'est pas une délivrance de la table DELIVRANCE."));

        // La naissance (_VerifierNaissance, OPE_PARTIE.cs:2131-2156 ; DoSauve, :2296-2309) : une personne morale n'en a aucune, un ne a
        // l'etranger n'a ni departement ni arrondissement ; ne en France, la commune existe et l'arrondissement est dans les bornes de Paris,
        // Lyon et Marseille. (La commune hors de son departement n'est qu'un avertissement dans RIG v2, :2142-2145 : accepte.)
        if (naissance is { } jourNaissance && jourNaissance.Date > geste.Maintenant.Date)
            erreurs.Add(Erreur(S, ChampDateNaissance, "La date de naissance ne peut pas être supérieure à la date du jour."));
        if (lieu.Length > 50) erreurs.Add(Erreur(S, ChampLieuNaissance, $"« {ChampLieuNaissance} » : 50 caractères au plus ({lieu.Length} saisis)."));
        if (departement.Length > 3) erreurs.Add(Erreur(S, ChampDepartementNaissance, $"« {ChampDepartementNaissance} » : 3 caractères au plus ({departement})."));
        if (pays.Length > 0 && s.ContainsKey(ChampPaysNaissance) && !await ExisteAsync(geste, "ref.Pays", "Code", pays, ct))
            erreurs.Add(Erreur(S, ChampPaysNaissance, $"« {ChampPaysNaissance} » : « {pays} » n'est pas un pays de la table PAYS."));
        var personnePhysique = civilite.Length > 0 && await CiviliteToujoursPpAsync(geste, civilite, ct);
        if (!personnePhysique) (lieu, departement, arrondissement, pays) = ("", "", "", "");
        else if (pays.Length > 0 && pays != "FRA") (departement, arrondissement) = ("", "");
        if (personnePhysique && pays is "" or "FRA" && lieu.Length > 0 && (s.ContainsKey(ChampLieuNaissance) || s.ContainsKey(ChampDepartementNaissance))
            && await DepotsPcV2.DepartementsCommuneAsync(geste, lieu, ct) is { Count: 0 })
            erreurs.Add(Erreur(S, ChampLieuNaissance, $"La commune de naissance « {lieu} » n'existe pas en France."));
        if (personnePhysique && arrondissement.Length > 0)
        {
            var maxi = lieu switch { "PARIS" => 20, "LYON" => 9, "MARSEILLE" => 16, _ => 0 };
            if (maxi == 0 || !int.TryParse(arrondissement, NumberStyles.None, CultureInfo.InvariantCulture, out var arr) || arr < 1 || arr > maxi)
                erreurs.Add(Erreur(S, ChampArrondissement, maxi == 0
                    ? $"Seules Paris, Lyon et Marseille ont des arrondissements (lieu de naissance : {(lieu.Length == 0 ? "vide" : lieu)})."
                    : $"Arrondissement incohérent pour la ville de {lieu} (attendu entre 1 et {maxi})."));
        }

        // L'aide juridictionnelle (ultCheckBoxAideJuridictionnelle, totale ou partielle, une seule : ultCheckBoxAjTotale_ChangementValeur,
        // OPE_PARTIE.cs:1698-1730 ; « Numéro AJ », PRT_AIDE_JURIDIC_NUM varchar(30) de RIG_DEV).
        if (aide is not (AideAucune or AideTotale or AidePartielle))
            erreurs.Add(Erreur(S, ChampAide, $"« {ChampAide} » : « {aide} » n'est pas une valeur proposée ({AideAucune}, {AideTotale} ou {AidePartielle})."));
        if (aide == AideAucune) numeroAj = "";
        if (numeroAj.Length > 30) erreurs.Add(Erreur(S, ChampNumeroAj, $"« {ChampNumeroAj} » : 30 caractères au plus ({numeroAj.Length} saisis)."));

        // Les avocats (OPE_POSTULANT et OPE_PLAIDANT, visibles quand le mode prend un representant : SetVisible(EstRepresente), OPE_PARTIE.cs:
        // 409-410) : un avocat repertorie, le plaidant apres le postulant (ultChBPlaidant du postulant ; OPE_POSTULANT.DoSauve :91-96 vide le
        // plaidant sans lui) ; un mode sans representant les vide (OPE_PARTIE.DoSauve, :2292-2296). Les assistants : obligatoires quand le mode
        // en prend (ultTextAssistants, Designer :401), vides sinon (:2271-2273).
        var (avecAvocat, avecAssistants) = await ModeAsync(geste, representation, ct);
        int? postulant = rep is null ? z.Postulant : rep.Postulant, plaidant = z.Plaidant;
        foreach (var (champ, plaide) in new[] { (ChampPostulant, false), (ChampPlaidant, true) })
        {
            if (!s.TryGetValue(champ, out var saisi)) continue;
            int? id = null;
            if (saisi.Length > 0)
            {
                if (!avecAvocat)
                    erreurs.Add(Erreur(S, champ, $"« {champ} » : la représentation « {representation} » ne prend pas d'avocat (MODE_PRESENTATION, saisie du représentant)."));
                else if (await MandataireAsync(geste, Code(saisi), ct) is { } m) id = m.Id;
                else erreurs.Add(Erreur(S, champ, await MotifMandataireAsync(geste, champ, Code(saisi), ct)));
            }
            if (plaide) plaidant = id; else postulant = id;
        }
        if (!avecAvocat) (postulant, plaidant, referencesAvocat) = (null, null, "");
        if (plaidant is not null && postulant is null)
            erreurs.Add(Erreur(S, ChampPlaidant, $"« {ChampPlaidant} » : un plaidant se saisit avec son postulant (« {ChampPostulant} »)."));
        if (referencesAvocat.Length > 32) erreurs.Add(Erreur(S, ChampReferencesAvocat, $"« {ChampReferencesAvocat} » : 32 caractères au plus ({referencesAvocat.Length} saisis)."));
        if (!avecAssistants) assistance = "";
        else if (assistance.Length == 0) erreurs.Add(Erreur(S, ChampAssistants, CreationV2.Obligatoire(ChampAssistants)));

        // L'adresse (Adresse, OPE_PARTIE.Designer.cs:205 ; PRT_ID_ADRBS -> ADRESSE_BASE, rcs.Adresse de la V3) : la voie, le code postal et la
        // ville ensemble ; une adresse saisie est ecrite (FacturationV2.InsererAdresseAsync) et rattachee a la partie.
        FacturationV2.AdresseSaisie? adresse = null;
        if (s.ContainsKey(ChampAdresse) || s.ContainsKey(ChampCodePostal) || s.ContainsKey(ChampVille))
        {
            var voie = s.GetValueOrDefault(ChampAdresse, "");
            var cp = s.GetValueOrDefault(ChampCodePostal, "").Replace(" ", "", StringComparison.Ordinal);
            var ville = s.GetValueOrDefault(ChampVille, "");
            if (voie.Length == 0) erreurs.Add(Erreur(S, ChampAdresse, CreationV2.Obligatoire(ChampAdresse)));
            if (cp.Length != 5 || !cp.All(char.IsAsciiDigit)) erreurs.Add(Erreur(S, ChampCodePostal, $"« {ChampCodePostal} » : 5 chiffres ({cp})."));
            if (ville.Length == 0) erreurs.Add(Erreur(S, ChampVille, CreationV2.Obligatoire(ChampVille)));
            adresse = new(voie, cp, ville);
        }

        // Repertorier la partie (chkRepertorie, txtAbregeNom ; OPE_PARTIE.cs:1678-1696, DoVerifier :2158-2169, Repertorie.CreateRepertorie a la
        // sauvegarde :2279-2285 et :2311-2319) : un abrege neuf, la partie liee a son repertorie ; « avec son avocat » y met le postulant.
        var abregeNeuf = s.GetValueOrDefault(ChampRepertorier, "").Trim();
        if (abregeNeuf.Length == 0 && Coche(s, ChampRepertorierAvocat))
            erreurs.Add(Erreur(S, ChampRepertorier, "L'abrégé ne peut être vide"));
        if (abregeNeuf.Length > 0)
        {
            if (idRepertorie is not null)
                erreurs.Add(Erreur(S, ChampRepertorier, "La partie est déjà répertoriée : videz « Partie répertoriée » pour la répertorier sous un autre abrégé."));
            else if (abregeNeuf.Length > 16) erreurs.Add(Erreur(S, ChampRepertorier, $"« {ChampRepertorier} » : 16 caractères au plus ({abregeNeuf.Length} saisis)."));
            else if (await RepertorieExisteAsync(geste, abregeNeuf, ct))
                erreurs.Add(Erreur(S, ChampRepertorier, $"Le répertorié d'abrégé {abregeNeuf} existe déjà"));
        }
        if (erreurs.Count > n0) return;

        var autres = new Dictionary<string, object?>
        {
            ["PRT_DELIVRANCE"] = Nul(delivrance), ["PRT_DATE_NAISSANCE"] = naissance, ["PRT_LIEU_NAISSANCE"] = Nul(lieu),
            ["PRT_DEPARTEMENT_NAISS"] = Nul(departement), ["PRT_ARROND_NAISSANCE"] = Nul(arrondissement), ["PRT_PAYS"] = Nul(pays),
            ["PRT_AIDE_JURIDIC_TOTALE"] = aide == AideTotale, ["PRT_AIDE_JURIDIC_PARTIELLE"] = aide == AidePartielle, ["PRT_AIDE_JURIDIC_NUM"] = Nul(numeroAj),
            ["PRT_TEXTE_ASSISTANCE"] = Nul(assistance), ["PRT_ID_MNDTR_POS"] = postulant, ["PRT_ID_MNDTR_PLAI"] = plaidant,
            ["PRT_REFERENCES_MANDATAIRE"] = Nul(referencesAvocat), ["PRT_ID_PRTRP"] = idRepertorie,
        };
        if (copie is { } c0) autres["PRT_COPIE_DECISION"] = c0;
        if (rep is not null) { autres["PRT_ID_ADRBS"] = rep.IdAdresse; autres["PRT_ABREGE"] = Nul(rep.Abrege); }
        var avantZones = new Dictionary<string, object?>
        {
            ["PRT_DELIVRANCE"] = Nul(z.Delivrance), ["PRT_DATE_NAISSANCE"] = z.Naissance, ["PRT_LIEU_NAISSANCE"] = Nul(z.Lieu),
            ["PRT_DEPARTEMENT_NAISS"] = Nul(z.Departement), ["PRT_ARROND_NAISSANCE"] = Nul(z.Arrondissement), ["PRT_PAYS"] = Nul(z.Pays),
            ["PRT_AIDE_JURIDIC_TOTALE"] = z.Aide == AideTotale, ["PRT_AIDE_JURIDIC_PARTIELLE"] = z.Aide == AidePartielle, ["PRT_AIDE_JURIDIC_NUM"] = Nul(z.NumeroAj),
            ["PRT_TEXTE_ASSISTANCE"] = Nul(z.Assistance), ["PRT_ID_MNDTR_POS"] = z.Postulant, ["PRT_ID_MNDTR_PLAI"] = z.Plaidant,
            ["PRT_REFERENCES_MANDATAIRE"] = Nul(z.ReferencesAvocat), ["PRT_ID_PRTRP"] = z.IdRepertorie,
        };
        if (z.Copie is { } c1) avantZones["PRT_COPIE_DECISION"] = c1;
        if (rep is not null) { avantZones["PRT_ID_ADRBS"] = z.IdAdresse; avantZones["PRT_ABREGE"] = Nul(z.Abrege); }
        var zonesChangees = autres.Where(x => !Equals(x.Value, avantZones.GetValueOrDefault(x.Key))).Select(x => x.Key).ToList();
        if (cible is not null && qualifiant == cible.Qualifiant && civilite == cible.Civilite && designation == cible.Designation && siren == cible.Siren
            && representation == cible.Representation && dateActe == cible.DateActe && references == cible.References && courriel == cible.Courriel
            && telephone == cible.Telephone && zonesChangees.Count == 0 && adresse is null && abregeNeuf.Length == 0 && greffePartie is null) return;

        plan.PartiesChangees = true;
        var valeurs = new Dictionary<string, object?>
        {
            ["PRT_QUALIF_PARTIE"] = qualifiant, ["PRT_CIVILITE"] = civilite, ["PRT_DESIGNATION"] = designation, ["PRT_NOM"] = designation,
            ["PRT_SIREN"] = Nul(siren), ["PRT_MODE_PRESENTATION"] = representation, ["PRT_DATE_ACTE"] = dateActe, ["PRT_REFERENCES"] = Nul(references),
            ["PRT_ADRESSE_MAIL"] = Nul(courriel), ["PRT_TELEPHONE"] = Nul(telephone),
        };
        // Une partie existante : seules ses zones changees (une colonne lue NULL n'est pas reecrite a 0) ; une partie neuve : toutes.
        foreach (var (colonne, valeur) in autres)
            if (cible is null || zonesChangees.Contains(colonne)) valeurs[colonne] = valeur;
        if (greffePartie is not null) valeurs["PRT_CODE_GREFFE"] = Nul(greffePartie);
        var avecAvocatRepertorie = Coche(s, ChampRepertorierAvocat);
        var avocat = !zonesChangees.Contains("PRT_ID_MNDTR_POS") || postulant is null ? null
            : s.TryGetValue(ChampPostulant, out var ps) && ps.Length > 0 ? Code(ps) : "du répertorié";
        var apres = new { Qualifiant = qualifiant, Civilite = civilite, Designation = designation, Siren = siren, Representation = representation,
                          Postulant = postulant, Plaidant = plaidant, Repertorie = idRepertorie, Naissance = FormeLigne.DateFiche(naissance), Aide = aide };
        plan.Actions.Add(async (g, e, c) =>
        {
            if (adresse is not null) valeurs["PRT_ID_ADRBS"] = await FacturationV2.InsererAdresseAsync(g, adresse, c);
            int idPartie;
            string precision;
            if (cible is not null)
            {
                await MettreAJourAsync(g, "v2.PARTIE", "PRT_ID_PRT", cible.Id, valeurs, c);
                idPartie = cible.Id;
                precision = $"{liste.ToLowerInvariant()} n° {rang} modifié";
                e.Traces.Add(new("affaire", $"le {liste.ToLowerInvariant()} n° {rang} de l'instance {role}", cible.Id.ToString(CultureInfo.InvariantCulture),
                    "a modifie", new { cible.Qualifiant, cible.Civilite, cible.Designation, cible.Siren, cible.Representation, z.Postulant, z.Plaidant,
                                       Repertorie = z.IdRepertorie, Naissance = FormeLigne.DateFiche(z.Naissance), z.Aide }, apres));
            }
            else
            {
                var ordre = parties.Count + 1;
                var neuves = new Dictionary<string, object?>(valeurs)
                {
                    ["PRT_ID_INSTN"] = i.Id, ["PRT_NUM_ORDRE"] = (short)ordre, ["PRT_NUMERO_SOURCE"] = Guid.NewGuid().ToString().ToUpperInvariant(),
                    ["PRT_EDITION_JUGEMENT"] = "D", ["PRT_MANDATAIRE_EDITION_JUGEMENT"] = "D", ["PRT_MANDATAIRE_PLAI_EDITION_JUGEMENT"] = "D",
                };
                idPartie = await InsererAsync(g, "v2.PARTIE", "PRT_ID_PRT", neuves, c);
                precision = $"{liste.ToLowerInvariant()} n° {ordre} ajouté (« {designation} »)";
                e.Traces.Add(new("affaire", $"le {liste.ToLowerInvariant()} n° {ordre} de l'instance {role}", idPartie.ToString(CultureInfo.InvariantCulture),
                    "a cree", null, apres));
            }
            var details = new List<string>();
            if (avocat is not null) details.Add($"avocat {avocat}");
            if (zonesChangees.Contains("PRT_ID_MNDTR_PLAI") && plaidant is not null) details.Add($"plaidant {Code(s.GetValueOrDefault(ChampPlaidant, ""))}");
            if (adresse is not null) details.Add("adresse écrite");
            if (rep is not null) details.Add($"répertorié {rep.Abrege} repris");
            if (abregeNeuf.Length > 0)
            {
                var idNeuf = await RepertorierAsync(g, idPartie, abregeNeuf, avecAvocatRepertorie ? postulant : null, c);
                details.Add($"répertorié sous l'abrégé {abregeNeuf}");
                // Famille « affaire » : soc.FamilleJournal n'a pas de famille du referentiel (REC-002_recopie.sql:142, SOC-007_journal.sql:9).
                e.Traces.Add(new("affaire", $"le répertorié {abregeNeuf}", idNeuf.ToString(CultureInfo.InvariantCulture), "a cree", null,
                    new { Abrege = abregeNeuf, Partie = idPartie, Postulant = avecAvocatRepertorie ? postulant : null }));
            }
            e.Precisions.Add(details.Count == 0 ? precision : $"{precision}, {string.Join(", ", details)}");
        });
    }

    /// <summary>EstToujoursPersonnePhysique de la civilite (isPersonnePhysique, OPE_PARTIE.cs:2131-2133, :2298) ; une base sans la colonne : une
    /// civilite autre que PM.</summary>
    private static async Task<bool> CiviliteToujoursPpAsync(GesteEnCours geste, string civilite, CancellationToken ct)
    {
        if (await RelancesRsurv.Scalaire(geste, "SELECT OBJECT_ID(N'ref.Civilite')", ct) is null or DBNull
            || !(await RelancesRsurv.ColonnesAsync(geste, "ref.Civilite", ct)).Contains("EstToujoursPersonnePhysique"))
            return civilite != "PM";
        await using var r = await geste.LireAsync("SELECT CONVERT(bit, ISNULL(EstToujoursPersonnePhysique, 0)) FROM ref.Civilite WHERE Code = @c", ct,
            new SqlParameter("@c", civilite));
        return await r.ReadAsync(ct) && r.GetBoolean(0);
    }

    private static async Task<bool> RepertorieExisteAsync(GesteEnCours geste, string abrege, CancellationToken ct)
    {
        if (await RelancesRsurv.Scalaire(geste, "SELECT OBJECT_ID(N'v2.REPERTORIE')", ct) is null or DBNull) return false;
        await using var r = await geste.LireAsync("SELECT COUNT(*) FROM v2.REPERTORIE WHERE PRTRP_ABREGE = @a", ct, new SqlParameter("@a", abrege));
        await r.ReadAsync(ct);
        return r.GetInt32(0) > 0;
    }

    /// <summary>Repertorie.CreateRepertorie (RigMetier\JUDICIAIRE\Repertorie.cs:121-148) : le repertorie neuf recopie la partie ecrite (abrege,
    /// civilite, designation, adresse, courriel, naissance, fax, forme juridique, client, mode de presentation, nationalite, nom, organe,
    /// portable, profession, SIREN, telephone, assistance, es qualite), actif ; avec son avocat, le postulant (OPE_PARTIE.cs:2282-2284) ;
    /// puis la partie lui est liee (PRT_ID_PRTRP, :2316-2318).</summary>
    private static async Task<int> RepertorierAsync(GesteEnCours geste, int idPartie, string abrege, int? postulant, CancellationToken ct)
    {
        string[] copiees = ["CIVILITE", "DESIGNATION", "ID_ADRBS", "ADRESSE_MAIL", "DATE_NAISSANCE", "FAX", "FORME_JURIDIQUE_UTI", "ID_CLIEN",
                            "MODE_PRESENTATION", "NATIONALITE", "NOM", "ORGANE", "PORTABLE", "PROFESSION", "SIREN", "TELEPHONE", "TEXTE_ASSISTANCE",
                            "TEXTE_ESQUALITE"];
        var colP = await RelancesRsurv.ColonnesAsync(geste, "v2.PARTIE", ct);
        var colR = await RelancesRsurv.ColonnesAsync(geste, "v2.REPERTORIE", ct);
        var communes = copiees.Where(x => colP.Contains("PRT_" + x) && colR.Contains("PRTRP_" + x)).ToList();
        var valeurs = new Dictionary<string, object?> { ["PRTRP_ABREGE"] = abrege, ["PRTRP_ACTIF"] = true };
        if (postulant is not null) valeurs["PRTRP_ID_MNDTR_POS"] = postulant;
        if (communes.Count > 0)
        {
            await using var r = await geste.LireAsync($"SELECT {string.Join(", ", communes.Select(x => "PRT_" + x))} FROM v2.PARTIE WHERE PRT_ID_PRT = @id", ct,
                new SqlParameter("@id", idPartie));
            if (await r.ReadAsync(ct))
                foreach (var x in communes) valeurs["PRTRP_" + x] = r["PRT_" + x] is DBNull ? null : r["PRT_" + x];
        }
        if (valeurs.GetValueOrDefault("PRTRP_CIVILITE") is null) valeurs["PRTRP_CIVILITE"] = "";
        var id = await InsererAsync(geste, "v2.REPERTORIE", "PRTRP_ID_PRTRP", valeurs, ct);
        await geste.EcrireAsync("UPDATE v2.PARTIE SET PRT_ID_PRTRP = @r WHERE PRT_ID_PRT = @id", ct, new SqlParameter("@r", id), new SqlParameter("@id", idPartie));
        return id;
    }

    /// <summary>La designation du 1er demandeur et du 1er defendeur (ListePartiesDemandeur/Defendeur().FirstOrDefault()).</summary>
    private static async Task<(string? Demandeur, string? Defendeur)> PremieresPartiesAsync(GesteEnCours geste, int idInstance, CancellationToken ct)
    {
        string? Premiere(List<PartieLue> l) => l.Count == 0 ? null : l[0].Designation;
        return (Premiere(await PartiesAsync(geste, idInstance, 'D', ct)), Premiere(await PartiesAsync(geste, idInstance, 'F', ct)));
    }

    /// <summary>RefreshNomInstance (Instance.cs:880-928) : le nom courant suit les nouvelles premieres parties s'il etait celui des anciennes ;
    /// sinon la part de chaque partie y est remplacee ; un nom vide ou « aucune partie » est refait (MAJNomInstance, :848-861).</summary>
    private static async Task NomCourantAsync(GesteEnCours geste, Cible i, (string? Demandeur, string? Defendeur) avant, Ecrits e, CancellationToken ct)
    {
        if (!(await RelancesRsurv.ColonnesAsync(geste, "v2.INSTANCE", ct)).Contains("INSTN_NOM_COURANT")) return;
        var (dem, def) = await PremieresPartiesAsync(geste, i.Id, ct);
        string nom;
        await using (var r = await geste.LireAsync("SELECT ISNULL(INSTN_NOM_COURANT, '') FROM v2.INSTANCE WHERE INSTN_ID_INSTN = @i", ct, new SqlParameter("@i", i.Id)))
            nom = await r.ReadAsync(ct) ? r.GetString(0) : "";
        string nouveau;
        if (nom.Length == 0 || nom == SauvegardeInstanceV2.NomCourantVide) nouveau = CreationV2.NomCourant(dem, def);
        else if (dem == avant.Demandeur && def == avant.Defendeur) return;
        else if (avant.Demandeur is null && avant.Defendeur is null) return; // oldInstance.ListeParties.Count == 0 : nom garde
        else if (CreationV2.NomCourant(avant.Demandeur, avant.Defendeur) == nom) nouveau = CreationV2.NomCourant(dem, def);
        else
        {
            var morceaux = nom.Split(" # ");
            static string Gauche(string? s, int n) => s is null ? "" : s.Length <= n ? s : s[..n];
            string? d2 = dem, f2 = def;
            if (morceaux.Length == 1) d2 = morceaux[0].Replace(Gauche(avant.Demandeur, morceaux[0].Length), dem, StringComparison.Ordinal);
            else if (morceaux.Length == 2)
            {
                if (!string.IsNullOrEmpty(avant.Demandeur)) d2 = morceaux[0].Replace(Gauche(avant.Demandeur, morceaux[0].Length), dem, StringComparison.Ordinal);
                if (!string.IsNullOrEmpty(avant.Defendeur)) f2 = morceaux[1].Replace(Gauche(avant.Defendeur, morceaux[1].Length), def, StringComparison.Ordinal);
            }
            else return;
            nouveau = CreationV2.NomCourant(d2, f2);
        }
        if (nouveau == nom) return;
        await geste.EcrireAsync("UPDATE v2.INSTANCE SET INSTN_NOM_COURANT = @n WHERE INSTN_ID_INSTN = @i", ct,
            new SqlParameter("@n", nouveau), new SqlParameter("@i", i.Id));
        e.Precisions.Add($"nom courant refait des parties : « {nouveau} »");
        // Un objet, pas une chaine nue : les fonctions JSON de SQL Server refusent un texte JSON qui n'est qu'une chaine (erreur 13609).
        e.Traces.Add(new("affaire", $"le nom courant de l'instance {i.Role}", i.Id.ToString(CultureInfo.InvariantCulture), "a modifie",
            new { NomCourant = nom }, new { NomCourant = nouveau }));
    }

    /// <summary>Instance.Sauve, :3955-3968 : une assignation sans date de l'acte ou sans delivrance prend la plus ancienne date d'acte de ses
    /// defendeurs et la delivrance de ce defendeur (GetDateActeAssignation, :3878-3901).</summary>
    private static async Task DateActeAssignationAsync(GesteEnCours geste, Cible i, Ecrits e, CancellationToken ct)
    {
        var colI = await RelancesRsurv.ColonnesAsync(geste, "v2.INSTANCE", ct);
        var colP = await RelancesRsurv.ColonnesAsync(geste, "v2.PARTIE", ct);
        if (!colI.Contains("INSTN_DELIVRANCE") || !colP.Contains("PRT_DATE_ACTE") || !colP.Contains("PRT_DELIVRANCE")) return;
        DateTime? dateActe; string delivrance; bool assignation;
        await using (var r = await geste.LireAsync("""
            SELECT i.INSTN_DATE_ACTE, ISNULL(i.INSTN_DELIVRANCE, '') AS Deliv, CONVERT(bit, CASE WHEN ac.R_CODEACTEPR_ISO = '01' THEN 1 ELSE 0 END) AS Assign
            FROM v2.INSTANCE AS i LEFT JOIN v2.CODE_ACTE_PROCE AS ac ON ac.R_CODEACTEPR_VALEUR = i.INSTN_CODE_ACTE_PROCE WHERE i.INSTN_ID_INSTN = @i
            """, ct, new SqlParameter("@i", i.Id)))
        {
            if (!await r.ReadAsync(ct)) return;
            dateActe = FormeLigne.DateDe(r, "INSTN_DATE_ACTE"); delivrance = r.GetString(1); assignation = r["Assign"] is true;
        }
        if (!assignation || (dateActe is not null && delivrance.Length > 0)) return;
        DateTime? mini = null; var codeDeliv = "";
        foreach (var d in await PartiesDelivranceAsync(geste, i.Id, ct))
            if (mini is null || (d.Date is not null && d.Date < mini))
            {
                if (d.Date is not null) mini = d.Date;
                codeDeliv = d.Delivrance;
            }
        var sets = new List<string>();
        var ps = new List<SqlParameter> { new("@i", i.Id) };
        if (mini is not null && mini != dateActe) { sets.Add("INSTN_DATE_ACTE = @d"); ps.Add(new("@d", mini.Value)); }
        if (delivrance.Length == 0 && codeDeliv.Length > 0) { sets.Add("INSTN_DELIVRANCE = @l"); ps.Add(new("@l", codeDeliv)); }
        if (sets.Count == 0) return;
        await geste.EcrireAsync($"UPDATE v2.INSTANCE SET {string.Join(", ", sets)} WHERE INSTN_ID_INSTN = @i", ct, [.. ps]);
        e.Traces.Add(new("affaire", $"la date de l'acte de l'instance {i.Role}", i.Id.ToString(CultureInfo.InvariantCulture), "a modifie",
            new { DateActe = dateActe, Delivrance = delivrance }, new { DateActe = mini ?? dateActe, Delivrance = delivrance.Length == 0 ? codeDeliv : delivrance }));
    }

    private static async Task<List<(DateTime? Date, string Delivrance)>> PartiesDelivranceAsync(GesteEnCours geste, int idInstance, CancellationToken ct)
    {
        var l = new List<(DateTime?, string)>();
        await using var r = await geste.LireAsync("""
            SELECT PRT_DATE_ACTE, ISNULL(PRT_DELIVRANCE, '') FROM v2.PARTIE WHERE PRT_ID_INSTN = @i AND LEFT(PRT_QUALIF_PARTIE, 1) = 'F'
            ORDER BY PRT_NUM_ORDRE, PRT_ID_PRT
            """, ct, new SqlParameter("@i", idInstance));
        while (await r.ReadAsync(ct)) l.Add((FormeLigne.DateDe(r, "PRT_DATE_ACTE"), r.GetString(1)));
        return l;
    }

    // ------------------------------------------------------------------ 2. LES APPELS D'AFFAIRE

    private sealed record AppelLu(int Id, DateTime? Date, string Heure, string Chambre, string Classement, string CodePlumitif, bool Decision,
                                  string HeureAppel = "", string Commentaire = "");

    /// <summary>Les appels de l'instance dans l'ordre de RIG v2 (Instance.ListeAppelAffaire, Instance.cs:1900-1915 : par date d'audience).</summary>
    private static async Task<List<AppelLu>> AppelsAsync(GesteEnCours geste, int idInstance, CancellationToken ct)
    {
        var colA = await RelancesRsurv.ColonnesAsync(geste, "pcol.AppelAffaire", ct);
        var colC = await RelancesRsurv.ColonnesAsync(geste, "pcol.Audience", ct);
        var colD = await RelancesRsurv.ColonnesAsync(geste, "v2.DECISION_JUDICIAIRE", ct);
        string A(string c) => colA.Contains(c) ? "aa." + c : "NULL";
        string C(string c) => colC.Contains(c) ? "a." + c : "NULL";
        var decision = colD.Contains("DCJDC_ID_APPAF_PRONONCER") && colD.Contains("DCJDC_ID_APPAF_DELIBERER")
            ? "CONVERT(bit, CASE WHEN EXISTS (SELECT 1 FROM v2.DECISION_JUDICIAIRE AS d WHERE d.DCJDC_ID_APPAF_PRONONCER = aa.Id OR d.DCJDC_ID_APPAF_DELIBERER = aa.Id) THEN 1 ELSE 0 END)"
            : "CONVERT(bit, 0)";
        var l = new List<AppelLu>();
        await using var r = await geste.LireAsync($"""
            SELECT aa.Id, a.DateAudience, {C("Heure")} AS Heure, {C("Chambre")} AS Chambre, {A("TypeClassement")} AS Classement,
                   {A("CodePlumitif")} AS Plumitif, {decision} AS Decision, {A("HeureAppel")} AS HeureAppel,
                   {A("NoteAudience")} AS Note
            FROM pcol.AppelAffaire AS aa JOIN pcol.Audience AS a ON a.Id = aa.IdAudience
            WHERE aa.IdInstance = @i ORDER BY a.DateAudience, {C("Heure")}, aa.NumeroOrdre, aa.Id
            """, ct, new SqlParameter("@i", idInstance));
        while (await r.ReadAsync(ct))
            l.Add(new(r.GetInt32(0), FormeLigne.DateDe(r, "DateAudience"), FormeLigne.Texte(r, "Heure"), FormeLigne.Texte(r, "Chambre"),
                      FormeLigne.Texte(r, "Classement"), FormeLigne.Texte(r, "Plumitif"), r["Decision"] is true, FormeLigne.Texte(r, "HeureAppel"),
                      FormeLigne.Texte(r, "Note")));
        return l;
    }

    /// <summary>Un appel est futur quand son audience n'est pas passee (AudienceCabinet.ModeAudienceCabinet : date sans heure a venir,
    /// ou date+heure non atteinte) ; meme regle que la fiche (LecteurInstanceJudiciaire.AppelsAsync).</summary>
    internal static bool Futur(DateTime? date, string heure, DateTime maintenant)
        => date is { } d && (heure.Length == 5 && TimeSpan.TryParse(heure + ":00", CultureInfo.InvariantCulture, out var h)
            ? d.Date.Add(h) > maintenant : d.Date >= maintenant.Date);

    private static async Task AppelAsync(GesteEnCours geste, Cible i, Dictionary<string, string> s, Plan plan, List<ChampEnErreur> erreurs,
                                         CancellationToken ct)
    {
        const string S = SectionAppels;
        if (!s.Keys.Any(k => k != ChampSupprimerAppel || Coche(s, k))) return;
        if (i.TypeInstance is "IP" or "DD")
        {
            erreurs.Add(Erreur(S, ChampDateAudience, "Une injonction de payer ou une instance DD n'a pas d'appel d'affaire dans RIG v2."));
            return;
        }
        var appels = await AppelsAsync(geste, i.Id, ct);
        var rang = Rang(s, ChampNumAppel, appels.Count);
        if (rang == -1) { erreurs.Add(Erreur(S, ChampNumAppel, $"L'instance {i.Role} n'a pas d'appel n° {s[ChampNumAppel]}.")); return; }
        var role = i.Role;
        // L'heure d'appel (« H. appel », ULTHeureAppel, OPE_APP_AFFAIRE_AUDIENCE.Designer.cs:190 ; APPAF_HEURE_APPEL varchar(5)) et le
        // commentaire pour l'audience (ULTCommAudience, :150 ; APPAF_NOTE_AUDIENCE varchar(4000)) : saisis sur l'appel (Link, :147-149).
        var n0 = erreurs.Count;
        var heureAppel = s.GetValueOrDefault(ChampHeureAppel, "");
        if (heureAppel.Length > 0 && (heureAppel.Length != 5 || !TimeSpan.TryParse(heureAppel + ":00", CultureInfo.InvariantCulture, out _)))
            erreurs.Add(Erreur(S, ChampHeureAppel, $"« {ChampHeureAppel} » : heure illisible ({heureAppel}), au format 14:30."));
        var commentaire = s.GetValueOrDefault(ChampCommentaireAudience, "");
        if (commentaire.Length > 4000)
            erreurs.Add(Erreur(S, ChampCommentaireAudience, $"« {ChampCommentaireAudience} » : 4000 caractères au plus ({commentaire.Length} saisis)."));
        if (rang is { } k)
        {
            var a = appels[k - 1];
            if (!Coche(s, ChampSupprimerAppel))
            {
                // Un appel existant : RIG v2 n'en change pas l'audience (APPAF_ID_ADNC fixe, ultToolBarSwitchMode inactif, :150) et montre
                // l'appel passe en lecture seule (:152-158) ; sur un prochain appel, l'heure d'appel, le commentaire et le type de classement
                // (ULTCBTypeClassement.Link, :148) se modifient.
                if (s.ContainsKey(ChampDateAudience) || s.ContainsKey(ChampChambre) || s.ContainsKey(ChampHeure))
                {
                    erreurs.Add(Erreur(S, ChampDateAudience, "L'audience d'un appel existant ne change pas : supprimez ce prochain appel (case « Supprimer l'appel ») et saisissez le nouveau sans n°."));
                    return;
                }
                if (!Futur(a.Date, a.Heure, geste.Maintenant))
                {
                    erreurs.Add(Erreur(S, ChampNumAppel, $"L'appel n° {k} est passé : RIG v2 le montre en lecture seule, il ne se modifie plus."));
                    return;
                }
                var classementModifie = s.TryGetValue(ChampTypeClassement, out var tc) ? Code(tc) : a.Classement;
                if (classementModifie.Length == 0) erreurs.Add(Erreur(S, ChampTypeClassement, CreationV2.Obligatoire(ChampTypeClassement)));
                else if (classementModifie != a.Classement
                         && !await ExisteAsync(geste, "v2.TYPE_CLASSEMENT", "R_TYPECLASSE_VALEUR", classementModifie, ct, "R_TYPECLASSE_UTILISABLE_SAISIE"))
                    erreurs.Add(Erreur(S, ChampTypeClassement, $"« {ChampTypeClassement} » : « {classementModifie} » n'est pas un type de classement proposé à la saisie (table TYPE_CLASSEMENT)."));
                if (erreurs.Count > n0) return;
                var majAppel = new Dictionary<string, object?>();
                if (classementModifie != a.Classement) majAppel["TypeClassement"] = classementModifie;
                if (s.ContainsKey(ChampHeureAppel) && heureAppel != a.HeureAppel) majAppel["HeureAppel"] = Nul(heureAppel);
                if (s.ContainsKey(ChampCommentaireAudience) && commentaire != a.Commentaire) majAppel["NoteAudience"] = Nul(commentaire);
                if (majAppel.Count == 0) return;
                plan.Actions.Add(async (g, e, c) =>
                {
                    await MettreAJourAsync(g, "pcol.AppelAffaire", "Id", a.Id, majAppel, c);
                    e.Precisions.Add($"appel n° {k} modifié");
                    e.Traces.Add(new("affaire", $"l'appel n° {k} de l'instance {role}", a.Id.ToString(CultureInfo.InvariantCulture), "a modifie",
                        new { TypeClassement = a.Classement, a.HeureAppel, Commentaire = a.Commentaire },
                        new { TypeClassement = classementModifie, HeureAppel = s.ContainsKey(ChampHeureAppel) ? heureAppel : a.HeureAppel,
                              Commentaire = s.ContainsKey(ChampCommentaireAudience) ? commentaire : a.Commentaire }));
                });
                return;
            }
            if (!Futur(a.Date, a.Heure, geste.Maintenant) || a.CodePlumitif.Length > 0 || a.Decision)
            {
                erreurs.Add(Erreur(S, ChampNumAppel, $"L'appel n° {k} n'est pas un prochain appel sans résultat ni décision : il ne se supprime pas ici."));
                return;
            }
            plan.AppelsChanges = true;
            plan.Actions.Add(async (g, e, c) =>
            {
                await g.EcrireAsync("DELETE FROM pcol.AppelAffaire WHERE Id = @id", c, new SqlParameter("@id", a.Id));
                e.Precisions.Add($"appel n° {k} supprimé");
                e.Traces.Add(new("affaire", $"l'appel n° {k} de l'instance {role}", a.Id.ToString(CultureInfo.InvariantCulture), "a supprime",
                    new { Date = FormeLigne.DateFiche(a.Date), a.Heure, a.Chambre, a.Classement }, null));
            });
            return;
        }
        if (Coche(s, ChampSupprimerAppel)) { erreurs.Add(Erreur(S, ChampNumAppel, $"« {ChampNumAppel} » : indiquez l'appel à supprimer.")); return; }
        if (i.Xaff && !appels.Any(a => Futur(a.Date, a.Heure, geste.Maintenant)))
        {
            erreurs.Add(Erreur(S, ChampDateAudience, XaffSansEtape("prochain appel", "PROC_XAFF.cs:112-116")));
            return;
        }

        var dateSaisie = s.GetValueOrDefault(ChampDateAudience, "");
        var chambre = Code(s.GetValueOrDefault(ChampChambre, ""));
        var heure = s.GetValueOrDefault(ChampHeure, "");
        var classement = Code(s.GetValueOrDefault(ChampTypeClassement, ""));
        DateTime? date = null;
        if (dateSaisie.Length == 0) erreurs.Add(Erreur(S, ChampDateAudience, CreationV2.Obligatoire(ChampDateAudience)));
        else if ((date = CreationV2.Date(dateSaisie)) is null) erreurs.Add(Erreur(S, ChampDateAudience, $"« {ChampDateAudience} » : date illisible ({dateSaisie})."));
        if (chambre.Length == 0) erreurs.Add(Erreur(S, ChampChambre, CreationV2.Obligatoire(ChampChambre)));
        if (classement.Length == 0) erreurs.Add(Erreur(S, ChampTypeClassement, CreationV2.Obligatoire(ChampTypeClassement)));
        else if (!await ExisteAsync(geste, "v2.TYPE_CLASSEMENT", "R_TYPECLASSE_VALEUR", classement, ct, "R_TYPECLASSE_UTILISABLE_SAISIE"))
            erreurs.Add(Erreur(S, ChampTypeClassement, $"« {ChampTypeClassement} » : « {classement} » n'est pas un type de classement proposé à la saisie (table TYPE_CLASSEMENT)."));
        if (heure.Length > 0 && (heure.Length != 5 || !TimeSpan.TryParse(heure + ":00", CultureInfo.InvariantCulture, out _)))
            erreurs.Add(Erreur(S, ChampHeure, $"« {ChampHeure} » : heure illisible ({heure}), au format 14:30."));
        if (erreurs.Count > n0 || date is null) return;

        // L'audience : celles de la chambre ce jour-la (EcrivainRetourAudience.AudiencesDuJourAsync), l'heure departage.
        var audiences = await AudiencesAsync(geste, date.Value, chambre, ct);
        var retenues = heure.Length == 0 ? audiences : audiences.Where(x => x.Heure == heure).ToList();
        if (audiences.Count == 0)
        {
            erreurs.Add(Erreur(S, ChampDateAudience, $"Aucune audience de la chambre {chambre} le {FormeLigne.Date(date)} : vous devez renseigner une audience existante (OPE_APP_AFFAIRE_AUDIENCE)."));
            return;
        }
        if (retenues.Count != 1)
        {
            erreurs.Add(Erreur(S, ChampHeure, retenues.Count == 0
                ? $"La chambre {chambre} n'a pas d'audience à {heure} le {FormeLigne.Date(date)} (heures : {string.Join(", ", audiences.Select(x => x.Heure))})."
                : $"La chambre {chambre} a {retenues.Count} audiences le {FormeLigne.Date(date)} : précisez l'heure ({string.Join(", ", retenues.Select(x => x.Heure))})."));
            return;
        }
        var audience = retenues[0];
        plan.AppelsChanges = true;
        plan.Actions.Add(async (g, e, c) =>
        {
            int? composition = null;
            if (await RelancesRsurv.Scalaire(g, "SELECT OBJECT_ID(N'v2.COMPOSITION')", c) is not (null or DBNull))
            await using (var r = await g.LireAsync("""
                SELECT (SELECT COUNT(*) FROM v2.COMPOSITION WHERE CMPST_ID_ADNC = @a) AS N, (SELECT MIN(CMPST_ID_CMAUD) FROM v2.COMPOSITION WHERE CMPST_ID_ADNC = @a) AS C
                """, c, new SqlParameter("@a", audience.Id)))
                if (await r.ReadAsync(c) && Convert.ToInt32(r["N"], CultureInfo.InvariantCulture) == 1)
                    composition = Convert.ToInt32(r["C"], CultureInfo.InvariantCulture);
            var libelle = $"audience du {FormeLigne.Date(date)}{(audience.Heure.Length > 0 ? " à " + audience.Heure : "")} (chambre {chambre})";
            var trace = await EcrivainRetourAudience.InsererAppelAsync(g, i.Id, role, appels.Count + 1, audience.Id, composition, classement, libelle, c);
            e.Traces.Add(trace);
            if (heureAppel.Length > 0 || commentaire.Length > 0)
                await MettreAJourAsync(g, "pcol.AppelAffaire", "Id", int.Parse(trace.IdObjet!, CultureInfo.InvariantCulture),
                    new Dictionary<string, object?> { ["HeureAppel"] = Nul(heureAppel), ["NoteAudience"] = Nul(commentaire) }, c);
            e.Precisions.Add($"appel ajouté à l'{libelle}{(heureAppel.Length > 0 ? $", appelé à {heureAppel}" : "")}");
        });
    }

    private static async Task<List<(int Id, string Heure)>> AudiencesAsync(GesteEnCours geste, DateTime jour, string chambre, CancellationToken ct)
    {
        var col = await RelancesRsurv.ColonnesAsync(geste, "pcol.Audience", ct);
        var l = new List<(int, string)>();
        if (!col.Contains("Chambre")) return l;
        var audience = col.Contains("EstAudience") ? " AND EstAudience = 1" : "";
        await using var r = await geste.LireAsync($"""
            SELECT Id, ISNULL(Heure, '') FROM pcol.Audience
            WHERE DateAudience >= @j AND DateAudience < DATEADD(day, 1, @j) AND Chambre = @c{audience} ORDER BY Heure, Id
            """, ct, new SqlParameter("@j", jour.Date), new SqlParameter("@c", chambre));
        while (await r.ReadAsync(ct)) l.Add((r.GetInt32(0), r.GetString(1)));
        return l;
    }

    /// <summary>Instance.Sauve (:3937-3942, :4024-4049) : les appels renumerotes dans l'ordre des audiences, la premiere audience = celle du
    /// premier appel.</summary>
    private static async Task AppelsRenumerotesAsync(GesteEnCours geste, int idInstance, CancellationToken ct)
    {
        var appels = await AppelsAsync(geste, idInstance, ct);
        var ordres = new Dictionary<int, int>();
        await using (var r = await geste.LireAsync("SELECT Id, NumeroOrdre FROM pcol.AppelAffaire WHERE IdInstance = @i", ct,
                         new SqlParameter("@i", idInstance)))
            while (await r.ReadAsync(ct)) ordres[r.GetInt32(0)] = Convert.ToInt32(r[1], CultureInfo.InvariantCulture);
        foreach (var (a, n) in appels.Select((a, n) => (a, n + 1)))
            if (ordres.GetValueOrDefault(a.Id) != n)
                await geste.EcrireAsync("UPDATE pcol.AppelAffaire SET NumeroOrdre = @o WHERE Id = @id", ct,
                    new SqlParameter("@o", (short)(n + 100)), new SqlParameter("@id", a.Id));
        foreach (var (a, n) in appels.Select((a, n) => (a, n + 1)))
            if (ordres.GetValueOrDefault(a.Id) != n)
                await geste.EcrireAsync("UPDATE pcol.AppelAffaire SET NumeroOrdre = @o WHERE Id = @id", ct,
                    new SqlParameter("@o", (short)n), new SqlParameter("@id", a.Id));
        if (appels.FirstOrDefault()?.Date is { } premiere && (await RelancesRsurv.ColonnesAsync(geste, "v2.INSTANCE", ct)).Contains("INSTN_PREMIERE_AUDIENCE"))
            await geste.EcrireAsync("""
                UPDATE v2.INSTANCE SET INSTN_PREMIERE_AUDIENCE = @d WHERE INSTN_ID_INSTN = @i AND (INSTN_PREMIERE_AUDIENCE IS NULL OR INSTN_PREMIERE_AUDIENCE <> @d)
                """, ct, new SqlParameter("@d", premiere), new SqlParameter("@i", idInstance));
    }

    // ------------------------------------------------------------------ 3. LA DECISION JUDICIAIRE

    private sealed record DecisionLue(int Id, string Type, DateTime? DatePrevue, DateTime? Date, string Sens, string Minute, int EtatRedaction,
                                      string MesureEnregistree, int? Juge = null, int? Greffier = null, string NumeroSource = "");

    private static async Task<List<DecisionLue>> DecisionsAsync(GesteEnCours geste, int idInstance, CancellationToken ct)
    {
        var col = await RelancesRsurv.ColonnesAsync(geste, "v2.DECISION_JUDICIAIRE", ct);
        string C(string c) => col.Contains(c) ? "d." + c : "NULL";
        var mesure = await RelancesRsurv.Scalaire(geste, "SELECT OBJECT_ID(N'v2.MESURE')", ct) is not (null or DBNull)
                     && (await RelancesRsurv.ColonnesAsync(geste, "v2.MESURE", ct)).Contains("MSINS_ID_DCJDC")
            ? "(SELECT TOP (1) CONVERT(varchar(20), ISNULL(m.MSINS_NUM_MESURE, m.MSINS_ID_MSINS)) FROM v2.MESURE AS m WHERE m.MSINS_ID_DCJDC = d.DCJDC_ID_DCJDC)"
            : "NULL";
        if (mesure != "NULL" && !(await RelancesRsurv.ColonnesAsync(geste, "v2.MESURE", ct)).Contains("MSINS_NUM_MESURE"))
            mesure = mesure.Replace("ISNULL(m.MSINS_NUM_MESURE, m.MSINS_ID_MSINS)", "m.MSINS_ID_MSINS", StringComparison.Ordinal);
        var l = new List<DecisionLue>();
        await using var r = await geste.LireAsync($"""
            SELECT d.DCJDC_ID_DCJDC, d.DCJDC_TYPE_DECISION, d.DCJDC_DATE_PREVUE, d.DCJDC_DATE, {C("DCJDC_SENS_GENERAL")} AS Sens,
                   {C("DCJDC_NUM_REPERTOIRE")} AS Minute, {C("DCJDC_ETAT_REDACTION")} AS Redaction, {mesure} AS Mesure,
                   {C("DCJDC_ID_JUG")} AS Juge, {C("DCJDC_ID_GRASS")} AS Greffier, {C("DCJDC_NUMERO_SOURCE")} AS Source
            FROM v2.DECISION_JUDICIAIRE AS d WHERE d.DCJDC_ID_INSTN = @i ORDER BY d.DCJDC_NUM_ORDRE, d.DCJDC_ID_DCJDC
            """, ct, new SqlParameter("@i", idInstance));
        while (await r.ReadAsync(ct))
            l.Add(new(r.GetInt32(0), FormeLigne.Texte(r, "DCJDC_TYPE_DECISION"), FormeLigne.DateDe(r, "DCJDC_DATE_PREVUE"), FormeLigne.DateDe(r, "DCJDC_DATE"),
                      FormeLigne.Texte(r, "Sens"), FormeLigne.Texte(r, "Minute"),
                      int.TryParse(FormeLigne.Texte(r, "Redaction"), NumberStyles.None, CultureInfo.InvariantCulture, out var e) ? e : 0, FormeLigne.Texte(r, "Mesure"),
                      r["Juge"] is DBNull ? null : Convert.ToInt32(r["Juge"], CultureInfo.InvariantCulture),
                      r["Greffier"] is DBNull ? null : Convert.ToInt32(r["Greffier"], CultureInfo.InvariantCulture), FormeLigne.Texte(r, "Source")));
        return l;
    }

    /// <summary>Le type de decision tel que CboTypeDecision_ChangementValeur le lit (null : absent de TYPE_DECISION).</summary>
    private sealed record TypeLu(string Valeur, bool? Accepte, string? Ressort, string? AvantDireDroit, string? Contradictoire, bool? Publique,
                                 bool? DebatPublic, bool Piece, string? Nature, string? Deposant, string? NomDeposant, string NumMinute,
                                 bool AvecRedaction = true, string ParametreEdition = "");

    private static async Task<TypeLu?> TypeAsync(GesteEnCours geste, string type, CancellationToken ct)
    {
        var col = await RelancesRsurv.ColonnesAsync(geste, "v2.TYPE_DECISION", ct);
        string C(string c) => col.Contains(c) ? c : "NULL";
        await using var r = await geste.LireAsync($"""
            SELECT R_TYPEDECISI_VALEUR, {C("R_TYPEDECISI_ACCEPTE")} AS Accepte, {C("R_TYPEDECISI_RESSORT")} AS Ressort,
                   {C("R_TYPEDECISI_AVANT_DIRE_DROIT")} AS AvantDire, {C("R_TYPEDECISI_CONTRADICTOIRE")} AS Contra, {C("R_TYPEDECISI_DECISION_PUBLIQUE")} AS Pub,
                   {C("R_TYPEDECISI_DEBAT_PUBLIC")} AS Debat, {C("R_TYPEDECISI_AVEC_PIECE_NUMERISE")} AS Piece, {C("R_TYPEDECISI_NATURE_DOC_GED")} AS Nature,
                   {C("R_TYPEDECISI_TYPE_DEPOSANT_GED")} AS Deposant, {C("R_TYPEDECISI_NOM_DEPOSANT_GED")} AS NomDep, {C("R_TYPEDECISI_NUM_REPERTOIRE")} AS Minute,
                   {C("R_TYPEDECISI_DECISION_AVEC_REDACTION")} AS Redaction, {C("R_TYPEDECISI_PARAMETRE_EDITION")} AS Edition
            FROM v2.TYPE_DECISION WHERE R_TYPEDECISI_VALEUR = @t
            """, ct, new SqlParameter("@t", type));
        if (!await r.ReadAsync(ct)) return null;
        string? T(string c) => r[c] switch { DBNull => null, bool b => b ? "1" : "0", var x => Convert.ToString(x, CultureInfo.InvariantCulture) is { Length: > 0 } s ? s : null };
        bool? B(string c) => r[c] switch { bool b => b, DBNull => null, var x => Convert.ToInt32(x, CultureInfo.InvariantCulture) != 0 };
        return new TypeLu(FormeLigne.Texte(r, "R_TYPEDECISI_VALEUR"), B("Accepte"), T("Ressort"), T("AvantDire"), T("Contra"), B("Pub"), B("Debat"),
                          B("Piece") == true, T("Nature"), T("Deposant"), T("NomDep"), T("Minute") ?? "", B("Redaction") != false, T("Edition") ?? "");
    }

    /// <summary>Le type est-il de la liste du code affaire (CODE_AFFAIRE.GetLstCodesTypesDecisionsPossible, OUI puis NON) ?</summary>
    private static async Task<bool> TypePermisAsync(GesteEnCours geste, string codeAffaire, string type, CancellationToken ct)
    {
        var col = await RelancesRsurv.ColonnesAsync(geste, "v2.CODE_AFFAIRE", ct);
        if (!col.Contains("R_CODEAFFAIR_TYPE_DECISION_OUI") || !col.Contains("R_CODEAFFAIR_TYPE_DECISION_NON")) return true;
        string oui = "", non = "";
        await using (var r = await geste.LireAsync("SELECT R_CODEAFFAIR_TYPE_DECISION_OUI, R_CODEAFFAIR_TYPE_DECISION_NON FROM v2.CODE_AFFAIRE WHERE R_CODEAFFAIR_VALEUR = @c",
                         ct, new SqlParameter("@c", codeAffaire)))
            if (await r.ReadAsync(ct)) { oui = FormeLigne.Texte(r, "R_CODEAFFAIR_TYPE_DECISION_OUI"); non = FormeLigne.Texte(r, "R_CODEAFFAIR_TYPE_DECISION_NON"); }
        var p = EcrivainInjonctionsDePayer.TypesDecision(oui);
        var n = EcrivainInjonctionsDePayer.TypesDecision(non);
        return (p is null || p.IsMatch(type)) && (n is null || !n.IsMatch(type));
    }

    private static async Task DecisionAsync(GesteEnCours geste, Cible i, Dictionary<string, string> s, Plan plan, List<ChampEnErreur> erreurs,
                                            CancellationToken ct)
    {
        const string S = SectionDecision;
        if (!s.Keys.Any(k => !Cases.Contains(k) || Coche(s, k))) return;
        var decisions = await DecisionsAsync(geste, i.Id, ct);
        var rang = Rang(s, ChampNumDecision, decisions.Count);
        if (rang == -1) { erreurs.Add(Erreur(S, ChampNumDecision, $"L'instance {i.Role} n'a pas de décision n° {s[ChampNumDecision]}.")); return; }
        var cible = rang is { } k ? decisions[k - 1] : null;
        var role = i.Role;
        if (Coche(s, ChampSupprimerDecision))
        {
            if (cible is null) { erreurs.Add(Erreur(S, ChampNumDecision, $"« {ChampNumDecision} » : indiquez la décision à supprimer.")); return; }
            if (cible.MesureEnregistree.Length > 0)
            {
                erreurs.Add(Erreur(S, ChampSupprimerDecision, "Une Mesure est liée à la Décision Judiciaire que vous souhaitez modifier.\r\n"
                    + $"Veuillez vous rendre en XXMESURE afin de supprimer la Mesure n°{cible.MesureEnregistree}"));
                return;
            }
            if (cible.Minute.Length > 0)
            {
                erreurs.Add(Erreur(S, ChampSupprimerDecision, $"La décision n° {rang} porte le n° de minute {cible.Minute} : elle se supprime par la rédaction (REDA), qui rend le numéro."));
                return;
            }
            plan.Actions.Add(async (g, e, c) =>
            {
                await g.EcrireAsync("DELETE FROM v2.DECISION_JUDICIAIRE WHERE DCJDC_ID_DCJDC = @id", c, new SqlParameter("@id", cible.Id));
                e.Precisions.Add($"décision n° {rang} supprimée");
                e.Traces.Add(new("affaire", $"la décision n° {rang} de l'instance {role}", cible.Id.ToString(CultureInfo.InvariantCulture), "a supprime",
                    new { cible.Type, DatePrevue = FormeLigne.DateFiche(cible.DatePrevue) }, null));
            });
            return;
        }
        if (cible is null && i.Xaff && decisions.Count == 0)
        {
            erreurs.Add(Erreur(S, ChampTypeDecision, XaffSansEtape("décision judiciaire", "PROC_XAFF.cs:120-126")));
            return;
        }
        if (cible is null && i.TypeInstance == "IP" && decisions.Count > 0)
        {
            erreurs.Add(Erreur(S, ChampNumDecision, "Une injonction de payer n'a qu'une décision dans RIG v2 : modifiez-la par son n°."));
            return;
        }
        var n0 = erreurs.Count;
        var type = Code(s.TryGetValue(ChampTypeDecision, out var ts) ? ts : cible?.Type ?? "");
        TypeLu? lu = null;
        if (type.Length == 0) erreurs.Add(Erreur(S, ChampTypeDecision, CreationV2.Obligatoire(ChampTypeDecision)));
        else if ((lu = await TypeAsync(geste, type, ct)) is null || !await TypePermisAsync(geste, i.CodeAffaire, type, ct))
            erreurs.Add(Erreur(S, ChampTypeDecision, $"« {ChampTypeDecision} » : « {type} » n'est pas un type de décision du code affaire {i.CodeAffaire}."));
        var datePrevue = cible?.DatePrevue;
        if (s.TryGetValue(ChampDatePrevue, out var dp))
        {
            if (cible is not null && cible.Minute.Length > 0 && CreationV2.Date(dp) != cible.DatePrevue)
                erreurs.Add(Erreur(S, ChampDatePrevue, $"La décision n° {rang} porte le n° de minute {cible.Minute} : sa date prévue ne se modifie plus."));
            else if (dp.Length == 0) datePrevue = null;
            else if (CreationV2.Date(dp) is { } d) datePrevue = d;
            else erreurs.Add(Erreur(S, ChampDatePrevue, $"« {ChampDatePrevue} » : date illisible ({dp})."));
        }
        var sens = Code(s.TryGetValue(ChampSensGeneral, out var sg) ? sg : cible?.Sens ?? "");
        if (sens.Length > 0 && !await ExisteAsync(geste, "v2.SENS_GENERAL", "R_SENSGENERA_VALEUR", sens, ct))
            erreurs.Add(Erreur(S, ChampSensGeneral, $"« {ChampSensGeneral} » : « {sens} » n'est pas un sens général de la table SENS_GENERAL."));
        // Le juge et le greffier de la decision (OperationJuge, OperationGreffier ; DCJDC_ID_JUG et DCJDC_ID_GRASS poses a la sauvegarde,
        // OPE_PREP_DECISION.cs:452-464) : un juge et un greffier assermente actifs, par leur abrege ; vides, ils sont retires.
        var juge = cible?.Juge;
        var greffier = cible?.Greffier;
        if (s.TryGetValue(ChampJuge, out var js))
        {
            if (js.Length == 0) juge = null;
            else if (await IdParAbregeAsync(geste, "v2.JUGE", "JUG_ID_JUG", "JUG_ABREGE", "JUG_ACTIF", Code(js), ct) is { } idJuge) juge = idJuge;
            else erreurs.Add(Erreur(S, ChampJuge, $"« {ChampJuge} » : « {Code(js)} » n'est pas un juge actif (table JUGE)."));
        }
        if (s.TryGetValue(ChampGreffier, out var gs))
        {
            if (gs.Length == 0) greffier = null;
            else if (await IdParAbregeAsync(geste, "ref.GreffierAssermente", "Id", "Abrege", "EstActif", Code(gs), ct) is { } idGreffier)
                greffier = idGreffier;
            else erreurs.Add(Erreur(S, ChampGreffier, $"« {ChampGreffier} » : « {Code(gs)} » n'est pas un greffier assermenté actif (table GREFFIER_ASSERMENTE)."));
        }
        // « Relancer les éditions » (chkRelancerEditions, visible sur une decision existante dont le type a une edition, :289-291 ;
        // DoGenererLesDemandesEditions, :468-495 : une decision existante n'a d'editions que relancees).
        var relancer = Coche(s, ChampRelancerEditions);
        if (relancer && cible is null)
            erreurs.Add(Erreur(S, ChampRelancerEditions, "Une décision neuve reçoit ses éditions : « Relancer les éditions » vaut pour une décision existante, par son n°."));
        // La piece scannee (OPE_SCAN, « Import. » : un document oceriser ; lot 60 du plan-0b5d53ce) : RIG v2 ne l'offre que sur une decision
        // NEUVE dont le type porte une piece numerisee (RefreshOperationScan, OPE_PREP_DECISION.cs:1069-1079) ; le document se controle comme
        // au suivi des IP (EcrivainSuiviIp.DocumentScanneAsync : present, PDF, libre, pas deja en attente).
        EcrivainSuiviIp.DocumentScanne? piece = null;
        if (s.GetValueOrDefault(ChampPieceDecision, "").Trim() is { Length: > 0 } numeroPiece)
        {
            if (cible is not null)
                erreurs.Add(Erreur(S, ChampPieceDecision, $"La pièce numérisée se joint à une décision neuve (RIG v2 ne propose la numérisation qu'à la création) : laissez « {ChampNumDecision} » vide."));
            else
            {
                var (doc, refusDoc) = await EcrivainSuiviIp.DocumentScanneAsync(geste, numeroPiece, ct);
                if (doc is null) erreurs.Add(Erreur(S, ChampPieceDecision, refusDoc!));
                piece = doc;
            }
        }
        // Le ressort (ultCBRessort, OPE_PREP_DECISION.cs:309), un chiffre ; vide, celui du type (:865-869).
        var ressort = Code(s.GetValueOrDefault(ChampRessort, ""));
        if (ressort.Length > 0 && !(ressort.Length == 1 && char.IsAsciiDigit(ressort[0])))
            erreurs.Add(Erreur(S, ChampRessort, $"« {ChampRessort} » : « {ressort} » n'est pas un code de ressort (un chiffre)."));
        var editionDecision = s.GetValueOrDefault(ChampEditionDecision, "").Trim();
        if (editionDecision.Length > 0 && editionDecision is not (EditionOrdonnance or EditionCodeBarre or EditionAucune))
            erreurs.Add(Erreur(S, ChampEditionDecision, $"« {ChampEditionDecision} » : « {EditionOrdonnance} », « {EditionCodeBarre} » ou « {EditionAucune} »."));
        else if (editionDecision.Length > 0 && cible is not null)
            erreurs.Add(Erreur(S, ChampEditionDecision, $"« {ChampEditionDecision} » vaut pour une décision neuve ; pour une décision existante, cochez « {ChampRelancerEditions} »."));
        var recours = await RecoursAsync(geste, i, cible, rang, s, erreurs, ct);
        if (erreurs.Count > n0 || lu is null) return;
        if (piece is not null && !lu.Piece)
        {
            erreurs.Add(Erreur(S, ChampPieceDecision, $"Le type de décision {type} ne porte pas de pièce numérisée (TYPE_DECISION) : RIG v2 n'offre pas la numérisation pour ce type."));
            return;
        }
        if (editionDecision == EditionOrdonnance && lu.ParametreEdition.Length == 0)
        {
            erreurs.Add(Erreur(S, ChampEditionDecision, $"Le type de décision {type} n'a pas d'ordonnance à éditer (TYPE_DECISION, paramètre d'édition)."));
            return;
        }
        if (relancer && lu.ParametreEdition.Length == 0)
        {
            erreurs.Add(Erreur(S, ChampRelancerEditions, $"Le type de décision {type} n'a pas d'édition (TYPE_DECISION, paramètre d'édition) : rien à relancer."));
            return;
        }
        // IP et RP : le sens general suit le type (:817-841) quand l'agent ne le saisit pas.
        if (!s.ContainsKey(ChampSensGeneral) && i.TypeInstance is "IP" or "RP" && (cible is null || cible.Type != type))
            sens = lu.Accepte is null ? "" : lu.Accepte.Value ? "ACCTT" : "REJTT";
        // Une decision neuve d'un type sans redaction recoit le juge principal de l'instance (Instance_JugeInstanceChanged, :1245-1251).
        if (cible is null && !s.ContainsKey(ChampJuge) && !lu.AvecRedaction) juge = await JugePrincipalAsync(geste, i.Id, ct);

        if (cible is not null)
        {
            if (cible.Type != type && cible.EtatRedaction >= 3 && (await TypeAsync(geste, cible.Type, ct))?.NumMinute != lu.NumMinute)
            {
                erreurs.Add(Erreur(S, ChampTypeDecision, "Le type de numéro de minute de la nouvelle décision est différent de celui de l'ancienne décision. \r\n"
                    + "Vous devez annuler la validation greffe pour pouvoir changer le type de décision à l'aide du processus REDA."));
                return;
            }
            var change = ressort.Length > 0 || !(cible.Type == type && cible.DatePrevue == datePrevue && cible.Sens == sens && cible.Juge == juge && cible.Greffier == greffier);
            if (!change && !relancer && recours is null) return;
            var maj = new Dictionary<string, object?>
            {
                ["DCJDC_TYPE_DECISION"] = type, ["DCJDC_DATE_PREVUE"] = datePrevue, ["DCJDC_SENS_GENERAL"] = Nul(sens), ["DCJDC_ID_JUG"] = juge,
                ["DCJDC_ID_GRASS"] = greffier,
            };
            if (ressort.Length > 0) maj["DCJDC_RESSORT"] = ressort;
            if (cible.Type != type)
            {
                // Un autre type change la publicite (:807-809).
                maj["DCJDC_DECISION_PUBLIQUE"] = lu.Publique ?? false;
                maj["DCJDC_DEBAT_PUBLIC"] = lu.DebatPublic ?? false;
            }
            plan.Actions.Add(async (g, e, c) =>
            {
                if (change)
                {
                    await MettreAJourAsync(g, "v2.DECISION_JUDICIAIRE", "DCJDC_ID_DCJDC", cible.Id, maj, c);
                    e.Precisions.Add($"décision n° {rang} modifiée");
                    e.Traces.Add(new("affaire", $"la décision n° {rang} de l'instance {role}", cible.Id.ToString(CultureInfo.InvariantCulture), "a modifie",
                        new { cible.Type, DatePrevue = FormeLigne.DateFiche(cible.DatePrevue), cible.Sens, cible.Juge, cible.Greffier },
                        new { Type = type, DatePrevue = FormeLigne.DateFiche(datePrevue), Sens = sens, Juge = juge, Greffier = greffier }));
                }
                if (relancer)
                {
                    e.DecisionsNeuves.Add((type, cible.NumeroSource, juge, i.TypeInstance));
                    e.Precisions.Add($"éditions de la décision n° {rang} relancées");
                }
                if (recours is not null) await recours(g, e, c);
            });
            return;
        }
        var mesureLiee = await EcrivainMiseAuPointChambres.MesureLieeAsync(geste, type, ct);
        plan.Actions.Add(async (g, e, c) =>
        {
            var creee = await EcrivainMiseAuPointChambres.CreerDecisionAsync(g, i.Id, role, type, datePrevue, mesureLiee, c);
            // CboTypeDecision_ChangementValeur (:807-883) sur une decision neuve, le sens general saisi, le juge et le greffier.
            var maj = new Dictionary<string, object?>
            {
                ["DCJDC_DECISION_PUBLIQUE"] = lu.Publique ?? false, ["DCJDC_DEBAT_PUBLIC"] = lu.DebatPublic ?? false,
                ["DCJDC_AVEC_PIECE_NUMERISE"] = lu.Piece || editionDecision == EditionCodeBarre, // l'agent coche la piece d'un type qui n'en porte pas d'office : OPMAND, 107 fois en MJUD dans RIG_DEV depuis 2025
                ["DCJDC_NATURE_DOC_GED"] = lu.Piece ? lu.Nature : null,
                ["DCJDC_TYPE_DEPOSANT_GED"] = lu.Piece ? lu.Deposant : null, ["DCJDC_NOM_DEPOSANT_GED"] = lu.Piece ? lu.NomDeposant : null,
                ["DCJDC_RESSORT"] = ressort.Length > 0 ? ressort : lu.Ressort ?? "0", ["DCJDC_AVANT_DIRE_DROIT"] = lu.AvantDireDroit ?? "0", ["DCJDC_CONTRADICTOIRE"] = lu.Contradictoire ?? "0",
                ["DCJDC_EXECUTION_PROVISOIRE"] = "0", ["DCJDC_SENS_GENERAL"] = Nul(sens), ["DCJDC_ID_JUG"] = juge, ["DCJDC_ID_GRASS"] = greffier,
                // Le compteur « copies facturées aux intervenants » lie a la decision (nbCopieFactInterv, OPE_PREP_DECISION.cs:301-302), 0 par
                // defaut : RIG_DEV, 6 290 des 6 313 decisions des ordonnances KCC7 depuis 2025 a 0 (lot 3 du plan-2e5c5f29).
                ["DCJDC_NB_COPIE_FACT_INTERV"] = 0,
            };
            await MettreAJourAsync(g, "v2.DECISION_JUDICIAIRE", "DCJDC_ID_DCJDC", creee.Id, maj, c);
            e.DecisionsCreees.Add(creee.Id);
            // Avec sa piece scannee, la decision n'a pas son edition calculee : la piece la remplace (DoGenererLesDemandesEditions,
            // OPE_PREP_DECISION.cs:475, :496-516), posee apres la demande (EditionsAsync).
            if (piece is not null) e.PiecesDecisions.Add((role, creee.NumeroSource, piece));
            else if (editionDecision == EditionCodeBarre || (editionDecision.Length == 0 && lu.ParametreEdition.Length == 0 && lu.Piece && i.TypeInstance != "IP"))
                e.CodesBarresDecisions.Add((type, creee.NumeroSource,
                    $"Code barre de numérisation (Décision : {type}{(datePrevue is { } p ? $" du {p.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}" : "")})"));
            else if (editionDecision != EditionAucune) e.DecisionsNeuves.Add((type, creee.NumeroSource, juge, i.TypeInstance));
            e.Precisions.Add($"décision {type} ajoutée{(datePrevue is null ? "" : $", prévue le {FormeLigne.Date(datePrevue)}")}{(mesureLiee is null ? "" : $", mesure {mesureLiee} jointe")}");
            e.Traces.AddRange(creee.Traces);
        });
    }

    /// <summary>L'identifiant d'une ligne de <paramref name="table"/> par son abrege, active quand la table porte <paramref name="actif"/> ;
    /// null si aucune (ou si la base n'a pas la table ni la colonne de l'abrege).</summary>
    private static async Task<int?> IdParAbregeAsync(GesteEnCours geste, string table, string id, string abrege, string actif, string valeur,
                                                     CancellationToken ct)
    {
        if (await RelancesRsurv.Scalaire(geste, $"SELECT OBJECT_ID(N'{table}')", ct) is null or DBNull) return null;
        var col = await RelancesRsurv.ColonnesAsync(geste, table, ct);
        if (!col.Contains(abrege)) return null;
        var filtre = col.Contains(actif) ? $" AND {actif} = 1" : "";
        await using var r = await geste.LireAsync($"SELECT TOP (1) {id} FROM {table} WHERE {abrege} = @a{filtre} ORDER BY {id}", ct, new SqlParameter("@a", valeur));
        return await r.ReadAsync(ct) ? r.GetInt32(0) : null;
    }

    /// <summary>Le juge principal de l'instance (Instance.ListeJugesInstance, JUGIN_QUALIF_JUGE « PRINC »), null sans lui.</summary>
    private static async Task<int?> JugePrincipalAsync(GesteEnCours geste, int idInstance, CancellationToken ct)
    {
        if (await RelancesRsurv.Scalaire(geste, "SELECT OBJECT_ID(N'v2.INSTANCE_JUGE')", ct) is null or DBNull) return null;
        var col = await RelancesRsurv.ColonnesAsync(geste, "v2.INSTANCE_JUGE", ct);
        if (!col.Contains("JUGIN_QUALIF_JUGE") || !col.Contains("JUGIN_ID_JUG") || !col.Contains("JUGIN_ID_INSTN")) return null;
        await using var r = await geste.LireAsync("""
            SELECT TOP (1) JUGIN_ID_JUG FROM v2.INSTANCE_JUGE WHERE JUGIN_ID_INSTN = @i AND JUGIN_QUALIF_JUGE = 'PRINC' AND JUGIN_ID_JUG IS NOT NULL
            """, ct, new SqlParameter("@i", idInstance));
        return await r.ReadAsync(ct) ? r.GetInt32(0) : null;
    }

    /// <summary>
    /// Une VOIE DE RECOURS ajoutee a une decision existante (OPE_VOIE_RECOURS ; DoPreparationObjetsAfterOperation, OPE_VOIE_RECOURS.cs:408-423 :
    /// ajoutee a la decision des qu'elle a un type ; VoieRecours.CreateVoieRecours, RigMetier\JUDICIAIRE\VoieRecours.cs:74-89, numero
    /// d'ordre suivant et numero source GUID, :51). Les controles de RIG v2 : le type de TYPE_RECOURS proposé à la saisie ; pas de type sur une
    /// IP (:73-79, rien n'est enregistre sans type) ; les controles CNG du type (VerifierTypeRecours, :173-195 ; ControlerSaisie, :200-294 :
    /// CNG_RUBRIQUE_CONTROLE_RIG de la rubrique R_TYPERECOUR_CNG_RUBRIQUE -- valeur exacte ou debut, sinon obligatoire ou interdite --, message
    /// « CNGRC_MESSAGE synonyme du type », en erreur sur une voie neuve). Puis l'evenement de creation du type (R_TYPERECOUR_CODE_EVE_PRO_CREA,
    /// :141-160 : un evenement survenu date du jour, son futur lie et ses editions).
    /// </summary>
    private static async Task<Func<GesteEnCours, Ecrits, CancellationToken, Task>?> RecoursAsync(GesteEnCours geste, Cible i, DecisionLue? cible,
        int? rang, Dictionary<string, string> s, List<ChampEnErreur> erreurs, CancellationToken ct)
    {
        const string S = SectionDecision;
        var zones = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["TYPE_RECOURS"] = ChampTypeRecours, ["JURIDICTION_EXTERIEURE"] = ChampJuridictionExterieure, ["QUALIF_JURIDICTION"] = ChampQualifJuridiction,
            ["CODE_ACTE_PROCE"] = ChampCodeActeRecours, ["DATE_ACTE"] = ChampDateActeRecours, ["AUTEUR_ACTE"] = ChampAuteurActe, ["TEXTE_ACTE"] = ChampTexteActe,
            ["DATE_RECEPTION"] = ChampReceptionRecours, ["DATE_ENVOI"] = ChampEnvoiRecours, ["DATE_DECISION"] = ChampDateDecisionRecours,
            ["SENS_GENERAL"] = ChampSensRecours, ["TEXTE_RECOURS"] = ChampTexteRecours,
        };
        if (!zones.Values.Any(z => s.TryGetValue(z, out var v) && v.Length > 0)) return null;
        if (i.TypeInstance == "IP")
        {
            erreurs.Add(Erreur(S, ChampTypeRecours, "RIG v2 ne saisit pas le type de recours d'une injonction de payer : sans type, la voie de recours n'est pas enregistrée."));
            return null;
        }
        if (cible is null)
        {
            erreurs.Add(Erreur(S, ChampNumDecision, "Une voie de recours s'ajoute à une décision existante : indiquez son n°."));
            return null;
        }
        var n0 = erreurs.Count;
        string Saisi(string champ) => s.GetValueOrDefault(champ, "").Trim();
        var type = Code(Saisi(ChampTypeRecours));
        if (type.Length == 0) { erreurs.Add(Erreur(S, ChampTypeRecours, CreationV2.Obligatoire(ChampTypeRecours))); return null; }
        string synonyme = type, rubrique = "", codeEve = "";
        var colT = await RelancesRsurv.ColonnesAsync(geste, "v2.TYPE_RECOURS", ct);
        if (colT.Count > 0)
        {
            string T(string c) => colT.Contains(c) ? c : "NULL";
            var utilisable = colT.Contains("R_TYPERECOUR_UTILISABLE_SAISIE") ? " AND R_TYPERECOUR_UTILISABLE_SAISIE = 1" : "";
            await using var r = await geste.LireAsync($"""
                SELECT {T("R_TYPERECOUR_SYNONYME")} AS Syno, {T("R_TYPERECOUR_CNG_RUBRIQUE")} AS Rub, {T("R_TYPERECOUR_CODE_EVE_PRO_CREA")} AS Eve
                FROM v2.TYPE_RECOURS WHERE R_TYPERECOUR_VALEUR = @t{utilisable}
                """, ct, new SqlParameter("@t", type));
            if (!await r.ReadAsync(ct))
            {
                erreurs.Add(Erreur(S, ChampTypeRecours, $"« {ChampTypeRecours} » : « {type} » n'est pas un type de recours proposé à la saisie (table TYPE_RECOURS)."));
                return null;
            }
            synonyme = FormeLigne.Texte(r, "Syno") is { Length: > 0 } sy ? sy : type;
            rubrique = FormeLigne.Texte(r, "Rub");
            codeEve = FormeLigne.Texte(r, "Eve");
        }
        foreach (var (champ, table, colonne) in new[]
                 {
                     (ChampJuridictionExterieure, "v2.JURIDICTION_EXTERIEURE", "R_JURIDICTIO_VALEUR"), (ChampQualifJuridiction, "v2.QUALIF_JURIDICTION", "R_QUALIFJURI_VALEUR"),
                     (ChampCodeActeRecours, "v2.CODE_ACTE_PROCE", "R_CODEACTEPR_VALEUR"), (ChampSensRecours, "v2.SENS_GENERAL", "R_SENSGENERA_VALEUR"),
                 })
            if (Code(Saisi(champ)) is { Length: > 0 } code && !await ExisteAsync(geste, table, colonne, code, ct))
                erreurs.Add(Erreur(S, champ, $"« {champ} » : « {code} » n'est pas une valeur de la table {table[3..]}."));
        var dates = new Dictionary<string, DateTime?>(StringComparer.Ordinal);
        foreach (var champ in new[] { ChampDateActeRecours, ChampReceptionRecours, ChampEnvoiRecours, ChampDateDecisionRecours })
        {
            var saisie = Saisi(champ);
            if (saisie.Length == 0) dates[champ] = null;
            else if (CreationV2.Date(saisie) is { } d) dates[champ] = d;
            else erreurs.Add(Erreur(S, champ, $"« {champ} » : date illisible ({saisie})."));
        }
        foreach (var (champ, maxi) in new[] { (ChampAuteurActe, 35), (ChampTexteActe, 255) })
            if (Saisi(champ).Length > maxi) erreurs.Add(Erreur(S, champ, $"« {champ} » : {maxi} caractères au plus ({Saisi(champ).Length} saisis)."));
        // Les controles CNG de la rubrique du type (une voie neuve : en erreur).
        if (rubrique.Length > 0 && await RelancesRsurv.Scalaire(geste, "SELECT OBJECT_ID(N'v2.CNG_RUBRIQUE_CONTROLE_RIG')", ct) is not (null or DBNull)
            && await RelancesRsurv.Scalaire(geste, "SELECT OBJECT_ID(N'v2.CNG_RUBRIQUE')", ct) is not (null or DBNull))
        {
            var controles = new List<(string Attribut, string Exacte, string Debut, bool Obligatoire, string Message)>();
            await using (var r = await geste.LireAsync("""
                SELECT c.CNGRC_ATTRIBUT, ISNULL(c.CNGRC_VALEUR_EXACTE, '') AS Exacte, ISNULL(c.CNGRC_COMMENCE_PAR, '') AS Debut,
                       CONVERT(bit, ISNULL(c.CNGRC_OBLIGATOIRE, 0)) AS Obli, ISNULL(c.CNGRC_MESSAGE, '') AS Msg
                FROM v2.CNG_RUBRIQUE_CONTROLE_RIG AS c JOIN v2.CNG_RUBRIQUE AS u ON u.CNGRU_ID_CNGRU = c.CNGRC_ID_CNGRU
                WHERE u.CNGRU_VALEUR = @r AND c.CNGRC_TABLE = 'VOIE_RECOURS' AND c.CNGRC_OPTION_RECHERCHE_RIG = 'OPERATION' ORDER BY c.CNGRC_ID_CNGRC
                """, ct, new SqlParameter("@r", rubrique)))
                while (await r.ReadAsync(ct))
                    controles.Add((FormeLigne.Texte(r, "CNGRC_ATTRIBUT"), r.GetString(1), r.GetString(2), r.GetBoolean(3), r.GetString(4)));
            foreach (var (attribut, exacte, debut, obligatoire, message) in controles)
            {
                if (zones.FirstOrDefault(x => attribut.Contains(x.Key, StringComparison.Ordinal) || x.Key.Contains(attribut, StringComparison.Ordinal)) is not { Value: { } champ })
                    continue;
                var valeur = champ == ChampTypeRecours ? type : Saisi(champ);
                bool ok;
                if (exacte.Length > 0 || debut.Length > 0)
                    ok = valeur.Length > 0 && (exacte.Split('|').Contains(valeur) || (debut.Length > 0 && debut.Split('|').Any(x => valeur.StartsWith(x, StringComparison.Ordinal))));
                else ok = obligatoire ? valeur.Length > 0 : valeur.Length == 0;
                if (!ok) erreurs.Add(Erreur(S, champ, $"{message.Trim()} {synonyme}"));
            }
        }
        if (erreurs.Count > n0) return null;
        var valeurs = new Dictionary<string, object?>
        {
            ["VRCRS_ID_DCJDC"] = cible.Id, ["VRCRS_TYPE_RECOURS"] = type, ["VRCRS_NUMERO_SOURCE_VR"] = Guid.NewGuid().ToString().ToUpperInvariant(),
            ["VRCRS_JURIDICTION_EXTERIEURE"] = Nul(Code(Saisi(ChampJuridictionExterieure))), ["VRCRS_QUALIF_JURIDICTION"] = Nul(Code(Saisi(ChampQualifJuridiction))),
            ["VRCRS_CODE_ACTE_PROCE"] = Nul(Code(Saisi(ChampCodeActeRecours))), ["VRCRS_DATE_ACTE"] = dates[ChampDateActeRecours],
            ["VRCRS_AUTEUR_ACTE"] = Nul(Saisi(ChampAuteurActe)), ["VRCRS_TEXTE_ACTE"] = Nul(Saisi(ChampTexteActe)),
            ["VRCRS_DATE_RECEPTION"] = dates[ChampReceptionRecours], ["VRCRS_DATE_ENVOI"] = dates[ChampEnvoiRecours],
            ["VRCRS_DATE_DECISION"] = dates[ChampDateDecisionRecours], ["VRCRS_SENS_GENERAL"] = Nul(Code(Saisi(ChampSensRecours))),
            ["VRCRS_TEXTE_RECOURS"] = Nul(Saisi(ChampTexteRecours)),
        };
        var role = i.Role;
        return async (g, e, c) =>
        {
            int ordre;
            await using (var r = await g.LireAsync("SELECT COUNT(*) FROM v2.VOIE_RECOURS WHERE VRCRS_ID_DCJDC = @d", c, new SqlParameter("@d", cible.Id)))
            {
                await r.ReadAsync(c);
                ordre = r.GetInt32(0) + 1;
            }
            valeurs["VRCRS_NUM_ORDRE"] = (short)ordre;
            var id = await InsererAsync(g, "v2.VOIE_RECOURS", "VRCRS_ID_VRCRS", valeurs, c);
            var precision = $"voie de recours {type} ajoutée à la décision n° {rang}";
            e.Traces.Add(new("affaire", $"la voie de recours {type} de la décision n° {rang} de l'instance {role}", id.ToString(CultureInfo.InvariantCulture),
                "a cree", null, new { Type = type, Decision = cible.Id, NumOrdre = ordre }));
            if (codeEve.Length > 0)
            {
                var jour = g.Maintenant.Date;
                var ecrit = await EvenementsProcedureV2.SurvenuAsync(g, i.Id, codeEve, jour, true, c);
                e.EvenementsSurvenus.Add(ecrit.IdSurvenu);
                precision += $", événement {codeEve} du {FormeLigne.Date(jour)}{(ecrit.CodeFutur is { } futur ? $" et son futur {futur}" : "")}";
                e.Traces.Add(new("affaire", $"l'événement {codeEve} de l'instance {role}", ecrit.IdSurvenu.ToString(CultureInfo.InvariantCulture), "a cree", null,
                    new { Code = codeEve, Date = FormeLigne.DateFiche(jour), Futur = ecrit.CodeFutur }));
            }
            e.Precisions.Add(precision);
        };
    }

    // ------------------------------------------------------------------ 4. LE CHEF DE DEMANDE

    private sealed record ChefLu(int Id, string Code, decimal? Somme, decimal? Somme1, DateTime? Date1, DateTime? Date2, string TypeInteret,
                                 decimal? Taux, string Libre, string Texte);

    private static async Task<List<ChefLu>> ChefsAsync(GesteEnCours geste, int idInstance, CancellationToken ct)
    {
        var l = new List<ChefLu>();
        if (await RelancesRsurv.Scalaire(geste, "SELECT OBJECT_ID(N'v2.CHEF_DEMANDE')", ct) is null or DBNull) return l;
        var col = await RelancesRsurv.ColonnesAsync(geste, "v2.CHEF_DEMANDE", ct);
        string C(string c) => col.Contains(c) ? c : "NULL";
        await using var r = await geste.LireAsync($"""
            SELECT CHFDM_ID_CHFDM, CHFDM_CODE_CHEF, {C("CHFDM_SOMME")} AS S, {C("CHFDM_SOMME_1")} AS S1, {C("CHFDM_DATE_1")} AS D1, {C("CHFDM_DATE_2")} AS D2,
                   {C("CHFDM_TYPE_INTERET")} AS TI, {C("CHFDM_TAUX_INTERET")} AS TX, {C("CHFDM_TEXTE_LIBRE")} AS L, {C("CHFDM_TEXTE_DEMANDE")} AS T
            FROM v2.CHEF_DEMANDE WHERE CHFDM_ID_INSTN = @i ORDER BY CHFDM_NUM_ORDRE, CHFDM_ID_CHFDM
            """, ct, new SqlParameter("@i", idInstance));
        decimal? M(string c) => r[c] is DBNull ? null : Convert.ToDecimal(r[c], CultureInfo.InvariantCulture);
        while (await r.ReadAsync(ct))
            l.Add(new(r.GetInt32(0), FormeLigne.Texte(r, "CHFDM_CODE_CHEF"), M("S"), M("S1"), FormeLigne.DateDe(r, "D1"), FormeLigne.DateDe(r, "D2"),
                      FormeLigne.Texte(r, "TI"), M("TX"), FormeLigne.Texte(r, "L"), FormeLigne.Texte(r, "T")));
        return l;
    }

    /// <summary>CODE_AFFAIRE.GetLstCodesChefsPossibles (:202-218) : R_CODEAFFAIR_CODE_CHEF_OUI s'il est donne ; sinon toute la table hors RP
    /// et IP ; RP et IP : les codes chefs lies (GetLstCodesChefsLies), lus ici dans la meme table quand elle les porte.</summary>
    private static async Task<bool> ChefPermisAsync(GesteEnCours geste, string codeAffaire, string typeInstance, string code, CancellationToken ct)
    {
        if (!await ExisteAsync(geste, "v2.CODE_CHEF", "R_CODECHEF_VALEUR", code, ct)) return false;
        var col = await RelancesRsurv.ColonnesAsync(geste, "v2.CODE_AFFAIRE", ct);
        if (!col.Contains("R_CODEAFFAIR_CODE_CHEF_OUI")) return true;
        string oui = "";
        await using (var r = await geste.LireAsync("SELECT R_CODEAFFAIR_CODE_CHEF_OUI FROM v2.CODE_AFFAIRE WHERE R_CODEAFFAIR_VALEUR = @c", ct, new SqlParameter("@c", codeAffaire)))
            if (await r.ReadAsync(ct)) oui = FormeLigne.Texte(r, "R_CODEAFFAIR_CODE_CHEF_OUI");
        if (oui.Length > 0) return EcrivainInjonctionsDePayer.TypesDecision(oui)?.IsMatch(code) ?? false;
        return true;
    }

    private static async Task ChefAsync(GesteEnCours geste, Cible i, Dictionary<string, string> s, Plan plan, List<ChampEnErreur> erreurs,
                                        CancellationToken ct)
    {
        const string S = SectionChef;
        if (!s.Keys.Any(k => k != ChampSupprimerChef || Coche(s, k))) return;
        var chefs = await ChefsAsync(geste, i.Id, ct);
        var rang = Rang(s, ChampNumChef, chefs.Count);
        if (rang == -1) { erreurs.Add(Erreur(S, ChampNumChef, $"L'instance {i.Role} n'a pas de chef de demande n° {s[ChampNumChef]}.")); return; }
        var cible = rang is { } k ? chefs[k - 1] : null;
        var role = i.Role;
        if (Coche(s, ChampSupprimerChef))
        {
            if (cible is null) { erreurs.Add(Erreur(S, ChampNumChef, $"« {ChampNumChef} » : indiquez le chef de demande à supprimer.")); return; }
            plan.Actions.Add(async (g, e, c) =>
            {
                if (await RelancesRsurv.Scalaire(g, "SELECT OBJECT_ID(N'v2.CHEF_DECISION')", c) is not (null or DBNull))
                    await g.EcrireAsync("DELETE FROM v2.CHEF_DECISION WHERE CHDCS_ID_CHFDM = @id", c, new SqlParameter("@id", cible.Id));
                await g.EcrireAsync("DELETE FROM v2.CHEF_DEMANDE WHERE CHFDM_ID_CHFDM = @id", c, new SqlParameter("@id", cible.Id));
                e.Precisions.Add($"chef de demande n° {rang} supprimé");
                e.Traces.Add(new("affaire", $"le chef de demande n° {rang} de l'instance {role}", cible.Id.ToString(CultureInfo.InvariantCulture), "a supprime",
                    new { cible.Code, cible.Texte }, null));
            });
            return;
        }
        if (cible is null && i.Xaff && i.TypeInstance == "RP" && chefs.Count == 0)
        {
            erreurs.Add(Erreur(S, ChampCodeChef, XaffSansEtape("chef de demande", "PROC_XAFF.cs:128-131")));
            return;
        }
        var n0 = erreurs.Count;
        var code = Code(s.TryGetValue(ChampCodeChef, out var cs) ? cs : cible?.Code ?? "");
        if (code.Length == 0) erreurs.Add(Erreur(S, ChampCodeChef, CreationV2.Obligatoire(ChampCodeChef)));
        else if (!await ChefPermisAsync(geste, i.CodeAffaire, i.TypeInstance, code, ct))
            erreurs.Add(Erreur(S, ChampCodeChef, $"« {ChampCodeChef} » : « {code} » n'est pas un code chef du code affaire {i.CodeAffaire} (table CODE_CHEF)."));
        decimal? Montant(string champ, decimal? actuel)
        {
            if (!s.TryGetValue(champ, out var v)) return actuel;
            if (v.Length == 0) return null;
            if (decimal.TryParse(v.Replace(" ", "", StringComparison.Ordinal).Replace(',', '.'), NumberStyles.Number, CultureInfo.InvariantCulture, out var m)) return m;
            erreurs.Add(Erreur(S, champ, $"« {champ} » : montant illisible ({v})."));
            return actuel;
        }
        DateTime? Jour(string champ, DateTime? actuel)
        {
            if (!s.TryGetValue(champ, out var v)) return actuel;
            if (v.Length == 0) return null;
            if (CreationV2.Date(v) is { } d) return d;
            erreurs.Add(Erreur(S, champ, $"« {champ} » : date illisible ({v})."));
            return actuel;
        }
        var somme = Montant(ChampSomme, cible?.Somme);
        var somme1 = Montant(ChampSomme1, cible?.Somme1);
        var taux = Montant(ChampTauxInterets, cible?.Taux);
        var date1 = Jour(ChampDate1, cible?.Date1);
        var date2 = Jour(ChampDate2, cible?.Date2);
        var typeInteret = s.TryGetValue(ChampTypeInterets, out var ti) ? Code(ti) : cible?.TypeInteret ?? "";
        var libre = s.TryGetValue(ChampTexteLibre, out var tl) ? tl : cible?.Libre ?? "";
        var texte = s.TryGetValue(ChampTexteDemande, out var tx) ? tx : cible?.Texte ?? "";
        if (erreurs.Count > n0) return;
        // Texte vide : le modele du code chef (GetTexteDemandeInitial) ; une balise restante refuse (EstValide).
        if (texte.Length == 0) texte = await TexteChefAsync(geste, code, somme, somme1, date1, date2, taux, typeInteret, libre, ct);
        string[] balises = ["[Date1]", "[Date2]", "[TypeInteret]", "[TauxInteret]", "[Somme]", "[Somme1]", "[NomMDJPC]", "[DeNomMin]", "[Defendeurs]", "[Demandeurs]"];
        if (balises.Any(b => texte.Contains(b, StringComparison.Ordinal)))
            erreurs.Add(Erreur(S, ChampTexteDemande, "Vous devez compléter le texte de la demande qui contient encore des [Tags]"));
        // OPRAG et PROAG (OPE_CHEF_DEMANDE.cs:166-193) : les erreurs bloquantes, sauf decision datee (avertissement alors).
        if (code is "OPRAG" or "PROAG" && date1 is { } d1 && date2 is { } d2
            && !(await DecisionsAsync(geste, i.Id, ct)).Any(x => x.Date is not null))
        {
            if (d2 < geste.Maintenant.Date.AddMonths(-1))
                erreurs.Add(Erreur(S, ChampDate1, "La date de report de l’assemblée générale doit être postérieure à la date du jour ou antérieure de moins d’un mois."));
            if (d2 <= d1.AddMonths(6))
                erreurs.Add(Erreur(S, ChampDate1, "La date de report de l’assemblée générale doit être postérieure de plus de 6 mois à la date de clôture de l’exercice."));
        }
        if (erreurs.Count > n0) return;
        var valeurs = new Dictionary<string, object?>
        {
            ["CHFDM_CODE_CHEF"] = code, ["CHFDM_SOMME"] = somme, ["CHFDM_SOMME_1"] = somme1, ["CHFDM_DATE_1"] = date1, ["CHFDM_DATE_2"] = date2,
            ["CHFDM_TYPE_INTERET"] = Nul(typeInteret), ["CHFDM_TAUX_INTERET"] = taux, ["CHFDM_TEXTE_LIBRE"] = Nul(libre), ["CHFDM_TEXTE_DEMANDE"] = Nul(texte),
        };
        if (cible is not null && cible.Code == code && cible.Somme == somme && cible.Somme1 == somme1 && cible.Date1 == date1 && cible.Date2 == date2
            && cible.TypeInteret == typeInteret && cible.Taux == taux && cible.Libre == libre && cible.Texte == texte) return;
        plan.Actions.Add(async (g, e, c) =>
        {
            if (cible is not null)
            {
                await MettreAJourAsync(g, "v2.CHEF_DEMANDE", "CHFDM_ID_CHFDM", cible.Id, valeurs, c);
                e.Precisions.Add($"chef de demande n° {rang} modifié ({code})");
                e.Traces.Add(new("affaire", $"le chef de demande n° {rang} de l'instance {role}", cible.Id.ToString(CultureInfo.InvariantCulture), "a modifie",
                    new { cible.Code, cible.Somme, cible.Texte }, new { Code = code, Somme = somme, Texte = texte }));
                return;
            }
            int ordre;
            await using (var r = await g.LireAsync("SELECT ISNULL(MAX(CHFDM_NUM_ORDRE), 0) + 1 FROM v2.CHEF_DEMANDE WHERE CHFDM_ID_INSTN = @i", c, new SqlParameter("@i", i.Id)))
            {
                await r.ReadAsync(c);
                ordre = Convert.ToInt32(r.GetValue(0), CultureInfo.InvariantCulture);
            }
            var neuves = new Dictionary<string, object?>(valeurs) { ["CHFDM_ID_INSTN"] = i.Id, ["CHFDM_NUM_ORDRE"] = (short)ordre };
            var id = await InsererAsync(g, "v2.CHEF_DEMANDE", "CHFDM_ID_CHFDM", neuves, c);
            e.Precisions.Add($"chef de demande {code} ajouté");
            e.Traces.Add(new("affaire", $"le chef de demande n° {ordre} de l'instance {role}", id.ToString(CultureInfo.InvariantCulture), "a cree", null,
                new { Code = code, Somme = somme, Texte = texte }));
        });
    }

    /// <summary>ChefDemande.GetTexteDemandeInitial (ChefDemande.cs:373-387) : le modele R_CODECHEF_TEXTE_DEMANDE, ses balises remplacees par
    /// les valeurs saisies (vide si la valeur l'est) ; [Libre] par le texte libre. DBDecimal/DBDateTime.ToString : « 1234,5 », « 31/12/2026 ».</summary>
    private static async Task<string> TexteChefAsync(GesteEnCours geste, string code, decimal? somme, decimal? somme1, DateTime? date1, DateTime? date2,
                                                     decimal? taux, string typeInteret, string libre, CancellationToken ct)
    {
        if (!(await RelancesRsurv.ColonnesAsync(geste, "v2.CODE_CHEF", ct)).Contains("R_CODECHEF_TEXTE_DEMANDE")) return "";
        string modele;
        await using (var r = await geste.LireAsync("SELECT R_CODECHEF_TEXTE_DEMANDE FROM v2.CODE_CHEF WHERE R_CODECHEF_VALEUR = @c", ct, new SqlParameter("@c", code)))
            modele = await r.ReadAsync(ct) ? FormeLigne.Texte(r, "R_CODECHEF_TEXTE_DEMANDE") : "";
        var fr = CultureInfo.GetCultureInfo("fr-FR");
        string M(decimal? v) => v?.ToString(fr) ?? "";
        string D(DateTime? v) => v?.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) ?? "";
        return modele.Replace("[Somme]", M(somme), StringComparison.Ordinal).Replace("[Somme1]", M(somme1), StringComparison.Ordinal)
            .Replace("[Date1]", D(date1), StringComparison.Ordinal).Replace("[Date2]", D(date2), StringComparison.Ordinal)
            .Replace("[TauxInteret]", M(taux), StringComparison.Ordinal).Replace("[TypeInteret]", typeInteret, StringComparison.Ordinal)
            .Replace("[Libre]", libre, StringComparison.Ordinal);
    }

    // ------------------------------------------------------------------ 5. LE CALENDRIER DE PROCEDURE

    private sealed record EtapeCodee(int Numero, string Code, int Delai, string Classement, string Chambre, string Section, int JoursRecherche);

    private static async Task CalendrierAsync(GesteEnCours geste, Cible i, Dictionary<string, string> s, Plan plan, List<ChampEnErreur> erreurs,
                                              CancellationToken ct)
    {
        const string S = SectionCalendrier;
        if (!s.Keys.Any(k => k != ChampSupprimerCalendrier || Coche(s, k))) return;
        var colI = await RelancesRsurv.ColonnesAsync(geste, "v2.INSTANCE", ct);
        string actuel = ""; DateTime? depart = null; var etapes = 0;
        if (colI.Contains("INSTN_CALENDRIER"))
            await using (var r = await geste.LireAsync("""
                SELECT ISNULL(INSTN_CALENDRIER, '') AS Cal, INSTN_DATE_DEBUT_CAL, (SELECT COUNT(*) FROM v2.ETAPE_CALENDRIER WHERE ETPCA_ID_INSTN = @i) AS N
                FROM v2.INSTANCE WHERE INSTN_ID_INSTN = @i
                """, ct, new SqlParameter("@i", i.Id)))
                if (await r.ReadAsync(ct)) { actuel = r.GetString(0); depart = FormeLigne.DateDe(r, "INSTN_DATE_DEBUT_CAL"); etapes = Convert.ToInt32(r["N"], CultureInfo.InvariantCulture); }
        var role = i.Role;
        if (Coche(s, ChampSupprimerCalendrier))
        {
            if (etapes == 0 && actuel.Length == 0) { erreurs.Add(Erreur(S, ChampSupprimerCalendrier, $"L'instance {role} n'a pas de calendrier.")); return; }
            plan.Actions.Add(async (g, e, c) =>
            {
                await g.EcrireAsync("DELETE FROM v2.ETAPE_CALENDRIER WHERE ETPCA_ID_INSTN = @i", c, new SqlParameter("@i", i.Id));
                await g.EcrireAsync("UPDATE v2.INSTANCE SET INSTN_CALENDRIER = NULL, INSTN_DATE_DEBUT_CAL = NULL, INSTN_NUM_ETAPE_CAL = NULL WHERE INSTN_ID_INSTN = @i", c,
                    new SqlParameter("@i", i.Id));
                e.Precisions.Add($"calendrier {actuel} supprimé ({etapes} étape{(etapes > 1 ? "s" : "")})");
                e.Traces.Add(new("affaire", $"le calendrier de l'instance {role}", i.Id.ToString(CultureInfo.InvariantCulture), "a supprime",
                    new { Calendrier = actuel, PointDepart = FormeLigne.DateFiche(depart), Etapes = etapes }, null));
            });
            return;
        }
        var n0 = erreurs.Count;
        var code = Code(s.GetValueOrDefault(ChampCalendrier, actuel));
        var dp = s.GetValueOrDefault(ChampPointDepart, "");
        DateTime? point = depart;
        if (s.ContainsKey(ChampPointDepart)) point = dp.Length == 0 ? null : CreationV2.Date(dp);
        if (i.Xaff)
        {
            erreurs.Add(Erreur(S, ChampCalendrier, XaffSansEtape("calendrier", "PROC_XAFF.cs:75-82") + " Un calendrier existant s'y supprime."));
            return;
        }
        if (etapes > 0)
        {
            erreurs.Add(Erreur(S, ChampCalendrier, $"L'instance {role} a déjà un calendrier ({actuel}) : supprimez-le avant d'en créer un autre (« Supprimer le calendrier »)."));
            return;
        }
        if (code.Length == 0) erreurs.Add(Erreur(S, ChampCalendrier, CreationV2.Obligatoire(ChampCalendrier)));
        if (s.ContainsKey(ChampPointDepart) && dp.Length > 0 && point is null) erreurs.Add(Erreur(S, ChampPointDepart, $"« {ChampPointDepart} » : date illisible ({dp})."));
        else if (point is null) erreurs.Add(Erreur(S, ChampPointDepart, CreationV2.Obligatoire(ChampPointDepart)));
        if (erreurs.Count > n0) return;
        string? eveCreation = null;
        var existe = false;
        var colCal = await RelancesRsurv.ColonnesAsync(geste, "ref.Calendrier", ct);
        await using (var r = await geste.LireAsync($"""
            SELECT {(colCal.Contains("CodeEvenementProcedureCreation") ? "CodeEvenementProcedureCreation" : "NULL")} AS Eve FROM ref.Calendrier WHERE Code = @c
            """, ct, new SqlParameter("@c", code)))
            if (await r.ReadAsync(ct)) { existe = true; eveCreation = FormeLigne.Texte(r, "Eve") is { Length: > 0 } ev ? ev : null; }
        if (!existe) { erreurs.Add(Erreur(S, ChampCalendrier, $"« {ChampCalendrier} » : « {code} » n'est pas un calendrier de la table CALENDRIER.")); return; }
        var codes = new List<EtapeCodee>();
        await using (var r = await geste.LireAsync("""
            SELECT LCETPCAL_NUM_ETAPE, LCETPCAL_CODE_ETAPE_CALENDRIER, ISNULL(LCETPCAL_DELAI, 0), ISNULL(LCETPCAL_TYPE_CLASSEMENT, ''), ISNULL(LCETPCAL_CHAMBRE, ''),
                   ISNULL(LCETPCAL_SECTION, ''), ISNULL(LCETPCAL_NB_JOUR_RECH_AUD, 0)
            FROM v2.LISTE_CODE_ETAPE_CALENDRIER WHERE LCETPCAL_CALENDRIER = @c ORDER BY LCETPCAL_NUM_ETAPE
            """, ct, new SqlParameter("@c", code)))
            while (await r.ReadAsync(ct))
                codes.Add(new(Convert.ToInt32(r[0], CultureInfo.InvariantCulture), r.GetString(1), Convert.ToInt32(r[2], CultureInfo.InvariantCulture), r.GetString(3),
                              r.GetString(4), r.GetString(5), Convert.ToInt32(r[6], CultureInfo.InvariantCulture)));
        if (codes.Count == 0)
        {
            erreurs.Add(Erreur(S, ChampCalendrier, $"Le calendrier '{code}' n'a pas d'étapes de calendrier paramétrées. Aucun calendrier ne sera créé."));
            return;
        }
        var debut = point!.Value.Date;
        plan.Actions.Add(async (g, e, c) =>
        {
            await g.EcrireAsync("UPDATE v2.INSTANCE SET INSTN_CALENDRIER = @c, INSTN_DATE_DEBUT_CAL = @d, INSTN_NUM_ETAPE_CAL = 1 WHERE INSTN_ID_INSTN = @i", c,
                new SqlParameter("@c", code), new SqlParameter("@d", debut), new SqlParameter("@i", i.Id));
            var date = debut;
            var appelGere = false;
            string? sansAudience = null;
            foreach (var x in codes)
            {
                date = date.AddDays(7 * x.Delai);
                if (x.Chambre.Length > 0 && x.Classement.Length > 0 && !appelGere)
                {
                    if (await AudienceCalendrierAsync(g, x, date, c) is { } aud)
                    {
                        date = aud.Date;
                        appelGere = true;
                        e.Traces.Add(await AppelCalendrierAsync(g, i, aud.Id, aud.Date, x.Classement, x.Chambre, c));
                        e.Precisions.Add($"appel de l'étape {x.Numero} à l'audience du {FormeLigne.Date(aud.Date)} (chambre {x.Chambre})");
                    }
                    else sansAudience = $"Impossible de paramétrer l'audience / le cabinet futur ! Aucune audience / aucun cabinet adéquat n'a été trouvé dans les {x.JoursRecherche} jours qui suivent le {FormeLigne.Date(date)}";
                }
                await InsererAsync(g, "v2.ETAPE_CALENDRIER", "ETPCA_ID_ETPCA", new Dictionary<string, object?>
                {
                    ["ETPCA_ID_INSTN"] = i.Id, ["ETPCA_NUM_ORDRE"] = (short)x.Numero, ["ETPCA_DATE"] = date, ["ETPCA_CODE_ETAPE_CALENDRIER"] = x.Code,
                }, c);
            }
            e.Precisions.Add($"calendrier {code} créé au {FormeLigne.Date(debut)} ({codes.Count} étape{(codes.Count > 1 ? "s" : "")})");
            if (sansAudience is not null) e.Precisions.Add(sansAudience);
            e.Traces.Add(new("affaire", $"le calendrier de l'instance {role}", i.Id.ToString(CultureInfo.InvariantCulture), "a cree", null,
                new { Calendrier = code, PointDepart = FormeLigne.DateFiche(debut), Etapes = codes.Count }));
            if (eveCreation is not null)
            {
                var eve = await EvenementsProcedureV2.SurvenuAsync(g, i.Id, eveCreation, debut, avecFutur: true, c);
                e.EvenementsSurvenus.Add(eve.IdSurvenu);
                e.Precisions.Add($"événement {eveCreation} du {FormeLigne.Date(debut)}{(eve.CodeFutur is null ? "" : $" et son futur {eve.CodeFutur}")}");
                e.Traces.Add(new("affaire", $"l'événement {eveCreation} de l'instance {role}", eve.IdSurvenu.ToString(CultureInfo.InvariantCulture), "a cree", null,
                    new { Code = eveCreation, Date = FormeLigne.DateFiche(debut), Futur = eve.CodeFutur }));
            }
        });
    }

    /// <summary>AudienceCabinet.GetAudienceCabinetByEtapeCalendrier (AudienceCabinet.cs:946-963) : l'audience de la chambre ce jour-la qui admet
    /// le type de classement, sinon la premiere dans les jours de recherche (et la section s'il y en a une).</summary>
    private static async Task<(int Id, DateTime Date)?> AudienceCalendrierAsync(GesteEnCours geste, EtapeCodee x, DateTime date, CancellationToken ct)
    {
        var col = await RelancesRsurv.ColonnesAsync(geste, "pcol.Audience", ct);
        if (!col.Contains("Chambre") || !col.Contains("EstAudience")) return null;
        // « ';' + ISNULL(AUDNC_TYPE_CLASSEMENT_ADMIS, type) + ';' LIKE '%;type;%' » : le separateur passe en parametre (la garde de lecture
        // refuse un « ; » dans une requete).
        var admis = col.Contains("TypesClassementAdmis") ? " AND (@sep + ISNULL(TypesClassementAdmis, @t) + @sep LIKE '%' + @sep + @t + @sep + '%')" : "";
        var section = x.Section.Length > 0 && col.Contains("Section") ? " AND Section = @s" : "";
        foreach (var (borne, avecSection) in new[] { (0, false), (x.JoursRecherche, true) })
        {
            await using var r = await geste.LireAsync($"""
                SELECT TOP (1) Id, DateAudience FROM pcol.Audience
                WHERE DateAudience >= @d AND DateAudience < DATEADD(day, @b + 1, @d) AND EstAudience = 1 AND Chambre = @c{admis}{(avecSection ? section : "")}
                ORDER BY Id
                """, ct, new SqlParameter("@d", date.Date), new SqlParameter("@b", borne), new SqlParameter("@c", x.Chambre),
                new SqlParameter("@t", x.Classement), new SqlParameter("@s", x.Section), new SqlParameter("@sep", ";"));
            if (await r.ReadAsync(ct)) return (r.GetInt32(0), FormeLigne.DateDe(r, "DateAudience")!.Value.Date);
        }
        return null;
    }

    /// <summary>OPE_ETAPE_CALENDRIER.cs:146-158 : le dernier appel futur prend l'audience et le classement de l'etape ; sinon un appel s'ajoute.</summary>
    private static async Task<TraceGeste> AppelCalendrierAsync(GesteEnCours geste, Cible i, int idAudience, DateTime date, string classement, string chambre,
                                                              CancellationToken ct)
    {
        var appels = await AppelsAsync(geste, i.Id, ct);
        var libelle = $"audience du {FormeLigne.Date(date)} (chambre {chambre})";
        if (appels.LastOrDefault() is { } dernier && Futur(dernier.Date, dernier.Heure, geste.Maintenant))
        {
            await geste.EcrireAsync("UPDATE pcol.AppelAffaire SET IdAudience = @a, TypeClassement = @t WHERE Id = @id", ct,
                new SqlParameter("@a", idAudience), new SqlParameter("@t", classement), new SqlParameter("@id", dernier.Id));
            await AppelsRenumerotesAsync(geste, i.Id, ct);
            return new("affaire", $"l'appel du rôle {i.Role} à l'{libelle}", dernier.Id.ToString(CultureInfo.InvariantCulture), "a modifie",
                new { Date = FormeLigne.DateFiche(dernier.Date), dernier.Chambre, dernier.Classement }, new { Date = FormeLigne.DateFiche(date), Chambre = chambre, Classement = classement });
        }
        var trace = await EcrivainRetourAudience.InsererAppelAsync(geste, i.Id, i.Role, appels.Count + 1, idAudience, null, classement, libelle, ct);
        await AppelsRenumerotesAsync(geste, i.Id, ct);
        return trace;
    }

    // ------------------------------------------------------------------ 6. LES EVENEMENTS

    private sealed record EvenementLu(int Id, string Code, bool Survenu, DateTime? Date, DateTime? Fixe, DateTime? Mini, DateTime? Maxi, string Source,
                                      string Auteur = "", string Texte = "");

    private static async Task<List<EvenementLu>> EvenementsAsync(GesteEnCours geste, int idInstance, CancellationToken ct)
    {
        var col = await RelancesRsurv.ColonnesAsync(geste, "v2.EVENEMENT_PROCEDURE", ct);
        string C(string c) => col.Contains(c) ? c : "NULL";
        var l = new List<EvenementLu>();
        await using var r = await geste.LireAsync($"""
            SELECT EVNPR_ID_EVNPR, EVNPR_CODE_EVE_PRO, CONVERT(bit, ISNULL(EVNPR_SURVENU, 0)) AS Survenu, EVNPR_DATE, {C("EVNPR_DATE_FIXE")} AS Fixe,
                   {C("EVNPR_DATE_MINI")} AS Mini, {C("EVNPR_DATE_MAXI")} AS Maxi, {C("EVNPR_NUMERO_SOURCE")} AS Source,
                   {C("EVNPR_AUTEUR")} AS Auteur, {C("EVNPR_TEXTE")} AS Texte
            FROM v2.EVENEMENT_PROCEDURE WHERE EVNPR_ID_INSTN = @i ORDER BY EVNPR_NUM_ORDRE, EVNPR_ID_EVNPR
            """, ct, new SqlParameter("@i", idInstance));
        while (await r.ReadAsync(ct))
            l.Add(new(r.GetInt32(0), FormeLigne.Texte(r, "EVNPR_CODE_EVE_PRO"), r["Survenu"] is true, FormeLigne.DateDe(r, "EVNPR_DATE"),
                      FormeLigne.DateDe(r, "Fixe"), FormeLigne.DateDe(r, "Mini"), FormeLigne.DateDe(r, "Maxi"), FormeLigne.Texte(r, "Source"),
                      FormeLigne.Texte(r, "Auteur"), FormeLigne.Texte(r, "Texte")));
        return l;
    }

    private static async Task EvenementAsync(GesteEnCours geste, Cible i, Dictionary<string, string> s, Plan plan, List<ChampEnErreur> erreurs,
                                             CancellationToken ct)
    {
        const string S = SectionEvenements;
        if (!s.Keys.Any(k => !Cases.Contains(k) || Coche(s, k))) return;
        var evenements = await EvenementsAsync(geste, i.Id, ct);
        var rang = Rang(s, ChampNumEvenement, evenements.Count);
        if (rang == -1) { erreurs.Add(Erreur(S, ChampNumEvenement, $"L'instance {i.Role} n'a pas d'événement n° {s[ChampNumEvenement]}.")); return; }
        var cible = rang is { } k ? evenements[k - 1] : null;
        var role = i.Role;
        if (Coche(s, ChampSupprimerEvenement))
        {
            if (cible is null) { erreurs.Add(Erreur(S, ChampNumEvenement, $"« {ChampNumEvenement} » : indiquez l'événement à supprimer.")); return; }
            plan.Actions.Add(async (g, e, c) =>
            {
                await g.EcrireAsync("DELETE FROM v2.EVENEMENT_PROCEDURE WHERE EVNPR_ID_EVNPR = @id", c, new SqlParameter("@id", cible.Id));
                e.Precisions.Add($"événement n° {rang} ({cible.Code}) supprimé");
                e.Traces.Add(new("affaire", $"l'événement n° {rang} de l'instance {role}", cible.Id.ToString(CultureInfo.InvariantCulture), "a supprime",
                    new { cible.Code, Survenu = cible.Survenu, Date = FormeLigne.DateFiche(cible.Date) }, null));
            });
            return;
        }
        var n0 = erreurs.Count;
        DateTime? Jour(string champ, DateTime? actuel)
        {
            if (!s.TryGetValue(champ, out var v)) return actuel;
            if (v.Length == 0) return null;
            if (CreationV2.Date(v) is { } d) return d.Date;
            erreurs.Add(Erreur(S, champ, $"« {champ} » : date illisible ({v})."));
            return actuel;
        }
        var date = Jour(ChampDateEvenement, cible?.Date);
        var fixe = Jour(ChampPourLe, cible?.Fixe);
        var mini = Jour(ChampAuPlusTot, cible?.Mini);
        var maxi = Jour(ChampAuPlusTard, cible?.Maxi);
        var code = Code(s.TryGetValue(ChampCodeEvenement, out var cs) ? cs : cible?.Code ?? "");
        // L'auteur et le texte de l'evenement (ULTAuteur et ULTTBTexteEvePro, OPE_EVENEMENT.cs:245, :250 ; titres OPE_EVENEMENT.Designer.cs:179,
        // :207 ; EVNPR_AUTEUR varchar(128) de RIG_DEV).
        var auteur = s.TryGetValue(ChampAuteurEvenement, out var au) ? au : cible?.Auteur ?? "";
        var texte = s.TryGetValue(ChampTexteEvenement, out var tx) ? tx : cible?.Texte ?? "";
        if (auteur.Length > 128) erreurs.Add(Erreur(S, ChampAuteurEvenement, $"« {ChampAuteurEvenement} » : 128 caractères au plus ({auteur.Length} saisis)."));
        var zonesTexte = new Dictionary<string, object?> { ["EVNPR_AUTEUR"] = Nul(auteur), ["EVNPR_TEXTE"] = Nul(texte) };
        if (cible is not null && code != cible.Code)
            erreurs.Add(Erreur(S, ChampCodeEvenement, $"Le code d'un événement enregistré ne change pas ({cible.Code}) : supprimez-le puis saisissez le nouvel événement."));
        if (code.Length == 0) erreurs.Add(Erreur(S, ChampCodeEvenement, CreationV2.Obligatoire(ChampCodeEvenement)));
        else if (cible is null && !await ExisteAsync(geste, "v2.CODE_EVE_PRO", "R_CODEEVEPRO_VALEUR", code, ct, "R_CODEEVEPRO_UTILISABLE_SAISIE"))
            erreurs.Add(Erreur(S, ChampCodeEvenement, $"« {ChampCodeEvenement} » : « {code} » n'est pas un événement de procédure proposé à la saisie (table CODE_EVE_PRO)."));
        if (erreurs.Count > n0) return;
        // Ce que l'evenement que le geste rend SURVENU porte en plus : son depot, son certificat, sa piece numerisee (DepotsInstanceV2) ; controle avant toute ecriture.
        Func<GesteEnCours, Ecrits, int, DateTime, CancellationToken, Task>? suites = null;
        if (date is { } jourSurvenu && cible?.Survenu != true)
        {
            suites = await SuitesEvenementAsync(geste, i, s, code, jourSurvenu, erreurs, ct);
            if (erreurs.Count > n0) return;
        }
        else if (SuitesEvenement.FirstOrDefault(c => s.GetValueOrDefault(c, "").Length > 0 && (!Cases.Contains(c) || Coche(s, c))) is { } orpheline)
        {
            erreurs.Add(Erreur(S, orpheline, $"« {orpheline} » suit un événement que le geste rend survenu : saisissez son code et sa « Date », ou videz ce champ."));
            return;
        }

        if (cible is null)
        {
            if (date is null && fixe is null && mini is null && maxi is null)
            {
                erreurs.Add(Erreur(S, ChampDateEvenement, "Un événement survenu porte sa « Date » ; un événement futur, « Pour le », « Au plus tôt le » ou « Au plus tard le »."));
                return;
            }
            if (date is not null && (fixe ?? mini ?? maxi) is not null)
            {
                erreurs.Add(Erreur(S, ChampDateEvenement, "Un événement est survenu (sa « Date ») ou futur (ses dates limites), pas les deux."));
                return;
            }
            if (date is not null) plan.SurvenusFactures.Add(code);
            plan.Actions.Add(async (g, e, c) =>
            {
                if (date is { } d)
                {
                    var eve = await EvenementsProcedureV2.SurvenuAsync(g, i.Id, code, d, avecFutur: true, c);
                    if (auteur.Length > 0 || texte.Length > 0) await MettreAJourAsync(g, "v2.EVENEMENT_PROCEDURE", "EVNPR_ID_EVNPR", eve.IdSurvenu, zonesTexte, c);
                    e.EvenementsSurvenus.Add(eve.IdSurvenu);
                    if (suites is not null) await suites(g, e, eve.IdSurvenu, d, c);
                    e.Precisions.Add($"événement {code} du {FormeLigne.Date(d)} ajouté{(eve.CodeFutur is null ? "" : $" avec son futur {eve.CodeFutur}")}");
                    e.Traces.Add(new("affaire", $"l'événement {code} de l'instance {role}", eve.IdSurvenu.ToString(CultureInfo.InvariantCulture), "a cree", null,
                        new { Code = code, Survenu = true, Date = FormeLigne.DateFiche(d), Futur = eve.CodeFutur, IdFutur = eve.IdFutur }));
                    return;
                }
                var id = await FuturAsync(g, i.Id, code, fixe, mini, maxi, c);
                if (auteur.Length > 0 || texte.Length > 0) await MettreAJourAsync(g, "v2.EVENEMENT_PROCEDURE", "EVNPR_ID_EVNPR", id, zonesTexte, c);
                e.Precisions.Add($"événement futur {code} ajouté");
                e.Traces.Add(new("affaire", $"l'événement futur {code} de l'instance {role}", id.ToString(CultureInfo.InvariantCulture), "a cree", null,
                    new { Code = code, Survenu = false, PourLe = FormeLigne.DateFiche(fixe), AuPlusTot = FormeLigne.DateFiche(mini), AuPlusTard = FormeLigne.DateFiche(maxi) }));
            });
            return;
        }
        if (!cible.Survenu && date is { } passage)
        {
            // Un futur passe en survenu (PasserEnSurvenuEveProFutur), avec le futur lie que son code porte.
            plan.SurvenusFactures.Add(cible.Code);
            plan.Actions.Add(async (g, e, c) =>
            {
                var source = cible.Source.Length > 0 ? cible.Source : Guid.NewGuid().ToString().ToUpperInvariant();
                var futur = await EvenementsProcedureV2.PasserEnSurvenuAsync(g, cible.Id, i.Id, cible.Code, source, passage, creerFutur: true, c);
                if (auteur != cible.Auteur || texte != cible.Texte) await MettreAJourAsync(g, "v2.EVENEMENT_PROCEDURE", "EVNPR_ID_EVNPR", cible.Id, zonesTexte, c);
                e.EvenementsSurvenus.Add(cible.Id);
                if (suites is not null) await suites(g, e, cible.Id, passage, c);
                e.Precisions.Add($"événement n° {rang} ({cible.Code}) survenu le {FormeLigne.Date(passage)}{(futur is null ? "" : $", futur {futur.Value.Code} créé")}");
                e.Traces.Add(new("affaire", $"l'événement n° {rang} de l'instance {role}", cible.Id.ToString(CultureInfo.InvariantCulture), "a modifie",
                    new { cible.Code, Survenu = false }, new { cible.Code, Survenu = true, Date = FormeLigne.DateFiche(passage), Futur = futur?.Code }));
            });
            return;
        }
        if (cible.Survenu && date is null)
        {
            erreurs.Add(Erreur(S, ChampDateEvenement, $"L'événement n° {rang} est survenu : sa « Date » est obligatoire."));
            return;
        }
        if (cible.Date == date && cible.Fixe == fixe && cible.Mini == mini && cible.Maxi == maxi && cible.Auteur == auteur && cible.Texte == texte) return;
        var maj = cible.Survenu
            ? new Dictionary<string, object?> { ["EVNPR_DATE"] = date }
            : new Dictionary<string, object?> { ["EVNPR_DATE_FIXE"] = fixe, ["EVNPR_DATE_MINI"] = mini, ["EVNPR_DATE_MAXI"] = maxi };
        foreach (var (colonne, valeur) in zonesTexte) maj[colonne] = valeur;
        plan.Actions.Add(async (g, e, c) =>
        {
            await MettreAJourAsync(g, "v2.EVENEMENT_PROCEDURE", "EVNPR_ID_EVNPR", cible.Id, maj, c);
            e.Precisions.Add($"événement n° {rang} ({cible.Code}) modifié");
            e.Traces.Add(new("affaire", $"l'événement n° {rang} de l'instance {role}", cible.Id.ToString(CultureInfo.InvariantCulture), "a modifie",
                new { Date = FormeLigne.DateFiche(cible.Date), PourLe = FormeLigne.DateFiche(cible.Fixe), AuPlusTot = FormeLigne.DateFiche(cible.Mini), AuPlusTard = FormeLigne.DateFiche(cible.Maxi), cible.Auteur },
                new { Date = FormeLigne.DateFiche(date), PourLe = FormeLigne.DateFiche(fixe), AuPlusTot = FormeLigne.DateFiche(mini), AuPlusTard = FormeLigne.DateFiche(maxi), Auteur = auteur }));
        });
    }

    /// <summary>
    /// LES SUITES D'UN EVENEMENT SURVENU D'UNE INSTANCE (lot 38 du plan-9ec7f16d ; OPE_DEPOT.cs:174-276, OPE_EVENEMENT.cs:109-133) : son depot si son code depose sur une instance -- la categorie du code
    /// ou celle de l'agent, la date de l'evenement jamais apres aujourd'hui, le numero de la serie, le certificat DEPOT_INS au document interne ou aux destinataires choisis --, sa piece numerisee, et a
    /// defaut de piece le code-barre a coller sur le document. Tout se controle ici ; rend ce qui s'ecrira, ou null apres une erreur.
    /// </summary>
    private static async Task<Func<GesteEnCours, Ecrits, int, DateTime, CancellationToken, Task>?> SuitesEvenementAsync(GesteEnCours geste, Cible i, Dictionary<string, string> s, string code, DateTime date,
        List<ChampEnErreur> erreurs, CancellationToken ct)
    {
        const string S = SectionEvenements;
        string V(string champ) => s.GetValueOrDefault(champ, "").Trim();
        bool Faute(string champ, string message) { erreurs.Add(Erreur(S, champ, message)); return true; }
        List<EditionsEvenementV2.Destinataire>? lue = null;
        async Task<List<EditionsEvenementV2.Destinataire>> Liste()
            => lue ??= await EditionsEvenementV2.ListeAsync(geste, new EditionsEvenementV2.Instance(i.Id, i.Role, null, null, null, null), new EditionsEvenementV2.Acteurs(true), ct);
        var depot = await DepotsInstanceV2.CodeAsync(geste, code, ct);
        EditionsV2.ParametreEdition? certificat = null;
        IReadOnlyList<EditionsEvenementV2.Destinataire> destinataires = [new() { ParDefaut = "1" }];
        if (depot is null)
        {
            foreach (var champ in new[] { DepotsPcV2.ChampCategorie, DepotsInstanceV2.ChampDestinatairesCertificat })
                if (V(champ).Length > 0 && Faute(champ, $"Le code {code} ne dépose rien sur une affaire (CODE_EVE_PRO) : videz « {champ} ».")) return null;
        }
        else
        {
            var (choisi, refusCategorie) = await DepotsPcV2.CategorieAsync(geste, depot, V(DepotsPcV2.ChampCategorie), ct);
            if (choisi is null) { Faute(DepotsPcV2.ChampCategorie, refusCategorie!); return null; }
            depot = choisi;
            if (depot.SerieDepot is null) { Faute(DepotsPcV2.ChampCategorie, $"La catégorie de dépôt « {depot.Categorie} » du code « {code} » n'a pas de série de numéros dans la base du greffe."); return null; }
            if (date.Date > geste.Maintenant.Date) { Faute(ChampDateEvenement, $"Le code {code} dépose l'événement à sa date : elle ne peut pas être postérieure à aujourd'hui."); return null; }
            var prevention = (await RelancesRsurv.ColonnesAsync(geste, "v2.INSTANCE", ct)).Contains("INSTN_ID_PREVE")
                             && await RelancesRsurv.Scalaire(geste, "SELECT INSTN_ID_PREVE FROM v2.INSTANCE WHERE INSTN_ID_INSTN = @i", ct, new SqlParameter("@i", i.Id)) is not (null or DBNull);
            var (parametre, refusCertificat) = await DepotsPcV2.CertificatPrevuAsync(geste, S, depot, ct, prevention ? DepotsInstanceV2.ParametreInstancePrevention : DepotsInstanceV2.ParametreInstance,
                demande: V(DepotsInstanceV2.ChampDestinatairesCertificat).Length > 0);
            if (refusCertificat is IssueGeste.Refus { Erreurs: var fautifs }) { erreurs.AddRange(fautifs); return null; }
            certificat = parametre;
            if (V(DepotsInstanceV2.ChampDestinatairesCertificat).Equals(DepotsInstanceV2.AucunDestinataire, StringComparison.OrdinalIgnoreCase)) certificat = null;
            else if (V(DepotsInstanceV2.ChampDestinatairesCertificat) is { Length: > 0 } saisis)
            {
                if (certificat is null) { Faute(DepotsInstanceV2.ChampDestinatairesCertificat, $"Sans certificat de dépôt, personne ne le reçoit : videz ce champ, ou décochez « {DepotsPcV2.ChampSansCertificat} »."); return null; }
                var (retenus, refus) = DepotsInstanceV2.Retenir(await Liste(), saisis, $"de l'instance {i.Role}");
                if (retenus is null) { Faute(DepotsInstanceV2.ChampDestinatairesCertificat, refus!); return null; }
                destinataires = retenus;
            }
        }
        var (piece, champPiece, refusPiece) = await DepotsInstanceV2.PieceAsync(geste, V(DepotsInstanceV2.ChampPiece), V(DepotsInstanceV2.ChampDestinatairesPiece), Liste, $"de l'instance {i.Role}", ct);
        if (refusPiece is not null) { Faute(champPiece!, refusPiece); return null; }
        var (choisis, refusChoix) = await DepotsInstanceV2.ChoisisAsync(V(DepotsInstanceV2.ChampDestinatairesEditions), Liste, $"de l'instance {i.Role}");
        if (refusChoix is not null) { Faute(DepotsInstanceV2.ChampDestinatairesEditions, refusChoix); return null; }
        var role = i.Role;
        var idInstance = i.Id;
        return async (g, e, idEvenement, jour, c) =>
        {
            if (choisis is not null) e.Choisis[idEvenement] = choisis;
            var numeros = await EditionsEvenement.NumerosAsync(g, idInstance, role, c);
            if (depot is not null)
            {
                var (numero, refusNumero) = await CreationV2.NumeroAsync(g, depot.SerieDepot!, jour.Year, c);
                if (numero is null) throw new InvalidOperationException(refusNumero);
                var (idDepot, source) = await DepotsPcV2.EcrireDepotPcAsync(g, idEvenement, numero, depot.Categorie, jour, c);
                e.Precisions.Add($"son dépôt n° {numero}");
                e.Traces.Add(new("affaire", $"le dépôt {numero} de l'événement {code}", idDepot.ToString(CultureInfo.InvariantCulture), "a cree", null,
                    new { Numero = numero, depot.Categorie, Date = FormeLigne.DateFiche(jour), Instance = role }));
                if (certificat is not null)
                    e.SuitesEvenements.Add(async (g2, idDemande, numeroDemande, precisions, c2) =>
                    {
                        foreach (var d in destinataires)
                            await DepotsPcV2.EcrireCertificatAsync(g2, certificat, new DepotsPcV2.DepotEcrit(idEvenement, idDepot, numero, idDemande, numeroDemande, 0, source, null, null), c2,
                                autre: d.EstDocumentInterne ? null : d, titre: certificat.Code == DepotsInstanceV2.ParametreInstance ? "Certificat de dépôt" : "Certificat de dépôt d'instance de prévention", numeros: numeros);
                        precisions.Add($"certificat du dépôt {numero}");
                    });
            }
            if (piece is not null)
                e.SuitesEvenements.Add(async (g2, idDemande, _, precisions, c2) =>
                    precisions.Add(await DepotsInstanceV2.EcrirePieceAsync(g2, idDemande, idEvenement, code, jour, role, "l'instance", piece, c2, numeros)));
            else if ((await RelancesRsurv.ColonnesAsync(g, "v2.EVENEMENT_PROCEDURE", c)).Contains("EVNPR_AVEC_PIECE_NUMERISE")
                     && await RelancesRsurv.Scalaire(g, "SELECT EVNPR_AVEC_PIECE_NUMERISE FROM v2.EVENEMENT_PROCEDURE WHERE EVNPR_ID_EVNPR = @e", c, new SqlParameter("@e", idEvenement)) is true)
                e.ANumeriser.Add(idEvenement);
        };
    }

    /// <summary>Un evenement FUTUR saisi (EvenementProcedure.CreateEvenementProcedure, survenu faux : type et piece du code, numero source, numero
    /// d'ordre suivant -- Instance.AddEvenementProcedure, Instance.cs:589-602) a ses dates.</summary>
    private static async Task<int> FuturAsync(GesteEnCours geste, int idInstance, string code, DateTime? fixe, DateTime? mini, DateTime? maxi,
                                              CancellationToken ct)
    {
        var col = await RelancesRsurv.ColonnesAsync(geste, "v2.EVENEMENT_PROCEDURE", ct);
        int ordre;
        await using (var r = await geste.LireAsync("SELECT COUNT(*) + 1 FROM v2.EVENEMENT_PROCEDURE WHERE EVNPR_ID_INSTN = @i", ct, new SqlParameter("@i", idInstance)))
        {
            await r.ReadAsync(ct);
            ordre = r.GetInt32(0);
        }
        string? type = null; var piece = false; string? nature = null, deposant = null;
        await using (var r = await geste.LireAsync("""
            SELECT R_CODEEVEPRO_TYPE_EVE_PRO, CONVERT(bit, ISNULL(R_CODEEVEPRO_AVEC_PIECE_NUMERISE_INSMES, 0)) AS Piece, R_CODEEVEPRO_NATURE_DOC_GED,
                   R_CODEEVEPRO_TYPE_DEPOSANT_GED FROM v2.CODE_EVE_PRO WHERE R_CODEEVEPRO_VALEUR = @c
            """, ct, new SqlParameter("@c", code)))
            if (await r.ReadAsync(ct))
            {
                type = FormeLigne.Texte(r, "R_CODEEVEPRO_TYPE_EVE_PRO") is { Length: > 0 } t ? t : null;
                piece = r["Piece"] is true;
                nature = FormeLigne.Texte(r, "R_CODEEVEPRO_NATURE_DOC_GED") is { Length: > 0 } n ? n : null;
                deposant = FormeLigne.Texte(r, "R_CODEEVEPRO_TYPE_DEPOSANT_GED") is { Length: > 0 } dpt ? dpt : null;
            }
        var valeurs = new Dictionary<string, object?>
        {
            ["EVNPR_ID_INSTN"] = idInstance, ["EVNPR_NUM_ORDRE"] = (short)ordre, ["EVNPR_CODE_EVE_PRO"] = code, ["EVNPR_SURVENU"] = false,
            ["EVNPR_DELAI_EXPIRE"] = false, ["EVNPR_NUMERO_SOURCE"] = Guid.NewGuid().ToString().ToUpperInvariant(), ["EVNPR_TYPE_EVE_PRO"] = type,
            ["EVNPR_DATE_FIXE"] = fixe, ["EVNPR_DATE_MINI"] = mini, ["EVNPR_DATE_MAXI"] = maxi, ["EVNPR_AVEC_PIECE_NUMERISE"] = piece,
            ["EVNPR_NATURE_DOC_GED"] = nature, ["EVNPR_TYPE_DEPOSANT_GED"] = deposant,
        };
        return await InsererAsync(geste, "v2.EVENEMENT_PROCEDURE", "EVNPR_ID_EVNPR", valeurs.Where(v => col.Contains(v.Key)).ToDictionary(v => v.Key, v => v.Value), ct);
    }

    // ------------------------------------------------------------------ OUTILS

    /// <summary>PROC_XAFF ne charge une etape que si l'instance en a deja un element (SetPhase, PROC_XAFF.cs:69-162 : MetierNature = Entree
    /// sinon) : il n'en cree pas le premier.</summary>
    private static string XaffSansEtape(string etape, string source)
        => $"PROC_XAFF n'ouvre l'étape « {etape} » que si l'instance en a déjà ({source}) : le premier se saisit par l'écran « Instance judiciaire » (MJUD).";

    private static object? Nul(string valeur) => valeur.Length == 0 ? null : valeur;

    /// <summary>Le code <paramref name="valeur"/> est-il dans <paramref name="table"/> (et utilisable en saisie quand la table porte
    /// <paramref name="utilisable"/>) ? Une table absente (base de banc partielle) ne restreint pas.</summary>
    private static async Task<bool> ExisteAsync(GesteEnCours geste, string table, string colonne, string valeur, CancellationToken ct, string? utilisable = null)
    {
        if (await RelancesRsurv.Scalaire(geste, $"SELECT OBJECT_ID(N'{table}')", ct) is null or DBNull) return true;
        var saisie = utilisable is not null && (await RelancesRsurv.ColonnesAsync(geste, table, ct)).Contains(utilisable) ? $" AND {utilisable} = 1" : "";
        await using var r = await geste.LireAsync($"SELECT COUNT(*) FROM {table} WHERE {colonne} = @v{saisie}", ct, new SqlParameter("@v", valeur));
        await r.ReadAsync(ct);
        return r.GetInt32(0) > 0;
    }

    /// <summary>Insere <paramref name="valeurs"/> (les colonnes que la table porte, completees des DEFAULT de RIG_DEV : CreationV2.InsererAsync).</summary>
    private static async Task<int> InsererAsync(GesteEnCours geste, string table, string id, IReadOnlyDictionary<string, object?> valeurs, CancellationToken ct)
    {
        var col = await RelancesRsurv.ColonnesAsync(geste, table, ct);
        return await CreationV2.InsererAsync(geste, table, id, valeurs.Where(v => col.Contains(v.Key)).ToDictionary(v => v.Key, v => v.Value), ct);
    }

    /// <summary>Met a jour la ligne <paramref name="id"/> : les colonnes que la table porte.</summary>
    private static async Task MettreAJourAsync(GesteEnCours geste, string table, string colonneId, int id, IReadOnlyDictionary<string, object?> valeurs,
                                               CancellationToken ct)
    {
        var col = await RelancesRsurv.ColonnesAsync(geste, table, ct);
        var presentes = valeurs.Where(v => col.Contains(v.Key)).ToList();
        if (presentes.Count == 0) return;
        var ps = presentes.Select(v => new SqlParameter("@" + v.Key, v.Value ?? DBNull.Value)).Append(new SqlParameter("@id_ligne", id)).ToArray();
        await geste.EcrireAsync($"UPDATE {table} SET {string.Join(", ", presentes.Select(v => $"{v.Key} = @{v.Key}"))} WHERE {colonneId} = @id_ligne", ct, ps);
    }

    // ------------------------------------------------------------------ LA FICHE : les six sections, listes puis champs d'un element

    /// <summary>Les six sections de la fiche de l'instance <paramref name="i"/> ; <paramref name="modifiable"/> : sans verrou.</summary>
    internal static async Task<SectionFiche[]> SectionsAsync(SqlConnection cn, Cible i, DateTime maintenant, bool modifiable, CancellationToken ct)
    {
        ChampFiche[] Saisie(string section) => [.. Saisissables[section].Where(c => !i.Xaff || !TextesProcedure.Contains(c)).Select(c => new ChampFiche(c, Cases.Contains(c) ? FormeLigne.Case(false) : "")
        {
            Modifiable = modifiable && (section != SectionAppels || i.TypeInstance is not ("IP" or "DD")),
        })];

        // Une base de banc partielle n'a pas toutes les colonnes : une colonne absente se lit vide.
        var colP = await ColonnesAsync(cn, "v2.PARTIE", ct);
        var colA = await ColonnesAsync(cn, "pcol.AppelAffaire", ct);
        var colC = await ColonnesAsync(cn, "pcol.Audience", ct);
        var colD = await ColonnesAsync(cn, "v2.DECISION_JUDICIAIRE", ct);
        var colE = await ColonnesAsync(cn, "v2.EVENEMENT_PROCEDURE", ct);
        static string C(HashSet<string> cols, string alias, string col) => cols.Contains(col) ? $"{alias}.{col}" : "NULL";

        // Parties ; la representation montre l'avocat postulant repertorie (son abrege).
        var colM = await ColonnesAsync(cn, "v2.MANDATAIRE", ct);
        var avocat = colP.Contains("PRT_ID_MNDTR_POS") && colM.Contains("MNDTR_ABREGE")
            ? "(SELECT m.MNDTR_ABREGE FROM v2.MANDATAIRE AS m WHERE m.MNDTR_ID_MNDTR = p.PRT_ID_MNDTR_POS)" : "NULL";
        var parties = await LignesAsync(cn, $"""
            SELECT LEFT(p.PRT_QUALIF_PARTIE, 1) AS Q, p.PRT_QUALIF_PARTIE, p.PRT_CIVILITE, p.PRT_DESIGNATION, p.PRT_NOM, p.PRT_SIREN,
                   {C(colP, "p", "PRT_MODE_PRESENTATION")} AS PRT_MODE_PRESENTATION, {avocat} AS Avocat
            FROM v2.PARTIE AS p WHERE p.PRT_ID_INSTN = @id ORDER BY p.PRT_NUM_ORDRE, p.PRT_ID_PRT
            """, i.Id, r =>
        {
            var civ = FormeLigne.Texte(r, "PRT_CIVILITE");
            var des = FormeLigne.Texte(r, "PRT_DESIGNATION") is { Length: > 0 } d ? d : FormeLigne.Texte(r, "PRT_NOM");
            return [FormeLigne.Texte(r, "Q"), FormeLigne.Texte(r, "PRT_QUALIF_PARTIE"), civ is "" or "PM" or "ND" ? des : $"{civ} {des}",
                    FormeLigne.Siren(FormeLigne.Texte(r, "PRT_SIREN")), FormeLigne.Joindre(FormeLigne.Texte(r, "PRT_MODE_PRESENTATION"), FormeLigne.Texte(r, "Avocat"))];
        }, ct);
        ChampFiche Liste(string libelle, string q) => new(libelle, "")
        {
            Colonnes = ["N°", "Qualifiant", "Désignation", "SIREN", "Représentation"],
            Lignes = [.. parties.Where(l => l[0] == q).Select((l, n) => new[] { (n + 1).ToString(CultureInfo.InvariantCulture), l[1], l[2], l[3], l[4] })],
        };
        var sectionParties = new SectionFiche(SectionParties,
            [Liste("Demandeurs", "D"), Liste("Défendeurs", "F"), Liste("Intervenants", "I"), .. Saisie(SectionParties)]);

        // Appels.
        var appels = await LignesAsync(cn, $"""
            SELECT a.DateAudience, ISNULL(a.Heure, '') AS H, {C(colC, "a", "Chambre")} AS C, {C(colA, "aa", "TypeClassement")} AS T
            FROM pcol.AppelAffaire AS aa JOIN pcol.Audience AS a ON a.Id = aa.IdAudience
            WHERE aa.IdInstance = @id ORDER BY a.DateAudience, a.Heure, aa.NumeroOrdre, aa.Id
            """, i.Id, r =>
        {
            var date = FormeLigne.DateDe(r, "DateAudience");
            var heure = FormeLigne.Texte(r, "H");
            return [FormeLigne.Date(date), heure, FormeLigne.Texte(r, "C"), FormeLigne.Texte(r, "T"), Futur(date, heure, maintenant) ? "futur" : "passé",
                    FormeLigne.DateFiche(date)];
        }, ct);
        var sectionAppels = new SectionFiche(SectionAppels,
        [
            new("Dernier appel", appels.LastOrDefault(a => a[4] == "passé")?[5] ?? ""),
            new("Prochain appel", appels.FirstOrDefault(a => a[4] == "futur")?[5] ?? ""),
            new("Liste des appels", "")
            {
                Colonnes = ["N°", "Date d'audience", "Heure", "Chambre", "Type de classement", "Appel"],
                Lignes = [.. appels.Select((a, n) => new[] { (n + 1).ToString(CultureInfo.InvariantCulture), a[0], a[1], a[2], a[3], a[4] })],
            },
            .. Saisie(SectionAppels),
        ]);

        // Decisions.
        var decisions = await LignesAsync(cn, $"""
            SELECT d.DCJDC_DATE_PREVUE, d.DCJDC_DATE, d.DCJDC_TYPE_DECISION, t.R_TYPEDECISI_LIBELLE_ECRAN,
                   {C(colD, "d", "DCJDC_SENS_GENERAL")} AS DCJDC_SENS_GENERAL, {C(colD, "d", "DCJDC_NUM_REPERTOIRE")} AS DCJDC_NUM_REPERTOIRE
            FROM v2.DECISION_JUDICIAIRE AS d LEFT JOIN v2.TYPE_DECISION AS t ON t.R_TYPEDECISI_VALEUR = d.DCJDC_TYPE_DECISION
            WHERE d.DCJDC_ID_INSTN = @id ORDER BY d.DCJDC_NUM_ORDRE, d.DCJDC_ID_DCJDC
            """, i.Id, r => [FormeLigne.Date(FormeLigne.DateDe(r, "DCJDC_DATE_PREVUE")), FormeLigne.Date(FormeLigne.DateDe(r, "DCJDC_DATE")),
                              FormeLigne.Joindre(FormeLigne.Texte(r, "DCJDC_TYPE_DECISION"), FormeLigne.Texte(r, "R_TYPEDECISI_LIBELLE_ECRAN")),
                              FormeLigne.Texte(r, "DCJDC_SENS_GENERAL"), FormeLigne.Texte(r, "DCJDC_NUM_REPERTOIRE")], ct);
        // Les voies de recours des decisions (OPE_VOIE_RECOURS), par le rang de leur decision.
        var colV = await ColonnesAsync(cn, "v2.VOIE_RECOURS", ct);
        var recours = colV.Contains("VRCRS_TYPE_RECOURS") ? await LignesAsync(cn, $"""
            SELECT (SELECT COUNT(*) FROM v2.DECISION_JUDICIAIRE AS x WHERE x.DCJDC_ID_INSTN = d.DCJDC_ID_INSTN
                    AND (x.DCJDC_NUM_ORDRE < d.DCJDC_NUM_ORDRE OR (x.DCJDC_NUM_ORDRE = d.DCJDC_NUM_ORDRE AND x.DCJDC_ID_DCJDC <= d.DCJDC_ID_DCJDC))) AS Rang,
                   v.VRCRS_TYPE_RECOURS, {C(colV, "v", "VRCRS_DATE_ACTE")} AS DateActe, {C(colV, "v", "VRCRS_DATE_RECEPTION")} AS Reception,
                   {C(colV, "v", "VRCRS_SENS_GENERAL")} AS Sens
            FROM v2.VOIE_RECOURS AS v JOIN v2.DECISION_JUDICIAIRE AS d ON d.DCJDC_ID_DCJDC = v.VRCRS_ID_DCJDC
            WHERE d.DCJDC_ID_INSTN = @id ORDER BY d.DCJDC_NUM_ORDRE, d.DCJDC_ID_DCJDC, v.VRCRS_ID_VRCRS
            """, i.Id, r => [Convert.ToString(r["Rang"], CultureInfo.InvariantCulture) ?? "", FormeLigne.Texte(r, "VRCRS_TYPE_RECOURS"),
                              FormeLigne.Date(FormeLigne.DateDe(r, "DateActe")), FormeLigne.Date(FormeLigne.DateDe(r, "Reception")), FormeLigne.Texte(r, "Sens")], ct)
            : [];
        var sectionDecision = new SectionFiche(SectionDecision,
        [
            new("Décisions judiciaires", "")
            {
                Colonnes = ["N°", "Date prévue", "Date", "Type de décision", "Sens général", "N° de minute"],
                Lignes = [.. decisions.Select((d, n) => new[] { (n + 1).ToString(CultureInfo.InvariantCulture), d[0], d[1], d[2], d[3], d[4] })],
            },
            new("Voies de recours", "") { Colonnes = ["Décision n°", "Type de recours", "Date de l'acte", "Réception", "Sens général"], Lignes = recours },
            .. Saisie(SectionDecision),
        ]);

        // Chefs de demande.
        var colH = await ColonnesAsync(cn, "v2.CHEF_DEMANDE", ct);
        var chefs = await LignesAsync(cn, $"""
            SELECT c.CHFDM_CODE_CHEF, {C(colH, "c", "CHFDM_SOMME")} AS CHFDM_SOMME, {C(colH, "c", "CHFDM_TEXTE_DEMANDE")} AS CHFDM_TEXTE_DEMANDE FROM v2.CHEF_DEMANDE AS c WHERE c.CHFDM_ID_INSTN = @id ORDER BY c.CHFDM_NUM_ORDRE, c.CHFDM_ID_CHFDM
            """, i.Id, r => [FormeLigne.Texte(r, "CHFDM_CODE_CHEF"),
                              r["CHFDM_SOMME"] is DBNull ? "" : Convert.ToDecimal(r["CHFDM_SOMME"], CultureInfo.InvariantCulture).ToString("0.00", CultureInfo.GetCultureInfo("fr-FR")),
                              FormeLigne.Texte(r, "CHFDM_TEXTE_DEMANDE")], ct, "v2.CHEF_DEMANDE");
        var sectionChef = new SectionFiche(SectionChef,
        [
            new("Chefs de demande", "")
            {
                Colonnes = ["N°", "Code chef", "Somme", "Demande"],
                Lignes = [.. chefs.Select((c, n) => new[] { (n + 1).ToString(CultureInfo.InvariantCulture), c[0], c[1], c[2] })],
            },
            .. Saisie(SectionChef),
        ]);

        // Calendrier.
        var colK = await ColonnesAsync(cn, "v2.ETAPE_CALENDRIER", ct);
        var etapes = await LignesAsync(cn, $"""
            SELECT {C(colK, "e", "ETPCA_NUM_ORDRE")} AS ETPCA_NUM_ORDRE, {C(colK, "e", "ETPCA_DATE")} AS ETPCA_DATE,
                   {C(colK, "e", "ETPCA_CODE_ETAPE_CALENDRIER")} AS ETPCA_CODE_ETAPE_CALENDRIER
            FROM v2.ETAPE_CALENDRIER AS e WHERE e.ETPCA_ID_INSTN = @id ORDER BY 1, e.ETPCA_ID_ETPCA
            """, i.Id, r => [Convert.ToString(r["ETPCA_NUM_ORDRE"], CultureInfo.InvariantCulture) ?? "", FormeLigne.Date(FormeLigne.DateDe(r, "ETPCA_DATE")),
                              FormeLigne.Texte(r, "ETPCA_CODE_ETAPE_CALENDRIER")], ct, "v2.ETAPE_CALENDRIER");
        var colI = await ColonnesAsync(cn, "v2.INSTANCE", ct);
        var calendrier = await LignesAsync(cn, $"SELECT INSTN_CALENDRIER, {C(colI, "i", "INSTN_DATE_DEBUT_CAL")} AS INSTN_DATE_DEBUT_CAL FROM v2.INSTANCE AS i WHERE i.INSTN_ID_INSTN = @id", i.Id,
            r => [FormeLigne.Texte(r, "INSTN_CALENDRIER"), FormeLigne.DateFiche(FormeLigne.DateDe(r, "INSTN_DATE_DEBUT_CAL"))], ct, "v2.INSTANCE", "INSTN_CALENDRIER");
        var cal = calendrier.FirstOrDefault() ?? ["", ""];
        var sectionCalendrier = new SectionFiche(SectionCalendrier,
        [
            new("Étapes du calendrier", "") { Colonnes = ["N°", "Date", "Étape"], Lignes = etapes },
            new(ChampCalendrier, cal[0]) { Modifiable = modifiable }, new(ChampPointDepart, cal[1]) { Modifiable = modifiable },
            new(ChampSupprimerCalendrier, FormeLigne.Case(false)) { Modifiable = modifiable },
        ]);

        // Evenements : n° = rang dans l'ordre EVNPR_NUM_ORDRE, survenus puis futurs et expires (PROC_MJUD.cs:259-268).
        var evenements = await LignesAsync(cn, $"""
            SELECT CONVERT(bit, ISNULL(e.EVNPR_SURVENU, 0)) AS S, e.EVNPR_DELAI_EXPIRE, e.EVNPR_DATE, {C(colE, "e", "EVNPR_DATE_FIXE")} AS EVNPR_DATE_FIXE,
                   {C(colE, "e", "EVNPR_DATE_MINI")} AS EVNPR_DATE_MINI, {C(colE, "e", "EVNPR_DATE_MAXI")} AS EVNPR_DATE_MAXI,
                   e.EVNPR_CODE_EVE_PRO, c.R_CODEEVEPRO_LIBELLE_ECRAN
            FROM v2.EVENEMENT_PROCEDURE AS e LEFT JOIN v2.CODE_EVE_PRO AS c ON c.R_CODEEVEPRO_VALEUR = e.EVNPR_CODE_EVE_PRO
            WHERE e.EVNPR_ID_INSTN = @id ORDER BY e.EVNPR_NUM_ORDRE, e.EVNPR_ID_EVNPR
            """, i.Id, r => [r["S"] is true ? "1" : "0", r["EVNPR_DELAI_EXPIRE"] is true ? "expiré" : "", FormeLigne.Date(FormeLigne.DateDe(r, "EVNPR_DATE")),
                              FormeLigne.Date(FormeLigne.DateDe(r, "EVNPR_DATE_FIXE") ?? FormeLigne.DateDe(r, "EVNPR_DATE_MAXI") ?? FormeLigne.DateDe(r, "EVNPR_DATE_MINI")),
                              FormeLigne.Joindre(FormeLigne.Texte(r, "EVNPR_CODE_EVE_PRO"), FormeLigne.Texte(r, "R_CODEEVEPRO_LIBELLE_ECRAN"))], ct);
        var numerotes = evenements.Select((e, n) => (N: (n + 1).ToString(CultureInfo.InvariantCulture), E: e)).ToList();
        var sectionEvenements = new SectionFiche(SectionEvenements,
        [
            new("Événements survenus", "") { Colonnes = ["N°", "Date", "Événement"], Lignes = [.. numerotes.Where(x => x.E[0] == "1").Select(x => new[] { x.N, x.E[2], x.E[4] })] },
            new("Événements futurs", "") { Colonnes = ["N°", "Date limite", "Événement", "Délai"], Lignes = [.. numerotes.Where(x => x.E[0] == "0").Select(x => new[] { x.N, x.E[3], x.E[4], x.E[1] })] },
            .. Saisie(SectionEvenements),
        ]);
        return [sectionParties, sectionAppels, sectionDecision, sectionChef, sectionCalendrier, sectionEvenements];
    }

    internal const string SectionCoffreFort = "Coffre-fort";

    /// <summary>
    /// LE COFFRE-FORT de l'instance (ETP_COFFRE_FORT de PROC_MJUD, montre quand l'instance a des depots, PROC_MJUD.cs:267-274 ; OPE_COFFRE_FORT :
    /// une grille en lecture, :32-129, de Instance.ListeCoffreFort -- DEMAT_CFEC dont CFEC_NUM_ENTITE est le role, Instance.cs:448-450,
    /// DematCFEC.cs:203-215). Colonnes (DematCFEC.cs:54-115) : Date AR Infogreffe (CFEC_DATE_RECEPTION_AR, vide avant 1801), Etat (libelle
    /// d'ETAT_TRAITMENT), Nature doc, Date avis depot coffre (CFEC_DATE_DEPOT), Destinataire (son type, puis le mandataire de PC ou le destinataire
    /// institutionnel). RIG v2 n'y ecrit rien : le bouton de l'avis de depot telecharge la preuve par le service Infogreffe (CoffreFortExtensions.
    /// GetSuiviDepot, :25-52), et la « Date envoi infogreffe » se lit dans la base EDI (FLUX_SORTANT, :54-71) -- ni l'un ni l'autre n'est dans la
    /// base V3.
    /// </summary>
    internal static async Task<SectionFiche> CoffreFortAsync(SqlConnection cn, string role, CancellationToken ct)
    {
        var col = await ColonnesAsync(cn, "v2.DEMAT_CFEC", ct);
        var lignes = new List<string[]>();
        if (col.Contains("CFEC_NUM_ENTITE"))
        {
            string C(string c) => col.Contains(c) ? "c." + c : "NULL";
            var etat = (await ColonnesAsync(cn, "v2.ETAT_TRAITMENT", ct)).Contains("R_ETATTRAITM_LIBELLE_ECRAN")
                ? $"(SELECT TOP (1) t.R_ETATTRAITM_LIBELLE_ECRAN FROM v2.ETAT_TRAITMENT AS t WHERE t.R_ETATTRAITM_VALEUR = {C("CFEC_ETAT")})" : C("CFEC_ETAT");
            var mandataire = (await ColonnesAsync(cn, "v2.MANDATAIRE_PC", ct)).Contains("MNDPC_NOM")
                ? $"(SELECT TOP (1) RTRIM(m.MNDPC_NOM) FROM v2.MANDATAIRE_PC AS m WHERE m.MNDPC_ID_MNDPC = {C("CFEC_ID_DESTINATAIRE")})" : "NULL";
            var institution = (await ColonnesAsync(cn, "v2.DESTINATAIRE_INSTITUTIONNEL", ct)).Contains("DTINS_LIBELLE")
                ? $"(SELECT TOP (1) d.DTINS_LIBELLE FROM v2.DESTINATAIRE_INSTITUTIONNEL AS d WHERE d.DTINS_CODE = {C("CFEC_TYPE_DE_DESTINATAIRE")})" : "NULL";
            await using var r = await LectureV2.LireAsync(cn, $"""
                SELECT {C("CFEC_DATE_RECEPTION_AR")} AS Ar, {etat} AS Etat, {C("CFEC_NATURE_DOC")} AS Nature, {C("CFEC_DATE_DEPOT")} AS Depot,
                       {C("CFEC_TYPE_DE_DESTINATAIRE")} AS TypeDest, ISNULL({C("CFEC_ID_DESTINATAIRE")}, 0) AS IdDest, {mandataire} AS Mandataire,
                       {institution} AS Institution
                FROM v2.DEMAT_CFEC AS c WHERE c.CFEC_NUM_ENTITE = @role ORDER BY c.CFEC_ID_CFEC
                """, ct, new SqlParameter("@role", role));
            while (await r.ReadAsync(ct))
            {
                var ar = FormeLigne.DateDe(r, "Ar");
                var nom = Convert.ToInt32(r["IdDest"], CultureInfo.InvariantCulture) != 0 ? FormeLigne.Texte(r, "Mandataire") : FormeLigne.Texte(r, "Institution");
                lignes.Add([ar is { Year: >= 1801 } ? FormeLigne.Date(ar) : "", FormeLigne.Texte(r, "Etat"), FormeLigne.Texte(r, "Nature"),
                            FormeLigne.Date(FormeLigne.DateDe(r, "Depot")), nom.Length > 0 ? $"{FormeLigne.Texte(r, "TypeDest")} - {nom}" : FormeLigne.Texte(r, "TypeDest")]);
            }
        }
        return new SectionFiche(SectionCoffreFort,
        [
            new("Dépôts au coffre-fort", "")
            {
                Colonnes = ["Date AR Infogreffe", "État", "Nature doc", "Date avis dépôt coffre", "Destinataire"], Lignes = [.. lignes],
            },
        ]);
    }

    private static async Task<HashSet<string>> ColonnesAsync(SqlConnection cn, string table, CancellationToken ct)
    {
        var cols = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        await using var cmd = new SqlCommand("SELECT name FROM sys.columns WHERE object_id = OBJECT_ID(@t)", cn);
        cmd.Parameters.AddWithValue("@t", table);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) cols.Add(r.GetString(0));
        return cols;
    }

    /// <summary>Les lignes d'une sous-liste ; aucune si <paramref name="table"/> (ou sa <paramref name="colonne"/>) manque a la base (banc partiel).</summary>
    private static async Task<string[][]> LignesAsync(SqlConnection cn, string sql, int id, Func<SqlDataReader, string[]> ligne, CancellationToken ct,
                                                      string? table = null, string? colonne = null)
    {
        if (table is not null)
        {
            await using var t = new SqlCommand(colonne is null ? "SELECT OBJECT_ID(@t)" : "SELECT COL_LENGTH(@t, @c)", cn);
            t.Parameters.AddWithValue("@t", table);
            if (colonne is not null) t.Parameters.AddWithValue("@c", colonne);
            if (await t.ExecuteScalarAsync(ct) is null or DBNull) return [];
        }
        var lignes = new List<string[]>();
        await using var r = await LectureV2.LireAsync(cn, sql, ct, new SqlParameter("@id", id));
        while (await r.ReadAsync(ct)) lignes.Add(ligne(r));
        return [.. lignes];
    }
}
