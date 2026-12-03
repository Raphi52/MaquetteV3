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
        // PROC_XAFF (lot 5 du plan « RIG v3 100 % fonctionnel », 26/11/2026) : FICHE, pas Saisie. Malgre son libelle de menu,
        // RIG v2 n'y cree pas d'instance : l'etape d'entree retrouve une instance EXISTANTE par son numero de role
        // (ETP_INSTANCE_RECHERCHE, MetierParamNumMetiers « Instance=JROP, JRIP, JRCT, JRPC, JRREF, JRJC, JRMDE, JRORC »,
        // PROC_XAFF.Designer.cs), la seule etape propre au PROC la corrige (ETP_CORRECT_INSTANCE, obligatoire), et
        // MetierCreateAffaire = false. La creation numerotee est dans PROC_IPE et PROC_CORDJRCS. LecteurNouvelleInstance.cs,
        // EcrivainNouvelleInstance.cs. fix-ok: mesure le 26/11/2026 (lot 5) -- OPE_INSTANCE_RECHERCHE.cs:155-180 ne fait que
        // charger une instance existante (txtNumeroMetier -> Instance.GetInstancesByNumRole) : la forme Saisie promettait une
        // creation que RIG v2 n'a pas ; IPE et CORDJRCS, eux, creent par l'etape Instance (OPE_INSTANCE.CallPrepSauve).
        new DescripteurEcran
        {
            Code = "PROC_XAFF", Titre = "Nouvelle instance", Sujet = "instances judiciaires",
            Forme = FormeEcran.Fiche,
            Recherche = "Rechercher une instance : numéro de rôle, nom courant…",
            // La recherche d'instance de RIG v2 (FormRechercheInstance.cs:425-426).
            Criteres = ["Numéro de rôle", "Nom courant"],
            Valider = "Valider",
            Etats = [.. EtatsEcran.Trois("À corriger", "En cours", "Corrigée"), new EtatEcran("EnAttente", "Verrouillée", "en-attente")],
            Groupes = ["Référé", "Fond"],
            Sections =
            [
                // OPE_CORRECT_INSTANCE.cs:33-43, titres et obligatoires de son Designer (:91-185). Code affaire, natures et acte se
                // lisent : leur revalidation contre le code affaire (:46-93) n'est pas reprise par la V3.
                Marche("Corriger l'instance", "Date d'enrôlement et date de saisine du tribunal obligatoires. Le code affaire, les natures et l'acte de saisine se lisent : RIG v2 les revalide contre les listes du code affaire, règle que la V3 ne reprend pas encore.", true,
                    "Numéro de rôle", "Code affaire", "Nature de l'affaire", "Nature particulière de l'affaire", "Acte de saisine",
                    Champ.Date("Date d'enrôlement"), Champ.Date("Date saisine tribunal"), Champ.Date("Date première audience"), "Nom courant",
                    Champ.Date("Date acte introductif"), "Délivrance de l'acte", Champ.Zone("Texte sur l'acte introductif")),
                // Les sous-listes que SetPhase charge (PROC_XAFF.cs:76-155) ; pas d'intervenant pour une IP (:97-103).
                Marche("Parties", "Demandeurs, défendeurs et intervenants de l'instance (pas d'intervenant pour une injonction de payer).", false,
                    Champ.Tableau("Demandeurs"), Champ.Tableau("Défendeurs"), Champ.Tableau("Intervenants")),
                Marche("Appels de l'affaire", "Les appels de l'affaire, par date d'audience.", false,
                    Champ.Tableau("Appels de l'affaire")),
                Marche("Décisions judiciaires", "Les décisions rendues ou prévues.", false,
                    Champ.Tableau("Décisions judiciaires")),
                Marche("Événements", "Événements survenus, puis futurs et expirés dans la même liste.", false,
                    Champ.Tableau("Événements survenus"), Champ.Tableau("Événements futurs et expirés")),
            ],
            Lignes =
            [
                Ligne("Alpha Services SARL # Bêta Industrie SAS", "Rôle 2026J00101 · enrôlée le 03/03/2026", "Fond", "AFaire"),
                Ligne("Gamma Conseil SARL # Delta Transports SAS", "Rôle 2026J00102 · enrôlée le 04/03/2026", "Fond", "Validee"),
                Ligne("Epsilon Habitat SARL # Zêta Commerce SAS", "Rôle 2026R00103 · bloquée par une autre demande", "Référé", "EnAttente"),
                Ligne("Êta Boulangerie SARL # Thêta Import SAS", "Rôle 2026R00104 · enrôlée le 06/03/2026", "Référé", "AFaire"),
                Ligne("Iota Études SARL # Kappa Négoce SAS", "Rôle 2026IP00105 · enrôlée le 07/03/2026", "Fond", "AFaire"),
                Ligne("Lambda Pêche SARL # Mu Logistique SAS", "Rôle 2026J00106 · enrôlée le 09/03/2026", "Fond", "Validee"),
            ],
        },

        // PROC_NF (lot 5 du plan « RIG v3 100 % fonctionnel », 26/11/2026) : OUVRE la procedure collective d'une INSTANCE existante
        // (MetierBase = Instance, PROC_NF.cs:18 ; titre « Création d'une PC », FORM_NF.Designer.cs:53). L'instance se designe par son
        // numero de role, series JRCT et JRPC, sans PC rattachee (etape de recherche, PROC_NF.Designer.cs:303-305) ; la PC prend le
        // debiteur de l'instance (PROC_NF.cs:73-77). Etapes obligatoires de PROC_NF.Designer.cs : Instance (:270), Demandeurs (:259),
        // Défendeurs (:248) -- ces deux-la, RIG v2 les remplit avec les parties de l'instance (PROC_NF.cs:83-94) ; le nom de
        // l'affaire de l'etape PC (OPE_PROCEDURE_COLLECTIVE.Designer.cs:185). Creer : EcrivainNouvellesFormalites.cs ; la liste :
        // LecteurNouvellesFormalites.cs (demandes NF).
        new DescripteurEcran
        {
            Code = "PROC_NF", Titre = "Nouvelle formalite", Sujet = "procédures collectives",
            Forme = FormeEcran.Saisie,
            Recherche = "Rechercher une instance, une procédure…",
            Criteres = ["Numéro de rôle", "Numéro de PC"],
            Valider = "Ouvrir la procédure",
            Etats = EtatsEcran.Trois("À ouvrir", "En cours", "Ouverte"),
            Groupes = ["Nouvelle formalité (NF)"],
            Marches =
            [
                Marche("Instance", "L'instance des séries JRCT ou JRPC, par son numéro de rôle ; une instance qui a déjà une procédure collective est refusée, une instance tenue par une autre demande reste en lecture seule. La procédure prend le débiteur de l'instance : son dossier RCS, ou son non-inscrit à défaut.", true,
                    "Numéro de rôle"),
                Marche("Procédure collective", "Le nom de l'affaire est obligatoire. La date du jugement donne l'année du numéro de PC attribué à l'enregistrement ; sans date, la procédure s'ouvre sans numéro, comme dans RIG v2.", true,
                    "Nom de l'affaire",
                    Champ.Liste("Nature", "Ouverture (redressement ou liquidation)", "Sauvegarde", "Rétablissement professionnel", "Traitement de sortie de crise"),
                    Champ.Date("Date du jugement")),
                Marche("Parties de l'instance", "Demandeurs, défendeurs et intervenants : RIG v2 les reprend de l'instance (pas d'intervenant pour une injonction ni une ordonnance RCS). La V3 ne les modifie pas ici.", false,
                    "Demandeurs", "Défendeurs", "Intervenants"),
                Marche("Instance : suite", "Appels, décision, chef de demande et événements de l'instance. Non repris par la V3.", false,
                    "Appels", "Décision", "Chef de demande", "Événements"),
                Marche("Organes et dirigeants", "Organes, dirigeants, établissements et chiffres de la procédure. Non repris par la V3.", false,
                    "Organes de procédure", "Dirigeants", "Établissements", "Chiffres"),
                Marche("Note", "N'apparaît que si la procédure a une note.", false,
                    "Note sur la procédure"),
                Marche("Facturation", "Articles NF, sauf procédure au forfait. Non reprise par la V3.", false,
                    Champ.Tableau("Articles")),
            ],
            Lignes =
            [
                Ligne("Alpha Services SARL # Bêta Industrie SAS", "Instance 2026J00101 · PC 2026RJ0101", "Nouvelle formalité (NF)", "Validee", 0, 1),
                Ligne("Gamma Conseil SARL # Delta Transports SAS", "Instance 2026J00102 · interrompue", "Nouvelle formalité (NF)", "EnCours", 0),
                Ligne("Epsilon Habitat SARL # Zêta Commerce SAS", "Instance 2026J00103 · PC sans numéro", "Nouvelle formalité (NF)", "Validee", 0, 1),
                Ligne("Demande D2633000104", "demande D2633000104", "Nouvelle formalité (NF)", "AFaire"),
                Ligne("Êta Boulangerie SARL # Thêta Import SAS", "Instance 2026J00105 · PC 2026RJ0105", "Nouvelle formalité (NF)", "Validee", 0, 1),
                Ligne("Iota Études SARL # Kappa Négoce SAS", "Instance 2026J00106", "Nouvelle formalité (NF)", "EnCours", 0),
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
                    "Débiteur", "Nom de l'affaire",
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

        // PROC_IPE (lot 5 du plan « RIG v3 100 % fonctionnel », 26/11/2026) : les etapes de PROC_IPE.Designer.cs:26-37, leurs
        // champs obligatoires lus dans leurs Designer (OPE_INSTANCE, OPE_PARTIE : MetierObligatoire). Creer ecrit l'instance
        // NUMEROTEE, ses deux parties et sa demande, laissee interrompue : decision, facture et editions restent a RIG v2
        // (EcrivainInjonctionsDePayer.cs, qui les nomme). LecteurInjonctionsDePayer.cs lit les saisies.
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
            Marches =
            [
                // ETP_INSTANCE obligatoire (PROC_IPE.Designer.cs:111-120) ; codes affaire de type IP (OPE_INSTANCE.cs:1663-1664) ;
                // enrolement = maintenant (PROC_IPE.cs:155).
                Marche("Instance", "Codes affaire d'injonction de payer (type IP). La date d'enrôlement est celle du jour ; le numéro de rôle et le répertoire général sont attribués à la création. La date de l'acte n'est pas saisie pour une assignation.", true,
                    "Code affaire", "Nature affaire", "Nature particulière de l'affaire", "Acte de saisine", Champ.Date("Date de l'acte"),
                    Champ.Date("Saisine tribunal"), "Note sur l'affaire"),
                // ETP_DEMANDEUR / ETP_DEFENDEUR obligatoires (:87-107), un de chaque a la creation (PROC_IPE.cs:158-168).
                Marche("Demandeur", "Un demandeur à la création ; civilité et désignation obligatoires.", true,
                    "Civilité", "Désignation", "N° de Siren"),
                Marche("Défendeur", "Un défendeur à la création ; civilité et désignation obligatoires.", true,
                    "Civilité", "Désignation", "N° de Siren"),
                // ETP_PREP_DECISION obligatoire (:77-83) : non ecrite par la V3, la demande reste interrompue.
                Marche("Décision", "Décision préparée dès la saisie dans RIG v2 (type, avant dire droit, ressort, contradictoire, exécution provisoire). Non reprise par la V3 : la demande reste interrompue, à reprendre dans RIG v2.", true,
                    Champ.Tableau("Décision préparée")),
                // Etape unique (PROC_IPE.Designer.cs:63-72).
                Marche("Chef de demande", "Étape unique : un seul chef de demande.", false,
                    Champ.Tableau("Chef de demande")),
                Marche("Événements survenus", "Événements de l'instance.", false,
                    Champ.Tableau("Événements survenus")),
                Marche("Facturation", "IPREQ, puis IPREQSUP par partie facturée au-delà de la première. Non reprise par la V3.", false,
                    Champ.Tableau("Articles IPREQ et IPREQSUP")),
                Marche("Réclamation ou refus", "IPREQREFUS pour une ordonnance de refus, JRECLAM par réclamation attendue.", false,
                    Champ.Tableau("IPREQREFUS et JRECLAM")),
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
                // du greffe (TYPE_MESURE). Les quatre dates de rapport et de diligences ajoutent un evenement de procedure dans
                // RIG v2 (OPE_MESURE.cs:95-142) : en lecture dans la V3, qui ne reprend pas encore cette regle.
                // Verrou a l'ouverture ; s'il echoue, la mesure reste en lecture seule (proc_mesin.md:225, :228).
                Marche("Mesure", "Verrouillée à l'ouverture : tenue par un autre utilisateur, elle reste en lecture seule. N° de mesure et date d'ouverture ne se modifient pas ; le type de mesure est obligatoire. Les dates de rapport et de diligences se lisent : dans RIG v2 elles ajoutent un événement de procédure, règle que la V3 ne reprend pas encore.", true,
                    "N° de mesure", "Type de mesure", Champ.Date("Ouverture"), Champ.Date("Classement sans suite"), Champ.Date("Caducité"),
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
                // Le type de facturation MESIN, fixe dans le code (proc_mesin.md:248) : non lu par la V3.
                Marche("Facturation", "Les articles des mesures provisoires (type de facturation MESIN). Non repris par la V3.", false,
                    Champ.Tableau("Articles MESIN")),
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

        // PROC_JOIN (lot 4 du plan « RIG v3 100 % fonctionnel », 26/11/2026) : aligne sur le « Detail OPE » de proc_join.md, qui
        // fait foi -- l'objet est la MERE (PROC_JOIN.cs:13), la fille se designe par son numero de role, UNE a la fois ; le lien
        // est porte par la fille (INSTN_ID_INSTN_INSTANCE_PRINCIPA, date et type de jonction). Il n'y a ni evenement JONCTION ni
        // controle de greffe (la fiche d'origine les inventait). LecteurJonctions.cs, EcrivainJonctions.cs.
        new DescripteurEcran
        {
            Code = "PROC_JOIN", Titre = "Jonction d'instances", Sujet = "jonctions d'instances",
            Forme = FormeEcran.Operation,
            Recherche = "Rechercher l'instance mère : numéro de rôle, nom courant…",
            // La recherche d'instance de RIG v2 (FormRechercheInstance.cs:425-426).
            Criteres = ["Numéro de rôle", "Nom courant"],
            Valider = "Enregistrer la jonction",
            // Une mere tenue par une autre demande n'entre pas en saisie (instance.Lock, PROC_JOIN.cs:49). « En cours » et « Jointe »
            // n'ont pas de ligne : le lien est porte par la fille, la mere reste « Libre ».
            Etats = [.. EtatsEcran.Trois("Libre", "En cours", "Jointe"), new EtatEcran("EnAttente", "Verrouillée", "en-attente")],
            Groupes = ["Instance principale", "Instance jointe", "Sans jonction"],
            Sections =
            [
                // OPE_RECAP_INST.cs:27-39.
                Marche("Instance mère", "L'instance cochée est la mère : elle n'est jamais modifiée, seule la fille porte le lien.", false,
                    Champ.Tableau("Récapitulatif de la mère")),
                // OPE_JONCTION_FILLES.cs:53-77 (la fille par son numero), :84-116 (deja jointe, boucle), :163-195 (les dates) ;
                // types : table TYPE_JONCTION (RIG_DEV, ULT_COMBO_TYPE_JONCTION).
                Marche("Instance fille", "La fille se désigne par son numéro de rôle. La date de jonction est obligatoire, jamais avant la date de l'acte de la fille ni de la mère. Une instance ne se joint ni à elle-même, ni deux fois, ni en boucle.", true,
                    "Numéro de rôle de la fille",
                    Champ.Liste("Type de jonction", "Jonction complète", "Jonction double enrolement", "Jonction informations et documents",
                        "Jonction LOIP", "dupliquer les parties sans joindre", "Jonction de rapprochement", "Jonction de rapprochement plumitif"),
                    Champ.Date("Date de jonction")),
                // BtnDisjoindre, OPE_JONCTION_FILLES.cs:141-146, :156-159.
                Marche("Disjonction", "Détache de la mère la fille dont le numéro est saisi : son lien, sa date et son type de jonction sont effacés.", false,
                    Champ.Case("Disjoindre la fille")),
                // Les filles que SetPhase pre-charge (PROC_JOIN.cs:71-72).
                Marche("Instances jointes", "Les filles déjà jointes à cette mère, avec leur type et leur date de jonction.", false,
                    Champ.Tableau("Filles jointes")),
            ],
            Lignes =
            [
                Ligne("Alpha Services SARL c/ Bêta Industrie SAS", "Rôle 2026J00301 · 2 instances jointes", "Instance principale", "AFaire"),
                Ligne("Gamma Conseil SARL c/ Delta Transports SAS", "Rôle 2026J00311 · jointe à 2026J00301", "Instance jointe", "AFaire"),
                Ligne("Epsilon Habitat SARL c/ Zêta Commerce SAS", "Rôle 2026J00312 · jointe à 2026J00301", "Instance jointe", "AFaire"),
                Ligne("Êta Boulangerie SARL c/ Thêta Import SAS", "Rôle 2026J00321", "Sans jonction", "AFaire"),
                Ligne("Iota Études SARL c/ Kappa Négoce SAS", "Rôle 2026J00322 · bloquée par une autre demande", "Sans jonction", "EnAttente"),
                Ligne("Lambda Pêche SARL c/ Mu Logistique SAS", "Rôle 2026J00331 · 1 instance jointe", "Instance principale", "AFaire"),
                Ligne("Nu Paiement SAS c/ Xi Entrepôts SARL", "Rôle 2026J00332 · jointe à 2026J00331", "Instance jointe", "AFaire"),
            ],
        },

        new DescripteurEcran
        {
            Code = "PROC_CORDJRCS", Titre = "Ordonnance d'enrolement", Sujet = "ordonnances d'enrôlement",
            Forme = FormeEcran.Saisie,
            Recherche = "Rechercher un dossier RCS, un non-inscrit, un code affaire…",
            Criteres = ["Dossier RCS ou non-inscrit", "Code affaire", "Date de saisine"],
            Valider = "Enregistrer l'ordonnance",
            Etats = EtatsEcran.Trois("À rédiger", "En cours", "Enregistrée"),
            Groupes = ["Enrôlement sur requête", "Refus", "Réclamation"],
            // Lot 5 du plan « RIG v3 100 % fonctionnel » (26/11/2026) : les etapes de PROC_CORDJRCS.DoInitObject (fiche
            // proc_cordjrcs.md, Detail OPE :254-279) et les obligatoires de leurs Designer (OPE_INSTANCE, OPE_PARTIE). Creer ecrit
            // l'instance NUMEROTEE, ses deux parties et sa demande, laissee interrompue (EcrivainOrdonnancesEnrolement.cs).
            Marches =
            [
                // Codes affaire de type RC (OPE_INSTANCE.cs:1649-1650) ; enrolement = maintenant (PROC_CORDJRCS.cs:214) ; troncature
                // automatique des champs trop longs (Instance.TronquageAuto, :183).
                Marche("Instance", "Codes affaire des ordonnances RCS (type RC). La date d'enrôlement est celle du jour ; le numéro de rôle est attribué à la création. Les champs trop longs sont tronqués.", true,
                    "Code affaire", "Nature affaire", "Nature particulière de l'affaire", "Acte de saisine", Champ.Date("Date de l'acte"),
                    Champ.Date("Saisine tribunal"), "Note sur l'affaire"),
                Marche("Demandeur", "Partie créée à l'ouverture ; civilité et désignation obligatoires.", true,
                    "Civilité", "Désignation", "N° de Siren"),
                Marche("Défendeur", "Partie créée à l'ouverture ; civilité et désignation obligatoires.", true,
                    "Civilité", "Désignation", "N° de Siren"),
                Marche("Décision", "La décision judiciaire est créée à la validation ; le dossier RCS ou le non-inscrit est mis à jour. Non reprise par la V3 : la demande reste interrompue, à reprendre dans RIG v2.", true,
                    Champ.Tableau("Décision")),
                Marche("Chef de demande", "Qualification juridique de la demande.", false,
                    Champ.Tableau("Chef de demande")),
                Marche("Facturation", "Préfixe d'émolument selon la date de saisine (origine, 16-, 18-). Les articles 801 et 806 sont des frais postaux, pas des émoluments. Non reprise par la V3.", false,
                    Champ.Tableau("Émoluments et frais postaux")),
            ],
            Lignes =
            [
                Ligne("Alpha Services SARL # Bêta Industrie SAS", "Demande D2600000401 · saisine du 02/03/2026", "Enrôlement sur requête", "AFaire"),
                Ligne("Gamma Conseil SARL # Delta Transports SAS", "Rôle 2026RC00402 · saisine du 04/03/2026 · interrompue", "Enrôlement sur requête", "EnCours", 0, 1, 2),
                Ligne("Epsilon Habitat SARL # Zêta Commerce SAS", "Rôle 2026RC00403 · saisine du 05/03/2026", "Enrôlement sur requête", "Validee", 0, 1, 2, 3),
                Ligne("Êta Boulangerie SARL # Thêta Import SAS", "Rôle 2026RC00404 · saisine du 06/03/2026", "Refus", "Validee", 0, 1, 2, 3),
                Ligne("Iota Études SARL # Kappa Négoce SAS", "Rôle 2026RC00405 · saisine du 09/03/2026", "Réclamation", "EnCours", 0, 1),
                Ligne("Lambda Pêche SARL # Mu Logistique SAS", "Rôle 2026RC00406 · saisine du 10/03/2026", "Enrôlement sur requête", "Validee", 0, 1, 2, 3),
            ],
        },

        // PROC_DAS (lot 5 du plan « RIG v3 100 % fonctionnel », 26/11/2026) : les etapes de PROC_DAS (ETP_RCS, puis ETP_DEPOT et
        // ses OPE_DEPOT / OPE_EVENEMENT / OPE_ACTE_DEPOSE, la facturation, ETP_RECLAM_REFUS : fiche proc_das.md:270-345), leurs
        // obligatoires MetierObligatoire (ultDateDepot :303, ultCboCodeEvenement :325, ultAbregePiece et ultDateActe :339).
        // Creer ecrit un depot VALIDE (EcrivainDepotsActes.cs) ; LecteurDepotsActes.cs lit les saisies.
        // fix-ok: mesure le 26/11/2026 (lot 5) -- les descripteurs des quatre depots n'avaient pas l'etape qui designe le dossier
        // ou la PC, sans laquelle RIG v2 ne valide rien, et DAS inversait ses articles de refus et de reclamation (fiche :224) ;
        // le banc des ecrans controle chaque marche et chaque etat lus contre ce descripteur.
        new DescripteurEcran
        {
            Code = "PROC_DAS", Titre = "Depots d'actes RCS", Sujet = "dépôts d'actes",
            Forme = FormeEcran.Saisie,
            Recherche = "Rechercher un dossier RCS, un numéro de gestion, un acte…",
            Criteres = ["Dossier RCS ou non-inscrit", "Date de dépôt", "Type d'acte"],
            Valider = "Enregistrer le dépôt",
            Etats = [.. EtatsEcran.Trois("À saisir", "En cours", "Enregistré"), new EtatEcran("Rejetee", "Refusé", "rejetee")],
            Groupes = ["Dossier RCS", "Non-inscrit"],
            Marches =
            [
                Marche("Dossier", "Le dossier RCS par son numéro de gestion, ou le non-inscrit par son numéro : sans lui, rien ne se valide.", true,
                    "N° de gestion ou de non-inscrit"),
                Marche("Dépôt", "Date de dépôt obligatoire ; la date d'arrivée est celle du jour si elle est vide. Le numéro de dépôt suit le type RCS du dossier.", true,
                    Champ.Date("Date de dépôt"), Champ.Date("Date d'arrivée"), Champ.Case("Dépôt gratuit INPI")),
                Marche("Évènement RCS", "Code de l'évènement obligatoire. Un code qui modifie l'exercice social (NACO, PEEXE, PEXE, EXER) reste à RIG v2.", true,
                    "Code de l'évènement", Champ.Date("Date d'effet"), "Texte"),
                Marche("Actes déposés", "Pièce obligatoire et date d'acte obligatoire.", true,
                    "Pièce", Champ.Date("Date de l'acte"), "Description"),
                Marche("Comptes annuels", "Selon l'évènement : la case de non-approbation des comptes doit être cochée, ou la date de clôture modifiée. Non repris par la V3.", false,
                    Champ.Case("Non-approbation des comptes"), Champ.Date("Date de clôture")),
                Marche("Facturation", "Articles du dépôt ; un refus (21-RCDASRET) ou une réclamation (21-RCDASREJ) non facturés sont repris. Non reprise par la V3 : le dépôt est validé sans facture.", true,
                    Champ.Tableau("Articles de facturation")),
                Marche("Refus ou réclamation", "La lettre de refus ou la lettre de réclamation est éditée selon le cas.", false,
                    "Lettre de refus", "Lettre de réclamation"),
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
            Code = "PROC_DEP", Titre = "Depots d'evenement PC", Sujet = "dépôts d'événement",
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
                Marche("Organes et dirigeants", "La grille des organes : un organe par ligne, sa fonction puis l'abrégé du mandataire ou du juge (« LIQ ABREGE », « JCT ABREGE », « ADJ ABREGE ASS » avec la mission d'un administrateur). « Organes ajoutés » : ils prennent leur mission à la date de l'événement ; « Fins de mission » : un organe en mission sur la procédure la termine à cette date. Une fonction inconnue, un mandataire ou un juge inactif passent le champ en rouge. La saisie des dirigeants n'est pas reprise par la V3.", false,
                    Champ.Zone("Organes ajoutés"), Champ.Zone("Fins de mission"), "Dirigeants"),
                // Lot 8 du plan-0b5d53ce (03/12/2026) : le certificat, l'evenement a venir automatique et la facture au compte PC
                // (DepotsPcV2.cs : CertificatPrevuAsync, FuturLieAsync, PreparerFactureAsync ; FacturationV2.cs pour les champs de facture).
                Marche("Événement survenu", "Un dépôt PC est obligatoire sur chaque événement survenu : seuls les codes avec dépôt PC sont proposés ; le numéro de dépôt est attribué à l'enregistrement. Le certificat de dépôt part dans la file des éditions quand la catégorie du dépôt le prévoit, toujours si l'événement a une pièce numérisée ; cochez « Sans certificat de dépôt » pour le retirer. Un code à mention pose son texte, la mention d'office au RCS et l'envoi Banque de France ; « Texte de la mention d'office » remplace le texte calculé (à saisir quand il reste à compléter). Une pièce numérisée déposée par un organe : sa fonction (« LIQ », ou « LIQ ABRÉGÉ » s'ils sont plusieurs) dans « Déposant de la pièce numérisée », à qui le certificat est adressé ; vide, le certificat est un document interne.", true,
                    "Code de l'événement", Champ.Date("Date"), "Catégorie de dépôt", Champ.Case("Sans certificat de dépôt"),
                    Champ.Zone("Texte de la mention d'office"), "Déposant de la pièce numérisée"),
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
            Code = "PROC_DEPPCM", Titre = "Depots PC en masse", Sujet = "numéros de PC du lot",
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
                Marche("Événement", "Code de l'événement (avec dépôt PC) et date. Le certificat de dépôt part dans la file des éditions quand la catégorie du dépôt le prévoit, toujours si l'événement a une pièce numérisée.", true,
                    "Code événement", Champ.Date("Date"), "Catégorie de dépôt", Champ.Case("Sans certificat de dépôt"), "Déposant de la pièce numérisée"),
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
            Code = "PROC_DASBEN", Titre = "Depots beneficiaires", Sujet = "dépôts de bénéficiaires effectifs",
            Forme = FormeEcran.Saisie,
            Recherche = "Rechercher une entreprise, un numéro de gestion…",
            Criteres = ["Entreprise (RCS ou non-inscrit)", "Date de dépôt", "Code événement"],
            Valider = "Enregistrer le dépôt",
            Etats = EtatsEcran.Trois("À saisir", "En cours", "Enregistré"),
            Groupes = ["Dossier RCS", "Non-inscrit"],
            Marches =
            [
                Marche("Entreprise", "Recherche de l'entreprise : elle doit être éligible (dossier RCS ou non-inscrit). Sa fiche s'affiche ensuite en lecture seule.", true,
                    "Entreprise", "Mode"),
                Marche("Fiche entreprise", "Identité et adresse, en lecture seule.", false,
                    "Identité", "Adresse"),
                // Lot 5 (26/11/2026) : obligatoires de OPE_ACTES.Designer.cs:80, :91, :135 et OPE_ACTE_DEPOSE.Designer.cs:69, :78 ;
                // codes selon l'historique BEN (OPE_ACTES.cs:33-55). Creer : EcrivainDepotsBeneficiaires.cs.
                Marche("Actes", "Dates, code événement et montants. Les codes proposés vont avec l'historique BEN du dossier : BENM si un BEN est déjà déposé, sinon BENH (immatriculé avant le 01/08/2017) ou BEN. Le montant va à la facture, non reprise par la V3.", true,
                    Champ.Date("Date d'arrivée"), Champ.Date("Date de dépôt"), "Code événement", Champ.Montant("Montant")),
                Marche("Acte déposé", "L'acte et sa date.", true,
                    "Acte", Champ.Date("Date de l'acte")),
                Marche("Pièces", "Pièces dématérialisées, rattachées au dépôt.", false,
                    "Pièces"),
                Marche("Numérotation", "Numéro attribué à la validation ; la saisie repart ensuite pour un autre dépôt.", false,
                    "Numéro"),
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
