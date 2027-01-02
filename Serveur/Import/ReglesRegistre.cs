namespace RigV3.Serveur.Import;

/// <summary>
/// LE REGISTRE AU MODELE CIBLE (lot 18 du plan-ed72ac5b, 22/12/2026) : le dossier, les passages au registre, les depots et leurs actes, les exercices, les
/// evenements, les mentions, et leurs listes de codes. Base/migrations/RCS-005_registre.sql ; modele-cible.md §§ 4.1 et 4.3 ; explique : docs/reconstruction/modele-v3/registre.md.
///
/// Chaque table garde le numero de la V2 (Id) : les tables encore en v2 la visent par lui. Mesure sur RIG_DEV entier le 22/12/2026 (lecture seule) : aucun lien casse, aucun
/// code hors liste dans ces tables. 1 557 lignes de CHIFFRES_SEUILS ne sont visees par aucun exercice (1 557 sur 496 579) : elles restent dans l'archive de la V2.
/// </summary>
public sealed class ReglesRegistre : IReglesImport
{
    public string Domaine => Registre.Schema;

    public IEnumerable<TableImport> Tables => Registre.Tables.Select(t => t.Regle());
}

/// <summary>Les tables du registre : leur origine V2 et leurs colonnes (V2 -> V3).</summary>
public static class Registre
{
    public const string Schema = "rcs";

    /// <summary>Une table du registre (sa carte : <see cref="CarteTable"/>).</summary>
    public sealed record Table(string V2, string V3, string CleV2, (string V2, string V3)[] Colonnes) : CarteTable(V2, V3, CleV2, Colonnes)
    {
        public override string Schema => Registre.Schema;
    }

    private const string
        Saisie = "etat de la saisie dans RIG v2, qu'aucun ecran de la V3 ne lit",
        Envoi = "envoi a un partenaire (Infogreffe, INPI, Experian) : edi.Transmission le reprend de la V2 (lot 24)",
        Fichier = "reference ou suivi du fichier numerise : doc.Document le reprend de la V2 (lot 9)";

    /// <summary>Un chiffre de l'exercice, pris dans CHIFFRES_SEUILS.</summary>
    private static ColonneReprise Chiffre(string v2, string v3) => new("", v3, new Conversion("chiffre de l'exercice (CHIFFRES_SEUILS)", $"chf.CHPSL_{v2}"));

    public static readonly Table[] Tables =
    [
        new("CFE", "CentreFormalites", "R_CFE_VALEUR",
        [
            ("R_CFE_VALEUR", "Code"), ("R_CFE_LIBELLE_ECRAN", "Libelle"), ("R_CFE_ABREGE_EDIT", "LibelleAbrege"), ("R_CFE_SIMPLIFIE_EDIT", "LibelleEdition"),
            ("R_CFE_DEVELOPPE_EDIT", "LibelleDeveloppe"), ("R_CFE_UTILISABLE_SAISIE", "EstActif"),
        ])
        {
            EstListe = true,
            HorsListe = new([new("PASSAGE_CFE", "PSSGC_CFE")]),
            Ecartees = EcartsDeListe.Ecarter("R_CFE_",
                (EcartsDeListe.Suivi, "DATE_CREATION AUTEUR_CREATION DATE_MODIF AUTEUR_MODIF DATE_DESACTIVATION ETAT"),
                (EcartsDeListe.FormeEdition, "EXHAUSTIF_EDIT"),
                (EcartsDeListe.AncienCode, "ISO SYNONYME AMITEL AGORA GAGI PARIS"),
                (EcartsDeListe.AideSaisie, "REC_FREQEXPERT REC_AUTH REC_STOP REC_NIV EMI_FREQEXPERT EMI_AUTH EMI_STOP"),
                ("l'adresse d'un centre : celle du premier greffe qui a tenu la liste, et aucun document de la V3 ne l'ecrit", "NUM_VOIE COMPLEMENT_NO TYPE_VOIE NOM_VOIE COMPLEMENT BOITE_POSTALE CODE_POSTAL LOCALITE_POSTALE CEDEX")),
        },
        new("TYPE_LIASSE_CFE", "TypeLiasse", "R_TYPELIASSE_VALEUR",
        [
            ("R_TYPELIASSE_VALEUR", "Code"), ("R_TYPELIASSE_LIBELLE_ECRAN", "Libelle"), ("R_TYPELIASSE_ABREGE_EDIT", "LibelleAbrege"), ("R_TYPELIASSE_SIMPLIFIE_EDIT", "LibelleEdition"),
            ("R_TYPELIASSE_DEVELOPPE_EDIT", "LibelleDeveloppe"), ("R_TYPELIASSE_UTILISABLE_SAISIE", "EstActif"),
        ])
        {
            EstListe = true,
            HorsListe = new([new("PASSAGE_CFE", "PSSGC_TYPE_LIASSE_CFE", "PSSGC_TYPE_LIASSE_CFE <> ''")]),
            Ecartees = EcartsDeListe.Ecarter("R_TYPELIASSE_",
                (EcartsDeListe.Suivi, "DATE_CREATION AUTEUR_CREATION DATE_MODIF AUTEUR_MODIF DATE_DESACTIVATION ETAT"),
                (EcartsDeListe.FormeEdition, "EXHAUSTIF_EDIT"),
                (EcartsDeListe.AncienCode, "ISO SYNONYME AMITEL"), (EcartsDeListe.AideSaisie, "AIDE_LIGNE CONSIGNES"),
                ("regle de l'ancien formulaire de liasse : la V3 compose la sienne dans le code (LiassesRegent.cs)",
                    "EDITION_IMPRIME COMPATIBLE_A COMPATIBLE_AC COMPATIBLE_B COMPATIBLE_C COMPATIBLE_D COMPATIBLE_CREATION COMPATIBLE_MODIF COMPATIBLE_RADIATION COMPATIBLE_I C05"),
                (EcartsDeListe.Partenaire, "VALEUR_NFEAI_EMIS VALEUR_NFEAI_RECEP")),
        },
        new("TYPE_RCS", "TypeRcs", "R_TYPERCS_VALEUR",
        [
            ("R_TYPERCS_VALEUR", "Code"), ("R_TYPERCS_LIBELLE_ECRAN", "Libelle"), ("R_TYPERCS_ABREGE_EDIT", "LibelleAbrege"),
            ("R_TYPERCS_SIMPLIFIE_EDIT", "LibelleEdition"), ("R_TYPERCS_DEVELOPPE_EDIT", "LibelleDeveloppe"),
            ("R_TYPERCS_UTILISABLE_SAISIE", "EstActif")
        ])
        {
            EstListe = true,
            HorsListe = new([new("DOSSIER_RCS", "DSSRC_TYPE_RCS"), new("NON_INSCRIT", "NINSC_TYPE_RCS"), .. Etablissements.TypesRcs]),
            Ecartees = EcartsDeListe.Ecarter("R_TYPERCS_",
                (EcartsDeListe.AncienCode, "ISO SYNONYME AMITEL"),
                (EcartsDeListe.FormeEdition, "EXHAUSTIF_EDIT GENRE NOMBRE"),
                (EcartsDeListe.AideSaisie, "ORIENTATION"),
                (EcartsDeListe.Suivi, "DATE_CREATION AUTEUR_CREATION DATE_MODIF AUTEUR_MODIF ETAT"),
                ("registre de rattachement, qu'aucun ecran de la V3 ne lit : le type du dossier le dit", "TYPE_REGISTRE")),
        },
        new("MOTIF_IMMAT", "MotifImmatriculation", "R_MOTIFIMMAT_VALEUR",
        [
            ("R_MOTIFIMMAT_VALEUR", "Code"), ("R_MOTIFIMMAT_LIBELLE_ECRAN", "Libelle"), ("R_MOTIFIMMAT_DEVELOPPE_EDIT", "LibelleDeveloppe"),
            ("R_MOTIFIMMAT_UTILISABLE_SAISIE", "EstActif")
        ])
        {
            EstListe = true,
            HorsListe = new([new("DOSSIER_RCS", "DSSRC_MOTIF_IMMAT")]),
            Ecartees = EcartsDeListe.Ecarter("R_MOTIFIMMAT_",
                (EcartsDeListe.AncienCode, "ISO SYNONYME")),
        },
        new("ABREGE_PIECE", "TypeActe", "R_ABREGEPIEC_VALEUR",
        [
            ("R_ABREGEPIEC_VALEUR", "Code"), ("R_ABREGEPIEC_LIBELLE_ECRAN", "Libelle"), ("R_ABREGEPIEC_ABREGE_EDIT", "LibelleAbrege"),
            ("R_ABREGEPIEC_SIMPLIFIE_EDIT", "LibelleEdition"), ("R_ABREGEPIEC_DEVELOPPE_EDIT", "LibelleDeveloppe"),
            ("R_ABREGEPIEC_UTILISABLE_SAISIE", "EstActif"), ("R_ABREGEPIEC_SYNONYME", "Synonyme"), ("R_ABREGEPIEC_NOM_PIECE", "NomPiece"),
            ("R_ABREGEPIEC_INFOGREFFE", "CodeInfogreffe"), ("R_ABREGEPIEC_NUM_ORDRE", "Ordre"), ("R_ABREGEPIEC_CONFIDENTIEL_RNE", "EstConfidentielRne"),
            ("R_ABREGEPIEC_FORME_PIECE", "FormePiece"), ("R_ABREGEPIEC_NATURE_ACTE", "NatureActe")
        ])
        {
            EstListe = true,
            HorsListe = new([new("ACTE_DEPOSE", "ACTDP_ABREGE_PIECE"), .. Suretes.TypesActe]),
            Ecartees = EcartsDeListe.Ecarter("R_ABREGEPIEC_",
                (EcartsDeListe.AncienCode, "ISO AMITEL AGORA GAGI PARIS"),
                (EcartsDeListe.AideSaisie, "REC_AUTH REC_STOP REC_NIV EMI_AUTH EMI_STOP AIDE_LIGNE CONSIGNES TEXTES_LEGAUX DATE_PIECE_OBLIG AUTEUR_PIECE_OBLI"),
                ("reglage de saisie ou de publication de RIG v2, qu'aucun ecran de la V3 ne lit", "OBJET_ACTE CATEGORIE_DEPOT DCA DPR DAS COMMANDABLE_DCA COMMANDABLE_DPR COMMANDABLE_DAS"),
                (EcartsDeListe.FormeEdition, "EXHAUSTIF_EDIT GENRE NOMBRE"),
                (EcartsDeListe.Partenaire, "CODE_NFEAI VALEUR_NFEAI CODE_INPI VALEUR_INPI INFOGREFFE_RECEP"),
                (EcartsDeListe.Suivi, "DATE_CREATION AUTEUR_CREATION DATE_MODIF AUTEUR_MODIF ETAT")),
        },
        new("CATEGORIE_DEPOT", "CategorieDepot", "R_CATEGORIED_VALEUR",
        [
            ("R_CATEGORIED_VALEUR", "Code"), ("R_CATEGORIED_LIBELLE_ECRAN", "Libelle"), ("R_CATEGORIED_SIMPLIFIE_EDIT", "LibelleEdition"),
            ("R_CATEGORIED_DEVELOPPE_EDIT", "LibelleDeveloppe"), ("R_CATEGORIED_UTILISABLE_SAISIE", "EstActif"),
            ("R_CATEGORIED_COMPTES_ANNUEL", "EstComptesAnnuels"), ("R_CATEGORIED_TYPE_NUM_DEPOT", "TypeNumeroDepot"),
            ("R_CATEGORIED_AVEC_CERTIFICAT_DEPOT", "AvecCertificatDepot")
        ])
        {
            EstListe = true,
            HorsListe = new([new("DEPOT_RCS", "DPTRC_CATEGORIE_DEPOT"), new("DEPOT_PC", "DPTPC_CATEGORIE_DEPOT", "DPTPC_CATEGORIE_DEPOT <> ''")]),
            Ecartees = EcartsDeListe.Ecarter("R_CATEGORIED_",
                (EcartsDeListe.AncienCode, "ISO SYNONYME AMITEL AGORA GAGI PARIS"),
                (EcartsDeListe.AideSaisie, "CONSIGNES TEXTES_LEGAUX"),
                (EcartsDeListe.FormeEdition, "EXHAUSTIF_EDIT"),
                (EcartsDeListe.Suivi, "DATE_CREATION AUTEUR_CREATION DATE_MODIF AUTEUR_MODIF ETAT"),
                ("reglage de saisie ou de publication de RIG v2, qu'aucun ecran de la V3 ne lit", "AVEC_PV_DEPOT"),
                (EcartsDeListe.Partenaire, "TOP_EXPERIAN DATE_EXPERIAN")),
        },
        new("TYPE_EXERCICE", "TypeExercice", "R_TYPEEXERCI_VALEUR",
        [
            ("R_TYPEEXERCI_VALEUR", "Code"), ("R_TYPEEXERCI_LIBELLE_ECRAN", "Libelle"), ("R_TYPEEXERCI_UTILISABLE_SAISIE", "EstActif")
        ])
        {
            EstListe = true,
            HorsListe = new([new("EXERCICE", "EXRCC_TYPE_EXERCICE")]),
            Ecartees = EcartsDeListe.Ecarter("R_TYPEEXERCI_",
                (EcartsDeListe.AncienCode, "ISO SYNONYME")),
        },
        new("TYPE_INS_RCS", "TypeInscriptionRegistre", "R_TYPEINSRCS_VALEUR",
        [
            ("R_TYPEINSRCS_VALEUR", "Code"), ("R_TYPEINSRCS_LIBELLE_ECRAN", "Libelle"), ("R_TYPEINSRCS_ABREGE_EDIT", "LibelleAbrege"),
            ("R_TYPEINSRCS_SIMPLIFIE_EDIT", "LibelleEdition"), ("R_TYPEINSRCS_DEVELOPPE_EDIT", "LibelleDeveloppe"),
            ("R_TYPEINSRCS_UTILISABLE_SAISIE", "EstActif")
        ])
        {
            EstListe = true,
            HorsListe = new([new("INSCRIPTION_RCS", "INSRC_TYPE_INS_RCS")]),
            Ecartees = EcartsDeListe.Ecarter("R_TYPEINSRCS_",
                (EcartsDeListe.AncienCode, "ISO SYNONYME"),
                (EcartsDeListe.FormeEdition, "EXHAUSTIF_EDIT")),
        },
        new("FORME_PIECE", "FormePiece", "R_FORMEPIECE_VALEUR",
        [
            ("R_FORMEPIECE_VALEUR", "Code"), ("R_FORMEPIECE_LIBELLE_ECRAN", "Libelle"), ("R_FORMEPIECE_ABREGE_EDIT", "LibelleAbrege"),
            ("R_FORMEPIECE_SIMPLIFIE_EDIT", "LibelleEdition"), ("R_FORMEPIECE_DEVELOPPE_EDIT", "LibelleDeveloppe"),
            ("R_FORMEPIECE_UTILISABLE_SAISIE", "EstActif")
        ])
        {
            EstListe = true,
            HorsListe = new([new("ACTE_DEPOSE", "ACTDP_FORME_PIECE")]),
            Ecartees = EcartsDeListe.Ecarter("R_FORMEPIECE_",
                (EcartsDeListe.AncienCode, "ISO SYNONYME"),
                (EcartsDeListe.FormeEdition, "EXHAUSTIF_EDIT"),
                (EcartsDeListe.Suivi, "DATE_CREATION AUTEUR_CREATION DATE_MODIF AUTEUR_MODIF ETAT")),
        },
        new("NATURE_ACTE", "NatureActe", "R_NATUREACTE_VALEUR",
        [
            ("R_NATUREACTE_VALEUR", "Code"), ("R_NATUREACTE_LIBELLE_ECRAN", "Libelle"), ("R_NATUREACTE_ABREGE_EDIT", "LibelleAbrege"),
            ("R_NATUREACTE_SIMPLIFIE_EDIT", "LibelleEdition"), ("R_NATUREACTE_DEVELOPPE_EDIT", "LibelleDeveloppe"),
            ("R_NATUREACTE_UTILISABLE_SAISIE", "EstActif")
        ])
        {
            EstListe = true,
            HorsListe = new([new("ACTE_DEPOSE", "ACTDP_NATURE_ACTE"), .. Etablissements.NaturesActe]),
            Ecartees = EcartsDeListe.Ecarter("R_NATUREACTE_",
                (EcartsDeListe.AncienCode, "ISO SYNONYME AMITEL AGORA PARIS"),
                (EcartsDeListe.FormeEdition, "EXHAUSTIF_EDIT GENRE NOMBRE"),
                (EcartsDeListe.Partenaire, "CODE_NFEAI VALEUR_NFEAI CODE_INPI VALEUR_INPI"),
                (EcartsDeListe.Suivi, "DATE_CREATION AUTEUR_CREATION DATE_MODIF AUTEUR_MODIF ETAT")),
        },
        new("CODE_EVENEMENT_RCS", "TypeEvenementRegistre", "R_CODEEVENEM_VALEUR",
        [
            ("R_CODEEVENEM_VALEUR", "Code"), ("R_CODEEVENEM_LIBELLE_ECRAN", "Libelle"), ("R_CODEEVENEM_ABREGE_EDIT", "LibelleAbrege"),
            ("R_CODEEVENEM_SIMPLIFIE_EDIT", "LibelleEdition"), ("R_CODEEVENEM_DEVELOPPE_EDIT", "LibelleDeveloppe"),
            ("R_CODEEVENEM_UTILISABLE_SAISIE", "EstActif"), ("R_CODEEVENEM_AMITEL", "SynonymesSaisie"),
            ("R_CODEEVENEM_COMPA_ACTIVITE", "ActivitesCompatibles"), ("R_CODEEVENEM_TYPE_RCS", "TypesRcs"),
            ("R_CODEEVENEM_TYPE_INS_RCS", "TypeInscription"), ("R_CODEEVENEM_MOTIF_IMMAT", "MotifImmatriculation"),
            ("R_CODEEVENEM_CODE_INPI", "CodeInpi"), ("R_CODEEVENEM_OBJET_DEPOT", "EstObjetDepot"), ("R_CODEEVENEM_BODACC_SI_B1", "RubriqueBodaccB1"),
            ("R_CODEEVENEM_NOTIF_A_PRINCIPAL", "EstNotifieAuPrincipal"), ("R_CODEEVENEM_NOTIF_A_SECONDAIR", "EstNotifieAuSecondaire"),
            ("R_CODEEVENEM_BODACC_CATEGORIE_PM", "CategorieBodaccMorale"), ("R_CODEEVENEM_BODACC_CATEGORIE_PP", "CategorieBodaccPhysique"),
            ("R_CODEEVENEM_BODACC_PP1", "RubriqueBodaccPhysique"), ("R_CODEEVENEM_BODACC_PM1", "RubriqueBodaccMorale"),
            ("R_CODEEVENEM_BODACC_PM2", "SecondeRubriqueBodaccMorale"), ("R_CODEEVENEM_INFOGREFFE", "CodeInfogreffe"),
            ("R_CODEEVENEM_PARAMETRE_OP_RCS", "ParametreOperation"), ("R_CODEEVENEM_BODACC_ASSOCIE_UNIQUE", "EstBodaccAssocieUnique"),
            ("R_CODEEVENEM_ISBENEF", "EstBeneficiaire"), ("R_CODEEVENEM_INFOGREFFE_DECISION", "DecisionInfogreffe"),
            // Lus par le correctif des avis de la Banque de France (CorrectifsBanqueDeFrance.cs, RCS-114).
            ("R_CODEEVENEM_MARQUANT_BDF", "EstMarquantBanqueFrance"), ("R_CODEEVENEM_NUM_BDF", "NumeroBanqueFrance"), ("R_CODEEVENEM_NAR_BDF", "AvecNarratifBanqueFrance")
        ])
        {
            EstListe = true,
            HorsListe = new([new("EVENEMENT_RCS", "EVNRC_CODE_EVENEMENT_RCS"), new("CODE_AFFAIRE", "R_CODEAFFAIR_CODE_EVE_RCS", "R_CODEAFFAIR_CODE_EVE_RCS <> ''")]),
            Liens = ["ParametreOperation"], Conversions = new() { ["R_CODEEVENEM_PARAMETRE_OP_RCS"] = Conversion.VideEnNull },
            Ecartees = EcartsDeListe.Ecarter("R_CODEEVENEM_",
                (EcartsDeListe.AncienCode, "ISO SYNONYME AGORA GAGI PARIS SYNONYME_BODACC"),
                (EcartsDeListe.AideSaisie, "CONSIGNES COMPA_FAMILLE COMPA_ORIGINE HORS_CFE CARDINALITE_MAXI ORIENTATION CONTROLE_CODE CONTROLE_PROG DATE_EFFET_OBL TEXTE_AIDE"),
                (EcartsDeListe.Partenaire, "CODE_NFEAI VALEUR_INPI INPI_GRATUIT_PR INPI_GRATUIT_SE EVENEMENT_INTERGREFFE VALEUR_NFEAI_RECEP TYPE_EMISNOTIF_X1M TYPE_EMISNOTIF_X1S TYPE_EMISNOTIF_X2 INFOGREFFE_RECEP INFOGREFFE_EVT_RECEP CODE_DEPOT_ACTE_INPI TYPE_IO"),
                ("reglage de saisie ou de publication de RIG v2, qu'aucun ecran de la V3 ne lit", "BODACC_MPRINCIPAL BODACC_MSECONDAIR BODACC_SI_A1 A1_SI_PREALABLE BODACC_SI_A2 B1_SI_PREALABLE BODACC_SI_B2 B2_SI_PREALABLE BODACC_SI_C1 C1_SI_PREALABLE BODACC_SI_C2 D1_SI_PREALABLE D2_SI_PREALABLE BODACC_SI_D1 BODACC_SI_D2 AP_POSSIBLE NOTIF_OBS DATE_ARR_DCA DIFFUSABLE_1ER_EXTRAIT BODACC_CATEGORIE_PM_AP BODACC_CATEGORIE_PP_AP BODACC_PP1_AP BODACC_PP2 BODACC_PM1_AP BODACC_PM2_AP MODIF_DIRIGEANT GRATUIT IMMAT_SANS_ACTIVITE DEBUT_ACTIVITE"),
                (EcartsDeListe.FormeEdition, "EXHAUSTIF_EDIT GENRE NOMBRE"),
                (EcartsDeListe.Suivi, "DATE_CREATION AUTEUR_CREATION DATE_MODIF AUTEUR_MODIF ETAT")),
        },
        new("CODE_MENTION", "TypeMention", "R_CODEMENTIO_VALEUR",
        [
            ("R_CODEMENTIO_VALEUR", "Code"), ("R_CODEMENTIO_LIBELLE_ECRAN", "Libelle"), ("R_CODEMENTIO_ABREGE_EDIT", "LibelleAbrege"),
            ("R_CODEMENTIO_SIMPLIFIE_EDIT", "LibelleEdition"), ("R_CODEMENTIO_DEVELOPPE_EDIT", "LibelleDeveloppe"),
            ("R_CODEMENTIO_UTILISABLE_SAISIE", "EstActif"), ("R_CODEMENTIO_TYPE_MENTION", "Nature"), ("R_CODEMENTIO_TEXTE_PAR_DEFAUT", "TexteParDefaut"),
            ("R_CODEMENTIO_DIFFUSABLE_KBIS", "EstDiffusableKbis"), ("R_CODEMENTIO_DIFFUSABLE_HISTO", "EstDiffusableHistorique"),
            ("R_CODEMENTIO_INFOGREFFE_AGREGE", "AgregatInfogreffe"), ("R_CODEMENTIO_INFOGREFFE", "CodeInfogreffe")
        ])
        {
            EstListe = true,
            HorsListe = new([new("MENTION_OBSERVATION", "MNTOB_CODE_MENTION")]),
            Ecartees = EcartsDeListe.Ecarter("R_CODEMENTIO_",
                (EcartsDeListe.AncienCode, "ISO SYNONYME AMITEL AGORA PARIS"),
                (EcartsDeListe.AideSaisie, "AIDE_LIGNE CONSIGNES MENTION_SPECIAL TEXTE_PAR_DEFAUT_TAG"),
                (EcartsDeListe.FormeEdition, "EXHAUSTIF_EDIT GENRE NOMBRE"),
                (EcartsDeListe.Suivi, "DATE_CREATION AUTEUR_CREATION DATE_MODIF AUTEUR_MODIF ETAT"),
                (EcartsDeListe.Partenaire, "BDF INFOGREFFE_RECEP TYPE_IO"),
                ("code de radiation d'un ancien logiciel (Agora), qu'aucun ecran de la V3 ne lit", "AGORA_RADIATION")),
        },
        new("DOSSIER_RCS", "Dossier", "DSSRC_ID_DSRCS",
        [
            ("DSSRC_ID_DSRCS", "Id"), ("DSSRC_ID_RPRTR", "IdIdentite"), ("DSSRC_TYPE_RCS", "TypeRcs"), ("DSSRC_NUM_GESTION", "NumeroGestion"),
            ("DSSRC_SIREN", "Siren"), ("DSSRC_DATE_IMMAT", "DateImmatriculation"), ("DSSRC_MOTIF_IMMAT", "MotifImmatriculation"),
            ("DSSRC_DATE_EFFET", "DateEffet"), ("DSSRC_NUM_ANTERIEUR", "NumeroAnterieur"), ("DSSRC_PROVISOIREMENT_SANS", "EstSansActivite"),
            ("DSSRC_DATE_CESSATION", "DateCessation"), ("DSSRC_DATE_FORMALITE_CESS", "DateFormaliteCessation"),
            ("DSSRC_DATE_RADIATION", "DateRadiation"), ("DSSRC_DATE_MAJ", "ModifieLe"), ("DSSRC_ETAT_DOSSIER", "EtatDossier"),
            ("DSSRC_PROCEDURE_PC", "ProcedureCollective"), ("DSSRC_AUTO_ENTREPRENEUR", "EstAutoEntrepreneur"),
            ("DSSRC_AUTO_ENTREPRENEUR_REGUL", "EstAutoEntrepreneurRegularise"), ("DSSRC_ACCRE", "EstAccre"), ("DSSRC_FINAL_GESTION", "FinalGestion"),
            ("DSSRC_NUM_ARCHIVAGE", "NumeroArchivage"), ("DSSRC_DATE_MAJ_CADUCITE", "DateCaducite"), ("DSSRC_DATE_MAJ_INFOG", "DateMajInfogreffe"),
            ("DSSRC_DATE_MAJ_INTERG", "DateMajIntergreffe"), ("DSSRC_EIRL", "EstEirl"), ("DSSRC_SIREN_PROVISOIRE", "EstSirenProvisoire"),
            ("DSSRC_DATE_PREMIERE_IMMATRICULATION", "DatePremiereImmatriculation"), ("DSSRC_INPI_IO_ETAT", "EtatInpi"), ("DSSRC_EUID", "Euid"), ("DSSRC_DATE_DEBUT", "DateDebutActivite")
        ])
        {
            Liens = ["IdIdentite", "TypeRcs", "MotifImmatriculation"], Complements = [new("", "Genre", Conversion.Constante("Rcs"))],
            Conversions = new() { ["DSSRC_DATE_IMMAT"] = Conversion.JourSeul, ["DSSRC_DATE_DEBUT"] = Conversion.JourSeul },
            Ecartees = EcartsDeListe.Ecarter("DSSRC_",
                ("compteur technique des mises a jour de RIG v2, sans lecteur", "COMPTEUR_MAJ TOP_MODIFINT"),
                (Saisie, "ETAT_INFO"),
                (Envoi, "ETAT_VAX ETAT_INFOG_ANT ETAT_TRANSMISSION DATE_MODIF_FLAG_TRANS INPI_IO_DATE_ENVOI"),
                ("declaration de l'ancienne liasse CFE (registre des metiers), qu'aucun ecran de la V3 ne lit", "INSCRIT_REGISTRE_METIER")),
            EstUneSource = true, Filtre = "f.Genre = N'Rcs'", Visees = new() { ["IdIdentite"] = "ENTREPRISE" }, Numeros = ["NumeroGestion", "Siren", "NumeroAnterieur"],
        },
        new("EXERCICE", "Exercice", "EXRCC_ID_EXRCC",
        [
            ("EXRCC_ID_EXRCC", "Id"), ("EXRCC_ID_DSRCS", "IdDossier"), ("EXRCC_ID_DLGRC", "IdDiligence"), ("EXRCC_NUM_ORDRE", "Ordre"),
            ("EXRCC_TYPE_EXERCICE", "TypeExercice"), ("EXRCC_DUREE_EXERCICE", "Duree"), ("EXRCC_DEROGATION_CLOTURE", "EstClotureDerogatoire"),
            ("EXRCC_DATE_CLOTURE", "DateCloture"), ("EXRCC_PROROGATION_AGO", "EstAssembleeProrogee"), ("EXRCC_DATE_LIMITE_AGO", "DateLimiteAssemblee"),
            ("EXRCC_LIMITE_DEPOT", "DateLimiteDepot"), ("EXRCC_DEPOSE", "EstDepose"), ("EXRCC_PRECEDENT_RESSORT", "EstPrecedentRessort"),
            ("EXRCC_DATE_RELANCE", "DateRelance"), ("EXRCC_ETAT_DCA", "EtatDca"), ("EXRCC_NON_APPROBATION_COMPTES", "EstNonApprouve"),
            ("EXRCC_ID_DMND_RECLA", "IdDemandeReclamation")
        ])
        {
            Liens = ["IdDossier", "IdDiligence", "TypeExercice", "IdDemandeReclamation"],
            Ecartees = EcartsDeListe.Ecarter("EXRCC_",
                ("ses chiffres sont sur la meme ligne (CHIFFRES_SEUILS), le numero n'a plus d'objet", "ID_CHPSL"),
                (Saisie, "ETAT_INFO")),
            Jointure = "LEFT JOIN dbo.CHIFFRES_SEUILS AS chf ON chf.CHPSL_ID_CHPSL = EXRCC_ID_CHPSL",
            Complements =
            [
                Chiffre("DUREE", "DureeBilan"), Chiffre("MONNAIE", "Monnaie"), Chiffre("ACTIF", "TotalActif"), Chiffre("CHIFFRE_AFFAIRE", "ChiffreAffaires"),
                Chiffre("RESULTAT", "Resultat"), Chiffre("N_SALARIES", "NombreSalaries"), Chiffre("TOTAL_CAPITAUX_PROPRES", "CapitauxPropres"),
                Chiffre("TOTAL_AUTRES_FONDS_PROPRES", "AutresFondsPropres"), Chiffre("CAPITAL_SOCIAL", "CapitalSocial"),
            ],
            Rendues = new() { ["EXRCC_ID_CHPSL"] = "CASE WHEN f.Monnaie IS NOT NULL THEN f.Id END" },
            Sommes = ["TotalActif", "ChiffreAffaires", "Resultat", "CapitauxPropres", "AutresFondsPropres", "CapitalSocial"],
            Visees = new() { ["IdDossier"] = "DOSSIER_RCS" },
        },
        new("DEPOT_RCS", "Depot", "DPTRC_ID_DPTRC",
        [
            ("DPTRC_ID_DPTRC", "Id"), ("DPTRC_ID_EXRCC", "IdExercice"), ("DPTRC_NUM_DEPOT", "NumeroDepot"), ("DPTRC_DATE", "DateDepot"),
            ("DPTRC_CATEGORIE_DEPOT", "CategorieDepot"), ("DPTRC_SAISIE_SIMPLIFIEE", "EstSaisieSimplifiee"), ("DPTRC_ENVOI_INPI", "EstEnvoyeInpi"),
            ("DPTRC_GRATUIT", "EstGratuit"), ("DPTRC_NUM_DEPOT_ANNULE", "NumeroDepotAnnule"), ("DPTRC_NUM_DEPOT_REMPLACE", "NumeroDepotRemplace"),
            ("DPTRC_SANS_BODACC", "EstSansBodacc"), ("DPTRC_ID_DMTDCA", "IdDepotDemat"),
            ("DPTRC_GUID_VIDIGED_BordereauMandataire", "GuidBordereauMandataire"), ("DPTRC_VIDI_NB_PAGE", "NombrePages"),
            ("DPTRC_DIFFUSABILITE_CONFIDENTIELLE", "EstConfidentiel"), ("DPTRC_DISPENSE_ANNEXE", "EstDispenseAnnexe"),
            ("DPTRC_RESULTAT_CONFIDENTIEL", "EstResultatConfidentiel"), ("DPTRC_PRESENTATION_SIMPLIFIEE", "EstPresentationSimplifiee")
        ])
        {
            Liens = ["IdExercice", "CategorieDepot", "IdDepotDemat"], Visees = new() { ["IdDepotDemat"] = "DEMAT_DCA" },
            Ecartees = EcartsDeListe.Ecarter("DPTRC_",
                (Fichier, "NUMERISE VIDI_TAILLE_DOC"),
                (Saisie, "ETAT_INFO"),
                (Envoi, "ETAT_VAX DATE_MAJ_INTERG DATE_MAJ_INFOG ETAT_TRANSMISSION DATE_MODIF_FLAG_TRANS DATE_MAJ_VAX ID_LTINPI"),
                ("qui a change la confidentialite et quand : la V3 journalise ses gestes dans soc.Journal", "HISTO_DIFFU_CONFI HISTO_RESULTAT_CONFI HISTO_PRESENTATION_SIMPLIFIEE")),
            Numeros = ["NumeroDepot"],
        },
        new("ACTE_DEPOSE", "ActeDepose", "ACTDP_ID_ACDPS",
        [
            ("ACTDP_ID_ACDPS", "Id"), ("ACTDP_ID_DPTRC", "IdDepot"), ("ACTDP_NUM_ORDRE", "Ordre"), ("ACTDP_ABREGE_PIECE", "TypeActe"),
            ("ACTDP_FORME_PIECE", "FormePiece"), ("ACTDP_NATURE_ACTE", "NatureActe"), ("ACTDP_NOMBRE", "Nombre"), ("ACTDP_DATE", "DateActe"),
            ("ACTDP_DESCRIPTION", "Description"), ("ACTDP_NBR_PAGES", "NombrePages"), ("ACTDP_COMMANDABLE", "EstCommandable"),
            ("ACTDP_SANS_DOCUMENT", "EstSansDocument"), ("ACTDP_BD_NUM_TRANSFERE", "EstNumeriseTransfere"), ("ACTDP_GUID_VIDIGED", "GuidDocument"),
            ("ACTDP_VIDI_TAILLE_DOC", "TailleDocument"), ("ACTDP_EMPREINTE_MD5", "EmpreinteMd5"), ("ACTDP_PAGE_GARDE", "AvecPageGarde"),
            ("ACTDP_GUID_VIDIGED_BordereauMandataire", "GuidBordereauMandataire"), ("ACTDP_SAISIE_BILAN_DateSaisieTerminee", "SaisieBilanTermineeLe"),
            ("ACTDP_SAISIE_BILAN_CodeRejet", "CodeRejetBilan"), ("ACTDP_SAISIE_BILAN_MotifRejet", "MotifRejetBilan"),
            ("ACTDP_EDI_INFOGREFFE_Etat_GEIDE", "EtatInfogreffe"), ("ACTDP_EDI_INFOGREFFE_Date_Envoi_GEIDE", "EnvoyeInfogreffeLe"),
            ("ACTDP_EDI_INFOGREFFE_Date_Compte_Rendu_Integration_GEIDE", "CompteRenduInfogreffeLe"),
            ("ACTDP_EDI_INFOGREFFE_Motif_Rejet_GEIDE", "MotifRejetInfogreffe"), ("ACTDP_EDI_INFOGREFFE_Image_ATransferer", "EstImageATransferer"),
            ("ACTDP_INPI_ETAT", "EtatInpi"), ("ACTDP_INPI_ETAT_DATA", "EtatInpiDonnees"), ("ACTDP_CMDWEB_FLUX_ID", "IdFluxCommandeWeb"),
            ("ACTDP_CMDWEB_DATE", "CommandeWebLe"), ("ACTDP_NUM_INFOGREFFE", "NumeroInfogreffe"), ("ACTDP_ID_GED", "NumeroGed"), ("ACTDP_CMDWEB_DATE_ALERTE", "AlerteCommandeWebLe")
        ])
        {
            Liens = ["IdDepot", "TypeActe", "FormePiece", "NatureActe"],
            Ecartees = EcartsDeListe.Ecarter("ACTDP_",
                (Fichier, "SCAN BD_NUM_DATE_MAJ IDGEDEXTERNE VIDIGED_DateControleIndexEtPDF DateArchivage IDAminum PIECE_ISSUE_DEMAT ID_DMCOPJ"),
                ("etat d'une saisie (piece, bilan) que la V3 deduit de ses dates", "ETAT ETAT_PIECE SAISIE_BILAN_SaisieTerminee"),
                (Envoi, "SAISIE_BILAN_ATransfererOCR SAISIE_BILAN_DateMAJATransfererOCR SAISIE_BILAN_ATransfererADD SAISIE_BILAN_DateMAJATransfererADD")),
        },
        new("INSCRIPTION_RCS", "InscriptionRegistre", "INSRC_ID_INSRC",
        [
            ("INSRC_ID_INSRC", "Id"), ("INSRC_NUM_CHRONO", "NumeroChrono"), ("INSRC_TYPE_INS_RCS", "TypeInscription"),
            ("INSRC_DATE_FORMALITE", "DateFormalite"), ("INSRC_ENVOI_INPI", "EstEnvoyeeInpi"), ("INSRC_INPI_ETAT", "EtatInpi"),
            ("INSRC_INPI_IO_ETAT", "EtatEnvoiInpi"), ("INSRC_ID_RGAUT", "IdRegistreAuthentique")
        ])
        {
            Liens = ["TypeInscription", "IdRegistreAuthentique"],
            Ecartees = EcartsDeListe.Ecarter("INSRC_",
                ("date d'effet au principal : 2 inscriptions sur 571 520, aucun ecran ne la lit", "DATE_EFFET_PPAL"),
                (Saisie, "ETAT_INFO"),
                (Envoi, "ID_LTINPI INPI_IO_DATE_ENVOI")),
            Numeros = ["NumeroChrono"],
        },
        new("ACTION_RCS", "Action", "ACTRC_ID_ACTRC",
        [
            ("ACTRC_ID_ACTRC", "Id"), ("ACTRC_ID_DSRCS", "IdDossier"), ("ACTRC_ID_DPTRC", "IdDepot"), ("ACTRC_ID_BDCRC", "IdAnnonceBodacc"),
            ("ACTRC_ID_INSRC", "IdInscriptionRegistre"), ("ACTRC_ID_PSSCF", "IdPassageCfe"), ("ACTRC_ID_NINSC", "IdNonInscrit"),
            ("ACTRC_ID_INSTN", "IdInstance"), ("ACTRC_NUM_ARRIVEE", "NumeroArrivee"), ("ACTRC_DATE_ARRIVEE", "DateArrivee"),
            ("ACTRC_CODE_PROSS", "CodeProcessus"), ("ACTRC_ETAT_ACTION", "EtatAction"), ("ACTRC_SUR_NOTIFICATION", "EstSurNotification")
        ])
        {
            Liens = ["IdDossier", "IdDepot", "IdInscriptionRegistre", "IdPassageCfe", "IdNonInscrit", "IdInstance", "IdAnnonceBodacc"],
            // RIG v2 visait un non-inscrit par le numero de sa table ; la V3 vise son dossier. Un SQL de RIG v2 range en donnee attend le premier.
            Rendues = new()
            {
                ["ACTRC_ID_NINSC"] = "(SELECT n.NumeroNonInscrit FROM rcs.Dossier AS n WHERE n.Id = f.IdNonInscrit)",
                // Une action nee dans la V3 : le processus dit s'il fait suite a la notification d'un autre greffe (MY, RY, ou cinq lettres finissant par 2), comme RIG v2 le decide a la saisie.
                ["ACTRC_SUR_NOTIFICATION"] = "CAST(COALESCE(f.EstSurNotification, CASE WHEN f.CodeProcessus LIKE 'MY%' OR f.CodeProcessus LIKE 'RY%' OR (LEN(f.CodeProcessus) = 5 AND f.CodeProcessus LIKE '%2') THEN 1 ELSE 0 END) AS bit)",
            },
            Ecartees = EcartsDeListe.Ecarter("ACTRC_",
                (Saisie, "ETAT_INFO"),
                ("un depot supprime : soc.LigneSupprimee le garde", "ID_DPTRCH")),
            Numeros = ["NumeroArrivee"],
            Visees = new() { ["IdDossier"] = "DOSSIER_RCS", ["IdNonInscrit"] = "NON_INSCRIT", ["IdAnnonceBodacc"] = "BODACC" },
        },
        new("EVENEMENT_RCS", "EvenementRegistre", "EVNRC_ID_EVNRC",
        [
            ("EVNRC_ID_EVNRC", "Id"), ("EVNRC_ID_ACTRC", "IdAction"), ("EVNRC_NUM_ORDRE", "Ordre"), ("EVNRC_CODE_EVENEMENT_RCS", "TypeEvenement"),
            ("EVNRC_DATE_EFFET", "DateEffet"), ("EVNRC_OBJET_DEPOT", "EstObjetDepot"), ("EVNRC_TEXTE_EVENEMENT", "Texte")
        ])
        {
            Liens = ["IdAction", "TypeEvenement"],
            Ecartees = EcartsDeListe.Ecarter("EVNRC_",
                ("precision ecrite dans le texte de l'evenement : 28 sur 1 587 561, aucun lecteur (modele-cible.md, CODE_PRECISION_EVENEMENT)", "CODE_PRECISION_EVENEMENT")),
        },
        new("MENTION_OBSERVATION", "Mention", "MNTOB_ID_MNOBS",
        [
            ("MNTOB_ID_MNOBS", "Id"), ("MNTOB_ID_DSRCS", "IdDossier"), ("MNTOB_ID_ACTRC", "IdAction"), ("MNTOB_NUM_ORDRE", "Ordre"),
            ("MNTOB_DATE_MENTION", "DateMention"), ("MNTOB_CODE_MENTION", "TypeMention"), ("MNTOB_NUM_MENTION", "NumeroMention"),
            ("MNTOB_DIFFUSABLE", "EstDiffusable"), ("MNTOB_DIFFUSABLE_HISTO", "EstDiffusableHistorique"),
            ("MNTOB_ARTICLE60_A_ENVOYER", "EstArticle60AEnvoyer"), ("MNTOB_NUM_INFOGREFFE", "NumeroInfogreffe")
        ])
        {
            Liens = ["IdDossier", "IdAction", "TypeMention"],
            Ecartees = EcartsDeListe.Ecarter("MNTOB_",
                ("le texte de la mention est sur la meme ligne, le numero n'a plus d'objet", "ID_OFFPC ID_OFFAU ID_OBSRC"),
                ("version d'historique d'une ancienne reprise, qu'aucun ecran de la V3 ne lit", "ID_HSTRC"),
                (Saisie, "ETAT_INFO")),
            Rendues = new() { ["MNTOB_ID_OBSRC"] = "CASE WHEN f.Texte IS NOT NULL THEN f.Id END" },
            Jointure = "LEFT JOIN dbo.OBSERVATION_RCS AS obs ON obs.OBSRC_ID_OBSRC = MNTOB_ID_OBSRC LEFT JOIN dbo.OFFICE_PC AS opc ON opc.OFFPC_ID_OFFPC = MNTOB_ID_OFFPC " +
                       "LEFT JOIN dbo.OFFICE_AUTRE AS oau ON oau.OFFAU_ID_OFFAU = MNTOB_ID_OFFAU LEFT JOIN dbo.MENTION_SPECIAL AS spe ON spe.MNTSP_ID_MNOBS = MNTOB_ID_MNOBS",
            Complements = [new("", "Texte", new Conversion("le texte de la mention, dans celle des trois tables qui le porte", "COALESCE(obs.OBSRC_TEXTE_MENTION, opc.OFFPC_TEXTE_MENTION, oau.OFFAU_TEXTE_MENTION)")),
                new("", "DateJugement", new Conversion("date du jugement (MENTION_SPECIAL)", "spe.MNTSP_JUGEMENT_EN_DATE_DU")),
                new("", "DureeInterdiction", new Conversion("duree de l'interdiction, en mois (MENTION_SPECIAL)", "spe.MNTSP_DUREE_INTERDICTION"))],
            Visees = new() { ["IdDossier"] = "DOSSIER_RCS" },
        },
    ];
}
