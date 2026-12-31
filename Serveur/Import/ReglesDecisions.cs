namespace RigV3.Serveur.Import;

/// <summary>
/// LES PARTIES, LES DEMANDES ET LES DECISIONS D'UNE INSTANCE (lot 31 du plan-ed72ac5b, 31/12/2026). Base/migrations/PCOL-010 et suivantes ; modele-cible.md § 4.8 ;
/// mesures et decisions : docs/reconstruction/modele-v3/instances.md § 6. Leurs cartes entrent dans <see cref="Instances.Tables"/> : elles sont du meme domaine.
/// </summary>
internal static class Decisions
{
    private const string SansLecteur = "aucun ecran ni aucune requete ne la lit", Vide = "vide partout dans RIG_DEV";

    /// <summary>Une liste de RIG v2 a la forme unique : ses six colonnes communes, puis celles qui ne sont qu'a elle.</summary>
    internal static Audiences.Table Liste(string v2, string v3, string prefixe, CodesHorsListe horsListe, (string V2, string V3)[] aElle, params (string Raison, string Colonnes)[] ecartees)
        => new(v2, v3, prefixe + "VALEUR",
        [
            (prefixe + "VALEUR", "Code"), (prefixe + "LIBELLE_ECRAN", "Libelle"), (prefixe + "ABREGE_EDIT", "LibelleAbrege"), (prefixe + "SIMPLIFIE_EDIT", "LibelleEdition"),
            (prefixe + "DEVELOPPE_EDIT", "LibelleDeveloppe"), (prefixe + "UTILISABLE_SAISIE", "EstActif"), .. aElle.Select(c => (prefixe + c.V2, c.V3)),
        ])
        {
            EstListe = true, HorsListe = horsListe,
            Ecartees = EcartsDeListe.Ecarter(prefixe,
            [
                (EcartsDeListe.AncienCode, (aElle.Any(c => c.V2 == "SYNONYME") ? "" : "SYNONYME ") + "ISO SYNO_AMITEL SYNO_AGORA SYNO_GAGI SYNO_PARIS"),
                (EcartsDeListe.Suivi, "DATE_CREATION AUTEUR_CREATION DATE_MODIF AUTEUR_MODIF DATE_DESACTIVATION ETAT"),
                (EcartsDeListe.AideSaisie, "AIDE_LIGNE CONSIGNES " + (v2 == "CODE_REPONSE" ? "TEXTE_LEGAUX" : "TEXTES_LEGAUX")),
                (EcartsDeListe.FormeEdition, "EXHAUSTIF_EDIT GENRE NOMBRE"),
                .. ecartees,
            ]),
        };

    internal static CodesHorsListe Nommes(params (string Table, string Colonne)[] sources) => new([.. sources.Select(s => new CodePorte(s.Table, s.Colonne, $"{s.Colonne} <> ''"))]);

    private static readonly Audiences.Table QualitePartie = Liste("QUALIF_PARTIE", "QualitePartie", "R_QUALIFPART_", Nommes(("PARTIE", "PRT_QUALIF_PARTIE")), [],
        (EcartsDeListe.AncienCode, "SYNO_DEDAL"), ("le camp de la partie : l'application le lit a la premiere lettre du code", "DEMANDEUR DEFENDEUR INTERVENANT"));

    private static readonly Audiences.Table NatureParticuliere = Liste("NAT_AFF_PART", "NatureParticuliere", "R_NATAFFPART_",
        Nommes(("INSTANCE", "INSTN_NAT_AFF_PART"), ("CODE_AFFAIRE", "R_CODEAFFAIR_NAT_AFF_PART")), []);

    private static readonly Audiences.Table SensDecision = Liste("SENS_GENERAL", "SensDecision", "R_SENSGENERA_",
        Nommes(("DECISION_JUDICIAIRE", "DCJDC_SENS_GENERAL"), ("CHEF_DECISION", "CHDCS_SENS_GENERAL"), ("VOIE_RECOURS", "VRCRS_SENS_GENERAL"), ("PROCEDURE_JUGE_RCS", "PRJRC_SENS_GENERAL")), [],
        ("reglages de la redaction automatique de RIG v2 (motif et dispositif tout prets, effet sur les chefs), que la V3 n'a pas", "MOTIF_GENE DISPO_UNIQUE EFFET_SUR_CHEFS ACCEPTE"));

    private static readonly Audiences.Table TypeChef = Liste("CODE_CHEF", "TypeChef", "R_CODECHEF_", Nommes(("CHEF_DEMANDE", "CHFDM_CODE_CHEF")), [("TEXTE_DEMANDE", "TexteDemande")],
        (EcartsDeListe.AncienCode, "SYNO_DEDAL"),
        ("motifs et dispositifs tout prets de la redaction automatique de RIG v2, un par sens de la decision : la redaction de la V3 a ses modeles",
            "MOTIF_ACCTT MOTIF_REJTT MOTIF_ACCRD MOTIF_ACPAR MOTIF_REJIT MOTIF_REJNC MOTIF_SENS_ABSENT MOTIF_ACDI DISPO_ACCTT DISPO_REJTT DISPO_ACCRD DISPO_ACPAR DISPO_REJIT DISPO_REJNC DISPO_SENS_ABSENT DISPO_ACDI"),
        ("cases du calcul des injonctions et du registre : " + SansLecteur, "RCS CALCUL_IP"));

    private static readonly Audiences.Table ModeDelivrance = Liste("DELIVRANCE", "ModeDelivrance", "R_DELIVRANCE_", Nommes(("INSTANCE", "INSTN_DELIVRANCE"), ("PARTIE", "PRT_DELIVRANCE")),
        [("INFOGREFFE", "CodeInfogreffe")], (Vide, "TEXTE_DEFAUT"));

    private static readonly Audiences.Table TypeRecours = Liste("TYPE_RECOURS", "TypeRecours", "R_TYPERECOUR_", Nommes(("VOIE_RECOURS", "VRCRS_TYPE_RECOURS")),
        [("SYNONYME", "Synonyme"), ("CNG_RUBRIQUE", "RubriqueCng"), ("CODE_EVE_PRO_CREA", "TypeEvenement")]) with
        {
            Liens = ["TypeEvenement"], Conversions = new() { ["R_TYPERECOUR_CODE_EVE_PRO_CREA"] = Conversion.VideEnNull },
        };

    private static readonly Audiences.Table AvantDireDroit = Liste("AVANT_DIRE_DROIT", "AvantDireDroit", "R_AVANTDIRED_",
        Nommes(("DECISION_JUDICIAIRE", "DCJDC_AVANT_DIRE_DROIT"), ("TYPE_DECISION", "R_TYPEDECISI_AVANT_DIRE_DROIT")), []);

    private static readonly Audiences.Table Contradictoire = Liste("CONTRADICTOIRE", "Contradictoire", "R_CONTRADICT_",
        Nommes(("DECISION_JUDICIAIRE", "DCJDC_CONTRADICTOIRE"), ("TYPE_DECISION", "R_TYPEDECISI_CONTRADICTOIRE")), []);

    // La seule des dix qui n'a ni forme abregee ni forme d'edition dans RIG v2.
    private static readonly Audiences.Table ExecutionProvisoire = new("EXECUTION_PROVISOIRE", "ExecutionProvisoire", "R_EXECUTIONP_VALEUR",
    [
        ("R_EXECUTIONP_VALEUR", "Code"), ("R_EXECUTIONP_LIBELLE_ECRAN", "Libelle"), ("R_EXECUTIONP_DEVELOPPE_EDIT", "LibelleDeveloppe"), ("R_EXECUTIONP_UTILISABLE_SAISIE", "EstActif")
    ])
    {
        EstListe = true, HorsListe = Nommes(("DECISION_JUDICIAIRE", "DCJDC_EXECUTION_PROVISOIRE")), Ecartees = EcartsDeListe.Ecarter("R_EXECUTIONP_", (EcartsDeListe.AncienCode, "SYNONYME")),
    };

    private static readonly Audiences.Table TypeReponse = Liste("CODE_REPONSE", "TypeReponse", "R_CODEREPONS_", Nommes(("REPONSE_DEFENDEUR", "RPNDF_CODE_REPONSE")), [("TEXTE_REPONSE", "TexteReponse")]);

    private static readonly Audiences.Table Note = new("NOTE_PROCEDURE", "Note", "NTPRC_ID_NTPRC",
    [
        ("NTPRC_ID_NTPRC", "Id"), ("NTPRC_ID_INSTN", "IdInstance"), ("NTPRC_ID_PRCLL", "IdProcedure"), ("NTPRC_ID_PREVE", "IdPrevention"), ("NTPRC_NUM_ORDRE", "NumeroOrdre"),
        ("NTPRC_DATE", "DateNote"), ("NTPRC_TEXTE_NOTE", "Texte"), ("NTPRC_ORIGINE_NOTE", "Origine")
    ])
    {
        Liens = ["IdInstance", "IdProcedure", "IdPrevention"],
        // Cinq notes sur 199 597 portent une heure, que personne ne lit.
        Conversions = new() { ["NTPRC_DATE"] = Conversion.JourSeul },
        Ecartees = EcartsDeListe.Ecarter("NTPRC_", ("case « diffusable », jamais cochee : " + SansLecteur, "DIFFUSABLE"), (Vide, "ID_DCJDC")),
    };

    private static readonly Audiences.Table ReponseDefendeur = new("REPONSE_DEFENDEUR", "ReponseDefendeur", "RPNDF_ID_RPNDF",
    [
        ("RPNDF_ID_RPNDF", "Id"), ("RPNDF_ID_INSTN", "IdInstance"), ("RPNDF_CODE_REPONSE", "TypeReponse"), ("RPNDF_ARGUMENT_DEFENSE", "Argumentation")
    ])
    {
        Liens = ["IdInstance", "TypeReponse"], Conversions = new() { ["RPNDF_CODE_REPONSE"] = Conversion.VideEnNull },
    };


    private static readonly Audiences.Table ChefDemande = new("CHEF_DEMANDE", "ChefDemande", "CHFDM_ID_CHFDM",
    [
        ("CHFDM_ID_CHFDM", "Id"), ("CHFDM_ID_INSTN", "IdInstance"), ("CHFDM_NUM_ORDRE", "NumeroOrdre"), ("CHFDM_CODE_CHEF", "TypeChef"), ("CHFDM_SOMME", "Montant"),
        ("CHFDM_SOMME_1", "MontantSecond"), ("CHFDM_DATE_1", "DateDebut"), ("CHFDM_DATE_2", "DateFin"), ("CHFDM_TYPE_INTERET", "TypeInteret"), ("CHFDM_TAUX_INTERET", "TauxInteret"),
        ("CHFDM_TEXTE_LIBRE", "Precisions"), ("CHFDM_TEXTE_DEMANDE", "TexteDemande")
    ])
    {
        Liens = ["IdInstance", "TypeChef"], Sommes = ["Montant", "MontantSecond"],
        Ecartees = EcartsDeListe.Ecarter("CHFDM_", ("toujours l'euro", "MONNAIE"), ("reprises d'un ancien logiciel : " + SansLecteur, "NUM_RC NOM_MDJ_PC"), (Vide, "CAUSE_CREANCE JUSTIFICATIF")),
    };

    private static readonly Audiences.Table ChefDecision = new("CHEF_DECISION", "ChefDecision", "CHDCS_ID_CHFDC",
    [
        ("CHDCS_ID_CHFDC", "Id"), ("CHDCS_ID_CHFDM", "IdChefDemande"), ("CHDCS_SENS_GENERAL", "SensDecision"), ("CHDCS_SOMME", "Montant"), ("CHDCS_DATE_1", "DateDebut"),
        ("CHDCS_DATE_2", "DateFin"), ("CHDCS_TYPE_INTERET", "TypeInteret"), ("CHDCS_TAUX_INTERET", "TauxInteret"), ("CHDCS_TEXTE_LIBRE", "Precisions"),
        ("CHDCS_TEXTE_MOTIF", "TexteMotif"), ("CHDCS_TEXTE_DISPOSITIF", "TexteDispositif")
    ])
    {
        Liens = ["IdChefDemande", "SensDecision"], Sommes = ["Montant"], Conversions = new() { ["CHDCS_SENS_GENERAL"] = Conversion.VideEnNull },
        Ecartees = EcartsDeListe.Ecarter("CHDCS_", ("toujours l'euro", "MONNAIE"), (SansLecteur, "DQ SOMME_1")),
    };

    // 446 662 decisions, 418 707 datees, aucune heure. Les 635 « contradictoire » et « ressort » a blanc ne sont pas des codes.
    private static readonly Audiences.Table Decision = new("DECISION_JUDICIAIRE", "Decision", "DCJDC_ID_DCJDC",
    [
        ("DCJDC_ID_DCJDC", "Id"), ("DCJDC_NUMERO_SOURCE", "NumeroSource"), ("DCJDC_ID_INSTN", "IdInstance"), ("DCJDC_NUM_ORDRE", "NumeroOrdre"), ("DCJDC_NUM_REPERTOIRE", "NumeroRepertoire"),
        ("DCJDC_TYPE_DECISION", "TypeDecision"), ("DCJDC_CAT_DECISION", "Categorie"), ("DCJDC_DATE_PREVUE", "DatePrevue"), ("DCJDC_DATE", "DateDecision"),
        ("DCJDC_ID_APPAF_DELIBERER", "IdAppelDelibere"), ("DCJDC_ID_APPAF_PRONONCER", "IdAppelPrononce"), ("DCJDC_ID_JUG", "IdJuge"), ("DCJDC_ID_GRASS", "IdGreffierAssermente"),
        ("DCJDC_SENS_GENERAL", "SensDecision"), ("DCJDC_AVANT_DIRE_DROIT", "AvantDireDroit"), ("DCJDC_CONTRADICTOIRE", "Contradictoire"), ("DCJDC_RESSORT", "Ressort"),
        ("DCJDC_EXECUTION_PROVISOIRE", "ExecutionProvisoire"), ("DCJDC_DECISION_PUBLIQUE", "EstPublique"), ("DCJDC_DEBAT_PUBLIC", "EstDebatPublic"),
        ("DCJDC_ETAT_REDACTION", "EtatRedaction"), ("DCJDC_ETAT_STABILITE", "EtatStabilite"), ("DCJDC_ETAT_DIFFUSION", "EtatDiffusion"), ("DCJDC_LOCALISATION", "Localisation"),
        ("DCJDC_NB_COPIE_FACT_INTERV", "NombreCopies"), ("DCJDC_COPIE_EXECUTOIRE_DEMANDEUR", "ACopieExecutoireDemandeur"), ("DCJDC_AVEC_PIECE_NUMERISE", "APieceNumerisee"),
        ("DCJDC_NATURE_DOC_GED", "NaturePiece"), ("DCJDC_TYPE_DEPOSANT_GED", "TypeDeposant"), ("DCJDC_ID_DEPOSANT_GED", "IdDeposant"), ("DCJDC_NOM_DEPOSANT_GED", "NomDeposant")
    ])
    {
        Liens = ["IdInstance", "TypeDecision", "IdAppelDelibere", "IdAppelPrononce", "IdJuge", "IdGreffierAssermente", "SensDecision", "AvantDireDroit", "Contradictoire", "ExecutionProvisoire"],
        Visees = new() { ["IdJuge"] = "JUGE" }, Numeros = ["NumeroRepertoire"],
        Conversions = new()
        {
            ["DCJDC_TYPE_DECISION"] = Conversion.VideEnNull, ["DCJDC_SENS_GENERAL"] = Conversion.VideEnNull, ["DCJDC_AVANT_DIRE_DROIT"] = Conversion.VideEnNull,
            ["DCJDC_CONTRADICTOIRE"] = Conversion.VideEnNull, ["DCJDC_RESSORT"] = Conversion.VideEnNull,
        },
        Ecartees = EcartsDeListe.Ecarter("DCJDC_",
            ("la meme valeur partout", "ETAT_VALIDITE POST_DECISION"),
            ("l'application l'ecrivait sans jamais la lire", "ETAT_ARCHIVAGE MODE_ARCHIVAGE REDIGEE_GREFFE"),
            ("sept minutes en portent un : " + SansLecteur, "DETENTEUR"), (Vide, "JURIDICTION_EXTERIEURE")),
    };

    // L'heure est gardee : elle range deux annotations du meme jour.
    private static readonly Audiences.Table Annotation = new("ANNOTATION", "Annotation", "ANNOT_ID_ANNOT",
    [
        ("ANNOT_ID_ANNOT", "Id"), ("ANNOT_ID_DCJDC", "IdDecision"), ("ANNOT_DATE", "AnnoteeLe"), ("ANNOT_TEXTE", "Texte"), ("ANNOT_TYPE_ANNOTATION", "Nature")
    ])
    {
        Liens = ["IdDecision"], Ecartees = EcartsDeListe.Ecarter("ANNOT_", ("case « ajoutee a la main sur la minute » : " + SansLecteur, "AJOUT_MANUEL_MINUTE")),
    };

    private static readonly Audiences.Table DestinataireDecision = new("DESTINATAIRE_DIVERS", "DestinataireDecision", "DTDIV_ID_DTDIV",
    [
        ("DTDIV_ID_DTDIV", "Id"), ("DTDIV_ID_DCJDC", "IdDecision"), ("DTDIV_TYPE", "Nature"), ("DTDIV_DESIGNATION", "Designation"), ("DTDIV_BLOC_ADRESSE", "BlocAdresse"),
        ("DTDIV_EDITION_JUGEMENT", "PresenceJugement")
    ])
    {
        Liens = ["IdDecision"], Conversions = new() { ["DTDIV_TYPE"] = Conversion.VideEnNull },
    };

    private static readonly Audiences.Table VoieRecours = new("VOIE_RECOURS", "VoieRecours", "VRCRS_ID_VRCRS",
    [
        ("VRCRS_ID_VRCRS", "Id"), ("VRCRS_NUMERO_SOURCE_VR", "NumeroSource"), ("VRCRS_ID_DCJDC", "IdDecision"), ("VRCRS_NUM_ORDRE", "NumeroOrdre"), ("VRCRS_TYPE_RECOURS", "TypeRecours"),
        ("VRCRS_CODE_ACTE_PROCE", "TypeActeProcedure"), ("VRCRS_DATE_ACTE", "DateActe"), ("VRCRS_AUTEUR_ACTE", "AuteurActe"), ("VRCRS_TEXTE_ACTE", "TexteActe"),
        ("VRCRS_QUALIF_JURIDICTION", "QualiteJuridiction"), ("VRCRS_JURIDICTION_EXTERIEURE", "Juridiction"), ("VRCRS_DATE_RECEPTION", "DateReception"), ("VRCRS_DATE_ENVOI", "DateEnvoi"),
        ("VRCRS_DATE_DECISION", "DateDecision"), ("VRCRS_SENS_GENERAL", "SensDecision"), ("VRCRS_TEXTE_RECOURS", "TexteRecours")
    ])
    {
        Liens = ["IdDecision", "TypeRecours", "TypeActeProcedure", "QualiteJuridiction", "Juridiction", "SensDecision"],
        Conversions = new()
        {
            ["VRCRS_CODE_ACTE_PROCE"] = Conversion.VideEnNull, ["VRCRS_JURIDICTION_EXTERIEURE"] = Conversion.VideEnNull, ["VRCRS_QUALIF_JURIDICTION"] = Conversion.VideEnNull, ["VRCRS_SENS_GENERAL"] = Conversion.VideEnNull,
        },
        Ecartees = EcartsDeListe.Ecarter("VRCRS_", (Vide, "NUM_REPERTOIRE ETAT_RECOURS_X")),
    };

    /// <summary>Les listes : l'instance, son type et le type de decision en nomment les codes.</summary>
    public static readonly Audiences.Table[] Listes = [QualitePartie, NatureParticuliere, SensDecision, TypeChef, ModeDelivrance, TypeRecours, AvantDireDroit, Contradictoire, ExecutionProvisoire, TypeReponse];

    /// <summary>Ce qui vise une instance.</summary>
    public static readonly Audiences.Table[] DeLInstance = [Note, ReponseDefendeur, ChefDemande, ChefDecision, Decision, Annotation, DestinataireDecision, VoieRecours];
}
