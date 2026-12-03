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
                Marche("Procédure", "Saisie de la procédure, marquée extérieure. Le débiteur est un dossier RCS ou un non-inscrit. La date du jugement donne l'année du numéro attribué à l'enregistrement ; sans date, la procédure s'enregistre sans numéro, comme dans RIG v2. En mode prévention, c'est l'étape prévention qui s'ouvre (reste à RIG v2).", true,
                    "Débiteur", "Nom de l'affaire",
                    Champ.Liste("Nature", "Ouverture (redressement ou liquidation)", "Sauvegarde", "Rétablissement professionnel", "Traitement de sortie de crise"),
                    Champ.Date("Date du jugement"), "Juridiction extérieure"),
                Marche("Établissement", "Établissement de la procédure.", false,
                    "Établissement principal"),
                Marche("Organes", "Organes de la procédure.", false,
                    "Administrateur", "Mandataire", "Juge-commissaire"),
                Marche("Dirigeants", "Dirigeants de la procédure.", false,
                    "Dirigeant", "Qualité"),
                Marche("Chiffres", "Chiffres économiques de la procédure.", false,
                    "Chiffre d'affaires", "Effectif"),
                Marche("Événements", "Événements survenus, puis événements à venir.", false,
                    "Événements survenus", "Événements à venir"),
                Marche("Notification CFEC", "Notification dématérialisée, visible seulement pour une notification reçue. Acceptée, elle ouvre la suite ; refusée, elle fait refuser la demande et seule cette étape reste visible. La V3 ne reçoit pas les notifications CFEC.", false,
                    "Accepter", "Refuser"),
                Marche("Facturation", "Facturation de la procédure, selon son paramètre. Non reprise par la V3.", true,
                    Champ.Tableau("Articles")),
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
                // ETP_TRIBUNAL_DIGITAL (OPE_TRIBUNAL_DIGITAL.cs:78-96) : la reponse posee pour le flux EDI TRID de RIG v2.
                Marche("Tribunal digital", "Pour une requête reçue du tribunal digital : Accepter (par défaut) ou Refuser, avec le type et le motif du rejet. La réponse est posée pour le flux Tribunal digital de RIG v2, qui l'envoie.", false,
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
                Marche("Procédure", "Verrouillée pour la saisie : si un autre utilisateur la tient, elle s'ouvre en lecture seule. Le dépôt sur une prévention reste à RIG v2.", true,
                    "Numéro de procédure"),
                Marche("Organes et dirigeants", "Organes de la procédure et dirigeants.", false,
                    "Organes", "Dirigeants"),
                Marche("Événement survenu", "Un dépôt PC est obligatoire sur chaque événement survenu : seuls les codes avec dépôt PC sont proposés ; le numéro de dépôt est attribué à l'enregistrement.", true,
                    "Code de l'événement", Champ.Date("Date")),
                Marche("Événement à venir", "Ce qui doit encore se passer, selon le calendrier.", false,
                    "Événement à venir"),
                Marche("Facturation", "Forfait selon le paramètre de la procédure. Une prévention est toujours gratuite. Non reprise par la V3.", true,
                    Champ.Tableau("Articles")),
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
            Marches =
            [
                Marche("Numéro de PC", "Obligatoire : une étape sans numéro bloque la validation (« PC manquante »).", true,
                    "Numéro de PC"),
                // Lot 5 (26/11/2026) : codes avec depot PC (ETP_DEPPCM.cs:49). Creer : EcrivainDepotsPcEnMasse.cs, une etape par geste.
                Marche("Événement", "Code de l'événement (avec dépôt PC) et date.", true,
                    "Code événement", Champ.Date("Date")),
                Marche("Doublon", "Même numéro, même code et même date entre deux étapes du lot : refusé à la validation.", false,
                    "Contrôle de doublon"),
                // Facultative a l'ecran : « Dépôt créé » est le RESULTAT de la validation (EcrivainDepotsPcEnMasse), rien a y saisir ;
                // obligatoire, elle bloquait Creer (la regle des gestes des jeux, tests/EcransGeneresCheck, 29/11/2026).
                Marche("Dépôt", "À la validation, la demande fille est créée et rattachée à la demande du lot ; le dépôt est numéroté. La facture de chaque PC n'est pas reprise par la V3.", false,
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
                Marche("Facturation", "Un dépôt enregistré est facturé : BEN (18-BENIMM), BENH (18-BENHISTO et 822), BENM (18-BENMOD et 822), à la date d'arrivée. Client à facturer : son abrégé ; vide, celui du dernier dépôt de bénéficiaires facturé, sinon le siège. Articles : vides, ceux de RIG v2 ; saisis, un par ligne, ils les remplacent. Encaissement : le mode, le montant (vide : le total), le titre, la banque, le payeur. « Ajout frais refus » et « Ajout frais réclamation » ajoutent les refus et réclamations non facturés du dossier. Une erreur met son champ en rouge, rien n'est enregistré.", false,
                    "Client à facturer", "Client d'expédition", Champ.Zone("Articles"), "Mode de paiement", Champ.Montant("Montant encaissé"),
                    "N° de titre", "Banque", "Payeur", Champ.Case("Ajout frais réclamation"), Champ.Case("Ajout frais refus")),
                // Le tableau des éditions de RIG v2 (PROC_DASBEN._DoGenererLesEditions), écrit par EditionsRcsV2.cs (lot 4).
                Marche("Éditions", "À l'enregistrement, le dépôt met dans la file des éditions de RIG v2 : la lettre d'envoi, la facture, le certificat bénéficiaire effectif, le bordereau de numérisation si le greffe l'imprime, et le Kbis d'un dossier. Toutes sont produites d'office ; cochez « Sans … » pour en retirer une. Après l'enregistrement, la saisie repart vide pour un autre dépôt.", false,
                    Champ.Case("Sans lettre d'envoi"), Champ.Case("Sans facture"), Champ.Case("Sans certificat"),
                    Champ.Case("Sans bordereau de numérisation"), Champ.Case("Sans Kbis")),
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
