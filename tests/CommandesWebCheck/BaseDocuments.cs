using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;
using RigV3.Bancs;
using RigV3.Base;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;
using RigV3.Contrats.Socle;
using RigV3.Serveur;
using RigV3.Serveur.Socle.EcransMain;
using RigV3.Serveur.Socle.Greffes;
using RigV3Desktop.Pont;

// ============================================================ 7. LES DOCUMENTS DE LA VALIDATION EN BASE (lot 2 du plan « Commandes web :
// parité complète avec NéoRIG à jour », plan-d8defb72, 03/12/2026). Sur des bases JETABLES et le vrai serveur en memoire : Valider pose
// sur CHAQUE demande d'edition le modele et l'adresse de son mail (DMNED_EMAIL_TYPE, DMNED_ADRESSE_MAIL_DESTINATAIRE) et une ligne
// DEMANDE_EDITION_EMAIL par document qui part par mail (EnvoiEditionParMailV2.cs) -- RIG v2 envoie apres le PDF, en piece jointe (decision
// du chef, msg-e8b61e68) --, l'imprimante choisie et la file d'impression du greffe (FileEdition.ResoudreAsync), la pseudo-variable
// « AUTRES INSCRIPTIONS » (EditionEtatEndettementRequi.cs:93-111, :185-193) ; « Garder par défaut » ecrit REQUI_PRINTER_DEFAULT
// (SortieEditionRequi.cs:30-41) ; la lecture des reglages d'envoi (ModelesMailRepository.cs:19-46, ImprimantesRequi.cs:19-31).
// Il faut le SQL Server de developpement : « docker compose up -d ». Identifiants des jeux : 3 180 000 et plus.
//
// L'ENTREE QUI REND CHAQUE PARTIE ROUGE si l'ecriture etait fausse :
//   - l'etat d'endettement sans adresse propre ni adresse de commande VALIDE (« pas-une-adresse ») : sans Resoudre, la commande serait
//     validee et un mail partirait sans destinataire ; l'adresse de commande « x@y » (domaine sans point) : sans Normaliser, acceptee ;
//   - l'etat SANS adresse propre et la lettre AVEC la sienne : sans AvecAdresse, l'etat partirait sans adresse ou a celle de la lettre ;
//   - l'imprimante IMP_B choisie alors que le greffe dit IMP_A : sans le choix, IMP_A serait ecrite ; IMP_FANTOME (non declaree) : sans
//     ImprimantesRequi.DeclareeAsync, une imprimante inconnue partirait au service d'edition ;
//   - REQUI_EDITION = 1 et un groupe OUVERT de la file FILE_BANC : sans ResoudreAsync, aucune file ni groupe (la plieuse ne prend rien) ;
//     le groupe ferme ensuite : sans la creation, l'edition resterait sans groupe ;
//   - une inscription N EN VIGUEUR a une AUTRE adresse du debiteur (commande N) : sans RecupListeInscriptions, pas de pseudo-variable ;
//     son jumeau, une inscription D (non commandee) ou RADIEE a une autre adresse : la pseudo-variable serait posee a tort ;
//   - le modele « FANTOME » absent du greffe : sans le controle, une ligne DEMANDE_EDITION_EMAIL sans objet ni corps ;
//   - le modele HORS_SAISIE (non utilisable en saisie) et JUD (pas du lot 1) : proposes a tort ; « proximité » : propose a tort ;
//   - « Garder par défaut » sur IMP_FANTOME : le reglage serait reecrit d'une imprimante inconnue.
internal static class BancDocuments
{
    private const string Greffe = "9318", Agent = "banc.documents";
    private const int IdV2Agent = 3180001;
    private const string Defaut = "requerant@exemple.fr", AdresseLettre = "lettre@exemple.fr";

    /// <summary>Le flux XML d'un etat d'endettement (le format de RIG_DEV) : livraison, types commandes N et V.</summary>
    private static byte[] Flux(string reference, string siren)
        => Encoding.UTF8.GetBytes($"""
            <?xml version="1.0" encoding="utf-8"?>
            <documentParIdentifiantCommande>
              <identifiantCommande><referenceCommande>{reference}</referenceCommande><dateHeureCommande>2026-09-30T08:34:26</dateHeureCommande></identifiantCommande>
              <referenceClient>1007121</referenceClient>
              <coordonneesLivraison>
                <adresseLigne1>ETUDE DOCUMENTS BANC</adresseLigne1><adresseLigne3>60 AV DE LA VALLEE</adresseLigne3>
                <codePostal>13520</codePostal><bureauDistributeur>PARADOU</bureauDistributeur><codePays>FR</codePays>
                <adresseEmail>{Defaut}</adresseEmail>
              </coordonneesLivraison>
              <document><identifiantSuiviCommande>{reference}-1</identifiantSuiviCommande>
                <identifiantDocument><typeDeProduit>ET-CP</typeDeProduit><identifiantPrivilegeNantissement><siren>{siren}</siren>
                  <nomDenoRequisition>DEBITEUR BANC</nomDenoRequisition><typePrivilege>01</typePrivilege><typePrivilege>02</typePrivilege>
                </identifiantPrivilegeNantissement></identifiantDocument><nbExemplaires>1</nbExemplaires></document>
            </documentParIdentifiantCommande>
            """);

    public static async Task JouerAsync(Action<bool, string> exiger, string racine)
    {
        void Exiger(bool ok, string quoi) => exiger(ok, "documents en base : " + quoi);

        await using var commune = await BaseJetable.CreerAsync("CwDocsCommune");
        await using var greffe = await BaseJetable.CreerAsync("CwDocsGreffe");
        await Migrateur.AppliquerAsync(commune.Connexion, Path.Combine(racine, "Base", "migrations"));
        await Migrateur.AppliquerAsync(greffe.Connexion, Path.Combine(racine, "Base", "migrations"));

        async Task Executer(string connexion, string sql, params (string Nom, object? Valeur)[] p)
        {
            await using var cn = new SqlConnection(connexion);
            await cn.OpenAsync();
            await using var cmd = new SqlCommand(sql, cn);
            foreach (var (nom, valeur) in p) cmd.Parameters.AddWithValue(nom, valeur ?? DBNull.Value);
            await cmd.ExecuteNonQueryAsync();
        }
        Task Sql(string sql, params (string Nom, object? Valeur)[] p) => LiensDuJeu.PoserAsync(greffe.Connexion, sql, () => Executer(greffe.Connexion, sql, p));
        async Task<string> Valeur(string sql)
        {
            await using var cn = new SqlConnection(greffe.Connexion);
            await cn.OpenAsync();
            await using var cmd = new SqlCommand(sql, cn);
            return Convert.ToString(await cmd.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture) ?? "";
        }
        async Task<List<string>> Lignes(string sql)
        {
            var lignes = new List<string>();
            await using var cn = new SqlConnection(greffe.Connexion);
            await cn.OpenAsync();
            await using var cmd = new SqlCommand(sql, cn);
            await using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync()) lignes.Add(Convert.ToString(r[0], System.Globalization.CultureInfo.InvariantCulture) ?? "");
            return lignes;
        }

        // L'agent (IdV2 = l'operateur de RIG v2), le greffe au catalogue.
        await Sql("""
            INSERT INTO soc.Service (CodeGreffe, Abrege, Nom) VALUES (@g, 'DOC', N'Commandes web');
            INSERT INTO soc.Role (Nom, Libelle) VALUES ('BANC_DOCS', 'Banc CommandesWeb documents');
            INSERT INTO soc.Fonction (Code,Libelle,TypeV2) VALUES ('PROC_COMMANDES_WEB','Commandes web','V3');
            INSERT INTO soc.RoleFonction (Role,Fonction) VALUES ('BANC_DOCS','PROC_COMMANDES_WEB');
            INSERT INTO soc.Compte (IdV2, CompteWindows, Nom, Prenom, Abrege, Civilite, CodeGreffe, IdService, Desactive)
            SELECT @idv2, @a, 'BANC', 'Documents', 'BDOCS', 'M.', @g, Id, 0 FROM soc.Service;
            INSERT INTO soc.CompteRole (IdCompte, Role) SELECT Id, 'BANC_DOCS' FROM soc.Compte WHERE CompteWindows = @a;
            """, ("@g", Greffe), ("@a", Agent), ("@idv2", IdV2Agent));
        var serveurBancs = new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs());
        var authentification = new SqlConnectionStringBuilder(serveurBancs.ConnectionString);
        authentification.Remove("Data Source");
        await Executer(commune.Connexion,
            "INSERT INTO soc.Greffe (CodeGreffe, Nom, Serveur, BaseV2, BaseV3, EstBeta, EstOutreMer, Fuseau, ModifiePar, ModifieLe) " +
            "VALUES (@c, @n, @s, @v2, @v3, 0, 0, 'Romance Standard Time', 'banc', SYSDATETIME());",
            ("@c", Greffe), ("@n", "Greffe du banc des documents"), ("@s", serveurBancs.DataSource), ("@v2", "RIG_BANC_" + Greffe), ("@v3", greffe.Nom));

        // Les tables V2 que la validation et son edition lisent et ecrivent, aux types de RIG_DEV (EF de NéoRIG, RigDbContext.Customizations.cs).
        await Sql("""
            CREATE TABLE v2.AFFAIRE (AFFRE_ID_AFFRE int IDENTITY(3180001, 1) NOT NULL PRIMARY KEY, AFFRE_DATE_CREATION datetime NULL);
            CREATE TABLE v2.DEMANDE (DMND_ID_DMND int IDENTITY(3180101, 1) NOT NULL PRIMARY KEY, DMND_NUM_DEMANDE varchar(11) NOT NULL,
                DMND_NOM varchar(255) NULL, DMND_NOM_UTILISATEUR varchar(255) NULL, DMND_ID_UTLST int NULL, DMND_NUM_INDICATIF varchar(14) NULL,
                DMND_ETAT_DEMANDE varchar(1) NOT NULL, DMND_EN_COURS bit NOT NULL, DMND_CODE_PROSS varchar(40) NULL, DMND_ID_AFFRE int NULL,
                DMND_DATE_CREATION datetime NULL, DMND_ID_DSRCS int NULL, DMND_ID_AUTRE int NULL);
            CREATE TABLE v2.COMMANDE_WEB (CMDWB_ID_CMDWB int NOT NULL PRIMARY KEY, CMDWB_ID_DMND int NULL, CMDWB_ORIGINE varchar(3) NOT NULL,
                CMDWB_CODE_GREFFE varchar(4) NOT NULL DEFAULT '9318',
                CMDWB_REFERENCE_COMMANDE varchar(100) NOT NULL, CMDWB_NUMERO_SUIVI varchar(100) NOT NULL, CMDWB_DATE_COMMANDE datetime NOT NULL,
                CMDWB_FAMILLE tinyint NOT NULL, CMDWB_TYPE_PRODUIT varchar(10) NOT NULL, CMDWB_SIREN varchar(9) NULL, CMDWB_DENOMINATION varchar(255) NULL,
                CMDWB_NOM_REQUERANT varchar(255) NULL, CMDWB_FLUX varbinary(max) NULL, CMDWB_ETAT char(1) NOT NULL, CMDWB_MOTIF varchar(500) NULL,
                CMDWB_DATE_TRAITEMENT datetime NULL, CMDWB_ID_UTLST int NULL, CMDWB_DATE_MODIFICATION datetime NOT NULL);
            CREATE TABLE v2.TYPE_INSCRIPTION (R_TYPEINSCRI_VALEUR varchar(5) NOT NULL PRIMARY KEY, R_TYPEINSCRI_LIBELLE_ECRAN varchar(35) NOT NULL,
                R_TYPEINSCRI_PARIS varchar(16) NULL);
            INSERT INTO v2.TYPE_INSCRIPTION VALUES ('N', 'Nantissement fonds de commerce', '01'), ('V', 'Privilège de vendeur', '02'),
                ('D', 'Déclaration de créance', '20');
            CREATE TABLE v2.PARAMETRE_EDITION (PRMED_CODE varchar(40) NOT NULL PRIMARY KEY, PRMED_LIBELLE varchar(100) NOT NULL,
                PRMED_RECTO_VERSO bit NOT NULL, PRMED_CODE_PROCESSUS varchar(40) NULL, PRMED_CODE_MAQUETTE varchar(40) NULL,
                PRMED_TYPE_GENERATION varchar(15) NULL, PRMED_TYPE_PAPIER varchar(10) NULL);
            INSERT INTO v2.PARAMETRE_EDITION VALUES ('LOT2_ETAT_END_RSM', 'Etat d''endettement', 1, 'ETAT_ENDETTEMENT', 'LOT2_ETAT_END_RSM', 'FUSION_RIG', 'SECURISE');
            CREATE TABLE v2.CODE_MODELE_DOC (R_CODEMODELE_VALEUR varchar(50) NOT NULL PRIMARY KEY, R_CODEMODELE_LIBELLE_ECRAN varchar(35) NOT NULL);
            INSERT INTO v2.CODE_MODELE_DOC VALUES ('EFORMA1_3_IMP', 'lettre d''envoi REQUI ');
            CREATE TABLE v2.INFO_DESTINATAIRE (INFDS_ID_INFDS int IDENTITY(3180201, 1) NOT NULL PRIMARY KEY, INFDS_TRANSMISSION varchar(3) NULL,
                INFDS_DATE_EN_TETE datetime NULL, INFDS_NOM_DESTINATAIRE varchar(255) NULL, INFDS_FORMAT_NON_STRUCTURE bit NULL,
                INFDS_BLOC_ADRESSE varchar(800) NULL, INFDS_CODE_POSTAL varchar(9) NULL, INFDS_LOCALITE_POSTALE varchar(35) NULL, INFDS_CLIENT bit NULL);
            CREATE TABLE v2.LIGNE_EDITION (LGEDT_ID_LGEDT int IDENTITY(3180301, 1) NOT NULL PRIMARY KEY, LGEDT_ID_DMND int NULL,
                LGEDT_CODE_MODELE_DOC varchar(50) NULL, LGEDT_TRANSMISSION varchar(3) NULL, LGEDT_NUM_ORDRE smallint NULL, LGEDT_NOMBRE smallint NULL,
                LGEDT_ETAT_EDT varchar(1) NULL, LGEDT_ETAT varchar(1) NULL, LGEDT_ETAT_TRS varchar(1) NULL, LGEDT_SCEAU varchar(100) NULL,
                LGEDT_IMP_BAC varchar(20) NULL, LGEDT_DESTINATION_PHYSIQUE varchar(255) NULL, LGEDT_RECTO_VERSO bit NULL, LGEDT_ID_INFDS int NULL,
                LGEDT_ID_UTLST int NULL);
            CREATE TABLE v2.DEMANDE_EDITION (DMNED_ID_DMNED int IDENTITY(3180401, 1) NOT NULL PRIMARY KEY, DMNED_ID_DMND int NULL,
                DMNED_DATE_CREATION datetime NULL, DMNED_PHASE_TRAITEMENT varchar(10) NULL, DMNED_LIBELLE_DOCUMENT varchar(255) NULL,
                DMNED_CODE_MAQUETTE varchar(40) NULL, DMNED_TYPE_PAPIER varchar(10) NULL, DMNED_NOMBRE_EXEMPLAIRE smallint NULL,
                DMNED_ID_LGEDT int NULL, DMNED_CODE_PROCESSUS varchar(40) NULL, DMNED_TYPE_GENERATION varchar(32) NULL,
                DMNED_PARAMETRE_GENERATION varchar(max) NULL, DMNED_CODE_ENTITE_SOURCE varchar(16) NULL, DMNED_VALEUR_ID_SOURCE varchar(40) NULL,
                DMNED_LIBELLE_SOURCE varchar(max) NULL, DMNED_LES_NUMEROS varchar(128) NULL, DMNED_DESIGNATION_DESTINATAIRE varchar(255) NULL,
                DMNED_BLOC_ADRESSE_DESTINATAIRE varchar(800) NULL, DMNED_IMPRIMANTE varchar(255) NULL, DMNED_LOT varchar(255) NULL,
                DMNED_NUM_GROUPE varchar(40) NULL, DMNED_IMPRESSION bit NULL, DMNED_EMAIL_TYPE varchar(40) NULL,
                DMNED_ADRESSE_MAIL_DESTINATAIRE varchar(1000) NULL);
            CREATE TABLE v2.DEMANDE_EDITION_EMAIL (DMEEE_ID_DMEEE int IDENTITY(3180501, 1) NOT NULL PRIMARY KEY, DMEEE_ID_DMNED int NOT NULL,
                DMEEE_TYPE varchar(40) NOT NULL, DMEEE_SUJET varchar(200) NOT NULL, DMEEE_CORPS varchar(4000) NOT NULL, DMEEE_FROM varchar(200) NULL,
                DMEEE_COPY_TO varchar(max) NULL, DMEEE_CORPS_HTML bit NOT NULL, DMEEE_TO varchar(max) NULL, DMEEE_DATE_CREATION datetime NOT NULL,
                DMEEE_DATE_ENVOI datetime NULL, DMEEE_ERREUR varchar(1000) NULL,
                -- NOT NULL SANS le DEFAULT ((0)) de RIG_DEV, comme la base V3 de dev (mesure au bureau cache le 03/12/2026 : « Cannot insert the value NULL »).
                DMEEE_IS_ENVOI_MAIL_FORMAT_ORIGINE bit NOT NULL);
            CREATE TABLE v2.COMMANDE_ETAT_ENDETTEMENT (CMDEND_ID_CMDEND int IDENTITY(3180601, 1) NOT NULL PRIMARY KEY, CMDEND_ID_ENTRP int NULL,
                CMDEND_ID_DMND int NOT NULL, CMDEND_TYPE_INS_CMND varchar(max) NOT NULL, CMDEND_KBIS bit NOT NULL, CMDEND_ETAT_TRAITEMENT varchar(2) NOT NULL,
                CMDEND_ORIGINE varchar(50) NULL, CMDEND_ID_DBEND int NULL, CMDEND_ID_ADRBS_CONCERNANT int NULL, CMDEND_CERTIF_NON_FAILLITE bit NOT NULL);
            CREATE TABLE v2.PSEUDO_VARIABLE (PSDVR_CPT int IDENTITY(3180701, 1) NOT NULL PRIMARY KEY, PSDVR_ID_DEMANDE int NOT NULL,
                PSDVR_NOM_VARIABLE varchar(50) NOT NULL, PSDVR_VALEUR_VARIABLE varchar(max) NULL);
            CREATE TABLE v2.IMPRIMANTE_PS (R_IMPRIMANTE_VALEUR varchar(255) NOT NULL PRIMARY KEY, R_IMPRIMANTE_ACTIVATION bit NOT NULL);
            INSERT INTO v2.IMPRIMANTE_PS VALUES ('IMP_A', 1), ('IMP_B', 1), ('proximité', 1), ('IMP_INACTIVE', 0);
            CREATE TABLE v2.LOT (LOT_NOM varchar(255) NOT NULL PRIMARY KEY, LOT_NOM_IMPRIMANTE varchar(255) NULL);
            INSERT INTO v2.LOT VALUES ('FILE_BANC', 'IMP_DE_LA_FILE');
            CREATE TABLE v2.GROUPE_IMPRESSION (GPIMP_NUM_GROUPE varchar(40) NOT NULL PRIMARY KEY, GPIMP_NOM_LOT varchar(255) NULL,
                GPIMP_DATE_DEBUT datetime NULL, GPIMP_DATE_FIN datetime NULL, GPIMP_NOM_IMPRIMANTE varchar(255) NULL, GPIMP_PHASE_TRAITEMENT varchar(10) NULL);
            INSERT INTO v2.GROUPE_IMPRESSION VALUES ('G-ANCIEN', 'FILE_BANC', '20260901', NULL, 'IMP_A', 'I'), ('G-OUVERT', 'FILE_BANC', '20261001', NULL, 'IMP_A', 'I'),
                ('G-FERME', 'FILE_BANC', '20261101', '20261102', 'IMP_A', 'I');
            CREATE TABLE v2.PARAMETRE_LIGNE_EDITION (PLGEDT_ID_PLGEDT int NOT NULL PRIMARY KEY, PLGEDT_CODE_PROC varchar(40) NOT NULL,
                PLGEDT_CODE_MODELE_DOC varchar(50) NOT NULL, PLGEDT_EMAIL_TYPE varchar(40) NULL);
            INSERT INTO v2.PARAMETRE_LIGNE_EDITION VALUES (1, 'REQUI', 'LOT2_ETAT_END_RSM', 'RCS'), (2, 'REQUI', 'LOT2_ETAT_END_RSM', 'RCS_LETTRE'),
                (3, 'AUTRE', 'EFORMA1_3_IMP', 'RCS'), (4, 'REQUI', 'ACNF_1_IMP', NULL);
            CREATE TABLE v2.DEBITEUR_END (DBEND_ID_DBEND int NOT NULL PRIMARY KEY, DBEND_ID_RPRTR int NULL, DBEND_ID_INSCR int NULL, DBEND_ID_ADRBS int NULL,
                DBEND_DESIGNATION varchar(128) NULL, DBEND_NUM_SIREN varchar(10) NULL, DBEND_DENOMINATION varchar(max) NULL);
            CREATE TABLE v2.RADIATION_TOTALE (RDTTL_ID_RDTTL int NOT NULL PRIMARY KEY, RDTTL_ID_INSCR int NULL, RDTTL_DATE_RADIATION datetime NULL);
            -- La recherche du debiteur par l'ecran (celle de « Réquisitions », LectureEntreprisesRequi.cs) : procedures collectives, date de travail.
            CREATE TABLE v2.PROCEDURE_COLLECTIVE (PRCLL_ID_PRCLL int NOT NULL PRIMARY KEY, PRCLL_ID_RPRTR int NULL, PRCLL_NON_DIFFUSABLE bit NULL,
                PRCLL_ID_NINSC int NULL, PRCLL_ETAT_PC varchar(1) NULL, PRCLL_CODE_CLOTURE varchar(5) NULL, PRCLL_NOM_AFFAIRE varchar(255) NULL);
            CREATE TABLE v2.CODE_CLOTURE (R_CODECLOTUR_VALEUR varchar(5) NOT NULL PRIMARY KEY, R_CODECLOTUR_ARRET_DIFF_INFO bit NULL);
            INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, TailleChrono, Debut) VALUES ('DMD', YEAR(GETDATE()), 'LAQC', 2, 'D', 5, 1);
            INSERT INTO soc.Reglage (Code, Libelle, Valeur) VALUES ('NOM_FICHIER_SIGNATURE', 'Signature', 'Signature'),
                ('REQUI_PRINTER_DEFAULT', 'Imprimante par défaut', 'IMP_A'), ('REQUI_EDITION', 'Edition REQUI', '1'),
                ('REQUI_FILE_AMITEL', 'File Amitel', 'FILE_BANC');
            INSERT INTO soc.ModeleMessage (Type, Sujet, Corps, CorpsHtml, Expediteur, Copie, Lot1, UtilisableEnSaisie, LibelleEcran) VALUES
                ('RCS', 'Votre état d''endettement $$NUM_DEMANDE$$', 'Veuillez trouver ci-joint le document.', 0, 'greffe@exemple.fr', 'archives@exemple.fr', 1, 1, 'Envoi RCS'),
                ('RCS_LETTRE', 'Lettre d''accompagnement', '<p>Lettre jointe.</p>', 1, 'greffe@exemple.fr', NULL, 1, 1, NULL),
                ('HORS_SAISIE', 'Hors saisie', 'Corps', 0, NULL, NULL, 1, 0, 'Hors saisie'),
                ('JUD', 'Judiciaire', 'Corps', 0, NULL, NULL, 0, 1, 'Judiciaire');
            """);

        // Deux debiteurs : ALPHA (siege 3180801) a une inscription N au siege, une N (en vigueur) a une AUTRE adresse -> « AUTRES
        // INSCRIPTIONS » ; BETA (siege 3180802) une N au siege, une D (non commandee) et une N RADIEE a une autre adresse -> rien.
        await Sql("""
            INSERT INTO ref.TypeVoie (Code) SELECT v.c FROM (VALUES ('RUE')) AS v (c) WHERE NOT EXISTS (SELECT 1 FROM ref.TypeVoie WHERE Code = v.c);
            SET IDENTITY_INSERT rcs.Adresse ON;
            INSERT INTO rcs.Adresse (Id, NumeroVoie, TypeVoie, NomVoie, CodePostal, Localite) VALUES
                (3180801, '1', 'RUE', 'DU SIEGE ALPHA', '13520', 'PARADOU'), (3180802, '2', 'RUE', 'DU SIEGE BETA', '13520', 'PARADOU'),
                (3180803, '3', 'RUE', 'AILLEURS', '13520', 'PARADOU');
            SET IDENTITY_INSERT rcs.Adresse OFF;
            INSERT INTO ref.FormeJuridique (Code) SELECT v.c FROM (VALUES ('RL'), ('ZZ')) AS v (c) WHERE NOT EXISTS (SELECT 1 FROM ref.FormeJuridique WHERE Code = v.c);
            SET IDENTITY_INSERT rcs.Personne ON;
            INSERT INTO rcs.Personne (Id, Nature) VALUES (3180001, 'Morale'), (3180002, 'Morale');
            SET IDENTITY_INSERT rcs.Personne OFF;
            SET IDENTITY_INSERT rcs.Identite ON;
            INSERT INTO rcs.Identite (IdPersonne, Id, SirenDeclare, Civilite, Denomination, FormeJuridique, IdAdresse) VALUES
                (3180001, 3180001, '418000001', NULL, 'ALPHA DOCUMENTS SARL', 'RL', 3180801), (3180002, 3180002, '418000002', NULL, 'BETA DOCUMENTS SAS', 'ZZ', 3180802);
            SET IDENTITY_INSERT rcs.Identite OFF;
            SET IDENTITY_INSERT rcs.Dossier ON;
            INSERT INTO rcs.Dossier (Id, IdIdentite, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation, EstSansActivite, ModifieLe, EtatDossier, EstSirenProvisoire, EstAccre, EstAutoEntrepreneur, EstEirl, EstAutoEntrepreneurRegularise) VALUES
                (3180001, 3180001, 'B1', '2019B18001', '418000001', '20190312', 'C', 0, '20190312', '1', 0, 0, 0, 0, 0),
                (3180002, 3180002, 'B1', '2021B18002', '418000002', '20210601', 'C', 0, '20210601', '1', 0, 0, 0, 0, 0);
            SET IDENTITY_INSERT rcs.Dossier OFF;
            SET IDENTITY_INSERT rec.Inscription ON;
            INSERT INTO rec.Inscription (Id, NumeroInscription, TypeInscription, ParTransfert, DateInscription, DatePeremption, Renouvelable, EtatInfo, DateDiffusion) VALUES
                (3180901, '2020N00001', 'N', 0, '20200101', NULL, 0, 'C', '20200101'),
                (3180902, '2020N00002', 'N', 0, '20200101', NULL, 0, 'C', '20200101'),
                (3180903, '2021N00003', 'N', 0, '20210101', NULL, 0, 'C', '20210101'),
                (3180904, '2021D00004', 'D', 0, '20210101', NULL, 0, 'C', '20210101'),
                (3180905, '2021N00005', 'N', 0, '20210101', NULL, 0, 'C', '20210101');
            SET IDENTITY_INSERT rec.Inscription OFF;
            INSERT INTO v2.DEBITEUR_END VALUES
                (3181001, 3180001, 3180901, 3180801, 'ALPHA DESIGNATION', '418000001', 'ALPHA DEBITEUR'),
                (3181002, 3180001, 3180902, 3180803, 'ALPHA AILLEURS', '418000001', NULL),
                (3181003, 3180002, 3180903, 3180802, 'BETA DESIGNATION', '418000002', NULL),
                (3181004, 3180002, 3180904, 3180803, 'BETA AILLEURS', '418000002', NULL),
                (3181005, 3180002, 3180905, 3180803, 'BETA RADIEE', '418000002', NULL);
            INSERT INTO v2.RADIATION_TOTALE VALUES (3181101, 3180905, '20220101');
            """);
        await Sql(BancAutomate.SchemaCertificats);
        await Sql("INSERT INTO soc.Reglage(Code,Libelle,Valeur) VALUES ('CERTIF_NON_RCS_RSAC_ACTIF','Certificats RCS et RSAC','1')");
        async Task Commande(int id, string reference, string siren)
            => await Sql("""
                INSERT INTO v2.COMMANDE_WEB (CMDWB_ID_CMDWB, CMDWB_ORIGINE, CMDWB_REFERENCE_COMMANDE, CMDWB_NUMERO_SUIVI, CMDWB_DATE_COMMANDE,
                    CMDWB_FAMILLE, CMDWB_TYPE_PRODUIT, CMDWB_SIREN, CMDWB_DENOMINATION, CMDWB_FLUX, CMDWB_ETAT, CMDWB_DATE_MODIFICATION)
                VALUES (@id, 'IG', @r, @r, '20260930 08:34', 2, 'ET-CP', @s, 'DEBITEUR BANC', CONVERT(varbinary(max), @flux), 'A', '20260930')
                """, ("@id", id), ("@r", reference), ("@s", siren), ("@flux", Flux(reference, siren)));
        await Commande(3180401, "IG-60930-DOC1", "418000001");
        await Commande(3180402, "IG-60930-DOC2", "418000002");
        await Commande(3180403, "IG-60930-DOC3", "418000001");
        await Commande(3180404, "IG-60930-DOC4", "418000001");
        await Commande(3180405, "IG-60930-DOC5", "418000001");
        await Commande(3180406, "IG-60930-DOC6", "418000001");
        await Commande(3180407, "IG-60930-DOC7", "418000001");

        await using var app = ServeurRig.Construire(["--environment", "Development"], s =>
        {
            s.WebHost.UseTestServer();
            s.Logging.SetMinimumLevel(LogLevel.Critical);
            s.Configuration["ConnectionStrings:RigV3"] = commune.Connexion;
            s.Configuration[RigV3.Serveur.Recopie.SourcesCommunes.ReglageCommun] = commune.Connexion;
            s.Configuration[CatalogueGreffes.CleAuthentification] = authentification.ConnectionString;
        });
        await app.StartAsync();
        var http = app.GetTestClient();
        http.DefaultRequestHeaders.Add(RoutesIdentite.EnTeteCompte, Agent);
        var json = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        async Task<(HttpStatusCode Statut, ResultatGeste? R)> Poster(string route, GesteEcran geste)
        {
            var reponse = await http.PostAsJsonAsync(RoutesEcransMain.Pour(route, Greffe), geste, json);
            var corps = await reponse.Content.ReadAsStringAsync();
            return (reponse.StatusCode, corps.Contains("\"fait\"", StringComparison.Ordinal)
                ? JsonSerializer.Deserialize<ResultatGeste>(corps, json) : new ResultatGeste(false, $"HTTP {(int)reponse.StatusCode} « {corps} »"));
        }
        GesteEcran Validation(int id, string? imprimante, string? adresse, params EnvoiDocument[] envois)
        {
            var valeurs = new Dictionary<string, string>
            {
                [RoutesTraitementCommandesWeb.ChampDossier] = id == 3180402 ? "3180002" : "3180001",
                [RoutesTraitementCommandesWeb.ChampTypes] = "N,V", [RoutesTraitementCommandesWeb.ChampQuantite] = "2",
            };
            if (imprimante is not null) valeurs[RoutesEnvoisCommandesWeb.ChampImprimante] = imprimante;
            if (adresse is not null) valeurs[RoutesEnvoisCommandesWeb.ChampAdresseMail] = adresse;
            if (envois.Length > 0) valeurs[RoutesEnvoisCommandesWeb.ChampEnvois] = JsonSerializer.Serialize(envois, json);
            return new GesteEcran(TypeGeste.Decider, [id.ToString(System.Globalization.CultureInfo.InvariantCulture)], valeurs) { Nom = "Valider" };
        }
        EnvoiDocument Etat(string modele, string adresse = "") => new(EcritureCommandesWeb.MaquetteEtatEndettement, "État d'endettement", modele, adresse);
        EnvoiDocument Lettre(string modele, string adresse = "") => new(EcritureCommandesWeb.MaquetteLettre, "Lettre d'accompagnement", modele, adresse);
        Task<string> Etat_(int id) => Valeur($"SELECT CMDWB_ETAT FROM v2.COMMANDE_WEB WHERE CMDWB_ID_CMDWB = {id}");
        Task<string> Ecrit() => Valeur("SELECT CONCAT((SELECT COUNT(*) FROM v2.DEMANDE), '|', (SELECT COUNT(*) FROM v2.DEMANDE_EDITION), '|', " +
                                       "(SELECT COUNT(*) FROM v2.DEMANDE_EDITION_EMAIL), '|', (SELECT COUNT(*) FROM soc.Journal))");
        Task<List<string>> Editions(int id) => Lignes($"""
            SELECT CONCAT(e.DMNED_CODE_MAQUETTE, '|', ISNULL(e.DMNED_EMAIL_TYPE, '(null)'), '|', ISNULL(e.DMNED_ADRESSE_MAIL_DESTINATAIRE, '(null)'), '|',
                          ISNULL(e.DMNED_IMPRIMANTE, '(null)'), '|', ISNULL(e.DMNED_LOT, '(null)'), '|', ISNULL(e.DMNED_NUM_GROUPE, '(null)'), '|',
                          ISNULL(CAST(e.DMNED_IMPRESSION AS int), -1), '|', ISNULL(l.LGEDT_DESTINATION_PHYSIQUE, '-'))
            FROM v2.DEMANDE_EDITION AS e JOIN v2.COMMANDE_WEB AS w ON w.CMDWB_ID_DMND = e.DMNED_ID_DMND
            LEFT JOIN v2.LIGNE_EDITION AS l ON l.LGEDT_ID_LGEDT = e.DMNED_ID_LGEDT
            WHERE w.CMDWB_ID_CMDWB = {id} ORDER BY e.DMNED_ID_DMNED
            """);
        Task<List<string>> Mails(int id) => Lignes($"""
            SELECT CONCAT(e.DMNED_CODE_MAQUETTE, '|', m.DMEEE_TYPE, '|', m.DMEEE_TO, '|', m.DMEEE_SUJET, '|', m.DMEEE_CORPS, '|', ISNULL(m.DMEEE_FROM, '(null)'),
                          '|', ISNULL(m.DMEEE_COPY_TO, '(null)'), '|', CAST(m.DMEEE_CORPS_HTML AS int), '|', CASE WHEN m.DMEEE_DATE_ENVOI IS NULL THEN 'a envoyer' ELSE 'envoye' END)
            FROM v2.DEMANDE_EDITION_EMAIL AS m JOIN v2.DEMANDE_EDITION AS e ON e.DMNED_ID_DMNED = m.DMEEE_ID_DMNED
            JOIN v2.COMMANDE_WEB AS w ON w.CMDWB_ID_DMND = e.DMNED_ID_DMND WHERE w.CMDWB_ID_CMDWB = {id} ORDER BY m.DMEEE_ID_DMEEE
            """);
        Task<string> Autres(int id) => Valeur($"""
            SELECT CONCAT(COUNT(*), '|', MAX(p.PSDVR_VALEUR_VARIABLE)) FROM v2.PSEUDO_VARIABLE AS p JOIN v2.COMMANDE_WEB AS w ON w.CMDWB_ID_DMND = p.PSDVR_ID_DEMANDE
            WHERE w.CMDWB_ID_CMDWB = {id} AND p.PSDVR_NOM_VARIABLE = 'AUTRES INSCRIPTIONS'
            """);
        Task<string> CommandeEtat(int id) => Valeur($"""
            SELECT CONCAT(ISNULL(CAST(k.CMDEND_ID_DBEND AS varchar(10)), '(null)'), '|', ISNULL(CAST(k.CMDEND_ID_ADRBS_CONCERNANT AS varchar(10)), '(null)'), '|',
                          (SELECT e.DMNED_LIBELLE_SOURCE FROM v2.DEMANDE_EDITION AS e WHERE e.DMNED_ID_DMND = k.CMDEND_ID_DMND AND e.DMNED_CODE_MAQUETTE = 'LOT2_ETAT_END_RSM'))
            FROM v2.COMMANDE_ETAT_ENDETTEMENT AS k JOIN v2.COMMANDE_WEB AS w ON w.CMDWB_ID_DMND = k.CMDEND_ID_DMND WHERE w.CMDWB_ID_CMDWB = {id}
            """);

        // Une lettre ne suffit jamais (NéoRIG 75b5223b3, DocumentsValidation.RienADelivrer).
        var tentative = Validation(3180401, null, null);
        var sansEtat = tentative with { Valeurs = new Dictionary<string, string>(tentative.Valeurs)
        {
            [RoutesEnvoisCommandesWeb.ChampPieces] = JsonSerializer.Serialize(new[] {
                new ChoixPieceCommande(3180401, EcritureCommandesWeb.MaquetteEtatEndettement, true) })
        }};
        var avantRetrait = await Ecrit();
        var retrait = await Poster(RoutesTraitementCommandesWeb.Valider, sansEtat);
        Exiger(retrait.Statut == HttpStatusCode.UnprocessableEntity && await Etat_(3180401) == "A" && await Ecrit() == avantRetrait,
            "retrait de la seule pièce délivrable refusé sans validation ni sortie");

        // --- A. LES REGLAGES D'ENVOI LUS : modeles du lot 1 utilisables en saisie, tries ; le modele de la maquette, la premiere ligne
        // REQUI l'emporte ; les imprimantes actives sans « proximité » ; la sortie : l'imprimante du greffe et la file Amitel.
        var lus = await http.GetFromJsonAsync<EnvoisCommandesWebLus>(RoutesEcransMain.Pour(RoutesEnvoisCommandesWeb.Reglages, Greffe), json);
        Exiger(lus is not null && string.Join(",", lus.Modeles.Select(m => m.Type)) == "RCS,RCS_LETTRE"
               && lus.Modeles[0] == new ModeleMailLu("RCS", "Envoi RCS", "Votre état d'endettement $$NUM_DEMANDE$$")
               && string.Join(",", lus.ParMaquette.Select(kv => $"{kv.Key}={kv.Value}")) == "LOT2_ETAT_END_RSM=RCS"
               && string.Join(",", lus.Imprimantes) == "IMP_A,IMP_B" && lus.Imprimante == "IMP_A" && lus.File == "FILE_BANC"
               && !lus.EnvoiParDefaut && lus.Panne is null,
            $"reglages d'envoi lus (modeles {string.Join(",", lus?.Modeles.Select(m => m.Type) ?? [])}, par maquette "
            + $"{string.Join(",", lus?.ParMaquette.Select(kv => $"{kv.Key}={kv.Value}") ?? [])}, imprimantes {string.Join(",", lus?.Imprimantes ?? [])}, "
            + $"imprimante {lus?.Imprimante}, file {lus?.File}, d'office {lus?.EnvoiParDefaut}, panne {lus?.Panne})");

        // --- B. LES REFUS AVANT TOUTE ECRITURE : l'adresse de la commande invalide, un document par mail sans adresse valide.
        async Task Refus(string quoi, GesteEcran geste, string message)
        {
            var avant = await Ecrit();
            var (s, r) = await Poster(RoutesTraitementCommandesWeb.Valider, geste);
            Exiger(s == HttpStatusCode.UnprocessableEntity && r is { Fait: false } && r.Message == message && await Ecrit() == avant
                   && await Etat_(3180401) == "A",
                $"Valider, {quoi} : refuse (422) au message de NéoRIG, rien d'ecrit ({(int)s} « {r?.Message} »)");
        }
        await Refus("adresse de commande « x@y » sans domaine", Validation(3180401, null, "x@y", Etat("RCS")),
                    EnvoisCommandesWeb.AdresseInvalide("x@y"));
        await Refus("etat par mail, adresse « pas-une-adresse » et aucune adresse de commande",
                    Validation(3180401, null, null, Etat("RCS", "pas-une-adresse")), EnvoisCommandesWeb.AdresseRequise("État d'endettement"));
        await Refus("etat par mail sans adresse, ni la sienne ni celle de la commande", Validation(3180401, null, "", Etat("RCS")),
                    EnvoisCommandesWeb.AdresseRequise("État d'endettement"));

        // --- C. LE JUMEAU ACCEPTE : l'etat part a l'adresse de la commande (« ; » et blancs normalises), la lettre a la sienne ; imprimante
        // IMP_B choisie (le greffe dit IMP_A) ; file FILE_BANC, le groupe ouvert le plus recent (G-OUVERT) ; AUTRES INSCRIPTIONS posee.
        var (sC, rC) = await Poster(RoutesTraitementCommandesWeb.Valider,
            Validation(3180401, "IMP_B", $" {Defaut} ; copie@exemple.fr ", Etat("RCS"), Lettre("RCS_LETTRE", AdresseLettre)));
        var editionsC = await Editions(3180401);
        var mailsC = await Mails(3180401);
        var adresseC = $"{Defaut};copie@exemple.fr";
        Exiger(sC == HttpStatusCode.OK && rC is { Fait: true, Avertissement: false } && await Etat_(3180401) == "V"
               && string.Join(" / ", editionsC) == $"EFORMA1_3_IMP|RCS_LETTRE|{AdresseLettre}|IMP_B|FILE_BANC|G-OUVERT|1|IMP_B / "
                                                 + $"LOT2_ETAT_END_RSM|RCS|{adresseC}|IMP_B|FILE_BANC|G-OUVERT|1|-",
            $"Valider avec mail et imprimante : chaque demande d'edition porte son modele, son adresse, l'imprimante choisie, la file et le "
            + $"groupe ouvert ({(int)sC} « {rC?.Message} » ; {string.Join(" / ", editionsC)})");
        Exiger(string.Join(" / ", mailsC) == $"EFORMA1_3_IMP|RCS_LETTRE|{AdresseLettre}|Lettre d'accompagnement|<p>Lettre jointe.</p>|greffe@exemple.fr|(null)|1|a envoyer / "
                                           + $"LOT2_ETAT_END_RSM|RCS|{adresseC}|Votre état d'endettement $$NUM_DEMANDE$$|Veuillez trouver ci-joint le document.|"
                                           + "greffe@exemple.fr|archives@exemple.fr|0|a envoyer"
               && rC?.Message is { } mC && mC.EndsWith($" Les documents partiront aussi par mail à {adresseC}, {AdresseLettre}.", StringComparison.Ordinal),
            $"Valider avec mail : une ligne DEMANDE_EDITION_EMAIL par document, au modele du greffe (objet, corps, expediteur, copie), a son "
            + $"adresse, a envoyer par RIG v2 ; le message le dit ({string.Join(" / ", mailsC)} ; « {rC?.Message} »)");
        Exiger(await Autres(3180401) == "1|il existe des inscriptions sur d'autres adresses."
               && await CommandeEtat(3180401) == "3181001|3180801|ALPHA DEBITEUR",
            $"etat d'endettement d'ALPHA (une N en vigueur a une autre adresse) : AUTRES INSCRIPTIONS posee, la commande sur le debiteur et "
            + $"l'adresse du siege, la denomination du debiteur en source ({await Autres(3180401)} ; {await CommandeEtat(3180401)})");

        // --- D. LE JUMEAU SANS MAIL, groupe ferme : BETA (une D non commandee, une N radiee ailleurs) -> pas d'AUTRES INSCRIPTIONS ; sans
        // imprimante choisie, celle du greffe (IMP_A) ; sans groupe ouvert, un groupe NEUF de la file, a l'imprimante de l'edition.
        await Sql("UPDATE v2.GROUPE_IMPRESSION SET GPIMP_DATE_FIN = '20261201' WHERE GPIMP_NUM_GROUPE IN ('G-OUVERT', 'G-ANCIEN')");
        var (sD, rD) = await Poster(RoutesTraitementCommandesWeb.Valider, Validation(3180402, null, Defaut));
        var editionsD = await Editions(3180402);
        var groupeD = await Valeur("SELECT CONCAT(COUNT(*), '|', MAX(GPIMP_NUM_GROUPE), '|', MAX(GPIMP_NOM_IMPRIMANTE), '|', MAX(GPIMP_PHASE_TRAITEMENT), '|', "
                                   + "MAX(CASE WHEN GPIMP_DATE_FIN IS NULL THEN 'ouvert' ELSE 'ferme' END)) FROM v2.GROUPE_IMPRESSION "
                                   + "WHERE GPIMP_NUM_GROUPE NOT IN ('G-ANCIEN', 'G-OUVERT', 'G-FERME')");
        var neuf = groupeD.Split('|').ElementAtOrDefault(1) ?? "?";
        Exiger(sD == HttpStatusCode.OK && rD is { Fait: true, Avertissement: false } && groupeD == $"1|{neuf}|IMP_A|I|ouvert" && Guid.TryParse(neuf, out _)
               && neuf == neuf.ToUpperInvariant()
               && string.Join(" / ", editionsD) == $"EFORMA1_3_IMP|(null)|(null)|IMP_A|FILE_BANC|{neuf}|1|IMP_A / LOT2_ETAT_END_RSM|(null)|(null)|IMP_A|FILE_BANC|{neuf}|1|-"
               && (await Mails(3180402)).Count == 0 && await Autres(3180402) == "0|" && rD.Message?.Contains("par mail", StringComparison.Ordinal) == false,
            $"Valider sans mail ni imprimante, aucun groupe ouvert : l'imprimante du greffe, un groupe neuf de la file, ni mail ni AUTRES "
            + $"INSCRIPTIONS (D non commandee, N radiee) ({(int)sD} « {rD?.Message} » ; groupe {groupeD} ; {string.Join(" / ", editionsD)} ; {await Autres(3180402)})");

        // --- E. IMPRIMANTE NON DECLAREE : la commande est validee, rien n'est edite ni envoye, et le message le dit.
        var (sE, rE) = await Poster(RoutesTraitementCommandesWeb.Valider, Validation(3180403, "IMP_FANTOME", Defaut, Etat("RCS")));
        Exiger(sE == HttpStatusCode.OK && rE is { Fait: true, Avertissement: true } && await Etat_(3180403) == "V" && (await Editions(3180403)).Count == 0
               && (await Mails(3180403)).Count == 0
               && rE.Message?.Contains(EcritureCommandesWeb.NonEditable("l'imprimante IMP_FANTOME n'est pas déclarée pour ce greffe"), StringComparison.Ordinal) == true
               && rE.Message.EndsWith(EnvoisCommandesWeb.NonEnvoye("les documents n'ont pas été édités"), StringComparison.Ordinal),
            $"Valider sur l'imprimante IMP_FANTOME (non declaree) : validee, rien d'edite ni envoye, dit au mot pres ({(int)sE} « {rE?.Message} »)");

        // --- F. MODELE ABSENT DU GREFFE : les documents sont edites (le modele ecrit sur la ligne), aucun mail n'est demande, et c'est dit.
        var (sF, rF) = await Poster(RoutesTraitementCommandesWeb.Valider, Validation(3180404, null, Defaut, Etat("FANTOME"), Lettre("RCS_LETTRE")));
        Exiger(sF == HttpStatusCode.OK && rF is { Fait: true, Avertissement: true } && (await Editions(3180404)).Count == 2 && (await Mails(3180404)).Count == 0
               && rF.Message?.EndsWith(EnvoisCommandesWeb.NonEnvoye("le modèle de mail « FANTOME » n'est pas paramétré pour ce greffe"), StringComparison.Ordinal) == true,
            $"Valider avec le modele FANTOME : documents edites, aucun mail (tout ou rien), dit au mot pres ({(int)sF} « {rF?.Message} »)");

        // --- G. « GARDER PAR DEFAUT » : une imprimante non declaree est refusee, rien d'ecrit ; IMP_B est gardee, relue par les reglages.
        GesteEcran Garder(string imprimante) => new(TypeGeste.Agir, [], new Dictionary<string, string> { [RoutesEnvoisCommandesWeb.ChampImprimante] = imprimante })
            { Nom = "GarderImprimante" };
        Task<string> Reglage() => Valeur("SELECT Valeur FROM soc.Reglage WHERE Code = 'REQUI_PRINTER_DEFAULT'");
        var jG = await Valeur("SELECT COUNT(*) FROM soc.Journal");
        var (sG, rG) = await Poster(RoutesEnvoisCommandesWeb.GarderImprimante, Garder("IMP_FANTOME"));
        Exiger(sG == HttpStatusCode.UnprocessableEntity && rG?.Message == EnvoisCommandesWeb.ImprimanteNonDeclaree("IMP_FANTOME") && await Reglage() == "IMP_A"
               && await Valeur("SELECT COUNT(*) FROM soc.Journal") == jG,
            $"Garder par défaut IMP_FANTOME : refuse au mot pres, REQUI_PRINTER_DEFAULT inchange ({(int)sG} « {rG?.Message} »)");
        var (sG2, rG2) = await Poster(RoutesEnvoisCommandesWeb.GarderImprimante, Garder("IMP_B"));
        var relus = await http.GetFromJsonAsync<EnvoisCommandesWebLus>(RoutesEcransMain.Pour(RoutesEnvoisCommandesWeb.Reglages, Greffe), json);
        Exiger(sG2 == HttpStatusCode.OK && rG2?.Message == EnvoisCommandesWeb.ImprimanteEnregistree("IMP_B") && await Reglage() == "IMP_B"
               && relus?.Imprimante == "IMP_B" && await Valeur("SELECT COUNT(*) FROM soc.Journal") == (int.Parse(jG) + 1).ToString(),
            $"Garder par défaut IMP_B : REQUI_PRINTER_DEFAULT = IMP_B, une ligne au journal, relue par les reglages ({(int)sG2} « {rG2?.Message} », {relus?.Imprimante})");

        // --- H. PAR L'ECRAN (le pont), PAR LE PANNEAU EDITIONS DE LA VUE DU DOSSIER (demande du 10/12/2026, conv-2445 : la zone NéoRIG
        // est retiree) : la commande ouverte, le Courriel de l'etat allume (le modele RCS de sa maquette), celui de la lettre allume en tapant
        // son adresse PUIS eteint, l'imprimante IMP_A tapee ; Valider envoie les choix au serveur, qui les ecrit COMME AVANT (meme ligne
        // attendue qu'avec la zone NéoRIG : un seul document par mail).
        Environment.SetEnvironmentVariable(ClientServeur.VariableCompte, Agent);
        ClientServeur client;
        try { client = new ClientServeur(new Uri("http://localhost/"), app.GetTestServer().CreateHandler()); }
        finally { Environment.SetEnvironmentVariable(ClientServeur.VariableCompte, null); }
        static JsonElement V(object? v) => JsonSerializer.SerializeToElement(v);
        // Un changement dans la case d'un document (geste « Edition » : « editionModifier », la ligne par sa place dans les editions prevues).
        static RigV3Desktop.LigneEdition? Doc(VueCommandesWeb v, string document)
            => v.Panneau?.Pied?.Edition?.Editions.FirstOrDefault(l => l.NomDocument == document);
        Task<VueCommandesWeb> Modifier(string session, VueCommandesWeb v, string document, string canal, bool? coche = null, string? valeur = null)
            => EcranCommandesWeb.AgirAsync(client, Greffe, session, "Edition", V(new { nom = "editionModifier", valeur = new {
                ligne = Array.FindIndex(v.Panneau?.Pied?.Edition?.Editions ?? [], l => l.NomDocument == document), canal, coche, valeur } }));
        var vue = await EcranCommandesWeb.OuvrirAsync(client, Greffe);
        try
        {
            await EcranCommandesWeb.AgirAsync(client, Greffe, vue.Session, "Choisir", V(3180405));
            var retenue = await EcranCommandesWeb.AgirAsync(client, Greffe, vue.Session, "Retenir", V("D3180001"));
            await Modifier(vue.Session, retenue, "État d'endettement", "mel", coche: true);
            var lettreAllumee = await Modifier(vue.Session, retenue, "Lettre d'accompagnement", "mel", valeur: AdresseLettre);
            var ouverte = await Modifier(vue.Session, retenue, "Lettre d'accompagnement", "mel", coche: false);
            var edition = ouverte.Panneau?.Pied?.Edition;
            Exiger(edition is not null && edition.Editions.Select(l => l.NomDocument).SequenceEqual(["État d'endettement", "Lettre d'accompagnement"])
                   && edition.Suggestions.Imp.SequenceEqual(["IMP_A", "IMP_B"])
                   && Doc(ouverte, "État d'endettement") is { EnvoiParMail: true, Imprimer: true, Imprimante: "IMP_B", Detail: { Courriel: Defaut, Observation: var modele } }
                   && modele.Contains("« Envoi RCS »", StringComparison.Ordinal)
                   && Doc(lettreAllumee, "Lettre d'accompagnement") is { EnvoiParMail: true, Detail.Courriel: AdresseLettre }
                   && Doc(ouverte, "Lettre d'accompagnement") is { EnvoiParMail: false }
                   && edition.Figees.Count(f => f.Canal is "cof" or "trib") == 2 * edition.Editions.Length,
                $"pont : le panneau Éditions montre une ligne par document, les imprimantes du greffe en suggestion ; allumer le Courriel de l'etat "
                + $"lui donne le modele de sa maquette (RCS) et l'adresse de la commande ; taper l'adresse de la lettre l'allume, l'eteindre "
                + $"l'eteint ; coffre-fort et tribunal figes ({JsonSerializer.Serialize(edition)})");
            // L'impression ne se coupe pas : l'ecran le dit, rien ne change ; l'imprimante tapee, elle, vaut pour toute la commande.
            var coupee = await Modifier(vue.Session, ouverte, "État d'endettement", "imp", coche: false);
            var choisie = await Modifier(vue.Session, ouverte, "Lettre d'accompagnement", "imp", valeur: "IMP_A");
            Exiger(coupee.Message?.Texte == "Chaque document d'une commande web part au courrier : son impression ne se coupe pas."
                   && Doc(coupee, "État d'endettement") is { Imprimer: true, Imprimante: "IMP_B" }
                   && Doc(choisie, "État d'endettement") is { Imprimer: true, Imprimante: "IMP_A" } && Doc(choisie, "Lettre d'accompagnement") is { Imprimante: "IMP_A" },
                $"pont : couper l'impression est refuse en clair (« {coupee.Message?.Texte} ») ; l'imprimante tapee sur une ligne vaut pour la commande");
            // LE PROGRAMME FERME PUIS ROUVERT (plan-faba250a, lot 7) : le dossier retenu, le Courriel allume et l'imprimante tapee reviennent, et
            // c'est la session ROUVERTE qui valide.
            JsonElement Reprise(SaisieDeSession? saisie) => JsonSerializer.SerializeToElement(saisie ?? new(new { }), new JsonSerializerOptions(JsonSerializerDefaults.Web));
            var rouverte = await EcranCommandesWeb.RouvrirAsync(client, Greffe, Reprise(choisie.Saisie));
            Exiger(rouverte.Panneau?.Rapprochement?.Retenue is { Code.Length: > 0 } r1 && r1.Code == choisie.Panneau?.Rapprochement?.Retenue?.Code
                   && Doc(rouverte, "État d'endettement") is { EnvoiParMail: true, Imprimante: "IMP_A" } && Doc(rouverte, "Lettre d'accompagnement") is { EnvoiParMail: false }
                   && await Etat_(3180405) != "V" && Reprise(rouverte.Saisie).GetRawText() == Reprise(choisie.Saisie).GetRawText(),
                $"reprise : le dossier, le Courriel et l'imprimante reviennent, rien n'est valide tout seul ({rouverte.Panneau?.Rapprochement?.Retenue?.Code}, « {rouverte.Message?.Texte} »)");
            EcranCommandesWeb.Fermer(vue.Session);
            vue = rouverte;
            var validee =await EcranCommandesWeb.AgirAsync(client, Greffe, vue.Session, "Decider", V("Valider"));
            Exiger(validee.Saisie is null, "reprise : validee, il n'y a plus rien a garder");
            var editionsH = await Editions(3180405);
            Exiger(validee.Message is { Severite: "succes" } && await Etat_(3180405) == "V"
                   && string.Join(" / ", editionsH) == $"EFORMA1_3_IMP|(null)|(null)|IMP_A|FILE_BANC|{neuf}|1|IMP_A / LOT2_ETAT_END_RSM|RCS|{Defaut}|IMP_A|FILE_BANC|{neuf}|1|-"
                   && (await Mails(3180405)).Count == 1,
                $"pont : Valider envoie le mail de l'etat et l'imprimante choisie, ecrits par le serveur (« {validee.Message?.Texte} » ; {string.Join(" / ", editionsH)})");

            // fix-ok: rouge mesure le 03/12/2026 (I1 et I2 « succes », code 1) -- EcranCommandesWebBase.ApresGeste donnait « succes » a toute
            // validation ecrite : ResultatGeste ne savait dire que fait ou refuse, pas « fait avec avertissement » (objection du juge, lot 2).
            // --- I. UNE SUITE QUI N'ABOUTIT PAS SE LIT EN AVERTISSEMENT, pas en succes (CommandesWebViewModel.cs:2377-2383 et :2416-2427 de
            // NéoRIG : EchecEdition, EchecMail -> MessageSeverite.Avertissement) ; H, ou tout aboutit, reste « succes » (le jumeau).
            // I1, le mail seul : le modele RCS, coche a l'ouverture, est retire du greffe avant Valider -> documents edites, mail non demande.
            await EcranCommandesWeb.AgirAsync(client, Greffe, vue.Session, "Choisir", V(3180406));
            var retenueI1 = await EcranCommandesWeb.AgirAsync(client, Greffe, vue.Session, "Retenir", V("D3180001"));
            await Modifier(vue.Session, retenueI1, "État d'endettement", "mel", coche: true);
            await Sql("UPDATE soc.ModeleMessage SET Type = 'RCS_RETIRE' WHERE Type = 'RCS'");
            var sansMail = await EcranCommandesWeb.AgirAsync(client, Greffe, vue.Session, "Decider", V("Valider"));
            await Sql("UPDATE soc.ModeleMessage SET Type = 'RCS' WHERE Type = 'RCS_RETIRE'");
            Exiger(sansMail.Message is { Severite: "avertissement" } mI1
                   && mI1.Texte.Contains(EnvoisCommandesWeb.NonEnvoye("le modèle de mail « RCS » n'est pas paramétré pour ce greffe"), StringComparison.Ordinal)
                   && await Etat_(3180406) == "V" && (await Editions(3180406)).Count == 2 && (await Mails(3180406)).Count == 0,
                $"pont : le mail non demande (modele RCS retire du greffe) se lit en AVERTISSEMENT, la commande validee et ses documents "
                + $"edites ({sansMail.Message?.Severite} « {sansMail.Message?.Texte} »)");
            // I3, le Courriel sans modele a prendre : le greffe n'a ni le modele de la maquette ni RCS a l'ouverture de l'ecran (RCS retire, une
            // seconde session lue sans lui) -> allumer celui de la lettre n'allume rien, et l'ecran dit pourquoi (la zone NéoRIG envoyait le
            // curseur sur « Appliquer à tous », retiree ; RegleModeleMailParDefaut.DuGreffe, ModelesMail.cs:62-71). Son jumeau : H, ou le
            // Courriel de la lettre s'allume avec RCS au greffe.
            await Sql("UPDATE soc.ModeleMessage SET Type = 'RCS_RETIRE' WHERE Type = 'RCS'");
            var sansRcs = await EcranCommandesWeb.OuvrirAsync(client, Greffe);
            try
            {
                await EcranCommandesWeb.AgirAsync(client, Greffe, sansRcs.Session, "Choisir", V(3180407));
                var avantCase = await EcranCommandesWeb.AgirAsync(client, Greffe, sansRcs.Session, "Retenir", V("D3180001"));
                var sansModele = await Modifier(sansRcs.Session, avantCase, "Lettre d'accompagnement", "mel", coche: true);
                Exiger(sansModele.Message is { Severite: "avertissement" } mI3
                       && mI3.Texte == "Aucun modèle de mail du greffe ne convient à « Lettre d'accompagnement » : il part au courrier seul."
                       && Doc(sansModele, "Lettre d'accompagnement") is { EnvoiParMail: false, Detail.Observation: "" },
                    $"pont : sans modele RCS au greffe, allumer le Courriel de la lettre n'allume rien et le dit "
                    + $"(message « {sansModele.Message?.Texte} » ; {JsonSerializer.Serialize(sansModele.Panneau?.Pied?.Edition?.Editions)})");
            }
            finally
            {
                EcranCommandesWeb.Fermer(sansRcs.Session);
                await Sql("UPDATE soc.ModeleMessage SET Type = 'RCS' WHERE Type = 'RCS_RETIRE'");
            }
            // I2, l'edition seule : l'imprimante IMP_FANTOME, aucun document par mail -> validee, rien d'edite.
            await EcranCommandesWeb.AgirAsync(client, Greffe, vue.Session, "Choisir", V(3180407));
            var retenueI2 = await EcranCommandesWeb.AgirAsync(client, Greffe, vue.Session, "Retenir", V("D3180001"));
            foreach (var document in new[] { "État d'endettement", "Lettre d'accompagnement" })
                await Modifier(vue.Session, retenueI2, document, "mel", coche: false);
            await Modifier(vue.Session, retenueI2, "État d'endettement", "imp", valeur: "IMP_FANTOME");
            var sansEdition = await EcranCommandesWeb.AgirAsync(client, Greffe, vue.Session, "Decider", V("Valider"));
            Exiger(sansEdition.Message is { Severite: "avertissement" } mI2
                   && mI2.Texte.Contains(EcritureCommandesWeb.NonEditable("l'imprimante IMP_FANTOME n'est pas déclarée pour ce greffe"), StringComparison.Ordinal)
                   && !mI2.Texte.Contains("par mail", StringComparison.Ordinal)
                   && await Etat_(3180407) == "V" && (await Editions(3180407)).Count == 0 && (await Mails(3180407)).Count == 0,
                $"pont : l'edition impossible (imprimante IMP_FANTOME), sans mail, se lit en AVERTISSEMENT, la commande validee "
                + $"({sansEdition.Message?.Severite} « {sansEdition.Message?.Texte} »)");

            // « AUTRES INSCRIPTIONS » RELUE EN BASE par la lecture de l'ecran : sur la ligne de l'ETAT seulement (la pseudo-variable est
            // celle de la demande, que la lettre partage : sans le filtre sur l'etat, la lettre d'ALPHA la montrerait aussi) ; BETA n'en a pas.
            const string Mention = " · avec la mention « il existe des inscriptions sur d'autres adresses. »";
            const string LibelleEtat = "Editer un état d'inscriptions - nouvelle génération";
            var lues = await http.GetFromJsonAsync<CommandesWebLues>(RoutesEcransMain.Pour(RoutesCommandesWeb.Commandes, Greffe), json);
            string Lue(int id) => string.Join(" / ", (lues?.Lignes.FirstOrDefault(l => l.Id == id)?.Editions ?? [])
                                                      .Select(e => $"{e.Maquette}={e.AutresInscriptions}"));
            await EcranCommandesWeb.AgirAsync(client, Greffe, vue.Session, "ChoisirOnglet", V("Validee"));
            async Task<string[]> Envoyes(int id) => [.. ((await EcranCommandesWeb.AgirAsync(client, Greffe, vue.Session, "Choisir", V(id))).Panneau?.Traitee?.Envoyes ?? [])
                                                         .Select(e => $"{e.Document}{(e.Origine.Contains(" · avec la mention", StringComparison.Ordinal) ? e.Origine[e.Origine.IndexOf(" · avec la mention", StringComparison.Ordinal)..] : "")}")];
            var envoyesC = await Envoyes(3180401);
            var envoyesD = await Envoyes(3180402);
            Exiger(Lue(3180401) == "EFORMA1_3_IMP= / LOT2_ETAT_END_RSM=il existe des inscriptions sur d'autres adresses."
                   && Lue(3180402) == "EFORMA1_3_IMP= / LOT2_ETAT_END_RSM="
                   && string.Join(" / ", envoyesC) == $"lettre d'envoi REQUI / {LibelleEtat}{Mention}"
                   && string.Join(" / ", envoyesD) == $"lettre d'envoi REQUI / {LibelleEtat}",
                $"relue en base : la mention AUTRES INSCRIPTIONS est sur l'etat d'ALPHA seul, ni sur sa lettre ni sur BETA (lecture {Lue(3180401)} | "
                + $"{Lue(3180402)} ; ecran {string.Join(" / ", envoyesC)} | {string.Join(" / ", envoyesD)})");
        }
        finally { EcranCommandesWeb.Fermer(vue.Session); }

        // Le même référentiel de greffes sert à la fusion et aux non-inscrits.
        await BancNonInscrits.JouerAsync(exiger, (requete, p) => Sql(requete, p), Valeur, client, Greffe);
        await Commande(3180411, "IG-60930-DOC11", "418000001");
        await Commande(3180412, "IG-60930-DOC12", "418000001");
        await Sql("""
            ALTER TABLE v2.COMMANDE_WEB ADD CMDWB_ID_ADRBS int, CMDWB_ID_ADRBS_CORRIGEE int;
            
            
            INSERT INTO ref.Pays (Code, CodeDeuxLettres, Libelle, EstActif, EstCee) SELECT 'FRA','FR','France',1,1 WHERE NOT EXISTS (SELECT 1 FROM ref.Pays WHERE Code='FRA');
            """);
        await Sql(SchemaPiece, ("@html",Encoding.UTF8.GetBytes(ModeleBanc)));
        await Sql("IF NOT EXISTS (SELECT 1 FROM ref.Greffe WHERE Code=@g) INSERT INTO ref.Greffe (Code) VALUES (@g); UPDATE ref.InformationGreffe SET CodeGreffe=@g", ("@g", Greffe));
        var initial = Validation(3180411,"IMP_A",Defaut,Etat("RCS"),Lettre("RCS_LETTRE"));
        GesteEcran Avec(GesteEcran initiale, params ChoixPieceCommande[] pieces) => initiale with {
            Valeurs = new Dictionary<string,string>(initiale.Valeurs) {
                [RoutesEnvoisCommandesWeb.ChampPieces] = JsonSerializer.Serialize(pieces) } };
        async Task<ApercuPieceCommande> Voir(ChoixPieceCommande piece)
        {
            var demande = new DemandeApercuCommande(piece,new(initial.Valeurs));
            var reponse = await http.PostAsJsonAsync(RoutesEcransMain.Pour(RoutesEnvoisCommandesWeb.Apercu, Greffe),demande,json);
            return (await reponse.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<ApercuPieceCommande>(json))!;
        }
        var avant = await Ecrit();
        var piece = new ChoixPieceCommande(3180411,EcritureCommandesWeb.MaquetteEtatEndettement);
        // SourcesEditionLot1.cs:287-310 (75b5223b3) : le modèle du greffe prime sur COMMON.
        var local = Directory.CreateTempSubdirectory("lettre-cw-");
        var partage = local.CreateSubdirectory("COMMON");
        string nomLettre = EcritureCommandesWeb.MaquetteLettre + ".v3.html";
        var lettreLocale = Path.Combine(local.FullName, nomLettre);
        var lettreCommune = Path.Combine(partage.FullName, nomLettre);
        try
        {
            await Executer(commune.Connexion, """
                CREATE TABLE dbo.GREFFE (GRF_CODE_GREFFE varchar(20), GRF_PATH_MAQUETTE_LOT1 varchar(512));
                INSERT dbo.GREFFE VALUES (@g,@local),('COMMON',@partage);
                """, ("@g",Greffe), ("@local",local.FullName), ("@partage",partage.FullName));
            await File.WriteAllTextAsync(lettreCommune, "<html><body><p>Commun</p><p>(NomMin)</p></body></html>");
            await File.WriteAllTextAsync(lettreLocale, "<html><body><p>Lettre locale</p><p>(NomMin)</p></body></html>");
            var lettre = piece with { Maquette=EcritureCommandesWeb.MaquetteLettre };
            var locale = await Voir(lettre);
            await Sql("UPDATE v2.PARAM_EDITIONS SET PRMED_NOM_MIN=NULL");
            var incomplet = await Voir(lettre);
            await Sql("UPDATE v2.PARAM_EDITIONS SET PRMED_NOM_MIN='Greffe du banc'");
            Exiger(incomplet is { Refus:not null, Html:null, Version:null } && await Ecrit()==avant,
                "champ (NomMin) absent : aucune pièce amputée ni version réutilisable");
            File.Delete(lettreLocale);
            var repli = await Voir(lettre);
            Exiger(locale is { Textes:["Lettre locale"] } && locale.Html!.Contains("Greffe du banc") &&
                repli is { Textes:["Commun"] } && repli.Html!.Contains("Greffe du banc") && locale.Version != repli.Version,
                "lettre .v3.html du greffe puis COMMON, (NomMin) fusionné dans les deux cas");
        }
        finally
        {
            File.Delete(lettreLocale);
            File.Delete(lettreCommune);
            partage.Delete();
            local.Delete();
        }
        var origine = await Voir(piece);
        Exiger(origine is { Refus:null, Textes:["Texte du banc"] } && origine.Html!.Contains("60 AV DE LA VALLEE")
            && await Ecrit()==avant, $"aperçu fusionné sans envoi ni impression ({origine.Refus})");
        var adresse = new CorrectionCommande(3180411, null, new(null,"99 RUE DU TEST",null,null,"13520","PARADOU","FRA"));
        var correction = await Poster(RoutesCommandesWeb.Correction, new GesteEcran(TypeGeste.Decider, ["3180411"],
            new Dictionary<string,string> { [nameof(CorrectionCommande)] = JsonSerializer.Serialize(adresse) }));
        avant = await Ecrit();
        var vuePiece = await Voir(piece);
        static bool Complet(string? html) => html is not null && html.Contains("Greffe du banc") &&
            html.Contains("ALPHA DOCUMENTS SARL") && html.Contains("418000001") && html.Contains("99 RUE DU TEST") &&
            html.Contains("13520 PARADOU") && !html.Contains("60 AV DE LA VALLEE") &&
            html.Contains("Mention N") && html.Contains("Mention commune") && !html.Contains("Future") &&
            !html.Contains("{{") && !html.Contains("(NomMin)");
        Exiger(correction.R?.Fait == true && Complet(vuePiece.Html) && vuePiece.Version != origine.Version &&
            (await Voir(piece with { Version=origine.Version, Textes=["Ancienne adresse"] })).Refus is not null &&
            await Ecrit()==avant, $"greffe, dossier, textes actifs par type, adresse corrigée et ancienne version refusée ({vuePiece.Refus})");
        var modifiee = piece with { Version=vuePiece.Version, Textes=["Corrigé & <script>test</script>"] };
        await Sql("UPDATE v2.INSCRIPTION_PARAMETRE SET INEDTP_PARAM_VALEUR='Mention révisée' WHERE INEDTP_PARAM_VALEUR='Mention N'");
        var perimee = await Voir(modifiee);
        await Sql("UPDATE v2.INSCRIPTION_PARAMETRE SET INEDTP_PARAM_VALEUR='Mention N' WHERE INEDTP_PARAM_VALEUR='Mention révisée'");
        Exiger(perimee is { Refus:not null, Html:null } && await Ecrit()==avant,
            "texte légal changé après ouverture : contrôle obsolète refusé");
        var controle = await Voir(modifiee);
        Exiger(Complet(controle.Html) && controle.Html?.Contains(WebUtility.HtmlEncode("Corrigé & <script>test</script>"))==true &&
            !controle.Html.Contains("<script>") && await Ecrit()==avant, "contrôle du contenu corrigé traité comme texte");
        async Task<bool> Refuse(GesteEcran demande) =>
            (await Poster(RoutesTraitementCommandesWeb.Valider,demande)).Statut == HttpStatusCode.UnprocessableEntity;
        Exiger(await Refuse(Avec(initial,modifiee,modifiee)) &&
            await Refuse(Avec(initial,modifiee with { Commande=3180412 })) &&
            await Refuse(Avec(initial,modifiee with { Maquette="KBISEDIT_1_PDF" })) &&
            await Refuse(Avec(initial,modifiee with { Version="invalide" })) &&
            await Refuse(Avec(initial,modifiee with { Textes=[] })) &&
            await Refuse(Avec(initial,new ChoixPieceCommande(3180411,EcritureCommandesWeb.MaquetteLettre,true))) &&
            await Ecrit()==avant,"doublon, autre commande, Kbis, version périmée, correction vide et retrait de lettre refusés");
        var changee = Validation(3180411,"IMP_A","autre@exemple.fr",Etat("RCS"));
        Exiger(await Refuse(Avec(changee,modifiee)) && await Ecrit()==avant,"autre destinataire, retouche refusée");
        var corrigee = Avec(initial,modifiee);
        var sortie = await Poster(RoutesTraitementCommandesWeb.Valider,corrigee);
        Exiger(sortie.R is { Fait:true, Avertissement:false } && (await Editions(3180411)).Count==2 &&
            (await Mails(3180411)).Count==2 && await Refuse(corrigee), $"sortie corrigée, les deux courriels, relance refusée ({sortie.R?.Message})");
        await using (var cn = new SqlConnection(greffe.Connexion))
        {
            await cn.OpenAsync();
            await using var cmd = new SqlCommand("""
                SELECT g.GDRG_FICHIER FROM v2.COMMANDE_WEB w
                JOIN v2.DEMANDE_EDITION e ON e.DMNED_ID_DMND=w.CMDWB_ID_DMND
                JOIN v2.DEMANDE_EDITION_EMAIL m ON m.DMEEE_ID_DMNED=e.DMNED_ID_DMNED
                JOIN v2.GED_RIG g ON g.GDRG_NUM_DOCUMENT=e.DMNED_NUM_DOCUMENT_EDITION
                WHERE w.CMDWB_ID_CMDWB=3180411 AND e.DMNED_CODE_MAQUETTE='LOT2_ETAT_END_RSM'
                  AND e.DMNED_PHASE_TRAITEMENT='P' AND e.DMNED_NOMBRE_EXEMPLAIRE=2 AND e.DMNED_IMPRESSION=1
                """,cn);
            string? corps = null;
            if (await cmd.ExecuteScalarAsync() is byte[] fichier)
            {
                using var archive = new System.IO.Compression.ZipArchive(new MemoryStream(fichier));
                using var lecteur = new StreamReader(archive.GetEntry("maquette.doc")!.Open());
                string base64 = (await lecteur.ReadToEndAsync()).Split("\r\n\r\n")[2];
                corps = RigV3.Serveur.Socle.Editions.MoteurModelesHtml.Ansi.GetString(Convert.FromBase64String(base64));
            }
            Exiger(Complet(corps) && corps==controle.Html && await Valeur("SELECT COUNT(*) FROM v2.GED_RIG")=="2",
                "pièce jointe relue en GED : greffe, dossier, mentions N et V, adresse corrigée, deux exemplaires et une seule archive produite");
        }
        Exiger((await Voir(piece)).Refus is not null,"historique traité, aperçu modifiable interdit");

        var sessionPiece = (await EcranCommandesWeb.OuvrirAsync(client, Greffe)).Session;
        try
        {
            await EcranCommandesWeb.AgirAsync(client, Greffe, sessionPiece, "Choisir", V(3180412));
            await EcranCommandesWeb.AgirAsync(client, Greffe, sessionPiece, "Retenir", V("D3180001"));
            async Task<EditionsCw?> GestePiece(string nom, string? version = null, string[]? textes = null)
                => (await EcranCommandesWeb.AgirAsync(client, Greffe, sessionPiece, "Edition",
                    V(new { nom, valeur = new { commande=3180412, maquette=piece.Maquette, version, textes } }))).Panneau?.Pied?.Edition;
            var ouvert = (await GestePiece("editionVoir"))?.Apercu?.Vue;
            var controlePont = await GestePiece("editionControler", ouvert?.Version, ["Retouche éphémère"]);
            var conserve = await GestePiece("editionConserver");
            var relu = (await GestePiece("editionVoir"))?.Apercu?.Vue;
            await GestePiece("editionFermer");
            await GestePiece("editionAnnuler");
            var annule = (await GestePiece("editionVoir"))?.Apercu?.Vue;
            await GestePiece("editionFermer");
            Exiger(ouvert is { Textes:["Texte du banc"] } && controlePont?.Apercu?.Controle == true &&
                conserve?.Pieces.Any(p => p?.Corrigee == true) == true && relu?.Textes is ["Retouche éphémère"] &&
                annule?.Textes is ["Texte du banc"], $"pont : voir, éditer, contrôler, conserver, annuler ({ouvert?.Refus})");
            var retire = await GestePiece("editionSupprimer");
            var retabli = await GestePiece("editionRetablir");
            Exiger(retire?.Editions[0].Retiree == true && retabli?.Editions[0].Retiree == false &&
                await Etat_(3180412)=="A" && (await Editions(3180412)).Count==0, "pont : retrait réversible sans sortie");
        }
        finally { EcranCommandesWeb.Fermer(sessionPiece); }

    }

    // MaquettesV3.cs:25-43, MoteurAspose.cs:54-70 (NéoRIG 75b5223b3). Modèle synthétique du greffe de test.
    internal const string ModeleBanc = """
        <html><body style="font:16px Georgia; margin:8%">
        <header style="border-bottom:1px solid; padding-bottom:1em">{{NomMin}} · DOCUMENT FICTIF</header>
        <p style="margin:3em 0 4em 48%">{{AdresseDestinataire}}</p>
        <h2>État d’endettement</h2><p>{{ENTRP_DESIGNATION}} · {{Entete etat endettement-Entreprise-ENTRP_SIREN}}</p>
        {{#BlocTitreNeant}}<p>{{TexteLegaux}}</p>{{/BlocTitreNeant}}
        <p>Texte du banc</p></body></html>
        """;
    internal const string SchemaPiece = """
        CREATE TABLE v2.PARAM_EDITIONS (PRMED_NOM_MIN varchar(80),PRMED_NOM_MAJ varchar(80),PRMED_DE_NOM_MIN varchar(80),
            PRMED_DE_NOM_MAJ varchar(80),PRMED_VILLE_MIN varchar(80),PRMED_VILLE_MAJ varchar(80),PRMED_DE_VILLE_MIN varchar(80),
            PRMED_DE_VILLE_MAJ varchar(80),PRMED_ABREGE_MIN varchar(80),PRMED_ABREGE_MAJ varchar(80),PRMED_ADRESSE_MIN varchar(80),
            PRMED_ADRESSE_MAJ varchar(80),PRMED_TELEPHONE varchar(80),PRMED_TELECOPIE varchar(80));
        INSERT v2.PARAM_EDITIONS(PRMED_NOM_MIN) VALUES ('Greffe du banc');
        CREATE TABLE v2.INSCRIPTION_PARAMETRE (INEDTP_TYPE_INSCRIPTION varchar(5), INEDTP_PARAM_NOM varchar(80),
            INEDTP_PARAM_DATE_ACTIVATION datetime, INEDTP_PARAM_VALEUR varchar(max));
        INSERT v2.INSCRIPTION_PARAMETRE VALUES (NULL,'EditionTexteLegaux','20200101','Mention commune'),
            ('N','25','20210101','Mention N'), ('N','25','20990101','Future');
        ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_NUM_DOCUMENT_EDITION varchar(64) NULL;
        CREATE TABLE v2.GED_RIG (GDRG_ID_GED_RIG int IDENTITY PRIMARY KEY,GDRG_NUM_DOCUMENT varchar(64),
            GDRG_FICHIER varbinary(max),GDRG_NOM_FICHIER varchar(128),GDRG_EXTENSION varchar(12),
            GDRG_REFERENCE varchar(128),GDRG_LOGIN_NT_ARCHIVAGE varchar(35),GDRG_DATE_ARCHIVAGE datetime);
        CREATE TABLE v2.MAQUETTE (MQTT_CODE_MAQUETTE varchar(64),MQTT_NUM_DOCUMENT varchar(64));
        INSERT INTO v2.MAQUETTE VALUES ('LOT2_ETAT_END_RSM_HTML_V3','MODELE');
        INSERT INTO v2.GED_RIG(GDRG_NUM_DOCUMENT,GDRG_NOM_FICHIER,GDRG_FICHIER) VALUES ('MODELE','modele.html',@html);
        """;
}
