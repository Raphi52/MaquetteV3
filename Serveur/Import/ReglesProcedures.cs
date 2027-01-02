namespace RigV3.Serveur.Import;

/// <summary>
/// LES PROCEDURES COLLECTIVES ET LEURS EVENEMENTS (lot 20 du plan-ed72ac5b, 29/12/2026). Base/migrations/PCOL-003_procedures.sql ; modele-cible.md § 4.7 ; mesures et decisions :
/// docs/reconstruction/modele-v3/procedures.md.
///
/// Mesure sur RIG_DEV entier le 29/12/2026 (lecture seule) : 28 423 procedures, dont 24 546 d'un inscrit, 3 876 d'un non-inscrit, une sans dossier et aucune des deux ; 1 678 758 evenements, chacun a une
/// procedure, une prevention, une instance ou une mesure, jamais deux ; 9 536 evenements en attente et 61 943 etats passes, sans orphelin. Aucun jour ne porte d'heure : ils deviennent des dates.
/// ETAT_PC, MODALITE_INSOLVABILITE et PC_ETAT_MODALITE n'ont pas de carte : trois listes fermees, bornees par un CHECK (ListeDeCodes.Fermees).
/// </summary>
public sealed class ReglesProcedures : IReglesImport
{
    public string Domaine => Audiences.Schema;

    public IEnumerable<TableImport> Tables => Procedures.Tables.Select(t => t.Regle());
}

/// <summary>Les cartes des procedures, de leurs evenements et de leurs codes : l'import, et le SQL de RIG v2 range en donnee, qui y retrouve leurs noms.</summary>
public static class Procedures
{
    private const string Vide = "vide partout dans RIG_DEV";

    /// <summary>Le nom V3 d'une colonne V2 de ces tables (« PRCLL_NUM_PC » -> « NumeroProcedure ») : pour un code qui la nomme par morceaux. Une colonne non reprise est une faute du code.</summary>
    public static string ColonneV3(string colonneV2)
        => Tables.Select(t => t.ColonneV3(colonneV2)).FirstOrDefault(c => c is not null)
           ?? throw new ArgumentException($"{colonneV2} n'est pas reprise par les cartes des procedures.", nameof(colonneV2));

    private static readonly Conversion Non = new("non quand RIG v2 ne le dit pas", "ISNULL({0}, 0)");

    private static readonly Conversion LeDebiteur = Conversion.LUnOuLAutre(("DOSSIER_RCS", "PRCLL_ID_DSRCS"), ("NON_INSCRIT", "PRCLL_ID_NINSC"));

    private static readonly Audiences.Table FamilleEvenement = new("TYPE_EVE_PRO", "FamilleEvenement", "R_TYPEEVEPRO_VALEUR",
    [
        ("R_TYPEEVEPRO_VALEUR", "Code"), ("R_TYPEEVEPRO_LIBELLE_ECRAN", "Libelle"), ("R_TYPEEVEPRO_ABREGE_EDIT", "LibelleAbrege"),
        ("R_TYPEEVEPRO_SIMPLIFIE_EDIT", "LibelleEdition"), ("R_TYPEEVEPRO_DEVELOPPE_EDIT", "LibelleDeveloppe"), ("R_TYPEEVEPRO_UTILISABLE_SAISIE", "EstActif")
    ])
    {
        EstListe = true,
        HorsListe = new([new("CODE_EVE_PRO", "R_CODEEVEPRO_TYPE_EVE_PRO", "R_CODEEVEPRO_TYPE_EVE_PRO <> ''"), new("EVENEMENT_PROCEDURE", "EVNPR_TYPE_EVE_PRO", "EVNPR_TYPE_EVE_PRO <> ''")]),
        Ecartees = EcartsDeListe.Ecarter("R_TYPEEVEPRO_",
            (EcartsDeListe.AncienCode, "SYNONYME ISO SYNO_AMITEL SYNO_AGORA SYNO_GAGI SYNO_PARIS"),
            (EcartsDeListe.Suivi, "DATE_CREATION AUTEUR_CREATION DATE_MODIF AUTEUR_MODIF DATE_DESACTIVATION ETAT"),
            (EcartsDeListe.AideSaisie, "AIDE_LIGNE CONSIGNES TEXTES_LEGAUX"),
            (EcartsDeListe.FormeEdition, "EXHAUSTIF_EDIT GENRE NOMBRE")),
    };

    private static readonly Audiences.Table MotifCloture = new("CODE_CLOTURE", "MotifCloture", "R_CODECLOTUR_VALEUR",
    [
        ("R_CODECLOTUR_VALEUR", "Code"), ("R_CODECLOTUR_LIBELLE_ECRAN", "Libelle"), ("R_CODECLOTUR_ABREGE_EDIT", "LibelleAbrege"),
        ("R_CODECLOTUR_SIMPLIFIE_EDIT", "LibelleEdition"), ("R_CODECLOTUR_DEVELOPPE_EDIT", "LibelleDeveloppe"), ("R_CODECLOTUR_UTILISABLE_SAISIE", "EstActif"), ("R_CODECLOTUR_TYPE_PC", "Famille"),
        ("R_CODECLOTUR_ARRET_DIFF_INFO", "EstArretDiffusion"), ("R_CODECLOTUR_SURVEILLANCE_RCS", "EstSurveilleRcs"),
        ("R_CODECLOTUR_SURVEILLANCE_DISSO", "EstSurveilleDissolution"), ("R_CODECLOTUR_SURVEILLANCE_DCA", "EstSurveilleComptes"), ("R_CODECLOTUR_CNG_RUBRIQUE", "RubriqueCng")
    ])
    {
        EstListe = true,
        HorsListe = new([new("PROCEDURE_COLLECTIVE", "PRCLL_CODE_CLOTURE", "PRCLL_CODE_CLOTURE <> ''"), new("PROCEDURE_COLLECTIVE", "PRCLL_CODE_CLOTURE_2", "PRCLL_CODE_CLOTURE_2 <> ''"), new("PC_ETAT", "R_PCETAT_CODE_CLOTURE", "R_PCETAT_CODE_CLOTURE <> ''"), new("PREVENTION", "PREVE_CODE_CLOTURE", "PREVE_CODE_CLOTURE <> ''")]),
        Ecartees = EcartsDeListe.Ecarter("R_CODECLOTUR_",
            (EcartsDeListe.AncienCode, "SYNONYME ISO SYNO_AMITEL SYNO_AGORA SYNO_GAGI SYNO_PARIS SYNO_DEDAL"),
            (EcartsDeListe.Suivi, "DATE_CREATION AUTEUR_CREATION DATE_MODIF AUTEUR_MODIF DATE_DESACTIVATIO ETAT"),
            (EcartsDeListe.AideSaisie, "AIDE_LIGNE CONSIGNES TEXTES_LEGAUX"),
            (EcartsDeListe.FormeEdition, "EXHAUSTIF_EDIT GENRE NOMBRE"),
            ("la frequence des anciens envois a l'expert, vide partout dans RIG_DEV", "REC_FREQEXPERT REC_AUTH REC_STOP REC_NIV EMI_FREQEXPERT EMI_AUTH EMI_STOP"),
            ("si RIG v2 montre le motif sur la fiche sommaire : aucun ecran de la V3 ne le lit", "VISIBLE_FICHE_SOMM")),
    };

    private static readonly Audiences.Table Solution = new("CODE_SOLUTION", "Solution", "R_CODESOLUTI_VALEUR",
    [
        ("R_CODESOLUTI_VALEUR", "Code"), ("R_CODESOLUTI_LIBELLE_ECRAN", "Libelle"), ("R_CODESOLUTI_ABREGE_EDIT", "LibelleAbrege"),
        ("R_CODESOLUTI_SIMPLIFIE_EDIT", "LibelleEdition"), ("R_CODESOLUTI_DEVELOPPE_EDIT", "LibelleDeveloppe"), ("R_CODESOLUTI_UTILISABLE_SAISIE", "EstActif"), ("R_CODESOLUTI_TYPE_PC", "Famille"),
        ("R_CODESOLUTI_SURVEILLANCE_RCS", "EstSurveilleeRcs"), ("R_CODESOLUTI_SURVEILLANCE_DISSO", "EstSurveilleeDissolution"),
        ("R_CODESOLUTI_SURVEILLANCE_DCA", "EstSurveilleeComptes")
    ])
    {
        EstListe = true,
        HorsListe = new([new("PROCEDURE_COLLECTIVE", "PRCLL_CODE_SOLUTION", "PRCLL_CODE_SOLUTION <> ''"), new("PROCEDURE_COLLECTIVE", "PRCLL_CODE_SOLUTION_2", "PRCLL_CODE_SOLUTION_2 <> ''"), new("PREVENTION", "PREVE_CODE_SOLUTION", "PREVE_CODE_SOLUTION <> ''"), new("PREVENTION", "PREVE_CODE_SOLUTION_2", "PREVE_CODE_SOLUTION_2 <> ''")]),
        Ecartees = EcartsDeListe.Ecarter("R_CODESOLUTI_",
            (EcartsDeListe.AncienCode, "SYNONYME ISO SYNO_AMITEL SYNO_AGORA SYNO_GAGI SYNO_PARIS"),
            (EcartsDeListe.Suivi, "DATE_CREATION AUTEUR_CREATION DATE_MODIF AUTEUR_MODIF DATE_DESACTIVATIO ETAT"),
            (EcartsDeListe.AideSaisie, "AIDE_LIGNE CONSIGNES TEXTES_LEGAUX"),
            (EcartsDeListe.FormeEdition, "EXHAUSTIF_EDIT GENRE NOMBRE"),
            ("ce que la solution dit au tribunal electoral ou a la chancellerie : aucun ecran de la V3 ne le lit", "ELECTEUR_POSSIBLE TYPE_PLAN_CESSION_CHANCELLERIE")),
    };

    private static readonly Audiences.Table TypeProcedure = new("TYPE_PC", "TypeProcedure", "R_TYPEPC_VALEUR",
    [
        ("R_TYPEPC_VALEUR", "Code"), ("R_TYPEPC_LIBELLE_ECRAN", "Libelle"), ("R_TYPEPC_ABREGE_EDIT", "LibelleAbrege"), ("R_TYPEPC_SIMPLIFIE_EDIT", "LibelleEdition"),
        ("R_TYPEPC_DEVELOPPE_EDIT", "LibelleDeveloppe"), ("R_TYPEPC_UTILISABLE_SAISIE", "EstActif")
    ])
    {
        EstListe = true,
        HorsListe = new([new("PROCEDURE_COLLECTIVE", "PRCLL_TYPE_PC", "PRCLL_TYPE_PC <> ''")]),
        Ecartees = EcartsDeListe.Ecarter("R_TYPEPC_",
            (EcartsDeListe.AncienCode, "SYNONYME ISO SYNO_AMITEL SYNO_AGORA SYNO_GAGI SYNO_PARIS"),
            (EcartsDeListe.Suivi, "DATE_CREATION AUTEUR_CREATION DATE_MODIF AUTEUR_MODIF DATE_DESACTIVATION ETAT"),
            (EcartsDeListe.AideSaisie, "AIDE_LIGNE CONSIGNES TEXTES_LEGAUX"),
            (EcartsDeListe.FormeEdition, "EXHAUSTIF_EDIT GENRE NOMBRE"),
            ("ce que le type permettait a la saisie de RIG v2 (texte de loi, administrateur, representant) : aucun ecran de la V3 ne le lit", "CODE_COMMERCE LOI_1967 AUTRES_TEXTES LIBELLE_AUTRES ADMINISTRATEUR_OBLIGATO ADMINISTRATEUR_POSSIBLE REPRESENTANT_CREANCIERS LIQUIDATEUR")),
    };

    private static readonly Audiences.Table RegimeProcedure = new("REGIME_PC", "RegimeProcedure", "R_REGIMEPC_VALEUR",
    [
        ("R_REGIMEPC_VALEUR", "Code"), ("R_REGIMEPC_LIBELLE_ECRAN", "Libelle"), ("R_REGIMEPC_ABREGE_EDIT", "LibelleAbrege"),
        ("R_REGIMEPC_SIMPLIFIE_EDIT", "LibelleEdition"), ("R_REGIMEPC_DEVELOPPE_EDIT", "LibelleDeveloppe"), ("R_REGIMEPC_UTILISABLE_SAISIE", "EstActif")
    ])
    {
        EstListe = true,
        HorsListe = new([new("PROCEDURE_COLLECTIVE", "PRCLL_REGIME_PC", "PRCLL_REGIME_PC <> ''"), new("PROCEDURE_COLLECTIVE", "PRCLL_REGIME_PC_OUV", "PRCLL_REGIME_PC_OUV <> ''")]),
        Ecartees = EcartsDeListe.Ecarter("R_REGIMEPC_",
            (EcartsDeListe.AncienCode, "SYNONYME ISO SYNO_AMITEL SYNO_AGORA SYNO_GAGI SYNO_PARIS"),
            (EcartsDeListe.Suivi, "DATE_CREATION AUTEUR_CREATION DATE_MODIF AUTEUR_MODIF DATE_DESACTIVATION ETAT"),
            (EcartsDeListe.AideSaisie, "AIDE_LIGNE CONSIGNES TEXTES_LEGAUX"),
            (EcartsDeListe.FormeEdition, "EXHAUSTIF_EDIT GENRE NOMBRE")),
    };

    private static readonly Audiences.Table LienProcedure = new("LIEN_PRINCIPALE", "LienProcedure", "R_LIENPRINCI_VALEUR",
    [
        ("R_LIENPRINCI_VALEUR", "Code"), ("R_LIENPRINCI_LIBELLE_ECRAN", "Libelle"), ("R_LIENPRINCI_ABREGE_EDIT", "LibelleAbrege"),
        ("R_LIENPRINCI_SIMPLIFIE_EDIT", "LibelleEdition"), ("R_LIENPRINCI_DEVELOPPE_EDIT", "LibelleDeveloppe"), ("R_LIENPRINCI_UTILISABLE_SAISIE", "EstActif")
    ])
    {
        EstListe = true,
        HorsListe = new([new("PROCEDURE_COLLECTIVE", "PRCLL_LIEN_PRINCIPALE", "PRCLL_LIEN_PRINCIPALE <> ''"), new("DEBITEUR_AUTRE", "DBTAT_LIEN_PRINCIPALE", "DBTAT_LIEN_PRINCIPALE <> ''"), new("PREVENTION", "PREVE_LIEN_PRINCIPALE", "PREVE_LIEN_PRINCIPALE <> ''")]),
        Ecartees = EcartsDeListe.Ecarter("R_LIENPRINCI_",
            (EcartsDeListe.AncienCode, "SYNONYME ISO SYNO_AMITEL SYNO_AGORA SYNO_GAGI SYNO_PARIS"),
            (EcartsDeListe.Suivi, "DATE_CREATION AUTEUR_CREATION DATE_MODIF AUTEUR_MODIF DATE_DESACTIVATION ETAT"),
            (EcartsDeListe.AideSaisie, "AIDE_LIGNE CONSIGNES TEXTES_LEGAUX"),
            (EcartsDeListe.FormeEdition, "EXHAUSTIF_EDIT GENRE NOMBRE"),
            ("ce que le lien commandait dans RIG v2 (compte unique, confusion, principale) : aucun ecran de la V3 ne le lit", "CONFUSION COMPTE_UNIQUE TOUJOURS_PRINCIPAL PREFERE_PRINCIPAL FUSION_COMPTA")),
    };

    private static readonly Audiences.Table CategorieTae = new("CATEGORIE_TAE", "CategorieTae", "R_CATTAE_VALEUR",
    [
        ("R_CATTAE_VALEUR", "Code"), ("R_CATTAE_LIBELLE_ECRAN", "Libelle"), ("R_CATTAE_UTILISABLE_SAISIE", "EstActif"), ("R_CATTAE_AVEC_OBSERVATION", "AObservation")
    ])
    {
        EstListe = true,
        HorsListe = new([new("PROCEDURE_COLLECTIVE", "PRCLL_CATEGORIE_TAE", "PRCLL_CATEGORIE_TAE <> ''"), new("PREVENTION", "PREVE_CATEGORIE_TAE", "PREVE_CATEGORIE_TAE <> ''")]),
        Ecartees = EcartsDeListe.Ecarter("R_CATTAE_",
            (EcartsDeListe.AncienCode, "SYNONYME")),
    };

    private static readonly Audiences.Table RoleProcedure = new("LIEN_CODEACTEPROCE_ENTITEPC", "RoleProcedure", "LCAPE_CODE",
    [
        ("LCAPE_CODE", "Code"), ("LCAPE_LIBELLE_SIMPLIFIE", "Libelle"), ("LCAPE_LIBELLE_DEVELOPPE", "LibelleDeveloppe"), ("LCAPE_UTILISABLE_SAISIE", "EstActif"),
        ("LCAPE_NUM_ORDRE", "Ordre"), ("LCAPE_LST_ENTITE_PC", "Entites"), ("LCAPE_TYPE_DEPOSANT_GED_CODE", "TypeDeposant")
    ])
    {
        EstListe = true,
        HorsListe = new([new("CODE_ACTE_PROCE", "R_CODEACTEPR_ENTITEPC_DEMANDEUR", "R_CODEACTEPR_ENTITEPC_DEMANDEUR <> ''")]),
    };

    private static readonly Audiences.Table TypeActeProcedure = new("CODE_ACTE_PROCE", "TypeActeProcedure", "R_CODEACTEPR_VALEUR",
    [
        ("R_CODEACTEPR_VALEUR", "Code"), ("R_CODEACTEPR_LIBELLE_ECRAN", "Libelle"), ("R_CODEACTEPR_ABREGE_EDIT", "LibelleAbrege"),
        ("R_CODEACTEPR_SIMPLIFIE_EDIT", "LibelleEdition"), ("R_CODEACTEPR_DEVELOPPE_EDIT", "LibelleDeveloppe"), ("R_CODEACTEPR_UTILISABLE_SAISIE", "EstActif"),
        ("R_CODEACTEPR_ISO", "CodeActe"), ("R_CODEACTEPR_SYNO_AMITEL", "CodeStatistique"), ("R_CODEACTEPR_AUTEUR_SAISINE", "AuteurSaisine"),
        ("R_CODEACTEPR_ENTITEPC_DEMANDEUR", "RoleDemandeur")
    ])
    {
        EstListe = true, Liens = ["RoleDemandeur"],
        HorsListe = new([new("PROCEDURE_COLLECTIVE", "PRCLL_CODE_ACTE_PROCE", "PRCLL_CODE_ACTE_PROCE <> ''"), new("PREVENTION", "PREVE_CODE_ACTE_PROCE", "PREVE_CODE_ACTE_PROCE <> ''"), new("PC_ETAT_DJ_EP", "PETDJ_CODE_ACTE_PROCE", "PETDJ_CODE_ACTE_PROCE <> ''"),
            new("INSTANCE", "INSTN_CODE_ACTE_PROCE", "INSTN_CODE_ACTE_PROCE <> ''"), new("CODE_AFFAIRE", "R_CODEAFFAIR_CODE_ACTE_PRO", "R_CODEAFFAIR_CODE_ACTE_PRO <> ''")]),
        Conversions = new()
        {
            ["R_CODEACTEPR_ENTITEPC_DEMANDEUR"] = Conversion.VideEnNull
        },
        Ecartees = EcartsDeListe.Ecarter("R_CODEACTEPR_",
            (EcartsDeListe.AncienCode, "SYNONYME SYNO_AGORA SYNO_GAGI SYNO_PARIS SYNO_DEDAL"),
            (EcartsDeListe.Partenaire, "TOP_EXPERIAN DATE_EXPERIAN CNG_RUBRIQUE"),
            (EcartsDeListe.Suivi, "DATE_CREATION AUTEUR_CREATION DATE_MODIF AUTEUR_MODIF DATE_DESACTIVATIO ETAT"),
            (EcartsDeListe.AideSaisie, "AIDE_LIGNE CONSIGNES TEXTES_LEGAUX"),
            (EcartsDeListe.FormeEdition, "EXHAUSTIF_EDIT GENRE NOMBRE"),
            ("texte par defaut, vide partout dans RIG_DEV", "TEXTE_DEFAUT")),
    };

    private static readonly Audiences.Table TypeEvenement = new("CODE_EVE_PRO", "TypeEvenement", "R_CODEEVEPRO_VALEUR",
    [
        ("R_CODEEVEPRO_VALEUR", "Code"), ("R_CODEEVEPRO_LIBELLE_ECRAN", "Libelle"), ("R_CODEEVEPRO_ABREGE_EDIT", "LibelleAbrege"),
        ("R_CODEEVEPRO_SIMPLIFIE_EDIT", "LibelleEdition"), ("R_CODEEVEPRO_DEVELOPPE_EDIT", "LibelleDeveloppe"), ("R_CODEEVEPRO_EXHAUSTIF_EDIT", "LibelleExhaustif"), ("R_CODEEVEPRO_UTILISABLE_SAISIE", "EstActif"),
        ("R_CODEEVEPRO_TYPE_EVE_PRO", "FamilleEvenement"), ("R_CODEEVEPRO_CODE_EVE_PRO_PC", "TypeEvenementProcedure"),
        ("R_CODEEVEPRO_CODE_EVE_PRO_FUTUR", "TypeEvenementFutur"), ("R_CODEEVEPRO_CODE_EVE_PRO_EXPIRE", "TypeEvenementExpire"),
        ("R_CODEEVEPRO_CODE_EVE_PRO_PC_FUTUR", "TypeEvenementProcedureFutur"), ("R_CODEEVEPRO_CODE_EVE_PRO_PC_EXPIRE", "TypeEvenementProcedureExpire"),
        ("R_CODEEVEPRO_MOIS_DATE_FIXE", "MoisDateFixe"), ("R_CODEEVEPRO_SEMAINES_DATE_FIXE", "SemainesDateFixe"), ("R_CODEEVEPRO_JOURS_DATE_FIXE", "JoursDateFixe"),
        ("R_CODEEVEPRO_MOIS_DATE_MAXI", "MoisDateMaximale"), ("R_CODEEVEPRO_SEMAINES_DATE_MAXI", "SemainesDateMaximale"),
        ("R_CODEEVEPRO_JOURS_DATE_MAXI", "JoursDateMaximale"), ("R_CODEEVEPRO_MOIS_DATE_MINI", "MoisDateMinimale"),
        ("R_CODEEVEPRO_SEMAINES_DATE_MINI", "SemainesDateMinimale"), ("R_CODEEVEPRO_JOURS_DATE_MINI", "JoursDateMinimale"),
        ("R_CODEEVEPRO_MOIS_DATE_FIXE_PC", "MoisDateFixeProcedure"), ("R_CODEEVEPRO_SEMAINES_DATE_FIXE_PC", "SemainesDateFixeProcedure"),
        ("R_CODEEVEPRO_JOURS_DATE_FIXE_PC", "JoursDateFixeProcedure"), ("R_CODEEVEPRO_MOIS_DATE_MAXI_PC", "MoisDateMaximaleProcedure"),
        ("R_CODEEVEPRO_SEMAINES_DATE_MAXI_PC", "SemainesDateMaximaleProcedure"), ("R_CODEEVEPRO_JOURS_DATE_MAXI_PC", "JoursDateMaximaleProcedure"),
        ("R_CODEEVEPRO_MOIS_DATE_MINI_PC", "MoisDateMinimaleProcedure"), ("R_CODEEVEPRO_SEMAINES_DATE_MINI_PC", "SemainesDateMinimaleProcedure"),
        ("R_CODEEVEPRO_JOURS_DATE_MINI_PC", "JoursDateMinimaleProcedure"), ("R_CODEEVEPRO_AVEC_CONVOC", "AConvocation"),
        ("R_CODEEVEPRO_TEXTE_CONVOC", "TexteConvocation"), ("R_CODEEVEPRO_AVEC_DEPOT", "ADepot"), ("R_CODEEVEPRO_CATEGORIE_DEPOT_INS", "CategorieDepot"),
        ("R_CODEEVEPRO_AVEC_DEPOT_PC", "ADepotProcedure"), ("R_CODEEVEPRO_CATEGORIE_DEPOT", "CategorieDepotProcedure"), ("R_CODEEVEPRO_AVEC_BODACC", "AAnnonceBodacc"),
        ("R_CODEEVEPRO_TYPE_BODACC", "TypeBodacc"), ("R_CODEEVEPRO_AVEC_PUB_RESSORT", "APublicationRessort"),
        ("R_CODEEVEPRO_TYPE_PUB_RESSORT", "TypePublicationRessort"), ("R_CODEEVEPRO_TYPE_JAL", "TypeAnnonceJournal"),
        ("R_CODEEVEPRO_AVEC_CASIER_JUDICIAIRE", "ACasierJudiciaire"), ("R_CODEEVEPRO_CODE_EVENEMENT_RCS", "TypeEvenementRegistre"),
        ("R_CODEEVEPRO_CODE_MENTION", "CodeMention"), ("R_CODEEVEPRO_TYPE_MENTION", "TypeMention"), ("R_CODEEVEPRO_MENTION_AVEC_DUREE", "AMentionDuree"),
        ("R_CODEEVEPRO_DUREE_MENTION", "DureeMention"), ("R_CODEEVEPRO_CODE_JGT_BDF", "CodeJugementBanqueFrance"), ("R_CODEEVEPRO_MASQUE_NARRATIF", "MasqueNarratif"),
        ("R_CODEEVEPRO_DEST_COFFRE_FORT", "DestinatairesCoffre"), ("R_CODEEVEPRO_AVEC_PIECE_NUMERISE_INSMES", "APieceNumeriseeInstance"), ("R_CODEEVEPRO_AVEC_PIECE_NUMERISE_PCPRV", "APieceNumeriseeProcedure"),
        ("R_CODEEVEPRO_NATURE_DOC_GED", "NaturePiece"), ("R_CODEEVEPRO_TYPE_DEPOSANT_GED", "TypeDeposant"), ("R_CODEEVEPRO_NOM_DEPOSANT_GED", "NomDeposant"),
        ("R_CODEEVEPRO_NOTIF_GREFFE_EXTERIEUR", "ANotificationGreffe"), ("R_CODEEVEPRO_COMPATIBLE_OP", "EstCompatibleOrdonnance"),
        ("R_CODEEVEPRO_COMPATIBLE_IP", "EstCompatibleInjonctionPayer"), ("R_CODEEVEPRO_COMPATIBLE_JC", "EstCompatibleJugeCommissaire"),
        ("R_CODEEVEPRO_COMPATIBLE_CX", "EstCompatibleContentieux"), ("R_CODEEVEPRO_COMPATIBLE_REF", "EstCompatibleRefere"),
        ("R_CODEEVEPRO_COMPATIBLE_PC", "EstCompatibleProcedure"), ("R_CODEEVEPRO_COMPATIBLE_PRV", "EstCompatiblePrevention"),
        ("R_CODEEVEPRO_COMPATIBLE_EXP", "EstCompatibleExpertise"), ("R_CODEEVEPRO_CNG_RUBRIQUE", "RubriqueCng")
    ])
    {
        EstListe = true, Liens = ["FamilleEvenement", "TypeEvenementProcedure", "TypeEvenementFutur", "TypeEvenementExpire", "TypeEvenementProcedureFutur", "TypeEvenementProcedureExpire"],
        HorsListe = new([.. Preventions.Evenements, Tarifs.Evenements, Maquettes.Evenements, .. BanqueDeFrance.Evenements, .. NotificationsEntreGreffes.Evenements, new("TYPE_DECISION", "R_TYPEDECISI_CODE_EVE_PRO", "R_TYPEDECISI_CODE_EVE_PRO <> ''"), new("CODE_PLUMITIF", "R_CODEPLUMIT_CODE_EVE_PRO", "R_CODEPLUMIT_CODE_EVE_PRO <> ''"),
            new("EVENEMENT_PROCEDURE", "EVNPR_CODE_EVE_PRO", "EVNPR_CODE_EVE_PRO <> ''"), new("EVENEMENT_PROCEDURE_EN_ATTENTE", "EVNPA_CODE_EVE_PRO", "EVNPA_CODE_EVE_PRO <> ''"), new("CODE_EVE_PRO", "R_CODEEVEPRO_CODE_EVE_PRO_PC", "R_CODEEVEPRO_CODE_EVE_PRO_PC <> ''"), new("CODE_EVE_PRO", "R_CODEEVEPRO_CODE_EVE_PRO_FUTUR", "R_CODEEVEPRO_CODE_EVE_PRO_FUTUR <> ''"), new("CODE_EVE_PRO", "R_CODEEVEPRO_CODE_EVE_PRO_EXPIRE", "R_CODEEVEPRO_CODE_EVE_PRO_EXPIRE <> ''"), new("CODE_EVE_PRO", "R_CODEEVEPRO_CODE_EVE_PRO_PC_FUTUR", "R_CODEEVEPRO_CODE_EVE_PRO_PC_FUTUR <> ''"), new("CODE_EVE_PRO", "R_CODEEVEPRO_CODE_EVE_PRO_PC_EXPIRE", "R_CODEEVEPRO_CODE_EVE_PRO_PC_EXPIRE <> ''"), new("PC_ETAT_DJ_EP", "PETDJ_CODE_EVE_PRO", "PETDJ_CODE_EVE_PRO <> ''"), new("PC_ETAT_DJ_EP", "PETDJ_CODE_EVE_PRO_NI", "PETDJ_CODE_EVE_PRO_NI <> ''"), new("PC_ETAT_DJ_EP", "PETDJ_CODE_EVE_PRO_PM", "PETDJ_CODE_EVE_PRO_PM <> ''"), new("PC_ETAT_DJ_EP", "PETDJ_CODE_EVE_PRO_PP", "PETDJ_CODE_EVE_PRO_PP <> ''")]),
        Conversions = new()
        {
            ["R_CODEEVEPRO_TYPE_EVE_PRO"] = Conversion.VideEnNull, ["R_CODEEVEPRO_CODE_EVE_PRO_PC"] = Conversion.VideEnNull,
            ["R_CODEEVEPRO_CODE_EVE_PRO_FUTUR"] = Conversion.VideEnNull, ["R_CODEEVEPRO_CODE_EVE_PRO_EXPIRE"] = Conversion.VideEnNull,
            ["R_CODEEVEPRO_CODE_EVE_PRO_PC_FUTUR"] = Conversion.VideEnNull, ["R_CODEEVEPRO_CODE_EVE_PRO_PC_EXPIRE"] = Conversion.VideEnNull,
            ["R_CODEEVEPRO_AVEC_DEPOT"] = Non, ["R_CODEEVEPRO_AVEC_PUB_RESSORT"] = Conversion.OuiNon
        },
        Ecartees = EcartsDeListe.Ecarter("R_CODEEVEPRO_",
            (EcartsDeListe.AncienCode, "SYNONYME ISO SYNO_AMITEL SYNO_AGORA SYNO_GAGI SYNO_PARIS"),
            (EcartsDeListe.Suivi, "DATE_CREATION AUTEUR_CREATION DATE_MODIF AUTEUR_MODIF DATE_DESACTIVATION ETAT"),
            (EcartsDeListe.AideSaisie, "AIDE_LIGNE CONSIGNES TEXTES_LEGAUX"),
            (EcartsDeListe.FormeEdition, "GENRE NOMBRE"),
            ("reglage du moteur des evenements de RIG v2 (destinataires par defaut, etat vise, traitement induit, parametre d'edition) que la V3 n'a pas", "MODELE_STAT_MIN DESTI_MODE_CONVOC AVEC_NOTIF DESTI_MODE_NOTIF AVEC_SIGNI AVEC_ACTE_PROCE CODE_ACTE_PROCE AVEC_PUB_HR AVEC_MENTION_RCS AVEC_MENTION_RCS_HR AVEC_AVIS_RM AVEC_DEPOT_RCS ABREGE_PIECE ETAT_INSTANCE ETAT_MESURE PARAMETRE_EDITION RADIATION_RCS PROC_INDUIT_SURVENU PROC_INDUIT_FUTUR AVEC_PACT MIGRATION MENTION_AVEC_DIRIGEANT")),
    };

    private static readonly Audiences.Table EtatProcedure = new("PC_ETAT", "EtatProcedure", "R_PCETAT_VALEUR",
    [
        ("R_PCETAT_VALEUR", "Code"), ("R_PCETAT_LIBELLE_ECRAN", "Libelle"), ("R_PCETAT_UTILISABLE_SAISIE", "EstActif"), ("R_PCETAT_OUVERTURE", "EstOuverture"),
        ("R_PCETAT_CLOTURE", "EstCloture"), ("R_PCETAT_MODALITE_REGIME", "ModaliteRegime"), ("R_PCETAT_MODALITE_PA", "ModalitePoursuiteActivite"),
        ("R_PCETAT_MODALITE_AJ", "ModaliteAdministrateur"), ("R_PCETAT_REGIME_PC_STATS", "RegimeStatistique"), ("R_PCETAT_CODE_PROC", "TraitementsInduits"),
        ("R_PCETAT_RESOLUTION_PLAN", "EstResolutionPlan"), ("R_PCETAT_MAJ_PC", "EstMajProcedure"), ("R_PCETAT_AUD_FUTURE", "AAudienceFuture"),
        ("R_PCETAT_CODE_CLOTURE", "MotifCloture"), ("R_PCETAT_CONVERSION_LJ", "EstConversionLiquidation"), ("R_PCETAT_EXTENSION", "EstExtension"),
        ("R_PCETAT_ASAUVER", "EstASauver")
    ])
    {
        EstListe = true, Liens = ["MotifCloture"],
        HorsListe = new([new("PC_ETAT_HISTO", "PETHT_PCETAT", "PETHT_PCETAT <> ''"), new("PC_ETAT_SUIVANT", "PETSV_AVANT", "PETSV_AVANT <> ''"), new("PC_ETAT_SUIVANT", "PETSV_APRES", "PETSV_APRES <> ''"), new("PC_ETAT_DJ_EP", "PETDJ_ETAT", "PETDJ_ETAT <> ''")]),
        Conversions = new()
        {
            ["R_PCETAT_MODALITE_REGIME"] = Conversion.VideEnNull, ["R_PCETAT_MODALITE_PA"] = Conversion.VideEnNull, ["R_PCETAT_MODALITE_AJ"] = Conversion.VideEnNull,
            ["R_PCETAT_CODE_CLOTURE"] = Conversion.VideEnNull, ["R_PCETAT_ASAUVER"] = Non
        },
        Ecartees = EcartsDeListe.Ecarter("R_PCETAT_",
            ("l'etat se choisit-il dans le traitement en masse de RIG v2, que la V3 n'a pas", "TRAITABLE_MASSE")),
    };

    public static readonly Audiences.Table Procedure = new("PROCEDURE_COLLECTIVE", "ProcedureCollective", "PRCLL_ID_PRCLL",
    [
        ("PRCLL_ID_PRCLL", "Id"), ("PRCLL_NUM_PC", "NumeroProcedure"), ("PRCLL_ID_DSRCS", "IdDossier"), ("PRCLL_ID_RPRTR", "IdIdentite"), ("PRCLL_ID_ADRBS", "IdAdresse"), ("PRCLL_ID_CLIEN", "IdClient"),
        ("PRCLL_ID_PYEUR", "IdPayeur"), ("PRCLL_ID_PRCLL_PC_JOINTE", "IdProcedureJointe"), ("PRCLL_ETAT_PC", "Etat"), ("PRCLL_TYPE_PC", "TypeProcedure"), ("PRCLL_REGIME_PC_OUV", "RegimeOuverture"),
        ("PRCLL_REGIME_PC", "RegimeProcedure"), ("PRCLL_CODE_ACTE_PROCE", "TypeActeProcedure"), ("PRCLL_DATE_ACTE", "DateActe"), ("PRCLL_DATE_OUVERTURE", "DateOuverture"),
        ("PRCLL_DATE_SAUVEGARDE", "DateSauvegarde"), ("PRCLL_DATE_TRAITEMENT_SORTIE_CRISE", "DateSortieCrise"), ("PRCLL_DATE_RETABL_PROF", "DateRetablissementProfessionnel"),
        ("PRCLL_DATE_CESS_PAIEMENT", "DateCessationPaiements"), ("PRCLL_CODE_SOLUTION", "Solution"), ("PRCLL_DATE_SOLUTION", "DateSolution"), ("PRCLL_CODE_SOLUTION_2", "SecondeSolution"),
        ("PRCLL_DATE_SOLUTION_2", "DateSecondeSolution"), ("PRCLL_CODE_CLOTURE", "MotifCloture"), ("PRCLL_DATE_CLOTURE", "DateCloture"), ("PRCLL_CODE_CLOTURE_2", "SecondMotifCloture"),
        ("PRCLL_DATE_CLOTURE_2", "DateSecondeCloture"), ("PRCLL_LIEN_PRINCIPALE", "LienProcedure"), ("PRCLL_NOM_AFFAIRE", "NomAffaire"), ("PRCLL_NOM_AFFAIRE_FICHIER", "NomAffaireFichier"),
        ("PRCLL_NOM_DEBITEUR_PRINCIPAL", "NomDebiteurPrincipal"), ("PRCLL_DIFFUSION_MINITEL", "InformationsComplementaires"), ("PRCLL_CATEGORIE_JURIDIQUE", "CategorieJuridique"),
        ("PRCLL_TYPE_PATRIMOINE_EI", "TypePatrimoine"), ("PRCLL_NOMBRE_ETABLISSEMENT", "NombreEtablissements"), ("PRCLL_INSCRIT_REGISTRE_METIER", "EstInscriteMetiers"), ("PRCLL_NUM_RM", "NumeroMetiers"),
        ("PRCLL_DEPARTEMENT_RM", "DepartementMetiers"), ("PRCLL_RM_DEPENDANT", "DependanceMetiers"), ("PRCLL_EXTERIEUR", "EstExterieure"), ("PRCLL_JURIDICTION_EXTERIEURE", "JuridictionExterieure"),
        ("PRCLL_TC_SPECIALISE", "EstTribunalSpecialise"), ("PRCLL_PROCEDURE_INSOLVABILITE", "EstInsolvabiliteEuropeenne"), ("PRCLL_MODALITE_INSOLVABILITE", "ModaliteInsolvabilite"), ("PRCLL_TAE", "EstTae"),
        ("PRCLL_CATEGORIE_TAE", "CategorieTae"), ("PRCLL_OBSERVATION_TAE", "ObservationTae"), ("PRCLL_FORFAIT_FACTURE", "EstAuForfait"), ("PRCLL_NON_DIFFUSABLE", "EstNonDiffusable"),
        ("PRCLL_NE_PAS_TRANSFERER", "EstRetenue"), ("PRCLL_TOP_EXPERIAN", "EstEnvoyeeExperian"), ("PRCLL_DATE_EXPERIAN", "EnvoyeeExperianLe"), ("PRCLL_TOP_CENTRA_INFOG", "EstEnvoyeeInfogreffe"),
        ("PRCLL_DATE_CENTRA_INFOG", "EnvoyeeInfogreffeLe"), ("PRCLL_NUMERO_SOURCE", "NumeroSource"), ("PRCLL_DATE_MAJ", "ModifieeLe"),
    ])
    {
        Jointure = $"{Clients.ClientConnu("PRCLL_ID_CLIEN")} {Clients.PayeurConnu("PRCLL_ID_PYEUR")}",
        Liens = ["IdDossier", "IdIdentite", "IdAdresse", "IdClient", "IdPayeur", "IdProcedureJointe", "TypeProcedure", "RegimeOuverture", "RegimeProcedure", "TypeActeProcedure", "Solution", "SecondeSolution", "MotifCloture",
            "SecondMotifCloture", "LienProcedure", "CategorieJuridique", "TypePatrimoine", "CategorieTae", "JuridictionExterieure"],
        Visees = new() { ["IdDossier"] = LienImport.SelonLaLigne, ["IdIdentite"] = "ENTREPRISE", ["IdAdresse"] = "ADRESSE_BASE" },
        Numeros = ["NumeroProcedure"],
        Conversions = new()
        {
            ["PRCLL_ID_DSRCS"] = LeDebiteur with { Vides = "PRCLL_ID_DSRCS IS NULL AND PRCLL_ID_NINSC IS NULL" }, ["PRCLL_TC_SPECIALISE"] = Non,
            ["PRCLL_ID_CLIEN"] = Clients.LeClient, ["PRCLL_ID_PYEUR"] = Clients.LePayeur,
            ["PRCLL_REGIME_PC_OUV"] = Conversion.VideEnNull, ["PRCLL_REGIME_PC"] = Conversion.VideEnNull, ["PRCLL_CODE_ACTE_PROCE"] = Conversion.VideEnNull, ["PRCLL_CODE_SOLUTION"] = Conversion.VideEnNull,
            ["PRCLL_CODE_SOLUTION_2"] = Conversion.VideEnNull, ["PRCLL_CODE_CLOTURE"] = Conversion.VideEnNull, ["PRCLL_CODE_CLOTURE_2"] = Conversion.VideEnNull, ["PRCLL_LIEN_PRINCIPALE"] = Conversion.VideEnNull,
            ["PRCLL_CATEGORIE_JURIDIQUE"] = Conversion.VideEnNull, ["PRCLL_TYPE_PATRIMOINE_EI"] = Conversion.VideEnNull, ["PRCLL_CATEGORIE_TAE"] = Conversion.VideEnNull,
            ["PRCLL_MODALITE_INSOLVABILITE"] = Conversion.VideEnNull, ["PRCLL_JURIDICTION_EXTERIEURE"] = Conversion.VideEnNull,
        },
        Rendues = new()
        {
            ["PRCLL_ID_DSRCS"] = "(SELECT dos.Id FROM rcs.Dossier AS dos WHERE dos.Id = f.IdDossier AND dos.Genre = N'Rcs')",
            ["PRCLL_ID_NINSC"] = "(SELECT dos.NumeroNonInscrit FROM rcs.Dossier AS dos WHERE dos.Id = f.IdDossier)",
        },
        Ecartees = EcartsDeListe.Ecarter("PRCLL_",
            ("le non-inscrit est le dossier du debiteur (IdDossier)", "ID_NINSC"),
            (EcartsDeListe.Partenaire, "ETAT_TRANSMISSION DATE_MODIF_FLAG_TRANS DATE_MAJ_INFOG DATE_MAJ_INTERG NUM_AGORA ETAT_VAX"),
            ("etat de la saisie et compteur d'enregistrements de RIG v2, qu'aucun ecran de la V3 ne lit", "ETAT_INFO COMPTEUR_MAJ"),
            ("faux partout dans RIG_DEV (28 423 sur 28 423) : la procedure principale se lit par le lien (IdProcedureJointe, LienProcedure), et la reprise des tribunaux de grande instance est finie", "PC_PRINCIPALE REPRISE_TGI NOM_TGI"),
            ("date de la jonction (122 procedures) : la jonction elle-meme est dite par la procedure jointe et par l'evenement date qui la prononce ; aucun ecran ne la lit ici", "DATE_JONCTION"),
            ("date d'un ancien circuit (985 procedures, aucune apres 2006), qu'aucun ecran de la V3 ne lit", "DATE_PAUD"),
            ("adresse d'avant ADRESSE_BASE, date de creation, ancien nom et courriel : " + Vide,
                "DATE_CREATION NOM_PU SUITE_ADRESSE_X TYPE_LIEU_X LIEU_RATTACHE_1_X LIEU_RATTACHE_2_X BOITE_POSTALE_X CEDEX_X DIVISION_TERRIT_X ID_ADRESSE_BASE_X TYPE_LIAISON_2EMEADR_X DEUXIEME_ADRESSE_X ADRESSE_MAIL")),
    };

    private static readonly Audiences.Table Evenement = new("EVENEMENT_PROCEDURE", "Evenement", "EVNPR_ID_EVNPR",
    [
        ("EVNPR_ID_EVNPR", "Id"), ("EVNPR_NUMERO_SOURCE", "NumeroSource"), ("EVNPR_ID_PRCLL", "IdProcedure"), ("EVNPR_ID_PREVE", "IdPrevention"), ("EVNPR_ID_INSTN", "IdInstance"), ("EVNPR_ID_MSINS", "IdMesure"),
        ("EVNPR_ID_CPTME", "IdOperationMesure"), ("EVNPR_ID_CPTME_LIE", "IdOperationMesureLiee"), ("EVNPR_NUM_ORDRE", "NumeroOrdre"), ("EVNPR_CODE_EVE_PRO", "TypeEvenement"), ("EVNPR_TYPE_EVE_PRO", "FamilleEvenement"),
        ("EVNPR_DATE", "DateEvenement"), ("EVNPR_DATE_MINI", "DateMinimale"), ("EVNPR_DATE_MAXI", "DateMaximale"), ("EVNPR_DATE_FIXE", "DateFixe"), ("EVNPR_DATE_PACT", "DatePact"), ("EVNPR_SURVENU", "EstSurvenu"),
        ("EVNPR_DELAI_EXPIRE", "EstDelaiExpire"), ("EVNPR_SIGNIF_A_PERSONNE", "EstSignifieAPersonne"), ("EVNPR_AUTEUR", "Auteur"), ("EVNPR_TEXTE", "Texte"), ("EVNPR_TEXTE_CONVOC", "TexteConvocation"),
        ("EVNPR_TEXTE_NARRATIF", "TexteNarratif"), ("EVNPR_MOF_ENREGISTRE", "EstMentionOffice"), ("EVNPR_NUM_CHRONO_MOF", "NumeroMention"), ("EVNPR_NUM_CHRONO_ROF", "NumeroRadiation"),
        ("EVNPR_NUMERO_SOURCE_EP_LIE", "NumeroSourceLie"), ("EVNPR_NUMERO_SOURCE_VR_LIE", "NumeroSourceRecours"), ("EVNPR_DUREE_MENTION", "DureeMention"), ("EVNPR_CIVILITE", "CiviliteSanctionne"),
        ("EVNPR_NOM", "NomSanctionne"), ("EVNPR_PRENOM", "PrenomSanctionne"), ("EVNPR_AVEC_PIECE_NUMERISE", "APieceNumerisee"), ("EVNPR_NATURE_DOC_GED", "NaturePiece"), ("EVNPR_TYPE_DEPOSANT_GED", "TypeDeposant"),
        ("EVNPR_ID_DEPOSANT_GED", "IdDeposant"), ("EVNPR_NOM_DEPOSANT_GED", "NomDeposant"),
    ])
    {
        Liens = ["IdProcedure", "IdPrevention", "IdInstance", "IdMesure", "IdOperationMesure", "IdOperationMesureLiee", "TypeEvenement", "FamilleEvenement"], Numeros = ["NumeroMention", "NumeroRadiation"],
        Conversions = new() { ["EVNPR_TYPE_EVE_PRO"] = Conversion.VideEnNull, ["EVNPR_SURVENU"] = Non, ["EVNPR_DELAI_EXPIRE"] = Non, ["EVNPR_MOF_ENREGISTRE"] = Non },
        Ecartees = EcartsDeListe.Ecarter("EVNPR_", ("seconde operation de la mesure et adresse de l'auteur : " + Vide, "ID_CPTME_2 ID_ADRBS_AUTEUR")),
    };

    private static readonly Audiences.Table EvenementEnAttente = new("EVENEMENT_PROCEDURE_EN_ATTENTE", "EvenementEnAttente", "EVNPA_ID_EVNPA",
    [
        ("EVNPA_ID_EVNPA", "Id"), ("EVNPA_ID_APPAF_DELIBERER", "IdAppelDelibere"), ("EVNPA_ID_APPAF_PRONONCER", "IdAppelPrononce"), ("EVNPA_CODE_EVE_PRO", "TypeEvenement"), ("EVNPA_TEXTE_MOF", "TexteMention"),
        ("EVNPA_NOM_JAL", "NomJournal"), ("EVNPA_TEXTE_BODACC", "TexteBodacc"), ("EVNPA_DATE_PACT", "DatePact"), ("EVNPA_EP_FUTUR_PC_A_CREER", "AEvenementFutur"), ("EVNPA_DATE_TRAITEMENT", "TraiteLe"),
        ("EVNPA_ID_UTLST_TRAITEMENT", "IdCompte"), ("EVNPA_ID_EVNPR_INST", "IdEvenementInstance"), ("EVNPA_ID_EVNPR_PC", "IdEvenementProcedure"),
    ])
    {
        Liens = ["IdAppelDelibere", "IdAppelPrononce", "TypeEvenement", "IdCompte", "IdEvenementInstance", "IdEvenementProcedure"],
    };

    private static readonly Audiences.Table HistoriqueEtat = new("PC_ETAT_HISTO", "HistoriqueEtat", "PETHT_ID_PETHT",
        [("PETHT_ID_PETHT", "Id"), ("PETHT_ID_PRCLL", "IdProcedure"), ("PETHT_PCETAT", "EtatProcedure"), ("PETHT_DATE", "DateEtat"), ("PETHT_DATE_CREATION", "CreeLe")])
    { Liens = ["IdProcedure", "EtatProcedure"] };

    private static readonly Audiences.Table SuiteEtat = new("PC_ETAT_SUIVANT", "SuiteEtat", "PETSV_ID_PETSV",
        [("PETSV_ID_PETSV", "Id"), ("PETSV_AVANT", "EtatAvant"), ("PETSV_APRES", "EtatApres"), ("PETSV_PAR_DEFAUT", "EstParDefaut")])
    { Liens = ["EtatAvant", "EtatApres"] };

    private static readonly Audiences.Table EffetEtat = new("PC_ETAT_DJ_EP", "EffetEtat", "PETDJ_ID_PETDJ",
    [
        ("PETDJ_ID_PETDJ", "Id"), ("PETDJ_ETAT", "EtatProcedure"), ("PETDJ_MODALITE_PA", "ModalitePoursuiteActivite"), ("PETDJ_MODALITE_AJ", "ModaliteAdministrateur"), ("PETDJ_CODE_ACTE_PROCE", "TypeActeProcedure"),
        ("PETDJ_TYPE_DECISION", "TypeDecision"), ("PETDJ_CODE_EVE_PRO", "TypeEvenement"), ("PETDJ_CODE_EVE_PRO_NI", "TypeEvenementNonInscrit"), ("PETDJ_CODE_EVE_PRO_PM", "TypeEvenementMorale"),
        ("PETDJ_CODE_EVE_PRO_PP", "TypeEvenementPhysique"),
    ])
    {
        Liens = ["EtatProcedure", "TypeActeProcedure", "TypeDecision", "TypeEvenement", "TypeEvenementNonInscrit", "TypeEvenementMorale", "TypeEvenementPhysique"],
        Conversions = new()
        {
            ["PETDJ_CODE_ACTE_PROCE"] = Conversion.VideEnNull, ["PETDJ_CODE_EVE_PRO"] = Conversion.VideEnNull, ["PETDJ_CODE_EVE_PRO_NI"] = Conversion.VideEnNull, ["PETDJ_CODE_EVE_PRO_PM"] = Conversion.VideEnNull,
            ["PETDJ_CODE_EVE_PRO_PP"] = Conversion.VideEnNull, ["PETDJ_TYPE_DECISION"] = Conversion.VideEnNull,
        },
    };

    /// <summary>Ce que <see cref="ModeleNeuf"/> en garde.</summary>
    public static readonly Audiences.Table[] Tables =
    [
        FamilleEvenement, MotifCloture, Solution, TypeProcedure, RegimeProcedure, LienProcedure, CategorieTae, RoleProcedure, TypeActeProcedure, TypeEvenement, EtatProcedure,
        Procedure, Evenement, EvenementEnAttente, HistoriqueEtat, SuiteEtat, EffetEtat, .. Organes.Tables,
    ];
}
