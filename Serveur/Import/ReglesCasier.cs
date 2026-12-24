namespace RigV3.Serveur.Import;

/// <summary>
/// LE CASIER JUDICIAIRE (lot 27 du plan-ed72ac5b, 24/12/2026) : les demandes envoyees au casier national, et les interdictions de gerer declarees au FNIG.
/// Base/migrations/RCS-011_casier.sql ; modele-cible.md § 4.4 ; explique : docs/reconstruction/modele-v3/registre.md § 9.
///
/// QUI EST QUI. Chaque demande a sa personne : rien dans RIG v2 ne dit de quel dirigeant elle parle, et un nom qui se ressemble n'est pas une preuve. Une interdiction nommee par sa demande
/// (CFNIG_ID_CSRJD) est la meme personne ; une entreprise visee rejoint celle que le greffe connait sur deux preuves, son SIREN valide et son nom, comme une societe dirigeante.
///
/// Mesure sur RIG_DEV entier le 24/12/2026 (lecture seule) : 173 812 demandes, 171 820 d'une formalite et 1 992 d'un evenement, jamais les deux ni aucun ; 583 interdictions, dont 427 nommees
/// par une demande ; 406 entreprises visees.
/// </summary>
public sealed class ReglesCasier : IReglesImport
{
    private const string Demande = "CASIER_JUDICIAIRE", CleDemande = "CSRJD_ID_CSRJD", Interdiction = "CASIER_JUDICIAIRE_FNIG", CleInterdiction = "CFNIG_ID_CFNIG",
        Entreprise = "CASIER_JUDICIAIRE_FNIG_ENTREPRISE", CleEntreprise = "CFNET_ID_CFNET", SirenEntreprise = "CFNET_SIREN",
        Saisie = "etat de la saisie dans RIG v2, qu'aucun ecran de la V3 ne lit";

    public string Domaine => "rcs";

    public IEnumerable<TableImport> Tables =>
    [
        .. Casiers.Listes.Select(l => l.Regle()),
        PersonnesDemandes, IdentitesDemandes, LesDemandes, PersonnesInterdites, IdentitesInterdites, LesInterdictions, PersonnesVisees, IdentitesVisees, LesEntreprises,
    ];

    private static ColonneReprise De(string v3, string motif, string expression) => new("", v3, new Conversion(motif, expression));

    private static readonly Conversion SansFiche = new("connue par ce seul lien : hors de la recherche des entreprises", "CAST(0 AS bit)"), SeulNom = new("son seul nom", "CAST(1 AS bit)");

    // ------------------------------------------------------------------------------------------------ Les demandes

    private static TableImport PersonnesDemandes => ReglesPersonnes.Regle("rcs.Personne", Demande, new OrigineV2(Demande, CleDemande,
        [new("", "Nature", Conversion.Constante("Physique")), new("", "EstEntreprise", SansFiche)]) { EstComplement = true });

    private static TableImport IdentitesDemandes => ReglesPersonnes.Regle("rcs.Identite", Demande, new OrigineV2(Demande, CleDemande,
        [
            new(CleDemande, "IdPersonne"), new("", "EstCourante", SeulNom), new("CSRJD_PATRONYME", "Patronyme"), new("CSRJD_PRENOMS_ETAT_CIVIL", "Prenoms"), new("CSRJD_NOM_USAGE", "NomUsage"),
            new("CSRJD_DATE_NAISSANCE", "DateNaissance"), new("CSRJD_DATE_NAISSANCE_NC", "NaissanceNonControlee"), new("CSRJD_LIEU_NAISSANCE", "LieuNaissance"),
            new("CSRJD_DEPARTEMENT_NAISS", "DepartementNaissance"), new("CSRJD_ARROND_NAISSANCE", "ArrondissementNaissance"), new("CSRJD_PAYS", "PaysNaissance", Conversion.VideEnNull),
            new("CSRJD_NATIONALITE", "Nationalite", Conversion.VideEnNull),
        ]) { EstComplement = true }, ("IdPersonne", Demande), ("PaysNaissance", null), ("Nationalite", null));

    private static TableImport LesDemandes => ReglesPersonnes.Regle("rcs.DemandeCasier", null, new OrigineV2(Demande, CleDemande,
        [
            new(CleDemande, "Id"), new("CSRJD_ID_ACTRC", "IdAction"), new("CSRJD_ID_EVNPR", "IdEvenement"), De("IdIdentite", "l'etat civil envoye : l'identite de meme numero V2", CleDemande),
            new("CSRJD_ID_ADRBS", "IdAdresse"), new("CSRJD_ID_UTLST", "IdCompte"), new("CSRJD_NUM_ORDRE", "Ordre"), new("CSRJD_NUM_CHRONO", "Numero"),
            new("CSRJD_CODE_MOTIF", "Registre", Conversion.VideEnNull), new("CSRJD_ETAT_CJN", "Etat", Conversion.VideEnNull),
            new("CSRJD_SEXE", "Sexe", new Conversion("ni M ni F : inconnu", "CASE WHEN {0} IN ('M', 'F') THEN UPPER({0}) END") { Vides = "{0} NOT IN ('M', 'F')" }),
            new("CSRJD_COM_INSEE", "CommuneNaissance"), new("CSRJD_NOM_PERE", "NomPere"), new("CSRJD_PRENOMS_PERE", "PrenomsPere"), new("CSRJD_NOM_MERE", "NomMere"),
            new("CSRJD_PRENOMS_MERE", "PrenomsMere"), new("CSRJD_DATE_HEURE_CREATION", "CreeLe"), new("CSRJD_ENVOI_CJN", "EnvoyeeLe"), new("CSRJD_RETOUR_CJN", "RecueLe"),
            new("CSRJD_DATE_RECEP_REJET", "RejeteeLe"), new("CSRJD_CODE_REJET", "CodesRejet"), new("CSRJD_LIBELLE_REJET", "LibelleRejet"),
            new("CSRJD_ID_TRANSMISSION", "NumeroTransmission"), new("CSRJD_ETAT_FNIG", "EtatFnig", Conversion.VideEnNull), new("CSRJD_ID_FNIG", "NumeroFnig"),
            new("CSRJD_NUMERO_SOURCE", "NumeroSource"),
        ])
        {
            ColonnesEcartees = EcartsDeListe.Ecarter("CSRJD_", (Saisie, "ETAT_INFO"), ("faux partout (173 812 sur 173 812)", "DATE_NAISS_FORCEE"),
                ("numero de lot d'une reponse de RIG v2 : la V3 garde ses envois dans edi.FluxSortant", "GUID_REPONSE_B2"),
                ("date de la communication au juge ou au parquet (570 demandes), qu'aucun ecran de la V3 ne lit", "DATE_JUGE DATE_PARQUET"),
                ("evenement et annulation que RIG v2 n'a jamais remplis", "ID_EVNPC DECISION RAISON_ANNULATION_FNIG")),
        },
        ("IdAction", null), ("IdIdentite", Demande), ("IdAdresse", "ADRESSE_BASE"), ("IdCompte", null))
        with { Numeros = [new("Numero", $"SELECT CSRJD_NUM_CHRONO FROM dbo.{Demande}")] };

    // ------------------------------------------------------------------------------------------------ Les interdictions de gerer

    private static readonly Reunion MemeDemande = new($"SELECT itx.{CleInterdiction} AS IdReunie, itx.CFNIG_ID_CSRJD AS IdGardee FROM dbo.{Interdiction} AS itx WHERE itx.CFNIG_ID_CSRJD IS NOT NULL",
        "la demande de casier que l'interdiction nomme") { TableV2Gardee = Demande };

    private static TableImport PersonnesInterdites => ReglesPersonnes.Regle("rcs.Personne", Interdiction, new OrigineV2(Interdiction, CleInterdiction,
        [new("", "Nature", Conversion.Constante("Physique")), new("", "EstEntreprise", SansFiche)]) { EstComplement = true, Reunions = [MemeDemande] });

    private static TableImport IdentitesInterdites => ReglesPersonnes.Regle("rcs.Identite", Interdiction, new OrigineV2(Interdiction, CleInterdiction,
        [
            new(CleInterdiction, "IdPersonne"), De("EstCourante", "le nom courant de sa personne, sauf si une demande la nomme deja", "CAST(CASE WHEN CFNIG_ID_CSRJD IS NULL THEN 1 ELSE 0 END AS bit)"),
            new("CFNIG_CIVILITE", "Civilite", Conversion.VideEnNull), new("CFNIG_NOM", "Patronyme"), new("CFNIG_NOM_USAGE", "NomUsage"), new("CFNIG_PRENOM", "Prenoms"),
            new("CFNIG_DATE_NAISSANCE", "DateNaissance"), new("CFNIG_LIEU_NAISSANCE", "LieuNaissance"),
        ]) { EstComplement = true }, ("IdPersonne", Interdiction), ("Civilite", null));

    private static TableImport LesInterdictions => ReglesPersonnes.Regle("rcs.InterdictionGerer", null, new OrigineV2(Interdiction, CleInterdiction,
        [
            new(CleInterdiction, "Id"), new("CFNIG_ID_CSRJD", "IdDemandeCasier"), De("IdIdentite", "son nom : l'identite de meme numero V2", CleInterdiction), new("CFNIG_ID_UTLST", "IdCompte"),
            new("CFNIG_TYPE_DEMANDE_FNIG", "TypeDemande", Conversion.VideEnNull), new("CFNIG_ETAT_FNIG", "Etat", Conversion.VideEnNull),
            new("CFNIG_TYPE_PROHIBITION", "TypeProhibition", Conversion.VideEnNull), new("CFNIG_DATE_JUGEMENT", "DateJugement"), new("CFNIG_DATE_DEBUT_INTERDICTION", "DateDebut"),
            new("CFNIG_DATE_FIN_INTERDICTION", "DateFin"), new("CFNIG_SANCTION", "Sanction"), new("CFNIG_JURIDICTION", "Juridiction"), new("CFNIG_RAISON_ANNULATION", "RaisonAnnulation"),
            new("CFNIG_PAYS_NAISSANCE", "PaysNaissance"), new("CFNIG_NATIONALITE", "Nationalite"), new("CFNIG_ADRESSE", "Adresse"), new("CFNIG_SUITE_ADRESSE", "SuiteAdresse"),
            new("CFNIG_CODE_POSTAL", "CodePostal"), new("CFNIG_VILLE", "Ville"), new("CFNIG_PAYS", "Pays"), new("CFNIG_UTILISATEUR", "Utilisateur"), new("CFNIG_ID_FNIG", "NumeroFnig"),
            new("CFNIG_DATE_CREATION", "CreeLe"), new("CFNIG_DATE_ENVOI", "EnvoyeeLe"), new("CFNIG_ERREUR_ENVOI_FNIG", "ErreurEnvoi"),
        ]), ("IdDemandeCasier", null), ("IdIdentite", Interdiction), ("IdCompte", null))
        with { Numeros = [new("NumeroFnig", $"SELECT CFNIG_ID_FNIG FROM dbo.{Interdiction}")] };

    // ------------------------------------------------------------------------------------------------ Les entreprises visees

    private const string Societes = $"SELECT {CleEntreprise} AS Id, {SirenEntreprise} AS Siren, CFNET_DENOMINATION AS Nom FROM dbo.{Entreprise} WHERE CFNET_DENOMINATION <> ''";

    private static readonly Reunion[] DejaConnues =
    [
        new($"SELECT c.Id AS IdReunie, elx.Id AS IdGardee FROM ({Societes}) AS c JOIN ({ReglesPersonnes.Elues}) AS elx ON elx.Siren = c.Siren JOIN dbo.ENTREPRISE AS enx ON enx.ENTRP_ID_RPRTR = elx.Id " +
            $"WHERE enx.ENTRP_CIVILITE = 'PM' AND {ReglesDirigeants.MemeNom("enx.ENTRP_DESIGNATION", "c.Nom")}", "le SIREN valide et le nom d'une entreprise du greffe") { TableV2Gardee = "ENTREPRISE" },
        new($"SELECT c.Id AS IdReunie, pre.Id AS IdGardee FROM ({Societes}) AS c JOIN ({ReglesDirigeants.Premieres}) AS pre ON pre.Siren = c.Siren JOIN dbo.DIRIGEANT_PM AS pmg ON pmg.DRGPM_ID_DRGNT = pre.Id " +
            $"WHERE {ReglesDirigeants.MemeNom("pmg.DRGPM_DENOMINATION_USAGE", "c.Nom")}", "le SIREN valide et le nom d'une societe dirigeante") { TableV2Gardee = "DIRIGEANT" },
    ];

    private static TableImport PersonnesVisees => ReglesPersonnes.Regle("rcs.Personne", Entreprise, new OrigineV2(Entreprise, CleEntreprise,
        [new("", "Nature", Conversion.Constante("Morale")), new("", "EstEntreprise", SansFiche)]) { EstComplement = true, Reunions = DejaConnues });

    private static TableImport IdentitesVisees => ReglesPersonnes.Regle("rcs.Identite", Entreprise, new OrigineV2(Entreprise, CleEntreprise,
        [
            new(CleEntreprise, "IdPersonne"), De("EstCourante", "le nom courant de sa personne, sauf si elle etait deja connue", "CAST(CASE WHEN reu.IdReunie IS NULL THEN 1 ELSE 0 END AS bit)"),
            new("CFNET_DENOMINATION", "Denomination"), new(SirenEntreprise, "SirenDeclare", Conversion.VideEnNull),
        ]) { EstComplement = true, Jointure = $"LEFT JOIN ({string.Join(" UNION ALL ", DejaConnues.Select(r => r.SourceV2))}) AS reu ON reu.IdReunie = {CleEntreprise}" },
        ("IdPersonne", Entreprise));

    private static TableImport LesEntreprises => ReglesPersonnes.Regle("rcs.InterdictionEntreprise", null, new OrigineV2(Entreprise, CleEntreprise,
        [
            new(CleEntreprise, "Id"), new("CFNET_ID_CFNIG", "IdInterdictionGerer"), De("IdIdentite", "son nom : l'identite de meme numero V2", CleEntreprise), new("CFNET_ADRESSE", "Adresse"),
            new("CFNET_CODE_POSTAL", "CodePostal"), new("CFNET_VILLE", "Ville"), new("CFNET_PAYS", "Pays"),
        ]), ("IdInterdictionGerer", null), ("IdIdentite", Entreprise));
}

/// <summary>CE QUE LE CODE LIT DU CASIER, sous les noms de RIG v2 (un SQL de RIG v2 range en donnee, <see cref="Inscrits"/> dit pourquoi). L'import, lui, ecrit les tables (<see cref="ReglesCasier"/>).</summary>
public static class Casiers
{
    internal static readonly CodePorte[]
        Pays = [new("CASIER_JUDICIAIRE", "CSRJD_PAYS", "CSRJD_PAYS <> ''")], Nationalites = [new("CASIER_JUDICIAIRE", "CSRJD_NATIONALITE", "CSRJD_NATIONALITE <> ''")],
        Civilites = [new("CASIER_JUDICIAIRE_FNIG", "CFNIG_CIVILITE", "CFNIG_CIVILITE <> ''")];

    internal static readonly Registre.Table[] Listes =
    [
        new("CODE_REJET", "MotifRejetCasier", "R_CODEREJET_VALEUR",
            [("R_CODEREJET_VALEUR", "Code"), ("R_CODEREJET_LIBELLE_ECRAN", "Libelle"), ("R_CODEREJET_ABREGE_EDIT", "LibelleAbrege"), ("R_CODEREJET_SIMPLIFIE_EDIT", "LibelleEdition"), ("R_CODEREJET_DEVELOPPE_EDIT", "LibelleDeveloppe"), ("R_CODEREJET_UTILISABLE_SAISIE", "EstActif")])
        {
            EstListe = true,
            Ecartees = EcartsDeListe.Ecarter("R_CODEREJET_",
                (EcartsDeListe.AncienCode, "ISO SYNONYME AMITEL AGORA GAGI PARIS"),
                (EcartsDeListe.AideSaisie, "REC_FREQEXPERT REC_AUTH REC_STOP REC_NIV EMI_FREQEXPERT EMI_AUTH EMI_STOP AIDE_LIGNE CONSIGNES NATURE_DILIGENCE"),
                (EcartsDeListe.FormeEdition, "EXHAUSTIF_EDIT"),
                (EcartsDeListe.Suivi, "DATE_CREATION AUTEUR_CREATION DATE_MODIF AUTEUR_MODIF DATE_DESACTIVATION ETAT")),
        },
    ];

    private static (string, string)[] Sous(string prefixe, params (string V2, string V3)[] colonnes) => [.. colonnes.Select(c => (prefixe + c.V2, c.V3))];

    public static readonly Registre.Table
        Demande = new("CASIER_JUDICIAIRE", "DemandeCasierNommee", "CSRJD_ID_CSRJD", Sous("CSRJD_",
        [
            ("ID_CSRJD", "Id"), ("ID_ACTRC", "IdAction"), ("ID_EVNPR", "IdEvenement"), ("ID_ADRBS", "IdAdresse"), ("ID_UTLST", "IdCompte"), ("NUM_ORDRE", "Ordre"), ("SEXE", "Sexe"), ("PATRONYME", "Patronyme"),
            ("PRENOMS_ETAT_CIVIL", "Prenoms"), ("NOM_USAGE", "NomUsage"), ("DATE_NAISSANCE", "DateNaissance"), ("DATE_NAISSANCE_NC", "NaissanceNonControlee"), ("LIEU_NAISSANCE", "LieuNaissance"),
            ("DEPARTEMENT_NAISS", "DepartementNaissance"), ("ARROND_NAISSANCE", "ArrondissementNaissance"), ("PAYS", "PaysNaissance"), ("NATIONALITE", "Nationalite"), ("COM_INSEE", "CommuneNaissance"),
            ("NOM_PERE", "NomPere"), ("PRENOMS_PERE", "PrenomsPere"), ("NOM_MERE", "NomMere"), ("PRENOMS_MERE", "PrenomsMere"), ("ENVOI_CJN", "EnvoyeeLe"), ("RETOUR_CJN", "RecueLe"),
            ("DATE_RECEP_REJET", "RejeteeLe"), ("CODE_REJET", "CodesRejet"), ("LIBELLE_REJET", "LibelleRejet"), ("ID_TRANSMISSION", "NumeroTransmission"), ("ETAT_CJN", "Etat"), ("NUMERO_SOURCE", "NumeroSource"), ("NUM_CHRONO", "Numero"), ("DATE_HEURE_CREATION", "CreeLe"),
            ("CODE_MOTIF", "Registre"), ("ID_FNIG", "NumeroFnig"), ("ETAT_FNIG", "EtatFnig"),
        ])) { Rendues = new() { ["CSRJD_ID_UTLST"] = "(SELECT cpt.IdV2 FROM soc.Compte AS cpt WHERE cpt.Id = f.IdCompte)" } },
        Interdiction = new("CASIER_JUDICIAIRE_FNIG", "InterdictionGererNommee", "CFNIG_ID_CFNIG", Sous("CFNIG_",
        [
            ("ID_CFNIG", "Id"), ("ID_CSRJD", "IdDemandeCasier"), ("DATE_CREATION", "CreeLe"), ("DATE_JUGEMENT", "DateJugement"), ("TYPE_PROHIBITION", "TypeProhibition"),
            ("DATE_DEBUT_INTERDICTION", "DateDebut"), ("DATE_FIN_INTERDICTION", "DateFin"), ("SANCTION", "Sanction"), ("RAISON_ANNULATION", "RaisonAnnulation"), ("CIVILITE", "Civilite"), ("NOM", "Patronyme"),
            ("NOM_USAGE", "NomUsage"), ("PRENOM", "Prenoms"), ("DATE_NAISSANCE", "DateNaissance"), ("LIEU_NAISSANCE", "LieuNaissance"), ("PAYS_NAISSANCE", "PaysNaissance"), ("NATIONALITE", "Nationalite"),
            ("DATE_ENVOI", "EnvoyeeLe"), ("ID_FNIG", "NumeroFnig"), ("ETAT_FNIG", "Etat"), ("UTILISATEUR", "Utilisateur"), ("ERREUR_ENVOI_FNIG", "ErreurEnvoi"), ("TYPE_DEMANDE_FNIG", "TypeDemande"),
            ("ADRESSE", "Adresse"), ("SUITE_ADRESSE", "SuiteAdresse"), ("CODE_POSTAL", "CodePostal"), ("VILLE", "Ville"), ("PAYS", "Pays"), ("JURIDICTION", "Juridiction"), ("ID_UTLST", "IdCompte"),
        ])) { Rendues = new() { ["CFNIG_ID_UTLST"] = "(SELECT cpt.IdV2 FROM soc.Compte AS cpt WHERE cpt.Id = f.IdCompte)" } },
        Entreprise = new("CASIER_JUDICIAIRE_FNIG_ENTREPRISE", "InterdictionEntrepriseNommee", "CFNET_ID_CFNET", Sous("CFNET_",
            [("ID_CFNET", "Id"), ("ID_CFNIG", "IdInterdictionGerer"), ("DENOMINATION", "Denomination"), ("SIREN", "Siren"), ("ADRESSE", "Adresse"), ("CODE_POSTAL", "CodePostal"), ("VILLE", "Ville"), ("PAYS", "Pays")]));

    public static readonly IReadOnlyList<CarteTable> Tables = [.. Listes, Demande, Interdiction, Entreprise];
}
