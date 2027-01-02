namespace RigV3.Serveur.Import;

/// <summary>
/// LES FILES D'IMPRESSION ET CE QUI EN SORT (lot 34 du plan-ed72ac5b, 01/01/2027) : Base/migrations/EDI-040_files-impression.sql, EDI-041_modeles-edition.sql, EDI-042_editions.sql, EDI-043_courriels-editions.sql ; explique : docs/reconstruction/modele-v3/editions-modele.md.
///
/// DEUX GENERATIONS, UN OBJET. RIG v2 a garde ses files d'edition (FILE_EDITION) et leurs passages (TRAITEMENT_EDITION) a cote de ses lots (LOT) et de leurs groupes (GROUPE_IMPRESSION). Les files et leurs
/// passages gardent leur numero ; un lot et un groupe, que RIG v2 designe par leur nom et leur GUID, en prennent un neuf et gardent ce nom et ce GUID.
/// </summary>
public sealed class ReglesEditions : IReglesImport
{
    public string Domaine => Recommandes.Schema;

    public IEnumerable<TableImport> Tables => Editions.Tables.Where(t => t.Schema == Domaine).Select(t => t.Regle());
}

/// <summary>Les courriels et leurs envois (soc.CourrielEnvoye, soc.TraceEnvoi) : ceux d'une edition, d'une demande, et les autres.</summary>
public sealed class ReglesCourriels : IReglesImport
{
    public string Domaine => Editions.Courriels;

    public IEnumerable<TableImport> Tables => Editions.Tables.Where(t => t.Schema == Domaine).Select(t => t.Regle());
}

/// <summary>Les cartes des editions : l'import, et la reecriture du SQL.</summary>
public static class Editions
{
    private const string SecondeImprimante = "repartition d'un passage sur trois imprimantes, qu'aucun ecran de la V3 ne reprend",
        ReglageFile = "reglage du classement automatique des lignes dans les files, fait a l'emission par la V3";

    private static (string, string)[] Sous(string prefixe, params (string V2, string V3)[] colonnes) => [.. colonnes.Select(c => (prefixe + c.V2, c.V3))];

    /// <summary>Le schema des courriels : ils ne sont pas tous d'une edition.</summary>
    internal const string Courriels = "soc";

    /// <summary>Une table que plusieurs remplissent donne un numero neuf a ses lignes, celui que leurs liens portent : un SQL de RIG v2 range en donnee joint donc sur lui, pas sur l'ancien.</summary>
    private static Dictionary<string, string> SonNumero(string cle) => new() { [cle] = "f.Id" };

    private static ColonneReprise Nature(string nature) => new("", "Nature", Conversion.Constante(nature));

    private static ColonneReprise Genre(string genre) => new("", "Genre", Conversion.Constante(genre));

    /// <summary>L'heure seule : RIG v2 l'ecrit en texte (« 04:05:00 ») ou dans une date dont le jour n'est qu'un reste de saisie.</summary>
    private static readonly Conversion Heure = new("l'heure seule ; vide ou illisible : NULL", "TRY_CONVERT(time(0), {0})") { Vides = "TRY_CONVERT(time(0), {0}) IS NULL" };

    private static readonly Conversion NonSiVide = new("vide : non", "ISNULL({0}, 0)");

    private static Conversion Quand(string bit, string motif) => new(motif, $"CASE WHEN {bit} = 1 THEN {{0}} END") { Vides = $"{bit} = 0" };

    /// <summary>Les types de surete qu'une ligne demande (« GAGE,WARRANT ») : une ligne de RIG v2 par type, et une pour l'adresse, que la V3 ne lit pas.</summary>
    private const string TypesChoisis = "LEFT JOIN (SELECT X_SLCTN_ID_LGEDT AS Id, STRING_AGG(CONVERT(varchar(max), RTRIM(X_SLCTN_TYPE)), ',') WITHIN GROUP (ORDER BY X_SLCTN_ID_X_SLCTN) AS Types " +
        "FROM dbo.PRECISER_SELECTION WHERE X_SLCTN_TYPE <> 'ADRESSE' GROUP BY X_SLCTN_ID_LGEDT) AS choix ON choix.Id = LGEDT_ID_LGEDT";

    public static readonly Recommandes.Table
        File = new("FILE_EDITION", "FileImpression", "FLEDT_ID_FLEDT", Sous("FLEDT_",
            [("ID_FLEDT", "Id"), ("LIBELLE", "Nom"), ("NOM_RIG", "Code"), ("NUM_ORDRE", "Ordre"), ("ACTIVE", "EstActive"), ("IMPRESSION_AUTO", "EstAutomatique"), ("HEURE_IMPRESSION_AUTO", "HeureAutomatique"), ("IMPRIMANTE1", "NomImprimante")]))
        {
            EstUneSource = true, Filtre = "f.Genre = N'File'", Complements = [Genre("File")],
            Conversions = new() { ["FLEDT_HEURE_IMPRESSION_AUTO"] = Heure, ["FLEDT_IMPRIMANTE1"] = Conversion.VideEnNull, ["FLEDT_NOM_RIG"] = Conversion.VideEnNull },
            Ecartees = EcartsDeListe.Ecarter("FLEDT_", (SecondeImprimante, "IMPRIMANTE2 IMPRIMANTE3 REPARTIR DEBUT2 DEBUT3"), (ReglageFile, "DEFAUT FORMULE DOCUMENTATION METHODE_TRI"),
                ("le passage ouvert de la file : edi.Impression le dit (IdFileImpression, Etat I)", "ID_TRTED")),
        },

        Lot = new("LOT", "FileImpression", "LOT_NOM", Sous("LOT_",
        [
            ("NOM", "Nom"), ("NUM_ORDRE", "Ordre"), ("ACTIF", "EstActive"), ("DIRECT", "EstDirecte"), ("VISIBLE_EDTDIFF", "EstVisible"), ("IMPRESSION_AUTO", "EstAutomatique"), ("HEURE_IMPRESSION_AUTO", "HeureAutomatique"),
            ("NOM_IMPRIMANTE", "NomImprimante"), ("CODE_PARAMETRE_EDITION", "CodeModeleRecapitulatif"),
        ]))
        {
            EstUneSource = true, Filtre = "f.Genre = N'Lot'", Complements = [Genre("Lot")],
            Conversions = new()
            {
                ["LOT_ACTIF"] = NonSiVide, ["LOT_IMPRESSION_AUTO"] = NonSiVide, ["LOT_HEURE_IMPRESSION_AUTO"] = Heure, ["LOT_NOM_IMPRIMANTE"] = Conversion.VideEnNull,
                ["LOT_CODE_PARAMETRE_EDITION"] = Conversion.VideEnNull,
            },
            Ecartees = EcartsDeListe.Ecarter("LOT_", ("reglage de l'ecran des lots de RIG v2", "PERIODE_AFFICHAGE"), ("reglage du service d'impression de RIG v2, que la V3 remplace", "TAILLE_POSTSCRIPT TRI_AUTO"),
                ("seconde imprimante d'un lot, qu'aucun ecran de la V3 ne reprend", "IS_IMPRESSION_SUPPLEMENTAIRE_ACTIVE IMPRIMANTE_SUPPLEMENTAIRE")),
        },

        Modele = new("PARAMETRE_EDITION", "ModeleEdition", "PRMED_CODE", Sous("PRMED_",
        [
            ("CODE", "Code"), ("LIBELLE", "Libelle"), ("LISTE", "Parametres"), ("AFFICHER", "EstAuCatalogue"), ("CODE_ENTITE_SOURCE", "EntiteSource"), ("CODE_PROCESSUS", "CodeProcessus"), ("CODE_MAQUETTE", "CodeMaquette"),
            ("CODE_DOCUMENT", "CodeDocument"), ("LIBELLE_DOCUMENT", "LibelleDocument"), ("TYPE_GENERATION", "TypeGeneration"), ("NATURE_EDITION", "NatureEdition"), ("TRIBUNAL_DIGITAL_NATURE_DOC", "NatureTribunalDigital"),
            ("CODE_CFECP", "CodePieceCoffre"), ("NOMBRE_EXEMPLAIRES", "NombreExemplaires"), ("TYPE_PAPIER", "TypePapier"), ("IMPRIMANTE", "NomImprimante"), ("LOT", "NomFile"), ("LOT_LRAR", "NomFileRecommande"),
            ("LOT_ILRAR", "NomFileRecommandeInternational"), ("LOT_SUBSTITUTION", "NomFileSubstitution"), ("IMPRESSION", "EstImprime"), ("RECTO_VERSO", "EstRectoVerso"), ("AGRAFAGE", "EstAgrafe"),
            ("AFFICHER_AVANT_IMPRESSION", "EstAfficheAvantImpression"), ("READ_ONLY", "EstLectureSeule"), ("GROUPAGE_AUTOMATIQUE", "EstGroupeAutomatiquement"), ("NON_SUPPRESSIBLE", "EstNonSupprimable"),
            ("HAS_OBSERVATION", "AvecObservation"),
        ]))
        {
            EstUneSource = true, Filtre = "f.Genre = N'Edition'", Conversions = new() { ["PRMED_LISTE"] = RequetesRangees.EnForme },
            Ecartees = EcartsDeListe.Ecarter("PRMED_", ("la requete est deja dans ses parametres (LISTE, attribut SQL, dont l'import garde la forme)", "SQL REQUETE_SQL"),
                ("reglage du service d'edition de RIG v2, que la V3 remplace", "NE_PAS_GENERER NUM_GROUPE_IMPRESSION TYPE_LR GARDER_EDITION_LOT1 IS_PLIEUSE_INTERDIT"),
                ("vide partout dans RIG v2", "FILTRE LOT_LR LOT_ILR")),
        },

        Passage = new("TRAITEMENT_EDITION", "Impression", "TRTED_ID_TRTED", Sous("TRTED_",
        [
            ("ID_TRTED", "Id"), ("ID_FLEDT", "IdFileImpression"), ("DATE_OUVERTURE", "DebuteeLe"), ("DATE_CLOTURE", "FinieLe"), ("DATE_IMPRESSION", "DemandeeLe"), ("DATE_IMPRESSION_AUTO", "PrevueLe"), ("IMPRIMANTE1", "NomImprimante"),
        ]))
        {
            Liens = ["IdFileImpression"], Visees = new() { ["IdFileImpression"] = "FILE_EDITION" }, EstUneSource = true, Filtre = "f.NumeroGroupe IS NULL",
            Conversions = new()
            {
                ["TRTED_DATE_IMPRESSION"] = Quand("TRTED_IMPRESSION", "demandee : sa date"), ["TRTED_DATE_IMPRESSION_AUTO"] = Quand("TRTED_IMPRESSION_AUTO", "automatique : sa date"), ["TRTED_IMPRIMANTE1"] = Conversion.VideEnNull,
            },
            Complements = [new("", "Etat", new Conversion("ses oui/non (ferme, en cours, transmis) en un etat, celui des groupes",
                "CASE WHEN TRTED_FIN_TRANSMISSION = 1 THEN N'E' WHEN TRTED_EN_COURS = 1 THEN N'PT' WHEN TRTED_CLOTURE = 1 THEN N'P' ELSE N'I' END"))],
            Ecartees = EcartsDeListe.Ecarter("TRTED_", (SecondeImprimante, "IMPRIMANTE2 IMPRIMANTE3 REPARTIR DEBUT2 DEBUT3"), ("dit par l'etat du passage (Etat)", "CLOTURE EN_COURS FIN_TRANSMISSION"),
                ("dit par la date qui l'accompagne (DemandeeLe, PrevueLe)", "IMPRESSION IMPRESSION_AUTO"), ("l'instant de l'envoi, qu'aucun ecran ne lit : Etat E le dit fait", "DATE_FIN_TRANSMISSION")),
        },

        Destinataire = new("INFO_DESTINATAIRE", "DestinataireEdition", "INFDS_ID_INFDS", Sous("INFDS_",
        [
            ("ID_INFDS", "Id"), ("ID_TRTED", "IdImpression"), ("ID_ADRBS", "IdAdresse"), ("ID_CLIEN", "IdClient"), ("TRANSMISSION", "Transmission"), ("MODE_ENVOI", "ModeEnvoi"), ("CIVILITE", "Civilite"),
            ("NOM_DESTINATAIRE", "Nom"), ("COMPLEMENT_NOM", "ComplementNom"), ("BLOC_ADRESSE", "BlocAdresse"), ("NUMERO_VOIE", "NumeroVoie"), ("COMPLEMENT_NO", "ComplementNumero"), ("TYPE_VOIE", "TypeVoie"),
            ("NOM_VOIE", "NomVoie"), ("BOITE_POSTALE", "BoitePostale"), ("CODE_POSTAL", "CodePostal"), ("LOCALITE_POSTALE", "Localite"), ("CEDEX", "Cedex"), ("PAYS", "Pays"), ("TYPE_ADRESSE", "TypeAdresse"),
            ("REFERENCES_CLIENT", "ReferencesClient"), ("ALATTENTION", "Attention"), ("DATE_EN_TETE", "DateEnTete"), ("TRI_DIFFERE", "TriDiffere"), ("FORMAT_NON_STRUCTURE", "EstAdresseLibre"), ("CLIENT", "EstClient"),
            ("LOT_PRET", "EstPret"), ("LOT_TRANSMIS", "EstTransmis"),
        ]))
        {
            Liens = ["IdImpression", "IdAdresse", "IdClient"], Visees = new() { ["IdImpression"] = "TRAITEMENT_EDITION", ["IdAdresse"] = "ADRESSE_BASE" }, EstUneSource = true, Filtre = "f.Id IS NOT NULL", Jointure = Clients.ClientConnu("INFDS_ID_CLIEN"),
            Conversions = new() { ["INFDS_ID_CLIEN"] = Clients.LeClient },
            Ecartees = EcartsDeListe.Ecarter("INFDS_", ("vide partout dans RIG v2", "ID_SSADR_X TELEADRESSE QUALIF_PROFESSION COMPLEMENT_1 COMPLEMENT_2 DIVISION_TERRITOR NUM_ORDRE")),
        },

        Ligne = new("LIGNE_EDITION", "LigneEdition", "LGEDT_ID_LGEDT", Sous("LGEDT_",
        [
            ("ID_LGEDT", "Id"), ("ID_DMND", "IdDemande"), ("ID_INFDS", "IdDestinataire"), ("ID_UTLST", "IdCompte"), ("REGLE_DESTINATAIRE", "RegleDestinataire"), ("CODE_MODELE_DOC", "CodeModele"),
            ("TRANSMISSION", "Transmission"), ("DESTINATION_PHYSIQUE", "Destination"), ("NUM_ORDRE", "Ordre"), ("NOMBRE", "NombreExemplaires"), ("NOMBRE_MODIF", "EstNombreModifiable"), ("ETAT_EDT", "EtatEdition"),
            ("ETAT_TRS", "EtatTransmission"), ("ETAT", "EstPrete"), ("DATE_EDT", "EditeeLe"), ("DATE_TRANSMISSION", "TransmiseLe"), ("NUM_DIAGNOSTIQUE", "NumeroDiagnostic"), ("INFO_DIAGNOSTIQUE", "Diagnostic"),
            ("DIFFERE", "EstDifferee"), ("NOM_FILE_DIFFEREE", "NomFile"), ("A_EDITER", "EstAEditer"), ("IMPRIMER", "EstImprimee"), ("RECTO_VERSO", "EstRectoVerso"), ("IMP_BAC", "Bac"), ("WORD_VISIBLE", "EstWordVisible"),
            ("EST_PDF", "EstPdf"), ("CERTIFICAT_ELECTRONIQUE", "EstCertifiee"), ("PERSONNALISATION", "Personnalisation"), ("TEXTE_PARAMETRE", "Parametres"), ("SCEAU", "Sceau"), ("NON_SUPPRESSIBLE", "EstNonSupprimable"),
            ("NON_MODIFIABLE", "EstNonModifiable"), ("ID_EMAILENV", "IdCourriel"), ("EMAIL_TYPE", "TypeCourriel"), ("NUM_GED_DOCUMENT", "NumeroDocument"), ("VIDIGED_DOCUMENT_GUID", "GuidDocument"),
            ("PLIEUSE_DATE_IMPRESSION", "ImprimeeLe"), ("PLIEUSE_DATE_AFFRANCHISSEMENT", "AffranchieLe"), ("PLIEUSE_DATE_REMISE", "RemiseLe"), ("PLIEUSE_PRIX_AFFRANCHISSEMENT", "PrixAffranchissement"),
            ("PLIEUSE_POIDS", "Poids"), ("PLIEUSE_NB_FEUILLE", "NombreFeuilles"),
        ]))
        {
            Liens = ["IdDemande", "IdDestinataire", "IdCompte", "IdCourriel"], Sommes = ["PrixAffranchissement"], Visees = new() { ["IdDestinataire"] = "INFO_DESTINATAIRE", ["IdCourriel"] = "EMAIL_ENVOYE" }, EstUneSource = true, Filtre = "f.Id IS NOT NULL", Jointure = $"{Clients.AgentConnu("LGEDT_ID_UTLST")} {TypesChoisis}",
            Complements = [new("", "Selection", new("les types de surete choisis pour l'etat, dans l'ordre (PRECISER_SELECTION)", "choix.Types"))],
            Conversions = new() { ["LGEDT_ID_UTLST"] = Clients.SiConnu("agt", "l'agent, si RIG v2 l'a encore"), ["LGEDT_ETAT"] = new("« 1 » : prete", "CASE WHEN {0} = '1' THEN 1 ELSE 0 END") },
            Ecartees = EcartsDeListe.Ecarter("LGEDT_",
                ("vide partout dans RIG v2", "ID_DEST MODE_REPORTE EMPLACEMENT TENTATIVE VOIE_BAC_TRS SIGNATURE MENTION MENTION_CERTIF TRI_EDITION_DIFFEREE RUPTURE_TRI_DIFFEREE AXE_5 ID_GED SESSIONID NUM_GED_DONNEES " +
                    "ID_LGEDT_ORIGINALE VIDIGED_DONNEES_GUID VIDIGED_DONNEES_DATE VIDIGED_DOCUMENT_DATE BASE_VIDIGED_DOCUMENT"),
                ("drapeau du service d'edition de RIG v2, que la V3 remplace", "TRAITEE RETENTION HORS_EDITION_MQT EN_COURS A_TRANSMETTRE FICHIER_SOURCE"),
                ("la maquette et l'archive de RIG v2, qu'aucun ecran de la V3 ne lit", "EMPLACEMENT_MAQUETTE TYPE_FICHIER DATE_ARCHIVAGE"), ("l'article facture : la facture le porte", "ARTICLE")),
        },

        Edition = new("DEMANDE_EDITION", "Edition", "DMNED_ID_DMNED", Sous("DMNED_",
        [
            ("ID_DMNED", "Id"), ("ID_DMND", "IdDemande"), ("ID_LGEDT", "IdLigneEdition"), ("ID_INFDS", "IdDestinataire"), ("ID_DMNED_REEDITEE", "IdEditionRefaite"), ("CODE_ENTITE_SOURCE", "EntiteSource"),
            ("VALEUR_ID_SOURCE", "ValeurSource"), ("LIBELLE_SOURCE", "LibelleSource"), ("TYPE_DESTINATAIRE", "TypeDestinataire"), ("CODE_ENTITE_DESTINATAIRE", "EntiteDestinataire"),
            ("VALEUR_ID_DESTINATAIRE", "ValeurDestinataire"), ("DESIGNATION_DESTINATAIRE", "NomDestinataire"), ("BLOC_ADRESSE_DESTINATAIRE", "BlocAdresse"), ("ADRESSE_MAIL_DESTINATAIRE", "CourrielDestinataire"),
            ("REFERENCE_DESTINATAIRE", "ReferenceDestinataire"), ("LES_NUMEROS", "Numeros"), ("TYPE_DOCUMENT", "TypeDocument"), ("LIBELLE_DOCUMENT", "LibelleDocument"), ("NATURE_EDITION", "NatureEdition"),
            ("TRIBUNAL_DIGITAL_NATURE_DOC", "NatureTribunalDigital"), ("CODE_MAQUETTE", "CodeMaquette"), ("CODE_PROCESSUS", "CodeProcessus"), ("TYPE_GENERATION", "TypeGeneration"), ("PARAMETRE_GENERATION", "Parametres"),
            ("NUM_DOCUMENT_EDITION", "NumeroDocument"), ("NUM_DOCUMENT_FLUX", "NumeroDonnees"), ("PHASE_TRAITEMENT", "Etat"), ("LOT", "NomFile"), ("NUM_GROUPE", "NumeroGroupe"), ("NUM_ORDRE_GROUPE", "OrdreGroupe"),
            ("IMPRIMANTE", "NomImprimante"), ("TYPE_PAPIER", "TypePapier"), ("NOMBRE_EXEMPLAIRE", "NombreExemplaires"), ("IMPRESSION", "EstImprimee"), ("AGRAFAGE", "EstAgrafee"), ("RECTO_VERSO", "EstRectoVerso"),
            ("AFF_AVANT_IMPRESSION", "EstAfficheeAvantImpression"), ("GROUPAGE_AUTOMATIQUE", "EstGroupeeAutomatiquement"), ("RESUME", "EstResume"), ("READ_ONLY", "EstLectureSeule"),
            ("IS_NON_SUPPRESSIBLE", "EstNonSupprimable"), ("PARAMETRAGE_COPIE_CONFORME", "CopieConforme"), ("BATCH_POST_EDITION", "TraitementSuivant"), ("MODE_ENVOI", "ModeEnvoi"), ("NUM_LRAR", "NumeroRecommande"),
            ("ENVOI_PAR_MAIL", "EstEnvoyeeParCourriel"), ("EMAIL_TYPE", "TypeCourriel"), ("EMAIL_SUJET", "SujetCourriel"), ("EMAIL_CORPS", "CorpsCourriel"), ("ID_EMAIL_ENVOYE", "IdCourriel"),
            ("MAIL_ENVOYE_VALIDATION", "EstCourrielALaValidation"), ("ENVOI_AU_COFFRE", "EstEnvoyeeAuCoffre"), ("NOM_COFFRE_FORT", "NomCoffre"), ("CODE_CFECP", "CodePieceCoffre"), ("OBSERVATION", "Observation"),
            ("UTILISATEUR", "CreePar"), ("DATE_CREATION", "CreeLe"), ("DATE_PRE_GENERATION", "PreGenereeLe"), ("DATE_PRE_EMISSION", "PreEmiseLe"), ("PLIEUSE_DATE_IMPRESSION", "ImprimeeLe"),
            ("PLIEUSE_DATE_AFFRANCHISSEMENT", "AffranchieLe"), ("PLIEUSE_DATE_REMISE", "RemiseLe"),
        ]))
        {
            Liens = ["IdDemande", "IdLigneEdition", "IdDestinataire", "IdEditionRefaite", "IdCourriel"],
            Visees = new() { ["IdLigneEdition"] = "LIGNE_EDITION", ["IdDestinataire"] = "INFO_DESTINATAIRE", ["IdEditionRefaite"] = "DEMANDE_EDITION", ["IdCourriel"] = "EMAIL_ENVOYE" }, EstUneSource = true, Filtre = "f.Id IS NOT NULL",
            Jointure = "LEFT JOIN dbo.DEMANDE_EDITION_IMPRESSION_DIFFEREE AS dif ON dif.EIMPD_ID_DMNED = DMNED_ID_DMNED",
            Complements = [new("", "ImpressionPrevueLe", new("la date d'impression voulue, tenue a part (DEMANDE_EDITION_IMPRESSION_DIFFEREE)", "dif.EIMPD_DATE_IMPRESSION"))],
            Jointes = [new("DEMANDE_EDITION_IMPRESSION_DIFFEREE", "EIMPD_ID_EIMPD", "EIMPD_ID_DMNED = DMNED_ID_DMNED")
            {
                Ecartees = EcartsDeListe.Ecarter("EIMPD_", ("le jour de la saisie : soc.Journal date les gestes de la V3", "DATE_CREATION")),
            }],
            Conversions = new() { ["DMNED_MAIL_ENVOYE_VALIDATION"] = NonSiVide, ["DMNED_ENVOI_AU_COFFRE"] = NonSiVide, ["DMNED_PARAMETRE_GENERATION"] = RequetesRangees.EnForme },
            Ecartees = EcartsDeListe.Ecarter("DMNED_", ("vide partout dans RIG v2", "PAPIER_TRAME TRI_EDITION LIBELLE_ERREUR NB_TENTATIVES HAS_NUMLR HAS_NUMLRAR MASQUER_COFFRE_FORT ID_DETD_X ID_DSRCS"),
                ("IMPR partout : ModeEnvoi dit par ou elle part", "MEDIA"), ("l'avancement du service d'edition de RIG v2, que la V3 remplace : Etat le dit", "ETAT_EMISSION"),
                ("le second nom de l'agent, que la V3 ne lit pas : CreePar dit qui l'a demandee", "INTERLOCUTEUR")),
        },

        /// <summary>Un courriel prepare pour une edition : la file des courriels. Il reste quand il est parti, et le courriel remis a sa propre ligne (<see cref="Courriel"/>), comme dans RIG v2.</summary>
        CourrielPrepare = new("DEMANDE_EDITION_EMAIL", "CourrielEnvoye", "DMEEE_ID_DMEEE", Sous("DMEEE_",
        [
            ("ID_DMNED", "IdEdition"), ("TYPE", "TypeModele"), ("SUJET", "Sujet"), ("CORPS", "Corps"), ("CORPS_HTML", "CorpsHtml"), ("FROM", "Expediteur"), ("COPY_TO", "Copie"), ("TO", "Destinataires"),
            ("DATE_CREATION", "PrepareLe"), ("DATE_ENVOI", "DateEnvoi"), ("ERREUR", "Erreur"), ("RETRY", "NombreRelances"), ("DATE_RETRY", "RelanceLe"), ("DATE_ANNULATION", "AnnuleLe"), ("AUTEUR_ANNULATION", "AnnulePar"),
        ]))
        {
            Rendues = SonNumero("DMEEE_ID_DMEEE"), Rangee = Courriels, EstUneSource = true, Filtre = "f.IdEdition IS NOT NULL", Liens = ["IdEdition"], Visees = new() { ["IdEdition"] = "DEMANDE_EDITION" }, Conversions = new() { ["DMEEE_CORPS_HTML"] = NonSiVide },
            Ecartees = EcartsDeListe.Ecarter("DMEEE_", ("joindre le document dans son format d'origine : la V3 le donne en PDF, par un lien", "IS_ENVOI_MAIL_FORMAT_ORIGINE")),
        },

        Courriel = new("EMAIL_ENVOYE", "CourrielEnvoye", "EMAILENV_ID_EMAILENV", Sous("EMAILENV_",
            [("SUJET", "Sujet"), ("CORPS", "Corps"), ("CORPS_HTML", "CorpsHtml"), ("FROM", "Expediteur"), ("REPLY", "Reponse"), ("COPY_TO", "Copie"), ("TO", "Destinataires"), ("DATE", "DateEnvoi")]))
        {
            Rendues = SonNumero("EMAILENV_ID_EMAILENV"), Rangee = Courriels, EstUneSource = true, Filtre = "f.IdEdition IS NULL AND f.IdDemande IS NULL", Conversions = new() { ["EMAILENV_CORPS_HTML"] = NonSiVide },
        },

        CourrielDemande = new("DEMANDE_EMAIL", "CourrielEnvoye", "DMNEE_ID_DMNEE", Sous("DMNEE_",
            [("ID_DMND", "IdDemande"), ("TYPE", "TypeModele"), ("SUJET", "Sujet"), ("CORPS", "Corps"), ("CORPS_HTML", "CorpsHtml"), ("TO", "Destinataires"), ("DATE_ENVOI", "DateEnvoi")]))
        {
            Rendues = SonNumero("DMNEE_ID_DMNEE"), Rangee = Courriels, EstUneSource = true, Filtre = "f.IdDemande IS NOT NULL", Liens = ["IdDemande"], Conversions = new() { ["DMNEE_CORPS_HTML"] = NonSiVide },
        },

        /// <summary>Un nouvel essai d'envoi : une trace, sous un numero de suivi fixe tire du sien.</summary>
        Renvoi = new("DEMANDE_EDITION_EMAIL_RETRY", "TraceEnvoi", "DMEER_ID_DMEER", Sous("DMEER_",
            [("ID_DMEEE", "IdCourriel"), ("EMAIL", "Destinataires"), ("ERREUR", "ErreurMessage"), ("DATE_CREATION", "DateCreation"), ("DATE_ENVOI", "EnvoyeLe"), ("IS_A_RENVOYER", "EstARenvoyer")]))
        {
            Rangee = Courriels, EstUneSource = true, Filtre = "f.TableV2 IS NOT NULL", Liens = ["IdCourriel"], Visees = new() { ["IdCourriel"] = "DEMANDE_EDITION_EMAIL" },
            Complements =
            [
                new("", "Suivi", new("son numero dans RIG v2, en un numero de suivi", "CONVERT(uniqueidentifier, HASHBYTES('MD5', CONCAT('DEMANDE_EDITION_EMAIL_RETRY|', DMEER_ID_DMEER)))")),
                new("", "Application", Conversion.Constante("RIG v2")), new("", "Etape", Conversion.Constante("RELANCE")),
            ],
        },

        EnvoiEdition = new("DEMANDE_EDITION_EMAIL_HISTO", "EditionCourriel", "DMEEH_ID_DMEEH", Sous("DMEEH_", [("ID_DMNED", "IdEdition"), ("ID_EMAILENV", "IdCourriel")]))
        {
            EstUneSource = true, Filtre = "f.IdEdition IS NOT NULL", Liens = ["IdEdition", "IdCourriel"], Visees = new() { ["IdEdition"] = "DEMANDE_EDITION", ["IdCourriel"] = "EMAIL_ENVOYE" },
        },

        EnvoiLigne = new("LIGNE_EDITION_EMAIL_HISTO", "EditionCourriel", "LEEH_ID_LEEH", Sous("LEEH_", [("ID_LGEDT", "IdLigneEdition"), ("ID_EMAILENV", "IdCourriel"), ("DATE", "EnvoyeLe")]))
        {
            EstUneSource = true, Filtre = "f.IdLigneEdition IS NOT NULL", Liens = ["IdLigneEdition", "IdCourriel"], Visees = new() { ["IdLigneEdition"] = "LIGNE_EDITION", ["IdCourriel"] = "EMAIL_ENVOYE" },
        },

        Evenement = new("DEMANDE_EDITION_HISTO", "EditionSuivi", "DMNEH_ID_DMNEH", Sous("DMNEH_", [("ID_DMNED", "IdEdition"), ("SUJET", "Libelle"), ("IMPRIME", "EstImprimee"), ("DATE_CREATION", "SurvenuLe")]))
        {
            EstUneSource = true, Filtre = "f.Nature = N'Evenement'", Liens = ["IdEdition"], Visees = new() { ["IdEdition"] = "DEMANDE_EDITION" }, Complements = [Nature("Evenement")],
            Conversions = new() { ["DMNEH_IMPRIME"] = NonSiVide }, Ecartees = EcartsDeListe.Ecarter("DMNEH_", ("vide partout dans RIG v2", "AFFRANCHISSEMENT ENVOYE")),
        },

        Reimpression = new("DEMANDE_EDITION_IMPRESSION_SUPPLEMENTAIRE", "EditionSuivi", "DMNEI_ID_DMNEI", Sous("DMNEI_",
            [("ID_DMNED", "IdEdition"), ("DATE_CREATION", "SurvenuLe"), ("PHASE_TRAITEMENT", "Etat"), ("DATE_IMPRESSION", "ImprimeeLe"), ("IMPRIMANTE", "NomImprimante"), ("NUM_GROUPE", "NumeroGroupe")]))
        {
            EstUneSource = true, Filtre = "f.Nature = N'Reimpression'", Liens = ["IdEdition"], Visees = new() { ["IdEdition"] = "DEMANDE_EDITION" },
            Complements = [Nature("Reimpression"), new("", "EstImprimee", new("sa date d'impression le dit", "CAST(CASE WHEN DMNEI_DATE_IMPRESSION IS NULL THEN 0 ELSE 1 END AS bit)"))],
        },

        Groupe = new("GROUPE_IMPRESSION", "Impression", "GPIMP_NUM_GROUPE", Sous("GPIMP_",
            [("NUM_GROUPE", "NumeroGroupe"), ("NOM_LOT", "IdFileImpression"), ("DATE_DEBUT", "DebuteeLe"), ("DATE_FIN", "FinieLe"), ("NOM_IMPRIMANTE", "NomImprimante"), ("PHASE_TRAITEMENT", "Etat")]))
        {
            Liens = ["IdFileImpression"], Visees = new() { ["IdFileImpression"] = "LOT" }, EstUneSource = true, Filtre = "f.NumeroGroupe IS NOT NULL",
            Jointure = "LEFT JOIN (SELECT lox.LOT_NOM AS Id FROM dbo.LOT AS lox) AS lot ON lot.Id = GPIMP_NOM_LOT",
            Conversions = new()
            {
                ["GPIMP_NOM_LOT"] = new("le lot, si le greffe l'a encore ; vide : une impression directe", "lot.Id") { Vides = "lot.Id IS NULL" }, ["GPIMP_NOM_IMPRIMANTE"] = Conversion.VideEnNull,
            },
            Ecartees = EcartsDeListe.Ecarter("GPIMP_", ("compteur du service d'impression de RIG v2, que la V3 remplace", "NB_TENTATIVES")),
            Rendues = new() { ["GPIMP_NOM_LOT"] = "(SELECT fil.Nom FROM edi.FileImpression AS fil WHERE fil.Id = f.IdFileImpression)" },
        };

    /// <summary>Chaque colonne d'une edition de RIG v2, sans son prefixe : celle qui la recoit, ou null si elle n'est pas reprise. Un parametre d'edition la designe encore par ce nom (EditionsEvenementV2).</summary>
    public static Dictionary<string, string?> ColonnesDeLEdition()
    {
        var colonnes = Edition.Colonnes.ToDictionary(c => c.V2["DMNED_".Length..], c => (string?)c.V3, StringComparer.OrdinalIgnoreCase);
        foreach (var e in Edition.Ecartees) colonnes[e.V2["DMNED_".Length..]] = null;
        return colonnes;
    }

    public static readonly Recommandes.Table[] Tables = [File, Lot, Modele, Passage, Groupe, Destinataire, Courriel, Ligne, Edition, CourrielPrepare, CourrielDemande, Renvoi, EnvoiEdition, EnvoiLigne, Evenement, Reimpression];
}
