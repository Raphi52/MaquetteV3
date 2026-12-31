namespace RigV3.Serveur.Import;

/// <summary>
/// LES INSTANCES, CEUX QUI Y SIEGENT ET LEURS CODES (lot 21 du plan-ed72ac5b, 30/12/2026). Base/migrations/PCOL-008_codes-des-instances.sql et PCOL-009_instances.sql ; modele-cible.md § 4.8 ;
/// mesures et decisions : docs/reconstruction/modele-v3/instances.md.
///
/// Mesure sur RIG_DEV entier le 30/12/2026 (lecture seule) : 495 005 instances, toutes d'une affaire, aucun lien orphelin ; 9 456 compositions et 25 836 sieges. L'instance garde l'identifiant
/// de la V2 : ses parties, ses decisions et ses mesures, encore en v2 pour partie (lots 22 et 31), la visent par lui.
/// </summary>
public sealed class ReglesInstances : IReglesImport
{
    public string Domaine => Audiences.Schema;

    public IEnumerable<TableImport> Tables => Instances.Tables.Select(t => t.Regle());
}

/// <summary>Les cartes des instances, de leurs compositions et de leurs codes : l'import, et le SQL de RIG v2 range en donnee, qui y retrouve leurs noms.</summary>
public static class Instances
{
    private const string Vide = "vide partout dans RIG_DEV";

    /// <summary>Le nom V3 d'une colonne V2 de ces tables (« INSTN_NUM_ROLE » -> « NumeroRole ») : pour un code qui la nomme par morceaux. Une colonne non reprise est une faute du code.</summary>
    public static string ColonneV3(string colonneV2)
        => Tables.Select(t => t.ColonneV3(colonneV2)).FirstOrDefault(c => c is not null)
           ?? throw new ArgumentException($"{colonneV2} n'est pas reprise par les cartes des instances.", nameof(colonneV2));

    private static readonly Audiences.Table TypeClassement = new("TYPE_CLASSEMENT", "TypeClassement", "R_TYPECLASSE_VALEUR",
    [
        ("R_TYPECLASSE_VALEUR", "Code"), ("R_TYPECLASSE_LIBELLE_ECRAN", "Libelle"), ("R_TYPECLASSE_ABREGE_EDIT", "LibelleAbrege"), ("R_TYPECLASSE_SIMPLIFIE_EDIT", "LibelleEdition"),
        ("R_TYPECLASSE_DEVELOPPE_EDIT", "LibelleDeveloppe"), ("R_TYPECLASSE_UTILISABLE_SAISIE", "EstActif"), ("R_TYPECLASSE_PRONONCE", "EstPrononce"),
        ("R_TYPECLASSE_AUD_CALENDRIER", "EstDeCalendrier")
    ])
    {
        EstListe = true,
        HorsListe = new(
        [
            new("APPEL_AFFAIRE", "APPAF_TYPE_CLASSEMENT", "APPAF_TYPE_CLASSEMENT <> ''"), new("CODE_AFFAIRE", "R_CODEAFFAIR_TYPE_CLASSEMENT", "R_CODEAFFAIR_TYPE_CLASSEMENT <> ''"),
            new("CODE_PLUMITIF", "R_CODEPLUMIT_TYPE_CLASSEMENT", "R_CODEPLUMIT_TYPE_CLASSEMENT <> ''"), .. Preventions.Classements,
        ]),
        Ecartees = EcartsDeListe.Ecarter("R_TYPECLASSE_",
            (EcartsDeListe.AncienCode, "SYNONYME ISO SYNO_AMITEL SYNO_AGORA SYNO_GAGI SYNO_PARIS SYNO_DEDAL"),
            (EcartsDeListe.Partenaire, "TOP_EXPERIAN DATE_EXPERIAN"),
            (EcartsDeListe.Suivi, "DATE_CREATION AUTEUR_CREATION DATE_MODIF AUTEUR_MODIF DATE_DESACTIVATION ETAT"),
            (EcartsDeListe.AideSaisie, "AIDE_LIGNE CONSIGNES TEXTES_LEGAUX"),
            (EcartsDeListe.FormeEdition, "EXHAUSTIF_EDIT GENRE NOMBRE"),
            ("ce que RIG v2 cochait pour ses listes d'audience, que la V3 compose par requete", "LISTE_AVANT LISTE_APRES")),
    };

    private static readonly Audiences.Table NatureAffaire = new("NATURE_AFFAIRE", "NatureAffaire", "R_NATUREAFFA_VALEUR",
    [
        ("R_NATUREAFFA_VALEUR", "Code"), ("R_NATUREAFFA_LIBELLE_ECRAN", "Libelle"), ("R_NATUREAFFA_ABREGE_EDIT", "LibelleAbrege"), ("R_NATUREAFFA_SIMPLIFIE_EDIT", "LibelleEdition"),
        ("R_NATUREAFFA_DEVELOPPE_EDIT", "LibelleDeveloppe"), ("R_NATUREAFFA_UTILISABLE_SAISIE", "EstActif"), ("R_NATUREAFFA_ISO", "CodeIso"),
        ("R_NATUREAFFA_ORIGINE_ISO", "OrigineIso"), ("R_NATUREAFFA_SYNONYME", "Synonyme"), ("R_NATUREAFFA_INFOGREFFE_J29", "CodeInfogreffe"), ("R_NATUREAFFA_TYPE_WEB", "RubriqueWeb")
    ])
    {
        EstListe = true,
        HorsListe = new([new("INSTANCE", "INSTN_NATURE_AFFAIRE", "INSTN_NATURE_AFFAIRE <> ''"), new("CODE_AFFAIRE", "R_CODEAFFAIR_NATURE_AFF", "R_CODEAFFAIR_NATURE_AFF <> ''")]),
        Ecartees = EcartsDeListe.Ecarter("R_NATUREAFFA_",
            (EcartsDeListe.AncienCode, "SYNO_AMITEL SYNO_AGORA SYNO_GAGI SYNO_PARIS SYNO_DEDAL"),
            (EcartsDeListe.Partenaire, "TOP_EXPERIAN DATE_EXPERIAN"),
            (EcartsDeListe.Suivi, "DATE_CREATION AUTEUR_CREATION DATE_MODIF AUTEUR_MODIF DATE_DESACTIVATION ETAT"),
            (EcartsDeListe.AideSaisie, "AIDE_LIGNE CONSIGNES TEXTES_LEGAUX"),
            (EcartsDeListe.FormeEdition, "EXHAUSTIF_EDIT GENRE NOMBRE"),
            ("libelle du site internet : l'application n'en envoie que la rubrique", "LIBELLE_WEB")),
    };

    private static readonly Audiences.Table TypeDecision = new("TYPE_DECISION", "TypeDecision", "R_TYPEDECISI_VALEUR",
    [
        ("R_TYPEDECISI_VALEUR", "Code"), ("R_TYPEDECISI_LIBELLE_ECRAN", "Libelle"), ("R_TYPEDECISI_ABREGE_EDIT", "LibelleAbrege"), ("R_TYPEDECISI_SIMPLIFIE_EDIT", "LibelleEdition"),
        ("R_TYPEDECISI_DEVELOPPE_EDIT", "LibelleDeveloppe"), ("R_TYPEDECISI_EXHAUSTIF_EDIT", "LibelleExhaustif"), ("R_TYPEDECISI_UTILISABLE_SAISIE", "EstActif"), ("R_TYPEDECISI_NOM_DECISION", "NomDecision"),
        ("R_TYPEDECISI_ISO", "CodeIso"), ("R_TYPEDECISI_CNG_RUBRIQUE", "RubriqueCng"), ("R_TYPEDECISI_SYNONYME", "Synonyme"), ("R_TYPEDECISI_ACCEPTE", "EstAcceptee"),
        ("R_TYPEDECISI_AVANT_DIRE_DROIT", "AvantDireDroit"), ("R_TYPEDECISI_RESSORT", "Ressort"), ("R_TYPEDECISI_CONTRADICTOIRE", "Contradictoire"),
        ("R_TYPEDECISI_ADD_EXPERTISE", "AExpertise"), ("R_TYPEDECISI_SURSIS_STATUER", "EstSursisStatuer"), ("R_TYPEDECISI_DECISION_AVEC_REDACTION", "ARedaction"),
        ("R_TYPEDECISI_DECISION_PUBLIQUE", "EstPublique"), ("R_TYPEDECISI_DEBAT_PUBLIC", "EstDebatPublic"), ("R_TYPEDECISI_CODE_EVE_PRO", "TypeEvenement"),
        ("R_TYPEDECISI_NUM_REPERTOIRE", "SerieRepertoire"), ("R_TYPEDECISI_TYPE_MESURE_LIE", "TypeMesure"), ("R_TYPEDECISI_CODE_MODELE_DOC", "ModeleDocument"),
        ("R_TYPEDECISI_PARAMETRE_EDITION", "ParametreEdition"), ("R_TYPEDECISI_TEXTE_LOI", "TexteLoi"), ("R_TYPEDECISI_SUPPLEMENT_GROSSE", "SupplementGrosse"),
        ("R_TYPEDECISI_SUPPLEMENT_COPIE", "SupplementCopie"), ("R_TYPEDECISI_SUPPLEMENT_EXPEDI", "SupplementExpedition"), ("R_TYPEDECISI_AVEC_PIECE_NUMERISE", "APieceNumerisee"),
        ("R_TYPEDECISI_COPIE_EXECUTOIRE_DEMANDEUR", "ACopieExecutoireDemandeur"),
        ("R_TYPEDECISI_NATURE_DOC_GED", "NaturePiece"), ("R_TYPEDECISI_TYPE_DEPOSANT_GED", "TypeDeposant"), ("R_TYPEDECISI_NOM_DEPOSANT_GED", "NomDeposant"),
        ("R_TYPEDECISI_TYPE_DECISION_COFFRE", "NaturePieceCoffre"), ("R_TYPEDECISI_DEST_COFFRE_FORT", "DestinatairesCoffre"), ("R_TYPEDECISI_DEST_COFFRE_FORT_NUMERISATION", "DestinatairesCoffreNumerisation"),
        ("R_TYPEDECISI_PARAMETRE_EDITION_CFEC", "ParametreEditionCoffre"), ("R_TYPEDECISI_TRIBUNAL_DIGITAL_NATURE_DOC", "NaturePieceTribunalDigital")
    ])
    {
        EstListe = true, Liens = ["TypeEvenement", "AvantDireDroit", "Contradictoire", "TypeMesure"],
        HorsListe = new(
        [
            new("CODE_AFFAIRE", "R_CODEAFFAIR_TYPE_DECISION", "R_CODEAFFAIR_TYPE_DECISION <> ''"), new("CODE_PLUMITIF", "R_CODEPLUMIT_TYPE_DECISION_CX", "R_CODEPLUMIT_TYPE_DECISION_CX <> ''"),
            new("CODE_PLUMITIF", "R_CODEPLUMIT_TYPE_DECISION_REF", "R_CODEPLUMIT_TYPE_DECISION_REF <> ''"), new("CODE_PLUMITIF", "R_CODEPLUMIT_TYPE_DECISION_PC", "R_CODEPLUMIT_TYPE_DECISION_PC <> ''"),
            new("PC_ETAT_DJ_EP", "PETDJ_TYPE_DECISION", "PETDJ_TYPE_DECISION <> ''"), new("PROCEDURE_JUGE_RCS", "PRJRC_TYPE_DECISION", "PRJRC_TYPE_DECISION <> ''"),
        ]),
        Conversions = new()
        {
            ["R_TYPEDECISI_CODE_EVE_PRO"] = Conversion.VideEnNull, ["R_TYPEDECISI_TYPE_MESURE_LIE"] = Conversion.VideEnNull
        },
        Ecartees = EcartsDeListe.Ecarter("R_TYPEDECISI_",
            (EcartsDeListe.AncienCode, "SYNO_AMITEL SYNO_AGORA SYNO_GAGI SYNO_PARIS SYNO_DEDAL"),
            (EcartsDeListe.Partenaire, "TOP_EXPERIAN DATE_EXPERIAN"),
            (EcartsDeListe.Suivi, "DATE_CREATION AUTEUR_CREATION DATE_MODIF AUTEUR_MODIF DATE_DESACTIVATION ETAT"),
            (EcartsDeListe.AideSaisie, "AIDE_LIGNE CONSIGNES TEXTES_LEGAUX"),
            (EcartsDeListe.FormeEdition, "GENRE NOMBRE"),
            ("reglages de la redaction de RIG v2 (tournure, juridiction, liens imposes, chefs lies) que la V3 n'a pas", "UTILISER_NOUS NOM_JURIDICTION LIER_AUDIENCE LIER_JUGE LIER_GREFFIER JUGE_COMMIS CODE_CHEF_LIE CODE_CHEF_OUI TYPE_DECISION_GEIDE")),
    };

    private static readonly Audiences.Table TypeAffaire = new("CODE_AFFAIRE", "TypeAffaire", "R_CODEAFFAIR_VALEUR",
    [
        ("R_CODEAFFAIR_VALEUR", "Code"), ("R_CODEAFFAIR_LIBELLE_ECRAN", "Libelle"), ("R_CODEAFFAIR_ABREGE_EDIT", "LibelleAbrege"), ("R_CODEAFFAIR_SIMPLIFIE_EDIT", "LibelleEdition"),
        ("R_CODEAFFAIR_DEVELOPPE_EDIT", "LibelleDeveloppe"), ("R_CODEAFFAIR_UTILISABLE_SAISIE", "EstActif"), ("R_CODEAFFAIR_TYPE_INSTANCE", "TypeInstance"),
        ("R_CODEAFFAIR_TYPE_NUM_ROLE", "SerieRole"), ("R_CODEAFFAIR_NUM_REPERTOIRE", "ANumeroRepertoire"), ("R_CODEAFFAIR_QUALIF_JURIDICTION", "QualiteJuridiction"),
        ("R_CODEAFFAIR_QUALIF_PROCEDURE", "QualiteProcedure"), ("R_CODEAFFAIR_NATURE_AFF", "NatureAffaire"), ("R_CODEAFFAIR_NATURE_AFF_PLUS", "EstAutreNatureAdmise"),
        ("R_CODEAFFAIR_NATURE_AFF_OUI", "NaturesAdmises"), ("R_CODEAFFAIR_NATURE_AFF_NON", "NaturesExclues"), ("R_CODEAFFAIR_NAT_AFF_PART", "NatureParticuliere"),
        ("R_CODEAFFAIR_CODE_ACTE_PRO", "TypeActeProcedure"), ("R_CODEAFFAIR_CODE_ACTE_PRO_PLUS", "EstAutreActeAdmis"), ("R_CODEAFFAIR_CODE_ACTE_PRO_OUI", "ActesAdmis"),
        ("R_CODEAFFAIR_CODE_ACTE_PRO_NON", "ActesExclus"), ("R_CODEAFFAIR_TYPE_CLASSEMENT", "TypeClassement"), ("R_CODEAFFAIR_TYPE_DECISION", "TypeDecision"),
        ("R_CODEAFFAIR_TYPE_DECISION_OUI", "DecisionsAdmises"), ("R_CODEAFFAIR_TYPE_DECISION_NON", "DecisionsExclues"), ("R_CODEAFFAIR_CODE_CHEF_OUI", "ChefsAdmis"),
        ("R_CODEAFFAIR_CODE_EVE_PRO_CREA", "EvenementsCreation"), ("R_CODEAFFAIR_CODE_EVE_RCS", "TypeEvenementRegistre"), ("R_CODEAFFAIR_OP_PC", "EstOrdonnanceProcedure"),
        ("R_CODEAFFAIR_DEFENDEUR_OBLIGATOIRE", "EstDefendeurObligatoire"), ("R_CODEAFFAIR_INFOGREFFE", "CodesInfogreffe"), ("R_CODEAFFAIR_TEXTES_LEGAUX", "TexteLoi")
    ])
    {
        EstListe = true, Liens = ["NatureAffaire", "NatureParticuliere", "TypeActeProcedure", "TypeClassement", "TypeDecision", "TypeEvenementRegistre", "QualiteJuridiction", "QualiteProcedure"],
        HorsListe = new([new("INSTANCE", "INSTN_CODE_AFFAIRE", "INSTN_CODE_AFFAIRE <> ''")]),
        Conversions = new()
        {
            ["R_CODEAFFAIR_NATURE_AFF"] = Conversion.VideEnNull, ["R_CODEAFFAIR_NAT_AFF_PART"] = Conversion.VideEnNull, ["R_CODEAFFAIR_CODE_ACTE_PRO"] = Conversion.VideEnNull, ["R_CODEAFFAIR_TYPE_CLASSEMENT"] = Conversion.VideEnNull,
            ["R_CODEAFFAIR_TYPE_DECISION"] = Conversion.VideEnNull, ["R_CODEAFFAIR_CODE_EVE_RCS"] = Conversion.VideEnNull,
            ["R_CODEAFFAIR_QUALIF_JURIDICTION"] = Conversion.VideEnNull, ["R_CODEAFFAIR_QUALIF_PROCEDURE"] = Conversion.VideEnNull
        },
        Ecartees = EcartsDeListe.Ecarter("R_CODEAFFAIR_",
            (EcartsDeListe.AncienCode, "SYNONYME ISO SYNO_AMITEL SYNO_AGORA SYNO_GAGI SYNO_PARIS"),
            (EcartsDeListe.Partenaire, "TOP_EXPERIAN DATE_EXPERIAN"),
            (EcartsDeListe.Suivi, "DATE_CREATION AUTEUR_CREATION DATE_MODIF AUTEUR_MODIF DATE_DESACTIVATION ETAT"),
            (EcartsDeListe.AideSaisie, "AIDE_LIGNE CONSIGNES"),
            (EcartsDeListe.FormeEdition, "EXHAUSTIF_EDIT GENRE NOMBRE"),
            ("reglages de l'enrolement de RIG v2 (avis au parquet, lien a la procedure, audience, chambre et cabinet proposes, etapes ouvertes) que l'enrolement de la V3 n'a pas", "COMMUNIC_PARQUET RELIER_PC AVEC_AUDIENCE ABREGE_DEMANDEUR CHAMBRE CODE_CABINET CODE_CHEF_LIE ETAPE_INTERVENANT_OUVERTE CREER_PC_ENROLEMENT AVIS_PROC")),
    };

    private static readonly Audiences.Table TypePlumitif = new("CODE_PLUMITIF", "TypePlumitif", "R_CODEPLUMIT_VALEUR",
    [
        ("R_CODEPLUMIT_VALEUR", "Code"), ("R_CODEPLUMIT_LIBELLE_ECRAN", "Libelle"), ("R_CODEPLUMIT_ABREGE_EDIT", "LibelleAbrege"), ("R_CODEPLUMIT_SIMPLIFIE_EDIT", "LibelleEdition"),
        ("R_CODEPLUMIT_DEVELOPPE_EDIT", "LibelleDeveloppe"), ("R_CODEPLUMIT_UTILISABLE_SAISIE", "EstActif"), ("R_CODEPLUMIT_RENVOI", "EstRenvoi"),
        ("R_CODEPLUMIT_DELIBERE", "EstDelibere"), ("R_CODEPLUMIT_DELIBERE_REPOUSSE", "EstDelibereRepousse"), ("R_CODEPLUMIT_PRONONCE", "EstPrononce"),
        ("R_CODEPLUMIT_CALENDRIER", "EstDeCalendrier"), ("R_CODEPLUMIT_AVEC_AUDIENCE", "SuiteAudience"), ("R_CODEPLUMIT_DELAI_AUD_CAB", "DelaiSemaines"),
        ("R_CODEPLUMIT_TYPE_AUD_CAB", "TypeAudience"), ("R_CODEPLUMIT_CHAMBRE", "Chambre"), ("R_CODEPLUMIT_TYPE_CLASSEMENT", "TypeClassement"),
        ("R_CODEPLUMIT_CODE_EVE_PRO", "TypeEvenement"), ("R_CODEPLUMIT_TYPE_DECISION_CX", "TypeDecisionContentieux"), ("R_CODEPLUMIT_TYPE_DECISION_REF", "TypeDecisionRefere"),
        ("R_CODEPLUMIT_TYPE_DECISION_PC", "TypeDecisionProcedure"), ("R_CODEPLUMIT_COMPATIBLE_CX", "EstCompatibleContentieux"), ("R_CODEPLUMIT_COMPATIBLE_REF", "EstCompatibleRefere"),
        ("R_CODEPLUMIT_COMPATIBLE_PC", "EstCompatibleProcedure"), ("R_CODEPLUMIT_COMPATIBLE_PRV", "EstCompatiblePrevention"),
        ("R_CODEPLUMIT_COMPATIBLE_JC", "EstCompatibleJugeCommissaire"), ("R_CODEPLUMIT_COMPATIBLE_OP", "EstCompatibleOrdonnance")
    ])
    {
        EstListe = true, Liens = ["TypeAudience", "TypeClassement", "TypeEvenement", "TypeDecisionContentieux", "TypeDecisionRefere", "TypeDecisionProcedure"],
        HorsListe = new([new("APPEL_AFFAIRE", "APPAF_CODE_PLUMITIF", "APPAF_CODE_PLUMITIF <> ''")]),
        Conversions = new()
        {
            ["R_CODEPLUMIT_TYPE_AUD_CAB"] = Conversion.VideEnNull, ["R_CODEPLUMIT_TYPE_CLASSEMENT"] = Conversion.VideEnNull, ["R_CODEPLUMIT_CODE_EVE_PRO"] = Conversion.VideEnNull,
            ["R_CODEPLUMIT_TYPE_DECISION_CX"] = Conversion.VideEnNull, ["R_CODEPLUMIT_TYPE_DECISION_REF"] = Conversion.VideEnNull,
            ["R_CODEPLUMIT_TYPE_DECISION_PC"] = Conversion.VideEnNull, ["R_CODEPLUMIT_AVEC_AUDIENCE"] = Conversion.VideEnNull, ["R_CODEPLUMIT_CALENDRIER"] = Conversion.OuiNon
        },
        Ecartees = EcartsDeListe.Ecarter("R_CODEPLUMIT_",
            (EcartsDeListe.AncienCode, "SYNONYME ISO SYNO_AMITEL SYNO_AGORA SYNO_GAGI SYNO_PARIS SYNO_DEDAL"),
            (EcartsDeListe.Partenaire, "TOP_EXPERIAN DATE_EXPERIAN"),
            (EcartsDeListe.Suivi, "DATE_CREATION AUTEUR_CREATION DATE_MODIF AUTEUR_MODIF DATE_DESACTIVATION ETAT"),
            (EcartsDeListe.AideSaisie, "AIDE_LIGNE CONSIGNES TEXTES_LEGAUX"),
            (EcartsDeListe.FormeEdition, "EXHAUSTIF_EDIT GENRE NOMBRE"),
            ("texte tout pret du plumitif et calendrier a creer : aucun ecran de la V3 ne les lit", "POUR_TEXTE_PLUMITIF TYPE_CALENDRIER_A_CREER"),
            ("reglage de l'ancien site local de saisie des audiences, archive (modele-cible.tsv)", "RETAUD_SITE_LOCAL_AUTO")),
    };

    private static readonly Audiences.Table Instance = new("INSTANCE", "Instance", "INSTN_ID_INSTN",
    [
        ("INSTN_ID_INSTN", "Id"), ("INSTN_NUMERO_SOURCE", "NumeroSource"), ("INSTN_NUM_ROLE", "NumeroRole"), ("INSTN_NUM_REP_GENERAL", "NumeroRepertoire"), ("INSTN_ID_AFFRE", "IdAffaire"),
        ("INSTN_ID_PRCLL", "IdProcedure"), ("INSTN_ID_PREVE", "IdPrevention"), ("INSTN_ID_CRNPC", "IdCreance"), ("INSTN_ID_CRTRA", "IdCreanceTransitoire"),
        ("INSTN_ID_DSJUD", "IdDossierJudiciaire"), ("INSTN_ID_INSTN_INSTANCE_PRINCIPA", "IdInstancePrincipale"), ("INSTN_DATE_JONCTION", "DateJonction"), ("INSTN_ID_JUG", "IdJuge"),
        ("INSTN_TYPE_INSTANCE", "TypeInstance"), ("INSTN_CODE_AFFAIRE", "TypeAffaire"), ("INSTN_NATURE_AFFAIRE", "NatureAffaire"), ("INSTN_NAT_AFF_PART", "NatureParticuliere"),
        ("INSTN_QUALIF_JURIDICTION", "QualiteJuridiction"), ("INSTN_QUALIF_PROCEDURE", "QualiteProcedure"), ("INSTN_NOM_COURANT", "NomCourant"), ("INSTN_CODE_ACTE_PROCE", "TypeActeProcedure"),
        ("INSTN_DATE_ACTE", "DateActe"), ("INSTN_TEXTE_ACTE", "TexteActe"), ("INSTN_DELIVRANCE", "ModeDelivrance"), ("INSTN_DATE_SAISINE_GREFFE", "DateSaisine"),
        ("INSTN_DATE_ENROLEMENT", "DateEnrolement"), ("INSTN_PREMIERE_AUDIENCE", "DatePremiereAudience"), ("INSTN_CALENDRIER", "Calendrier"), ("INSTN_DATE_DEBUT_CAL", "DateDebutCalendrier"),
        ("INSTN_NUM_ETAPE_CAL", "NumeroEtapeCalendrier"), ("INSTN_ETAT_INSTANCE", "Etat"), ("INSTN_IP_EUROPEENNE", "EstInjonctionEuropeenne"), ("INSTN_DEMAT_ORIGINE", "OrigineInstance"),
        ("INSTN_NOTE_AUDIENCE", "NoteAudience"), ("INSTN_TIMBRE_AJ", "EstTimbreAideJuridictionnelle"), ("INSTN_EXONERATION_TIMBRE_AJ", "EstExonereeTimbre"),
        ("INSTN_DEMAT_TIMBRE_AJ", "EstTimbreDematerialise"), ("INSTN_DATE_SAISIE_AJ", "DateSaisieAideJuridictionnelle"), ("INSTN_TOP_EXPERIAN", "EstEnvoyeeExperian"),
        ("INSTN_DATE_EXPERIAN", "EnvoyeeExperianLe"), ("INSTN_DATE_MAJ_INFOG", "ModifieeLe")
    ])
    {
        Liens = ["IdAffaire", "IdProcedure", "IdPrevention", "IdCreance", "IdCreanceTransitoire", "IdDossierJudiciaire", "IdInstancePrincipale", "IdJuge", "TypeAffaire", "NatureAffaire", "NatureParticuliere",
            "QualiteJuridiction", "QualiteProcedure", "TypeActeProcedure", "ModeDelivrance", "Calendrier", "OrigineInstance"],
        Visees = new() { ["IdJuge"] = "JUGE" },
        // Quinze instances visent une creance recue que RIG v2 a effacee.
        Jointure = "LEFT JOIN (SELECT rx.CRTRA_ID_CRTRA AS IdCreanceGardee FROM dbo.CREANCE_TRANSITOIRE AS rx) AS crr ON crr.IdCreanceGardee = INSTN_ID_CRTRA",
        Conversions = new()
        {
            // Douze jonctions et trois enrolements portent une heure, que personne ne lit.
            ["INSTN_DATE_JONCTION"] = Conversion.JourSeul, ["INSTN_DATE_ENROLEMENT"] = Conversion.JourSeul,
            ["INSTN_ID_CRTRA"] = new("la creance recue, si elle existe encore", "crr.IdCreanceGardee") { Vides = "crr.IdCreanceGardee IS NULL" },
            ["INSTN_QUALIF_JURIDICTION"] = Conversion.VideEnNull, ["INSTN_QUALIF_PROCEDURE"] = Conversion.VideEnNull, ["INSTN_DEMAT_ORIGINE"] = Conversion.VideEnNull,
            ["INSTN_CODE_ACTE_PROCE"] = Conversion.VideEnNull, ["INSTN_DELIVRANCE"] = Conversion.VideEnNull, ["INSTN_CALENDRIER"] = Conversion.VideEnNull,
        },
        Ecartees = EcartsDeListe.Ecarter("INSTN_",
            ("etat de saisie et de transmission de RIG v2, archive (modele-cible.tsv)", "ETAT_INFO ETAT_VAX ETAT_TRANSMISSION DATE_MAJ_INTERG"),
            ("reprise des tribunaux de grande instance, archivee", "REPRISE_TGI NOM_TGI"),
            ("rang de l'instance jointe, sa cause, son type et ses depens : aucun ecran ne les lit, l'instance principale et la date disent la jonction", "NUM_ORDRE CAUSE_JONCTION TYPE_JONCTION COMPTABLE_JONCTION DEPENS_JONCTION NOM_JONCTION"),
            ("jour du timbre et avis du ministere public : aucun ecran ni aucune requete ne les lit", "DATE_TIMBRE_AJ AVIS_MP PRESENCE_MP")),
    };

    private static readonly Audiences.Table Composition = new("COMPOSITION", "Composition", "CMPST_ID_CMAUD",
    [
        ("CMPST_ID_CMAUD", "Id"), ("CMPST_ID_ADNC", "IdAudience"), ("CMPST_NUM_ORDRE", "NumeroOrdre"), ("CMPST_ID_GRASS", "IdGreffierAssermente"), ("CMPST_ID_PRQTR", "IdParquetier"), ("CMPST_PAR_DEFAUT", "EstParDefaut")
    ])
    {
        Liens = ["IdAudience", "IdGreffierAssermente", "IdParquetier"], Visees = new() { ["IdParquetier"] = "PARQUETIER" },
        // La V3 vise le magistrat ; une requete de RIG v2 attend le numero du parquetier.
        Rendues = new() { ["CMPST_ID_PRQTR"] = "(SELECT q.Numero FROM pcol.Parquetier AS q WHERE q.Id = f.IdParquetier)" },
        Ecartees = EcartsDeListe.Ecarter("CMPST_", ("interprete : " + Vide, "ID_PRTRP")),
    };

    private static readonly Audiences.Table Siege = new("SIEGER", "Siege", "SGR_ID_SGR",
    [
        ("SGR_ID_SGR", "Id"), ("SGR_ID_CMAUD", "IdComposition"), ("SGR_ID_JUG", "IdJuge"), ("SGR_NUM_ORDRE", "NumeroOrdre"), ("SGR_TITRE_SIEGEANT", "TitreSiegeant")
    ])
    {
        Liens = ["IdComposition", "IdJuge"], Visees = new() { ["IdJuge"] = "JUGE" },
    };

    public static readonly Audiences.Table[] Tables = [.. Decisions.Listes, TypeClassement, NatureAffaire, TypeDecision, TypeAffaire, TypePlumitif, Instance, Composition, Siege, .. Decisions.DeLInstance];
}
