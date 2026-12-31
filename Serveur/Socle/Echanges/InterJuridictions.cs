using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;
using RigV3.Serveur.Socle.Exploitation;

namespace RigV3.Serveur.Socle.Echanges;

// ============================================================
// L'INTERCONNEXION DES JURIDICTIONS (INTERJCT_*, lot 18 du plan-30d57fd7, 29/12/2026). ÉTEINTE PAR DÉFAUT.
//
// La V2 : Edi\DLL\EdiMetier\EdiINTERJCT (2026.6.5), tous les soirs vers 19 h : l'activité judiciaire du greffe (affaires, audiences, procédures, dépôts, listes) part au partenaire.
// Chaque ligne « à envoyer » donne un flux XML, gardé dans la base commune ; puis les flux d'un même code font un fichier texte d'une ligne par segment, relu DU XML gardé.
//
// Ici : la forme (segments, XML, lignes) et l'échange planifié. Ce que chaque extraction lit et marque : InterJuridictionsExtractions.cs.
// ============================================================
public static partial class InterJuridictions
{
    public const string Affaire = "INTERJCT_AFFAIRE", Audience = "INTERJCT_AUDIENCE", Procedure = "INTERJCT_AFFAIRE_PC", Depot = "INTERJCT_AFFAIRE_DEP", Prevention = "INTERJCT_AFFAIRE_PRV", DepotDePrevention = "INTERJCT_AFFAIRE_DPR", Parametres = "INTERJCT_PARAJUD",
        AudienceSupprimee = "INTERJCT_AUDIENC_SUP";

    /// <summary>Un champ : son nom dans le XML de RIG v2, son nom court (celui du partenaire), sa largeur, et son genre (voir <see cref="Definitions"/>).</summary>
    private sealed record Champ(string Nom, string Court, char Genre, int Largeur, bool EnDernier);

    private sealed record Segment(string Element, string Entete, IReadOnlyList<Champ> Champs)
    {
        public IReadOnlyDictionary<string, Champ> ParNom { get; } = Champs.SelectMany(c => c.Nom == c.Court ? new[] { (c.Nom, c) } : [(c.Nom, c), (c.Court, c)]).ToDictionary(x => x.Item1, x => x.c, StringComparer.Ordinal);
    }

    // « # élément du XML, en-tête de la ligne », puis les champs dans l'ordre de la ligne. Relevé des classes de RIG v2 (EdiINTERJCT\ClasseXML). Largeur seule : un texte ; i : un numéro d'audience (sur dix chiffres,
    // vide s'il n'est pas positif) ; n : un nombre ; z : complété de zéros à gauche ; t : un texte dont les blancs de bord restent. « ~ » : écrit après les autres dans le XML.
    private const string Definitions = """
        # XMLAudience01JAU_EJ_AUDIENCE 20010JAU Code_Greffe_JAU_GR_NUME:4 Numero_audience_JAU_NUM_C:i20 Date_audience_JAU_D:8 chambre_audience_JAU_CH_C:150 Heure_audience_JAU_H:5 Section_JAU_SECTION_C:10 Salle_JAU_SALLE_C:10
           Heure_debut_convocation_JAU_CONV_H:5 Code_type_instance_JAU_TI_C_J01Para:20 Code_type_audience_JAU_TU_C_J02Para:20 Date_de_maj_JAU_MAJ_D:8 Flag_audience_de_placement_JAU_PLACEMENT_ON:1
           Flag_audience_diffusable_JAU_DIFFUSION_ON:1
        # XMLAudience02JCA_AJ_COMPO_AUD 30020JCA Code_Greffe_JCA_GR_NUME:4 Numero_audience_JCA_AU_NUM_C:i20 Chrono_personne_JCA_JPE_CHRONO_J24Para:38 Role_personne_JCA_JTP_C_J23Fixe:20
        # XMLAudienceSup01JAU_EJ_AUDIENCE 15010JAU Code_Greffe_JAU_GR_NUME:0 Numero_audience_JAU_NUM_C:i0
        # XMLInstance01JAF_EJ_AFFAIRE 20010JAF CodeGreffe_JAF_GR_NUME:4 numero_affaire_JAF_NO:20 date_saisine_JAF_SAISINE_D:8 code_mode_de_saisine_JAF_MS_C_J03Para:20 code_nature_affaire_JAF_NA_C_J04Para:20
           code_type_affaire_JAF_TA_C_J05Fixe:20 numero_prochaine_audience_JAF_AU_NUM_C_ENROL:i20 indicateur_affaire_juge_JAF_TOP_JUGEMENT:1 date_jugement_affaire_JAF_JUGEMENT_D:8 code_role_JAF_RO_C_J07Para:20
           code_position_affaire_JAF_PO_C_J06Para:20 Nom_1er_Demandeur_JAF_NOM_DE:250 Nom_1er_Défendeur_JAF_NOM_DF:250 Nom_1er_representant_du_1er_Demandeur_JAF_NOM_REPR_DE:250
           Nom_1er_representant_du_Nom_1er_Défendeur_JAF_NOM_REPR_DF:250 numero_fiche_faillite_JAF_NO_FF:20 numero_injonction_payer_JAF_NO_OIP:10 montant_total_prejudice_JAF_MNT_IP:100 Date_de_fraicheur_JAF_GREFFE_D:8
           date_maj_JAF_MAJ_D:8 motif_de_radiation_de_l_affaire_JAF_RADIATION_MOTIF:250 date_de_radiation_JAF_RADIATION_D:8 date_d_appel_JAF_APPEL_D:8 date_d_arret_de_la_cour_d_appel_JAF_ARRET_COUR_APPEL_D:8
           flag_de_dematerialisation_JAF_DEMAT_ON:1 faillite_non_revelable_JAF_NON_REVELABLE_ON:1 Numero_Affaire_Jointe_JAF_AFF_JOINTE_NO:20
        # XMLInstance03JDA_AJ_DEROUL_AUD 30020JDA Code_Greffe_JDA_GR_NUME:4 numero_affaire_JDA_JAF_NO:20 Numero_audience_JDA_JAU_NUM_C:i20 Chrono_personne_JDA_JPE_CHRONO_J24Para:38 Role_personne_JDA_JTP_C_J23Fixe:20
        # XMLInstance04JJA_AJ_JUGE_AUD 30020JJA Code_Greffe_JJA_GR_NUME:4 Numero_affaire_JJA_JAF_NO:20 Numéro_audience_JJA_JAU_NUM_C:i20 Chrono_personne_JJA_JPE_CHRONO_J24Para:38 Heure_convocation_JJA_CONV_H:5
        # XMLInstance07JHI_EJ_HIST 30020JHI CodeGreffe_JHI_GR_NUME:4 numero_affaire_JHI_JAF_NO:20 date_decision_JHI_D:8 numero_sequence_historique_JHI_NO:n5 code_type_decision_JHI_DN_C_J12Para:20
           numero_audience_de_suivi_JHI_AU_NUM_C:i20 numero_audience_de_enrolement_renvoi_delibere_JHI_AU_NUM_C_ENROL:i20 heure_de_convocation_audience_JHI_CONVOC_H:5 nom_et_prenom_du_juge_rapporteur_JHI_JUGE_RAPPORTEUR:100
           numero_minute_JHI_MINUTE:20 code_nature_jugement_JHI_JNJ_C_J13Fixe:20 commentaire_JHI_COMMENT:1000 indicateur_jugement_numerise_JHI_TOP_NUMERISE:1 nombre_page_du_jugement_numerise_JHI_NB_PAGES:4
           id_GED_doc_numerise_JHI_GED_IND:20 ordre_previsionnel_passage_prochaine_audience_JHI_AU_ENROL_ORDRE_C:20 indicateur_presence_parquet_requise_audience_de_renvoi_JHI_PARQUET_ON:1
           indicateur_signature_electronique_JHI_SIGNATURE_ON:1 debat_chambre_conseil_JHI_DEBAT_CONSEIL_ON:1 interets_particuliers_JHI_INTERET_PART:1 occultations_complementaires_JHI_OCCULTATION:30
           elements_complementaires_a_garder_JHI_CONSERVE_ELT:t4000 elements_complementaires_a_garder_suite_JHI_CONSERVE_ELT_SUITE:4000 elements_complementaires_a_supprimer_JHI_SUPPRIME_ELT:t4000
           elements_complementaires_a_supprimer_suite_JHI_SUPPRIME_ELT_SUITE:4000
        # XMLInstance08JOP_EJ_ORGANE_PROC 30020JOP CodeGreffe_JOP_GRE_NUME:4 numero_affaire_JOP_JAF_NO:20 code_qualite_intervenant_JOP_QI_C_J10Fixe:20 Numero_d_ordre_par_qualite_JOP_NO:3 Nom_Denomination_JOP_NOM_RS:100
           Prenom_JOP_PRENOM:50 ~complement_Adresse_ADR_CPLT:50 ~numero_de_voie_ADR_NO_VOIE:20 ~type_de_voie_ADR_TYPE_VOIE:20 ~nom_de_voie_ADR_VOIE:50 ~localite_ADR_LOCALITE:50 ~code_Postal_ADR_CP:5
           ~bureau_Distributeur_ADR_BDI:50 ~code_Pays_Greffe_ADR_PA_C:10 telephone_JOP_TEL:50 code_civilite_JOP_JCI_C_J16Fixe:10 code_forme_juridique_JOP_FO_JU_C_J11ParaOuCodeHarmonise:10
           expertise_type_de_mesure_JOP_EXP_TYPE_MESURE:250 date_limite_depot_rapport_JOP_EXP_RAPPORT_LIMITE_D:8 date_prorogation_rapport_JOP_EXP_PROROG_RAPPORT_D:8 expertise_date_debut_JOP_EXP_DEBUT_D:8
           expertise_date_fin_JOP_EXP_FIN_D:8 chrono_personne_juge_JOP_JPE_CHRONO:38 telephone_prive_JOP_TEL_PRIVE:50 adresse_mail_JOP_EMAIL:100
        # XMLInstance11JPA_EJ_PARTIE 30020JPA CodeGreffe_JPA_GR_NUME:4 numero_affaire_JPA_JAF_NO:20 code_qualite_partie_JPA_QP_C_J09Fixe:20 Numero_d_ordre_par_qualite_JPA_NO:5 date_assignation_JPA_ASSIGN_D:8
           numero_de_greffe_JPA_RCS_GR_NUME:4 numero_de_siren_JPA_RCS_SIREN:9 annee_creation_JPA_RCS_MIL:4 status_dossier_JPA_RCS_ST_C:1 chrono_dossier_JPA_RCS_CHRONO:z5 code_civilite_JPA_CI_C_J16Fixe:10
           forme_juridique_JPA_FO_JU_C_J11ParaOuCodeHarmonise:10 Nom_ou_denomination_JPA_NOM_RS:100 enseigne_JPA_ENSEIGNE:100 sigle_JPA_SIGLE:50 prenom_JPA_PRENOM:50 ~complement_Adresse_ADR_CPLT:50
           ~numero_de_voie_ADR_NO_VOIE:20 ~type_de_voie_ADR_TYPE_VOIE:20 ~nom_de_voie_ADR_VOIE:50 ~localite_ADR_LOCALITE:50 ~code_Postal_ADR_CP:5 ~bureau_Distributeur_ADR_BDI:50 ~code_Pays_Greffe_ADR_PA_C:10
           code_division_ape_JPA_AE_DI_NUME:2 chrono_ape_JPA_AE_FA_CHRONO:1 derniere_position_ape_JPA_AE_DERPOS:10 activite_JPA_ACTIVITE:250 complement_adr_assign_JPA_ASS_CPLT:50 num_voie_adr_assign_JPA_ASS_NO_VOIE:20
           type_voie_adr_assign_JPA_ASS_TYPE_VOIE:20 nom_voie_adr_assign_JPA_ASS_VOIE:50 localite_adr_assign_JPA_ASS_LOCALITE:50 cp_adr_assign_JPA_ASS_CP:5 bureau_distrib_adr_assign_JPA_ASS_BDI:50
           code_pays_adr_assig_JPA_ASS_PA_C:10 date_traitement_JPA_TRT_FAI_D:8 Type_personne_JPA_TY_PE_C_J35Fixe:10
        # XMLInstance12JRE_EJ_REPR 30030JRE CodeGreffe_JRE_GR_NUME:4 numero_affaire_JRE_JAF_NO:20 code_qualite_partie_JRE_QP_C_J09Fixe:20 Numero_de_partie_JRE_PA_NO:5 numero_de_representant_JRE_NO:3
           code_civilite_JRE_CI_C_J16Fixe:10 forme_juridique_JRE_FO_JU_C_J11ParaOuCodeHarmonise:10 Nom_ou_denomination_JRE_NOM_RS:100 prenom_JRE_PRENOM:50 ~complement_Adresse_ADR_CPLT:50 ~numero_de_voie_ADR_NO_VOIE:20
           ~type_de_voie_ADR_TYPE_VOIE:20 ~nom_de_voie_ADR_VOIE:50 ~localite_ADR_LOCALITE:50 ~code_Postal_ADR_CP:5 ~bureau_Distributeur_ADR_BDI:50 ~code_Pays_Greffe_ADR_PA_C:10 telephone_JRE_TEL:50 mail_JRE_MAIL:100
           Numero_cnbf_JRE_CNBF:z6 Siren_pour_les_scp_selarl_JRE_SIREN:z9 Type_personne_JRE_TY_PE_C_J35Fixe:10
        # XMLInstance13JIN_EJ_INTERVENANT 30030JIN CodeGreffe_JIN_GR_NUME:4 numero_affaire_JIN_JAF_NO:20 code_qualite_partie_JIN_QP_C_J09Fixe:20 Numero_de_partie_JIN_PA_NO:5 code_qualite_intervenant_JIN_QI_C_J10Fixe:20
           numero_d_ordre_JIN_NO:3 Nom_ou_RaisonSociale_JIN_NOM_RS:1000 prenom_JIN_PRENOM:50 ~complement_Adresse_ADR_CPLT:50 ~numero_de_voie_ADR_NO_VOIE:20 ~type_de_voie_ADR_TYPE_VOIE:20 ~nom_de_voie_ADR_VOIE:50
           ~localite_ADR_LOCALITE:50 ~code_Postal_ADR_CP:5 ~bureau_Distributeur_ADR_BDI:50 ~code_Pays_Greffe_ADR_PA_C:10
        # XMLInstance14JDB_EJ_DEBITEUR 30030JDB CodeGreffe_JDB_GR_NUME:4 numero_affaire_JDB_JAF_NO:20 code_qualite_partie_JDB_QP_C_J09Fixe:20 Numero_de_partie_JDB_PA_NO:5 chiffre_affaire_JDB_CA:100
           Code_qualite_organe_procedure_a_contacter_pour_les_cessions_JDB_CONTACT_QI_C_J10Fixe:20 nombre_de_salaries_JDB_NB_SALARIES:8 date_cessation_paiements_JDB_CESSATION_D:8 Code_Famille_Jugement_JDB_FP_C_J17Fixe:20
           Code_sous_type_de_jugement_JDB_FSO_TY_JU_C:10 Date_jugement_ouverture_JDB_JGT_OUV_D:8 date_parution_bodacc_jgt_ouverture_JDB_BOD_JGT_OUV_D:8 No_parution_bodacc_jgt_ouverture_JDB_BOD_JGT_OUV_NO:5
           date_fin_periode_observation_JDB_FIN_PERIODE_OBS_D:8 Actif_declare_JDB_ACTIF_DECLARE_MNT:100 Passif_superprivilegies_declare_JDB_PASSIF_DEC_SPRIV_MNT:100 Passif_privilegies_declare_JDB_PASSIF_DEC_PRIV_MNT:100
           Passif_chirographaire_declare_JDB_PASSIF_DEC_CHIRO_MNT:100 Passif_Superprivilegies_revise_JDB_PASSIF_REV_SPRIV_MNT:100 Passif_privilegies_revise_JDB_PASSIF_REV_PRIV_MNT:100
           Passif_chirographaire_revise_JDB_PASSIF_REV_CHIRO_MNT:100 Nb_de_creanciers_JDB_NB_CREANCIERS:4 Dispense_de_verification_JDB_TOP_DISPENSE_VERIF:1 Concours_bancaire_JDB_CONCOURS_BANCAIRE:250
           Perspectives_de_recouvrement_JDB_PERSPECTIVE_RECOUV:250 Date_de_poursuite_d_activite_en_lj_JDB_POURSUITE_LJ_D:8 Date_de_releve_de_forclusion_JDB_RELEVE_FORC_D:8
           Date_d_expiration_du_delai_de_reclamation_JDB_EXP_DELAI_RECLA_D:8 Date_d_expiration_du_delai_de_revendication_JDB_EXP_DELAI_REVEN_D:8 Date_de_depot_de_la_liste_des_creances_verifiees_JDB_DEPOT_LST_CREA_VER_D:8
           Date_de_declaration_des_creances_au_mandataire_JDB_DECLA_CREA_MAND_D:8 Date_d_allongement_du_depot_des_creances_JDB_ALLON_DEP_CREA_D:8 Date_parution_BODACC_Etat_des_creances_Passif_verifie_JDB_BOD_CREA_PASSIF_D:8
           No_parution_BODACC_Etat_des_creances_Passif_verifie_JDB_BOD_CREA_PASSIF_NO:8 Montant_creances_Art_40_JDB_CRE_ART40_MNT:100 Date_parution_BODACC_Etat_des_creances_Art_40_JDB_BOD_CREA_ART40_D:8
           No_parution_BODACC_Etat_des_creances_Art_40_JDB_BOD_CREA_ART40_NO:5 Date_de_Conversion_liquidation_JDB_CONV_LJ_D:8 Date_parution_BODACC_Jugement_Conversion_liquidation_JDB_BOD_CONV_LJ_D:8
           No_parution_BODACC_Jugement_Conversion_liquidation_JDB_BOD_CONV_LJ_NO:5 Date_Plan_Continuation_JDB_PCONT_D:8 Date_parution_BODACC_Plan_Continuation_JDB_BOD_PCONT_D:8
           No_parution_BODACC_Plan_Continuation_JDB_BOD_PCONT_NO:5 Date_Plan_Cession_JDB_PCES_D:8 Date_parution_BODACC_Plan_Cession_JDB_BOD_PCES_D:8 No_parution_BODACC_Plan_Cession_JDB_BOD_PCES_NO:5
           Date_de_cloture_JDB_CLOT_D:8 Type_de_cloture_CIA_CEP_JDB_CLOT_TYPE:1 Date_parution_BODACC_Jugement_Cloture_JDB_BOD_CLOT_D:8 No_parution_BODACC_Jugement_Cloture_JDB_BOD_CLOT_NO:5
           date_plan_de_sauvegarde_JDB_PSAUV_D:8 date_parution_BODACC_plan_de_sauvegarde_JDB_BOD_PSAUV_D:8 No_parution_BODACC_plan_de_sauvegarde_JDB_BOD_PSAUV_NO:5 date_plan_de_redressement_JDB_PRED_D:8
           date_parution_BODACC_plan_de_redressement_JDB_BOD_PRED_D:8 No_parution_BODACC_plan_de_redressement_JDB_BOD_PRED_NO:5 date_de_liquidation_judiciaire_simplifiee_JDB_LJS_D:8
           date_parution_BODACC_liquidation_judiciaire_simplifiee_JDB_BOD_LJS_D:8 No_parution_BODACC_liquidation_judiciaire_simplifiee_JDB_BOD_LJS_NO:5 Date_d_examen_pour_la_cloture_de_la_liquidation_JDB_LJ_CLO_D:8
           Date_de_conv_sauvegarde_en_rj_JDB_CONV_SAUV_RJ_D:8 code_dernier_evenement_JDB_FDE_C_J20Fixe:10 Numero_affaire_de_la_PCL_à_l_origine_de_la_faillite_JDB_ORG_JAF_NO:10 Montant_total_creance_JDB_CREA_TOT_MNT:100
           devise_montant_total_creance_JDB_CREA_TOT_DV_C:10 code_devise_chiffre_affaire_JDB_CA_DV_C:10 code_devise_actif_declare_JDB_ACTIF_DECLARE_DV_C:10
           code_devise_Passif_superprivilegies_declare_JDB_PASSIF_DEC_SPRIV_DV_C:10 code_devise_Passif_privilegies_declare_JDB_PASSIF_DEC_PRIV_DV_C:10 code_devise_Passif_chirographaire_declare_JDB_PASSIF_DEC_CHIRO_DV_C:10
           code_devise_Passif_Superprivilegies_revise_JDB_PASSIF_REV_SPRIV_DV_C:10 code_devise_Passif_privilegies_revise_JDB_PASSIF_REV_PRIV_DV_C:10 code_devise_Passif_chirographaire_revise_JDB_PASSIF_REV_CHIRO_DV_C:10
           code_devise_montant_creance_article_40_JDB_CRE_ART40_DV_C:10 date_de_depot_des_creances_JDB_CREA_PASSIF_D:8 passif_declaré_JDB_PASSIF_DECLARE_MNT:100 code_devise_passif_declaré_JDB_PASSIF_DECLARE_DV_C:10
           date_expiration_delai_declaration_creance_JDB_EXPI_DELAI_DC_D:8 date_expiration_depot_liste_creance_JDB_EXPI_DEPO_CR_D:8 date_depot_creance_art40_JDB_CREA_ART40_D:8
           dernier_exercice_comptable_declare_JDB_DER_EX_DECL_MIL:4 date_prorogation_examen_cloture_JDB_PROROGATION_D:8 date_limite_depot_offre_JDB_DEPOT_OFFRES_LIMITE_D:8 date_audience_examen_offre_JDB_AUD_EXAMEN_OFFRES_D:8
           nouvelle_date_limite_depot_offre_JDB_DEPOT_OFFRES_NOUV_LIMITE_D:8 nouvelle_date_audience_examen_offre_JDB_AUD_EXAMEN_OFFRES_NOUV_D:8 AJ_intervient_sur_une_liquidation_JDB_AJ_LIQUID_ON:1
           numero_prochaine_affaire_chambre_de_conseil_en_PC_JDB_CH_CONS_PCL_NO:20 texte_duree_plan_JDB_PLAN_DUREE_TXT:200 date_plan_sortie_crise_JDB_BOD_PSCRISEV_D:8 date_parution_BODACC_plan_sortie_crise_JDB_PSCRISE_D:8
           No_parution_BODACC_plan_sortie_crise_JDB_BOD_PSCRIS_NO:5 date_mandat_ad_hoc_JDB_MADHOC_D:8 date_conciliation_JDB_CONCILIATION_D:8 date_cloture_prevention_JDB_PREV_CLO_D:8
           Numero_affaire_à_l_origine_de_la_prevention_JDB_ORG_JAF_PREV_NO:20
        # XMLParametreJ01EJ_TYPE_INST 20010J01 Code_Greffe_JTI_GR_NUME:4 Code_type_instance_JTI_C:20 Libelle_type_instance_JTI_L:100 Code_famille_d_instance_JTI_JFI_C_J22Fixe:20
        # XMLParametreJ02EJ_TYPE_AUD 20010J02 Code_Greffe_JTU_GR_NUME:4 Code_type_audience_JTU_C:20 Libelle_type_audience_JTU_L:100
        # XMLParametreJ03EJ_MODE_SAISINE 20010J03 Code_Greffe_JMS_GR_NUME:4 Code_mode_de_saisine_JMS_C:20 Libelle_mode_de_saisine_JMS_L:100
        # XMLParametreJ04EJ_NAT_AFF 20010J04 Code_Greffe_JNA_GR_NUME:4 code_nature_affaire_JNA_C:20 libelle_nature_affaire_JNA_L:200 code_famille_affaire_JNA_FN_C_J29Fixe:10 Flag_de_diffusion_JNA_DIFF_ON:1
        # XMLParametreJ06EJ_POSITION 20010J06 Code_Greffe_JPO_GR_NUME:4 Code_position_affaire_JPO_C:20 Libelle_position_affaire_JPO_L:100 Code_regroupement_position_JPO_JEA_C_J18Fixe:20
        # XMLParametreJ07EJ_ROLE 20010J07 Code_Greffe_JRO_GR_NUME:4 Code_role_JRO_C:20 Libelle_role_JRO_L:100
        # XMLParametreJ11E_FORME_JURIDIQUE 20010J11 code_greffe_FO_JU_GR_NUME:4 code_forme_juridique_FO_JU_C:10 code_juridique_FO_JCJ_C:20 libelle_forme_juridique_FO_JU_L:80 code_forme_juridique_agregee_FO_JU_AG_C:10
           indicateur_forme_jur_etrangere_FO_JU_ETR_ON:1 indicateur_forme_jur_europeenne_FO_JU_ETR_CEE_ON:1 Correspondance_organisme_FO_JURI_C:3 Affichable_0_ou_1_en_gestion_FO_JU_REVELABLE_ON:1
        # XMLParametreJ12EJ_TYPE_DECISION 20010J12 Code_Greffe_JDN_GR_NUME:4 Code_decision_JDN_C:20 Libelle_type_decision_JDN_L:200 Code_famille_decision_JDN_FC_C_J26Fixe:20 Niveau_de_diffusabilite_JDN_DIF_ON:1
        # XMLParametreJ24EJ_PERSONNE 20010J24 code_greffe_JPE_GR_NUME:4 Chrono_personne_JPE_CHRONO:38 Nom_JPE_NOM:100 Prenom_JPE_PRENOM:50
        # XMLParametreJ33EJ_CHAMBRE_TRIBUNAL 20010J33 Code_Greffe_JCT_GR_NUME:4 Code_de_la_chambre_JCT_C:20 Libelle_de_la_chambre_JCT_L:200 Code_type_de_chambre_JCT_JTC_C_J32Fixe:20
        """;

    /// <summary>Les blocs d'un document, dans l'ordre du XML ET du fichier : balise du bloc, segment qu'il répète. Un bloc sans segment n'est jamais rempli par RIG v2 : sa balise part vide.</summary>
    private static readonly Dictionary<string, (string Bloc, string Segment)[]> Formes = new(StringComparer.Ordinal)
    {
        ["XMLInstance"] = [("jaf", "JAF"), ("jcp", ""), ("jda", "JDA"), ("jja", "JJA"), ("jpr", ""), ("jmn", ""), ("jhi", "JHI"), ("jop", "JOP"), ("jhd", ""), ("jde", ""), ("jpa", "JPA"), ("jre", "JRE"), ("jin", "JIN"),
            ("jdb", "JDB"), ("jce", ""), ("jhc", ""), ("jdp", "")],
        ["XMLAudience"] = [("jau", "JAU"), ("jca", "JCA")],
        ["XMLAudienceSup"] = [("jau", "JAU-SUP")],
        ["XMLParametre"] = [("j01", "J01"), ("j02", "J02"), ("j03", "J03"), ("j04", "J04"), ("j06", "J06"), ("j07", "J07"), ("j11", "J11"), ("j12", "J12"), ("j24", "J24"), ("j25", ""), ("j28", ""), ("j33", "J33"), ("j34", "")],
    };

    private static readonly IReadOnlyDictionary<string, Segment> Segments = LireDefinitions();

    [GeneratedRegex(@"_J\d\d(Para|Fixe|ParaOuCodeHarmonise)$")]
    private static partial Regex Renvoi();

    /// <summary>Une liste (J01 à J33) nomme ses champs par un sigle, pas par son étiquette : « Code_Greffe_JTI_GR_NUME ».</summary>
    private static string? Sigle(string premierChamp) => premierChamp.IndexOf("_GR_NUME", StringComparison.Ordinal) is > 0 and var fin
        && premierChamp.ToUpperInvariant().IndexOf("GREFFE_", StringComparison.Ordinal) is >= 0 and var debut ? premierChamp[(debut + 7)..fin] : null;

    private static Dictionary<string, Segment> LireDefinitions()
    {
        var segments = new Dictionary<string, Segment>(StringComparer.Ordinal);
        foreach (var bloc in Definitions.Split('#', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var mots = bloc.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            var champs = mots[2..].Select(m =>
            {
                var (dernier, reste) = (m[0] == '~', m.TrimStart('~'));
                var (nom, taille) = (reste[..reste.IndexOf(':')], reste[(reste.IndexOf(':') + 1)..]);
                var genre = char.IsDigit(taille[0]) ? 's' : taille[0];
                var etiquette = Sigle(mots[2]) is { } sigle && char.IsDigit(mots[1][^1]) ? sigle : mots[1][5..];
                var debut = nom.IndexOf("_ADR_", StringComparison.Ordinal) is >= 0 and var a ? a + 1 : nom.IndexOf($"_{etiquette}_", StringComparison.Ordinal) + 1;
                return new Champ(nom, Renvoi().Replace(nom[debut..], ""), genre, int.Parse(genre == 's' ? taille : taille[1..], CultureInfo.InvariantCulture), dernier);
            }).ToList();
            segments.Add(mots[1] == "15010JAU" ? "JAU-SUP" : mots[1][5..], new Segment(mots[0], mots[1], champs));
        }
        return segments;
    }

    /// <summary>
    /// Un segment en cours de remplissage. Les deux premiers champs sont le greffe et le numéro. Un champ jamais posé, ou posé à null, n'est pas dans le XML ; un texte vide y est en balise vide.
    /// </summary>
    internal sealed class Fiche
    {
        private readonly Segment segment;
        private readonly Dictionary<string, string?> valeurs = new(StringComparer.Ordinal);

        internal Fiche(string etiquette, string greffe, string numero)
        {
            segment = Segments[etiquette];
            (valeurs[segment.Champs[0].Nom], valeurs[segment.Champs[1].Nom]) = (greffe, numero);
        }

        internal string? this[string champ]
        {
            get => valeurs.GetValueOrDefault(segment.ParNom[champ].Nom);
            set => valeurs[segment.ParNom[champ].Nom] = value;
        }

        internal void Numero(string champ, int valeur) => this[champ] = valeur.ToString(CultureInfo.InvariantCulture);

        internal IEnumerable<XElement> Champs => segment.Champs.Where(c => !c.EnDernier).Concat(segment.Champs.Where(c => c.EnDernier))
            .Where(c => valeurs.GetValueOrDefault(c.Nom) is not null).Select(c => valeurs[c.Nom] is { Length: > 0 } v ? new XElement(c.Nom, new XText(v)) : new XElement(c.Nom));

        internal XElement Element => new(segment.Element, Champs);
    }

    /// <summary>Le XML gardé dans le flux : AmiSerialisation.SerializeObjetToString. UTF-8 sans marque d'ordre ; un caractère de contrôle s'écrit en référence, et c'est la relecture du fichier qui le refuse.</summary>
    internal static byte[] Xml(string racine, IEnumerable<XElement> entete, IReadOnlyDictionary<string, List<Fiche>> blocs, string? seul = null)
    {
        XNamespace xsd = "http://www.w3.org/2001/XMLSchema", xsi = "http://www.w3.org/2001/XMLSchema-instance";
        var noeud = new XElement(racine, new XAttribute(XNamespace.Xmlns + "xsd", xsd), new XAttribute(XNamespace.Xmlns + "xsi", xsi), entete);
        foreach (var (bloc, _) in Formes[racine])
            noeud.Add(blocs.GetValueOrDefault(bloc) is not { Count: > 0 } fiches ? new XElement(bloc) : bloc == seul ? new XElement(bloc, fiches.Single().Champs) : new XElement(bloc, fiches.Select(f => f.Element)));
        using var sortie = new MemoryStream();
        using (var w = XmlWriter.Create(sortie, new XmlWriterSettings { Indent = true, NewLineChars = "\r\n", Encoding = new UTF8Encoding(false), CheckCharacters = false }))
            new XDocument(noeud).Save(w);
        return sortie.ToArray();
    }

    /// <summary>TypeXML.ToString() de RIG v2 : une ligne par segment, dans l'ordre des blocs. Lève si le XML ne se relit pas.</summary>
    internal static string Lignes(byte[] flux)
    {
        using var lu = new MemoryStream(flux);
        var racine = XDocument.Load(lu).Root!;
        var texte = new StringBuilder();
        foreach (var (bloc, etiquette) in Formes[racine.Name.LocalName])
        {
            if (racine.Element(bloc) is not { HasElements: true } noeud || etiquette.Length == 0) continue;
            var segment = Segments[etiquette];
            foreach (var fiche in noeud.Elements(segment.Element) is var plusieurs && plusieurs.Any() ? plusieurs : [noeud]) texte.Append(Ligne(segment, fiche)).Append("\r\n");
        }
        return texte.ToString();
    }

    private static string Ligne(Segment segment, XElement fiche)
    {
        string? Valeur(Champ c) => fiche.Element(c.Nom)?.Value;
        var (greffe, numero) = (Valeur(segment.Champs[0]), segment.Champs[1]);
        // Les listes (20010J01 à J34) n'ont pas de numéro d'affaire : leur en-tête le laisse blanc.
        var tete = char.IsDigit(segment.Entete[^1]) ? "" : numero.Genre == 'i' ? Audience10(Valeur(numero)) : Valeur(numero) ?? "";
        var ligne = new StringBuilder().Append(greffe).Append(tete.PadRight(20)).Append(segment.Entete).Append(' ', 6);
        foreach (var c in segment.Champs.Where(c => c.Largeur > 0))
        {
            var v = Valeur(c) ?? "";
            v = c.Genre switch { 'i' => Entier(v) > 0 ? Audience10(v) : "", 'z' when v.Length > 0 => v.PadLeft(c.Largeur, '0'), _ => v };
            v = v.Replace('|', ' ').Replace("\r\n", " ", StringComparison.Ordinal).Replace("\r", "", StringComparison.Ordinal).Replace("\n", "", StringComparison.Ordinal);
            if (c.Genre != 't') v = v.Trim();
            ligne.Append(v.Length > c.Largeur ? v[..c.Largeur] : v).Append('|');
        }
        return ligne.ToString();

        static int Entier(string? v) => int.TryParse(v, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var n) ? n : 0;
        static string Audience10(string? v) => Entier(v).ToString("D10", CultureInfo.InvariantCulture);
    }

    /// <summary>Un code d'échange : le début du nom de ses fichiers, les lignes à envoyer, et ce qu'une ligne donne ; ParJour : un seul flux par jour, qui ne remplace jamais celui qui attend son fichier.</summary>
    internal sealed record Extraction(string Code, string Prefixe, string AEnvoyer, Func<SqlConnection, string, int, DateTime, CancellationToken, Task<Extrait>> Lire, bool ParJour = false, bool LeSoir = true);

    /// <summary>
    /// Dans l'ordre des fichiers de RIG v2 (17/02/2026) : une affaire remet ses audiences à envoyer, un dépôt attend que sa procédure soit partie, et chaque code employé remet sa liste. Les préventions, confidentielles, et
    /// leurs dépôts s'extraient mais ne partent pas le soir : RIG v2 en a le code et n'en a jamais fait un seul fichier.
    /// </summary>
    internal static readonly IReadOnlyList<Extraction> Extractions =
    [
        new(Affaire, "AFFAIRE", AffairesAEnvoyer, AffaireAsync),
        new(Procedure, "AFFAIRE_PC", ProceduresAEnvoyer, ProcedureAsync),
        new(Depot, "AFFAIRE_DEP", DepotsAEnvoyer, DepotAsync),
        new(Audience, "AUDIENCE", AudiencesAEnvoyer, AudienceAsync),
        new(AudienceSupprimee, "AUDIENCS", SupprimeesAEnvoyer, AudienceSupprimeeAsync),
        new(Parametres, "PARAJUD", UneFois, ListesAsync, ParJour: true),
        new(Prevention, "AFFAIRE_PRV", PreventionsAEnvoyer, PreventionAsync, LeSoir: false),
        new(DepotDePrevention, "AFFAIRE_DPR", DepotsDePreventionAEnvoyer, DepotDePreventionAsync, LeSoir: false),
    ];

    /// <summary>
    /// ExtraireRig de RIG v2 : un flux par ligne « à envoyer », puis ses marques. Une ligne en échec reste à envoyer et n'arrête pas les autres. Un contenu déjà mis dans un fichier (une affaire qui attend une
    /// décision est relue à chaque passage) ne repart pas.
    /// </summary>
    /// <param name="signaler">Reçoit l'exception entière d'une ligne en échec (SOC-017 CA03) : le bilan n'en porte que la phrase.</param>
    internal static async Task<(int Flux, List<string> Erreurs)> ExtraireAsync(SqlConnection commune, SqlConnection baseGreffe, string greffe, Extraction x, Func<DateTime> maintenant, Action<Exception> signaler, CancellationToken ct)
    {
        var (nombre, erreurs) = (0, new List<string>());
        if (x.ParJour && (await LireAsync(commune, "SELECT TOP (1) Id FROM edi.FluxSortant WHERE CodeEdi = @edi AND CodeGreffe = @g AND (CreeLe >= @jour OR (IdFichier IS NULL AND Etat = @extrait))", ct,
                ("@edi", x.Code), ("@g", greffe), ("@jour", maintenant().Date), ("@extrait", EtatsFluxSortant.Extrait)))[0].Count > 0) return (0, erreurs);
        var lues = (await LireAsync(baseGreffe, x.AEnvoyer, ct, ("@jour", maintenant().Date)))[0];
        foreach (var id in lues.Select(l => l.N("Id")!.Value))
            try
            {
                var le = maintenant();
                var extrait = await x.Lire(baseGreffe, greffe, id, le, ct);
                if (await EcrireAsync(commune, baseGreffe, greffe, x.Code, extrait, le, ct)) nombre++;
                erreurs.AddRange(extrait.Signalements.Select(s => $"{x.Code} : {s}"));
            }
            catch (Exception e) when (e is not OperationCanceledException && baseGreffe.State == System.Data.ConnectionState.Open && commune.State == System.Data.ConnectionState.Open)
            {
                signaler(e);
                erreurs.Add($"{x.Code} : la ligne {id} n'est pas extraite : {e.Message}");
            }
        return (nombre, erreurs);
    }

    /// <summary>Le flux dans la base commune, puis les marques dans celle du greffe. Rend « un flux est écrit ».</summary>
    internal static async Task<bool> EcrireAsync(SqlConnection commune, SqlConnection baseGreffe, string greffe, string code, Extrait extrait, DateTime le, CancellationToken ct)
    {
        var ecrit = false;
        if (extrait.Flux is { } flux)
        {
            await using var tx = (SqlTransaction)await commune.BeginTransactionAsync(ct);
            if (ecrit = !await FluxSortants.DejaPrepareAsync(commune, tx, code, greffe, extrait.RigId, flux, ct))
                await FluxSortants.EcrireAsync(commune, tx, code, greffe, extrait.RigId, EtatsFluxSortant.Extrait, flux, "XML", extrait.Reference, null, le, ct);
            await tx.CommitAsync(ct);
        }
        await using var marques = (SqlTransaction)await baseGreffe.BeginTransactionAsync(ct);
        foreach (var ordre in extrait.Marques)
        {
            await using var cmd = Commande(baseGreffe, marques, ordre.Sql, ordre.Parametres);
            await cmd.ExecuteNonQueryAsync(ct);
        }
        await marques.CommitAsync(ct);
        return ecrit;
    }

    /// <summary>EdiINTERJCTEdiSortant.ConstruireFichier : tous les flux du greffe pour ce code, en un fichier. Un flux illisible est mis en erreur et laissé hors du fichier. Rend le nom du fichier, null sans flux.</summary>
    internal static async Task<string?> ConstruireAsync(SqlConnection commune, string greffe, Extraction x, string? dossier, List<string> erreurs, Func<DateTime> maintenant, CancellationToken ct)
    {
        await using var tx = (SqlTransaction)await commune.BeginTransactionAsync(ct);
        var flux = await FluxSortants.AReunirAsync(commune, tx, x.Code, [greffe], ct);
        if (flux.Count == 0) return null;
        var (texte, pris, le) = (new StringBuilder(), new List<int>(), maintenant());
        foreach (var f in flux)
            try
            {
                texte.Append(Lignes(f.Flux));
                pris.Add(f.Id);
            }
            catch (XmlException e)
            {
                erreurs.Add($"{x.Code} : la ligne {f.RigId} n'entre pas dans le fichier, son texte porte un caractère interdit : {e.Message}");
                await using var cmd = Commande(commune, tx, "UPDATE edi.FluxSortant SET Etat = @etat, Erreur = @erreur WHERE Id = @id", [("@etat", EtatsFluxSortant.ErreurExtraction), ("@erreur", erreurs[^1]), ("@id", f.Id)]);
                await cmd.ExecuteNonQueryAsync(ct);
            }
        var nom = $"{x.Prefixe}_{greffe}_{le.ToString("yyyyMMdd-HHmmss-FFFFFFF", CultureInfo.InvariantCulture)}.txt";
        var (contenu, chemin) = (FluxSortants.Ansi.GetBytes(texte.ToString()), dossier is null ? null : Path.Combine(dossier, nom));
        var id = await FluxSortants.InscrireFichierAsync(commune, tx, x.Code, "TXT", null, le, ct);
        await FluxSortants.FinirFichierAsync(commune, tx, id, nom, contenu, chemin, pris, le, ct);
        if (chemin is not null)
        {
            Directory.CreateDirectory(dossier!);
            await File.WriteAllBytesAsync(chemin, contenu, ct);
        }
        await tx.CommitAsync(ct);
        return nom;
    }
}

/// <summary>
/// Le passage du soir : « Exploitation:InterconnexionJuridictions:Greffes » vide, il ne tourne pas ; « :Heure », 19:00 par défaut. Chaque code extrait puis fait son fichier, déposé dans le dossier de sortie ; la remise au
/// partenaire est TransportFichiers.cs, éteinte elle aussi par défaut.
/// </summary>
public sealed class InterconnexionJuridictions(SocleDeNuit socle, ILogger<InterconnexionJuridictions> log) : TraitementDeNuit(socle, nameof(InterconnexionJuridictions), "19:00")
{
    public override string Nom => "interconnexion-juridictions";

    protected override async Task<BilanPassage> PasserAsync(SqlConnection baseGreffe, string greffe, string periode, DateTime local, CancellationToken ct)
    {
        var dossier = Socle.Configuration[EnvoiAvisRcsBanqueDeFrance.CleDossierSortie] is { Length: > 0 } d ? d
            : throw new InvalidOperationException($"{EnvoiAvisRcsBanqueDeFrance.CleDossierSortie} doit dire où déposer les fichiers de l'interconnexion des juridictions.");
        DateTime Maintenant() => Socle.Horloge.GetLocalNow().DateTime;
        await using var commune = await Socle.Commune.OuvrirAsync(ct);
        var (faits, erreurs) = (new List<string>(), new List<string>());
        foreach (var x in InterJuridictions.Extractions.Where(x => x.LeSoir))
        {
            var (flux, refus) = await InterJuridictions.ExtraireAsync(commune, baseGreffe, greffe, x, Maintenant,
                e => log.LogWarning(e, "Interconnexion des juridictions, greffe {Greffe}, {Code} : une ligne n'est pas extraite", greffe, x.Code), ct);
            erreurs.AddRange(refus);
            var nom = await InterJuridictions.ConstruireAsync(commune, greffe, x, dossier, erreurs, Maintenant, ct);
            faits.Add($"{x.Code} : {flux} flux{(nom is null ? "" : ", " + nom)}");
        }
        return new BilanPassage(string.Join(" ; ", faits), erreurs);
    }
}
