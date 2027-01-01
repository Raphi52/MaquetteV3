using System.Globalization;

namespace RigV3Desktop.Pont.EcransGeneres;

// LES COMPTES DES PROCÉDURES COLLECTIVES, LES CRÉANCES ET LE TRÉSOR DANS L'EXPRESSO (lot 24 du plan-0b5d53ce, « Expresso 5/6 », 10/12/2026 ;
// choix de l'utilisateur du 03/12 : l'Expresso EN ENTIER). Source faisant foi : le programme VB6 Expresso,
// D:\RigApplication\Source\VB6\Exe\Rig\RIG_Factu_Expresso -- l'onglet « Procédures coll. » de frmLeft.frm (m_InitListbar :1237-1250, les
// fenêtres ouvertes par LancementOutil :790-850) et les libellés du menu dans EXPRESSO_MENU (RIG_DEV : PCENCAISS « Provision multi-compte
// PC », FACTPCMASSE « Saisie rapide de factures PC », FACTPCMASSEACTE « Saisie rapide d'actes d'huissiers », PCORDTRESOR « Ordonnances au
// Trésor », PAYEURAFFECT « Affect. T. Payeur défaut (écritures futures) », PCLENCAISS « Liste des encaissements PC », GESTPCTPG, PCETAT). Rangés
// au menu (Pont/MenuAccueil.cs), domaine comptabilité : opérations « Comptes PC » (les saisies et la gestion des comptes), « Créances PC » et
// « Trésor et états PC ».
//
// Écrans de ce fichier et leurs fenêtres VB6 :
//   - PROC_PCENCAISS « Provision multi-compte PC » : frmPCEncaiss (un encaissement ventilé sur plusieurs comptes PC d'un même tiers payeur) ;
//   - PROC_FACTPCMASSE « Saisie rapide de factures PC » et PROC_FACTPCMASSEACTE « Saisie rapide d'actes d'huissiers » : frmFactPCEnMasse
//     (strMode vide ou « ACTE ») -- une facture par ligne de la grille, c'est-à-dire le mode « Par lot » de la saisie ;
//   - PROC_CREANCEPC « Créances d'une PC » : frmCreanceNouvelle (« Ajout d'une nouvelle créance », admise ou contestée), ouverte par
//     frmCreancesReedit (« Edition / Ajout ») de frmGestionCreances ;
//   - PROC_PCORDTRESOR « Ordonnances au Trésor » : frmOrdonnanceTresor (la demande au Trésor des comptes PC dus par le TPG) ;
//   - PROC_PAYEURAFFECT « Tiers payeur par défaut » : frmAffectPyeurPC (le compte et le payeur par défaut d'une PC ou d'une prévention) ;
//   - PROC_PCLENCAISS « Liste des encaissements PC » : frmPCListeEncaiss ;
//   - PROC_PCTPG « PC demandées au Trésor » : frmPCTPG (menu GESTPCTPG : refaire une demande au Trésor, l'ordonnance supprimée ou gardée) ;
//   - PROC_PCETAT « État des comptes PC » : frmEtatCptPC (Expresso_EtatCptesPC.rpt, par PC ou par tiers payeur) ;
//   - PROC_RELCPTEPC « Gestion des comptes PC » : frmReleveCptePC (le relevé de compte PC, la mise en sommeil, le passage des écritures, la
//     perte et le profit, la provision, et sur un compte : provisionner, porter une facture, avoir global) ;
//   - PROC_PCCHANGEPYEUR « Affectation des écritures PC » : frmPCChangePyeur (le tiers payeur des factures et encaissements d'une PC) ;
//   - PROC_RECAPPCPYEUR « Écritures par tiers payeur » : frmRecapPCPyeur (les écritures des tiers payeurs non principaux, leur relevé) ;
//   - PROC_PCREPART « Ventilation du coût des PC » : frmPCReppart (Expresso_PCRepart.rpt) ;
//   - PROC_CREANCECTRL « Contrôle des créances en attente » : frmCreanceControle et frmCreanceConstestation (ouvertes par frmGestionCreances),
//     puis l'intégration ;
//   - PROC_CREANCESREEDIT « Créances intégrées d'une PC » : frmCreancesReedit (rééditions et suppression).
// Lecteurs et écrivains : Serveur/Socle/EcransGeneres/LecteurComptesPc.cs, EcrivainComptesPc.cs (comptes, factures, tiers payeurs,
// éditions), EcrivainGestionComptesPc.cs (gestion des comptes, affectation, tiers payeurs, ventilation, relevé de compte PC),
// EcrivainCreancesExpresso.cs et EcrivainCreancesControle.cs (créances), EcrivainOrdonnancesTresor.cs (Trésor). Les éditions Crystal de RIG v2
// sont posées dans la file des éditions (EditionsEtatsV2.PoserAsync), comme les autres états de la V3.
// L'intégration des créances d'un FICHIER (frmGestionCreances « Choisir un fichier », « Intégrer ce fichier ») est celle de « Intégrer des
// créances » (PROC_INTEGCREANCE, lots 8 et 27 : mêmes tables).
//   - PROC_EDNOTIF « Lettres-chèques des notifications » : frmEditionNotification (menus EDNOTIF et EDNOTIFEDI, un seul écran : le critère
//     « Greffes EDI ») -- rangé au menu « Banque », avec les autres lettres-chèques ; lecteur et écrivain : EcrivainNotificationsLc.cs.
//
// Les lignes d'exemple sont ANONYMES (noms fictifs) : la base du greffe les remplace quand le lecteur répond.
public sealed class DomaineExpressoPc : IDomaineEcrans
{
    public IEnumerable<DescripteurEcran> Ecrans() =>
    [
        // ---- Provision multi-compte PC (frmPCEncaiss.frm) : l'étape 1 « Saisissez l'encaissement à ventiler » (cmdValider_Click :1043-1057,
        // m_VerifierSaisie :1300-1328), puis l'étape 2 « Ventilation de l'encaissement » (m_RemplirGrid :1059-1189 : les comptes PC débiteurs du
        // tiers payeur à la date du relevé) et « Valider » (CmdValiderGlobal_Click :1330-1461).
        new DescripteurEcran
        {
            Code = "PROC_PCENCAISS", Titre = "Provision multi-compte PC", Sujet = "provisions multi-comptes",
            Forme = FormeEcran.Saisie,
            ParLot = false, // un encaissement à la fois : la grille des comptes EST la ventilation
            Recherche = "Rechercher un tiers payeur, un payeur, un numéro de titre…",
            Criteres = ["Tiers payeur", "Payeur", "N° de titre", "Encaissé du", "Encaissé au"],
            Valider = "Valider",
            Rang = 6,
            Etats = EtatsEcran.Trois("À saisir", "En cours", "Ventilée"),
            Groupes = ["Provisions multi-comptes"],
            Marches =
            [
                Marche("Encaissement", "Le tiers payeur (abrégé d'un payeur principal ; TPG par défaut), la date d'envoi du relevé du mandataire (les " +
                    "écritures jusqu'à cette date), le mode de paiement (son code), le montant, le payeur (obligatoire hors espèces), la banque, le " +
                    "numéro de titre ; la date d'encaissement pour un virement (sinon aujourd'hui, jamais après aujourd'hui ni avant la dernière " +
                    "TVA validée). TPG : « Date d'envoi exacte » ne prend que les écritures demandées au Trésor ce jour-là. « Proposition " +
                    "automatique » cherche les comptes dont le restant dû solde le montant.", true,
                    Champ.Requis("Tiers payeur"), Champ.Date("Date d'envoi du relevé").Requis(), Champ.Case("Date d'envoi exacte"),
                    Champ.Requis("Mode de paiement"), Champ.Montant("Montant").Requis(), "Payeur", "Banque", "N° de titre",
                    Champ.Date("Date d'encaissement"), Champ.Case("Proposition automatique")),
                Marche("Ventilation", "Les comptes PC du tiers payeur qui ont un restant dû à la date du relevé, comme la grille de RIG v2 : saisissez " +
                    "le montant ventilé sur chaque compte (vide : le compte n'est pas ventilé). Le total ventilé doit égaler le montant. « À " +
                    "clôturer » met le compte en sommeil : seulement s'il est soldé pour tous ses tiers payeurs, au rompu près.", true,
                    Champ.ListeEditable("Comptes PC", "Compte", "N° PC", "Restant dû", "Montant", "À clôturer")),
            ],
            Lignes =
            [
                Ligne("Provision TPG du 01/12/2026", $"{Euros(152_340)} · 3 comptes PC · chèque n° 0012457", "Provisions multi-comptes", "Validee", 0, 1),
                Ligne("Provision BARBEY du 28/11/2026", $"{Euros(48_600)} · 2 comptes PC · virement", "Provisions multi-comptes", "Validee", 0, 1),
                Ligne("Provision TPG du 15/11/2026", $"{Euros(31_215)} · 4 comptes PC · chèque n° 0011893", "Provisions multi-comptes", "Validee", 0, 1),
                Ligne("Provision DUCLOS du 06/11/2026", $"{Euros(22_870)} · 2 comptes PC · chèque n° 0011702", "Provisions multi-comptes", "Validee", 0, 1),
                Ligne("Provision TPG du 30/10/2026", $"{Euros(64_120)} · 5 comptes PC · virement", "Provisions multi-comptes", "Validee", 0, 1),
                Ligne("Provision MARCEAU du 21/10/2026", $"{Euros(9_980)} · 1 compte PC mis en sommeil · chèque n° 0011540", "Provisions multi-comptes", "Validee", 0, 1),
            ],
        },

        Saisie("PROC_FACTPCMASSE", "Saisie rapide de factures PC",
            "Une facture par ligne de la grille de RIG v2 : en « Par lot », une ligne par facture, puis « Valider le lot » (« Créer les factures ») ; " +
            "chaque facture refusée reste en rouge avec son message, les autres sont créées."),
        Saisie("PROC_FACTPCMASSEACTE", "Saisie rapide d'actes d'huissiers",
            "Le même outil en mode « actes d'huissiers » : l'article par défaut est celui du réglage EXPRESSO_ART_HUISSIER ; seuls les débours se " +
            "saisissent (PUHT, BODACC et TTC suivent l'article)."),

        // ---- Créances d'une PC (frmCreanceNouvelle.frm, « Ajout d'une nouvelle créance » ; cmdValider_Click :911-1068) : la créance admise
        // (état 1) ou contestée (état 2) écrite dans CREANCE_TRANSITOIRE (PlugsEtcrea.insertionGenerique, fichier « AMITEL »), puis intégrée
        // aussitôt (frmGestionCreances.m_InsertionCreanceRIG / m_InsertionContestRIG).
        new DescripteurEcran
        {
            Code = "PROC_CREANCEPC", Titre = "Créances d'une PC", Sujet = "créances ajoutées",
            Forme = FormeEcran.Saisie,
            Recherche = "Rechercher une PC, un créancier…",
            Criteres = ["N° de PC", "Créancier"],
            Valider = "Valider",
            Rang = 6,
            Etats = EtatsEcran.Trois("À saisir", "En cours", "Intégrée"),
            Groupes = ["Admissions", "Contestations"],
            ChampsParLigne = ["Procédure › N° de PC", "Créancier › Nom", "Montants › Chiro. échu", "Montants › Priv. échu", "Montants › Rejeté"],
            Marches =
            [
                Marche("Procédure", "La PC de la créance (son numéro ; « 26RJ0080 » se lit 2026RJ0080) et l'état : « 1 - Admise » ou « 2 - Contestée ». " +
                    "Une PC sans date d'ouverture ni de solution est refusée (RIG v2 ne sait pas quelle édition faire).", true,
                    Champ.Requis("N° de PC"), Champ.Liste("Etat", "1 - Admise", "2 - Contestée").Requis()),
                Marche("Créancier", "Le nom et l'adresse du créancier sont obligatoires ; « Représenté » exige le nom et l'adresse du mandataire.", true,
                    Champ.Liste("Civilité", "ND", "M", "MME", "MLLE", "PM", "ME"), Champ.Requis("Nom"), Champ.Zone("Adresse").Requis(), "Code postal",
                    "Ville", "Référence", Champ.Case("Représenté"), "Civilité du mandataire", "Nom du mandataire", Champ.Zone("Adresse du mandataire"),
                    "Code postal du mandataire", "Ville du mandataire", "Référence du mandataire"),
                Marche("Montants", "Au moins un montant. Une contestation exige le montant contesté (« Rejeté »).", true,
                    Champ.Montant("Priv. échu"), Champ.Montant("Priv. non échu"), Champ.Montant("Provisionnel privilégié"),
                    Champ.Montant("Chiro. échu"), Champ.Montant("Chiro. non échu"), Champ.Montant("Provisionnel chirographaire"),
                    Champ.Montant("Super privilégié"), Champ.Montant("Rejeté"), "Nature", Champ.Zone("Observation")),
                Marche("Audience", "Les dates de l'acte et de saisine (la saisine pas avant l'acte) ; pour une contestation, le cabinet (sa date et le " +
                    "juge, ou son numéro), l'heure, le type de classement et le lieu de l'audience (par défaut celui des paramètres).", false,
                    Champ.Date("Date acte"), Champ.Date("Date saisine"), Champ.Date("Date du cabinet"), "Cabinet", "Heure", "Type de classement",
                    "Lieu audience"),
            ],
            Lignes =
            [
                Ligne("Alpha Fournitures SARL", "PC 2026RJ0080 · admis 12 400,00 € · intégrée le 02/12/2026", "Admissions", "Validee", 0, 1, 2),
                Ligne("Bêta Leasing SA", "PC 2026RJ0080 · contesté 3 250,00 € · audience du 16/01/2027", "Contestations", "Validee", 0, 1, 2, 3),
                Ligne("Gamma Énergie SAS", "PC 2025RJ0310 · admis 980,00 € · intégrée le 28/11/2026", "Admissions", "Validee", 0, 1, 2),
                Ligne("Delta Crédit Bail", "PC 2026RJ0142 · admis 25 600,00 € · intégrée le 25/11/2026", "Admissions", "Validee", 0, 1, 2),
                Ligne("Epsilon Télécom", "PC 2025RJ0231 · contesté 1 120,00 € · audience du 09/01/2027", "Contestations", "Validee", 0, 1, 2, 3),
                Ligne("Zêta Assurances", "PC 2024RJ0118 · admis 4 375,00 € · intégrée le 19/11/2026", "Admissions", "Validee", 0, 1, 2),
            ],
        },

        // ---- Ordonnances au Trésor (frmOrdonnanceTresor.frm) : la liste des comptes PC dus par le TPG (m_RemplirLsv :4968-5255, AjoutItem
        // :5399-5440), la vérification d'une ligne cochée (VerifLigne :5508-5599) et « Valider la demande » (cmdValider_Click :3142-3190 ->
        // m_ValiderDemande :1682-1905, CreeOrdoPartieDecision :1908-2085, m_ValiderArticle :2376-2399, m_ValiderVenti :2402-2425).
        new DescripteurEcran
        {
            Code = "PROC_PCORDTRESOR", Titre = "Ordonnances au Trésor", Sujet = "comptes PC dus par le Trésor",
            Forme = FormeEcran.File,
            Recherche = "Rechercher un compte PC, un débiteur…",
            Criteres = ["Du compte", "Au compte", "Seuil inférieur à"],
            Valider = "Valider la demande",
            Gestes = ["Valider la demande"],
            Parametres = ["Du compte", "Au compte", Champ.Montant("Seuil inférieur à")],
            ParametresCherchent = true,
            Confirmations = new Dictionary<string, string>
            {
                ["Valider la demande"] = "Vous allez valider la demande au Trésor pour les procédures selectionnées. Confirmez-vous ?",
            },
            Rang = 6,
            // Une PC dont toutes les écritures TPG sont comptabilisées se demande (« Ok ») ; une écriture non comptabilisée la met en rouge
            // (EnCours) ; une PC créditrice pour le TPG est bloquée (EnAttente, figée).
            Etats = [.. EtatsEcran.Trois("À demander", "Écritures non comptabilisées", "Demandée"), new EtatEcran("EnAttente", "Créditrice pour le TPG", "en-attente")],
            Groupes = ["Procédures collectives"],
            Sections =
            [
                Marche("Comptes dus par le TPG", "Les comptes PC actifs dont des factures ou des encaissements au tiers payeur TPG ne sont pas encore " +
                    "demandés au Trésor, avec le facturé, l'encaissé et le solde PC/TPG, et le solde du compte. Une PC dont une écriture n'est pas " +
                    "comptabilisée, ou créditrice pour le TPG, ne se demande pas : sa ligne passe en rouge.", true,
                    "Compte", "N° PC", "Facturé TPG", "Encaissé TPG", "Solde PC/TPG", "Solde du compte"),
                Marche("Demande au Trésor", "Pour chaque PC cochée : l'ordonnance (une instance numérotée, au code affaire du réglage ORDOTPG_CODE_AFFAIRE, " +
                    "« OP » ou « JC » selon ORDOTPG_TYPE_INSTN et la clôture de la PC), sa décision, ses deux parties (le greffe, le débiteur), son " +
                    "évènement de notification et ses mots directeurs si le greffe génère les ordonnances ; puis les factures et encaissements TPG " +
                    "de la PC passent « demandés au Trésor » à cet instant.", false),
            ],
            Lignes =
            [
                Ligne("26RJ0080", $"PC 2026RJ0080 · Alpha Bâtiment · facturé TPG {Euros(76_300)} · solde PC/TPG -{Euros(76_300)}", "Procédures collectives", "AFaire"),
                Ligne("25RJ0310", $"PC 2025RJ0310 · Bêta Transports · facturé TPG {Euros(15_260)} · écriture non comptabilisée", "Procédures collectives", "EnCours"),
                Ligne("25RJ0231", $"PC 2025RJ0231 · Gamma Services · encaissé TPG {Euros(5_000)} · créditrice pour le TPG", "Procédures collectives", "EnAttente"),
                Ligne("26RJ0142", $"PC 2026RJ0142 · Delta Menuiserie · facturé TPG {Euros(22_890)} · solde PC/TPG -{Euros(22_890)}", "Procédures collectives", "AFaire"),
                Ligne("24RJ0118", $"PC 2024RJ0118 · Epsilon Négoce · facturé TPG {Euros(9_540)} · solde PC/TPG -{Euros(9_540)}", "Procédures collectives", "AFaire"),
                Ligne("23RJ0102", $"PC 2023RJ0102 · Zêta Imprimerie · demandée au Trésor le 02/12/2026", "Procédures collectives", "Validee"),
            ],
        },

        // ---- PC demandées au Trésor (frmPCTPG.frm « Gestion des PC demandées au TPG », menu GESTPCTPG) : une ligne par compte et par demande (m_RemplirLsvBordereau
        // :583-704), et « Valider » (cmdValider_Click :1076-1145) qui efface la demande, puis la question de m_supprimerInstance (:1147-1286) : Oui
        // supprime l'ordonnance et rend ses numéros (« Redemander au TPG »), Non la garde (« … en gardant l'ordonnance »).
        new DescripteurEcran
        {
            Code = "PROC_PCTPG", Titre = "PC demandées au Trésor", Sujet = "demandes au Trésor",
            Forme = FormeEcran.File,
            Recherche = "Rechercher un compte PC, un débiteur…",
            Criteres = ["Compte", "N° PC", "Demandées"],
            Valider = "Redemander au TPG",
            Gestes = ["Redemander au TPG", "Redemander au TPG en gardant l'ordonnance"],
            Parametres = ["Compte", "N° PC", Champ.Periode("Demandées")],
            ParametresCherchent = true,
            Confirmations = new Dictionary<string, string>
            {
                ["Redemander au TPG"] = "Vous allez effacer les demandes faites à la date selectionnée pour les PC cochées. Si vous confirmez, vous pourrez " +
                    "demander de nouveau ces écritures au TPG grâce à l'outil de Gestion des Ordonnances au TPG. L'ordonnance liée à chaque demande est " +
                    "supprimée et son numéro de rôle réattribué. Confirmez-vous cette action ?",
                ["Redemander au TPG en gardant l'ordonnance"] = "Vous allez effacer les demandes faites à la date selectionnée pour les PC cochées. Si vous " +
                    "confirmez, vous pourrez demander de nouveau ces écritures au TPG grâce à l'outil de Gestion des Ordonnances au TPG. L'instance existante " +
                    "est conservée. Confirmez-vous cette action ?",
            },
            Rang = 6,
            Etats = EtatsEcran.Trois("Demandée", "Payée en partie", "Payée"),
            Groupes = ["Demandes au Trésor"],
            Sections =
            [
                Marche("Demandes au Trésor", "Une ligne par compte PC et par demande au Trésor : la date exacte de la demande, le facturé TPG et l'encaissé " +
                    "demandés ce jour-là, leur solde et le solde actuel du compte. Cochez les demandes à refaire : leurs écritures reviennent dans " +
                    "« Ordonnances au Trésor ».", true, "Compte", "N° PC", Champ.Date("Demandée le"), Champ.Montant("Facturé TPG"), Champ.Montant("Encaissé"),
                    Champ.Montant("Solde")),
            ],
            Lignes =
            [
                Ligne("26RJ0080", $"PC 2026RJ0080 · Alpha Bâtiment · demandée le 02/12/2026 à 10:14 · facturé TPG {Euros(76_300)} · encaissé {Euros(0)}", "Demandes au Trésor", "AFaire"),
                Ligne("25RJ0310", $"PC 2025RJ0310 · Bêta Transports · demandée le 02/12/2026 à 10:14 · facturé TPG {Euros(15_260)} · encaissé {Euros(5_000)}", "Demandes au Trésor", "EnCours"),
                Ligne("26RJ0142", $"PC 2026RJ0142 · Delta Menuiserie · demandée le 18/11/2026 à 16:02 · facturé TPG {Euros(22_890)} · encaissé {Euros(22_890)}", "Demandes au Trésor", "Validee"),
                Ligne("24RJ0118", $"PC 2024RJ0118 · Epsilon Négoce · demandée le 18/11/2026 à 16:02 · facturé TPG {Euros(9_540)} · encaissé {Euros(9_540)}", "Demandes au Trésor", "Validee"),
                Ligne("23RJ0102", $"PC 2023RJ0102 · Zêta Imprimerie · demandée le 04/11/2026 à 09:47 · facturé TPG {Euros(12_870)} · encaissé {Euros(0)}", "Demandes au Trésor", "AFaire"),
                Ligne("25RJ0231", $"PC 2025RJ0231 · Gamma Services · demandée le 21/10/2026 à 11:30 · facturé TPG {Euros(4_812)} · encaissé {Euros(4_812)}", "Demandes au Trésor", "Validee"),
            ],
        },

        // ---- Tiers payeur par défaut (frmAffectPyeurPC.frm, cmdValider_Click :247-279) : le compte PC et le payeur par défaut d'une PC ou d'une
        // prévention (« UPDATE PROCEDURE_COLLECTIVE SET PRCLL_ID_PYEUR, PRCLL_ID_CLIEN », « UPDATE PREVENTION SET PREVE_ID_PYEUR, PREVE_ID_CLIEN »).
        new DescripteurEcran
        {
            Code = "PROC_PAYEURAFFECT", Titre = "Tiers payeur par défaut", Sujet = "procédures et leur payeur",
            Forme = FormeEcran.Saisie,
            Recherche = "Rechercher une PC, un compte, un payeur…",
            Criteres = ["N° PC", "Compte", "Payeur"],
            Valider = "Valider",
            Rang = 6,
            Etats = EtatsEcran.Trois("À affecter", "Sans payeur par défaut", "Affectée"),
            Groupes = ["Procédures collectives", "Préventions"],
            ChampsParLigne = ["Procédure › N° PC", "Compte PC et payeur › Compte", "Compte PC et payeur › Payeur"],
            Marches =
            [
                Marche("Procédure", "Le numéro de la PC ou de la prévention (« 26RJ0080 » se lit 2026RJ0080).", true, Champ.Requis("N° PC")),
                Marche("Compte PC et payeur", "Le compte PC (abrégé d'un client compte PC) et le payeur par défaut (abrégé d'un payeur principal) : ils " +
                    "valent pour les écritures FUTURES de la PC. Un compte déjà rattaché à une autre PC est refusé.", true,
                    Champ.Requis("Compte"), Champ.Requis("Payeur")),
            ],
            Lignes =
            [
                Ligne("PC 2026RJ0080", "compte 26RJ0080 · payeur TPG", "Procédures collectives", "Validee", 0, 1),
                Ligne("PC 2025RJ0310", "compte 25RJ0310 · aucun payeur", "Procédures collectives", "EnCours", 0),
                Ligne("Prévention 2026PR0012", "compte 26PR0012 · payeur SERRANO", "Préventions", "Validee", 0, 1),
                Ligne("PC 2026RJ0142", "compte 26RJ0142 · payeur DEBITEUR", "Procédures collectives", "Validee", 0, 1),
                Ligne("PC 2025RJ0231", "compte d'attente 99999999 · payeur TPG", "Procédures collectives", "AFaire"),
                Ligne("PC 2024RJ0118", "compte 24RJ0118 · payeur DUCLOS", "Procédures collectives", "Validee", 0, 1),
            ],
        },

        // ---- Liste des encaissements PC (frmPCListeEncaiss.frm, cmdImprimer_Click :146-189) : Expresso_PCListeEncaiss.rpt.
        new DescripteurEcran
        {
            Code = "PROC_PCLENCAISS", Titre = "Liste des encaissements PC", Sujet = "encaissements PC",
            Forme = FormeEcran.Etat,
            Parametres = [Champ.Periode("Période")],
            Colonnes = ["Tiers payeur", "N° PC", "Compte", Champ.Date("Date"), "Payeur", "Mode", Champ.Montant("Montant"), Champ.Montant("Ventilé")],
            Gestes = ["Visualiser"],
            Recherche = "Rechercher un compte, un payeur…",
            Criteres = ["Période"],
            Valider = "Visualiser",
            ParametresCherchent = true,
            Rang = 5,
            Etats = EtatsEcran.Trois("Non remis", "Remis en banque", "Comptabilisé"),
            Groupes = ["Encaissements PC"],
            Sections =
            [
                Marche("Période", "Les encaissements ventilés sur un compte PC entre deux dates (par défaut du 1er janvier à aujourd'hui), triés par " +
                    "tiers payeur, PC et date. « Visualiser » pose l'état « Liste des encaissements PC » dans la file des éditions.", true, Champ.Periode("Période")),
            ],
            Lignes =
            [
                Ligne("TPG", $"PC 2026RJ0080 · 01/12/2026 · {Euros(76_300)}", "Encaissements PC", "Validee"),
                Ligne("BARBEY", $"PC 2025RJ0310 · 28/11/2026 · {Euros(15_260)}", "Encaissements PC", "AFaire"),
                Ligne("TPG", $"PC 2025RJ0231 · 27/11/2026 · {Euros(4_812)}", "Encaissements PC", "EnCours"),
                Ligne("DUCLOS", $"PC 2026RJ0142 · 06/11/2026 · {Euros(22_870)}", "Encaissements PC", "Validee"),
                Ligne("TPG", $"PC 2024RJ0118 · 30/10/2026 · {Euros(9_540)}", "Encaissements PC", "Validee"),
                Ligne("MARCEAU", $"PC 2023RJ0102 · 21/10/2026 · {Euros(9_980)}", "Encaissements PC", "Validee"),
            ],
        },

        // ---- État des comptes PC (frmEtatCptPC.frm, menu PCETAT ; cmdImprimer_Click :176-366) : Expresso_EtatCptesPC.rpt ou …ParPayeur.rpt.
        new DescripteurEcran
        {
            Code = "PROC_PCETAT", Titre = "État des comptes PC", Sujet = "comptes PC et leurs tiers payeurs",
            Forme = FormeEcran.Etat,
            Parametres = [Champ.Date("Date d'arrêté"), "Tiers payeur", Champ.Case("Clôturés inclus"), Champ.Case("Par tiers payeur"), Champ.Case("Au rompu près")],
            Colonnes = ["N° PC", "Libellé", "Tiers payeur", Champ.Montant("Facturé"), Champ.Montant("Encaissé")],
            Gestes = ["Visualiser"],
            Recherche = "Rechercher une PC, un tiers payeur…",
            Criteres = ["Date d'arrêté", "Tiers payeur", "Clôturés inclus", "Par tiers payeur", "Au rompu près"],
            Valider = "Visualiser",
            ParametresCherchent = true,
            Rang = 5,
            Etats = EtatsEcran.Trois("Dû", "Payé en partie", "Soldé"),
            Groupes = ["Comptes PC"],
            Sections =
            [
                Marche("Paramètres", "La date d'arrêté (aujourd'hui par défaut), un tiers payeur (abrégé d'un payeur principal, « DEBITEUR », vide : tous), " +
                    "les comptes en sommeil (« Clôturés inclus »). Par PC : une ligne par tiers payeur de ses factures, puis de ses encaissements ; « Par " +
                    "tiers payeur » : leurs sommes par PC et payeur, et « Au rompu près » écarte les soldes sous le rompu du greffe. « Visualiser » pose " +
                    "l'état « Etat des comptes PC » dans la file des éditions.", true,
                    Champ.Date("Date d'arrêté"), "Tiers payeur", Champ.Case("Clôturés inclus"), Champ.Case("Par tiers payeur"), Champ.Case("Au rompu près")),
            ],
            Lignes =
            [
                Ligne("2026RJ0080", $"Alpha Bâtiment · payeur TPG · facturé {Euros(76_300)}", "Comptes PC", "AFaire"),
                Ligne("2026RJ0080", $"Alpha Bâtiment · payeur TPG · encaissé {Euros(50_000)}", "Comptes PC", "Validee"),
                Ligne("2025RJ0310", $"Bêta Transports · payeur BARBEY · facturé {Euros(15_260)}", "Comptes PC", "AFaire"),
                Ligne("2025RJ0310", $"Bêta Transports · payeur BARBEY · encaissé {Euros(15_260)}", "Comptes PC", "Validee"),
                Ligne("2026RJ0142", $"Delta Menuiserie · payeur DEBITEUR · facturé {Euros(22_890)}", "Comptes PC", "AFaire"),
                Ligne("2024RJ0118", $"Epsilon Négoce · payeur TPG · facturé {Euros(9_540)}", "Comptes PC", "AFaire"),
            ],
        },

        // ---- Gestion des comptes PC (frmReleveCptePC.frm) : la liste des comptes (m_RemplirLsv :2676-2992) et ses actions -- le relevé de compte PC
        // (cmdImprimer_Click :1166-1271), la mise en sommeil (:2240-2321), le passage des écritures à un tiers payeur (:2323-2443), la perte et le
        // profit (:1989-2238), la provision à demander (:1624-1682), et les menus du compte : provisionner, porter une facture, avoir global.
        new DescripteurEcran
        {
            Code = "PROC_RELCPTEPC", Titre = "Gestion des comptes PC", Sujet = "comptes PC",
            Forme = FormeEcran.File,
            Recherche = "Rechercher un compte PC, une PC, un nom…",
            Criteres = ["Du compte", "Au compte", "Etat", "Tiers payeur", "Solde de", "Solde à", "Date d'arrêté", "N° Siren", "Périmètre", "État de la procédure", "Type de PC",
                        "Code de clôture", "Procédure du", "Procédure au", "Impécunieuses seulement"],
            Valider = "Visualiser",
            Gestes = ["Visualiser", "Imprimer la sélection", "Mettre en sommeil", "Passer toutes les écritures à", "Perte/Profit", "Appliquer provision", "Provisionner",
                      "Porter une facture", "Avoir global", "Avoir global hors débours"],
            Parametres = ["Du compte", "Au compte", Champ.Liste("Etat", "Actifs", "Tous", "En sommeil"), "Tiers payeur", Champ.Montant("Solde de"),
                          Champ.Montant("Solde à"), Champ.Date("Date d'arrêté"), "N° Siren",
                          Champ.Liste("Périmètre", "Comptes PC", "Préventions"), Champ.Liste("État de la procédure", "Toutes", "Ouverte", "Clôturée", "En attente"),
                          Champ.Liste("Type de PC", "Tous", "Avec plan", "Sans plan", "RJ", "Sauvegarde", "LJ"), "Code de clôture", Champ.Date("Procédure du"), Champ.Date("Procédure au"),
                          Champ.Case("Impécunieuses seulement"), Champ.Date("Relevé du"), Champ.Case("Un état par tiers payeur"),
                          Champ.Case("Synthétique"), Champ.Case("Avec lettre d'envoi"),
                          Champ.Liste("Destinataire", "au client", "au mandataire", "au liquidateur", "à l'administrateur", "au CEP"),
                          Champ.Montant("Provision"), "Mode de paiement", Champ.Montant("Montant"), "Payeur", "Banque", "N° de titre", "Code article",
                          "Commentaire", "Référence", Champ.Montant("PUHT"), Champ.Montant("Débours"), Champ.Montant("BODACC"), Champ.Montant("TTC")],
            ParametresCherchent = true,
            Confirmations = new Dictionary<string, string>
            {
                ["Mettre en sommeil"] = "Cette action va mettre en sommeil tous les comptes soldés sélectionnés. Les comptes non soldés sélectionnés seront ignorés. Voulez-vous continuer ?",
                ["Passer toutes les écritures à"] = "ATTENTION : Cette action affectera toutes les écritures (sauf celles déjà demandées au TPG) des comptes selectionnés au tiers payeur " +
                    "sélectionné. Voulez-vous continuer ?",
                ["Perte/Profit"] = "Vous allez passer en perte ou profit les comptes sélectionnés. Les modes utilisés sont ceux des paramètres globaux (perte, profit). Voulez-vous continuer ?",
                ["Appliquer provision"] = "Cette action va modifier le montant de la provision a demander pour tous les comptes sélectionnés. Cette provision sera demandée lors de " +
                    "l'édition du relevé de compte. Voulez-vous continuer ?",
                ["Avoir global"] = "Vous allez créer un avoir (par taux de TVA) d'un montant égal à la somme des factures imputées à ce compte, DEBOURS COMPRIS. Confirmez-vous ?",
                ["Avoir global hors débours"] = "Vous allez créer un avoir (par taux de TVA) d'un montant égal à la somme des émoluments facturés sur ce compte, HORS DEBOURS. Confirmez-vous ?",
            },
            Rang = 6,
            Etats = EtatsEcran.Trois("À provisionner", "Créditeur", "Soldé"),
            Groupes = ["Comptes PC", "Préventions"],
            Sections =
            [
                Marche("Comptes PC", "Les comptes PC qui reçoivent un relevé (actifs par défaut), du compte … au compte, d'un tiers payeur, au solde de … à … : leur PC, leur " +
                    "payeur par défaut, leur solde (encaissé - facturé) à la date d'arrêté et leur provision à demander. « Préventions » montre les comptes des préventions. Les dates de procédure portent sur " +
                    "l'ouverture d'une PC ouverte, sur la clôture d'une PC clôturée. Cochez les comptes à traiter.", true,
                    "Compte", "N° PC", "Payeur", Champ.Montant("Solde"), Champ.Montant("Provision")),
                Marche("Relevé et actions", "« Visualiser » fait un relevé PDF par compte coché (ou un par tiers payeur), depuis une date, détaillé ou synthétique, avec ou sans " +
                    "lettre d'envoi. « Imprimer la sélection » : le détail chiffré des comptes cochés sur un seul document. « Mettre en sommeil » : les comptes soldés. « Passer toutes les écritures à » : le tiers payeur saisi (un payeur principal ou " +
                    "« DEBITEUR »). « Perte/Profit » solde les comptes par un encaissement de régularisation. « Appliquer provision » : la provision à demander. Sur UN " +
                    "compte : « Provisionner » (un encaissement), « Porter une facture », « Avoir global » (débours compris ou non).", false),
            ],
            Lignes =
            [
                Ligne("26RJ0080", $"PC 2026RJ0080 · Alpha Bâtiment · payeur TPG · solde -{Euros(76_300)}", "Comptes PC", "AFaire"),
                Ligne("25RJ0310", $"PC 2025RJ0310 · Bêta Transports · payeur BARBEY · solde {Euros(0)}", "Comptes PC", "Validee"),
                Ligne("25RJ0231", $"PC 2025RJ0231 · Gamma Services · payeur TPG · solde {Euros(5_000)}", "Comptes PC", "EnCours"),
                Ligne("26RJ0142", $"PC 2026RJ0142 · Delta Menuiserie · payeur DEBITEUR · solde -{Euros(22_890)} · provision {Euros(50_000)}", "Comptes PC", "AFaire"),
                Ligne("24RJ0118", $"PC 2024RJ0118 · Epsilon Négoce · payeur TPG · solde -{Euros(9_540)}", "Comptes PC", "AFaire"),
                Ligne("23RJ0102", $"PC 2023RJ0102 · Zêta Imprimerie · Pas de payeur · solde {Euros(0)}", "Comptes PC", "Validee"),
            ],
        },

        // ---- Affectation des écritures PC (frmPCChangePyeur.frm « Gestion de l'affectation des écritures ») : les factures et ventilations d'une PC
        // (txtNumPC_Validate :993-1215) et leur tiers payeur -- une écriture (la grille, :836-853), toutes (cmdTresor_Click :465-489) ou les factures non
        // soldées (cmdChangePayeur_Click :398-458), puis « Valider » (cmdValider_Click :491-563).
        new DescripteurEcran
        {
            Code = "PROC_PCCHANGEPYEUR", Titre = "Affectation des écritures PC", Sujet = "écritures d'une PC",
            Forme = FormeEcran.File,
            Recherche = "Rechercher une PC, un compte PC…",
            Criteres = ["N° PC"],
            Valider = "Affecter au tiers payeur",
            Gestes = ["Affecter au tiers payeur", "Tout affecter à", "Passer les factures non soldées à"],
            Parametres = [Champ.Requis("N° PC"), Champ.Requis("Tiers payeur")],
            ParametresCherchent = true,
            Confirmations = new Dictionary<string, string>
            {
                ["Passer les factures non soldées à"] = "Les factures non soldées passent au tiers payeur saisi. Une facture partiellement réglée peut laisser un trop perçu " +
                    "sur son ancien payeur. Confirmez-vous ?",
            },
            Rang = 6,
            Etats = EtatsEcran.Trois("Affectée", "Au compte d'attente", "Demandée au Trésor"),
            Groupes = ["Écritures"],
            Sections =
            [
                Marche("Écritures de la PC", "Les factures et encaissements de la PC (son numéro, « 26RJ0080 », ou l'abrégé de son compte), par date, avec leur tiers payeur et " +
                    "leur demande au Trésor. Le tiers payeur saisi (un payeur principal ou « DEBITEUR ») va sur les écritures cochées, sur toutes, ou sur les factures non " +
                    "soldées ; il devient le payeur par défaut de la PC. Sans le droit comptable, seules les écritures au compte d'ATTENTE ou TPG changent ; une " +
                    "écriture demandée au Trésor reste au TPG.", true, Champ.Date("Date"), "Écriture", Champ.Montant("Facturé"), Champ.Montant("Encaissé"), "Payeur"),
            ],
            Lignes =
            [
                Ligne("Facture n° 26-PCM-001", $"PC 2026RJ0080 · 02/10/2026 · facturé {Euros(76_300)} · payeur ATTENTE", "Écritures", "EnCours"),
                Ligne("Facture n° 26-PCM-002", $"PC 2026RJ0080 · 15/10/2026 · facturé {Euros(15_260)} · payeur TPG", "Écritures", "AFaire"),
                Ligne("Facture n° 26-PCM-003", $"PC 2026RJ0080 · 21/10/2026 · facturé {Euros(4_812)} · payeur TPG · demandée au Trésor le 02/12/2026", "Écritures", "Validee"),
                Ligne("Encaissement n° 0012457", $"PC 2026RJ0080 · 01/12/2026 · encaissé {Euros(50_000)} · payeur TPG", "Écritures", "AFaire"),
                Ligne("Facture n° 26-PCM-004", $"PC 2026RJ0080 · 03/12/2026 · facturé {Euros(2_290)} · payeur DEBITEUR", "Écritures", "AFaire"),
                Ligne("Encaissement", $"PC 2026RJ0080 · 05/12/2026 · encaissé {Euros(9_980)} · payeur ATTENTE", "Écritures", "EnCours"),
            ],
        },

        // ---- Écritures par tiers payeur (frmRecapPCPyeur.frm « Visualisation des écritures affectées au tiers payeur débiteur ») : m_RemplirLsv :601-754,
        // puis « Imprimer » (le relevé de compte PC, :381-407) et « Imprimer la sélection » (le document Word du détail, :425-567).
        new DescripteurEcran
        {
            Code = "PROC_RECAPPCPYEUR", Titre = "Écritures par tiers payeur", Sujet = "écritures des tiers payeurs",
            Forme = FormeEcran.File,
            Recherche = "Rechercher un compte PC, un tiers payeur…",
            Criteres = ["Seulement les débitrices", "Seuil inférieur à"],
            Valider = "Imprimer",
            Gestes = ["Imprimer", "Imprimer la sélection"],
            Parametres = [Champ.Case("Seulement les débitrices"), Champ.Montant("Seuil inférieur à"), Champ.Case("Avec lettre d'envoi")],
            ParametresCherchent = true,
            Rang = 5,
            Etats = EtatsEcran.Trois("Débitrice", "Créditrice", "Soldée"),
            Groupes = ["Tiers payeurs"],
            Sections =
            [
                Marche("Écritures des tiers payeurs", "Pour chaque compte PC actif et chaque tiers payeur (hors payeurs principaux) : le facturé, l'encaissé, le solde du payeur " +
                    "et le solde du compte. « Seulement les débitrices » (cochée par défaut) ne garde que les payeurs en dû ; « Seuil inférieur à » écarte les soldes " +
                    "au-dessus du seuil. « Imprimer » pose le relevé de compte PC de chaque ligne cochée (avec lettre d'envoi par défaut) ; « Imprimer la sélection » " +
                    "rend le document Word du détail sur le poste.", true,
                    "Compte", "N° PC", "Payeur", Champ.Montant("Facturé"), Champ.Montant("Encaissé"), Champ.Montant("Solde du payeur"), Champ.Montant("Solde du compte")),
            ],
            Lignes =
            [
                Ligne("26RJ0080", $"PC 2026RJ0080 · Maître Duclos · facturé {Euros(76_300)} · encaissé {Euros(0)} · solde du payeur -{Euros(76_300)}", "Tiers payeurs", "AFaire"),
                Ligne("25RJ0310", $"PC 2025RJ0310 · Maître Barbey · facturé {Euros(15_260)} · encaissé {Euros(5_000)} · solde du payeur -{Euros(10_260)}", "Tiers payeurs", "AFaire"),
                Ligne("25RJ0231", $"PC 2025RJ0231 · Maître Marceau · facturé {Euros(4_812)} · encaissé {Euros(4_812)} · solde du payeur {Euros(0)}", "Tiers payeurs", "Validee"),
                Ligne("26RJ0142", $"PC 2026RJ0142 · Maître Serrano · facturé {Euros(22_890)} · encaissé {Euros(30_000)} · solde du payeur {Euros(7_110)}", "Tiers payeurs", "EnCours"),
                Ligne("24RJ0118", $"PC 2024RJ0118 · Maître Duclos · facturé {Euros(9_540)} · encaissé {Euros(0)} · solde du payeur -{Euros(9_540)}", "Tiers payeurs", "AFaire"),
                Ligne("23RJ0102", $"PC 2023RJ0102 · Maître Barbey · facturé {Euros(12_870)} · encaissé {Euros(2_000)} · solde du payeur -{Euros(10_870)}", "Tiers payeurs", "AFaire"),
            ],
        },

        // ---- Ventilation du coût des PC (frmPCReppart.frm, cmdImprimer_Click :230-359) : Expresso_PCRepart.rpt.
        new DescripteurEcran
        {
            Code = "PROC_PCREPART", Titre = "Ventilation du coût des PC", Sujet = "coût des comptes PC",
            Forme = FormeEcran.Etat,
            Parametres = [Champ.Case("Sur une période"), Champ.Periode("Période"), Champ.Case("Huissier"), Champ.Case("Journal"), Champ.Case("Notification"),
                          Champ.Case("Autre"), Champ.Case("BODACC"), Champ.Case("INPI")],
            Colonnes = ["N° PC", "Compte", "Nom", Champ.Montant("TTC"), Champ.Montant("HT"), Champ.Montant("TVA"), Champ.Montant("Huissiers"), Champ.Montant("Journal"),
                        Champ.Montant("Notifications"), Champ.Montant("Autres"), Champ.Montant("BODACC"), Champ.Montant("INPI")],
            Gestes = ["Visualiser"],
            Recherche = "Rechercher une PC, un compte…",
            Criteres = ["Sur une période", "Période", "Huissier", "Journal", "Notification", "Autre", "BODACC", "INPI"],
            Valider = "Visualiser",
            ParametresCherchent = true,
            Rang = 5,
            Etats = EtatsEcran.Trois("À ventiler", "En cours", "Ventilé"),
            Groupes = ["Comptes PC"],
            Sections =
            [
                Marche("Filtres", "Les procédures actives (par défaut), ou les factures d'une période (du 1er du mois à aujourd'hui par défaut). Par compte PC : le TTC, le HT " +
                    "et la TVA de ses factures, ses huissiers, son journal, ses notifications, ses autres débours, son BODACC et son INPI ; les cases choisissent les " +
                    "colonnes de l'état. « Visualiser » pose l'état « Ventilation du coût des PC » dans la file des éditions.", true,
                    Champ.Case("Sur une période"), Champ.Periode("Période")),
            ],
            Lignes =
            [
                Ligne("26RJ0080", $"PC 2026RJ0080 · Alpha Bâtiment · TTC {Euros(76_300)} · HT {Euros(52_000)} · journal {Euros(12_300)}", "Comptes PC", "Validee"),
                Ligne("25RJ0310", $"PC 2025RJ0310 · Bêta Transports · TTC {Euros(15_260)} · HT {Euros(9_800)} · huissiers {Euros(3_500)}", "Comptes PC", "Validee"),
                Ligne("25RJ0231", $"PC 2025RJ0231 · Gamma Services · TTC {Euros(4_812)} · HT {Euros(4_010)}", "Comptes PC", "Validee"),
                Ligne("26RJ0142", $"PC 2026RJ0142 · Delta Menuiserie · TTC {Euros(22_890)} · HT {Euros(15_200)} · notifications {Euros(2_890)}", "Comptes PC", "Validee"),
                Ligne("24RJ0118", $"PC 2024RJ0118 · Epsilon Négoce · TTC {Euros(9_540)} · HT {Euros(7_950)}", "Comptes PC", "Validee"),
                Ligne("23RJ0102", $"PC 2023RJ0102 · Zêta Imprimerie · TTC {Euros(12_870)} · HT {Euros(8_400)} · BODACC {Euros(1_200)}", "Comptes PC", "Validee"),
            ],
        },

        // ---- Contrôle des créances en attente (frmCreanceControle.frm, frmCreanceConstestation.frm, ouvertes par frmGestionCreances.frm) : les créances
        // transitoires pas encore intégrées, leur contrôle (n° de PC, état, date de l'acte, audience), leur refus (la case « Del ») et leur intégration.
        new DescripteurEcran
        {
            Code = "PROC_CREANCECTRL", Titre = "Contrôle des créances en attente", Sujet = "créances en attente",
            Forme = FormeEcran.File,
            Recherche = "Rechercher un créancier, une PC, un fichier…",
            Criteres = ["Fichier", "N° de PC"],
            Valider = "Valider le contrôle",
            Gestes = ["Valider le contrôle", "Refuser"],
            Parametres = ["Fichier", "N° de PC", Champ.Liste("Etat créance", "0 - inapplicable", "1 - admise définitivement", "3 - rejetée définitivement", "4 - relevé de forclusion en cours", "5 - créancier à convoquer", "6 - ordonnance sans débats"),
                          Champ.Date("Date acte introductif"), Champ.Date("Date du cabinet"), "Cabinet", "Heure d'appel", "Type de classement", "Lieu de l'audience"],
            ParametresCherchent = true,
            Confirmations = new Dictionary<string, string>
            {
                ["Refuser"] = "Les créances cochées seront refusées lors du contrôle : elles ne seront pas insérées dans RIG. Confirmez-vous ?",
            },
            Rang = 6,
            Etats = EtatsEcran.Trois("À contrôler", "À corriger", "Intégrée"),
            Groupes = ["Admissions", "Contestations"],
            Sections =
            [
                Marche("Créances en attente", "Les créances venues des fichiers des mandataires (ou saisies), pas encore intégrées : leur créancier, la PC indiquée dans le fichier " +
                    "et son nom dans RIG, leurs montants. Une PC introuvable est en rouge : corrigez son « N° de PC ».", true, "Créancier", "N° de PC", "Montant(s)", "Fichier"),
                Marche("Contrôle et intégration", "Pour les créances cochées : le n° de PC et l'état (admissions), la date de l'acte introductif et l'audience -- date et code " +
                    "du cabinet, heure, type de classement, lieu (contestations) ; vides, ceux de chaque créance. « Valider le contrôle » les intègre aussitôt : la " +
                    "créance PC et ses avis d'admission, ou l'instance de la contestation. « Refuser » : la créance n'est pas intégrée.", false),
            ],
            Lignes =
            [
                Ligne("Alpha Fournitures SARL", "PC 2026RJ0080 · RIG : Alpha Bâtiment · ADM CHIRO ECHU : 12 400,00 · fichier WALZACK_0312", "Admissions", "AFaire"),
                Ligne("Bêta Leasing SA", "PC 2026RJ0080 · RIG : Alpha Bâtiment · CONTESTE : 3 250,00 · fichier WALZACK_0312", "Contestations", "AFaire"),
                Ligne("Gamma Énergie SAS", "PC 2026RJ9999 · PC introuvable dans RIG · ADM PRIVI ECHU : 980,00 · fichier OGMI_1128", "Admissions", "EnCours"),
                Ligne("Delta Crédit Bail", "PC 2026RJ0142 · RIG : Delta Menuiserie · ADM CHIRO ECHU : 25 600,00 · fichier OGMI_1128", "Admissions", "AFaire"),
                Ligne("Epsilon Télécom", "PC 2025RJ0231 · RIG : Gamma Services · CONTESTE : 1 120,00 · fichier REALISME_1125", "Contestations", "AFaire"),
                Ligne("Zêta Assurances", "PC 2024RJ0118 · RIG : Epsilon Négoce · ADM CHIRO ECHU : 4 375,00 · fichier AMITEL", "Admissions", "AFaire"),
            ],
        },

        // ---- Créances intégrées d'une PC (frmCreancesReedit.frm « Consultation, édition et ajout de créances ») : la liste d'une PC (m_ChargementGrille
        // :942-1043), « Générer les éditions » (cmdImprimer_Click :380-449) et « Supprimer » (cmdSuppr_Click :513-734).
        new DescripteurEcran
        {
            Code = "PROC_CREANCESREEDIT", Titre = "Créances intégrées d'une PC", Sujet = "créances intégrées",
            Forme = FormeEcran.File,
            Recherche = "Rechercher une PC…",
            Criteres = ["N° PC", "Contestations"],
            Valider = "Générer les éditions",
            Gestes = ["Générer les éditions", "Supprimer"],
            Parametres = [Champ.Requis("N° PC"), Champ.Case("Contestations"), Champ.Date("Date de dépôt")],
            ParametresCherchent = true,
            Confirmations = new Dictionary<string, string>
            {
                ["Supprimer"] = "ATTENTION : Vous êtes sur le point de supprimer complètement les créances sélectionnées. Les instances choisies seront totalement supprimées " +
                    "et les n° de rôle seront réattribués. Confirmez-vous ce traitement ?",
            },
            Rang = 6,
            Etats = EtatsEcran.Trois("À éditer", "En cours", "Intégrée"),
            Groupes = ["Créances admises", "Contestations"],
            Sections =
            [
                Marche("Créances de la PC", "Les créances admises de la PC (son numéro, « 26RJ0080 ») ou, avec « Contestations », ses contestations : le créancier, le rôle de " +
                    "l'instance, la date de dépôt ou de l'acte, les montants. « Générer les éditions » refait les avis d'admission (la date de dépôt saisie devient celle " +
                    "des évènements) ou les éditions des contestations ; « Supprimer » efface la créance et son instance, et rend son numéro de rôle.", true,
                    "Créancier", "Rôle", Champ.Date("Date dépôt"), "Montant(s)"),
            ],
            Lignes =
            [
                Ligne("Alpha Fournitures SARL", "créance n° 1 · rôle 2026JC00412 · dépôt du 02/12/2026 · ADM CHIRO ECHU : 12 400,00", "Créances admises", "Validee"),
                Ligne("Gamma Énergie SAS", "créance n° 2 · sans instance · ADM PRIVI ECHU : 980,00", "Créances admises", "Validee"),
                Ligne("Delta Crédit Bail", "créance n° 3 · rôle 2026JC00415 · dépôt du 02/12/2026 · ADM CHIRO ECHU : 25 600,00", "Créances admises", "Validee"),
                Ligne("Bêta Leasing SA", "rôle 2026JC01350 · acte du 01/12/2026 · CONTESTE : 3 250,00", "Contestations", "Validee"),
                Ligne("Epsilon Télécom", "rôle 2026JC01351 · acte du 01/12/2026 · CONTESTE : 1 120,00", "Contestations", "Validee"),
                Ligne("Zêta Assurances", "créance n° 4 · sans instance · ADM CHIRO ECHU : 4 375,00", "Créances admises", "Validee"),
            ],
        },

        // ---- Lettres-chèques des notifications (frmEditionNotification.frm, menus EDNOTIF et EDNOTIFEDI) : « Charger » (ChargementDonnees :811-967),
        // les trois actions de « Actions disponibles » (cmdImprimer_Click :1721-1763), « Supprimer » (:2192-2233) et « Rétablir » (:1838-1879).
        // Lecteur et écrivain : Serveur/Socle/EcransGeneres/EcrivainNotificationsLc.cs.
        new DescripteurEcran
        {
            Code = "PROC_EDNOTIF", Titre = "Lettres-chèques des notifications", Sujet = "notifications à régler",
            Forme = FormeEcran.File,
            Recherche = "Rechercher un dossier, un SIREN, un greffe, une facture…",
            Criteres = ["Greffes EDI", "Du", "Au", "Greffe", "SIREN", "Inclure les rejets", "Inclure les supprimées", "Inclure les payées", "Inclure les gratuites", "Services"],
            Valider = "Chèques de paiement",
            Gestes = ["Chèques de paiement", "Paiement par virement", "Récapitulatif de la sélection", "Supprimer", "Rétablir"],
            Parametres = [Champ.Texte("Banque de remboursement"), Champ.Nombre("N° de la lettre-chèque")],
            Confirmations = new Dictionary<string, string>
            {
                // frmEditionNotification.frm:1296-1298, :1226-1228, :2205-2208 et :1851-1854.
                ["Chèques de paiement"] = "Vous êtes sur le point de lancer l'impression des lettres-chèques pour les lignes sélectionnées. Voulez-vous continuer ?",
                ["Paiement par virement"] = "Vous êtes sur le point de générer les paiements des notifications par virement pour les lignes sélectionnées. Voulez-vous continuer ?",
                ["Supprimer"] = "ATTENTION : Vous êtes sur le point de supprimer définitivement l'édition des lettres-chèques sélectionnées (parce que le client a fait un chèque " +
                    "directement au greffe extérieur par exemple). Confirmez-vous votre choix ?",
                ["Rétablir"] = "ATTENTION : Vous êtes sur le point de rétablir l'édition des lettres-chèques sélectionnées (seules les lettres-chèques en état supprimées seront " +
                    "modifiées). Confirmez-vous votre choix ?",
            },
            Rang = 7,
            Etats = EtatsEcran.Trois("À régler", "Supprimée ou gratuite", "Réglée"),
            Groupes = ["Notifications", "Notifications EDI"],
            Sections =
            [
                Marche("Filtres", "Les notifications RCS envoyées aux autres greffes dont la facture est de la période (« Du », « Au » : la veille, six mois en EDI), " +
                    "à régler, avec les rejetées (cochées par défaut), et à la demande les supprimées, les payées, les gratuites ; un SIREN les montre toutes. « Greffes " +
                    "EDI » : les greffes qui ont un client actif (une lettre-chèque par greffe), sinon les autres (une par notification) ; « Greffe » : son code, en EDI. " +
                    "Services : ADM, ENDETT, LEGAL, JUDIC, PROCOLL, RCS (tous par défaut). Le montant : le tarif du type de notification à la date CFE, TTC au taux " +
                    "de TVA du greffe destinataire.", true, "Greffes EDI", Champ.Date("Du"), Champ.Date("Au"), "Greffe", "SIREN"),
                Marche("Lettres-chèques ou virement", "Mode normal : le client divers du greffe (créé s'il manque, à l'adresse du greffe), puis par notification UN " +
                    "encaissement négatif (payeur « GTC » + la ville du greffe, origine NTF, mode et nom de la banque, numéro de la lettre-chèque) et sa ventilation. " +
                    "Mode EDI : un encaissement par greffe au client DGREFFE, une ventilation par notification. Le compteur de la banque avance (lettres-chèques). " +
                    "Les lettres-chèques (et leur duplicata si le greffe le veut) vont dans la file des éditions.", false, "Banque de remboursement", "N° de la lettre-chèque"),
                Marche("Récapitulatif, suppression, rétablissement", "« Récapitulatif de la sélection » pose la liste des notifications à régler dans la file des " +
                    "éditions, sans écriture. « Supprimer » retire une notification à régler des paiements (le client a payé le greffe directement) ; « Rétablir » " +
                    "la remet à régler.", false),
            ],
            Lignes =
            [
                Ligne("Affaire 581204", $"02/12/2026 · dossier 2019B00412 · ALPHA CONSEIL · chrono 2026M01844 · MEH · Greffe du TC de Lyon · {Euros(3_706)} · facture 26-012874 · ALPHA · à régler", "Notifications", "AFaire"),
                Ligne("Affaire 581230", $"02/12/2026 · dossier 2021B00977 · BÊTA IMMOBILIER · chrono 2026M01851 · MI2 · Greffe du TC de Nanterre · {Euros(3_706)} · facture 26-012901 · BETA · à régler", "Notifications", "AFaire"),
                Ligne("Affaire 581266", $"02/12/2026 · dossier 2018B00230 · GAMMA DISTRIBUTION · chrono 2026M01860 · MR1 · Greffe du TC de Lyon · {Euros(0)} · facture 26-012955 · GAMMA · gratuite", "Notifications", "EnCours"),
                Ligne("Affaire 581301", $"02/12/2026 · dossier 2020B01105 · DELTA SERVICES · chrono 2026M01872 · MM2 · Greffe du TC de Grenoble · {Euros(3_706)} · facture 26-013002 · DELTA · réglée", "Notifications", "Validee"),
                Ligne("Affaire 581342", $"03/12/2026 · dossier 2017B00861 · EPSILON TRANSPORTS · chrono 2026M01890 · MEH · Greffe du TC de Grenoble · {Euros(3_706)} · facture 26-013047 · EPSILON · supprimée", "Notifications", "EnCours"),
                Ligne("Greffe 3801", $"Greffe du TC de Grenoble · EDI · 3 notifications du 01/12/2026 au 03/12/2026 · {Euros(11_118)} · une lettre-chèque au client DGREFFE · à régler", "Notifications EDI", "AFaire"),
            ],
        },
    ];

    /// <summary>La saisie rapide de factures PC (frmFactPCEnMasse.frm) : ses colonnes de grille (m_CreateGrille :337-480), une facture par ligne.</summary>
    private static DescripteurEcran Saisie(string code, string titre, string consigne) => new()
    {
        Code = code, Titre = titre, Sujet = "factures PC",
        Forme = FormeEcran.Saisie,
        Recherche = "Rechercher un compte PC, un article, une facture…",
        Criteres = ["Compte", "Code article", "N° facture"],
        Valider = "Créer les factures",
        Rang = 6,
        Etats = EtatsEcran.Trois("À saisir", "En cours", "Facturée"),
        Groupes = ["Factures PC"],
        // La grille de RIG v2 : une ligne par facture, chaque colonne saisie sur la ligne.
        ChampsParLigne = ["Facture › Compte", "Facture › Code article", "Facture › Commentaire", "Facture › Référence", "Facture › PUHT",
                          "Facture › Débours", "Facture › BODACC", "Facture › TTC", "Facture › T. Payeur"],
        Marches =
        [
            Marche("Facture", consigne + " Le compte (abrégé d'un compte PC actif ; « 26RJ0080 »), l'article (principal ou titre, en vigueur), le " +
                "commentaire (obligatoire si le greffe l'exige), la référence, les montants (PUHT, débours, BODACC, TTC : vides, ceux de l'article ; " +
                "le TTC saisi recalcule le PUHT ; un titre garde les prix de sa composition) et le tiers payeur (abrégé d'un payeur principal, ou " +
                "« DEBITEUR » ; vide : celui de la PC, sinon le payeur par défaut du greffe).", true,
                Champ.Requis("Compte"), Champ.Requis("Code article"), "Commentaire", "Référence", Champ.Montant("PUHT"), Champ.Montant("Débours"),
                Champ.Montant("BODACC"), Champ.Montant("TTC"), "T. Payeur"),
        ],
        Lignes =
        [
            Ligne("FACTURE du Cmpt N° 26RJ0080", $"facture 2026F001245 · {Euros(763)} TTC · TPG", "Factures PC", "Validee", 0),
            Ligne("FACTURE du Cmpt N° 25RJ0310", $"facture 2026F001246 · {Euros(1_526)} TTC · BARBEY", "Factures PC", "Validee", 0),
                Ligne("FACTURE du Cmpt N° 25RJ0231", $"facture 2026F001247 · {Euros(4_812)} TTC · TPG", "Factures PC", "Validee", 0),
                Ligne("FACTURE du Cmpt N° 24RJ0118", $"facture 2026F001250 · {Euros(2_290)} TTC · DEBITEUR", "Factures PC", "Validee", 0),
                Ligne("FACTURE du Cmpt N° 26RJ0142", $"facture 2026F001252 · {Euros(763)} TTC · DUCLOS", "Factures PC", "Validee", 0),
                Ligne("FACTURE du Cmpt N° 23RJ0102", $"facture 2026F001255 · {Euros(12_870)} TTC · TPG", "Factures PC", "Validee", 0),
        ],
    };

    private static MarcheEcran Marche(string titre, string consigne, bool obligatoire, params ChampEcran[] champs) =>
        new(titre, consigne, obligatoire, champs);

    private static LigneEcran Ligne(string nom, string precisions, string groupe, string etat, params int[] faites) =>
        new(nom, precisions, groupe, etat, faites);

    /// Un montant tenu en centimes entiers (125000 = 1 250,00 €), affiché comme web/src/format.ts.
    private static string Euros(long centimes)
    {
        var signe = centimes < 0 ? "-" : "";
        var entiers = (Math.Abs(centimes) / 100).ToString("N0", CultureInfo.InvariantCulture).Replace(',', ' ');
        return $"{signe}{entiers},{Math.Abs(centimes) % 100:00} €";
    }
}
