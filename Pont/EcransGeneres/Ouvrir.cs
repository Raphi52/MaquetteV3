namespace RigV3Desktop.Pont.EcransGeneres;

// LE VERBE OUVRIR du menu : « Creer une affaire », « Recevoir » et « Enregistrer un depot ».
// Chaque descripteur reprend sa fiche RIG v2 (Documentation\reference\proc\proc_<code>.md) :
// les etapes deviennent les marches, les regles les consignes, les controles de validation
// les messages. Les lignes sont une demonstration anonyme (noms fictifs).
//
// PROC_CJUDINFOG (« Creation via Infogreffe ») n'a PAS de descripteur : sa fiche le dit
// obsolete (supprime le 22/11/2018, factorise dans PROC_CJUD). Son entree a ete retiree du
// menu (decision utilisateur du 2026-11-23) : l'enrolement passe par PROC_CJUD.
public sealed class DomaineOuvrir : IDomaineEcrans
{
    public IEnumerable<DescripteurEcran> Ecrans() =>
    [
        // PROC_XAFF (lot 5 du plan « RIG v3 100 % fonctionnel », 26/11/2026) : FICHE, pas Saisie. Libelle « Correction
        // d'instance » depuis le 14/12/2026 (conv-2549) : « Nouvelle instance » faisait croire a une creation, or
        // RIG v2 n'y cree pas d'instance : l'etape d'entree retrouve une instance EXISTANTE par son numero de role
        // (ETP_INSTANCE_RECHERCHE, MetierParamNumMetiers « Instance=JROP, JRIP, JRCT, JRPC, JRREF, JRJC, JRMDE, JRORC »,
        // PROC_XAFF.Designer.cs), la seule etape propre au PROC la corrige (ETP_CORRECT_INSTANCE, obligatoire), et
        // MetierCreateAffaire = false. La creation numerotee est dans PROC_IPE et PROC_CORDJRCS. LecteurNouvelleInstance.cs,
        // EcrivainNouvelleInstance.cs. fix-ok: mesure le 26/11/2026 (lot 5) -- OPE_INSTANCE_RECHERCHE.cs:155-180 ne fait que
        // charger une instance existante (txtNumeroMetier -> Instance.GetInstancesByNumRole) : la forme Saisie promettait une
        // creation que RIG v2 n'a pas ; IPE et CORDJRCS, eux, creent par l'etape Instance (OPE_INSTANCE.CallPrepSauve).
        new DescripteurEcran
        {
            Code = "PROC_XAFF", Titre = "Correction d'instance", Sujet = "instances judiciaires",
            Forme = FormeEcran.Fiche,
            Recherche = "Rechercher une instance : numéro de rôle, nom courant…",
            // La recherche d'instance de RIG v2 (FormRechercheInstance.cs:425-426).
            Criteres = ["Numéro de rôle", "Nom courant"],
            Valider = "Valider",
            Etats = [.. EtatsEcran.Trois("À corriger", "En cours", "Corrigée"), new EtatEcran("EnAttente", "Verrouillée", "en-attente")],
            Groupes = ["Référé", "Fond", "Prévention"],
            Sections =
            [
                // OPE_CORRECT_INSTANCE.cs:33-43, titres et obligatoires de son Designer (:91-185). Code affaire, natures et acte se
                // corrigent par leur code, revalides contre les listes du code affaire (:46-93) : EcrivainNouvelleInstance (lot 16 du plan-0b5d53ce).
                Marche("Corriger l'instance", "Code affaire, dates d'enrôlement et de saisine, natures et acte de saisine obligatoires. Un code se saisit par son code (« CT14 ») : changer le code affaire revalide la nature et l'acte de saisine contre ses listes, comme RIG v2.", true,
                    // Exiges : les MetierObligatoire du Designer (:91, :102, :112, :166, :175, :184), en rouge avant l'envoi (lot 16).
                    "Numéro de rôle", Champ.Requis("Code affaire"), Champ.Requis("Nature de l'affaire"), Champ.Requis("Nature particulière de l'affaire"),
                    Champ.Requis("Acte de saisine"), Champ.Date("Date d'enrôlement").Requis(), Champ.Date("Date saisine tribunal").Requis(),
                    Champ.Date("Date première audience"), "Nom courant",
                    Champ.Date("Date acte introductif"), "Délivrance de l'acte", Champ.Zone("Texte sur l'acte introductif")),
                // Les sous-listes que SetPhase charge (PROC_XAFF.cs:69-162), saisissables une a la fois (lot 42 du plan-0b5d53ce, 09/12/2026 :
                // Serveur/Socle/EcransGeneres/EtapesInstanceV2.cs, les memes champs que PROC_MJUD) ; pas d'intervenant pour une IP (:97-103) ;
                // XAFF n'ajoute pas de partie (OPE_PARTIE.cs:460-466) ni le premier prochain appel, la premiere decision ou le calendrier.
                Marche("Parties", "Une partie à la fois, par sa liste et son n° : la modifier ou la supprimer. XAFF n'en ajoute pas (« Veuillez aller en MJUD »). Le nom courant suit les premières parties. Une partie répertoriée remplit ses zones ; l'avocat se choisit par son abrégé, son nom exact ou « n° » et sa fiche, quand la représentation en prend un ; l'adresse se saisit voie, code postal et ville ensemble.", false,
                    Champ.Tableau("Demandeurs"), Champ.Tableau("Défendeurs"), Champ.Tableau("Intervenants"),
                    Champ.Liste("Partie", "Demandeur", "Défendeur", "Intervenant"), "N° de la partie", "Partie répertoriée", "Qualifiant partie", "Civilité",
                    "Désignation", "N° de Siren", "Représentation", Champ.Date("Date acte"), "Délivrance acte de saisine", "Références", "Courriel",
                    "Téléphone/SMS", "Adresse", "Code postal", "Ville", Champ.Date("Date de naissance"), "Lieu de naissance", "Département de naissance",
                    "Arrondissement de naissance", "Pays de naissance", Champ.Liste("Aide juridictionnelle", "Aucune", "Totale", "Partielle"), "Numéro AJ",
                    Champ.Zone("Assistants sans pouvoir représenter"), "Avocat postulant", "Avocat plaidant", "Références de l'avocat", "Greffe d'immatriculation",
                    Champ.Case("Copie décision"), "Répertorier sous l'abrégé", Champ.Case("Répertorier avec son avocat"), Champ.Case("Supprimer la partie")),
                Marche("Appels d'affaire", "Dernier appel, prochain appel et liste. Un autre prochain appel se prend à une audience existante (date, chambre, type de classement, l'heure s'il le faut) quand l'instance en a déjà un ; un appel futur sans résultat se supprime par son n°.", false,
                    Champ.Date("Dernier appel"), Champ.Date("Prochain appel"), Champ.Tableau("Liste des appels"), "N° de l'appel", Champ.Date("Date d'audience"),
                    "Chambre", "Heure", "Type de classement", "Heure d'appel", Champ.Zone("Commentaire pour l'audience"), Champ.Case("Supprimer l'appel")),
                Marche("Décision judiciaire", "Les décisions de l'instance, modifiables par leur n° (type, date prévue, sens général) ; une autre décision s'ajoute quand l'instance en a déjà une, avec sa pièce numérisée si son type en porte (n° d'un document numérisé de la base). Juge et greffier par leur abrégé ; une voie de recours s'ajoute à une décision par son n°.", false,
                    Champ.Tableau("Décisions judiciaires"), Champ.Tableau("Voies de recours"), "N° de la décision", "Type de décision",
                    Champ.Date("Date prévue"), "Sens général", "Juge", "Greffier", "Ressort", Champ.Case("Relancer les éditions"),
                    Champ.Liste("Édition de la décision", "Ordonnance", "Code barre", "Aucune"), "Pièce numérisée",
                    Champ.Liste("Copie exécutoire au premier demandeur", "Oui", "Non"), "Type de recours",
                    "Juridiction extérieure", "Qualifiant juridiction", "Code de l'acte du recours", Champ.Date("Date de l'acte du recours"),
                    "Auteur de l'acte", "Texte sur l'acte", Champ.Date("Réception du recours"), Champ.Date("Envoi du recours"),
                    Champ.Date("Décision du recours"), "Sens général du recours", Champ.Zone("Texte sur le recours"), Champ.Case("Supprimer la décision")),
                Marche("Chef de demande", "Un chef de demande à la fois : le code chef du code affaire ; le texte de la demande vide reprend le modèle du code.", false,
                    Champ.Tableau("Chefs de demande"), "N° du chef de demande", "Code chef", Champ.Montant("Somme"), Champ.Montant("Somme 1"), Champ.Date("Date 1"),
                    Champ.Date("Date 2"), "Type d'intérêts", "Taux d'intérêts", "Texte libre", Champ.Zone("Demande"), Champ.Case("Supprimer le chef de demande")),
                Marche("Calendrier de procédure", "Les étapes du calendrier de l'instance ; XAFF ne crée pas de calendrier, il supprime celui qui existe.", false,
                    Champ.Tableau("Étapes du calendrier"), "Calendrier", Champ.Date("Point de départ"), Champ.Case("Supprimer le calendrier")),
                Marche("Événements", "Un événement à la fois : code et date pour un survenu (futur lié et éditions suivent) ; « Pour le », « Au plus tôt le » ou « Au plus tard le » pour un futur ; le n° d'un futur et une date pour le dire survenu ; le n° et la case pour supprimer.", false,
                    Champ.Tableau("Événements survenus"), Champ.Tableau("Événements futurs"), "N° de l'événement", "Code évènement de procédure", Champ.Date("Date"),
                    Champ.Date("Pour le"), Champ.Date("Au plus tôt le"), Champ.Date("Au plus tard le"), "Auteur", Champ.Zone("Texte"),
                    Champ.Zone("Destinataires des éditions"), Champ.Texte("Catégorie de dépôt"), Champ.Case("Sans certificat de dépôt"),
                    Champ.Zone("Destinataires du certificat"), Champ.Texte("Pièce numérisée"), Champ.Zone("Destinataires de la pièce"),
                    Champ.Zone("Autres événements survenus"), Champ.Case("Supprimer l'événement")),
            ],
            Lignes =
            [
                Ligne("Alpha Services SARL # Bêta Industrie SAS", "Rôle 2026J00101 · enrôlée le 03/03/2026", "Fond", "AFaire"),
                Ligne("Gamma Conseil SARL # Delta Transports SAS", "Rôle 2026J00102 · enrôlée le 04/03/2026", "Fond", "Validee"),
                Ligne("Epsilon Habitat SARL # Zêta Commerce SAS", "Rôle 2026R00103 · bloquée par une autre demande", "Référé", "EnAttente"),
                Ligne("Êta Boulangerie SARL # Thêta Import SAS", "Rôle 2026R00104 · enrôlée le 06/03/2026", "Référé", "AFaire"),
                Ligne("Iota Études SARL # Kappa Négoce SAS", "Rôle 2026IP00105 · enrôlée le 07/03/2026", "Fond", "AFaire"),
                Ligne("Lambda Pêche SARL # Mu Logistique SAS", "Rôle 2026J00106 · enrôlée le 09/03/2026", "Fond", "Validee"),
                Ligne("Nu Traiteur SARL", "Rôle 2026L00107 · convocation du 10/03/2026", "Prévention", "AFaire"),
            ],
        },

        new DescripteurEcran
        {
            Code = "PROC_NPC", Titre = "Nouvelle proc. collective", Sujet = "procédures et préventions",
            Forme = FormeEcran.Saisie,
            Recherche = "Rechercher une procédure, un débiteur, une notification…",
            Criteres = ["Mode (PC ou prévention)", "Notification CFEC", "Débiteur"],
            Valider = "Enregistrer la procédure",
            Etats = [.. EtatsEcran.Trois("À saisir", "En cours", "Enregistrée"), new EtatEcran("Rejetee", "Refusée (CFEC)", "rejetee")],
            Groupes = ["Procédure collective (PC)", "Prévention (PRV)"],
            Marches =
            [
                // Lot 5 (26/11/2026) : la PC exterieure de PROC_NPC (PROC_NPC.cs:51-53), saisie par l'etape « Procédure
                // collective » (OPE_PROCEDURE_COLLECTIVE.Designer.cs : Nom de l'affaire :185 et Juridiction extérieure :592
                // obligatoires ; les quatre dates, OPE_PROCEDURE_COLLECTIVE.cs:194-197 → Nature) ; « Organes » n'est pas une etape obligatoire de PROC_NPC
                // (PROC_NPC.Designer.cs : seules Facturation :50 et la notification :194 le sont). Creer :
                // EcrivainNouvellesProcedures.cs (numero JPCEX, client compte PC) ; la liste : LecteurNouvellesProcedures.cs.
                Marche("Procédure", "Saisie de la procédure, marquée extérieure. Le débiteur est un dossier RCS ou un non-inscrit. La date du jugement donne l'année du numéro attribué à l'enregistrement ; sans date, la procédure s'enregistre sans numéro, comme dans RIG v2. Une notification CFEC refusée n'a pas de procédure : l'étape reste vide (ses champs sont exigés, en rouge, pour toute autre création).", false,
                    // fix-ok: cause mesurée (banc EcransGeneresCheck, règle (b), 04/12/2026) : l'écrivain refuse « Nom de l'affaire » vide
                    // (EcrivainNouvellesProcedures.NomVideAsync) : le champ doit donc être exigé à l'écran, en rouge avant l'envoi.
                    "Débiteur", Champ.Requis("Nom de l'affaire"),
                    Champ.Liste("Nature", "Ouverture (redressement ou liquidation)", "Sauvegarde", "Rétablissement professionnel", "Traitement de sortie de crise"),
                    Champ.Date("Date du jugement"), "Juridiction extérieure"),
                // Lot 8 du plan-0b5d53ce (03/12/2026) : les etapes de PROC_NPC.cs:55-93 lues par EcrivainNouvellesProcedures.cs -- etablissements et
                // dirigeants recopies du debiteur (CreationPcV2.CopierDebiteurAsync), organes (GERER_PC, ETRE_JUGE_COMM), chiffres, evenements
                // (une ligne « code date »), note, notification CFEC (DEMAT_NOTIF), facture (FacturationV2 : articles des evenements, compte PC).
                Marche("Établissement", "Les établissements de la procédure sont recopiés du débiteur à l'enregistrement (siège, établissements, hors ressort), comme dans RIG v2.", false),
                Marche("Organes", "L'abrégé d'un mandataire actif du répertoire (un par ligne s'il y en a plusieurs) ; le juge-commissaire par son abrégé. Une prévention a ses propres organes : conciliateur, mandataire ad hoc, juge chargé de la prévention.", false,
                    "Mandataire judiciaire", "Administrateur judiciaire", Champ.Liste("Mission de l'administrateur", "ASS", "SUR", "ADM", "GER", "ASP"),
                    "Liquidateur judiciaire", "Juge-commissaire", "Juge-commissaire suppléant",
                    "Conciliateur", "Mandataire ad hoc", "Juge chargé de la prévention"),
                Marche("Dirigeants", "Les dirigeants dont la fonction se copie au judiciaire sont recopiés du débiteur à l'enregistrement, comme dans RIG v2.", false),
                Marche("Chiffres", "Chiffres économiques de la procédure.", false,
                    Champ.Montant("Chiffre d'affaires"), Champ.Nombre("Effectif")),
                Marche("Événements", "Un événement par ligne : son code puis sa date (« 1RJ 11/03/2026 »). Un survenu avec dépôt PC reçoit son dépôt et son certificat ; l'événement à venir que son code porte est créé tout seul. Les événements à venir saisis prennent leur date comme date au plus tard. Un code à mention reçoit son texte et la mention d'office au RCS du débiteur ; « Texte de la mention d'office » remplace le texte calculé du premier événement à masque (à saisir quand le texte calculé reste à compléter).", false,
                    Champ.Zone("Événements survenus"), Champ.Zone("Événements à venir"), Champ.Zone("Texte de la mention d'office")),
                Marche("Note", "Note sur la procédure.", false,
                    Champ.Zone("Note sur la procédure")),
                Marche("Notification CFEC", "Le numéro de la notification CFEC reçue (elle attend le greffe). Acceptée, elle est rattachée à la procédure ; refusée (motif obligatoire), la demande est refusée et aucune procédure n'est créée. Le service CFEC de RIG v2 envoie la réponse.", false,
                    "Notification", Champ.Liste("Décision", "Accepter", "Refuser"), Champ.Zone("Motif du rejet")),
                // Lot 8 : la prevention (mode NPR, PROC_NPC.cs:96-144 ; OPE_PREVENTION.Designer.cs : Type Prévention :240 obligatoire, Ouverture
                // :232, Catégorie juridique :118), ecrite par EcrivainNouvellesProcedures.JouerPreventionAsync (CreationPcV2.CreerPreventionAsync).
                Marche("Prévention", "Case cochée : une prévention au lieu d'une procédure collective. Débiteur et nom de l'affaire se saisissent dans « Procédure » ; nature, date du jugement, juridiction, notification et facture restent vides (étapes cachées dans RIG v2). Le numéro de prévention est attribué à l'enregistrement, dans l'année d'ouverture.", false,
                    Champ.Case("Prévention (NPR)"), Champ.Liste("Type de prévention", "Prévention", "Mandat ad hoc", "Conciliation", "À définir"),
                    Champ.Date("Date d'ouverture"), "Catégorie juridique"),
                Marche("Facturation", "Les articles des événements survenus, au compte PC de la procédure ; aucun article, pas de facture. Les articles saisis remplacent les articles calculés.", false,
                    Champ.Case("Sans facture"), "Client à facturer", "Client d'expédition", Champ.Zone("Articles"), "Mode de paiement",
                    Champ.Montant("Montant encaissé"), "N° de titre", "Banque", "Payeur"),
            ],
            Lignes =
            [
                Ligne("Alpha Services SARL", "Notification CFEC reçue le 02/03/2026", "Procédure collective (PC)", "AFaire"),
                Ligne("Bêta Industrie SAS", "Notification CFEC reçue le 03/03/2026 · acceptée", "Procédure collective (PC)", "EnCours", 0, 6),
                Ligne("Gamma Conseil SARL", "Notification CFEC refusée le 04/03/2026", "Procédure collective (PC)", "Rejetee"),
                Ligne("Delta Transports SAS", "Procédure ouverte le 06/03/2026", "Procédure collective (PC)", "Validee", 0, 2, 6, 7),
                Ligne("Epsilon Habitat SARL", "Prévention · saisie du 09/03/2026", "Prévention (PRV)", "AFaire"),
                Ligne("Zêta Commerce SAS", "Prévention · saisie du 10/03/2026", "Prévention (PRV)", "EnCours", 0, 2),
                Ligne("Êta Boulangerie SARL", "Notification CFEC reçue le 12/03/2026", "Procédure collective (PC)", "EnCours", 0, 2, 6),
                Ligne("Thêta Import SAS", "Prévention · enregistrée le 13/03/2026", "Prévention (PRV)", "Validee", 0, 2, 6, 7),
            ],
        },

        // PROC_IPE (lot 5 du plan « RIG v3 100 % fonctionnel », 26/11/2026 ; complété au lot 9 du plan-0b5d53ce, 03/12/2026) : les etapes de
        // PROC_IPE.Designer.cs:26-37, leurs champs obligatoires lus dans leurs Designer (OPE_INSTANCE, OPE_PARTIE, OPE_PREP_DECISION :
        // MetierObligatoire). Creer ecrit l'instance NUMEROTEE, ses parties, la decision preparee, les chefs de demande, la facture
        // IPREQ / IPREQSUP et l'edition du KBis ou du certificat du defendeur, et VALIDE la demande (EcrivainInjonctionsDePayer.cs).
        // Les IP arrivent par paquets : par lot, une ligne par defendeur et ses chefs, le reste une fois (ChampsParLigne) ; « IP a
        // dupliquer » reprend la precedente (validation en masse, PROC_IPE.cs:63-80). LecteurInjonctionsDePayer.cs lit les saisies.
        new DescripteurEcran
        {
            Code = "PROC_IPE", Titre = "Injonction de payer", Sujet = "injonctions de payer",
            Forme = FormeEcran.Saisie,
            Recherche = "Rechercher une demande, un demandeur, un défendeur…",
            Criteres = ["Demandeur", "Défendeur", "Date de la demande"],
            Valider = "Enregistrer l'injonction",
            // Refus (O) : le chemin refus de PROC_IPE (PROC_IPE.cs:261-277), l'etat « Refus » de ETAT_DEMANDE.
            Etats = [.. EtatsEcran.Trois("À saisir", "En cours", "Enregistrée"), new EtatEcran("EnAttente", "En attente du tribunal", "en-attente"),
                     new EtatEcran("Rejetee", "Refusée", "rejetee")],
            Groupes = ["Saisie directe", "Tribunal digital"],
            ChampsParLigne = ["Défendeur › Civilité", "Défendeur › Désignation", "Défendeur › N° de Siren", "Chef de demande › Chefs de demande"],
            Marches =
            [
                // ETP_INSTANCE obligatoire (PROC_IPE.Designer.cs:111-120) ; codes affaire de type IP (OPE_INSTANCE.cs:1663-1664) ;
                // enrolement = maintenant (PROC_IPE.cs:155). « IP à dupliquer » : la validation en masse (PROC_IPE.cs:127-149) ;
                // « Demande Tribunal digital » : la requete recue du tribunal digital, reprise (« ModeTriDig », :82-89).
                Marche("Instance", "Codes affaire d'injonction de payer (type IP). La date d'enrôlement est celle du jour ; le numéro de rôle et le répertoire général sont attribués à l'enregistrement. La date de l'acte n'est pas saisie pour une assignation. « IP à dupliquer » (son numéro de rôle) reprend l'IP précédente : ce qui n'est pas saisi ici et ses demandeurs, seul le défendeur est neuf. « Demande Tribunal digital » (son numéro de demande) reprend une requête reçue du tribunal digital ; sa réponse se donne à l'étape Tribunal digital.", true,
                    "Code affaire", "Nature affaire", "Nature particulière de l'affaire", "Acte de saisine", Champ.Date("Date de l'acte"),
                    Champ.Date("Saisine tribunal"), "Note sur l'affaire", "IP à dupliquer", "Demande Tribunal digital"),
                // ETP_DEMANDEUR / ETP_DEFENDEUR obligatoires (:87-107), un de chaque a la creation (PROC_IPE.cs:158-168).
                // Facultative A L'ECRAN : une IP dupliquee reprend ses demandeurs (PROC_IPE.cs:137-141) ; l'ecrivain l'exige sinon.
                Marche("Demandeur", "Un demandeur ; civilité et désignation obligatoires, sauf pour une IP dupliquée (ses demandeurs sont repris). Il est le client proposé de la facture.", false,
                    "Civilité", "Désignation", "N° de Siren"),
                Marche("Défendeur", "Un défendeur ; civilité et désignation obligatoires. Son SIREN le lie à son dossier RCS (édition du KBis) ou à son non-inscrit (certificat de non-inscription). Copie de la décision : une copie facturée en plus (IPREQSUP).", true,
                    Champ.Requis("Civilité"), Champ.Requis("Désignation"), "N° de Siren", Champ.Liste("Copie de la décision", "Oui", "Non")),
                // ETP_PREP_DECISION obligatoire (:77-83) ; ses obligatoires : OPE_PREP_DECISION.Designer.cs:203-261.
                Marche("Décision", "Décision préparée dès la saisie : le type (parmi ceux du code affaire) est obligatoire ; juge et greffier par leur abrégé ; date prévue (vide : aujourd'hui). Avant dire droit et ressort : vides, ceux du type ; copie exécutoire au demandeur : oui par défaut.", true,
                    Champ.Requis("Type de décision"), "Juge", "Greffier", Champ.Date("Date prévue"), Champ.Liste("Avant dire droit", "Oui", "Non"),
                    Champ.Liste("Ressort", "Oui", "Non"), Champ.Liste("Contradictoire", "Oui", "Non"), Champ.Liste("Exécution provisoire", "Oui", "Non"),
                    Champ.Liste("Copie exécutoire au demandeur", "Oui", "Non")),
                // Etape unique (PROC_IPE.Designer.cs:63-72) : la liste des chefs, « code = somme » par ligne (ChefDemande.cs:368-383).
                Marche("Chef de demande", "Les sommes réclamées, une par ligne : le code chef puis « = » et la somme (« IPPRIN = 1500 », « IPPEN = 200 »). Le texte de la demande est construit du code (« - la somme de 1 500 € en principal »).", false,
                    Champ.Zone("Chefs de demande")),
                // ETP_EVENEMENT_INSTANCE_SURVENU : les evenements de creation du code affaire sont ecrits d'office ; l'agent en ajoute
                // (EcrivainInjonctionsDePayer.EvenementsSaisisAsync) ; la piece numerisee et son code-barre (OPE_GESTION_DOC_GED).
                Marche("Événements", "Les événements de création du code affaire (NIP et IPPIECES pour PDIP) sont enregistrés du jour, d'office. Événements survenus : ceux à ajouter, un par ligne, le code puis « = » et la date (vide : aujourd'hui). Pièce numérisée : Oui (par défaut, selon le code de l'événement) met le code-barre de la pièce à numériser en file d'édition ; Non, ni pièce ni code-barre.", false,
                    Champ.Zone("Événements survenus"), Champ.Liste("Pièce numérisée", "Oui", "Non")),
                // ETP_TRIBUNAL_DIGITAL (OPE_TRIBUNAL_DIGITAL.cs:78-96) : la reponse posee pour le flux EDI TRID de RIG v2.
                Marche("Tribunal digital", "Pour une requête reçue du tribunal digital : Accepter (par défaut) ou Refuser, avec le motif du rejet ; le type de rejet est REFUS_GREFFE, le seul de RIG v2, posé d'office. La réponse est posée pour le flux Tribunal digital de RIG v2, qui l'envoie.", false,
                    Champ.Liste("Réponse", "Accepter", "Refuser"), "Type de rejet", Champ.Zone("Motif du rejet")),
                // DoGenererLesArticles (PROC_IPE.cs:261-299) et l'etape de facturation (FacturationV2.cs).
                Marche("Facturation", "IPREQ, puis IPREQSUP par partie facturée au-delà de la première ; IPREQREFUS pour une requête du tribunal digital refusée. Client à facturer : son abrégé ; vide, le demandeur (son client, sinon un client divers créé de son adresse — sans adresse, le champ est signalé). Articles saisis : ils remplacent ceux de RIG v2. Encaissement : mode, montant (vide : le total), titre, banque, payeur.", false,
                    "Client à facturer", "Client d'expédition", Champ.Zone("Articles"), "Mode de paiement", Champ.Montant("Montant encaissé"),
                    "N° de titre", "Banque", "Payeur"),
            ],
            Lignes =
            [
                Ligne("Alpha Services SARL # Bêta Industrie SAS", "Demande D2600000101 · saisine du 02/03/2026", "Saisie directe", "AFaire"),
                Ligne("Gamma Conseil SARL # Delta Transports SAS", "Rôle 2026IP00102 · saisine du 03/03/2026 · interrompue", "Saisie directe", "EnCours", 0, 1, 2),
                Ligne("Epsilon Habitat SARL # Zêta Commerce SAS", "Rôle 2026IP00103 · saisine du 04/03/2026", "Saisie directe", "Validee", 0, 1, 2, 3),
                Ligne("Êta Boulangerie SARL # Thêta Import SAS", "Tribunal digital · flux du 05/03/2026", "Tribunal digital", "EnAttente"),
                Ligne("Iota Études SARL # Kappa Négoce SAS", "Rôle 2026IP00105 · flux du 06/03/2026", "Tribunal digital", "Validee", 0, 1, 2, 3),
                Ligne("Lambda Pêche SARL # Mu Logistique SAS", "Tribunal digital · flux du 09/03/2026 · refusée", "Tribunal digital", "Rejetee"),
                Ligne("Nu Paiement SAS # Xi Entrepôts SARL", "Rôle 2026IP00107 · saisine du 10/03/2026 · interrompue", "Saisie directe", "EnCours", 0, 1),
            ],
        },

        new DescripteurEcran
        {
            Code = "PROC_MESIN", Titre = "Mesure provisoire", Sujet = "mesures provisoires",
            // FICHE, pas Saisie : PROC_MESIN modifie une mesure qui EXISTE (proc_mesin.md:19 « ID de la mesure a
            // modifier », :177 verrou avant toute modification, :211 MetierCreateAffaire = false ; titre de la fenetre
            // « Modification de mesure », :256). On la retrouve, on la verrouille, on passe en Saisie (:221-226).
            // Controle final du lot 1, 25/11/2026 : elle etait rangee en Saisie d'apres le menu, pas d'apres la fiche.
            // Lot 5 (26/11/2026) : lue et enregistree dans la base -- LecteurMesuresProvisoires.cs, EcrivainMesuresProvisoires.cs.
            Forme = FormeEcran.Fiche,
            Recherche = "Rechercher une mesure ou une instance…",
            // Le seul critere de l'etape de recherche V2 : OPE_MESURE_RECHERCHE.Designer.cs:80 (« Instance=*;Mesure=*; »).
            Criteres = ["N° de la mesure ou instance"],
            // Valider : le bouton du moteur (Processus), la fiche n'en nomme pas d'autre (:209 aucun DoVerifier ni DoSauve).
            Valider = "Valider",
            Etats = [.. EtatsEcran.Trois("À modifier", "En cours", "Modifiée"), new EtatEcran("EnAttente", "Verrouillée", "en-attente")],
            // Les types EXP* (expertise) a part, la distinction que fait OPE_MESURE.GetCodeEvePro (OPE_MESURE.cs:149).
            Groupes = ["Expertise", "Autre mesure"],
            Sections =
            [
                // Les champs de l'etape « Mesure » (ETP_MESURE) : OPE_MESURE.cs:45-63, titres de OPE_MESURE.Designer.cs:92-208.
                // N° de mesure et Ouverture en lecture seule (:91, :112) ; Type de mesure obligatoire (:100), liste des types
                // du greffe (TYPE_MESURE). Les quatre dates de rapport et de diligences ajoutent ou avancent un evenement de
                // procedure de la mesure, comme RIG v2 (OPE_MESURE.cs:95-212 : EcrivainMesuresProvisoires.cs, lot 16 du plan-0b5d53ce).
                // Verrou a l'ouverture ; s'il echoue, la mesure reste en lecture seule (proc_mesin.md:225, :228).
                Marche("Mesure", "Verrouillée à l'ouverture : tenue par un autre utilisateur, elle reste en lecture seule. N° de mesure et date d'ouverture ne se modifient pas ; le type de mesure est obligatoire. Une limite de dépôt (rapport, diligences) pose l'événement à venir de la mesure, ou avance sa date ; la limite du rapport déjà posée qui change ajoute une prorogation du jour. Un dépôt fait survenir l'événement à sa date. Chaque enregistrement crée la demande MESIN validée.", true,
                    "N° de mesure", Champ.Requis("Type de mesure"), Champ.Date("Ouverture"), Champ.Date("Classement sans suite"), Champ.Date("Caducité"),
                    Champ.Date("Limite de dépôt du rapport"), Champ.Date("Dépôt du rapport"), Champ.Date("Prévision de dépôt du rapport"),
                    Champ.Montant("Coût prévu de l'expertise"),
                    Champ.Date("Limite de dépôt de l'état des diligences"), Champ.Date("Dépôt de l'état des diligences"),
                    Champ.Zone("Informations")),
                // Parties : celles de l'instance de la mesure (proc_mesin.md:243-245). Demandeurs et defendeurs
                // obligatoires (Designer.cs:112 et :101) ; sans demandeur, une ligne vide est creee.
                Marche("Demandeurs", "Les demandeurs de l'instance de la mesure.", true,
                    Champ.Tableau("Demandeurs")),
                Marche("Défendeurs", "Les défendeurs de l'instance ; la liste reste vide s'il n'y en a pas.", true,
                    Champ.Tableau("Défendeurs")),
                Marche("Intervenants", "Les intervenants de l'instance ; la liste reste vide s'il n'y en a pas.", false,
                    Champ.Tableau("Intervenants")),
                // Deux etapes d'evenements, pas trois : les expires sont affiches avec les futurs (proc_mesin.md:247).
                Marche("Événements survenus", "Événements de procédure de la mesure déjà survenus.", false,
                    Champ.Tableau("Événements survenus")),
                Marche("Événements futurs et expirés", "Événements à venir, et ceux dont le délai est dépassé, dans la même liste.", false,
                    Champ.Tableau("Événements futurs et expirés")),
                // fix-ok: extension, pas un correctif (lot 16, plan-0b5d53ce, 04/12/2026) -- mesure : la Facturation et les quatre dates
                // etaient « non repris » ; EcrivainMesuresProvisoires.cs les ecrit (RIG_DEV : 2 947 demandes MESIN facturees, EXORD) et le
                // type de mesure, MetierObligatoire dans RIG v2 (OPE_MESURE.Designer.cs:100), est exige a l'ecran comme son refus l'exige.
                // Le type de facturation MESIN (PROC_MESIN.cs:143), ecrit par FacturationV2.cs (lot 16 du plan-0b5d53ce) : la mesure ne
                // calcule aucun article, l'agent les saisit (RIG_DEV : EXORD et sa composition) ; les champs de LecteurMesuresProvisoires.
                // Le mode Facturer ou Tarifer du tableau de facturation (ULTGroupRadioModeFactu, OPE_FACTU_GESTCOM.Designer.cs:157), vide :
                // le reglage MESIN du type de client ; « R » (RIG_DEV), RIG v2 exige le choix (DoVerifier, OPE_FACTU_GESTCOM.cs:947-957).
                Marche("Facturation", "Rien n'est facturé si l'étape reste vide. Pour facturer, saisissez les articles, un par ligne (« EXORD », l'ordonnance juge aux expertises, suivie de sa composition ; « code x quantité »), tarifés à la saisine de l'instance, et choisissez « Facturer » ou « Tarifer » (les frais sans facture, facturés plus tard) ; vide, le réglage MESIN du greffe décide, et s'il vaut « ne rien faire », le choix est exigé. Client à facturer : son abrégé ; vide, un demandeur de l'instance (son avocat d'abord). Encaissement : mode, montant (vide : le total), titre, banque, payeur. La facture porte le n° de la mesure en références.", false,
                    Champ.Liste("Mode de facturation", "Facturer", "Tarifer"),
                    "Client à facturer", "Client d'expédition", Champ.Zone("Articles"), "Mode de paiement", Champ.Montant("Montant encaissé"),
                    "N° de titre", "Banque", "Payeur"),
            ],
            Lignes =
            [
                Ligne("Alpha Services SARL c/ Bêta Industrie SAS", "Mesure du 02/03/2026 · instance 2026J00201", "Expertise", "AFaire"),
                Ligne("Gamma Conseil SARL c/ Delta Transports SAS", "Mesure du 03/03/2026 · instance 2026J00202", "Expertise", "EnCours", 0, 1),
                Ligne("Epsilon Habitat SARL c/ Zêta Commerce SAS", "Mesure du 05/03/2026 · instance 2026J00203", "Expertise", "Validee", 0, 1, 2, 4),
                Ligne("Êta Boulangerie SARL c/ Thêta Import SAS", "Mesure en référé du 06/03/2026", "Autre mesure", "AFaire"),
                Ligne("Iota Études SARL c/ Kappa Négoce SAS", "Mesure en référé du 09/03/2026 · verrouillée par un autre utilisateur", "Autre mesure", "EnAttente"),
                Ligne("Lambda Pêche SARL c/ Mu Logistique SAS", "Mesure en référé du 10/03/2026", "Autre mesure", "Validee", 0, 1, 2, 6),
                Ligne("Nu Paiement SAS c/ Xi Entrepôts SARL", "Mesure du 12/03/2026 · instance 2026J00207", "Expertise", "EnCours", 0),
            ],
        },

        // PROC_DAS (lot 5 du plan « RIG v3 100 % fonctionnel », 26/11/2026) : les etapes de PROC_DAS (ETP_RCS, puis ETP_DEPOT et
        // ses OPE_DEPOT / OPE_EVENEMENT / OPE_ACTE_DEPOSE, la facturation, ETP_RECLAM_REFUS : fiche proc_das.md:270-345), leurs
        // obligatoires MetierObligatoire (ultDateDepot :303, ultCboCodeEvenement :325, ultAbregePiece et ultDateActe :339).
        // Creer ecrit un depot VALIDE (EcrivainDepotsActes.cs) ; LecteurDepotsActes.cs lit les saisies.
        // fix-ok: mesure le 26/11/2026 (lot 5) -- les descripteurs des quatre depots n'avaient pas l'etape qui designe le dossier
        // ou la PC, sans laquelle RIG v2 ne valide rien, et DAS inversait ses articles de refus et de reclamation (fiche :224) ;
        // le banc des ecrans controle chaque marche et chaque etat lus contre ce descripteur.
        // fix-ok: extension, pas un correctif (lot 6 du plan-0b5d53ce, 03/12/2026) -- mesure : l'ecran n'avait qu'un evenement et un acte, ni
        // facture, ni refus, ni BODACC, ni editions (« Non repris ») ; EcrivainDepotsActes.cs les ecrit, ces champs sont ceux qu'il lit
        // (SaisiesLues), au mot pres. L'ordre des marches 0 a 5 est garde : LecteurDepotsActes.cs les lit par rang.
        new DescripteurEcran
        {
            Code = "PROC_DAS", Titre = "Dépôts d'actes RCS", Sujet = "dépôts d'actes",
            Forme = FormeEcran.Saisie,
            Recherche = "Rechercher un dossier RCS, un numéro de gestion, un acte…",
            Criteres = ["Dossier RCS ou non-inscrit", "Date de dépôt", "Type d'acte"],
            Valider = "Enregistrer le dépôt",
            Etats = [.. EtatsEcran.Trois("À saisir", "En cours", "Enregistré"), new EtatEcran("Rejetee", "Refusé", "rejetee")],
            Groupes = ["Dossier RCS", "Non-inscrit"],
            Marches =
            [
                Marche("Dossier", "Le dossier RCS par son numéro de gestion, ou le non-inscrit par son numéro : sans lui, rien ne se valide. Seuls les types B1, C1, D1, I1, A1, AC.", true,
                    Champ.Requis("N° de gestion ou de non-inscrit")),
                // La demande reprise (PROC_DAS._ChargerDonnees, PROC_DAS.cs:458-496) : celle d'un flux dematerialise (DEMAT_DAS) ou d'un depot en
                // reclamation, que RIG v2 ouvre depuis la liste des demandes ; « Numérisation manuelle » est la case de OPE_DEPOT en dematerialise.
                Marche("Dépôt", "Date de dépôt obligatoire, ni après le jour ni à plus d'un an ; la date d'arrivée est celle du jour si elle est vide (celle du flux pour un dépôt dématérialisé). Le numéro de dépôt suit le type RCS du dossier ; un nantissement ou une immatriculation est gratuit côté INPI d'office. « N° de la demande reprise » : la demande d'un dépôt dématérialisé (INPI, Infogreffe, annonceur) ou d'un dépôt en réclamation, sur ce dossier ; « Numérisation manuelle » imprime le bordereau d'un dépôt dématérialisé.", true,
                    Champ.Date("Date de dépôt").Requis(), Champ.Date("Date d'arrivée"), Champ.Case("Dépôt gratuit INPI"), "N° de la demande reprise",
                    Champ.Case("Numérisation manuelle")),
                Marche("Évènement RCS", "Code de l'évènement obligatoire, parmi ceux du type RCS du dossier. Un dépôt porte jusqu'à 99 évènements : les suivants dans « Autres évènements », un par ligne « CODE [jj/mm/aaaa] [texte] ». Jamais deux fois le même code, ni deux codes d'exercice, ni deux codes BODACC. Les bénéficiaires effectifs (BEN, BENH, BENM) se déposent dans « Dépôts bénéficiaires ».", true,
                    Champ.Requis("Code de l'évènement"), Champ.Date("Date d'effet"), "Texte", Champ.Zone("Autres évènements")),
                Marche("Actes déposés", "Pièce obligatoire et date d'acte obligatoire (sauf en refus ou réclamation). Un dépôt porte jusqu'à 99 actes : les suivants dans « Autres actes », un par ligne « PIÈCE jj/mm/aaaa [description] ».", true,
                    Champ.Requis("Pièce"), Champ.Date("Date de l'acte"), "Description", Champ.Zone("Autres actes")),
                Marche("Comptes annuels", "Pour un code qui modifie l'exercice : l'exercice non déposé se désigne par sa date de clôture (vide : un exercice neuf). NACO : cochez la non-approbation des comptes. PEEXE, PEXE, EXER : saisissez la nouvelle date de clôture (limites d'AGO et de dépôt recalculées, exercice dérogatoire pour PEXE et PEEXE).", false,
                    Champ.Date("Exercice clos le"), Champ.Date("Nouvelle date de clôture"), Champ.Case("Non-approbation des comptes")),
                // L'etape de RIG v2 (etpFactuGestcom) ecrite par la V3 : FacturationV2.cs (lot 3 du plan-0b5d53ce), branchee sur DAS au lot 6.
                // Lot 49 du plan-0b5d53ce (12/12/2026) : le mode « Tarifer » (ULTGroupRadioModeFactu, OPE_FACTU_GESTCOM.cs:449), et RIMPO.
                Marche("Facturation", "Un dépôt enregistré est toujours facturé : 21-RCDAS, la lettre, l'annonce BODACC et sa lettre, la taxe INPI (822) ou l'EIRL ; le rapport relatif à l'impôt sur les bénéfices (RIMPO) : 26-RIMPO et la taxe BODACC 836, sauf pour une demande de l'INPI dont l'INPI encaisse les frais. Client à facturer : son abrégé ; vide, celui du dernier dépôt facturé, sinon le siège avec son adresse. Articles saisis (un par ligne, « code » ou « code x quantité ») : ils remplacent les calculés. « Ajout frais refus » et « Ajout frais réclamation » ajoutent les refus et réclamations non facturés (21-RCDASRET, 21-RCDASREJ). Un refus est facturé si le greffe l'a réglé (DAS_GENERE_FACTURE_REFUS), sinon ses frais attendent le prochain dépôt. « Mode de facturation » : « Tarifer » écrit les articles sans facture ni édition de la facture (ils seront facturés plus tard). Un remboursement à un client qui n'est pas en compte imprime les éditions au greffe, si le greffe l'a réglé.", false,
                    "Client à facturer", "Client d'expédition", "Références client", "À l'attention de", "Courriel du client", Champ.Zone("Articles"), "Mode de paiement", Champ.Montant("Montant encaissé"),
                    "N° de titre", "Banque", "Payeur", Champ.Case("Ajout frais réclamation"), Champ.Case("Ajout frais refus"),
                    Champ.Liste("Mode de facturation", "Facturer", "Tarifer")),
                // L'etape partagee des depots (ReclamationRefusV2.cs, lot 5 du plan-0b5d53ce), au mot pres de ses champs.
                Marche("Réclamation ou refus", "Vide : le dépôt est enregistré. « Réclamer » ou « Refuser » : un motif du référentiel est obligatoire (son texte d'office, modifiable ; un « 9PAY… » exige le montant manquant), un motif ouvert à la réclamation ou au refus d'un dépôt d'actes ; la lettre de refus (et la facture si le greffe facture les refus) ou la lettre de réclamation part au client. Rien n'est numéroté comme dépôt. Réponse à une réclamation (demande reprise en réclamation) : la date de réception est obligatoire pour enregistrer le dépôt.", false,
                    Champ.Liste("Décision", "Réclamer", "Refuser"), "Code du motif", Champ.Zone("Motif"), Champ.Montant("Montant manquant"), Champ.Zone("Autres motifs"), Champ.Montant("Frais de réclamation"),
                    Champ.Date("Date de réception")),
                Marche("BODACC", "Une fusion, une scission ou un apport (PSCIS, PFUTR, PFUS, APAF, PTRAT) pose l'annonce BODACC du dépôt (le type BODACC du code, A0107 s'il n'en a pas ; oppositions selon le code) : la description des modifications est obligatoire. Le rapport relatif à l'impôt sur les bénéfices (RIMPO) pose une annonce sans catégorie ni oppositions ; vide, sa description prend l'avis de l'article R. 232-24 (ville du siège, SIREN, ville du greffe). Une demande de l'INPI dont l'INPI encaisse les frais BODACC a une annonce à coût nul.", false,
                    Champ.Zone("Description des modifications")),
                // Le tableau des editions de RIG v2 (PROC_DAS et ETP_DEPOT._DoGenererLesEditions), ecrit par EditionsRcsV2.cs.
                Marche("Éditions", "À l'enregistrement : la lettre d'envoi, la facture, le certificat de dépôt d'actes, le bordereau de numérisation si le greffe l'imprime et le Kbis d'un dossier, dans la file des éditions de RIG v2 ; au refus, la lettre de refus ; à la réclamation, la lettre de réclamation ; et, si le greffe les envoie en recommandé, la lettre recommandée (imprimé LRAR La Poste) au client d'expédition. Cochez « Sans … » pour en retirer une, comme dans le tableau des éditions de RIG v2.", false,
                    Champ.Case("Sans lettre d'envoi"), Champ.Case("Sans facture"), Champ.Case("Sans certificat de dépôt"),
                    Champ.Case("Sans bordereau de numérisation"), Champ.Case("Sans Kbis"), Champ.Case("Sans lettre de refus"),
                    Champ.Case("Sans lettre de réclamation"), Champ.Case("Sans lettre recommandée")),
            ],
            Lignes =
            [
                Ligne("Alpha Services SARL", "Dossier RCS 2026B00501 · dépôt du 02/03/2026", "Dossier RCS", "AFaire"),
                Ligne("Bêta Industrie SAS", "Dossier RCS 2026B00502 · dépôt du 03/03/2026", "Dossier RCS", "EnCours", 0, 1),
                Ligne("Gamma Conseil SARL", "Dossier RCS 2026B00503 · dépôt du 04/03/2026", "Dossier RCS", "Validee", 0, 1, 2, 3, 5),
                Ligne("Delta Transports SAS", "Dossier RCS 2026B00504 · refusé", "Dossier RCS", "Rejetee", 0),
                Ligne("Epsilon Habitat SARL", "Dossier RCS 2026B00505 · dépôt du 06/03/2026", "Dossier RCS", "EnCours", 0, 1, 2),
                Ligne("Zêta Commerce SAS", "Non-inscrit · dépôt du 09/03/2026", "Non-inscrit", "AFaire"),
                Ligne("Êta Boulangerie SARL", "Non-inscrit · dépôt du 10/03/2026", "Non-inscrit", "EnCours", 0, 1, 2, 3),
                Ligne("Thêta Import SAS", "Non-inscrit · dépôt du 11/03/2026", "Non-inscrit", "Validee", 0, 1, 2, 3, 5),
                Ligne("Iota Études SARL", "Dossier RCS 2026B00510 · dépôt du 12/03/2026", "Dossier RCS", "AFaire"),
            ],
        },

        new DescripteurEcran
        {
            Code = "PROC_DEP", Titre = "Dépôts d'événement PC", Sujet = "dépôts d'événement",
            Forme = FormeEcran.Saisie,
            Recherche = "Rechercher une procédure collective ou une prévention…",
            Criteres = ["Numéro de procédure", "Débiteur", "Date de l'événement"],
            Valider = "Enregistrer le dépôt",
            Etats = [.. EtatsEcran.Trois("À saisir", "En cours", "Enregistré"), new EtatEcran("EnAttente", "Verrouillée", "en-attente")],
            Groupes = ["Procédure collective", "Prévention"],
            Marches =
            [
                // Lot 5 (26/11/2026) : la PC par son numero, verrouillee (PROC_DEPPC.cs:41-58) ; codes avec depot PC
                // (ULT_COMBO_CODE_EVE_PRO.cs:79). Creer : EcrivainDepotsEvenementPc.cs ; la liste : LecteurDepotsEvenementPc.cs.
                Marche("Procédure", "Le numéro d'une procédure collective ou d'une prévention (dépôt sur prévention : facture au compte de la prévention, certificat de dépôt Prévention). Verrouillée pour la saisie : si un autre utilisateur la tient, elle s'ouvre en lecture seule.", true,
                    "Numéro de procédure"),
                Marche("Organes et dirigeants", "La grille des organes : un organe par ligne, sa fonction puis l'abrégé du mandataire ou du juge (« LIQ ABREGE », « JCT ABREGE », « ADJ ABREGE ASS » avec la mission d'un administrateur). « Organes ajoutés » : ils prennent leur mission à la date de l'événement ; « Fins de mission » : un organe en mission sur la procédure la termine à cette date. Une fonction inconnue, un mandataire ou un juge inactif passent le champ en rouge. « Dirigeants » : un dirigeant par ligne, « FONCTION ; CIVILITÉ ; NOM ; PRÉNOMS » (personne morale : « FONCTION ; PM ; DÉNOMINATION ; SIGLE »), puis « naissance=jj/mm/aaaa ; lieu=… ; département=… ; nationalité=… ; adresse=voie, code postal commune ; précision=… » au besoin (personne morale : « représentant=… »). « Dirigeants retirés » : un par ligne, PDIR (le premier) ou DIR2, DIR3… Une fonction ou une civilité inconnue, une naissance future, un lieu et un département qui ne s'accordent pas passent le champ en rouge.", false,
                    // Lot 37 du plan-0b5d53ce (08/12/2026) : les dirigeants (ETP_DIRIGEANTS_PC ; DepotsPcV2.DirigeantsAsync / EcrireDirigeantsAsync).
                    Champ.Zone("Organes ajoutés"), Champ.Zone("Fins de mission"), Champ.Zone("Dirigeants"), Champ.Zone("Dirigeants retirés")),
                // Lot 8 du plan-0b5d53ce (03/12/2026) : le certificat, l'evenement a venir automatique et la facture au compte PC
                // (DepotsPcV2.cs : CertificatPrevuAsync, FuturLieAsync, PreparerFactureAsync ; FacturationV2.cs pour les champs de facture).
                Marche("Événement survenu", "Un dépôt PC est obligatoire sur chaque événement survenu : seuls les codes avec dépôt PC sont proposés ; le numéro de dépôt est attribué à l'enregistrement. Le certificat de dépôt part dans la file des éditions quand la catégorie du dépôt le prévoit, toujours si l'événement a une pièce numérisée ; cochez « Sans certificat de dépôt » pour le retirer. Un code à mention pose son texte, la mention d'office au RCS et l'envoi Banque de France ; « Texte de la mention d'office » remplace le texte calculé (à saisir quand il reste à compléter). Un code à publicité JAL pose sa publicité : « Journal d'annonces légales » (à saisir quand plusieurs journaux sont actifs) et « Texte de la publicité JAL » qui remplace le texte calculé. Une pièce numérisée déposée par un organe : sa fonction (« LIQ », ou « LIQ ABRÉGÉ » s'ils sont plusieurs) dans « Déposant de la pièce numérisée », à qui le certificat est adressé ; vide, le certificat est un document interne. D'autres destinataires de la procédure (le débiteur « PC », un dirigeant « DIR », un créancier « CREAN »…) dans « Autres destinataires du certificat », un par ligne (« CODE/valeur » s'ils sont plusieurs) : chacun reçoit son certificat.", true,
                    "Code de l'événement", Champ.Date("Date"), "Catégorie de dépôt", Champ.Case("Sans certificat de dépôt"),
                    Champ.Zone("Texte de la mention d'office"), "Déposant de la pièce numérisée", Champ.Zone("Autres destinataires du certificat"),
                    "Journal d'annonces légales", Champ.Zone("Texte de la publicité JAL")),
                Marche("Événement à venir", "Créé tout seul à l'enregistrement quand le code de l'événement en prévoit un (son délai PC). Pour en ajouter à la main : un par ligne, son code puis sa date au plus tard (« 2RAP 15/06/2026 ») ; un code inconnu ou une ligne illisible passe le champ en rouge.", false,
                    Champ.Zone("Événement à venir")),
                Marche("Facturation", "Une procédure au forfait n'est pas facturée. Sinon, les articles de l'événement (selon ses conditions : hors forfait, salariés, organes…) au compte de la procédure, avec son tiers payeur ; un événement sans article n'est pas facturé. Client à facturer : vide, le compte PC ; Articles : saisis, un par ligne (« code » ou « code x quantité »), ils remplacent ceux de l'événement. Encaissement : le mode, le montant (vide : le total). « Sans facture » : comme le bouton Facturation relâché de RIG v2.", false,
                    Champ.Case("Sans facture"), "Client à facturer", "Client d'expédition", Champ.Zone("Articles"), "Mode de paiement",
                    Champ.Montant("Montant encaissé"), "N° de titre", "Banque", "Payeur"),
            ],
            Lignes =
            [
                Ligne("Alpha Services SARL", "Procédure 2026P00101 · dépôt du 02/03/2026", "Procédure collective", "AFaire"),
                Ligne("Bêta Industrie SAS", "Procédure 2026P00102 · dépôt du 03/03/2026", "Procédure collective", "EnCours", 0, 2),
                Ligne("Gamma Conseil SARL", "Procédure 2026P00103 · verrouillée par un autre utilisateur", "Procédure collective", "EnAttente"),
                Ligne("Delta Transports SAS", "Procédure 2026P00104 · enregistré le 05/03/2026", "Procédure collective", "Validee", 0, 2, 4),
                Ligne("Epsilon Habitat SARL", "Prévention 2026P00201 · dépôt du 06/03/2026", "Prévention", "AFaire"),
                Ligne("Zêta Commerce SAS", "Prévention 2026P00202 · dépôt du 09/03/2026", "Prévention", "EnCours", 0, 2),
                Ligne("Êta Boulangerie SARL", "Prévention 2026P00203 · enregistré le 10/03/2026", "Prévention", "Validee", 0, 2, 4),
            ],
        },

        new DescripteurEcran
        {
            Code = "PROC_DEPPCM", Titre = "Dépôts PC en masse", Sujet = "numéros de PC du lot",
            Forme = FormeEcran.Saisie,
            Recherche = "Rechercher un numéro de PC dans le lot…",
            Criteres = ["Numéro de PC", "Code événement", "Date de l'événement"],
            Valider = "Valider le dépôt",
            Etats = EtatsEcran.Trois("À saisir", "En cours", "Dépôt créé"),
            Groupes = ["Comptes annuels"],
            // Lot 8 du plan-0b5d53ce : chaque etape du lot de RIG v2 a sa PC, son evenement et sa date (ETP_DEPPCM) -- par ligne de la grille.
            // fix-ok: ajout, pas un correctif -- trois remplacements cibles des seuls descripteurs PROC_DEP et PROC_DEPPCM (champs de facture,
            // certificat, grille par lot) pour les gestes ajoutes au lot 8 ; aucun autre ecran de ce fichier partage n'est touche.
            ChampsParLigne = ["Numéro de PC › Numéro de PC", "Événement › Code événement", "Événement › Date", "Événement › Déposant de la pièce numérisée"],
            Marches =
            [
                Marche("Numéro de PC", "Obligatoire : une étape sans numéro bloque la validation (« PC manquante »).", true,
                    "Numéro de PC"),
                // Lot 5 (26/11/2026) : codes avec depot PC (ETP_DEPPCM.cs:49). Creer : EcrivainDepotsPcEnMasse.cs, une etape par geste.
                // Lot 37 du plan-0b5d53ce (08/12/2026) : la publicite JAL de l'evenement (ETP_DEPPCM.cs:50 ; DepotsPcV2.PubliciteJalAsync).
                Marche("Événement", "Code de l'événement (avec dépôt PC) et date. Le certificat de dépôt part dans la file des éditions quand la catégorie du dépôt le prévoit, toujours si l'événement a une pièce numérisée. Un code à publicité JAL pose sa publicité au texte calculé ; « Journal d'annonces légales » à saisir quand plusieurs journaux sont actifs.", true,
                    "Code événement", Champ.Date("Date"), "Catégorie de dépôt", Champ.Case("Sans certificat de dépôt"), "Déposant de la pièce numérisée",
                    "Journal d'annonces légales"),
                Marche("Doublon", "Même numéro, même code et même date déjà déposés : un avertissement dans le compte rendu, comme RIG v2.", false,
                    "Contrôle de doublon"),
                // Lot 8 du plan-0b5d53ce (03/12/2026) : la facture de chaque PC (OPE_FACTU_MASSE) et la liste LDEPPCM (DepotsPcV2.cs).
                Marche("Facturation", "Chaque PC hors forfait est facturée des articles de son événement, à son compte PC ; un événement sans article ne l'est pas. « Sans facture » : la case « Facturer » décochée de RIG v2.", false,
                    Champ.Case("Sans facture")),
                // Facultative a l'ecran : « Dépôt créé » est le RESULTAT de la validation (EcrivainDepotsPcEnMasse), rien a y saisir ;
                // obligatoire, elle bloquait Creer (la regle des gestes des jeux, tests/EcransGeneresCheck, 29/11/2026).
                Marche("Dépôt", "À la validation, la demande fille est créée et rattachée à la demande du lot ; le dépôt est numéroté ; la « Liste des dépôts PC crées » part dans la file des éditions. En mode par lot, chaque ligne a sa demande de lot.", false,
                    "Dépôt créé"),
            ],
            Lignes =
            [
                Ligne("Alpha Services SARL", "PC 2026P00301 · comptes annuels 2025 · 02/03/2026", "Comptes annuels", "AFaire"),
                Ligne("Bêta Industrie SAS", "PC 2026P00302 · comptes annuels 2025 · 02/03/2026", "Comptes annuels", "EnCours", 0, 1),
                Ligne("Gamma Conseil SARL", "PC 2026P00303 · comptes annuels 2025 · 03/03/2026", "Comptes annuels", "Validee", 0, 1, 3),
                Ligne("Delta Transports SAS", "PC 2026P00304 · comptes annuels 2025 · 03/03/2026", "Comptes annuels", "AFaire"),
                Ligne("Epsilon Habitat SARL", "PC 2026P00305 · comptes annuels 2025 · 04/03/2026", "Comptes annuels", "EnCours", 0),
                Ligne("Zêta Commerce SAS", "PC 2026P00306 · comptes annuels 2025 · 04/03/2026", "Comptes annuels", "Validee", 0, 1, 3),
                Ligne("Êta Boulangerie SARL", "PC 2026P00307 · comptes annuels 2025 · 05/03/2026", "Comptes annuels", "AFaire"),
                Ligne("Thêta Import SAS", "PC 2026P00308 · comptes annuels 2025 · 05/03/2026", "Comptes annuels", "EnCours", 0, 1),
            ],
        },

        new DescripteurEcran
        {
            Code = "PROC_DASBEN", Titre = "Dépôts bénéficiaires", Sujet = "dépôts de bénéficiaires effectifs",
            Forme = FormeEcran.Saisie,
            Recherche = "Rechercher une entreprise, un numéro de gestion…",
            Criteres = ["Entreprise (RCS ou non-inscrit)", "Date de dépôt", "Code événement"],
            Valider = "Enregistrer le dépôt",
            // Lot 49 du plan-0b5d53ce (12/12/2026) : le refus (etP_RECLAM_REFUS de PROC_DASBEN) donne l'etat « Refusé », comme le DAS.
            Etats = [.. EtatsEcran.Trois("À saisir", "En cours", "Enregistré"), new EtatEcran("Rejetee", "Refusé", "rejetee")],
            Groupes = ["Dossier RCS", "Non-inscrit"],
            // Lot 7 du plan-0b5d53ce (03/12/2026) : seules les saisies que lit EcrivainDepotsBeneficiaires.cs (SaisiesLues) -- la fiche de
            // l'entreprise et le numéro du dépôt de RIG v2 s'affichent sans se saisir ; les montants « Précédents refus / réclamations »
            // d'OPE_ACTES (lecture seule, OPE_ACTES.Designer.cs:98-105) passent par les cases « Ajout frais » de la facturation.
            Marches =
            [
                // Exigés : les six obligatoires que EcrivainDepotsBeneficiaires refuse vides -- rouges avant l'envoi (EcransGeneresCheck 9b).
                Marche("Entreprise", "Le dossier RCS par son numéro de gestion, ou le non-inscrit par son numéro.", true,
                    Champ.Requis("Entreprise")),
                // Obligatoires de OPE_ACTES.Designer.cs:80, :91, :135 et OPE_ACTE_DEPOSE.Designer.cs:69, :78 ; codes selon l'historique BEN
                // (OPE_ACTES.cs:33-55) ; dates contrôlées par OPE_ACTES.DoVerifier (:150-171).
                Marche("Actes", "Les dates et le code événement. Les codes proposés vont avec l'historique BEN du dossier : BENM si un BEN est déjà déposé, sinon BENH (immatriculé avant le 01/08/2017) ou BEN. Les dates d'arrivée et de dépôt ne dépassent pas le jour ; le dépôt date d'un an au plus ; une arrivée de plus de six mois est signalée.", true,
                    Champ.Date("Date d'arrivée").Requis(), Champ.Date("Date de dépôt").Requis(), Champ.Requis("Code événement")),
                Marche("Acte déposé", "L'acte (abrégé de pièce) et sa date.", true,
                    Champ.Requis("Acte"), Champ.Date("Date de l'acte").Requis()),
                // OPE_DEMAT et la reprise d'une demande venue du flux ACIS (PROC_DASBEN.cs:607-646) : EcrivainDepotsBeneficiaires.cs.
                Marche("Pièces", "Dépôt dématérialisé : le numéro de la demande arrivée par le flux (Infogreffe). Le dépôt valide alors CETTE demande, sur l'entreprise du flux, pour la réponse au portail ; la date d'arrivée reste à saisir (celle du flux) ; le traitement de la pièce (902) est facturé. « Numérisation manuelle » imprime le bordereau de numérisation.", false,
                    "Demande dématérialisée", Champ.Case("Numérisation manuelle")),
                // L'étape de RIG v2 (etP_FACTU_GESTCOM_DCA) écrite par FacturationV2.cs (lot 3), au mot près de ses champs.
                Marche("Facturation", "Un dépôt enregistré est facturé : BEN (18-BENIMM), BENH (18-BENHISTO et 822), BENM (18-BENMOD et 822), à la date d'arrivée. Client à facturer : son abrégé ; vide, celui du dernier dépôt de bénéficiaires facturé, sinon le siège. Articles : vides, ceux de RIG v2 ; saisis, un par ligne, ils les remplacent. Encaissement : le mode, le montant (vide : le total), le titre, la banque, le payeur. « Ajout frais refus » et « Ajout frais réclamation » ajoutent les refus et réclamations non facturés du dossier. « Mode de facturation » : « Tarifer » écrit les articles sans facture ni édition de la facture. Un refus est facturé si le greffe l'a réglé (DASBEN_GENERE_FACTURE_REFUS), sinon ses frais attendent le prochain dépôt. Une erreur met son champ en rouge, rien n'est enregistré.", false,
                    "Client à facturer", "Client d'expédition", Champ.Zone("Articles"), "Mode de paiement", Champ.Montant("Montant encaissé"),
                    "N° de titre", "Banque", "Payeur", Champ.Case("Ajout frais réclamation"), Champ.Case("Ajout frais refus"),
                    Champ.Liste("Mode de facturation", "Facturer", "Tarifer")),
                // L'etape partagee des depots (ReclamationRefusV2.cs) : etP_RECLAM_REFUS de PROC_DASBEN (lot 49 du plan-0b5d53ce).
                Marche("Réclamation ou refus", "Vide : le dépôt est enregistré. « Réclamer » ou « Refuser » : un motif du référentiel est obligatoire (son texte d'office, modifiable), un motif ouvert à la réclamation ou au refus d'un dépôt d'actes ; la lettre de refus (et la facture si le greffe facture les refus) ou la lettre de réclamation part au client, aussitôt. Rien n'est numéroté comme dépôt.", false,
                    Champ.Liste("Décision", "Réclamer", "Refuser"), "Code du motif", Champ.Zone("Motif"), Champ.Montant("Montant manquant"),
                    Champ.Date("Date de réception")),
                // Le tableau des éditions de RIG v2 (PROC_DASBEN._DoGenererLesEditions), écrit par EditionsRcsV2.cs (lot 4).
                Marche("Éditions", "À l'enregistrement, le dépôt met dans la file des éditions de RIG v2 : la lettre d'envoi, la facture, le certificat bénéficiaire effectif, le bordereau de numérisation si le greffe l'imprime, et le Kbis d'un dossier (RIG v2 recompose le Kbis XML en produisant cette édition). Au refus, la lettre de refus ; à la réclamation, la lettre de réclamation. Toutes sont produites d'office ; cochez « Sans … » pour en retirer une. Après l'enregistrement, la saisie repart vide pour un autre dépôt.", false,
                    Champ.Case("Sans lettre d'envoi"), Champ.Case("Sans facture"), Champ.Case("Sans certificat"),
                    Champ.Case("Sans bordereau de numérisation"), Champ.Case("Sans Kbis"), Champ.Case("Sans lettre de refus"),
                    Champ.Case("Sans lettre de réclamation")),
            ],
            Lignes =
            [
                Ligne("Alpha Services SARL", "Dossier RCS 2026B00601 · dépôt du 02/03/2026", "Dossier RCS", "AFaire"),
                Ligne("Bêta Industrie SAS", "Dossier RCS 2026B00602 · dépôt du 03/03/2026", "Dossier RCS", "EnCours", 0, 1),
                Ligne("Gamma Conseil SARL", "Dossier RCS 2026B00603 · dépôt du 04/03/2026", "Dossier RCS", "Validee", 0, 1, 2, 3, 5),
                Ligne("Delta Transports SAS", "Non-inscrit · dépôt du 05/03/2026", "Non-inscrit", "AFaire"),
                Ligne("Epsilon Habitat SARL", "Non-inscrit · dépôt du 06/03/2026", "Non-inscrit", "EnCours", 0, 1, 2),
                Ligne("Zêta Commerce SAS", "Non-inscrit · dépôt du 09/03/2026", "Non-inscrit", "Validee", 0, 1, 2, 3),
                Ligne("Êta Boulangerie SARL", "Dossier RCS 2026B00607 · dépôt du 10/03/2026", "Dossier RCS", "AFaire"),
            ],
        },
    ];

    private static MarcheEcran Marche(string titre, string consigne, bool obligatoire, params ChampEcran[] champs) =>
        new(titre, consigne, obligatoire, champs);

    private static LigneEcran Ligne(string nom, string precisions, string groupe, string etat, params int[] faites) =>
        new(nom, precisions, groupe, etat, faites);
}
