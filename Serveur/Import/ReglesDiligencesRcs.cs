namespace RigV3.Serveur.Import;

/// <summary>
/// LES DILIGENCES ET RELANCES DU RCS AU MODELE NEUF (lot 5 du plan-ed72ac5b, 21/12/2026 : premier sous-domaine du domaine « dossiers
/// RCS » de docs/reconstruction/modele-v3/inventaire.md). Les 15 tables V2 des diligences ont leur table neuve dans le schema rcs
/// (Base/migrations/RCS-001_diligences.sql) ; cette classe dit au moteur de l'import (MoteurImport.cs) d'ou chacune vient, avec la methode
/// du pilote (ReglesReferentiels.cs, docs/reconstruction/modele-v3/pilote.md § 5).
///
/// Les tables a identifiant gardent l'identifiant V2 comme cle (colonne V2 -> Id, et la meme sous IdV2) : des tables encore en v2 les
/// visent par lui (EXERCICE.EXRCC_ID_DLGRC, DOCUMENT_FIGE.DCMFG_ID_RLCRC). Les tables de codes ont leur code unique, comme ref. Les liens
/// sont ceux que RIG v2 tenait par une cle etrangere ; le controle compte les lignes de chaque table V2 et relit chaque lien. Aucun montant
/// (decimal(19,4)) ni numero legal dans ce sous-domaine.
/// Ce qui a ete decide et mesure : docs/reconstruction/modele-v3/dossiers-rcs.md.
/// </summary>
public sealed class ReglesDiligencesRcs : IReglesImport
{
    public string Domaine => DiligencesRcs.Schema;

    public IEnumerable<TableImport> Tables => DiligencesRcs.Tables.Select(t => t.Regle());
}

/// <summary>Les tables des diligences et relances du RCS : leur origine V2 et leurs colonnes (V2 -> V3).</summary>
public static class DiligencesRcs
{
    public const string Schema = "rcs";

    /// <summary>Une table des diligences et relances (sa carte : <see cref="CarteTable"/>).</summary>
    public sealed record Table(string V2, string V3, string CleV2, (string V2, string V3)[] Colonnes) : CarteTable(V2, V3, CleV2, Colonnes)
    {
        public override string Schema => DiligencesRcs.Schema;
    }

    /// <summary>La table neuve d'une table V2 du sous-domaine (casse ignoree) ; null si la table V2 n'en est pas.</summary>
    public static Table? DeV2(string tableV2) => Tables.FirstOrDefault(t => string.Equals(t.V2, tableV2, StringComparison.OrdinalIgnoreCase));

    public static readonly Table[] Tables =
    [
        new("NATURE_DILIGENCE_GESTION", "GestionDiligence", "NDILGEST_ID_NDILGEST",
        [
            ("NDILGEST_ID_NDILGEST", "Id"), ("NDILGEST_TYPE_GESTION", "TypeGestion"), ("NDILGEST_LIBELLE", "Libelle"),
            ("NDILGEST_DESCRIPTION", "Description")
        ]),
        new("NATURE_DILIGENCE_GESTION_PARAM", "ParametreGestionDiligence", "NDILGESTP_ID_NDILGESTP",
        [
            ("NDILGESTP_ID_NDILGESTP", "Id"), ("NDILGESTP_ID_NDILGEST", "IdGestionDiligence"),
            ("NDILGESTP_NATURE_DILIGENCE", "NatureDiligence"), ("NDILGESTP_CODE_PARAM", "CodeParametre"),
            ("NDILGESTP_VALEUR_PARAM", "Valeur")
        ]) { Liens = ["IdGestionDiligence"] },
        new("NATURE_DILIGENCE_GROUPE", "GroupeDiligence", "NDILGRP_ID_NDILGRP",
        [
            ("NDILGRP_ID_NDILGRP", "Id"), ("NDILGRP_ID_NDILGEST", "IdGestionDiligence"), ("NDILGRP_CODE", "Code"),
            ("NDILGRP_LIBELLE", "Libelle"), ("NDILGRP_DESCRIPTION", "Description"), ("NDILGRP_NUM_ORDRE", "NumeroOrdre"),
            ("NDILGRP_ENABLED", "EstActif")
        ]) { Liens = ["IdGestionDiligence"] },
        new("NATURE_DILIGENCE_GROUPE_PARAM", "ParametreGroupeDiligence", "NDILGRPP_ID_NDILGRPP",
        [
            ("NDILGRPP_ID_NDILGRPP", "Id"), ("NDILGRPP_ID_NDILGRP", "IdGroupeDiligence"), ("NDILGRPP_CODE_PARAM", "CodeParametre"),
            ("NDILGRPP_VALEUR_PARAM", "Valeur")
        ]) { Liens = ["IdGroupeDiligence"] },
        new("NATURE_DILIGENCE", "NatureDiligence", "R_NATUREDILI_VALEUR",
        [
            ("R_NATUREDILI_VALEUR", "Code"), ("R_NATUREDILI_LIBELLE_ECRAN", "LibelleEcran"), ("R_NATUREDILI_ISO", "CodeIso"),
            ("R_NATUREDILI_SYNONYME", "Synonyme"), ("R_NATUREDILI_AMITEL", "SynonymeAmitel"), ("R_NATUREDILI_AGORA", "SynonymeAgora"),
            ("R_NATUREDILI_GAGI", "SynonymeGagi"), ("R_NATUREDILI_PARIS", "SynonymeParis"),
            ("R_NATUREDILI_REC_FREQEXPERT", "ReceptionFrequenceExpert"), ("R_NATUREDILI_REC_AUTH", "ReceptionAutorisation"),
            ("R_NATUREDILI_REC_STOP", "ReceptionArret"), ("R_NATUREDILI_REC_NIV", "ReceptionNiveau"),
            ("R_NATUREDILI_EMI_FREQEXPERT", "EmissionFrequenceExpert"), ("R_NATUREDILI_EMI_AUTH", "EmissionAutorisation"),
            ("R_NATUREDILI_EMI_STOP", "EmissionArret"), ("R_NATUREDILI_AIDE_LIGNE", "AideEnLigne"), ("R_NATUREDILI_CONSIGNES", "Consignes"),
            ("R_NATUREDILI_TEXTES_LEGAUX", "TextesLegaux"), ("R_NATUREDILI_TEXTES_PAR_DEFAUT", "TextesParDefaut"),
            ("R_NATUREDILI_ABREGE_EDIT", "EditionAbregee"), ("R_NATUREDILI_SIMPLIFIE_EDIT", "EditionSimplifiee"),
            ("R_NATUREDILI_DEVELOPPE_EDIT", "EditionDeveloppee"), ("R_NATUREDILI_EXHAUSTIF_EDIT", "EditionExhaustive"),
            ("R_NATUREDILI_GENRE", "EstMasculin"), ("R_NATUREDILI_NOMBRE", "EstSingulier"), ("R_NATUREDILI_DATE_CREATION", "CreeLe"),
            ("R_NATUREDILI_AUTEUR_CREATION", "CreePar"), ("R_NATUREDILI_DATE_MODIF", "ModifieLe"),
            ("R_NATUREDILI_AUTEUR_MODIF", "ModifiePar"), ("R_NATUREDILI_DATE_DESACTIVATIO", "DesactiveLe"), ("R_NATUREDILI_ETAT", "Etat"),
            ("R_NATUREDILI_UTILISABLE_SAISIE", "EstUtilisableEnSaisie"), ("R_NATUREDILI_ID_NDILGRP", "IdGroupeDiligence"),
            ("R_NATUREDILI_ID_NDILGEST", "IdGestionDiligence")
        ]) { Liens = ["IdGroupeDiligence", "IdGestionDiligence"] },
        new("NATURE_DILIGENCE_PARAM", "ParametreNatureDiligence", "NADIP_ID_NADIP",
        [
            ("NADIP_ID_NADIP", "Id"), ("NADIP_NATURE_DILIGENCE", "NatureDiligence"), ("NADIP_CODE_PROCESSUS", "CodeProcessus"),
            ("NADIP_NUM_ORDRE", "NumeroOrdre"), ("NADIP_ONLY_AMITEL", "EstAmitelSeulement"), ("NADIP_TYPE_PARAM", "TypeParametre"),
            ("NADIP_CODE_PARAM", "CodeParametre"), ("NADIP_VALEUR_PARAM", "Valeur"), ("NADIP_LIBELLE", "Libelle"),
            ("NADIP_DESCRIPTION", "Description")
        ]) { Liens = ["NatureDiligence"] },
        new("NATURE_DILIGENCE_INDICATEURS", "IndicateurNatureDiligence", "NDILIND_ID_NDILIND",
        [
            ("NDILIND_ID_NDILIND", "Id"), ("NDILIND_NATURE_DILIGENCE", "NatureDiligence"), ("NDILIND_DATEHEURE", "DateHeure"),
            ("NDILIND_IFG_DATASET", "JeuInfogreffe"), ("NDILIND_IFG_DATARECORDS", "DonneesInfogreffe"),
            ("NDILIND_NB_DOSSIERS_A_RELANCER", "NombreARelancer"), ("NDILIND_NB_DOSSIERS_A_ENJOINDRE", "NombreAEnjoindre"),
            ("NDILIND_NB_DOSSIERS_A_RADIER", "NombreARadier"), ("NDILIND_DATE_LAST_RELANCE", "DerniereRelanceLe"),
            ("NDILIND_DATE_LAST_INJONCTION", "DerniereInjonctionLe"), ("NDILIND_DATE_LAST_RADIATION", "DerniereRadiationLe")
        ]) { Liens = ["NatureDiligence"] },
        new("DILIGENCE_RCS_PARAMETRE", "ParametreDiligence", "DLGPA_ID_DLGPA",
        [
            ("DLGPA_ID_DLGPA", "Id"), ("DLGPA_EDITIONS_DIFFEREES", "AEditionsDifferees"), ("DLGPA_NON_DISTRIBUE", "NonDistribue"),
            ("DLGPA_ASTREINTE", "AAstreinte"), ("DLGPA_TAUX_ASTREINTE", "TauxAstreinte"), ("DLGPA_NPAI", "Npai"),
            ("DLGPA_RETRAIT_ROLE", "RetraitRole"), ("DLGPA_RETRAIT_ROLE_MENTION_NPAI", "RetraitRoleMentionNpai"),
            ("DLGPA_RETRAIT_ROLE_MENTION_DEPOT", "RetraitRoleMentionDepot"), ("DLGPA_RETRAIT_ROLE_ORDO_NPAI", "RetraitRoleOrdonnanceNpai"),
            ("DLGPA_RETRAIT_ROLE_ORDO_DEPOT", "RetraitRoleOrdonnanceDepot"), ("DLGPA_TARIFER", "EstTarifee")
        ]) { Conversions = new() { ["DLGPA_TAUX_ASTREINTE"] = Conversion.EnType("decimal(38,12)") } },
        new("DILIGENCE_RCS", "Diligence", "DLGRC_ID_DLGRC",
        [
            ("DLGRC_ID_DLGRC", "Id"), ("DLGRC_ID_ACTRC", "IdActionRcs"), ("DLGRC_ORIGINE_INFO", "OrigineInformation"),
            ("DLGRC_NATURE_DILIGENCE", "NatureDiligence"), ("DLGRC_MOTIF_DILIGENCE", "MotifDiligence"),
            ("DLGRC_ETAT_DILIGENCE", "EtatDiligence"), ("DLGRC_ETAT_RELANCE", "EtatRelance"),
            ("DLGRC_DATE_REGULARISATION", "DateRegularisation"), ("DLGRC_TEXTE_DILIGENCE", "TexteDiligence"),
            ("DLGRC_TEXTE_FINAL", "TexteFinal"), ("DLGRC_ETAT_EDI", "EtatEdi"), ("DLGRC_DATE_EDI", "DateEdi"),
            ("DLGRC_NUMERO_ENVOI", "NumeroEnvoi"), ("DLGRC_ID_DLGPA", "IdParametreDiligence"), ("DLGRC_VALEUR_ATTENDUE", "ValeurAttendue")
        ]) { Liens = ["IdParametreDiligence"] },
        new("RELANCE_RCS", "Relance", "RLCRC_ID_RLCRC",
        [
            ("RLCRC_ID_RLCRC", "Id"), ("RLCRC_ID_DLGRC", "IdDiligence"), ("RLCRC_NUM_ORDRE", "NumeroOrdre"), ("RLCRC_AUTEUR", "Auteur"),
            ("RLCRC_INTERVENANT", "Intervenant"), ("RLCRC_DATE_RELANCE", "DateRelance"), ("RLCRC_TYPE_RELANCE", "TypeRelance"),
            ("RLCRC_DATE_LIMITE", "DateLimite"), ("RLCRC_TEXTE_RELANCE", "TexteRelance"), ("RLCRC_FACTURE", "EstFacturee"),
            ("RLCRC_ID_INSTN", "IdInstance"), ("RLCRC_TYPE_DOC", "TypeDocument"), ("RLCRC_LOGIN_FORCAGE", "LoginForcage"),
            ("RLCRC_DATE_FORCAGE", "ForceeLe")
        ]) { Liens = ["IdDiligence"] },
        new("DILIGENCE_RCS_EXCLUE", "DiligenceExclue", "DLGEX_ID_DLGEX",
        [
            ("DLGEX_ID_DLGEX", "Id"), ("DLGEX_ID_DSRCS", "IdDossier"), ("DLGEX_ID_EXRCC", "IdExercice"),
            ("DLGEX_NATURE_DILIGENCE", "NatureDiligence"), ("DLGEX_DATE_EXCLUSION", "ExclueLe"), ("DLGEX_ID_UTIL", "IdUtilisateur"),
            ("DLGEX_VALEUR_EXISTANTE", "ValeurExistante"), ("DLGEX_VALEUR_ATTENDUE", "ValeurAttendue"),
            ("DLGEX_INFOS_COURRIER", "InformationsCourrier")
        ]),
        new("ETAT_DILIGENCE", "EtatDiligence", "R_ETATDILIGE_VALEUR",
        [
            ("R_ETATDILIGE_VALEUR", "Code"), ("R_ETATDILIGE_LIBELLE_ECRAN", "LibelleEcran"), ("R_ETATDILIGE_ISO", "CodeIso"),
            ("R_ETATDILIGE_SYNONYME", "Synonyme"), ("R_ETATDILIGE_AMITEL", "SynonymeAmitel"), ("R_ETATDILIGE_AGORA", "SynonymeAgora"),
            ("R_ETATDILIGE_GAGI", "SynonymeGagi"), ("R_ETATDILIGE_PARIS", "SynonymeParis"),
            ("R_ETATDILIGE_REC_FREQEXPERT", "ReceptionFrequenceExpert"), ("R_ETATDILIGE_REC_AUTH", "ReceptionAutorisation"),
            ("R_ETATDILIGE_REC_STOP", "ReceptionArret"), ("R_ETATDILIGE_REC_NIV", "ReceptionNiveau"),
            ("R_ETATDILIGE_EMI_FREQEXPERT", "EmissionFrequenceExpert"), ("R_ETATDILIGE_EMI_AUTH", "EmissionAutorisation"),
            ("R_ETATDILIGE_EMI_STOP", "EmissionArret"), ("R_ETATDILIGE_ABREGE_EDIT", "EditionAbregee"),
            ("R_ETATDILIGE_SIMPLIFIE_EDIT", "EditionSimplifiee"), ("R_ETATDILIGE_DEVELOPPE_EDIT", "EditionDeveloppee"),
            ("R_ETATDILIGE_EXHAUSTIF_EDIT", "EditionExhaustive"), ("R_ETATDILIGE_UTILISABLE_SAISIE", "EstUtilisableEnSaisie")
        ]),
        new("ETAT_RELANCE", "EtatRelance", "R_ETATRELANC_VALEUR",
        [
            ("R_ETATRELANC_VALEUR", "Code"), ("R_ETATRELANC_LIBELLE_ECRAN", "LibelleEcran"), ("R_ETATRELANC_ISO", "CodeIso"),
            ("R_ETATRELANC_SYNONYME", "Synonyme"), ("R_ETATRELANC_REC_FREQEXPERT", "ReceptionFrequenceExpert"),
            ("R_ETATRELANC_REC_AUTH", "ReceptionAutorisation"), ("R_ETATRELANC_REC_STOP", "ReceptionArret"),
            ("R_ETATRELANC_REC_NIV", "ReceptionNiveau"), ("R_ETATRELANC_EMI_FREQEXPERT", "EmissionFrequenceExpert"),
            ("R_ETATRELANC_EMI_AUTH", "EmissionAutorisation"), ("R_ETATRELANC_EMI_STOP", "EmissionArret"),
            ("R_ETATRELANC_ABREGE_EDIT", "EditionAbregee"), ("R_ETATRELANC_SIMPLIFIE_EDIT", "EditionSimplifiee"),
            ("R_ETATRELANC_DEVELOPPE_EDIT", "EditionDeveloppee"), ("R_ETATRELANC_EXHAUSTIF_EDIT", "EditionExhaustive"),
            ("R_ETATRELANC_UTILISABLE_SAISIE", "EstUtilisableEnSaisie")
        ]),
        new("TYPE_RELANCE", "TypeRelance", "R_TYPERELANC_VALEUR",
        [
            ("R_TYPERELANC_VALEUR", "Code"), ("R_TYPERELANC_LIBELLE_ECRAN", "LibelleEcran"), ("R_TYPERELANC_ISO", "CodeIso"),
            ("R_TYPERELANC_SYNONYME", "Synonyme"), ("R_TYPERELANC_REC_FREQEXPERT", "ReceptionFrequenceExpert"),
            ("R_TYPERELANC_REC_AUTH", "ReceptionAutorisation"), ("R_TYPERELANC_REC_STOP", "ReceptionArret"),
            ("R_TYPERELANC_REC_NIV", "ReceptionNiveau"), ("R_TYPERELANC_EMI_FREQEXPERT", "EmissionFrequenceExpert"),
            ("R_TYPERELANC_EMI_AUTH", "EmissionAutorisation"), ("R_TYPERELANC_EMI_STOP", "EmissionArret"),
            ("R_TYPERELANC_ABREGE_EDIT", "EditionAbregee"), ("R_TYPERELANC_SIMPLIFIE_EDIT", "EditionSimplifiee"),
            ("R_TYPERELANC_DEVELOPPE_EDIT", "EditionDeveloppee"), ("R_TYPERELANC_EXHAUSTIF_EDIT", "EditionExhaustive"),
            ("R_TYPERELANC_UTILISABLE_SAISIE", "EstUtilisableEnSaisie")
        ]),
        new("MOTIF_DILIGENCE", "MotifDiligence", "R_MOTIFDILIG_VALEUR",
        [
            ("R_MOTIFDILIG_VALEUR", "Code"), ("R_MOTIFDILIG_LIBELLE_ECRAN", "LibelleEcran"), ("R_MOTIFDILIG_ISO", "CodeIso"),
            ("R_MOTIFDILIG_SYNONYME", "Synonyme"), ("R_MOTIFDILIG_AMITEL", "SynonymeAmitel"), ("R_MOTIFDILIG_AGORA", "SynonymeAgora"),
            ("R_MOTIFDILIG_GAGI", "SynonymeGagi"), ("R_MOTIFDILIG_PARIS", "SynonymeParis"),
            ("R_MOTIFDILIG_REC_FREQEXPERT", "ReceptionFrequenceExpert"), ("R_MOTIFDILIG_REC_AUTH", "ReceptionAutorisation"),
            ("R_MOTIFDILIG_REC_STOP", "ReceptionArret"), ("R_MOTIFDILIG_REC_NIV", "ReceptionNiveau"),
            ("R_MOTIFDILIG_EMI_FREQEXPERT", "EmissionFrequenceExpert"), ("R_MOTIFDILIG_EMI_AUTH", "EmissionAutorisation"),
            ("R_MOTIFDILIG_EMI_STOP", "EmissionArret"), ("R_MOTIFDILIG_AIDE_LIGNE", "AideEnLigne"), ("R_MOTIFDILIG_CONSIGNES", "Consignes"),
            ("R_MOTIFDILIG_TEXTES_LEGAUX", "TextesLegaux"), ("R_MOTIFDILIG_ABREGE_EDIT", "EditionAbregee"),
            ("R_MOTIFDILIG_SIMPLIFIE_EDIT", "EditionSimplifiee"), ("R_MOTIFDILIG_DEVELOPPE_EDIT", "EditionDeveloppee"),
            ("R_MOTIFDILIG_EXHAUSTIF_EDIT", "EditionExhaustive"), ("R_MOTIFDILIG_GENRE", "EstMasculin"),
            ("R_MOTIFDILIG_NOMBRE", "EstSingulier"), ("R_MOTIFDILIG_DATE_CREATION", "CreeLe"),
            ("R_MOTIFDILIG_AUTEUR_CREATION", "CreePar"), ("R_MOTIFDILIG_DATE_MODIF", "ModifieLe"),
            ("R_MOTIFDILIG_AUTEUR_MODIF", "ModifiePar"), ("R_MOTIFDILIG_DATE_DESACTIVATIO", "DesactiveLe"), ("R_MOTIFDILIG_ETAT", "Etat"),
            ("R_MOTIFDILIG_UTILISABLE_SAISIE", "EstUtilisableEnSaisie")
        ]),
    ];
}
