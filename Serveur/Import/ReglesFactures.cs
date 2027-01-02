namespace RigV3.Serveur.Import;

/// <summary>
/// LES FACTURES ET LES ENCAISSEMENTS (lot 7 du plan-ed72ac5b, 31/12/2026). Base/migrations/FAC-006 et FAC-007 ; modele-cible.md § 4.11 ; explique en clair : docs/reconstruction/modele-v3/facturation.md.
/// Une facture se designe partout par son numero (fac.Facture.NumeroFacture), jamais par son Id. Le controle compare au centime, en plus de chaque valeur, la somme des lignes de chaque facture, des
/// ventilations de chaque encaissement, et des factures et encaissements de chaque exercice (<see cref="CarteTable.SommesParGroupe"/>).
/// </summary>
public static class Factures
{
    public sealed record Table(string V2, string V3, string CleV2, (string V2, string V3)[] Colonnes) : CarteTable(V2, V3, CleV2, Colonnes)
    {
        public override string Schema => "fac";
    }

    private const string SansLecteur = "aucun ecran ni document ne la lit, dans RIG v2 comme dans la V3", LienDuTresor = "TPG_ORDONNANCE", LienDuMemoire = "OTIJ_LIGNE";

    private static Conversion LAgent => Clients.SiConnu("agt", "l'agent, si RIG v2 l'a encore");
    private static Conversion LAutreAgent => Clients.SiConnu("ann", "l'agent qui annule, si RIG v2 l'a encore");
    private static Conversion LAffaire => Clients.SiConnu("aff", "l'affaire, si RIG v2 l'a encore");
    private static Conversion NonSansReponse => new("non quand RIG v2 ne le dit pas", "ISNULL({0}, 0)");
    private static string Agent(string colonne) => Clients.AgentConnu(colonne);
    private static string AutreAgent(string colonne) => Clients.AgentConnu(colonne, "ann");
    private static string AffaireConnue(string colonne) => Connu("aff", "AFFAIRE", "AFFRE_ID_AFFRE", colonne);

    /// <summary>La ligne visee, si RIG v2 l'a encore (aucune cle etrangere chez lui).</summary>
    private static string Connu(string alias, string table, string cle, string colonne) => $"LEFT JOIN (SELECT {alias}x.{cle} AS Id FROM dbo.{table} AS {alias}x) AS {alias} ON {alias}.Id = {colonne}";

    /// <summary>L'exercice comptable d'une date ; hors de tout exercice, son annee.</summary>
    private static SommeParGroupe ParExercice(string dateV2, string dateV3) => new("MontantTtc", "exercice",
        $"ISNULL((SELECT MIN(xer.CEXER_CODE_EXERCICE) FROM dbo.COMPTA_EXERCICE AS xer WHERE {dateV2} >= CAST(xer.CEXER_DATE_OUVERTURE AS date) AND {dateV2} < DATEADD(DAY, 1, CAST(xer.CEXER_DATE_CLOTURE AS date))), CONCAT('annee ', YEAR({dateV2})))",
        $"ISNULL((SELECT MIN(xer.Code) FROM fac.ExerciceComptable AS xer WHERE e.{dateV3} >= xer.DateOuverture AND e.{dateV3} < DATEADD(DAY, 1, xer.DateCloture)), CONCAT(N'annee ', YEAR(e.{dateV3})))");

    /// <summary>Les pays que portent les factures (13 factures de RIG_DEV en ont un que la liste n'a pas).</summary>
    internal static readonly CodePorte[] Pays = [new("FACTURE", "FACTU_PAYS_FACTURATION", "FACTU_PAYS_FACTURATION <> ''")];

    public static readonly Table Facture = new("FACTURE", "Facture", "FACTU_NUMERO_FACTURE",
    [
        ("FACTU_NUMERO_FACTURE", "NumeroFacture"), ("FACTU_TYPE_PIECE", "TypePiece"), ("FACTU_DATE_CREATION", "DateFacture"), ("FACTU_NUM_DEMANDE", "NumeroDemande"), ("FACTU_ID_CLIEN", "IdClient"),
        ("FACTU_ID_PYEUR", "IdPayeur"), ("FACTU_MONTANT_TTC", "MontantTtc"), ("FACTU_MONTANT_TVA", "MontantTva"), ("FACTU_DESIGNATION_FACTURATION", "NomFacturation"),
        ("FACTU_LIGNE_ADRESSE_FACTURATION", "LigneAdresse"), ("FACTU_SUITE_ADRESSE_FACTURATION", "SuiteAdresse"), ("FACTU_CODE_POSTAL_FACTURATION", "CodePostal"),
        ("FACTU_LOCALITE_POSTALE_FACTURATION", "Localite"), ("FACTU_PAYS_FACTURATION", "Pays"), ("FACTU_ID_ADRBS", "IdAdresse"), ("FACTU_REFERENCES_CLIENT", "ReferenceClient"),
        ("FACTU_ALATTENTION", "AttentionClient"), ("FACTU_COMMENTAIRE", "Commentaire"), ("FACTU_CLIEN_SIREN", "SirenClient"), ("FACTU_CLIEN_SIRET", "SiretClient"), ("FACTU_CLIEN_TVA_INTRA", "TvaClient"),
        ("FACTU_NIVEAU_RELANCE", "NiveauRelance"), ("FACTU_DATE_COMPTABILISATION", "DateComptabilisation"), ("FACTU_DATE_DEMANDE_TPG", "DateDemandeTresor"), ("FACTU_NUMERO_GED_DONNEES_XML", "NumeroDocument"),
        ("FACTU_ID_UTLST", "IdCompte"), ("FACTU_SIGN_ELEC", "SignatureV2"), ("FACTU_SIGN_SEQ", "RangSignatureV2"),
    ])
    {
        ColonnesRecentes = ["FACTU_TYPE_PIECE"],     // RIG_DEV la porte depuis le 21/12/2026 ; avant elle, toute piece est une facture (la valeur par defaut)
        Liens = ["IdClient", "IdPayeur", "Pays", "IdAdresse", "IdCompte"], Visees = new() { ["IdAdresse"] = "ADRESSE_BASE" }, Numeros = ["NumeroFacture"], Sommes = ["MontantTtc", "MontantTva"],
        SommesParGroupe = [ParExercice("FACTU_DATE_CREATION", "DateFacture")],
        Jointure = $"{Clients.PayeurConnu("FACTU_ID_PYEUR")} {Agent("FACTU_ID_UTLST")} {Connu("adr", "ADRESSE_BASE", "ADRBS_ID_ADRBS", "FACTU_ID_ADRBS")}",
        Conversions = new()
        {
            ["FACTU_ID_PYEUR"] = Clients.LePayeur, ["FACTU_ID_UTLST"] = LAgent, ["FACTU_PAYS_FACTURATION"] = Conversion.VideEnNull, ["FACTU_ID_ADRBS"] = Clients.SiConnu("adr", "l'adresse, si RIG v2 l'a encore"),
        },
        Ecartees = [new("FACTU_EDITEE", SansLecteur, ColonneEcartee.Toutes), new("FACTU_ENCOURS", SansLecteur), new("FACTU_DOMAINE_FACTURE", SansLecteur)],
    };

    public static readonly Table Ligne = new("ARTICLE_UTILISE", "LigneFacture", "ARTUT_ID_ARTUT",
    [
        ("ARTUT_ID_ARTUT", "Id"), ("ARTUT_NUMERO_FACTURE", "NumeroFacture"), ("ARTUT_NUM_DEMANDE", "NumeroDemande"), ("ARTUT_ID_AFFRE", "IdAffaire"), ("ARTUT_ID_CLIEN", "IdClient"), ("ARTUT_ID_INSTN", "IdInstance"),
        ("ARTUT_CODE_ARTICLE", "CodeArticle"), ("ARTUT_LIBELLE", "Libelle"), ("ARTUT_COMMENTAIRE", "Commentaire"), ("ARTUT_QUANTITE", "Quantite"), ("ARTUT_PRIX_UHT", "PrixUnitaire"),
        ("ARTUT_TAUX_TVA", "TauxTva"), ("ARTUT_MONTANT_TTC", "MontantTtc"), ("ARTUT_MONTANT_INPI", "MontantInpi"), ("ARTUT_MONTANT_BODACC", "MontantBodacc"), ("ARTUT_MONTANT_AUTRE", "MontantAutre"),
        ("ARTUT_MONTANT_GREFFE_HR", "MontantHorsRessort"), ("ARTUT_PROVISIONNEL", "EstProvisionnelle"), ("ARTUT_DATE_TVA", "DateTva"), ("ARTUT_ID_TITRE_LIE", "IdLigneLiee"), ("ARTUT_DATE_CREATION", "CreeLe"),
        ("ARTUT_ID_UTLST", "IdCompte"),
    ])
    {
        Liens = ["NumeroFacture", "IdAffaire", "IdClient", "IdInstance", "IdLigneLiee", "IdCompte"], Sommes = ["PrixUnitaire", "MontantTtc", "MontantInpi", "MontantBodacc", "MontantAutre", "MontantHorsRessort"],
        SommesParGroupe = [new("MontantTtc", "facture", "NULLIF(ARTUT_NUMERO_FACTURE, '')", "e.NumeroFacture")],
        Jointure = $"{Agent("ARTUT_ID_UTLST")} {Connu("ins", "INSTANCE", "INSTN_ID_INSTN", "ARTUT_ID_INSTN")}",
        Conversions = new()
        {
            ["ARTUT_NUMERO_FACTURE"] = Conversion.VideEnNull, ["ARTUT_TAUX_TVA"] = Conversion.EnType("decimal(5,2)"), ["ARTUT_PROVISIONNEL"] = NonSansReponse, ["ARTUT_ID_UTLST"] = LAgent,
            ["ARTUT_ID_INSTN"] = Clients.SiConnu("ins", "l'instance, si RIG v2 l'a encore"),
        },
        Ecartees = [new("ARTUT_NATURE", SansLecteur + " (toujours 0)", "{0} IN ('0', '')"), new("ARTUT_MONTANT_HUISSIER", SansLecteur, "{0} = 0"), new("ARTUT_MONTANT_JOURNAL", SansLecteur, "{0} = 0"), new("ARTUT_ID_PRCLL", SansLecteur)],
        Jointes = [new("ARTICLE_UTILISE_CHARGE", "ARTUC_ID_ARTUC", "ARTUC_ID_ARTUT = ARTUT_ID_ARTUT")
            { Ecartees = [new("ARTUC_ID_ARTUC", SansLecteur), new("ARTUC_ID_ARTUT", SansLecteur), new("ARTUC_TEXTE", SansLecteur), new("ARTUC_MT_HT", SansLecteur)] }],
    };

    public static readonly Table Avoir = new("FACTURE_AVOIR", "FactureAvoir", "FACAV_ID_FACAV",
        [("FACAV_ID_FACAV", "Id"), ("FACAV_NUMERO_FACTURE", "NumeroFacture"), ("FACAV_NUMERO_AVOIR", "NumeroAvoir"), ("FACAV_MONTANT_TTC", "MontantTtc"), ("FACAV_DATE_CREATION", "CreeLe"), ("FACAV_ID_UTLST", "IdCompte")])
    { EstRecente = true, Liens = ["NumeroFacture", "NumeroAvoir", "IdCompte"], Sommes = ["MontantTtc"], Jointure = Agent("FACAV_ID_UTLST"), Conversions = new() { ["FACAV_ID_UTLST"] = LAgent } };

    public static readonly Table Entete = new("ENTETES_FACTURES_DUPLICATA", "EnteteFacture", "EFD_ID_EFD",
    [
        ("EFD_ID_EFD", "Id"), ("EFD_DATE_CREATION", "DateDebut"), ("EFD_GREFFE_ADR_COMPLETE", "AdresseComplete"), ("EFD_GREFFE_ADR_TITRE", "AdresseTitre"), ("EFD_COMPTA_TYPE_COMPTA", "TypeComptabilite"),
        ("EFD_GREFFE_TVA_INTRA", "TvaIntracommunautaire"), ("EFD_GREFFE_SIREN", "Siren"), ("EFD_GREFFE_SIRET", "Siret"),
    ]);

    public static readonly Table Encaissement = new("ENCAISSEMENT", "Encaissement", "ENCMT_ID_ENCMT",
    [
        ("ENCMT_ID_ENCMT", "Id"), ("ENCMT_DATE_ENCAISSEMENT", "DateEncaissement"), ("ENCMT_MONTANT", "Montant"), ("ENCMT_MODE_PAIEMENT", "ModePaiement"), ("ENCMT_NUMERO_TITRE", "NumeroTitre"),
        ("ENCMT_DESIGNATION_PAYEUR", "NomPayeur"), ("ENCMT_DESIGNATION_BANQUE", "NomBanque"), ("ENCMT_ID_BANQU", "IdBanque"), ("ENCMT_ID_ARRV", "IdArrivee"), ("ENCMT_REMIS", "NumeroRemise"),
        ("ENCMT_COMPTE_BANCAIRE_REMIS", "CompteBancaireRemis"), ("ENCMT_DATE_COMPTABILISATION", "DateComptabilisation"), ("ENCMT_DATE_TVA", "DateTva"), ("ENCMT_COMMENTAIRE", "Commentaire"),
        ("ENCMT_RECU_ID_ADRBS", "IdAdresseRecu"), ("ENCMT_ORIGINE", "Origine"), ("ENCMT_GUID", "Guid"), ("ENCMT_EXT_SOURCE", "SourceExterne"), ("ENCMT_EXT_ID", "IdExterne"), ("ENCMT_EXT_DATE", "DateExterne"),
        ("ENCMT_DATE_SAISIE", "SaisiLe"), ("ENCMT_ID_UTLST", "IdCompte"), ("ENCMT_SIGN_ELEC", "SignatureV2"), ("ENCMT_SIGN_SEQ", "RangSignatureV2"),
    ])
    {
        Liens = ["ModePaiement", "IdBanque", "IdArrivee", "IdAdresseRecu", "IdCompte"], Visees = new() { ["IdBanque"] = "BANQUE", ["IdAdresseRecu"] = "ADRESSE_BASE" }, Sommes = ["Montant"],
        SommesParGroupe = [ParExercice("ENCMT_DATE_ENCAISSEMENT", "DateEncaissement") with { Colonne = "Montant" }],
        Jointure = $"{Agent("ENCMT_ID_UTLST")} {Connu("adr", "ADRESSE_BASE", "ADRBS_ID_ADRBS", "ENCMT_RECU_ID_ADRBS")} {Connu("arr", "ARRIVEE", "ARRV_ID_ARRV", "ENCMT_ID_ARRV")}",
        Conversions = new()
        {
            ["ENCMT_ID_UTLST"] = LAgent, ["ENCMT_MODE_PAIEMENT"] = Conversion.VideEnNull, ["ENCMT_ID_ARRV"] = Clients.SiConnu("arr", "l'arrivee, si RIG v2 l'a encore"),
            ["ENCMT_RECU_ID_ADRBS"] = Clients.SiConnu("adr", "l'adresse du recu, si RIG v2 l'a encore (17 249 encaissements de RIG_DEV visent une adresse supprimee)"),
        },
    };

    public static readonly Table Ventilation = new("VENTILATION", "Ventilation", "VENTI_ID_VENTI",
    [
        ("VENTI_ID_VENTI", "Id"), ("VENTI_ID_ENCMT", "IdEncaissement"), ("VENTI_ID_AFFRE", "IdAffaire"), ("VENTI_ID_CLIEN", "IdClient"), ("VENTI_ID_PYEUR", "IdPayeur"), ("VENTI_MONTANT", "Montant"),
        ("VENTI_DATE_VENTILATION", "DateVentilation"), ("VENTI_DATE_DEMANDE_TPG", "DateDemandeTresor"),
    ])
    {
        Liens = ["IdEncaissement", "IdAffaire", "IdClient", "IdPayeur"], Sommes = ["Montant"], SommesParGroupe = [new("Montant", "encaissement", "VENTI_ID_ENCMT", "e.IdEncaissement")],
        Jointure = Clients.PayeurConnu("VENTI_ID_PYEUR"), Conversions = new() { ["VENTI_ID_PYEUR"] = Clients.LePayeur },
    };

    public static readonly Table Lettrage = new("LETTRAGE", "Lettrage", "LTTRG_ID_LTTRG",
    [
        ("LTTRG_ID_LTTRG", "Id"), ("LTTRG_NUMERO_FACTURE", "NumeroFacture"), ("LTTRG_ID_VENTI", "IdVentilation"), ("LTTRG_ID_AFFRE", "IdAffaire"), ("LTTRG_ID_CLIEN", "IdClient"), ("LTTRG_DATE", "DateLettrage"),
        ("LTTRG_MT_FACTURE", "MontantFacture"), ("LTTRG_MT_ENCAISSEMENT", "MontantEncaissement"),
        ("LTTRG_FACT_HT", "FactureHt"), ("LTTRG_FACT_TVA", "FactureTva"), ("LTTRG_FACT_BODACC", "FactureBodacc"), ("LTTRG_FACT_INPI", "FactureInpi"), ("LTTRG_FACT_AUTRE", "FactureAutre"),
        ("LTTRG_REGLE_HT", "RegleHt"), ("LTTRG_REGLE_TVA", "RegleTva"), ("LTTRG_REGLE_BODACC", "RegleBodacc"), ("LTTRG_REGLE_INPI", "RegleInpi"), ("LTTRG_REGLE_AUTRE", "RegleAutre"),
    ])
    {
        Liens = ["NumeroFacture", "IdVentilation", "IdAffaire", "IdClient"], Conversions = new() { ["LTTRG_NUMERO_FACTURE"] = Conversion.VideEnNull },
        Sommes = ["MontantFacture", "MontantEncaissement", "FactureHt", "FactureTva", "FactureBodacc", "FactureInpi", "FactureAutre", "RegleHt", "RegleTva", "RegleBodacc", "RegleInpi", "RegleAutre"],
    };

    public static readonly Table EmisRate = new("ENCAISSEMENT_EMIS_RATES", "EncaissementRejete", "ENCER_ID_ENCER",
    [
        ("ENCER_ID_ENCER", "Id"), ("ENCER_NUM_TITRE", "NumeroTitre"), ("ENCER_DATE_CREATION", "CreeLe"), ("ENCER_MONTANT", "Montant"), ("ENCER_RAISON_ECHEC", "Raison"), ("ENCER_ID_CLIENT", "IdClient"),
        ("ENCER_ID_AFFAIRE", "IdAffaire"), ("ENCER_ID_BANQUE", "IdBanque"), ("ENCER_ID_CLECR", "IdEcriture"),
    ])
    {
        EstUneSource = true, Filtre = "f.Sens = N'Emis'", Complements = [new("", "Sens", Conversion.Constante("Emis"))],
        Liens = ["IdClient", "IdAffaire", "IdBanque", "IdEcriture"], Visees = new() { ["IdBanque"] = "BANQUE" }, Sommes = ["Montant"],
        Jointure = $"{Clients.ClientConnu("ENCER_ID_CLIENT")} {AffaireConnue("ENCER_ID_AFFAIRE")} {Connu("ecr", "COMPTA_LIGNE_ECRITURE", "CLECR_ID_LIGNE_ECRITURE", "ENCER_ID_CLECR")}",
        Conversions = new()
        {
            ["ENCER_ID_CLIENT"] = Clients.LeClient, ["ENCER_ID_AFFAIRE"] = LAffaire, ["ENCER_ID_CLECR"] = Clients.SiConnu("ecr", "l'ecriture, si RIG v2 l'a encore"),
        },
    };

    public static readonly Table RecuRejete = new("ENCAISSEMENT_RECUS_REJETES", "EncaissementRejete", "ENCRR_ID_ENCRR",
    [
        ("ENCRR_NUM_TITRE", "NumeroTitre"), ("ENCRR_DATE_CREATION", "CreeLe"), ("ENCRR_DATE_ENCMT", "DateEncaissement"), ("ENCRR_MONTANT", "Montant"), ("ENCRR_RAISON_REJET", "Raison"),
        ("ENCRR_DESIGNATION_BANQUE", "NomBanque"), ("ENCRR_DESIGNATION_PAYEUR", "NomPayeur"), ("ENCRR_CLIENT", "NomClient"), ("ENCRR_CLIENT_ADRESSE", "AdresseClient"), ("ENCRR_CLIENT_EMAIL", "CourrielClient"),
    ])
    { EstUneSource = true, Filtre = "f.Sens = N'Recu'", Complements = [new("", "Sens", Conversion.Constante("Recu"))], Sommes = ["Montant"] };

    /// <summary>Le montant d'une provision, que RIG v2 garde en texte (« 1 234,56 »).</summary>
    private const string MontantEcrit = "TRY_CONVERT(decimal(19,4), REPLACE(REPLACE(REPLACE({0}, ' ', ''), CHAR(160), ''), ',', '.'))";

    public static readonly Table Provision = new("ENCAISSEMENT_REPRIS", "ProvisionReprise", "ENRPS_NUMERO_TITRE",
    [
        ("ENRPS_NUMERO_TITRE", "NumeroTitre"), ("ENRPS_LIBELLE", "Libelle"), ("ENRPS_MONTANT", "Montant"), ("ENRPS_DEVISE", "Devise"), ("ENRPS_NOM_DOSSIER", "NomDossier"), ("ENRPS_BANQUE", "NomBanque"),
        ("ENRPS_DATE", "DateProvision"), ("ENRPS_CONSOMMER", "EstConsommee"),
    ])
    {
        Sommes = ["Montant"],
        Conversions = new()
        {
            ["ENRPS_MONTANT"] = new("le montant ecrit en texte, en nombre", MontantEcrit) { Vides = "LTRIM(RTRIM({0})) = ''" }, ["ENRPS_CONSOMMER"] = Conversion.OuiNon, ["ENRPS_DATE"] = Conversion.JourSeul,
        },
    };

    /// <summary>Le reste de l'echange avec la banque, que rien ne lit : un objet JSON a leurs noms.</summary>
    private static readonly string[] DeLaBanque =
    [
        "GUID_TRSCT", "DATE_RETOUR_BANQUE", "MONTANT_RETOUR_BANQUE", "DATEVALMAX_RETOUR_BANQUE", "NUM_CB_BIN6_RETOUR_BANQUE", "TYPE_CARTE_RETOUR_BANQUE", "TYPE_PAIEMENT_RETOUR_BANQUE", "PAYS_CB_RETOUR_BANQUE",
        "HMAC_URL_ENCODE_RETOUR_BANQUE", "PAIEMENT_URL_BANQUE", "PAIEMENT_IDENTIFIANT", "PAIEMENT_SITE", "PAIEMENT_RANG", "PAIEMENT_IP_RETOUR", "JUSTIFICATIF_ENTETE", "JUSTIFICATIF_BODY", "NUM_EPAIEMENT", "NUM_DEMANDE",
        "DESTINATAIRE", "BLOC_ADRESSE", "URL_RETOUR_BANQUE_NATIVE",
    ];

    public static readonly Table PaiementEnLigne = new("TRANSACTION_BANQUE", "PaiementEnLigne", "TRSCT_ID_TRSCT",
    [
        ("TRSCT_ID_TRSCT", "Id"), ("TRSCT_RESULTAT_TRSCT", "Resultat"), ("TRSCT_DATE_TRSCT", "PayeLe"), ("TRSCT_MNTN_TRSCT", "Montant"), ("TRSCT_NUM_TRSCT", "NumeroTransaction"), ("TRSCT_ID_PAYBOX", "IdPaybox"),
        ("TRSCT_HEURE_RETOUR_BANQUE", "HeureRetour"), ("TRSCT_REFERENCE", "Reference"), ("TRSCT_NUMFACT_TRSCT", "NumeroPiece"), ("TRSCT_ADRESSE_EMAIL", "Courriel"), ("TRSCT_ENVOI_EMAIL", "EstEnvoyeParCourriel"),
        ("TRSCT_ID_ENCMT", "IdEncaissement"), ("TRSCT_ID_VENTI", "IdVentilation"), ("TRSCT_ID_DMND", "IdDemande"),
    ])
    {
        Liens = ["IdEncaissement", "IdVentilation", "IdDemande"], Sommes = ["Montant"],
        Jointure = $"{Connu("enc", "ENCAISSEMENT", "ENCMT_ID_ENCMT", "TRSCT_ID_ENCMT")} {Connu("ven", "VENTILATION", "VENTI_ID_VENTI", "TRSCT_ID_VENTI")} {Connu("dem", "DEMANDE", "DMND_ID_DMND", "TRSCT_ID_DMND")}",
        Conversions = new()
        {
            ["TRSCT_ENVOI_EMAIL"] = NonSansReponse, ["TRSCT_ID_ENCMT"] = Clients.SiConnu("enc", "l'encaissement, si RIG v2 l'a encore"), ["TRSCT_ID_VENTI"] = Clients.SiConnu("ven", "la ventilation, si RIG v2 l'a encore"),
            ["TRSCT_ID_DMND"] = Clients.SiConnu("dem", "la demande, si RIG v2 l'a encore"),
        },
        Complements = [new("", "ReponseBanque", new("le reste de l'echange, en un seul texte",
            $"NULLIF((SELECT {string.Join(", ", DeLaBanque.Select(c => $"NULLIF(RTRIM(TRSCT_{c}), '') AS {c}"))} FOR JSON PATH, WITHOUT_ARRAY_WRAPPER), '{{}}')"))],
        Ecartees = [.. DeLaBanque.Select(c => new ColonneEcartee("TRSCT_" + c, "dans ReponseBanque, avec le reste de l'echange que rien ne lit", ColonneEcartee.Toutes))],
    };

    public static readonly Table Relance = new("FIMP_RELANCE_FACTURE", "RelanceFacture", "FRLFA_ID_FRLFA",
    [
        ("FRLFA_ID_FRLFA", "Id"), ("FRLFA_NUMERO_FACTURE", "NumeroFacture"), ("FRLFA_NIVEAU", "Niveau"), ("FRLFA_ETAT", "Etat"), ("FRLFA_MODE_ENVOI", "ModeEnvoi"), ("FRLFA_DATE_RELANCE", "RelanceeLe"),
        ("FRLFA_ID_UTLST", "IdCompte"), ("FRLFA_NUM_DEMANDE", "NumeroDemande"), ("FRLFA_ID_DMNED", "IdEdition"), ("FRLFA_ID_CLIEN", "IdClient"), ("FRLFA_DESTINATAIRE_SUBSTITUE", "EstAutreDestinataire"),
        ("FRLFA_ID_INFDS", "IdDestinataire"), ("FRLFA_CIVILITE_DESTINATAIRE", "Civilite"), ("FRLFA_NOM_DESTINATAIRE", "Nom"), ("FRLFA_PRENOM_DESTINATAIRE", "Prenom"), ("FRLFA_EMAIL_DESTINATAIRE", "Courriel"),
        ("FRLFA_FACTURE_FRAIS", "NumeroFactureFrais"), ("FRLFA_FACTURE_AVOIR", "NumeroAvoir"), ("FRLFA_DATE_ANNULATION", "AnnuleeLe"), ("FRLFA_ID_UTLST_ANNULATION", "IdCompteAnnulation"),
    ])
    {
        Liens = ["NumeroFacture", "IdCompte", "IdClient", "NumeroFactureFrais", "NumeroAvoir", "IdCompteAnnulation"],
        Jointure = $"{Agent("FRLFA_ID_UTLST")} {AutreAgent("FRLFA_ID_UTLST_ANNULATION")} {Clients.ClientConnu("FRLFA_ID_CLIEN")}",
        Conversions = new()
        {
            ["FRLFA_ID_UTLST"] = LAgent, ["FRLFA_ID_UTLST_ANNULATION"] = LAutreAgent, ["FRLFA_ID_CLIEN"] = Clients.LeClient,
            ["FRLFA_FACTURE_FRAIS"] = Conversion.VideEnNull, ["FRLFA_FACTURE_AVOIR"] = Conversion.VideEnNull,
        },
    };

    public static readonly Table Frais = new("RECLAMATION_REFUS_A_FACTURER", "FraisAFacturer", "RRAFA_ID_RRAFA",
    [
        ("RRAFA_ID_RRAFA", "Id"), ("RRAFA_ID_DMND", "IdDemande"), ("RRAFA_ID_DSRCS", "IdDossier"), ("RRAFA_ID_EXRCC", "IdExercice"), ("RRAFA_CODE_PROSS", "CodeProcessus"), ("RRAFA_CODE_ETAT", "Etat"),
        ("RRAFA_MODE_ENVOI", "ModeEnvoi"), ("RRAFA_NUMERO_FACTURE", "NumeroFacture"), ("RRAFA_DATE_CREATION", "CreeLe"),
    ])
    {
        Liens = ["IdDemande", "IdDossier", "IdExercice", "NumeroFacture"], Visees = new() { ["IdDossier"] = LienImport.SelonLaLigne },
        Jointure = $"{Connu("dos", "DOSSIER_RCS", "DSSRC_ID_DSRCS", "RRAFA_ID_DSRCS")} {Connu("nin", "NON_INSCRIT", "NINSC_ID_NINSC", "RRAFA_ID_NINSC")} {Connu("exe", "EXERCICE", "EXRCC_ID_EXRCC", "RRAFA_ID_EXRCC")}",
        Conversions = new()
        {
            ["RRAFA_ID_DSRCS"] = Conversion.LUnOuLAutre(("DOSSIER_RCS", "dos.Id"), ("NON_INSCRIT", "nin.Id")) with { Vides = "dos.Id IS NULL AND nin.Id IS NULL" },
            ["RRAFA_ID_EXRCC"] = Clients.SiConnu("exe", "l'exercice, si RIG v2 l'a encore"), ["RRAFA_NUMERO_FACTURE"] = Conversion.VideEnNull, ["RRAFA_CODE_ETAT"] = Conversion.VideEnNull,
        },
        Ecartees = [new("RRAFA_ID_NINSC", "le non-inscrit est le dossier (IdDossier)", ColonneEcartee.Toutes)],
        Rendues = new()
        {
            ["RRAFA_ID_DSRCS"] = "(SELECT dos.Id FROM rcs.Dossier AS dos WHERE dos.Id = f.IdDossier AND dos.Genre = N'Rcs')",
            ["RRAFA_ID_NINSC"] = "(SELECT dos.NumeroNonInscrit FROM rcs.Dossier AS dos WHERE dos.Id = f.IdDossier)",
        },
    };

    public static readonly Table Reversement = new("INPI_REVERSEMENTS", "ReversementInpi", "INPIRV_ID_INPIRV",
    [
        ("INPIRV_ID_INPIRV", "Id"), ("INPIRV_ID_PAYMENT", "IdentifiantPaiement"), ("INPIRV_ID_ENCMT", "IdEncaissement"), ("INPIRV_ID_DMND", "IdDemande"), ("INPIRV_ID_UTLST", "IdCompte"),
        ("INPIRV_DATE_CREATION", "CreeLe"), ("INPIRV_DATE_EXTRACT_BEGIN", "DateDebut"), ("INPIRV_DATE_EXTRACT_END", "DateFin"), ("INPIRV_DATE_PRODUCED", "ProduitLe"), ("INPIRV_TRANSFERT_DATE", "DateTransfert"),
        ("INPIRV_NB_REVERSEMENTS", "NombreReversements"), ("INPIRV_NB_VENTILATIONS", "NombreVentilations"), ("INPIRV_MONTANT_VALIDATION", "MontantValide"), ("INPIRV_TOTAL_HANDLING_AMOUNT", "MontantTotal"),
        ("INPIRV_TOTAL_HANDLING_FEE", "MontantFrais"), ("INPIRV_TOTAL_HANDLING_TAX_FEE", "MontantTvaFrais"), ("INPIRV_ETAT_TRAITEMENT", "Etat"), ("INPIRV_DATE_TRAITEMENT", "TraiteLe"),
        ("INPIRV_COMMENTAIRES", "Commentaire"), ("INPIRV_FICHIER_XML", "Fichier"),
    ])
    {
        Liens = ["IdEncaissement", "IdDemande", "IdCompte"], Sommes = ["MontantValide", "MontantTotal", "MontantFrais", "MontantTvaFrais"],
        Jointure = Agent("INPIRV_ID_UTLST"), Conversions = new() { ["INPIRV_ID_UTLST"] = LAgent },
    };

    // ------------------------------------------------------------------------------------------------------------------------------------------- LE TRESOR PUBLIC

    private const string ParLaSomme = "la somme de ses lignes", DemandeDesOrdonnances = "TPG_DEMANDE_TRESOR", DemandeDuMemoire = "OTIJ_MEMOIRE";

    public static readonly Table DemandeTresor = new(DemandeDesOrdonnances, "DemandeTresor", "TPGDT_ID_TPGDT",
    [
        ("TPGDT_ID_TPGDT", "Id"), ("TPGDT_NUMERO_DEMANDE", "NumeroDemande"), ("TPGDT_ETAT", "Etat"), ("TPGDT_ID_DMND_MERE", "IdDemande"), ("TPGDT_DATE_VALIDATION", "ValideeLe"),
        ("TPGDT_ID_UTLST_VALIDATION", "IdCompteValidation"), ("TPGDT_DATE_TRANSMISSION", "TransmiseLe"), ("TPGDT_DATE_ANNULATION", "AnnuleeLe"), ("TPGDT_ID_UTLST_ANNULATION", "IdCompteAnnulation"),
        ("TPGDT_DATE_ANNUL_PAIEMENT", "PaiementAnnuleLe"), ("TPGDT_ID_UTLST_ANNUL_PAIEMENT", "IdComptePaiementAnnule"),
    ])
    {
        EstUneSource = true, Filtre = "f.Nature = N'ProcedureCollective'", Complements = [new("", "Nature", Conversion.Constante("ProcedureCollective"))],
        Liens = ["IdDemande", "IdCompteValidation", "IdCompteAnnulation", "IdComptePaiementAnnule"], Numeros = ["NumeroDemande"],
    };

    public static readonly Table Memoire = new(DemandeDuMemoire, "DemandeTresor", "OTJME_ID_OTJME",
    [
        ("OTJME_NUMERO_MEMOIRE", "NumeroDemande"), ("OTJME_ANNEE", "Annee"), ("OTJME_NUM_BORDEREAU", "NumeroBordereau"), ("OTJME_ETAT", "Etat"), ("OTJME_MODE_SIGNATURE", "ModeSignature"),
        ("OTJME_DATE_VALIDATION", "ValideeLe"), ("OTJME_ID_UTLST_VALIDATION", "IdCompteValidation"), ("OTJME_DATE_SIGNATURE", "SigneeLe"), ("OTJME_DATE_TRANSMISSION", "TransmiseLe"),
        ("OTJME_DATE_ANNULATION", "AnnuleeLe"), ("OTJME_ID_UTLST_ANNULATION", "IdCompteAnnulation"), ("OTJME_DATE_ANNUL_PAIEMENT", "PaiementAnnuleLe"), ("OTJME_ID_UTLST_ANNUL_PAIEMENT", "IdComptePaiementAnnule"),
        ("OTJME_ID_JUG", "IdJuge"), ("OTJME_ID_GRASS", "IdGreffierAssermente"),
    ])
    {
        EstUneSource = true, Filtre = "f.Nature = N'InjonctionPayer'", Complements = [new("", "Nature", Conversion.Constante("InjonctionPayer"))],
        Liens = ["IdCompteValidation", "IdCompteAnnulation", "IdComptePaiementAnnule", "IdJuge", "IdGreffierAssermente"], Visees = new() { ["IdJuge"] = "JUGE" }, Numeros = ["NumeroDemande"],
        Ecartees = [new("OTJME_TOTAL_DEMANDE", ParLaSomme, "{0} = " + Total("DEMANDE")), new("OTJME_TOTAL_PAIEMENT", ParLaSomme, "{0} = " + Total("PAIEMENT"))],
    };

    private static string Total(string montant) => $"ISNULL((SELECT SUM(lig.OTJLI_MONTANT_{montant}) FROM dbo.OTIJ_LIGNE AS lig WHERE lig.OTJLI_ID_OTJME = OTJME_ID_OTJME), 0)";

    public static readonly Table LigneDemandeTresor = new(LienDuTresor, "LigneDemandeTresor", "TPGOR_ID_TPGOR",
    [
        ("TPGOR_ID_TPGOR", "Id"), ("TPGOR_ID_TPGDT", "IdDemandeTresor"), ("TPGOR_ID_DCJDC", "IdDecision"), ("TPGOR_ID_PRCLL", "IdProcedure"), ("TPGOR_TOTAL_DEMANDE", "TotalDemande"), ("TPGOR_TOTAL_PAIEMENT", "TotalPaye"),
    ])
    {
        EstUneSource = true, Filtre = $"(f.TableV2 = N'{LienDuTresor}' OR f.TableV2 IS NULL AND f.IdInstance IS NULL)", Liens = ["IdDemandeTresor", "IdDecision", "IdProcedure"],
        Visees = new() { ["IdDemandeTresor"] = DemandeDesOrdonnances }, Sommes = ["TotalDemande", "TotalPaye"],
    };

    public static readonly Table LigneMemoire = new(LienDuMemoire, "LigneDemandeTresor", "OTJLI_ID_OTJLI",
    [
        ("OTJLI_ID_OTJME", "IdDemandeTresor"), ("OTJLI_ID_INSTN", "IdInstance"), ("OTJLI_ID_DCJDC", "IdDecision"), ("OTJLI_MONTANT_DEMANDE", "TotalDemande"), ("OTJLI_MONTANT_PAIEMENT", "TotalPaye"),
    ])
    {
        EstUneSource = true, Filtre = "f.IdInstance IS NOT NULL", Liens = ["IdDemandeTresor", "IdInstance", "IdDecision"], Visees = new() { ["IdDemandeTresor"] = DemandeDuMemoire },
        Sommes = ["TotalDemande", "TotalPaye"],
    };

    private static Table DuTresor(string v2, string v3, string cle, bool premiere, (string, string)[] colonnes, params string[] liens)
        => new(v2, v3, cle, premiere ? [(cle, "Id"), .. colonnes] : colonnes)
        {
            EstUneSource = true, Filtre = $"f.TableV2 = N'{v2}'", Liens = liens, Visees = new() { ["IdLigneDemandeTresor"] = premiere ? LienDuTresor : LienDuMemoire },
        };

    public static readonly Table
        FactureOrdonnance = DuTresor("TPG_ECRITURE", "FactureDemandeTresor", "TPGEC_ID_TPGEC", true,
            [("TPGEC_ID_TPGOR", "IdLigneDemandeTresor"), ("TPGEC_NUMERO_FACTURE", "NumeroFacture"), ("TPGEC_ID_VENTI", "IdVentilation")], "IdLigneDemandeTresor", "NumeroFacture", "IdVentilation")
            with { Conversions = new() { ["TPGEC_NUMERO_FACTURE"] = Conversion.VideEnNull } },
        FactureMemoire = DuTresor("OTIJ_ECRITURE", "FactureDemandeTresor", "OTJEC_ID_OTJEC", false,
            [("OTJEC_ID_OTJLI", "IdLigneDemandeTresor"), ("OTJEC_NUMERO_FACTURE", "NumeroFacture")], "IdLigneDemandeTresor", "NumeroFacture"),
        PaiementOrdonnance = DuTresor("TPG_PAIEMENT", "PaiementTresor", "TPGPA_ID_TPGPA", true,
            [("TPGPA_ID_TPGOR", "IdLigneDemandeTresor"), ("TPGPA_ID_VENTI", "IdVentilation"), ("TPGPA_DATE_PAIEMENT", "PayeLe"), ("TPGPA_ID_UTLST_PAIEMENT", "IdCompte")], "IdLigneDemandeTresor", "IdVentilation", "IdCompte")
            with { Jointure = Agent("TPGPA_ID_UTLST_PAIEMENT"), Conversions = new() { ["TPGPA_ID_UTLST_PAIEMENT"] = LAgent } },
        PaiementMemoire = DuTresor("OTIJ_PAIEMENT", "PaiementTresor", "OTJPA_ID_OTJPA", false,
            [("OTJPA_ID_OTJLI", "IdLigneDemandeTresor"), ("OTJPA_ID_VENTI", "IdVentilation"), ("OTJPA_DATE_PAIEMENT", "PayeLe"), ("OTJPA_ID_UTLST_PAIEMENT", "IdCompte")], "IdLigneDemandeTresor", "IdVentilation", "IdCompte")
            with { Jointure = Agent("OTJPA_ID_UTLST_PAIEMENT"), Conversions = new() { ["OTJPA_ID_UTLST_PAIEMENT"] = LAgent } };

    public static readonly Table EditionOrdonnance = new("TPG_EDITION", "EditionDemandeTresor", "TPGED_ID_TPGED",
        [("TPGED_ID_TPGED", "Id"), ("TPGED_ID_TPGOR", "IdLigneDemandeTresor"), ("TPGED_ID_DMNED", "IdEdition")])
    {
        EstUneSource = true, Filtre = "f.TableV2 = N'TPG_EDITION'", Liens = ["IdDemandeTresor", "IdLigneDemandeTresor", "IdEdition"],
        Visees = new() { ["IdDemandeTresor"] = DemandeDesOrdonnances, ["IdLigneDemandeTresor"] = LienDuTresor, ["IdEdition"] = "DEMANDE_EDITION" },
        Jointure = "LEFT JOIN (SELECT orx.TPGOR_ID_TPGOR AS Id, orx.TPGOR_ID_TPGDT AS IdDemande FROM dbo.TPG_ORDONNANCE AS orx) AS ord ON ord.Id = TPGED_ID_TPGOR",
        Complements = [new("", "IdDemandeTresor", new("la demande de son ordonnance", "ord.IdDemande"))],
    };

    public static readonly Table EditionMemoire = new("OTIJ_EDITION", "EditionDemandeTresor", "OTJED_ID_OTJED", [("OTJED_ID_OTJME", "IdDemandeTresor"), ("OTJED_ID_DMNED", "IdEdition")])
    { EstUneSource = true, Filtre = "f.TableV2 = N'OTIJ_EDITION'", Liens = ["IdDemandeTresor", "IdEdition"], Visees = new() { ["IdDemandeTresor"] = DemandeDuMemoire, ["IdEdition"] = "DEMANDE_EDITION" } };

    public static readonly Table[] Tables =
    [
        Facture, Ligne, Avoir, Entete, Encaissement, Ventilation, Lettrage, EmisRate, RecuRejete, Provision, PaiementEnLigne, Relance, Frais, Reversement,
        DemandeTresor, Memoire, LigneDemandeTresor, LigneMemoire, FactureOrdonnance, FactureMemoire, PaiementOrdonnance, PaiementMemoire, EditionOrdonnance, EditionMemoire,
    ];
}

public sealed class ReglesFactures : IReglesImport
{
    public string Domaine => "fac";

    public IEnumerable<TableImport> Tables => Factures.Tables.Select(t => t.Regle());
}
