namespace RigV3.Serveur.Import;

/// <summary>
/// LES PARTIES D'UNE INSTANCE, LEURS AVOCATS ET LES PARTIES HABITUELLES (lot 31 du plan-ed72ac5b, 31/12/2026). Base/migrations/PCOL-013 et RCS-221 ; modele-cible.md § 4.8 ; mesures et
/// decisions : docs/reconstruction/modele-v3/instances.md § 6. Ces cartes disent ce que le code LIT (une vue, le nom a cote du role) ; l'import ecrit les tables
/// (<see cref="ReglesParties"/>, <see cref="ReglesPersonnesParties"/>).
/// </summary>
public static class PartiesInstance
{
    private static (string, string)[] Sous(string prefixe, params (string V2, string V3)[] colonnes) => [.. colonnes.Select(c => (prefixe + c.V2, c.V3))];

    public static readonly Organes.Role
        Avocat = new("MANDATAIRE", "AvocatNomme", "MNDTR_ID_MNDTR", Sous("MNDTR_",
        [
            ("ID_MNDTR", "Id"), ("ID_ADRBS", "IdAdresse"), ("ID_CLIEN", "IdClient"), ("ABREGE", "Abrege"), ("CIVILITE", "Civilite"), ("NOM", "Denomination"), ("SIREN", "Siren"),
            ("QUALIF_PROFESSION", "QualificationProfession"), ("ADRESSE_MAIL", "Courriel"), ("TELEPHONE", "Telephone"), ("NUMERO_CNBF", "NumeroCnbf"),
            ("NUMERO_CNBF_STRUCTURE", "NumeroCnbfStructure"), ("NUMERO_SOURCE", "NumeroSource"), ("ACTIF", "EstActif"),
        ]), "Mandataire"),
        Habituelle = new("REPERTORIE", "PartieHabituelle", "PRTRP_ID_PRTRP", Sous("PRTRP_",
        [
            ("ID_PRTRP", "Id"), ("ID_ADRBS", "IdAdresse"), ("ID_CLIEN", "IdClient"), ("ABREGE", "Abrege"), ("CIVILITE", "Civilite"), ("DESIGNATION", "Denomination"),
            ("FORME_JURIDIQUE_UTI", "FormeJuridique"), ("SIREN", "Siren"), ("DATE_NAISSANCE", "DateNaissance"), ("NATIONALITE", "Nationalite"), ("MODE_PRESENTATION", "ModePresentation"),
            ("TEXTE_ASSISTANCE", "TexteAssistance"), ("TEXTE_ESQUALITE", "TexteEsQualite"), ("ADRESSE_MAIL", "Courriel"), ("TELEPHONE", "Telephone"), ("ID_MNDTR_POS", "IdMandataire"),
            ("ACTIF", "EstActif"),
        ]), "Repertoire") { Rendues = new() { ["PRTRP_NOM"] = "f.Denomination" } },
        Partie = new("PARTIE", "PartieNommee", "PRT_ID_PRT", Sous("PRT_",
        [
            ("ID_PRT", "Id"), ("ID_INSTN", "IdInstance"), ("QUALIF_PARTIE", "QualitePartie"), ("NUM_ORDRE", "Ordre"), ("ID_RPRTR", "IdEntreprise"), ("CIVILITE", "Civilite"),
            ("DESIGNATION", "Denomination"), ("FORME_JURIDIQUE_UTI", "FormeJuridique"), ("SIREN", "Siren"), ("DATE_NAISSANCE", "DateNaissance"), ("LIEU_NAISSANCE", "LieuNaissance"),
            ("DEPARTEMENT_NAISS", "DepartementNaissance"), ("ARROND_NAISSANCE", "ArrondissementNaissance"), ("PAYS", "PaysNaissance"), ("NATIONALITE", "Nationalite"), ("ID_ADRBS", "IdAdresse"),
            ("ID_DSRCS", "IdDossierRcs"), ("ID_NINSC", "NumeroNonInscrit"), ("ID_PRTRP", "IdRepertoire"), ("ID_CLIEN", "IdClient"), ("ABREGE", "Abrege"), ("CODE_GREFFE", "CodeGreffe"),
            ("MODE_PRESENTATION", "ModePresentation"), ("TEXTE_ASSISTANCE", "TexteAssistance"), ("TEXTE_ESQUALITE", "TexteEsQualite"), ("ADRESSE_MAIL", "Courriel"), ("TELEPHONE", "Telephone"),
            ("REFERENCES", "ReferencesPartie"), ("REFERENCES_MANDATAIRE", "ReferencesMandataire"), ("EDITION_JUGEMENT", "PresenceJugement"), ("COPIE_DECISION", "AvecCopieDecision"),
            ("DELIVRANCE", "ModeDelivrance"), ("DATE_ACTE", "DateActe"), ("AIDE_JURIDIC_TOTALE", "AAideTotale"), ("AIDE_JURIDIC_PARTIELLE", "AAidePartielle"), ("AIDE_JURIDIC_NUM", "NumeroAide"),
            ("NUMERO_SOURCE", "NumeroSource"), ("ID_MNDTR_POS", "IdPostulant"), ("MANDATAIRE_EDITION_JUGEMENT", "PresencePostulant"), ("ID_MNDTR_PLAI", "IdPlaidant"),
            ("MANDATAIRE_PLAI_EDITION_JUGEMENT", "PresencePlaidant"),
        ]), "Partie") { Rendues = new() { ["PRT_NOM"] = "f.Denomination" } };

    /// <summary>L'avocat d'abord : une partie et une partie habituelle le nomment.</summary>
    public static readonly Organes.Role[] Roles = [Avocat, Habituelle, Partie];

    private static CodePorte Porte(string table, string colonne) => new(table, colonne, $"{colonne} <> ''");

    /// <summary>Les codes que ces personnes portent, pour les listes qu'une cle etrangere tient.</summary>
    internal static readonly CodePorte[]
        Civilites = [Porte("PARTIE", "PRT_CIVILITE"), Porte("MANDATAIRE", "MNDTR_CIVILITE"), Porte("REPERTORIE", "PRTRP_CIVILITE")],
        Formes = [Porte("PARTIE", "PRT_FORME_JURIDIQUE_UTI"), Porte("REPERTORIE", "PRTRP_FORME_JURIDIQUE_UTI")],
        Nationalites = [Porte("PARTIE", "PRT_NATIONALITE"), Porte("REPERTORIE", "PRTRP_NATIONALITE")],
        Pays = [Porte("PARTIE", "PRT_PAYS")], Greffes = [Porte("PARTIE", "PRT_CODE_GREFFE")], Qualifications = [Porte("MANDATAIRE", "MNDTR_QUALIF_PROFESSION")];
}

/// <summary>
/// LE NOM DE CHAQUE PARTIE ET DE CHAQUE AVOCAT, a la date de l'affaire (mesure sur RIG_DEV le 31/12/2026). Une partie rejoint une personne connue sur un lien ecrit dans RIG v2, jamais sur une
/// ressemblance : l'entreprise qu'elle nomme (242 003 sur 1 047 825), sinon la partie habituelle dont elle vient (41 949, dont 285 ont aussi une entreprise). Les autres ont chacune la leur, meme
/// quand elles declarent un SIREN (73 127). Un avocat rejoint une societe deja connue sur deux preuves ensemble, le SIREN valide et le meme nom, comme un mandataire judiciaire.
/// </summary>
public sealed class ReglesPersonnesParties : IReglesImport
{
    private const string Partie = "PARTIE", ClePartie = "PRT_ID_PRT", Habituelle = "REPERTORIE", CleHabituelle = "PRTRP_ID_PRTRP", Avocat = "MANDATAIRE", CleAvocat = "MNDTR_ID_MNDTR";

    public string Domaine => "rcs";

    public IEnumerable<TableImport> Tables =>
    [
        ReglesSuretes.Personne(Avocat, CleAvocat, ReglesSuretes.SelonCivilite("MNDTR_CIVILITE"), CabinetsConnus),
        ReglesSuretes.Identite(Avocat, CleAvocat, [Civilite("MNDTR_CIVILITE"), new("MNDTR_NOM", "Denomination"), new("MNDTR_SIREN", "SirenDeclare", Conversion.VideEnNull)], CabinetsConnus),
        ReglesSuretes.Personne(Habituelle, CleHabituelle, ReglesSuretes.SelonCivilite("PRTRP_CIVILITE"), []),
        ReglesSuretes.Identite(Habituelle, CleHabituelle,
        [
            Civilite("PRTRP_CIVILITE"), new("PRTRP_DESIGNATION", "Denomination"), new("PRTRP_FORME_JURIDIQUE_UTI", "FormeJuridique", Conversion.VideEnNull),
            new("PRTRP_SIREN", "SirenDeclare", Conversion.VideEnNull), new("PRTRP_DATE_NAISSANCE", "DateNaissance"), new("PRTRP_NATIONALITE", "Nationalite", Conversion.VideEnNull),
        ], []),
        ReglesSuretes.Personne(Partie, ClePartie, ReglesSuretes.SelonCivilite("PRT_CIVILITE"), Connues),
        ReglesSuretes.Identite(Partie, ClePartie,
        [
            Civilite("PRT_CIVILITE"), new("PRT_DESIGNATION", "Denomination"), new("PRT_FORME_JURIDIQUE_UTI", "FormeJuridique", Conversion.VideEnNull),
            new("PRT_SIREN", "SirenDeclare", Conversion.VideEnNull), new("PRT_DATE_NAISSANCE", "DateNaissance"), new("PRT_LIEU_NAISSANCE", "LieuNaissance"),
            new("PRT_DEPARTEMENT_NAISS", "DepartementNaissance"), new("PRT_ARROND_NAISSANCE", "ArrondissementNaissance"), new("PRT_PAYS", "PaysNaissance", Conversion.VideEnNull),
            new("PRT_NATIONALITE", "Nationalite", Conversion.VideEnNull),
        ], Connues),
        Repertoire,
    ];

    private static ColonneReprise Civilite(string colonne) => new(colonne, "Civilite", Conversion.VideEnNull);

    private static readonly Reunion[] CabinetsConnus = ReglesSuretes.MemeSociete($"SELECT x.{CleAvocat} AS Id, x.MNDTR_SIREN AS Siren, x.MNDTR_NOM AS Nom FROM dbo.{Avocat} AS x WHERE x.MNDTR_SIREN <> ''");

    private static readonly Reunion[] Connues =
    [
        new($"SELECT ptx.{ClePartie} AS IdReunie, {ReglesPersonnes.PersonneDe("ptx.PRT_ID_RPRTR")} AS IdGardee FROM dbo.{Partie} AS ptx " +
            $"JOIN dbo.ENTREPRISE AS enx ON enx.ENTRP_ID_RPRTR = ptx.PRT_ID_RPRTR {ReglesPersonnes.JointurePersonne("ptx.PRT_ID_RPRTR")}", "l'entreprise que la partie nomme") { TableV2Gardee = "ENTREPRISE" },
        new($"SELECT ptx.{ClePartie} AS IdReunie, ptx.PRT_ID_PRTRP AS IdGardee FROM dbo.{Partie} AS ptx JOIN dbo.{Habituelle} AS rpx ON rpx.{CleHabituelle} = ptx.PRT_ID_PRTRP " +
            "WHERE NOT EXISTS (SELECT 1 FROM dbo.ENTREPRISE AS enx WHERE enx.ENTRP_ID_RPRTR = ptx.PRT_ID_RPRTR)", "la partie habituelle dont elle vient") { TableV2Gardee = Habituelle },
    ];

    private static TableImport Repertoire => ReglesPersonnes.Regle("rcs.Repertoire", Habituelle, new OrigineV2(Habituelle, CleHabituelle,
        [new("", "Usage", Conversion.Constante("Partie")), ReglesParties.SonNom(CleHabituelle), .. ReglesParties.Propres(PartiesInstance.Habituelle, "ModePresentation")])
        {
            ColonnesEcartees = EcartsDeListe.Ecarter("PRTRP_",
                ("son nom, que DESIGNATION porte aussi (17 sur 2 305 different, l'ecran montre DESIGNATION)", "NOM"),
                (Organes.AdresseAncienne, "ADRESSE_BOITE_X SUITE_ADRESSE_X BOITE_POSTALE_X CEDEX_X DIVISION_TERRIT_X"),
                ("vide partout dans RIG_DEV", "GREFFE_RCS ORGANE QUALIF_MANDATAIRE QUALIF_PROFESSION TEXTE FAX PORTABLE"),
                ("sa profession (3 sur 2 305), et l'exemplaire du jugement (« D » partout) : RIG v2 les recopiait dans la partie, la V3 ne les a jamais lus", "PROFESSION EDITION_JUGEMENT")),
        },
        ("IdIdentite", Habituelle), ("IdAdresse", "ADRESSE_BASE"), ("IdClient", null), ("IdMandataire", null), ("ModePresentation", null));
}

/// <summary>LES PLACES : qui est partie a quelle instance, et qui la represente (<see cref="PartiesInstance"/>).</summary>
public sealed class ReglesParties : IReglesImport
{
    public string Domaine => Audiences.Schema;

    public IEnumerable<TableImport> Tables => [Avocats, Parties, Representants("Postulant", "POS", ""), Representants("Plaidant", "PLAI", "PLAI_")];

    internal static ColonneReprise SonNom(string cle) => new("", "IdIdentite", new Conversion("son nom : l'identite de meme numero V2", cle));

    private static readonly string[] DuNom = ["Civilite", "Denomination", "FormeJuridique", "Siren", "DateNaissance", "LieuNaissance", "DepartementNaissance", "ArrondissementNaissance", "PaysNaissance", "Nationalite"],
        AutrePart = ["Id", "IdEntreprise", "IdDossierRcs", "NumeroNonInscrit", "IdPostulant", "PresencePostulant", "IdPlaidant", "PresencePlaidant"];

    /// <summary>Les colonnes d'une carte qui vont dans la table du role : sans celles du nom, de l'identifiant, du dossier et des avocats.</summary>
    internal static IEnumerable<ColonneReprise> Propres(Organes.Role carte, params string[] videsEnNull)
        => carte.Colonnes.Where(c => !DuNom.Contains(c.V3) && !AutrePart.Contains(c.V3)).Select(c => new ColonneReprise(c.V2, c.V3, videsEnNull.Contains(c.V3) ? Conversion.VideEnNull : null));

    private static TableImport Avocats => ReglesPersonnes.Regle("pcol.Mandataire", null, new OrigineV2("MANDATAIRE", "MNDTR_ID_MNDTR",
        [new("MNDTR_ID_MNDTR", "Id"), SonNom("MNDTR_ID_MNDTR"), .. Propres(PartiesInstance.Avocat, "QualificationProfession")])
        { ColonnesEcartees = EcartsDeListe.Ecarter("MNDTR_", ("un complement libre (19 sur 83 039) et un numero de fax (12), qu'aucun ecran ni etat de la V3 ne lit", "TEXTE FAX")) },
        ("IdIdentite", "MANDATAIRE"), ("IdAdresse", "ADRESSE_BASE"), ("IdClient", null), ("QualificationProfession", null));

    private static TableImport Parties => ReglesPersonnes.Regle("pcol.Partie", null, new OrigineV2("PARTIE", "PRT_ID_PRT",
        [
            new("PRT_ID_PRT", "Id"), SonNom("PRT_ID_PRT"),
            new("PRT_ID_DSRCS", "IdDossier", Conversion.LUnOuLAutre(("DOSSIER_RCS", "PRT_ID_DSRCS"), ("NON_INSCRIT", "PRT_ID_NINSC")) with { Vides = "PRT_ID_DSRCS IS NULL AND PRT_ID_NINSC IS NULL" }),
            .. Propres(PartiesInstance.Partie, "CodeGreffe", "ModePresentation", "ModeDelivrance"),
        ])
        {
            ColonnesEcartees = EcartsDeListe.Ecarter("PRT_",
                ("son nom, que DESIGNATION porte aussi (une seule partie sur 1 047 825 differe)", "NOM"),
                ("son entreprise : c'est la personne de son nom", "ID_RPRTR"), ("le non-inscrit est son dossier (IdDossier)", "ID_NINSC"),
                ("son avocat est dans pcol.Representation", "ID_MNDTR_POS ID_MNDTR_PLAI MANDATAIRE_EDITION_JUGEMENT MANDATAIRE_PLAI_EDITION_JUGEMENT"),
                ("ce que l'avocat est pour la partie (142 postulants et 50 plaidants) : aucun ecran ni etat de la V3 ne le lit", "QUALIF_MANDATAIRE_POS QUALIF_MANDATAIRE_PLAI"),
                ("sa profession et son organe (2 parties chacun) : la V3 les recopiait d'une partie a l'autre sans jamais les montrer", "PROFESSION ORGANE"),
                ("vide partout dans RIG_DEV", "IDEM_PRESENTATION TEXTE_COMPLEMENTAIRE FAX PORTABLE DATE_EFFET DATE_FIN"),
                (Organes.AdresseAncienne, "SUITE_ADRESSE_X TYPE_LIEU_X LIEU_RATTACHE_1_X LIEU_RATTACHE_2_X BOITE_POSTALE_X CEDEX_X DIVISION_TERRIT_X ID_BASE_ADDRESSE_X TYPE_LIAISON_2EMEADR_X DEUXIEME_ADRESSE_X")),
        },
        ("IdInstance", null), ("QualitePartie", null), ("IdIdentite", "PARTIE"), ("IdClient", null), ("IdAdresse", "ADRESSE_BASE"), ("IdDossier", LienImport.SelonLaLigne), ("IdRepertoire", "REPERTORIE"), ("CodeGreffe", null),
        ("ModeDelivrance", null), ("ModePresentation", null));

    /// <summary>L'avocat que nomme une partie : une ligne par qualite. L'exemplaire du jugement d'un avocat que la partie n'a pas (89 parties) ne va nulle part.</summary>
    private static TableImport Representants(string qualite, string colonne, string presence) => ReglesPersonnes.Regle("pcol.Representation", $"PARTIE.{qualite}", new OrigineV2("PARTIE", "PRT_ID_PRT",
        [
            new("PRT_ID_PRT", "IdPartie"), new("", "Qualite", Conversion.Constante(qualite)), new($"PRT_ID_MNDTR_{colonne}", "IdMandataire"), new($"PRT_MANDATAIRE_{presence}EDITION_JUGEMENT", "PresenceJugement"),
        ]) { EstComplement = true, Ecartees = [new($"PRT_ID_MNDTR_{colonne} IS NULL", $"partie sans avocat {qualite.ToLowerInvariant()}")] },
        ("IdPartie", null), ("IdMandataire", null));
}
