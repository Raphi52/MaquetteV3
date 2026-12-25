namespace RigV3Desktop.Pont.EcransGeneres;

// fix-ok: libelles de bouton final non cites par leur fiche (grep des 14, mesure : « Enregistrer » absent de PARTIES, MDJUD, XLIEN ; « Voir le recapitulatif » absent de CHORGANESENMASSE ; « Valider » absent de MDIL) : remplaces par le libelle cite, ligne donnee en commentaire ; decision chef 13:18.
// LE VERBE MODIFIER, blocs « L'affaire », « Defaire » et « En masse » du menu (14 ecrans) :
// Instance judiciaire, Procedure collective, Mentions en marge, Diligences RCS, Mots
// directeurs, Repertoire, Parties d'une instance, Beneficiaires d'un dossier, Liens entre
// PC, Supprimer une instance, Liberer une affaire, Changer le juge-commissaire, Changer les
// organes, Debiteurs multiples.
//
// Chaque descripteur reprend sa fiche RIG v2 (Documentation\reference\proc\proc_<code>.md).
// Quand la section « Detail OPE » contredit le reste de la fiche, elle fait foi (le code lu
// le confirme) : PROC_MDJUD (une chaine de mots, pas une grille), PROC_XXAFF (le role reel
// est la suppression d'une instance), PROC_LIBAFFAIRE (ni verification ni filtre texte dans
// le code), PROC_CHORGANESENMASSE (un ecran de recherche par juge-commissaire, qui
// n'enregistre aucun changement : la description du menu parle de mandataires, on suit la fiche).
//
// Le rang 2 est la teinte du verbe Modifier (decision du chef) : sa classe rig-tcw__rang-2
// vit dans wwwroot/rig-ecrans-generes.css (lot 9), que tests/EcransGeneresCheck lit aussi.
//
// Les lignes sont une demonstration ANONYME (noms fictifs).
//
// fix-ok: lot 3 du plan « RIG v3 100 % fonctionnel » (26/11/2026), cinq descripteurs alignes sur le code V2 lu, chacun a sa
// ligne citee la ou il change : un champ que la fiche V2 porte et que le descripteur oubliait (numero d'AJ, pays de
// naissance, case Actif), un type mal pose (dates, zones), des groupes sans source (Repertoire).
public sealed class DomaineModifierAffaire : IDomaineEcrans
{
    public IEnumerable<DescripteurEcran> Ecrans() =>
    [
        new DescripteurEcran
        {
            // « Modifier une instance » (plan-2e5c5f29, lot 1, 21/12/2026) : le titre suit le libelle du menu (EcransGeneresCheck). Le journal des
            // gestes garde l'ecran sous « Instance judiciaire » (EcrivainInstanceJudiciaire.NomEcran) : la regle « Modifiée » de la liste relit
            // les gestes deja faits sous ce nom.
            Code = "PROC_MJUD", Titre = "Modifier une instance", Sujet = "instances judiciaires",
            Forme = FormeEcran.Fiche,
            Recherche = "Rechercher une instance, un numéro de rôle, un nom…",
            Criteres = ["Numéro de rôle", "Nom courant"],
            // Valider : la fiche decrit une etape de validation (l.31 « Afficher post-validation », l.209 « après validation ») sans nommer le bouton ; boutons cites l.298-305 : GED, LANCER REDA, POOL_EDIT, INTERROMPRE. A confirmer.
            Valider = "Valider",
            Rang = 2,
            Etats = [.. EtatsEcran.Trois("À modifier", "En cours", "Modifiée"), new EtatEcran("EnAttente", "Verrouillée", "en-attente")],
            // Un groupe par METIER, par le type du numero de role (Serveur/Socle/EcransGeneres/LecteurInstanceJudiciaire.cs, GroupeDuType) :
            // JRJC, JROP, JRCT-JRORC-JRDD, JRREF, JRIP, JRPC. Ils remplacent « Au fond » / « En référé » (plan-2e5c5f29, lot 1) ; les entrees
            // « Ordonnances... » du menu ouvrent l'ecran sur l'un d'eux (EntreeMenu.Groupe, Pont/MenuAccueil.cs).
            Groupes = ["Juge-commissaire", "Ordonnances présidentielles", "Contentieux", "Référés", "Injonctions de payer", "Instances de PC"],
            Sections =
            [
                // L'etape « Instance » de MJUD (OPE_INSTANCE, PROC_MJUD.Designer.cs:235-242), ses champs aux titres V2
                // (OPE_INSTANCE.Designer.cs:149-461). Lue et enregistree dans la base (plan « RIG v3 100 % fonctionnel », lot 2) :
                // ce qui se modifie et ses controles, Serveur/Socle/EcransGeneres/EcrivainInstanceJudiciaire.cs.
                Marche("Instance", "Code affaire, nature et acte de saisine ne se modifient pas (zones grisées en modification) ; la saisine du tribunal et la date de l'acte ne dépassent pas l'enrôlement.", false,
                    Champ.Texte("Numéro de rôle"), Champ.Texte("Nom courant"), Champ.Texte("Code affaire"), Champ.Texte("Nature affaire"),
                    // Exiges : Date de l'acte et Saisine tribunal (MetierObligatoire, OPE_INSTANCE.Designer.cs:168, :180), en rouge avant l'envoi
                    // quand la fiche les laisse modifier (lot 16 du plan-0b5d53ce).
                    Champ.Texte("Acte de saisine"), Champ.Date("Date de l'acte").Requis(), Champ.Date("Saisine tribunal").Requis(), Champ.Date("Enrôlement"),
                    Champ.Texte("Délivrance de l'acte de saisine"), Champ.Case("IP Européenne"), Champ.Zone("Note sur l'affaire"),
                    // Remplie quand la fiche s'ouvre depuis PROC_MPC : la demande sera celle de la procedure (lot 38 du plan-9ec7f16d).
                    Champ.Texte("Ouverte depuis la procédure")),
                // L'etape « Tribunal digital » de MJUD (ETP_TRIBUNAL_DIGITAL, mode MJUD_TRIDIG, PROC_MJUD.cs:55-60, :92-102 ; titres
                // d'OPE_TRIBUNAL_DIGITAL.Designer.cs:107-273) : lue et ecrite par Serveur/Socle/EcransGeneres/EtapesMjudV2.cs, partie 3 (lot 60 du
                // plan-0b5d53ce, 15/12/2026). fix-ok: ajout, pas un correctif a l'aveugle -- cause : le Tribunal digital etait NON REPRIS (lot 42).
                Marche("Tribunal digital", "Une opposition à injonction de payer reçue du tribunal digital (« à traiter » dans le tableau) : son numéro de demande, puis Accepter (par défaut) ou Refuser. Refuser exige le motif du rejet et le numéro de dossier (15 caractères au plus ; la référence, 30) et n'enregistre rien d'autre ; le type de rejet est REFUS_GREFFE, le seul de RIG v2, posé d'office. Accepter fait survenir l'opposition attendue de l'IP à la date d'arrivée et enregistre les autres étapes sur la demande du tribunal. La réponse est posée pour le flux Tribunal digital de RIG v2, qui l'envoie ; ses retours s'affichent ici.", false,
                    Champ.Tableau("Formalités du tribunal digital"), "Demande Tribunal digital", Champ.Liste("Réponse", "Accepter", "Refuser"),
                    Champ.Zone("Motif du rejet"), "Numéro Dossier", "Référence Dossier"),
                // Les six sous-listes de l'instance (lot 42 du plan-0b5d53ce, 09/12/2026) : saisissables, une a la fois (n° vide = ajouter, son n° =
                // modifier, case cochee = supprimer), ecrites par Serveur/Socle/EcransGeneres/EtapesInstanceV2.cs (titres et obligatoires des
                // etapes RIG v2 : OPE_PARTIE, OPE_APP_AFFAIRE_AUDIENCE, OPE_PREP_DECISION, OPE_CHEF_DEMANDE, OPE_CALENDRIER, OPE_EVENEMENT).
                Marche("Parties", "Une partie à la fois : choisissez sa liste, n° vide pour l'ajouter, son n° pour la modifier ou la supprimer. Civilité, désignation, représentation et qualifiant sont obligatoires ; le dernier demandeur ou défendeur ne se supprime pas. Le nom courant suit les premières parties. Une partie répertoriée remplit ses zones ; l'avocat se choisit par son abrégé, son nom exact ou « n° » et sa fiche, quand la représentation en prend un ; l'adresse se saisit voie, code postal et ville ensemble.", false,
                    Champ.Tableau("Demandeurs"), Champ.Tableau("Défendeurs"), Champ.Tableau("Intervenants"),
                    Champ.Liste("Partie", "Demandeur", "Défendeur", "Intervenant"), "N° de la partie", "Partie répertoriée", "Qualifiant partie", "Civilité",
                    "Désignation", "N° de Siren", "Représentation", Champ.Date("Date acte"), "Délivrance acte de saisine", "Références", "Courriel",
                    "Téléphone/SMS", "Adresse", "Code postal", "Ville", Champ.Date("Date de naissance"), "Lieu de naissance", "Département de naissance",
                    "Arrondissement de naissance", "Pays de naissance", Champ.Liste("Aide juridictionnelle", "Aucune", "Totale", "Partielle"), "Numéro AJ",
                    Champ.Zone("Assistants sans pouvoir représenter"), "Avocat postulant", "Avocat plaidant", "Références de l'avocat", "Greffe d'immatriculation",
                    Champ.Case("Copie décision"), "Répertorier sous l'abrégé", Champ.Case("Répertorier avec son avocat"), Champ.Case("Supprimer la partie")),
                Marche("Appels d'affaire", "Dernier appel passé, prochain appel et liste complète. Un prochain appel se prend à une audience existante : date, chambre, type de classement (l'heure si la chambre a plusieurs audiences ce jour-là). Un appel futur sans résultat se supprime par son n°.", false,
                    Champ.Date("Dernier appel"), Champ.Date("Prochain appel"), Champ.Tableau("Liste des appels"), "N° de l'appel", Champ.Date("Date d'audience"),
                    "Chambre", "Heure", "Type de classement", "Heure d'appel", Champ.Zone("Commentaire pour l'audience"), Champ.Case("Supprimer l'appel")),
                Marche("Décision judiciaire", "Une décision à la fois : son type (de la liste du code affaire), sa date prévue, son sens général. Une décision neuve reçoit les valeurs de son type, sa mesure liée et son édition ; si son type porte une pièce numérisée, « Pièce numérisée » prend le n° d'un document numérisé de la base (PDF), qui part à l'archivage différé et remplace l'édition ; « Code barre » n'édite que le code barre à coller sur l'ordonnance fournie (d'office pour un type sans ordonnance). Ressort vide : celui du type. Juge et greffier par leur abrégé ; une voie de recours s'ajoute à une décision existante par son n° (contrôles du type de recours, événement qu'il crée).", false,
                    Champ.Tableau("Décisions judiciaires"), Champ.Tableau("Voies de recours"), "N° de la décision", "Type de décision",
                    Champ.Date("Date prévue"), "Sens général", "Juge", "Greffier", "Ressort", Champ.Case("Relancer les éditions"),
                    Champ.Liste("Édition de la décision", "Ordonnance", "Code barre", "Aucune"), "Pièce numérisée", "Type de recours",
                    "Juridiction extérieure", "Qualifiant juridiction", "Code de l'acte du recours", Champ.Date("Date de l'acte du recours"),
                    "Auteur de l'acte", "Texte sur l'acte", Champ.Date("Réception du recours"), Champ.Date("Envoi du recours"),
                    Champ.Date("Décision du recours"), "Sens général du recours", Champ.Zone("Texte sur le recours"), Champ.Case("Supprimer la décision")),
                Marche("Chef de demande", "Un chef de demande à la fois : le code chef du code affaire ; le texte de la demande vide reprend le modèle du code, ses balises remplacées par les valeurs saisies.", false,
                    Champ.Tableau("Chefs de demande"), "N° du chef de demande", "Code chef", Champ.Montant("Somme"), Champ.Montant("Somme 1"), Champ.Date("Date 1"),
                    Champ.Date("Date 2"), "Type d'intérêts", "Taux d'intérêts", "Texte libre", Champ.Zone("Demande"), Champ.Case("Supprimer le chef de demande")),
                Marche("Calendrier de procédure", "Calendrier et point de départ créent ses étapes (chacune à son délai), l'appel de la première audience admise et l'événement de création du calendrier.", false,
                    Champ.Tableau("Étapes du calendrier"), "Calendrier", Champ.Date("Point de départ"), Champ.Case("Supprimer le calendrier")),
                // Les etapes ETP_REPONSE_DEFENDEUR et ETP_NOTE_INSTANCE de MJUD (PROC_MJUD.Designer.cs:81-88, :128-134) : saisissables, ecrites
                // par EcrivainInstanceJudiciaire.cs (lot 16 du plan-0b5d53ce, 04/12/2026) ; champs de LecteurInstanceJudiciaire.ChampsReponse,
                // ChampsNote. fix-ok: ajout, pas un correctif a l'aveugle -- cause mesuree : objection du juge (etapes de MJUD absentes) ; banc
                // Apres\PROC_MJUD.gestes blocs 4 a 14 rouges avant (« ne se modifie pas sur l'instance »).
                Marche("Réponse du défendeur", "Une réponse à la fois : n° vide pour en ajouter une, son n° pour la modifier ou la supprimer. Le code choisi donne ses arguments, que vous pouvez remplacer ; les arguments sont obligatoires.", false,
                    Champ.Tableau("Réponses"), "N° de la réponse", "Code réponse", Champ.Zone("Arguments"), Champ.Case("Supprimer la réponse")),
                Marche("Événements", "Un événement (les autres du même jour, une ligne chacun dans « Autres événements survenus » : « 2CONCECDEB 25/12/2026 ; DIR » ; ceux de sa procédure dans « Événements de la procédure », de même, quand la fiche est ouverte depuis elle, avec leur mention d'office et leur publicité si leur texte calculé ne suffit pas) : code et date pour un événement survenu (son futur lié et ses éditions suivent) ; « Pour le », « Au plus tôt le » ou « Au plus tard le » pour un futur ; le n° d'un futur et une date pour le dire survenu ; le n° et la case pour supprimer. Un code « avec dépôt » crée le dépôt et son certificat, au document interne ou aux destinataires choisis (un par ligne : « MDJ », « PART_POD », « CODE/valeur » ; « Aucun » : pas de certificat). « Destinataires des éditions » choisit qui reçoit les courriers de l'événement (vide : ceux du réglage ; « Aucun » : personne ; « DIR sans imprimé » ou « DIR imprimé seul » pour un recommandé ; « Code barre » : le seul code barre de la pièce). « Pièce numérisée » joint le n° d'un document numérisé, envoyé aux destinataires choisis.", false,
                    Champ.Tableau("Événements survenus"), Champ.Tableau("Événements futurs"), "N° de l'événement", "Code évènement de procédure", Champ.Date("Date"),
                    Champ.Date("Pour le"), Champ.Date("Au plus tôt le"), Champ.Date("Au plus tard le"), "Auteur", Champ.Zone("Texte"),
                    Champ.Zone("Destinataires des éditions"), Champ.Texte("Catégorie de dépôt"), Champ.Case("Sans certificat de dépôt"), Champ.Zone("Destinataires du certificat"), Champ.Texte("Pièce numérisée"), Champ.Zone("Destinataires de la pièce"),
                    Champ.Zone("Autres événements survenus"), Champ.Zone("Événements de la procédure"),
                    Champ.Zone("Texte de la mention d'office"), Champ.Texte("Journal d'annonces légales"), Champ.Zone("Texte de la publicité JAL"), Champ.Case("Supprimer l'événement")),
                // L'etape Facturation de MJUD (PROC_MJUD.cs:265, mode « Facturer » impose quand MJUD est lance avec Facturer=1 depuis une
                // surveillance ou un DCA, :66-85) : saisissable, ecrite par EcrivainInstanceJudiciaire.cs (lot 16 du plan-0b5d53ce) ; les
                // champs de LecteurInstanceJudiciaire.ChampsFacturation.
                Marche("Facturation", "Rien n'est facturé si l'étape reste vide (RIG v2 ne l'ouvre que depuis une surveillance ou un dépôt de comptes « à facturer »). Pour facturer, saisissez les articles, un par ligne (« code » ou « code x quantité »), tarifés à la saisine de l'instance. Client à facturer : son abrégé ; vide, une partie de l'instance (son avocat d'abord). Encaissement : mode, montant (vide : le total), titre, banque, payeur. La facture porte le n° de rôle en références. « Tarifer » note les articles sans facture : la facture finale de l'affaire les reprendra. Sous un titre, « = code x quantité » corrige sa composition (« = 902 x 4 » ; 0 retire) ; « code · débours : 45,20 » pose le montant libre d'un débours.", false,
                    "Client à facturer", "Client d'expédition", Champ.Zone("Articles"), "Mode de paiement", Champ.Montant("Montant encaissé"),
                    "N° de titre", "Banque", "Payeur", Champ.Liste("Mode de facturation", "Facturer", "Tarifer", "Rien à facturer"), Champ.Liste("Impression de la facture", "Imprimer", "Ne pas imprimer")),
                // Le coffre-fort de l'instance (ETP_COFFRE_FORT, PROC_MJUD.cs:267-274) : la grille en lecture d'OPE_COFFRE_FORT, lue par
                // EtapesInstanceV2.CoffreFortAsync (lot 42 du plan-0b5d53ce) ; RIG v2 n'y ecrit rien.
                Marche("Coffre-fort", "Les dépôts de l'instance au coffre-fort électronique, en lecture comme dans RIG v2 (la preuve de dépôt se télécharge par le service Infogreffe).", false,
                    Champ.Tableau("Dépôts au coffre-fort")),
                // Le courrier divers et la reclamation de MJUD (lot 42 du plan-0b5d53ce, 10/12/2026 ; RIG v2 : ETP_COURRIER_RECLAMATION et ETP_RECLAM_REFUS,
                // PROC_MJUD.Designer.cs:28, :30) : ecrits par Serveur/Socle/EcransGeneres/EtapesMjudV2.cs.
                Marche("Courrier", "Un courrier à la fois : son code dans le tableau des courriers proposés (ceux de l'instance, de sa PC ou de sa prévention), puis son " +
                    "destinataire — « DI » (document interne, d'office pour un courrier sans destinataire), un destinataire de la liste de l'instance (« PART_POD », " +
                    "« PART_D », « CODE/valeur ») ou « AUTRE » (sa désignation et son adresse, une ligne par ligne d'adresse ; son courriel s'il doit aussi le recevoir " +
                    "par courriel). D'autres courriers : une ligne chacun, « CODE » ou « CODE ; destinataire ». Ils partent dans la liste des éditions de la demande. " +
                    "« Pièces à envoyer » joint des pièces déjà numérisées de l'affaire : une ligne par pièce, son n° puis ses destinataires (« 253177 ; MDJ ; INST_PROC »).", false,
                    Champ.Tableau("Courriers proposés"), Champ.Texte("Courrier judiciaire"), Champ.Texte("Destinataire du courrier"),
                    Champ.Texte("Désignation du destinataire"), Champ.Zone("Adresse du destinataire"), Champ.Texte("Courriel du destinataire"), Champ.Zone("Autres courriers"),
                    Champ.Tableau("Pièces numérisées de l'affaire"), Champ.Zone("Pièces à envoyer")),
                Marche("Réclamation ou refus", "« Réclamer » avec un motif : la demande passe en réclamation et la lettre part au postulant du demandeur (en recommandé si " +
                    "la case est cochée) ; rien d'autre n'est enregistré. « Refuser » n'existe pas sur une instance existante. La demande en réclamation verrouille " +
                    "l'instance comme dans RIG v2 ; elle se reprend ici seulement : la date de réception de la réponse la valide.", false,
                    Champ.Texte("Demande en réclamation"), Champ.Liste("Décision", "Réclamer"), "Code du motif", Champ.Zone("Motif"), Champ.Montant("Montant manquant"),
                    Champ.Date("Date de réception"), Champ.Case("Envoi en recommandé")),
                Marche("Note sur l'instance", "Une note à la fois : n° vide pour en ajouter une, son n° pour la modifier ou la supprimer. Origine : 100 caractères au plus.", false,
                    Champ.Tableau("Notes"), "N° de la note", Champ.Date("Date de la note"), "Origine de la note", Champ.Zone("Texte de la note"),
                    Champ.Case("Supprimer la note")),
            ],
            Lignes =
            [
                Ligne("Alpha Services SARL c/ Bêta Industrie SAS", "Rôle 2026J00201 · modification de la partie", "Contentieux", "AFaire"),
                Ligne("Gamma Conseil SARL c/ Delta Transports SAS", "Rôle 2026J00202 · appels à compléter", "Contentieux", "EnCours", 0),
                Ligne("Epsilon Habitat SARL c/ Zêta Commerce SAS", "Rôle 2026R00203 · référé en cours", "Référés", "EnCours"),
                Ligne("Êta Boulangerie SARL c/ Thêta Import SAS", "Rôle 2026R00204 · référé enregistré", "Référés", "Validee", 1, 2),
                Ligne("Iota Études SARL", "Rôle 2026JC00205 · ordonnance du juge-commissaire rendue", "Juge-commissaire", "Validee", 1, 3, 5),
                Ligne("Lambda Pêche SARL c/ Mu Logistique SAS", "Rôle 2026J00206 · verrouillée par un autre utilisateur", "Contentieux", "EnAttente"),
                Ligne("Nu Paiement SAS", "Rôle 2026OP00207 · ordonnance présidentielle", "Ordonnances présidentielles", "AFaire"),
                Ligne("Omicron Bâtiment SARL c/ Pi Services SAS", "Rôle 2026I00208 · événements futurs", "Injonctions de payer", "EnCours", 2),
                Ligne("Rhô Transports SAS", "Rôle 2026PC00209 · instance de la procédure collective", "Instances de PC", "AFaire"),
            ],
        },

        new DescripteurEcran
        {
            Code = "PROC_MPC", Titre = "Procédure collective", Sujet = "procédures collectives et préventions",
            Forme = FormeEcran.Fiche,
            Recherche = "Rechercher une PC, un débiteur, un numéro de prévention…",
            Criteres = ["Numéro de PC ou de prévention", "Instance liée", "Débiteur"],
            // Valider : fiche l.127, « Le bouton VALIDER est surchargé » (DoValider, l.130-136).
            Valider = "Valider",
            Rang = 2,
            Etats = [.. EtatsEcran.Trois("À modifier", "En cours", "Modifiée"),
                     new EtatEcran("EnAttente", "Verrouillée", "en-attente"),
                     new EtatEcran("Rejetee", "Notification refusée", "rejetee")],
            Groupes = ["Procédure collective (PC)", "Prévention (PRV)"],
            Sections =
            [
                Marche("Entité judiciaire", "Recherche de la PC, ou de l'instance qui y est liée. Verrouillée par un autre utilisateur, l'entité reste en lecture seule.", true,
                    "Numéro de PC", "Instance liée"),
                // La date d'ouverture (ultDateOuverture : OPE_PROCEDURE_COLLECTIVE.cs:196, OPE_PREVENTION.cs:86) et celle de
                // cessation des paiements (ultDateCessationPaiement, OPE_PROCEDURE_COLLECTIVE.cs:202) ont leur champ ; lues et
                // enregistrees sans facture (lot 3) ; la date d'ouverture d'une PC recalcule son forfait (lot 30) : LecteurProceduresCollectives.cs, EcrivainProceduresCollectives.cs.
                // Les autres champs de l'étape PC (lot 30 du 08/12/2026, ChampsPcV2.cs ; OPE_PROCEDURE_COLLECTIVE.cs) : trois dates qui, comme l'ouverture,
                // recalculent forfait, état, type et juges, puis les listes de référence saisies par leur code (régime, catégorie, TAE...).
                Marche("Procédure", "Données de la PC, ou de la prévention selon le mode d'entrée. Les dates clés se renseignent ici. Une valeur de liste " +
                    "(régime, catégorie juridique, RM dépendant, juridiction extérieure, modalité, type de patrimoine, catégorie TAE) se saisit par son code ; " +
                    "une case par « oui ».", true,
                    Champ.Tableau("Dates clés"), Champ.Date("Date d'ouverture"), Champ.Date("Date de cessation des paiements"),
                    Champ.Liste("Mode (PC ou prévention)", "PC", "Prévention"), Champ.Case("PC facturée au forfait"),
                    Champ.Date("Date de sauvegarde"), Champ.Date("Date de rétablissement professionnel"), Champ.Date("Date de traitement de sortie de crise"),
                    Champ.Zone("Nom de l'affaire"), "Régime PC ouverture", "Régime PC courant", "Catégorie juridique",
                    Champ.Case("Inscrit au RM"), "Département immat. RM", "N° au registre des métiers", "RM dépendant",
                    Champ.Case("Extérieure"), "Juridiction extérieure", Champ.Case("TCS"),
                    Champ.Case("Procédure d'insolvabilité"), "Modalité d'insolvabilité", "Type de patrimoine EI",
                    Champ.Case("TAE"), "Catégorie TAE", Champ.Zone("Observations TAE")),
                // La suite de la PC et l'historique d'état (lot 30 du 08/12/2026, SuitePcV2.cs ; RIG v2 : OPE_HISTO_PC, OPE_ETAT_HISTO_PC) : les codes et dates
                // de solution et de clôture (et ceux « origine »), qui recalculent forfait, état, type et juges ; un état ajouté ou supprimé à la main.
                Marche("Suite de la PC", "Solution et clôture de la PC ou de la prévention, et leur « origine » (la suite précédente). Un code se saisit par sa " +
                    "valeur (CODE_SOLUTION, CODE_CLOTURE). La solution d'une PC ne se saisit que sur une PC ouverte.", false,
                    "Code de la solution", Champ.Date("Date de la solution"), "Code de la clôture", Champ.Date("Date de la clôture"),
                    "Code de la solution origine", Champ.Date("Date de la solution origine"), "Code de la clôture origine", Champ.Date("Date de la clôture origine")),
                Marche("Historique d'état", "Historique des états de la PC (PC seulement). Pour ajouter un état : son code et sa date (les deux sont obligatoires). " +
                    "Pour en supprimer un : son n° dans le tableau. À chaque enregistrement, les états que les dates et la suite de la PC impliquent s'y ajoutent, comme RIG v2.", false,
                    Champ.Tableau("Historique des états"), "État à ajouter", Champ.Date("Date de l'état"), "N° de l'état à supprimer"),
                // Les organes (lot 30 du plan-0b5d53ce, 07/12/2026) : la grille de RIG v2 (DepotsPcV2.OrganesAsync) : un ajout ou une fin de mission par ligne
                // (OrganesEtapePcV2.cs). La date de la mission vaut début (ajout) et fin (fin de mission).
                Marche("Organes", "Juges, mandataires et administrateur de la PC ou de la prévention. Un ajout : « FONCTION ABREGE » (« ADJ ABREGE ASS » pour une mission). " +
                    "Une fin de mission : « FONCTION ABREGE » pour un organe en mission. La date de la mission vaut début (ajout) et fin (fin de mission). " +
                    "Pour modifier un organe : son n° dans le tableau, puis son nouvel abrégé, sa mission, ses dates (début ; fin pour une mission terminée) ou sa " +
                    "réouverture. « Supprimer l'organe » le retire.", false,
                    Champ.Tableau("Organes de la procédure"), Champ.Zone("Ajouter un organe"), Champ.Zone("Terminer la mission"), Champ.Date("Date de la mission"),
                    "N° de l'organe à modifier ou supprimer", "Nouvel abrégé de l'organe", "Nouvelle mission de l'administrateur",
                    Champ.Date("Nouvelle date de début de l'organe"), Champ.Date("Nouvelle date de fin de l'organe"),
                    Champ.Case("Réouvrir la mission de l'organe"), Champ.Case("Effacer la date de début de l'organe"), Champ.Case("Supprimer l'organe")),
                Marche("Intervenant de la PC", "Intervenants de la procédure (PC seulement) : un intervenant du répertoire, par son abrégé, avec sa fonction. " +
                    "Pour modifier : cochez sa ligne dans le tableau, puis sa nouvelle fonction ; « Supprimer l'intervenant » le retire. Son identité et ses dates viennent du répertoire.", false,
                    Champ.Tableau("Intervenants de la procédure"), Champ.Zone("Ajouter un intervenant"), Champ.Zone("Fonction de l'intervenant"),
                    "N° de l'intervenant à modifier ou supprimer", "Nouvelle fonction de l'intervenant", Champ.Case("Supprimer l'intervenant")),
                // Les instances liées (lot 48 du 10/12/2026) : la ligne cochée ouvre la fiche « Instance judiciaire » (PROC_MJUD) de l'instance, où se modifient
                // ses parties, appels, décision, chef de demande et réponse du défendeur, comme RIG v2 les montre dans MPC ouvert sur une instance.
                Marche("Instances liées", "Les instances de la PC ou de la prévention. Cochez-en une et validez : sa fiche « Instance judiciaire » s'ouvre, où se " +
                    "modifient ses parties, appels d'affaire, décision judiciaire, chef de demande, réponse du défendeur, évènements, note et coffre-fort ; la modification " +
                    "s'enregistre au nom de la procédure. Cochée avec d'autres saisies, elle devient l'instance de travail de cette modification.", false,
                    Champ.Tableau("Instances de la procédure"), Champ.Texte("Instance à ouvrir")),
                // Les evenements de la PC ou de la prevention (lot 30 du plan-0b5d53ce, 07/12/2026) : un evenement SURVENU (code, date) s'ajoute avec
                // son annonce BODACC quand son code en porte une (OPE_EVENEMENT.cs:579-589), et des evenements A VENIR s'ajoutent une ligne par
                // evenement (« code jj/mm/aaaa »). Ecrits par EcrivainProceduresCollectives.cs (ProcedureLue : PC, pas instance).
                Marche("Événements", "Événements de la PC ou de la prévention (ceux d'une instance liée se modifient dans sa fiche « Instance judiciaire », " +
                    "que la section « Instances liées » ouvre). Pour ajouter un évènement survenu, saisissez son code et sa date " +
                    "(un code « avec BODACC » ajoute son annonce ; un code « avec dépôt PC » ajoute son dépôt et son certificat : la catégorie si le code n'en impose pas, " +
                    "le déposant de la pièce numérisée s'il y en a une, ou les destinataires choisis, un par ligne, ou « Aucun » ; un code « avec annonce légale » pose sa publicité au journal, sans l'envoyer). " +
                    "Auteur et texte : vides, le texte du code ; « Texte de la mention d'office » : vide, le texte calculé (un code à mention pose sa mention au RCS et son envoi Banque de France en attente). « Destinataires des éditions » choisit qui reçoit ses courriers (vide : ceux du réglage ; « Aucun » : personne ; « DIR sans imprimé » ou « DIR imprimé seul » pour un recommandé ; « Code barre » : le seul code barre de la pièce). « Pièce numérisée » joint le n° d'un document numérisé, envoyé à ses destinataires. « Autres évènements survenus » : ceux du même enregistrement, une ligne chacun, « EXTGRF 25/12/2026 DIV ; DI » (la catégorie du dépôt suit la date si le code n'en impose pas ; « certificat MDJ » ou « certificat aucun » choisit qui reçoit le certificat). Les évènements à venir : une ligne par évènement, « code jj/mm/aaaa ». Pour un évènement " +
                    "déjà saisi : cochez sa ligne dans le tableau, puis sa nouvelle date (cochez « Recalculer les évènements à venir liés » pour un survenu), ou " +
                    "« Supprimer l'évènement » (avec « Supprimer aussi les évènements liés » pour ceux qu'il a créés ; une annonce déjà envoyée reçoit son annonce de suppression, SUPBOD ou SUPJAL) ; la date de son dépôt : « Nouvelle date du dépôt » ; sa catégorie, quand son code ne l'impose pas : « Nouvelle catégorie du dépôt ». " +
                    "Un évènement à venir passe survenu par « Survenu le », ou expiré par « Délai expiré » ; « Rééditer les éditions de l'évènement » relance les éditions d'un survenu (et son certificat de dépôt).", false,
                    Champ.Tableau("Événements de la procédure"),
                    Champ.Texte("Code de l'évènement survenu"), Champ.Date("Date de l'évènement survenu"), Champ.Texte("Auteur de l'évènement survenu"),
                    Champ.Zone("Texte de l'évènement survenu"), Champ.Zone("Texte de la mention d'office"), Champ.Zone("Destinataires des éditions"), Champ.Zone("Autres évènements survenus"), Champ.Zone("Évènements à venir"),
                    Champ.Texte("Catégorie de dépôt"), Champ.Case("Sans certificat de dépôt"), Champ.Texte("Déposant de la pièce numérisée"), Champ.Zone("Destinataires du certificat"),
                    Champ.Texte("Pièce numérisée"), Champ.Zone("Destinataires de la pièce"), Champ.Texte("Journal d'annonces légales"), Champ.Zone("Texte de la publicité JAL"),
                    "N° de l'évènement à modifier ou supprimer", Champ.Date("Nouvelle date de l'évènement"), Champ.Case("Recalculer les évènements à venir liés"),
                    Champ.Case("Supprimer l'évènement"), Champ.Case("Supprimer aussi les évènements liés"), Champ.Date("Nouvelle date du dépôt"),
                    Champ.Texte("Nouvelle catégorie du dépôt"), Champ.Date("Survenu le"), Champ.Case("Délai expiré"),
                    Champ.Case("Rééditer les éditions de l'évènement")),
                // Le casier judiciaire de l'évènement survenu (lot 30b du 09/12/2026, CasierEvenementPcV2.cs ; RIG v2 : OPE_CASIER_JUDICIAIRE).
                Marche("Casier judiciaire", "Le casier judiciaire d'un évènement survenu dont le code le crée (PC non extérieure ou prévention). La V3 reprend le casier " +
                    "que RIG v2 propose (le dernier casier RCS de l'entreprise, sinon l'identité de l'inscrit ou du non-inscrit) ; un champ saisi le remplace. " +
                    "Sexe, patronyme et prénoms sont obligatoires ; pour un code envoyé au FNIG (4ECJNS, 5IG…, 5FP…), la date et le pays de naissance aussi.", false,
                    Champ.Texte("Sexe (M ou F)"), Champ.Texte("Patronyme"), Champ.Texte("Nom d'usage"), Champ.Texte("Prénoms de l'état civil"),
                    Champ.Date("Date de naissance"), Champ.Texte("Lieu de naissance"), Champ.Texte("Arrondissement de naissance"),
                    Champ.Texte("Département de naissance"), Champ.Texte("Pays de naissance"), Champ.Texte("Nationalité"), Champ.Texte("Nom du père"),
                    Champ.Texte("Prénoms du père"), Champ.Texte("Nom de la mère"), Champ.Texte("Prénoms de la mère")),
                // Les notes de la PC ou de la prevention (lot 30 du plan-0b5d53ce, 07/12/2026) : une note à la fois, comme celle de l'instance (lot 16) :
                // n° vide pour en ajouter une à la suite, son n° pour la modifier ou la supprimer (OPE_NOTE.cs:108-130, les suivantes se renumerotent).
                Marche("Notes", "Une note à la fois : n° vide pour en ajouter une à la suite des autres, son n° pour la modifier ou la supprimer. Date vide : sans date. " +
                    "Origine et texte facultatifs ; une note vide ne s'enregistre pas (pour l'effacer, cochez « Supprimer la note »).", false,
                    Champ.Tableau("Notes existantes"), "N° de la note", Champ.Date("Date de la note"), Champ.Texte("Origine de la note"), Champ.Zone("Texte de la note"),
                    Champ.Case("Supprimer la note")),
                // Le courrier judiciaire de la PC ou de la prévention (lot 30 du 09/12/2026 ; RIG v2 : ETP_COURRIER_RECLAMATION, « Courrier Divers (Dont
                // Réclamation) ») : un modèle de COURRIER_JUDICIAIRE et son destinataire, édité sur la demande de la modification (CourrierJudiciairePcV2.cs).
                Marche("Courrier", "Un courrier à la fois : son code dans le tableau des courriers proposés, puis son destinataire — « DI » (document interne, " +
                    "d'office pour un courrier sans destinataire), un destinataire de la liste de la procédure (« LIQ », « DIR », « CODE/valeur ») ou « AUTRE » " +
                    "(sa désignation et son adresse, une ligne par ligne d'adresse ; son courriel s'il doit aussi le recevoir par courriel). " +
                    "D'autres courriers : une ligne chacun, « CODE » ou « CODE ; destinataire ». Ils partent dans la liste des éditions. " +
                    "« Pièces à envoyer » joint des pièces déjà numérisées de l'affaire : une ligne par pièce, son n° puis ses destinataires (« 253177 ; MDJ ; INST_PROC »).", false,
                    Champ.Tableau("Courriers proposés"), Champ.Texte("Courrier judiciaire"), Champ.Texte("Destinataire du courrier"),
                    Champ.Texte("Désignation du destinataire"), Champ.Zone("Adresse du destinataire"), Champ.Texte("Courriel du destinataire"), Champ.Zone("Autres courriers"),
                    Champ.Tableau("Pièces numérisées de l'affaire"), Champ.Zone("Pièces à envoyer")),
                // Les établissements de la PC ou de la prévention (lot 30 du 08/12/2026 ; lot 48 du 10/12/2026 : tout l'étape ETP_ETABLISSEMENT_PC, l'ajout,
                // l'adresse de l'annuaire recopiée à la PC, l'effacement d'une valeur ; EtablissementsPcV2.cs). La ligne cochée désigne l'établissement à modifier.
                Marche("Établissements de la PC", "Établissements de la procédure. Pour en modifier un, cochez sa ligne dans le tableau, puis saisissez ce qui change ; " +
                    "une saisie vide ne change rien, « Valeur à effacer » vide une valeur. Pour en ajouter un, cochez « Ajouter un établissement » : son type d'adresse " +
                    "est obligatoire. Une liste (type d'adresse, code NAF, origine des fonds, mode d'exploitation, code greffe) se saisit par son code. L'adresse s'écrit " +
                    "« voie, code postal commune » : une adresse identique de l'annuaire est reprise, sinon elle y est ajoutée ; celle du premier établissement devient " +
                    "l'adresse de la procédure.", false,
                    Champ.Tableau("Établissements de la procédure"), Champ.Texte("N° de l'établissement à modifier"), Champ.Case("Ajouter un établissement"),
                    Champ.Texte("Nouveau type d'adresse"), Champ.Zone("Nouvelle adresse"), Champ.Liste("Commercial", "oui", "non"), Champ.Date("Nouvelle date de début"),
                    Champ.Date("Nouvelle date de fin"), Champ.Texte("Nouveau nombre de salariés"), Champ.Texte("Nouveau NIC"), Champ.Texte("Nouvelle enseigne"),
                    Champ.Texte("Nouveau sigle"), Champ.Texte("Nouveau nom commercial"), Champ.Zone("Nouvelle activité"), Champ.Texte("Nouveau code NAF"),
                    Champ.Texte("Nouvelle origine des fonds"), Champ.Zone("Nouveau texte de l'origine des fonds"), Champ.Texte("Nouveau mode d'exploitation"),
                    Champ.Zone("Nouveau texte du mode d'exploitation"), Champ.Texte("Nouveau code greffe HR"), Champ.Texte("Nouveau n° de gestion HR"),
                    Champ.Liste("Valeur à effacer", "Adresse", "Commercial", "Date de début", "Date de fin", "Nombre de salariés", "NIC", "Enseigne", "Sigle",
                        "Nom commercial", "Activité", "Code NAF", "Origine des fonds", "Texte de l'origine des fonds", "Mode d'exploitation",
                        "Texte du mode d'exploitation", "Code greffe HR", "N° de gestion HR")),
                // Les dirigeants de la PC ou de la prévention (lot 48 du 10/12/2026 ; DirigeantsPcV2.cs, RIG v2 : ETP_DIRIGEANTS_PC). La ligne cochée désigne le dirigeant.
                Marche("Dirigeants", "Dirigeants de la PC ou de la prévention. Pour en modifier un, cochez sa ligne et réécrivez sa « Saisie actuelle » corrigée dans " +
                    "« Nouvelle saisie du dirigeant » ; « Supprimer le dirigeant » le retire. Pour en ajouter : un par ligne, « FONCTION ; CIVILITÉ ; NOM ; PRÉNOMS » " +
                    "(une personne morale : « FONCTION ; PM ; DÉNOMINATION ; SIGLE »), puis « clé=valeur » : naissance, lieu, département, arrondissement, pays, " +
                    "nationalité, usage, adresse (« voie, code postal commune »), téléphone, courriel, précision, représentant.", false,
                    Champ.Tableau("Dirigeants de la procédure"), Champ.Texte("Code du dirigeant à modifier"), Champ.Zone("Nouvelle saisie du dirigeant"),
                    Champ.Case("Supprimer le dirigeant"), Champ.Zone("Dirigeants à ajouter")),
                // Les éléments d'actif de la PC (lot 30 du plan-0b5d53ce, 07/12/2026) : une ligne à la fois, par son n° (ElementsActifsPcV2.cs ;
                // RIG v2 : ETP_ELEMENTS_ACTIFS). Sans n°, une date ajoute un élément ; son n° modifie sa date ou le supprime (les suivants se renumérotent).
                Marche("Éléments actifs", "Éléments d'actif de la PC (mode PC seulement). Pour en ajouter un, saisissez sa date limite de l'offre sans n°. " +
                    "Son n° pour modifier sa date, ou « Supprimer l'élément actif » pour le retirer.", false,
                    Champ.Tableau("Éléments actifs"), "N° de l'élément actif", Champ.Date("Date limite de l'offre"), Champ.Case("Supprimer l'élément actif")),
                // Les informations de diffusion de la PC (lot 30 du 07/12/2026 ; DiffusionPcV2.cs) : non diffusable, informations complémentaires (Minitel) et
                // nom du débiteur principal, écrites par la modification (mode PC seulement).
                Marche("Diffusion et débiteur", "Informations de diffusion de la PC (mode PC seulement) : non diffusable, informations complémentaires " +
                    "(diffusion Minitel), nom du débiteur principal.", false,
                    Champ.Case("Non diffusable"), Champ.Zone("Informations complémentaires"), Champ.Zone("Nom débiteur principal")),
                // Les chiffres économiques de la PC ou de la prévention (lot 30 du plan-0b5d53ce, 07/12/2026) : ETP_CHIFFRES_PC, libellés et types de
                // OPE_CHIFFRES_PC.Designer.cs:114-298 ; écrits dans v2.CHIFFRES_PC par EcrivainProceduresCollectives.cs (une ligne, créée à la première saisie).
                // La liste « Autre chiffre » (lot 48 du 10/12/2026, AutresChiffresPcV2.cs ; OPE_AUTRE_CHIFFRE) : la ligne cochée désigne l'autre chiffre à modifier.
                Marche("Chiffres économiques", "Les chiffres de la PC ou de la prévention. Un montant s'écrit « 1250 » ou « 1250,5 » ; un nombre entier s'écrit « 12 ». " +
                    "Autres chiffres : sans ligne cochée, un code chiffre et ses valeurs en ajoutent un ; une ligne cochée le modifie, ou le supprime. Le nombre et le " +
                    "montant s'excluent ; une taxe ou un acompte exige sa date, son montant, la fonction et l'abrégé de l'organe.", false,
                    Champ.Nombre("Salariés à l'ouverture"), Champ.Nombre("Salariés repris (plan ou liquidation)"), Champ.Montant("CA en K€"),
                    Champ.Nombre("Age de l'entreprise"), Champ.Nombre("Nombre de créances"),
                    Champ.Montant("Total actif déclaré"), Champ.Montant("Total actif vérifié"),
                    Champ.Montant("Total passif déclaré"), Champ.Montant("Total passif vérifié"),
                    Champ.Montant("Passif superprivil. déclaré"), Champ.Montant("Passif superprivil. vérifié"),
                    Champ.Montant("Passif privilégié déclaré"), Champ.Montant("Passif privilégié vérifié"),
                    Champ.Montant("Passif chirographaire déclaré"), Champ.Montant("Passif chirographaire vérifié"),
                    Champ.Case("Poursuite de l'activité"), Champ.Case("Comité d'entreprise"), Champ.Case("Comité des créanciers"),
                    Champ.Case("Délégué du personnel"), Champ.Case("Débiteur demande la LJ"), Champ.Texte("Devise"),
                    Champ.Tableau("Autres chiffres"), Champ.Texte("N° de l'autre chiffre"), Champ.Texte("Code de l'autre chiffre"),
                    Champ.Liste("Logique exercice", "oui", "non"), Champ.Date("Date de l'autre chiffre"), Champ.Texte("Durée en mois"),
                    Champ.Texte("Si chiffre non monétaire : Nombre"), Champ.Montant("Si chiffre monétaire : Montant"), Champ.Liste("Hors taxe", "oui", "non"),
                    Champ.Texte("Devise de l'autre chiffre"), Champ.Montant("Montant antérieur"), Champ.Texte("Fonction de l'organe"),
                    Champ.Texte("Abrégé de l'organe"), Champ.Case("Supprimer l'autre chiffre")),
                // La notification reçue d'un autre greffe (lot 48 du 10/12/2026 ; RIG v2 : ETP_NOTIF_JUD_INFO, PROC_MPC lancé de VNOTIF avec idDematNotif).
                Marche("Notification", "Notification reçue d'un autre greffe (PC seulement) : son n° (liste « Notifications », reçues), puis « Accepter » (la " +
                    "modification s'enregistre et la notification est traitée) ou « Refuser » (le motif du rejet est obligatoire ; rien de la PC ne s'enregistre, " +
                    "la demande est refusée). Sans mise en attente.", false,
                    Champ.Texte("N° de la notification reçue"), Champ.Liste("Notification", "Accepter", "Refuser"), Champ.Zone("Motif du rejet")),
                // La modification FACTUREE d'une PC hors forfait (RIG v2 : ETP_FACTU_GESTCOM, PROC_MPC.cs:382-386) : son client est le compte
                // de la PC, ses articles se saisissent ici (EcrivainProceduresCollectives.cs). Au forfait, ou au reglage « N », rien n'est facturé.
                Marche("Facturation", "Une PC hors forfait au réglage « F » ou « T » passe au compte de la PC : au réglage « F » elle est facturée, au réglage « T » " +
                    "elle est tarifée (ses articles restent sur le compte, sans facture). Saisissez ses articles, un par ligne. Au forfait, ou au réglage « N », rien n'est facturé ; " +
                    "sinon, sans article, cochez « Rien à facturer ». Sous un titre, « = code x quantité » corrige sa composition ; « code · débours : 45,20 » pose le montant libre d'un débours. " +
                    "Le tiers payeur de la facture se choisit par son abrégé ; vide, c'est celui de la PC.", false,
                    "Facturation de la modification", Champ.Case("Rien à facturer"), Champ.Liste("Mode de facturation", "Facturer", "Tarifer"), Champ.Liste("Impression de la facture", "Imprimer", "Ne pas imprimer"), "Client à facturer", "Client d'expédition", "Tiers-payeur de la facture",
                    Champ.Zone("Articles"), "Mode de paiement", Champ.Montant("Montant encaissé"), "Banque", "Payeur", Champ.Case("Éditer un reçu")),
            ],
            Lignes =
            [
                Ligne("Alpha Services SARL", "PC 2026P00301 · sauvegarde", "Procédure collective (PC)", "AFaire"),
                Ligne("Bêta Industrie SAS", "PC 2026P00302 · redressement judiciaire", "Procédure collective (PC)", "EnCours", 0),
                Ligne("Gamma Conseil SARL", "PC 2026P00303 · notification à accepter", "Procédure collective (PC)", "EnCours", 0, 1, 2),
                Ligne("Delta Transports SAS", "PC 2026P00304 · liquidation judiciaire", "Procédure collective (PC)", "Validee", 0, 1, 2, 5, 7),
                Ligne("Epsilon Habitat SARL", "Prévention 2026V00305 · saisie du 09/03/2026", "Prévention (PRV)", "AFaire"),
                Ligne("Zêta Commerce SAS", "Prévention 2026V00306 · verrouillée par un autre utilisateur", "Prévention (PRV)", "EnAttente"),
                Ligne("Êta Boulangerie SARL", "PC 2026P00307 · notification refusée le 12/03/2026", "Procédure collective (PC)", "Rejetee"),
                Ligne("Thêta Import SAS", "Prévention 2026V00308 · prévention en cours", "Prévention (PRV)", "EnCours", 0, 1),
            ],
        },

        new DescripteurEcran
        {
            Code = "PROC_MMA", Titre = "Mentions en marge", Sujet = "mentions en marge d'inscriptions",
            Forme = FormeEcran.Fiche,
            Recherche = "Rechercher une inscription, un débiteur, un créancier…",
            Criteres = ["Numéro d'inscription", "Débiteur", "Créancier"],
            // Valider : fiche l.4 (« Validée (acceptation) ») et l.195 (« on ne peut pas valider un MMA sans saisir une mention ») ; Réclamer, Refuser, Attendre : l.22-23 et l.189.
            Valider = "Valider",
            Rang = 2,
            // La fiche range « Reclamee » et « En Attente » parmi les issues ; l'ecran les met
            // toutes deux en « En attente » : figees, sans geste, comme le maintien en attente.
            Etats = [.. EtatsEcran.Trois("À traiter", "En cours", "Validée"),
                     new EtatEcran("EnAttente", "En attente", "en-attente"),
                     new EtatEcran("Rejetee", "Refusée", "rejetee")],
            Groupes = ["Inscriptions maritimes", "Autres inscriptions"],
            // « Nouvelle mention sur l'inscription » (lot 12 du plan-0b5d53ce, 04/12/2026) : ouvrir PROC_MMA sur l'inscription de la ligne, comme
            // depuis le menu de RIG v2 -- sa demande nait (PROC_MMA.cs:18, :55-58), a valider, reclamer, mettre en attente ou refuser ensuite.
            Gestes = ["Nouvelle mention sur l'inscription"],
            // Lot 6 du plan « RIG v3 complet » (28/11/2026) : la mention se saisit (LecteurMentionsEnMarge.cs, EcrivainMentionsEnMarge.cs) --
            // « Type de mention » et le texte sont obligatoires (OPE_MENTION_MARGINALE.Designer.cs:85, :97), la date vide prend la date de
            // travail des inscriptions (Inscription.cs:1838-1839) ; la derniere mention de l'inscription se lit a cote.
            // Requis (lot 1 du plan-0b5d53ce, 03/12/2026) : le type, le texte et la decision passent en rouge vides avant l'envoi, comme
            // l'ecrivain les refuse -- la mention est obligatoire des la phase de saisie (PROC_MMA.cs:34-40).
            // fix-ok: texte de « Facturation » aligne sur l'ecrivain (lot 39, 09/12/2026) -- l'article se calcule depuis RIG_PARAMETRE (commun.RIG_PARAMETRE,
            // REC-016) ; « Sans frais postaux » decoche « Ajout frais postaux » de RIG v2, cochee d'office (OPE_FACTU_GESTCOM.Designer.cs:165).
            Sections =
            [
                Marche("Mention en marge", "Obligatoire pour valider : le type et le texte. Date vide : la date de travail des inscriptions. La validation est facturée et part avec ses éditions (lettre d'envoi, facture, certificat de mention en marge, bordereau de numérisation).", true,
                    Champ.Requis("Type de mention"), Champ.Zone("Mention marginale").Requis(), Champ.Date("Date de la mention"), Champ.Zone("Dernière mention de l'inscription")),
                Marche("Bateau", "Données du bateau, pour une inscription maritime seulement.", false,
                    Champ.Tableau("Données du bateau")),
                Marche("Débiteurs et biens", "Débiteurs et biens concernés par l'inscription.", false,
                    Champ.Tableau("Débiteurs"), Champ.Tableau("Biens concernés")),
                Marche("Créance et facturation", "Créance ou endettement. Le certificat est facturé automatiquement pour certains types d'inscription ; les frais postaux s'affichent en saisie.", false,
                    "Créance ou endettement", Champ.Tableau("Facturation"), Champ.Montant("Frais postaux")),
                // Réclamer, Refuser, Mettre en attente (lot 12 du plan-0b5d53ce, 04/12/2026) : le motif de l'evenement attendu (OPE_MOTIF_EVT),
                // la date de reception de la reponse (OPE_EVT_ATTENDU_DETAIL), le recommande d'un refus (chkLRAR) ; EcrivainMentionsEnMarge.cs.
                Marche("Décision", "Valider accepte la mention. Réclamer, Mettre en attente ou Refuser : le code du motif est obligatoire (son texte d'office, ou celui que vous saisissez) ; la demande part avec sa lettre (réclamation, mise en attente ou refus). Un refus est facturé au client à facturer et peut partir en recommandé avec accusé de réception. Une demande réclamée ou en attente se valide, ou se réclame de nouveau, avec la date de réception de la réponse.", true,
                    Champ.Liste("Décision", "Valider", "Réclamer", "Refuser", "Mettre en attente").Requis(), "Code du motif", Champ.Zone("Motif"),
                    Champ.Date("Date de réception"), Champ.Case("Envoi en recommandé")),
                Marche("Facturation", "Le client facturé, qui reçoit aussi la lettre : son abrégé ; vide, le premier créancier de l'inscription (client divers repris, ou créé à l'enregistrement). La validation facture l'article de la mention, calculé comme RIG v2 d'après sa table des paramètres communs : le type d'inscription, la formalité du type de mention, le bien (gage, nantissement de parts) et le palier du montant de la créance ; par courrier (frais postaux, comme la case « Ajout frais postaux » de RIG v2, cochée d'office) sauf si « Sans frais postaux » est coché ; puis, pour les types V, N, G, O, K et NP, le certificat 21-98. « Vérifier » les pose ici, modifiables : des articles saisis remplacent ce calcul. Sans article trouvé pour l'inscription, ce champ passe en rouge : saisissez-les. Un refus est facturé : en recommandé, le refus de formalité (24-PNRET) ; sinon les frais que vous saisissez. Une réclamation ou une mise en attente ne l'est pas. Articles : « code » ou « code x quantité », une ligne par article.", false,
                    "Client à facturer", Champ.Zone("Articles"), Champ.Case("Sans frais postaux")),
                Marche("Éditions", "Mises dans la file des éditions de RIG v2, au client facturé. Validation : la lettre d'envoi, la facture, le certificat de mention en marge et le bordereau de numérisation. Réclamation, mise en attente ou refus : sa lettre ; un refus, aussi l'imprimé recommandé s'il part en recommandé, et sa facture. Toutes sont produites d'office ; cochez « Sans … » pour en retirer une.", false,
                    Champ.Case("Sans lettre d'envoi"), Champ.Case("Sans facture"), Champ.Case("Sans certificat de mention en marge"),
                    Champ.Case("Sans bordereau de numérisation"), Champ.Case("Sans lettre de réclamation ou de refus"), Champ.Case("Sans lettre recommandée")),
            ],
            Lignes =
            [
                Ligne("Alpha Services SARL", "Inscription 2026-0401 · modification de mention", "Autres inscriptions", "AFaire"),
                Ligne("Bêta Navigation SAS", "Inscription 2026-0402 · bateau", "Inscriptions maritimes", "EnCours", 0),
                Ligne("Gamma Conseil SARL", "Inscription 2026-0403 · réclamée le 05/03/2026", "Autres inscriptions", "EnAttente"),
                Ligne("Delta Transports SAS", "Inscription 2026-0404 · validée le 06/03/2026", "Autres inscriptions", "Validee", 0, 2, 4),
                Ligne("Epsilon Habitat SARL", "Inscription 2026-0405 · refusée le 09/03/2026", "Autres inscriptions", "Rejetee"),
                Ligne("Zêta Pêche SAS", "Inscription 2026-0406 · bateau de pêche", "Inscriptions maritimes", "AFaire"),
                Ligne("Êta Boulangerie SARL", "Inscription 2026-0407 · en attente de la décision", "Autres inscriptions", "EnCours"),
                Ligne("Thêta Import SAS", "Inscription 2026-0408 · mise en attente le 10/03/2026", "Autres inscriptions", "EnAttente"),
                Ligne("Iota Yachting SAS", "Inscription 2026-0409 · bateau · validée", "Inscriptions maritimes", "Validee", 0, 1, 4),
            ],
        },

        new DescripteurEcran
        {
            Code = "PROC_MDIL", Titre = "Diligences RCS", Sujet = "diligences de dossiers RCS",
            Forme = FormeEcran.Fiche,
            Recherche = "Rechercher un dossier RCS, une diligence, une relance…",
            Criteres = ["Numéro de dossier RCS", "Nature de la diligence", "État de la relance"],
            // Modifier : la fiche ne nomme ni validation ni sauvegarde ; l'action citee est « modifier » (l.1, l.133 « seulement modifier les existantes »). A confirmer.
            Valider = "Modifier",
            Rang = 2,
            Etats = [.. EtatsEcran.Trois("À modifier", "En cours", "Modifiée"), new EtatEcran("EnAttente", "Sans diligence", "en-attente")],
            Groupes = ["Avec relance", "Sans relance"],
            // La suppression d'une diligence (l'operation supprimee d'ETP_DILIGENCE_RCS, ETP_DILIGENCE_RCS.cs:50-52) : lot 12 du plan-0b5d53ce,
            // EcrivainDiligencesRcs.cs, au mot pres.
            Gestes = ["Supprimer la diligence"],
            Sections =
            [
                Marche("Diligence", "Modification seulement : aucune diligence ne se crée. Un dossier sans diligence reste en lecture seule, avec un avertissement.", true,
                    "Origine de l'information", "Nature de la diligence", "Motif de la diligence"),
                Marche("État", "État courant de la diligence et de sa relance.", true,
                    "État de la diligence", "État de la relance"),
                // Lue et enregistree dans la base (plan « RIG v3 100 % fonctionnel », lot 3) : Serveur/Socle/EcransGeneres/
                // LecteurDiligencesRcs.cs et EcrivainDiligencesRcs.cs. Date et zone : les controles de OPE_DILIGENCE_RCS
                // (ultDateRegularisation, ultValeurAttendue texte libre, OPE_DILIGENCE_RCS.Designer.cs:134, :166).
                Marche("Régularisation", "Date prévue ou effective de régularisation, et valeur attendue : montant, document, etc.", false,
                    Champ.Date("Date de régularisation"), Champ.Zone("Valeur attendue")),
                Marche("Paramètres", "Visible seulement si la nature de la diligence a ses propres paramètres.", false,
                    Champ.Tableau("Paramètres de la nature")),
                Marche("Relances", "Chaque diligence peut avoir plusieurs relances, gérées une à une.", false,
                    Champ.Tableau("Relances de la diligence")),
                // L'action RCS de la diligence (OPE_ACTION_RCS : code processus et etat, obligatoires, OPE_ACTION_RCS.Designer.cs:74, :83).
                Marche("Action RCS", "L'action du registre qui porte la diligence : son code processus (SDCA, RDCA…) et son état (1 répertoriée, 2 validée, 3 clôturée), obligatoires. « Supprimer la diligence » retire la diligence, ses relances, ses paramètres et son action, et rend ses exercices à surveiller.", false,
                    Champ.Requis("Code processus"), Champ.Requis("État de l'action")),
            ],
            Lignes =
            [
                Ligne("Alpha Services SARL", "Dossier RCS 2026B00701 · demande de pièces · non relancée", "Sans relance", "AFaire"),
                Ligne("Bêta Industrie SAS", "Dossier RCS 2026B00702 · régularisation attendue · relance du 04/03/2026", "Avec relance", "EnCours", 0),
                Ligne("Gamma Conseil SARL", "Dossier RCS 2026B00703 · relance du 05/03/2026", "Avec relance", "EnCours", 0, 1),
                Ligne("Delta Transports SAS", "Dossier RCS 2026B00704 · régularisée le 06/03/2026", "Sans relance", "Validee", 0, 1, 2),
                Ligne("Epsilon Habitat SARL", "Dossier RCS 2026B00705 · aucune diligence", "Sans relance", "EnAttente"),
                Ligne("Zêta Commerce SAS", "Dossier RCS 2026B00706 · relances multiples", "Avec relance", "Validee", 0, 1, 2, 4),
                Ligne("Êta Boulangerie SARL", "Dossier RCS 2026B00707 · paramètres de nature", "Sans relance", "EnCours", 0, 1, 3),
            ],
        },

        new DescripteurEcran
        {
            Code = "PROC_BE", Titre = "Bénéficiaires d'un dossier", Sujet = "bénéficiaires effectifs",
            Forme = FormeEcran.Fiche,
            Recherche = "Rechercher un bénéficiaire, un dossier RCS…",
            Criteres = ["Dossier RCS", "Nom du bénéficiaire", "Type de déclaration"],
            // Valider : fiche l.430-431, bouton Valider (masqué en consultation) ; DoSauve l.425.
            Valider = "Valider",
            Rang = 2,
            Etats = [.. EtatsEcran.Trois("À déclarer", "En cours", "Déclaré"), new EtatEcran("EnAttente", "Consultation seule", "en-attente")],
            Groupes = ["Déclaration standard", "Placement collectif"],
            // Les modes AddBe et ListBe de RIG v2 (OPE_BE.DoSauve, OPE_BE.cs:150-160) : ajouter un bénéficiaire au dossier de la fiche ouverte,
            // supprimer celui-ci -- lot 7 du plan-0b5d53ce, EcrivainBeneficiairesDossier.cs (Ajouter, Supprimer), au mot près.
            Gestes = ["Ajouter un bénéficiaire", "Supprimer le bénéficiaire"],
            Sections =
            [
                // Le pays de naissance (ultPaysNaissance, obligatoire, OPE_IDENTITE.Designer.cs:144) : les controles du departement
                // le lisent (OPE_IDENTITE.cs:71-93). Le lieu de naissance (BENEF_LIEU_NAISSANCE) : la commune en France, le lieu
                // etranger sinon, deux zones « Lieu de naissance » de la V2 sur la meme colonne (OPE_IDENTITE.Designer.cs:135, :185).
                // fix-ok: mesure le 26/11/2026 -- au commit 167e9e4 l'Identité n'avait pas le lieu de naissance que OPE_IDENTITE lie
                // (OPE_IDENTITE.cs:65-66, :118-128) : le controle commune / departement (:75-86) n'avait rien a controler.
                // Lu et enregistre dans la base (lot 3) : LecteurBeneficiairesDossier.cs, EcrivainBeneficiairesDossier.cs.
                // Nationalite (:59, Designer :155) et adresse (:60, Designer :176) : au commit b604f96 elles manquaient ; l'adresse
                // se lit seulement (EcrivainBeneficiairesDossier.cs dit pourquoi).
                // Exigés : les obligatoires que EcrivainBeneficiairesDossier refuse vides (ses Colonnes, OPE_IDENTITE.Designer.cs:89, :107,
                // :125, :144) -- rouges avant l'envoi (lot 7 du plan-0b5d53ce, EcransGeneresCheck section 9b).
                Marche("Identité", "Patronyme, prénoms de l'état civil, date, pays et lieu de naissance sont obligatoires ; né en France, le département l'est aussi, et seulement dans ce cas. Une commune retrouvée remplit le département, qui doit être le sien. La nationalité se prend dans sa liste. « Ajouter un bénéficiaire » crée un nouveau bénéficiaire du même dossier avec l'identité affichée ici (retouchez-la d'abord) ; « Supprimer le bénéficiaire » le retire du dossier, sauf s'il est cité par une divergence ou a un historique. Chaque geste enregistre sa demande BE ; le Kbis XML, lui, n'est pas recomposé par RIG v3.", true,
                    "Civilité", Champ.Requis("Patronyme"), Champ.Requis("Prénoms (état civil)"), "Nom d'usage", Champ.Date("Date de naissance").Requis(),
                    "Département de naissance", Champ.Requis("Pays de naissance"), Champ.Requis("Lieu de naissance"), "Nationalité", Champ.Zone("Adresse")),
                Marche("Modalités de contrôle", "Les champs changent selon le type de déclaration du dossier : le placement collectif en ajoute sept.", true,
                    Champ.Tableau("Modalités selon la déclaration")),
                Marche("Acte déposé", "Visualise l'acte déposé, et les données brutes renvoyées par le service de déclaration.", false,
                    "Acte déposé", Champ.Tableau("Données de déclaration")),
            ],
            Lignes =
            [
                Ligne("Bénéficiaire Alpha", "Dossier RCS 2026B00801 · déclaration standard", "Déclaration standard", "AFaire"),
                Ligne("Bénéficiaire Bêta", "Dossier RCS 2026B00801 · déclaration standard", "Déclaration standard", "EnCours", 0),
                Ligne("Bénéficiaire Gamma", "Dossier RCS 2026B00801 · déclaration standard", "Déclaration standard", "Validee", 0, 1, 2),
                Ligne("Bénéficiaire Delta", "Placement collectif · acte à visualiser", "Placement collectif", "EnCours", 0, 1),
                Ligne("Bénéficiaire Epsilon", "Placement collectif", "Placement collectif", "Validee", 0, 1),
                Ligne("Bénéficiaire Zêta", "Dossier en consultation seule", "Déclaration standard", "EnAttente"),
                Ligne("Bénéficiaire Êta", "Placement collectif · consultation seule", "Placement collectif", "EnAttente"),
                Ligne("Bénéficiaire Thêta", "Dossier RCS 2026B00801 · déclaration standard", "Déclaration standard", "AFaire"),
            ],
        },

        // PROC_CHM (PROC_CHJCM) : la liste et ses controles sont lus (LecteurChangementJuge.cs) ; VALIDER fabrique par PC une ordonnance
        // du president numerotee, sa decision et le changement en attente (EcrivainChangementJuge.cs, lot 6 du plan « RIG v3 complet »,
        // 28/11/2026).
        new DescripteurEcran
        {
            Code = "PROC_CHM", Titre = "Changer le juge-commissaire", Sujet = "procédures collectives",
            Forme = FormeEcran.Operation,
            Recherche = "Rechercher une PC, un juge, un numéro de PC…",
            // OPE_CRITERE (juge, fonction) et OPE_AUTRES_CRITERE (le juge de l'autre fonction), MetierChangementJuge.cs:183-215.
            Criteres = ["Juge à remplacer", "Statut titulaire ou suppléant", "Juge de l'autre fonction"],
            // Valider : fiche l.141, barre Modifier / Annuler / Valider ; l.40, DoSauver.
            Valider = "Valider",
            Rang = 2,
            // ChangementJugeCommissairePc.UpdateErreursMetier (:191-232) : une ligne en erreur ne se coche pas.
            // « En cours » et « Changée » n'ont pas de ligne : le geste n'est pas ecrit par la V3 (LecteurChangementJuge.cs).
            Etats =
            [
                .. EtatsEcran.Trois("À traiter", "En cours", "Changée"),
                new EtatEcran("EnAttente", "Changement en attente", "en-attente"), new EtatEcran("Rejetee", "Bloquée", "rejetee"),
            ],
            Groupes = ["Au forfait", "Hors forfait"],
            Sections =
            [
                // Facultative a l'ecran : vide, l'ecrivain prend le code affaire et le mode de facturation dans les reglages du greffe
                // (EcrivainChangementJuge.ParametresAsync) ; une autre valeur les remplace. Obligatoire, elle bloquait Valider sur une
                // section que l'agent n'a rien a saisir (bureau cache, donnees de dev, 29/11/2026).
                Marche("Paramètres", "Vides : ceux du greffe. Une valeur saisie est contrôlée puis enregistrée pour le greffe.", false,
                    "Code affaire", Champ.Liste("Mode de facturation", "Facturer", "Tarifer")),
                Marche("Nouveau juge", "Date de l'acte jamais postérieure à aujourd'hui. Le nouveau juge (son abrégé ou son nom) doit être différent de l'ancien.", true,
                    "Nouveau juge-commissaire", Champ.Date("Date de l'acte")),
                // OPE_DECISION_JUDICIAIRE.Designer.cs:80-153 : type, date prevue, nature et deposant GED obligatoires ; le juge de la decision.
                Marche("Décision", "Un type avec son édition et la série de minutes JGOP. Date prévue jamais avant la date de l'acte.", true,
                    "Type de décision", Champ.Date("Date prévue"), "Juge de la décision", "Greffier de la décision", "Nature doc GED", "Nom déposant GED"),
                Marche("Ordonnances et résumé", "Une ordonnance du président par PC, puis un rapport de suivi. Une facture en échec n'arrête pas le traitement.", false,
                    Champ.Tableau("Ordonnances du président"), Champ.Tableau("Rapport de suivi")),
                Marche("Juges et mandataires", "Les juges-commissaires et les mandataires en mission dans la PC.", false,
                    Champ.Tableau("Organes de la PC")),
                Marche("Contrôles", "Ce qui met la PC à part dans RIG v2 : juge à remplacer présent deux fois, PC extérieure, client d'une PC hors forfait inactif, pas en compte ou sans adresse, changement déjà en attente.", false,
                    Champ.Tableau("Erreurs de RIG v2")),
            ],
            Lignes =
            [
                Ligne("Alpha Services SARL", "PC 2026P01201 · titulaire Juge A", "Hors forfait", "AFaire"),
                Ligne("Bêta Industrie SAS", "PC 2026P01202 · titulaire Juge A", "Au forfait", "AFaire"),
                Ligne("Gamma Conseil SARL", "PC 2026P01203 · titulaire Juge B · changement de juge déjà en attente", "Hors forfait", "EnAttente"),
                Ligne("Delta Transports SAS", "PC 2026P01204 · titulaire Juge A", "Hors forfait", "AFaire"),
                Ligne("Epsilon Habitat SARL", "PC 2026P01205 · titulaire Juge C", "Au forfait", "AFaire"),
                Ligne("Zêta Commerce SAS", "PC 2026P01206 · Le juge à remplacer est présent plusieurs fois dans la PC", "Hors forfait", "Rejetee"),
                Ligne("Êta Boulangerie SARL", "PC 2026P01207 · La PC est extérieure", "Hors forfait", "Rejetee"),
                Ligne("Thêta Import SAS", "PC 2026P01208 · titulaire Juge B", "Au forfait", "AFaire"),
                Ligne("Iota Études SARL", "PC 2026P01209 · Le client de la PC est en sommeil", "Hors forfait", "Rejetee"),
            ],
        },

        // Lot 4 du plan « RIG v3 100 % fonctionnel » (26/11/2026) : les sept gestes ponctuels sur les affaires, alignes sur le
        // « Detail OPE » de leur fiche V2 (il fait foi) et branches sur la base (Serveur\Socle\EcransGeneres\Lecteur*.cs et
        // Ecrivain*.cs, cites dans chaque descripteur). Les consignes parlent a l'agent ; les sources sont ici et dans le C#.
    ];

    private static MarcheEcran Marche(string titre, string consigne, bool obligatoire, params ChampEcran[] champs) =>
        new(titre, consigne, obligatoire, champs);

    private static LigneEcran Ligne(string nom, string precisions, string groupe, string etat, params int[] faites) =>
        new(nom, precisions, groupe, etat, faites);
}
