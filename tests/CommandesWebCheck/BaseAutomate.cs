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
using Microsoft.Extensions.DependencyInjection;
using RigV3Desktop.Pont;

// ============================================================ 8. L'AUTOMATE DES COMMANDES WEB EN BASE (lot 1 du plan « Commandes web :
// automate de traitement + écrans réussies / ratées / manuelles », plan-e1519f1d, 03/12/2026). Sur des bases JETABLES et le vrai serveur en
// memoire : la route « Lancer l'automate » (RoutesTraitementCommandesWeb.LancerAutomate) joue UNE passe de
// Serveur/Socle/EcransMain/AutomateCommandesWeb.cs sur des commandes preparees :
//   - reglage du greffe ABSENT, puis « 0 » : rien n'est lu ni ecrit (ni commande, ni demande, ni journal, ni compte de l'automate) ;
//   - reglage « 1 » : la commande au rapprochement direct passe a V, sa demande et ses editions relues en base sont celles du MEME
//     Valider joue par un agent a l'ecran (commande jumelle 3190409), au nom de l'automate ; les autres restent A, chacune avec SA
//     raison relue dans le journal des gestes, mot pour mot celle de l'escalier de l'ecran (aucun debiteur, plusieurs debiteurs,
//     non-opposition, certificat bloque, aucun type recu) ; la saisie au guichet (MAN) et la commande en attente (T) ne sont pas
//     touchees ; une seconde passe ne reecrit pas les memes ratees ;
//   - l'ECRAN (le pont, Pont/EcranCommandesWebBase.cs) ouvert sur les memes commandes donne, marche pour marche, la MEME raison qui
//     ferme Valider : une seule regle (Metier/EscalierCommande.cs).
// Le PARCOURS COMPLET (lot 3 du meme plan, joue d'abord sur la copie des donnees de dev le 03/12/2026) : I. le certificat de
// non-faillite valide par l'automate = celui d'un agent ; J. une ratee traitee a la main depuis son detail quitte « À traiter » pour
// « Validée » ; K. eteint apres une passe allumee, ni la route, ni l'ecran, ni la passe reguliere n'ecrivent plus rien.
// Il faut le SQL Server de developpement : « docker compose up -d ». Identifiants des jeux : 3 190 000 et plus.
//
// L'ENTREE QUI REND CHAQUE PARTIE ROUGE si l'automate etait faux :
//   - le reglage absent puis « 0 » : un automate allume par defaut validerait 3190401 ;
//   - 3190402 (aucun dossier), 3190403 (deux GAMMA a la raison sociale) : sans le rapprochement DIRECT, l'automate retiendrait le premier ;
//   - 3190404 (non-opposition sur un dossier unique) : sans la regle de l'ecran, l'automate la validerait (le serveur la refuserait
//     avec un autre message) ; 3190407 (DELTA en procedure collective) : sans le blocage du certificat, il validerait sans rien delivrer ;
//     3190408 (sans types recus) : il validerait un etat vide ;
//   - 3190405 (MAN) et 3190406 (T) sur le meme dossier unique : un filtre d'origine ou d'etat absent les validerait ;
//   - la seconde passe : sans le controle du passage precedent, chaque ratee serait notee deux fois.
internal static partial class BancAutomate
{
    private const string Greffe = "9319", Agent = "banc.automate";

    /// <summary>Celui qui allume et eteint l'automate par « Reglages du greffe » : un administrateur d'Amitel (EstAmitel ET
    /// EstAdministrateur), seul a pouvoir modifier le greffe (ServiceDroits.PeutModifierLeGreffe) ; l'agent qui traite les commandes ne l'est pas.</summary>
    private const string Administrateur = "banc.automate.admin";
    private const int IdV2Agent = 3190001;
    private const string Courriel = "requerant@exemple.fr";

    /// <summary>Le flux XML d'un etat d'endettement (le format de RIG_DEV) : livraison, types commandes N et V.</summary>
    private static byte[] Flux(string reference, string siren)
        => Encoding.UTF8.GetBytes($"""
            <?xml version="1.0" encoding="utf-8"?>
            <documentParIdentifiantCommande>
              <identifiantCommande><referenceCommande>{reference}</referenceCommande><dateHeureCommande>2026-09-30T08:34:26</dateHeureCommande></identifiantCommande>
              <referenceClient>1007121</referenceClient>
              <coordonneesLivraison>
                <adresseLigne1>ETUDE AUTOMATE BANC</adresseLigne1><adresseLigne3>60 AV DE LA VALLEE</adresseLigne3>
                <codePostal>13520</codePostal><bureauDistributeur>PARADOU</bureauDistributeur><codePays>FR</codePays>
                <adresseEmail>{Courriel}</adresseEmail>
              </coordonneesLivraison>
              <document><identifiantSuiviCommande>{reference}-1</identifiantSuiviCommande>
                <identifiantDocument><typeDeProduit>ET-CP</typeDeProduit><identifiantPrivilegeNantissement><siren>{siren}</siren>
                  <nomDenoRequisition>DEBITEUR BANC</nomDenoRequisition><typePrivilege>01</typePrivilege><typePrivilege>02</typePrivilege>
                </identifiantPrivilegeNantissement></identifiantDocument><nbExemplaires>1</nbExemplaires></document>
            </documentParIdentifiantCommande>
            """);

    public static async Task JouerAsync(Action<bool, string> exiger, string racine)
    {
        void Exiger(bool ok, string quoi) => exiger(ok, "automate en base : " + quoi);

        await using var commune = await BaseJetable.CreerAsync("CwAutoCommune");
        await using var greffe = await BaseJetable.CreerAsync("CwAutoGreffe");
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
            INSERT INTO soc.Service (CodeGreffe, Abrege, Nom) VALUES (@g, 'AUT', N'Commandes web');
            INSERT INTO soc.Role (Nom, Libelle) VALUES ('BANC_AUTOMATE', 'Banc CommandesWeb automate');
            INSERT INTO soc.Fonction (Code,Libelle,TypeV2) VALUES ('PROC_COMMANDES_WEB','Commandes web','V3');
            INSERT INTO soc.RoleFonction (Role,Fonction) VALUES ('BANC_AUTOMATE','PROC_COMMANDES_WEB');
            INSERT INTO soc.Compte (IdV2, CompteWindows, Nom, Prenom, Abrege, Civilite, CodeGreffe, IdService, Desactive)
            SELECT @idv2, @a, 'BANC', 'Agent', 'BAGENT', 'M.', @g, Id, 0 FROM soc.Service;
            INSERT INTO soc.CompteRole (IdCompte, Role) SELECT Id, 'BANC_AUTOMATE' FROM soc.Compte WHERE CompteWindows = @a;
            INSERT INTO soc.Compte (IdV2, CompteWindows, Nom, Prenom, Abrege, Civilite, CodeGreffe, IdService, Desactive, EstAmitel, EstAdministrateur)
            SELECT NULL, @admin, 'BANC', 'Administrateur', 'BADMIN', 'M.', @g, Id, 0, 1, 1 FROM soc.Service;
            INSERT INTO soc.CompteRole (IdCompte, Role) SELECT Id, 'BANC_AUTOMATE' FROM soc.Compte WHERE CompteWindows = @admin;
            """, ("@g", Greffe), ("@a", Agent), ("@idv2", IdV2Agent), ("@admin", Administrateur));
        var serveurBancs = new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs());
        var authentification = new SqlConnectionStringBuilder(serveurBancs.ConnectionString);
        authentification.Remove("Data Source");
        await Executer(commune.Connexion,
            "INSERT INTO soc.Greffe (CodeGreffe, Nom, Serveur, BaseV2, BaseV3, EstBeta, EstOutreMer, Fuseau, ModifiePar, ModifieLe) " +
            "VALUES (@c, @n, @s, @v2, @v3, 0, 0, 'Romance Standard Time', 'banc', SYSDATETIME());",
            ("@c", Greffe), ("@n", "Greffe du banc de l'automate"), ("@s", serveurBancs.DataSource), ("@v2", "RIG_BANC_" + Greffe), ("@v3", greffe.Nom));

        // Les tables V2 que la validation et son edition lisent et ecrivent, aux types de RIG_DEV (celles de BaseDocuments.cs) ; un banc
        // qui valide pose REQUI_EDITION = 0 (emission immediate, sur l'imprimante du greffe).
        await Sql("""
            CREATE TABLE v2.AFFAIRE (AFFRE_ID_AFFRE int IDENTITY(3190001, 1) NOT NULL PRIMARY KEY, AFFRE_DATE_CREATION datetime NULL);
            CREATE TABLE v2.DEMANDE (DMND_ID_DMND int IDENTITY(3190101, 1) NOT NULL PRIMARY KEY, DMND_NUM_DEMANDE varchar(11) NOT NULL,
                DMND_NOM varchar(255) NULL, DMND_NOM_UTILISATEUR varchar(255) NULL, DMND_ID_UTLST int NULL, DMND_NUM_INDICATIF varchar(14) NULL,
                DMND_ETAT_DEMANDE varchar(1) NOT NULL, DMND_EN_COURS bit NOT NULL, DMND_CODE_PROSS varchar(40) NULL, DMND_ID_AFFRE int NULL,
                DMND_DATE_CREATION datetime NULL, DMND_ID_DSRCS int NULL, DMND_ID_AUTRE int NULL);
            ALTER TABLE v2.DEMANDE ADD DMND_ID_DMND_MERE int NULL;
            
            INSERT INTO ref.Pays (Code, CodeDeuxLettres, Libelle, EstActif, EstCee) VALUES ('FRA','FR','France',1,1),('CHE','CH','Suisse',1,0);
            
            INSERT INTO ref.TypeVoie (Code, Libelle) VALUES ('R','Rue');
            CREATE TABLE v2.COMMANDE_WEB (CMDWB_ID_CMDWB int NOT NULL PRIMARY KEY, CMDWB_ID_DMND int NULL, CMDWB_ORIGINE varchar(3) NOT NULL,
                CMDWB_ID_ADRBS int, CMDWB_ID_ADRBS_CORRIGEE int,
                CMDWB_CODE_GREFFE varchar(4) NOT NULL DEFAULT '9319',
                CMDWB_REFERENCE_COMMANDE varchar(100) NOT NULL, CMDWB_NUMERO_SUIVI varchar(100) NOT NULL, CMDWB_DATE_COMMANDE datetime NOT NULL,
                CMDWB_FAMILLE tinyint NOT NULL, CMDWB_TYPE_PRODUIT varchar(10) NOT NULL, CMDWB_SIREN varchar(9) NULL, CMDWB_DENOMINATION varchar(255) NULL,
                CMDWB_NOM_REQUERANT varchar(255) NULL, CMDWB_FLUX varbinary(max) NULL, CMDWB_ETAT char(1) NOT NULL, CMDWB_MOTIF varchar(500) NULL,
                CMDWB_DATE_TRAITEMENT datetime NULL, CMDWB_ID_UTLST int NULL, CMDWB_DATE_MODIFICATION datetime NOT NULL);
            CREATE TABLE v2.TYPE_INSCRIPTION (R_TYPEINSCRI_VALEUR varchar(5) NOT NULL PRIMARY KEY, R_TYPEINSCRI_LIBELLE_ECRAN varchar(35) NOT NULL,
                R_TYPEINSCRI_PARIS varchar(16) NULL);
            INSERT INTO v2.TYPE_INSCRIPTION VALUES ('N', 'Nantissement fonds de commerce', '01'), ('V', 'Privilège de vendeur', '02');
            CREATE TABLE v2.PARAMETRE_EDITION (PRMED_CODE varchar(40) NOT NULL PRIMARY KEY, PRMED_LIBELLE varchar(100) NOT NULL,
                PRMED_RECTO_VERSO bit NOT NULL, PRMED_CODE_PROCESSUS varchar(40) NULL, PRMED_CODE_MAQUETTE varchar(40) NULL,
                PRMED_TYPE_GENERATION varchar(15) NULL, PRMED_TYPE_PAPIER varchar(10) NULL);
            INSERT INTO v2.PARAMETRE_EDITION VALUES ('LOT2_ETAT_END_RSM', 'Etat d''endettement', 1, 'ETAT_ENDETTEMENT', 'LOT2_ETAT_END_RSM', 'FUSION_RIG', 'SECURISE');
            CREATE TABLE v2.CODE_MODELE_DOC (R_CODEMODELE_VALEUR varchar(50) NOT NULL PRIMARY KEY, R_CODEMODELE_LIBELLE_ECRAN varchar(35) NOT NULL);
            INSERT INTO v2.CODE_MODELE_DOC VALUES ('EFORMA1_3_IMP', 'lettre d''envoi REQUI ');
            CREATE TABLE v2.INFO_DESTINATAIRE (INFDS_ID_INFDS int IDENTITY(3190201, 1) NOT NULL PRIMARY KEY, INFDS_TRANSMISSION varchar(3) NULL,
                INFDS_DATE_EN_TETE datetime NULL, INFDS_NOM_DESTINATAIRE varchar(255) NULL, INFDS_FORMAT_NON_STRUCTURE bit NULL,
                INFDS_BLOC_ADRESSE varchar(800) NULL, INFDS_CODE_POSTAL varchar(9) NULL, INFDS_LOCALITE_POSTALE varchar(35) NULL, INFDS_CLIENT bit NULL);
            CREATE TABLE v2.LIGNE_EDITION (LGEDT_ID_LGEDT int IDENTITY(3190301, 1) NOT NULL PRIMARY KEY, LGEDT_ID_DMND int NULL,
                LGEDT_CODE_MODELE_DOC varchar(50) NULL, LGEDT_TRANSMISSION varchar(3) NULL, LGEDT_NUM_ORDRE smallint NULL, LGEDT_NOMBRE smallint NULL,
                LGEDT_ETAT_EDT varchar(1) NULL, LGEDT_ETAT varchar(1) NULL, LGEDT_ETAT_TRS varchar(1) NULL, LGEDT_SCEAU varchar(100) NULL,
                LGEDT_IMP_BAC varchar(20) NULL, LGEDT_DESTINATION_PHYSIQUE varchar(255) NULL, LGEDT_RECTO_VERSO bit NULL, LGEDT_ID_INFDS int NULL,
                LGEDT_ID_UTLST int NULL);
            CREATE TABLE v2.DEMANDE_EDITION (DMNED_ID_DMNED int IDENTITY(3190401, 1) NOT NULL PRIMARY KEY, DMNED_ID_DMND int NULL,
                DMNED_DATE_CREATION datetime NULL, DMNED_PHASE_TRAITEMENT varchar(10) NULL, DMNED_LIBELLE_DOCUMENT varchar(255) NULL,
                DMNED_CODE_MAQUETTE varchar(40) NULL, DMNED_TYPE_PAPIER varchar(10) NULL, DMNED_NOMBRE_EXEMPLAIRE smallint NULL,
                DMNED_ID_LGEDT int NULL, DMNED_CODE_PROCESSUS varchar(40) NULL, DMNED_TYPE_GENERATION varchar(32) NULL,
                DMNED_PARAMETRE_GENERATION varchar(max) NULL, DMNED_CODE_ENTITE_SOURCE varchar(16) NULL, DMNED_VALEUR_ID_SOURCE varchar(40) NULL,
                DMNED_LIBELLE_SOURCE varchar(max) NULL, DMNED_LES_NUMEROS varchar(128) NULL, DMNED_DESIGNATION_DESTINATAIRE varchar(255) NULL,
                DMNED_BLOC_ADRESSE_DESTINATAIRE varchar(800) NULL, DMNED_IMPRIMANTE varchar(255) NULL, DMNED_LOT varchar(255) NULL,
                DMNED_NUM_GROUPE varchar(40) NULL, DMNED_IMPRESSION bit NULL, DMNED_EMAIL_TYPE varchar(40) NULL,
                DMNED_ADRESSE_MAIL_DESTINATAIRE varchar(1000) NULL);
            CREATE TABLE v2.DEMANDE_EDITION_EMAIL (DMEEE_ID_DMEEE int IDENTITY(3190501, 1) NOT NULL PRIMARY KEY, DMEEE_ID_DMNED int NOT NULL,
                DMEEE_TYPE varchar(40) NOT NULL, DMEEE_SUJET varchar(200) NOT NULL, DMEEE_CORPS varchar(4000) NOT NULL, DMEEE_FROM varchar(200) NULL,
                DMEEE_COPY_TO varchar(max) NULL, DMEEE_CORPS_HTML bit NOT NULL, DMEEE_TO varchar(max) NULL, DMEEE_DATE_CREATION datetime NOT NULL,
                DMEEE_DATE_ENVOI datetime NULL, DMEEE_ERREUR varchar(1000) NULL, DMEEE_IS_ENVOI_MAIL_FORMAT_ORIGINE bit NOT NULL);
            CREATE TABLE v2.COMMANDE_ETAT_ENDETTEMENT (CMDEND_ID_CMDEND int IDENTITY(3190601, 1) NOT NULL PRIMARY KEY, CMDEND_ID_ENTRP int NULL,
                CMDEND_ID_DMND int NOT NULL, CMDEND_TYPE_INS_CMND varchar(max) NOT NULL, CMDEND_KBIS bit NOT NULL, CMDEND_ETAT_TRAITEMENT varchar(2) NOT NULL,
                CMDEND_ORIGINE varchar(50) NULL, CMDEND_ID_DBEND int NULL, CMDEND_ID_ADRBS_CONCERNANT int NULL, CMDEND_CERTIF_NON_FAILLITE bit NOT NULL);
            CREATE TABLE v2.PSEUDO_VARIABLE (PSDVR_CPT int IDENTITY(3190701, 1) NOT NULL PRIMARY KEY, PSDVR_ID_DEMANDE int NOT NULL,
                PSDVR_NOM_VARIABLE varchar(50) NOT NULL, PSDVR_VALEUR_VARIABLE varchar(max) NULL);
            CREATE TABLE v2.IMPRIMANTE_PS (R_IMPRIMANTE_VALEUR varchar(255) NOT NULL PRIMARY KEY, R_IMPRIMANTE_ACTIVATION bit NOT NULL);
            INSERT INTO v2.IMPRIMANTE_PS VALUES ('IMP_A', 1);
            CREATE TABLE v2.PARAMETRE_LIGNE_EDITION (PLGEDT_ID_PLGEDT int NOT NULL PRIMARY KEY, PLGEDT_CODE_PROC varchar(40) NOT NULL,
                PLGEDT_CODE_MODELE_DOC varchar(50) NOT NULL, PLGEDT_EMAIL_TYPE varchar(40) NULL);
            CREATE TABLE v2.DEBITEUR_END (DBEND_ID_DBEND int NOT NULL PRIMARY KEY, DBEND_ID_RPRTR int NULL, DBEND_ID_INSCR int NULL, DBEND_ID_ADRBS int NULL,
                DBEND_DESIGNATION varchar(128) NULL, DBEND_NUM_SIREN varchar(10) NULL, DBEND_DENOMINATION varchar(max) NULL);
            CREATE TABLE v2.RADIATION_TOTALE (RDTTL_ID_RDTTL int NOT NULL PRIMARY KEY, RDTTL_ID_INSCR int NULL, RDTTL_DATE_RADIATION datetime NULL);
            CREATE TABLE v2.PROCEDURE_COLLECTIVE (PRCLL_ID_PRCLL int NOT NULL PRIMARY KEY, PRCLL_ID_RPRTR int NULL, PRCLL_NON_DIFFUSABLE bit NULL,
                PRCLL_ID_NINSC int NULL, PRCLL_ETAT_PC varchar(1) NULL, PRCLL_CODE_CLOTURE varchar(5) NULL, PRCLL_NOM_AFFAIRE varchar(255) NULL);
            CREATE TABLE v2.CODE_CLOTURE (R_CODECLOTUR_VALEUR varchar(5) NOT NULL PRIMARY KEY, R_CODECLOTUR_ARRET_DIFF_INFO bit NULL);
            INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, TailleChrono, Debut) VALUES ('DMD', YEAR(GETDATE()), 'LAQC', 2, 'D', 5, 1);
            INSERT INTO soc.Reglage (Code, Libelle, Valeur) VALUES ('NOM_FICHIER_SIGNATURE', 'Signature', 'Signature'),
                ('REQUI_PRINTER_DEFAULT', 'Imprimante par défaut', 'IMP_A'), ('REQUI_EDITION', 'Edition REQUI', '0');
            """);

        // Les dossiers : ALPHA seul a son SIREN (rapprochement direct) ; deux GAMMA a la meme raison sociale ; DELTA en procedure collective.
        await Sql("""
            INSERT INTO ref.TypeVoie (Code) SELECT v.c FROM (VALUES ('RUE')) AS v (c) WHERE NOT EXISTS (SELECT 1 FROM ref.TypeVoie WHERE Code = v.c);
            SET IDENTITY_INSERT rcs.Adresse ON;
            INSERT INTO rcs.Adresse (Id, NumeroVoie, TypeVoie, NomVoie, CodePostal, Localite) VALUES
                (3190801, '1', 'RUE', 'DU SIEGE ALPHA', '13520', 'PARADOU'), (3190803, '3', 'RUE', 'DU SIEGE GAMMA', '13520', 'PARADOU'),
                (3190804, '4', 'RUE', 'DU SIEGE GAMMA BIS', '13520', 'PARADOU'), (3190805, '5', 'RUE', 'DU SIEGE DELTA', '13520', 'PARADOU');
            SET IDENTITY_INSERT rcs.Adresse OFF;
            INSERT INTO ref.FormeJuridique (Code) SELECT v.c FROM (VALUES ('RL'), ('SA'), ('ZZ')) AS v (c) WHERE NOT EXISTS (SELECT 1 FROM ref.FormeJuridique WHERE Code = v.c);
            SET IDENTITY_INSERT rcs.Personne ON;
            INSERT INTO rcs.Personne (Id, Nature) VALUES (3190001, 'Morale'), (3190003, 'Morale'), (3190004, 'Morale'), (3190005, 'Morale');
            SET IDENTITY_INSERT rcs.Personne OFF;
            SET IDENTITY_INSERT rcs.Identite ON;
            INSERT INTO rcs.Identite (IdPersonne, Id, SirenDeclare, Civilite, Denomination, FormeJuridique, IdAdresse) VALUES
                (3190001, 3190001, '419000001', NULL, 'ALPHA AUTOMATE SARL', 'RL', 3190801),
                (3190003, 3190003, '419000003', NULL, 'GAMMA AUTOMATE SARL', 'RL', 3190803),
                (3190004, 3190004, '419000004', NULL, 'GAMMA AUTOMATE SAS', 'ZZ', 3190804),
                (3190005, 3190005, '419000005', NULL, 'DELTA AUTOMATE SA', 'SA', 3190805);
            SET IDENTITY_INSERT rcs.Identite OFF;
            SET IDENTITY_INSERT rcs.Dossier ON;
            INSERT INTO rcs.Dossier (Id, IdIdentite, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation, EstSansActivite, ModifieLe, EtatDossier, EstSirenProvisoire, EstAccre, EstAutoEntrepreneur, EstEirl, EstAutoEntrepreneurRegularise) VALUES
                (3190001, 3190001, 'B1', '2019B19001', '419000001', '20190312', 'C', 0, '20190312', '1', 0, 0, 0, 0, 0),
                (3190003, 3190003, 'B1', '2020B19003', '419000003', '20200312', 'C', 0, '20200312', '1', 0, 0, 0, 0, 0),
                (3190004, 3190004, 'B1', '2021B19004', '419000004', '20210312', 'C', 0, '20210312', '1', 0, 0, 0, 0, 0),
                (3190005, 3190005, 'B1', '2022B19005', '419000005', '20220312', 'C', 0, '20220312', '1', 0, 0, 0, 0, 0);
            SET IDENTITY_INSERT rcs.Dossier OFF;
            SET IDENTITY_INSERT rec.Inscription ON;
            INSERT INTO rec.Inscription (Id, NumeroInscription, TypeInscription, ParTransfert, DateInscription, DatePeremption, Renouvelable, EtatInfo, DateDiffusion) VALUES
                (3190901, '2020N19001', 'N', 0, '20200101', NULL, 0, 'C', '20200101');
            SET IDENTITY_INSERT rec.Inscription OFF;
            INSERT INTO v2.DEBITEUR_END VALUES (3191001, 3190001, 3190901, 3190801, 'ALPHA DESIGNATION', '419000001', 'ALPHA DEBITEUR');
            INSERT INTO v2.PROCEDURE_COLLECTIVE (PRCLL_ID_PRCLL, PRCLL_ID_RPRTR, PRCLL_NON_DIFFUSABLE, PRCLL_ID_NINSC, PRCLL_ETAT_PC, PRCLL_CODE_CLOTURE) VALUES (3191201, 3190005, 0, NULL, 'O', NULL);
            """);
        await Sql(SchemaCertificats);
        await Sql("""
            INSERT INTO ref.Commune (CodeInsee, Nom, LocalitePostale, CodePostal, CodeGreffe, EstPerime) VALUES ('38185','GRENOBLE',NULL,'38000',NULL,0),('38999','AUTRE',NULL,'38000',NULL,0),
                ('38998','AUTRE',NULL,'38000',NULL,0),('38185','GRENOBLE',NULL,'38100',NULL,0);
            """);
        async Task Commande(int id, string origine, string reference, int famille, string etat, string? siren, string denomination, bool avecFlux)
            => await Sql("""
                INSERT INTO v2.COMMANDE_WEB (CMDWB_ID_CMDWB, CMDWB_ORIGINE, CMDWB_REFERENCE_COMMANDE, CMDWB_NUMERO_SUIVI, CMDWB_DATE_COMMANDE,
                    CMDWB_FAMILLE, CMDWB_TYPE_PRODUIT, CMDWB_SIREN, CMDWB_DENOMINATION, CMDWB_FLUX, CMDWB_ETAT, CMDWB_DATE_MODIFICATION)
                VALUES (@id, @o, @r, @r, '20260930 08:34', @f, 'ET-CP', @s, @d, CONVERT(varbinary(max), @flux), @e, '20260930')
                """, ("@id", id), ("@o", origine), ("@r", reference), ("@f", famille), ("@s", siren), ("@d", denomination), ("@e", etat),
                ("@flux", avecFlux ? Flux(reference, siren ?? "") : null));
        await Commande(3190401, "IG", "IG-61203-AUTO1", 2, "A", "419000001", "ALPHA AUTOMATE SARL", avecFlux: true);
        await Commande(3190402, "IG", "IG-61203-AUTO2", 2, "A", "419999999", "PERSONNE INCONNUE", avecFlux: true);
        await Commande(3190403, "SL", "SL-61203-AUTO3", 2, "A", null, "GAMMA AUTOMATE", avecFlux: true);
        await Commande(3190404, "IG", "IG-61203-AUTO4", 13, "A", "419000001", "ALPHA AUTOMATE SARL", avecFlux: false);
        await Commande(3190405, "MAN", "MAN-61203-AUTO5", 5, "A", "419000001", "ALPHA AUTOMATE SARL", avecFlux: false);
        await Commande(3190406, "IG", "IG-61203-AUTO6", 2, "T", "419000001", "ALPHA AUTOMATE SARL", avecFlux: true);
        await Commande(3190407, "IG", "IG-61203-AUTO7", 5, "A", "419000005", "DELTA AUTOMATE SA", avecFlux: false);
        await Commande(3190408, "IG", "IG-61203-AUTO8", 2, "A", "419000001", "ALPHA AUTOMATE SARL", avecFlux: false);
        await Commande(3190409, "IG", "IG-61203-AUTO9", 2, "A", "419000001", "ALPHA AUTOMATE SARL", avecFlux: true);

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
        // « Lancer l'automate » REPOND AUSSITOT, la passe en cours sur le serveur (lot 2 du plan : une passe de 150 commandes depassait
        // le delai de l'application) : le banc relit son etat (RoutesTraitementCommandesWeb.Automate) jusqu'a sa fin, et rend son bilan.
        async Task<EtatAutomateLu?> FinDePasse()
        {
            for (var essai = 0; essai < 600; ++essai)
            {
                if (await http.GetFromJsonAsync<EtatAutomateLu>(RoutesEcransMain.Pour(RoutesTraitementCommandesWeb.Automate, Greffe), json)
                    is { EnCours: false } fin)
                    return fin;
                await Task.Delay(100);
            }
            return null;
        }
        async Task<(HttpStatusCode Statut, ResultatGeste? R)> Lancer()
        {
            var reponse = await http.PostAsync(RoutesEcransMain.Pour(RoutesTraitementCommandesWeb.LancerAutomate, Greffe), null);
            var corps = await reponse.Content.ReadAsStringAsync();
            if (reponse.StatusCode != HttpStatusCode.OK)
                return (reponse.StatusCode, corps.Contains("\"fait\"", StringComparison.Ordinal)
                    ? JsonSerializer.Deserialize<ResultatGeste>(corps, json) : new ResultatGeste(false, $"HTTP {(int)reponse.StatusCode} « {corps} »"));
            if (JsonSerializer.Deserialize<EtatAutomateLu>(corps, json) is not { EnCours: true, Lancee: true })
                return (reponse.StatusCode, new ResultatGeste(false, $"la route n'a pas rendu une passe lancee et en cours « {corps} »"));
            return (reponse.StatusCode, await FinDePasse() is { Bilan: { } bilan } fin
                ? new ResultatGeste(true, bilan) { Avertissement = fin.Avertissement } : new ResultatGeste(false, "passe non finie en 60 s"));
        }
        Task<string> Etats() => Valeur("""
            SELECT STRING_AGG(CONCAT(CMDWB_ID_CMDWB, '=', CMDWB_ETAT, '/', ISNULL(CAST(CMDWB_ID_UTLST AS varchar(10)), '-')), ',')
                   WITHIN GROUP (ORDER BY CMDWB_ID_CMDWB) FROM v2.COMMANDE_WEB
            """);
        // Le journal SANS les gestes de « Reglages du greffe » (famille « reglage ») : allumer ou eteindre, c'est l'administrateur qui
        // ecrit, pas l'automate.
        Task<string> Ecrit() => Valeur("""
            SELECT CONCAT((SELECT COUNT(*) FROM v2.DEMANDE), '|', (SELECT COUNT(*) FROM v2.DEMANDE_EDITION), '|',
                          (SELECT COUNT(*) FROM soc.Journal WHERE Famille <> 'reglage'),
                          '|', (SELECT COUNT(*) FROM soc.Compte WHERE CompteWindows = 'rigv3.automate-commandes-web'))
            """);
        async Task<PassageLu[]> Passages()
        {
            await using var cn = new SqlConnection(greffe.Connexion);
            await cn.OpenAsync();
            return await AutomateCommandesWeb.LirePassagesAsync(cn, CancellationToken.None);
        }
        // Lot 5 du meme plan : l'automate s'allume et s'eteint par la route de « Reglages du greffe », comme l'agent le fait dans
        // l'application -- reglage propre a la V3 (ReglagesV3), CREE par sa premiere modification. ABSENT, que la route ne produit pas
        // (aucune ne supprime un reglage), reste du SQL.
        async Task Reglage(string? valeur)
        {
            if (valeur is null)
            {
                await Sql("DELETE FROM soc.Reglage WHERE Code = @c", ("@c", AutomateCommandesWeb.Reglage.Code));
                return;
            }
            using var req = new HttpRequestMessage(HttpMethod.Put, RoutesGreffes.Pour(RoutesGreffes.Reglage, Greffe, AutomateCommandesWeb.Reglage.Code))
            {
                Content = JsonContent.Create(new SaisieReglage(valeur, "Reglages du greffe")),
            };
            req.Headers.Add(RoutesIdentite.EnTeteCompte, Administrateur);
            var reponse = await http.SendAsync(req);
            var relu = reponse.IsSuccessStatusCode ? await reponse.Content.ReadFromJsonAsync<ReglageGreffe>(json) : null;
            Exiger(reponse.StatusCode == HttpStatusCode.OK && relu?.Valeur == valeur,
                $"reglage « {valeur} » pose par la route de « Reglages du greffe », au nom de l'administrateur ({(int)reponse.StatusCode}, relu « {relu?.Valeur} »)");
        }

        // --- A. ETEINT : reglage absent, puis « 0 » -- 422, le message le dit, rien d'ecrit (ni commande, ni demande, ni journal, ni compte).
        var etats0 = await Etats();
        var ecrit0 = await Ecrit();
        foreach (var valeur in new string?[] { null, "0" })
        {
            await Reglage(valeur);
            var (s, r) = await Lancer();
            Exiger(s == HttpStatusCode.UnprocessableEntity && r is { Fait: false } && r.Message == AutomateCommandesWeb.Eteint
                   && await Etats() == etats0 && await Ecrit() == ecrit0,
                $"reglage {(valeur is null ? "absent" : $"« {valeur} »")} : eteint, rien d'ecrit ({(int)s} « {r?.Message} », {await Etats()}, {await Ecrit()})");
        }

        // --- B. LE VALIDER D'UN AGENT, a l'ecran, sur la commande jumelle 3190409 (automate eteint) : le temoin de « comme un agent ».
        Environment.SetEnvironmentVariable(ClientServeur.VariableCompte, Agent);
        ClientServeur client;
        try { client = new ClientServeur(new Uri("http://localhost/"), app.GetTestServer().CreateHandler()); }
        finally { Environment.SetEnvironmentVariable(ClientServeur.VariableCompte, null); }
        static JsonElement V(object? v) => JsonSerializer.SerializeToElement(v);
        await Sql("""
            -- Le siège de BaseDecisions.cs:255-258 réserve 3190806.
            INSERT INTO ref.TypeVoie (Code) SELECT v.c FROM (VALUES ('R')) AS v (c) WHERE NOT EXISTS (SELECT 1 FROM ref.TypeVoie WHERE Code = v.c);
            INSERT INTO ref.Pays (Code) SELECT v.c FROM (VALUES ('FRA')) AS v (c) WHERE NOT EXISTS (SELECT 1 FROM ref.Pays WHERE Code = v.c);
            SET IDENTITY_INSERT rcs.Adresse ON;
            INSERT rcs.Adresse (Id, NumeroVoie, TypeVoie, NomVoie, CodePostal, Localite, CodeInsee, Pays) VALUES
                (3190901, '3', 'R', 'DE LA LIBERTÉ', '38000', 'GRENOBLE', '38185', 'FRA'),
                (3190902, '4', 'R', 'DE LA LIBÉRATION', '38000', 'GRENOBLE', '38185', 'FRA');
            SET IDENTITY_INSERT rcs.Adresse OFF;
            """);
        var vueAgent = await EcranCommandesWeb.OuvrirAsync(client, Greffe);
        try
        {
            Task<VueCommandesWeb> Geste(string nom, object? valeur = null)
                => EcranCommandesWeb.AgirAsync(client, Greffe, vueAgent.Session, nom, V(valeur));
            foreach (var id in new[] { 3190401, 3190409 })
            {
                await Geste("Choisir", id);
                await Geste("OuvrirCoordonnees");
                int revision = 0;
                Task<VueCommandesWeb> Champ(string cle, string valeur, string? insee = null)
                    => Geste("Adresse", new { id, revision = ++revision, cle, valeur, insee });
                var cp = await Champ("CodePostal", "38000");
                Exiger(cp.Coordonnees?.Localites?.Length == 3, "communes et homonymes par la route postale");
                await Champ("Localite", "AUTRE");
                Exiger((await Champ("Voie", "12 bis lib")).Coordonnees?.Voies is [], "pas de voie pour une commune ambiguë");
                var choix = await Champ("Localite", "GRENOBLE", "38185");
                Exiger(choix.Coordonnees?.Voies?.Any(v => v.Saisie == "12 bis Rue DE LA LIBERTÉ") == true,
                    "voie de la commune choisie, avec le numéro et le complément");
                var apercu = await Champ("Voie", "12 bis Rue DE LA LIBERTÉ");
                string[] bloc = ["ETUDE AUTOMATE BANC","12 bis Rue DE LA LIBERTÉ","38000 GRENOBLE"];
                Exiger(apercu.Coordonnees?.Lignes.SequenceEqual(bloc) == true && apercu.Coordonnees.Alertes.Length == 0,
                    "aperçu exact du pli sans fausse alerte hors UE");
                // LE PROGRAMME FERME PUIS ROUVERT (plan-faba250a, lot 7) : l'adresse corrigee et pas encore enregistree revient, l'apercu avec elle.
                var gardee = JsonSerializer.SerializeToElement(apercu.Saisie ?? new(new { }), new JsonSerializerOptions(JsonSerializerDefaults.Web));
                EcranCommandesWeb.Fermer(vueAgent.Session);
                vueAgent = await EcranCommandesWeb.RouvrirAsync(client, Greffe, gardee);
                Exiger(vueAgent.Panneau?.Id == id && vueAgent.Coordonnees is { AdresseCorrigee: false } reprise && reprise.Lignes.SequenceEqual(bloc)
                    && reprise.Champs.Single(c => c.Cle == "Voie").Valeur == "12 bis Rue DE LA LIBERTÉ",
                    $"reprise : l'adresse corrigée revient dans sa fenêtre ({string.Join(" / ", vueAgent.Coordonnees?.Lignes ?? [])}, « {vueAgent.Message?.Texte} »)");
                var sauvee = await Geste("EnregistrerAdresse", new { id });
                var rouverteAdresse = await Geste("OuvrirCoordonnees");
                Exiger(sauvee.Message?.Severite == "succes" && rouverteAdresse.Coordonnees is { AdresseCorrigee: true } corrigee
                    && corrigee.Lignes.SequenceEqual(bloc), $"correction enregistrée puis rouverte ({sauvee.Message?.Texte})");
                await Geste("FermerCoordonnees");
            }
            async Task<string[]> LivraisonDuTableau()
            {
                var lignes = await client.EnvoyerAsync<RechercheCommandesWeb, CommandesWebLues>(
                    RoutesEcransMain.Pour(RoutesCommandesWeb.Tableau, Greffe), new(TableauxCommandesWeb.ATraiter));
                return lignes.Lignes.Single(c => c.Id == 3190409).Livraison ?? [];
            }
            Exiger((await LivraisonDuTableau()).Contains("12 bis Rue DE LA LIBERTÉ"),
                "la lecture de la commande retrouve le bloc corrigé de l'agent habilité");
            await Sql("DELETE FROM soc.RoleFonction WHERE Role='BANC_AUTOMATE' AND Fonction='PROC_COMMANDES_WEB'");
            try
            {
                Exiger(!(await LivraisonDuTableau()).Contains("12 bis Rue DE LA LIBERTÉ"),
                    "la liste ne divulgue pas la correction après retrait de PROC_COMMANDES_WEB");
            }
            finally { await Sql("INSERT soc.RoleFonction (Role,Fonction) VALUES ('BANC_AUTOMATE','PROC_COMMANDES_WEB')"); }
            await EcranCommandesWeb.AgirAsync(client, Greffe, vueAgent.Session, "Retenir", V("D3190001"));
            var validee = await EcranCommandesWeb.AgirAsync(client, Greffe, vueAgent.Session, "Decider", V("Valider"));
            Exiger(validee.Message is { Severite: "succes" } && await Valeur("SELECT CMDWB_ETAT FROM v2.COMMANDE_WEB WHERE CMDWB_ID_CMDWB = 3190409") == "V",
                $"temoin : l'agent valide 3190409 a l'ecran, choix par defaut (« {validee.Message?.Texte} »)");
        }
        finally { EcranCommandesWeb.Fermer(vueAgent.Session); }

        // --- C. ALLUME : une passe.
        await Reglage("1");
        var journal0 = int.Parse(await Valeur("SELECT COUNT(*) FROM soc.Journal"), System.Globalization.CultureInfo.InvariantCulture);
        var (s1, r1) = await Lancer();
        Exiger(s1 == HttpStatusCode.OK && r1 is { Fait: true, Avertissement: false }
               && r1.Message == "Automate des commandes web : 6 commande(s) à traiter examinée(s), 1 validée(s), 5 laissée(s) à traiter.",
            $"reglage « 1 » : une passe, son bilan ({(int)s1} « {r1?.Message} »)");

        // C1. 3190401 validee par l'automate : V, sans operateur RIG v2 (il n'en a pas) ; MAN (3190405) et T (3190406) pas touchees ; les
        //     ratees restent A, sans operateur ; le temoin 3190409 reste celui de l'agent.
        Exiger(await Etats() == "3190401=V/-,3190402=A/-,3190403=A/-,3190404=A/-,3190405=A/-,3190406=T/-,3190407=A/-,3190408=A/-,3190409=V/3190001",
            $"etats apres la passe : une a V (automate), MAN et T intactes, les ratees a A ({await Etats()})");

        // C2. La demande et les editions de 3190401 : celles du Valider de l'agent (3190409), au nom de l'automate.
        Task<string> Demande(int id) => Valeur($"""
            SELECT CONCAT(d.DMND_CODE_PROSS, '|', d.DMND_ETAT_DEMANDE, '|', CAST(d.DMND_EN_COURS AS int), '|', d.DMND_ID_DSRCS, '|', d.DMND_NUM_INDICATIF,
                          -- Le nom porte la reference sans son prefixe d'origine (« Infogreffe - N° 61203-AUTO1 du … ») : ses cinq derniers
                          -- caracteres (AUTO1, AUTO9) sont ce qui distingue les deux commandes.
                          '|', REPLACE(d.DMND_NOM, RIGHT(w.CMDWB_REFERENCE_COMMANDE, 5), '<ref>'))
            FROM v2.DEMANDE AS d JOIN v2.COMMANDE_WEB AS w ON w.CMDWB_ID_DMND = d.DMND_ID_DMND WHERE w.CMDWB_ID_CMDWB = {id}
            """);
        Task<string> Auteur(int id) => Valeur($"""
            SELECT CONCAT(d.DMND_NOM_UTILISATEUR, '|', ISNULL(CAST(d.DMND_ID_UTLST AS varchar(10)), '-'))
            FROM v2.DEMANDE AS d JOIN v2.COMMANDE_WEB AS w ON w.CMDWB_ID_DMND = d.DMND_ID_DMND WHERE w.CMDWB_ID_CMDWB = {id}
            """);
        Task<List<string>> Editions(int id) => Lignes($"""
            SELECT CONCAT(e.DMNED_CODE_MAQUETTE, '|', e.DMNED_LIBELLE_DOCUMENT, '|', e.DMNED_TYPE_PAPIER, '|', e.DMNED_NOMBRE_EXEMPLAIRE, '|',
                          e.DMNED_PHASE_TRAITEMENT, '|', ISNULL(e.DMNED_IMPRIMANTE, '(null)'), '|', ISNULL(e.DMNED_EMAIL_TYPE, '(null)'))
            FROM v2.DEMANDE_EDITION AS e JOIN v2.COMMANDE_WEB AS w ON w.CMDWB_ID_DMND = e.DMNED_ID_DMND
            WHERE w.CMDWB_ID_CMDWB = {id} ORDER BY e.DMNED_ID_DMNED
            """);
        Task<string> CommandeEtat(int id) => Valeur($"""
            SELECT CONCAT(k.CMDEND_TYPE_INS_CMND, '|', k.CMDEND_ORIGINE, '|', k.CMDEND_ETAT_TRAITEMENT, '|', ISNULL(CAST(k.CMDEND_ID_ENTRP AS varchar(10)), '-'))
            FROM v2.COMMANDE_ETAT_ENDETTEMENT AS k JOIN v2.COMMANDE_WEB AS w ON w.CMDWB_ID_DMND = k.CMDEND_ID_DMND WHERE w.CMDWB_ID_CMDWB = {id}
            """);
        var (demandeAuto, demandeAgent) = (await Demande(3190401), await Demande(3190409));
        var (editionsAuto, editionsAgent) = (await Editions(3190401), await Editions(3190409));
        var (etatAuto, etatAgent) = (await CommandeEtat(3190401), await CommandeEtat(3190409));
        foreach (var id in new[] { 3190401, 3190409 })
            Exiger(await Valeur($"""
                SELECT COUNT(*) FROM v2.COMMANDE_WEB c
                JOIN v2.DEMANDE_EDITION e ON e.DMNED_ID_DMND=c.CMDWB_ID_DMND
                LEFT JOIN v2.LIGNE_EDITION l ON l.LGEDT_ID_LGEDT=e.DMNED_ID_LGEDT
                LEFT JOIN v2.INFO_DESTINATAIRE i ON i.INFDS_ID_INFDS=l.LGEDT_ID_INFDS
                WHERE c.CMDWB_ID_CMDWB={id}
                  AND e.DMNED_BLOC_ADRESSE_DESTINATAIRE='ETUDE AUTOMATE BANC|12 bis Rue DE LA LIBERTÉ|38000 GRENOBLE'
                  AND (e.DMNED_CODE_MAQUETTE='LOT2_ETAT_END_RSM' OR (e.DMNED_CODE_MAQUETTE='EFORMA1_3_IMP'
                    AND i.INFDS_CODE_POSTAL='38000' AND i.INFDS_LOCALITE_POSTALE='GRENOBLE'
                    AND i.INFDS_BLOC_ADRESSE=e.DMNED_BLOC_ADRESSE_DESTINATAIRE))
                """) == "2", $"{id} : bloc postal corrigé sur la lettre et la pièce en file");
        Exiger(demandeAuto.Length > 0 && demandeAuto == demandeAgent && demandeAuto.StartsWith("CMD_WEB|V|", StringComparison.Ordinal)
               && demandeAuto.Contains("|3190001|2019B19001|", StringComparison.Ordinal),
            $"demande de la validation de l'automate = celle de l'agent (automate « {demandeAuto} », agent « {demandeAgent} »)");
        Exiger(editionsAuto.Count == 2 && editionsAuto.SequenceEqual(editionsAgent)
               && editionsAuto[0].StartsWith("EFORMA1_3_IMP|", StringComparison.Ordinal) && editionsAuto[1].StartsWith("LOT2_ETAT_END_RSM|", StringComparison.Ordinal),
            $"editions de l'automate = celles de l'agent (automate [{string.Join(" ; ", editionsAuto)}], agent [{string.Join(" ; ", editionsAgent)}])");
        Exiger(etatAuto.Length > 0 && etatAuto == etatAgent && etatAuto.StartsWith("N,V|", StringComparison.Ordinal),
            $"commande d'etat d'endettement de l'automate = celle de l'agent (automate « {etatAuto} », agent « {etatAgent} »)");
        Exiger(await Auteur(3190401) == $"{AutomateCommandesWeb.Ecran}|-" && await Auteur(3190409) == $"Agent BANC|{IdV2Agent}",
            $"l'operateur distingue l'automate de l'agent (automate « {await Auteur(3190401)} », agent « {await Auteur(3190409)} »)");

        // C3. Le journal : chaque passage, sa raison mot pour mot ; le Valider de l'automate journalise a son nom, comme celui d'un agent.
        var passages = await Passages();
        string Passage(int id) => passages.FirstOrDefault(p => p.Commande == id) is { } p
            ? $"{(p.Reussi ? "reussi" : "rate")}|{p.CodeFamille}|{p.Famille}|{p.Candidats}|{p.Raison}" : "(aucun)";
        Exiger(passages.Length == 6, $"six passages notes, un par commande A d'origine IG ou SL (lus : {passages.Length})");
        Exiger(Passage(3190401).StartsWith("reussi|2|État d'endettement|1|Commande IG-61203-AUTO1 validée et rattachée au dossier 2019B19001", StringComparison.Ordinal),
            $"3190401 : passage reussi, sa famille, le message de Valider ({Passage(3190401)})");
        Exiger(Passage(3190402) == "rate|2|État d'endettement|0|Retenez le débiteur dans le rapprochement pour rattacher la commande.",
            $"3190402, aucun debiteur : ratee, la marche « Débiteur » ({Passage(3190402)})");
        Exiger(Passage(3190403) == "rate|2|État d'endettement|2|Retenez le débiteur dans le rapprochement pour rattacher la commande.",
            $"3190403, plusieurs debiteurs : ratee, la marche « Débiteur » ({Passage(3190403)})");
        Exiger(Passage(3190404) == "rate|13|Non-opposition|1|Cochez un type de certificat pour lancer le contrôle de délivrance.",
            $"3190404, non-opposition : ratee, la marche « Type de certificat de non-opposition » ({Passage(3190404)})");
        Exiger(Passage(3190407) == "rate|5|Certificat de non-faillite|1|Aucun certificat n'est délivrable : la commande doit être rejetée.",
            $"3190407, certificat de non-faillite bloque (procedure collective) : ratee, la marche « Édition » ({Passage(3190407)})");
        Exiger(Passage(3190408) == $"rate|2|État d'endettement|1|{SessionCommandesWeb.SansTypesRecus}",
            $"3190408, aucun type recu : ratee, la marche « Types d'inscription commandés » ({Passage(3190408)})");
        Exiger(Passage(3190405) == "(aucun)" && Passage(3190406) == "(aucun)" && Passage(3190409) == "(aucun)",
            "MAN (3190405), en attente (3190406) et deja validee (3190409) : aucun passage");
        var lignesAutomate = await Lignes($"""
            SELECT CONCAT(Ecran, '|', Agent, '|', Famille, '|', Verbe, '|', IdObjet) FROM soc.Journal WHERE Id > {journal0} ORDER BY Id
            """);
        Exiger(lignesAutomate.Count == 7
               && lignesAutomate.Count(l => l == $"{EcritureCommandesWeb.Ecran}|{AutomateCommandesWeb.Ecran}|demande|a modifie|3190401") == 1
               && lignesAutomate.Count(l => l.StartsWith($"{AutomateCommandesWeb.Ecran}|{AutomateCommandesWeb.Ecran}|demande|", StringComparison.Ordinal)) == 6,
            $"journal des gestes : le Valider de 3190401 et six passages, au nom de l'automate ([{string.Join(" ; ", lignesAutomate)}])");

        // --- D. SECONDE PASSE : les memes ratees, pour les memes raisons, ne sont pas reecrites ; rien d'autre ne bouge.
        var etats1 = await Etats();
        var ecrit1 = await Ecrit();
        var (s2, r2) = await Lancer();
        Exiger(s2 == HttpStatusCode.OK && r2 is { Fait: true }
               && r2.Message == "Automate des commandes web : 5 commande(s) à traiter examinée(s), 0 validée(s), 5 laissée(s) à traiter "
                                + "(dont 5 pour la même raison qu'au passage précédent)."
               && await Etats() == etats1 && await Ecrit() == ecrit1,
            $"seconde passe : rien de reecrit ({(int)s2} « {r2?.Message} », {await Ecrit()} au lieu de {ecrit1})");

        // --- E. L'ECRAN, sur les memes commandes : la raison qui ferme Valider est celle que l'automate a notee (une seule regle).
        var vue = await EcranCommandesWeb.OuvrirAsync(client, Greffe);
        try
        {
            async Task MemeRaison(int id, string? retenir)
            {
                var ouverte = await EcranCommandesWeb.AgirAsync(client, Greffe, vue.Session, "Choisir", V(id));
                if (retenir is not null) ouverte = await EcranCommandesWeb.AgirAsync(client, Greffe, vue.Session, "Retenir", V(retenir));
                var blocage = ouverte.Panneau?.Pied?.Blocage;
                var raison = passages.First(p => p.Commande == id).Raison;
                Exiger(blocage == raison, $"ecran, {id} : Valider ferme par « {blocage} », la raison de l'automate « {raison} »");
            }
            await MemeRaison(3190402, null);
            await MemeRaison(3190403, null);
            await MemeRaison(3190404, "D3190001");
            await MemeRaison(3190407, "D3190005");
            await MemeRaison(3190408, "D3190001");

            // --- E1. RIEN NE CORRESPOND (demande du 18/12/2026, conv-2765 : « des cases rouges, je sais pas quoi faire ») : 3190402, SIREN
            //     419 999 999 absent du greffe. L'ecran le dit (RienNeCorrespond), le pied dit la SORTIE a la place de la consigne, mais
            //     Valider reste ferme par la regle de l'automate (E, ci-dessus) ; « Rejeter… » s'ouvre avec un motif PROPOSE, que l'agent
            //     confirme lui-meme. LE JUMEAU : 3190403 (deux debiteurs repondent) n'a ni sortie, ni motif propose ; la mise en attente non plus.
            var inconnue = await EcranCommandesWeb.AgirAsync(client, Greffe, vue.Session, "Choisir", V(3190402));
            Exiger(inconnue.Panneau is { Rapprochement.RienNeCorrespond: true, Pied: { Sortie: { } sortie, Blocage: { } regle } }
                   && regle == passages.First(p => p.Commande == 3190402).Raison && sortie != regle
                   && sortie.Contains("RIG V2", StringComparison.Ordinal) && sortie.Contains("rejetez", StringComparison.Ordinal),
                $"rien ne correspond, 3190402 : le pied dit la sortie, Valider garde la regle (sortie « {inconnue.Panneau?.Pied?.Sortie} », "
                + $"regle « {inconnue.Panneau?.Pied?.Blocage} », drapeau {inconnue.Panneau?.Rapprochement?.RienNeCorrespond})");
            // 419 999 999 a une cle de controle fausse (le pourquoi le dit deja : « le SIREN … est faux ») : le motif propose le dit aussi.
            var rejet = await EcranCommandesWeb.AgirAsync(client, Greffe, vue.Session, "OuvrirBande", V("Rejeter"));
            Exiger(rejet.Panneau?.Pied?.Bande is { Rejet: true, ConfirmerRefuse: false,
                                                   MotifSaisi: "Le SIREN 419 999 999 de la commande n'est pas valide (sa clé de contrôle ne correspond pas)." } b
                   && b.MotifSaisi.Length <= b.LongueurMax && rejet.Panneau.Etat?.Libelle != "Rejetée",
                $"rien ne correspond, 3190402 : « Rejeter… » propose le motif, sans rejeter (« {rejet.Panneau?.Pied?.Bande?.MotifSaisi} »)");
            var attente = await EcranCommandesWeb.AgirAsync(client, Greffe, vue.Session, "OuvrirBande", V("MettreEnAttente"));
            Exiger(attente.Panneau?.Pied?.Bande is { Rejet: false, MotifSaisi: "" },
                $"rien ne correspond, 3190402 : la mise en attente s'ouvre sans motif propose (« {attente.Panneau?.Pied?.Bande?.MotifSaisi} »)");
            await EcranCommandesWeb.AgirAsync(client, Greffe, vue.Session, "FermerBande", V(""));
            var deux = await EcranCommandesWeb.AgirAsync(client, Greffe, vue.Session, "Choisir", V(3190403));
            var rejetDeux = await EcranCommandesWeb.AgirAsync(client, Greffe, vue.Session, "OuvrirBande", V("Rejeter"));
            Exiger(deux.Panneau is { Rapprochement.RienNeCorrespond: false, Pied.Sortie: null } && rejetDeux.Panneau?.Pied?.Bande is { Rejet: true, MotifSaisi: "" },
                $"jumeau, 3190403 : deux debiteurs repondent, ni sortie ni motif propose (sortie « {deux.Panneau?.Pied?.Sortie} », "
                + $"motif « {rejetDeux.Panneau?.Pied?.Bande?.MotifSaisi} »)");
            await EcranCommandesWeb.AgirAsync(client, Greffe, vue.Session, "FermerBande", V(""));
            // L'AGENT CHERCHE AUTRE CHOSE que la commande (3190403) et sa recherche ne trouve rien : la commande n'est pas inconnue du greffe
            // pour autant, ses propositions (cherchees pour elle) gardent son dossier probable. Ni encart, ni sortie.
            await EcranCommandesWeb.AgirAsync(client, Greffe, vue.Session, "Texte", V(new { champ = "RechSiren", valeur = "" }));
            await EcranCommandesWeb.AgirAsync(client, Greffe, vue.Session, "Texte", V(new { champ = "RechRaison", valeur = "ZZZ RIEN DE TEL" }));
            var autreRecherche = await EcranCommandesWeb.AgirAsync(client, Greffe, vue.Session, "RelancerRapprochement", V(""));
            Exiger(autreRecherche.Panneau is { Rapprochement: { Entites: [], RienNeCorrespond: false, Propositions: [{ Marque: "Le plus probable" }, ..] }, Pied.Sortie: null },
                $"jumeau, 3190403 : une recherche de l'agent qui ne trouve rien ne rend pas la commande inconnue du greffe "
                + $"(drapeau {autreRecherche.Panneau?.Rapprochement?.RienNeCorrespond}, {autreRecherche.Panneau?.Rapprochement?.Entites.Length} trouve(s), "
                + $"{autreRecherche.Panneau?.Rapprochement?.Propositions.Length} proposition(s), sortie « {autreRecherche.Panneau?.Pied?.Sortie} »)");
        }
        finally { EcranCommandesWeb.Fermer(vue.Session); }

        // --- E2. L'ACCUEIL DE L'ECRAN lit les passages (lot 2 du meme plan, maquette validee le 03/12/2026) : les tuiles choisissent le
        //     tableau, « À traiter » porte la raison de chaque ratee (le dossier : aucun ou plusieurs, par le nombre trouve) et les
        //     statistiques ; « Validée » dit qui a valide (l'automate, ou l'agent de la demande) ; « Lancer l'automate » rejoue une passe.
        //     L'ENTREE QUI LE REND ROUGE : 3190402 et 3190403 ont la MEME raison ; sans les candidats du passage, elles se confondraient.
        //     « Validée » : une commande recue SANS nom (3190401, ni denomination ni flux) montre le dossier que la validation a retenu ; une
        //     commande recue avec un nom (3190409) garde le sien.
        await Sql("UPDATE v2.COMMANDE_WEB SET CMDWB_DENOMINATION = NULL, CMDWB_FLUX = NULL WHERE CMDWB_ID_CMDWB = 3190401");
        await Sql("UPDATE v2.COMMANDE_WEB SET CMDWB_DENOMINATION = 'NOM RECU BANC' WHERE CMDWB_ID_CMDWB = 3190409");
        var accueil = await EcranCommandesWeb.OuvrirAsync(client, Greffe);
        try
        {
            string Ids(VueCommandesWeb v) => string.Join(",", v.Lignes.Select(l => l.Id).Order());
            string Tuiles(VueCommandesWeb v) => string.Join(", ", v.Tuiles.Select(t => $"{t.Etat} {t.Nombre}"));
            Exiger(Tuiles(accueil) == "ATraiter 5, EnAttente 1, Validee 2, Manuelles 1" && Ids(accueil) == "3190402,3190403,3190404,3190407,3190408",
                $"accueil : les tuiles comptent leur tableau, « À traiter » montre les cinq ratees ({Tuiles(accueil)} | {Ids(accueil)})");
            const string debiteur = "Retenez le débiteur dans le rapprochement pour rattacher la commande.";
            string? Raison(int id) => accueil.Lignes.Single(l => l.Id == id) is { SorteRaison: "automate" } l ? l.Raison : null;
            Exiger(Raison(3190402) == "Aucun débiteur trouvé" && Raison(3190403) == "Plusieurs débiteurs possibles"
                   && Raison(3190404) == "Type de non-opposition à choisir" && Raison(3190407) == "Aucun certificat délivrable"
                   && Raison(3190408) == "Aucun type d'inscription reçu",
                $"accueil : chaque ratee porte la CAUSE de l'automate, aucun et plusieurs debiteurs separes ({Raison(3190402)} | {Raison(3190403)} | "
                + $"{Raison(3190404)} | {Raison(3190407)} | {Raison(3190408)})");
            Exiger(accueil.Statistiques is { Reussies: 1, Ratees: 5, Taux: 17, NonPassees: 0 } st && st.Raisons.Length == 5
                   && st.Raisons.All(r => r.Nombre == 1 && r.Part == 100) && st.Raisons.Select(r => r.Texte).SequenceEqual(st.Raisons.Select(r => r.Texte).Order(StringComparer.Ordinal)),
                $"accueil : statistiques de l'automate -- 1 reussie, 5 ratees, 17 %, cinq raisons classees ({accueil.Statistiques?.Reussies}/{accueil.Statistiques?.Ratees}/{accueil.Statistiques?.Taux})");
            var opposition = await EcranCommandesWeb.AgirAsync(client, Greffe, accueil.Session, "ChoisirFamille", V("NonOpposition"));
            Exiger(Ids(opposition) == "3190404" && opposition.Statistiques is { Reussies: 0, Ratees: 1 },
                $"accueil : l'etiquette « Non-opposition » filtre le tableau et les statistiques ({Ids(opposition)})");
            await EcranCommandesWeb.AgirAsync(client, Greffe, accueil.Session, "ChoisirFamille", V(""));
            var ouverte = await EcranCommandesWeb.AgirAsync(client, Greffe, accueil.Session, "Choisir", V(3190403));
            Exiger(ouverte.Panneau is { Raison: "Plusieurs débiteurs possibles", Consigne: debiteur, Pied: not null },
                $"accueil : le detail d'une ratee porte en tete sa cause puis la consigne de l'escalier, avec Valider en pied "
                + $"({ouverte.Panneau?.Raison} — {ouverte.Panneau?.Consigne})");
            // LE FACE-A-FACE et LE CHAMP DU DOSSIER (demande du 17/12/2026, Pont/EcranCommandesWebPropositions.cs), par le pont et le vrai
            // serveur. L'entree qui ferait echouer : une commande sans dossier trouve reste sans rien a comparer, ou un homonyme au SIREN
            // different est annonce « Le plus probable ».
            static string Dites(RapprochementCw? r) => r is null ? "sans rapprochement" : $"« {r.Pourquoi} » face {r.Face?.Dossier.Cle} {r.Face?.LienSiren}/{r.Face?.LienRaison} ["
                + string.Join(" ; ", r.Propositions.Select(p => $"{p.Cle} {p.Ressemblance} {p.Marque} {string.Join(",", p.Indices.Select(i => i.Texte))}")) + $"] {r.Message}";
            var gamma = ouverte.Panneau?.Rapprochement;
            Exiger(gamma is { Face: { LienSiren: "absent", LienRaison: "proche" }, Propositions: [{ Marque: "Le plus probable" }, { Marque: null }] }
                   && gamma.Propositions[0].Cle == gamma.Face.Dossier.Cle && gamma.Pourquoi == "L'automate n'a pas validé : 2 dossiers répondent, un seul est attendu : c'est à vous de choisir.",
                $"propositions : plusieurs dossiers, le plus vraisemblable d'abord et deja face a la commande ({Dites(gamma)})");
            var inconnue = (await EcranCommandesWeb.AgirAsync(client, Greffe, accueil.Session, "Choisir", V(3190402))).Panneau?.Rapprochement;
            Exiger(inconnue is { Face: null, Propositions: [], RechercheOuverte: false } && inconnue.Pourquoi!.StartsWith("L'automate n'a pas validé : le SIREN 419 999 999 ", StringComparison.Ordinal)
                   && inconnue.Pourquoi.EndsWith("et aucun dossier ni non-inscrit ne s'appelle « PERSONNE INCONNUE ».", StringComparison.Ordinal),
                $"propositions : rien ne ressemble, rien n'est propose, et l'ecran dit pourquoi ({Dites(inconnue)})");
            var tapee = (await EcranCommandesWeb.AgirAsync(client, Greffe, accueil.Session, "Proposer", V("delta"))).Panneau?.Rapprochement;
            var parNumero = (await EcranCommandesWeb.AgirAsync(client, Greffe, accueil.Session, "Proposer", V("419 000 005"))).Panneau?.Rapprochement;
            var parVille = (await EcranCommandesWeb.AgirAsync(client, Greffe, accueil.Session, "Proposer", V("gamma parad"))).Panneau?.Rapprochement;
            Exiger(tapee is { TexteDossier: "delta", Face: null, Propositions: [{ Cle: "D3190005", Marque: null, Niveau: "À vérifier" }] }
                   && parNumero?.Propositions is [{ Cle: "D3190005" }] && parVille?.Propositions.Length == 2,
                $"propositions : l'agent tape un nom, un SIREN ou un nom et une ville, tout le greffe repond ({Dites(tapee)} / {Dites(parNumero)} / {Dites(parVille)})");
            // Une ville qui porte le mot tape ne passe pas devant un NOM qui le porte (« fontaine » : 279 dossiers a Fontaine sur la copie de dev).
            await Sql("UPDATE rcs.Adresse SET Localite = 'DELTAVILLE' WHERE Id = 3190801");
            var nomAvantVille = (await EcranCommandesWeb.AgirAsync(client, Greffe, accueil.Session, "Proposer", V("delta"))).Panneau?.Rapprochement;
            await Sql("UPDATE rcs.Adresse SET Localite = 'PARADOU' WHERE Id = 3190801");
            Exiger(nomAvantVille?.Propositions is [{ Cle: "D3190005" }, { Cle: "D3190001" }], $"propositions : le nom passe avant la ville ({Dites(nomAvantVille)})");
            var comparee = (await EcranCommandesWeb.AgirAsync(client, Greffe, accueil.Session, "Comparer", V("D3190005"))).Panneau?.Rapprochement;
            Exiger(comparee is { ARetenue: false, TexteDossier: "", Face: { Dossier.Cle: "D3190005", LienSiren: "different", Conseil: "SIREN différent : sans doute une autre société." } },
                $"propositions : le dossier pris dans le champ passe face a la commande, RIEN n'est retenu ({Dites(comparee)})");
            var prise = (await EcranCommandesWeb.AgirAsync(client, Greffe, accueil.Session, "Retenir", V("D3190005"))).Panneau?.Rapprochement;
            Exiger(prise is { ARetenue: true, Retenue.Code: "2022B19005" }, $"propositions : « Retenir » rattache le dossier propose ({prise?.Retenue?.Code})");
            // Une faute de frappe : deux chiffres du SIREN inverses, le nom mal ecrit. La recherche du rapprochement ne trouve rien.
            await Sql("UPDATE v2.COMMANDE_WEB SET CMDWB_SIREN = '419000010', CMDWB_DENOMINATION = 'ALFA AUTOMAT' WHERE CMDWB_ID_CMDWB = 3190402");
            var fautive = await EcranCommandesWeb.OuvrirAsync(client, Greffe);
            var frappe = (await EcranCommandesWeb.AgirAsync(client, Greffe, fautive.Session, "Choisir", V(3190402))).Panneau?.Rapprochement;
            EcranCommandesWeb.Fermer(fautive.Session);
            await Sql("UPDATE v2.COMMANDE_WEB SET CMDWB_SIREN = '419999999', CMDWB_DENOMINATION = 'PERSONNE INCONNUE' WHERE CMDWB_ID_CMDWB = 3190402");
            Exiger(frappe is { Entites: [], Face: { Dossier.Cle: "D3190001", LienSiren: "proche", LienRaison: "proche" }, Propositions: [{ Marque: "Le plus probable", Cle: "D3190001" } p0, ..] }
                   && p0.Indices[0] is { Texte: "SIREN à deux chiffres inversés", Sorte: "proche" },
                $"propositions : une faute de frappe dans le SIREN et le nom retrouve son dossier, la raison dite ({Dites(frappe)})");
            // Le code produit recu nomme le type de non-opposition (3190404 : la commande de type CNO du jeu).
            await Sql("UPDATE v2.COMMANDE_WEB SET CMDWB_TYPE_PRODUIT = 'CNO-RC' WHERE CMDWB_ID_CMDWB = 3190404");
            var cno = await EcranCommandesWeb.OuvrirAsync(client, Greffe);
            var typeCno = (await EcranCommandesWeb.AgirAsync(client, Greffe, cno.Session, "Choisir", V(3190404))).Panneau;
            EcranCommandesWeb.Fermer(cno.Session);
            await Sql("UPDATE v2.COMMANDE_WEB SET CMDWB_TYPE_PRODUIT = 'CNO-IP' WHERE CMDWB_ID_CMDWB = 3190404");
            var ip = await EcranCommandesWeb.OuvrirAsync(client, Greffe);
            var pourquoiIp = (await EcranCommandesWeb.AgirAsync(client, Greffe, ip.Session, "Choisir", V(3190404))).Panneau?.Rapprochement?.Pourquoi;
            EcranCommandesWeb.Fermer(ip.Session);
            await Sql("UPDATE v2.COMMANDE_WEB SET CMDWB_TYPE_PRODUIT = 'ET-CP' WHERE CMDWB_ID_CMDWB = 3190404");
            Exiger(pourquoiIp?.EndsWith("la commande demande un CNO-IP : ce certificat relève du processus IP suivi, il ne se délivre pas ici.", StringComparison.Ordinal) == true,
                $"propositions : un CNO-IP ne se délivre pas ici, l'ecran le dit au lieu d'envoyer choisir un type (« {pourquoiIp} »)");
            // Deux noms voisins, aucun au SIREN recu (« MIG » sur la copie de dev) : l'ecran ne fait pas choisir entre deux autres societes.
            await Sql("UPDATE v2.COMMANDE_WEB SET CMDWB_SIREN = '387596729' WHERE CMDWB_ID_CMDWB = 3190403");
            var voisins = await EcranCommandesWeb.OuvrirAsync(client, Greffe);
            var pourquoiVoisins = (await EcranCommandesWeb.AgirAsync(client, Greffe, voisins.Session, "Choisir", V(3190403))).Panneau?.Rapprochement?.Pourquoi;
            EcranCommandesWeb.Fermer(voisins.Session);
            await Sql("UPDATE v2.COMMANDE_WEB SET CMDWB_SIREN = NULL WHERE CMDWB_ID_CMDWB = 3190403");
            Exiger(pourquoiVoisins?.Contains("aucun n'a le SIREN 387 596 729", StringComparison.Ordinal) == true,
                $"propositions : des noms voisins sans le bon SIREN ne se choisissent pas (« {pourquoiVoisins} »)");
            Exiger(typeCno is { NonOpposition: { Produit: "CNO-RC", TypeProbable: "ReductionCapital" } n, Rapprochement.Pourquoi: { } manque } && n.SousTypes.All(t => !t.Coche)
                   && manque == "L'automate n'a pas validé : le dossier est trouvé, il manque le type de certificat : voyez l'étape suivante.",
                $"propositions : CNO-RC propose « Réduction de capital » sans le cocher ({typeCno?.NonOpposition?.Produit} {typeCno?.NonOpposition?.TypeProbable} « {typeCno?.Rapprochement?.Pourquoi} »)");
            var validees = await EcranCommandesWeb.AgirAsync(client, Greffe, accueil.Session, "ChoisirOnglet", V("Validee"));
            Exiger(validees.Lignes.SingleOrDefault(l => l.Id == 3190401)?.ValideePar == SessionCommandesWeb.Automate
                   && validees.Lignes.SingleOrDefault(l => l.Id == 3190409)?.ValideePar == "Agent BANC"
                   && validees.Tuiles.Single(t => t.Etat == "Validee").Detail == "dont 1 par l'automate" && validees.Statistiques is null,
                $"accueil : « Validée » dit qui a valide -- l'automate, ou l'agent de la demande ({string.Join(" | ", validees.Lignes.Select(l => $"{l.Id} {l.ValideePar}"))})");
            Exiger(validees.Lignes.SingleOrDefault(l => l.Id == 3190401)?.Nom == "ALPHA AUTOMATE SARL"
                   && validees.Lignes.SingleOrDefault(l => l.Id == 3190409)?.Nom == "NOM RECU BANC",
                $"accueil : « Validée », le debiteur d'une commande recue sans nom est le dossier retenu, une commande nommee garde son nom "
                + $"({string.Join(" | ", validees.Lignes.Select(l => $"{l.Id} {l.Nom}"))})");
            // Le TITRE du detail est le nom de sa ligne (demande du 17/12/2026 : 61001-DXPCE, « MAELE » dans la liste, « — » en titre).
            var sansNom = await EcranCommandesWeb.AgirAsync(client, Greffe, accueil.Session, "Choisir", V(3190401));
            var nommee = await EcranCommandesWeb.AgirAsync(client, Greffe, accueil.Session, "Choisir", V(3190409));
            Exiger(sansNom.Panneau?.Nom == "ALPHA AUTOMATE SARL" && nommee.Panneau?.Nom == "NOM RECU BANC",
                $"accueil : une validee ouverte porte en titre le nom de sa ligne, recue sans nom comprise ({sansNom.Panneau?.Nom} | {nommee.Panneau?.Nom})");
            await EcranCommandesWeb.AgirAsync(client, Greffe, accueil.Session, "FermerPanneau", V(null));
            var manuelles = await EcranCommandesWeb.AgirAsync(client, Greffe, accueil.Session, "ChoisirOnglet", V("Manuelles"));
            Exiger(Ids(manuelles) == "3190405", $"accueil : « Commandes manuelles » montre la saisie au guichet ({Ids(manuelles)})");
            // « Lancer l'automate » : la passe tourne sur le serveur, l'ecran dit « en cours » puis, relue par « SuivreAutomate », son bilan.
            var relancee = await EcranCommandesWeb.AgirAsync(client, Greffe, accueil.Session, "LancerAutomate", V(null));
            Exiger(relancee is { AutomateEnCours: true, Message: { Severite: "info", Texte: SessionCommandesWeb.PasseLancee } },
                $"accueil : « Lancer l'automate » rend la main aussitot, la passe en cours (« {relancee.Message?.Texte} »)");
            var suivie = relancee;
            for (var essai = 0; essai < 600 && suivie.AutomateEnCours; ++essai)
            {
                await Task.Delay(100);
                suivie = await EcranCommandesWeb.AgirAsync(client, Greffe, accueil.Session, "SuivreAutomate", V(null));
            }
            Exiger(suivie is { AutomateEnCours: false, Message: { Severite: "succes" } m, Panneau: null } && m.Texte == r2!.Message
                   && Tuiles(suivie) == Tuiles(accueil),
                $"accueil : a la fin de la passe, l'ecran en dit le bilan et relit les commandes (« {suivie.Message?.Texte} »)");
        }
        finally { EcranCommandesWeb.Fermer(accueil.Session); }

        // --- G. L'HISTORIQUE D'UN GREFFE : 500 commandes deja validees, puis une NOUVELLE commande a traiter (3190410, la plus recente).
        //     La lecture de l'ecran s'arrete aux 500 plus anciennes, tous etats confondus : l'automate lit, lui, toutes les commandes A.
        await Sql("""
            WITH n AS (SELECT TOP (500) ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) AS i FROM sys.all_objects AS a CROSS JOIN sys.all_objects AS b)
            INSERT INTO v2.COMMANDE_WEB (CMDWB_ID_CMDWB, CMDWB_ORIGINE, CMDWB_REFERENCE_COMMANDE, CMDWB_NUMERO_SUIVI, CMDWB_DATE_COMMANDE,
                CMDWB_FAMILLE, CMDWB_TYPE_PRODUIT, CMDWB_ETAT, CMDWB_DATE_MODIFICATION)
            SELECT 3195000 + i, 'IG', CONCAT('IG-HISTO-', i), CONCAT('IG-HISTO-', i), '20261001', 2, 'ET-CP', 'V', '20261001' FROM n;
            """);
        await Sql("""
            INSERT INTO v2.COMMANDE_WEB (CMDWB_ID_CMDWB, CMDWB_ORIGINE, CMDWB_REFERENCE_COMMANDE, CMDWB_NUMERO_SUIVI, CMDWB_DATE_COMMANDE,
                CMDWB_FAMILLE, CMDWB_TYPE_PRODUIT, CMDWB_SIREN, CMDWB_DENOMINATION, CMDWB_FLUX, CMDWB_ETAT, CMDWB_DATE_MODIFICATION)
            VALUES (3190410, 'IG', 'IG-61203-AUTO10', 'IG-61203-AUTO10', '20261101 09:00', 2, 'ET-CP', '419000001', 'ALPHA AUTOMATE SARL',
                    CONVERT(varbinary(max), @flux), 'A', '20261101')
            """, ("@flux", Flux("IG-61203-AUTO10", "419000001")));
        var (s3, r3) = await Lancer();
        Exiger(s3 == HttpStatusCode.OK && r3 is { Fait: true }
               && r3.Message == "Automate des commandes web : 6 commande(s) à traiter examinée(s), 1 validée(s), 5 laissée(s) à traiter "
                                + "(dont 5 pour la même raison qu'au passage précédent)."
               && await Valeur("SELECT CMDWB_ETAT FROM v2.COMMANDE_WEB WHERE CMDWB_ID_CMDWB = 3190410") == "V",
            $"apres 500 commandes en historique, la nouvelle commande a traiter est vue et validee ({(int)s3} « {r3?.Message} »)");

        // --- H. JAMAIS DEUX PASSES A LA FOIS : « Lancer l'automate » pendant une passe n'en lance pas une seconde, il rend celle en cours.
        //     L'ENTREE QUI LE REND ROUGE : sans le verrou du greffe pris AVANT de rendre la main, le second lancement en ferait une autre.
        var automateServeur = app.Services.GetRequiredService<AutomateCommandesWeb>();
        var premiere = automateServeur.Lancer(Greffe);
        var seconde = automateServeur.Lancer(Greffe);
        var finH = await FinDePasse();
        Exiger(premiere is { EnCours: true, Lancee: true } && seconde is { EnCours: true, Lancee: false } && seconde.DebutUtc == premiere.DebutUtc
               && finH is { EnCours: false, Avertissement: false } && finH.FinUtc >= premiere.DebutUtc,
            $"deux lancements pendant une passe : une seule passe ({premiere} | {seconde} | {finH})");

        // --- I. « COMME UN AGENT », L'AUTRE FAMILLE QUE L'AUTOMATE VALIDE : le certificat de non-faillite (lot 3 du plan : sur la copie des
        //     donnees de dev, 16 des 28 commandes validees par l'automate en sont ; le temoin C2 ne couvrait que l'etat d'endettement).
        //     3190412, validee par l'agent a l'ecran (choix par defaut), est la jumelle de 3190411, que la passe valide : meme demande, memes
        //     editions (le certificat et la lettre d'envoi), meme commande d'etat.
        //     L'ENTREE QUI LE REND ROUGE : un automate qui composerait un autre choix de certificats que l'ecran (un certificat de plus, celui
        //     de faillite a la place) editerait autre chose que l'agent.
        // Siège dans le ressort réel de la base (distinct du code de connexion 9319), donc sans réserve.
        await Sql("""
            IF NOT EXISTS (SELECT 1 FROM ref.Greffe WHERE Code = '9311') INSERT INTO ref.Greffe (Code) VALUES ('9311');
            INSERT INTO ref.InformationGreffe (CodeGreffe, CodeGreffePourAdresse) VALUES ('9311', '9311');
            INSERT INTO ref.Commune (CodeInsee, Nom, LocalitePostale, CodePostal, CodeGreffe, EstPerime) VALUES ('13001','PARADOU','PARADOU','13520','9311',0);
            UPDATE rcs.Adresse SET Pays='FRA' WHERE Id=3190801;
            INSERT INTO jeu.Etablissement (Id, IdDossier, TypeAdresse, IdAdresse) VALUES (10, 3190001, 'SPM', 3190801);
            INSERT INTO v2.CODE_MODELE_DOC VALUES ('ACNF_1_IMP', 'Certificat de non faillite');
            INSERT INTO soc.Reglage (Code, Libelle, Valeur) VALUES ('NOM_FICHIER_SCEAU_ET_SIGNATURE', 'Sceau et signature', 'SceauSignature');
            """);
        await Commande(3190411, "IG", "IG-61203-AUTO11", 5, "A", "419000001", "ALPHA AUTOMATE SARL", avecFlux: true);
        await Commande(3190412, "IG", "IG-61203-AUTO12", 5, "A", "419000001", "ALPHA AUTOMATE SARL", avecFlux: true);
        var vueFaillite = await EcranCommandesWeb.OuvrirAsync(client, Greffe);
        try
        {
            await EcranCommandesWeb.AgirAsync(client, Greffe, vueFaillite.Session, "Choisir", V(3190412));
            await EcranCommandesWeb.AgirAsync(client, Greffe, vueFaillite.Session, "Retenir", V("D3190001"));
            var parAgent = await EcranCommandesWeb.AgirAsync(client, Greffe, vueFaillite.Session, "Decider", V("Valider"));
            Exiger(parAgent.Message is { Severite: "succes" } && await Valeur("SELECT CMDWB_ETAT FROM v2.COMMANDE_WEB WHERE CMDWB_ID_CMDWB = 3190412") == "V",
                $"temoin non-faillite : l'agent valide 3190412 a l'ecran, choix par defaut (« {parAgent.Message?.Texte} »)");
        }
        finally { EcranCommandesWeb.Fermer(vueFaillite.Session); }
        var (sI, rI) = await Lancer();
        Exiger(sI == HttpStatusCode.OK && rI is { Fait: true, Avertissement: false }
               && await Valeur("SELECT CMDWB_ETAT FROM v2.COMMANDE_WEB WHERE CMDWB_ID_CMDWB = 3190411") == "V",
            $"non-faillite : la passe valide 3190411 ({(int)sI} « {rI?.Message} »)");
        var (editionsFailliteAuto, editionsFailliteAgent) = (await Editions(3190411), await Editions(3190412));
        var (demandeFailliteAuto, demandeFailliteAgent) = (await Demande(3190411), await Demande(3190412));
        var (etatFailliteAuto, etatFailliteAgent) = (await CommandeEtat(3190411), await CommandeEtat(3190412));
        Exiger(editionsFailliteAuto.Count == 2 && editionsFailliteAuto.SequenceEqual(editionsFailliteAgent)
               && editionsFailliteAuto.Any(e => e.StartsWith("ACNF_1_IMP|", StringComparison.Ordinal))
               && editionsFailliteAuto.Any(e => e.StartsWith("EFORMA1_3_IMP|", StringComparison.Ordinal))
               && demandeFailliteAuto.Length > 0 && demandeFailliteAuto == demandeFailliteAgent && etatFailliteAuto == etatFailliteAgent,
            $"non-faillite : demande, editions et commande d'etat de l'automate = celles de l'agent (automate « {demandeFailliteAuto} » "
            + $"[{string.Join(" ; ", editionsFailliteAuto)}] « {etatFailliteAuto} », agent « {demandeFailliteAgent} » "
            + $"[{string.Join(" ; ", editionsFailliteAgent)}] « {etatFailliteAgent} »)");

        // Une pièce obligatoire manque : l'automate doit laisser la commande à traiter sans aucune écriture de validation.
        await Commande(3190414, "IG", "IG-61203-AUTO14", 5, "A", "419000001", "ALPHA AUTOMATE SARL", avecFlux: false);
        var (sI2, rI2) = await Lancer();
        var passageI2 = (await Passages()).FirstOrDefault(p => p.Commande == 3190414);
        Exiger(sI2 == HttpStatusCode.OK && rI2 is { Fait: true, Avertissement: false }
               && rI2.Message == "Automate des commandes web : 6 commande(s) à traiter examinée(s), 0 validée(s), 6 laissée(s) à traiter (dont 5 pour la même raison qu'au passage précédent)."
               && await Valeur("SELECT CMDWB_ETAT FROM v2.COMMANDE_WEB WHERE CMDWB_ID_CMDWB = 3190414 AND CMDWB_ID_DMND IS NULL") == "A"
               && (await Editions(3190414)).Count == 0 && passageI2 is { Reussi: false }
               && passageI2.Raison.Contains("Livraison absente", StringComparison.Ordinal),
            $"sans flux, 3190414 : aucune validation, aucune édition ({rI2?.Message}, {passageI2?.Raison})");

        // --- J. UNE RATEE TRAITEE A LA MAIN depuis son detail (point c du parcours) : 3190403, ratee par l'automate (« Plusieurs débiteurs
        //     possibles »). L'agent l'ouvre -- la cause en tete, Valider ferme par la marche « Débiteur » --, retient GAMMA SARL et valide :
        //     elle quitte « À traiter » pour « Validée », a son nom.
        //     L'ENTREE QUI LE REND ROUGE : un ecran qui ne relirait pas les commandes apres Valider, ou qui rangerait une commande par le
        //     dernier passage de l'automate au lieu de son etat, la garderait dans « À traiter ».
        var aLaMain = await EcranCommandesWeb.OuvrirAsync(client, Greffe);
        try
        {
            static int Tuile(VueCommandesWeb v, string etat) => v.Tuiles.Single(t => t.Etat == etat).Nombre;
            var (aTraiterAvant, valideesAvant) = (Tuile(aLaMain, "ATraiter"), Tuile(aLaMain, "Validee"));
            var detail = await EcranCommandesWeb.AgirAsync(client, Greffe, aLaMain.Session, "Choisir", V(3190403));
            Exiger(aLaMain.Lignes.Any(l => l.Id == 3190403) && detail.Panneau is { Raison: "Plusieurs débiteurs possibles" }
                   && detail.Panneau.Pied?.Blocage == passages.First(p => p.Commande == 3190403).Raison,
                $"a la main, 3190403 : dans « À traiter », son detail porte la cause de l'automate et Valider est ferme "
                + $"({detail.Panneau?.Raison} — {detail.Panneau?.Pied?.Blocage})");
            var retenue = await EcranCommandesWeb.AgirAsync(client, Greffe, aLaMain.Session, "Retenir", V("D3190003"));
            Exiger(retenue.Panneau?.Pied is { Blocage: null }, $"a la main, 3190403 : le debiteur retenu ouvre Valider ({retenue.Panneau?.Pied?.Blocage})");
            var faite = await EcranCommandesWeb.AgirAsync(client, Greffe, aLaMain.Session, "Decider", V("Valider"));
            var etatsJ = await Etats();
            Exiger(faite.Message is { Severite: "succes" } && etatsJ.Contains($"3190403=V/{IdV2Agent}", StringComparison.Ordinal),
                $"a la main, 3190403 : Valider l'ecrit en base au nom de l'agent (« {faite.Message?.Texte} »)");
            Exiger(Tuile(faite, "ATraiter") == aTraiterAvant - 1 && Tuile(faite, "Validee") == valideesAvant + 1 && faite.Lignes.All(l => l.Id != 3190403),
                $"a la main, 3190403 quitte « À traiter » pour « Validée » (À traiter {aTraiterAvant} -> {Tuile(faite, "ATraiter")}, "
                + $"Validée {valideesAvant} -> {Tuile(faite, "Validee")})");
            var valideesJ = await EcranCommandesWeb.AgirAsync(client, Greffe, aLaMain.Session, "ChoisirOnglet", V("Validee"));
            var parQui = valideesJ.Lignes.SingleOrDefault(l => l.Id == 3190403)?.ValideePar;
            Exiger(parQui == "Agent BANC", $"a la main, « Validée » montre 3190403 validee par l'agent ({parQui ?? "absente"})");
        }
        finally { EcranCommandesWeb.Fermer(aLaMain.Session); }

        // --- K. ETEINT APRES AVOIR ETE ALLUME (point d du parcours) : le reglage repasse a « 0 » ; « Lancer l'automate » (la route, puis
        //     l'ecran) et la passe reguliere (AutomateCommandesWeb.PasserAsync, ce que ExecuteAsync joue pour chaque greffe) n'ecrivent
        //     plus rien, alors qu'une commande neuve, 3190413, attend ; rallume, la meme passe la valide (le jumeau accepte).
        //     L'ENTREE QUI LE REND ROUGE : un automate qui garderait en memoire qu'il a ete allume validerait 3190413 apres l'extinction
        //     (la partie A ne le voit pas : elle eteint avant toute passe allumee).
        await Commande(3190413, "IG", "IG-61203-AUTO13", 2, "A", "419000001", "ALPHA AUTOMATE SARL", avecFlux: true);
        await Reglage("0");
        var (etatsK, ecritK) = (await Etats(), await Ecrit());
        var (sK, rK) = await Lancer();
        Exiger(sK == HttpStatusCode.UnprocessableEntity && rK is { Fait: false } && rK.Message == AutomateCommandesWeb.Eteint
               && await Etats() == etatsK && await Ecrit() == ecritK,
            $"eteint apres une passe : « Lancer l'automate » refuse, rien d'ecrit ({(int)sK} « {rK?.Message} », {await Ecrit()} au lieu de {ecritK})");
        await using (var cnK = new SqlConnection(greffe.Connexion))
        {
            await cnK.OpenAsync();
            var reguliere = await automateServeur.PasserAsync(Greffe, cnK, CancellationToken.None);
            Exiger(reguliere is { Allume: false, Erreurs: 0 } && reguliere.Passages.Length == 0 && reguliere.Message == AutomateCommandesWeb.Eteint
                   && await Etats() == etatsK && await Ecrit() == ecritK,
                $"eteint apres une passe : la passe reguliere n'ecrit rien (« {reguliere.Message} », {await Ecrit()} au lieu de {ecritK})");
        }
        var vueEteinte = await EcranCommandesWeb.OuvrirAsync(client, Greffe);
        try
        {
            var refusEcran = await EcranCommandesWeb.AgirAsync(client, Greffe, vueEteinte.Session, "LancerAutomate", V(null));
            Exiger(refusEcran is { AutomateEnCours: false, AutomateAllume: false }
                   && refusEcran.Message is { Texte: SessionCommandesWeb.AutomateEteint, Severite: "avertissement" }
                   && await Etats() == etatsK && await Ecrit() == ecritK,
                $"eteint apres une passe : l'ecran dit l'automate eteint et ou l'allumer, rien d'ecrit (« {refusEcran.Message?.Texte} »)");
        }
        finally { EcranCommandesWeb.Fermer(vueEteinte.Session); }
        await Reglage("1");
        var (sK2, rK2) = await Lancer();
        Exiger(sK2 == HttpStatusCode.OK && rK2 is { Fait: true } && await Valeur("SELECT CMDWB_ETAT FROM v2.COMMANDE_WEB WHERE CMDWB_ID_CMDWB = 3190413") == "V",
            $"rallume : la passe valide 3190413, que l'automate eteint avait laissee ({(int)sK2} « {rK2?.Message} »)");

        // --- L. L'INTERRUPTEUR DE L'ECRAN (ordre du chef du plan-e1519f1d : « Réglages du greffe » est retire, l'automate s'allume a cote
        //     de « Lancer l'automate ») : il LIT le reglage par la route GET des reglages du greffe et l'ECRIT par leur route PUT, au nom de
        //     l'administrateur qui a le droit de modifier le greffe. Eteint, l'ecran le montre eteint et « Lancer l'automate » le dit ;
        //     allume par l'interrupteur, une passe lancee de l'ecran valide la commande neuve 3190416 ; reeteint, « Lancer l'automate »
        //     refuse et rien n'est ecrit ; rouvert, l'ecran relit l'etat de la base. L'ENTREE QUI LE REND ROUGE : un interrupteur qui ne
        //     ferait que changer l'ecran (sans PUT) laisserait l'automate eteint, 3190416 a traiter ; un PUT d'une autre valeur que « 1 »
        //     ne l'allumerait pas.
        await Commande(3190416, "IG", "IG-61203-AUTO16", 2, "A", "419000001", "ALPHA AUTOMATE SARL", avecFlux: true);
        await Reglage("0");
        Environment.SetEnvironmentVariable(ClientServeur.VariableCompte, Administrateur);
        ClientServeur clientAdmin;
        try { clientAdmin = new ClientServeur(new Uri("http://localhost/"), app.GetTestServer().CreateHandler()); }
        finally { Environment.SetEnvironmentVariable(ClientServeur.VariableCompte, null); }
        Task<string> ValeurReglage() => Valeur($"SELECT ISNULL(Valeur, '<null>') FROM soc.Reglage WHERE Code = '{RoutesTraitementCommandesWeb.ReglageAutomate}'");
        var vueL = await EcranCommandesWeb.OuvrirAsync(clientAdmin, Greffe);
        try
        {
            Exiger(vueL.AutomateAllume == false, $"interrupteur : a l'ouverture, l'ecran lit le reglage « 0 » par la route : eteint ({vueL.AutomateAllume})");
            var (etatsL, ecritL) = (await Etats(), await Ecrit());
            var refusL = await EcranCommandesWeb.AgirAsync(clientAdmin, Greffe, vueL.Session, "LancerAutomate", V(null));
            Exiger(refusL is { AutomateEnCours: false, AutomateAllume: false }
                   && refusL.Message is { Texte: SessionCommandesWeb.AutomateEteint, Severite: "avertissement" }
                   && await Etats() == etatsL && await Ecrit() == ecritL,
                $"interrupteur eteint : « Lancer l'automate » dit qu'il est eteint et ou l'allumer, rien d'ecrit (« {refusL.Message?.Texte} »)");

            var journalReglage0 = await Valeur("SELECT COUNT(*) FROM soc.Journal WHERE Famille = 'reglage'");
            var allumee = await EcranCommandesWeb.AgirAsync(clientAdmin, Greffe, vueL.Session, "BasculerAutomate", V(true));
            Exiger(allumee is { AutomateAllume: true, Message: { Texte: SessionCommandesWeb.AutomateAllumeMessage, Severite: "succes" } }
                   && await ValeurReglage() == RoutesTraitementCommandesWeb.AutomateAllume
                   && int.Parse(await Valeur("SELECT COUNT(*) FROM soc.Journal WHERE Famille = 'reglage'"), System.Globalization.CultureInfo.InvariantCulture)
                      == int.Parse(journalReglage0, System.Globalization.CultureInfo.InvariantCulture) + 1,
                $"interrupteur : « allumé » ecrit « 1 » par la route PUT des reglages, geste au journal (« {allumee.Message?.Texte} », base « {await ValeurReglage()} »)");

            var lancee = await EcranCommandesWeb.AgirAsync(clientAdmin, Greffe, vueL.Session, "LancerAutomate", V(null));
            var suivieL = lancee;
            for (var essai = 0; essai < 600 && suivieL.AutomateEnCours; ++essai)
            {
                await Task.Delay(100);
                suivieL = await EcranCommandesWeb.AgirAsync(clientAdmin, Greffe, vueL.Session, "SuivreAutomate", V(null));
            }
            Exiger(lancee is { AutomateEnCours: true, Message.Texte: SessionCommandesWeb.PasseLancee }
                   && suivieL is { AutomateEnCours: false, AutomateAllume: true, Message.Severite: "succes" }
                   && await Valeur("SELECT CMDWB_ETAT FROM v2.COMMANDE_WEB WHERE CMDWB_ID_CMDWB = 3190416") == "V",
                $"interrupteur allume : la passe lancee de l'ecran valide 3190416 (« {suivieL.Message?.Texte} »)");

            var eteinte = await EcranCommandesWeb.AgirAsync(clientAdmin, Greffe, vueL.Session, "BasculerAutomate", V(false));
            Exiger(eteinte is { AutomateAllume: false, Message.Texte: SessionCommandesWeb.AutomateEteintMessage }
                   && await ValeurReglage() == RoutesTraitementCommandesWeb.AutomateEteint,
                $"interrupteur : « éteint » ecrit « 0 » par la route PUT (« {eteinte.Message?.Texte} », base « {await ValeurReglage()} »)");
            // Une commande neuve que l'automate allume validerait : eteint, elle reste a traiter.
            await Commande(3190417, "IG", "IG-61203-AUTO17", 2, "A", "419000001", "ALPHA AUTOMATE SARL", avecFlux: true);
            var (etatsL2, ecritL2) = (await Etats(), await Ecrit());
            var refusL2 = await EcranCommandesWeb.AgirAsync(clientAdmin, Greffe, vueL.Session, "LancerAutomate", V(null));
            Exiger(refusL2 is { AutomateEnCours: false, AutomateAllume: false, Message.Texte: SessionCommandesWeb.AutomateEteint }
                   && await Etats() == etatsL2 && await Ecrit() == ecritL2
                   && await Valeur("SELECT CMDWB_ETAT FROM v2.COMMANDE_WEB WHERE CMDWB_ID_CMDWB = 3190417") == "A",
                $"interrupteur reeteint : « Lancer l'automate » refuse (422), 3190417 reste a traiter, rien d'ecrit ({await Ecrit()} au lieu de {ecritL2})");
        }
        finally { EcranCommandesWeb.Fermer(vueL.Session); }
        var rouverte = await EcranCommandesWeb.OuvrirAsync(clientAdmin, Greffe);
        try { Exiger(rouverte.AutomateAllume == false, $"interrupteur : l'ecran rouvert relit l'etat de la base, eteint ({rouverte.AutomateAllume})"); }
        finally { EcranCommandesWeb.Fermer(rouverte.Session); }
        // L'agent sans le droit de modifier le greffe : l'interrupteur refuse avec le motif du serveur (403), le reglage ne bouge pas.
        var vueAgentL = await EcranCommandesWeb.OuvrirAsync(client, Greffe);
        try
        {
            var refuse = await EcranCommandesWeb.AgirAsync(client, Greffe, vueAgentL.Session, "BasculerAutomate", V(true));
            Exiger(refuse is { AutomateAllume: false, Message: { Severite: "avertissement" } m403 }
                   && m403.Texte.StartsWith("L'automate n'a pas été allumé : Modification refusee", StringComparison.Ordinal)
                   && await ValeurReglage() == RoutesTraitementCommandesWeb.AutomateEteint,
                $"interrupteur : un agent sans le droit de modifier le greffe est refuse, le reglage reste « 0 » (« {refuse.Message?.Texte} »)");
        }
        finally { EcranCommandesWeb.Fermer(vueAgentL.Session); }

        await Reglage("1");
        // Deux validations par l'automate. La première commande porte la correction déjà saisie.
        await Groupe(3190621, "IG-PLI-AUTO");
        await Sql("""
            UPDATE v2.COMMANDE_WEB SET CMDWB_ID_ADRBS_CORRIGEE=(
                SELECT CMDWB_ID_ADRBS_CORRIGEE FROM v2.COMMANDE_WEB WHERE CMDWB_ID_CMDWB=3190409)
            WHERE CMDWB_ID_CMDWB=3190621;
            """);
        var passePli = await Lancer();
        Exiger(passePli.Statut == HttpStatusCode.OK && await Valeur("""
            SELECT COUNT(*) FROM v2.COMMANDE_WEB c JOIN v2.DEMANDE d ON d.DMND_ID_DMND=c.CMDWB_ID_DMND
            JOIN v2.DEMANDE_EDITION lettre ON lettre.DMNED_ID_DMND=d.DMND_ID_DMND_MERE
            JOIN v2.DEMANDE_EDITION piece ON piece.DMNED_ID_DMND=d.DMND_ID_DMND
            WHERE c.CMDWB_ID_CMDWB IN (3190621,3190622) AND c.CMDWB_ETAT='V'
              AND lettre.DMNED_BLOC_ADRESSE_DESTINATAIRE='ETUDE AUTOMATE BANC|12 bis Rue DE LA LIBERTÉ|38000 GRENOBLE'
              AND piece.DMNED_BLOC_ADRESSE_DESTINATAIRE=CASE WHEN c.CMDWB_ID_CMDWB=3190621 THEN lettre.DMNED_BLOC_ADRESSE_DESTINATAIRE
                  ELSE 'ETUDE AUTOMATE BANC|60 AV DE LA VALLEE|13520 PARADOU' END
            """) == "2", $"automate : pli groupé, lettre et adresses effectives des deux pièces ({passePli.R?.Message})");

        await DecisionsAsync(greffe.Connexion, http, client, Sql, Valeur, Lancer, Exiger);

        // Même validation que l'écran, cette fois avec deux commandes du même pli.
        await Reglage("0");
        async Task Groupe(int id, string reference)
        {
            await Commande(id, "IG", reference, 2, "A", "419000001", "ALPHA AUTOMATE SARL", true);
            await Commande(id + 1, "IG", reference, 2, "A", "419000001", "ALPHA AUTOMATE SARL", true);
            await Sql("UPDATE v2.COMMANDE_WEB SET CMDWB_NUMERO_SUIVI=CONCAT(@r,'-',CMDWB_ID_CMDWB) WHERE CMDWB_REFERENCE_COMMANDE=@r", ("@r", reference));
        }
        await Groupe(3190601, "IG-PLI-ESSAI");
        var groupe = await EcranCommandesWeb.OuvrirAsync(client, Greffe);
        try
        {
            Task<VueCommandesWeb> GestePli(string nom, object? valeur = null)
                => EcranCommandesWeb.AgirAsync(client, Greffe, groupe.Session, nom, V(valeur));
            async Task<VueCommandesWeb> ValiderPli(int id)
            {
                await GestePli("Choisir", id);
                await GestePli("Retenir", "D3190001");
                return await GestePli("Decider", "Valider");
            }
            await GestePli("Choisir", 3190601);
            await GestePli("OuvrirCoordonnees");
            await GestePli("Adresse", new { id = 3190601, revision = 1, cle = "Voie", valeur = "99 RUE DU TEST" });
            await GestePli("EnregistrerAdresse", new { id = 3190601 });
            var correction = await GestePli("OuvrirCoordonnees");
            await GestePli("RevenirAdresseRecue", new { id = 3190601 });
            var retour = await GestePli("OuvrirCoordonnees");
            Exiger(correction.Coordonnees?.Lignes.Contains("99 RUE DU TEST") == true
                && retour.Coordonnees is { AdresseCorrigee:false } origine && origine.Lignes.Contains("60 AV DE LA VALLEE"),
                "retour à l'adresse reçue par le dialogue");
            await GestePli("FermerCoordonnees");
            var premier = await ValiderPli(3190601);
            var ouverte = await GestePli("Choisir", 3190602);
            Exiger(ouverte.Panneau?.Enveloppe is { EnvoiEnAttente:true } && (await Editions(3190601)).Count == 0,
                $"validation groupée différée sans édition prématurée ({premier.Message?.Texte}, {ouverte.Panneau?.Enveloppe?.Etat})");
            await GestePli("Choisir", 3190601);
            var lecture = await GestePli("OuvrirCoordonnees");
            var refus = await GestePli("EnregistrerAdresse", new { id = 3190601 });
            Exiger(lecture.Coordonnees?.LectureSeule == true && refus.Message?.Severite == "avertissement"
                && await Valeur("SELECT COUNT(*) FROM v2.COMMANDE_WEB WHERE CMDWB_ID_CMDWB=3190601 AND CMDWB_ID_ADRBS_CORRIGEE IS NULL") == "1",
                "commande traitée en lecture seule, écriture forcée refusée");
            await GestePli("FermerCoordonnees");
            await GestePli("Choisir", 3190602);
            var envoi = await GestePli("EnvoyerSansAttendre", new { id = 3190602 });
            var bis = await GestePli("EnvoyerSansAttendre", new { id = 3190602 });
            Exiger(envoi.Message?.Texte.Contains("mise en file pour 1") == true && bis.Message?.Severite == "avertissement"
                && envoi.Panneau?.Enveloppe is { EnvoiEnAttente:false }
                && await Valeur("""
                    SELECT COUNT(*) FROM v2.COMMANDE_WEB c JOIN v2.DEMANDE d ON d.DMND_ID_DMND=c.CMDWB_ID_DMND
                    JOIN v2.DEMANDE_EDITION e ON e.DMNED_ID_DMND IN (d.DMND_ID_DMND,d.DMND_ID_DMND_MERE)
                    LEFT JOIN v2.LIGNE_EDITION l ON l.LGEDT_ID_LGEDT=e.DMNED_ID_LGEDT
                    LEFT JOIN v2.INFO_DESTINATAIRE i ON i.INFDS_ID_INFDS=l.LGEDT_ID_INFDS
                    WHERE c.CMDWB_ID_CMDWB=3190601 AND e.DMNED_BLOC_ADRESSE_DESTINATAIRE='ETUDE AUTOMATE BANC|60 AV DE LA VALLEE|13520 PARADOU'
                      AND ((e.DMNED_ID_DMND=d.DMND_ID_DMND AND e.DMNED_CODE_MAQUETTE='LOT2_ETAT_END_RSM')
                        OR (e.DMNED_ID_DMND=d.DMND_ID_DMND_MERE AND e.DMNED_CODE_MAQUETTE='EFORMA1_3_IMP'
                            AND i.INFDS_BLOC_ADRESSE=e.DMNED_BLOC_ADRESSE_DESTINATAIRE))
                    """) == "2", $"deux demandes, un seul pli à l'adresse rétablie ({envoi.Message?.Texte})");
            var fin = await ValiderPli(3190602);
            Exiger(fin.Message?.Texte.Contains("mise en file pour 1") == true && (await Editions(3190602)).Count == 1
                && (await Editions(3190601)).Count == 1, $"dernière décision, seule la nouvelle commande part en file ({fin.Message?.Texte})");

            // Facultatif : laisser la vraie fenêtre jouer sur un autre pli du banc, jamais sur une base partagée.
            if (Environment.GetEnvironmentVariable("RIGV3_CAPTURE_COMMANDES") is { Length: > 0 } dossier)
            {
                await Sql(BancDocuments.SchemaPiece, ("@html", Encoding.UTF8.GetBytes(BancDocuments.ModeleBanc)));
                await Sql("IF NOT EXISTS (SELECT 1 FROM ref.Greffe WHERE Code=@g) INSERT INTO ref.Greffe (Code) VALUES (@g); UPDATE ref.InformationGreffe SET CodeGreffe=@g", ("@g", Greffe));
                await Groupe(3190611, "IG-PLI-CAPTURE");
                await GestePli("Relire");
                await ValiderPli(3190611);
                var fichier = Path.Combine(dossier, "donnees.json");
                await File.WriteAllTextAsync(fichier, JsonSerializer.Serialize(new
                {
                    serveur = serveurBancs.DataSource, copie = greffe.Nom, baseV3 = greffe.Nom, commune = commune.Nom,
                    greffe = Greffe, nomGreffe = "Banc", compte = Administrateur, nomAgent = "Banc",
                    source = "CommandesWebCheck", prepareesLe = DateTime.Now
                }));
                while (File.Exists(Path.Combine(dossier, "pause"))) await Task.Delay(500);
            }
        }
        finally { EcranCommandesWeb.Fermer(groupe.Session); }

        // --- F. UNE SEULE SOURCE : la regle n'est plus recopiee dans le pont, l'automate l'appelle.
        var pont = File.ReadAllText(Path.Combine(racine, "Pont", "EcranCommandesWeb.cs"));
        var automate = File.ReadAllText(Path.Combine(racine, "Serveur", "Socle", "EcransMain", "AutomateCommandesWeb.cs"));
        string[] manques = ["Retenez le débiteur dans le rapprochement", "Sélectionnez le dossier concerné pour rattacher",
                            "Aucun certificat n'est délivrable", "Cochez au moins un type d'inscription", "la quantité est à zéro"];
        Exiger(manques.All(m => !pont.Contains(m, StringComparison.Ordinal) && !automate.Contains(m, StringComparison.Ordinal))
               && pont.Contains("EscalierCommande.Marches(", StringComparison.Ordinal) && automate.Contains("EscalierCommande.Manque(", StringComparison.Ordinal)
               && File.ReadAllText(Path.Combine(racine, "Serveur", "RigV3.Serveur.csproj")).Contains("../Metier/EscalierCommande.cs", StringComparison.Ordinal),
            "une seule source : les manques vivent dans Metier/EscalierCommande.cs, lie au serveur, appele par le pont et l'automate");
    }
}
