using System.Globalization;
using System.Xml;
using Microsoft.Data.SqlClient;
using RigV3.Serveur.Socle.EcransGeneres;

namespace RigV3.Serveur.Socle.Editions;

/// <summary>
/// LES DONNEES D'UNE EDITION « RIG .html », extraites par la V3 de SA base (lot 1 du plan-e9308773) : le XML « DOCUMENT / ETAPE / OPERATION / ULT »
/// que RIG v2 pose en GED avant la fusion ([FLX] de <see cref="MoteurModelesHtml"/>). RIG v2 le fait par processus : un greffon C# de
/// PROC_ProcessusEditionLot2 (EFORMA_LOT2, CDAS_LOT2…) ou le moteur C++ qui rejoue le processus en mode edition (EDIT_EPI, EDIT_DEPOT…) et
/// n'ecrit que les etapes, operations et ULT du schema XML du processus (MODELE_ETAPE_XML / MODELE_OPERATION_XML / MODELE_ULT_XML).
/// La V3 refait, processus par processus, les etapes, operations et ULT que ses modeles repris lisent ; un modele dont la V3 ne sait pas extraire
/// les donnees n'est pas fabrique (<see cref="SaitExtraire"/>) et reste a RIG v2.
/// </summary>
public static class FluxModelesHtml
{
    /// <summary>Un extracteur : le XML de l'edition, tel que RIG v2 l'ecrit a <paramref name="maintenant"/> (la date du jour des ULT DATECLAIR).</summary>
    private delegate Task<XmlDocument?> Extracteur(SqlConnection cn, MoteurModelesHtml.Edition e, DateTime maintenant, CancellationToken ct);

    /// <summary>Les processus repris, et pour chacun les modeles dont la V3 produit toutes les ULT lues (le banc tests/EditionsCheck le prouve
    /// champ par champ contre le XML de RIG v2).</summary>
    private static readonly Dictionary<string, (Extracteur Extraire, string[] Modeles)> Repris = new(StringComparer.OrdinalIgnoreCase)
    {
        ["EFORMA_LOT2"] = ((cn, e, _, ct) => FluxEditionsRcs.LettreEnvoiAsync(cn, e, ct), ["LOT2_ENVOI_FORMA_RCS"]),
        ["CDAS_LOT2"] = ((cn, e, _, ct) => FluxEditionsRcs.CertificatDepotAsync(cn, e, ct), ["LOT2_CDAS_CERTIF_DEP", "LOT2_CDCA_CERTIF_DEP"]),
        // Les surveillances du registre et l'attestation provisoire (FluxSurveillancesRcs.cs, conv-3072).
        ["SURV_DCA"] = (FluxEditionsRcs.RelanceComptesAsync, ["G38DCARELANCE1"]),
        ["SURVEILLANCES"] = ((cn, e, _, ct) => FluxEditionsRcs.SurveillanceAsync(cn, e, ct), ["SURV_REGUL_123100"]),
        ["ATTES_PROV_LOT_2"] = ((cn, e, _, ct) => FluxEditionsRcs.AttestationProvisoireAsync(cn, e, ct), ["LOT2_ATTES_PROV"]),
        // Les reclamations, les refus et les divergences du registre (FluxReclamations.cs, lot 6 du plan-9ec7f16d).
        ["ARECLAREJ_LOT2"] = ((cn, e, _, ct) => FluxEditionsRcs.ReclamationAsync(cn, e, ct), ["LOT2_RECLAM_RCS"]),
        ["ARECLARET_LOT2"] = ((cn, e, _, ct) => FluxEditionsRcs.RetourAsync(cn, e, ct), ["LOT2_ARECLARET_23", "LOT2_ARECLARET_24", "REFUS_DCA_DEMAT_DIR", "REFUS_DCA_DEMAT_STD"]),
        ["DIVERGENCE_LOT2"] = ((cn, e, _, ct) => FluxEditionsRcs.DivergenceAsync(cn, e, ct), ["LOT2_DIVERGENCE_IMP", "LOT2_DIVERG_IMP_DET", "REGUL_BE_47_1"]),
        ["SURV_DBE"] = (FluxEditionsRcs.RelanceBeneficiairesAsync, ["LOT2_REL_RDBE", "SURV_REL_DIVBE_47"]),
        ["EDIT_DEPOT"] = (FluxActesJudiciaires.DepotAsync,
        [
            "3801_DEPOT_INS", "3801_DEPOT_MESURE", "3801_DEPOT_PC",
        ]),
        ["EDIT_LRAR"] = (FluxLrar.FluxAsync, ["3801_JLRAR"]),
        // Les statistiques des nantissements (FluxEtatEndettement.cs, lot 8 du plan-502d009e).
        [EtatsEndettement.ProcessusStatistiques] = ((cn, e, _, ct) => EtatsEndettement.DocumentStatistiquesAsync(cn, e, ct), [EtatsEndettement.ModeleStatistiques]),
        // Lot 10 : les processus judiciaires (FluxEtapesJudiciaires.cs) ; un modele n'y entre que si le banc tests/EditionsCheck
        // (ModelesHtmlProcessus.cs) a trouve, sur sa demande d'edition de reference, le XML de la V3 egal a celui de RIG v2 et le document mot a mot.
        ["EDIT_EPI"] = (FluxEpi.FluxAsync,
        [
            "0603_AVIS_CR_ENQUETE", "0603_AVIS_DEB_ENQUET", "0603_AVIS_RS_ENQUETE", "0603_DELIV_JGT", "3801DCAASTR1500 exec", "3801DCAASTR3000 exec",
            "3801_01CLOTLJ", "3801_01CONSULCREANRJ", "3801_01DEBOURS", "3801_01ENQ13", "3801_01ETATDEB", "3801_01FRAIS", "3801_01FRAISCESSREP",
            "3801_01FRAISGREFFE", "3801_01FRAISRP", "3801_01LIJIRC2", "3801_ACC_DEB_CLOT", "3801_AVIS_CLOT_CTRL", "3801_AVIS_CLOT_PROC", "3801_AVIS_MDJ",
            "3801_AVIS_MDJ_CLOT", "3801_BILANS_INJ_DEPH", "3801_BILANS_LIQASTR", "3801_CCREAN_CONV_MDJ", "3801_CODE_BARRE", "3801_CODE_BARRE_PR",
            "3801_COM_PROC_ENQUET", "3801_CONSULT_ARRET", "3801_CONVOC_ADM", "3801_CONVOC_ARA", "3801_CONVOC_COCONTR", "3801_CONVOC_CONCIJUG",
            "3801_CONVOC_CONCIJUS", "3801_CONVOC_CX", "3801_CONVOC_CX_LRAR", "3801_CONVOC_DCP", "3801_CONVOC_DCP_I", "3801_CONVOC_DCP_LJ", "3801_CONVOC_DCP_RJ",
            "3801_CONVOC_DEB_CLOT", "3801_CONVOC_JC", "3801_CONVOC_JCLRAR", "3801_CONVOC_JC_LRAR", "3801_CONVOC_MODIF", "3801_CONVOC_PC", "3801_CONVOC_PC_48F",
            "3801_CONVOC_PC_LJ", "3801_CONVOC_PC_MDJ", "3801_CONVOC_PC_RESOL", "3801_CONVOC_RAD", "3801_CONVOC_REOUV", "3801_CONVOC_RESOL", "3801_CONVOC_SANCTION",
            "3801_CONVOC_SAUV", "3801_CONV_DEB_OP", "3801_CONV_HUIS_CLOT", "3801_CONV_HUIS_CONV", "3801_CONV_HUIS_PROC", "3801_CONV_HUIS_RESOL",
            "3801_CONV_HUIS_RP", "3801_CONV_INJ_DEFEND", "3801_CONV_INJ_DEMAND", "3801_DCAASTR500 exec", "3801_DCAASTR750 exec", "3801_DEMANDAVIECRIPC",
            "3801_DEMANDAVISDR", "3801_DEMANDAVISECRIT", "3801_DEMANDAVISMJ", "3801_DEM_PROVISION", "3801_DEPDOSPLAID", "3801_DEPDOSPLAID2", "3801_FICHEINFOPC",
            "3801_INJ_DEP_DOS_DEF", "3801_INVIT_MDJ_SIGNI", "3801_JC_COM_INCOMP", "3801_JC_CONV_GAL", "3801_JC_NOTIF_INCOMP", "3801_JGT_REMPLADM",
            "3801_LETTRE_DIR_CS", "3801_LETTRE_HUIS_AC", "3801_LETTRE_HUIS_SAN", "3801_NOTIF_4CMAND", "3801_NOTIF_CLOTRJSV", "3801_NOTIF_DISP_PASF",
            "3801_NOTIF_EMOLUMENT", "3801_NOTIF_JREM", "3801_NOTORDTRES", "3801_NOTORDTRESPR", "3801_NOT_CO_CONTRACT", "3801_NOT_DEB_CLOT_LJ",
            "3801_NOT_DEB_OUV_LJ", "3801_NOT_DEB_OUV_RJ", "3801_NOT_DEB_REJ_CS", "3801_NOT_RepSal_ jgt", "3801_OP_NOTIF_INJ", "3801_OP_REMPLADM",
            "3801_OP_REMPLCEP", "3801_OP_REMPLJC", "3801_OP_REMPLJCOUTUR", "3801_OP_REMPLJCS", "3801_OP_REMPLMAMMAR", "3801_OP_SURSIS", "3801_ORD_NTAXLIQ",
            "3801_PLACET_A3_IDBE", "3801_PLACET_A3_IDCA", "3801_PPROC_CLOTRJSV", "3801_PROCUREUR", "3801_PTPG_CLOTRJSV", "3801_PVAUDINT", "3801_PVAUDPC",
            "3801_PVAUDPROC", "3801_RC_NOTIF", "3801_REOUVDEB", "3802_CERTIF_OPPO", "3802_IP_CERT_OPP", "5601_JC_NOTIFCC_DEM", "5601_JC_NOTIFCC_SSR",
            "G38DBEINJFNOTIF", "G38DBEINJNOTIFPROC", "G38DBEINJREQUETE", "G38DBELETASTRPREF", "G38DBELETTREHUISS", "G38DBELIQASNOTIFPROC", "G38DBENOTIFASTREINT",
            "G38DBEPVNONDEP", "G38DBERENVOI", "G38DBESIGNIFASTREINT", "G38DCAINJNOTIF", "G38DCALETASTREINT", "G38DCALETASTREINTC", "G38DCALETASTRPREF",
            "G38DCALETTREHUISS", "G38DCAPVNONDEP", "G38DCARENVHUISNOTIF", "G38DCARENVOI", "G38DCARENVOILR", "LOT2_CCREAN_CONV_CRE", "LOT2_CCREAN_CONV_DEB",
            "LOT2_CCREA_PLACET_A3", "LOT2_CCREA_PLACET_A4", "LOT2_IP_2ND_EXECUT", "LOT2_IP_CERT_LTR_NOP", "LOT2_IP_CERT_NON_OPP", "LOT2_IP_CONV_DE_OPPO",
            "LOT2_IP_CONV_F_OPPO", "LOT2_IP_COUR_DESIS", "LOT2_IP_ENVOI_EXECUT", "LOT2_IP_LTR_CADSSOPD", "LOT2_IP_LTR_CADSSOPF", "LOT2_IP_NOTIF_ACCEP",
            "LOT2_IP_NOTIF_REJET", "LOT2_IP_OPPO", "LOT2_IP_OPPO_JEXT", "LOT2_IP_OPPO_POD", "LOT2_IP_OPPO_PODJEXT", "LOT2_IP_OPPO_RENV_EX", "LOT2_IP_PV_OPPO",
            "LOT2_IP_RETOUR_SIGNI", "LOT2_JCRPGELSOM", "LOT2_JC_AVIS_PROC", "LOT2_JC_COMATP_LSE", "LOT2_JC_COMCC_DR", "LOT2_JC_COMCC_PR", "LOT2_JC_COMGAL_L85",
            "LOT2_JC_COMGAL_LSE", "LOT2_JC_COMPART_LSE", "LOT2_JC_COM_CADUCITE", "LOT2_JC_COM_SAS", "LOT2_JC_CONVCREA_CC", "LOT2_JC_CONVDEBMJ_CC",
            "LOT2_JC_LETTRE_JCRPG", "LOT2_JC_LETTRE_ORDO", "LOT2_JC_NOTIFATP_LSE", "LOT2_JC_NOTIFCC_DR", "LOT2_JC_NOTIFCC_PR", "LOT2_JC_NOTIFGAL_L85",
            "LOT2_JC_NOTIFGAL_LSE", "LOT2_JC_NOTIFPAR_LSE", "LOT2_JC_NOTIF_CADUCI", "LOT2_JC_NOTIF_RAD", "LOT2_JC_NOTIF_SAS", "LOT2_OPN_TRES", "LOT2_OP_IP_NOTIF",
            "LOT2_OP_IP_NOTIF_REQ", "LOT2_OP_NOTIF", "LOT2_OP_NOTIF_INT", "LOT2_OP_SUIV_FORM", "LOT2_OP_TAXE_NOTIF", "SURV_INJ_COUR_CIT", "SURV_INJ_PV_NON",
            "XXXX_BILANS_LETTRORD", "XXXX_G38DCA",
        ]),
        ["EDIT_INS"] = (FluxIns.FluxAsync,
        [
            "3801_00ADM", "3801_00RAPCLOTRJ", "3801_01ART180", "3801_01INFIRMLJ", "3801_01LJS", "3801_01PVAUDASS", "3801_01SAISINEREQ", "3801_AVISJCSANCTION",
            "3801_CBCONVOCATION", "3801_CERTIF_NONAPPEL", "3801_FICHE_INSTANCE", "3801_IPE_REJET", "3801_IPNE_REJETEE", "3801_IP_DOSSIER", "3801_IP_NOTIF_ACCTT",
            "3801_IP_NOTIF_DESIST", "3801_IP_NOTIF_PC_OUV", "3801_IP_NOTIF_REJTT", "3801_IP_OIP_CLI_CPT", "3801_IP_OIP_CLI_DIV", "3801_IP_ORDO_CADU",
            "3801_IP_ORDO_EXECU", "3801_IP_ORDO_REJTT", "3801_NOTIF_HOM_LRAR", "3801_NOTIF_JC1", "3801_NOTIF_JC1 avoca", "3801_NOTIF_JC10", "3801_NOTIF_JC1_LRAR",
            "3801_NOTIF_JC3", "3801_NOTIF_JC3_LRAR", "3801_NOTIF_JC5", "3801_NOTIF_JC7", "3801_NOTIF_JC7_LRAR", "3801_NOTIF_JC8", "3801_NOTIF_JC8_LRAR",
            "3801_NOTIF_JC9", "3801_NOTIF_JC9_LRAR", "3801_NOT_ETCRE", "3801_NOT_ETCRE_INC", "3801_NOT_PARTIE_COMP", "3801_NOT_PARTIE_INCO", "3801_OP_ORDO",
            "3801_OP_REMPLMAND", "3801_ORDCEC", "3801_ORDCONVOCJC", "3801_ORDFRAISADM", "3801_ORDFRAISCONT", "3801_ORDFRAISFOR", "3801_ORDFRAISREV",
            "3801_ORDO_JC1_EXP622", "3801_ORD_NTAXLIQ", "3801_PDEPPC", "3801_PLACET", "3801_PVARA", "3801_PVAUD_GEN", "3801_PVAUD_JC", "3801_PVCONCI",
            "3801_RELFRAIS", "9721_PV_AUDITION_REF", "AVISPROCEMO", "G38DBEexeORDASTR1000", "G38DBEexeORDASTR3000", "LOT2_CERTIF_NINSC", "LOT2_CORDJRCS_RECL", "LOT2_CORDJRCS_REFU", "LOT2_COURRIER_LIBRE",
            "LOT2_DMDE_PROVISION", "LOT2_IP_PLACET_A4", "LOT2_IP_RECL", "LOT2_IP_REFU", "LOT2_OP_RECL", "LOT2_OP_REFU",
        ]),
        ["EDIT_EP"] = (FluxEp.FluxAsync,
        [
            "3801_01AVISJC_FINRP", "3801_01FRAISLJ", "3801_01RJLJTCEXT", "3801_CODE_BARRE_PC", "3801_ETIQUETTE_PC", "3801_LETTRE_COL_LQJ", "3801_NOT_DEB_FRAISG",
            "3801_NOT_DEB_FRAISG2", "3801_PPROC_CESS", "3801_PPROC_CLOT", "3801_PPROC_CT", "3801_PPROC_EXT", "3801_PPROC_IGFP", "3801_PPROC_INFLJ", "3801_PPROC_LJ",
            "3801_PPROC_PPO", "3801_PPROC_PPOCR", "3801_PPROC_RJ", "3801_PPROC_RP", "3801_PPROC_SUSLJ", "3801_PRCS_CLOT", "3801_PRCS_CS", "3801_PRCS_CT",
            "3801_PRCS_DCP", "3801_PRCS_EXT", "3801_PRCS_IGFP", "3801_PRCS_INFLJ", "3801_PRCS_LJ", "3801_PRCS_LJIEXT", "3801_PRCS_LJP", "3801_PRCS_MSUP",
            "3801_PRCS_OUV", "3801_PRCS_PMCEP", "3801_PRCS_PPO", "3801_PRCS_PPOCR", "3801_PRCS_RAD", "3801_PRCS_REM", "3801_PRCS_REPCP", "3801_PRCS_RJEXT",
            "3801_PRCS_SUSLJ", "3801_PRM_CLOT", "3801_PRM_CS", "3801_PRM_CT", "3801_PRM_EXT", "3801_PRM_IGFP", "3801_PRM_INFLJ", "3801_PRM_LJ", "3801_PRM_OLJLS",
            "3801_PRM_OUV", "3801_PRM_PPO", "3801_PRM_PPOCR", "3801_PRM_REM", "3801_PRM_REPCP", "3801_PRM_SUSLJ", "3801_PTPG_CLOT", "3801_PTPG_CS", "3801_PTPG_CT",
            "3801_PTPG_EXT", "3801_PTPG_IGFP", "3801_PTPG_INFLJ", "3801_PTPG_LJ", "3801_PTPG_OUV", "3801_PTPG_PPO", "3801_PTPG_PPOCR", "3801_PTPG_REM",
            "3801_PTPG_SUSLJ", "3801_SIGNI_IGFP_MAND", "LOT2_INCIT_REQ_CLOT",
        ]),
        ["EDIT_EPRI"] = (FluxEpri.FluxAsync,
        [
            "3102_NOT_DEB_FINMA", "3102_NOT_DEB_FINMEAC", "3801PRCON_ARRETREMD", "3801_CONVOC_ENT_PR", "3801_CONVOC_ENT_PRJU", "3801_CONVOC_PR",
            "3801_FICHE_CON/MAH", "3801_MEATAXPROCCONDI", "3801_NOTE_INFORMATIO", "3801_NOTICONCILTAX", "3801_NOTIF_DESIST", "3801_NOTIF_PR", "3801_NOT_DEB_ACC",
            "3801_NOT_DEB_NOMEACC", "3801_NOT_DEB_TAX", "3801_NOT_MAND_FINMIS", "3801_NOT_MEACC", "3801_NOT_PRO_NOMEACC", "3801_OP_REMPLPREVMAN",
            "3801_PRAVIS_COFF", "3801_PRCON_ARRETREMC", "3801_PRCON_ARRETREMP", "3801_PRCON_AVD", "3801_PRCON_CONVOC", "3801_PRCON_CONV_DIR", "3801_PRCON_FINECHEC",
            "3801_PRCON_FINMIS", "3801_PRCON_MAND", "3801_PRCON_OUV", "3801_PRCON_OUV_AVD", "3801_PRCON_OUV_CAC", "3801_PRCON_OUV_CON", "3801_PRCON_OUV_PROC",
            "3801_PRCON_PROC", "3801_PRCON_PRORO_AVD", "3801_PRCON_PRORO_CON", "3801_PRCON_PRORO_DEB", "3801_PRHOMOL", "3801_PRHOMOL_CAC", "3801_PRMA_ARRETREMMA",
            "3801_PRMA_ARRETREM_D", "3801_PRMA_CONVOC_DIR", "3801_PRMA_FINMIS_AVD", "3801_PRMA_FINMIS_DEB", "3801_PRMA_FINMIS_MA", "3801_PRMA_OUV_AVD",
            "3801_PRMA_OUV_CAC", "3801_PRMA_OUV_DEB", "3801_PRMA_OUV_MAH", "3801_PRMA_PRORO_AVD", "3801_PRMA_PRORO_DEB", "3801_PRMA_PRORO_MA", "3801_PRMOD_REMC",
            "3801_PRMOD_REMD", "3801_PRMOD_REMP", "3801_PROU_N_PVCAR", "3801_PRREJ_CON", "3801_PRREQ_PROC", "3801_PV_CARENCE", "3801_PV_ENTRET",
            "G38DBERETROLEPROC", "G38DCANOTIFRETDIV", "G38DCANOTIFRETROLE", "G38DCARETROLE", "G38DCARETROLEPROC", "SURV_INJ_RROLE", "SURV_INJ_RROLE_PROC",
            "SURV_OPN_RETDBE", "SURV_OPN_RETNPAI",
        ]),
        // Lot 5 du plan-9ec7f16d : les inscriptions et l'etat d'endettement (banc tests/EditionsCheck/Inscriptions.cs).
        ["ALL_INSCRIPTIONS_LOT2"] = (FluxInscriptions.InscriptionAsync,
        [
            "LETTRE_ENVOI_CINS", "LETTRE_ENVOI_ENDETTE", "LOT2_ATTENTE_INS", "LOT2_CDEPACT_1_IMP", "LOT2_CERTI_TRANSF_WA", "LOT2_CINPI_2_IMP", "LOT2_CMMA_1_IMP",
            "LOT2_CRADINS_1_IMP", "LOT2_RECAP_INS_1_IMP", "LOT2_RECEPISSE_INS", "LOT2_RECLAM_INS", "LOT2_REFUS_INS", "LOT2_BORDACTE_1_IMP",
        ]),
        ["ETAT_ENDETTEMENT"] = (FluxInscriptions.EtatEndettementAsync, ["LOT2_ETAT_END_RSM", "LOT2_ETAT_END_DEBEND_HM", "LOT2_ETAT_END_BATEAU_HM"]),
        ["EDIT_INSCR"] = (FluxInscriptions.EnMasseAsync, ["IM_BORD_INS_ACC", "IM_BORD_INS_ATT", "IM_BORD_INS_REJ"]),
        // Les processus qui partent d'un acte (FluxActesJudiciaires.cs, conv-3072) : meme regle d'entree.
        ["EDIT_DJ"] = (FluxActesJudiciaires.DecisionAsync,
        [
            "3801_CODE_BARRE_DJ", "3801_INJ-DEP_DOS_DEF", "3801_IP_ACCTT", "3801_IP_REJET", "3801_IP_REJET_PC", "3801_OP_ABD", "3801_OP_CLOTRJ", "3801_OP_CLOTSV",
            "3801_OP_FMAH_ADJ", "3801_OP_IP_CAD", "3801_OP_IP_NAV", "3801_OP_MAH", "3801_OP_PRORO_ADJP", "3801_OP_PRORO_MAH", "3801_OP_RJAGHDRL",
            "3801_OP_RJAGHDSA", "3801_ORDO_JC1", "3801_ORDO_JC1L622-17", "3801_ORDO_JC1_DR", "3801_ORD_PRORODUREE", "G38DBEINJONCTION", "G38DBEORDASTR1000",
            "G38DBEORDRET", "G38DBEORDRETDEP", "G38DBEORDRETNPAI", "G38DCAINJFORD", "G38DCAORDASTR1000", "G38DCAORDASTR1500", "G38DCAORDASTR3000",
            "G38DCAORDASTR500", "G38DCAORDASTR750", "G38DCAORDRET", "G38DCAORDRETDEP", "G38DCAORDRETNPAI", "LOT2_IP_ACCTT", "LOT2_IP_REJET", "LOT2_IP_REJET_PC",
            "LOT2_JC_TRESPC", "LOT2_OJRCS", "LOT2_OJRCS_NPAI", "LOT2_OP_ABD", "LOT2_OP_ADP", "LOT2_OP_AREFHH", "LOT2_OP_CHJCS_MASSE", "LOT2_OP_CHJCT_MASSE",
            "LOT2_OP_COM_APP", "LOT2_OP_COM_FUS", "LOT2_OP_COM_PART", "LOT2_OP_COM_SCISS", "LOT2_OP_COM_TRANS", "LOT2_OP_ER_MAT", "LOT2_OP_HUIS",
            "LOT2_OP_INSHYPOPROV", "LOT2_OP_INSNANTPROV", "LOT2_OP_LIQA", "LOT2_OP_NAN_PS", "LOT2_OP_PDD", "LOT2_OP_REJET", "LOT2_OP_REJRET_FONRL",
            "LOT2_OP_REJ_AG", "LOT2_OP_REP_AG", "LOT2_OP_RET_FON", "LOT2_OP_SAIS_CONS", "LOT2_OP_TAXE", "LOT2_OP_TRESPC", "LOT2_OP_VGE", "SURV_INJDCA_ORDO",
            "SURV_INJ_RETROLE", "SURV_INJ_RETROLE_NPA", "SURV_OP_INJDBE",
        ]),
        ["EDIT_DJPR"] = (FluxActesJudiciaires.DecisionDePreventionAsync,
        [
            "3801_OPPR_TAXEMANDEA", "3801_OPR_RECTIF", "3801_ORD_ACC_MEA", "3801_PRORD_convdeb", "3801_PR_CO", "3801_PR_DESIST", "3801_PR_FINMIS_MAH",
            "3801_PR_FINMIS_MEA", "3801_PR_HONO_CONC", "3801_PR_HONO_MAH", "3801_PR_MA", "3801_PR_MREMU", "3801_PR_MREMUMA", "3801_PR_ORD_ACC", "3801_PR_PROMA",
            "3801_PR_PRORO_CON", "3801_PR_PRORO_MAH", "3801_PR_REJCON", "3801_PR_SURSIS", "3801_PR_VIERGE",
        ]),
        ["EDIT_PC"] = (FluxActesJudiciaires.ProcedureCollectiveAsync,
        [
            "3801_01BF", "3801_01CLOTCEXT", "3801_01INFOJCMAIL", "3801_01LETTRE_COL", "3801_01LJTCEXT", "3801_01PLANTCEXT", "3801_01POBSTCEXT", "3801_01RJRC2",
            "3801_01RJTCEXT", "3801_01SAISINEOFF", "3801_CERTNRLCJ", "3801_CERT_FAILLITE", "3801_DEM_PROVISIONPC", "3801_DEM_PROV_OUVPC", "3801_FICHE_PC",
            "3801_FICHE_PRESIDENT", "3801_LETTRE_HUIS_CS", "3801_LETTRE_HUIS_DIR", "3801_LETTRE_HUIS_STE", "3801_RADMCS", "3801_RCADMCS", "3801_RJCA", "3801_RJCB",
            "3801_SOLDE_CREDITEUR", "5601_CERT_FAILLI", "LOT2_CERT_FAILLITE",
        ]),
        ["EDIT_PUB"] = (FluxActesJudiciaires.PubliciteAsync,
        [
            "3801_PJAL_ADM", "3801_PJAL_CLOT", "3801_PJAL_COL", "3801_PJAL_CONCIL", "3801_PJAL_CS", "3801_PJAL_CT", "3801_PJAL_EXT", "3801_PJAL_IGFP",
            "3801_PJAL_INFLJ", "3801_PJAL_LJ", "3801_PJAL_LJIEXT", "3801_PJAL_PPOCR", "3801_PJAL_REM", "3801_PJAL_REPARTIT", "3801_PJAL_REPARTIT C",
            "3801_PJAL_REPCP", "3801_PJAL_SUSLJ", "LOT2_PJAL_GEN",
        ]),
        ["EDIT_BODAC"] = (FluxActesJudiciaires.BodaccAsync,
        [
            "3801_01FRAISETAT", "3801_BODACC_ADM", "3801_BODACC_CLOT", "3801_BODACC_COL", "3801_BODACC_CREA", "3801_BODACC_CREA2", "3801_BODACC_CREA_40",
            "3801_BODACC_CS", "3801_BODACC_EXT", "3801_BODACC_GEN", "3801_BODACC_IGFP", "3801_BODACC_INFLJ", "3801_BODACC_LJ", "3801_BODACC_OUV",
            "3801_BODACC_PLAN", "3801_BODACC_PPOCR", "3801_BODACC_REM", "3801_BODACC_REPARTIT", "3801_BODACC_REPCP", "3801_BODACC_RETRACLJ", "3801_BODACC_SUSLJ",
        ]),
        ["EDIT_CAL"] = (FluxActesJudiciaires.CalendrierAsync,
        [
            "3801_CAL SANS JF", "3801_CALENDRIER",
        ]),
        ["EDIT_RECU"] = (FluxActesJudiciaires.RecuAsync,
        [
            "LOT2_RECU", "LOT2_RECU_SITE_WEB",
        ]),
        // Les processus les moins demandes (FluxActesRares.cs, lot 13 du plan-9ec7f16d) : meme regle d'entree, sur des editions tirees au sort (tests/EditionsCheck/TirageModeles.cs).
        ["EDIT_MESUR"] = (FluxActesRares.ExpertiseAsync,
        [
            "3801_CODE_BARRE_MES", "3801_EX_AVIS_CC", "3801_EX_AVIS_CI", "3801_EX_AVIS_MISSION", "3801_EX_COURRIER", "3801_EX_DCC", "3801_EX_DCI",
            "3801_EX_NOTIF_CADU", "3801_EX_NOTIF_MISSIO", "3801_EX_NOTIF_PRORO", "3801_EX_NOTIF_TAXE_E", "3801_EX_NOTIF_TAXE_P", "3801_EX_NOTIF_VA_EXP",
            "3801_EX_ORDO_CADU", "3801_EX_ORDO_CC", "3801_EX_ORDO_EXT_MIS", "3801_EX_ORDO_JUGE", "3801_EX_ORDO_REMP", "3801_EX_ORDO_TAXE", "3801_EX_ORDO_VA",
            "3801_EX_REQUISI_TAXE", "3801_EX_RLC_CI", "3801_EX_RLC_DPT_RAPP", "3801_EX_SAISINE", "3801_EX_SAISINE_REMP",
        ]),
        ["EDIT_DPTPR"] = (FluxActesRares.DepotDePreventionAsync,
        [
            "3801_DEPOT_INSPR", "3801_DEPOT_PRV",
        ]),
        ["EDIT_LDEC"] = (FluxActesRares.DecisionFrappeeDAppelAsync,
        [
            "3801_LDEC_LETTRE",
        ]),
        ["EDIT_PRV"] = (FluxActesRares.FicheDePreventionAsync,
        [
            "3801_ENQ_PREV", "3801_FICHE_PRV",
        ]),
        ["EDIT_CDIV"] = (FluxActesRares.CertificatDiversAsync,
        [
            "LOT2_CERT_OPP", "LOT2_LETTRE_OPP",
        ]),
        ["EDIT_EPR"] = (FluxActesRares.EvenementDePreventionAsync,
        [
            "3801_CODE_BARRE_PRV", "3801_DEM_PROVISION_P",
        ]),
        ["EDIT_SURIP"] = (FluxActesRares.SurveillanceInjonctionAsync, []),
        ["EDIT_CJ"] = (FluxActesRares.CasierJudiciaireAsync,
        [
            "3801_CJLJ", "3801_CJ_CLOT", "3801_CJ_IGFP",
        ]),
        ["EDT_CRTBOD"] = (FluxActesRares.ParutionBodaccAsync,
        [
            "3801_CERTIF_BOD",
        ]),
        ["EDT_CRTBPR"] = (FluxActesRares.ParutionBodaccAsync,
        [
            "3801_CERTIF_BOD_PR",
        ]),
        ["EDT_CRTJAL"] = (FluxActesRares.ParutionJournalAsync, []),
    };

    /// <summary>Vrai : la V3 extrait les donnees de ce modele pour ce processus. Un courrier cree dans l'application : toujours, celles de son dossier.</summary>
    public static bool SaitExtraire(string processus, string modele)
        => processus.Trim().Equals(CourriersNeufs.Processus, StringComparison.OrdinalIgnoreCase) || Repris.TryGetValue(processus.Trim(), out var r) && r.Modeles.Contains(modele.Trim(), StringComparer.OrdinalIgnoreCase);

    /// <summary>Les modeles repris (le banc les parcourt).</summary>
    public static IEnumerable<(string Processus, string Modele)> ModelesRepris => Repris.SelectMany(p => p.Value.Modeles.Select(m => (p.Key, m)));

    /// <summary>Le XML de l'edition <paramref name="e"/>, lu dans la base V3 a <paramref name="maintenant"/> (l'heure du greffe recue de la route,
    /// SED-015 CA05 ; jamais l'horloge du serveur) ; null si son modele n'est pas repris pour son processus ou si ses entites manquent.</summary>
    public static Task<XmlDocument?> FluxAsync(SqlConnection cn, MoteurModelesHtml.Edition e, CancellationToken ct, DateTime maintenant)
        => SaitExtraire(e.Processus, e.Maquette) ? FluxProcessusAsync(cn, e, ct, maintenant) : Task.FromResult<XmlDocument?>(null);

    /// <summary>Le XML de l'edition <paramref name="e"/> par l'extracteur de son processus, quel que soit son modele (le banc s'en sert pour
    /// decider quels modeles la V3 reprend) ; null si le processus n'a pas d'extracteur.</summary>
    public static Task<XmlDocument?> FluxProcessusAsync(SqlConnection cn, MoteurModelesHtml.Edition e, CancellationToken ct, DateTime maintenant)
        => e.Processus.Trim().Equals(CourriersNeufs.Processus, StringComparison.OrdinalIgnoreCase) ? CourriersNeufs.FluxAsync(cn, e, maintenant, ct)
            : Repris.TryGetValue(e.Processus.Trim(), out var r) ? r.Extraire(cn, e, maintenant, ct) : Task.FromResult<XmlDocument?>(null);

    // ------------------------------------------------------------------------------------------------------------- OUTILS COMMUNS

    internal static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");

    /// <summary>Les entites de la demande par nature (<see cref="DemandesRcs"/> : instance, evenement de procedure, procedure
    /// collective…), dans l'ordre de leur pose ; c'est par elles que le moteur C++ de RIG v2 trouve les entites d'un processus d'edition
    /// (MoteurCPP.GenererFichierDonneesLot2 : AffecterIdDemande, puis le sequenceur MDPRC_SEQUENCEUR_TB).</summary>
    internal static async Task<Dictionary<string, List<string>>> DossierDemandeAsync(SqlConnection cn, int? idDemande, CancellationToken ct)
    {
        var d = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        if (idDemande is null) return d;
        await using var cmd = new SqlCommand($"""
            SELECT Nature, {DemandesRcs.Valeur} FROM rcs.DemandeObjet WHERE IdDemande = @d ORDER BY CASE Role WHEN N'Cite' THEN 0 ELSE 1 END, Id -- ce que l'edition cite passe avant l'objet principal
            """, cn);
        cmd.Parameters.AddWithValue("@d", idDemande.Value);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            var nature = r.GetString(0);
            if (!d.TryGetValue(nature, out var l)) d[nature] = l = [];
            l.Add(r.GetInt32(1).ToString(CultureInfo.InvariantCulture));
        }
        return d;
    }

    /// <summary>La valeur d'une colonne comme le moteur C++ l'ecrit dans le XML : un booleen « 1 »/« 0 », une date « jj/mm/aaaa », sinon le texte.</summary>
    internal static string Texte(object? v) => v switch
    {
        null or DBNull => "",
        bool b => b ? "1" : "0",
        DateTime d => d.ToString("dd/MM/yyyy", Fr),
        IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
        _ => v.ToString() ?? "",
    };

    /// <summary>Une ligne lue en dictionnaire colonne → valeur (null : aucune ligne).</summary>
    internal static async Task<Dictionary<string, object?>?> LigneAsync(SqlConnection cn, string sql, CancellationToken ct, params (string Nom, object Valeur)[] p)
    {
        await using var cmd = new SqlCommand(sql, cn);
        foreach (var (nom, valeur) in p) cmd.Parameters.AddWithValue(nom, valeur);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return null;
        var ligne = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < r.FieldCount; i++) ligne[r.GetName(i)] = r.IsDBNull(i) ? null : r.GetValue(i);
        return ligne;
    }

    /// <summary>Le libelle developpe d'un code de table de reference (ULT de type E4 du moteur C++ : R_&lt;table&gt;_DEVELOPPE_EDIT), ou E... ; vide si
    /// le code est vide ou inconnu. Une table du domaine des referentiels (CIVILITE, PAYS, TYPE_VOIE...) se lit dans sa table neuve (ref.*, lot 4
    /// du plan-ed72ac5b), sa colonne par la correspondance de l'import ; une liste fermee n'a que son libelle ; les autres restent dans v2.* jusqu'a leur domaine.</summary>
    internal static async Task<string> DeveloppeAsync(SqlConnection cn, string table, string prefixe, string code, CancellationToken ct, string colonne = "DEVELOPPE_EDIT")
    {
        if (string.IsNullOrEmpty(code)) return "";
        var sql = ListeDeCodes.Fermees.TryGetValue(table, out var fermee) ? $"SELECT TOP (1) f.Libelle FROM {fermee} AS f WHERE f.Code = @c"
            : ListeDeCodes.Neuves.TryGetValue(table, out var neuve) ? $"SELECT TOP (1) {ListeDeCodes.Forme(colonne)} FROM {neuve} WHERE Code = @c"
            : $"SELECT TOP (1) R_{prefixe}_{colonne} FROM v2.{table} WHERE R_{prefixe}_VALEUR = @c";
        await using var cmd = new SqlCommand(sql, cn);
        cmd.Parameters.AddWithValue("@c", code);
        return Texte(await cmd.ExecuteScalarAsync(ct));
    }

    /// <summary>Les gabarits de l'ULT FORMATADR (M_ULT.ULT_TEXTE_PARAMETRE, relus dans RIG_DEV le 23/12/2026 sur les 26 processus d'edition judiciaires : neuf formes, 1 732
    /// zones ; celles que les modeles repris lisent). « Cartouche » : une espace apres le nom de voie ; « hors ressort » : le cedex avant le code postal, la boite apres.</summary>
    internal const string AdresseLigne = "[PRE_ADRESSE] [NUM_VOIE] [COMPLEMENT_NO] [TYPE_VOIE] [NOM_VOIE] [SUITE_ADRESSE] [BOITE_POSTALE] [CODE_POSTAL] [LOCALITE_POSTALE] [CEDEX] [DIVISION_TERRIT] [PAYS]",
        AdresseHorsRessort = "[PRE_ADRESSE] [NUM_VOIE] [COMPLEMENT_NO] [TYPE_VOIE] [NOM_VOIE] [SUITE_ADRESSE] [CEDEX] [CODE_POSTAL] [LOCALITE_POSTALE] [BOITE_POSTALE] [DIVISION_TERRIT]",
        AdresseLignes = "[PRE_ADRESSE]\r\n[NUM_VOIE] [COMPLEMENT_NO] [TYPE_VOIE] [NOM_VOIE]\r\n[SUITE_ADRESSE]\r\n[BOITE_POSTALE]\r\n[CODE_POSTAL] [LOCALITE_POSTALE] [CEDEX] [DIVISION_TERRIT]\r\n[PAYS]",
        AdresseCartouche = "[PRE_ADRESSE]\r\n[NUM_VOIE] [COMPLEMENT_NO] [TYPE_VOIE] [NOM_VOIE] \r\n[SUITE_ADRESSE]\r\n[BOITE_POSTALE]\r\n[CODE_POSTAL] [LOCALITE_POSTALE] [CEDEX] [DIVISION_TERRIT]\r\n[PAYS]";

    /// <summary>L'ULT FORMATADR (VB6\Bin Ult\ULT_CBOURRET_JUD\ULT_FORMATADR.cls, OnEvt) : le gabarit <paramref name="gabarit"/> rempli de l'adresse, ligne a ligne. La boite postale
    /// s'y ecrit « BP n », le cedex « Cedex n », le type de voie en clair, le pays (son libelle d'ecran) hors de France seulement ; puis les espaces doubles et les lignes vides
    /// sont reduits, l'ensemble rogne. Avant le 23/12/2026 la V3 ecrivait « 93901 BOBIGNY 9 » au lieu de « 93901 BOBIGNY Cedex 9 » (edition 4447787 ; 47 862 adresses de RIG_DEV
    /// ont un cedex). L'adresse est celle de la base V3 (rcs.Adresse, l'ADRESSE_BASE de RIG v2).</summary>
    internal static async Task<string> AdresseAsync(SqlConnection cn, int id, string gabarit, CancellationToken ct)
    {
        var a = await LigneAsync(cn, """
            SELECT a.PreAdresse AS [PRE_ADRESSE], a.NumeroVoie AS [NUM_VOIE], a.ComplementNumero AS [COMPLEMENT_NO], v.LibelleDeveloppe AS [TYPE_VOIE], a.NomVoie AS [NOM_VOIE],
                   a.SuiteAdresse AS [SUITE_ADRESSE], 'BP ' + NULLIF(a.BoitePostale, '') AS [BOITE_POSTALE], a.CodePostal AS [CODE_POSTAL], a.Localite AS [LOCALITE_POSTALE],
                   'Cedex ' + NULLIF(a.Cedex, '') AS [CEDEX], a.DivisionTerritoriale AS [DIVISION_TERRIT], CASE WHEN ISNULL(a.Pays, '') NOT IN ('FRA', '') THEN p.Libelle END AS [PAYS]
            FROM rcs.Adresse AS a LEFT JOIN ref.TypeVoie AS v ON v.Code = a.TypeVoie LEFT JOIN ref.Pays AS p ON p.Code = a.Pays WHERE a.Id = @id
            """, ct, ("@id", id));
        if (a is null) return "";
        var s = System.Text.RegularExpressions.Regex.Replace(gabarit, @"\[(\w+)\]", m => Texte(a[m.Groups[1].Value]));
        foreach (var (avant, apres) in new[] { ("  ", " "), ("\r\n\r\n", "\r\n"), ("\r\n \r\n", "\r\n") })
            while (s.Contains(avant, StringComparison.Ordinal)) s = s.Replace(avant, apres, StringComparison.Ordinal);
        if (s.StartsWith("\r\n", StringComparison.Ordinal)) s = s[2..];
        if (s.EndsWith("\r\n", StringComparison.Ordinal)) s = s[..^2];
        return s.Trim(' ');
    }

    /// <summary>L'adresse sur une ligne (« Adresse Ligne »).</summary>
    internal static Task<string> AdresseLigneAsync(SqlConnection cn, int id, CancellationToken ct) => AdresseAsync(cn, id, AdresseLigne, ct);

    /// <summary>dbo.FirstUpper de RIG v2 : premiere lettre en majuscule, le reste en minuscules, chaque partie autour d'un « - ».</summary>
    internal static string PremiereMajuscule(string? s)
    {
        s = (s ?? "").Trim();
        var tiret = s.IndexOf('-', StringComparison.Ordinal);
        if (tiret >= 0) return PremiereMajuscule(s[..tiret]) + "-" + PremiereMajuscule(s[(tiret + 1)..]);
        return s.Length == 0 ? "" : s[..1].ToUpper(Fr) + s[1..].ToLower(Fr);
    }

    /// <summary>dbo.GetCiviliteNomPrenom de RIG v2 : « Civilite Nom Prenom », sans civilite PM ni ND.</summary>
    internal static string CiviliteNomPrenom(string? civilite, string? nom, string? prenom)
    {
        var retour = civilite is "PM" or "ND" ? "" : PremiereMajuscule(civilite) + " ";
        retour += (nom is null ? "" : nom + " ") + (prenom is null ? "" : prenom + " ");
        return retour.Trim(' ');
    }
}

/// <summary>Le XML de donnees d'une edition, tel que RIG v2 l'ecrit (« DOCUMENT LIBELLE / ETAPE LIBELLE / OPERATION LIBELLE / ULT LIBELLE VALEUR »).</summary>
public sealed class FluxXml
{
    private readonly XmlDocument _doc = new();
    private readonly XmlElement _racine;

    public FluxXml(string libelle)
    {
        _doc.AppendChild(_doc.CreateXmlDeclaration("1.0", "ISO-8859-1", null));
        _racine = _doc.CreateElement("DOCUMENT");
        _racine.SetAttribute("LIBELLE", libelle);
        _doc.AppendChild(_racine);
    }

    public XmlDocument Document => _doc;

    /// <summary>Une etape ; <paramref name="ordreXml"/> null : sans l'attribut CONSERVER_ORDRE_XML (le moteur C++ ne l'ecrit pas).</summary>
    public Noeud Etape(string libelle, bool? ordreXml = null)
    {
        var e = _doc.CreateElement("ETAPE");
        e.SetAttribute("LIBELLE", libelle);
        if (ordreXml is { } o) e.SetAttribute("CONSERVER_ORDRE_XML", o ? "1" : "0");
        _racine.AppendChild(e);
        return new Noeud(e);
    }

    public sealed class Noeud(XmlElement element)
    {
        /// <summary>La derniere operation ecrite dans cette etape.</summary>
        public Noeud Dernier => new((XmlElement)element.LastChild!);

        public Noeud Operation(string libelle)
        {
            var o = element.OwnerDocument.CreateElement("OPERATION");
            o.SetAttribute("LIBELLE", libelle);
            element.AppendChild(o);
            return new Noeud(o);
        }

        /// <summary>Un champ dont la valeur porte du gras (« &lt;b&gt; ») : la fusion « lot 1 » de RIG v2 l'ecrit tel quel dans le modele.</summary>
        public Noeud UltEnGras(string libelle, string valeur)
        {
            Ult(libelle, valeur);
            ((XmlElement)element.LastChild!).SetAttribute("GRAS", "1");
            return this;
        }

        public Noeud Ult(string libelle, string? valeur)
        {
            var u = element.OwnerDocument.CreateElement("ULT");
            u.SetAttribute("LIBELLE", libelle);
            u.SetAttribute("VALEUR", valeur ?? "");
            element.AppendChild(u);
            return this;
        }
    }
}
