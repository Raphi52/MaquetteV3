using System.IO;

namespace ParcoursCompletCheck;

/// <summary>
/// La STRUCTURE commune des sondes comptables du lot 12 (Factures, Encaissements, Comptabilisation, Clients, Fiche client, Banques) :
/// chaque sonde la joue en tête de son Jeu (tout y est « créé si absent », « ajouté si manquant » : la jouer plusieurs fois ne change
/// rien), puis ses propres données. Les tables v2.* aux types de RIG_DEV (SSDT Source\BaseDeDonnées\RigDatabase\dbo\Tables : FACTURE,
/// ARTICLE_UTILISE, ENCAISSEMENT, VENTILATION, CLIENT_SOLDE, MODE_PAIEMENT, BANQUE, AFFAIRE, DEMANDE), sans IDENTITY quand la sonde les
/// crée (comme les jeux des écrans générés : les écritures servent les deux, GesteEnCours.InsererAsync). Une colonne NOT NULL de RIG_DEV
/// ajoutée à une table du banc qui a déjà des lignes l'est NULL (ou avec son DEFAULT). Identifiants à partir de 4 200 000 (lot 12).
/// Plan « RIG v3 complet, mesuré par le banc du parcours complet », lot 12 (28/11/2026).
/// </summary>
internal static class JeuComptable
{
    /// <summary>L'agent des gestes comptables : un identifiant RIG v2 (soc.Compte.IdV2 -- le premier solde d'un client neuf porte son
    /// utilisateur, EcritureClients.cs) et le rôle du lecteur du banc (toutes les fonctions du greffe : les droits comptables).</summary>
    internal const string Agent = "sonde.compta12";

    /// <summary>Le client en compte des factures et encaissements des sondes, et son abrégé.</summary>
    internal const int Client = 4200001;
    internal const string AbregeClient = "S12COMPTA";

    /// <summary>Le mode de paiement des encaissements des sondes (type CH, utilisable en saisie).</summary>
    internal const string Mode = "S12CH";

    /// <summary>
    /// PREUVE EN IMAGE (comme Sondes/Cloture.cs, lot 11) : avec la variable <paramref name="variable"/> = un chemin de fichier, la sonde y
    /// écrit le greffe, la base du banc et <paramref name="quoi"/>, puis ATTEND que le fichier disparaisse (45 min au plus) : un serveur
    /// lancé à part sur la base commune du banc (le fichier rigv3-parcours-*.txt du banc la nomme) sert alors ses données à l'application,
    /// où le geste se joue depuis le bouton de l'écran. Sans la variable : rien ne change. Réception du lot 12 (29/11/2026) : « captures
    /// d'un geste joué depuis le bouton puis relu, par écran ».
    /// </summary>
    internal static async Task PauseCaptureAsync(ContexteSonde c, string variable, string quoi)
    {
        if (Environment.GetEnvironmentVariable(variable) is not { Length: > 0 } fichier) return;
        await File.WriteAllTextAsync(fichier, $"greffe={c.Greffe}\nbase={await c.Valeur("SELECT DB_NAME()")}\n{quoi}\n");
        Console.WriteLine($"Sonde en pause pour une preuve à l'écran ({quoi}) : supprimer {fichier} pour reprendre.");
        var fin = DateTime.Now.AddMinutes(45);
        while (File.Exists(fichier) && DateTime.Now < fin) await Task.Delay(1000);
    }

    internal const string Structure = $"""
        IF NOT EXISTS (SELECT 1 FROM soc.Compte WHERE CompteWindows = '{Agent}')
            INSERT INTO soc.Compte (IdV2, CompteWindows, Nom, Prenom, Abrege, Civilite, CodeGreffe, IdService, Desactive)
            SELECT TOP 1 4200001, '{Agent}', 'COMPTA', 'Sonde', 'SCOMPTA12', 'Mme', CodeGreffe, Id, 0 FROM soc.Service ORDER BY Id;
        IF NOT EXISTS (SELECT 1 FROM soc.CompteRole AS r JOIN soc.Compte AS c ON c.Id = r.IdCompte WHERE c.CompteWindows = '{Agent}')
            INSERT INTO soc.CompteRole (IdCompte, Role) SELECT Id, 'PARCOURS' FROM soc.Compte WHERE CompteWindows = '{Agent}';
        IF OBJECT_ID(N'v2.DEMANDE') IS NULL
            CREATE TABLE v2.DEMANDE (DMND_ID_DMND int NOT NULL PRIMARY KEY, DMND_NUM_DEMANDE varchar(11) NOT NULL, DMND_ETAT_DEMANDE varchar(1) NOT NULL);
        {JeuSonde.Demandes}
        IF COL_LENGTH('v2.DEMANDE', 'DMND_FACTURE') IS NULL ALTER TABLE v2.DEMANDE ADD DMND_FACTURE bit NOT NULL DEFAULT (0);
        IF COL_LENGTH('v2.AFFAIRE', 'AFFRE_LIBELLE') IS NULL ALTER TABLE v2.AFFAIRE ADD AFFRE_LIBELLE varchar(70) NULL;
        IF COL_LENGTH('v2.AFFAIRE', 'AFFRE_ID_UTLST_EN_COURS') IS NULL ALTER TABLE v2.AFFAIRE ADD AFFRE_ID_UTLST_EN_COURS int NULL;
        IF OBJECT_ID(N'v2.FACTURE') IS NULL
            CREATE TABLE v2.FACTURE (FACTU_NUMERO_FACTURE varchar(25) NOT NULL PRIMARY KEY, FACTU_NUM_DEMANDE varchar(32) NOT NULL);
        IF COL_LENGTH('v2.FACTURE', 'FACTU_MONTANT_TTC') IS NULL ALTER TABLE v2.FACTURE ADD FACTU_MONTANT_TTC money NULL;
        IF COL_LENGTH('v2.FACTURE', 'FACTU_DATE_CREATION') IS NULL ALTER TABLE v2.FACTURE ADD FACTU_DATE_CREATION datetime NULL;
        IF COL_LENGTH('v2.FACTURE', 'FACTU_ID_CLIEN') IS NULL ALTER TABLE v2.FACTURE ADD FACTU_ID_CLIEN int NULL;
        IF COL_LENGTH('v2.FACTURE', 'FACTU_DATE_COMPTABILISATION') IS NULL ALTER TABLE v2.FACTURE ADD FACTU_DATE_COMPTABILISATION datetime NULL;
        IF COL_LENGTH('v2.FACTURE', 'FACTU_DESIGNATION_FACTURATION') IS NULL ALTER TABLE v2.FACTURE ADD FACTU_DESIGNATION_FACTURATION varchar(255) NULL;
        IF COL_LENGTH('v2.FACTURE', 'FACTU_LIGNE_ADRESSE_FACTURATION') IS NULL ALTER TABLE v2.FACTURE ADD FACTU_LIGNE_ADRESSE_FACTURATION varchar(255) NULL;
        IF COL_LENGTH('v2.FACTURE', 'FACTU_SUITE_ADRESSE_FACTURATION') IS NULL ALTER TABLE v2.FACTURE ADD FACTU_SUITE_ADRESSE_FACTURATION varchar(255) NULL;
        IF COL_LENGTH('v2.FACTURE', 'FACTU_CODE_POSTAL_FACTURATION') IS NULL ALTER TABLE v2.FACTURE ADD FACTU_CODE_POSTAL_FACTURATION varchar(10) NULL;
        IF COL_LENGTH('v2.FACTURE', 'FACTU_LOCALITE_POSTALE_FACTURATION') IS NULL ALTER TABLE v2.FACTURE ADD FACTU_LOCALITE_POSTALE_FACTURATION varchar(255) NULL;
        IF COL_LENGTH('v2.FACTURE', 'FACTU_PAYS_FACTURATION') IS NULL ALTER TABLE v2.FACTURE ADD FACTU_PAYS_FACTURATION varchar(3) NULL;
        IF COL_LENGTH('v2.FACTURE', 'FACTU_NIVEAU_RELANCE') IS NULL ALTER TABLE v2.FACTURE ADD FACTU_NIVEAU_RELANCE tinyint NOT NULL DEFAULT (0);
        IF COL_LENGTH('v2.FACTURE', 'FACTU_ID_UTLST') IS NULL ALTER TABLE v2.FACTURE ADD FACTU_ID_UTLST int NULL;
        IF COL_LENGTH('v2.FACTURE', 'FACTU_MONTANT_TVA') IS NULL ALTER TABLE v2.FACTURE ADD FACTU_MONTANT_TVA money NULL;
        IF OBJECT_ID(N'v2.ARTICLE_UTILISE') IS NULL
            CREATE TABLE v2.ARTICLE_UTILISE (ARTUT_ID_ARTUT int NOT NULL PRIMARY KEY, ARTUT_MONTANT_TTC money NOT NULL);
        IF COL_LENGTH('v2.ARTICLE_UTILISE', 'ARTUT_PRIX_UHT') IS NULL ALTER TABLE v2.ARTICLE_UTILISE ADD ARTUT_PRIX_UHT money NULL;
        IF COL_LENGTH('v2.ARTICLE_UTILISE', 'ARTUT_CODE_ARTICLE') IS NULL ALTER TABLE v2.ARTICLE_UTILISE ADD ARTUT_CODE_ARTICLE varchar(32) NULL;
        IF COL_LENGTH('v2.ARTICLE_UTILISE', 'ARTUT_DATE_CREATION') IS NULL ALTER TABLE v2.ARTICLE_UTILISE ADD ARTUT_DATE_CREATION datetime NULL;
        IF COL_LENGTH('v2.ARTICLE_UTILISE', 'ARTUT_NUMERO_FACTURE') IS NULL ALTER TABLE v2.ARTICLE_UTILISE ADD ARTUT_NUMERO_FACTURE varchar(25) NULL;
        IF COL_LENGTH('v2.ARTICLE_UTILISE', 'ARTUT_NUM_DEMANDE') IS NULL ALTER TABLE v2.ARTICLE_UTILISE ADD ARTUT_NUM_DEMANDE varchar(11) NULL;
        IF COL_LENGTH('v2.ARTICLE_UTILISE', 'ARTUT_ID_AFFRE') IS NULL ALTER TABLE v2.ARTICLE_UTILISE ADD ARTUT_ID_AFFRE int NULL;
        IF COL_LENGTH('v2.ARTICLE_UTILISE', 'ARTUT_ID_CLIEN') IS NULL ALTER TABLE v2.ARTICLE_UTILISE ADD ARTUT_ID_CLIEN int NULL;
        IF COL_LENGTH('v2.ARTICLE_UTILISE', 'ARTUT_QUANTITE') IS NULL ALTER TABLE v2.ARTICLE_UTILISE ADD ARTUT_QUANTITE smallint NULL;
        IF COL_LENGTH('v2.ARTICLE_UTILISE', 'ARTUT_COMMENTAIRE') IS NULL ALTER TABLE v2.ARTICLE_UTILISE ADD ARTUT_COMMENTAIRE varchar(8000) NULL;
        IF COL_LENGTH('v2.ARTICLE_UTILISE', 'ARTUT_LIBELLE') IS NULL ALTER TABLE v2.ARTICLE_UTILISE ADD ARTUT_LIBELLE varchar(512) NULL;
        IF COL_LENGTH('v2.ARTICLE_UTILISE', 'ARTUT_MONTANT_INPI') IS NULL ALTER TABLE v2.ARTICLE_UTILISE ADD ARTUT_MONTANT_INPI money NULL;
        IF COL_LENGTH('v2.ARTICLE_UTILISE', 'ARTUT_MONTANT_BODACC') IS NULL ALTER TABLE v2.ARTICLE_UTILISE ADD ARTUT_MONTANT_BODACC money NULL;
        IF COL_LENGTH('v2.ARTICLE_UTILISE', 'ARTUT_MONTANT_AUTRE') IS NULL ALTER TABLE v2.ARTICLE_UTILISE ADD ARTUT_MONTANT_AUTRE money NULL;
        IF COL_LENGTH('v2.ARTICLE_UTILISE', 'ARTUT_TAUX_TVA') IS NULL ALTER TABLE v2.ARTICLE_UTILISE ADD ARTUT_TAUX_TVA real NULL;
        IF OBJECT_ID(N'v2.ENCAISSEMENT') IS NULL
            CREATE TABLE v2.ENCAISSEMENT (ENCMT_ID_ENCMT int NOT NULL PRIMARY KEY, ENCMT_MONTANT money NOT NULL, ENCMT_DATE_ENCAISSEMENT datetime NOT NULL);
        IF COL_LENGTH('v2.ENCAISSEMENT', 'ENCMT_DESIGNATION_PAYEUR') IS NULL ALTER TABLE v2.ENCAISSEMENT ADD ENCMT_DESIGNATION_PAYEUR varchar(100) NULL;
        IF COL_LENGTH('v2.ENCAISSEMENT', 'ENCMT_NUMERO_TITRE') IS NULL ALTER TABLE v2.ENCAISSEMENT ADD ENCMT_NUMERO_TITRE varchar(32) NULL;
        IF COL_LENGTH('v2.ENCAISSEMENT', 'ENCMT_MODE_PAIEMENT') IS NULL ALTER TABLE v2.ENCAISSEMENT ADD ENCMT_MODE_PAIEMENT varchar(8) NULL;
        IF COL_LENGTH('v2.ENCAISSEMENT', 'ENCMT_DESIGNATION_BANQUE') IS NULL ALTER TABLE v2.ENCAISSEMENT ADD ENCMT_DESIGNATION_BANQUE varchar(100) NULL;
        IF COL_LENGTH('v2.ENCAISSEMENT', 'ENCMT_DATE_COMPTABILISATION') IS NULL ALTER TABLE v2.ENCAISSEMENT ADD ENCMT_DATE_COMPTABILISATION datetime NULL;
        IF COL_LENGTH('v2.ENCAISSEMENT', 'ENCMT_ID_UTLST') IS NULL ALTER TABLE v2.ENCAISSEMENT ADD ENCMT_ID_UTLST int NULL;
        IF COL_LENGTH('v2.ENCAISSEMENT', 'ENCMT_REMIS') IS NULL ALTER TABLE v2.ENCAISSEMENT ADD ENCMT_REMIS int NULL;
        IF COL_LENGTH('v2.ENCAISSEMENT', 'ENCMT_COMMENTAIRE') IS NULL ALTER TABLE v2.ENCAISSEMENT ADD ENCMT_COMMENTAIRE varchar(255) NULL;
        IF COL_LENGTH('v2.ENCAISSEMENT', 'ENCMT_GUID') IS NULL ALTER TABLE v2.ENCAISSEMENT ADD ENCMT_GUID varchar(36) NULL;
        -- La file NF525 que la saisie d'un encaissement remplit (SignatureNf525V2.cs ; colonnes de la copie de dev, lot 22 du plan-0b5d53ce).
        IF OBJECT_ID(N'v2.FILE_TRAITEMENT') IS NULL
            CREATE TABLE v2.FILE_TRAITEMENT (ID_FILE_TRAITEMENT int IDENTITY(1, 1) NOT NULL PRIMARY KEY, ID_DOCUMENT nvarchar(25) NOT NULL,
                TABLE_SOURCE nvarchar(15) NOT NULL, DATE_CREATION datetime NOT NULL, STATUT tinyint NOT NULL, DATE_TRAITEMENT datetime NULL);
        IF OBJECT_ID(N'v2.VENTILATION') IS NULL
            CREATE TABLE v2.VENTILATION (VENTI_ID_VENTI int NOT NULL PRIMARY KEY, VENTI_ID_ENCMT int NOT NULL, VENTI_MONTANT money NOT NULL);
        IF COL_LENGTH('v2.VENTILATION', 'VENTI_ID_AFFRE') IS NULL ALTER TABLE v2.VENTILATION ADD VENTI_ID_AFFRE int NULL;
        IF COL_LENGTH('v2.VENTILATION', 'VENTI_ID_CLIEN') IS NULL ALTER TABLE v2.VENTILATION ADD VENTI_ID_CLIEN int NULL;
        IF COL_LENGTH('v2.VENTILATION', 'VENTI_DATE_VENTILATION') IS NULL ALTER TABLE v2.VENTILATION ADD VENTI_DATE_VENTILATION datetime NULL;
        IF OBJECT_ID(N'v2.CLIENT_SOLDE') IS NULL
            CREATE TABLE v2.CLIENT_SOLDE (CLISO_DATE_SOLDE datetime NOT NULL, CLISO_MONTANT money NOT NULL, CLISO_ID_CLIEN int NOT NULL,
                CLISO_ID_UTLST int NOT NULL, CLISO_ID_CLISO int IDENTITY(4200001, 1) NOT NULL PRIMARY KEY);
        IF OBJECT_ID(N'v2.MODE_PAIEMENT') IS NULL
            CREATE TABLE v2.MODE_PAIEMENT (R_MODEPAIEME_VALEUR varchar(8) NOT NULL PRIMARY KEY, R_MODEPAIEME_LIBELLE_ECRAN varchar(35) NOT NULL);
        IF COL_LENGTH('v2.MODE_PAIEMENT', 'R_MODEPAIEME_UTILISABLE_SAISIE') IS NULL ALTER TABLE v2.MODE_PAIEMENT ADD R_MODEPAIEME_UTILISABLE_SAISIE bit NULL;
        IF COL_LENGTH('v2.MODE_PAIEMENT', 'R_MODEPAIEME_TYPE') IS NULL ALTER TABLE v2.MODE_PAIEMENT ADD R_MODEPAIEME_TYPE varchar(3) NULL;
        IF OBJECT_ID(N'v2.BANQUE') IS NULL
            CREATE TABLE v2.BANQUE (BANQU_ID_BANQU int NOT NULL PRIMARY KEY, BANQU_CODE varchar(10) NOT NULL, BANQU_NOM varchar(100) NOT NULL);
        IF COL_LENGTH('v2.BANQUE', 'BANQU_LIGNE_ADRESSE') IS NULL ALTER TABLE v2.BANQUE ADD BANQU_LIGNE_ADRESSE varchar(255) NULL;
        IF COL_LENGTH('v2.BANQUE', 'BANQU_SUITE_ADRESSE') IS NULL ALTER TABLE v2.BANQUE ADD BANQU_SUITE_ADRESSE varchar(255) NULL;
        IF COL_LENGTH('v2.BANQUE', 'BANQU_CODE_POSTAL') IS NULL ALTER TABLE v2.BANQUE ADD BANQU_CODE_POSTAL varchar(32) NULL;
        IF COL_LENGTH('v2.BANQUE', 'BANQU_LOCALITE_POSTALE') IS NULL ALTER TABLE v2.BANQUE ADD BANQU_LOCALITE_POSTALE varchar(255) NULL;
        IF COL_LENGTH('v2.BANQUE', 'BANQU_COMPTE') IS NULL ALTER TABLE v2.BANQUE ADD BANQU_COMPTE varchar(8) NULL;
        IF COL_LENGTH('v2.BANQUE', 'BANQU_JOURNAL') IS NULL ALTER TABLE v2.BANQUE ADD BANQU_JOURNAL varchar(8) NULL;
        IF COL_LENGTH('v2.BANQUE', 'BANQU_POUR_LC') IS NULL ALTER TABLE v2.BANQUE ADD BANQU_POUR_LC bit NULL DEFAULT (0);
        IF COL_LENGTH('v2.BANQUE', 'BANQU_LC_COMPTEUR') IS NULL ALTER TABLE v2.BANQUE ADD BANQU_LC_COMPTEUR bigint NULL;
        IF COL_LENGTH('v2.BANQUE', 'BANQU_LC_MODELE') IS NULL ALTER TABLE v2.BANQUE ADD BANQU_LC_MODELE varchar(60) NULL;
        IF COL_LENGTH('v2.BANQUE', 'BANQU_POUR_LC_NOTIF') IS NULL ALTER TABLE v2.BANQUE ADD BANQU_POUR_LC_NOTIF bit NULL DEFAULT (0);
        IF COL_LENGTH('v2.BANQUE', 'BANQU_POUR_LC_FOUR') IS NULL ALTER TABLE v2.BANQUE ADD BANQU_POUR_LC_FOUR bit NULL DEFAULT (0);
        IF OBJECT_ID(N'v2.MODE_PAIEMENT_BANQUE') IS NULL
            CREATE TABLE v2.MODE_PAIEMENT_BANQUE (MODBQ_MODE_PAIEMENT varchar(8) NOT NULL PRIMARY KEY, MODBQ_ID_BANQU int NOT NULL);
        IF NOT EXISTS (SELECT 1 FROM num.Compteur WHERE Type = 'FACV3')
            INSERT INTO num.Compteur (Type, Annee, Jour, Libelle, Structure, CodageAnnee, Lettre, Separateur, TailleChrono, CodeGreffe, Debut,
                                      Chrono, GestionRendus, Redirection, TableCible, ColonneCible)
            VALUES ('FACV3', YEAR(@aujourdhui), 0, 'Factures de la V3 (NUM-020)', 'LA-C', 2, 'V3-', NULL, 6, NULL, 1, NULL, 0, NULL, 'FACTURE', 'NUMERO_FACTURE');
        """;

    /// <summary>Le client en compte des sondes comptables (rec.Client : IDENTITY, l'id est posé) et son adresse par défaut ; le mode de
    /// paiement des sondes. À jouer par sp_executesql (JeuSonde.EnDeuxTemps), après la structure.</summary>
    internal static readonly string Donnees = $"""
        IF NOT EXISTS (SELECT 1 FROM rec.Client WHERE Id = {Client})
        BEGIN
            SET IDENTITY_INSERT rec.Client ON;
            INSERT INTO rec.Client (Id, Abrege, NumeroCompte, Nom, Prenom, Type, Civilite, Statut, Groupe, ModePaiement, SeuilCompte, ReleveFacture,
                                    DateDerniereModification, EstComptePc, EstCompteWeb)
            VALUES ({Client}, '{AbregeClient}', '41142001', 'CLIENT SONDE COMPTA', NULL, 'C', 'PM', 'A', 'CL', 'CH', 0, 0, @aujourdhui, 0, 0);
            SET IDENTITY_INSERT rec.Client OFF;
            INSERT INTO rec.ClientAdresse (IdClient, LigneAdresse, SuiteAdresse, CodePostal, Localite, ParDefaut, Pays)
            VALUES ({Client}, '12 rue du Bilan', 'Bâtiment S', '80000', 'AMIENS', 1, 'FRA');
        END;
        IF NOT EXISTS (SELECT 1 FROM v2.MODE_PAIEMENT WHERE R_MODEPAIEME_VALEUR = '{Mode}')
            INSERT INTO v2.MODE_PAIEMENT (R_MODEPAIEME_VALEUR, R_MODEPAIEME_LIBELLE_ECRAN, R_MODEPAIEME_UTILISABLE_SAISIE, R_MODEPAIEME_TYPE)
            VALUES ('{Mode}', 'Chèque sonde 12', 1, 'CH');
        """;
}
