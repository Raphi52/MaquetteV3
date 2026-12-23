using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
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

// ============================================================ 8. LA SAISIE AU GUICHET EN BASE (lot 3 du plan « Commandes web : parité
// complète avec NéoRIG à jour », plan-d8defb72, 03/12/2026). Sur des bases JETABLES et le vrai serveur en memoire : creer, ajouter au
// groupement, annuler (SaisirCommandeManuelleService), choisir le client (ChoisirClientGuichetService, RechercherClientsService), valider
// toute la saisie (ValiderSaisieGuichetService : COMMANDE, AFFAIRE, REQUI, une LPLURI par dossier, EXPRIMER, INFO_DESTINATAIRE) avec ses
// articles (ArticlesFactureCommandeManuelle, TarificationGuichet) et sa facture -- chaque refus au mot pres de NéoRIG et sans rien
// ecrire, chacun avec son jumeau accepte. Puis le PONT : la nouvelle commande, la recherche par elements, le dossier, les types, le
// client choisi dans la fenetre, « Ajouter une commande », la saisie validee et relue.
// Il faut le SQL Server de developpement : « docker compose up -d ». Identifiants des jeux : 3 190 000 et plus.
//
// L'ENTREE QUI REND CHAQUE PARTIE ROUGE si l'ecriture etait fausse :
//   - les references MAN-0041 (ce greffe), MAN-9999 (un AUTRE greffe) et MAN-3801-0098 (pas que des chiffres) : la suivante est MAN-0042 ;
//   - le dirigeant d'ordre 1 SUPPRIME : sans le filtre, il serait propose ; celui d'un dossier A1 : propose a tort ; un dirigeant sans
//     adresse : retenu a tort ;
//   - un second « Interesse » : sans la reprise, un client divers en double ; le compte du greffe 41100999 : sans le parametre, 41100100 ;
//   - la saisie SANS client ni case : sans Resoudre, la commande serait validee sans client ; « Non facturable » sans destinataire : le
//     refus de NéoRIG (DestinataireManquant, ClientsCommandeManuelleTests.cs:56-60), le jumeau avec un destinataire seul : accepte ;
//   - le destinataire SANS adresse par defaut, saisie non remise : sans le controle, une INFO_DESTINATAIRE vide (tout est annule) ;
//   - le titre PNXE absent des tarifs : la saisie validee, AUCUN article ecrit, la REQUI reste ouverte ;
//   - les deux dossiers de la saisie : une seule REQUI, une seule affaire, une LPLURI chacun, une seule facture ; une seconde validation
//     refusee.
internal static class BancGuichet
{
    private const string Greffe = "9319", Agent = "banc.guichet", NomAgent = "Guichet BANC";
    private const int IdV2Agent = 3190001;

    public static async Task JouerAsync(Action<bool, string> exiger, string racine)
    {
        void Exiger(bool ok, string quoi) => exiger(ok, "saisie au guichet en base : " + quoi);

        await using var commune = await BaseJetable.CreerAsync("CwGuichetCommune");
        await using var greffe = await BaseJetable.CreerAsync("CwGuichetGreffe");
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
            return Convert.ToString(await cmd.ExecuteScalarAsync(), CultureInfo.InvariantCulture) ?? "";
        }
        async Task<List<string>> Lignes(string sql)
        {
            var lignes = new List<string>();
            await using var cn = new SqlConnection(greffe.Connexion);
            await cn.OpenAsync();
            await using var cmd = new SqlCommand(sql, cn);
            await using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync()) lignes.Add(Convert.ToString(r[0], CultureInfo.InvariantCulture) ?? "");
            return lignes;
        }

        // L'agent (IdV2 = l'operateur de RIG v2), le greffe au catalogue.
        await Sql("""
            INSERT INTO soc.Service (CodeGreffe, Abrege, Nom) VALUES (@g, 'GUI', N'Guichet');
            INSERT INTO soc.Role (Nom, Libelle) VALUES ('BANC_GUICHET', 'Banc CommandesWeb guichet');
            INSERT INTO soc.Fonction (Code,Libelle,TypeV2) VALUES ('PROC_COMMANDES_WEB','Commandes web','V3');
            INSERT INTO soc.RoleFonction (Role,Fonction) VALUES ('BANC_GUICHET','PROC_COMMANDES_WEB');
            INSERT INTO soc.Compte (IdV2, CompteWindows, Nom, Prenom, Abrege, Civilite, CodeGreffe, IdService, Desactive)
            SELECT @idv2, @a, 'BANC', 'Guichet', 'BGUI', 'M.', @g, Id, 0 FROM soc.Service;
            INSERT INTO soc.CompteRole (IdCompte, Role) SELECT Id, 'BANC_GUICHET' FROM soc.Compte WHERE CompteWindows = @a;
            """, ("@g", Greffe), ("@a", Agent), ("@idv2", IdV2Agent));
        var serveurBancs = new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs());
        var authentification = new SqlConnectionStringBuilder(serveurBancs.ConnectionString);
        authentification.Remove("Data Source");
        await Executer(commune.Connexion,
            "INSERT INTO soc.Greffe (CodeGreffe, Nom, Serveur, BaseV2, BaseV3, EstBeta, EstOutreMer, Fuseau, ModifiePar, ModifieLe) " +
            "VALUES (@c, @n, @s, @v2, @v3, 0, 0, 'Romance Standard Time', 'banc', SYSDATETIME());",
            ("@c", Greffe), ("@n", "Greffe du banc du guichet"), ("@s", serveurBancs.DataSource), ("@v2", "RIG_BANC_" + Greffe), ("@v3", greffe.Nom));

        // Les tables V2 que la saisie lit et ecrit, aux types de RIG_DEV (INFORMATION_SCHEMA de SQL-DEV\DEV, RIG_DEV, lu le 03/12/2026) ;
        // les tarifs a la definition des jeux de EcransGeneresBaseCheck (PROC_ARTICLE.sql, PROC_DCA.sql).
        await Sql("""
            CREATE TABLE v2.AFFAIRE (AFFRE_ID_AFFRE int IDENTITY(3190001, 1) NOT NULL PRIMARY KEY, AFFRE_DATE_CREATION datetime NOT NULL,
                AFFRE_LIBELLE varchar(70) NULL, AFFRE_ID_UTLST_CREATION int NULL);
            CREATE TABLE v2.DEMANDE (DMND_ID_DMND int IDENTITY(3190101, 1) NOT NULL PRIMARY KEY, DMND_NUM_DEMANDE varchar(11) NOT NULL,
                DMND_NOM varchar(255) NULL, DMND_NOM_UTILISATEUR varchar(255) NULL, DMND_ID_UTLST int NULL, DMND_NUM_INDICATIF varchar(14) NULL,
                DMND_ETAT_DEMANDE varchar(1) NOT NULL, DMND_EN_COURS bit NOT NULL, DMND_CODE_PROSS varchar(40) NULL, DMND_ID_AFFRE int NULL,
                DMND_DATE_CREATION datetime NULL, DMND_ID_DSRCS int NULL, DMND_ID_AUTRE int NULL, DMND_FACTURE bit NULL);
            CREATE TABLE v2.COMMANDE_WEB (CMDWB_ID_CMDWB int IDENTITY(3190401, 1) NOT NULL PRIMARY KEY, CMDWB_ID_DMND int NOT NULL,
                CMDWB_CODE_GREFFE varchar(4) NOT NULL, CMDWB_ORIGINE varchar(3) NOT NULL, CMDWB_REFERENCE_COMMANDE varchar(100) NOT NULL,
                CMDWB_NUMERO_SUIVI varchar(100) NOT NULL, CMDWB_DATE_COMMANDE datetime NOT NULL, CMDWB_FAMILLE tinyint NOT NULL,
                CMDWB_TYPE_PRODUIT varchar(10) NOT NULL, CMDWB_NB_EXEMPLAIRES smallint NOT NULL, CMDWB_SITE_LOCAL bit NOT NULL,
                CMDWB_SIREN varchar(9) NULL, CMDWB_DENOMINATION varchar(255) NULL, CMDWB_NOM_REQUERANT varchar(255) NULL, CMDWB_FLUX varbinary(max) NULL,
                CMDWB_ETAT char(1) NOT NULL, CMDWB_MOTIF varchar(500) NULL, CMDWB_DATE_TRAITEMENT datetime NULL, CMDWB_ID_UTLST int NULL,
                CMDWB_DATE_CREATION datetime NOT NULL, CMDWB_DATE_MODIFICATION datetime NOT NULL,
                CONSTRAINT UQ_CMDWB_COMMANDE UNIQUE (CMDWB_CODE_GREFFE, CMDWB_REFERENCE_COMMANDE, CMDWB_NUMERO_SUIVI));
            CREATE TABLE v2.COMMANDE (CMMDE_ID_CMMDE int IDENTITY(3190501, 1) NOT NULL PRIMARY KEY, CMMDE_DATE datetime NOT NULL,
                CMMDE_TYPE varchar(10) NULL, CMMDE_QTE smallint NULL, CMMDE_ID_DMND int NULL, CMMDE_ID_DSRCS int NULL, CMMDE_ID_NINSC int NULL,
                CMMDE_PROVENANCE varchar(10) NULL, CMMDE_GUICHET bit NULL);
            CREATE TABLE v2.EXPRIMER (X_EXPRM_ID_DMND int NOT NULL, X_EXPRM_ID_CLIEN int NOT NULL, X_EXPRM_DESIGNATION varchar(255) NOT NULL,
                X_EXPRM_LOCALITE_POSTALE varchar(35) NULL, X_EXPRM_CATEGORIE_CLIENT varchar(15) NOT NULL, X_EXPRM_TYPE_ADRESSE varchar(1) NULL);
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
            CREATE TABLE v2.COMMANDE_ETAT_ENDETTEMENT (CMDEND_ID_CMDEND int IDENTITY(3180601, 1) NOT NULL PRIMARY KEY, CMDEND_ID_ENTRP int NULL,
                CMDEND_ID_DMND int NOT NULL, CMDEND_TYPE_INS_CMND varchar(max) NOT NULL, CMDEND_KBIS bit NOT NULL, CMDEND_ETAT_TRAITEMENT varchar(2) NOT NULL,
                CMDEND_ORIGINE varchar(50) NULL, CMDEND_ID_DBEND int NULL, CMDEND_ID_ADRBS_CONCERNANT int NULL, CMDEND_CERTIF_NON_FAILLITE bit NOT NULL);
            CREATE TABLE v2.PSEUDO_VARIABLE (PSDVR_CPT int IDENTITY(3180701, 1) NOT NULL PRIMARY KEY, PSDVR_ID_DEMANDE int NOT NULL,
                PSDVR_NOM_VARIABLE varchar(50) NOT NULL, PSDVR_VALEUR_VARIABLE varchar(max) NULL);
            CREATE TABLE v2.INFO_DESTINATAIRE (INFDS_ID_INFDS int IDENTITY(3190601, 1) NOT NULL PRIMARY KEY, INFDS_TRANSMISSION varchar(3) NULL,
                INFDS_DATE_EN_TETE datetime NULL, INFDS_CIVILITE varchar(7) NULL, INFDS_NOM_DESTINATAIRE varchar(99) NULL,
                INFDS_FORMAT_NON_STRUCTURE bit NULL, INFDS_BLOC_ADRESSE varchar(800) NULL, INFDS_CLIENT bit NULL, INFDS_REFERENCES_CLIENT varchar(35) NULL,
                INFDS_ALATTENTION varchar(35) NULL, INFDS_ID_ADRBS int NULL, INFDS_ID_CLIEN int NULL, INFDS_TYPE_ADRESSE varchar(1) NULL,
                INFDS_LOT_PRET bit NULL, INFDS_LOT_TRANSMIS bit NULL);
            CREATE TABLE v2.DIRIGEANT (DRGNT_ID_DRGNT int NOT NULL PRIMARY KEY, DRGNT_ID_DSRCS int NULL, DRGNT_NUM_ORDRE int NOT NULL,
                DRGNT_SUPPRIME bit NOT NULL, DRGNT_ID_ADRBS int NULL);
            CREATE TABLE v2.DIRIGEANT_PP (DRGPP_ID_DRGPP int NOT NULL PRIMARY KEY, DRGPP_ID_DRGNT int NOT NULL, DRGPP_CIVILITE varchar(7) NULL,
                DRGPP_NOM_USAGE varchar(70) NULL, DRGPP_PRENOM_USAGE varchar(70) NULL, DRGPP_PATRONYME varchar(70) NULL, DRGPP_PRENOMS_ETAT_CIVIL varchar(70) NULL);
            CREATE TABLE v2.DIRIGEANT_PM (DRGPM_ID_DRGPM int NOT NULL PRIMARY KEY, DRGPM_ID_DRGNT int NOT NULL, DRGPM_DENOMINATION_USAGE varchar(255) NULL);
            CREATE TABLE v2.ARTICLE (ARTCL_ID_ARTCL int NOT NULL PRIMARY KEY, ARTCL_CODE_ARTICLE_RIG varchar(18) NOT NULL, ARTCL_LIBELLE varchar(512) NOT NULL,
                ARTCL_PRIX_UHT money NOT NULL, ARTCL_TYPE_ARTICLE varchar(10) NOT NULL, ARTCL_DATE_APPLICATION datetime NOT NULL, ARTCL_STATUT varchar(1) NULL,
                ARTCL_ID_ARTGR int NULL);
            CREATE TABLE v2.ARTICLE_COMPOSITION (X_ARTCP_ID_ARTCL_PERE int NOT NULL, X_ARTCP_ID_ARTCL_FILS int NOT NULL, X_ARTCP_QUANTITE int NULL);
            CREATE TABLE v2.ARTICLE_TVA (ARTTV_ID_ARTTV int NOT NULL PRIMARY KEY, ARTTV_CODE varchar(10) NOT NULL, ARTTV_TAUX_TVA real NULL,
                ARTTV_DATE_APPLICATION datetime NULL);
            CREATE TABLE v2.ARTICLE_GROUPE (ARTGR_ID_ARTGR int NOT NULL PRIMARY KEY, ARTGR_TYPE_ARTICLE varchar(10) NOT NULL, ARTGR_ID_ARTTV int NOT NULL);
            CREATE TABLE v2.ARTICLE_UTILISE (ARTUT_ID_ARTUT int NOT NULL PRIMARY KEY, ARTUT_ID_AFFRE int NULL, ARTUT_MONTANT_TTC money NOT NULL,
                ARTUT_ID_CLIEN int NULL, ARTUT_CODE_ARTICLE varchar(32) NULL, ARTUT_PRIX_UHT money NULL, ARTUT_QUANTITE smallint NULL,
                ARTUT_MONTANT_INPI money NULL, ARTUT_MONTANT_BODACC money NULL, ARTUT_MONTANT_AUTRE money NULL, ARTUT_DATE_CREATION datetime NULL,
                ARTUT_NUM_DEMANDE varchar(11) NULL, ARTUT_NUMERO_FACTURE varchar(25) NULL, ARTUT_LIBELLE varchar(512) NULL, ARTUT_COMMENTAIRE varchar(8000) NULL,
                ARTUT_TAUX_TVA real NULL, ARTUT_ID_UTLST int NULL, ARTUT_ID_TITRE_LIE int NULL);
            CREATE TABLE v2.FACTURE (FACTU_NUMERO_FACTURE varchar(25) NOT NULL PRIMARY KEY, FACTU_NUM_DEMANDE varchar(32) NOT NULL, FACTU_MONTANT_TTC money NULL,
                FACTU_DATE_CREATION datetime NULL, FACTU_ID_CLIEN int NULL, FACTU_ID_UTLST int NULL, FACTU_DESIGNATION_FACTURATION varchar(255) NULL,
                FACTU_LIGNE_ADRESSE_FACTURATION varchar(255) NULL, FACTU_SUITE_ADRESSE_FACTURATION varchar(255) NULL, FACTU_CODE_POSTAL_FACTURATION varchar(10) NULL,
                FACTU_LOCALITE_POSTALE_FACTURATION varchar(255) NULL, FACTU_PAYS_FACTURATION varchar(3) NULL, FACTU_MONTANT_TVA money NULL,
                FACTU_NIVEAU_RELANCE tinyint NOT NULL DEFAULT (0));
            -- Ce que lit la recherche du rapprochement (LectureEntreprisesRequi.cs), vide.
            CREATE TABLE v2.DEBITEUR_END (DBEND_ID_DBEND int NOT NULL PRIMARY KEY, DBEND_ID_RPRTR int NULL, DBEND_ID_INSCR int NULL, DBEND_ID_ADRBS int NULL,
                DBEND_DENOMINATION varchar(255) NULL, DBEND_DESIGNATION varchar(255) NULL);
            -- fix-ok: cause mesuree : ce banc ne creait ni v2.ARRIVEE, ni v2.LIGNE_RAPP_GENE, ni le compteur ARRD (BaseGuichet.cs, DDL des lignes 102-156), donc la REQUI du guichet n'avait aucune arrivee a controler. DDL du banc DCA (PROC_DCA_INJ.sql:139-146).
            CREATE TABLE v2.ARRIVEE (ARRV_ID_ARRV int IDENTITY(1, 1) NOT NULL PRIMARY KEY, ARRV_NUM_ARRIVEE varchar(11) NULL, ARRV_MODE_ARRIVEE varchar(5) NOT NULL,
                ARRV_DATEHEURE datetime NULL, ARRV_NOM varchar(255) NULL, ARRV_REFERENCES varchar(35) NULL, ARRV_PAIEMENT_JOINT bit NOT NULL DEFAULT (0),
                ARRV_CASE_COURRIER varchar(10) NULL);
            CREATE TABLE v2.LIGNE_RAPP_GENE (LRPGN_ID_LRPGN int IDENTITY(1, 1) NOT NULL PRIMARY KEY, LRPGN_ID_DMND int NULL, LRPGN_ID_UTLST int NULL,
                LRPGN_DATE_EFFECTIVE datetime NOT NULL, LRPGN_NUM_LIGNE int NOT NULL, LRPGN_HEURE_DEBUT_SAISIE datetime NULL, LRPGN_HEURE_FIN datetime NULL,
                LRPGN_ETAT_DEMANDE_SORTIE varchar(1) NOT NULL DEFAULT (''), LRPGN_SERVEUR_APPLI varchar(255) NULL);
            ALTER TABLE v2.DEMANDE ADD DMND_ID_ARRV int NULL;
            CREATE TABLE v2.RADIATION_TOTALE (RDTTL_ID_RDTTL int NOT NULL PRIMARY KEY, RDTTL_ID_INSCR int NULL, RDTTL_DATE_RADIATION datetime NULL);
            CREATE TABLE v2.PROCEDURE_COLLECTIVE (PRCLL_ID_PRCLL int NOT NULL PRIMARY KEY, PRCLL_ID_RPRTR int NULL, PRCLL_NON_DIFFUSABLE bit NULL,
                PRCLL_ID_NINSC int NULL, PRCLL_ETAT_PC varchar(1) NULL, PRCLL_CODE_CLOTURE varchar(5) NULL);
            CREATE TABLE v2.CODE_CLOTURE (R_CODECLOTUR_VALEUR varchar(5) NOT NULL PRIMARY KEY, R_CODECLOTUR_ARRET_DIFF_INFO bit NULL);
            INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, TailleChrono, Debut) VALUES ('DMD', YEAR(GETDATE()), 'LAQC', 2, 'D', 5, 1);
            INSERT INTO num.Compteur (Type, Annee, Jour, Libelle, Structure, CodageAnnee, Lettre, Separateur, TailleChrono, Debut) VALUES ('ARRD', YEAR(GETDATE()), DATEPART(dayofyear, GETDATE()), 'Numéro des arrivées, type Demande', 'LAQC', 2, 'A', '', 5, 1);
            INSERT INTO num.Compteur (Type, Annee, Jour, Libelle, Structure, CodageAnnee, Lettre, Separateur, TailleChrono, CodeGreffe, Debut,
                                      Chrono, GestionRendus, Redirection, TableCible, ColonneCible)
            VALUES ('FACV3', YEAR(GETDATE()), 0, 'Factures de la V3 (NUM-020)', 'LA-C', 2, 'V3-', NULL, 6, NULL, 1, NULL, 0, NULL, 'FACTURE', 'NUMERO_FACTURE');
            INSERT INTO soc.ParametreGreffe (Colonne, Valeur, TypeV2) VALUES ('GRPAR_COMPTE_CLT_DIVERS', CAST('41100999' AS varchar(15)), 'varchar');
            INSERT INTO ref.TypeVoie (Code, Libelle) VALUES ('RUE', 'rue'), ('PL', 'place');
            INSERT INTO ref.Civilite (Code, Libelle, EstActif) VALUES ('PM', 'Personne morale', 1), ('M', 'Monsieur', 1), ('MME', 'Madame', 1), ('VVE', 'Veuve', 0);
            """);

        // Les dossiers, leurs adresses et dirigeants, les clients existants, les tarifs (taux 20 %).
        await Sql("""
            INSERT INTO ref.TypeVoie (Code) SELECT v.c FROM (VALUES ('PL'), ('RUE')) AS v (c) WHERE NOT EXISTS (SELECT 1 FROM ref.TypeVoie WHERE Code = v.c);
            INSERT INTO ref.Pays (Code) SELECT v.c FROM (VALUES ('FRA')) AS v (c) WHERE NOT EXISTS (SELECT 1 FROM ref.Pays WHERE Code = v.c);
            SET IDENTITY_INSERT rcs.Adresse ON;
            INSERT INTO rcs.Adresse (Id, NumeroVoie, TypeVoie, NomVoie, CodePostal, Localite, Pays, TypeSpecial, ValeurSpecial) VALUES
                (3190801, '1', 'RUE', 'DES GUICHETS', '13520', 'PARADOU', 'FRA', NULL, NULL),
                (3190802, '8', 'PL', 'DES DIRIGEANTS', '13990', 'FONTVIEILLE', 'FRA', NULL, NULL),
                (3190803, '3', 'RUE', 'DU SUPPRIME', '13520', 'PARADOU', 'FRA', NULL, NULL),
                (3190804, '4', 'RUE', 'DU CABINET', '13200', 'ARLES', 'FRA', NULL, NULL),
                (3190805, NULL, NULL, 'PALAIS DE JUSTICE', '13200', 'ARLES', 'FRA', 'T', '12');
            SET IDENTITY_INSERT rcs.Adresse OFF;
            INSERT INTO ref.Civilite (Code) SELECT v.c FROM (VALUES ('M')) AS v (c) WHERE NOT EXISTS (SELECT 1 FROM ref.Civilite WHERE Code = v.c);
            SET IDENTITY_INSERT rcs.Personne ON;
            INSERT INTO rcs.Personne (Id, Nature) VALUES (3190001, 'Morale'), (3190002, 'Morale'), (3190003, 'Physique');
            SET IDENTITY_INSERT rcs.Personne OFF;
            SET IDENTITY_INSERT rcs.Identite ON;
            INSERT INTO rcs.Identite (IdPersonne, Id, SirenDeclare, Civilite, Denomination, Patronyme, Prenom, IdAdresse) VALUES
                (3190001, 3190001, '419000001', NULL, 'ALPHA GUICHET SARL', NULL, NULL, 3190801),
                (3190002, 3190002, '419000002', NULL, 'BETA GUICHET SAS', NULL, NULL, 3190801),
                (3190003, 3190003, '419000003', 'M', '', 'DURAND', 'Paul', 3190801);
            SET IDENTITY_INSERT rcs.Identite OFF;
            SET IDENTITY_INSERT rcs.Dossier ON;
            INSERT INTO rcs.Dossier (Id, IdIdentite, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation, EstSansActivite, ModifieLe, EtatDossier, EstSirenProvisoire, EstAccre, EstAutoEntrepreneur, EstEirl, EstAutoEntrepreneurRegularise) VALUES
                (3190001, 3190001, 'B1', '2019B19001', '419000001', '20190312', 'C', 0, '20190312', '1', 0, 0, 0, 0, 0),
                (3190002, 3190002, 'B1', '2021B19002', '419000002', '20210601', 'C', 0, '20210601', '1', 0, 0, 0, 0, 0),
                (3190003, 3190003, 'A1', '2020A19003', '419000003', '20200601', 'C', 0, '20200601', '1', 0, 0, 0, 0, 0);
            SET IDENTITY_INSERT rcs.Dossier OFF;
            INSERT INTO v2.DIRIGEANT VALUES (3191001, 3190001, 2, 0, 3190802), (3191002, 3190001, 1, 1, 3190803), (3191003, 3190002, 1, 0, NULL),
                                            (3191004, 3190003, 1, 0, 3190802);
            INSERT INTO v2.DIRIGEANT_PP VALUES (3191101, 3191001, 'M', 'MARTIN', 'Jean', 'MARTIN-ETAT-CIVIL', 'Jean Pierre'),
                                               (3191102, 3191002, 'MME', 'SUPPRIMEE', 'Anne', NULL, NULL), (3191104, 3191004, 'M', 'DURAND', 'Paul', NULL, NULL);
            INSERT INTO v2.DIRIGEANT_PM VALUES (3191203, 3191003, 'HOLDING BETA');
            SET IDENTITY_INSERT rec.Client ON;
            INSERT INTO rec.Client (Id, Abrege, NumeroCompte, Nom, Prenom, Type, Civilite, Statut, ModePaiement, EstComptePc, EstCompteWeb) VALUES
                (3190701, 'CABG', '41100001', 'CABINET GUICHET', NULL, 'C', 'PM', 'A', 'CH', 0, 0),
                (3190702, 'SANSADR', '41100002', 'CLIENT SANS ADRESSE', NULL, 'C', 'PM', 'A', 'CH', 0, 0),
                (3190703, 'CABDORT', '41100003', 'CABINET ENDORMI', NULL, 'C', 'PM', 'S', 'CH', 0, 0),
                (3190704, 'TOQUE', '41100004', 'AVOCAT A LA TOQUE', NULL, 'C', 'PM', 'A', 'CH', 0, 0);
            SET IDENTITY_INSERT rec.Client OFF;
            INSERT INTO rec.ClientAdresse (IdClient, LigneAdresse, CodePostal, Localite, ParDefaut, TypeAdresse, Pays, IdAdresse) VALUES
                (3190701, '4 rue DU CABINET', '13200', 'ARLES', 1, 'P', 'FRA', 3190804),
                (3190704, 'PALAIS DE JUSTICE', '13200', 'ARLES', 1, 'T', 'FRA', 3190805);
            INSERT INTO v2.ARTICLE_TVA VALUES (3192901, 'N20', 20, '20140101');
            INSERT INTO v2.ARTICLE_GROUPE VALUES (3192801, 'PR', 3192901);
            INSERT INTO v2.ARTICLE (ARTCL_ID_ARTCL, ARTCL_CODE_ARTICLE_RIG, ARTCL_LIBELLE, ARTCL_PRIX_UHT, ARTCL_TYPE_ARTICLE, ARTCL_DATE_APPLICATION, ARTCL_STATUT, ARTCL_ID_ARTGR) VALUES
                (3192001, 'REQUI', 'Réquisition', 0, 'TI', '20120101', 'A', 3192801),
                (3192002, '212', 'Certificat de non-inscription', 1.30, 'PR', '20070101', 'A', 3192801),
                (3192003, '801', 'Frais postaux lettre', 1.05, 'PR', '20200101', 'A', 3192801),
                (3192004, '801', 'Frais postaux lettre (ancien)', 0.99, 'PR', '20190101', 'A', 3192801),
                (3192005, '24-1', 'Certificat de non-faillite', 1.08, 'PR', '20230101', 'A', 3192801),
                (3192006, '24-2', 'Certificat de non-faillite (2)', 1.08, 'PR', '20230101', 'A', 3192801),
                (3192007, '802', 'Frais postaux état', 2.16, 'PR', '20210107', 'A', 3192801),
                (3192008, 'PNVFE', 'État : vendeur', 0, 'TI', '20070101', 'A', 3192801),
                (3192009, 'PNVFE-1', 'Inscription vendeur', 4.00, 'PR', '20070101', 'A', 3192801),
                (3192010, '24-PCOMPLET', 'État complet', 0, 'TI', '20230101', 'A', 3192801),
                (3192011, 'PCOMPLET-1', 'Inscriptions de l''état complet', 20.00, 'PR', '20230101', 'A', 3192801),
                (3192012, 'PNXE', 'État : proxénétisme (en sommeil)', 0, 'TI', '20070101', 'S', 3192801);
            INSERT INTO v2.ARTICLE_COMPOSITION VALUES (3192008, 3192009, 1), (3192010, 3192011, 1);
            """);
        // 55 dossiers « AAA nn SARL » rangés AVANT « ALPHA GUICHET SARL » : lire « SARL » à part (50 lignes au plus) puis croiser les
        // listes perdait ALPHA (mesuré sur la copie de dev le 03/12/2026, « "ALPINS PRIMEURS" + sarl ») ; la recherche par éléments lit
        // la base UNE fois, par le mot le plus sélectif.
        await Sql("""
            DECLARE @n int = 1;
            WHILE @n <= 55
            BEGIN
                SET IDENTITY_INSERT rcs.Personne ON;
                INSERT INTO rcs.Personne (Id, Nature) VALUES (3193000 + @n, 'Morale');
                SET IDENTITY_INSERT rcs.Personne OFF;
                SET IDENTITY_INSERT rcs.Identite ON;
                INSERT INTO rcs.Identite (IdPersonne, Id, SirenDeclare, Civilite, Denomination) VALUES
                    (3193000 + @n, 3193000 + @n, NULL, NULL, CONCAT('AAA ', RIGHT(CONCAT('0', @n), 2), ' SARL'));
                SET IDENTITY_INSERT rcs.Identite OFF;
                SET IDENTITY_INSERT rcs.Dossier ON;
                INSERT INTO rcs.Dossier (Id, IdIdentite, TypeRcs, NumeroGestion, DateImmatriculation, MotifImmatriculation, EstSansActivite, ModifieLe, EtatDossier, EstSirenProvisoire, EstAccre, EstAutoEntrepreneur, EstEirl, EstAutoEntrepreneurRegularise) VALUES
                    (3193000 + @n, 3193000 + @n, 'B1', CONCAT('2026B9', RIGHT(CONCAT('000', @n), 4)), '20260101', 'C', 0, '20260101', '1', 0, 0, 0, 0, 0);
                SET IDENTITY_INSERT rcs.Dossier OFF;
                SET @n += 1;
            END;
            """);
        // Les references MAN deja prises : MAN-0041 dans ce greffe, MAN-9999 dans un autre, MAN-3801-0098 (pas que des chiffres) ; une
        // commande d'Infogreffe.
        await Sql("""
            INSERT INTO v2.DEMANDE (DMND_NUM_DEMANDE, DMND_NOM, DMND_ETAT_DEMANDE, DMND_EN_COURS, DMND_CODE_PROSS) VALUES ('D2619000001', 'Ancienne', 'V', 0, 'REQUI');
            INSERT INTO v2.COMMANDE_WEB (CMDWB_ID_DMND, CMDWB_CODE_GREFFE, CMDWB_ORIGINE, CMDWB_REFERENCE_COMMANDE, CMDWB_NUMERO_SUIVI, CMDWB_DATE_COMMANDE,
                CMDWB_FAMILLE, CMDWB_TYPE_PRODUIT, CMDWB_NB_EXEMPLAIRES, CMDWB_SITE_LOCAL, CMDWB_ETAT, CMDWB_DATE_CREATION, CMDWB_DATE_MODIFICATION) VALUES
                (3190101, @g, 'MAN', 'MAN-0041', '', '20260101', 2, 'MAN', 1, 0, 'V', '20260101', '20260101'),
                (3190101, '9999', 'MAN', 'MAN-9999', '', '20260101', 2, 'MAN', 1, 0, 'V', '20260101', '20260101'),
                (3190101, @g, 'MAN', 'MAN-3801-0098', '', '20260101', 2, 'MAN', 1, 0, 'V', '20260101', '20260101'),
                (3190101, @g, 'IG', 'IG-61203-GUI1', 'IG-61203-GUI1', '20261203', 2, 'ET-CP', 1, 0, 'A', '20261203', '20261203');
            """, ("@g", Greffe));
        var commandeIg = int.Parse(await Valeur("SELECT CMDWB_ID_CMDWB FROM v2.COMMANDE_WEB WHERE CMDWB_ORIGINE = 'IG'"), CultureInfo.InvariantCulture);

        await using var app = ServeurRig.Construire(["--environment", "Development"], s =>
        {
            s.WebHost.UseTestServer();
            s.Logging.SetMinimumLevel(LogLevel.Critical);
            s.Configuration["ConnectionStrings:RigV3"] = commune.Connexion;
            s.Configuration[CatalogueGreffes.CleAuthentification] = authentification.ConnectionString;
        });
        await app.StartAsync();
        var http = app.GetTestClient();
        http.DefaultRequestHeaders.Add(RoutesIdentite.EnTeteCompte, Agent);
        var json = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        async Task<(HttpStatusCode Statut, ResultatGeste R)> Poster(string route, GesteEcran geste)
        {
            var reponse = await http.PostAsJsonAsync(RoutesEcransMain.Pour(route, Greffe), geste, json);
            var corps = await reponse.Content.ReadAsStringAsync();
            return (reponse.StatusCode, corps.Contains("\"fait\"", StringComparison.Ordinal)
                ? JsonSerializer.Deserialize<ResultatGeste>(corps, json)! : new ResultatGeste(false, $"HTTP {(int)reponse.StatusCode} « {corps} »"));
        }
        async Task<T> Lire<T>(string route) => (await http.GetFromJsonAsync<T>(RoutesEcransMain.Pour(route, Greffe), json))!;
        Task<(HttpStatusCode, ResultatGeste)> Creer(int famille, string? groupement = null)
            => Poster(RoutesGuichetCommandesWeb.Creer, new GesteEcran(TypeGeste.Creer, [], groupement is null
                ? new Dictionary<string, string> { [RoutesGuichetCommandesWeb.ChampFamille] = famille.ToString(CultureInfo.InvariantCulture) }
                : new Dictionary<string, string> { [RoutesGuichetCommandesWeb.ChampFamille] = famille.ToString(CultureInfo.InvariantCulture),
                                                   [RoutesGuichetCommandesWeb.ChampGroupement] = groupement }));
        Task<(HttpStatusCode, ResultatGeste)> Client(Dictionary<string, string> valeurs)
            => Poster(RoutesGuichetCommandesWeb.ChoisirClient, new GesteEcran(TypeGeste.Agir, [], valeurs));
        Task<(HttpStatusCode, ResultatGeste)> Valider(int affichee, DossierGuichet[] dossiers, ClientsGuichet? clients, string requerant = "")
            => Poster(RoutesGuichetCommandesWeb.Valider, new GesteEcran(TypeGeste.Decider, [affichee.ToString(CultureInfo.InvariantCulture)],
                new Dictionary<string, string>
                {
                    [RoutesGuichetCommandesWeb.ChampDossiers] = JsonSerializer.Serialize(dossiers, json),
                    [RoutesGuichetCommandesWeb.ChampClients] = clients is null ? "" : JsonSerializer.Serialize(clients, json),
                    [RoutesGuichetCommandesWeb.ChampRequerant] = requerant,
                }));
        Task<string> Commande(int id) => Valeur($"""
            SELECT CONCAT(CMDWB_REFERENCE_COMMANDE, '|', CMDWB_NUMERO_SUIVI, '|', CMDWB_ETAT, '|', CMDWB_FAMILLE, '|', ISNULL(CMDWB_SIREN, '-'), '|',
                          ISNULL(CMDWB_DENOMINATION, '-'), '|', ISNULL(CMDWB_NOM_REQUERANT, '-'), '|', CMDWB_CODE_GREFFE, '|', CMDWB_TYPE_PRODUIT, '|',
                          ISNULL(CAST(CMDWB_ID_UTLST AS varchar(10)), '-'))
            FROM v2.COMMANDE_WEB WHERE CMDWB_ID_CMDWB = {id}
            """);
        Task<string> Demande(int id) => Valeur($"""
            SELECT CONCAT(DMND_CODE_PROSS, '|', DMND_ETAT_DEMANDE, '|', CAST(DMND_EN_COURS AS int), '|', ISNULL(DMND_NOM, '-'), '|',
                          ISNULL(CAST(DMND_ID_AFFRE AS varchar(10)), '-'), '|', ISNULL(CAST(DMND_ID_DSRCS AS varchar(10)), '-'), '|',
                          ISNULL(DMND_NUM_INDICATIF, '-'), '|', ISNULL(CAST(DMND_ID_AUTRE AS varchar(10)), '-'), '|', ISNULL(CAST(DMND_ID_UTLST AS varchar(10)), '-'))
            FROM v2.DEMANDE WHERE DMND_ID_DMND = {id}
            """);
        Task<string> Compter(string table) => Valeur($"SELECT COUNT(*) FROM {table}");
        Task<string> Journal() => Valeur("SELECT COUNT(*) FROM soc.Journal");
        int Id(ResultatGeste r) => r.Ids.Length > 0 ? int.Parse(r.Ids[0], CultureInfo.InvariantCulture) : -1;
        var jour = DateTime.Today.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

        // --- 1. CRÉER : la famille contrôlée ; la référence suivante de CE greffe ; la REQUI qualifiée, en cours, nommée.
        var journal0 = await Journal();
        var (sF, rF) = await Creer(9);
        Exiger(sF == HttpStatusCode.UnprocessableEntity && rF.Message == GuichetCommandesWeb.FamilleInconnue && await Journal() == journal0
               && await Compter("v2.COMMANDE_WEB") == "4",
            $"créer, famille inconnue : refusée au mot près de NéoRIG (CommandesWebErrors.FamilleInconnue), rien d'écrit (lu : « {rF.Message} »)");
        Exiger(GuichetCommandesWeb.FamilleInconnue == "Choisissez le type de la commande.", "le message de la famille est celui de NéoRIG");
        var (s1, r1) = await Creer(2);
        var c1 = Id(r1);
        var requi = int.Parse(await Valeur($"SELECT CMDWB_ID_DMND FROM v2.COMMANDE_WEB WHERE CMDWB_ID_CMDWB = {c1}"), CultureInfo.InvariantCulture);
        Exiger(s1 == HttpStatusCode.OK && r1.Fait && r1.Ids[1] == "MAN-0042" && r1.Message == GuichetCommandesWeb.Creee("MAN-0042")
               && await Commande(c1) == $"MAN-0042||S|2|-|-|-|{Greffe}|MAN|{IdV2Agent}"
               && await Demande(requi) == $"REQUI|Q|1|Guichet — saisie du {jour}|-|-|-|-|{IdV2Agent}",
            $"créer : MAN-0042 (après MAN-0041 de ce greffe ; MAN-9999 d'un autre greffe et MAN-3801-0098 ignorées), « à saisir » (S), sa REQUI "
            + $"qualifiée en cours « Guichet — saisie du {jour} » (lu : « {r1.Message} », {await Commande(c1)}, {await Demande(requi)})");
        // La REQUI porte son arrivée (AUT, une seule) et sa ligne du rapport 1, ouverte : Demande.CreateDemande de RIG v2 (frmREQUI.cs:155).
        var arrivees = await Valeur("SELECT COUNT(*) FROM v2.ARRIVEE");
        var lignesOuvertes = await Valeur($"SELECT COUNT(*) FROM v2.LIGNE_RAPP_GENE WHERE LRPGN_ID_DMND = {requi} AND LRPGN_NUM_LIGNE = 1 AND LRPGN_HEURE_FIN IS NULL");
        var modeArrivee = await Valeur($"SELECT a.ARRV_MODE_ARRIVEE FROM v2.ARRIVEE a JOIN v2.DEMANDE d ON d.DMND_ID_ARRV = a.ARRV_ID_ARRV WHERE d.DMND_ID_DMND = {requi}");
        Exiger(arrivees == "1" && lignesOuvertes == "1" && modeArrivee == "AUT",
            $"la REQUI du guichet porte son arrivée (mode AUT, une seule) et sa ligne du rapport 1, ouverte (lu : {arrivees} arrivée(s), {lignesOuvertes} ligne(s) ouverte(s), mode « {modeArrivee} »)");
        var (sG, rG) = await Creer(5, "MAN-0042");
        var c2 = Id(rG);
        Exiger(sG == HttpStatusCode.OK && rG.Message == GuichetCommandesWeb.AjouteeAuGroupement("MAN-0042") && await Commande(c2) == $"MAN-0042|2|S|5|-|-|-|{Greffe}|MAN|{IdV2Agent}"
               && await Valeur($"SELECT CMDWB_ID_DMND FROM v2.COMMANDE_WEB WHERE CMDWB_ID_CMDWB = {c2}") == requi.ToString(CultureInfo.InvariantCulture)
               && await Valeur("SELECT COUNT(*) FROM v2.DEMANDE WHERE DMND_CODE_PROSS = 'REQUI' AND DMND_EN_COURS = 1") == "1",
            $"ajouter une commande : même référence, n° de suivi « 2 » (UQ_CMDWB_COMMANDE), MÊME REQUI, aucune demande de plus (lu : {await Commande(c2)})");
        var (sGi, rGi) = await Creer(2, "MAN-0999");
        Exiger(sGi == HttpStatusCode.UnprocessableEntity && rGi.Message == GuichetCommandesWeb.GroupementIntrouvable,
            $"ajouter à un groupement inconnu : refusé au mot près (GroupementManuelIntrouvable) (lu : « {rGi.Message} »)");

        // --- 2. LE CLIENT : l'intéressé (créé, puis repris), le dirigeant (le premier non supprimé, « prénom nom »), un client tapé.
        var clients0 = await Compter("rec.Client");
        var (sI, rI) = await Client(new() { [RoutesGuichetCommandesWeb.ChampMode] = "Interesse", [RoutesGuichetCommandesWeb.ChampDossier] = "3190001" });
        var interesse = Id(rI);
        Exiger(sI == HttpStatusCode.OK && rI.Ids[1] == "DI" + interesse.ToString("D8", CultureInfo.InvariantCulture)
               && await Valeur($"SELECT CONCAT(Type, '|', Nom, '|', Civilite, '|', Statut, '|', ModePaiement, '|', NumeroCompte, '|', Abrege) FROM rec.Client WHERE Id = {interesse}")
                  == $"D|ALPHA GUICHET SARL|PM|A|CH|41100999|DI{interesse:D8}"
               && await Valeur($"SELECT CONCAT(IdAdresse, '|', ParDefaut, '|', TypeAdresse, '|', LigneAdresse) FROM rec.ClientAdresse WHERE IdClient = {interesse}")
                  == "3190801|1|P|1 rue DES GUICHETS",
            $"retenir l'intéressé : client divers créé (D, « PM », CH, compte du greffe 41100999, abrégé DI + 8 chiffres), adresse par défaut du siège "
            + $"(lu : « {rI.Message} »)");
        var (_, rI2) = await Client(new() { [RoutesGuichetCommandesWeb.ChampMode] = "Interesse", [RoutesGuichetCommandesWeb.ChampDossier] = "3190001" });
        Exiger(rI2.Fait && Id(rI2) == interesse && await Compter("rec.Client") == (int.Parse(clients0, CultureInfo.InvariantCulture) + 1).ToString(CultureInfo.InvariantCulture),
            $"retenir l'intéressé une seconde fois : le client divers identique est REPRIS, pas dupliqué (ClientDiversRepository.ReprendreAsync) (lu : « {rI2.Message} »)");
        var (sD, rD) = await Client(new() { [RoutesGuichetCommandesWeb.ChampMode] = "Dirigeant", [RoutesGuichetCommandesWeb.ChampDossier] = "3190001" });
        var dirigeant = Id(rD);
        Exiger(sD == HttpStatusCode.OK && await Valeur($"SELECT CONCAT(Nom, '|', Civilite, '|', ISNULL(Prenom, '-')) FROM rec.Client WHERE Id = {dirigeant}") == "Jean MARTIN|M|-"
               && await Valeur($"SELECT IdAdresse FROM rec.ClientAdresse WHERE IdClient = {dirigeant}") == "3190802",
            $"retenir le dirigeant : le premier NON supprimé par n° d'ordre, « prénom nom » d'usage, sa civilité et son adresse (lu : « {rD.Message} »)");
        async Task RefusClient(string quoi, Dictionary<string, string> valeurs, string message)
        {
            var avant = await Compter("rec.Client");
            var (s, r) = await Client(valeurs);
            Exiger(s == HttpStatusCode.UnprocessableEntity && r.Message == message && await Compter("rec.Client") == avant,
                $"client, {quoi} : refusé au mot près de NéoRIG, aucun client écrit (lu : « {r.Message} »)");
        }
        await RefusClient("dirigeant d'un dossier A1", new() { [RoutesGuichetCommandesWeb.ChampMode] = "Dirigeant", [RoutesGuichetCommandesWeb.ChampDossier] = "3190003" },
            GuichetCommandesWeb.AucunDirigeant);
        await RefusClient("dirigeant sans adresse", new() { [RoutesGuichetCommandesWeb.ChampMode] = "Dirigeant", [RoutesGuichetCommandesWeb.ChampDossier] = "3190002" },
            GuichetCommandesWeb.SansAdresse);
        await RefusClient("intéressé sans dossier", new() { [RoutesGuichetCommandesWeb.ChampMode] = "Interesse" }, GuichetCommandesWeb.AucunInteresse);
        var nouveau = new Dictionary<string, string>
        {
            [RoutesGuichetCommandesWeb.ChampMode] = "Nouveau", [RoutesGuichetCommandesWeb.ChampCivilite] = "M", [RoutesGuichetCommandesWeb.ChampNom] = " DUPONT ",
            [RoutesGuichetCommandesWeb.ChampPrenom] = "Pierre", [RoutesGuichetCommandesWeb.ChampVoie] = "5 rue Neuve", [RoutesGuichetCommandesWeb.ChampComplement] = "",
            [RoutesGuichetCommandesWeb.ChampCodePostal] = "13520", [RoutesGuichetCommandesWeb.ChampVille] = "PARADOU",
        };
        await RefusClient("nouveau sans nom", new(nouveau) { [RoutesGuichetCommandesWeb.ChampNom] = "  " }, GuichetCommandesWeb.NomManquant);
        await RefusClient("nouveau sans ville", new(nouveau) { [RoutesGuichetCommandesWeb.ChampVille] = "" }, GuichetCommandesWeb.AdresseIncomplete);
        var adresses0 = await Compter("rcs.Adresse");
        var (sN, rN) = await Client(nouveau);
        var dupont = Id(rN);
        var (_, rN2) = await Client(nouveau);
        Exiger(sN == HttpStatusCode.OK && Id(rN2) == dupont
               && await Valeur($"SELECT CONCAT(Type, '|', Nom, '|', Prenom, '|', Civilite) FROM rec.Client WHERE Id = {dupont}") == "D|DUPONT|Pierre|M"
               && await Compter("rcs.Adresse") == (int.Parse(adresses0, CultureInfo.InvariantCulture) + 1).ToString(CultureInfo.InvariantCulture),
            "nouveau client divers : créé avec son adresse (une seule), puis REPRIS à l'identique (même civilité, nom, prénom, adresse)");
        Exiger(GuichetCommandesWeb.AucunDirigeant == "Ce dossier n'a pas de dirigeant à retenir comme client."
               && GuichetCommandesWeb.NomManquant == "Saisissez le nom du client.", "messages du client : ClientDiversErrors de NéoRIG");

        // --- 3. LES LECTURES : la recherche des clients (deux caractères, début du nom ou abrégé, actifs) et les propositions.
        var court = await Lire<ClientsGuichetLus>(RoutesGuichetCommandesWeb.Clients + "?texte=C");
        var cab = await Lire<ClientsGuichetLus>(RoutesGuichetCommandesWeb.Clients + "?texte=cab");
        var parAbrege = await Lire<ClientsGuichetLus>(RoutesGuichetCommandesWeb.Clients + $"?texte=DI{interesse:D8}");
        Exiger(court is { Lignes.Length: 0, Message: GuichetCommandesWeb.CritereTropCourt }
               && cab.Lignes.Select(l => l.Abrege).SequenceEqual(["CABG"]) && cab.Lignes[0] is { EnCompte: true, Adresse: "4 rue DU CABINET 13200 ARLES", Toque: false }
               && parAbrege.Lignes.Select(l => l.Id).SequenceEqual([interesse]),
            $"chercher un client : « C » refusé (deux caractères), « cab » trouve CABINET GUICHET (en compte, adresse par défaut) et pas le "
            + $"CABINET ENDORMI (en sommeil), l'abrégé exact trouve l'intéressé (lu : {string.Join(", ", cab.Lignes.Select(l => l.Abrege))})");
        var propositions = await Lire<PropositionsGuichetLues>(RoutesGuichetCommandesWeb.Propositions + "?dossier=3190001");
        Exiger(propositions.Interesse is { Nom: "ALPHA GUICHET SARL", Adresse: "1 RUE DES GUICHETS, 13520 PARADOU" }
               && propositions.Dirigeant is { Nom: "Jean MARTIN" } && propositions.Civilites.Select(c => c.Valeur).SequenceEqual(["M", "MME", "PM"]),
            $"propositions : l'intéressé et son adresse, le dirigeant, les civilités saisissables seules (lu : {propositions.Interesse?.Adresse}, "
            + $"{string.Join(",", propositions.Civilites.Select(c => c.Valeur))})");

        // --- 4. VALIDER, LES REFUS : rien d'écrit (commandes « à saisir », aucune affaire, aucune ligne COMMANDE, journal inchangé).
        DossierGuichet Alpha(int? commande, string[] types, int quantite = 2) => new(commande, 3190001, "ALPHA GUICHET SARL", "419000001", 2, types, quantite, []);
        DossierGuichet Beta(int? commande) => new(commande, 3190002, "BETA GUICHET SAS", "419000002", 5, [], 1,
                                                   new() { ["NonFaillite"] = 1, ["NonRcs"] = 0, ["NonRsac"] = 1 });
        var facture = new ClientChoisiGuichet(3190701, "R-12", "Me X");
        async Task RefusValider(string quoi, int affichee, DossierGuichet[] dossiers, ClientsGuichet? clients, string message)
        {
            var avant = (await Commande(c1), await Commande(c2), await Compter("v2.AFFAIRE"), await Compter("v2.COMMANDE"), await Journal(), await Compter("v2.DEMANDE"));
            var (s, r) = await Valider(affichee, dossiers, clients);
            var apres = (await Commande(c1), await Commande(c2), await Compter("v2.AFFAIRE"), await Compter("v2.COMMANDE"), await Journal(), await Compter("v2.DEMANDE"));
            Exiger(s == HttpStatusCode.UnprocessableEntity && r.Message == message && avant == apres,
                $"valider, {quoi} : refusé au mot près de NéoRIG, rien d'écrit (lu : {(int)s} « {r.Message} »)");
        }
        var sansRien = new ClientsGuichet(null, null, false, false, false);
        await RefusValider("aucun dossier", c1, [], new(facture, null, false, false, false), GuichetCommandesWeb.PanierVide);
        await RefusValider("SANS CLIENT NI CASE", c1, [Alpha(c1, ["V"]), Beta(c2)], sansRien, GuichetCommandesWeb.FactureManquante);
        Exiger(GuichetCommandesWeb.FactureManquante == "Choisissez un client à facturer, ou cochez « Non facturable ».",
            "le refus sans client ni case est ClientsCommandeManuelleErrors.FactureManquante, au mot près");
        await RefusValider("non facturable SANS AUCUN client", c1, [Alpha(c1, ["V"])], new(null, null, false, true, false), GuichetCommandesWeb.DestinataireManquant);
        await RefusValider("dossier sans produit", c1, [Alpha(c1, [])], new(facture, null, false, false, false), GuichetCommandesWeb.DossierVide("ALPHA GUICHET SARL"));
        await RefusValider("quantité nulle", c1, [Alpha(c1, ["V"], 0)], new(facture, null, false, false, false), GuichetCommandesWeb.QuantiteNulle("ALPHA GUICHET SARL"));
        await RefusValider("même dossier deux fois", c1, [Alpha(c1, ["V"]), Alpha(c2, ["D"])], new(facture, null, false, false, false),
            GuichetCommandesWeb.Doublon("ALPHA GUICHET SARL"));
        await RefusValider("type inconnu", c1, [Alpha(c1, ["QQ"])], new(facture, null, false, false, false), GuichetCommandesWeb.TypeInconnu("QQ"));
        await RefusValider("certificat de non-opposition", c1, [Alpha(c1, ["V"]) with { Famille = 13 }], new(facture, null, false, false, false),
            EcritureCommandesWeb.SansControleDelivrance);
        await RefusValider("commande d'Infogreffe affichée", commandeIg, [Alpha(commandeIg, ["V"])], new(facture, null, false, false, false),
            GuichetCommandesWeb.CommandeHorsGuichet);
        await RefusValider("destinataire sans adresse par défaut", c1, [Alpha(c1, ["V"])],
            new(facture, new ClientChoisiGuichet(3190702), true, false, false), GuichetCommandesWeb.ClientSansAdresse);
        // La commande seule par les routes d'une commande d'Infogreffe : refusée (CommandesWebErrors.SaisieAuGuichet).
        var (sSeule, rSeule) = await Poster(RoutesTraitementCommandesWeb.Valider, new GesteEcran(TypeGeste.Decider, [c1.ToString(CultureInfo.InvariantCulture)],
            new Dictionary<string, string> { [RoutesTraitementCommandesWeb.ChampDossier] = "3190001" }));
        var (sAtt, rAtt) = await Poster(RoutesTraitementCommandesWeb.MettreEnAttente, new GesteEcran(TypeGeste.Decider, [c1.ToString(CultureInfo.InvariantCulture)],
            new Dictionary<string, string>()));
        Exiger(sSeule == HttpStatusCode.UnprocessableEntity && rSeule.Message == RejetCommandesWeb.SaisieAuGuichet
               && sAtt == HttpStatusCode.UnprocessableEntity && rAtt.Message == RejetCommandesWeb.SaisieAuGuichet,
            $"une commande au guichet ne se valide ni ne se met en attente seule (TraiterCommandeWebService.cs:422-425) (lu : « {rSeule.Message} », « {rAtt.Message} »)");

        // --- 5. VALIDER, LE JUMEAU : deux dossiers, client facturé et autre destinataire ; tout s'écrit comme NéoRIG, une seule facture.
        var affaires0 = int.Parse(await Compter("v2.AFFAIRE"), CultureInfo.InvariantCulture);
        var destinataire = new ClientChoisiGuichet(dirigeant, "DEST-1", "Mme Y");
        var (sV, rV) = await Valider(c1, [Alpha(c1, ["V"]), Beta(c2)], new(facture, destinataire, true, false, false), "CABINET GUICHET");
        var numeroRequi = await Valeur($"SELECT DMND_NUM_DEMANDE FROM v2.DEMANDE WHERE DMND_ID_DMND = {requi}");
        var affaire = await Valeur($"SELECT DMND_ID_AFFRE FROM v2.DEMANDE WHERE DMND_ID_DMND = {requi}");
        var lp1 = await Valeur($"SELECT CMDWB_ID_DMND FROM v2.COMMANDE_WEB WHERE CMDWB_ID_CMDWB = {c1}");
        var lp2 = await Valeur($"SELECT CMDWB_ID_DMND FROM v2.COMMANDE_WEB WHERE CMDWB_ID_CMDWB = {c2}");
        var num1 = await Valeur($"SELECT DMND_NUM_DEMANDE FROM v2.DEMANDE WHERE DMND_ID_DMND = {lp1}");
        var num2 = await Valeur($"SELECT DMND_NUM_DEMANDE FROM v2.DEMANDE WHERE DMND_ID_DMND = {lp2}");
        var numeroFacture = await Valeur($"SELECT FACTU_NUMERO_FACTURE FROM v2.FACTURE WHERE FACTU_NUM_DEMANDE = '{numeroRequi}'");
        Exiger(sV == HttpStatusCode.OK && rV.Fait && !rV.Avertissement
               && rV.Message.StartsWith(GuichetCommandesWeb.FactureFaite(GuichetCommandesWeb.Validee(2, "MAN-0042")), StringComparison.Ordinal)
               && rV.Message.EndsWith(GuichetCommandesWeb.Editees(5), StringComparison.Ordinal),
            $"valider la saisie : faite, « Saisie validée : 2 dossier(s) sous la référence MAN-0042. Facture faite : la demande est close. », ses "
            + $"5 documents dans la file (lu : {(int)sV} « {rV.Message} »)");
        // Les documents du REQUI (EcritureDocumentsRequi.cs, mêmes lignes que RIG v2 : BaseRequisitions.cs) : la lettre et la facture sur la REQUI,
        // l'état commandé en deux exemplaires sur la première LPLURI, les deux certificats sur la seconde.
        var editions = await Lignes($"""
            SELECT CONCAT(DMND_CODE_PROSS, '|', DMNED_CODE_MAQUETTE, '|', DMNED_NOMBRE_EXEMPLAIRE, '|', DMNED_DESIGNATION_DESTINATAIRE)
            FROM v2.DEMANDE_EDITION JOIN v2.DEMANDE ON DMND_ID_DMND = DMNED_ID_DMND WHERE DMND_ID_AFFRE = {affaire} ORDER BY DMNED_ID_DMNED
            """);
        Exiger(editions.SequenceEqual(["REQUI|EFORMA1_3_IMP|1|Jean MARTIN", "REQUI|FACT_3_IMP|1|Jean MARTIN", "LPLURI|LOT2_ETAT_END_RSM|2|Jean MARTIN",
                                       "LPLURI|ACNF_1_IMP|1|Jean MARTIN", "LPLURI|CNIRC_2_IMP|1|Jean MARTIN"])
               && await Valeur($"SELECT CMDEND_TYPE_INS_CMND FROM v2.COMMANDE_ETAT_ENDETTEMENT WHERE CMDEND_ID_DMND = {lp1}") == "V",
            $"les documents de la saisie dans la file des éditions (lu : {string.Join(" ; ", editions)})");
        Exiger(await Commande(c1) == $"MAN-0042||V|2|419000001|ALPHA GUICHET SARL|CABINET GUICHET|{Greffe}|MAN|{IdV2Agent}"
               && await Commande(c2) == $"MAN-0042|2|V|5|419000002|BETA GUICHET SAS|CABINET GUICHET|{Greffe}|MAN|{IdV2Agent}",
            $"les deux commandes : validées (V), la dénomination et le SIREN de leur dossier, le client facturé pour requérant (lu : {await Commande(c1)} / {await Commande(c2)})");
        Exiger(await Demande(requi) == $"REQUI|V|0|{num1};{num2}|{affaire}|3190001|2019B19001|3190001|{IdV2Agent}"
               && await Demande(int.Parse(lp1, CultureInfo.InvariantCulture)) == $"LPLURI|V|0|REQUI de la {numeroRequi} - ALPHA GUICHET SARL|{affaire}|3190001|2019B19001|3190001|{IdV2Agent}"
               && await Demande(int.Parse(lp2, CultureInfo.InvariantCulture)) == $"LPLURI|V|0|REQUI de la {numeroRequi} - BETA GUICHET SAS|{affaire}|3190002|2021B19002|3190002|{IdV2Agent}"
               && int.Parse(await Compter("v2.AFFAIRE"), CultureInfo.InvariantCulture) == affaires0 + 1
               && await Valeur($"SELECT CONCAT(AFFRE_LIBELLE, '|', AFFRE_ID_UTLST_CREATION) FROM v2.AFFAIRE WHERE AFFRE_ID_AFFRE = {affaire}") == $"REQUI|{IdV2Agent}",
            $"les demandes : la REQUI close « V » (facturée), nommée des LPLURI, sur le 1er dossier ; une LPLURI close par dossier « REQUI de la "
            + $"{numeroRequi} - … », la même affaire « REQUI », une seule (lu : {await Demande(requi)})");
        var lignesCommande = await Lignes($"""
            SELECT CONCAT(CMMDE_TYPE, '|', CMMDE_QTE, '|', CMMDE_ID_DSRCS, '|', CMMDE_PROVENANCE, '|', CAST(CMMDE_GUICHET AS int))
            FROM v2.COMMANDE WHERE CMMDE_ID_DMND = {requi} ORDER BY CMMDE_ID_CMMDE
            """);
        Exiger(lignesCommande.SequenceEqual(["PV|2|3190001|REQUI|0", "CNF|1|3190002|REQUI|0", "CNRAC|1|3190002|REQUI|0", "CNRCS|1|3190002|REQUI|0"]),
            $"les lignes COMMANDE sur la REQUI : PV x 2 ; CNF, puis CNRAC ET CNRCS pour un non-RSAC (DossierSaisi.LignesCommande) (lu : {string.Join(" ; ", lignesCommande)})");
        Exiger(await Valeur($"SELECT CONCAT(X_EXPRM_ID_CLIEN, '|', X_EXPRM_CATEGORIE_CLIENT) FROM v2.EXPRIMER WHERE X_EXPRM_ID_DMND = {requi}") == "3190701|COMPTE"
               && await Valeur("SELECT CONCAT(INFDS_ID_CLIEN, '|', INFDS_NOM_DESTINATAIRE, '|', INFDS_CIVILITE, '|', INFDS_REFERENCES_CLIENT, '|', INFDS_ALATTENTION, '|', "
                               + $"INFDS_ID_ADRBS, '|', INFDS_BLOC_ADRESSE) FROM v2.INFO_DESTINATAIRE WHERE INFDS_ID_CLIEN = {dirigeant}")
                  == $"{dirigeant}|Jean MARTIN|M|DEST-1|Mme Y|3190802|M Jean MARTIN|8 place DES DIRIGEANTS|13990 FONTVIEILLE",
            $"les clients sur la REQUI : le facturé dans EXPRIMER, le destinataire dans INFO_DESTINATAIRE (son adresse par défaut, ses références)");
        var articles = await Lignes($"""
            SELECT CONCAT(a.ARTUT_CODE_ARTICLE, ' x', a.ARTUT_QUANTITE, ' ', CONVERT(varchar(20), a.ARTUT_MONTANT_TTC), ISNULL(' <' + t.ARTUT_CODE_ARTICLE, ''),
                          ISNULL(' «' + a.ARTUT_COMMENTAIRE + '»', ''))
            FROM v2.ARTICLE_UTILISE AS a LEFT JOIN v2.ARTICLE_UTILISE AS t ON t.ARTUT_ID_ARTUT = a.ARTUT_ID_TITRE_LIE
            WHERE a.ARTUT_NUM_DEMANDE = '{numeroRequi}' AND a.ARTUT_ID_AFFRE = {affaire} AND a.ARTUT_ID_CLIEN = 3190701 AND a.ARTUT_NUMERO_FACTURE = '{numeroFacture}'
            ORDER BY CASE WHEN a.ARTUT_ID_TITRE_LIE IS NULL THEN a.ARTUT_ID_ARTUT ELSE a.ARTUT_ID_TITRE_LIE END, a.ARTUT_ID_ARTUT
            """);
        string[] attendus = ["REQUI x1 0.00 «BETA GUICHET SAS»", "212 x1 1.56 <REQUI", "801 x1 1.26 <REQUI", "REQUI x1 0.00 «BETA GUICHET SAS»",
                             "24-1 x1 1.30 <REQUI", "24-2 x1 1.30 <REQUI", "801 x1 1.26 <REQUI", "PNVFE x2 0.00 «ALPHA GUICHET SARL»",
                             "PNVFE-1 x2 9.60 <PNVFE", "802 x2 5.18 <PNVFE"];
        Exiger(articles.SequenceEqual(attendus),
            $"les articles sur la REQUI et son affaire, au client facturé, rattachés à la facture : les familles de certificats (REQUI, 212, 801 ; "
            + $"REQUI, 24-1, 24-2, 801), puis le titre de l'état (PNVFE et sa composition) et son 802, chacun lié à son titre (lu : {string.Join(" ; ", articles)})");
        Exiger(await Valeur($"SELECT CONCAT(FACTU_ID_CLIEN, '|', CONVERT(varchar(20), FACTU_MONTANT_TTC), '|', CONVERT(varchar(20), FACTU_MONTANT_TVA), '|', FACTU_DESIGNATION_FACTURATION) "
                            + $"FROM v2.FACTURE WHERE FACTU_NUMERO_FACTURE = '{numeroFacture}'") == "3190701|21.46|3.58|PM CABINET GUICHET"
               && numeroFacture.StartsWith("V3-", StringComparison.Ordinal)
               && await Valeur($"SELECT CAST(DMND_FACTURE AS int) FROM v2.DEMANDE WHERE DMND_ID_DMND = {requi}") == "1"
               && rV.Ids.Contains(numeroFacture),
            $"la facture : une seule, sur la REQUI ({numeroFacture}), au client facturé, TTC 21,46 dont TVA 3,58 (17,88 HT à 20 %), la demande facturée");
        var (sV2, rV2) = await Valider(c1, [Alpha(c1, ["V"]), Beta(c2)], new(facture, destinataire, true, false, false));
        Exiger(sV2 == HttpStatusCode.UnprocessableEntity && rV2.Message == GuichetCommandesWeb.NonModifiable
               && int.Parse(await Compter("v2.AFFAIRE"), CultureInfo.InvariantCulture) == affaires0 + 1,
            $"une seconde validation est refusée, rien n'est recréé (lu : « {rV2.Message} »)");

        // --- 6. NON FACTURABLE avec un destinataire seul : passe ; aucun client facturé, aucun article, la REQUI close tout de suite.
        var (_, rNf) = await Creer(2);
        var cNf = Id(rNf);
        var requiNf = await Valeur($"SELECT CMDWB_ID_DMND FROM v2.COMMANDE_WEB WHERE CMDWB_ID_CMDWB = {cNf}");
        var (sNf, rNfv) = await Valider(cNf, [Alpha(cNf, ["V"], 1)], new(null, new ClientChoisiGuichet(3190704, "T-1"), true, true, true));
        Exiger(sNf == HttpStatusCode.OK && rNfv.Message == $"{GuichetCommandesWeb.Validee(1, "MAN-0043")} {GuichetCommandesWeb.Editees(1)}"
               && (await Demande(int.Parse(requiNf, CultureInfo.InvariantCulture))).StartsWith("REQUI|V|0|", StringComparison.Ordinal)
               && await Valeur($"SELECT COUNT(*) FROM v2.EXPRIMER WHERE X_EXPRM_ID_DMND = {requiNf}") == "0"
               && await Valeur($"SELECT COUNT(*) FROM v2.ARTICLE_UTILISE WHERE ARTUT_NUM_DEMANDE = (SELECT DMND_NUM_DEMANDE FROM v2.DEMANDE WHERE DMND_ID_DMND = {requiNf})") == "0"
               && await Valeur($"SELECT CONCAT(CMMDE_TYPE, '|', CAST(CMMDE_GUICHET AS int)) FROM v2.COMMANDE WHERE CMMDE_ID_DMND = {requiNf}") == "PV|1"
               && await Valeur("SELECT CONCAT(INFDS_TYPE_ADRESSE, '|', INFDS_REFERENCES_CLIENT) FROM v2.INFO_DESTINATAIRE WHERE INFDS_ID_CLIEN = 3190704") == "T|T-1",
            $"NON FACTURABLE sans client facturé (un destinataire, remise au guichet) : validée, REQUI close, ni EXPRIMER ni article, COMMANDE au "
            + $"guichet, le destinataire servi par toque (lu : « {rNfv.Message} »)");

        // --- 7. UN ARTICLE ABSENT DES TARIFS (PNXE en sommeil) : la saisie validée, AUCUN article, la REQUI reste ouverte, dit en avertissement.
        var (_, rAb) = await Creer(2);
        var cAb = Id(rAb);
        var requiAb = await Valeur($"SELECT CMDWB_ID_DMND FROM v2.COMMANDE_WEB WHERE CMDWB_ID_CMDWB = {cAb}");
        var (sAb, rAbv) = await Valider(cAb, [Alpha(cAb, ["X"], 1)], new(facture, null, false, false, false));
        Exiger(sAb == HttpStatusCode.OK && rAbv.Avertissement
               && rAbv.Message.StartsWith(GuichetCommandesWeb.ArticleAbsent(GuichetCommandesWeb.Validee(1, "MAN-0044"), "PNXE"), StringComparison.Ordinal)
               && (await Demande(int.Parse(requiAb, CultureInfo.InvariantCulture))).StartsWith("REQUI|Q|1|", StringComparison.Ordinal)
               && await Valeur($"SELECT COUNT(*) FROM v2.ARTICLE_UTILISE WHERE ARTUT_NUM_DEMANDE = (SELECT DMND_NUM_DEMANDE FROM v2.DEMANDE WHERE DMND_ID_DMND = {requiAb})") == "0"
               && await Valeur($"SELECT COUNT(*) FROM v2.EXPRIMER WHERE X_EXPRM_ID_DMND = {requiAb}") == "1",
            $"un titre absent des tarifs (Facture_ArticleAbsent) : la saisie reste validée, aucun article, la REQUI reste ouverte (lu : « {rAbv.Message} »)");

        // --- 8. ANNULER : la sœur supprimée, la REQUI gardée ; la dernière supprimée, la REQUI abandonnée (Q -> X) ; une validée, refusée.
        var (_, rA1) = await Creer(2);
        var a1 = Id(rA1);
        var (_, rA2) = await Creer(5, rA1.Ids[1]);
        var a2 = Id(rA2);
        var requiA = int.Parse(await Valeur($"SELECT CMDWB_ID_DMND FROM v2.COMMANDE_WEB WHERE CMDWB_ID_CMDWB = {a1}"), CultureInfo.InvariantCulture);
        GesteEcran Annuler(int id) => new(TypeGeste.Supprimer, [id.ToString(CultureInfo.InvariantCulture)], new Dictionary<string, string>());
        var (sX1, rX1) = await Poster(RoutesGuichetCommandesWeb.Annuler, Annuler(a2));
        var gardee = await Demande(requiA);
        var (sX2, rX2) = await Poster(RoutesGuichetCommandesWeb.Annuler, Annuler(a1));
        Exiger(sX1 == HttpStatusCode.OK && rX1.Message == GuichetCommandesWeb.Annulee(rA1.Ids[1]) && gardee.StartsWith("REQUI|Q|1|", StringComparison.Ordinal)
               && sX2 == HttpStatusCode.OK && (await Demande(requiA)).StartsWith("REQUI|X|0|", StringComparison.Ordinal)
               && await Valeur($"SELECT COUNT(*) FROM v2.COMMANDE_WEB WHERE CMDWB_ID_CMDWB IN ({a1}, {a2})") == "0",
            $"annuler : la sœur supprimée, la REQUI gardée tant qu'une commande la porte ({gardee}) ; la dernière supprimée, la REQUI abandonnée « X » "
            + $"(lu : {await Demande(requiA)})");
        var (sX3, rX3) = await Poster(RoutesGuichetCommandesWeb.Annuler, Annuler(c1));
        Exiger(sX3 == HttpStatusCode.UnprocessableEntity && rX3.Message == GuichetCommandesWeb.NonModifiable && (await Commande(c1)).Contains("|V|", StringComparison.Ordinal),
            $"annuler une commande validée : refusé au mot près (SaisieManuelleNonModifiable), rien de supprimé (lu : « {rX3.Message} »)");

        // --- 9. LE PONT : nouvelle commande, recherche par éléments, dossier, types, client choisi, « Ajouter une commande », validation.
        Environment.SetEnvironmentVariable(ClientServeur.VariableCompte, Agent);
        ClientServeur client;
        try { client = new ClientServeur(new Uri("http://localhost/"), app.GetTestServer().CreateHandler()); }
        finally { Environment.SetEnvironmentVariable(ClientServeur.VariableCompte, null); }
        JsonElement V(object? v) => JsonSerializer.SerializeToElement(v);
        var vue = await EcranCommandesWeb.OuvrirAsync(client, Greffe);
        Task<VueCommandesWeb> Geste(string geste, object? valeur = null) => EcranCommandesWeb.AgirAsync(client, Greffe, vue.Session, geste, V(valeur));
        try
        {
            var nouvelle = await Geste("NouvelleCommande");
            var p = nouvelle.Panneau;
            Exiger(nouvelle.Message is { Severite: "info" } m0 && m0.Texte == GuichetCommandesWeb.Creee("MAN-0045")
                   && nouvelle.Tuiles.Any(t => t.Etat == "Manuelles" && t.Actif) && p is { Saisie: null, Guichet: { Valider: "Valider la commande", Facture: null } }
                   && p.Pied?.Bande is null && p.Etapes.Length == 3,
                $"pont : « Nouvelle commande » écrite par le serveur, ouverte sous « Commandes manuelles », sa carte « Client et envoi », l'escalier, "
                + $"aucun « Enregistrer la saisie » (lu : « {nouvelle.Message?.Texte} »)");
            var idNouvelle = p!.Id;
            await Geste("Texte", new { champ = "RechSiren", valeur = "" });
            await Geste("Texte", new { champ = "RechRaison", valeur = "\"ALPHA GUICHET\" + SARL" });
            var exacte = await Geste("RelancerRapprochement");
            await Geste("Texte", new { champ = "RechRaison", valeur = "guichet + beta" });
            var deux = await Geste("RelancerRapprochement");
            await Geste("Texte", new { champ = "RechRaison", valeur = "\"GUICHET ALPHA\"" });
            var ordre = await Geste("RelancerRapprochement");
            await Geste("Texte", new { champ = "RechRaison", valeur = "sarl" });
            var frequent = await Geste("RelancerRapprochement");
            await Geste("Texte", new { champ = "RechRaison", valeur = "guichet" });
            var tous = await Geste("RelancerRapprochement");
            string Entites(VueCommandesWeb v) => string.Join(",", v.Panneau?.Rapprochement?.Entites.Select(e => e.Cle) ?? []);
            Exiger(Entites(exacte) == "D3190001" && Entites(deux) == "D3190002" && Entites(ordre) == "" && Entites(tous) == "D3190001,D3190002"
                   && frequent.Panneau?.Rapprochement?.Entites.Length == 50
                   && !Entites(frequent).Contains("D3190001", StringComparison.Ordinal),
                $"pont, recherche par éléments : « \"ALPHA GUICHET\" + SARL » trouve ALPHA seul -- alors que « sarl » seul s'arrête aux 50 "
                + "premiers « AAA nn SARL », sans ALPHA --, « guichet + beta » BETA seul (tous les éléments "
                + $"exigés), « \"GUICHET ALPHA\" » rien (mots exacts dans l'ordre), « guichet » les deux (lu : {Entites(exacte)} / {Entites(deux)} / "
                + $"{Entites(ordre)} / {Entites(tous)})");
            await Geste("Retenir", "D3190001");
            await Geste("CocherType", new { code = "PV", coche = true });
            var choix = await Geste("OuvrirChoixClient", "Facture");
            Exiger(choix.Panneau?.Guichet?.Choix is { Titre: "Client à facturer", Interesse: { Nom: "ALPHA GUICHET SARL" }, Dirigeant: { Nom: "Jean MARTIN" } },
                "pont, la fenêtre de choix : l'intéressé et le dirigeant du dossier retenu, proposés");
            var interesseRetenu = await Geste("RetenirInteresse");
            await Geste("GuichetCase", new { cle = "DestinataireDifferent", coche = true });
            await Geste("OuvrirChoixClient", "Destinataire");
            await Geste("GuichetTexte", new { champ = "Recherche", valeur = "cab" });
            var trouves = await Geste("ChercherClient");
            await Geste("SelectionnerClient", 3190701);
            var retenus = await Geste("RetenirClientSelectionne");
            var g = retenus.Panneau?.Guichet;
            Exiger(interesseRetenu.Panneau?.Guichet?.Facture is { Id: var idFacture, Nom: "ALPHA GUICHET SARL" } && idFacture == interesse
                   && trouves.Panneau?.Guichet?.Choix?.Trouves.Select(t => t.Abrege).SequenceEqual(["CABG"]) == true
                   && g is { Choix: null, DestinataireDifferent: true, Destinataire: { Abrege: "CABG", EnCompte: true }, Facture: { Abrege: var abregeFacture } }
                   && abregeFacture == $"DI{interesse:D8}",
                $"pont, le client : l'intéressé retenu (repris : DI{interesse:D8}), le destinataire cherché et sélectionné, la fenêtre refermée");
            var ajout = await Geste("AjouterCommande");
            var soeur = ajout.Panneau!.Id;
            Exiger(soeur != idNouvelle && ajout.Panneau.Guichet is { Valider: "Valider les 2 commandes", Commandes.Length: 2 } && ajout.Panneau.Etapes[1].Faite == false,
                "pont, « Ajouter une commande » : une seconde commande de la saisie s'ouvre, cases vides ; Valider annonce les 2 commandes");
            var retour = await Geste("Choisir", idNouvelle);
            Exiger(retour.Panneau?.Rapprochement?.Retenue is { Code: "2019B19001" } && retour.Panneau.Types?.Items.Single(i => i.Code == "PV").Coche == true
                   && retour.Panneau.Guichet?.Facture?.Id == interesse,
                "pont : revenir à la première commande retrouve son dossier, ses types cochés et le client de la saisie (gardés en mémoire)");
            // LE PROGRAMME FERME PUIS ROUVERT (plan-faba250a, lot 7) : les deux commandes de la saisie, leur dossier, leurs types, les clients.
            {
                JsonElement Reprise(SaisieDeSession? saisie) => JsonSerializer.SerializeToElement(saisie ?? new(new { }), new JsonSerializerOptions(JsonSerializerDefaults.Web));
                await Geste("GuichetTexte", new { champ = "ReferenceFacture", valeur = "REF-42" });
                await Geste("OuvrirChoixClient", "Destinataire");
                var avant = await Geste("GuichetTexte", new { champ = RoutesGuichetCommandesWeb.ChampNom, valeur = "NOUVEAU CLIENT" });
                var rouverte = await EcranCommandesWeb.RouvrirAsync(client, Greffe, Reprise(avant.Saisie));
                try
                {
                    var gr = rouverte.Panneau?.Guichet;
                    Exiger(avant.Saisie is not null && rouverte.Panneau?.Id == idNouvelle && rouverte.Panneau.Rapprochement?.Retenue is { Code: "2019B19001" }
                           && rouverte.Panneau.Types?.Items.Single(i => i.Code == "PV").Coche == true && gr is { DestinataireDifferent: true, Commandes.Length: 2 }
                           && gr.Facture is { Reference: "REF-42" } f && f.Id == interesse && gr.Destinataire is { Abrege: "CABG", EnCompte: true }
                           && gr.Choix is { Role: "Destinataire", Interesse.Nom: "ALPHA GUICHET SARL", Nouveau.Nom: "NOUVEAU CLIENT" },
                        $"reprise au guichet : la commande, son dossier, ses types, les deux clients et le nouveau client commencé reviennent, relus en base "
                        + $"(lu : {rouverte.Panneau?.Id}, {rouverte.Panneau?.Rapprochement?.Retenue?.Code}, {gr?.Facture?.Reference}, {gr?.Destinataire?.Abrege}, « {rouverte.Message?.Texte} »)");
                    Exiger(Reprise(rouverte.Saisie).GetRawText() == Reprise(avant.Saisie).GetRawText()
                           && !Reprise(avant.Saisie).GetRawText().Contains("CABINET GUICHET", StringComparison.Ordinal),
                        $"reprise au guichet : la meme saisie est gardee, sans copie du client lu ({Reprise(rouverte.Saisie)})");
                }
                finally { EcranCommandesWeb.Fermer(rouverte.Session); }
                await Geste("FermerChoixClient");
                await Geste("GuichetTexte", new { champ = "ReferenceFacture", valeur = "" });
            }
            var refusSoeur = await Geste("Decider", "Valider");
            Exiger(refusSoeur.Message is { Severite: "avertissement" } ms && ms.Texte.StartsWith("Le dossier « MAN-0045 (commande n° ", StringComparison.Ordinal)
                   && refusSoeur.Panneau?.Id == soeur && await Valeur($"SELECT CMDWB_ETAT FROM v2.COMMANDE_WEB WHERE CMDWB_ID_CMDWB = {idNouvelle}") == "S",
                $"pont : une commande de la saisie sans dossier ne peut pas partir (Dossier_Refuse), elle s'ouvre, rien n'est envoyé (lu : « {refusSoeur.Message?.Texte} »)");
            // fix-ok: objection du contrôle final du lot 3, mesurée : ce banc validait « Annuler la commande » au premier clic sur la seule
            // commande affichée (l'écart avec NéoRIG) ; il exige maintenant la confirmation et toute la saisie supprimée, et « Retirer » pour une seule.
            // « Retirer » (RetirerDossierAsync, CommandesWebViewModel.cs:1581-1602) : la sœur seule supprimée, la saisie garde la première,
            // qui s'ouvre avec son dossier.
            var retiree = await Geste("RetirerCommande", soeur);
            Exiger(retiree.Message is null && retiree.Panneau?.Id == idNouvelle
                   && retiree.Panneau.Guichet is { Valider: "Valider la commande", Commandes.Length: 1, Annulation: null }
                   && retiree.Panneau.Rapprochement?.Retenue is { Code: "2019B19001" }
                   && await Valeur($"SELECT COUNT(*) FROM v2.COMMANDE_WEB WHERE CMDWB_ID_CMDWB = {soeur}") == "0"
                   && await Valeur($"SELECT CMDWB_ETAT FROM v2.COMMANDE_WEB WHERE CMDWB_ID_CMDWB = {idNouvelle}") == "S",
                $"pont, « Retirer » une commande de la saisie : la sœur supprimée par le serveur, la première reste et s'ouvre avec son dossier "
                + $"(lu : « {retiree.Message?.Texte} », panneau {retiree.Panneau?.Id})");
            var validee = await Geste("Decider", "Valider");
            var requiPont = await Valeur($"SELECT CMDWB_ID_DMND FROM v2.COMMANDE_WEB WHERE CMDWB_ID_CMDWB = {idNouvelle}");
            Exiger(validee.Message is { } mv && mv.Texte.StartsWith(GuichetCommandesWeb.FactureFaite(GuichetCommandesWeb.Validee(1, "MAN-0045")), StringComparison.Ordinal)
                   && validee.Panneau is null && (await Commande(idNouvelle)).StartsWith("MAN-0045||V|2|419000001|ALPHA GUICHET SARL|ALPHA GUICHET SARL|", StringComparison.Ordinal)
                   && await Valeur($"SELECT DMND_CODE_PROSS FROM v2.DEMANDE WHERE DMND_ID_DMND = {requiPont}") == "LPLURI"
                   // Le CABINET est destinataire deux fois : de la saisie du titre absent (section 7, le facturé reçoit) et de celle-ci.
                   && await Valeur($"SELECT COUNT(*) FROM v2.INFO_DESTINATAIRE WHERE INFDS_ID_CLIEN = 3190701") == "2",
                $"pont, Valider : la saisie écrite par le serveur (commande V sur sa LPLURI, facture faite, le CABINET destinataire), la liste relue "
                + $"(lu : « {validee.Message?.Texte} », panneau {validee.Panneau?.Id}, {await Commande(idNouvelle)}, "
                + $"{await Valeur($"SELECT DMND_CODE_PROSS FROM v2.DEMANDE WHERE DMND_ID_DMND = {requiPont}")}, "
                + $"{await Valeur("SELECT COUNT(*) FROM v2.INFO_DESTINATAIRE WHERE INFDS_ID_CLIEN = 3190701")})");

            // « Non facturable », le destinataire seul : le requérant reste celui de la commande (vide), jamais le destinataire -- « le
            // requérant est le client qui paie » (DetailCommandeWebNode.cs:1401-1403 de NéoRIG).
            var seule = (await Geste("NouvelleCommande")).Panneau!.Id;
            await Geste("Texte", new { champ = "RechRaison", valeur = "\"ALPHA GUICHET\" + SARL" });
            await Geste("RelancerRapprochement");
            await Geste("Retenir", "D3190001");
            await Geste("CocherType", new { code = "PV", coche = true });
            await Geste("GuichetCase", new { cle = "NonFacturable", coche = true });
            await Geste("GuichetCase", new { cle = "DestinataireDifferent", coche = true });
            await Geste("OuvrirChoixClient", "Destinataire");
            await Geste("GuichetTexte", new { champ = "Recherche", valeur = "cab" });
            await Geste("ChercherClient");
            await Geste("SelectionnerClient", 3190701);
            await Geste("RetenirClientSelectionne");
            var sansFacture = await Geste("Decider", "Valider");
            Exiger(sansFacture.Message is { } mn && mn.Texte == $"{GuichetCommandesWeb.Validee(1, "MAN-0046")} {GuichetCommandesWeb.Editees(2)}"
                   && (await Commande(seule)).StartsWith("MAN-0046||V|2|419000001|ALPHA GUICHET SARL|-|", StringComparison.Ordinal),
                $"pont, « Non facturable » et le destinataire seul : validée sans facture, le requérant vide (pas le destinataire) "
                + $"(lu : « {sansFacture.Message?.Texte} », {await Commande(seule)})");

            // « Annuler la commande » (AnnulerSaisieManuelleAsync, CommandesWebViewModel.cs:1410-1466) : la question d'abord, au mot près
            // (AnnulerSaisie_Question), rien de supprimé ; « Garder la commande » la referme ; confirmée, TOUTE la saisie est supprimée --
            // l'autre commande d'abord, l'affichée ensuite --, la REQUI abandonnée avec la dernière (Q -> X), « Commande {0} annulée. ».
            var premiere = (await Geste("NouvelleCommande")).Panneau!.Id;
            var seconde = (await Geste("AjouterCommande")).Panneau!.Id;
            var requiSaisie = int.Parse(await Valeur($"SELECT CMDWB_ID_DMND FROM v2.COMMANDE_WEB WHERE CMDWB_ID_CMDWB = {premiere}"), CultureInfo.InvariantCulture);
            string Deux() => $"SELECT COUNT(*) FROM v2.COMMANDE_WEB WHERE CMDWB_ID_CMDWB IN ({premiere}, {seconde})";
            var question = await Geste("AnnulerSaisie");
            var apresQuestion = await Valeur(Deux());
            var refermee = await Geste("GarderSaisie");
            var apresGarder = await Valeur(Deux());
            await Geste("AnnulerSaisie");
            var annulee = await Geste("ConfirmerAnnulerSaisie");
            Exiger(question.Panneau?.Guichet?.Annulation == "La commande MAN-0047 et tout ce qui a été saisi seront supprimés. Continuer ?"
                   && apresQuestion == "2" && refermee.Panneau is { Id: var idGardee, Guichet.Annulation: null } && idGardee == seconde && apresGarder == "2"
                   && annulee.Message is { Severite: "succes" } ma && ma.Texte == GuichetCommandesWeb.Annulee("MAN-0047") && annulee.Panneau is null
                   && await Valeur(Deux()) == "0" && (await Demande(requiSaisie)).StartsWith("REQUI|X|0|", StringComparison.Ordinal),
                $"pont, « Annuler la commande » : la question au mot près, rien supprimé avant (lu : {apresQuestion}), « Garder la commande » "
                + $"ne supprime rien ({apresGarder}) ; confirmée, les deux commandes de la saisie supprimées, la REQUI abandonnée "
                + $"(lu : « {question.Panneau?.Guichet?.Annulation} », « {annulee.Message?.Texte} », {await Valeur(Deux())}, {await Demande(requiSaisie)})");
        }
        finally { EcranCommandesWeb.Fermer(vue.Session); }

        // Le serveur du banc s'arrete avant d'etre detruit (meme regle que tests/NumerotationCompteurCheck, controle « Arret » de
        // tests/SocleCourrielsCheck) : detruit sans StopAsync, l'hote annule ses services de fond sans s'etre arrete et le
        // Surveillant (Serveur/Socle/Supervision/Surveillant.cs:81) sort en « crit » au journal, une fausse panne dans un banc vert.
        await app.StopAsync();
    }
}
