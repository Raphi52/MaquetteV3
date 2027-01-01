namespace RigV3.Serveur.Import;

/// <summary>
/// LES CLIENTS ET LES PAYEURS (lot 23 du plan-ed72ac5b, 31/12/2026). Base/migrations/FAC-005 ; modele-cible.md § 4.10 ; explique en clair : docs/reconstruction/modele-v3/facturation.md.
/// Ces cartes disent ce que le code LIT (une vue, le nom et l'adresse a cote du compte) ; l'import ecrit les tables (<see cref="ReglesClients"/>, <see cref="ReglesPersonnesClients"/>).
/// Le mot de passe du compte web (CLIEN_MDP) ne passe pas : la V3 n'en garde aucun.
/// </summary>
public static class Clients
{
    public sealed record Table(string V2, string V3, string CleV2, (string V2, string V3)[] Colonnes) : CarteTable(V2, V3, CleV2, Colonnes)
    {
        public override string Schema => "fac";
    }

    public static readonly Table Groupe = new("CLIENT_GROUPE_REF", "GroupeClient", "R_CLIENTGROU_VALEUR",
    [
        ("R_CLIENTGROU_VALEUR", "Code"), ("R_CLIENTGROU_LIBELLE_ECRAN", "Libelle"), ("R_CLIENTGROU_ABREGE_EDIT", "LibelleAbrege"), ("R_CLIENTGROU_SIMPLIFIE_EDIT", "LibelleEdition"),
        ("R_CLIENTGROU_DEVELOPPE_EDIT", "LibelleDeveloppe"), ("R_CLIENTGROU_UTILISABLE_SAISIE", "EstActif"),
    ])
    {
        EstListe = true, HorsListe = new([new("CLIENT", "CLIEN_GROUPE", "CLIEN_GROUPE <> ''")]),
        Ecartees = EcartsDeListe.Ecarter("R_CLIENTGROU_",
            (EcartsDeListe.AncienCode, "ISO SYNONYME AMITEL AGORA GAGI PARIS"),
            (EcartsDeListe.AideSaisie, "REC_FREQEXPERT REC_AUTH REC_STOP REC_NIV EMI_FREQEXPERT EMI_AUTH EMI_STOP AIDE_LIGNE CONSIGNE TEXTES_LEGAUX"),
            (EcartsDeListe.FormeEdition, "EXHAUSTIF_EDIT"), (EcartsDeListe.Suivi, "DATE_CREATION AUTEUR_CREATION DATE_MODIF AUTEUR_MODIF DATE_DESACTIVATION ETAT")),
    };

    public static readonly Table Compte = new("CLIENT", "ClientNomme", "CLIEN_ID_CLIEN",
    [
        ("CLIEN_ID_CLIEN", "Id"), ("CLIEN_ABREGE", "Abrege"), ("CLIEN_CIVILITE", "Civilite"), ("CLIEN_NOM", "Nom"), ("CLIEN_PRENOM", "Prenom"), ("CLIEN_SIREN", "Siren"),
        ("CLIEN_DATE_NAISSANCE", "DateNaissance"), ("CLIEN_NUMERO_COMPTE", "NumeroCompte"), ("CLIEN_COMPTE_COLLECTIF", "CompteCollectif"), ("CLIEN_TYPE", "Type"), ("CLIEN_STATUT", "Statut"),
        ("CLIEN_GROUPE", "Groupe"), ("CLIEN_MODE_PAIEMENT", "ModePaiement"), ("CLIEN_SEUIL_COMPTE", "SeuilCompte"), ("CLIEN_MONTANT_REPORT", "MontantReport"), ("CLIEN_DATE_REPORT", "DateReport"),
        ("CLIEN_ASSUJETTI_TVA", "AssujettiTva"), ("CLIEN_RELEVE_FACTURE", "ReleveFacture"), ("CLIEN_IS_COMPTE_PC", "EstComptePc"), ("CLIEN_IS_COMPTE_WEB", "EstCompteWeb"), ("CLIEN_EMAIL", "Email"),
        ("CLIEN_TELEPHONE", "Telephone"), ("CLIEN_TELEPHONE_PORTABLE", "TelephonePortable"), ("CLIEN_FAX", "Fax"), ("CLIEN_SIRET", "Siret"), ("CLIEN_TVA_INTRA", "TvaIntracommunautaire"),
        ("CLIEN_CODE_GREFFE", "CodeGreffe"), ("CLIEN_ETAT_EDI", "EtatEdi"), ("CLIEN_NUM_EDI", "NumeroEdi"), ("CLIEN_DATE_EDI", "DateEdi"), ("CLIEN_BLOC_NOTES", "BlocNotes"),
        ("CLIEN_DATE_DERNIERE_MODIF", "DateDerniereModification"), ("CLIEN_ID_UTLST", "IdCompteRattachement"),
    ]);

    public static readonly Table Adresse = new("CLIENT_ADRESSE", "AdresseDeClient", "CLIAD_ID_CLIAD",
    [
        ("CLIAD_ID_CLIAD", "Id"), ("CLIAD_ID_CLIEN", "IdClient"), ("CLIAD_LIGNE_ADRESSE", "LigneAdresse"), ("CLIAD_SUITE_ADRESSE", "SuiteAdresse"), ("CLIAD_CODE_POSTAL", "CodePostal"),
        ("CLIAD_LOCALITE_POSTALE", "Localite"), ("CLIAD_PAYS", "Pays"), ("CLIAD_ADRESSE_PAR_DEFAUT", "ParDefaut"), ("CLIAD_TYPE_ADRESSE", "TypeAdresse"), ("CLIAD_ID_ADRBS", "IdAdresse"),
    ]);

    public static readonly Table Contact = new("CLIENT_CONTACT", "ClientContact", "CLICO_ID_CLICO",
    [
        ("CLICO_ID_CLICO", "Id"), ("CLICO_ID_CLIEN", "IdClient"), ("CLICO_NOM", "Nom"), ("CLICO_PRENOM", "Prenom"), ("CLICO_FONCTION", "Fonction"), ("CLICO_SERVICE", "Service"),
        ("CLICO_TELEPHONE", "Telephone"), ("CLICO_PORTABLE", "Portable"), ("CLICO_FAX", "Fax"), ("CLICO_EMAIL", "Email"),
    ])
    { Liens = ["IdClient"] };

    public static readonly Table Solde = new("CLIENT_SOLDE", "SoldeClient", "CLISO_ID_CLISO",
        [("CLISO_ID_CLISO", "Id"), ("CLISO_ID_CLIEN", "IdClient"), ("CLISO_DATE_SOLDE", "DateSolde"), ("CLISO_MONTANT", "Montant"), ("CLISO_ID_UTLST", "IdCompte")])
    {
        Liens = ["IdClient", "IdCompte"], Sommes = ["Montant"], Jointure = AgentConnu("CLISO_ID_UTLST"),
        Conversions = new() { ["CLISO_DATE_SOLDE"] = Conversion.JourSeul, ["CLISO_ID_UTLST"] = SiConnu("agt", "l'agent, si RIG v2 l'a encore (0 : un traitement)") },
    };

    public static readonly Table Payeur = new("PAYEUR", "PayeurNomme", "PYEUR_ID_PYEUR",
    [
        ("PYEUR_ID_PYEUR", "Id"), ("PYEUR_ID_CLIEN", "IdClient"), ("PYEUR_ABREGE", "Abrege"), ("PYEUR_LIBELLE", "Libelle"), ("PYEUR_LIGNE_ADRESSE", "LigneAdresse"), ("PYEUR_SUITE_ADRESSE", "SuiteAdresse"),
        ("PYEUR_CODE_POSTAL", "CodePostal"), ("PYEUR_LOCALITE_POSTALE", "Localite"), ("PYEUR_IS_PRINCIPAL", "EstPrincipal"), ("PYEUR_DATE_CREATION", "CreeLe"), ("PYEUR_ID_MNDPC", "IdMandataireJudiciaire"),
        ("PYEUR_EMAIL", "Courriel"), ("PYEUR_IS_ACTIF", "EstActif"),
    ]);

    public static readonly Table[] Tables = [Groupe, Compte, Adresse, Contact, Solde, Payeur];

    /// <summary>Un lien que RIG v2 garde vers une ligne qu'il n'a plus (sans cle etrangere : 156 clients de demandes et 118 clients de payeurs dans la copie de developpement) : vide.
    /// <paramref name="alias"/> : la table jointe, par <see cref="ClientConnu"/>, <see cref="PayeurConnu"/> ou <see cref="AgentConnu"/>.</summary>
    internal static Conversion SiConnu(string alias, string motif) => new(motif, $"CASE WHEN {alias}.Id IS NOT NULL THEN {{0}} END") { Vides = $"{alias}.Id IS NULL" };

    internal static Conversion LeClient => SiConnu("cli", "le client, si RIG v2 l'a encore");
    internal static Conversion LePayeur => SiConnu("pye", "le payeur, si RIG v2 l'a encore");
    internal static string ClientConnu(string colonne, string alias = "cli") => $"LEFT JOIN (SELECT clx.CLIEN_ID_CLIEN AS Id FROM dbo.CLIENT AS clx) AS {alias} ON {alias}.Id = {colonne}";
    internal static string PayeurConnu(string colonne) => $"LEFT JOIN (SELECT pyx.PYEUR_ID_PYEUR AS Id FROM dbo.PAYEUR AS pyx) AS pye ON pye.Id = {colonne}";
    internal static string AgentConnu(string colonne, string alias = "agt") => $"LEFT JOIN (SELECT utx.UTLST_ID_UTLST AS Id FROM dbo.UTILISATEUR AS utx) AS {alias} ON {alias}.Id = {colonne}";
}

/// <summary>LE NOM ET L'ADRESSE de chaque client et de chaque payeur. Un client rejoint une societe deja connue sur deux preuves ensemble, le SIREN valide et le meme nom (la regle de toutes les
/// personnes) ; un payeur, que rien n'identifie que son libelle, a la sienne.</summary>
public sealed class ReglesPersonnesClients : IReglesImport
{
    public string Domaine => "rcs";

    private const string Client = "CLIENT", CleClient = "CLIEN_ID_CLIEN", Payeur = "PAYEUR", ClePayeur = "PYEUR_ID_PYEUR";

    public IEnumerable<TableImport> Tables =>
    [
        ReglesSuretes.Personne(Client, CleClient, $"CASE WHEN CLIEN_DATE_NAISSANCE IS NOT NULL THEN N'Physique' ELSE {ReglesSuretes.SelonCivilite("CLIEN_CIVILITE")} END", ClientsConnus),
        ReglesSuretes.Identite(Client, CleClient,
        [
            new("CLIEN_CIVILITE", "Civilite", Conversion.VideEnNull), new("CLIEN_NOM", "Denomination"), new("CLIEN_PRENOM", "Prenom"), new("CLIEN_SIREN", "SirenDeclare"), new("CLIEN_DATE_NAISSANCE", "DateNaissance"),
        ], ClientsConnus),
        ReglesPersonnes.AdressesDesClients,
        ReglesSuretes.Personne(Payeur, ClePayeur, "N'Morale'", []),
        ReglesSuretes.Identite(Payeur, ClePayeur, [new("PYEUR_LIBELLE", "Denomination")], []),
        ReglesPersonnes.AdressesEcrites(Payeur, ClePayeur, "PYEUR_LIGNE_ADRESSE", "PYEUR_SUITE_ADRESSE", "PYEUR_CODE_POSTAL", "PYEUR_LOCALITE_POSTALE", ReglesClients.AdresseDePayeur),
    ];

    private static readonly Reunion[] ClientsConnus = ReglesSuretes.MemeSociete("SELECT CLIEN_ID_CLIEN AS Id, CLIEN_SIREN AS Siren, CLIEN_NOM AS Nom FROM dbo.CLIENT WHERE CLIEN_SIREN <> ''");
}

public sealed class ReglesClients : IReglesImport
{
    public string Domaine => "fac";

    internal const string AdresseDePayeur = "CONCAT(PYEUR_LIGNE_ADRESSE, PYEUR_SUITE_ADRESSE, PYEUR_CODE_POSTAL, PYEUR_LOCALITE_POSTALE) <> ''";

    public IEnumerable<TableImport> Tables => [Clients.Groupe.Regle(), LesComptes, LesAdresses, Clients.Contact.Regle(), Clients.Solde.Regle(), LesPayeurs];

    private static readonly Conversion Non = new("non quand RIG v2 ne le dit pas", "ISNULL({0}, 0)");

    private static ColonneReprise SonNom(string cle) => new("", "IdIdentite", new Conversion("son nom : l'identite de meme numero V2", cle));

    private static TableImport LesComptes => ReglesPersonnes.Regle("fac.Client", null, new OrigineV2("CLIENT", "CLIEN_ID_CLIEN",
        [
            new("CLIEN_ID_CLIEN", "Id"), new("CLIEN_ABREGE", "Abrege"), SonNom("CLIEN_ID_CLIEN"), new("CLIEN_NUMERO_COMPTE", "NumeroCompte"), new("CLIEN_COMPTE_COLLECTIF", "CompteCollectif"),
            new("CLIEN_TYPE", "TypeClient"), new("CLIEN_STATUT", "Statut"), new("CLIEN_GROUPE", "GroupeClient", Conversion.VideEnNull), new("CLIEN_MODE_PAIEMENT", "ModePaiement", Conversion.VideEnNull),
            new("CLIEN_SEUIL_COMPTE", "SeuilCompte"), new("CLIEN_MONTANT_REPORT", "MontantReport"), new("CLIEN_DATE_REPORT", "DateReport", Conversion.JourSeul),
            new("CLIEN_ASSUJETTI_TVA", "EstAssujettiTva", Non), new("CLIEN_RELEVE_FACTURE", "AvecReleveFacture", Non), new("CLIEN_IS_COMPTE_PC", "EstComptePc"), new("CLIEN_IS_COMPTE_WEB", "EstCompteWeb"),
            new("CLIEN_EMAIL", "Courriel"), new("CLIEN_TELEPHONE", "Telephone"), new("CLIEN_TELEPHONE_PORTABLE", "TelephonePortable"), new("CLIEN_FAX", "Fax"), new("CLIEN_SIRET", "Siret"),
            new("CLIEN_TVA_INTRA", "TvaIntracommunautaire"), new("CLIEN_CODE_GREFFE", "CodeGreffe"), new("CLIEN_ETAT_EDI", "EtatEdi"), new("CLIEN_NUM_EDI", "NumeroEdi"), new("CLIEN_DATE_EDI", "DateEdi"),
            new("CLIEN_BLOC_NOTES", "BlocNotes"), new("CLIEN_DATE_DERNIERE_MODIF", "ModifieLe"), new("CLIEN_ID_UTLST", "IdCompte", Clients.SiConnu("agt", "l'agent, si RIG v2 l'a encore")),
            new("", "EstDoublon", new Conversion("un autre client, plus ancien, porte deja son code abrege", "CAST(CASE WHEN pre.Premier < CLIEN_ID_CLIEN THEN 1 ELSE 0 END AS bit)")),
        ])
        {
            Jointure = Clients.AgentConnu("CLIEN_ID_UTLST") +
                " LEFT JOIN (SELECT dbl.CLIEN_ABREGE AS Abrege, MIN(dbl.CLIEN_ID_CLIEN) AS Premier FROM dbo.CLIENT AS dbl GROUP BY dbl.CLIEN_ABREGE) AS pre ON pre.Abrege = CLIEN_ABREGE",
            ColonnesEcartees = [new("CLIEN_MDP", "le mot de passe du compte web : la V3 n'en garde aucun (SOC-001 CA08)", ColonneEcartee.Toutes)],
        },
        ("IdIdentite", "CLIENT"), ("GroupeClient", null), ("ModePaiement", null), ("IdCompte", null)) with
        {
            Sommes = [new("SeuilCompte", "SELECT SUM(CLIEN_SEUIL_COMPTE) FROM dbo.CLIENT"), new("MontantReport", "SELECT SUM(CLIEN_MONTANT_REPORT) FROM dbo.CLIENT")],
        };

    /// <summary>L'adresse d'un client est la ligne de rcs.Adresse que <see cref="ReglesPersonnes.AdressesDesClients"/> a ecrite pour lui, ou l'adresse partagee a laquelle elle l'a reunie.</summary>
    private static TableImport LesAdresses => ReglesPersonnes.Regle("fac.ClientAdresse", null, new OrigineV2("CLIENT_ADRESSE", "CLIAD_ID_CLIAD",
        [
            new("CLIAD_ID_CLIAD", "Id"), new("CLIAD_ID_CLIEN", "IdClient"), new("", "IdAdresse", new Conversion("son adresse, telle que le client l'ecrit", "CLIAD_ID_CLIAD")),
            new("CLIAD_TYPE_ADRESSE", "TypeAdresse"), new("CLIAD_ADRESSE_PAR_DEFAUT", "EstParDefaut"),
        ])
        { ColonnesEcartees = EcartsDeListe.Ecarter("CLIAD_", ("l'adresse partagee : reprise quand elle dit la meme chose que le texte du client, qui fait foi", "ID_ADRBS")) },
        ("IdClient", null), ("IdAdresse", "CLIENT_ADRESSE"));

    private static TableImport LesPayeurs => ReglesPersonnes.Regle("fac.Payeur", null, new OrigineV2("PAYEUR", "PYEUR_ID_PYEUR",
        [
            new("PYEUR_ID_PYEUR", "Id"), new("PYEUR_ID_CLIEN", "IdClient", Clients.LeClient), new("PYEUR_ABREGE", "Abrege"), SonNom("PYEUR_ID_PYEUR"),
            new("", "IdAdresse", new Conversion("son adresse, ecrite sur sa ligne (rcs.Adresse)", $"CASE WHEN {AdresseDePayeur} THEN PYEUR_ID_PYEUR END")),
            new("PYEUR_ID_MNDPC", "IdMandataireJudiciaire"), new("PYEUR_EMAIL", "Courriel"), new("PYEUR_IS_PRINCIPAL", "EstPrincipal"), new("PYEUR_IS_ACTIF", "EstActif"), new("PYEUR_DATE_CREATION", "CreeLe"),
        ])
        { Jointure = Clients.ClientConnu("PYEUR_ID_CLIEN") },
        ("IdClient", null), ("IdIdentite", "PAYEUR"), ("IdAdresse", "PAYEUR"), ("IdMandataireJudiciaire", null));
}
