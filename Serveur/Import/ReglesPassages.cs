namespace RigV3.Serveur.Import;

/// <summary>
/// LES PASSAGES AU CENTRE DE FORMALITES, LES NOTES ET LES PETITES LISTES DU REGISTRE (lot 27 du plan-ed72ac5b, 24/12/2026). Base/migrations/RCS-012_passages.sql ; modele-cible.md § 4.3 et § 4.4 ;
/// explique : docs/reconstruction/modele-v3/registre.md § 10.
///
/// UNE LIASSE, UNE LIGNE. RIG v2 coupe en deux une liasse recue : son passage (PASSAGE_CFE) et son signataire (INFO_CFE). Le second se fond dans le premier. Le numero du passage ne change pas :
/// rcs.Action et des tables que d'autres lots reprennent (PASSAGE_CFE_COR, DEMAT_NOTIF) le visent.
///
/// Mesure sur RIG_DEV entier le 24/12/2026 (lecture seule) : 523 103 passages, dont 271 197 signes et 598 d'aucune action ; 7 762 signataires d'aucun passage ; 230 549 notes ; 42 saisines du
/// juge ; 254 pieces par defaut ; 3 194 registres, que 563 955 inscriptions visent.
/// </summary>
public sealed class ReglesPassages : IReglesImport
{
    private const string Saisie = "etat de la saisie dans RIG v2, qu'aucun ecran de la V3 ne lit", Fichier = "taille ou archivage d'un fichier de la GED, que la V3 lit dans la GED elle-meme",
        Envoi = "etat d'un envoi de RIG v2 : la V3 suit les siens dans edi", Liasse = "case de l'ancienne liasse du CFE, qu'aucun ecran de la V3 ne lit",
        Inscription = "INSCRIPTION", Info = "INFO_CFE", ActionV2 = "NOTE_ACTION_RCS", DossierV2 = "NOTE_DOSSIER_RCS", SureteV2 = "ZONE_NOTE";

    public string Domaine => "rcs";

    public IEnumerable<TableImport> Tables => [LesPassages, NotesAction, NotesDossier, NotesSurete, Saisines, Pieces, Registres];

    /// <summary>Un oui/non que RIG v2 laissait parfois sans reponse, la ou la V3 n'a que oui ou non.</summary>
    private static readonly Conversion Non = new("sans reponse : non", "ISNULL({0}, 0)");

    /// <summary>Une colonne du signataire, lue sur sa ligne d'INFO_CFE. <paramref name="oui"/> : un oui/non ; sans signataire, non.</summary>
    private static ColonneReprise Signe(string v2, string v3, bool oui = false)
        => new("", v3, new Conversion("le signataire de la liasse (INFO_CFE)", oui ? $"ISNULL(inf.INFCF_{v2}, 0)" : $"inf.INFCF_{v2}"));

    private static TableImport LesPassages => ReglesPersonnes.Regle("rcs.PassageCfe", null, new OrigineV2("PASSAGE_CFE", "PSSGC_ID_PSSCF",
        [
            new("PSSGC_ID_PSSCF", "Id"), new("PSSGC_CFE", "CentreFormalites"), new("PSSGC_TYPE_LIASSE_CFE", "TypeLiasse", Conversion.VideEnNull),
            new("PSSGC_NUM_LIAISON", "NumeroLiaison", Conversion.VideEnNull), new("PSSGC_NUM_LIAISON_OLD", "AncienNumeroLiaison"), new("PSSGC_NUM_UNIQUE_ID", "SirenDeclare"), new("PSSGC_DATE_CFE", "DateCfe"), new("PSSGC_DATE_MAJ", "ModifieLe"),
            new("PSSGC_DIRECT", "EstDirect"), new("PSSGC_EMISSION_EDI", "EstTransmisEdi", Non), new("PSSGC_IS_DEMAT", "EstDematerialise"),
            new("PSSGC_CCI", "EstChambreCommerce", Non), new("PSSGC_RM", "EstChambreMetiers", Non), new("PSSGC_CA", "EstChambreAgriculture", Non),
            Signe("SIGNATAIRE", "Signataire"), Signe("QUALITE_SIGNATAIRE", "QualiteSignataire"), Signe("LIEU_SIGNATURE", "LieuSignature"), Signe("DATE_SIGNATURE", "DateSignature"),
            Signe("ID_ADRBS_SIGNATAIRE", "IdAdresseSignataire"), Signe("DENOMINATION_CORRESPONDANCE", "Correspondant"), Signe("ID_ADRBS_CORRESPONDANCE", "IdAdresseCorrespondance"),
            Signe("TEL_CORRESPONDANCE", "Telephone"), Signe("TEL_CORRESPONDANCE_2", "SecondTelephone"), Signe("FAX_CORRESPONDANCE", "Telecopie"), Signe("MAIL_CORRESPONDANCE", "Courriel"), Signe("OBSERV_DECLARANT", "Observations"),
            new("", "EstSignataireTiers", new Conversion("ni le representant legal ni le declarant, d'apres les cases de la liasse",
                "CAST(CASE WHEN inf.INFCF_REPRSENTANT_LEGAL = 1 OR inf.INFCF_LE_DECLARANT = 1 THEN 0 WHEN inf.INFCF_REPRSENTANT_LEGAL = 0 AND inf.INFCF_LE_DECLARANT = 0 THEN 1 END AS bit)")),
            Signe("SIGNAL_INCOMPLET", "EstIncomplet", oui: true), Signe("NON_DIFFUSION_PUBLIC", "EstNonDiffusable", oui: true),
            new("PSSGC_VIDI_GUID_LIASSE", "GuidLiasse"), new("PSSGC_VIDI_NB_PAGE_LIASSE", "PagesLiasse"), new("PSSGC_VIDI_GUID_LIASSE1", "GuidFeuillet1"),
            new("PSSGC_VIDI_NB_PAGE_LIASSE1", "PagesFeuillet1"), new("PSSGC_VIDI_GUID_PJ", "GuidPieces"), new("PSSGC_VIDI_NB_PAGE_PJ", "PagesPieces"),
        ])
        {
            Jointure = $"LEFT JOIN dbo.{Info} AS inf ON inf.INFCF_ID_INFCF = PSSGC_ID_INFCF",
            Jointes =
            [
                new(Info, "INFCF_ID_INFCF", "INFCF_ID_INFCF = PSSGC_ID_INFCF")
                {
                    Seules = new("1 = 1", "signataire d'une liasse que RIG v2 a effacee : aucun passage ne le vise"),
                    Ecartees =
                    [
                        .. EcartsDeListe.Ecarter("INFCF_",
                            ("la qualite du signataire, que la meme ligne dit en toutes lettres : EstSignataireTiers garde ce que la liasse envoyee en lit", "MANDATAIRE AUTRE_PERSONNE"),
                            (Liasse, "MINORITAIRE MAJORITAIRE CJ_ASSOCIE_OUI CJ_ASSOCIE_NON STE_ASSOCIE_OUI STE_ASSOCIE_NON FISCAL_DECLARATION_CFE ASSUJETISSEMENT_IS REGIMES FISCAL_FRANCHISE_TVA_CFE " +
                                     "FISCAL_OPTION_TVA_CFE VILLE_IMPO DATE_ENREG DATE_EXO_CPTABLE CREANCES_DETTES AUTO_MS_OUI AUTO_MS_NON AUTO_COT_TRI AUTO_COT_MEN AUTO_BNC AUTO_LIBE TIERS_NON_ASSOCIE")),
                        ReglesPersonnes.SousAdresse("INFCF_ID_SSADR_SIGNATAIRE_X", "INFCF_ID_ADRBS_SIGNATAIRE"),
                        ReglesPersonnes.SousAdresse("INFCF_ID_SSADR_CORRESPONDANCE_X", "INFCF_ID_ADRBS_CORRESPONDANCE"),
                    ],
                },
            ],
            ColonnesEcartees = EcartsDeListe.Ecarter("PSSGC_",
                ("son signataire est sur la meme ligne, le numero n'a plus d'objet", "ID_INFCF"), ("« 0 » partout, non pertinent (523 103 sur 523 103)", "ETAT_CFE"),
                (Fichier, "VIDI_DATE_ARCHIVAGE VIDI_EXT_AMINUM_ID_DOC VIDI_TAILLE_LIASSE VIDI_TAILLE_PJ VIDI_TAILLE_LIASSE1"), (Envoi, "ENVOI_LIASSE1_ETAT ENVOI_LIASSE1_DATEREP")),
        },
        ("IdAdresseSignataire", "ADRESSE_BASE"), ("IdAdresseCorrespondance", "ADRESSE_BASE"), ("CentreFormalites", null), ("TypeLiasse", null));

    // ------------------------------------------------------------------------------------------------ Les notes

    private static TableImport NotesAction => ReglesPersonnes.Regle("rcs.Note", ActionV2, new OrigineV2(ActionV2, "NACRC_ID_NACRC",
        [
            new("NACRC_ID_ACTRC", "IdAction"), new("NACRC_NUM_ORDRE", "Ordre"), new("NACRC_TEXTE_NOTE", "Texte"), new("NACRC_ORIGINE_NOTE", "Origine", Conversion.VideEnNull),
            new("NACRC_DIFFUSABLE", "EstDiffusable"), new("NACRC_DIFFUSABLE_1ER_EXTRAIT", "EstDiffusablePremierExtrait"),
        ])
        {
            ColonnesEcartees = EcartsDeListe.Ecarter("NACRC_", (Saisie, "ETAT_INFO"), ("« transfert mention ok » partout (197 032 sur 197 038)", "TITRE_NOTE"), (Envoi, "DATE_MAJ_INFOG DATE_MAJ_INTERG ETAT_VAX")),
        }, ("IdAction", null));

    /// <summary>La note d'un dossier garde son numero : la fiche « Informations du dossier » et son journal la nomment par lui.</summary>
    private static TableImport NotesDossier => ReglesPersonnes.Regle("rcs.Note", DossierV2, new OrigineV2(DossierV2, "NDSRC_ID_NDSRC_",
        [new("NDSRC_ID_NDSRC_", "Id"), new("NDSRC_ID_DSRCS", "IdDossier"), new("NDSRC_NUM_ORDRE", "Ordre"), new("NDSRC_TEXTE_NOTE", "Texte")])
        { ColonnesEcartees = EcartsDeListe.Ecarter("NDSRC_", (Saisie, "ETAT_INFO")) }, ("IdDossier", "DOSSIER_RCS"));

    private static TableImport NotesSurete => ReglesPersonnes.Regle("rcs.Note", SureteV2, new OrigineV2(SureteV2, "ZNNT_ID_ZNNT",
        [new("ZNNT_ID_INSCR", "IdSurete"), new("ZNNT_DATE", "EcriteLe"), new("ZNNT_TEXTE", "Texte"), new("ZNNT_PUBLIABLE", "EstDiffusable")]), ("IdSurete", null));

    // ------------------------------------------------------------------------------------------------ Le juge, les pieces par defaut, les registres scelles

    private static TableImport Saisines => ReglesPersonnes.Regle("rcs.SaisineJuge", null, new OrigineV2("PROCEDURE_JUGE_RCS", "PRJRC_ID_PRJRC",
        [
            new("PRJRC_ID_PRJRC", "Id"), new("PRJRC_ID_ACTRC", "IdAction"), new("PRJRC_NUM_ORDRE", "Ordre"), new("PRJRC_ETAT_JUGE_RCS", "Etat"), new("PRJRC_DATE_JUGE", "DateJuge"),
            new("PRJRC_DATE_PARQUET", "DateParquet"), new("PRJRC_DATE", "DateDecision"), new("PRJRC_NUMERO", "NumeroDecision"), new("PRJRC_TYPE_DECISION", "TypeDecision", Conversion.VideEnNull),
            new("PRJRC_SENS_GENERAL", "SensDecision", Conversion.VideEnNull), new("PRJRC_COMPETENCE_CIVILE", "EstCompetenceCivile"),
        ]), ("IdAction", null), ("TypeDecision", null), ("SensDecision", null));

    private static TableImport Pieces => ReglesPersonnes.Regle("rcs.PieceParDefaut", null, new OrigineV2("ABREGE_PIECE_DEFAUT", "R_ABREGEPIEC_CLE",
        [
            new("R_ABREGEPIEC_VALEUR", "TypeEvenement"), new("R_ABREGEPIEC_CODE_ABREGE_PIECE", "TypeActe"), new("R_ABREGEPIEC_FORME_JURIDIQUE", "FamilleForme", Conversion.VideEnNull),
            new("R_ABREGEPIEC_PROCESSUS", "CodeProcessus", Conversion.VideEnNull), new("R_ABREGEPIEC_NO_ORDRE", "Ordre"),
        ])
        {
            Jointure = "LEFT JOIN dbo.CODE_EVENEMENT_RCS AS evt ON evt.R_CODEEVENEM_VALEUR = R_ABREGEPIEC_VALEUR",
            Ecartees = [new("evt.R_CODEEVENEM_VALEUR IS NULL", "piece d'un evenement que la liste de RIG v2 n'a pas : jamais proposee")],
            ColonnesEcartees = EcartsDeListe.Ecarter("R_ABREGEPIEC_", (EcartsDeListe.Suivi, "DATE_CREATION AUTEUR_CREATION DATE_MODIF AUTEUR_MODIF ETAT UTILISABLE_SAISIE"),
                ("deux fois la meme piece permise : 16 lignes, qu'aucun ecran de la V3 ne lit", "DOUBLONS")),
        }, ("TypeEvenement", null), ("TypeActe", null));

    private static TableImport Registres => ReglesPersonnes.Regle("rcs.RegistreAuthentique", null, new OrigineV2("REGISTRE_AUTHENTIQUE", "RGAUT_ID_RGAUT",
        [
            new("RGAUT_ID_RGAUT", "Id"), new("RGAUT_NUM_REGISTRE", "Numero"), new("RGAUT_ID_LGEDT", "IdLigneEdition"), new("RGAUT_ID_UTLST", "IdCompte"), new("RGAUT_DATE_CERTIFICAT", "CertifieLe"),
            new("RGAUT_MIN", "Premier"), new("RGAUT_MAX", "Dernier"), new("RGAUT_DATE_MIN", "Du"), new("RGAUT_DATE_MAX", "Au"),
        ])
        { ColonnesEcartees = EcartsDeListe.Ecarter("RGAUT_", ("« F » partout : le registre des formalites (3 194 sur 3 194)", "TYPE_REGISTRE"), ("« 1 » partout (3 194 sur 3 194)", "ETAT_REGISTRE")) },
        ("IdLigneEdition", "LIGNE_EDITION"), ("IdCompte", null)) with { Numeros = [new("Numero", "SELECT RGAUT_NUM_REGISTRE FROM dbo.REGISTRE_AUTHENTIQUE")] };
}

/// <summary>
/// LES CARTES DES PASSAGES, DES NOTES ET DES REGISTRES : chaque table de RIG v2, sa table neuve et ses colonnes. La fiche « Informations du dossier » et un SQL de RIG v2 range en donnee les lisent.
/// </summary>
public static class Passages
{
    private static (string, string)[] Sous(string prefixe, params (string V2, string V3)[] colonnes) => [.. colonnes.Select(c => (prefixe + c.V2, c.V3))];

    public static readonly Registre.Table
        Passage = new("PASSAGE_CFE", "PassageCfe", "PSSGC_ID_PSSCF", Sous("PSSGC_",
        [
            ("ID_PSSCF", "Id"), ("CFE", "CentreFormalites"), ("TYPE_LIASSE_CFE", "TypeLiasse"), ("NUM_LIAISON", "NumeroLiaison"), ("NUM_LIAISON_OLD", "AncienNumeroLiaison"), ("NUM_UNIQUE_ID", "SirenDeclare"), ("DATE_CFE", "DateCfe"),
            ("DATE_MAJ", "ModifieLe"), ("DIRECT", "EstDirect"), ("EMISSION_EDI", "EstTransmisEdi"), ("IS_DEMAT", "EstDematerialise"), ("CCI", "EstChambreCommerce"), ("RM", "EstChambreMetiers"), ("CA", "EstChambreAgriculture"), ("VIDI_GUID_LIASSE", "GuidLiasse"), ("VIDI_NB_PAGE_LIASSE", "PagesLiasse"),
            ("VIDI_GUID_LIASSE1", "GuidFeuillet1"), ("VIDI_NB_PAGE_LIASSE1", "PagesFeuillet1"), ("VIDI_GUID_PJ", "GuidPieces"), ("VIDI_NB_PAGE_PJ", "PagesPieces"),
        ])) { Rendues = new() { ["PSSGC_ID_INFCF"] = "f.Id" } },
        Signataire = new("INFO_CFE", "PassageCfe", "INFCF_ID_INFCF", Sous("INFCF_",
        [
            ("ID_INFCF", "Id"), ("SIGNATAIRE", "Signataire"), ("QUALITE_SIGNATAIRE", "QualiteSignataire"), ("LIEU_SIGNATURE", "LieuSignature"), ("DATE_SIGNATURE", "DateSignature"), ("ID_ADRBS_SIGNATAIRE", "IdAdresseSignataire"),
            ("DENOMINATION_CORRESPONDANCE", "Correspondant"), ("ID_ADRBS_CORRESPONDANCE", "IdAdresseCorrespondance"), ("TEL_CORRESPONDANCE", "Telephone"), ("TEL_CORRESPONDANCE_2", "SecondTelephone"), ("FAX_CORRESPONDANCE", "Telecopie"), ("MAIL_CORRESPONDANCE", "Courriel"),
            ("OBSERV_DECLARANT", "Observations"), ("SIGNAL_INCOMPLET", "EstIncomplet"), ("NON_DIFFUSION_PUBLIC", "EstNonDiffusable"),
        ])),
        NoteAction = new("NOTE_ACTION_RCS", "Note", "NACRC_ID_NACRC", Sous("NACRC_",
            [("ID_NACRC", "Id"), ("ID_ACTRC", "IdAction"), ("NUM_ORDRE", "Ordre"), ("TEXTE_NOTE", "Texte"), ("ORIGINE_NOTE", "Origine"), ("DIFFUSABLE", "EstDiffusable"), ("DIFFUSABLE_1ER_EXTRAIT", "EstDiffusablePremierExtrait")]))
            { Filtre = "f.IdAction IS NOT NULL" },
        NoteDossier = new("NOTE_DOSSIER_RCS", "Note", "NDSRC_ID_NDSRC_", Sous("NDSRC_", [("ID_NDSRC_", "Id"), ("ID_DSRCS", "IdDossier"), ("NUM_ORDRE", "Ordre"), ("TEXTE_NOTE", "Texte")]))
            { Filtre = "f.IdDossier IS NOT NULL" },
        NoteSurete = new("ZONE_NOTE", "Note", "ZNNT_ID_ZNNT", Sous("ZNNT_", [("ID_ZNNT", "Id"), ("ID_INSCR", "IdSurete"), ("DATE", "EcriteLe"), ("TEXTE", "Texte"), ("PUBLIABLE", "EstDiffusable")]))
            { Filtre = "f.IdSurete IS NOT NULL" },
        Saisine = new("PROCEDURE_JUGE_RCS", "SaisineJuge", "PRJRC_ID_PRJRC", Sous("PRJRC_",
        [
            ("ID_PRJRC", "Id"), ("ID_ACTRC", "IdAction"), ("NUM_ORDRE", "Ordre"), ("ETAT_JUGE_RCS", "Etat"), ("DATE_JUGE", "DateJuge"), ("DATE_PARQUET", "DateParquet"), ("DATE", "DateDecision"),
            ("NUMERO", "NumeroDecision"), ("TYPE_DECISION", "TypeDecision"), ("SENS_GENERAL", "SensDecision"), ("COMPETENCE_CIVILE", "EstCompetenceCivile"),
        ])),
        Scelle = new("REGISTRE_AUTHENTIQUE", "RegistreAuthentique", "RGAUT_ID_RGAUT", Sous("RGAUT_",
        [
            ("ID_RGAUT", "Id"), ("NUM_REGISTRE", "Numero"), ("ID_LGEDT", "IdLigneEdition"), ("ID_UTLST", "IdCompte"), ("DATE_CERTIFICAT", "CertifieLe"), ("MIN", "Premier"), ("MAX", "Dernier"),
            ("DATE_MIN", "Du"), ("DATE_MAX", "Au"),
        ])) { Rendues = new() { ["RGAUT_ID_UTLST"] = "(SELECT cpt.IdV2 FROM soc.Compte AS cpt WHERE cpt.Id = f.IdCompte)" } };

    public static readonly IReadOnlyList<CarteTable> Tables = [Passage, Signataire, NoteAction, NoteDossier, NoteSurete, Saisine, Scelle];
}
