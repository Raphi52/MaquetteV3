namespace RigV3.Serveur.Import;

/// <summary>
/// LES CODES DES PARTENAIRES (lot 15 du plan-9ec7f16d, 24/12/2026 ; modele-cible.md § 2.3) : une seule table, edi.EquivalenceCode, au lieu d'une colonne par liste. Premier partenaire : la norme
/// NFEAI des liasses REGENT, que RIG v2 emet encore (LiassesRegent.cs). Une liste de plus : une ligne ici. Restent dans leur liste ref.Pays.CodeNfeaiEmission (le NOM du pays, que l'import des
/// creances lit aussi) et les codes de RECEPTION, ou plusieurs codes du partenaire menent au meme code du greffe.
/// </summary>
public sealed class ReglesEquivalences : IReglesImport
{
    /// <summary>« NfeaiEmission » : la norme des liasses, du greffe vers les organismes.</summary>
    public const string Nfeai = "NfeaiEmission";

    /// <summary>« InscriptionsRecues » : les codes des fichiers d'inscriptions et de surveillances recus (Socle/Echanges/InscriptionsRecues.cs), plusieurs separes par « ; ».</summary>
    public const string Inscriptions = "InscriptionsRecues";

    /// <summary>« Experian » : les codes des segments transmis chaque soir (Socle/Echanges/EnvoiExperian.cs).</summary>
    public const string Experian = "Experian";

    private static readonly (string Table, string Code, string Norme, string Liste)[] DuSoir =
    [
        ("PAYS", "R_PAYS_VALEUR", "R_PAYS_PARIS", "ref.Pays"),
        ("TYPE_BIEN", "R_TYPEBIEN_VALEUR", "R_TYPEBIEN_PARIS", "rcs.TypeBien"),
    ];

    private static readonly (string Table, string Code, string Norme, string Liste)[] Recues =
    [
        ("TYPE_VOIE", "R_TYPEVOIE_VALEUR", "R_TYPEVOIE_INS_M_INS_S", "ref.TypeVoie"),
        ("FORME_JURIDIQUE_UTI", "R_FORMEJURID_VALEUR", "R_FORMEJURID_EXPERIAN", "ref.FormeJuridique"),
    ];

    /// <summary>La table V2, son code, celui de la norme, et la liste du modele neuf qui porte le code du greffe.</summary>
    private static readonly (string Table, string Code, string Norme, string Liste)[] Emises =
    [
        ("CIVILITE", "R_CIVILITE_VALEUR", "R_CIVILITE_VALEUR_NFEAI_EMIS", "ref.Civilite"),
        ("TYPE_VOIE", "R_TYPEVOIE_VALEUR", "R_TYPEVOIE_VALEUR_NFEAI_EMIS", "ref.TypeVoie"),
        ("PAYS", "R_PAYS_VALEUR", "R_PAYS_CODE_NFEAI_EMIS", "ref.Pays"),
        ("FORME_JURIDIQUE_UTI", "R_FORMEJURID_VALEUR", "R_FORMEJURID_VALEUR_NFEAI_EMIS", "ref.FormeJuridique"),
        ("CODE_GREFFE", "R_CODEGREFFE_VALEUR", "R_CODEGREFFE_VALEUR_NFEAI_EMIS", "ref.Greffe"),
        ("CODE_EVENEMENT_RCS", "R_CODEEVENEM_VALEUR", "R_CODEEVENEM_VALEUR_NFEAI_EMIS", "rcs.TypeEvenementRegistre"),
        ("ORIGINE_FONDS", "R_ORIGINEFON_VALEUR", "R_ORIGINEFON_VALEUR_NFEAI_EMIS", "rcs.TypeOrigineFonds"),
        ("DESTINATION_ETBLS_CFE", "R_DESTINATIO_VALEUR", "R_DESTINATIO_VALEUR_NFEAI_EMIS", "rcs.DestinationEtablissement"),
        ("CATEGORIE_ETBLS_CFE", "R_CATEGORIEE_VALEUR", "R_CATEGORIEE_VALEUR_NFEAI_EMIS", "rcs.CategorieEtablissement"),
        ("ETAT_ETBLS_CFE", "R_ETATETBLSC_VALEUR", "R_ETATETBLSC_VALEUR_NFEAI_EMIS", "rcs.EtatEtablissement"),
        ("NATURE_ACTIVITES", "R_NATUREACTI_VALEUR", "R_NATUREACTI_VALEUR_NFEAI_EMIS", "rcs.NatureActivite"),
    ];

    public string Domaine => "edi";

    public IEnumerable<TableImport> Tables => Emises.Select(e => (E: e, Partenaire: Nfeai)).Concat(Recues.Select(e => (E: e, Partenaire: Inscriptions)))
        .Concat(DuSoir.Select(e => (E: e, Partenaire: Experian))).Select(x => Regle(x.E, x.Partenaire));

    // Une meme liste V2 sert a deux partenaires : l'etiquette (TableV2) les distingue, la source reste la table (OrigineV2).
    private static TableImport Regle((string Table, string Code, string Norme, string Liste) e, string partenaire) => ReglesPersonnes.Regle("edi.EquivalenceCode", partenaire == Nfeai ? e.Table : $"{e.Table} ({partenaire})", new OrigineV2(e.Table, e.Code,
        [
            new("", "Partenaire", Conversion.Constante(partenaire)), new("", "Liste", Conversion.Constante(e.Liste)), new(e.Code, "CodeGreffe"), new(e.Norme, "CodePartenaire"),
        ]) { EstComplement = true, Filtre = $"{e.Norme} <> ''" });
}

/// <summary>Les organismes d'une commune (ref.CommuneOrganisme, REF-115) : COMMUNE.R_COMMUNE_CFE_*.</summary>
public sealed class ReglesOrganismes : IReglesImport
{
    private static readonly (string V2, string V3)[] Reseaux =
        [("R_COMMUNE_CFE_M", "ChambreMetiers"), ("R_COMMUNE_CFE_U", "Urssaf"), ("R_COMMUNE_CFE_D", "Insee"), ("R_COMMUNE_CFE_X", "ChambreAgriculture"), ("R_COMMUNE_CFE_F", "Rsi")];

    public string Domaine => Referentiels.Schema;

    public IEnumerable<TableImport> Tables =>
    [
        ReglesPersonnes.Regle("ref.CommuneOrganisme", null, new OrigineV2("COMMUNE", "R_COMMUNE_ID_COMMN",
            [new("R_COMMUNE_ID_COMMN", "IdCommune"), .. Reseaux.Select(r => new ColonneReprise(r.V2, r.V3, Conversion.VideEnNull))])
            { EstComplement = true, Filtre = string.Join(" OR ", Reseaux.Select(r => $"{r.V2} <> ''")) }, ("IdCommune", null)),
    ];
}
