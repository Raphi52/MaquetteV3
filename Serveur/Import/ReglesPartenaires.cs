namespace RigV3.Serveur.Import;

/// <summary>
/// CE QUI PART CHEZ UN PARTENAIRE, OU EN REVIENT (lot 24 du plan-ed72ac5b, 01/01/2027) : Kbis d'Infogreffe, liasses des formalites, avis et SIREN de l'INSEE, Tribunal digital.
/// Base/migrations/EDI-026_partenaires.sql ; explique : docs/reconstruction/modele-v3/echanges.md § 3.
///
/// DEUX FORMATS DE LIASSE, UNE TABLE. RIG v2 a garde les liasses d'avant (CFE_LOT_ACTION et ses destinataires) a cote des siennes (CFE_LIASSE_XML_FILE) : les liasses d'aujourd'hui gardent leur numero,
/// celles d'avant en prennent un neuf. De meme les avis de l'INSEE et leur historique, dont 196 numeros se croisent (RIG_DEV entier, 01/01/2027, lecture seule).
/// </summary>
public sealed class ReglesPartenaires : IReglesImport
{
    public string Domaine => Recommandes.Schema;

    public IEnumerable<TableImport> Tables => Partenaires.Tables.Select(t => t.Regle());
}

/// <summary>Les cartes des partenaires : l'import, et la reecriture du SQL.</summary>
public static class Partenaires
{
    private const string NumeroInterne = "numero interne d'un fichier d'avant 2020, dont la base commune n'a plus la ligne", VieilAvis = "ligne ou code de l'ancien avis imprime, qu'aucun ecran ne lit";

    private static (string, string)[] Sous(string prefixe, params (string V2, string V3)[] colonnes) => [.. colonnes.Select(c => (prefixe + c.V2, c.V3))];

    public static readonly Recommandes.Table
        NatureDocument = new("TRIBUNAL_DIGITAL_NATURE_DOC", "NatureDocumentTribunal", "TRDNC_VALEUR",
            [("TRDNC_VALEUR", "Code"), ("TRDNC_LIBELLE", "Libelle"), ("TRDNC_ENVOI_COFFRE", "EstPourCoffre"), ("TRDNC_UTILISABLE_SAISIE", "EstActif")]) { EstListe = true },

        Kbis = new("KBIS_XML", "KbisTransmis", "KBIS_ID_KBIS", Sous("KBIS_",
        [
            ("ID_KBIS", "Id"), ("ID_DSRCS", "IdDossier"), ("ID_DMND", "IdDemande"), ("XML", "Contenu"), ("XML_DIFF", "Differences"), ("IS_LAST", "EstDernier"), ("IS_VALID", "EstValide"), ("HORS_REGISTRE", "EstHorsRegistre"),
            ("DATE_GENERATION", "GenereLe"), ("DATE_TRANSMISSION", "TransmisLe"), ("DATE_RETOUR", "RetourLe"), ("CATEGORIE_ERREUR", "CategorieErreur"), ("LIBELLE_ERREUR", "Erreur"), ("GUID_VIDIGED", "GuidDocument"),
        ]))
        {
            Liens = ["IdDossier", "IdDemande"], Visees = new() { ["IdDossier"] = "DOSSIER_RCS" },
            Jointure = "LEFT JOIN (SELECT dmx.DMND_ID_DMND AS Id FROM dbo.DEMANDE AS dmx) AS dmd ON dmd.Id = KBIS_ID_DMND",
            Conversions = new() { ["KBIS_ID_DMND"] = Clients.SiConnu("dmd", "la demande, si RIG v2 l'a encore : aucune cle ne l'y tenait") },
            Ecartees = EcartsDeListe.Ecarter("KBIS_", ("copie de travail que RIG v2 efface une fois le Kbis imprime ; son PDF garde est dans la GED (GuidDocument)", "PDF XML_PREFORM"),
                ("ligne d'un rapport de production de RIG v2, qui n'est pas repris", "ID_LRPGN_X")),
        },

        Liasse = new("CFE_LIASSE_XML_FILE", "LiasseEnvoyee", "LIAFILE_ID_LIAFILE", Sous("LIAFILE_",
            [("ID_LIAFILE", "Id"), ("ID_ACTRC", "IdAction"), ("DATE_CREATION", "CreeLe"), ("XML", "Contenu"), ("LISTE_CODE_EVT", "CodesEvenement"), ("ETAT", "Etat"), ("DATE_ENVOI", "EnvoyeeLe")]))
            { Liens = ["IdAction"], EstUneSource = true, Filtre = "f.NumeroOrdre IS NULL" },

        LiasseAncienne = new("CFE_LOT_ACTION", "LiasseEnvoyee", "LOTAC_ID_LOTAC", Sous("LOTAC_",
            [("ID_ACTRC", "IdAction"), ("NUM_ORDRE", "NumeroOrdre"), ("LISTE_CODE_EVT", "CodesEvenement"), ("ETAT_LOT", "Etat"), ("DATE_CREATION", "CreeLe"), ("DATE_CLOTURE", "EnvoyeeLe")]))
            { Liens = ["IdAction"], EstUneSource = true, Filtre = "f.NumeroOrdre IS NOT NULL" },

        Destinataire = new("CFE_LIASSE_XML", "LiasseDestinataire", "LIAXML_ID_LIAXML", Sous("LIAXML_",
        [
            ("ID_LIAXML", "Id"), ("ID_LIAFILE", "IdLiasseEnvoyee"), ("DATE_CREATION", "CreeLe"), ("DESTINATAIRE", "Destinataire"), ("ETAT", "Etat"), ("DATE_ENVOI", "EnvoyeeLe"),
            ("PC_DATE_RECEP", "PriseEnChargeLe"), ("PC_NOM_FICHIER", "PriseEnChargeFichier"), ("AV_DATE_RECEP", "AvisLe"), ("AV_NOM_FICHIER", "AvisFichier"), ("AV_ETAT_LOT", "AvisEtat"),
            ("AR_DATE_RECEP", "AccuseLe"), ("AR_NOM_FICHIER", "AccuseFichier"), ("AR_ETAT_LOT", "AccuseEtat"),
            ("CFENETRET_DATE_RECEP", "RetourLe"), ("CFENETRET_DATE_RECEP_XML", "RetourXmlLe"), ("CFENETRET_DATE_RECEP_PDF", "RetourPdfLe"), ("CFENETRET_DATE_TRAITE", "RetourTraiteLe"), ("CFENETRET_ETAT", "RetourEtat"),
            ("CFENETRET_DETAIL", "RetourDetail"), ("CFENETRET_INDICE_TRANS", "RetourIndice"), ("CFENETRET_COR_GREF_DATE", "RetourCorrigeLe"), ("CFENETRET_COR_GREF_ID_UTLST", "IdCompteCorrection"),
            ("CFENETRET_TRAITE_AMI_DATE", "RetourSuiviLe"), ("CFENETRET_TRAITE_AMI_ID_UTLST", "IdCompteSuivi"), ("CFENETRET_TRAITE_AMI_COM", "RetourCommentaire"),
        ]))
        {
            Liens = ["IdLiasseEnvoyee", "IdCompteCorrection", "IdCompteSuivi"], Visees = new() { ["IdLiasseEnvoyee"] = "CFE_LIASSE_XML_FILE" }, EstUneSource = true, Filtre = "f.CreeLe IS NOT NULL",
            Jointure = Clients.AgentConnu("LIAXML_CFENETRET_COR_GREF_ID_UTLST", "cor") + " " + Clients.AgentConnu("LIAXML_CFENETRET_TRAITE_AMI_ID_UTLST", "sui"),
            Conversions = new()
            {
                ["LIAXML_CFENETRET_COR_GREF_ID_UTLST"] = Clients.SiConnu("cor", "l'agent qui a corrige, si RIG v2 l'a encore"),
                ["LIAXML_CFENETRET_TRAITE_AMI_ID_UTLST"] = Clients.SiConnu("sui", "l'agent qui a suivi, si RIG v2 l'a encore"),
            },
        },

        DestinataireAncien = new("CFE_LOT_DESTINATAIRE", "LiasseDestinataire", "LOTDS_ID_LOTDS", Sous("LOTDS_",
        [
            ("ID_LOTAC", "IdLiasseEnvoyee"), ("CODE_DEST", "Destinataire"), ("ETAT_LOT", "Etat"), ("DATE_CLOTURE", "EnvoyeeLe"), ("XML_MODULE_EDF", "Contenu"), ("PC_DATE_RECEP", "PriseEnChargeLe"),
            ("PC_LIBELLE", "PriseEnChargeFichier"), ("AV_DATE_RECEP", "AvisLe"), ("AV_ETAT_LOT", "AvisEtat"), ("AV_NUM_LOT", "AvisLot"), ("AR_DATE_RECEP", "AccuseLe"), ("AR_ETAT_LOT", "AccuseEtat"), ("AR_NUM_LOT", "AccuseLot"),
        ]))
        {
            Liens = ["IdLiasseEnvoyee"], Visees = new() { ["IdLiasseEnvoyee"] = "CFE_LOT_ACTION" }, EstUneSource = true, Filtre = "f.CreeLe IS NULL",
            Conversions = new()
            {
                ["LOTDS_ETAT_LOT"] = new("l'etat en toutes lettres, comme le format d'aujourd'hui", "CASE {0} WHEN 'E' THEN N'Envoye' WHEN 'P' THEN N'AEnvoyer' WHEN 'PZ' THEN N'ErreurPreparation' WHEN 'EZ' THEN N'ErreurEnvoi' WHEN 'X' THEN N'AttenteSiren' END"),
            },
            Ecartees = EcartsDeListe.Ecarter("LOTDS_", (NumeroInterne, "ID_TRANSMISSION_DEPART PC_ID_TRANSMISSION AV_ID_TRANSMISSION AV_ID_TEDECO AR_ID_TRANSMISSION")),
        },

        Avis = new("AVISIR", "AvisInsee", "AVSIR_ID_AVSIR", [("AVSIR_ID_AVSIR", "Id"), .. DeLAvis("AVSIR_")])
            { EstUneSource = true, Ecartees = VieillesLignes("AVSIR_"), Conversions = SansBlancs("AVSIR_") },

        AvisAncien = new("AVISIR_HISTO", "AvisInsee", "AVSRH_ID_AVSRH", DeLAvis("AVSRH_"))
            { EstUneSource = true, Filtre = "f.TableV2 = N'AVISIR_HISTO'", Ecartees = VieillesLignes("AVSRH_"), Conversions = SansBlancs("AVSRH_") },

        Siren = new("SIREN_EN_LIGNE", "DemandeSiren", "SIRLG_ID_SIRLG", Sous("SIRLG_",
        [
            ("ID_SIRLG", "Id"), ("NUM_LIAISON", "NumeroLiaison"), ("DATE_ENVOI_XML", "EnvoyeeLe"), ("GUID_XML_ENVOYE", "DocumentEnvoye"), ("DATE_RECEP_XML", "RecueLe"), ("GUID_XML_RECU", "DocumentRecu"),
            ("STATUT", "Etat"), ("MESSAGE", "Message"), ("NUM_SIREN", "Siren"), ("NIC", "Nic"),
        ])),

        TribunalDigital = new("DEMANDE_EDITION_TRIBUNAL_DIGITAL", "EnvoiTribunalDigital", "DETD_ID_DETD", Sous("DETD_",
            [("ID_DETD", "Id"), ("ID_DMNED", "IdEdition"), ("SIREN", "Siren"), ("IDENUM_ID", "IdentiteNumerique"), ("CNBF", "NumeroCnbf"), ("IS_TD_CNBF", "EstParCnbf")]))
        {
            Liens = ["IdEdition"], Visees = new() { ["IdEdition"] = "DEMANDE_EDITION" },
            Jointure = "LEFT JOIN dbo.TRIBUNAL_DIGITAL_ENVOI AS env ON env.TDE_ID_TDE = DETD_ID_TDE",
            Jointes = [new("TRIBUNAL_DIGITAL_ENVOI", "TDE_ID_TDE", "DETD_ID_TDE = TDE_ID_TDE")],
            Complements = [Envoi("NUM_AFFAIRE", "NumeroAffaire"), Envoi("NUMEROS_ENVOI", "NumeroEnvoi"), Envoi("DATE_ENVOI", "EnvoyeLe"), Envoi("DATE_SES_AR", "AccuseLe"), Envoi("DATE_CR", "CompteRenduLe"),
                Envoi("ACTION", "ActionRecue"), Envoi("ETAT", "Etat"), Envoi("ERREUR_SES", "Erreur")],
            Ecartees = EcartsDeListe.Ecarter("DETD_", ("l'edition et son envoi sont la meme ligne, le numero n'a plus d'objet", "ID_TDE")), ColonnesRecentes = ["DETD_CNBF", "DETD_IS_TD_CNBF"],
        };

    private static ColonneReprise Envoi(string v2, string v3) => new("", v3, new Conversion("son envoi (TRIBUNAL_DIGITAL_ENVOI)", $"env.TDE_{v2}"));

    private static (string, string)[] DeLAvis(string p) => Sous(p,
    [
        ("NLIAISON", "NumeroLiaison"), ("CODE_GREFFE", "CodeGreffe"), ("SIREN", "Siren"), ("NIC", "Nic"), ("NIC_SIEGE", "NicSiege"), ("EVENEMENT", "Evenement"), ("DATEEVT", "DateEvenement"), ("DATERECU", "RecuLe"), ("STATUT", "Statut"),
        ("INHIBE_EVENEMENT", "EstEcarte"), ("DESIGNATION", "Denomination"), ("SIGLE", "Sigle"), ("NOM_NAISSANCE", "NomNaissance"), ("NOM_USAGE", "NomUsage"), ("PRENOM", "Prenom"), ("CATEGORIE_JURIDIQUE", "CategorieJuridique"),
        ("CODE_NAF", "CodeNaf"), ("CODE_NAF_2", "CodeNafEtablissement"), ("EFFECTIF", "Effectif"), ("EFFECTIF_2", "EffectifEtablissement"), ("NB_ETABLISSEMENT", "NombreEtablissements"), ("ADRIMP", "Adresse"),
        ("MOTIFS_EMETTEUR", "MotifsEmetteur"), ("COMMENTAIRES_SIRENE", "Commentaires"), ("DATEMAJSIREN", "SirenMisAJourLe"), ("ETATMAJSIREN", "EstSirenMisAJour"), ("ETATMAJAPE", "EstApeMisAJour"),
        ("DATE_PROBLEME", "ProblemeLe"), ("LOG_PROBLEME", "Probleme"),
    ]);

    /// <summary>L'historique complete ses textes de blancs, jusqu'a la largeur de l'avis imprime.</summary>
    private static Dictionary<string, Conversion> SansBlancs(string p) => new[] { "SIREN", "NIC", "NIC_SIEGE", "EVENEMENT", "DATEEVT", "STATUT", "DESIGNATION", "SIGLE", "CATEGORIE_JURIDIQUE", "CODE_NAF", "CODE_NAF_2", "EFFECTIF", "EFFECTIF_2", "ADRIMP", "ETATMAJSIREN", "ETATMAJAPE", "CODE_GREFFE" }
        .ToDictionary(c => p + c, _ => new Conversion("sans les blancs qui le completent ; vide : NULL", "NULLIF(RTRIM({0}), '')") { Vides = "RTRIM({0}) = ''" });

    private static ColonneEcartee[] VieillesLignes(string p) => EcartsDeListe.Ecarter(p,
        (VieilAvis, "ETATMAJSOMMAIRE DIFASS SUITEAVISIR1 SUITEAVISIR2 SUITEAVISIR3 SUITEAVISIR4 SUITEAVISIR5 SUITEAVISIR6 SUITEAVISIR7 SUITEAVISIR8 CPSIEGE INSEE_TRANCHE_EFFECTIF INSEE_TRANCHE_EFFECTIF_2 DESIGNATION_2 ADRIMP_SUITE ADRCORRES PROBLEME"),
        (NumeroInterne, "NUM_TRANSMISSION"));

    /// <summary>Ce que <see cref="ModeleNeuf"/> en garde.</summary>
    public static readonly Recommandes.Table[] Tables = [NatureDocument, Kbis, Liasse, LiasseAncienne, Destinataire, DestinataireAncien, Avis, AvisAncien, Siren, TribunalDigital];
}
