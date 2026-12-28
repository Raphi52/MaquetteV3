namespace RigV3.Serveur.Import;

/// <summary>
/// LES BENEFICIAIRES EFFECTIFS ET LEURS DIVERGENCES (lot 26 du plan-ed72ac5b, 23/12/2026) : qui controle une societe, ce qu'il detient, les etats passes de sa declaration, et ce
/// qu'on en a conteste. Base/migrations/RCS-009_beneficiaires.sql ; modele-cible.md § 4.1 ; explique : docs/reconstruction/modele-v3/personnes.md.
///
/// QUI EST QUI. RIG v2 dit de 39 291 beneficiaires sur 74 535 quel dirigeant ils sont (BENEF_ID_DRGNT) : c'est la meme personne, sous le nom que chaque declaration lui donne (25
/// different). Les autres ont leur personne a eux : un homonyme n'est pas une preuve. Un etat passe est la personne de sa ligne.
///
/// Mesure sur RIG_DEV entier le 23/12/2026 (lecture seule) : une ligne de modalites par beneficiaire, sans exception ; 13 589 etats passes et 13 604 modalites passees, que rien ne
/// relie : RIG v2 les a ecrits par paires, le n-ieme etat d'un beneficiaire avec sa n-ieme modalite (l'ecart entre leurs numeros ne fait que croitre, de 0 a 17, sans jamais
/// revenir). 17 beneficiaires n'en ont pas autant de chaque : leurs 21 modalites sont ecartees, on ne sait pas a quel etat elles vont.
/// </summary>
public sealed class ReglesBeneficiaires : IReglesImport
{
    private const string Beneficiaire = "BENEFICIAIRE_EFFECTIF", CleBeneficiaire = "BENEF_ID_BENEF", Etat = "BENEFICIAIRE_EFFECTIF_HISTO", CleEtat = "BENEFHI_ID_BENEFHI";

    public string Domaine => "rcs";

    public IEnumerable<TableImport> Tables =>
    [
        Beneficiaires.Type.Regle(), Beneficiaires.Motif.Regle(),
        PersonnesBeneficiaires, IdentitesBeneficiaires, LesBeneficiaires, IdentitesPassees, EtatsPasses,
        Beneficiaires.Divergence.Regle(), Beneficiaires.Detail.Regle(), Beneficiaires.Rapport.Regle(), Beneficiaires.Declaration.Regle(),
    ];

    // ------------------------------------------------------------------------------------------------ Ce qu'il detient

    /// <summary>Les colonnes communes a BEN_EFFEC_MODAL_CTRL et a son historique, et leur nom neuf : des parts, puis des oui/non.</summary>
    internal static readonly (string V2, string V3)[] Parts =
    [
        ("CAPITAL_PCT_TOTAL", "PartCapital"), ("DROITVOTE_PCT_TOTAL", "PartVotes"), ("CAP_DIRECT_plein", "CapitalDirectPlein"), ("CAP_DIRECT_nue", "CapitalDirectNu"),
        ("CAP_INDIVI_total", "CapitalIndivision"), ("CAP_INDIVI_plein", "CapitalIndivisionPlein"), ("CAP_INDIVI_nue", "CapitalIndivisionNu"), ("CAP_PM_total", "CapitalSociete"),
        ("CAP_PM_plein", "CapitalSocietePlein"), ("CAP_PM_nue", "CapitalSocieteNu"), ("DV_DIRECT_plein", "VotesDirectPlein"), ("DV_DIRECT_nue", "VotesDirectNu"),
        ("DV_DIRECT_usu", "VotesDirectUsufruit"), ("DV_INDIVI_total", "VotesIndivision"), ("DV_INDIVI_plein", "VotesIndivisionPlein"), ("DV_INDIVI_nue", "VotesIndivisionNu"),
        ("DV_INDIVI_usu", "VotesIndivisionUsufruit"), ("DV_PM_total", "VotesSociete"), ("DV_PM_plein", "VotesSocietePlein"), ("DV_PM_nue", "VotesSocieteNu"), ("DV_PM_usu", "VotesSocieteUsufruit"),
        ("CAP_DIRECT_total", "CapitalDirect"), ("DV_DIRECT_total", "VotesDirect"), ("DV_INDIRECT_total", "VotesIndirect"), ("PLC_PCT_TOTAL", "PartPlacement"),
        ("PLC_PCT_DIRECT", "PartPlacementDirecte"), ("PLC_PCT_INDIRECT", "PartPlacementIndirecte"),
    ],
    Pouvoirs =
    [
        ("TITULAIRE", "EstTitulaire"), ("VOCATION", "AVocation"), ("POUVOIRNR", "PeutNommer"), ("POUVOIRAUTRE", "ParAutreMoyen"), ("REPLEGAL", "EstRepresentantLegal"),
        ("DETER_DECI_AG_SD", "DecideEnAssemblee"),
    ];

    private static ColonneReprise De(string v3, string expression, string motif) => new("", v3, new Conversion(motif, expression));

    private static IEnumerable<ColonneReprise> Modalites(string prefixe)
        => Parts.Select(p => De(p.V3, $"CAST({prefixe}{p.V2} AS decimal(9, 4))", "sa ligne de modalites, en decimal"))
            .Concat(Pouvoirs.Select(p => De(p.V3, prefixe + p.V2, "sa ligne de modalites")));

    // ------------------------------------------------------------------------------------------------ Le beneficiaire

    private const string SesModalites = "LEFT JOIN dbo.BEN_EFFEC_MODAL_CTRL AS mo ON mo.BENMC_ID_BENEF = BENEF_ID_BENEF";

    /// <summary>Le dirigeant qu'il est, quand c'est une personne physique : une societe n'est jamais beneficiaire effectif.</summary>
    private static readonly Reunion MemeDirigeant = new("SELECT bx.BENEF_ID_BENEF AS IdReunie, bx.BENEF_ID_DRGNT AS IdGardee FROM dbo.BENEFICIAIRE_EFFECTIF AS bx JOIN dbo.DIRIGEANT AS dx " +
        "ON dx.DRGNT_ID_DRGNT = bx.BENEF_ID_DRGNT WHERE NOT EXISTS (SELECT 1 FROM dbo.DIRIGEANT_PM AS px WHERE px.DRGPM_ID_DRGNT = dx.DRGNT_ID_DRGNT)",
        "RIG v2 dit quel dirigeant il est (BENEF_ID_DRGNT)") { TableV2Gardee = "DIRIGEANT" };

    private static TableImport PersonnesBeneficiaires => ReglesPersonnes.Regle("rcs.Personne", Beneficiaire, new OrigineV2(Beneficiaire, CleBeneficiaire,
        [new("", "Nature", Conversion.Constante("Physique")), new("", "EstEntreprise", new("connu par sa seule declaration : hors de la recherche des entreprises", "CAST(0 AS bit)"))])
        { EstComplement = true, Reunions = [MemeDirigeant] });

    private static TableImport IdentitesBeneficiaires => ReglesPersonnes.Regle("rcs.Identite", Beneficiaire, new OrigineV2(Beneficiaire, CleBeneficiaire,
        [
            new(CleBeneficiaire, "IdPersonne"),
            De("EstCourante", "CAST(CASE WHEN reu.IdReunie IS NULL THEN 1 ELSE 0 END AS bit)", "le nom courant de sa personne, sauf si le dirigeant l'a deja donne"),
            new("BENEF_CIVILITE", "Civilite", Conversion.VideEnNull), new("BENEF_PATRONYME", "Patronyme"), new("BENEF_PRENOM_ETAT_CIVIL", "Prenoms"), new("BENEF_NOM_USAGE", "NomUsage"),
            new("BENEF_DATE_NAISSANCE", "DateNaissance"), new("BENEF_DATE_NAISSANCE_NC", "NaissanceNonControlee"), new("BENEF_LIEU_NAISSANCE", "LieuNaissance"), new("BENEF_DEPARTEMENT_NAISS", "DepartementNaissance"),
            new("BENEF_PAYS", "PaysNaissance", Conversion.VideEnNull), new("BENEF_NATIONALITE", "Nationalite", Conversion.VideEnNull),
        ]) { EstComplement = true, Jointure = $"LEFT JOIN ({MemeDirigeant.SourceV2}) AS reu ON reu.IdReunie = BENEF_ID_BENEF" },
        ("IdPersonne", Beneficiaire), ("Civilite", null), ("PaysNaissance", null), ("Nationalite", null));

    private static TableImport LesBeneficiaires => ReglesPersonnes.Regle("rcs.BeneficiaireEffectif", null, new OrigineV2(Beneficiaire, CleBeneficiaire,
        [
            new(CleBeneficiaire, "Id"), new("BENEF_ID_DSRCS", "IdDossier"), De("IdIdentite", CleBeneficiaire, "son nom : l'identite de meme numero V2"), new("BENEF_ID_ADRBS", "IdAdresse"),
            new("BENEF_ID_DRGNT", "IdDirigeant"), new("BENEF_DATE_EFFET", "DateEffet", Conversion.JourSeul), new("BENEF_DEPART_DATE", "DateDepart"),
            new("BENEF_SUPPRIME", "EstSupprime"), new("BENEF_TYPE_MODIF_BE", "TypeModification", Conversion.VideEnNull), new("BENEF_CREATE_DATE", "CreeLe", Seconde),
            new("BENEF_DATE_MODIFICATION", "ModifieLe", Seconde), .. Modalites("mo.BENMC_"), De("CodeGreffe", "NULLIF(mo.BENMC_CODE_GREFFE, '')", "sa ligne de modalites"),
            De("EstGestionDeleguee", "mo.BENMC_PLACOLL_DELEG", "sa ligne de modalites"), De("DenominationGestion", "mo.BENMC_DENOMINATION", "sa ligne de modalites"),
            De("SirenGestion", "NULLIF(mo.BENMC_NUM_SIREN, '')", "sa ligne de modalites"), De("IdAdresseGestion", "mo.BENMC_ID_ADRBS", "sa ligne de modalites"),
        ])
        { Jointure = SesModalites, Jointes = [new("BEN_EFFEC_MODAL_CTRL", "BENMC_ID_BENMC", "BENMC_ID_BENEF = BENEF_ID_BENEF")] },
        ("IdDossier", "DOSSIER_RCS"), ("IdIdentite", Beneficiaire), ("IdAdresse", "ADRESSE_BASE"), ("IdDirigeant", null), ("IdAdresseGestion", "ADRESSE_BASE"));

    private static readonly Conversion Seconde = Conversion.EnType("datetime2(0)");

    // ------------------------------------------------------------------------------------------------ Les etats passes

    /// <summary>(IdEtat, IdModalite) : le n-ieme etat passe d'un beneficiaire et sa n-ieme modalite passee, quand il en a autant de chaque.</summary>
    private const string Paires =
        "SELECT etx.IdEtat, mdx.IdModalite FROM (SELECT BENEFHI_ID_BENEFHI AS IdEtat, BENEFHI_ID_BENEF AS IdBenef, ROW_NUMBER() OVER (PARTITION BY BENEFHI_ID_BENEF ORDER BY BENEFHI_ID_BENEFHI) AS Rang, " +
        "COUNT(*) OVER (PARTITION BY BENEFHI_ID_BENEF) AS Nombre FROM dbo.BENEFICIAIRE_EFFECTIF_HISTO) AS etx JOIN (SELECT mhx.BENMCHI_ID_BENMCHI AS IdModalite, mox.BENMC_ID_BENEF AS IdBenef, " +
        "ROW_NUMBER() OVER (PARTITION BY mox.BENMC_ID_BENEF ORDER BY mhx.BENMCHI_ID_BENMCHI) AS Rang, COUNT(*) OVER (PARTITION BY mox.BENMC_ID_BENEF) AS Nombre " +
        "FROM dbo.BEN_EFFEC_MODAL_CTRL_HISTO AS mhx JOIN dbo.BEN_EFFEC_MODAL_CTRL AS mox ON mox.BENMC_ID_BENMC = mhx.BENMCHI_ID_BENMC) AS mdx " +
        "ON mdx.IdBenef = etx.IdBenef AND mdx.Rang = etx.Rang AND mdx.Nombre = etx.Nombre";

    /// <summary>RIG v2 ecrit les dates de l'historique en texte (« 29/11/2022 15:15:32 »), et l'an 1800 pour une date vide.</summary>
    private static Conversion DateEnTexte(string type) => new("date ecrite en texte ; l'an 1800, sa date vide",
        $"CASE WHEN {{0}} LIKE '%/1800%' THEN NULL ELSE CONVERT({type}, NULLIF({{0}}, ''), 103) END") { Vides = "({0} = '' OR {0} LIKE '%/1800%')" };

    private static TableImport IdentitesPassees => ReglesPersonnes.Regle("rcs.Identite", Etat, new OrigineV2(Etat, CleEtat,
        [
            new("BENEFHI_ID_BENEF", "IdPersonne"), De("EstCourante", "CAST(0 AS bit)", "un nom passe"),
            new("BENEFHI_CIVILITE", "Civilite", Conversion.VideEnNull), new("BENEFHI_PATRONYME", "Patronyme"), new("BENEFHI_PRENOM_ETAT_CIVIL", "Prenoms"), new("BENEFHI_NOM_USAGE", "NomUsage"),
            new("BENEFHI_DATE_NAISSANCE", "DateNaissance", DateEnTexte("date")), new("BENEFHI_LIEU_NAISSANCE", "LieuNaissance"), new("BENEFHI_DEPARTEMENT_NAISS", "DepartementNaissance"),
            new("BENEFHI_PAYS", "PaysNaissance", Conversion.VideEnNull), new("BENEFHI_NATIONALITE", "Nationalite", Conversion.VideEnNull),
        ]) { EstComplement = true }, ("IdPersonne", Beneficiaire), ("Civilite", null), ("PaysNaissance", null), ("Nationalite", null));

    private static TableImport EtatsPasses => ReglesPersonnes.Regle("rcs.BeneficiaireEffectifVersion", null, new OrigineV2(Etat, CleEtat,
        [
            new(CleEtat, "Id"), new("BENEFHI_ID_BENEF", "IdBeneficiaireEffectif"), De("IdIdentite", CleEtat, "son nom : l'identite de meme numero V2"), 
            new("BENEFHI_ID_ADRBS", "IdAdresse", new Conversion("l'adresse, si elle existe encore : aucune cle ne la tenait", "adx.ADRBS_ID_ADRBS") { Vides = "adx.ADRBS_ID_ADRBS IS NULL" }),
            new("BENEFHI_ID_DRGNT", "IdDirigeant", new Conversion("le dirigeant, s'il existe encore ; 0 : aucun", "dix.DRGNT_ID_DRGNT") { Vides = "dix.DRGNT_ID_DRGNT IS NULL" }),
            new("BENEFHI_DATE_EFFET", "DateEffet", DateEnTexte("date")), new("BENEFHI_DEPART_DATE", "DateDepart", DateEnTexte("date")),
            new("BENEFHI_TYPE_MODIF_BE", "TypeModification", Conversion.VideEnNull), new("BENEFHI_CREATE_DATE", "CreeLe", DateEnTexte("datetime2(0)")),
            new("BENEFHI_DATE_MODIFICATION", "ModifieLe", DateEnTexte("datetime2(0)")), .. Modalites("mh.BENMCHI_"),
        ])
        {
            Jointure = $"LEFT JOIN ({Paires}) AS pai ON pai.IdEtat = BENEFHI_ID_BENEFHI LEFT JOIN dbo.BEN_EFFEC_MODAL_CTRL_HISTO AS mh ON mh.BENMCHI_ID_BENMCHI = pai.IdModalite " +
                       "LEFT JOIN dbo.DIRIGEANT AS dix ON dix.DRGNT_ID_DRGNT = BENEFHI_ID_DRGNT LEFT JOIN dbo.ADRESSE_BASE AS adx ON adx.ADRBS_ID_ADRBS = BENEFHI_ID_ADRBS",
            Jointes =
            [
                new("BEN_EFFEC_MODAL_CTRL_HISTO", "BENMCHI_ID_BENMCHI", $"EXISTS (SELECT 1 FROM ({Paires}) AS pai WHERE pai.IdEtat = BENEFHI_ID_BENEFHI AND pai.IdModalite = BENMCHI_ID_BENMCHI)")
                {
                    Seules = new($"BENMCHI_ID_BENMCHI NOT IN (SELECT pai.IdModalite FROM ({Paires}) AS pai)", "un beneficiaire qui n'a pas autant d'etats que de modalites : on ne sait pas lequel elle decrit"),
                    Ecartees = EcartsDeListe.Ecarter("BENMCHI_", ("la modalite courante de ce beneficiaire : l'etat passe vise le beneficiaire", "ID_BENMC"), ("0 partout", "ID_ADRBS")),
                },
            ],
            ColonnesEcartees = EcartsDeListe.Ecarter("BENEFHI_", ("faux partout : seul un etat vivant est modifie", "SUPPRIME")),
        },
        ("IdBeneficiaireEffectif", null), ("IdIdentite", Etat), ("IdAdresse", "ADRESSE_BASE"), ("IdDirigeant", null));
}

/// <summary>CE QUE LE CODE LIT DES BENEFICIAIRES ET DE LEURS DIVERGENCES, sous les noms de RIG v2 (<see cref="Inscrits"/> dit pourquoi) : un beneficiaire et ses modalites ne sont plus
/// qu'une ligne, rcs.BeneficiaireNomme ; la ligne des modalites prend le numero du beneficiaire.</summary>
public static class Beneficiaires
{
    public static readonly Registre.Table
        Type = new("DIVERGENCE_REFERENCE", "TypeDivergence", "DIVREF_CODE_REFERENCE",
        [
            ("DIVREF_CODE_REFERENCE", "Code"), ("DIVREF_LIBELLE", "Libelle"), ("DIVREF_SYNONYME", "LibelleAbrege"), ("DIVREF_NUM_ORDRE", "Ordre"), ("DIVREF_ACTIF", "EstActif"),
            ("DIVREF_ID_INFOGREFFE", "CodeInfogreffe"),
        ])
        {
            EstListe = true,
            NumeroDeListe = "DIVREF_ID_DIVREF",
            Ecartees = EcartsDeListe.Ecarter("DIVREF_", ("le numero de la ligne : le code la designe", "ID_DIVREF"), (EcartsDeListe.Suivi, "DATE_CREATION DATE_MODIFICATION"),
                ("une remarque, sur une seule ligne, qu'aucun ecran ne lit", "COMMENTAIRE")),
        },
        Motif = new("DIVERGENCE_TYPE_MOTIF", "MotifDivergence", "DIVTM_VALEUR",
        [
            ("DIVTM_VALEUR", "Code"), ("DIVTM_LIBELLE_ECRAN", "Libelle"), ("DIVTM_DEVELOPPE_EDIT", "LibelleDeveloppe"), ("DIVTM_UTILISABLE_SAISIE", "EstActif"), ("DIVTM_CODE_INFOGREFFE", "CodeInfogreffe"),
            ("DIVTM_TYPE_MOTIF", "EstAccepte"),
        ])
        {
            EstListe = true, 
            HorsListe = new([new("DIVERGENCE", "DIVER_CODE_MOTIF")])
            {
                Connus =
                [
                    new("DPABSBE", "Divergence déjà portée (Absence BE)", "ecrit par « Terminer le signalement » (EcrivainDivergencesBen.cs)"),
                    new("DPDOUBLON", "Divergence déjà portée (Doublon)", "ecrit par « Terminer le signalement » (EcrivainDivergencesBen.cs)"),
                ],
            },
            Conversions = new() { ["DIVTM_TYPE_MOTIF"] = new("« Accepte » ou « Refuse »", "CAST(CASE {0} WHEN 'Accepte' THEN 1 WHEN 'Refuse' THEN 0 END AS bit)") },
        },
        LeBeneficiaire = new("BENEFICIAIRE_EFFECTIF", "BeneficiaireNomme", "BENEF_ID_BENEF",
        [
            ("BENEF_ID_BENEF", "Id"), ("BENEF_ID_DSRCS", "IdDossier"), ("BENEF_ID_DRGNT", "IdDirigeant"), ("BENEF_ID_ADRBS", "IdAdresse"), ("BENEF_CIVILITE", "Civilite"), ("BENEF_PATRONYME", "Patronyme"),
            ("BENEF_PRENOM_ETAT_CIVIL", "Prenoms"), ("BENEF_NOM_USAGE", "NomUsage"), ("BENEF_DATE_NAISSANCE", "DateNaissance"), ("BENEF_LIEU_NAISSANCE", "LieuNaissance"),
            ("BENEF_DEPARTEMENT_NAISS", "DepartementNaissance"), ("BENEF_PAYS", "PaysNaissance"), ("BENEF_NATIONALITE", "Nationalite"), ("BENEF_DATE_EFFET", "DateEffet"),
            ("BENEF_DEPART_DATE", "DateDepart"), ("BENEF_SUPPRIME", "EstSupprime"), ("BENEF_TYPE_MODIF_BE", "TypeModification"), ("BENEF_CREATE_DATE", "CreeLe"), ("BENEF_DATE_MODIFICATION", "ModifieLe"),
            ("BENEF_DATE_NAISSANCE_NC", "NaissanceNonControlee"),
        ]),
        SesModalites = new("BEN_EFFEC_MODAL_CTRL", "BeneficiaireNomme", "BENMC_ID_BENMC",
        [
            ("BENMC_ID_BENMC", "Id"), ("BENMC_ID_BENEF", "Id"), ("BENMC_CODE_GREFFE", "CodeGreffe"), ("BENMC_PLACOLL_DELEG", "EstGestionDeleguee"), ("BENMC_DENOMINATION", "DenominationGestion"),
            ("BENMC_NUM_SIREN", "SirenGestion"), ("BENMC_ID_ADRBS", "IdAdresseGestion"),
            .. ReglesBeneficiaires.Parts.Concat(ReglesBeneficiaires.Pouvoirs).Select(p => ("BENMC_" + p.V2, p.V3)),
        ]),
        Divergence = new("DIVERGENCE", "Divergence", "DIVER_ID_DIVER",
        [
            ("DIVER_ID_DIVER", "Id"), ("DIVER_ID_DSRCS", "IdDossier"), ("DIVER_ID_ACTRC", "IdAction"), ("DIVER_ID_DMND", "IdDemande"), ("DIVER_DEMANDEUR", "Demandeur"),
            ("DIVER_DEMANDEUR_SIREN", "SirenDemandeur"), ("DIVER_DEMANDEUR_EMAIL", "CourrielDemandeur"), ("DIVER_DEMANDEUR_DESCRIPTION", "Description"), ("DIVER_STATUS", "Statut"),
            ("DIVER_ERREUR_MATERIEL", "EstErreurMaterielle"), ("DIVER_SANS_COURRIER_REGUL", "EstSansCourrier"), ("DIVER_ORIGINE", "Origine"), ("DIVER_EMETTEUR", "Emetteur"),
            ("DIVER_CODE_MOTIF", "MotifDivergence"), ("DIVER_COMMENTAIRES_MOTIF", "CommentaireMotif"), ("DIVER_ETAT_TRAITEMENT", "EtatTraitement"), ("DIVER_DATE_TRAITEMENT", "DateTraitement"),
            ("DIVER_ETAT_AVANCEMENT", "EtatAvancement"), ("DIVER_DATE_CREATION", "CreeLe"), ("DIVER_DATE_MODIFICATION", "ModifieLe"),
        ])
        {
            Liens = ["IdDossier", "IdAction", "MotifDivergence", "IdDemande"], Visees = new() { ["IdDossier"] = "DOSSIER_RCS" },
            Conversions = new()
            {
                ["DIVER_CODE_MOTIF"] = Conversion.VideEnNull, ["DIVER_DATE_TRAITEMENT"] = Conversion.EnType("datetime2(0)"), ["DIVER_DATE_CREATION"] = Conversion.EnType("datetime2(0)"),
                ["DIVER_DATE_MODIFICATION"] = Conversion.EnType("datetime2(0)"),
            },
        },
        Detail = new("DIVERGENCE_DETAIL", "DivergenceDetail", "DIVDET_ID_DIVDET",
        [
            ("DIVDET_ID_DIVDET", "Id"), ("DIVDET_ID_DIVER", "IdDivergence"), ("DIVDET_ID_BENEF", "IdBeneficiaireEffectif"), ("DIVDET_ID_DIVREF", "TypeDivergence"), ("DIVDET_IDENTIFICATION_BENEF", "NomSignale"),
        ])
        {
            Liens = ["IdDivergence", "IdBeneficiaireEffectif", "TypeDivergence"],
            Conversions = new() { ["DIVDET_ID_DIVREF"] = Conversion.CodeDe("DIVERGENCE_REFERENCE", "DIVREF_ID_DIVREF", "DIVREF_CODE_REFERENCE") },
        },
        Rapport = new("DIVERGENCE_LIGNE_RAPPORT", "DivergenceRapport", "DIVLRA_ID_DIVLRA",
        [
            ("DIVLRA_ID_DIVLRA", "Id"), ("DIVLRA_ID_DIVDET", "IdDivergenceDetail"), ("DIVLRA_TYPE", "TypeRapport"), ("DIVLRA_CODE", "CodeRapport"), ("DIVLRA_DESCRIPTION", "Description"),
        ]) { Liens = ["IdDivergenceDetail"], Ecartees = EcartsDeListe.Ecarter("DIVLRA_", ("son point conteste le dit", "ID_DIVER")) },
        Declaration = new("RBE_DATA", "DeclarationRbe", "ID",
        [
            ("ID", "Id"), ("idDsrcs", "IdDossier"), ("idDmnd", "IdDemande"), ("numDemande", "NumeroDemande"), ("TypeDeclaration", "TypeDeclaration"), ("CodeRetour", "CodeRetour"), ("DateActe", "DateActe"),
            ("DateDepot", "DateDepot"), ("Siren", "Siren"), ("DenominationSociale", "Denomination"), ("CodeGreffe", "CodeGreffe"), ("CodeFormeJuridique", "CodeFormeJuridique"),
            ("LibelleFormeJuridique", "FormeJuridique"), ("AdresseSiegeSocial", "AdresseSiege"), ("CodePostalSiegeSocial", "CodePostalSiege"), ("CommuneSiegeSocial", "CommuneSiege"),
            ("PaysSiegeSocial", "PaysSiege"), ("CodeCommuneInsee", "CommuneInseeSiege"), ("NombreDeBeneficiaireEffectif", "NombreBeneficiaires"), ("CiviliteBeneficiaireEffectif", "Civilite"),
            ("NomPatronymiqueBeneficiaireEffectif", "Patronyme"), ("NomUsageBeneficiaireEffectif", "NomUsage"), ("PrenomsBeneficiaireEffectif", "Prenoms"),
            ("PremierPrenomsBeneficiaireEffectif", "PremierPrenom"), ("AutresPrenomsBeneficiaireEffectif", "AutresPrenoms"), ("DateNaissanceBeneficiaireEffectif", "DateNaissance"),
            ("CommuneNaissanceBeneficiaireEffectif", "CommuneNaissance"), ("CodeCommuneInseeNaissanceBeneficiaireEffectif", "CommuneInseeNaissance"),
            ("DepartementPaysNaissanceBeneficiaireEffectif", "DepartementNaissance"), ("PaysNaissanceBeneficiaireEffectif", "PaysNaissance"), ("CodePaysNaissanceBeneficiaireEffectif", "CodePaysNaissance"),
            ("NationaliteBeneficiaireEffectif", "Nationalite"), ("AdresseDomicileBeneficiaireEffectif", "Adresse"), ("CodePostalDomicileBeneficiaireEffectif", "CodePostal"),
            ("CommuneDomicileBeneficiaireEffectif", "Commune"), ("CodeCommuneInseeDomicileBeneficiaireEffectif", "CommuneInsee"), ("PaysDomicileBeneficiaireEffectif", "Pays"),
            ("DateEffetBeneficiaireEffectif", "DateEffet"), ("DetentionCapital", "DetentionCapital"), ("PourcentageDetentionCapital", "PartCapital"), ("DetentionDroitsDeVote", "DetentionVotes"),
            ("PourcentageDroitsDeVote", "PartVotes"), ("AutreMoyenControle", "AutreMoyenControle"), ("RepresentantLegalEstBeneficiaireEffectif", "EstRepresentantLegal"),
        ])
        {
            Liens = ["IdDossier", "IdDemande"], Visees = new() { ["IdDossier"] = "DOSSIER_RCS" },
            Conversions = new()
            {
                ["PourcentageDetentionCapital"] = Conversion.EnType("decimal(9, 4)"), ["PourcentageDroitsDeVote"] = Conversion.EnType("decimal(9, 4)"),
                ["NombreDeBeneficiaireEffectif"] = Conversion.EnType("int"),
                ["idDsrcs"] = new("le dossier, s'il existe encore : un message recu se garde", "(SELECT dsx.DSSRC_ID_DSRCS FROM dbo.DOSSIER_RCS AS dsx WHERE dsx.DSSRC_ID_DSRCS = {0})")
                    { Vides = "NOT EXISTS (SELECT 1 FROM dbo.DOSSIER_RCS AS dsx WHERE dsx.DSSRC_ID_DSRCS = {0})" },
                ["idDmnd"] = new("la demande, si elle existe encore : de meme", "(SELECT dmx.DMND_ID_DMND FROM dbo.DEMANDE AS dmx WHERE dmx.DMND_ID_DMND = {0})")
                    { Vides = "NOT EXISTS (SELECT 1 FROM dbo.DEMANDE AS dmx WHERE dmx.DMND_ID_DMND = {0})" },
            },
            Ecartees = EcartsDeListe.Ecarter("", ("le numero du dossier qu'elle vise", "numGestion")),
        };

    public static readonly Registre.Table[] Tables = [Type, Motif, LeBeneficiaire, SesModalites, Divergence, Detail, Rapport, Declaration];
}
