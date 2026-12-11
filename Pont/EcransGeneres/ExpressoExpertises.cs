namespace RigV3Desktop.Pont.EcransGeneres;

// LES EXPERTISES, LE BODACC, FIBEN ET LES STATISTIQUES DE L'EXPRESSO (lot 26 du plan-0b5d53ce, « Expresso 6/6 », 11/12/2026 ; choix de
// l'utilisateur du 03/12 : l'Expresso EN ENTIER). Source faisant foi : le programme VB6 Expresso, D:\RigApplication\Source\VB6\Exe\Rig\
// RIG_Factu_Expresso (menu : frmLeft.frm, onglet « Expertises » :1322-1327 -- EXPERTCOMPTES, EXPERTERB, EXPERTBALANCE, GESTBANQEXP,
// EXPERTTRANSFERT, ouverts :1038-1064 ; « BODACC » :1320 et :434 ; « Outils divers » : RELVEBOD :410, EDIFIBEN :424, STATINTERNES :448 ;
// « Administration » : REGENLIGNE :119, STATS :124, VERIFBASE :114). Rangés au menu (Pont/MenuAccueil.cs) : opérations « Expertises » et
// « BODACC et statistiques », domaine comptabilité.
//
// Écrans de ce fichier et leurs fenêtres VB6 :
//   - PROC_EXPERTCOMPTES « Comptes d'expertises » : frmExpertComptes (la liste, l'état des comptes, l'état d'un compte) et les boutons de la
//     gestion du compte d'une mesure (Source\VB6\Bin Ult Cliente\CLI_FACTURATION\frmMesureInstruction.frm, ouverte par CLI_GERE_MESURE.
//     LancerGestionCompte) : demande et réception de consignation (frmDemConsign, frmRecConsign), taxation (frmTaxation), ordre de paiement
//     (frmOrdrePaiement), demande de versement d'acompte (frmDVA), acompte et paiement de l'expert (frmMIAcompteExpert), déconsignation
//     (frmMIDeconsignation), autre écriture (frmExpAutres) ;
//   - PROC_EXPERTECRITURES « Écritures des comptes d'expertises » : les trois cadres de frmMesureInstruction (demandes de consignation et leur
//     « Acquittée », taxations et ordres, écritures) et leurs menus : réceptionner une ou deux demandes, verser l'acompte demandé, modifier ou
//     supprimer une écriture ;
//   - PROC_EXPERTERB « Rapprochement des expertises » : frmExpertERB (pointage, dépointage, état de rapprochement) ;
//   - PROC_EXPERTBALANCE « Éditions des expertises » : frmExpertBalance (balance, journal, grand livre) ;
//   - PROC_GESTBANQEXP « Banques d'expertises » : frmLstBanq en mode expertise (binExp) et frmExpertBanque ;
//   - PROC_EXPERTTRANSFERT « Transfert compte à compte » : frmExpertTransfert ;
//   - PROC_BODACCGESTION « Gestion du BODACC » : frmBODACCGestion (factures à payer, payées, non facturées ; paiement ; suivi) ;
//   - PROC_RELVEBOD « Relevé BODACC » : FrmReleveBodacc (le relevé trimestriel) ;
//   - PROC_EDIFIBEN « Rapport FIBEN » : frmEDI_FIBEN (la transmission FIBEN du mois) ;
//   - PROC_STATS « Statistiques » : frmStatistiques (six éditions des encaissements et des ventes) ;
//   - PROC_REGENLIGNE « Régénération d'une ligne d'édition » : frmGenererLigneEdition ;
//   - PROC_STATINTERNES « Statistiques internes » : frmStatInternes (statistiques internes, répartition JC et OP, statistiques web, ouvertures
//     par activité) ;
//   - PROC_VERIFBASE « Vérification de la base » : frmSupervisionBase (les dix contrôles des factures et des articles).
// Lecteurs et écrivains : Serveur/Socle/EcransGeneres/LecteurExpertises.cs et EcrivainExpertises.cs (les six écrans des expertises),
// LecteurBodaccExpresso.cs et EcrivainBodaccExpresso.cs (BODACC, relevé), EcrivainFibenExpresso.cs (FIBEN, régénération d'une ligne
// d'édition), LecteurStatistiquesExpresso.cs (statistiques, et leur écrivain), LecteurStatistiquesInternesExpresso.cs (statistiques internes),
// LecteurSupervisionBaseExpresso.cs (vérification de la base). Les
// éditions Crystal de RIG v2 sont posées dans la file des éditions (EditionsEtatsV2.PoserAsync), comme les autres états de la V3.
//
// Les lignes d'exemple sont ANONYMES (noms fictifs) : la base du greffe les remplace quand le lecteur répond.
public sealed class DomaineExpressoExpertises : IDomaineEcrans
{
    /// <summary>Les modes de paiement d'une consignation (frmRecConsign.frm Form_Activate :120-125), au libellé de la liste.</summary>
    internal static readonly string[] ModesConsignation = ["CH - Chèque", "VI - Virement", "CB - Carte bancaire", "ES - Espèces", "REG - Régularisation"];

    /// <summary>Les modèles de lettre-chèque d'une banque d'expertise (frmExpertBanque.frm Form_Activate :190-200).</summary>
    internal static readonly string[] ModelesLc =
        ["Standard", "Banque Populaire", "Banque Rhône-Alpes", "BNP", "CDC", "CIC", "HSBC", "Crédit Agricole", "Crédit Mutuel", "La Poste", "SMC"];

    /// <summary>Les six éditions de frmStatistiques (cmdImprimer_Click :11-43), au libellé de leur bouton d'option.</summary>
    internal static readonly string[] Statistiques =
    [
        "Répartition des encaissements", "Rapprochement des encaissements", "Évolution des encaissements", "Répartition des ventes",
        "Ventes par catégorie", "Évolution du CA",
    ];

    /// <summary>Les quatre cases de frmStatInternes (chkStatInternes, chkJCOP, chkWeb, chkActivites), au libellé de la case.</summary>
    internal static readonly string[] StatistiquesInternes = ["Statistiques internes", "Répartition des JC et OP", "Statistiques web", "Ouvertures par activité"];

    public IEnumerable<DescripteurEcran> Ecrans() =>
    [
        // ---- Comptes d'expertises (frmExpertComptes.frm) : la liste (m_RemplirLsv :456-577), « Imprimer » (cmdImprimer_Click :712-766),
        // « Visualiser le compte » (mnuVisuCompte_Click :919-982) ; « Gérer le compte » (Timer1_Timer :1002-1019) ouvre la gestion du compte de
        // la mesure, dont la réception de consignation (frmRecConsign.frm CmdValider_Click :40-66, m_CreateRC :265-330) et l'évènement de
        // procédure qui la suit (m_GererEP :855-917).
        new DescripteurEcran
        {
            Code = "PROC_EXPERTCOMPTES", Titre = "Comptes d'expertises", Sujet = "comptes d'expertises",
            Forme = FormeEcran.File,
            Recherche = "Rechercher un numéro d'expertise, d'instance, un nom…",
            Criteres = ["N° d'expertise", "N° d'instance", "Année", "État", "Type", "Non soldées", "Seuil"],
            Valider = "Approvisionner",
            Gestes = ["Approvisionner", "Demander une consignation", "Taxer les frais de l'expert", "Saisir un ordre de paiement",
                      "Demander le versement d'un acompte", "Verser un acompte", "Payer les frais de l'expert", "Déconsigner", "Créer une écriture",
                      "Visualiser le compte", "Imprimer l'état des comptes"],
            Parametres =
            [
                Champ.Liste("Consignation", "Initiale", "Complémentaire"), Champ.Texte("Partie"), Champ.Texte("Expert"), Champ.Montant("Montant"),
                Champ.Montant("TVA"), Champ.Date("Date"), Champ.Liste("Sens", "Débit", "Crédit"), Champ.Liste("Mode de paiement", ModesConsignation),
                Champ.Texte("Payeur"), Champ.Texte("Banque du tireur"), Champ.Texte("N° de titre"), Champ.Texte("Libellé"), Champ.Texte("Banque d'expertise"),
                Champ.Case("Éditer le reçu"), Champ.Date("Arrêté au"), Champ.Date("Date limite"), Champ.Case("Acquittée"),
                Champ.Case("Confirmer malgré les demandes non acquittées"), Champ.Case("Confirmer le dépassement"),
            ],
            // La date d'arrêté est à la fois un critère de la liste (le solde à cette date) et la date de l'état des comptes imprimé.
            ParametresCherchent = true,
            // Règle d'interface du 09/12/2026 (conv-2427) : l'action principale sur des lignes cochées se confirme par une question.
            Confirmations = new Dictionary<string, string>
            {
                ["Approvisionner"] = "Confirmez-vous la consignation de {Montant} € sur {lignes} ?",
                ["Demander une consignation"] = "Confirmez-vous la demande de consignation de {Montant} € sur {lignes} ?",
                ["Taxer les frais de l'expert"] = "Confirmez-vous la taxation des frais de l'expert sur {lignes} ?",
                ["Saisir un ordre de paiement"] = "Confirmez-vous l'ordre de paiement sur {lignes} ?",
                ["Demander le versement d'un acompte"] = "Confirmez-vous la demande de versement d'un acompte sur {lignes} ?",
                ["Verser un acompte"] = "Confirmez-vous le versement d'un acompte sur {lignes} ?",
                ["Payer les frais de l'expert"] = "Confirmez-vous le paiement des frais de l'expert sur {lignes} ?",
                ["Déconsigner"] = "Confirmez-vous la déconsignation sur {lignes} ?",
                ["Créer une écriture"] = "Confirmez-vous l'écriture sur {lignes} ?",
            },
            Rang = 5,
            // Le solde du compte à la date d'arrêté (m_RemplirLsv :478-484 : crédits RCI, RCC, CREDIT moins débits DECONS, PFE*, VA, DEBIT).
            Etats = EtatsEcran.Trois("Débiteur", "Créditeur", "Soldé"),
            EtatsGestes = new Dictionary<string, string[]>
            {
                ["Approvisionner"] = ["AFaire", "EnCours", "Validee"], ["Demander une consignation"] = ["AFaire", "EnCours", "Validee"],
                ["Taxer les frais de l'expert"] = ["AFaire", "EnCours", "Validee"], ["Saisir un ordre de paiement"] = ["AFaire", "EnCours", "Validee"],
                ["Demander le versement d'un acompte"] = ["AFaire", "EnCours", "Validee"], ["Verser un acompte"] = ["AFaire", "EnCours", "Validee"],
                ["Payer les frais de l'expert"] = ["AFaire", "EnCours", "Validee"], ["Déconsigner"] = ["AFaire", "EnCours", "Validee"],
                ["Créer une écriture"] = ["AFaire", "EnCours", "Validee"],
                ["Visualiser le compte"] = ["AFaire", "EnCours", "Validee"],
                ["Imprimer l'état des comptes"] = ["AFaire", "EnCours", "Validee"],
            },
            // cboTypeExpertise (:522-530) : « Expertises » (MSINS_TYPE_MESURE LIKE 'EXP%') ou « Autres ».
            Groupes = ["Expertises", "Autres mesures"],
            Sections =
            [
                Marche("Critères", "Les mesures ouvertes avant l'arrêté (aujourd'hui par défaut), en cours par défaut, d'expertise par défaut ; le " +
                    "numéro d'expertise, la liste des instances, l'année (les 4 premiers caractères du numéro), les seules non soldées, ou un solde " +
                    "inférieur au seuil.", true, "N° d'expertise", "N° d'instance", "Année", "État", "Type", "Arrêté au", "Non soldées", "Seuil"),
                Marche("Approvisionner", "Une consignation initiale (RCI) ou complémentaire (RCC) reçue d'une partie de l'instance : le montant " +
                    "(non nul), la date, le mode, le payeur, sa banque, le numéro du titre, sur la banque d'expertise par défaut. L'évènement de " +
                    "procédure de l'opération est écrit avec elle. Plusieurs comptes cochés : une consignation par compte, chacune refusée en rouge " +
                    "si elle ne passe pas (une partie introuvable dans l'instance de la mesure).", false,
                    "Consignation", "Partie", "Montant", "Date", "Mode de paiement", "Payeur", "Banque du tireur", "N° de titre", "Libellé", "Éditer le reçu"),
                Marche("Demander une consignation", "La demande initiale (DCI, une seule par mesure et par partie) ou complémentaire (DCC) adressée à une " +
                    "partie de l'instance : le montant (non nul), la date et la date limite (aujourd'hui et dans 15 jours par défaut), « Acquittée ». " +
                    "Une demande complémentaire alors que les demandes de la partie ne sont pas couvertes par ses consignations se confirme en " +
                    "cochant « Confirmer malgré les demandes non acquittées ». Plusieurs comptes cochés : une demande par compte.", false,
                    "Consignation", "Partie", "Montant", "Date", "Date limite", "Acquittée", "Confirmer malgré les demandes non acquittées"),
                Marche("Taxer les frais de l'expert", "La taxation des frais de l'expert (frmTaxation) : l'expert (le premier actif de la mesure par " +
                    "défaut), la date, le TTC (par défaut les consignations reçues moins les taxations déjà faites), la TVA (19,6 % avant 2014, 20 % " +
                    "ensuite, si elle n'est pas saisie). Elle s'écrit TAXESUP, TAXEINF ou TAXEEGA selon que les taxations dépassent, n'atteignent pas " +
                    "ou égalent les consignations reçues.", false, "Expert", "Montant", "TVA", "Date"),
                Marche("Saisir un ordre de paiement", "L'ordre fait à une partie de payer l'expert (frmOrdrePaiement) : la partie, l'expert, la date, " +
                    "le montant (par défaut ce qui manque aux consignations pour payer les frais taxés). Au-delà, RIG v2 demande confirmation : cochez " +
                    "« Confirmer le dépassement ».", false, "Partie", "Expert", "Montant", "Date", "Confirmer le dépassement"),
                Marche("Demander le versement d'un acompte", "La demande de versement d'un acompte à l'expert (frmDVA) : l'expert, la date, le " +
                    "montant. Au-delà du solde du compte, cochez « Confirmer le dépassement ». L'acompte se verse ensuite depuis la demande, dans " +
                    "« Écritures des comptes d'expertises ».", false, "Expert", "Montant", "Date", "Confirmer le dépassement"),
                Marche("Verser un acompte", "L'acompte versé à l'expert (frmMIAcompteExpert, VA) : l'expert, la date, le montant (le solde du compte " +
                    "par défaut), le libellé, le payeur, sa banque, le titre, le mode, sur la banque d'expertise par défaut. Au-delà du solde, cochez " +
                    "« Confirmer le dépassement ».", false, "Expert", "Montant", "Date", "Libellé", "Payeur", "Banque du tireur", "N° de titre",
                    "Mode de paiement", "Confirmer le dépassement"),
                Marche("Payer les frais de l'expert", "Le paiement des frais taxés de l'expert (frmMIAcompteExpert, PFE) : comme un acompte ; le " +
                    "montant par défaut est ce qui reste des frais taxés après les acomptes et paiements, au plus le solde. Au-delà du solde ou des " +
                    "frais taxés, cochez « Confirmer le dépassement ».", false, "Expert", "Montant", "Date", "Libellé", "Payeur", "Banque du tireur",
                    "N° de titre", "Mode de paiement", "Confirmer le dépassement"),
                Marche("Déconsigner", "La déconsignation rendue à une partie (frmMIDeconsignation, DECONS) : la partie, la date, le montant (par " +
                    "défaut les consignations moins les frais taxés et les déconsignations, au plus le solde), le libellé, le payeur, sa banque, le " +
                    "titre, sur la banque par défaut. Au-delà du solde, ou du solde après paiement des frais taxés, cochez « Confirmer le " +
                    "dépassement ».", false, "Partie", "Montant", "Date", "Libellé", "Payeur", "Banque du tireur", "N° de titre", "Confirmer le dépassement"),
                Marche("Créer une écriture", "Une autre écriture au débit ou au crédit du compte (frmExpAutres) : le sens, la date, le montant, le " +
                    "libellé, le payeur, sa banque, le titre, la banque d'expertise (par son code ; la banque par défaut sinon), le mode. Le compte " +
                    "général EXPERTISE ne reçoit que ce geste.", false, "Sens", "Montant", "Date", "Libellé", "Payeur", "Banque du tireur", "N° de titre",
                    "Banque d'expertise", "Mode de paiement"),
                Marche("Éditions", "« Imprimer l'état des comptes » : l'état des comptes cochés arrêté à la date (Expresso_Expertises.rpt) ; " +
                    "« Visualiser le compte » : les écritures du compte et ses experts (MesureEtatCompte.rpt). Posés dans la file des éditions.", false),
            ],
            Lignes =
            [
                Ligne("Expertise 2026EXP0012 · instance 2026R00145", "Alpha Bâtiment c/ Bêta Immobilier · solde 1 500,00 € créditeur", "Expertises", "EnCours"),
                Ligne("Expertise 2026EXP0019 · instance 2026R00201", "Gamma c/ Delta · solde 0,00 €", "Expertises", "Validee"),
                Ligne("Expertise 2026EXP0021 · instance 2026R00233", "Epsilon c/ Zêta · solde -320,00 € débiteur", "Expertises", "AFaire"),
                Ligne("Mesure 2026MES0004 · instance 2026R00178", "Êta c/ Thêta · solde 800,00 € créditeur", "Autres mesures", "EnCours"),
                Ligne("Expertise 2026EXP0025 · instance 2026R00240", "Iota c/ Kappa · solde 2 000,00 € créditeur", "Expertises", "EnCours"),
                Ligne("Expertise 2026EXP0031 · instance 2026R00262", "Lambda c/ Mu · solde 0,00 €", "Expertises", "Validee"),
            ],
        },

        // ---- Écritures des comptes d'expertises : les trois cadres de la gestion du compte d'une mesure (CLI_FACTURATION\frmMesureInstruction.frm
        // m_remplirLvw :886-1078) et leurs menus (lvwDC_MouseDown :1172-1287, lvwOP_MouseDown :1305-1325, lvwRC_MouseDown :1357-1510) : réceptionner
        // une ou deux demandes de consignation (m_lancerRC « CreAssist »), verser l'acompte demandé (mnuCreatAcompte), modifier (le double clic de
        // chaque cadre) ou supprimer une écriture (m_SupprimerLigne :2123-2159).
        new DescripteurEcran
        {
            Code = "PROC_EXPERTECRITURES", Titre = "Écritures des comptes d'expertises", Sujet = "écritures des comptes d'expertises",
            Forme = FormeEcran.File,
            Recherche = "Rechercher un numéro d'expertise, d'instance, un nom…",
            Criteres = ["N° d'expertise", "N° d'instance"],
            Valider = "Réceptionner la consignation",
            Gestes = ["Réceptionner la consignation", "Verser l'acompte", "Modifier l'écriture", "Supprimer l'écriture"],
            Parametres =
            [
                Champ.Texte("Partie"), Champ.Texte("Expert"), Champ.Montant("Montant"), Champ.Montant("TVA"), Champ.Date("Date"), Champ.Date("Date limite"),
                Champ.Case("Acquittée"), Champ.Liste("Sens", "Débit", "Crédit"), Champ.Liste("Mode de paiement", ModesConsignation), Champ.Texte("Payeur"),
                Champ.Texte("Banque du tireur"), Champ.Texte("N° de titre"), Champ.Texte("Libellé"), Champ.Texte("Banque d'expertise"),
                Champ.Case("Éditer le reçu"), Champ.Case("Confirmer le dépassement"),
            ],
            Confirmations = new Dictionary<string, string>
            {
                ["Réceptionner la consignation"] = "Confirmez-vous la réception de la consignation de {lignes} ?",
                ["Verser l'acompte"] = "Confirmez-vous le versement de l'acompte de {lignes} ?",
                ["Modifier l'écriture"] = "Confirmez-vous la modification de {lignes} ?",
                // m_SupprimerLigne :2132 : « Confirmez-vous la suppression de cette ligne ? ».
                ["Supprimer l'écriture"] = "Confirmez-vous la suppression de {lignes} ?",
            },
            Rang = 5,
            Etats = EtatsEcran.Trois("À consigner", "Enregistrée", "Pointée"),
            EtatsGestes = new Dictionary<string, string[]>
            {
                // Une demande acquittée n'a plus « Réceptionner » (lvwDC_MouseDown :1237, :1273) ; une écriture pointée ne se modifie ni ne se supprime
                // (BloquerModif, lvwRC_MouseDown :1376-1490).
                ["Réceptionner la consignation"] = ["AFaire"], ["Verser l'acompte"] = ["EnCours"],
                ["Modifier l'écriture"] = ["AFaire", "EnCours"], ["Supprimer l'écriture"] = ["AFaire", "EnCours"],
            },
            Groupes = ["Demandes de consignation", "Taxations, ordres et demandes d'acompte", "Écritures du compte"],
            Sections =
            [
                Marche("Critères", "Le numéro d'expertise (complété comme dans RIG v2 : « 01E26011 » -> 2001E26011 ; plusieurs, séparés par « ; ») ou " +
                    "d'instance : toutes les écritures de ces comptes, dans l'ordre du compte. RIG v2 ouvre la gestion d'UN compte : sans critère, " +
                    "aucune ligne.", true, "N° d'expertise", "N° d'instance"),
                Marche("Réceptionner la consignation", "Sur une ou deux demandes de consignation du même type et non acquittées : la consignation " +
                    "initiale (RCI) ou complémentaire (RCC) reçue, liée aux demandes ; la partie de la demande, le montant qui leur manque, la date du " +
                    "jour et la banque d'expertise par défaut, sauf saisie. « Acquittée » se recalcule : une demande est acquittée quand elle a reçu " +
                    "exactement son montant. Plusieurs mesures cochées : une réception par mesure.", false,
                    "Partie", "Montant", "Date", "Mode de paiement", "Payeur", "Banque du tireur", "N° de titre", "Libellé", "Éditer le reçu"),
                Marche("Verser l'acompte", "Sur une demande de versement d'acompte (DVA) : l'acompte versé à l'expert (VA), lié à la demande, de son " +
                    "montant et pour son expert sauf saisie. Au-delà du solde du compte, cochez « Confirmer le dépassement ».", false,
                    "Expert", "Montant", "Date", "Mode de paiement", "Payeur", "Banque du tireur", "N° de titre", "Libellé", "Confirmer le dépassement"),
                Marche("Modifier l'écriture", "Les champs saisis remplacent ceux de l'écriture ; un champ laissé vide garde sa valeur. Selon le type : " +
                    "la partie, la date limite et « Acquittée » d'une demande ; l'expert et la TVA d'une taxation (recalculée si le montant change) ; " +
                    "le sens et la banque d'expertise d'une autre écriture. Une écriture pointée ne se modifie pas.", false,
                    "Partie", "Expert", "Montant", "TVA", "Date", "Date limite", "Acquittée", "Sens", "Mode de paiement", "Payeur", "Banque du tireur",
                    "N° de titre", "Libellé", "Banque d'expertise", "Confirmer le dépassement"),
                Marche("Supprimer l'écriture", "L'écriture est effacée du compte ; son évènement de procédure reste, détaché, comme dans RIG v2. Refusée " +
                    "si une autre écriture la désigne (une réception liée à la demande, un acompte lié à sa demande) ou si elle est pointée.", false),
            ],
            Lignes =
            [
                Ligne("Demande de consignation initiale du 02/08/2026 · 400,00 €", "expertise 2026EXP0012 · Alpha Bâtiment · à consigner avant le 17/08/2026 · reçu 0,00 € · DCI", "Demandes de consignation", "AFaire"),
                Ligne("Demande de consignation complémentaire du 01/09/2026 · 300,00 €", "expertise 2026EXP0012 · Alpha Bâtiment · acquittée · DCC", "Demandes de consignation", "EnCours"),
                Ligne("Taxation des frais du 15/10/2026 · 650,00 €", "expertise 2026EXP0012 · expert : M. Expert · TVA 108,33 € · TAXEINF", "Taxations, ordres et demandes d'acompte", "EnCours"),
                Ligne("Demande de versement d'acompte du 20/10/2026 · 200,00 €", "expertise 2026EXP0012 · expert : M. Expert · DVA", "Taxations, ordres et demandes d'acompte", "EnCours"),
                Ligne("Consignation complémentaire du 05/09/2026 · 300,00 €", "expertise 2026EXP0012 · Alpha Bâtiment · titre 0045871 · non pointée · RCC", "Écritures du compte", "EnCours"),
                Ligne("Acompte versé du 25/10/2026 · 200,00 €", "expertise 2026EXP0012 · Expert : M. Expert · pointée « REL10 » · VA", "Écritures du compte", "Validee", 0),
            ],
        },

        // ---- Rapprochement des expertises (frmExpertERB.frm) : les écritures d'une banque (GetEcritures :268-358), le pointage
        // (lvwEcritures_DblClick :385-408) validé par cmdValider_Click (:59-82), l'état de rapprochement (cmdEdition_Click :464-513).
        new DescripteurEcran
        {
            Code = "PROC_EXPERTERB", Titre = "Rapprochement des expertises", Sujet = "écritures d'expertises",
            Forme = FormeEcran.File,
            Recherche = "Rechercher une expertise, un titre, un nom, un libellé…",
            Criteres = ["N° d'expertise"],
            Valider = "Pointer",
            Gestes = ["Pointer", "Dépointer", "Éditer l'état de rapprochement"],
            Parametres =
            [
                Champ.Texte("Banque"), Champ.Liste("Écritures", "Non pointées", "Pointées", "Toutes"), Champ.Texte("Référence de pointage"),
                Champ.Date("Date de pointage"), Champ.Date("Mois de l'état"),
            ],
            // La banque et le choix des écritures filtrent la liste ET portent l'état de rapprochement (cmdEdition_Click :464-513).
            ParametresCherchent = true,
            Confirmations = new Dictionary<string, string> { ["Dépointer"] = "Confirmez-vous le dépointage de {lignes} ?" },
            Rang = 5,
            Etats = EtatsEcran.Trois("Non pointée", "Pointée après l'arrêté", "Pointée"),
            EtatsGestes = new Dictionary<string, string[]>
            {
                ["Pointer"] = ["AFaire"], ["Dépointer"] = ["EnCours", "Validee"], ["Éditer l'état de rapprochement"] = ["AFaire", "EnCours", "Validee"],
            },
            Groupes = ["Crédits", "Débits"],
            Sections =
            [
                Marche("Critères", "La banque d'expertise (la banque par défaut à l'ouverture), les écritures non pointées par défaut, pointées ou " +
                    "toutes ; les soldes comptable et bancaire de la banque s'affichent au-dessus de la liste.", true, "Banque", "Écritures"),
                Marche("Pointage", "Les écritures cochées prennent la référence et la date de pointage (« Référence de pointage absente. » sans " +
                    "référence) ; « Dépointer » les efface.", false, "Référence de pointage", "Date de pointage"),
                Marche("État de rapprochement", "Arrêté au dernier jour du mois choisi (Expresso_ERBExpert.rpt) : le solde comptable, le solde du " +
                    "relevé, les écritures de la banque selon le choix « Écritures ». Posé dans la file des éditions.", false, "Mois de l'état"),
            ],
            Lignes =
            [
                Ligne("Écriture du 03/03/2026 · RCI · 1 500,00 €", "expertise 2026EXP0012 · Alpha Bâtiment · chèque 0045871 · non pointée", "Crédits", "AFaire"),
                Ligne("Écriture du 10/03/2026 · VA · 600,00 €", "expertise 2026EXP0012 · Expert A · pointée « REL-03 » le 31/03/2026", "Débits", "Validee"),
                Ligne("Écriture du 12/03/2026 · DEBIT · 2 000,00 €", "expertise EXPERTISE · transfert · non pointée", "Débits", "AFaire"),
                Ligne("Écriture du 14/03/2026 · RCC · 400,00 €", "expertise 2026EXP0021 · Epsilon · virement · non pointée", "Crédits", "AFaire"),
                Ligne("Écriture du 18/03/2026 · DECONS · 150,00 €", "expertise 2026EXP0019 · Gamma · pointée « REL-03 » le 31/03/2026", "Débits", "Validee"),
                Ligne("Écriture du 20/03/2026 · CREDIT · 2 000,00 €", "expertise EXPERTISE · transfert · pointée « REL-03 » le 31/03/2026", "Crédits", "Validee"),
            ],
        },

        // ---- Éditions des expertises (frmExpertBalance.frm cmdImprimer_Click :13-180) : la balance (Expresso_ExpertBalance.rpt), le journal
        // (JournalExpertises.rpt) et le grand livre (Expresso_ExpertiseGL.rpt).
        new DescripteurEcran
        {
            Code = "PROC_EXPERTBALANCE", Titre = "Éditions des expertises", Sujet = "comptes d'expertises",
            Forme = FormeEcran.Etat,
            Parametres =
            [
                Champ.Periode("Période"), Champ.Texte("Banque"), Champ.Liste("Type", "Tous", "Expertises", "Autres"),
                Champ.Liste("Édition", "Balance", "Journal", "Grand livre"), Champ.Case("Non soldées"), Champ.Case("Non soldées sur la période"),
            ],
            Colonnes = [Champ.Date("Date"), "N° de mesure", "Libellé", Champ.Montant("Solde précédent"), Champ.Montant("Débit"), Champ.Montant("Crédit"), Champ.Montant("Solde")],
            Gestes = ["Imprimer"],
            Recherche = "Rechercher un numéro de mesure, une instance, un nom…",
            Criteres = ["Période", "Banque", "Type", "Édition", "Non soldées", "Non soldées sur la période"],
            Valider = "Imprimer",
            ParametresCherchent = true,
            Rang = 5,
            Etats = EtatsEcran.Trois("Débiteur", "Créditeur", "Soldé"),
            Groupes = ["Comptes", "Écritures"],
            Sections =
            [
                Marche("Critères", "Du 1er janvier au jour par défaut (la fin ne précède pas le début : « La date de fin ne peut pas être inférieure à " +
                    "la date de début. ») ; toutes les banques ou le code d'une banque d'expertise ; les expertises par défaut.", true,
                    "Période", "Banque", "Type"),
                Marche("Édition", "La balance des comptes (solde précédent, débit et crédit de la période ; les seules non soldées, ou non soldées et " +
                    "mouvementées sur la période), le journal des écritures par date ou le grand livre par mesure. Posée dans la file des éditions.", true,
                    "Édition", "Non soldées", "Non soldées sur la période"),
            ],
            Lignes =
            [
                Ligne("2026EXP0012", "instance 2026R00145 · Alpha Bâtiment c/ Bêta Immobilier", "Comptes", "EnCours") with
                    { Valeurs = ["", "2026EXP0012", "2026R00145 Alpha Bâtiment", "0.00", "600.00", "2100.00", "1500.00"] },
                Ligne("2026EXP0021", "instance 2026R00233 · Epsilon c/ Zêta", "Comptes", "AFaire") with
                    { Valeurs = ["", "2026EXP0021", "2026R00233 Epsilon", "0.00", "320.00", "0.00", "-320.00"] },
                Ligne("2026EXP0019", "instance 2026R00201 · Gamma c/ Delta", "Comptes", "Validee") with
                    { Valeurs = ["", "2026EXP0019", "2026R00201 Gamma", "200.00", "200.00", "0.00", "0.00"] },
                Ligne("2026EXP0025", "instance 2026R00240 · Iota c/ Kappa", "Comptes", "EnCours") with
                    { Valeurs = ["", "2026EXP0025", "2026R00240 Iota", "0.00", "0.00", "2000.00", "2000.00"] },
                Ligne("2026EXP0031", "instance 2026R00262 · Lambda c/ Mu", "Comptes", "Validee") with
                    { Valeurs = ["", "2026EXP0031", "2026R00262 Lambda", "500.00", "500.00", "0.00", "0.00"] },
                Ligne("2026EXP0033", "instance 2026R00270 · Nu c/ Xi", "Comptes", "EnCours") with
                    { Valeurs = ["", "2026EXP0033", "2026R00270 Nu", "0.00", "0.00", "750.00", "750.00"] },
            ],
        },

        // ---- Banques d'expertises (frmLstBanq.frm en mode expertise, binExp : la liste BANQUE_EXPERTISE :165, la suppression :221-280 ;
        // frmExpertBanque.frm, la fiche : cmdValider_Click :27-150).
        new DescripteurEcran
        {
            Code = "PROC_GESTBANQEXP", Titre = "Banques d'expertises", Sujet = "banques d'expertises",
            Forme = FormeEcran.Referentiel,
            Colonnes =
            [
                Champ.Requis("Code"), Champ.Requis("Nom"), "Adresse", "Complément", "Code postal", "Ville", Champ.Case("Lettres-chèques"),
                Champ.Nombre("N° de la prochaine lettre-chèque"), Champ.Liste("Modèle de lettre-chèque", ModelesLc), Champ.Case("Par défaut"),
            ],
            Recherche = "Rechercher un code, un nom de banque…",
            Criteres = ["Code", "Nom"],
            Valider = "Enregistrer",
            Rang = 4,
            Etats = EtatsEcran.Trois("Sans écriture", "Avec écritures", "Banque par défaut"),
            Groupes = ["Banques d'expertises"],
            Sections =
            [
                Marche("Banque", "Le code et le nom sont obligatoires, le code unique. La première banque créée devient la banque par défaut ; en " +
                    "cocher une autre décoche la précédente. Une banque qui porte des écritures d'expertise ne se supprime pas.", true, "Code", "Nom",
                    "Adresse", "Complément", "Code postal", "Ville", "Par défaut"),
                Marche("Lettres-chèques", "La banque émet des lettres-chèques : le numéro de la prochaine (1 par défaut) et son modèle.", false,
                    "Lettres-chèques", "N° de la prochaine lettre-chèque", "Modèle de lettre-chèque"),
            ],
            Lignes =
            [
                Ligne("CDC", "Caisse des dépôts · banque par défaut · 12 écritures", "Banques d'expertises", "Validee") with
                    { Valeurs = ["CDC", "Caisse des dépôts", "", "", "", "", "oui", "120", "CDC", "oui"] },
                Ligne("BQEXP2", "Banque des expertises 2 · sans écriture", "Banques d'expertises", "AFaire") with
                    { Valeurs = ["BQEXP2", "Banque des expertises 2", "", "", "", "", "", "1", "", ""] },
                Ligne("CAT401", "Compte à terme 401 · 3 écritures", "Banques d'expertises", "EnCours") with
                    { Valeurs = ["CAT401", "Compte à terme 401", "", "", "", "", "", "1", "", ""] },
                Ligne("CAT402", "Compte à terme 402 · sans écriture", "Banques d'expertises", "AFaire") with
                    { Valeurs = ["CAT402", "Compte à terme 402", "", "", "", "", "", "1", "", ""] },
                Ligne("CDCINT", "Caisse des dépôts, intérêts · 2 écritures", "Banques d'expertises", "EnCours") with
                    { Valeurs = ["CDCINT", "Caisse des dépôts, intérêts", "", "", "", "", "", "1", "", ""] },
                Ligne("BQLC", "Banque des lettres-chèques · lettres-chèques n° 45", "Banques d'expertises", "AFaire") with
                    { Valeurs = ["BQLC", "Banque des lettres-chèques", "", "", "", "", "oui", "45", "Standard", ""] },
            ],
        },

        // ---- Transfert compte à compte (frmExpertTransfert.frm cmdValider_Click :17-63 ; les banques et l'expertise générale : Form_Activate
        // :66-150).
        new DescripteurEcran
        {
            Code = "PROC_EXPERTTRANSFERT", Titre = "Transfert compte à compte", Sujet = "transferts",
            Forme = FormeEcran.Saisie,
            Recherche = "Rechercher un transfert : libellé, titre, banque…",
            Criteres = ["Banque"],
            Valider = "Transférer",
            Rang = 5,
            Etats = EtatsEcran.Trois("À saisir", "En cours", "Transféré"),
            Groupes = ["Transferts"],
            Marches =
            [
                Marche("Transfert", "Un débit sur la banque de départ et un crédit sur la banque de destination, du même montant, sur l'expertise " +
                    "générale (« EXPERTISE ») : deux banques différentes, un montant non nul. Il faut au moins deux banques d'expertises.", true,
                    Champ.Requis("Banque de départ"), Champ.Requis("Banque de destination"), Champ.Requis("Montant"), Champ.Date("Date"),
                    Champ.Texte("Libellé"), Champ.Texte("N° de titre")),
            ],
            Lignes =
            [
                Ligne("Transfert du 12/03/2026 · 2 000,00 €", "de CDC vers BQEXP2 · « Virement de trésorerie »", "Transferts", "Validee", 0),
                Ligne("Transfert du 02/03/2026 · 5 000,00 €", "de CDC vers CAT401 · « Placement à terme »", "Transferts", "Validee", 0),
                Ligne("Transfert du 20/02/2026 · 1 200,00 €", "de CAT401 vers CDC · « Échéance »", "Transferts", "Validee", 0),
                Ligne("Transfert du 05/02/2026 · 300,00 €", "de CDCINT vers CDC · « Intérêts »", "Transferts", "Validee", 0),
                Ligne("Transfert du 15/01/2026 · 8 000,00 €", "de CDC vers CAT402 · « Placement à terme »", "Transferts", "Validee", 0),
                Ligne("Transfert du 03/01/2026 · 650,00 €", "de BQEXP2 vers CDC · titre 0045001", "Transferts", "Validee", 0),
            ],
        },

        // ---- Gestion du BODACC (frmBODACCGestion.frm) : la liste (CmdCharger_Click :11-63, RequeteChargement :68-104), le paiement des factures
        // cochées (cmdValider_Click :196-381), le suivi (cmdEdition_Click :105-136).
        new DescripteurEcran
        {
            Code = "PROC_BODACCGESTION", Titre = "Gestion du BODACC", Sujet = "factures BODACC",
            Forme = FormeEcran.File,
            Recherche = "Rechercher un numéro de facture BODACC…",
            Criteres = ["N° de facture"],
            Valider = "Enregistrer le paiement",
            Gestes = ["Enregistrer le paiement", "Éditer le suivi"],
            Parametres =
            [
                Champ.Liste("Factures", "À payer", "Payées", "Non facturées"), Champ.Date("Du"), Champ.Date("Au"),
                Champ.Liste("Date des payées", "Date de facture", "Date de paiement"), Champ.Date("Date de paiement"), Champ.Texte("N° de chèque"),
                Champ.Case("Créer l'écriture comptable"),
            ],
            // Les critères de la liste portent aussi l'édition du suivi (cmdEdition_Click :105-136 relit RequeteChargement).
            ParametresCherchent = true,
            Confirmations = new Dictionary<string, string>
            {
                ["Enregistrer le paiement"] = "Vous allez enregistrer le paiement des factures cochées. Confirmez-vous le traitement ?",
            },
            Rang = 5,
            Etats = EtatsEcran.Trois("Non facturé", "À payer", "Payée"),
            EtatsGestes = new Dictionary<string, string[]>
            {
                ["Enregistrer le paiement"] = ["EnCours"], ["Éditer le suivi"] = ["AFaire", "EnCours", "Validee"],
            },
            Groupes = ["BODACC A", "BODACC B", "BODACC C", "BODACC P", "Autres annonces"],
            Sections =
            [
                Marche("Critères", "Les factures à payer (par défaut), payées (par date de facture ou de paiement) ou les annonces non facturées, sur " +
                    "la période (les six derniers mois par défaut). Une ligne par facture (ou par jour d'envoi des non facturées) et type d'annonce.",
                    true, "Factures", "Du", "Au", "Date des payées"),
                Marche("Paiement", "Les factures à payer cochées prennent la date de paiement et le numéro de chèque : un paiement par facture, à " +
                    "son montant.", false, "Date de paiement", "N° de chèque", "Créer l'écriture comptable"),
                Marche("Suivi", "Le suivi des factures de la liste (Expresso_BODACC_Suivi.rpt), posé dans la file des éditions.", false),
            ],
            Lignes =
            [
                Ligne("Facture BODACC 260312 · BODACC A", "du 12/03/2026 · 14 annonces · 98,00 € · à payer", "BODACC A", "EnCours"),
                Ligne("Facture BODACC 260215 · BODACC B", "du 15/02/2026 · 6 annonces · 42,00 € · payée le 02/03/2026 (chèque 0045012)", "BODACC B", "Validee"),
                Ligne("Envois BODACC du 20/03/2026 · BODACC C", "3 annonces · 21,00 € · non facturées", "BODACC C", "AFaire"),
                Ligne("Facture BODACC 260313 · BODACC P", "du 13/03/2026 · 4 annonces · 28,00 € · à payer", "BODACC P", "EnCours"),
                Ligne("Facture BODACC 260301 · BODACC C", "du 01/03/2026 · 9 annonces · 63,00 € · payée le 15/03/2026 (chèque 0045090)", "BODACC C", "Validee"),
                Ligne("Envois BODACC du 21/03/2026 · BODACC A", "5 annonces · 35,00 € · non facturées", "BODACC A", "AFaire"),
            ],
        },

        // ---- Relevé BODACC (FrmReleveBodacc.frm cmdImprimer_Click :40-176, m_InsererLigneGreffe :179-636, m_RenvoieBodacc :637-662, les prix de
        // l'année MAJMontantGratuit :687-770).
        new DescripteurEcran
        {
            Code = "PROC_RELVEBOD", Titre = "Relevé BODACC", Sujet = "annonces BODACC",
            Forme = FormeEcran.Etat,
            Parametres =
            [
                Champ.Liste("Trimestre", "1er", "2ème", "3ème", "4ème"), Champ.Nombre("Année"), Champ.Montant("Prix BODACC A"), Champ.Montant("Prix BODACC B"),
                Champ.Montant("Prix BODACC C"), Champ.Montant("Prix BODACC A PC"), Champ.Montant("Taxe des rectificatifs"), Champ.Montant("Prix des gratuites"),
            ],
            Colonnes =
            [
                "Annonces", Champ.Nombre("A"), Champ.Nombre("Rectificatifs A"), Champ.Nombre("B"), Champ.Nombre("Rectificatifs B"), Champ.Nombre("C"),
                Champ.Nombre("Rectificatifs C"), Champ.Nombre("P"), Champ.Nombre("Rectificatifs P"), Champ.Nombre("Non reversées"),
            ],
            Gestes = ["Imprimer"],
            Recherche = "Rechercher…",
            Criteres = ["Trimestre", "Année", "Prix BODACC A", "Prix BODACC B", "Prix BODACC C", "Prix BODACC A PC", "Taxe des rectificatifs", "Prix des gratuites"],
            Valider = "Imprimer",
            ParametresCherchent = true,
            Rang = 5,
            Etats = EtatsEcran.Trois("Aucune annonce", "Annonces sans rectificatif", "Annonces et rectificatifs"),
            Groupes = ["Gratuites", "Payantes"],
            Sections =
            [
                Marche("Critères", "Le trimestre et l'année (le trimestre en cours par défaut) ; les prix de l'année sont proposés comme RIG v2 et se " +
                    "corrigent.", true, "Trimestre", "Année"),
                Marche("Prix", "Les prix unitaires des annonces A, B, C et A des procédures collectives, la taxe des rectificatifs et le prix des " +
                    "annonces gratuites. Le relevé (Expresso_ReleveBodacc2.rpt) est posé dans la file des éditions.", false,
                    "Prix BODACC A", "Prix BODACC B", "Prix BODACC C", "Prix BODACC A PC", "Taxe des rectificatifs", "Prix des gratuites"),
            ],
            Lignes =
            [
                Ligne("Annonces gratuites", "1er trimestre 2026", "Gratuites", "EnCours") with
                    { Valeurs = ["Gratuites", "12", "0", "3", "0", "1", "0", "4", "0", "0"] },
                Ligne("Annonces payantes", "1er trimestre 2026", "Payantes", "Validee") with
                    { Valeurs = ["Payantes", "240", "6", "118", "2", "75", "1", "33", "0", "2"] },
                Ligne("Annonces gratuites", "4ème trimestre 2025", "Gratuites", "EnCours") with
                    { Valeurs = ["Gratuites", "9", "0", "2", "0", "0", "0", "6", "0", "0"] },
                Ligne("Annonces payantes", "4ème trimestre 2025", "Payantes", "Validee") with
                    { Valeurs = ["Payantes", "221", "4", "131", "1", "70", "0", "29", "1", "1"] },
                Ligne("Annonces gratuites", "3ème trimestre 2025", "Gratuites", "AFaire") with
                    { Valeurs = ["Gratuites", "0", "0", "0", "0", "0", "0", "0", "0", "0"] },
                Ligne("Annonces payantes", "3ème trimestre 2025", "Payantes", "EnCours") with
                    { Valeurs = ["Payantes", "198", "0", "97", "0", "58", "0", "25", "0", "0"] },
            ],
        },

        // ---- Rapport FIBEN (frmEDI_FIBEN.frm cmdImprimer_Click :18-125, m_InsererLigneGreffe :127-569) : la transmission FIBEN d'un mois.
        new DescripteurEcran
        {
            Code = "PROC_EDIFIBEN", Titre = "Rapport FIBEN", Sujet = "transmissions FIBEN",
            Forme = FormeEcran.Etat,
            Parametres =
            [
                Champ.Date("Mois"), Champ.Montant("Maintenance"), Champ.Montant("Télécom"), Champ.Montant("Prix d'un avis RCS"), Champ.Montant("Prix d'un avis PC"),
            ],
            Colonnes =
            [
                "Greffe", Champ.Nombre("Avis RCS"), Champ.Nombre("Avis PC"), "Premier fichier RCS", "Dernier fichier RCS", "Premier fichier PC", "Dernier fichier PC",
            ],
            Gestes = ["Imprimer"],
            Recherche = "Rechercher…",
            Criteres = ["Mois", "Maintenance", "Télécom", "Prix d'un avis RCS", "Prix d'un avis PC"],
            Valider = "Imprimer",
            ParametresCherchent = true,
            Rang = 5,
            Etats = EtatsEcran.Trois("Rien de transmis", "Avis RCS seulement", "Avis RCS et PC"),
            Groupes = ["Transmission du mois"],
            Sections =
            [
                Marche("Mois", "Le mois précédent par défaut : les avis RCS envoyés à la Banque de France (hors régularisations) et les avis de " +
                    "procédure collective (créés moins annulés), avec le premier et le dernier fichier transmis.", true, "Mois"),
                Marche("Tarifs", "La maintenance, les télécommunications et le prix d'un avis RCS et d'un avis PC, portés sur le rapport " +
                    "(Expresso_EDI_FIBEN.rpt), posé dans la file des éditions.", false, "Maintenance", "Télécom", "Prix d'un avis RCS", "Prix d'un avis PC"),
            ],
            Lignes =
            [
                Ligne("Greffe du tribunal de commerce", "février 2026 · 412 avis RCS · 27 avis PC", "Transmission du mois", "Validee") with
                    { Valeurs = ["Greffe du tribunal de commerce", "412", "27", "1201", "1219", "88", "91"] },
                Ligne("Greffe du tribunal de commerce", "janvier 2026 · 398 avis RCS · 31 avis PC", "Transmission du mois", "Validee") with
                    { Valeurs = ["Greffe du tribunal de commerce", "398", "31", "1180", "1200", "84", "87"] },
                Ligne("Greffe du tribunal de commerce", "décembre 2025 · 355 avis RCS · 22 avis PC", "Transmission du mois", "Validee") with
                    { Valeurs = ["Greffe du tribunal de commerce", "355", "22", "1160", "1179", "81", "83"] },
                Ligne("Greffe du tribunal de commerce", "novembre 2025 · 371 avis RCS · aucun avis PC", "Transmission du mois", "EnCours") with
                    { Valeurs = ["Greffe du tribunal de commerce", "371", "0", "1140", "1159", "0", "0"] },
                Ligne("Greffe du tribunal de commerce", "octobre 2025 · 402 avis RCS · 19 avis PC", "Transmission du mois", "Validee") with
                    { Valeurs = ["Greffe du tribunal de commerce", "402", "19", "1119", "1139", "78", "80"] },
                Ligne("Greffe du tribunal de commerce", "août 2025 · rien de transmis", "Transmission du mois", "AFaire") with
                    { Valeurs = ["Greffe du tribunal de commerce", "0", "0", "0", "0", "0", "0"] },
            ],
        },

        // ---- Statistiques (frmStatistiques.frm cmdImprimer_Click :11-43 et ses six éditions).
        new DescripteurEcran
        {
            Code = "PROC_STATS", Titre = "Statistiques", Sujet = "statistiques",
            Forme = FormeEcran.Etat,
            Parametres = [Champ.Periode("Période"), Champ.Liste("Statistique", Statistiques), Champ.Case("Exclure les clients internes")],
            // Moyenne, plus gros et plus petit ne s'additionnent pas : pas de total au bas de la grille (ChampEcran.SansTotal).
            Colonnes = ["Ligne", Champ.Nombre("Nombre"), Champ.Montant("Montant"), Champ.Montant("Moyenne").NonTotalise(),
                        Champ.Montant("Plus gros").NonTotalise(), Champ.Montant("Plus petit").NonTotalise(), "Pourcentage", "Détail"],
            Gestes = ["Imprimer"],
            Recherche = "Rechercher…",
            Criteres = ["Période", "Statistique", "Exclure les clients internes"],
            Valider = "Imprimer",
            ParametresCherchent = true,
            Rang = 5,
            Etats = EtatsEcran.Trois("Aucun mouvement", "Mouvements", "Mouvements comparés"),
            Groupes = ["Encaissements", "Ventes"],
            Sections =
            [
                Marche("Critères", "La période (la fin après le début : « La date de fin doit être supérieure à la date de début ») et l'une des six " +
                    "statistiques ; les évolutions se donnent par jour sur moins de trois mois, par mois au-delà, avec l'année précédente ; les " +
                    "ventes par catégorie peuvent exclure les clients internes.", true, "Période", "Statistique", "Exclure les clients internes"),
                Marche("Édition", "La statistique de la période, posée dans la file des éditions (Expresso_Stat_*.rpt).", false),
            ],
            Lignes =
            [
                Ligne("CH", "Chèques · 120 encaissements · 18 400,00 €", "Encaissements", "EnCours") with
                    { Valeurs = ["CH", "120", "18400.00", "153.33", "2400.00", "12.00", "48,0 %", ""] },
                Ligne("ES", "Espèces · 80 encaissements · 2 100,00 €", "Encaissements", "EnCours") with
                    { Valeurs = ["ES", "80", "2100.00", "26.25", "120.00", "2.96", "32,0 %", ""] },
                Ligne("CB", "Cartes bancaires · 30 encaissements · 3 300,00 €", "Encaissements", "EnCours") with
                    { Valeurs = ["CB", "30", "3300.00", "110.00", "640.00", "8.50", "12,0 %", ""] },
                Ligne("VI", "Virements · 15 encaissements · 9 750,00 €", "Encaissements", "EnCours") with
                    { Valeurs = ["VI", "15", "9750.00", "650.00", "2400.00", "45.00", "6,0 %", ""] },
                Ligne("Compte", "Répartition des ventes · 410 articles · 21 900,00 €", "Ventes", "EnCours") with
                    { Valeurs = ["Compte", "410", "21900.00", "", "", "", "68,3 %", ""] },
                Ligne("Divers", "Répartition des ventes · 190 articles · 7 600,00 €", "Ventes", "EnCours") with
                    { Valeurs = ["Divers", "190", "7600.00", "", "", "", "31,7 %", ""] },
            ],
        },

        // ---- Statistiques internes (frmStatInternes.frm cmdImprimer_Click :199-214 et ses quatre volets).
        new DescripteurEcran
        {
            Code = "PROC_STATINTERNES", Titre = "Statistiques internes", Sujet = "statistiques internes",
            Forme = FormeEcran.Etat,
            Parametres = [Champ.Periode("Période"), Champ.Liste("Statistique", StatistiquesInternes), Champ.Liste("Niveau", "1", "2", "3", "4")],
            Colonnes = ["Rubrique", "Ligne", "Valeur", "Détail"],
            Gestes = ["Visualiser"],
            Recherche = "Rechercher une ligne…",
            Criteres = ["Période", "Statistique", "Niveau"],
            Valider = "Visualiser",
            ParametresCherchent = true,
            Rang = 5,
            Etats = EtatsEcran.Trois("Néant", "Compté", "Ventilé par tranches"),
            Groupes = StatistiquesInternes,
            Sections =
            [
                Marche("Critères", "La période (aujourd'hui par défaut ; « La date de début ne peut pas être supérieure à la date de fin »), l'une des " +
                    "quatre statistiques de RIG v2 et, pour les ouvertures par activité, le niveau NAF (1 à 4).", true, "Période", "Statistique", "Niveau"),
                Marche("Édition", "La statistique de la période, posée dans la file des éditions (Expresso_StatInternes.rpt, Expresso_StatInternesJCOP.rpt, " +
                    "Expresso_StatWeb.rpt ; les ouvertures par activité en deux états, par salariés puis par chiffre d'affaires).", false),
            ],
            Lignes =
            [
                Ligne("Affaires enrôlées", "Statistiques judiciaires · 412", "Statistiques internes", "EnCours") with
                    { Valeurs = ["Statistiques judiciaires", "Affaires enrôlées", "412", ""] },
                Ligne("Ouvertures de procédures RJ", "Procédures collectives · 38", "Statistiques internes", "EnCours") with
                    { Valeurs = ["Procédures collectives", "Ouvertures de procédures RJ", "38", ""] },
                Ligne("Mises au rôle", "Statistiques IP · 0", "Statistiques internes", "AFaire") with
                    { Valeurs = ["Statistiques IP", "Mises au rôle", "0", ""] },
                Ligne("40a - Assignation en redressement", "JC · 12", "Répartition des JC et OP", "EnCours") with
                    { Valeurs = ["JC", "40a - Assignation en redressement", "12", ""] },
                Ligne("Ouvertures RJ", "Ouvertures · 38", "Statistiques web", "Validee") with
                    { Valeurs = ["Ouvertures", "Ouvertures RJ", "38", "CA < 153 : 30 · CA 153-763 : 6 · CA 763-3049 : 2 · CA ≥ 3049 : 0"] },
                Ligne("47.11 - Commerce de détail", "Par nombre de salariés · 5", "Ouvertures par activité", "Validee") with
                    { Valeurs = ["Par nombre de salariés", "47.11 - Commerce de détail", "5", "tranche 1 : 3 · tranche 2 : 2 · tranche 3 : — · tranche 4 : — · tranche 5 : —"] },
            ],
        },

        // ---- Vérification de la base (frmSupervisionBase.frm cmdLancer_Click :154-187, m_RemplirCrystal :345-469 et ses dix contrôles,
        // m_Trou_Facturation :471-605, m_Point_Factures :606-1240).
        new DescripteurEcran
        {
            Code = "PROC_VERIFBASE", Titre = "Vérification de la base", Sujet = "contrôles de la base",
            Forme = FormeEcran.Etat,
            Parametres = [Champ.Periode("Période")],
            Colonnes = ["N°", "Nature", "Contrôle", "Succès", "Résultat", "Requête"],
            Gestes = ["Imprimer"],
            Recherche = "Rechercher un contrôle…",
            Criteres = ["Période"],
            Valider = "Imprimer",
            ParametresCherchent = true,
            Rang = 5,
            Etats = EtatsEcran.Trois("À vérifier", "Information", "Conforme"),
            Groupes = ["Factures", "Articles utilisés"],
            Sections =
            [
                Marche("Période", "La vérification du 1er janvier de l'année à aujourd'hui par défaut (« La plage de date sélectionnée n'est pas " +
                    "valide » si la fin précède le début) ; les factures des millésimes de l'année du début et de l'année de la fin.", true, "Période"),
                Marche("Édition", "Les dix contrôles de RIG v2 (numéros manquants, factures et avoirs, factures non comptabilisées et leurs journées, " +
                    "factures à zéro, sans articles, lignes non utilisées pour la TVA, lignes tarifées, palmarès des articles, quantités facturées), " +
                    "posés dans la file des éditions (Expresso_SupervisionBase.rpt).", false),
            ],
            Lignes =
            [
                Ligne("Recherche Numéros facture manquants", "FACTURE · 2 trouvés", "Factures", "AFaire") with
                    { Valeurs = ["1", "FACTURE", "Recherche Numéros facture manquants", "Info", "Année : 26\nManque Facture(s) : \n412; 418 - Soit 2 Facture(s)\n - Soit au total : 2 facture(s)", "Traitement VB dans frmSupervisionBase.m_Trou_Facturation"] },
                Ligne("Nombre de factures et d'avoirs", "FACTURE · information", "Factures", "EnCours") with
                    { Valeurs = ["2", "FACTURE", "Nombre de factures et d'avoirs", "Info", "Année : 26 - Au total 420 facture(s) \ndont 6 facture(s) d'avoir et 414 facture(s) de doit.", "Traitement VB dans frmSupervisionBase.m_Point_Factures"] },
                Ligne("Nombre de facture(s) non comptabilisée(s)", "FACTURE · 0 trouvé", "Factures", "Validee") with
                    { Valeurs = ["3", "FACTURE", "Nombre de facture(s) non comptabilisée(s)", "Info", "Année : 26 - 0 factures.\nSoit au total : 0 facture(s)", ""] },
                Ligne("Liste des factures à zéro", "FACTURE · 1 trouvé", "Factures", "AFaire") with
                    { Valeurs = ["5", "FACTURE", "Liste des factures à zéro", "Info", "Année : 26 - 1 facture(s)\nSoit facture(s) : 425 du 12/03/2026", ""] },
                Ligne("Lignes articles non utilisées pour la Tva", "ARTICLE_UTILISE · 0 trouvé", "Articles utilisés", "Validee") with
                    { Valeurs = ["7", "ARTICLE_UTILISE", "Lignes articles non utilisées pour la Tva", "Info", "- Année : 26 - 0  lignes de Facture(s) non utilisée(s).\nSoit les journées", ""] },
                Ligne("Palmarés des 10 meilleurs Articles", "ARTICLE_UTILISE · information", "Articles utilisés", "EnCours") with
                    { Valeurs = ["9", "ARTICLE_UTILISE", "Palmarés des 10 meilleurs Articles", "Info", "- Année : 26 -  Soit les Articles : \nKBIS -- 310\nDCA -- 120", ""] },
            ],
        },

        // ---- Régénération d'une ligne d'édition (frmGenererLigneEdition.frm cmdOK_Click :12-27, Generer_Ligne_Edition :28-90,
        // insertion_lgedition :91-122, insertion_infodest :123-212).
        new DescripteurEcran
        {
            Code = "PROC_REGENLIGNE", Titre = "Régénération d'une ligne d'édition", Sujet = "factures",
            Forme = FormeEcran.Saisie,
            Recherche = "Rechercher un numéro de demande…",
            Criteres = ["N° de demande"],
            Valider = "Générer",
            Rang = 5,
            Etats = EtatsEcran.Trois("Sans ligne d'édition", "En cours", "Ligne d'édition présente"),
            Groupes = ["Factures"],
            Marches =
            [
                Marche("Demande", "Le numéro d'une demande facturée dont la facture n'a pas de ligne d'édition FACT_3_IMP : le destinataire (le " +
                    "client de la facture, son adresse par défaut) et la ligne d'édition sont créés, en « Proximité ».", true, Champ.Requis("N° de demande")),
            ],
            Lignes =
            [
                Ligne("Demande 2026D0001234", "facture 26-000412 · Alpha Services · sans ligne d'édition", "Factures", "AFaire"),
                Ligne("Demande 2026D0001240", "facture 26-000418 · Bêta Conseil · sans ligne d'édition", "Factures", "AFaire"),
                Ligne("Demande 2026D0001251", "facture 26-000425 · Gamma SAS · sans ligne d'édition", "Factures", "AFaire"),
                Ligne("Demande 2026D0001263", "facture 26-000431 · Delta SARL · ligne d'édition présente", "Factures", "Validee", 0),
                Ligne("Demande 2026D0001270", "facture 26-000436 · Epsilon · sans ligne d'édition", "Factures", "AFaire"),
                Ligne("Demande 2026D0001282", "facture 26-000440 · Zêta · ligne d'édition présente", "Factures", "Validee", 0),
            ],
        },
    ];

    private static MarcheEcran Marche(string titre, string consigne, bool obligatoire, params ChampEcran[] champs) =>
        new(titre, consigne, obligatoire, champs);

    private static LigneEcran Ligne(string nom, string precisions, string groupe, string etat, params int[] faites) =>
        new(nom, precisions, groupe, etat, faites);
}
