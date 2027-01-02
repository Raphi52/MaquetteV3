namespace RigV3.Serveur.Import;

/// <summary>
/// LES MAQUETTES, CE QUE LE GREFFE EDITE ET PAR OU IL L'ENVOIE (lot 35 du plan-ed72ac5b, 01/01/2027) : Base/migrations/EDI-050_maquettes.sql, EDI-051_editions-prevues.sql, EDI-052_imprimantes-institutions.sql ;
/// explique : docs/reconstruction/modele-v3/maquettes-modele.md. Le nom du greffe sur ses documents (PARAM_EDITIONS) rejoint ref.InformationGreffe (ReglesReferentiels.cs) ; les types choisis pour un etat
/// (PRECISER_SELECTION), leur ligne d'edition (ReglesEditions.cs) ; les demandes arrivees par un echange (EDI_DOSSIER), la demande (ReglesDemandes.cs).
/// </summary>
public sealed class ReglesMaquettes : IReglesImport
{
    public string Domaine => Recommandes.Schema;

    public IEnumerable<TableImport> Tables => [.. Maquettes.Tables.Where(t => t.Schema == Domaine).Select(t => t.Regle()), .. Equivalences.Select(Equivalence)];

    /// <summary>« Partenaire » d'edi.EquivalenceCode : les codes que le portail judiciaire d'Infogreffe envoie (motifs, modes de delivrance, types d'assignation).</summary>
    public const string PortailJudiciaire = "PortailJudiciaire";

    /// <summary>La liste des types d'assignation du site du greffe (soc.Reglages).</summary>
    public const string AssignationsDuSite = "AssignationWeb";

    /// <summary>Les types de coffre-fort et le nom que le portail leur donne.</summary>
    public const string CoffreFort = "CoffreFort";

    private static readonly (string Table, string Cle, string Partenaire, ColonneReprise Liste, string Code, string Libelle, ColonneEcartee[] Ecartees)[] Equivalences =
    [
        ("EXPERIAN_CORRESP_EDI", "EXPCE_TYPE|EXPCE_CODE", PortailJudiciaire, new("EXPCE_TYPE", "Liste"), "EXPCE_CODE", "EXPCE_LIBELLE", EcartsDeListe.Ecarter("EXPCE_", (EcartsDeListe.AideSaisie, "UTILISABLE_SAISIE"))),
        ("WEB_PARAMETRAGE", "WBPRM_TYPE|WBPRM_CODE", AssignationsDuSite, new("WBPRM_TYPE", "Liste"), "WBPRM_CODE", "WBPRM_LIBELLE", []),
        ("TYPE_CFEC", "TP_CFEC_TYPE_COFFRE_EXPERIAN", CoffreFort, new("", "Liste", Conversion.Constante("TYPE_COFFRE")), "TP_CFEC_TYPE_COFFRE_EXPERIAN", "TP_CFEC_LIBELLE",
            EcartsDeListe.Ecarter("TP_CFEC_", ("la table de RIG v2 ou chercher le destinataire : le code de la V3 le sait", "TABLE_CONCERNEE"))),
    ];

    private static TableImport Equivalence((string Table, string Cle, string Partenaire, ColonneReprise Liste, string Code, string Libelle, ColonneEcartee[] Ecartees) e)
        => ReglesPersonnes.Regle("edi.EquivalenceCode", e.Table, new OrigineV2(e.Table, e.Cle,
            [new("", "Partenaire", Conversion.Constante(e.Partenaire)), e.Liste, new(e.Code, "CodeGreffe"), new(e.Libelle, "CodePartenaire")])
            {
                ColonnesEcartees = e.Ecartees,
            });
}

/// <summary>Les institutions : ref.Institution.</summary>
public sealed class ReglesInstitutions : IReglesImport
{
    public string Domaine => Referentiels.Schema;

    public IEnumerable<TableImport> Tables => Maquettes.Tables.Where(t => t.Schema == Domaine).Select(t => t.Regle());
}

/// <summary>Les cartes : l'import, et la reecriture du SQL.</summary>
public static class Maquettes
{
    private const string ReglageMoteur = "reglage du moteur d'edition de RIG v2, que la V3 remplace";

    private static (string, string)[] Sous(string prefixe, params (string V2, string V3)[] colonnes) => [.. colonnes.Select(c => (prefixe + c.V2, c.V3))];

    private static ColonneReprise Genre(string genre) => new("", "Genre", Conversion.Constante(genre));

    private static readonly Conversion NonSiVide = new("vide : non", "ISNULL({0}, 0)");

    /// <summary>Les evenements que CEP_EDITION nomme et que la liste du greffe n'a pas : pcol.TypeEvenement les recoit inactifs.</summary>
    internal static readonly CodePorte Evenements = new("CEP_EDITION", "CEPED_CODE_EVE_PRO", "CEPED_CODE_EVE_PRO <> ''");

    public static readonly Recommandes.Table
        Maquette = new("MAQUETTE", "Maquette", "MQTT_CODE_MAQUETTE", Sous("MQTT_",
        [
            ("CODE_MAQUETTE", "Code"), ("LIBELLE", "Libelle"), ("TYPE_MAQUETTE", "Genre"), ("EXTENSION", "Extension"), ("CODE_PROCESSUS_COMPATIBLE", "CodeProcessus"), ("NUM_DOCUMENT", "NumeroDocument"),
            ("NUM_DOCUMENT_DOCX", "NumeroDocumentWord"), ("NUM_DOCUMENT_HTML", "NumeroDocumentHtml"), ("USE_DOCX", "EstWord"), ("ENTETE_FORMAT_PLIEUSE", "AvecEnTetePlieuse"),
        ]))
        {
            Conversions = new()
            {
                ["MQTT_TYPE_MAQUETTE"] = Conversion.VideEnNull, ["MQTT_EXTENSION"] = Conversion.VideEnNull, ["MQTT_CODE_PROCESSUS_COMPATIBLE"] = Conversion.VideEnNull, ["MQTT_NUM_DOCUMENT"] = Conversion.VideEnNull,
                ["MQTT_NUM_DOCUMENT_DOCX"] = Conversion.VideEnNull, ["MQTT_NUM_DOCUMENT_HTML"] = Conversion.VideEnNull, ["MQTT_USE_DOCX"] = NonSiVide, ["MQTT_ENTETE_FORMAT_PLIEUSE"] = NonSiVide,
            },
            Ecartees = EcartsDeListe.Ecarter("MQTT_", ("trace d'une conversion de RIG v2", "INFO_ERREUR_CONVERSION"), (ReglageMoteur, "IS_ENVOI_MAIL_FORMAT_ORIGINE AFFICHER_VDOSSIER")),
        },

        Section = new("SECTION_MAQUETTE", "SectionMaquette", "SCTMQ_CODE_SECTION_MAQUETTE", Sous("SCTMQ_",
            [("CODE_SECTION_MAQUETTE", "Code"), ("LIBELLE", "Libelle"), ("NIVEAU_FUSION", "NiveauFusion"), ("NIVEAU_OCCURRENCE", "NiveauOccurrence"), ("NIVEAU_PERSISTANCE", "NiveauPersistance"), ("REQUETE_SQL", "RequeteOrigine")]))
        {
            Ecartees = EcartsDeListe.Ecarter("SCTMQ_", (ReglageMoteur, "NIVEAU_GENERATION")),
        },

        Modele = new("MODELE_DOCUMENT", "ModeleDocument", "MDDCM_CODE_MODELE_DOCUMENT", Sous("MDDCM_",
            [("CODE_MODELE_DOCUMENT", "Code"), ("LIBELLE", "Libelle"), ("TYPE_MODELE_DOCUMENT", "Type"), ("ACTIF", "EstActif")]))
        {
            EstListe = true, Conversions = new() { ["MDDCM_TYPE_MODELE_DOCUMENT"] = Conversion.VideEnNull }, HorsListe = new([new("COMPOSITION_MODELE", "X_CMPMD_CODE_MODELE_DOCUMENT")]),
        },

        Composition = new("COMPOSITION_MODELE", "CompositionModele", "X_CMPMD_ID_CMPMD", Sous("X_CMPMD_",
            [("ID_CMPMD", "Id"), ("CODE_MODELE_DOCUMENT", "ModeleDocument"), ("CODE_MAQUETTE", "IdMaquette"), ("INDEX", "Ordre")])) { Liens = ["ModeleDocument", "IdMaquette"] },

        Element = new("ELEMENT_FUSION", "ElementFusion", "ELMFS_ID_ELMFS", Sous("ELMFS_",
        [
            ("ID_ELMFS", "Id"), ("REFERENCE", "Reference"), ("VERSION", "Version"), ("NUM_DOCUMENT", "NumeroDocument"), ("PAR_DEFAUT", "EstParDefaut"), ("LARGEUR_MAX_MM", "LargeurMaximale"),
            ("HAUTEUR_MAX_MM", "HauteurMaximale"), ("ROGNER_MM", "Rognage"),
        ])) { Conversions = new() { ["ELMFS_PAR_DEFAUT"] = NonSiVide } },

        Envoi = new("MODE_ENVOI", "ModeEnvoi", "R_MODEENVOI_VALEUR", Sous("R_MODEENVOI_",
            [("VALEUR", "Code"), ("LIBELLE_ECRAN", "Libelle"), ("SIMPLIFIE_EDIT", "LibelleEdition"), ("DEVELOPPE_EDIT", "LibelleDeveloppe"), ("UTILISABLE_SAISIE", "EstActif")]))
        {
            EstListe = true,
            Ecartees = EcartsDeListe.Ecarter("R_MODEENVOI_", (EcartsDeListe.AncienCode, "ISO SYNONYME SYNO_AMITEL SYNO_AGORA SYNO_GAGI SYNO_PARIS"), (EcartsDeListe.AideSaisie, "AIDE_LIGNE CONSIGNES TEXTES_LEGAUX GENRE NOMBRE"),
                (EcartsDeListe.FormeEdition, "ABREGE_EDIT EXHAUSTIF_EDIT"), (EcartsDeListe.Suivi, "DATE_CREATION AUTEUR_CREATION DATE_MODIF AUTEUR_MODIF DATE_DESACTIVATION ETAT")),
        },

        ParEvenement = new("CEP_EDITION", "EditionParEvenement", "CEPED_ID_CEPED", Sous("CEPED_",
        [
            ("ID_CEPED", "Id"), ("CODE_EVE_PRO", "TypeEvenement"), ("TYPE_EP", "Famille"), ("CODE_EDITION", "CodeModele"), ("DESTI_MODE_ENVOI", "Destinataires"), ("CONDITION", "Condition"), ("AUTRE_PARAMETRE", "Parametres"),
        ])) { Liens = ["TypeEvenement"] },

        ParEcran = new("PARAMETRE_LIGNE_EDITION", "EditionParEcran", "PLGEDT_ID_PLGEDT", Sous("PLGEDT_",
        [
            ("ID_PLGEDT", "Id"), ("CODE_PROC", "CodeProcessus"), ("CODE_MODELE_DOC", "CodeModele"), ("MODE_SELECTION", "ModeSelection"), ("IMPRIMANTE", "NomImprimante"), ("SIGNATURE", "Sceau"), ("IMP_BAC", "Bac"),
            ("EMAIL_TYPE", "TypeCourriel"), ("NUM_ORDRE", "Ordre"), ("NB_EXEMPLAIRE", "NombreExemplaires"), ("DIFFERE", "EstDifferee"), ("RECTO_VERSO", "EstRectoVerso"),
        ]))
        {
            Conversions = new() { ["PLGEDT_DIFFERE"] = NonSiVide, ["PLGEDT_RECTO_VERSO"] = NonSiVide },
            Ecartees = EcartsDeListe.Ecarter("PLGEDT_", ("reglage de la fenetre d'edition de RIG v2, qu'aucun ecran de la V3 ne lit", "AFF_AVANT_IMP IMPRIMER NON_SUPPRESSIBLE NON_MODIFIABLE")),
        },

        Variable = new("PSEUDO_VARIABLE", "VariableEdition", "PSDVR_CPT", Sous("PSDVR_", [("CPT", "Id"), ("ID_DEMANDE", "IdDemande"), ("NOM_VARIABLE", "Nom"), ("VALEUR_VARIABLE", "Valeur")]))
        {
            Liens = ["IdDemande"], Jointure = "LEFT JOIN (SELECT dem.DMND_ID_DMND AS Id FROM dbo.DEMANDE AS dem) AS sademande ON sademande.Id = PSDVR_ID_DEMANDE",
            LignesEcartees = [new("sademande.Id IS NULL", "valeur d'une demande effacee : plus aucun document ne la lira")],
        },

        /// <summary>Les types de document de la premiere generation : ceux que les lignes d'edition designent.</summary>
        ModeleLigne = new("CODE_MODELE_DOC", "ModeleEdition", "R_CODEMODELE_VALEUR", Sous("R_CODEMODELE_", [("VALEUR", "Code"), ("LIBELLE_ECRAN", "Libelle"), ("DEVELOPPE_EDIT", "LibelleDocument"), ("VDAS", "EstPieceDuDossier")]))
        {
            EstUneSource = true, Filtre = "f.Genre = N'Ligne'", Complements = [Genre("Ligne"), new("", "EstAuCatalogue", new("le catalogue n'offre que ceux du moteur actuel", "CAST(0 AS bit)"))],
            Conversions = new() { ["R_CODEMODELE_DEVELOPPE_EDIT"] = Conversion.VideEnNull, ["R_CODEMODELE_VDAS"] = NonSiVide },
            Jointure = "LEFT JOIN (SELECT mod.PRMED_CODE AS Id FROM dbo.PARAMETRE_EDITION AS mod) AS actuel ON actuel.Id = R_CODEMODELE_VALEUR",
            LignesEcartees = [new("actuel.Id IS NOT NULL", "le moteur actuel a un modele du meme code : un seul, le sien")],
            Ecartees = EcartsDeListe.Ecarter("R_CODEMODELE_", (EcartsDeListe.AncienCode, "ISO SYNONYME AMITEL AGORA GAGI PARIS"),
                (EcartsDeListe.AideSaisie, "REC_FREQEXPERT REC_AUTH REC_STOP REC_NIV EMI_FREQEXPERT EMI_AUTH EMI_STOP AIDE_LIGNE CONSIGNES TEXTES_LEGAUX UTILISABLE_SAISIE"),
                (EcartsDeListe.FormeEdition, "ABREGE_EDIT SIMPLIFIE_EDIT EXHAUSTIF_EDIT"), (EcartsDeListe.Suivi, "DATE_CREATION AUTEUR_CREATION DATE_MODIF AUTEUR_MODIF DATE_DESACTIVATIO ETAT"),
                (ReglageMoteur, "TYPE_DOC SOUS_TYPE_DOC FORME_DERIVEE PARAM_GREFFE PARAM_COMITE PARAM_AMITEL PORTE_ADRESSE ORIGINE IMPORT REF_IMPORT IDENTITY DATAMATRIX LIBELLE_LIEN_PJ_MAIL")),
        },

        ImprimanteDEdition = new("IMPRIMANTE_EDITION", "Imprimante", "IMPED_NOM_LOGIQUE", Sous("IMPED_", [("NOM_LOGIQUE", "Nom"), ("NOM_PHYSIQUE", "NomPhysique"), ("ONLY_AMITEL", "EstReserveeAmitel")]))
        {
            EstUneSource = true, Filtre = "f.Genre = N'Edition'", Complements = [Genre("Edition")],
        },

        ImprimanteDeLigne = new("IMPRIMANTE_PS", "Imprimante", "R_IMPRIMANTE_VALEUR", Sous("R_IMPRIMANTE_", [("VALEUR", "Nom"), ("ACTIVATION", "EstActive")]))
        {
            EstUneSource = true, Filtre = "f.Genre = N'Ligne'", Complements = [Genre("Ligne")], Conversions = new() { ["R_IMPRIMANTE_ACTIVATION"] = NonSiVide },
            Ecartees = EcartsDeListe.Ecarter("R_IMPRIMANTE_", ("son nom, mot pour mot", "LIBELLE_ECRAN"), (EcartsDeListe.AncienCode, "ISO SYNONYME AMITEL AGORA GAGI PARIS"),
                (EcartsDeListe.AideSaisie, "REC_FREQEXPERT REC_AUTH REC_STOP REC_NIV EMI_FREQEXPERT EMI_AUTH EMI_STOP ETAT UTILISABLE_SAISIE"), (EcartsDeListe.FormeEdition, "ABREGE_EDIT SIMPLIFIE_EDIT DEVELOPPE_EDIT EXHAUSTIF_EDIT"),
                ("commande PostScript de l'ancien moteur : la V3 imprime du PDF", "SB_NORMAL SB_SECURISE SB_TROIS FIN_ENTETE FIN_PAGE AVEC_AGRAFFAGE SANS_AGRAFFAGE AVEC_DECALAGE SANS_DECALAGE RECTO_VERSO RECTO"),
                ("reglage de l'ancien service d'impression, que la V3 remplace", "CONFIG_TYPE EMPLACEMENT_IMP DIFFEREE")),
        },

        Papier = new("TAG_POSTSCRIPT", "PapierImprimante", "TAGPS_NOM_TAG|TAGPS_NOM_IMPRIMANTE", Sous("TAGPS_", [("NOM_IMPRIMANTE", "IdImprimante"), ("NOM_TAG", "TypePapier")]))
        {
            Liens = ["IdImprimante"], Visees = new() { ["IdImprimante"] = "IMPRIMANTE_EDITION" }, Conversions = new() { ["TAGPS_NOM_TAG"] = new("le type de papier, sans « BAC_ »", "SUBSTRING(UPPER({0}), 5, 255)") },
            LignesEcartees = [new("TAGPS_NOM_TAG NOT LIKE 'BAC[_]%'", "commande PostScript de l'ancien moteur : la V3 imprime du PDF")],
            Ecartees = EcartsDeListe.Ecarter("TAGPS_", ("commande PostScript de l'ancien moteur : la V3 imprime du PDF", "CHAINE_POSTSCRIPT BAC_MANUEL")),
            Rendues = new() { ["TAGPS_NOM_IMPRIMANTE"] = "(SELECT imp.Nom FROM edi.Imprimante AS imp WHERE imp.Id = f.IdImprimante)", ["TAGPS_NOM_TAG"] = "CONCAT(N'BAC_', f.TypePapier)" },
        },

        Institution = new("DESTINATAIRE_INSTITUTIONNEL", "Institution", "DTINS_CODE", Sous("DTINS_",
        [
            ("CODE", "Code"), ("TYPE", "Type"), ("LIBELLE", "Libelle"), ("BLOC_ADRESSE", "BlocAdresse"), ("CIVILITE_DEVELOPPEE", "Civilite"), ("FORMULE_POLITESSE", "FormulePolitesse"), ("ADRESSE_MAIL", "Courriel"),
            ("NOM_COFFRE", "NomCoffre"), ("TYPE_COFFRE_EXPERIAN", "TypeCoffre"), ("DATE_DEMARRAGE_COFFRE", "CoffreOuvertLe"), ("NOM_JAL_EDI", "NomEchange"), ("ACTIF", "EstActive"),
        ]))
        {
            Rangee = Referentiels.Schema, Conversions = new() { ["DTINS_ACTIF"] = NonSiVide }, Ecartees = EcartsDeListe.Ecarter("DTINS_", ("cle d'acces a un coffre-fort : un secret ne se recopie pas", "CLE_COFFRE_FORT_X")),
        },

        Requete = new("CNG_REQUETES", "RequeteStatistique", "CNGR_ID_CNGR", Sous("CNGR_", [("ID_CNGR", "Id"), ("ELEMENT", "Element"), ("NUM_ORDRE", "Ordre"), ("IS_REQUETE", "EstRequete"), ("REQUETE_SQL", "Requete")]))
        {
            LignesEcartees = [new("CNGR_ELEMENT IS NULL", "requete d'aucune case du tableau")],
            Ecartees = EcartsDeListe.Ecarter("CNGR_", ("reglage de l'export Excel de RIG v2, que la V3 ecrit elle-meme", "NOEUD_PERE LIBELLE CELLULE_XLS FORMULE_XLS IS_SUPPRIME NUM_CNGTC_CGJC")),
        },

        Copie = new("CODE_DOCUMENT", "TypeCopie", "R_CODEDOCUME_VALEUR", Sous("R_CODEDOCUME_", [("VALEUR", "Code"), ("LIBELLE_ECRAN", "Libelle"), ("DEVELOPPE_EDIT", "LibelleDeveloppe"), ("CODE_TARIF", "CodeTarif"), ("UTILISABLE_SAISIE", "EstActif")]))
        {
            EstListe = true,
            Ecartees = EcartsDeListe.Ecarter("R_CODEDOCUME_", (EcartsDeListe.AncienCode, "ISO SYNONYME AMITEL AGORA GAGI PARIS"), (EcartsDeListe.AideSaisie, "REC_FREQEXPERT REC_AUTH REC_STOP REC_NIV EMI_FREQEXPERT EMI_AUTH EMI_STOP"),
                (EcartsDeListe.FormeEdition, "ABREGE_EDIT SIMPLIFIE_EDIT EXHAUSTIF_EDIT"), (EcartsDeListe.Suivi, "DATE_CREATION AUTEUR_CREATION DATE_MODIF AUTEUR_MODIF DATE_DESACTIVATION ETAT")),
        };

    /// <summary>PARAM_EDITIONS : le nom du greffe tel que ses documents l'ecrivent, une ligne, dans celle du greffe (ref.InformationGreffe).</summary>
    public static readonly (string V2, string V3)[] DuGreffe = Sous("PRMED_",
        ("NOM_MIN", "Nom"), ("NOM_MAJ", "NomMajuscule"), ("DE_NOM_MIN", "DeNom"), ("DE_NOM_MAJ", "DeNomMajuscule"), ("VILLE_MIN", "VilleEdition"), ("VILLE_MAJ", "VilleMajuscule"), ("DE_VILLE_MIN", "DeVille"),
        ("DE_VILLE_MAJ", "DeVilleMajuscule"), ("ABREGE_MIN", "NomAbrege"), ("ABREGE_MAJ", "NomAbregeMajuscule"), ("ADRESSE_MIN", "AdresseComplete"), ("ADRESSE_MAJ", "AdresseMajuscule"), ("ADRESSE_ENTETE1", "AdresseEnTete"),
        ("ADRESSE_ENTETE2", "AdresseEnTeteSuite"), ("TELEPHONE", "Telephone"), ("TELECOPIE", "Telecopie"), ("ADRESSE_TRIBUNAL", "AdresseTribunal"));

    internal static readonly string NomDuGreffeV2 = $"PARAM_EDITIONS AS (SELECT {string.Join(", ", DuGreffe.Select(c => $"f.{c.V3} AS [{c.V2}]"))} FROM ref.InformationGreffe AS f)";

    public static readonly Recommandes.Table[] Tables =
        [Maquette, Section, Modele, Composition, Element, Envoi, ParEvenement, ParEcran, Variable, ModeleLigne, ImprimanteDEdition, ImprimanteDeLigne, Papier, Institution, Requete, Copie];
}
