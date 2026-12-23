namespace RigV3.Serveur.Import;

/// <summary>
/// LES DIRIGEANTS (lot 26 du plan-ed72ac5b, 23/12/2026) : qui exerce une fonction dans un dossier, qui represente une societe dirigeante, et leurs situations matrimoniales.
/// Base/migrations/RCS-008_dirigeants.sql ; modele-cible.md § 4.1 ; explique : docs/reconstruction/modele-v3/personnes.md.
///
/// QUI EST QUI. Un dirigeant personne physique a sa personne a lui : 328 324 lignes donnent 168 757 combinaisons nom, prenoms et naissance, mais rien d'ecrit dans RIG v2 ne dit que
/// deux d'entre elles sont la meme personne ; c'est au greffe de le dire. Une societe dirigeante rejoint une personne deja connue sur deux preuves ensemble : le meme SIREN valide ET le
/// meme nom -- sa fiche ENTREPRISE d'abord, sinon la premiere ligne de dirigeant qui porte ce SIREN. Un representant et un conjoint ont leur personne a eux.
///
/// Mesure sur RIG_DEV entier le 23/12/2026 (lecture seule) : 367 522 dirigeants, un dossier chacun ; 328 322 ont une ligne physique, 39 198 une ligne morale, 2 les deux (la morale fait
/// foi, comme leur case « personne physique » decochee) ; 171 visent une action supprimee ; 6 290 representants, dont 2 de personne ; 26 467 situations, dont 313 de personne.
/// </summary>
public sealed class ReglesDirigeants : IReglesImport
{
    private const string
        Saisie = "etat de la saisie dans RIG v2, qu'aucun ecran de la V3 ne lit",
        Ailleurs = "ecrit deux fois par RIG v2 : la ligne de la personne (DIRIGEANT_PP, DIRIGEANT_PM) fait foi, c'est elle que le Kbis imprime",
        Dette = "exoneration d'une dette de l'ancien logiciel : « 0 » partout, qu'aucun ecran de la V3 ne lit",
        Minitel = "diffusion sur le Minitel, arretee";

    public string Domaine => "rcs";

    public IEnumerable<TableImport> Tables =>
    [
        Dirigeants.Fonction.Regle(), Dirigeants.Organe.Regle(), Dirigeants.Regime.Regle(),
        PersonnesDirigeantes, IdentitesDirigeantes, LesDirigeants,
        PersonnesRepresentantes, IdentitesRepresentantes, Representants,
        PersonnesConjointes, IdentitesConjointes, Situations,
    ];

    // ------------------------------------------------------------------------------------------------ Le dirigeant et sa ligne physique ou morale

    private const string Dirigeant = "DIRIGEANT", CleDirigeant = "DRGNT_ID_DRGNT";

    /// <summary>La ligne qui dit qui est le dirigeant : DIRIGEANT_PM (dpm), sinon DIRIGEANT_PP (dpp).</summary>
    private const string SaLigne = "LEFT JOIN dbo.DIRIGEANT_PM AS dpm ON dpm.DRGPM_ID_DRGNT = DRGNT_ID_DRGNT " +
                                   "LEFT JOIN dbo.DIRIGEANT_PP AS dpp ON dpp.DRGPP_ID_DRGNT = DRGNT_ID_DRGNT AND dpm.DRGPM_ID_DRGPM IS NULL";

    private static readonly TableFondue[] SesLignes =
    [
        new("DIRIGEANT_PM", "DRGPM_ID_DRGPM", "DRGPM_ID_DRGNT = DRGNT_ID_DRGNT")
        {
            Ecartees = EcartsDeListe.Ecarter("DRGPM_", (Saisie, "ETAT_INFO"), (Dette, "EXONERE_DETTE"),
                ("registre etranger de la societe : 3 lignes, qu'aucun ecran de la V3 ne lit", "NUMREGISTRE LIEUREGIST")),
        },
        new("DIRIGEANT_PP", "DRGPP_ID_DRGPP", "DRGPP_ID_DRGNT = DRGNT_ID_DRGNT")
        {
            Ecartees = EcartsDeListe.Ecarter("DRGPP_", (Saisie, "ETAT_INFO"), (Dette, "EXONERE_DETTE"),
                ("aide a la creation d'entreprise, faux partout", "ACCRE"), ("seconde situation (marie, veuf...) : 39 lignes, qu'aucun ecran de la V3 ne lit", "CODE_SITUATION_2")),
        },
    ];

    private static ColonneReprise De(string v3, string expression, string motif = "sa ligne DIRIGEANT_PM ou DIRIGEANT_PP") => new("", v3, new Conversion(motif, expression));
    private static ColonneReprise Physique(string colonne, string v3, bool code = false) => De(v3, code ? $"NULLIF(dpp.DRGPP_{colonne}, '')" : $"dpp.DRGPP_{colonne}");
    private static ColonneReprise Morale(string colonne, string v3, bool code = false) => De(v3, code ? $"NULLIF(dpm.DRGPM_{colonne}, '')" : $"dpm.DRGPM_{colonne}");
    /// <summary>Ecrit sur la ligne de la personne et sur celle du dirigeant. D'une societe, la sienne seule, celle que le Kbis imprime : 93 dirigeants sur 39 200 ont un greffe ou un SIREN
    /// que seule la ligne DIRIGEANT portait, et que RIG v2 n'imprimait pas. D'une personne physique, la sienne, sinon l'autre.</summary>
    private static ColonneReprise DesDeux(string colonne, string v3)
        => De(v3, $"CASE WHEN dpm.DRGPM_ID_DRGPM IS NOT NULL THEN NULLIF(dpm.DRGPM_{colonne}, '') ELSE COALESCE(NULLIF(dpp.DRGPP_{colonne}, ''), NULLIF(DRGNT_{colonne}, '')) END",
              "ecrit deux fois : la ligne de la personne, sinon celle du dirigeant physique");

    // ------------------------------------------------------------------------------------------------ Qui est qui

    private const string SirenDuPm = "dpm.DRGPM_NUM_SIREN";

    private static string MemeNom(string a, string b) => $"UPPER(LTRIM(RTRIM({a}))) = UPPER(LTRIM(RTRIM({b})))";

    /// <summary>(Siren, Id) : la premiere ligne de societe dirigeante qui porte chaque SIREN valide qu'aucune fiche ENTREPRISE ne porte ; une ligne deja en place d'abord.</summary>
    private static readonly string Premieres =
        "SELECT s.Siren, MIN(s.Poids) % 1000000000 AS Id FROM (SELECT pmx.DRGPM_NUM_SIREN AS Siren, CAST(pmx.DRGPM_ID_DRGNT AS bigint) + " +
        $"{EnPlace.Rang("rcs.Personne", Dirigeant, "pmx.DRGPM_ID_DRGNT", 1_000_000_000)} AS Poids FROM dbo.DIRIGEANT_PM AS pmx WHERE {ReglesPersonnes.Valide("pmx.DRGPM_NUM_SIREN")} " +
        "AND NOT EXISTS (SELECT 1 FROM dbo.ENTREPRISE AS enx WHERE enx.ENTRP_SIREN = pmx.DRGPM_NUM_SIREN)) AS s GROUP BY s.Siren";

    private static readonly Reunion
        MemeEntreprise = new($"SELECT pmx.DRGPM_ID_DRGNT AS IdReunie, elx.Id AS IdGardee FROM dbo.DIRIGEANT_PM AS pmx JOIN ({ReglesPersonnes.Elues}) AS elx ON elx.Siren = pmx.DRGPM_NUM_SIREN " +
            $"JOIN dbo.ENTREPRISE AS enx ON enx.ENTRP_ID_RPRTR = elx.Id WHERE enx.ENTRP_CIVILITE = 'PM' AND {MemeNom("enx.ENTRP_DESIGNATION", "pmx.DRGPM_DENOMINATION_USAGE")}",
            "le SIREN valide et le nom d'une entreprise du greffe") { TableV2Gardee = "ENTREPRISE" },
        MemeSociete = new($"SELECT pmx.DRGPM_ID_DRGNT AS IdReunie, pre.Id AS IdGardee FROM dbo.DIRIGEANT_PM AS pmx JOIN ({Premieres}) AS pre ON pre.Siren = pmx.DRGPM_NUM_SIREN " +
            $"JOIN dbo.DIRIGEANT_PM AS pmg ON pmg.DRGPM_ID_DRGNT = pre.Id WHERE pmx.DRGPM_ID_DRGNT <> pre.Id AND {MemeNom("pmg.DRGPM_DENOMINATION_USAGE", "pmx.DRGPM_DENOMINATION_USAGE")}",
            "le SIREN valide et le nom d'une societe deja dirigeante ailleurs");

    private static readonly Conversion SansFiche = new("connue par sa seule fonction : hors de la recherche des entreprises", "CAST(0 AS bit)");

    private static TableImport PersonnesDirigeantes => ReglesPersonnes.Regle("rcs.Personne", Dirigeant, new OrigineV2(Dirigeant, CleDirigeant,
        [
            De("Nature", "CASE WHEN dpm.DRGPM_ID_DRGPM IS NULL THEN N'Physique' ELSE N'Morale' END", "societe si elle a une ligne DIRIGEANT_PM"),
            new("", "EstEntreprise", SansFiche), De("Siren", "CASE WHEN pre.Id IS NOT NULL THEN dpm.DRGPM_NUM_SIREN END", "le SIREN valide, a la premiere ligne qui le porte"),
        ]) { EstComplement = true, Jointure = $"{SaLigne} LEFT JOIN ({Premieres}) AS pre ON pre.Id = DRGNT_ID_DRGNT", Reunions = [MemeEntreprise, MemeSociete] });

    private static TableImport IdentitesDirigeantes => ReglesPersonnes.Regle("rcs.Identite", Dirigeant, new OrigineV2(Dirigeant, CleDirigeant,
        [
            new(CleDirigeant, "IdPersonne"),
            De("EstCourante", "CAST(CASE WHEN reu.IdReunie IS NULL THEN 1 ELSE 0 END AS bit)", "le nom courant de sa personne, sauf si elle etait deja connue"),
            De("Civilite", "CASE WHEN dpm.DRGPM_ID_DRGPM IS NULL THEN NULLIF(dpp.DRGPP_CIVILITE, '') ELSE 'PM' END", "PM pour une societe, comme ENTREPRISE"),
            Physique("PATRONYME", "Patronyme"), Physique("PRENOMS_ETAT_CIVIL", "Prenoms"), Physique("NOM_USAGE", "NomUsage"), Physique("PRENOM_USAGE", "Prenom"),
            Physique("PSEUDONYME", "Pseudonyme"), Physique("PRENOM_PSEUDO", "PrenomPseudonyme"), Physique("SURNOM", "Surnom"), Physique("DATE_NAISSANCE", "DateNaissance"),
            Physique("DATE_NAISSANCE_NC", "NaissanceNonControlee"), Physique("LIEU_NAISSANCE", "LieuNaissance"), Physique("DEPARTEMENT_NAISS", "DepartementNaissance"),
            Physique("ARROND_NAISSANCE", "ArrondissementNaissance"), Physique("PAYS", "PaysNaissance", code: true),
            De("Nationalite", "COALESCE(NULLIF(dpm.DRGPM_NATIONALITE, ''), NULLIF(dpp.DRGPP_NATIONALITE, ''))"), Morale("NATIONALITE_2", "SecondeNationalite", code: true),
            Physique("TYPE_PIECE_IDENT", "TypePieceIdentite", code: true), Physique("DATE_PIECE_IDENT", "DatePieceIdentite"), Physique("NUM_PIECE_IDENT", "NumeroPieceIdentite"),
            Morale("DENOMINATION_USAGE", "Denomination"), Morale("DENOMINATION_STATUT", "DenominationStatuts"), Morale("SIGLE", "Sigle"),
            Morale("FORME_JURIDIQUE_UTI", "FormeJuridique", code: true), Morale("NOM_COMMERCIAL", "NomCommercial"), DesDeux("NUM_SIREN", "SirenDeclare"),
        ])
        {
            EstComplement = true,
            Jointure = $"{SaLigne} LEFT JOIN ({MemeEntreprise.SourceV2} UNION ALL {MemeSociete.SourceV2}) AS reu ON reu.IdReunie = DRGNT_ID_DRGNT",
        },
        ("IdPersonne", Dirigeant), ("Civilite", null), ("PaysNaissance", null), ("Nationalite", null), ("SecondeNationalite", null), ("TypePieceIdentite", null), ("FormeJuridique", null));

    private static TableImport LesDirigeants => ReglesPersonnes.Regle("rcs.Dirigeant", null, new OrigineV2(Dirigeant, CleDirigeant,
        [
            new(CleDirigeant, "Id"), new("DRGNT_ID_DSRCS", "IdDossier"), new("DRGNT_NUM_ORDRE", "Ordre"), De("IdIdentite", "DRGNT_ID_DRGNT", "son nom : l'identite de meme numero V2"),
            new("DRGNT_ID_ADRBS", "IdAdresse"), new("DRGNT_ADRESSE_OCCULTEE", "EstAdresseOccultee"),
            new("DRGNT_ID_ACTRC", "IdAction", new Conversion("l'action, si elle existe encore", "act.ACTRC_ID_ACTRC") { Vides = "act.ACTRC_ID_ACTRC IS NULL" }),
            De("IdSituationMatrimoniale", "dpp.DRGPP_ID_MTRMN"), new("DRGNT_FONCTION_DIRIGEANT", "Fonction"), new("DRGNT_ANC_FONCTION_DIRIGEANT", "AncienneFonction", Conversion.VideEnNull),
            new("DRGNT_ORGANE_COLLEGIAL", "EstOrganeCollegial"), new("DRGNT_TYPE_COLLEGIAL", "OrganeCollegial", Conversion.VideEnNull), new("DRGNT_ASSOCIE_ISR", "EstAssocie"),
            De("EstAssocieUnique", "ISNULL(dpm.DRGPM_ASSOCIE_UNIQUE, 0)"), new("DRGNT_DIRECTION_ADMINI", "EstDirection"), new("DRGNT_SURVEILLANCE", "EstSurveillance"),
            new("DRGNT_CONTROLE_EXTERNE", "EstControleExterne"), De("EngagementSociete", "COALESCE(NULLIF(dpm.DRGPM_ENGAGE_STE, ''), NULLIF(dpp.DRGPP_ENGAGE_STE, ''))"),
            new("DRGNT_DATE_ENTREE", "DateEntree"), new("DRGNT_SUPPRIM_DATE_FIN", "DateFin"), new("DRGNT_DATE_EXPIRATION", "DateExpiration"), new("DRGNT_SUPPRIME", "EstSupprime"),
            new("DRGNT_MODIF_DIRIGEANT_CFE", "ModificationCfe", Conversion.VideEnNull), new("DRGNT_DATE_EFFET_MODIF", "DateEffetModification"), new("DRGNT_NUM_INFOGREFFE", "NumeroInfogreffe"),
            DesDeux("CODE_GREFFE", "CodeGreffe"), DesDeux("NUM_GESTION", "NumeroGestion"), Physique("CODE_SITUATION", "CodeSituation", code: true),
            Physique("TYPE_CONJOINT", "TypeConjoint", code: true), Physique("NOM_CONJOINT", "NomConjoint"), De("EstSousTutelle", "ISNULL(dpp.DRGPP_TUTELLE, 0)"),
            De("EstSousCuratelle", "ISNULL(dpp.DRGPP_CURATELLE, 0)"), Physique("CHAMBRE_METIER", "ChambreMetiers"),
            De("TexteRepresentation", "COALESCE(dpm.DRGPM_TEXTE_RPPM, dpp.DRGPP_TEXTE_RPPP)"), De("IdPhysiqueV2", "dpp.DRGPP_ID_DRGPP", "son numero DIRIGEANT_PP, que TNS vise"),
        ])
        {
            Jointure = $"{SaLigne} LEFT JOIN dbo.ACTION_RCS AS act ON act.ACTRC_ID_ACTRC = DRGNT_ID_ACTRC", Jointes = SesLignes,
            ColonnesEcartees =
            [
                .. EcartsDeListe.Ecarter("DRGNT_", (Saisie, "ETAT_INFO"), (Minitel, "PAS_SUR_MINITEL"), (Dette, "EXODETTE"), (Ailleurs, "NUM_SIREN NUM_GESTION CODE_GREFFE"),
                    ("la ligne DIRIGEANT_PM ou DIRIGEANT_PP le dit, et la nature de sa personne le garde", "PERSONNE_PHYSIQUE"),
                    ("ancienne case, remplacee par ENGAGE_STE dans RIG v2 : 130 lignes, qu'aucun ecran de la V3 ne lit", "ENG_SEUL_STE_OUI ENG_SEUL_STE_NON")),
                ReglesPersonnes.SousAdresse("DRGNT_ID_SSADR_X", "DRGNT_ID_ADRBS"),
            ],
        },
        ("IdDossier", "DOSSIER_RCS"), ("IdIdentite", Dirigeant), ("IdAdresse", "ADRESSE_BASE"), ("IdAction", null), ("IdSituationMatrimoniale", null), ("Fonction", null),
        ("AncienneFonction", null), ("OrganeCollegial", null), ("CodeSituation", null));

    // ------------------------------------------------------------------------------------------------ Le representant d'une societe dirigeante

    private const string Representant = "REPRESENTANT_PM", CleRepresentant = "RPPM_ID_RPPM", SonDirigeant = "LEFT JOIN dbo.DIRIGEANT_PM AS dpm ON dpm.DRGPM_ID_DRGPM = RPPM_ID_DRGPM";

    private static readonly LignesEcartees RepresentantDePersonne = new("dpm.DRGPM_ID_DRGNT IS NULL", "representant d'aucune societe : son dirigeant n'existe plus");

    private static TableImport PersonnesRepresentantes => ReglesPersonnes.Regle("rcs.Personne", Representant, new OrigineV2(Representant, CleRepresentant,
        [
            new("", "Nature", new Conversion("societe si elle n'a qu'une denomination", "CASE WHEN RPPM_DENOMINATION <> '' AND ISNULL(RPPM_PATRONYME, '') = '' THEN N'Morale' ELSE N'Physique' END")),
            new("", "EstEntreprise", SansFiche),
        ]) { EstComplement = true, Jointure = SonDirigeant, Ecartees = [RepresentantDePersonne] });

    private static TableImport IdentitesRepresentantes => ReglesPersonnes.Regle("rcs.Identite", Representant, new OrigineV2(Representant, CleRepresentant,
        [
            new(CleRepresentant, "IdPersonne"), new("", "EstCourante", new Conversion("son seul nom", "CAST(1 AS bit)")), new("RPPM_CIVILITE", "Civilite", Conversion.VideEnNull),
            new("RPPM_PATRONYME", "Patronyme"), new("RPPM_PRENOMS_ETAT_CIVIL", "Prenoms"), new("RPPM_NOM_USAGE", "NomUsage"), new("RPPM_NATIONALITE", "Nationalite", Conversion.VideEnNull),
            new("RPPM_DATE_NAISSANCE", "DateNaissance"), new("RPPM_LIEU_NAISSANCE", "LieuNaissance"), new("RPPM_DEPARTEMENT_NAISS", "DepartementNaissance"),
            new("RPPM_ARROND_NAISSANCE", "ArrondissementNaissance"), new("RPPM_PAYS", "PaysNaissance", Conversion.VideEnNull), new("RPPM_DENOMINATION", "Denomination"),
            new("RPPM_FORME_JURIDIQUE_UTI", "FormeJuridique", Conversion.VideEnNull), new("RPPM_NUM_SIREN", "SirenDeclare", Conversion.VideEnNull),
            new("RPPM_TYPE_PIECE_IDENT", "TypePieceIdentite", Conversion.VideEnNull), new("RPPM_DATE_PIECE_IDENT", "DatePieceIdentite"), new("RPPM_NUM_PIECE_IDENT", "NumeroPieceIdentite"),
        ]) { EstComplement = true, Jointure = SonDirigeant, Ecartees = [RepresentantDePersonne] },
        ("IdPersonne", Representant), ("Civilite", null), ("Nationalite", null), ("PaysNaissance", null), ("FormeJuridique", null), ("TypePieceIdentite", null));

    private static TableImport Representants => ReglesPersonnes.Regle("rcs.RepresentantPermanent", null, new OrigineV2(Representant, CleRepresentant,
        [
            new(CleRepresentant, "Id"), new("RPPM_ID_DRGPM", "IdDirigeant", new Conversion("le dirigeant de sa ligne DIRIGEANT_PM", "dpm.DRGPM_ID_DRGNT")), new("RPPM_NUM_ORDRE", "Ordre"),
            new("", "IdIdentite", new Conversion("son nom : l'identite de meme numero V2", CleRepresentant)), new("RPPM_ID_ADRBS", "IdAdresse"), new("RPPM_ADRESSE_OCCULTEE", "EstAdresseOccultee"),
            new("RPPM_SUPPRIME", "EstSupprime"), new("RPPM_FONCTION_DIRIGEANT", "Fonction", Conversion.VideEnNull), new("RPPM_ENGAGE_STE", "EngagementSociete", Conversion.VideEnNull),
            new("RPPM_MODIF_DIRIGEANT_CFE", "ModificationCfe", Conversion.VideEnNull), new("RPPM_CODE_GREFFE", "CodeGreffe", Conversion.VideEnNull), new("RPPM_TITRE_SEJOUR", "TitreSejour"),
            new("RPPM_TITRE_EXPIRATION", "DateExpirationTitre"),
        ])
        {
            Jointure = SonDirigeant, Ecartees = [RepresentantDePersonne],
            ColonnesEcartees = [.. EcartsDeListe.Ecarter("RPPM_", (Minitel, "PAS_SUR_MINITEL")), ReglesPersonnes.SousAdresse("RPPM_ID_SSADR_X", "RPPM_ID_ADRBS")],
        },
        ("IdDirigeant", null), ("IdIdentite", Representant), ("IdAdresse", "ADRESSE_BASE"), ("Fonction", null));

    // ------------------------------------------------------------------------------------------------ La situation matrimoniale et le conjoint

    private const string Situation = "SITUATION_MATRIMO", CleSituation = "MTRMN_ID_MTRMN",
        SonDirigeantPp = "LEFT JOIN (SELECT DRGPP_ID_MTRMN AS IdSituation FROM dbo.DIRIGEANT_PP WHERE DRGPP_ID_MTRMN IS NOT NULL GROUP BY DRGPP_ID_MTRMN) AS dirig ON dirig.IdSituation = MTRMN_ID_MTRMN",
        SansNom = "ISNULL(MTRMN_NOM_CONJOINT, '') = '' AND ISNULL(MTRMN_NOM_USAGE_CONJOINT, '') = '' AND ISNULL(MTRMN_PRENOMS_CONJOINT, '') = ''";

    private static readonly LignesEcartees SituationDePersonne = new("MTRMN_ID_INSPP IS NULL AND dirig.IdSituation IS NULL", "situation d'aucun commercant ni dirigeant : rien n'y mene plus");
    private static readonly LignesEcartees ConjointSansNom = new(SansNom, "aucun conjoint nomme");

    private static TableImport PersonnesConjointes => ReglesPersonnes.Regle("rcs.Personne", Situation, new OrigineV2(Situation, CleSituation,
        [new("", "Nature", Conversion.Constante("Physique")), new("", "EstEntreprise", SansFiche)]) { EstComplement = true, Jointure = SonDirigeantPp, Ecartees = [SituationDePersonne, ConjointSansNom] });

    private static TableImport IdentitesConjointes => ReglesPersonnes.Regle("rcs.Identite", Situation, new OrigineV2(Situation, CleSituation,
        [
            new(CleSituation, "IdPersonne"), new("", "EstCourante", new Conversion("son seul nom", "CAST(1 AS bit)")), new("MTRMN_CIVILITE", "Civilite", Conversion.VideEnNull),
            new("MTRMN_NOM_CONJOINT", "Patronyme"), new("MTRMN_PRENOMS_CONJOINT", "Prenoms"), new("MTRMN_NOM_USAGE_CONJOINT", "NomUsage"), new("MTRMN_DATE_NAISSANCE", "DateNaissance"),
            new("MTRMN_DATE_NAISSANCE_NC", "NaissanceNonControlee"), new("MTRMN_LIEU_NAISSANCE_CONJ", "LieuNaissance"), new("MTRMN_DEPART_NAISS_CONJ", "DepartementNaissance"),
            new("MTRMN_ARROND_NAISS_CONJ", "ArrondissementNaissance"), new("MTRMN_PAYS_2", "PaysNaissance", Conversion.VideEnNull), new("MTRMN_NATIONALITE", "Nationalite", Conversion.VideEnNull),
            new("MTRMN_TYPE_PIECE_IDENT", "TypePieceIdentite", Conversion.VideEnNull), new("MTRMN_DATE_PIECE_IDENT", "DatePieceIdentite"), new("MTRMN_NUM_PIECE_IDENT", "NumeroPieceIdentite"),
        ]) { EstComplement = true, Jointure = SonDirigeantPp, Ecartees = [SituationDePersonne, ConjointSansNom] },
        ("IdPersonne", Situation), ("Civilite", null), ("PaysNaissance", null), ("Nationalite", null), ("TypePieceIdentite", null));

    private static TableImport Situations => ReglesPersonnes.Regle("rcs.SituationMatrimoniale", null, new OrigineV2(Situation, CleSituation,
        [
            new(CleSituation, "Id"), new("MTRMN_ID_INSPP", "IdDossier"), new("", "IdIdentiteConjoint", new Conversion("le conjoint, s'il est nomme", $"CASE WHEN NOT ({SansNom}) THEN {CleSituation} END")),
            new("MTRMN_ID_ADRBS", "IdAdresse"), new("MTRMN_ADRESSE_OCCULTEE", "EstAdresseOccultee"), new("MTRMN_DATE_SITUATION", "DateSituation"), new("MTRMN_LIEU_SITUATION", "LieuSituation"),
            new("MTRMN_DEPARTEMENT_SITMAT", "DepartementSituation"), new("MTRMN_PAYS", "PaysSituation", Conversion.VideEnNull), new("MTRMN_AUTORITE", "Autorite"),
            new("MTRMN_TEXTE_SITMAT", "TexteSituation"), new("MTRMN_CODE_REGIME_MAT", "RegimeMatrimonial", Conversion.VideEnNull), new("MTRMN_DATE", "DateRegime"),
            new("MTRMN_TEXTE_REGIME", "TexteRegime"), new("MTRMN_PAYS_3", "PaysRegime", Conversion.VideEnNull), new("MTRMN_RESTRICTIVES", "AvecClausesRestrictives"),
            new("MTRMN_TEXTE_RESTRICTIVES", "TexteClausesRestrictives"), new("MTRMN_MESURES_JUDICIAIRES", "AvecMesuresJudiciaires"), new("MTRMN_TEXTE_MESURES", "TexteMesuresJudiciaires"),
        ])
        {
            Jointure = SonDirigeantPp, Ecartees = [SituationDePersonne],
            ColonnesEcartees =
            [
                .. EcartsDeListe.Ecarter("MTRMN_", (Saisie, "ETAT_INFO"), ("arrondissement de la situation : 4 lignes, qu'aucun ecran de la V3 ne lit", "ARROND_SITMAT")),
                ReglesPersonnes.SousAdresse("MTRMN_ID_SSADR_X", "MTRMN_ID_ADRBS"),
            ],
        },
        ("IdDossier", "INSCRIT_PP"), ("IdIdentiteConjoint", Situation), ("IdAdresse", "ADRESSE_BASE"), ("PaysSituation", null), ("RegimeMatrimonial", null), ("PaysRegime", null));
}

/// <summary>
/// CE QUE LE CODE LIT DES DIRIGEANTS, sous les noms de RIG v2 : la fiche « Informations du dossier », et un SQL de RIG v2 range en donnee (<see cref="Inscrits"/> dit pourquoi). Un
/// dirigeant n'a plus qu'un numero : la ligne DIRIGEANT_PP ou DIRIGEANT_PM prend celui du dirigeant, et un representant le vise.
/// </summary>
public static class Dirigeants
{
    private static readonly (string, string)[] EtatCivil =
    [
        ("CIVILITE", "Civilite"), ("PATRONYME", "Patronyme"), ("PRENOMS_ETAT_CIVIL", "Prenoms"), ("NOM_USAGE", "NomUsage"), ("DATE_NAISSANCE", "DateNaissance"), ("LIEU_NAISSANCE", "LieuNaissance"),
        ("DEPARTEMENT_NAISS", "DepartementNaissance"), ("ARROND_NAISSANCE", "ArrondissementNaissance"), ("PAYS", "PaysNaissance"), ("NATIONALITE", "Nationalite"),
        ("TYPE_PIECE_IDENT", "TypePieceIdentite"), ("DATE_PIECE_IDENT", "DatePieceIdentite"), ("NUM_PIECE_IDENT", "NumeroPieceIdentite"), ("ENGAGE_STE", "EngagementSociete"),
        ("CODE_GREFFE", "CodeGreffe"), ("NUM_SIREN", "Siren"),
    ];

    private static (string, string)[] Sous(string prefixe, IEnumerable<(string V2, string V3)> colonnes) => [.. colonnes.Select(c => (prefixe + c.V2, c.V3))];

    private static Registre.Table Liste(string v2, string v3, string prefixe, CodesHorsListe horsListe, params (string Raison, string Colonnes)[] ecartees)
        => new(v2, v3, prefixe + "VALEUR", Sous(prefixe, [("VALEUR", "Code"), ("LIBELLE_ECRAN", "Libelle"), ("ABREGE_EDIT", "LibelleAbrege"), ("SIMPLIFIE_EDIT", "LibelleEdition"),
            ("DEVELOPPE_EDIT", "LibelleDeveloppe"), ("UTILISABLE_SAISIE", "EstActif")]))
        {
            EstListe = true, HorsListe = horsListe,
            Ecartees = EcartsDeListe.Ecarter(prefixe, [(EcartsDeListe.AncienCode, "ISO SYNONYME AMITEL AGORA GAGI PARIS"), (EcartsDeListe.FormeEdition, "EXHAUSTIF_EDIT GENRE NOMBRE"),
                (EcartsDeListe.Suivi, "DATE_CREATION AUTEUR_CREATION DATE_MODIF AUTEUR_MODIF DATE_DESACTIVATIO ETAT"),
                (EcartsDeListe.AideSaisie, "REC_FREQEXPERT REC_AUTH REC_STOP REC_NIV EMI_FREQEXPERT EMI_AUTH EMI_STOP AIDE_LIGNE CONSIGNES TEXTES_LEGAUX"), .. ecartees]),
        };

    public static readonly Registre.Table
        Fonction = AvecColonnes(Liste("FONCTION_DIRIGEANT", "FonctionDirigeant", "R_FONCTIONDI_",
                new([new("DIRIGEANT", "DRGNT_FONCTION_DIRIGEANT"), new("DIRIGEANT", "DRGNT_ANC_FONCTION_DIRIGEANT"), new("REPRESENTANT_PM", "RPPM_FONCTION_DIRIGEANT")]),
                (EcartsDeListe.Partenaire, "CODE_NFEAI VALEUR_NFEAI_EMIS VALEUR_NFEAI_RECEP CODE_INPI VALEUR_INPI INFOGREFFE_RECEP"),
                ("ce que la fonction rend obligatoire ou fausse a la saisie dans RIG v2 : aucun ecran de la V3 ne le lit, le dirigeant porte sa propre reponse",
                 "ORIENTATION ORGANE_COLLEGIAL TYPE_COLLEGIAL TOUJOURS_PERS_PHY ASSOCIE_ISR DIRECTION_ADMINI SURVEILLANCE CONTROLE_EXTERNE COMPA_FJ SAISIE_NAIS SAISIE_IMR TNS_OUI REGIME_MAT ENGAGE_STE_AFF VERIF_PIECE_IDENT")),
            ("R_FONCTIONDI_ORDRE_TRI", "Ordre"), ("R_FONCTIONDI_INFOGREFFE", "CodeInfogreffe"), ("R_FONCTIONDI_REP_LEGAL", "EstRepresentantLegal"), ("R_FONCTIONDI_SAISIE_CASIER", "AvecCasier"),
            ("R_FONCTIONDI_COPIE_AU_JUDICIAIRE", "EstRecopieAuJudiciaire")),
        Organe = Liste("TYPE_COLLEGIAL", "OrganeCollegial", "R_TYPECOLLEG_", new([new("DIRIGEANT", "DRGNT_TYPE_COLLEGIAL")]),
            ("duree du mandat, qu'aucun ecran de la V3 ne lit", "LIMITE_ANS LIMITE_MOIS")),
        Regime = Liste("CODE_REGIME_MAT", "RegimeMatrimonial", "R_CODEREGIME_", new([new("SITUATION_MATRIMO", "MTRMN_CODE_REGIME_MAT")]),
            (EcartsDeListe.Partenaire, "CODE_NFEAI CODE_INPI VALEUR_INPI VALEUR_NFEAI_RECEP VALEUR_NFEAI_EMIS"), ("conjoint obligatoire a la saisie dans RIG v2", "CONJOINT_OBLIG ORIENTATION")),
        LeDirigeant = new("DIRIGEANT", "DirigeantNomme", "DRGNT_ID_DRGNT", Sous("DRGNT_",
        [
            ("ID_DRGNT", "Id"), ("ID_DSRCS", "IdDossier"), ("NUM_ORDRE", "Ordre"), ("ID_ADRBS", "IdAdresse"), ("ADRESSE_OCCULTEE", "EstAdresseOccultee"), ("ID_ACTRC", "IdAction"),
            ("FONCTION_DIRIGEANT", "Fonction"), ("ANC_FONCTION_DIRIGEANT", "AncienneFonction"), ("ORGANE_COLLEGIAL", "EstOrganeCollegial"), ("TYPE_COLLEGIAL", "OrganeCollegial"),
            ("PERSONNE_PHYSIQUE", "EstPhysique"), ("NUM_SIREN", "Siren"), ("NUM_GESTION", "NumeroGestion"), ("CODE_GREFFE", "CodeGreffe"), ("ASSOCIE_ISR", "EstAssocie"),
            ("DIRECTION_ADMINI", "EstDirection"), ("SURVEILLANCE", "EstSurveillance"), ("CONTROLE_EXTERNE", "EstControleExterne"), ("DATE_ENTREE", "DateEntree"), ("SUPPRIM_DATE_FIN", "DateFin"),
            ("DATE_EXPIRATION", "DateExpiration"), ("SUPPRIME", "EstSupprime"), ("MODIF_DIRIGEANT_CFE", "ModificationCfe"), ("DATE_EFFET_MODIF", "DateEffetModification"),
            ("NUM_INFOGREFFE", "NumeroInfogreffe"),
        ]))
        {
            // Le SIREN et l'immatriculation d'une societe dirigeante sont sur sa ligne DIRIGEANT_PM, ou RIG v2 les lit ; sa nature est celle de la personne.
            Rendues = new()
            {
                ["DRGNT_PERSONNE_PHYSIQUE"] = "f.EstPhysique", ["DRGNT_NUM_SIREN"] = "CASE WHEN f.EstPhysique = 1 THEN f.Siren END",
                ["DRGNT_NUM_GESTION"] = "CASE WHEN f.EstPhysique = 1 THEN f.NumeroGestion END", ["DRGNT_CODE_GREFFE"] = "CASE WHEN f.EstPhysique = 1 THEN f.CodeGreffe END",
                ["DRGNT_MONTANT_PATICIPATION"] = "CAST(NULL AS decimal(19, 2))",   // un champ de la fiche que RIG v2 n'a jamais rempli : 367 522 lignes vides
            },
        },
        LePhysique = new("DIRIGEANT_PP", "DirigeantNomme", "DRGPP_ID_DRGPP", Sous("DRGPP_",
        [
            ("ID_DRGPP", "Id"), ("ID_DRGNT", "Id"), ("ID_MTRMN", "IdSituationMatrimoniale"), .. EtatCivil, ("PRENOM_USAGE", "Prenom"), ("PSEUDONYME", "Pseudonyme"),
            ("PRENOM_PSEUDO", "PrenomPseudonyme"), ("SURNOM", "Surnom"), ("DATE_NAISSANCE_NC", "NaissanceNonControlee"), ("NUM_GESTION", "NumeroGestion"), ("NOM_CONJOINT", "NomConjoint"),
            ("TYPE_CONJOINT", "TypeConjoint"), ("CODE_SITUATION", "CodeSituation"), ("TUTELLE", "EstSousTutelle"), ("CURATELLE", "EstSousCuratelle"), ("CHAMBRE_METIER", "ChambreMetiers"),
            ("TEXTE_RPPP", "TexteRepresentation"), ("ID_LIGNE_V2", "IdPhysiqueV2"),   // ce que v2.TNS vise encore
        ])) { Filtre = "f.EstPhysique = 1" },
        LaMorale = new("DIRIGEANT_PM", "DirigeantNomme", "DRGPM_ID_DRGPM", Sous("DRGPM_",
        [
            ("ID_DRGPM", "Id"), ("ID_DRGNT", "Id"), ("DENOMINATION_USAGE", "Denomination"), ("DENOMINATION_STATUT", "DenominationStatuts"), ("SIGLE", "Sigle"),
            ("FORME_JURIDIQUE_UTI", "FormeJuridique"), ("NOM_COMMERCIAL", "NomCommercial"), ("NATIONALITE", "Nationalite"), ("NATIONALITE_2", "SecondeNationalite"), ("NUM_SIREN", "Siren"),
            ("NUM_GESTION", "NumeroGestion"), ("CODE_GREFFE", "CodeGreffe"), ("ENGAGE_STE", "EngagementSociete"), ("ASSOCIE_UNIQUE", "EstAssocieUnique"), ("TEXTE_RPPM", "TexteRepresentation"),
        ])) { Filtre = "f.EstPhysique = 0" },
        LeRepresentant = new("REPRESENTANT_PM", "RepresentantNomme", "RPPM_ID_RPPM", Sous("RPPM_",
        [
            ("ID_RPPM", "Id"), ("ID_DRGPM", "IdDirigeant"), ("NUM_ORDRE", "Ordre"), ("ID_ADRBS", "IdAdresse"), .. EtatCivil, ("DENOMINATION", "Denomination"), ("FORME_JURIDIQUE_UTI", "FormeJuridique"),
            ("ADRESSE_OCCULTEE", "EstAdresseOccultee"), ("SUPPRIME", "EstSupprime"), ("FONCTION_DIRIGEANT", "Fonction"), ("MODIF_DIRIGEANT_CFE", "ModificationCfe"), ("TITRE_SEJOUR", "TitreSejour"),
            ("TITRE_EXPIRATION", "DateExpirationTitre"),
        ])),
        LaSituation = new("SITUATION_MATRIMO", "SituationNommee", "MTRMN_ID_MTRMN", Sous("MTRMN_",
        [
            ("ID_MTRMN", "Id"), ("ID_INSPP", "IdDossier"), ("ID_ADRBS", "IdAdresse"), ("ADRESSE_OCCULTEE", "EstAdresseOccultee"), ("CIVILITE", "Civilite"), ("NOM_CONJOINT", "Patronyme"),
            ("PRENOMS_CONJOINT", "Prenoms"), ("NOM_USAGE_CONJOINT", "NomUsage"), ("DATE_NAISSANCE", "DateNaissance"), ("DATE_NAISSANCE_NC", "NaissanceNonControlee"),
            ("LIEU_NAISSANCE_CONJ", "LieuNaissance"), ("DEPART_NAISS_CONJ", "DepartementNaissance"), ("ARROND_NAISS_CONJ", "ArrondissementNaissance"), ("PAYS_2", "PaysNaissance"),
            ("NATIONALITE", "Nationalite"), ("TYPE_PIECE_IDENT", "TypePieceIdentite"), ("DATE_PIECE_IDENT", "DatePieceIdentite"), ("NUM_PIECE_IDENT", "NumeroPieceIdentite"),
            ("DATE_SITUATION", "DateSituation"), ("LIEU_SITUATION", "LieuSituation"), ("DEPARTEMENT_SITMAT", "DepartementSituation"), ("PAYS", "PaysSituation"), ("AUTORITE", "Autorite"),
            ("TEXTE_SITMAT", "TexteSituation"), ("CODE_REGIME_MAT", "RegimeMatrimonial"), ("DATE", "DateRegime"), ("TEXTE_REGIME", "TexteRegime"), ("PAYS_3", "PaysRegime"),
            ("RESTRICTIVES", "AvecClausesRestrictives"), ("TEXTE_RESTRICTIVES", "TexteClausesRestrictives"), ("MESURES_JUDICIAIRES", "AvecMesuresJudiciaires"), ("TEXTE_MESURES", "TexteMesuresJudiciaires"),
        ]));

    private static Registre.Table AvecColonnes(Registre.Table liste, params (string V2, string V3)[] colonnes) => liste with { Colonnes = [.. liste.Colonnes, .. colonnes] };

    public static readonly Registre.Table[] Tables = [Fonction, Organe, Regime, LeDirigeant, LePhysique, LaMorale, LeRepresentant, LaSituation];
}
