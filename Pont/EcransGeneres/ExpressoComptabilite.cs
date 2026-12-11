namespace RigV3Desktop.Pont.EcransGeneres;

// LA COMPTABILITÉ GÉNÉRALE ET LA TVA DE L'EXPRESSO (lot 23 du plan-0b5d53ce, « Expresso 4/6 », 10/12/2026 ; choix de l'utilisateur du 03/12 :
// l'Expresso EN ENTIER). Source faisant foi : le programme VB6 Expresso, D:\RigApplication\Source\VB6\Exe\Rig\RIG_Factu_Expresso (menu :
// frmLeft.frm:1067-1133 « CPTPLAN », « COMPTA_JOURNAUX », « COMPTA_EXERCICE », « COMPTA_ECRITURES », « PASSAGE_COMPTA », « ETAT_RAPPROCHEMENT »,
// « EDITION », « CLOTJOURNAUX » ; :905-908 « JTVA »). Rangés au menu (Pont/MenuAccueil.cs) : opérations « Comptabilité » et « Trésorerie et TVA »,
// domaine comptabilité.
//
// Écrans de ce fichier et leurs fenêtres VB6 :
//   - PROC_CPTPLAN « Plan comptable » : frmComptaPlan et frmComptaCompte (le compte, sa nature, son sens, sa TVA, sommeil, suppression, édition) ;
//   - PROC_COMPTA_JOURNAUX « Journaux comptables » : frmComptaListeJournaux et frmComptaJournal ;
//   - PROC_COMPTA_EXERCICE « Exercices comptables » : FrmComptaExercice1 (création avec ses compteurs, modification) ;
//   - PROC_COMPTA_ECRITURES « Saisie des écritures » : frmComptaEcritures (une pièce, ou par lot des pièces simples) ;
//   - PROC_PASSAGE_COMPTA « Passage en comptabilité » : FrmComptaPAssageEnCompta (les remis en banque transférés en comptabilité) ;
//   - PROC_ETAT_RAPPROCHEMENT « Rapprochement bancaire » : frmComptaRapproch (pointage, dépointage, état de rapprochement) ;
//   - PROC_CLOTJOURNAUX « Clôture des journaux » : frmComptaClotureJournaux ;
//   - PROC_COMPTA_EDIT « Éditions comptables » : frmComptaEdition (journal des écritures, grand livre, balance générale) ;
//   - PROC_JTVA « Édition de TVA » : FrmEditionTVA et l'onglet TVA de frmComptaEdition (le calcul du mois, son brouillon et sa validation) ;
//   - PROC_COMPTA_PIECES « Pièces comptables » : frmComptaEcritures, la reprise d'une pièce enregistrée (lignes, copie, contrepassation, modèle) ;
//   - PROC_COMPTA_MODELES « Modèles d'écritures » : frmComptaModele ; PROC_COMPTA_RECHERCHE « Recherche d'écritures » : frmComptaRecherche ;
//   - PROC_COMPTA_IMPORT « Import d'écritures » : frmComptaImport ; PROC_COMPTA_LCFOURN « Lettres-chèques des fournisseurs » : frmComptaLCFournisseurs ;
//   - PROC_MOULINETTEPC « Correction d'erreur » : FrmTraitement (menu MOULINETTEPC, frmLeft.frm:977-980).
// Lecteurs et écrivains : Serveur/Socle/EcransGeneres/LecteurComptabiliteGenerale.cs, EcrivainComptabiliteGenerale.cs (leur en-tête nomme ce qui
// n'est pas repris) et EcrivainTvaExpresso.cs.
//
// Les lignes d'exemple sont ANONYMES : la base du greffe les remplace quand le lecteur répond.
public sealed class DomaineExpressoComptabilite : IDomaineEcrans
{
    private static readonly string[] GroupesJournaux = ["Trésorerie", "Opérations diverses", "À nouveaux, ouverture et clôture"];

    public IEnumerable<DescripteurEcran> Ecrans() =>
    [
        // ---- Plan comptable (frmComptaPlan.frm : ChargeList :436-560, mnuSupprCompte_Click :598-694, mnuSommeilMultiple_Click :962-1030,
        // mnuReveilleMultiple_Click :923-960 ; frmComptaCompte.frm : cmdValider_Click :169-405, txtNumero_Validate :784-870).
        new DescripteurEcran
        {
            Code = "PROC_CPTPLAN", Titre = "Plan comptable", Sujet = "comptes",
            Forme = FormeEcran.Referentiel,
            Colonnes =
            [
                Champ.Requis("N° de compte"), Champ.Requis("Libellé"), Champ.Liste("Nature", "Divers", "Charge", "Produit", "Banque", "Caisse"),
                Champ.Liste("Sens de saisie", "Débit", "Crédit", "Mixte"), Champ.Case("Centralisable"), Champ.Case("Pointable"), Champ.Texte("Compte de TVA"),
                Champ.Case("Report à nouveau"), Champ.Case("Accès limité"), Champ.Case("Actif"), Champ.Zone("Bloc-notes"),
            ],
            // Les menus de la liste (lvwPlanComptable_MouseDown :125-142) et le bouton « Visualiser » (cmdVisualiser_Click :8-24).
            Gestes = ["Mettre en sommeil", "Réveiller", "Imprimer le plan comptable"],
            Recherche = "Rechercher un compte : numéro ou libellé…",
            Criteres = ["Statut", "Compte du", "Compte au", "Nature"],
            Valider = "Valider",
            Rang = 6,
            Etats = EtatsEcran.Trois("En sommeil", "Sans écriture", "Mouvementé"),
            Groupes = ["Divers", "Charges", "Produits", "Banques", "Caisses"],
            Sections =
            [
                Marche("Compte", "Le numéro, complété de zéros à 8 chiffres, est unique ; les comptes de TVA 4455, 4456 et 4457 se créent dans « Taux de TVA ». " +
                    "Le libellé est obligatoire. La nature se propose par le numéro (6 Charge, 7 Produit, 53 Caisse, 512 et 514 Banque, sinon Divers ; un 512 " +
                    "est toujours une banque), le sens par la nature (banque, caisse et charge au débit, produit au crédit, divers mixte).", true,
                    "N° de compte", "Libellé", "Nature", "Sens de saisie"),
                Marche("Options", "Seule une banque ou une caisse est pointable (cochée d'office). Le report à nouveau automatique ne vaut ni en classe 6 ou 7 " +
                    "ni pour un compte pointable ; il est coché d'office en classes 1 à 4. Le compte de TVA (classe 2 ou 6 : 4456… ; classe 7 : 44571…) se " +
                    "choisit parmi les taux de TVA. Décocher « Actif » met le compte en sommeil.", false,
                    "Centralisable", "Pointable", "Compte de TVA", "Report à nouveau", "Accès limité", "Actif", "Bloc-notes"),
                Marche("Suppression et sommeil", "Ne se suppriment pas : un compte de TVA, un compte des paramètres du greffe, un compte mouvementé. Ne se " +
                    "mettent pas en sommeil : 44551000, 44571000 et les comptes des paramètres du greffe. « Imprimer le plan comptable » pose " +
                    "Expresso_PlanComptable.rpt dans la file des éditions.", false),
            ],
            Lignes =
            [
                Ligne("41100000", "Clients · Divers · Mixte · 1 520 écritures", "Divers", "Validee") with
                    { Valeurs = ["41100000", "Clients", "Divers", "Mixte", "oui", "", "", "oui", "", "oui", ""] },
                Ligne("47199999", "Compte d'attente des remises · Divers · Mixte", "Divers", "Validee") with
                    { Valeurs = ["47199999", "Compte d'attente des remises", "Divers", "Mixte", "", "", "", "", "", "oui", ""] },
                Ligne("51200000", "Banque principale · Banque · Débit · pointable", "Banques", "Validee") with
                    { Valeurs = ["51200000", "Banque principale", "Banque", "Débit", "", "oui", "", "", "", "oui", ""] },
                Ligne("53000000", "Caisse · Caisse · Débit · pointable · sans écriture", "Caisses", "EnCours") with
                    { Valeurs = ["53000000", "Caisse", "Caisse", "Débit", "", "oui", "", "", "", "oui", ""] },
                Ligne("62600000", "Frais postaux · Charge · Débit", "Charges", "Validee") with
                    { Valeurs = ["62600000", "Frais postaux", "Charge", "Débit", "", "", "44566000", "", "", "oui", ""] },
                Ligne("70600000", "Émoluments · Produit · Crédit · en sommeil", "Produits", "AFaire") with
                    { Valeurs = ["70600000", "Émoluments", "Produit", "Crédit", "", "", "44571000", "", "", "", ""] },
            ],
        },

        // ---- Journaux comptables (frmComptaListeJournaux.frm : ChargeList :278-430, mnuSupprimerJournal_Click :828-880, sommeil et réveil :762-827 ;
        // frmComptaJournal.frm : cmdValider_Click :144-363, cboNature_Click :63-126, favoris et interdits :580-668).
        new DescripteurEcran
        {
            Code = "PROC_COMPTA_JOURNAUX", Titre = "Journaux comptables", Sujet = "journaux",
            Forme = FormeEcran.Referentiel,
            Colonnes =
            [
                Champ.Requis("Code"), Champ.Requis("Libellé"), Champ.Liste("Nature", "Trésorerie", "Opérations diverses", "A nouveaux", "Ouverture", "Clôture"),
                Champ.Texte("Compte de contrepartie"), Champ.Texte("Compteur"), Champ.Texte("Comptes favoris"), Champ.Texte("Comptes interdits"), Champ.Case("Actif"),
            ],
            Gestes = ["Mettre en sommeil", "Réveiller"],
            Recherche = "Rechercher un journal : code ou libellé…",
            Criteres = ["Statut"],
            Valider = "Valider",
            Rang = 6,
            Etats = EtatsEcran.Trois("En sommeil", "Sans écriture", "Mouvementé"),
            Groupes = GroupesJournaux,
            Sections =
            [
                Marche("Journal", "Le code (8 caractères, unique), le libellé et la nature sont obligatoires. Un journal de trésorerie a un compte de " +
                    "contrepartie, d'aucun autre journal ; son compteur est GENERAL. Les journaux d'à nouveaux, d'ouverture et de clôture prennent leur " +
                    "compteur ; un journal d'opérations diverses choisit le sien (GENERAL par défaut).", true,
                    "Code", "Libellé", "Nature", "Compte de contrepartie", "Compteur"),
                Marche("Comptes", "Les comptes favoris et interdits, séparés par des points-virgules : un compte n'est jamais l'un et l'autre, ni la " +
                    "contrepartie. Décocher « Actif » met le journal en sommeil ; un journal qui a des écritures ne se supprime pas.", false,
                    "Comptes favoris", "Comptes interdits", "Actif"),
            ],
            Lignes =
            [
                Ligne("LCL", "LCL · Trésorerie · contrepartie 51200000 · compteur GENERAL · 140 écritures", GroupesJournaux[0], "Validee") with
                    { Valeurs = ["LCL", "LCL", "Trésorerie", "51200000", "GENERAL", "", "", "oui"] },
                Ligne("CAISSE", "JOURNAL DE CAISSE · Trésorerie · contrepartie 53000000 · compteur GENERAL", GroupesJournaux[0], "Validee") with
                    { Valeurs = ["CAISSE", "JOURNAL DE CAISSE", "Trésorerie", "53000000", "GENERAL", "", "", "oui"] },
                Ligne("OD", "JOURNAL D'OD · Opérations diverses · compteur GENERAL", GroupesJournaux[1], "Validee") with
                    { Valeurs = ["OD", "JOURNAL D'OD", "Opérations diverses", "", "GENERAL", "", "", "oui"] },
                Ligne("TVA", "JOURNAL DE TVA · Opérations diverses · compteur GENERAL", GroupesJournaux[1], "Validee") with
                    { Valeurs = ["TVA", "JOURNAL DE TVA", "Opérations diverses", "", "GENERAL", "", "", "oui"] },
                Ligne("ANOUVEAU", "JOURNAL D'À NOUVEAUX · A nouveaux · compteur A NOUVEAUX · sans écriture", GroupesJournaux[2], "EnCours") with
                    { Valeurs = ["ANOUVEAU", "JOURNAL D'À NOUVEAUX", "A nouveaux", "", "A NOUVEAUX", "", "", "oui"] },
                Ligne("CLOTURE", "JOURNAL DE CLOTURE · Clôture · compteur CLOTURE · en sommeil", GroupesJournaux[2], "AFaire") with
                    { Valeurs = ["CLOTURE", "JOURNAL DE CLOTURE", "Clôture", "", "CLOTURE", "", "", ""] },
            ],
        },

        // ---- Exercices comptables (FrmComptaExercice1.frm : cmdNouveau_Click :104-257, VerifieDureeExercice :259-360, Presentation :562-705).
        new DescripteurEcran
        {
            Code = "PROC_COMPTA_EXERCICE", Titre = "Exercices comptables", Sujet = "exercices",
            Forme = FormeEcran.Referentiel,
            // FrmComptaExercice1.frm : cmdPreCloture_Click (:832-874), cmdOpeCloture_Click (:784-830), cmdCloture_Click (:414-475).
            Gestes = ["Pré-clôturer", "Calculer le résultat", "Calculer le résultat sans pré-clôture", "Clôturer définitivement", "Clôturer, opérations faites à la main"],
            Colonnes = [Champ.Requis("Code"), Champ.Requis("Libellé"), Champ.Date("Date d'ouverture"), Champ.Date("Date de clôture"), Champ.Texte("État")],
            Suppression = false,
            Recherche = "Rechercher un exercice : code ou libellé…",
            Criteres = ["État"],
            Valider = "Valider",
            Rang = 6,
            Etats = EtatsEcran.Trois("Ouvert", "Pré-clôturé", "Clôturé"),
            Groupes = ["Exercices"],
            Sections =
            [
                Marche("Exercice", "Le code (unique) et le libellé sont obligatoires, écrits en majuscules. L'exercice dure d'un mois à 23 mois, sa clôture " +
                    "après son ouverture, sans chevaucher l'ouverture d'un autre exercice. Créé « Ouvert », du 1er jour à 00:00 au dernier à 23:59:59, avec les " +
                    "compteurs de pièces du dernier exercice remis à zéro.", true,
                    "Code", "Libellé", "Date d'ouverture", "Date de clôture"),
                Marche("Clôture", "Au menu de la ligne, une fois la date de clôture atteinte : « Pré-clôturer » (les écritures bancaires non pointées " +
                    "reportées sur l'exercice suivant au journal ANOUVEAU, soldées au journal CLOTURE par le compte 89000000 ; plus de mouvement bancaire " +
                    "sur l'exercice), « Calculer le résultat » (les comptes 6, 7, 86 et 87 soldés au journal CLOTURE vers le compte 88000000), « Clôturer " +
                    "définitivement » (les comptes à report automatique reportés à nouveau ; l'exercice devient « Clôturé »). Il faut l'exercice suivant " +
                    "ouvert, les journaux ANOUVEAU et CLOTURE, les comptes 88000000 et 89000000. Sans pré-clôture ni calcul du résultat, RIG v2 le fait " +
                    "confirmer : « Calculer le résultat sans pré-clôture », « Clôturer, opérations faites à la main ».", false, "État"),
            ],
            Lignes =
            [
                Ligne("E2024", "EXERCICE 2024 · du 01/01/2024 au 31/12/2024 · clôturé", "Exercices", "Validee") with
                    { Valeurs = ["E2024", "EXERCICE 2024", "01/01/2024", "31/12/2024", "Clôturé"] },
                Ligne("E2025", "EXERCICE 2025 · du 01/01/2025 au 31/12/2025 · ouvert", "Exercices", "AFaire") with
                    { Valeurs = ["E2025", "EXERCICE 2025", "01/01/2025", "31/12/2025", "Ouvert"] },
                Ligne("E2026", "EXERCICE 2026 · du 01/01/2026 au 31/12/2026 · ouvert", "Exercices", "AFaire") with
                    { Valeurs = ["E2026", "EXERCICE 2026", "01/01/2026", "31/12/2026", "Ouvert"] },
                Ligne("E2021", "EXERCICE 2022 · du 01/11/2021 au 31/12/2022 · clôturé", "Exercices", "Validee") with
                    { Valeurs = ["E2021", "EXERCICE 2022", "01/11/2021", "31/12/2022", "Clôturé"] },
                Ligne("E2023", "EXERCICE 2023 · du 01/01/2023 au 31/12/2023 · clôturé", "Exercices", "Validee") with
                    { Valeurs = ["E2023", "EXERCICE 2023", "01/01/2023", "31/12/2023", "Clôturé"] },
                Ligne("E2027", "EXERCICE 2027 · du 01/01/2027 au 31/12/2027 · pré-clôturé", "Exercices", "EnCours") with
                    { Valeurs = ["E2027", "EXERCICE 2027", "01/01/2027", "31/12/2027", "Pré-clôturé"] },
            ],
        },

        // ---- Saisie des écritures (frmComptaEcritures.frm : cboJournaux_Validate :605-702, GridEX1_BeforeColUpdate / BeforeUpdate :1573-1999,
        // cmdValider_Click :1145-1334 ; PIECE.cls Insertion :161-300).
        new DescripteurEcran
        {
            Code = "PROC_COMPTA_ECRITURES", Titre = "Saisie des écritures", Sujet = "pièces comptables",
            Forme = FormeEcran.Saisie,
            Recherche = "Rechercher un libellé, une référence, un compte…",
            Criteres = ["Journal", "Exercice", "N° de pièce", "Du", "Au"],
            Valider = "Enregistrer la pièce",
            Rang = 6,
            Etats = EtatsEcran.Trois("À saisir", "En cours", "Enregistrée"),
            Groupes = GroupesJournaux,
            // Par lot : des pièces simples d'un compte débité et d'un compte crédité (un relevé, des frais), une par ligne, le journal et
            // l'exercice saisis une fois.
            ChampsParLigne = ["Pièce › Date comptable", "Pièce › Libellé", "Pièce › Référence", "Lignes › Compte débité", "Lignes › Compte crédité", "Lignes › Montant"],
            Marches =
            [
                Marche("Pièce", "Le journal (actif) et la date sont obligatoires ; l'exercice, s'il est vide, est celui (ouvert ou pré-clôturé) qui contient " +
                    "la date, et la date doit lui appartenir. Le compteur du journal pour l'exercice donne le numéro de la pièce. Le libellé et la référence " +
                    "valent pour les lignes qui n'en ont pas.", true,
                    Champ.Requis("Journal"), "Exercice", Champ.Requis("Date comptable"), "Libellé", "Référence"),
                Marche("Lignes", "Une ligne par compte : son libellé (vide : celui de la ligne précédente, puis celui de la pièce), sa référence, un " +
                    "montant au débit OU au crédit ; ou, pour une pièce simple, le compte débité, le compte crédité et le montant. Contrôlés en rouge : un " +
                    "compte inconnu ou interdit au journal, un compte deux fois dans la pièce, un mouvement bancaire sur un exercice pré-clôturé, une pièce " +
                    "non équilibrée, un journal de trésorerie dont la contrepartie n'est pas mouvementée ; un compte en sommeil demande « Confirmer les " +
                    "comptes en sommeil ». « Fournisseur LC » : le code du fournisseur payé par lettre-chèque, sur une ligne de banque au crédit. Les lignes " +
                    "sont modifiables, sauf si le greffe bloque la comptabilité (GRPAR_COMPTA_BLOCAGE_AUTO). « Équilibrer la pièce » la solde sur le compte " +
                    "de contrepartie du journal (une seule ligne de charge, de produit ou d'immobilisation reçoit d'abord sa TVA au taux du compte). Une " +
                    "charge ou un produit dont le taux a un compte de TVA doit avoir sa TVA dans la pièce, au taux : sinon « Confirmer la TVA ».", true,
                    Champ.ListeEditable("Lignes", "Compte", "Libellé", "Référence", "Débit", "Crédit", "Fournisseur LC"), "Compte débité", "Compte crédité",
                    Champ.Montant("Montant"), Champ.Case("Équilibrer la pièce"), Champ.Case("Confirmer les comptes en sommeil"), Champ.Case("Confirmer la TVA")),
            ],
            Lignes =
            [
                Ligne("Pièce n° 868 · LCL", "05/12/2026 · Frais bancaires · 2 lignes · débit 18,40 € · crédit 18,40 € · exercice E2026 · modifiable", GroupesJournaux[0], "Validee", 0, 1),
                Ligne("Pièce n° 867 · OD", "04/12/2026 · Régularisation REG · 2 lignes · débit 120,00 € · crédit 120,00 € · exercice E2026 · figée", GroupesJournaux[1], "Validee", 0, 1),
                Ligne("Pièce n° 866 · LCL", "03/12/2026 · Transfert auto. (remises en banque) · 2 lignes · débit 1 480,00 € · exercice E2026 · figée", GroupesJournaux[0], "Validee", 0, 1),
                Ligne("Pièce n° 865 · TVA", "30/11/2026 · Solde TVA collect. (novembre 2026) · 4 lignes · exercice E2026 · figée", GroupesJournaux[1], "Validee", 0, 1),
                Ligne("Pièce n° 864 · CAISSE", "28/11/2026 · Apport en caisse · 2 lignes · débit 200,00 € · exercice E2026 · modifiable", GroupesJournaux[0], "Validee", 0, 1),
                Ligne("Pièce n° 1 · ANOUVEAU", "01/01/2026 · Report à nouveau · 6 lignes · exercice E2026 · figée", GroupesJournaux[2], "Validee", 0, 1),
            ],
        },

        // ---- Passage en comptabilité (FrmComptaPAssageEnCompta.frm : m_RemplirLsv :186-300, cmdValider_Click :44-75, Lancertransfert :357-405 ;
        // COMPTABILISATION.cls TransfererRemisDeGestCoVersCompta :333-531).
        new DescripteurEcran
        {
            Code = "PROC_PASSAGE_COMPTA", Titre = "Passage en comptabilité", Sujet = "remis à transférer",
            Forme = FormeEcran.File,
            Recherche = "Rechercher un numéro de remis…",
            Criteres = ["Encaissé au plus tard le", "Banque"],
            Valider = "Transférer en comptabilité",
            Gestes = ["Transférer en comptabilité"],
            Parametres = [Champ.Date("Date comptable"), Champ.Case("Grouper les encaissements")],
            Confirmations = new Dictionary<string, string>
            {
                // cmdValider_Click (:66-68), au mot près.
                ["Transférer en comptabilité"] = "En validant, vous allez transférer les remis sélectionnés en compta. Confirmez-vous ?",
            },
            Rang = 6,
            Etats = EtatsEcran.Trois("À transférer", "En cours", "Transféré"),
            Groupes = DomaineExpressoEncaissements.GroupesModes,
            Sections =
            [
                Marche("Remis à transférer", "Un remis par ligne : les encaissements remis en banque, pas encore comptabilisés, encaissés au plus tard le jour. " +
                    "Un remis sur plus d'une banque, sans banque, ou de plusieurs modes de paiement est une anomalie : la ligne est rouge.", true,
                    "Encaissé au plus tard le", "Banque"),
                Marche("Transfert", "Une pièce par remis, au journal dont la banque est la contrepartie (sinon le journal par défaut du greffe, sinon OD), " +
                    "dans l'exercice de la date : le compte d'attente 47199999 au crédit, la banque au débit -- en une ligne si les encaissements sont " +
                    "groupés, sinon une par encaissement (jamais groupés pour des remboursements). La date comptable est celle du dernier encaissement du " +
                    "remis, ou celle saisie : jamais future, jamais avant la dernière période de TVA validée. Les encaissements passent comptabilisés.", true,
                    "Date comptable", "Grouper les encaissements"),
            ],
            Lignes =
            [
                Ligne("Remis n° 23889", "banque LCL · compte 51200000 · 24 encaissements · 8 136,30 € · mode CH · le 08/11/2026", "Chèques", "AFaire"),
                Ligne("Remis n° 23890", "banque LCL · compte 51200000 · 31 encaissements · 13 471,92 € · mode CB · groupé · le 09/11/2026", "Cartes bancaires", "AFaire"),
                Ligne("Remis n° 23892", "banque CAISSE · compte 53000000 · 3 encaissements · 71,62 € · mode ES · le 08/11/2026", "Espèces", "AFaire"),
                Ligne("Remis n° 23896", "banque LCL · compte 51200000 · 5 encaissements · 6 622,83 € · mode VI · le 09/11/2026", "Virements", "AFaire"),
                Ligne("Remis n° 23897", "banque LCL · compte 51200000 · 2 encaissements · -96,00 € · mode RBT · le 09/11/2026", "Remboursements", "AFaire"),
                Ligne("Remis n° 23898", "banque CCP · compte 51400000 · 4 encaissements · 412,50 € · mode CH · le 10/11/2026", "Chèques", "AFaire"),
            ],
        },

        // ---- Rapprochement bancaire (frmComptaRapproch.frm : GetEcritures :1011-1150, lvwEcritures_DblClick :1233-1298, cmdValider_Click :601-668,
        // RafraichitMontantDuBas :836-925, cmdEdition_Click :151-295).
        new DescripteurEcran
        {
            Code = "PROC_ETAT_RAPPROCHEMENT", Titre = "Rapprochement bancaire", Sujet = "écritures bancaires",
            Forme = FormeEcran.File,
            Recherche = "Rechercher un libellé, une référence, une référence de pointage…",
            Criteres = ["Compte de banque", "Exercice", "Écritures"],
            Valider = "Pointer",
            Gestes = ["Pointer", "Dépointer", "Éditer l'état de rapprochement"],
            Parametres = [Champ.Texte("Référence de pointage"), Champ.Date("Date de pointage"), Champ.Montant("Solde en banque"), Champ.Liste("Sens du solde", "Crédit", "Débit"),
                          Champ.Fichier("Relevé de pointage")],
            // frmComptaRapproch.frm m_lecturefichier et m_PointerAuto (:1080-1218) : le pointage automatique d'un relevé, sans ligne cochée.
            GesteAjout = "Pointer par fichier",
            Rang = 6,
            Etats = EtatsEcran.Trois("Non pointée", "En cours", "Pointée"),
            EtatsGestes = new Dictionary<string, string[]>
            {
                ["Pointer"] = ["AFaire"], ["Dépointer"] = ["Validee"], ["Éditer l'état de rapprochement"] = ["AFaire", "EnCours", "Validee"],
            },
            Groupes = ["Écritures bancaires"], // un seul : un pointage de débits et de crédits part d'un même solde (LecteurRapprochementBancaire.Ligne)
            Sections =
            [
                Marche("Compte et écritures", "Le compte de banque (classe 5, le premier par défaut), l'exercice ouvert (le dernier commencé par défaut), et " +
                    "les écritures « Non pointées » (par défaut), « Pointées » ou « Toutes ».", true, "Compte de banque", "Exercice", "Écritures"),
                Marche("Pointage", "Pointer : la référence du relevé est obligatoire, la date de pointage est le jour par défaut. La première fois pour ce " +
                    "compte, saisissez le solde de DÉBUT de relevé et son sens. Le solde en banque du compte suit chaque écriture pointée ou dépointée.", true,
                    "Référence de pointage", "Date de pointage", "Solde en banque", "Sens du solde"),
                Marche("État de rapprochement", "Les écritures du compte non pointées à la date de pointage, avec le solde comptable et le solde du relevé " +
                    "(Expresso_ERB.rpt), posées dans la file des éditions.", false),
            ],
            Lignes =
            [
                Ligne("Pièce n° 1 · LCL", "08/11/2026 · Transfert auto. (remises en banque) · Remis N° 23889 · débit 8 136,30 € · non pointée", "Écritures bancaires", "AFaire"),
                Ligne("Pièce n° 2 · LCL", "09/11/2026 · Transfert auto. (remises en banque) · Remis N° 23890 · débit 13 471,92 € · pointée le 16/11/2026 (16/11/2026)", "Écritures bancaires", "Validee"),
                Ligne("Pièce n° 12 · LCL", "12/11/2026 · Frais bancaires · crédit 18,40 € · non pointée", "Écritures bancaires", "AFaire"),
                Ligne("Pièce n° 15 · LCL", "14/11/2026 · Paiement TVA (octobre 2026) · crédit 2 410,00 € · pointée le 25/11/2026 (25/11/2026)", "Écritures bancaires", "Validee"),
                Ligne("Pièce n° 18 · LCL", "16/11/2026 · Transfert auto. (remises en banque) · Remis N° 23898 · débit 412,50 € · non pointée", "Écritures bancaires", "AFaire"),
                Ligne("Pièce n° 21 · LCL", "18/11/2026 · Lettre-chèque fournisseur · crédit 96,00 € · non pointée", "Écritures bancaires", "AFaire"),
            ],
        },

        // ---- Clôture des journaux (frmComptaClotureJournaux.frm : m_RafraichirPeriodes :150-190, cmdFiger_Click :43-82).
        new DescripteurEcran
        {
            Code = "PROC_CLOTJOURNAUX", Titre = "Clôture des journaux", Sujet = "périodes à clôturer",
            Forme = FormeEcran.File,
            Recherche = "Rechercher un journal…",
            Criteres = ["Exercice", "Journal"],
            Valider = "Clôturer les périodes",
            Gestes = ["Clôturer les périodes"],
            Confirmations = new Dictionary<string, string>
            {
                // cmdFiger_Click (:59-61), au mot près.
                ["Clôturer les périodes"] = "Confirmez-vous la clôture des journaux sélectionnés pour les périodes choisies ? Suite à cette manipulation, les écritures concernées ne seront plus modifiables.",
            },
            Rang = 6,
            Etats = EtatsEcran.Trois("À clôturer", "En cours", "Clôturé"),
            Groupes = GroupesJournaux,
            Sections =
            [
                Marche("Périodes", "Une ligne par journal actif et par mois de l'exercice (ouvert ou pré-clôturé ; celui du jour par défaut) qui a des écritures " +
                    "modifiables. Clôturer une ligne fige toutes les écritures de ce journal pour ce mois : elles ne sont plus modifiables, et la ligne quitte " +
                    "la liste. Plusieurs lignes cochées : une clôture partielle par ligne, chacune refusée en rouge si elle ne passe pas.", true,
                    "Exercice", "Journal"),
            ],
            Lignes =
            [
                Ligne("LCL · octobre 2026", "LCL · 46 écritures modifiables · exercice E2026", GroupesJournaux[0], "AFaire"),
                Ligne("LCL · novembre 2026", "LCL · 52 écritures modifiables · exercice E2026", GroupesJournaux[0], "AFaire"),
                Ligne("OD · novembre 2026", "JOURNAL D'OD · 4 écritures modifiables · exercice E2026", GroupesJournaux[1], "AFaire"),
                Ligne("TVA · novembre 2026", "JOURNAL DE TVA · 6 écritures modifiables · exercice E2026", GroupesJournaux[1], "AFaire"),
                Ligne("CAISSE · novembre 2026", "JOURNAL DE CAISSE · 12 écritures modifiables · exercice E2026", GroupesJournaux[0], "AFaire"),
                Ligne("ANOUVEAU · janvier 2026", "JOURNAL D'À NOUVEAUX · 6 écritures modifiables · exercice E2026", GroupesJournaux[2], "AFaire"),
            ],
        },

        // ---- Éditions comptables (frmComptaEdition.frm : m_ImprJournal :570-692, m_ImprGrandLivre :1098-1278, m_ImprBalance :1465-1540).
        new DescripteurEcran
        {
            Code = "PROC_COMPTA_EDIT", Titre = "Éditions comptables", Sujet = "comptes mouvementés",
            Forme = FormeEcran.Etat,
            Parametres =
            [
                Champ.Liste("Édition", "Balance générale", "Grand livre", "Journal des écritures"), Champ.Texte("Exercice"), Champ.Date("Du"), Champ.Date("Au"),
                Champ.Texte("Journaux"), Champ.Texte("Comptes"),
            ],
            Colonnes = ["Compte", "Libellé", Champ.Montant("Débit"), Champ.Montant("Crédit"), Champ.Montant("Solde")],
            Gestes = ["Visualiser"],
            Recherche = "Rechercher un compte : numéro ou libellé…",
            Criteres = ["Édition", "Exercice", "Du", "Au", "Journaux", "Comptes"],
            Valider = "Visualiser",
            ParametresCherchent = true, // l'écrivain relit TOUTES les écritures de ses paramètres : une liste coupée au plafond s'édite entière
            Rang = 6,
            Etats = EtatsEcran.Trois("Solde débiteur", "Solde créditeur", "Soldé"),
            Groupes = ["Classe 1", "Classe 2", "Classe 3", "Classe 4", "Classe 5", "Classe 6", "Classe 7", "Autres classes"],
            Sections =
            [
                Marche("Critères", "L'exercice (celui du jour par défaut), la période (l'exercice entier par défaut), les journaux et les racines de comptes " +
                    "séparés par des virgules (vides : tous). La liste montre la balance des comptes de la période, hors journal de clôture.", true,
                    "Exercice", "Du", "Au", "Journaux", "Comptes"),
                Marche("Visualiser", "Pose l'édition choisie dans la file des éditions, avec le titre de RIG v2 : le journal des écritures " +
                    "(Expresso_Compta_Journal.rpt), le grand livre (Expresso_Compta_GrandLivre.rpt) ou la balance générale (Expresso_Compta_Balance.rpt). " +
                    "Sans écriture : « Aucune écriture correspondant à vos critères n'a été trouvée. L'édition est annulée. ».", true, "Édition"),
            ],
            Lignes =
            [
                Ligne("41100000", "Clients · débit 42 180,00 € · crédit 39 950,00 € · solde débiteur 2 230,00 €", "Classe 4", "AFaire") with
                    { Valeurs = ["41100000", "Clients", "42180.00", "39950.00", "2230.00"] },
                Ligne("47199999", "Compte d'attente des remises · débit 18 420,00 € · crédit 18 420,00 € · soldé", "Classe 4", "Validee") with
                    { Valeurs = ["47199999", "Compte d'attente des remises", "18420.00", "18420.00", "0.00"] },
                Ligne("51200000", "Banque principale · débit 18 420,00 € · crédit 6 210,00 € · solde débiteur 12 210,00 €", "Classe 5", "AFaire") with
                    { Valeurs = ["51200000", "Banque principale", "18420.00", "6210.00", "12210.00"] },
                Ligne("70600000", "Émoluments · crédit 31 640,00 € · solde créditeur 31 640,00 €", "Classe 7", "EnCours") with
                    { Valeurs = ["70600000", "Émoluments", "0.00", "31640.00", "-31640.00"] },
                Ligne("62600000", "Frais postaux · débit 1 284,10 € · solde débiteur 1 284,10 €", "Classe 6", "AFaire") with
                    { Valeurs = ["62600000", "Frais postaux", "1284.10", "0.00", "1284.10"] },
                Ligne("44571300", "TVA collectée 20 % · crédit 6 328,00 € · solde créditeur 6 328,00 €", "Classe 4", "EnCours") with
                    { Valeurs = ["44571300", "TVA collectée 20 %", "0.00", "6328.00", "-6328.00"] },
            ],
        },

        // ---- Édition de TVA (FrmEditionTVA.frm ; frmComptaEdition.frm m_ImprTVA :1542-1975, m_TVACrystal :2207-2358).
        new DescripteurEcran
        {
            Code = "PROC_JTVA", Titre = "Édition de TVA", Sujet = "comptes de TVA",
            Forme = FormeEcran.Etat,
            Parametres =
            [
                Champ.Texte("Mois"), Champ.Case("Reprendre le brouillon"), Champ.Case("Malgré la période précédente non validée"),
                Champ.Case("Régularisations REG saisies"), Champ.Case("Malgré les comptes en 8 ou non assujettis"), Champ.Case("Payer la TVA due"),
            ],
            Colonnes = ["Compte", "Libellé", Champ.Montant("Débit"), Champ.Montant("Crédit"), "Mois de TVA"],
            // « Visualiser » = l'édition mensuelle en brouillon (optBrouillon) ; « Valider la période » = optDefinitif (frmComptaEdition.frm m_ImprTVA
            // :2568-2999), ou FrmEditionTVA.frm cmdValider_Click (:1752-1970) hors comptabilité de trésorerie.
            Gestes = ["Visualiser", "Valider la période"],
            Confirmations = new Dictionary<string, string>
            {
                ["Visualiser"] = "Vous allez lancer l'édition mensuelle de TVA du mois choisi. Le traitement peut prendre plusieurs minutes. Confirmez-vous ?",
                ["Valider la période"] = "Vous allez lancer l'édition mensuelle de TVA du mois choisi et VALIDER cette période. Le traitement peut prendre plusieurs minutes. Confirmez-vous ?",
            },
            Recherche = "Rechercher un compte de TVA…",
            Criteres = ["Mois"],
            Valider = "Visualiser",
            ParametresCherchent = true, // l'écrivain recalcule l'état entier du mois, jamais les seules lignes affichées
            Rang = 6,
            Etats = EtatsEcran.Trois("À valider", "En cours", "Validée"),
            // Un seul groupe : l'état de RIG v2 (Expresso_TVAEtat.rpt) liste les comptes sans les regrouper ; deux groupes faisaient écrire au pied
            // deux fois « TVA collectée / TVA déductible », une fois par colonne (contrôle final du lot 23, cap27.png du 10/12/2026).
            Groupes = ["Comptes de TVA"],
            Sections =
            [
                Marche("Mois", "Le mois « mm/aaaa » (par défaut celui qui suit la dernière TVA validée). L'état liste les comptes de TVA 4456 et 4457 (hors " +
                    "TVA en attente d'une SELARL), débit et crédit du début de l'exercice à la fin du mois, avec le résultat de la gestion commerciale du " +
                    "mois. Contrôlés : un exercice ouvert pour le mois, tous les encaissements de l'exercice jusqu'à la fin du mois remis et comptabilisés, " +
                    "les factures et encaissements du mois figés, aucun client en compte 8 ou non assujetti, le paramétrage des comptes de TVA complet, " +
                    "les comptes 44551000 et 44567000 présents ; un mois validé ne se réédite pas. Les questions de RIG v2 sont les cases : la période " +
                    "précédente non validée, les régularisations REG à saisir en comptabilité, reprendre le brouillon déjà fait plutôt que le refaire.", true,
                    "Mois", "Reprendre le brouillon", "Malgré la période précédente non validée", "Régularisations REG saisies", "Malgré les comptes en 8 ou non assujettis"),
                Marche("Visualiser", "Calcule la TVA des encaissements du mois, jour par jour, comme RIG v2 (clients divers et en compte, factures encaissées " +
                    "avant, autres taux), range le résultat par taux (PARAMETRE_FACTURATION « Tmmaaaa<n> »), rend le classeur du brouillon sur le poste et " +
                    "pose l'« Edition mensuelle » (et, hors SELARL, le « Contrôle TVA mensuelle ») dans la file des éditions.", true),
                Marche("Valider la période", "Valide le mois (« Tmmaaaa9 » = Validée, les dates de TVA de ses encaissements et factures) ; en comptabilité " +
                    "de trésorerie, écrit la ventilation de la TVA, la pièce de solde des comptes de TVA vers 44551000 (ou le crédit 44567000), fige les " +
                    "écritures jusqu'à la fin du mois, pose l'état et le contrôle, et, si « Payer la TVA due » est cochée, le paiement arrondi à l'euro " +
                    "(44551000 au débit, la banque de la TVA au crédit, la lettre-chèque du fournisseur de 44551000 si le greffe la demande).", true, "Payer la TVA due"),
            ],
            Lignes =
            [
                Ligne("44566000", "TVA déductible sur ABS · débit 412,30 € · NOVEMBRE 2026", "Comptes de TVA", "AFaire") with
                    { Valeurs = ["44566000", "TVA déductible sur ABS", "412.30", "0.00", "NOVEMBRE 2026"] },
                Ligne("44571300", "TVA collectée 20 % · crédit 6 328,00 € · NOVEMBRE 2026", "Comptes de TVA", "AFaire") with
                    { Valeurs = ["44571300", "TVA collectée 20 %", "0.00", "6328.00", "NOVEMBRE 2026"] },
                Ligne("44562000", "TVA déductible sur immobilisations · débit 96,00 € · NOVEMBRE 2026", "Comptes de TVA", "AFaire") with
                    { Valeurs = ["44562000", "TVA déductible sur immobilisations", "96.00", "0.00", "NOVEMBRE 2026"] },
                Ligne("44571000", "TVA collectée 19,6 % · NOVEMBRE 2026", "Comptes de TVA", "AFaire") with
                    { Valeurs = ["44571000", "TVA collectée 19,6 %", "0.00", "12.40", "NOVEMBRE 2026"] },
                Ligne("44571100", "TVA collectée 20,6 % · NOVEMBRE 2026", "Comptes de TVA", "AFaire") with
                    { Valeurs = ["44571100", "TVA collectée 20,6 %", "0.00", "4.10", "NOVEMBRE 2026"] },
                Ligne("44566100", "TVA déductible sur frais · débit 22,80 € · NOVEMBRE 2026", "Comptes de TVA", "AFaire") with
                    { Valeurs = ["44566100", "TVA déductible sur frais", "22.80", "0.00", "NOVEMBRE 2026"] },
            ],
        },

        // ---- Comptabilisation des journées (FrmComptabilisation.frm : m_RemplirLsv :330-378, cmdValider_Click :120-150, LancerCompta :156-300 ;
        // FrmBloquageCompta.frm : m_RemplirLsv :134-200, Form_Unload :219-223 ; COMPTABILISATION.cls ComptabiliserPeriode :14-92).
        new DescripteurEcran
        {
            Code = "PROC_FIGER_EXP", Titre = "Comptabilisation des journées", Sujet = "journées à comptabiliser",
            Forme = FormeEcran.File,
            Recherche = "Rechercher une journée…",
            // La colonne de la grille. Le lecteur ne cherche pas (RIG v2 liste TOUTES les journées, FrmComptabilisation.frm:448-470) : la file
            // ne montre donc aucun filtre (les critères que la base applique, CriteresCherches, sont vides).
            Criteres = ["Journée"],
            Valider = "Comptabiliser",
            Gestes = ["Comptabiliser"],
            Confirmations = new Dictionary<string, string>
            {
                // cmdValider_Click (:135-137), au mot près.
                ["Comptabiliser"] = "En validant, vous allez comptabiliser toutes les périodes sélectionnées. Confirmez-vous ?",
            },
            Rang = 6,
            Etats = EtatsEcran.Trois("À comptabiliser", "Bloquée par une affaire en cours", "Comptabilisée"),
            Groupes = ["Factures", "Encaissements", "Factures et encaissements"],
            Sections =
            [
                Marche("Journées", "Une ligne par journée qui a des factures non comptabilisées, ou des encaissements non comptabilisés (en comptabilité de " +
                    "trésorerie : les régularisations REG seules), la plus ancienne d'abord. Une journée se comptabilise après toutes celles qui la précèdent. " +
                    "Une affaire en cours de traitement (tenue par un agent) sur une journée cochée arrête tout : la journée est rouge et nomme ses affaires " +
                    "et ses demandes ; libérez-les, puis relancez.", true),
                Marche("Comptabiliser", "Fige les factures créées ce jour-là et les encaissements du jour (en trésorerie : les REG et PV encaissés au plus " +
                    "tard ce jour ; les autres se figent au passage en comptabilité). Un greffe en SELARL transfère d'abord les factures du jour en " +
                    "comptabilité : une pièce « Transfert auto. factures du jj/mm/aaaa » au journal de TVA automatique, le TTC au débit du collectif " +
                    "clients, les émoluments, débours et la TVA au crédit de leurs comptes.", true),
            ],
            Lignes =
            [
                Ligne("Journée du 01-12-2026", "14 factures non comptabilisées (1 284,60 € TTC)", "Factures", "AFaire"),
                Ligne("Journée du 02-12-2026", "9 factures non comptabilisées (842,10 € TTC) · 1 encaissement REG (-12,00 €)", "Factures et encaissements", "AFaire"),
                Ligne("Journée du 03-12-2026", "11 factures non comptabilisées (1 020,40 € TTC) · 1 affaire en cours", "Factures", "EnCours"),
                Ligne("Journée du 04-12-2026", "6 factures non comptabilisées (512,00 € TTC)", "Factures", "AFaire"),
                Ligne("Journée du 05-12-2026", "2 encaissements REG (-40,00 €)", "Encaissements", "AFaire"),
                Ligne("Journée du 08-12-2026", "17 factures non comptabilisées (1 931,25 € TTC)", "Factures", "AFaire"),
            ],
        },

        // ---- Fournisseurs (frmComptaFournisseurs.frm : m_ChargeListe :467-545, CmdMiseAjour_Click :355-465, cmdSupprimer_Click :553-600).
        new DescripteurEcran
        {
            Code = "PROC_COMPTAFOURN", Titre = "Fournisseurs", Sujet = "fournisseurs",
            Forme = FormeEcran.Referentiel,
            Colonnes =
            [
                Champ.Requis("Code"), Champ.Texte("Désignation"), Champ.Texte("Voie"), Champ.Texte("Complément"), Champ.Texte("Code postal"),
                Champ.Texte("Localité"), Champ.Texte("Compte"),
            ],
            Recherche = "Rechercher un fournisseur : code, désignation, ville…",
            // RIG v2 liste tous les fournisseurs par code (m_ChargeListe :497-498) ; la V3 y ajoute trois filtres sur les colonnes, comme les banques.
            Criteres = ["Code", "Désignation", "Compte"],
            Valider = "Valider",
            Rang = 6,
            Etats = EtatsEcran.Trois("Sans compte associé", "Avec compte", "Payé par lettre-chèque"),
            Groupes = ["Fournisseurs"],
            Sections =
            [
                Marche("Fournisseur", "Le code (8 caractères, en majuscules, unique) et la désignation ; l'adresse de la lettre-chèque. Le compte associé " +
                    "(classe 4, 6 ou 7 du plan comptable) se propose à la saisie d'une écriture payée par lettre-chèque.", true,
                    "Code", "Désignation", "Voie", "Complément", "Code postal", "Localité", "Compte"),
                Marche("Suppression", "Un fournisseur d'une écriture ou d'une ligne de modèle ne se supprime pas.", false),
            ],
            Lignes =
            [
                Ligne("ABBOUD", "M. ABBOUD Thomas · 2 rue Alphonse Allais 38400 SAINT MARTIN D'HERES · compte 61100000", "Fournisseurs", "EnCours") with
                    { Valeurs = ["ABBOUD", "M. ABBOUD Thomas", "2 rue Alphonse Allais", "", "38400", "SAINT MARTIN D'HERES", "61100000"] },
                Ligne("CPRO", "C PRO TELECOM · Plateau de Lautagne 53 avenue des Langories 26000 VALENCE · sans compte associé", "Fournisseurs", "AFaire") with
                    { Valeurs = ["CPRO", "C PRO TELECOM", "Plateau de Lautagne", "53 avenue des Langories", "26000", "VALENCE", ""] },
                Ligne("SERCAN", "SERCAN GENC · 20 T rue Raspail 38000 GRENOBLE · compte 61100000 · 3 écritures de lettre-chèque", "Fournisseurs", "Validee") with
                    { Valeurs = ["SERCAN", "SERCAN GENC", "20 T rue Raspail", "", "38000", "GRENOBLE", "61100000"] },
                Ligne("BUREAUTIC", "BUREAUTIQUE DU DAUPHINE · 14 avenue Jean Jaurès 38100 GRENOBLE · compte 60640000 · 2 écritures de lettre-chèque", "Fournisseurs", "Validee") with
                    { Valeurs = ["BUREAUTIC", "BUREAUTIQUE DU DAUPHINE", "14 avenue Jean Jaurès", "", "38100", "GRENOBLE", "60640000"] },
                Ligne("LOYER", "SCI DU PALAIS · 3 place Saint-André 38000 GRENOBLE · compte 61320000", "Fournisseurs", "EnCours") with
                    { Valeurs = ["LOYER", "SCI DU PALAIS", "3 place Saint-André", "", "38000", "GRENOBLE", "61320000"] },
                Ligne("POSTE", "LA POSTE ENTREPRISE · 7 rue de la République 38000 GRENOBLE · compte 62610000 · 5 écritures de lettre-chèque", "Fournisseurs", "Validee") with
                    { Valeurs = ["POSTE", "LA POSTE ENTREPRISE", "7 rue de la République", "", "38000", "GRENOBLE", "62610000"] },
            ],
        },

        // ---- Pièces comptables : la reprise d'une pièce enregistrée (frmComptaEcritures.frm CmdCharger_Click :830-970, cmdValider_Click :1145-1334,
        // mnuCopiePiece_Click :2778-2880, mnuInvPiece_Click :2882-2974, mnuAddModele_Click :2726-2776).
        new DescripteurEcran
        {
            Code = "PROC_COMPTA_PIECES", Titre = "Pièces comptables", Sujet = "pièces enregistrées",
            Forme = FormeEcran.Fiche,
            Recherche = "Rechercher un libellé, une référence, un compte…",
            Criteres = ["Journal", "Exercice", "N° de pièce", "Du", "Au"],
            Valider = "Enregistrer",
            Gestes = ["Copier la pièce", "Contrepasser la pièce", "Créer un modèle"],
            ParLot = false,
            Rang = 6,
            Etats = EtatsEcran.Trois("À reprendre", "Modifiable", "Figée"),
            Groupes = GroupesJournaux,
            Sections =
            [
                Marche("Pièce", "Le journal, l'exercice et le numéro de la pièce enregistrée : ils ne changent pas (pour changer une ligne de pièce, " +
                    "retirez-la et ajoutez-la dans la pièce voulue).", false, "Journal", "Exercice", "N° de pièce"),
                Marche("Lignes", "Les lignes de la pièce : modifiez une ligne, retirez-la, ou ajoutez-en une (même numéro de pièce). Une ligne figée " +
                    "(GRPAR_COMPTA_BLOCAGE_AUTO, une clôture, une TVA validée) ou pointée ne se modifie ni ne se retire ; la pièce garde au moins une ligne. " +
                    "Contrôlés en rouge comme à la saisie : la date dans l'exercice, le compte connu et permis au journal, une seule fois dans la pièce, un " +
                    "montant au débit OU au crédit, le libellé, l'équilibre et la contrepartie du journal, la TVA d'une charge ou d'un produit au taux du " +
                    "compte (sinon « Confirmer la TVA »).", true,
                    Champ.ListeEditable("Lignes", "Date", "Compte", "Libellé", "Référence", "Débit", "Crédit"), Champ.Case("Confirmer la TVA")),
                Marche("Modèle", "« Copier la pièce » en écrit une neuve, identique, à la date du jour (au dernier jour d'un exercice ouvert passé) ; " +
                    "« Contrepasser la pièce » l'écrit à l'envers, du jour, « (Annulation pièce N) » au libellé (exercice du jour seulement) ; « Créer un " +
                    "modèle » la garde dans « Modèles d'écritures » sous ce titre (obligatoire).", false, "Titre du modèle"),
            ],
            Lignes =
            [
                Ligne("Pièce n° 868 · LCL", "05/12/2026 · Frais bancaires · 2 lignes · débit 18,40 € · crédit 18,40 € · exercice E2026 · modifiable", GroupesJournaux[0], "EnCours", 0, 1, 2),
                Ligne("Pièce n° 867 · OD", "04/12/2026 · Régularisation REG · 2 lignes · débit 120,00 € · crédit 120,00 € · exercice E2026 · figée", GroupesJournaux[1], "Validee", 0, 1, 2),
                Ligne("Pièce n° 866 · LCL", "03/12/2026 · Transfert auto. (remises en banque) · 2 lignes · débit 1 480,00 € · exercice E2026 · figée", GroupesJournaux[0], "Validee", 0, 1, 2),
                Ligne("Pièce n° 864 · CAISSE", "28/11/2026 · Apport en caisse · 2 lignes · débit 200,00 € · exercice E2026 · modifiable", GroupesJournaux[0], "EnCours", 0, 1, 2),
                Ligne("Pièce n° 860 · OD", "20/11/2026 · Achat de fournitures · 3 lignes · débit 96,00 € · exercice E2026 · modifiable", GroupesJournaux[1], "EnCours", 0, 1, 2),
                Ligne("Pièce n° 1 · ANOUVEAU", "01/01/2026 · Report à nouveau · 6 lignes · exercice E2026 · figée", GroupesJournaux[2], "Validee", 0, 1, 2),
            ],
        },

        // ---- Modèles d'écritures (frmComptaModele.frm : cmdMAJ_Click :353-403, cmdSuppAuto_Click :405-426, cmdSuppModele_Click :428-443).
        new DescripteurEcran
        {
            Code = "PROC_COMPTA_MODELES", Titre = "Modèles d'écritures", Sujet = "modèles de pièce",
            Forme = FormeEcran.Referentiel,
            Colonnes = [Champ.Requis("Titre"), Champ.Texte("Journal"), Champ.Date("Prochaine écriture"), Champ.Date("Date de fin"), Champ.Nombre("Tous les"),
                        Champ.Liste("Période", "-", "Jour(s)", "Semaine(s)", "Mois(s)", "Année(s)")],
            Gestes = ["Supprimer l'automatisation"],
            Ajout = false,
            Recherche = "Rechercher un modèle…",
            Criteres = ["Automatisation"],
            Valider = "Mettre à jour",
            Rang = 6,
            Etats = EtatsEcran.Trois("Sans automatisation", "Automatisé", "Terminé"),
            Groupes = ["Modèles"],
            Sections =
            [
                Marche("Modèle", "Un modèle se crée depuis une pièce (« Pièces comptables », « Créer un modèle ») ; il garde son journal et ses lignes. Son " +
                    "titre se change ici ; le supprimer supprime aussi son automatisation.", false, "Titre", "Journal"),
                Marche("Automatisation", "La prochaine écriture (après aujourd'hui), la date de fin (après elle) et la périodicité (tous les 1 à 12 jours, " +
                    "semaines, mois ou années) se remplissent ensemble ; le service de RIG v2 écrit alors la pièce à chaque échéance. « Supprimer " +
                    "l'automatisation » garde le modèle.", false, "Prochaine écriture", "Date de fin", "Tous les", "Période"),
            ],
            Lignes =
            [
                Ligne("Loyer du greffe", "journal OD · 2 lignes · débit 1 250,00 € · prochaine écriture le 01/01/2027, tous les 1 mois(s) jusqu'au 31/12/2027", "Modèles", "EnCours") with
                    { Valeurs = ["Loyer du greffe", "OD", "01/01/2027", "31/12/2027", "1", "Mois(s)"] },
                Ligne("Frais bancaires", "journal LCL · 2 lignes · débit 18,40 € · sans automatisation", "Modèles", "AFaire") with
                    { Valeurs = ["Frais bancaires", "LCL", "", "", "", ""] },
                Ligne("Abonnement téléphone", "journal OD · 3 lignes · débit 60,00 € · prochaine écriture le 15/01/2027, tous les 1 mois(s) jusqu'au 15/12/2027", "Modèles", "EnCours") with
                    { Valeurs = ["Abonnement téléphone", "OD", "15/01/2027", "15/12/2027", "1", "Mois(s)"] },
                Ligne("Assurance", "journal OD · 2 lignes · débit 840,00 € · sans automatisation", "Modèles", "AFaire") with
                    { Valeurs = ["Assurance", "OD", "", "", "", ""] },
                Ligne("Cotisation", "journal OD · 2 lignes · débit 300,00 € · sans automatisation", "Modèles", "AFaire") with
                    { Valeurs = ["Cotisation", "OD", "", "", "", ""] },
                Ligne("Maintenance", "journal OD · 2 lignes · débit 150,00 € · sans automatisation", "Modèles", "AFaire") with
                    { Valeurs = ["Maintenance", "OD", "", "", "", ""] },
            ],
        },

        // ---- Recherche d'écritures (frmComptaRecherche.frm : cmdRechercher_Click :671-905, cmdExporter_Click :914-1015, lvwEcritures_DblClick :1184-1219).
        new DescripteurEcran
        {
            Code = "PROC_COMPTA_RECHERCHE", Titre = "Recherche d'écritures", Sujet = "écritures",
            Forme = FormeEcran.File,
            Recherche = "Rechercher un libellé, une référence, un compte…",
            // Les critères de frmComptaRecherche.frm (cmdRechercher_Click :671-905), cherchés dans la base (LecteurRechercheEcritures).
            Criteres = ["Exercice", "Journal", "Compte", "Compte commençant par", "Date du", "Date au", "Montant entre", "Montant et", "Sens", "N° pièce entre",
                        "N° pièce et", "Contenant", "Chercher dans", "Lettre-chèque à", "Pointée du", "Pointée au", "Créée du", "Créée au"],
            Valider = "Éditer la recherche",
            Gestes = ["Éditer la recherche", "Ouvrir la pièce"],
            EtatsGestes = new Dictionary<string, string[]> { ["Éditer la recherche"] = ["AFaire", "EnCours", "Validee"], ["Ouvrir la pièce"] = ["AFaire", "EnCours", "Validee"] },
            Rang = 6,
            Etats = EtatsEcran.Trois("Modifiable", "Figée", "Pointée"),
            Groupes = ["Écritures"], // un seul : « Éditer la recherche » en une édition (LecteurRechercheEcritures.Groupe)
            Sections =
            [
                Marche("Critères", "Au moins un critère (sinon rien n'est cherché) : l'exercice, le journal, le compte (exact, ou commençant par), la " +
                    "période, le montant (de 0 : à partir de 0,01) au débit, au crédit ou l'un ou l'autre, les numéros de pièce, un texte du libellé ou de " +
                    "la référence, la lettre-chèque d'un fournisseur (son code, « * » pour toutes), les dates de pointage et de création.", false,
                    "Exercice", "Journal", "Compte", "Compte commençant par", "Date du", "Date au", "Montant entre", "Montant et", "Sens", "N° pièce entre",
                    "N° pièce et", "Contenant", "Chercher dans", "Lettre-chèque à", "Pointée du", "Pointée au", "Créée du", "Créée au"),
                Marche("Gestes", "« Éditer la recherche » rend les écritures cochées dans un classeur (« Ecritures comptables ») ; « Ouvrir la pièce » " +
                    "ouvre la pièce de l'écriture cochée dans « Pièces comptables » (pas celle d'un exercice clôturé ni du journal de clôture).", false),
            ],
            Lignes =
            [
                Ligne("Pièce n° 868 · LCL · 51200000", "05/12/2026 · Frais bancaires · crédit 18,40 € · exercice E2026", "Écritures", "AFaire"),
                Ligne("Pièce n° 868 · LCL · 62700000", "05/12/2026 · Frais bancaires · débit 18,40 € · exercice E2026", "Écritures", "AFaire"),
                Ligne("Pièce n° 866 · LCL · 51200000", "03/12/2026 · Transfert auto. (remises en banque) · débit 1 480,00 € · exercice E2026 · pointée le 08/12/2026", "Écritures", "Validee"),
                Ligne("Pièce n° 866 · LCL · 47199999", "03/12/2026 · Transfert auto. (remises en banque) · crédit 1 480,00 € · exercice E2026", "Écritures", "EnCours"),
                Ligne("Pièce n° 864 · CAISSE · 53000000", "28/11/2026 · Apport en caisse · débit 200,00 € · exercice E2026", "Écritures", "AFaire"),
                Ligne("Pièce n° 864 · CAISSE · 51200000", "28/11/2026 · Apport en caisse · crédit 200,00 € · exercice E2026", "Écritures", "AFaire"),
            ],
        },

        // ---- Import d'écritures (frmComptaImport.frm : cmdIntegration_Click :275-332, m_lecturefichier :393-766, CreerPiece :775-833).
        new DescripteurEcran
        {
            Code = "PROC_COMPTA_IMPORT", Titre = "Import d'écritures", Sujet = "pièces importées",
            Forme = FormeEcran.File,
            Recherche = "Rechercher un libellé, une référence, un compte…",
            Criteres = ["Journal", "Exercice", "N° de pièce", "Du", "Au"],
            Parametres = [Champ.Fichier("Fichier d'écritures"), Champ.Liste("Format", "Macon", "Le Havre", "FEC")],
            Valider = "Importer le fichier",
            GesteAjout = "Importer le fichier",
            Rang = 6,
            Etats = EtatsEcran.Trois("À reprendre", "En cours", "Enregistrée"),
            Groupes = GroupesJournaux,
            Sections =
            [
                Marche("Fichier", "« Macon » (CSV « ; » de la feuille : une ligne vide entre deux pièces ; colonnes 3 la date, 4 le compte, 6 la référence, " +
                    "9 le libellé, 11 le débit, 12 le crédit) : un seul exercice ouvert, des comptes du plan comptable, pas de compte bancaire sur un exercice " +
                    "pré-clôturé ; les pièces au journal OD. « Le Havre » (« ; », 8 champs) et le FEC (son nom porte « FECaaaammjj ») créent les journaux et " +
                    "les comptes qui manquent ; chaque pièce doit être équilibrée, sinon rien n'est écrit.", true, "Fichier d'écritures", "Format"),
            ],
            Lignes =
            [
                Ligne("Pièce n° 870 · OD", "10/12/2026 · Écritures du cabinet · 4 lignes · débit 2 400,00 € · crédit 2 400,00 € · exercice E2026 · modifiable", GroupesJournaux[1], "Validee"),
                Ligne("Pièce n° 869 · OD", "10/12/2026 · Écritures du cabinet · 2 lignes · débit 380,00 € · crédit 380,00 € · exercice E2026 · modifiable", GroupesJournaux[1], "Validee"),
                Ligne("Pièce n° 868 · LCL", "05/12/2026 · Frais bancaires · 2 lignes · débit 18,40 € · exercice E2026 · modifiable", GroupesJournaux[0], "Validee"),
                Ligne("Pièce n° 867 · OD", "04/12/2026 · Régularisation REG · 2 lignes · débit 120,00 € · exercice E2026 · figée", GroupesJournaux[1], "Validee"),
                Ligne("Pièce n° 866 · LCL", "03/12/2026 · Transfert auto. (remises en banque) · 2 lignes · exercice E2026 · figée", GroupesJournaux[0], "Validee"),
                Ligne("Pièce n° 1 · ANOUVEAU", "01/01/2026 · Report à nouveau · 6 lignes · exercice E2026 · figée", GroupesJournaux[2], "Validee"),
            ],
        },

        // ---- Lettres-chèques des fournisseurs (frmComptaLCFournisseurs.frm : CmdCharger_Click :426-484, cmdImprimer_Click :499-535, MaJCompteur :844-874).
        new DescripteurEcran
        {
            Code = "PROC_COMPTA_LCFOURN", Titre = "LC des fournisseurs", Sujet = "lettres-chèques à éditer",
            Forme = FormeEcran.File,
            Recherche = "Rechercher un fournisseur, un libellé…",
            Criteres = ["Banque", "Du", "Au"],
            Parametres = [Champ.Texte("N° de la première lettre-chèque"), Champ.Case("Reporter le n° du chèque en référence")],
            Valider = "Imprimer les lettres-chèques",
            Gestes = ["Imprimer les lettres-chèques", "Liste des écritures"],
            Confirmations = new Dictionary<string, string>
            {
                ["Imprimer les lettres-chèques"] = "Vous êtes sur le point de lancer l'impression des lettres-chèques pour les lignes sélectionnées. Voulez-vous continuer ?",
            },
            Rang = 6,
            Etats = EtatsEcran.Trois("À éditer", "En cours", "Éditée"),
            Groupes = ["Banques"],
            Sections =
            [
                Marche("Écritures", "Les écritures payées par lettre-chèque à un fournisseur (une ligne de banque au crédit, saisie avec son code fournisseur), " +
                    "sur une banque qui fait les lettres-chèques fournisseurs, pas encore éditées ; une banque à la fois.", false, "Banque", "Du", "Au"),
                Marche("Édition", "Les lettres-chèques se numérotent à partir du compteur de la banque (ou du numéro saisi) ; chaque écriture est marquée " +
                    "éditée du jour (et sa référence devient « CH N°n » si demandé), le compteur avance, la lettre (et son duplicata si le greffe le veut) " +
                    "va dans la file des éditions. « Liste des écritures » édite la liste sans rien marquer.", false,
                    "N° de la première lettre-chèque", "Reporter le n° du chèque en référence"),
            ],
            Lignes =
            [
                Ligne("Pièce n° 871 · LA POSTE ENTREPRISE", "09/12/2026 · Affranchissements · 412,30 € · fournisseur POSTE", "Banques", "AFaire"),
                Ligne("Pièce n° 872 · C PRO TELECOM", "09/12/2026 · Téléphonie · 96,00 € · fournisseur CPRO", "Banques", "AFaire"),
                Ligne("Pièce n° 873 · M. ABBOUD Thomas", "10/12/2026 · Ménage des locaux · 250,00 € · fournisseur ABBOUD", "Banques", "AFaire"),
                Ligne("Pièce n° 874 · SERCAN GENC", "10/12/2026 · Travaux · 1 200,00 € · fournisseur SERCAN", "Banques", "AFaire"),
                Ligne("Pièce n° 875 · LA POSTE ENTREPRISE", "11/12/2026 · Recommandés · 58,80 € · fournisseur POSTE", "Banques", "AFaire"),
                Ligne("Pièce n° 876 · C PRO TELECOM", "11/12/2026 · Maintenance · 60,00 € · fournisseur CPRO", "Banques", "AFaire"),
            ],
        },

        // ---- Correction d'erreur (FrmTraitement.frm, menu MOULINETTEPC : cmdLancer_Click :391-459, cmdLancer2_Click :461-600).
        new DescripteurEcran
        {
            Code = "PROC_MOULINETTEPC", Titre = "Correction d'erreur", Sujet = "erreurs à corriger",
            Forme = FormeEcran.File,
            Recherche = "Rechercher une PC, une facture…",
            Criteres = ["Année (AA)"],
            Valider = "Créer le compte client",
            Gestes = ["Créer le compte client", "Créer la demande"],
            Confirmations = new Dictionary<string, string>
            {
                ["Créer le compte client"] = "Confirmez-vous le lancement de la moulinette ?",
                ["Créer la demande"] = "Confirmez-vous le lancement du correctif (création des demandes manquantes) ?",
            },
            Rang = 6,
            Etats = EtatsEcran.Trois("À corriger", "En cours", "Corrigée"),
            Groupes = ["PC sans compte client", "Factures sans demande"],
            Sections =
            [
                Marche("PC sans compte client", "Les procédures collectives sans compte client (ou au client « N_AFFECT ») : « Créer le compte client » crée " +
                    "le compte de la PC (abrégé = les 8 derniers caractères du numéro, groupe PC, compte 41100199) à l'adresse de l'entreprise, et le lui " +
                    "rattache.", false),
                Marche("Factures sans demande", "Les factures dont la demande n'existe pas (de l'année « AA » choisie) : « Créer la demande » crée l'arrivée " +
                    "et la demande FACT validée « Récupération facture sans demande » de son affaire, et la rattache à la facture et à ses articles.", false, "Année (AA)"),
            ],
            Lignes =
            [
                Ligne("PC 2009J00085", "SARL EXEMPLE · sans compte client", "PC sans compte client", "AFaire"),
                Ligne("PC 2010J00012", "SAS MODELE · sans compte client", "PC sans compte client", "AFaire"),
                Ligne("PC 2011J00140", "EURL DEMO · sans compte client", "PC sans compte client", "AFaire"),
                Ligne("Facture 26-001234", "04/03/2026 · 6,40 € · sans demande", "Factures sans demande", "AFaire"),
                Ligne("Facture 26-001240", "05/03/2026 · 3,20 € · demande D2606400012 introuvable", "Factures sans demande", "AFaire"),
                Ligne("Facture 26-001251", "07/03/2026 · 12,80 € · sans demande", "Factures sans demande", "AFaire"),
            ],
        },
    ];

    private static MarcheEcran Marche(string titre, string consigne, bool obligatoire, params ChampEcran[] champs) =>
        new(titre, consigne, obligatoire, champs);

    private static LigneEcran Ligne(string nom, string precisions, string groupe, string etat, params int[] faites) =>
        new(nom, precisions, groupe, etat, faites);
}
