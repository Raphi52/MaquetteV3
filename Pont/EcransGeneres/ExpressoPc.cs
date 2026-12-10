using System.Globalization;

namespace RigV3Desktop.Pont.EcransGeneres;

// LES COMPTES DES PROCÉDURES COLLECTIVES, LES CRÉANCES ET LE TRÉSOR DANS L'EXPRESSO (lot 24 du plan-0b5d53ce, « Expresso 5/6 », 10/12/2026 ;
// choix de l'utilisateur du 03/12 : l'Expresso EN ENTIER). Source faisant foi : le programme VB6 Expresso,
// D:\RigApplication\Source\VB6\Exe\Rig\RIG_Factu_Expresso -- l'onglet « Procédures coll. » de frmLeft.frm (m_InitListbar :1237-1250, les
// fenêtres ouvertes par LancementOutil :790-850) et les libellés du menu dans EXPRESSO_MENU (RIG_DEV : PCENCAISS « Provision multi-compte
// PC », FACTPCMASSE « Saisie rapide de factures PC », FACTPCMASSEACTE « Saisie rapide d'actes d'huissiers », PCORDTRESOR « Ordonnances au
// Trésor », PAYEURAFFECT « Affect. T. Payeur défaut (écritures futures) », PCLENCAISS « Liste des encaissements PC », GESTPCTPG, PCETAT). Rangés
// au menu (Pont/MenuAccueil.cs), domaine comptabilité : opérations « Comptes PC » (les saisies) et « Trésor et états PC ».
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
//   - PROC_PCETAT « État des comptes PC » : frmEtatCptPC (Expresso_EtatCptesPC.rpt, par PC ou par tiers payeur).
// Lecteurs et écrivains : Serveur/Socle/EcransGeneres/LecteurComptesPc.cs, EcrivainComptesPc.cs (comptes, factures, tiers payeurs,
// éditions), EcrivainCreancesExpresso.cs (créances), EcrivainOrdonnancesTresor.cs (Trésor). Les éditions Crystal de RIG v2 sont posées dans
// la file des éditions (EditionsEtatsV2.PoserAsync), comme les autres états de la V3.
// L'intégration des créances transitoires de frmGestionCreances (et ses contrôles frmCreanceControle, frmCreanceConstestation) est celle de
// « Intégrer des créances » (PROC_INTEGCREANCE, lots 8 et 27 : mêmes tables). Ce que ce lot ne fait pas encore (frmReleveCptePC, frmRecapPCPyeur
// -- le relevé de compte PC, LancerRelCptePC du composant CLI_ED_CRYSTAL --, frmPCChangePyeur, frmPCReppart, frmEditionNotification, la
// correction manuelle de frmCreanceControle et frmCreanceConstestation, les rééditions et la suppression de frmCreancesReedit) est nommé au chef
// du plan, pas rangé au menu.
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
