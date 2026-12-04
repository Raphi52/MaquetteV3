namespace RigV3Desktop.Pont.EcransGeneres;

// LE VERBE TROUVER du menu : les consultations et recherches (« Dossier RCS », « Dossier
// judiciaire », « Documents », « Tarifs », « Interdits de gerer »...). Lot 2 du plan « les 125
// ecrans manquants du menu ». Teinte 4 : la classe rig-tcw__rang-4 de rig-accueil.css.
//
// Chaque descripteur reprend sa fiche RIG v2 (Documentation\reference\proc\proc_<code>.md, « Detail
// OPE » faisant foi) : les criteres de recherche et les colonnes deviennent les champs, les etapes
// deviennent les marches. Les lignes sont une demonstration ANONYME (noms fictifs).
//
// Le bouton final (Valider) est toujours un libelle que la fiche cite : un bouton visible de sa
// barre d'outils, ou une action de son menu. La ligne de la fiche est donnee au-dessus du Valider de
// chaque descripteur. Une fiche sans validation (« Processus sans validation », proc_image.md:85) prend
// pour bouton final une action qu'elle cite, a confirmer : c'est le cas de Voir une image (APERCU).
//
// Ce que la fiche ne dit pas, et que la maquette prend a sa charge :
//   - Documents (PROC_RECHERCHE_GED) : sa fiche le decrit comme un outil de maintenance de la GED ;
//     ses marches le disent tel quel.
//   - FIBEN : sa fiche decrit un outil de facturation des transmissions (releve mensuel FIBEN et
//     releve trimestriel BODACC) ; le titre reste « FIBEN », libelle du menu.
//   - « Interdits de gerer » et « Rechercher un beneficiaire » sont repris tels quels du menu, sans
//     accent : tests/EcransGeneresCheck exige l'egalite du titre avec le libelle du menu.
//   - Voir une image (PROC_IMAGE) : la fiche decrit un visualiseur passif, sans etat ni validation
//     (proc_image.md:101-105). Son bouton final est APERCU, a confirmer.
//
// BRANCHES SUR LA BASE (plan « RIG v3 100 % fonctionnel », lot 6, 26/11/2026) : quinze de ces seize ecrans ont leur
// lecteur (Serveur/Socle/EcransGeneres/Lecteur*.cs, nomme dans un commentaire de chaque descripteur) ; leurs criteres, leurs
// sections, leurs groupes et leurs etats sont ceux que ce lecteur lit et cherche, chacun cite sur sa ligne de fiche V2. Les
// lignes ci-dessous restent la demonstration, montree sans serveur. « Interdits de gerer » n'a pas de lecteur : RIG v2
// interroge le service web du FNIG, pas la base du greffe.
//
// LOT 3 DU PLAN « RIG v3 complet » (28/11/2026) : Voir un PDF et Voir une image ouvrent la fiche d'une piece de la GED ; « Envoyer
// vers XDCA » des bilans en rejet ecrit l'affaire et la demande XDCA (EcrivainBilansRejetes.cs) ; « Générer » de FIBEN pose le
// releve de la periode dans la file des editions (EcrivainReleveFiben.cs, decision du plan : une edition = une demande d'edition).
// « Interdits de gerer » reste sans lecteur, donc rouge au banc du parcours : rien du FNIG national n'est dans la base du greffe.
// fix-ok: mesure le 28/11/2026 (banc ParcoursCompletCheck, RIGV3_PARCOURS=Trouver.cs) -- PROC_PDF et PROC_IMAGE sans fiche ni recherche
// prouvee, PROC_REJETS_BILANS et PROC_FIBEN sans ecrivain : les descripteurs citent desormais le lecteur ou l'ecrivain de chaque geste.

// fix-ok: cause mesurée — 14 des 16 « Valider » de la version committée (HEAD d242adc) n'existaient pas dans leur fiche (gestes de maquette) ; chacun est cité sur sa ligne de fiche. PROC_IMAGE, lui, restait sans écran (banc EcransGeneres -Detail, liste « sans ecran ni descripteur ») : descripteur ajouté (contrôle : 16/16).
public sealed class DomaineTrouver : IDomaineEcrans
{
    public IEnumerable<DescripteurEcran> Ecrans() =>
    [
        new DescripteurEcran
        {
            Code = "PROC_VDOSSIER", Titre = "Dossier RCS", Sujet = "dossiers RCS", Rang = 4,
            Forme = FormeEcran.Consultation,
            // Lecteur : Serveur/Socle/EcransGeneres/LecteurDossierRcs.cs (lot 6, plan-676a4b19). Critères : l'entrée par numéro
            // (proc_vdossier.md:314-347), la recherche d'entreprise par nom (OPE_ENTREE_VGED_NUMERO.cs:76-107) et l'entrée par
            // inscription de privilège (proc_vdossier.md:349-369).
            Recherche = "Rechercher un dossier : numéro, SIREN, dépôt, demande, non-inscrit ou nom…",
            Criteres = ["Numéro", "Dénomination", "Inscription privilège"],
            // Valider : proc_vdossier.md:378 (barre « Valider/Annuler » de l'étape de choix du dossier) et :397 (VALIDER → _Valider).
            Valider = "Valider",
            // États : les colonnes de DOSSIER_RCS (radiation, provisoirement sans activité, cessation) -- règle en tête du lecteur.
            Etats = EtatsEcran.Trois("Actif", "Sans activité", "Radié"),
            Groupes = ["Dossier RCS", "Non-inscrit", "Demande"],
            Sections =
            [
                // Identité : les colonnes de la grille de choix du dossier (OPE_SELECT_DOSSIERRCS, proc_vdossier.md:383-387).
                Marche("Identité", "La fiche du dossier : dénomination, numéro de gestion, SIREN, dates d'immatriculation et de radiation, adresse, code NAF, personne morale.", true,
                    "Dénomination", "Numéro de gestion", "SIREN", "Date d'immatriculation", "Date de radiation", "Adresse", "Code NAF", Champ.Case("Personne morale")),
                // Documents : l'arbre de OPE_VGED, pour ce que la V3 en lit (actes, bilans, formalités, inscriptions, bénéficiaires).
                Marche("Documents", "Les documents du dossier, du plus récent au plus ancien : actes, bilans, formalités, inscriptions de privilège, bénéficiaires effectifs déclarés.", true,
                    Champ.Tableau("Actes"), Champ.Tableau("Bilans"), Champ.Tableau("Formalités"), Champ.Tableau("Inscriptions privilèges"), Champ.Tableau("Signalements BE")),
            ],
            Lignes =
            [
                Ligne("Lambda Conseil SARL", "Dossier RCS 2026 B 00601 · immatriculé le 02/03/2026", "Dossier RCS", "AFaire"),
                Ligne("Mu Logistique SAS", "Dossier RCS 2026 B 00602 · immatriculé le 03/03/2026 · sans activité", "Dossier RCS", "EnCours"),
                Ligne("Nu Services SARL", "Dossier RCS 2026 B 00603 · radié le 04/03/2026", "Dossier RCS", "Validee"),
                Ligne("Xi Entrepôts SAS", "Non-inscrit N2026000005", "Non-inscrit", "AFaire"),
                Ligne("Pi Études SARL", "Non-inscrit N2026000006 · radié le 06/03/2026", "Non-inscrit", "Validee"),
                Ligne("Rho Habitat SAS", "Demande 26000000709 · Dossier RCS 2026 B 00609", "Demande", "AFaire"),
                Ligne("Sigma Transports SARL", "Dossier RCS 2026 B 00607 · SIREN 900 300 007", "Dossier RCS", "AFaire"),
                Ligne("Tau Commerce SAS", "Dossier RCS 2026 B 00608 · immatriculé le 12/03/2026", "Dossier RCS", "AFaire"),
            ],
        },

        new DescripteurEcran
        {
            Code = "PROC_VJUD", Titre = "Dossier judiciaire", Sujet = "dossiers judiciaires", Rang = 4,
            Forme = FormeEcran.Consultation,
            // Lecteur : Serveur/Socle/EcransGeneres/LecteurDossierJudiciaire.cs (lot 6). Critères : la recherche d'entité judiciaire
            // (ETP_ENTITE_JUD_RECHERCHE, proc_vjud.md:111-119).
            Recherche = "Rechercher une instance, une procédure collective ou une prévention : numéro ou nom…",
            Criteres = ["Type d'entité", "Numéro", "Nom"],
            // Valider : proc_vjud.md:172 et :176 (bouton MODIFIER ; visible avec POOL_EDIT si le dossier est une entité judiciaire).
            Valider = "Modifier",
            // États : les événements de l'affaire (étapes « Événements survenus / futurs ») -- règle en tête du lecteur.
            Etats = EtatsEcran.Trois("Sans événement", "Événement à venir", "Événements survenus"),
            Groupes = ["Instance", "Procédure collective", "Prévention"],
            Sections =
            [
                Marche("Informations", "La fiche de l'entité : numéro, nom de l'affaire, code affaire, dates. Lecture seule.", true,
                    "Numéro", "Nom de l'affaire", "Code affaire", "Date d'ouverture", "Date de l'acte", "Procédure collective rattachée"),
                Marche("Parties", "Les parties de l'instance : leur qualité et leur désignation.", false,
                    Champ.Tableau("Parties de l'affaire")),
                Marche("Audiences et décisions", "Les décisions judiciaires de l'instance, rendues ou prévues.", false,
                    Champ.Tableau("Décisions judiciaires")),
                Marche("Événements", "Les événements survenus, puis les événements futurs.", false,
                    Champ.Tableau("Événements survenus"), Champ.Tableau("Événements futurs")),
            ],
            Lignes =
            [
                Ligne("Rôle 2026J00101 · Omega Conseil SAS c/ Kappa Négoce SARL", "Instance · enrôlée le 02/03/2026 · aucun événement", "Instance", "AFaire"),
                Ligne("Rôle 2026J00102 · Iota Bois SAS c/ Thêta Import SARL", "Instance · 1 événement à venir", "Instance", "EnCours"),
                Ligne("Rôle 2026J00103 · Chi Pêche SARL c/ Psi Paiement SAS", "Instance · 3 événements survenus", "Instance", "Validee"),
                Ligne("PC 2026P00104 · Lambda Conseil SARL", "Procédure collective · ouverte le 05/03/2026 · aucun événement", "Procédure collective", "AFaire"),
                Ligne("PC 2026P00105 · Mu Logistique SAS", "Procédure collective · 2 événements à venir", "Procédure collective", "EnCours"),
                Ligne("Prévention 2026R00106 · Nu Services SARL", "Prévention · 1 événement survenu", "Prévention", "Validee"),
                Ligne("Prévention 2026R00107 · Xi Entrepôts SAS", "Prévention · aucun événement", "Prévention", "AFaire"),
            ],
        },

        new DescripteurEcran
        {
            Code = "PROC_VCHIFFRES", Titre = "Chiffres d'un dossier", Sujet = "exercices", Rang = 4,
            Forme = FormeEcran.Consultation,
            // Lecteur : Serveur/Socle/EcransGeneres/LecteurChiffresDossier.cs (lot 6). Critère : le dossier RCS passé à l'écran
            // (idDossier, proc_vchiffres.md:5), retrouvé par son numéro de gestion, son SIREN ou sa dénomination.
            Recherche = "Rechercher un dossier RCS : numéro, SIREN ou dénomination…",
            Criteres = ["Dossier RCS", "Dénomination"],
            // Valider : proc_vchiffres.md:254 (bouton EXPORT « Exporter le contenu des chiffres seuils au format PDF », visible en phase Saisie).
            Valider = "Exporter",
            // États : les chiffres seuils de l'exercice et le rejet de son bilan (proc_vchiffres.md:206) -- règle en tête du lecteur.
            Etats = EtatsEcran.Trois("Sans chiffres", "Bilan rejeté", "Chiffres connus"),
            Groupes = ["Bilans déposés", "Exercices sans chiffres"],
            Sections =
            [
                Marche("Dossier", "Le dossier RCS de l'exercice.", false,
                    "Dossier RCS", "Dénomination"),
                Marche("Chiffres seuils", "Les chiffres seuils de l'exercice, tirés du bilan déposé. Lecture seule.", true,
                    "Date de clôture", "Durée (mois)", "Monnaie", "Chiffre d'affaires", "Résultat", "Actif", "Capital", "Capitaux propres", Champ.Nombre("Effectif")),
                Marche("Actes de l'exercice", "Les pièces des dépôts de bilan rattachés à l'exercice, et leur motif de rejet.", false,
                    Champ.Tableau("Actes déposés")),
            ],
            Lignes =
            [
                Ligne("Exercice clos le 31/12/2025 · Lambda Conseil SARL", "dossier 2026 B 00601 · CA 120 000,00 € · 4 salariés", "Bilans déposés", "Validee"),
                Ligne("Exercice clos le 31/12/2024 · Lambda Conseil SARL", "dossier 2026 B 00601 · CA 98 000,00 € · bilan rejeté", "Bilans déposés", "EnCours"),
                Ligne("Exercice clos le 31/12/2023 · Lambda Conseil SARL", "dossier 2026 B 00601 · sans chiffres clés", "Exercices sans chiffres", "AFaire"),
                Ligne("Exercice clos le 31/12/2025 · Mu Logistique SAS", "dossier 2026 B 00602 · CA 1 200 000,00 € · 18 salariés", "Bilans déposés", "Validee"),
                Ligne("Exercice clos le 31/12/2024 · Mu Logistique SAS", "dossier 2026 B 00602 · sans chiffres clés", "Exercices sans chiffres", "AFaire"),
                Ligne("Exercice clos le 30/06/2025 · Nu Services SARL", "dossier 2026 B 00603 · CA 45 000,00 € · 1 salarié", "Bilans déposés", "Validee"),
            ],
        },

        new DescripteurEcran
        {
            Code = "PROC_REJETS_BILANS", Titre = "Bilans en rejet", Sujet = "bilans en rejet", Rang = 4,
            Forme = FormeEcran.File,
            // Lecteur : Serveur/Socle/EcransGeneres/LecteurBilansRejetes.cs (lot 6) : la requête de OPE_REJETS_BILANS
            // (proc_rejets_bilans.md:80-96) et ses codes de rejet par défaut (ChiffresSeuils.GetCodesMotifsRejet).
            Recherche = "Rechercher un bilan : SIREN, numéro de gestion ou numéro de dépôt…",
            Criteres = ["SIREN, numéro de gestion ou numéro de dépôt", "Codes motifs de rejet (plusieurs possibles)"],
            // Valider : proc_rejets_bilans.md:208 (bouton « Envoyer vers XDCA », actif si la grille a des lignes, :398). Écrit dans la
            // base : l'affaire et la demande XDCA du bilan (EcrivainBilansRejetes.cs, plan « RIG v3 complet », lot 3).
            Valider = "Envoyer vers XDCA",
            // « VGED » : le menu de la ligne (tsmiVged, OPE_REJETS_BILANS.Designer.cs:190 ; EnvoyerVersVged, l. 229-235) ouvre la GED du dépôt
            // dans l'onglet « Dossier RCS » (EcrivainBilansRejetes.cs, ResultatGeste.Ouvrir : lot 19 du plan-0b5d53ce).
            Gestes = ["Envoyer vers XDCA", "VGED"],
            // États : une correction XDCA en cours sur l'action du bilan -- règle en tête du lecteur.
            Etats = EtatsEcran.Trois("Rejeté", "En correction", "Corrigé"),
            // Groupes : ChiffresSeuils.IsRenvoiToInfogreffeAllowed (ChiffresSeuils.cs:226-237).
            Groupes = ["Renvoi possible", "Rejet de fond"],
            Sections =
            [
                Marche("Recherche", "Saisir un SIREN, un numéro de gestion ou un numéro de dépôt, et choisir les codes motifs. Sans motif choisi, tous les motifs sont montrés.", true,
                    "Numéro", "Codes motifs de rejet"),
                Marche("Aperçu", "Lire l'aperçu PDF du bilan sélectionné.", true,
                    "Aperçu du bilan"),
                Marche("Correction", "Envoyer le bilan vers la correction (XDCA), ou éditer le bordereau de numérisation.", true,
                    "Envoi à la correction", "Bordereau de numérisation"),
                Marche("Dossier RCS", "Ouvrir le dossier RCS du dépôt (VGED), pour y retrouver le bilan.", false,
                    "Dossier RCS du dépôt"),
                Marche("Renvoi à Infogreffe", "Renvoyer le bilan corrigé à Infogreffe. Réservé aux utilisateurs autorisés, et seulement pour les motifs qui le permettent.", false,
                    "Renvoi à Infogreffe"),
            ],
            Lignes =
            [
                Ligne("Bilan 2025 · Omega Conseil SAS", "dossier 2026 B 00701 · dépôt 2026-0701 · motif 3 · bilan incomplet", "Renvoi possible", "AFaire"),
                Ligne("Bilan 2025 · Iota Bois SAS", "dossier 2026 B 00702 · dépôt 2026-0702 · motif 7 · correction XDCA en cours", "Renvoi possible", "EnCours"),
                Ligne("Bilan 2024 · Thêta Import SARL", "dossier 2026 B 00703 · dépôt 2026-0703 · motif 10", "Rejet de fond", "AFaire"),
                Ligne("Bilan 2024 · Mu Logistique SAS", "dossier 2026 B 00704 · dépôt 2026-0704 · motif 16 · correction XDCA en cours", "Rejet de fond", "EnCours"),
                Ligne("Bilan 2023 · Nu Services SARL", "dossier 2026 B 00705 · dépôt 2026-0705 · motif C7", "Renvoi possible", "AFaire"),
                Ligne("Bilan 2023 · Xi Entrepôts SAS", "dossier 2026 B 00706 · dépôt 2026-0706 · motif 17", "Rejet de fond", "AFaire"),
                Ligne("Bilan 2025 · Tau Commerce SAS", "dossier 2026 B 00707 · dépôt 2026-0707 · motif E7", "Renvoi possible", "AFaire"),
            ],
        },

        new DescripteurEcran
        {
            Code = "PROC_VNOTIF", Titre = "Notifications", Sujet = "notifications", Rang = 4,
            Forme = FormeEcran.Consultation,
            // Lecteur : Serveur/Socle/EcransGeneres/LecteurNotifications.cs ; recherche et fiche ajoutées au lot 6. Critères :
            // Commun\OPE_DATES, OPE_ETAT, OPE_GREFFES de la V2 (les dates se tapent « 31/12/2025 », l'état par son libellé).
            Recherche = "Rechercher une notification : numéro, dénomination, numéro de gestion…",
            Criteres = ["Date de début", "Date de fin", "État", "Greffe"],
            // Valider : proc_vnotif.md:249 et :262 (barre « Rechercher / Effacer », bouton « Rechercher »).
            Valider = "Rechercher",
            Etats = EtatsEcran.Trois("À traiter", "En cours", "Traitée"),
            Groupes = ["Émises (RCS)", "Émises (judiciaire)", "Reçues"],
            Sections =
            [
                Marche("Contenu", "Lire la notification : son greffe, ses dates, le dossier qu'elle vise, son état et le motif d'un rejet.", true,
                    "Identifiant", "Type", "Greffe", "Date d'envoi", "Date de réception", "Dossier", "État", "Motif de rejet"),
            ],
            Lignes =
            [
                Ligne("Notification 2026-0901 · vers un greffe voisin", "Émise le 02/03/2026", "Émises (RCS)", "AFaire"),
                Ligne("Notification 2026-0902", "Émise le 03/03/2026", "Émises (RCS)", "EnCours"),
                Ligne("Notification 2026-0903", "Émise le 04/03/2026", "Émises (judiciaire)", "Validee", 0),
                Ligne("Notification 2026-0904 · d'un greffe voisin", "Reçue le 05/03/2026", "Reçues", "AFaire"),
                Ligne("Notification 2026-0905", "Reçue le 06/03/2026 · avec alerte", "Reçues", "EnCours"),
                Ligne("Notification 2026-0906", "Reçue le 09/03/2026", "Reçues", "Validee", 0),
                Ligne("Notification 2026-0907", "Émise le 10/03/2026", "Émises (judiciaire)", "AFaire"),
            ],
        },

        new DescripteurEcran
        {
            Code = "PROC_VTRID", Titre = "Tribunal digital", Sujet = "échanges avec le tribunal digital", Rang = 4,
            Forme = FormeEcran.Consultation,
            // Lecteur : Serveur/Socle/EcransGeneres/LecteurTribunalDigital.cs ; recherche et fiche ajoutées au lot 6. Critères :
            // ceux des deux onglets de la V2 (OPE_RECHERCHE_DOCUMENTS_TRANSMIS, OPE_RECHERCHE_DEMANDES_RECUES).
            Recherche = "Rechercher un envoi ou une demande : numéro, rôle, document…",
            Criteres = ["Date de début", "Date de fin", "Numéro de rôle", "Demandes traitées"],
            // Valider : proc_vtrid.md:234 (bouton « Envoyer vers VJUD », actif selon la sélection).
            Valider = "Envoyer vers VJUD",
            Etats = EtatsEcran.Trois("Non traité", "En cours", "Traité"),
            Groupes = ["Documents transmis", "Demandes reçues"],
            Sections =
            [
                Marche("Documents transmis", "Le document envoyé au tribunal digital, avec son numéro de rôle et son compte rendu d'envoi.", true,
                    "Numéro de l'envoi", "Numéro de rôle", "Document", "Destinataire", "Date d'envoi", "Compte rendu d'envoi"),
                Marche("Demandes reçues", "La demande venue du portail, dans l'onglet à part.", false,
                    "Demande", "Numéro de rôle", "Type de formalité", Champ.Date("Reçue le"), "Erreur"),
                Marche("Preuve et dossier", "Télécharger la preuve de dépôt, si le compte rendu est OK, ou ouvrir l'affaire dans le dossier judiciaire.", false,
                    "Preuve de dépôt", "Dossier judiciaire"),
            ],
            Lignes =
            [
                Ligne("Envoi 2026-1001 · Lambda Conseil SARL", "Rôle 2026J00101 · envoyé le 02/03/2026", "Documents transmis", "AFaire"),
                Ligne("Envoi 2026-1002 · Mu Logistique SAS", "Rôle 2026J00102 · envoyé le 03/03/2026", "Documents transmis", "EnCours"),
                Ligne("Envoi 2026-1003 · Nu Services SARL", "Rôle 2026J00103 · compte rendu OK", "Documents transmis", "Validee", 0, 2),
                Ligne("Demande 2026-1004 · Sigma Transports SARL", "Reçue le 04/03/2026 · instance", "Demandes reçues", "AFaire"),
                Ligne("Demande 2026-1005 · Pi Études SARL", "Reçue le 05/03/2026 · procédure collective", "Demandes reçues", "EnCours"),
                Ligne("Demande 2026-1006 · Rho Habitat SAS", "Reçue le 06/03/2026 · prévention", "Demandes reçues", "Validee", 0, 1),
                Ligne("Envoi 2026-1007 · Tau Commerce SAS", "Rôle 2026J00107 · compte rendu en attente", "Documents transmis", "AFaire"),
            ],
        },

        new DescripteurEcran
        {
            Code = "PROC_BEN", Titre = "Rechercher un beneficiaire", Sujet = "bénéficiaires effectifs", Rang = 4,
            Forme = FormeEcran.Consultation,
            // Lecteur : Serveur/Socle/EcransGeneres/LecteurRechercheBeneficiaires.cs (lot 6). Critères :
            // OPE_RESULTATS_BEN._BuildRequete (OPE_RESULTATS_BEN.cs:140-163) ; « Dossiers radiés » : oui pour les montrer.
            // Non repris : « Divergences seulement », une case que la V2 ne lit jamais (proc_ben.md:315-317).
            Recherche = "Rechercher un bénéficiaire : nom, prénom, numéro de dossier…",
            Criteres = ["Numéro de dossier", "Nom d'usage", "Nom patronymique", "Prénoms", "Date de naissance", "Dossiers radiés"],
            // Valider : proc_ben.md:321 (bouton de colonne « Signaler », « Visualiser » si une divergence existe).
            Valider = "Signaler",
            // États : le libellé du bouton de la ligne (Search(), OPE_RESULTATS_BEN.cs:198-203) -- règle en tête du lecteur.
            Etats = EtatsEcran.Trois("Sans divergence", "En cours", "Divergence en attente"),
            Groupes = ["Bénéficiaire en vigueur", "Dossier radié"],
            Sections =
            [
                Marche("Bénéficiaire", "Numéro de gestion du dossier, nom, prénoms, dates de naissance et d'effet.", true,
                    "Numéro de gestion", "SIREN", "Nom", "Prénoms", "Date de naissance", "Date d'effet"),
                Marche("Divergence", "Les divergences en attente de la société sur ce bénéficiaire. Signaler une divergence ouvre, dans RIG v2, l'écran de déclaration des divergences.", false,
                    Champ.Tableau("Divergences en attente")),
            ],
            Lignes =
            [
                Ligne("DUPONT Jean", "dossier 2026 B 00601 · né(e) le 01/02/1970", "Bénéficiaire en vigueur", "AFaire"),
                Ligne("MARTIN Anne", "dossier 2026 B 00602 · né(e) le 03/11/1958", "Bénéficiaire en vigueur", "AFaire"),
                Ligne("MARTIN Anne", "dossier 2026 B 00602 · divergence du 05/03/2026 en attente de la société", "Bénéficiaire en vigueur", "Validee"),
                Ligne("ROSSI Luca", "dossier 2026 B 00604 · né(e) le 15/06/1975 · dossier radié", "Dossier radié", "AFaire"),
                Ligne("BERNARD Paul", "dossier 2026 B 00605 · né(e) le 21/09/1963 · dossier radié", "Dossier radié", "AFaire"),
                Ligne("PETIT Claire", "dossier 2026 B 00606 · né(e) le 30/04/1990", "Bénéficiaire en vigueur", "AFaire"),
                Ligne("PETIT Claire", "dossier 2026 B 00606 · divergence du 08/03/2026 en attente de la société", "Bénéficiaire en vigueur", "Validee"),
            ],
        },
    ];

    private static MarcheEcran Marche(string titre, string consigne, bool obligatoire, params ChampEcran[] champs) =>
        new(titre, consigne, obligatoire, champs);

    private static LigneEcran Ligne(string nom, string precisions, string groupe, string etat, params int[] faites) =>
        new(nom, precisions, groupe, etat, faites);
}
