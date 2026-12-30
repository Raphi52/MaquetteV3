namespace RigV3.Serveur.Import;

/// <summary>
/// LES ETABLISSEMENTS (lot 27 du plan-ed72ac5b, 24/12/2026) : ou un inscrit ou un non-inscrit exerce, ce qu'il y exerce, d'ou vient son fonds. Base/migrations/RCS-010_etablissements.sql ;
/// modele-cible.md § 4.2 ; explique : docs/reconstruction/modele-v3/registre.md § 8.
///
/// LE LIEN CHANGE DE SENS. RIG v2 : l'etablissement pointe son activite, sa mutation, sa location-gerance. Ici chacune dit son etablissement et son dossier. Deux etablissements de RIG v2 qui
/// pointent la meme activite (2 cas sur 326 348) en ont donc une chacun, aux memes valeurs (<see cref="ActivitesPartagees"/>).
///
/// QUI EST QUI. Une personne de l'entourage a sa personne a elle ; une societe rejoint une personne connue sur deux preuves ensemble, le meme SIREN valide ET le meme nom, comme une societe
/// dirigeante (<see cref="ReglesDirigeants"/>).
///
/// Mesure sur RIG_DEV entier le 24/12/2026 (lecture seule) : 509 184 etablissements, dont 38 485 de non-inscrits et 6 de personne ; 449 248 activites, dont 2 450 de rien ; 2 737 branches ;
/// 87 127 personnes d'entourage, dont 2 788 de rien ; 36 141 mutations et 5 977 locations-gerances, dont 97 et 15 d'aucun etablissement.
/// </summary>
public sealed class ReglesEtablissements : IReglesImport
{
    private const string
        Saisie = "etat de la saisie dans RIG v2, qu'aucun ecran de la V3 ne lit",
        Liasse = "case de l'ancienne liasse du CFE, qu'aucun ecran de la V3 ne lit",
        AutreSens = "le lien va dans l'autre sens : la ligne visee dit son etablissement",
        DansLeLien = "l'un ou l'autre, jamais les deux : repris dans IdDossier",
        DossierV2 = "DOSSIER_RCS", NonInscritV2 = "NON_INSCRIT", Selon = LienImport.SelonLaLigne;

    public string Domaine => "rcs";

    public IEnumerable<TableImport> Tables =>
    [
        .. Etablissements.Listes.Select(l => l.Regle()),
        LesEtablissements, Activites, ActivitesPartagees, Branches, Conditions, PersonnesEntourage, IdentitesEntourage, LEntourage, Mutations, Locations,
        DomainesSociete, DomainesEtablissement, Exterieures, PersonnesHeritieres, IdentitesHeritieres, Patrimoines,
    ];

    private static Conversion Existe(string alias) => new("l'action, si elle existe encore", $"{alias}.ACTRC_ID_ACTRC") { Vides = $"{alias}.ACTRC_ID_ACTRC IS NULL" };

    private static ColonneReprise De(string v3, string motif, string expression) => new("", v3, new Conversion(motif, expression));

    // ------------------------------------------------------------------------------------------------ L'etablissement

    private const string Etablissement = "ETABLISSEMENT", CleEtablissement = "ETBLS_ID_ETBLS";

    /// <summary>Une mutation ou une location que deux etablissements pointeraient : l'un des deux la perdrait. Aucun cas dans RIG_DEV ; ailleurs, un ecart le dirait.</summary>
    private static ColonneEcartee UnSeul(string colonne)
        => new(colonne, AutreSens, $"{{0}} NOT IN (SELECT dbl.{colonne} FROM dbo.{Etablissement} AS dbl WHERE dbl.{colonne} IS NOT NULL GROUP BY dbl.{colonne} HAVING COUNT(*) > 1)");

    private static readonly Conversion SonDossier = Conversion.LUnOuLAutre((DossierV2, "ETBLS_ID_DSRCS"), (NonInscritV2, "ETBLS_ID_NINSC"));

    private static readonly LignesEcartees DePersonne = new("ETBLS_ID_DSRCS IS NULL AND ETBLS_ID_NINSC IS NULL", "etablissement d'aucun dossier ni non-inscrit");

    private static TableImport LesEtablissements => ReglesPersonnes.Regle("rcs.Etablissement", null, new OrigineV2(Etablissement, CleEtablissement,
        [
            new(CleEtablissement, "Id"), new("ETBLS_ID_DSRCS", "IdDossier", SonDossier),
            new("ETBLS_NUM_ORDRE", "Ordre"), new("ETBLS_TYPE_ADRESSE", "TypeAdresse"), new("ETBLS_ID_ADRBS", "IdAdresse"),
            new("ETBLS_ID_ACTRC", "IdActionOuverture", Existe("ouv")), new("ETBLS_ID_ACTRC_FIN", "IdActionFermeture", Existe("fer")),
            new("ETBLS_DATE_DEBUT", "DateDebut"), new("ETBLS_SUPPRIM_DATE_FIN", "DateFin"), new("ETBLS_SUPPRIME", "EstSupprime"),
            new("ETBLS_ETAT_ETBLS_CFE", "Etat", Conversion.VideEnNull), new("ETBLS_CATEGORIE_ETBLS_CFE", "Categorie", Conversion.VideEnNull),
            new("ETBLS_DESTINATION_ETBLS_CFE", "Destination", Conversion.VideEnNull), new("ETBLS_DESTINATION_AUTRE", "AutreDestination"),
            new("ETBLS_ORIGINE_FONDS", "OrigineFonds", Conversion.VideEnNull), new("ETBLS_TEXTE_ORIGINE", "TexteOrigine"),
            new("ETBLS_MODE_EXPLOITATION", "ModeExploitation", Conversion.VideEnNull), new("ETBLS_TEXTE_EXPLOITATION", "TexteExploitation"),
            new("ETBLS_STATUT_LOCAL", "StatutLocal", Conversion.VideEnNull), new("ETBLS_FIN_DEROGATOIRE", "DateFinDerogation"), new("ETBLS_DATE_DOMICILIATION", "DateDomiciliation"),
            new("ETBLS_DOMICILIATAIRE", "Domiciliataire"), new("ETBLS_SIREN_DOMICI", "SirenDomiciliataire"), new("ETBLS_CODE_GREFFE_2", "GreffeDomiciliataire", Conversion.VideEnNull),
            new("ETBLS_RCS_DOMICI", "RcsDomiciliataire"), new("ETBLS_ENSEIGNE", "Enseigne"), new("ETBLS_NOM_COMMERCIAL", "NomCommercial"), new("ETBLS_NIC", "Nic"),
            new("ETBLS_CODE_GREFFE", "CodeGreffe", Conversion.VideEnNull), new("ETBLS_NUM_GESTION", "NumeroGestion"), new("ETBLS_CODE_ADRESSE_BODACC", "CodeAdresseBodacc"),
            new("ETBLS_NUM_INFOGREFFE", "NumeroInfogreffe"), new("ETBLS_TEXTE_LIBRE", "TexteLibre"), new("ETBLS_ACTIVITE_IDEM", "EstActiviteIdentique"), new("ETBLS_ADRESSE_IDEM", "EstAdresseIdentique", Non),
            new("ETBLS_COMMERCIAL", "EstCommercial"), new("ETBLS_1ER_OUVERT_EN_FRANCE", "EstPremierEnFrance"), new("ETBLS_AMBULANT", "EstAmbulant"), new("ETBLS_DEJA_CONNU_TRANSFERT", "EstDejaConnu"),
            new("ETBLS_GREFFE_HR_RESTE_ACT_OUI", "ResteEnActivite"), new("ETBLS_GREFFE_HR_RESTE_ACT_NON", "CesseActivite"), new("ETBLS_PEA_OUI", "AvecPea"), new("ETBLS_PEA_NON", "SansPea"),
            new("ETBLS_PRESENCE_SALARIE_OUI", "AvecSalarie"), new("ETBLS_PRESENCE_SALARIE_NON", "SansSalarie"), new("ETBLS_NB_SALARIES", "NombreSalaries"),
            new("ETBLS_NB_SALARIES_ENTREPRISE", "NombreSalariesEntreprise"), new("ETBLS_NB_APPRENTIS", "NombreApprentis"), new("ETBLS_DATE_SALARIES", "DateEmbauche"),
            new("ETBLS_DATE_CES_EMPLOI_SALARIE", "DateFinEmploi"), new("ETBLS_ATTENTE_PIECE", "EstEnAttentePiece"), new("ETBLS_PIECE_ATTENDUE", "PieceAttendue"),
            new("ETBLS_LIEU_ETRANGER", "LieuEtranger"), new("ETBLS_NUM_ETRANGER", "NumeroEtranger"), .. Etranger("ETBLS_"),
        ])
        {
            Jointure = "LEFT JOIN dbo.ACTION_RCS AS ouv ON ouv.ACTRC_ID_ACTRC = ETBLS_ID_ACTRC LEFT JOIN dbo.ACTION_RCS AS fer ON fer.ACTRC_ID_ACTRC = ETBLS_ID_ACTRC_FIN",
            EstChoisie = true,
            Ecartees = [DePersonne],
            ColonnesEcartees =
            [
                new("ETBLS_ID_ACTVT", AutreSens, ColonneEcartee.Toutes), UnSeul("ETBLS_ID_LOI56"), UnSeul("ETBLS_ID_MTFND"),
                .. EcartsDeListe.Ecarter("ETBLS_", (Saisie, "ETAT_INFO"), (DansLeLien, "ID_NINSC"),
                    ("vrai partout (509 184 sur 509 184)", "PERMANENT"),
                    ("seconde categorie, celle d'un siege qui change : 3 291 lignes, qu'aucun ecran de la V3 ne lit", "CATEGORIE_ETBLS_CFE_2"),
                    (Liasse, "PREM_SALARIE_OUI PREM_SALARIE_NON DATE_EFFET DATE_DEPOT NUM_DEPOT JOURNAL_ANNONCES DATE_JAL"),
                    ("le nom du precedent proprietaire, recopie de sa ligne : rcs.Entourage le porte", "DENOMINATION_AP"),
                    ("adresse et NIC d'avant une correction de la liasse : 3 289 lignes, dont 2 877 egales a l'adresse courante, qu'aucun ecran de la V3 ne lit", "ID_ADRBS_ANC ID_SSADR_ANC_X ANC_NIC"),
                    ("l'etablissement qu'il remplace : 653 lignes sur 509 184, dont 29 cassees, qu'aucun ecran de la V3 ne lit", "ID_ETBLS_ANCIEN_LIEU")),
                ReglesPersonnes.SousAdresse("ETBLS_ID_SSADR_X", "ETBLS_ID_ADRBS"),
            ],
        },
        ("IdDossier", Selon), ("TypeAdresse", null), ("IdAdresse", "ADRESSE_BASE"), ("IdActionOuverture", null), ("IdActionFermeture", null), ("Etat", null), ("Categorie", null), ("Destination", null),
        ("OrigineFonds", null), ("ModeExploitation", null), ("StatutLocal", null), ("GreffeDomiciliataire", null), ("CodeGreffe", null));

    /// <summary>Un oui/non que RIG v2 laissait parfois sans reponse, la ou la V3 n'a que oui ou non.</summary>
    private static readonly Conversion Non = new("sans reponse : non", "ISNULL({0}, 0)");

    /// <summary>Ce qu'un registre etranger dit de la meme societe (echange BRIS entre registres europeens).</summary>
    private static ColonneReprise[] Etranger(string prefixe) =>
    [
        .. prefixe == "HRRSS_" ? Array.Empty<ColonneReprise>() : [new(prefixe + "FORM_JURIDIQUE_UTI_BRIS", "FormeJuridiqueEtrangere")],
        new(prefixe + "EUID", "Euid"), new(prefixe + "CODE_REGISTRE_BRIS", "CodeRegistreEtranger"), new(prefixe + "LIBELLE_REGISTRE_BRIS", "LibelleRegistreEtranger"),
        new(prefixe + "CODE_LANGUE_REGISTRE_BRIS", "LangueRegistreEtranger"), new(prefixe + "LIBELLE_DENO_BRIS", "DenominationEtrangere"), new(prefixe + "CODE_LANGUE_DENO_BRIS", "LangueDenominationEtrangere"),
    ];

    // ------------------------------------------------------------------------------------------------ Les activites

    private const string Activite = "ACTIVITE", CleActivite = "ACTVT_ID_ACTVT", Branche = "BRANCHE_ACTIVITE", CleBranche = "BRACT_ID_ANACT";

    /// <summary>(Act, Etb) : l'etablissement qui porte chaque activite ; quand plusieurs la pointent, celui que la V3 porte deja, sinon le premier.</summary>
    private static readonly string Porteurs =
        $"SELECT p.Act, MIN(p.Poids) % 1000000000 AS Etb FROM (SELECT x.ETBLS_ID_ACTVT AS Act, CAST(x.ETBLS_ID_ETBLS AS bigint) + {EnPlace.Rang("rcs.Etablissement", Etablissement, "x.ETBLS_ID_ETBLS", 1_000_000_000)} AS Poids " +
        $"FROM dbo.{Etablissement} AS x WHERE x.ETBLS_ID_ACTVT IS NOT NULL AND (x.ETBLS_ID_DSRCS IS NOT NULL OR x.ETBLS_ID_NINSC IS NOT NULL)) AS p GROUP BY p.Act";

    private static string Lieu(string cle, string alias = "lieu") => $"LEFT JOIN dbo.{Etablissement} AS {alias} ON {alias}.ETBLS_ID_ETBLS = {cle}";

    private static Conversion DuLieu(params (string Table, string Cle)[] dAbord) => Conversion.LUnOuLAutre([.. dAbord, (DossierV2, "lieu.ETBLS_ID_DSRCS"), (NonInscritV2, "lieu.ETBLS_ID_NINSC")]);

    private const string SansLieu = "lieu.ETBLS_ID_DSRCS IS NULL AND lieu.ETBLS_ID_NINSC IS NULL", LInscrit = "ACTVT_ID_DSRCS IS NOT NULL OR ACTVT_ID_NINSC IS NOT NULL";

    /// <summary>Les colonnes d'une activite, que sa ligne soit la sienne ou celle d'un autre etablissement (<paramref name="de"/>).</summary>
    private static ColonneReprise[] ColonnesActivite(Func<string, string, bool, ColonneReprise> de) =>
    [
        de("ACTIVITE_DECLAREE", "ActiviteDeclaree", false), de("RESUME", "Resume", false), de("NATURE_ACTIVITES", "NatureActivite", true), de("AUTRE_NATURE", "AutreNature", false),
        de("CODE_NAF", "CodeNaf", true), de("CODE_APE", "CodeApe", true), de("DATE_DEBUT", "DateDebut", false), de("SUPPRIM_DATE_FIN", "DateFin", false), de("ACTIVITE_AMBULANTE", "EstAmbulante", false),
        de("ACTIVITE_FORAINE", "EstForaine", false), de("ACTIVITE_REGLEMENTEE", "EstReglementee", false), de("SAISONNIERE", "EstSaisonniere", false), de("LIEU_EXERCICE_CFE", "LieuExercice", true),
        de("AUTRE_EXERCICE", "AutreLieuExercice", false), de("SURFACE", "Surface", false), de("ACTIVITE_ORIGINE_CFE", "Modification", true), de("ACTIVITE_ORIGINE_AUTRE", "AutreModification", false),
    ];

    private static readonly (string, string?)[] CodesActivite = [("NatureActivite", null), ("CodeNaf", null), ("CodeApe", null), ("LieuExercice", null)];

    private static TableImport Activites => ReglesPersonnes.Regle("rcs.Activite", Activite, new OrigineV2(Activite, CleActivite,
        [
            new(CleActivite, "Id"), new("ACTVT_ID_DSRCS", "IdDossier", DuLieu((DossierV2, "ACTVT_ID_DSRCS"), (NonInscritV2, "ACTVT_ID_NINSC"))),
            De("IdEtablissement", "l'etablissement qui la pointe", "por.Etb"), De("Niveau", "celle de l'inscrit si elle nomme un dossier", $"CASE WHEN {LInscrit} THEN N'Inscrit' ELSE N'Etablissement' END"),
            new("ACTVT_PERMANENTE", "EstPermanente", Non), .. ColonnesActivite((v2, v3, code) => new("ACTVT_" + v2, v3, code ? Conversion.VideEnNull : null)),
        ])
        {
            Jointure = $"LEFT JOIN ({Porteurs}) AS por ON por.Act = ACTVT_ID_ACTVT {Lieu("por.Etb")}",
            Ecartees = [new($"NOT ({LInscrit}) AND por.Etb IS NULL", "activite d'aucun dossier ni etablissement")],
            ColonnesEcartees = EcartsDeListe.Ecarter("ACTVT_", (Saisie, "ETAT_INFO"), (DansLeLien, "ID_NINSC"),
                ("periodes d'une activite saisonniere : 1 ligne sur 449 248, qu'aucun ecran de la V3 ne lit", "DEB_PERIODE1 FIN_PERIODE1 DEB_PERIODE2 FIN_PERIODE2"),
                (Liasse, "ACTIVITE_PRINCIPALE_ENTREP_OUI ACTIVITE_PRINCIPALE_ENTREP_NON")),
        }, [("IdDossier", Selon), ("IdEtablissement", null), .. CodesActivite]);

    /// <summary>L'activite qu'un second etablissement pointe aussi : la sienne, aux memes valeurs. Sa cle est l'etablissement.</summary>
    private static TableImport ActivitesPartagees => ReglesPersonnes.Regle("rcs.Activite", Etablissement + ":Activite", new OrigineV2(Etablissement, CleEtablissement,
        [
            new("ETBLS_ID_DSRCS", "IdDossier", SonDossier), new(CleEtablissement, "IdEtablissement"), new("", "Niveau", Conversion.Constante("Etablissement")),
            De("EstPermanente", "sans reponse : non", "ISNULL(act.ACTVT_PERMANENTE, 0)"),
            .. ColonnesActivite((v2, v3, code) => De(v3, "l'activite qu'un autre etablissement pointe aussi", code ? $"NULLIF(act.ACTVT_{v2}, '')" : "act.ACTVT_" + v2)),
        ])
        {
            EstComplement = true, Filtre = "por.Etb <> ETBLS_ID_ETBLS",
            Jointure = $"LEFT JOIN ({Porteurs}) AS por ON por.Act = ETBLS_ID_ACTVT LEFT JOIN dbo.{Activite} AS act ON act.ACTVT_ID_ACTVT = ETBLS_ID_ACTVT", Ecartees = [DePersonne],
        }, [("IdDossier", Selon), ("IdEtablissement", null), .. CodesActivite]);

    private static TableImport Branches => ReglesPersonnes.Regle("rcs.Activite", Branche, new OrigineV2(Branche, CleBranche,
        [
            De("IdDossier", "le dossier de son etablissement", DuLieu().Expression), new("BRACT_ID_ETBLS", "IdEtablissement"), new("", "Niveau", Conversion.Constante("Branche")), new("BRACT_NUM_ORDRE", "Ordre"),
            new("BRACT_PARTIE_ACTIVITE", "ActiviteDeclaree"), new("BRACT_RESUME", "Resume"), new("BRACT_NATURE_ACTIVITES", "NatureActivite", Conversion.VideEnNull),
            new("BRACT_CODE_NAF", "CodeNaf", Conversion.VideEnNull), new("BRACT_CODE_APE", "CodeApe", Conversion.VideEnNull), new("BRACT_DATE_DEBUT", "DateDebut"), new("BRACT_SUPPRIM_DATE_FIN", "DateFin"),
            new("BRACT_ACTIVITE_AMBULANTE", "EstAmbulante"), new("BRACT_ACTIVITE_FORAINE", "EstForaine"), new("BRACT_ACTIVITE_REGLEMENTEE", "EstReglementee"), new("BRACT_PERMANENTE", "EstPermanente"),
            new("BRACT_SAISONNIERE", "EstSaisonniere"), new("BRACT_PRINCIPALE", "Importance"), new("BRACT_TYPE_ADRESSE", "TypeAdresse", Conversion.VideEnNull), new("BRACT_ENSEIGNE", "Enseigne"),
            new("BRACT_ORIGINE_FONDS", "OrigineFonds", Conversion.VideEnNull), new("BRACT_MODE_EXPLOITATION", "ModeExploitation", Conversion.VideEnNull), new("BRACT_DATE_MAJ", "ModifieLe"),
            new("BRACT_SUPPRIME", "EstSupprimee", Non), new("BRACT_ATTENTE_PIECE", "EstEnAttentePiece"), new("BRACT_PIECE_ATTENDUE", "PieceAttendue"),
        ])
        {
            Jointure = Lieu("BRACT_ID_ETBLS"), Ecartees = [new(SansLieu, "branche d'aucun etablissement")],
            ColonnesEcartees = EcartsDeListe.Ecarter("BRACT_", (Saisie, "ETAT_INFO"), ("d'ou vient l'information : « 1 » partout", "ORIGINE_INFO")),
        },
        ("IdDossier", Selon), ("IdEtablissement", null), ("NatureActivite", null), ("CodeNaf", null), ("CodeApe", null), ("TypeAdresse", null), ("OrigineFonds", null), ("ModeExploitation", null));

    private static readonly string SaBranche = $"LEFT JOIN dbo.{Branche} AS bra ON bra.BRACT_ID_ANACT = ";

    private static TableImport Conditions => ReglesPersonnes.Regle("rcs.ConditionExercice", null, new OrigineV2("ACTIVITE_CONDITIONS_EXERCICE", "ACTCE_ID_ACTCE",
        [
            new("ACTCE_ID_ACTCE", "Id"), new("ACTCE_ID_ETBLS", "IdEtablissement", new Conversion("son etablissement, ou celui de sa branche", "COALESCE({0}, bra.BRACT_ID_ETBLS)")),
            new("ACTCE_ID_ANACT", "IdActivite"), new("ACTCE_AUTORITE", "Autorite"), new("ACTCE_DATE_DELIVRANCE", "DateDelivrance"), new("ACTCE_DATE_ECHEANCE", "DateEcheance"),
        ]) { Jointure = SaBranche + "ACTCE_ID_ANACT" },
        ("IdEtablissement", null), ("IdActivite", Branche));

    // ------------------------------------------------------------------------------------------------ L'origine du fonds

    /// <summary>L'etablissement d'une mutation ou d'une location : celui qui la pointe, ou celui de sa branche.</summary>
    private static string DuFonds(string pointe, string cle, string branche)
        => $"LEFT JOIN (SELECT x.{pointe} AS Fonds, MIN(x.ETBLS_ID_ETBLS) AS Etb FROM dbo.{Etablissement} AS x WHERE x.{pointe} IS NOT NULL GROUP BY x.{pointe}) AS poi ON poi.Fonds = {cle} " +
           $"{SaBranche}{branche} {Lieu("COALESCE(poi.Etb, bra.BRACT_ID_ETBLS)")}";

    private static readonly LignesEcartees FondsDeRien = new(SansLieu, "origine d'aucun etablissement ni branche");

    private static ColonneReprise[] Annonces(string prefixe) =>
    [
        De("IdEtablissement", "l'etablissement qui la pointe, ou celui de sa branche", "lieu.ETBLS_ID_ETBLS"), new(prefixe + "ID_ANACT", "IdActivite"), new(prefixe + "ID_ENTRG", "IdEntourage"),
        new(prefixe + "DATE_ACTE", "DateActe"), new(prefixe + "TEXTE_ACTE", "TexteActe"), new(prefixe + "JOURNAL_ANNONCES", "JournalAnnonces", Conversion.VideEnNull), new(prefixe + "DATE_JAL_1", "DateAnnonce"),
        new(prefixe + "LIEN_DATES_JAL", "LienAnnonces", Conversion.VideEnNull), new(prefixe + "DATE_JAL_2", "DateSecondeAnnonce"),
    ];

    private static TableImport Mutations => ReglesPersonnes.Regle("rcs.OrigineFonds", "MUTATION_FONDS", new OrigineV2("MUTATION_FONDS", "MTFND_ID_MTFND",
        [
            new("MTFND_ID_MTFND", "Id"), new("", "Nature", Conversion.Constante("Mutation")), .. Annonces("MTFND_"), new("MTFND_NATURE_ACTE", "NatureActe", Conversion.VideEnNull),
            new("MTFND_DATE_JOUISSANCE", "DateJouissance"), new("MTFND_MONTANT", "Montant"), new("MTFND_PRIX_EVALUE", "EstPrixEvalue"), new("MTFND_MONNAIE", "Monnaie", Conversion.VideEnNull),
            new("MTFND_ELECTION_DOMICILE", "ElectionDomicile"), new("MTFND_CODE_GREFFE", "GreffeCreances", Conversion.VideEnNull), new("MTFND_DATE_ENREGISTREMENT_SIE", "DateEnregistrement"),
            new("MTFND_PERCEPTION", "Perception"), new("MTFND_VOLUME", "Volume"), new("MTFND_REFERENCE", "Reference"), new("MTFND_BODACC_PREA", "ABodaccPrealable"),
        ])
        {
            Jointure = DuFonds("ETBLS_ID_MTFND", "MTFND_ID_MTFND", "MTFND_ID_ANACT"), Ecartees = [FondsDeRien],
            ColonnesEcartees = EcartsDeListe.Ecarter("MTFND_", (Saisie, "ETAT_INFO"), ("faux partout (36 141 sur 36 141)", "LIQUIDATION_JUDICIAIRE"),
                ("l'annonce du precedent proprietaire et le numero de son passage au registre : 3 869 lignes d'avant 2012, qu'aucun ecran de la V3 ne lit", "NUM_CHRONO ID_BDCRC_AP")),
        },
        ("IdEtablissement", null), ("IdActivite", Branche), ("IdEntourage", null), ("NatureActe", null), ("Monnaie", null), ("GreffeCreances", null))
        with { Sommes = [new("Montant", $"SELECT SUM(MTFND_MONTANT) FROM dbo.MUTATION_FONDS {DuFonds("ETBLS_ID_MTFND", "MTFND_ID_MTFND", "MTFND_ID_ANACT")} WHERE NOT ({SansLieu})")] };

    private static TableImport Locations => ReglesPersonnes.Regle("rcs.OrigineFonds", "LOI_1956", new OrigineV2("LOI_1956", "LOI56_ID_LOI56",
        [
            new("", "Nature", Conversion.Constante("LocationGerance")), .. Annonces("LOI56_"), new("LOI56_DATE_EFFET", "DateEffet"), new("LOI56_DATE_EXPIRATION", "DateExpiration"),
            new("LOI56_TACITE_RECONDUC", "EstTaciteReconduction"), new("LOI56_DISPENSE_CONDITIONS", "EstDispenseConditions"), new("LOI56_TEXTE_DEROGATION", "TexteDerogation"),
        ])
        {
            Jointure = DuFonds("ETBLS_ID_LOI56", "LOI56_ID_LOI56", "LOI56_ID_ANACT"), Ecartees = [FondsDeRien], ColonnesEcartees = EcartsDeListe.Ecarter("LOI56_", (Saisie, "ETAT_INFO")),
        },
        ("IdEtablissement", null), ("IdActivite", Branche), ("IdEntourage", null))
        // Une location-gerance n'a pas de prix : aucun montant, controle comme les autres.
        with { Sommes = [new("Montant", "SELECT CAST(NULL AS decimal(19,4))")] };

    // ------------------------------------------------------------------------------------------------ L'entourage

    private const string Entourage = "ENTOURAGE", CleEntourage = "ENTRG_ID_ENTRG", SirenEntourage = "ENTRG_NUM_SIREN",
        EstMorale = "ENTRG_CIVILITE = 'PM' OR (ENTRG_DENOMINATION <> '' AND ISNULL(ENTRG_PATRONYME, '') = '' AND ISNULL(ENTRG_NOM_USAGE, '') = '')";

    /// <summary>(Ent, Etb) : l'etablissement de l'origine du fonds qui nomme cette personne (precedent proprietaire, loueur).</summary>
    private static readonly string ParLeFonds =
        "SELECT f.Ent, MIN(f.Etb) AS Etb FROM (" + string.Join(" UNION ALL ", new[] { ("MUTATION_FONDS", "MTFND", "ID_MTFND"), ("LOI_1956", "LOI56", "ID_LOI56") }.Select(t =>
            $"SELECT o.{t.Item2}_ID_ENTRG AS Ent, COALESCE(x.ETBLS_ID_ETBLS, b.BRACT_ID_ETBLS) AS Etb FROM dbo.{t.Item1} AS o LEFT JOIN dbo.{Etablissement} AS x ON x.ETBLS_{t.Item3} = o.{t.Item2}_{t.Item3} " +
            $"LEFT JOIN dbo.{Branche} AS b ON b.BRACT_ID_ANACT = o.{t.Item2}_ID_ANACT WHERE o.{t.Item2}_ID_ENTRG IS NOT NULL")) + ") AS f GROUP BY f.Ent";

    private static readonly string JointureEntourage = $"{SaBranche}ENTRG_ID_ANACT LEFT JOIN ({ParLeFonds}) AS fon ON fon.Ent = ENTRG_ID_ENTRG {Lieu("COALESCE(ENTRG_ID_ETBLS, bra.BRACT_ID_ETBLS, fon.Etb)")} " +
                                                       "LEFT JOIN dbo.INSCRIT_PM AS soc ON soc.INSPM_ID_INSPM = ENTRG_ID_INSPM";

    private const string EntourageDeRien = SansLieu + " AND soc.INSPM_ID_DSRCS IS NULL";

    private static readonly LignesEcartees SansDossier = new(EntourageDeRien, "personne liee a aucun dossier : ni societe, ni etablissement, ni branche, ni origine de fonds ne mene a elle");

    /// <summary>Les societes de l'entourage au SIREN valide, qu'un dossier connait.</summary>
    private static readonly string Societes = $"SELECT {CleEntourage} AS Id, {SirenEntourage} AS Siren, ENTRG_DENOMINATION AS Nom FROM dbo.{Entourage} {JointureEntourage} " +
                                              $"WHERE ({EstMorale}) AND {ReglesPersonnes.Valide(SirenEntourage)} AND NOT ({EntourageDeRien})";

    /// <summary>(Siren, Id) : la premiere qui porte un SIREN que ni une fiche ENTREPRISE ni une societe dirigeante ne porte ; une ligne deja en place d'abord.</summary>
    private static readonly string Premieres =
        $"SELECT s.Siren, MIN(s.Poids) % 1000000000 AS Id FROM (SELECT c.Siren, CAST(c.Id AS bigint) + {EnPlace.Rang("rcs.Personne", Entourage, "c.Id", 1_000_000_000)} AS Poids FROM ({Societes}) AS c " +
        "WHERE NOT EXISTS (SELECT 1 FROM dbo.ENTREPRISE AS enx WHERE enx.ENTRP_SIREN = c.Siren) AND NOT EXISTS (SELECT 1 FROM dbo.DIRIGEANT_PM AS dix WHERE dix.DRGPM_NUM_SIREN = c.Siren)) AS s GROUP BY s.Siren";

    private static readonly Reunion[] DejaConnues =
    [
        new($"SELECT c.Id AS IdReunie, elx.Id AS IdGardee FROM ({Societes}) AS c JOIN ({ReglesPersonnes.Elues}) AS elx ON elx.Siren = c.Siren JOIN dbo.ENTREPRISE AS enx ON enx.ENTRP_ID_RPRTR = elx.Id " +
            $"WHERE enx.ENTRP_CIVILITE = 'PM' AND {ReglesDirigeants.MemeNom("enx.ENTRP_DESIGNATION", "c.Nom")}", "le SIREN valide et le nom d'une entreprise du greffe") { TableV2Gardee = "ENTREPRISE" },
        new($"SELECT c.Id AS IdReunie, pre.Id AS IdGardee FROM ({Societes}) AS c JOIN ({ReglesDirigeants.Premieres}) AS pre ON pre.Siren = c.Siren JOIN dbo.DIRIGEANT_PM AS pmg ON pmg.DRGPM_ID_DRGNT = pre.Id " +
            $"WHERE {ReglesDirigeants.MemeNom("pmg.DRGPM_DENOMINATION_USAGE", "c.Nom")}", "le SIREN valide et le nom d'une societe dirigeante") { TableV2Gardee = "DIRIGEANT" },
        new($"SELECT c.Id AS IdReunie, pre.Id AS IdGardee FROM ({Societes}) AS c JOIN ({Premieres}) AS pre ON pre.Siren = c.Siren JOIN dbo.{Entourage} AS gar ON gar.{CleEntourage} = pre.Id " +
            $"WHERE c.Id <> pre.Id AND {ReglesDirigeants.MemeNom("gar.ENTRG_DENOMINATION", "c.Nom")}", "le SIREN valide et le nom d'une societe deja dans l'entourage d'un autre dossier"),
    ];

    private static readonly Conversion SansFiche = new("connue par ce seul lien : hors de la recherche des entreprises", "CAST(0 AS bit)");

    private static TableImport PersonnesEntourage => ReglesPersonnes.Regle("rcs.Personne", Entourage, new OrigineV2(Entourage, CleEntourage,
        [
            De("Nature", "societe si RIG v2 le dit (civilite PM), ou si elle n'a qu'une denomination", $"CASE WHEN {EstMorale} THEN N'Morale' ELSE N'Physique' END"), new("", "EstEntreprise", SansFiche),
            De("Siren", "le SIREN valide, a la premiere ligne qui le porte", $"CASE WHEN pre.Id IS NOT NULL THEN {SirenEntourage} END"),
        ]) { EstComplement = true, Jointure = $"{JointureEntourage} LEFT JOIN ({Premieres}) AS pre ON pre.Id = {CleEntourage}", Ecartees = [SansDossier], Reunions = DejaConnues }) with { Adopte = true };

    private static TableImport IdentitesEntourage => ReglesPersonnes.Regle("rcs.Identite", Entourage, new OrigineV2(Entourage, CleEntourage,
        [
            new(CleEntourage, "IdPersonne"), De("EstCourante", "le nom courant de sa personne, sauf si elle etait deja connue", "CAST(CASE WHEN reu.IdReunie IS NULL THEN 1 ELSE 0 END AS bit)"),
            new("ENTRG_CIVILITE", "Civilite", Conversion.VideEnNull), new("ENTRG_PATRONYME", "Patronyme"), new("ENTRG_PRENOMS", "Prenoms"), new("ENTRG_NOM_USAGE", "NomUsage"),
            new("ENTRG_DENOMINATION", "Denomination"), new("ENTRG_SIGLE", "Sigle"), new("ENTRG_FORME_JURIDIQUE_UTI", "FormeJuridique", Conversion.VideEnNull), new(SirenEntourage, "SirenDeclare", Conversion.VideEnNull),
            new("ENTRG_DATE_NAISSANCE", "DateNaissance"), new("ENTRG_DATE_NAISSANCE_NC", "NaissanceNonControlee"), new("ENTRG_LIEU_NAISSANCE", "LieuNaissance"),
            new("ENTRG_DEPARTEMENT_NAISS", "DepartementNaissance"), new("ENTRG_ARROND_NAISSANCE", "ArrondissementNaissance"), new("ENTRG_PAYS", "PaysNaissance", Conversion.VideEnNull),
            new("ENTRG_NATIONALITE", "Nationalite", Conversion.VideEnNull),
        ])
        {
            EstComplement = true, Ecartees = [SansDossier],
            Jointure = $"{JointureEntourage} LEFT JOIN ({string.Join(" UNION ALL ", DejaConnues.Select(r => r.SourceV2))}) AS reu ON reu.IdReunie = {CleEntourage}",
        },
        ("IdPersonne", Entourage), ("Civilite", null), ("FormeJuridique", null), ("PaysNaissance", null), ("Nationalite", null));

    private static TableImport LEntourage => ReglesPersonnes.Regle("rcs.Entourage", null, new OrigineV2(Entourage, CleEntourage,
        [
            new(CleEntourage, "Id"), De("IdDossier", "le dossier de la societe, de l'etablissement, de la branche ou de l'origine du fonds", DuLieu((DossierV2, "soc.INSPM_ID_DSRCS")).Expression),
            new("ENTRG_ID_ETBLS", "IdEtablissement", new Conversion("son etablissement, ou celui de sa branche", "COALESCE({0}, bra.BRACT_ID_ETBLS)")), new("ENTRG_ID_ANACT", "IdActivite"),
            De("IdIdentite", "son nom : l'identite de meme numero V2", CleEntourage), new("ENTRG_ID_ADRBS", "IdAdresse"), new("ENTRG_ROLE_ENTOURAGE", "Role"), new("ENTRG_TYPE_ROLE", "TypeRole", Conversion.VideEnNull), new("ENTRG_NUM_ORDRE", "Ordre"),
            new("ENTRG_DATE_ENTOURAGE", "DateRole"), new("ENTRG_SENS_DATE_ENTOURAGE", "SensDateRole", Conversion.VideEnNull), new("ENTRG_TEXTE_ENTOURAGE", "Texte"),
            new("ENTRG_CODE_GREFFE", "CodeGreffe", Conversion.VideEnNull), new("ENTRG_NUM_GESTION", "NumeroGestion"), new("ENTRG_NON_INSCRIT", "EstNonInscrit"), new("ENTRG_SUPPRIME", "EstSupprime", Non),
            new("ENTRG_MODIF_DIRIGEANT_CFE", "ModificationCfe", Conversion.VideEnNull), new("ENTRG_DATE_EFFET", "DateEffet"), new("ENTRG_LIEU_ETRANGER", "LieuEtranger"),
            new("ENTRG_NUM_ETRANGER", "NumeroEtranger"), .. Etranger("ENTRG_"),
        ])
        {
            Jointure = JointureEntourage, Ecartees = [SansDossier],
            ColonnesEcartees =
            [
                .. EcartsDeListe.Ecarter("ENTRG_", (Saisie, "ETAT_INFO"), ("repris dans IdDossier", "ID_INSPM"), ("faux partout (87 127 sur 87 127)", "ENGAGE_STE_SEUL ENGAGE_STE_CONJ")),
                ReglesPersonnes.SousAdresse("ENTRG_ID_SSADR_X", "ENTRG_ID_ADRBS"),
            ],
        },
        ("IdDossier", Selon), ("IdEtablissement", null), ("IdActivite", Branche), ("IdIdentite", Entourage), ("IdAdresse", "ADRESSE_BASE"), ("Role", null), ("SensDateRole", null), ("CodeGreffe", null));

    // ------------------------------------------------------------------------------------------------ Noms de domaine, autres greffes, patrimoine affecte

    private static TableImport DomainesSociete => ReglesPersonnes.Regle("rcs.NomDomaine", "NOMDOMAINE_PM", new OrigineV2("NOMDOMAINE_PM", "NODOMPM_ID_NODOMPM",
        [
            new("NODOMPM_ID_NODOMPM", "Id"), new("NODOMPM_ID_INSPM", "IdDossier", new Conversion("le dossier de la societe", $"CONCAT(N'{DossierV2}|', soc.INSPM_ID_DSRCS)")),
            new("NODOMPM_ID_ACTRC", "IdAction", Existe("act")), new("NODOMPM_NOMDOMAINE", "Nom"), new("NODOMPM_ETAT", "Etat", Conversion.VideEnNull),
        ])
        {
            Jointure = "LEFT JOIN dbo.INSCRIT_PM AS soc ON soc.INSPM_ID_INSPM = NODOMPM_ID_INSPM LEFT JOIN dbo.ACTION_RCS AS act ON act.ACTRC_ID_ACTRC = NODOMPM_ID_ACTRC",
            Ecartees = [new("ISNULL(NODOMPM_NOMDOMAINE, '') = ''", "aucun nom ecrit")],
        }, ("IdDossier", Selon), ("IdAction", null));

    private static TableImport DomainesEtablissement => ReglesPersonnes.Regle("rcs.NomDomaine", Etablissement + ":NomDomaine", new OrigineV2(Etablissement, CleEtablissement,
        [
            new("ETBLS_ID_DSRCS", "IdDossier", SonDossier), new(CleEtablissement, "IdEtablissement"), new("ETBLS_NOM_DOMAINE", "Nom"),
            new("ETBLS_ETAT_NOM_DOMAINE", "Etat", Conversion.VideEnNull),
        ])
        { EstComplement = true, Filtre = "ETBLS_NOM_DOMAINE <> ''", Ecartees = [DePersonne] }, ("IdDossier", Selon), ("IdEtablissement", null));

    private static TableImport Exterieures => ReglesPersonnes.Regle("rcs.ImmatriculationExterieure", null, new OrigineV2("HORS_RESSORT", "HRRSS_ID_HRRSS",
        [
            new("HRRSS_ID_HRRSS", "Id"), new("HRRSS_ID_DSRCS", "IdDossier", Conversion.LUnOuLAutre((DossierV2, "HRRSS_ID_DSRCS"), (NonInscritV2, "HRRSS_ID_NINSC"))), new("HRRSS_NUM_ORDRE", "Ordre"),
            new("HRRSS_CODE_GREFFE", "CodeGreffe", Conversion.VideEnNull), new("HRRSS_NUM_GESTION", "NumeroGestion"), new("HRRSS_TYPE_RCS", "TypeRcs", Conversion.VideEnNull),
            new("HRRSS_DATE_IMMAT", "DateImmatriculation"), new("HRRSS_ETAT_HR", "Etat", Conversion.VideEnNull), new("HRRSS_MAINTENU_SUPPRIME", "SuiteTransfert", Conversion.VideEnNull),
            new("HRRSS_ANCIEN_SIEGE", "EstAncienSiege"), new("HRRSS_SUPPRIME", "EstSupprimee"), new("HRRSS_SUPPRIM_DATE_FIN", "DateFin"), new("HRRSS_TEXTE_HORS_RESSORT", "Texte"),
            new("HRRSS_NUM_INFOGREFFE", "NumeroInfogreffe"), new("HRRSS_ETRANGER", "EstEtrangere", Non), new("HRRSS_PAYS", "Pays", Conversion.VideEnNull), new("HRRSS_ID_ADRBS", "IdAdresse"),
            new("HRRSS_NOM_REGISTRE", "NomRegistre"), new("HRRSS_LIEU_REGISTRE", "LieuRegistre"), new("HRRSS_NUM_ETRANGER", "NumeroEtranger"), new("HRRSS_LOI_ETRANGERE", "LoiEtrangere"),
            new("HRRSS_ACTIVITE", "Activite"), .. Etranger("HRRSS_"),
        ])
        {
            Ecartees = [new("HRRSS_ID_DSRCS IS NULL AND HRRSS_ID_NINSC IS NULL", "immatriculation d'aucun dossier ni non-inscrit")],
            ColonnesEcartees = EcartsDeListe.Ecarter("HRRSS_", (Saisie, "ETAT_INFO"), (DansLeLien, "ID_NINSC")),
        },
        ("IdDossier", Selon), ("CodeGreffe", null), ("TypeRcs", null), ("Pays", null), ("IdAdresse", "ADRESSE_BASE"));

    private const string Patrimoine = "AFFECTATION_PATRIMOINE", ClePatrimoine = "AFFPA_ID_AFFPA", AvecHeritier = "AFFPA_NM_HERIT_AYAN_DROI <> '' OR AFFPA_PREN_HERIT_AYAN_DROI <> ''";

    private static TableImport PersonnesHeritieres => ReglesPersonnes.Regle("rcs.Personne", Patrimoine, new OrigineV2(Patrimoine, ClePatrimoine,
        [new("", "Nature", Conversion.Constante("Physique")), new("", "EstEntreprise", SansFiche)]) { EstComplement = true, Filtre = AvecHeritier });

    private static TableImport IdentitesHeritieres => ReglesPersonnes.Regle("rcs.Identite", Patrimoine, new OrigineV2(Patrimoine, ClePatrimoine,
        [
            new(ClePatrimoine, "IdPersonne"), new("", "EstCourante", new Conversion("son seul nom", "CAST(1 AS bit)")), new("AFFPA_NM_HERIT_AYAN_DROI", "Patronyme"),
            new("AFFPA_PREN_HERIT_AYAN_DROI", "Prenoms"),
        ]) { EstComplement = true, Filtre = AvecHeritier }, ("IdPersonne", Patrimoine));

    private static TableImport Patrimoines => ReglesPersonnes.Regle("rcs.PatrimoineAffecte", null, new OrigineV2(Patrimoine, ClePatrimoine,
        [
            new(ClePatrimoine, "Id"), new("AFFPA_ID_DSRCS", "IdDossier"), new("AFFPA_NUM_ORDRE", "Ordre"), new("AFFPA_DENOMINATION", "Denomination"), new("AFFPA_OBJET", "Objet"),
            new("AFFPA_ID_ADRBS", "IdAdresse"), new("AFFPA_DATE_CLOTURE", "ClotureExercice"), new("AFFPA_REGISTRE_IMMAT", "Registre"), new("AFFPA_LIEU_REGISTRE", "LieuRegistre"),
            new("AFFPA_DATE_DEPOT_INITIAL", "DateDepotInitial"), new("AFFPA_NUM_DEPOT_INITIAL", "NumeroDepotInitial"), new("AFFPA_OPPOSABILITE", "EstOpposable"),
            new("AFFPA_DATE_RENONCEMENT", "DateRenoncement"), new("AFFPA_TYPE_RENONCEMENT", "TypeRenoncement", Conversion.VideEnNull), new("AFFPA_SUPPRIME", "EstSupprime"),
            new("AFFPA_DATE_SUPPRIME", "DateSuppression"), new("AFFPA_FISCAL_DECLARATION_CFE", "ImpositionBenefices", Conversion.VideEnNull),
            new("AFFPA_FISCAL_FRANCHISE_TVA_CFE", "RegimeTva", Conversion.VideEnNull), new("AFFPA_FISCAL_OPTION_TVA_CFE", "OptionTva", Conversion.VideEnNull),
            new("AFFPA_OPT_VERSEMENT_LIBERATOIRE", "AvecVersementLiberatoire", Non), new("AFFPA_OPT_IMPOT_SOCIETES", "AvecImpotSocietes", Non), new("AFFPA_OPT_CREANCES_DETTES", "AvecCreancesDettes", Non),
            new("AFFPA_NUM_INFOGREFFE", "NumeroInfogreffe"), new("AFFPA_ID_ACTRC", "IdActionDebut", Existe("deb")), new("AFFPA_ID_ACTRC_FIN", "IdActionFin", Existe("fin")),
            De("IdIdentiteHeritier", "l'heritier, s'il est nomme", $"CASE WHEN {AvecHeritier} THEN {ClePatrimoine} END"),
        ]) { Jointure = "LEFT JOIN dbo.ACTION_RCS AS deb ON deb.ACTRC_ID_ACTRC = AFFPA_ID_ACTRC LEFT JOIN dbo.ACTION_RCS AS fin ON fin.ACTRC_ID_ACTRC = AFFPA_ID_ACTRC_FIN" },
        ("IdDossier", DossierV2), ("IdAdresse", "ADRESSE_BASE"), ("IdActionDebut", null), ("IdActionFin", null), ("IdIdentiteHeritier", Patrimoine));
}

/// <summary>
/// CE QUE LE CODE LIT DES ETABLISSEMENTS, sous les noms de RIG v2 : la fiche « Informations du dossier », et un SQL de RIG v2 range en donnee (<see cref="Inscrits"/> dit pourquoi). L'import,
/// lui, ecrit les tables (<see cref="ReglesEtablissements"/>). Une branche a pris un numero neuf : rien d'autre que ces tables ne la visait.
/// </summary>
public static class Etablissements
{
    private static CodePorte Porte(string table, string colonne) => new(table, colonne, $"{colonne} <> ''");

    internal static readonly CodePorte[]
        TypesAdresse = [Porte("ETABLISSEMENT", "ETBLS_TYPE_ADRESSE"), Porte("BRANCHE_ACTIVITE", "BRACT_TYPE_ADRESSE"), Porte("ETABLISSEMENT_PC", "ETBPC_TYPE_ADRESSE")], StatutsLocal = [Porte("ETABLISSEMENT", "ETBLS_STATUT_LOCAL")],
        Greffes = [Porte("ETABLISSEMENT", "ETBLS_CODE_GREFFE"), Porte("ETABLISSEMENT", "ETBLS_CODE_GREFFE_2"), Porte("ENTOURAGE", "ENTRG_CODE_GREFFE"), Porte("MUTATION_FONDS", "MTFND_CODE_GREFFE"),
                   Porte("HORS_RESSORT", "HRRSS_CODE_GREFFE"), Porte("ETABLISSEMENT_PC", "ETBPC_CODE_GREFFE")],
        Nafs = [Porte("ACTIVITE", "ACTVT_CODE_NAF"), Porte("BRANCHE_ACTIVITE", "BRACT_CODE_NAF"), Porte("ETABLISSEMENT_PC", "ETBPC_CODE_NAF")], Apes = [Porte("ACTIVITE", "ACTVT_CODE_APE"), Porte("BRANCHE_ACTIVITE", "BRACT_CODE_APE")],
        SensDates = [Porte("ENTOURAGE", "ENTRG_SENS_DATE_ENTOURAGE")], Pays = [Porte("ENTOURAGE", "ENTRG_PAYS"), Porte("HORS_RESSORT", "HRRSS_PAYS")], Monnaies = [Porte("MUTATION_FONDS", "MTFND_MONNAIE")],
        Civilites = [Porte("ENTOURAGE", "ENTRG_CIVILITE")], Nationalites = [Porte("ENTOURAGE", "ENTRG_NATIONALITE")], FormesJuridiques = [Porte("ENTOURAGE", "ENTRG_FORME_JURIDIQUE_UTI")],
        TypesRcs = [Porte("HORS_RESSORT", "HRRSS_TYPE_RCS")], NaturesActe = [Porte("MUTATION_FONDS", "MTFND_NATURE_ACTE")];

    private const string Aides = "ce que la case rend possible ou obligatoire a la saisie dans RIG v2, qu'aucun ecran de la V3 ne lit",
        Infogreffe = "equivalence recue d'Infogreffe, que la V3 ne lit pas encore : edi.EquivalenceCode la reprend de la V2 (lot 24)";

    internal static readonly Registre.Table[] Listes =
    [
        new("MODE_EXPLOITATION", "ModeExploitation", "R_MODEEXPLOI_VALEUR",
            [("R_MODEEXPLOI_VALEUR", "Code"), ("R_MODEEXPLOI_LIBELLE_ECRAN", "Libelle"), ("R_MODEEXPLOI_ABREGE_EDIT", "LibelleAbrege"), ("R_MODEEXPLOI_SIMPLIFIE_EDIT", "LibelleEdition"), ("R_MODEEXPLOI_DEVELOPPE_EDIT", "LibelleDeveloppe"), ("R_MODEEXPLOI_UTILISABLE_SAISIE", "EstActif"), ("R_MODEEXPLOI_INFOGREFFE", "CodeInfogreffe")])
        {
            EstListe = true, HorsListe = new([Porte("ETABLISSEMENT", "ETBLS_MODE_EXPLOITATION"), Porte("BRANCHE_ACTIVITE", "BRACT_MODE_EXPLOITATION"), Porte("ETABLISSEMENT_PC", "ETBPC_MODE_EXPLOITATION")]),
            Ecartees = EcartsDeListe.Ecarter("R_MODEEXPLOI_",
                (EcartsDeListe.AncienCode, "ISO SYNONYME AMITEL AGORA GAGI PARIS"),
                (EcartsDeListe.AideSaisie, "REC_FREQEXPERT REC_AUTH REC_STOP REC_NIV EMI_FREQEXPERT EMI_AUTH EMI_STOP AIDE_LIGNE CONSIGNES TEXTES_LEGAUX"),
                (EcartsDeListe.FormeEdition, "EXHAUSTIF_EDIT GENRE NOMBRE"),
                (Aides, "ORIENTATION SAISIE_COEXPLOIT SAISIE_CONJ_COL"),
                (EcartsDeListe.Partenaire, "CODE_NFEAI VALEUR_NFEAI CODE_INPI VALEUR_INPI"),
                (EcartsDeListe.Suivi, "DATE_CREATION AUTEUR_CREATION DATE_MODIF AUTEUR_MODIF DATE_DESACTIVATIO ETAT"),
                (Infogreffe, "INFOGREFFE_RECEP")),
        },
        new("ORIGINE_FONDS", "TypeOrigineFonds", "R_ORIGINEFON_VALEUR",
            [("R_ORIGINEFON_VALEUR", "Code"), ("R_ORIGINEFON_LIBELLE_ECRAN", "Libelle"), ("R_ORIGINEFON_ABREGE_EDIT", "LibelleAbrege"), ("R_ORIGINEFON_SIMPLIFIE_EDIT", "LibelleEdition"), ("R_ORIGINEFON_DEVELOPPE_EDIT", "LibelleDeveloppe"), ("R_ORIGINEFON_UTILISABLE_SAISIE", "EstActif"), ("R_ORIGINEFON_INFOGREFFE", "CodeInfogreffe"), ("R_ORIGINEFON_VALEUR_NFEAI_RECEP", "CodesInpi")])
        {
            EstListe = true, HorsListe = new([Porte("ETABLISSEMENT", "ETBLS_ORIGINE_FONDS"), Porte("BRANCHE_ACTIVITE", "BRACT_ORIGINE_FONDS"), Porte("ETABLISSEMENT_PC", "ETBPC_ORIGINE_FONDS")]),
            Ecartees = EcartsDeListe.Ecarter("R_ORIGINEFON_",
                (EcartsDeListe.AncienCode, "ISO SYNONYME AMITEL AGORA GAGI PARIS"),
                (EcartsDeListe.AideSaisie, "REC_FREQEXPERT REC_AUTH REC_STOP REC_NIV EMI_FREQEXPERT EMI_AUTH EMI_STOP AIDE_LIGNE CONSIGNES TEXTES_LEGAUX"),
                (EcartsDeListe.FormeEdition, "EXHAUSTIF_EDIT GENRE NOMBRE"),
                (Aides, "ORIENTATION MUTATION_OBLIGA SAISIE_MUTATION SAISIE_LOI56 PRECEDENT_PROPRI PRECEDENT_EXPLOIT JAL_1909 ROLE_ENTOURAGE"),
                (EcartsDeListe.Partenaire, "CODE_INPI VALEUR_INPI INPI_GRATUIT"),
                (EcartsDeListe.Suivi, "DATE_CREATION AUTEUR_CREATION DATE_MODIF AUTEUR_MODIF DATE_DESACTIVATION ETAT"),
                ("debut de la phrase de l'annonce BODACC, que la V3 ne compose pas avec lui", "BODACC_DESCRIPTIF"),
                (Infogreffe, "INFOGREFFE_RECEP")),
        },
        new("ROLE_ENTOURAGE", "RoleEntourage", "R_ROLEENTOUR_VALEUR",
            [("R_ROLEENTOUR_VALEUR", "Code"), ("R_ROLEENTOUR_LIBELLE_ECRAN", "Libelle"), ("R_ROLEENTOUR_ABREGE_EDIT", "LibelleAbrege"), ("R_ROLEENTOUR_SIMPLIFIE_EDIT", "LibelleEdition"), ("R_ROLEENTOUR_DEVELOPPE_EDIT", "LibelleDeveloppe"), ("R_ROLEENTOUR_UTILISABLE_SAISIE", "EstActif"), ("R_ROLEENTOUR_INFOGREFFE", "CodeInfogreffe")])
        {
            EstListe = true, HorsListe = new([Porte("ENTOURAGE", "ENTRG_ROLE_ENTOURAGE"), .. Organes.RolesEntourage]),
            Ecartees = EcartsDeListe.Ecarter("R_ROLEENTOUR_",
                (EcartsDeListe.AncienCode, "ISO SYNONYME SYNO_AMITEL SYNO_AGORA SYNO_GAGI SYNO_PARIS SYNO_DEDAL"),
                (EcartsDeListe.AideSaisie, "REC_FREQEXPERT REC_AUTH REC_STOP REC_NIV EMI_FREQEXPERT EMI_AUTH EMI_STOP AIDE_LIGNE CONSIGNES TEXTES_LEGAUX"),
                (EcartsDeListe.Partenaire, "CODE_NFEAI VALEUR_NFEAI CODE_INPI VALEUR_INPI"),
                (EcartsDeListe.FormeEdition, "EXHAUSTIF_EDIT GENRE NOMBRE"),
                (Aides, "ORIENTATION POUVOIR_ENGAG_OUI SAISIR_DATE_EFFET UTILISABLE_RCS UTILISABLE_JUDICIAIRE"),
                (EcartsDeListe.Suivi, "DATE_CREATION AUTEUR_CREATION DATE_MODIF AUTEUR_MODIF DATE_DESACTIVATIO ETAT"),
                (Infogreffe, "INFOGREFFE_RECEP")),
        },
        new("CATEGORIE_ETBLS_CFE", "CategorieEtablissement", "R_CATEGORIEE_VALEUR",
            [("R_CATEGORIEE_VALEUR", "Code"), ("R_CATEGORIEE_LIBELLE_ECRAN", "Libelle"), ("R_CATEGORIEE_ABREGE_EDIT", "LibelleAbrege"), ("R_CATEGORIEE_SIMPLIFIE_EDIT", "LibelleEdition"), ("R_CATEGORIEE_DEVELOPPE_EDIT", "LibelleDeveloppe"), ("R_CATEGORIEE_UTILISABLE_SAISIE", "EstActif")])
        {
            EstListe = true, HorsListe = new([Porte("ETABLISSEMENT", "ETBLS_CATEGORIE_ETBLS_CFE")]),
            Ecartees = EcartsDeListe.Ecarter("R_CATEGORIEE_",
                (EcartsDeListe.AncienCode, "ISO SYNONYME AMITEL"),
                (EcartsDeListe.AideSaisie, "AIDE_LIGNE CONSIGNES"),
                (EcartsDeListe.FormeEdition, "EXHAUSTIF_EDIT"),
                (EcartsDeListe.Suivi, "DATE_CREATION AUTEUR_CREATION DATE_MODIF AUTEUR_MODIF DATE_DESACTIVATION ETAT"),
                (EcartsDeListe.Partenaire, "VALEUR_NFEAI_RECEP"),
                (Aides, "COMPATIBLE_CREATION COMPATIBLE_MODIFICATION COMPATIBLE_TRANSFERT COMPATIBLE_LG COMPATIBLE_PP COMPATIBLE_PM"),
                (Infogreffe, "INFOGREFFE")),
        },
        new("ETAT_ETBLS_CFE", "EtatEtablissement", "R_ETATETBLSC_VALEUR",
            [("R_ETATETBLSC_VALEUR", "Code"), ("R_ETATETBLSC_LIBELLE_ECRAN", "Libelle"), ("R_ETATETBLSC_ABREGE_EDIT", "LibelleAbrege"), ("R_ETATETBLSC_SIMPLIFIE_EDIT", "LibelleEdition"), ("R_ETATETBLSC_DEVELOPPE_EDIT", "LibelleDeveloppe"), ("R_ETATETBLSC_UTILISABLE_SAISIE", "EstActif")])
        {
            EstListe = true, HorsListe = new([Porte("ETABLISSEMENT", "ETBLS_ETAT_ETBLS_CFE")]),
            Ecartees = EcartsDeListe.Ecarter("R_ETATETBLSC_",
                (EcartsDeListe.AncienCode, "ISO SYNONYME AMITEL"),
                (EcartsDeListe.AideSaisie, "AIDE_LIGNE CONSIGNES"),
                (EcartsDeListe.FormeEdition, "EXHAUSTIF_EDIT"),
                (EcartsDeListe.Suivi, "DATE_CREATION AUTEUR_CREATION DATE_MODIF AUTEUR_MODIF DATE_DESACTIVATION ETAT"),
                (EcartsDeListe.Partenaire, "VALEUR_NFEAI_RECEP"),
                (Aides, "COMPATIBLE_PP COMPATIBLE_AC COMPATIBLE_PM")),
        },
        new("DESTINATION_ETBLS_CFE", "DestinationEtablissement", "R_DESTINATIO_VALEUR",
            [("R_DESTINATIO_VALEUR", "Code"), ("R_DESTINATIO_LIBELLE_ECRAN", "Libelle"), ("R_DESTINATIO_ABREGE_EDIT", "LibelleAbrege"), ("R_DESTINATIO_SIMPLIFIE_EDIT", "LibelleEdition"), ("R_DESTINATIO_DEVELOPPE_EDIT", "LibelleDeveloppe"), ("R_DESTINATIO_UTILISABLE_SAISIE", "EstActif"), ("R_DESTINATIO_INFOGREFFE", "CodeInfogreffe"), ("R_DESTINATIO_INFOGREFFE_LIB", "LibelleInfogreffe")])
        {
            EstListe = true, HorsListe = new([Porte("ETABLISSEMENT", "ETBLS_DESTINATION_ETBLS_CFE")]),
            Ecartees = EcartsDeListe.Ecarter("R_DESTINATIO_",
                (EcartsDeListe.AncienCode, "ISO SYNONYME AMITEL AGORA"),
                (EcartsDeListe.AideSaisie, "AIDE_LIGNE CONSIGNES"),
                (EcartsDeListe.FormeEdition, "EXHAUSTIF_EDIT"),
                (EcartsDeListe.Suivi, "DATE_CREATION AUTEUR_CREATION DATE_MODIF AUTEUR_MODIF DATE_DESACTIVATION ETAT"),
                (EcartsDeListe.Partenaire, "VALEUR_NFEAI_RECEP"),
                (Aides, "AUTRE COMPATIBLE_FERMETURE COMPATIBLE_TRANSFERT COMPATIBLE_LG COMPATIBLE_PP COMPATIBLE_PM"),
                (Infogreffe, "INFOGREFFE_RECEP")),
        },
        new("NATURE_ACTIVITES", "NatureActivite", "R_NATUREACTI_VALEUR",
            [("R_NATUREACTI_VALEUR", "Code"), ("R_NATUREACTI_LIBELLE_ECRAN", "Libelle"), ("R_NATUREACTI_ABREGE_EDIT", "LibelleAbrege"), ("R_NATUREACTI_SIMPLIFIE_EDIT", "LibelleEdition"), ("R_NATUREACTI_DEVELOPPE_EDIT", "LibelleDeveloppe"), ("R_NATUREACTI_UTILISABLE_SAISIE", "EstActif")])
        {
            EstListe = true, HorsListe = new([Porte("ACTIVITE", "ACTVT_NATURE_ACTIVITES"), Porte("BRANCHE_ACTIVITE", "BRACT_NATURE_ACTIVITES")]),
            Ecartees = EcartsDeListe.Ecarter("R_NATUREACTI_",
                (EcartsDeListe.AncienCode, "ISO SYNONYME AMITEL AGORA GAGI PARIS"),
                (EcartsDeListe.AideSaisie, "REC_FREQEXPERT REC_AUTH REC_STOP REC_NIV EMI_FREQEXPERT EMI_AUTH EMI_STOP AIDE_LIGNE CONSIGNES"),
                (EcartsDeListe.FormeEdition, "EXHAUSTIF_EDIT GENRE NOMBRE"),
                (EcartsDeListe.Suivi, "DATE_CREATION AUTEUR_CREATION DATE_MODIF AUTEUR_MODIF DATE_DESACTIVATIO ETAT"),
                (EcartsDeListe.Partenaire, "VALEUR_NFEAI_RECEP")),
        },
        new("LIEU_EXERCICE_CFE", "LieuExercice", "R_LIEUEXERCI_VALEUR",
            [("R_LIEUEXERCI_VALEUR", "Code"), ("R_LIEUEXERCI_LIBELLE_ECRAN", "Libelle"), ("R_LIEUEXERCI_ABREGE_EDIT", "LibelleAbrege"), ("R_LIEUEXERCI_SIMPLIFIE_EDIT", "LibelleEdition"), ("R_LIEUEXERCI_DEVELOPPE_EDIT", "LibelleDeveloppe"), ("R_LIEUEXERCI_UTILISABLE_SAISIE", "EstActif")])
        {
            EstListe = true, HorsListe = new([Porte("ACTIVITE", "ACTVT_LIEU_EXERCICE_CFE")]),
            Ecartees = EcartsDeListe.Ecarter("R_LIEUEXERCI_",
                (EcartsDeListe.AncienCode, "ISO SYNONYME"),
                (EcartsDeListe.AideSaisie, "AIDE_LIGNE CONSIGNES"),
                (EcartsDeListe.FormeEdition, "EXHAUSTIF_EDIT"),
                (EcartsDeListe.Suivi, "DATE_CREATION AUTEUR_CREATION DATE_MODIF AUTEUR_MODIF DATE_DESACTIVATION ETAT"),
                (EcartsDeListe.Partenaire, "VALEUR_NFEAI_RECEP VALEUR_NFEAI_EMIS")),
        },
    ];

    private static (string, string)[] Sous(string prefixe, params (string V2, string V3)[] colonnes) => [.. colonnes.Select(c => (prefixe + c.V2, c.V3))];

    private static readonly (string, string)[] Etranger =
    [
        ("LIEU_ETRANGER", "LieuEtranger"), ("NUM_ETRANGER", "NumeroEtranger"), ("FORM_JURIDIQUE_UTI_BRIS", "FormeJuridiqueEtrangere"), .. Bris,
    ];

    private static (string, string)[] Bris =>
    [
        ("EUID", "Euid"), ("CODE_REGISTRE_BRIS", "CodeRegistreEtranger"), ("LIBELLE_REGISTRE_BRIS", "LibelleRegistreEtranger"), ("CODE_LANGUE_REGISTRE_BRIS", "LangueRegistreEtranger"),
        ("LIBELLE_DENO_BRIS", "DenominationEtrangere"), ("CODE_LANGUE_DENO_BRIS", "LangueDenominationEtrangere"),
    ];

    private static readonly (string, string)[] Annonces =
    [
        ("ID_ANACT", "IdActivite"), ("ID_ENTRG", "IdEntourage"), ("DATE_ACTE", "DateActe"), ("TEXTE_ACTE", "TexteActe"), ("JOURNAL_ANNONCES", "JournalAnnonces"), ("DATE_JAL_1", "DateAnnonce"),
        ("LIEN_DATES_JAL", "LienAnnonces"), ("DATE_JAL_2", "DateSecondeAnnonce"),
    ];

    private const string NumeroNonInscrit = "(SELECT n.NumeroNonInscrit FROM rcs.Dossier AS n WHERE n.Id = f.IdDossier)",
        NumeroInscrit = "(SELECT ISNULL(soc.IdV2, soc.IdDossier) FROM rcs.DossierMorale AS soc WHERE soc.IdDossier = f.IdDossier)";

    /// <summary>Ce que l'etablissement <paramref name="alias"/> pointait dans RIG v2, et qui le dit maintenant : en SQL, le numero de la ligne qui est a lui (une au plus).</summary>
    public static string ActiviteDe(string alias) => $"(SELECT sien.Id FROM rcs.Activite AS sien WHERE sien.IdEtablissement = {alias}.Id AND sien.Niveau <> N'Branche')";

    /// <summary>D'ou vient son fonds : une mutation (achat, apport), une location-gerance (<see cref="ActiviteDe"/>).</summary>
    public static string MutationDe(string alias) => $"(SELECT sien.Id FROM rcs.OrigineFonds AS sien WHERE sien.IdEtablissement = {alias}.Id AND sien.IdActivite IS NULL AND sien.Nature = N'Mutation')";

    public static string LocationDe(string alias) => $"(SELECT sien.Id FROM rcs.OrigineFonds AS sien WHERE sien.IdEtablissement = {alias}.Id AND sien.IdActivite IS NULL AND sien.Nature = N'LocationGerance')";

    /// <summary>Son nom de domaine ; RIG v2 n'en gardait qu'un par etablissement.</summary>
    public static string NomDomaineDe(string alias) => $"(SELECT MIN(sien.Nom) FROM rcs.NomDomaine AS sien WHERE sien.IdEtablissement = {alias}.Id)";

    public static readonly Registre.Table
        Lieu = new("ETABLISSEMENT", "Etablissement", "ETBLS_ID_ETBLS", Sous("ETBLS_",
        [
            ("ID_ETBLS", "Id"), ("ID_DSRCS", "IdDossier"), ("NUM_ORDRE", "Ordre"), ("TYPE_ADRESSE", "TypeAdresse"), ("ID_ADRBS", "IdAdresse"), ("ID_ACTRC", "IdActionOuverture"),
            ("ID_ACTRC_FIN", "IdActionFermeture"), ("DATE_DEBUT", "DateDebut"), ("SUPPRIM_DATE_FIN", "DateFin"), ("SUPPRIME", "EstSupprime"), ("ETAT_ETBLS_CFE", "Etat"), ("CATEGORIE_ETBLS_CFE", "Categorie"),
            ("DESTINATION_ETBLS_CFE", "Destination"), ("DESTINATION_AUTRE", "AutreDestination"), ("ORIGINE_FONDS", "OrigineFonds"), ("TEXTE_ORIGINE", "TexteOrigine"),
            ("MODE_EXPLOITATION", "ModeExploitation"), ("TEXTE_EXPLOITATION", "TexteExploitation"), ("STATUT_LOCAL", "StatutLocal"), ("FIN_DEROGATOIRE", "DateFinDerogation"),
            ("DATE_DOMICILIATION", "DateDomiciliation"), ("DOMICILIATAIRE", "Domiciliataire"), ("SIREN_DOMICI", "SirenDomiciliataire"), ("CODE_GREFFE_2", "GreffeDomiciliataire"),
            ("RCS_DOMICI", "RcsDomiciliataire"), ("ENSEIGNE", "Enseigne"), ("NOM_COMMERCIAL", "NomCommercial"), ("NIC", "Nic"), ("CODE_GREFFE", "CodeGreffe"), ("NUM_GESTION", "NumeroGestion"),
            ("CODE_ADRESSE_BODACC", "CodeAdresseBodacc"), ("NUM_INFOGREFFE", "NumeroInfogreffe"), ("TEXTE_LIBRE", "TexteLibre"), ("ACTIVITE_IDEM", "EstActiviteIdentique"),
            ("ADRESSE_IDEM", "EstAdresseIdentique"), ("COMMERCIAL", "EstCommercial"), ("1ER_OUVERT_EN_FRANCE", "EstPremierEnFrance"), ("AMBULANT", "EstAmbulant"), ("DEJA_CONNU_TRANSFERT", "EstDejaConnu"),
            ("GREFFE_HR_RESTE_ACT_OUI", "ResteEnActivite"), ("GREFFE_HR_RESTE_ACT_NON", "CesseActivite"), ("PEA_OUI", "AvecPea"), ("PEA_NON", "SansPea"), ("PRESENCE_SALARIE_OUI", "AvecSalarie"),
            ("PRESENCE_SALARIE_NON", "SansSalarie"), ("NB_SALARIES", "NombreSalaries"), ("NB_SALARIES_ENTREPRISE", "NombreSalariesEntreprise"), ("NB_APPRENTIS", "NombreApprentis"),
            ("DATE_SALARIES", "DateEmbauche"), ("DATE_CES_EMPLOI_SALARIE", "DateFinEmploi"), ("ATTENTE_PIECE", "EstEnAttentePiece"), ("PIECE_ATTENDUE", "PieceAttendue"), .. Etranger,
        ]))
        {
            Rendues = new()
            {
                ["ETBLS_ID_NINSC"] = NumeroNonInscrit,
                ["ETBLS_ID_ACTVT"] = ActiviteDe("f"), ["ETBLS_ID_MTFND"] = MutationDe("f"), ["ETBLS_ID_LOI56"] = LocationDe("f"), ["ETBLS_NOM_DOMAINE"] = NomDomaineDe("f"),
            },
        },
        Activite = new("ACTIVITE", "Activite", "ACTVT_ID_ACTVT", Sous("ACTVT_",
        [
            ("ID_ACTVT", "Id"), ("ID_DSRCS", "IdDossier"), ("ACTIVITE_DECLAREE", "ActiviteDeclaree"), ("RESUME", "Resume"), ("NATURE_ACTIVITES", "NatureActivite"), ("AUTRE_NATURE", "AutreNature"),
            ("CODE_NAF", "CodeNaf"), ("CODE_APE", "CodeApe"), ("DATE_DEBUT", "DateDebut"), ("SUPPRIM_DATE_FIN", "DateFin"), ("ACTIVITE_AMBULANTE", "EstAmbulante"), ("ACTIVITE_FORAINE", "EstForaine"),
            ("ACTIVITE_REGLEMENTEE", "EstReglementee"), ("PERMANENTE", "EstPermanente"), ("SAISONNIERE", "EstSaisonniere"), ("LIEU_EXERCICE_CFE", "LieuExercice"), ("AUTRE_EXERCICE", "AutreLieuExercice"),
            ("SURFACE", "Surface"), ("ACTIVITE_ORIGINE_CFE", "Modification"), ("ACTIVITE_ORIGINE_AUTRE", "AutreModification"),
        ]))
        {
            Filtre = "f.Niveau <> N'Branche'",
            // Pour une requete de la V3 jouee dans une base RIG v2 (DossierDca.Sql).
            Complements = [new("", "Niveau", new Conversion("celle de l'inscrit si elle nomme son dossier", "CASE WHEN ACTVT_ID_DSRCS IS NULL AND ACTVT_ID_NINSC IS NULL THEN N'Etablissement' ELSE N'Inscrit' END"))],
            // RIG v2 ne disait le dossier que de l'activite de l'inscrit : la fiche les distingue ainsi.
            Rendues = new() { ["ACTVT_ID_DSRCS"] = "CASE WHEN f.Niveau = N'Inscrit' THEN f.IdDossier END", ["ACTVT_ID_NINSC"] = $"CASE WHEN f.Niveau = N'Inscrit' THEN {NumeroNonInscrit} END" },
        },
        Branche = new("BRANCHE_ACTIVITE", "Activite", "BRACT_ID_ANACT", Sous("BRACT_",
        [
            ("ID_ANACT", "Id"), ("ID_ETBLS", "IdEtablissement"), ("NUM_ORDRE", "Ordre"), ("PARTIE_ACTIVITE", "ActiviteDeclaree"), ("RESUME", "Resume"), ("NATURE_ACTIVITES", "NatureActivite"),
            ("CODE_NAF", "CodeNaf"), ("CODE_APE", "CodeApe"), ("DATE_DEBUT", "DateDebut"), ("SUPPRIM_DATE_FIN", "DateFin"), ("ACTIVITE_AMBULANTE", "EstAmbulante"), ("ACTIVITE_FORAINE", "EstForaine"),
            ("ACTIVITE_REGLEMENTEE", "EstReglementee"), ("PERMANENTE", "EstPermanente"), ("SAISONNIERE", "EstSaisonniere"), ("PRINCIPALE", "Importance"), ("TYPE_ADRESSE", "TypeAdresse"),
            ("ENSEIGNE", "Enseigne"), ("ORIGINE_FONDS", "OrigineFonds"), ("MODE_EXPLOITATION", "ModeExploitation"), ("DATE_MAJ", "ModifieLe"), ("SUPPRIME", "EstSupprimee"),
            ("ATTENTE_PIECE", "EstEnAttentePiece"), ("PIECE_ATTENDUE", "PieceAttendue"),
        ])) { Filtre = "f.Niveau = N'Branche'" },
        Condition = new("ACTIVITE_CONDITIONS_EXERCICE", "ConditionExercice", "ACTCE_ID_ACTCE", Sous("ACTCE_",
            [("ID_ACTCE", "Id"), ("ID_ETBLS", "IdEtablissement"), ("ID_ANACT", "IdActivite"), ("AUTORITE", "Autorite"), ("DATE_DELIVRANCE", "DateDelivrance"), ("DATE_ECHEANCE", "DateEcheance")]))
            { Rendues = new() { ["ACTCE_ID_ETBLS"] = SaufBranche } },
        LEntourage = new("ENTOURAGE", "EntourageNomme", "ENTRG_ID_ENTRG", Sous("ENTRG_",
        [
            ("ID_ENTRG", "Id"), ("ID_INSPM", "IdDossier"), ("ID_ETBLS", "IdEtablissement"), ("ID_ANACT", "IdActivite"), ("ID_ADRBS", "IdAdresse"), ("ROLE_ENTOURAGE", "Role"), ("TYPE_ROLE", "TypeRole"), ("NUM_ORDRE", "Ordre"),
            ("CIVILITE", "Civilite"), ("PATRONYME", "Patronyme"), ("PRENOMS", "Prenoms"), ("NOM_USAGE", "NomUsage"), ("DENOMINATION", "Denomination"), ("SIGLE", "Sigle"),
            ("FORME_JURIDIQUE_UTI", "FormeJuridique"), ("NUM_SIREN", "Siren"), ("DATE_NAISSANCE", "DateNaissance"), ("DATE_NAISSANCE_NC", "NaissanceNonControlee"), ("LIEU_NAISSANCE", "LieuNaissance"),
            ("DEPARTEMENT_NAISS", "DepartementNaissance"), ("ARROND_NAISSANCE", "ArrondissementNaissance"), ("PAYS", "PaysNaissance"), ("NATIONALITE", "Nationalite"), ("CODE_GREFFE", "CodeGreffe"),
            ("NUM_GESTION", "NumeroGestion"), ("TEXTE_ENTOURAGE", "Texte"), ("DATE_ENTOURAGE", "DateRole"), ("SENS_DATE_ENTOURAGE", "SensDateRole"), ("NON_INSCRIT", "EstNonInscrit"),
            ("SUPPRIME", "EstSupprime"), ("MODIF_DIRIGEANT_CFE", "ModificationCfe"), ("DATE_EFFET", "DateEffet"), .. Etranger,
        ]))
        {
            // De la societe elle-meme : ni d'un etablissement, ni nommee par l'origine d'un fonds.
            Rendues = new()
            {
                ["ENTRG_ID_ETBLS"] = SaufBranche,
                ["ENTRG_ID_INSPM"] = "CASE WHEN f.IdEtablissement IS NULL AND NOT EXISTS (SELECT 1 FROM rcs.OrigineFonds AS fonds WHERE fonds.IdEntourage = f.Id) THEN " + NumeroInscrit + " END",
            },
        },
        Mutation = new("MUTATION_FONDS", "OrigineFonds", "MTFND_ID_MTFND", Sous("MTFND_",
        [
            ("ID_MTFND", "Id"), .. Annonces, ("NATURE_ACTE", "NatureActe"), ("DATE_JOUISSANCE", "DateJouissance"), ("MONTANT", "Montant"), ("PRIX_EVALUE", "EstPrixEvalue"), ("MONNAIE", "Monnaie"),
            ("ELECTION_DOMICILE", "ElectionDomicile"), ("CODE_GREFFE", "GreffeCreances"), ("DATE_ENREGISTREMENT_SIE", "DateEnregistrement"), ("PERCEPTION", "Perception"), ("VOLUME", "Volume"),
            ("REFERENCE", "Reference"), ("BODACC_PREA", "ABodaccPrealable"),
        ])) { Filtre = "f.Nature = N'Mutation'" },
        Location = new("LOI_1956", "OrigineFonds", "LOI56_ID_LOI56", Sous("LOI56_",
        [
            ("ID_LOI56", "Id"), .. Annonces, ("DATE_EFFET", "DateEffet"), ("DATE_EXPIRATION", "DateExpiration"), ("TACITE_RECONDUC", "EstTaciteReconduction"),
            ("DISPENSE_CONDITIONS", "EstDispenseConditions"), ("TEXTE_DEROGATION", "TexteDerogation"),
        ])) { Filtre = "f.Nature = N'LocationGerance'" },
        Domaine = new("NOMDOMAINE_PM", "NomDomaine", "NODOMPM_ID_NODOMPM", Sous("NODOMPM_",
            [("ID_NODOMPM", "Id"), ("ID_INSPM", "IdDossier"), ("ID_ACTRC", "IdAction"), ("NOMDOMAINE", "Nom"), ("ETAT", "Etat")])) { Filtre = "f.IdEtablissement IS NULL", Rendues = new() { ["NODOMPM_ID_INSPM"] = NumeroInscrit } },
        Exterieure = new("HORS_RESSORT", "ImmatriculationExterieure", "HRRSS_ID_HRRSS", Sous("HRRSS_",
        [
            ("ID_HRRSS", "Id"), ("ID_DSRCS", "IdDossier"), ("NUM_ORDRE", "Ordre"), ("CODE_GREFFE", "CodeGreffe"), ("NUM_GESTION", "NumeroGestion"), ("TYPE_RCS", "TypeRcs"),
            ("DATE_IMMAT", "DateImmatriculation"), ("ETAT_HR", "Etat"), ("MAINTENU_SUPPRIME", "SuiteTransfert"), ("ANCIEN_SIEGE", "EstAncienSiege"), ("SUPPRIME", "EstSupprimee"),
            ("SUPPRIM_DATE_FIN", "DateFin"), ("TEXTE_HORS_RESSORT", "Texte"), ("NUM_INFOGREFFE", "NumeroInfogreffe"), ("ETRANGER", "EstEtrangere"), ("PAYS", "Pays"), ("ID_ADRBS", "IdAdresse"),
            ("NOM_REGISTRE", "NomRegistre"), ("LIEU_REGISTRE", "LieuRegistre"), ("NUM_ETRANGER", "NumeroEtranger"), ("LOI_ETRANGERE", "LoiEtrangere"), ("ACTIVITE", "Activite"), .. Bris,
        ])) { Rendues = new() { ["HRRSS_ID_NINSC"] = NumeroNonInscrit } },
        Patrimoine = new("AFFECTATION_PATRIMOINE", "PatrimoineAffecte", "AFFPA_ID_AFFPA", Sous("AFFPA_",
        [
            ("ID_AFFPA", "Id"), ("ID_DSRCS", "IdDossier"), ("NUM_ORDRE", "Ordre"), ("DENOMINATION", "Denomination"), ("OBJET", "Objet"), ("ID_ADRBS", "IdAdresse"), ("DATE_CLOTURE", "ClotureExercice"),
            ("REGISTRE_IMMAT", "Registre"), ("LIEU_REGISTRE", "LieuRegistre"), ("DATE_DEPOT_INITIAL", "DateDepotInitial"), ("NUM_DEPOT_INITIAL", "NumeroDepotInitial"), ("OPPOSABILITE", "EstOpposable"),
            ("DATE_RENONCEMENT", "DateRenoncement"), ("TYPE_RENONCEMENT", "TypeRenoncement"), ("SUPPRIME", "EstSupprime"), ("DATE_SUPPRIME", "DateSuppression"),
            ("FISCAL_DECLARATION_CFE", "ImpositionBenefices"), ("FISCAL_FRANCHISE_TVA_CFE", "RegimeTva"), ("FISCAL_OPTION_TVA_CFE", "OptionTva"),
            ("OPT_VERSEMENT_LIBERATOIRE", "AvecVersementLiberatoire"), ("OPT_IMPOT_SOCIETES", "AvecImpotSocietes"), ("OPT_CREANCES_DETTES", "AvecCreancesDettes"),
            ("NUM_INFOGREFFE", "NumeroInfogreffe"), ("ID_ACTRC", "IdActionDebut"), ("ID_ACTRC_FIN", "IdActionFin"),
        ]));

    /// <summary>RIG v2 disait l'etablissement OU la branche ; la V3 dit toujours l'etablissement.</summary>
    private const string SaufBranche = "CASE WHEN f.IdActivite IS NULL THEN f.IdEtablissement END";

    public static readonly Registre.Table[] Tables = [.. Listes, Lieu, Activite, Branche, Condition, LEntourage, Mutation, Location, Domaine, Exterieure, Patrimoine];
}
