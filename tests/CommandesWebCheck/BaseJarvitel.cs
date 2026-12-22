using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;
using RigV3.Base;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;
using RigV3.Contrats.Socle;
using RigV3.Serveur;
using RigV3.Serveur.Socle.Comptes;
using RigV3.Serveur.Socle.EcransMain;
using RigV3.Serveur.Socle.Greffes;
using RigV3Desktop.Pont;

// ============================================================ 12. LES OUTILS DES COMMANDES WEB DE JARVITEL EN BASE (lot 2 du plan « Jarvitel
// agit dans RIG », plan-a1f4ec4b, 18/12/2026). Sur des bases JETABLES et le vrai serveur en memoire, le VRAI coeur des mains de Jarvitel
// (Pont/PorteJarvitel.cs, chaque appel tel que le serveur le remet : plan-9741df71, lot 4) execute les outils de l'APPLICATION (Pont/OutilsJarvitelCommandesWeb.cs),
// l'agent ouvert comme dans l'application (SessionAgent.PreparerAsync) :
//   - « commandes-web-du-jour » compte le stock a traiter, celles du jour et les plus anciennes, et les autres tuiles ;
//   - « commandes-web-examiner » rend les propositions d'une commande ambigue et ce qui ferme Valider, mot pour mot ;
//   - « commandes-web-traiter » prepare comme l'automate (2 « je valide », 1 « à voir » avec sa raison) ; REFUSE par l'agent, rien n'est
//     ecrit (ni commande, ni demande, ni edition, ni journal) ; CONFIRME, les 2 sont validees AU NOM DE L'AGENT (son nom en demande, son
//     identifiant RIG v2 sur la commande, le journal a son nom), l'ambigue reste a traiter, et rien n'est ecrit au nom de l'automate
//     (eteint : son reglage est absent) ;
//   - un RATTACHEMENT CHOISI (decision du chef, 18/12) valide une commande sans debiteur sur le dossier que l'agent a choisi ;
//   - « commandes-web-mettre-en-attente » et « commandes-web-rejeter » jouent les gestes de l'ecran ; un rejet sans motif est refuse, rien
//     n'est ecrit. Leur preparation joue le geste en « Vérifier » sur le serveur (lot 8) : une commande traitee entre-temps sur un AUTRE
//     POSTE (AutrePoste, juste avant le geste) passe les controles locaux, le serveur seul la refuse, et aucune carte n'est montree.
// Les cas de l'automate restent ceux de BaseAutomate.cs (section 8), joues dans le meme banc apres l'extraction de sa preparation.
//   - TRACE (lot 7, 19/12/2026) : chaque appel a la porte dit son fil (celui de l'echange, comme rig.mjs) ; chaque ligne du journal
//     des gestes ecrite par la porte porte l'agent ET ce fil, lue « Agent BANC (par Jarvitel) » ; le MEME Valider fait a la main (le client
//     du pont, sans porte) n'a aucune mention, ni avec un en-tete illisible ; chaque ecriture confirmee se relit dans la conversation du fil
//     (Pont/HistoriqueJarvitel.cs, dans un dossier de reglages du banc), un refus n'y entre pas.
// L'ENTREE QUI REND CHAQUE PARTIE ROUGE : une preparation d'attente ou de rejet sans le geste « Vérifier » montrerait la carte d'une
// commande deja traitee ailleurs (sans « Verifier = true », elle ecrirait des la preparation) ;
// une preparation qui retiendrait le premier des deux GAMMA validerait 3195403 ; un Executer appele
// sans le Confirmer ecrirait au refus ; une validation au nom de l'automate porterait « Automate des commandes web » en demande ; un
// Executer joue hors de ClientServeur.AuNomDeJarvitel laisserait la colonne Jarvitel vide.
// Il faut le SQL Server de developpement : « docker compose up -d ». Identifiants des jeux : 3 195 000 et plus.
internal static class BancJarvitel
{
    private const string Greffe = "9325", Agent = "banc.jarvitel";
    /// <summary>Le fil Autowin de l'echange que le banc joue (celui que rig.mjs lit dans AUTOWIN_CONVERSATION_ID).</summary>
    private const string Fil = "conv-3195";
    private const int IdV2Agent = 3195901;
    private const string Courriel = "requerant@exemple.fr";
    private const string Debiteur = "Retenez le débiteur dans le rapprochement pour rattacher la commande.";

    /// <summary>Le flux XML d'un etat d'endettement (celui de BaseAutomate.cs) : livraison, types commandes N et V.</summary>
    private static byte[] Flux(string reference, string siren)
        => Encoding.UTF8.GetBytes($"""
            <?xml version="1.0" encoding="utf-8"?>
            <documentParIdentifiantCommande>
              <identifiantCommande><referenceCommande>{reference}</referenceCommande><dateHeureCommande>2026-09-30T08:34:26</dateHeureCommande></identifiantCommande>
              <referenceClient>1007121</referenceClient>
              <coordonneesLivraison>
                <adresseLigne1>ETUDE JARVITEL BANC</adresseLigne1><adresseLigne3>60 AV DE LA VALLEE</adresseLigne3>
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
        void Exiger(bool ok, string quoi) => exiger(ok, "Jarvitel en base : " + quoi);

        await using var commune = await BaseJetable.CreerAsync("CwJarvCommune");
        await using var greffe = await BaseJetable.CreerAsync("CwJarvGreffe");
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
        Task Sql(string sql, params (string Nom, object? Valeur)[] p) => Executer(greffe.Connexion, sql, p);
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

        // L'agent (IdV2 = l'operateur de RIG v2), le greffe au catalogue. Le reglage de l'automate est ABSENT : eteint.
        await Sql("""
            INSERT INTO soc.Service (CodeGreffe, Abrege, Nom) VALUES (@g, 'JAR', N'Commandes web');
            INSERT INTO soc.Role (Nom, Libelle) VALUES ('BANC_JARVITEL', 'Banc CommandesWeb Jarvitel');
            INSERT INTO soc.Fonction (Code,Libelle,TypeV2) VALUES ('PROC_COMMANDES_WEB','Commandes web','V3');
            INSERT INTO soc.RoleFonction (Role,Fonction) VALUES ('BANC_JARVITEL','PROC_COMMANDES_WEB');
            INSERT INTO soc.Compte (IdV2, CompteWindows, Nom, Prenom, Abrege, Civilite, CodeGreffe, IdService, Desactive)
            SELECT @idv2, @a, 'BANC', 'Agent', 'BAGENT', 'M.', @g, Id, 0 FROM soc.Service;
            INSERT INTO soc.CompteRole (IdCompte, Role) SELECT Id, 'BANC_JARVITEL' FROM soc.Compte WHERE CompteWindows = @a;
            """, ("@g", Greffe), ("@a", Agent), ("@idv2", IdV2Agent));
        var serveurBancs = new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs());
        var authentification = new SqlConnectionStringBuilder(serveurBancs.ConnectionString);
        authentification.Remove("Data Source");
        await Executer(commune.Connexion,
            "INSERT INTO soc.Greffe (CodeGreffe, Nom, Serveur, BaseV2, BaseV3, EstBeta, EstOutreMer, Fuseau, ModifiePar, ModifieLe) " +
            "VALUES (@c, @n, @s, @v2, @v3, 0, 0, 'Romance Standard Time', 'banc', SYSDATETIME());",
            ("@c", Greffe), ("@n", "Greffe du banc de Jarvitel"), ("@s", serveurBancs.DataSource), ("@v2", "RIG_BANC_" + Greffe), ("@v3", greffe.Nom));

        // Les tables V2 que la validation et son edition lisent et ecrivent : celles de BaseAutomate.cs (aux types de RIG_DEV).
        await Sql("""
            CREATE TABLE v2.AFFAIRE (AFFRE_ID_AFFRE int IDENTITY(3195001, 1) NOT NULL PRIMARY KEY, AFFRE_DATE_CREATION datetime NULL);
            CREATE TABLE v2.DEMANDE (DMND_ID_DMND int IDENTITY(3195101, 1) NOT NULL PRIMARY KEY, DMND_NUM_DEMANDE varchar(11) NOT NULL,
                DMND_NOM varchar(255) NULL, DMND_NOM_UTILISATEUR varchar(255) NULL, DMND_ID_UTLST int NULL, DMND_NUM_INDICATIF varchar(14) NULL,
                DMND_ETAT_DEMANDE varchar(1) NOT NULL, DMND_EN_COURS bit NOT NULL, DMND_CODE_PROSS varchar(40) NULL, DMND_ID_AFFRE int NULL,
                DMND_DATE_CREATION datetime NULL, DMND_ID_DSRCS int NULL, DMND_ID_AUTRE int NULL);
            CREATE TABLE v2.COMMANDE_WEB (CMDWB_ID_CMDWB int NOT NULL PRIMARY KEY, CMDWB_ID_DMND int NULL, CMDWB_ORIGINE varchar(3) NOT NULL,
                CMDWB_CODE_GREFFE varchar(4) NOT NULL DEFAULT '9325',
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
            CREATE TABLE v2.INFO_DESTINATAIRE (INFDS_ID_INFDS int IDENTITY(3195201, 1) NOT NULL PRIMARY KEY, INFDS_TRANSMISSION varchar(3) NULL,
                INFDS_DATE_EN_TETE datetime NULL, INFDS_NOM_DESTINATAIRE varchar(255) NULL, INFDS_FORMAT_NON_STRUCTURE bit NULL,
                INFDS_BLOC_ADRESSE varchar(800) NULL, INFDS_CODE_POSTAL varchar(9) NULL, INFDS_LOCALITE_POSTALE varchar(35) NULL, INFDS_CLIENT bit NULL);
            CREATE TABLE v2.LIGNE_EDITION (LGEDT_ID_LGEDT int IDENTITY(3195301, 1) NOT NULL PRIMARY KEY, LGEDT_ID_DMND int NULL,
                LGEDT_CODE_MODELE_DOC varchar(50) NULL, LGEDT_TRANSMISSION varchar(3) NULL, LGEDT_NUM_ORDRE smallint NULL, LGEDT_NOMBRE smallint NULL,
                LGEDT_ETAT_EDT varchar(1) NULL, LGEDT_ETAT varchar(1) NULL, LGEDT_ETAT_TRS varchar(1) NULL, LGEDT_SCEAU varchar(100) NULL,
                LGEDT_IMP_BAC varchar(20) NULL, LGEDT_DESTINATION_PHYSIQUE varchar(255) NULL, LGEDT_RECTO_VERSO bit NULL, LGEDT_ID_INFDS int NULL,
                LGEDT_ID_UTLST int NULL);
            CREATE TABLE v2.DEMANDE_EDITION (DMNED_ID_DMNED int IDENTITY(3195401, 1) NOT NULL PRIMARY KEY, DMNED_ID_DMND int NULL,
                DMNED_DATE_CREATION datetime NULL, DMNED_PHASE_TRAITEMENT varchar(10) NULL, DMNED_LIBELLE_DOCUMENT varchar(255) NULL,
                DMNED_CODE_MAQUETTE varchar(40) NULL, DMNED_TYPE_PAPIER varchar(10) NULL, DMNED_NOMBRE_EXEMPLAIRE smallint NULL,
                DMNED_ID_LGEDT int NULL, DMNED_CODE_PROCESSUS varchar(40) NULL, DMNED_TYPE_GENERATION varchar(32) NULL,
                DMNED_PARAMETRE_GENERATION varchar(max) NULL, DMNED_CODE_ENTITE_SOURCE varchar(16) NULL, DMNED_VALEUR_ID_SOURCE varchar(40) NULL,
                DMNED_LIBELLE_SOURCE varchar(max) NULL, DMNED_LES_NUMEROS varchar(128) NULL, DMNED_DESIGNATION_DESTINATAIRE varchar(255) NULL,
                DMNED_BLOC_ADRESSE_DESTINATAIRE varchar(800) NULL, DMNED_IMPRIMANTE varchar(255) NULL, DMNED_LOT varchar(255) NULL,
                DMNED_NUM_GROUPE varchar(40) NULL, DMNED_IMPRESSION bit NULL, DMNED_EMAIL_TYPE varchar(40) NULL,
                DMNED_ADRESSE_MAIL_DESTINATAIRE varchar(1000) NULL);
            CREATE TABLE v2.DEMANDE_EDITION_EMAIL (DMEEE_ID_DMEEE int IDENTITY(3195501, 1) NOT NULL PRIMARY KEY, DMEEE_ID_DMNED int NOT NULL,
                DMEEE_TYPE varchar(40) NOT NULL, DMEEE_SUJET varchar(200) NOT NULL, DMEEE_CORPS varchar(4000) NOT NULL, DMEEE_FROM varchar(200) NULL,
                DMEEE_COPY_TO varchar(max) NULL, DMEEE_CORPS_HTML bit NOT NULL, DMEEE_TO varchar(max) NULL, DMEEE_DATE_CREATION datetime NOT NULL,
                DMEEE_DATE_ENVOI datetime NULL, DMEEE_ERREUR varchar(1000) NULL, DMEEE_IS_ENVOI_MAIL_FORMAT_ORIGINE bit NOT NULL);
            CREATE TABLE v2.COMMANDE_ETAT_ENDETTEMENT (CMDEND_ID_CMDEND int IDENTITY(3195601, 1) NOT NULL PRIMARY KEY, CMDEND_ID_ENTRP int NULL,
                CMDEND_ID_DMND int NOT NULL, CMDEND_TYPE_INS_CMND varchar(max) NOT NULL, CMDEND_KBIS bit NOT NULL, CMDEND_ETAT_TRAITEMENT varchar(2) NOT NULL,
                CMDEND_ORIGINE varchar(50) NULL, CMDEND_ID_DBEND int NULL, CMDEND_ID_ADRBS_CONCERNANT int NULL, CMDEND_CERTIF_NON_FAILLITE bit NOT NULL);
            CREATE TABLE v2.PSEUDO_VARIABLE (PSDVR_CPT int IDENTITY(3195701, 1) NOT NULL PRIMARY KEY, PSDVR_ID_DEMANDE int NOT NULL,
                PSDVR_NOM_VARIABLE varchar(50) NOT NULL, PSDVR_VALEUR_VARIABLE varchar(max) NULL);
            CREATE TABLE v2.IMPRIMANTE_PS (R_IMPRIMANTE_VALEUR varchar(255) NOT NULL PRIMARY KEY, R_IMPRIMANTE_ACTIVATION bit NOT NULL);
            INSERT INTO v2.IMPRIMANTE_PS VALUES ('IMP_A', 1);
            CREATE TABLE v2.PARAMETRE_LIGNE_EDITION (PLGEDT_ID_PLGEDT int NOT NULL PRIMARY KEY, PLGEDT_CODE_PROC varchar(40) NOT NULL,
                PLGEDT_CODE_MODELE_DOC varchar(50) NOT NULL, PLGEDT_EMAIL_TYPE varchar(40) NULL);
            CREATE TABLE v2.DEBITEUR_END (DBEND_ID_DBEND int NOT NULL PRIMARY KEY, DBEND_ID_RPRTR int NULL, DBEND_ID_INSCR int NULL, DBEND_ID_ADRBS int NULL,
                DBEND_DESIGNATION varchar(128) NULL, DBEND_NUM_SIREN varchar(10) NULL, DBEND_DENOMINATION varchar(max) NULL);
            CREATE TABLE v2.RADIATION_TOTALE (RDTTL_ID_RDTTL int NOT NULL PRIMARY KEY, RDTTL_ID_INSCR int NULL, RDTTL_DATE_RADIATION datetime NULL);
            CREATE TABLE v2.PROCEDURE_COLLECTIVE (PRCLL_ID_PRCLL int NOT NULL PRIMARY KEY, PRCLL_ID_RPRTR int NULL, PRCLL_NON_DIFFUSABLE bit NULL,
                PRCLL_ID_NINSC int NULL, PRCLL_ETAT_PC varchar(1) NULL, PRCLL_CODE_CLOTURE varchar(5) NULL);
            CREATE TABLE v2.CODE_CLOTURE (R_CODECLOTUR_VALEUR varchar(5) NOT NULL PRIMARY KEY, R_CODECLOTUR_ARRET_DIFF_INFO bit NULL);
            INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, TailleChrono, Debut) VALUES ('DMD', YEAR(GETDATE()), 'LAQC', 2, 'D', 5, 1);
            INSERT INTO soc.Reglage (Code, Libelle, Valeur) VALUES ('NOM_FICHIER_SIGNATURE', 'Signature', 'Signature'),
                ('REQUI_PRINTER_DEFAULT', 'Imprimante par défaut', 'IMP_A'), ('REQUI_EDITION', 'Edition REQUI', '0');
            """);

        // Les dossiers : ALPHA, BETA et EPSILON seuls a leur SIREN ; deux GAMMA a la meme raison sociale.
        await Sql("""
            INSERT INTO ref.TypeVoie (Code) SELECT v.c FROM (VALUES ('RUE')) AS v (c) WHERE NOT EXISTS (SELECT 1 FROM ref.TypeVoie WHERE Code = v.c);
            SET IDENTITY_INSERT rcs.Adresse ON;
            INSERT INTO rcs.Adresse (Id, NumeroVoie, TypeVoie, NomVoie, CodePostal, Localite) VALUES
                (3195801, '1', 'RUE', 'DU SIEGE ALPHA', '13520', 'PARADOU'), (3195802, '2', 'RUE', 'DU SIEGE BETA', '13520', 'PARADOU'),
                (3195803, '3', 'RUE', 'DU SIEGE GAMMA', '13520', 'PARADOU'), (3195804, '4', 'RUE', 'DU SIEGE GAMMA BIS', '13520', 'PARADOU'),
                (3195805, '5', 'RUE', 'DU SIEGE EPSILON', '13520', 'PARADOU');
            SET IDENTITY_INSERT rcs.Adresse OFF;
            INSERT INTO ref.FormeJuridique (Code) SELECT v.c FROM (VALUES ('RL'), ('SA'), ('ZZ')) AS v (c) WHERE NOT EXISTS (SELECT 1 FROM ref.FormeJuridique WHERE Code = v.c);
            SET IDENTITY_INSERT rcs.Personne ON;
            INSERT INTO rcs.Personne (Id, Nature) VALUES (3195001, 'Morale'), (3195002, 'Morale'), (3195003, 'Morale'), (3195004, 'Morale'), (3195005, 'Morale');
            SET IDENTITY_INSERT rcs.Personne OFF;
            SET IDENTITY_INSERT rcs.Identite ON;
            INSERT INTO rcs.Identite (IdPersonne, Id, SirenDeclare, Civilite, Denomination, FormeJuridique, IdAdresse) VALUES
                (3195001, 3195001, '419500001', NULL, 'ALPHA JARVITEL SARL', 'RL', 3195801),
                (3195002, 3195002, '419500002', NULL, 'BETA JARVITEL SARL', 'RL', 3195802),
                (3195003, 3195003, '419500003', NULL, 'GAMMA JARVITEL SARL', 'RL', 3195803),
                (3195004, 3195004, '419500004', NULL, 'GAMMA JARVITEL SAS', 'ZZ', 3195804),
                (3195005, 3195005, '419500005', NULL, 'EPSILON JARVITEL SA', 'SA', 3195805);
            SET IDENTITY_INSERT rcs.Identite OFF;
            SET IDENTITY_INSERT rec.DossierRcs ON;
            INSERT INTO rec.DossierRcs (Id, IdEntreprise, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation,
                ProvisoirementSans, CompteurMaj, DateMaj, EtatDossier, EtatInfo, InscritRegistreMetiers, ModificationInterne,
                SirenProvisoire, Accre, AutoEntrepreneur, Eirl, AutoEntrepreneurRegularise) VALUES
                (3195001, 3195001, 'B1', '2019B19501', '419500001', '20190312', 'C', 0, 0, '20190312', 'A', 'C', 0, 0, 0, 0, 0, 0, 0),
                (3195002, 3195002, 'B1', '2020B19502', '419500002', '20200312', 'C', 0, 0, '20200312', 'A', 'C', 0, 0, 0, 0, 0, 0, 0),
                (3195003, 3195003, 'B1', '2021B19503', '419500003', '20210312', 'C', 0, 0, '20210312', 'A', 'C', 0, 0, 0, 0, 0, 0, 0),
                (3195004, 3195004, 'B1', '2022B19504', '419500004', '20220312', 'C', 0, 0, '20220312', 'A', 'C', 0, 0, 0, 0, 0, 0, 0),
                (3195005, 3195005, 'B1', '2023B19505', '419500005', '20230312', 'C', 0, 0, '20230312', 'A', 'C', 0, 0, 0, 0, 0, 0, 0);
            SET IDENTITY_INSERT rec.DossierRcs OFF;
            SET IDENTITY_INSERT rec.Inscription ON;
            INSERT INTO rec.Inscription (Id, NumeroInscription, TypeInscription, ParTransfert, DateInscription, DatePeremption, Renouvelable, EtatInfo, DateDiffusion) VALUES
                (3195901, '2020N19501', 'N', 0, '20200101', NULL, 0, 'C', '20200101'), (3195902, '2020N19502', 'N', 0, '20200101', NULL, 0, 'C', '20200101'),
                (3195905, '2020N19505', 'N', 0, '20200101', NULL, 0, 'C', '20200101');
            SET IDENTITY_INSERT rec.Inscription OFF;
            INSERT INTO v2.DEBITEUR_END VALUES (3196001, 3195001, 3195901, 3195801, 'ALPHA DESIGNATION', '419500001', 'ALPHA DEBITEUR'),
                (3196002, 3195002, 3195902, 3195802, 'BETA DESIGNATION', '419500002', 'BETA DEBITEUR'),
                (3196005, 3195005, 3195905, 3195805, 'EPSILON DESIGNATION', '419500005', 'EPSILON DEBITEUR');
            """);
        // Trois commandes recues AUJOURD'HUI (deux rapprochables, une ambigue), deux plus anciennes (une sans debiteur, une a mettre en
        // attente puis rejeter) ; une saisie au guichet et une commande en attente qu'aucun outil ne doit toucher.
        async Task Commande(int id, string origine, string reference, string etat, string? siren, string denomination, bool aujourdhui)
            => await Sql("""
                INSERT INTO v2.COMMANDE_WEB (CMDWB_ID_CMDWB, CMDWB_ORIGINE, CMDWB_REFERENCE_COMMANDE, CMDWB_NUMERO_SUIVI, CMDWB_DATE_COMMANDE,
                    CMDWB_FAMILLE, CMDWB_TYPE_PRODUIT, CMDWB_SIREN, CMDWB_DENOMINATION, CMDWB_FLUX, CMDWB_ETAT, CMDWB_DATE_MODIFICATION)
                VALUES (@id, @o, @r, @r, @date, 2, 'ET-CP', @s, @d, CONVERT(varbinary(max), @flux), @e, @date)
                """, ("@id", id), ("@o", origine), ("@r", reference), ("@s", siren), ("@d", denomination), ("@e", etat),
                ("@date", aujourdhui ? DateTime.Today.AddHours(8) : new DateTime(2026, 9, 30, 8, 34, 0)), ("@flux", Flux(reference, siren ?? "")));
        await Commande(3195401, "IG", "IG-61218-J1", "A", "419500001", "ALPHA JARVITEL SARL", aujourdhui: true);
        await Commande(3195402, "SL", "SL-61218-J2", "A", "419500002", "BETA JARVITEL SARL", aujourdhui: true);
        await Commande(3195403, "SL", "SL-61218-J3", "A", null, "GAMMA JARVITEL", aujourdhui: true);
        await Commande(3195404, "IG", "IG-61218-J4", "A", "419999999", "PERSONNE INCONNUE", aujourdhui: false);
        await Commande(3195405, "MAN", "MAN-61218-J5", "A", "419500001", "ALPHA JARVITEL SARL", aujourdhui: true);
        await Commande(3195406, "IG", "IG-61218-J6", "T", "419500001", "ALPHA JARVITEL SARL", aujourdhui: false);
        await Commande(3195408, "IG", "IG-61218-J8", "A", "419500005", "EPSILON JARVITEL SA", aujourdhui: false);
        // Sa demande de reception (deja close par la reception de RIG v2) : le rejet la lit (RejetCommandesWeb.cs), sans elle il refuse.
        await Sql("""
            INSERT INTO v2.DEMANDE (DMND_NUM_DEMANDE, DMND_NOM, DMND_ETAT_DEMANDE, DMND_EN_COURS, DMND_CODE_PROSS) VALUES ('DMD3195408', 'EDI reception 8', 'Q', 0, 'CMD_WEB');
            UPDATE v2.COMMANDE_WEB SET CMDWB_ID_DMND = SCOPE_IDENTITY() WHERE CMDWB_ID_CMDWB = 3195408;
            """);

        await using var app = ServeurRig.Construire(["--environment", "Development"], s =>
        {
            s.WebHost.UseTestServer();
            s.Logging.SetMinimumLevel(LogLevel.Critical);
            s.Configuration["ConnectionStrings:RigV3"] = commune.Connexion;
            s.Configuration[CatalogueGreffes.CleAuthentification] = authentification.ConnectionString;
        });
        await app.StartAsync();

        // L'APPLICATION DE L'AGENT : son client (RIGV3_COMPTE, lu a sa construction), sa session ouverte sur le greffe comme au lancement,
        // et la porte de Jarvitel avec le catalogue de l'APPLICATION (aucun outil du banc).
        Environment.SetEnvironmentVariable(ClientServeur.VariableCompte, Agent);
        ClientServeur client;
        try { client = new ClientServeur(new Uri("http://localhost/"), app.GetTestServer().CreateHandler()); }
        finally { Environment.SetEnvironmentVariable(ClientServeur.VariableCompte, null); }
        // Le meme agent, sur un serveur ou un AUTRE POSTE agit juste avant qu'un geste n'arrive a sa route (section G, lot 8).
        ClientServeur AvecAutrePoste(string route, Func<Task> avant)
        {
            Environment.SetEnvironmentVariable(ClientServeur.VariableCompte, Agent);
            try { return new ClientServeur(new Uri("http://localhost/"), new AutrePoste(app.GetTestServer().CreateHandler(), route, avant)); }
            finally { Environment.SetEnvironmentVariable(ClientServeur.VariableCompte, null); }
        }
        var ouverture = await SessionAgent.PreparerAsync(() => client, ["/g" + Greffe], Greffe);
        Exiger(ouverture.Identite is { Admis: true } && SessionAgent.CodeGreffe == Greffe && SessionAgent.NomAgent is { Length: > 0 },
            $"l'agent est ouvert sur le greffe {Greffe}, comme au lancement de l'application ({SessionAgent.NomAgent}, {SessionAgent.CodeGreffe})");
        var dossierPorte = Path.Combine(Path.GetTempPath(), "commandes-web-jarvitel-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dossierPorte);
        // Les conversations de l'agent (Pont/HistoriqueJarvitel.cs) vont dans le dossier du banc, JAMAIS dans celles de l'utilisateur.
        var etatAvant = Environment.GetEnvironmentVariable("RIGV3_ETAT");
        Environment.SetEnvironmentVariable("RIGV3_ETAT", Path.Combine(dossierPorte, "accueil.json"));
        OutilsJarvitelCommandesWeb.Serveur = () => client;
        var porte = PorteJarvitel.Ouvrir(new OptionsPorteJarvitel { Conversations = HistoriqueJarvitel.NoterEcriture });
        try
        {
            await JouerSurLaPorteAsync(porte, Exiger, Valeur, Lignes, client, AvecAutrePoste);
            await AlaMainAsync(client, greffe.Connexion, Exiger, Valeur, Lignes, Commande);
        }
        finally
        {
            await porte.DisposeAsync();
            OutilsJarvitelCommandesWeb.Serveur = () => ClientServeur.Actif;
            await SessionAgent.PreparerAsync(() => null, [], null);
            Environment.SetEnvironmentVariable("RIGV3_ETAT", etatAvant);
            try { Directory.Delete(dossierPorte, recursive: true); } catch (IOException) { }
        }
    }

    /// <summary>Un AUTRE POSTE : juste avant la premiere requete a <paramref name="route"/>, il joue <paramref name="avant"/> (une fois), puis
    /// la requete part au vrai serveur. Ce qu'il change en base, seul le serveur peut le voir.</summary>
    private sealed class AutrePoste(HttpMessageHandler serveur, string route, Func<Task> avant) : DelegatingHandler(serveur)
    {
        private Func<Task>? Avant = avant;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage requete, CancellationToken ct)
        {
            if (requete.RequestUri?.AbsolutePath == "/" + route.TrimStart('/') && Interlocked.Exchange(ref Avant, null) is { } agir) await agir();
            return await base.SendAsync(requete, ct);
        }
    }

    /// <summary>Les ecritures confirmees notees dans la conversation du fil du banc, dans l'ordre de l'echange.</summary>
    private static MessageEchange[] Ecritures()
        => HistoriqueJarvitel.Lister().SingleOrDefault(e => e.Fil == Fil)?.Messages.Where(m => m.De == MessageEchange.Ecriture).ToArray() ?? [];

    /// <summary>Chaque ligne du journal de l'ecran Commandes web : « IdObjet|Agent|IdAgent|Jarvitel ou - », dans l'ordre d'ecriture.</summary>
    private static Task<List<string>> Traces(Func<string, Task<List<string>>> lignes)
        => lignes($"""
            SELECT CONCAT(IdObjet, '|', Agent, '|', IdAgent, '|', ISNULL(Jarvitel, '-')) FROM soc.Journal
            WHERE Ecran = '{EcritureCommandesWeb.Ecran}' ORDER BY Id
            """);

    private static async Task JouerSurLaPorteAsync(PorteJarvitel porte, Action<bool, string> Exiger, Func<string, Task<string>> Valeur,
                                                   Func<string, Task<List<string>>> Lignes, ClientServeur client,
                                                   Func<string, Func<Task>, ClientServeur> avecAutrePoste)
    {
        // Chaque appel est remis au coeur des mains tel que le serveur le remet (commande, outil ou demande, parametres) et dit le fil de
        // l'echange, comme rig.mjs (AUTOWIN_CONVERSATION_ID du tour d'Autowin). Le transport par le serveur : tests/JarvitelPorteCheck.
        async Task<(int Code, JsonElement Corps)> Appel(HttpMethod methode, string chemin, string? corps = null)
        {
            var (commande, nom) = chemin.Split('/', 2) is [var c, var n] ? (c, n) : (chemin, (string?)null);
            var reponse = await porte.TraiterAsync(commande, nom, corps, Fil);
            using var document = JsonDocument.Parse(reponse.Corps);
            return (reponse.Code, document.RootElement.Clone());
        }
        Task<(int Code, JsonElement Corps)> Lire(string outil, string corps = "{}") => Appel(HttpMethod.Post, "lire/" + outil, corps);
        Task<(int Code, JsonElement Corps)> Agir(string outil, string corps) => Appel(HttpMethod.Post, "agir/" + outil, corps);
        async Task<JsonElement> Fin(string id)
        {
            var chrono = Stopwatch.StartNew();
            JsonElement e;
            while ((e = (await Appel(HttpMethod.Get, $"demande/{id}")).Corps).GetProperty("statut").GetString() is "en-attente" or "en-cours"
                   && chrono.Elapsed < TimeSpan.FromSeconds(60))
                await Task.Delay(50);
            return e;
        }
        static string Texte(JsonElement e, string nom) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(nom, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";
        static JsonElement Resultat(JsonElement e) => e.TryGetProperty("resultat", out var v) && v.ValueKind == JsonValueKind.Object ? v : default;
        static string[] Liste(JsonElement e, string nom)
            => e.TryGetProperty(nom, out var v) && v.ValueKind == JsonValueKind.Array ? [.. v.EnumerateArray().Select(x => x.GetString() ?? "")] : [];

        Task<string> Etats() => Valeur("""
            SELECT STRING_AGG(CONCAT(CMDWB_ID_CMDWB, '=', CMDWB_ETAT, '/', ISNULL(CAST(CMDWB_ID_UTLST AS varchar(10)), '-')), ',')
                   WITHIN GROUP (ORDER BY CMDWB_ID_CMDWB) FROM v2.COMMANDE_WEB
            """);
        Task<string> Ecrit() => Valeur("""
            SELECT CONCAT((SELECT COUNT(*) FROM v2.DEMANDE), '|', (SELECT COUNT(*) FROM v2.DEMANDE_EDITION), '|', (SELECT COUNT(*) FROM soc.Journal),
                          '|', (SELECT COUNT(*) FROM soc.Compte WHERE CompteWindows = 'rigv3.automate-commandes-web'))
            """);

        // --- A. LE CATALOGUE de l'application porte les cinq outils, trois qui ecrivent.
        var catalogue = await Appel(HttpMethod.Get, "outils");
        var outils = catalogue.Corps.GetProperty("outils").EnumerateArray()
            .ToDictionary(o => o.GetProperty("nom").GetString()!, o => o.GetProperty("ecriture").GetBoolean());
        Exiger(outils.GetValueOrDefault("commandes-web-du-jour") == false && outils.GetValueOrDefault("commandes-web-examiner") == false
               && outils.GetValueOrDefault("commandes-web-traiter") && outils.GetValueOrDefault("commandes-web-mettre-en-attente")
               && outils.GetValueOrDefault("commandes-web-rejeter"),
            $"catalogue : du-jour et examiner lisent, traiter, mettre-en-attente et rejeter ecrivent ({string.Join(", ", outils.Keys.Where(k => k.StartsWith("commandes-web", StringComparison.Ordinal)))})");

        // --- B. DU JOUR : le stock a traiter (5), dont 3 recues aujourd'hui et 2 plus anciennes ; les autres tuiles ; ni la saisie au guichet
        //     ni l'attente dans la liste. Seulement les recues aujourd'hui : les 3. Le resume appelle « commandes du jour » le STOCK, jamais les
        //     3 seules. fix-ok: parcours du lot 4 (conv-2822 a conv-2828, six sur six) : la sortie disait « 3 du jour » et Jarvitel ne
        //     preparait que ces 3 a « traite les commandes web du jour » ; les champs et parametres renommes « recues ce jour-la » le suivent.
        var etats0 = await Etats();
        var ecrit0 = await Ecrit();
        var duJour = await Lire("commandes-web-du-jour");
        var r = duJour.Corps.GetProperty("resultat");
        var ids = r.GetProperty("commandes").EnumerateArray().Select(c => c.GetProperty("id").GetInt32()).ToArray();
        var tuiles = string.Join(", ", r.GetProperty("autresTuiles").EnumerateArray().Select(t => $"{Texte(t, "tuile")} {t.GetProperty("nombre").GetInt32()}"));
        Exiger(duJour.Code == 200 && r.GetProperty("aTraiter").GetInt32() == 5 && r.GetProperty("recuesCeJour").GetInt32() == 3
               && r.GetProperty("plusAnciennes").GetInt32() == 2 && ids.SequenceEqual([3195404, 3195408, 3195401, 3195402, 3195403])
               && tuiles == "Mise en attente 1, Validée 0, Commandes manuelles 1",
            $"du-jour : 5 a traiter, 3 du jour, 2 plus anciennes, la plus ancienne d'abord ; autres tuiles ({duJour.Code}, {string.Join(",", ids)}, {tuiles}, « {Texte(r, "resume")} »)");
        Exiger(Texte(r, "resume").StartsWith("Les commandes web du jour : 5 à traiter reçue(s) jusqu'au ", StringComparison.Ordinal)
               && Texte(r, "resume").Contains(" inclus, dont 3 reçue(s) ce jour-là et 2 plus ancienne(s).", StringComparison.Ordinal),
            $"du-jour : « commandes du jour » = le stock, les 3 de ce jour-là dites « reçues ce jour-là » (« {Texte(r, "resume")} »)");
        var j3 = r.GetProperty("commandes").EnumerateArray().First(c => c.GetProperty("id").GetInt32() == 3195403);
        Exiger(Texte(j3, "reference") == "SL-61218-J3" && Texte(j3, "origine") == "site local" && Texte(j3, "famille") == "État d'endettement"
               && Texte(j3, "denomination") == "GAMMA JARVITEL" && Texte(j3, "rapprochement") == "pas encore examinée par l'automate",
            $"du-jour : chaque commande dit sa reference, son origine, sa famille, sa denomination et son rapprochement ({j3})");
        var seulement = await Lire("commandes-web-du-jour", """{"seulementRecuesCeJour":true}""");
        var idsJour = seulement.Corps.GetProperty("resultat").GetProperty("commandes").EnumerateArray().Select(c => c.GetProperty("id").GetInt32()).ToArray();
        Exiger(idsJour.SequenceEqual([3195401, 3195402, 3195403]), $"du-jour, seulement celles recues ce jour-la : les 3 ({string.Join(",", idsJour)})");

        // --- C. EXAMINER : l'ambigue a deux propositions et Valider ferme sur le debiteur, mot pour mot ; ALPHA se valide ; la sans-debiteur
        //     se valide sur le dossier que l'agent choisirait.
        var ambigue = (await Lire("commandes-web-examiner", """{"commande":3195403}""")).Corps.GetProperty("resultat");
        var cles = ambigue.GetProperty("propositions").EnumerateArray().Select(p => Texte(p, "cle")).ToArray();
        var valider3 = ambigue.GetProperty("valider");
        Exiger(cles.Contains("D3195003") && cles.Contains("D3195004") && !valider3.GetProperty("seValide").GetBoolean()
               && Texte(valider3, "manque") == Debiteur && valider3.GetProperty("candidats").GetInt32() == 2
               && Texte(valider3.GetProperty("marches")[0], "nom") == "Débiteur",
            $"examiner 3195403 : les deux GAMMA proposes, Valider ferme sur « {Texte(valider3, "manque")} » ({string.Join(",", cles)})");
        var alpha = (await Lire("commandes-web-examiner", """{"commande":3195401}""")).Corps.GetProperty("resultat").GetProperty("valider");
        Exiger(alpha.GetProperty("seValide").GetBoolean() && Texte(alpha.GetProperty("dossier"), "gestion") == "2019B19501",
            $"examiner 3195401 : se valide sur ALPHA 2019B19501 ({alpha})");
        var choisi = (await Lire("commandes-web-examiner", """{"commande":3195404,"dossier":"D3195005"}""")).Corps.GetProperty("resultat").GetProperty("valider");
        var sansChoix = (await Lire("commandes-web-examiner", """{"commande":3195404}""")).Corps.GetProperty("resultat").GetProperty("valider");
        Exiger(choisi.GetProperty("seValide").GetBoolean() && choisi.GetProperty("choisi").GetBoolean()
               && Texte(choisi.GetProperty("dossier"), "gestion") == "2023B19505" && Texte(sansChoix, "manque") == Debiteur,
            $"examiner 3195404 : sans choix, aucun debiteur ; avec « D3195005 », il se valide sur EPSILON ({Texte(sansChoix, "manque")})");
        Exiger(await Etats() == etats0 && await Ecrit() == ecrit0, "les lectures n'ecrivent rien");

        // --- D. TRAITER, REFUSE par l'agent : la carte montrait 2 « je valide » et 1 « à voir » ; rien n'est ecrit.
        var refusee = await Agir("commandes-web-traiter", """{"seulementRecuesAujourdhui":true}""");
        var lignesCarte = Liste(refusee.Corps, "lignes");
        var idRefus = Texte(refusee.Corps, "id");
        Exiger(refusee.Code == 202 && lignesCarte.Length == 3
               && lignesCarte[0].StartsWith("Je valide IG-61218-J1 (ALPHA JARVITEL SARL, commande 3195401) sur le dossier 2019B19501 ALPHA JARVITEL SARL",
                                            StringComparison.Ordinal)
               && lignesCarte[1].StartsWith("Je valide SL-61218-J2 (BETA JARVITEL SARL, commande 3195402) sur le dossier 2020B19502", StringComparison.Ordinal)
               && lignesCarte[2] == $"À voir SL-61218-J3 (GAMMA JARVITEL, commande 3195403) : {Debiteur}"
               && Texte(refusee.Corps, "resume").Contains($"Valider 2 commande(s) web au nom de {SessionAgent.NomAgent}", StringComparison.Ordinal),
            $"traiter : la carte dit « je valide » (reference, dossier, documents, envoi) et « à voir » (ce qui manque, mot pour mot) "
            + $"(« {Texte(refusee.Corps, "resume")} » [{string.Join(" | ", lignesCarte)}])");
        Exiger(lignesCarte[0].Contains("État d'endettement (types N, V), 1 exemplaire ; envoi au courrier", StringComparison.Ordinal),
            $"traiter : les documents et l'envoi de la commande ({lignesCarte[0]})");
        // Parcours du lot 4 : Jarvitel ne prepare souvent que les commandes du jour ; la carte dit elle-meme ce qui reste du stock hors d'elle.
        Exiger(Texte(refusee.Corps, "resume").EndsWith(
                   "rien n'y est écrit. Hors de cette demande, 2 autre(s) commande(s) du jour restent à traiter : 0 reçue(s) aujourd'hui, 2 plus ancienne(s).",
                   StringComparison.Ordinal),
            $"traiter, seulement celles recues aujourd'hui : la carte dit les 2 plus anciennes qui restent à traiter (« {Texte(refusee.Corps, "resume")} »)");
        Exiger(PorteJarvitel.Decider(idRefus, false), "l'agent refuse la carte");
        var finRefus = await Fin(idRefus);
        Exiger(Texte(finRefus, "statut") == "refuse" && await Etats() == etats0 && await Ecrit() == ecrit0,
            $"refus de l'agent : aucune ligne ecrite (statut « {Texte(finRefus, "statut")} », {await Etats()}, {await Ecrit()})");
        Exiger(Ecritures().Length == 0, $"refus de l'agent : rien n'entre dans la conversation comme écriture ({Ecritures().Length})");

        // --- E. TRAITER, CONFIRME : les 2 validees au nom de l'agent, l'ambigue reste a traiter ; rien au nom de l'automate.
        // L'ECRAN Commandes web est OUVERT pendant ce temps (lot 8) : la pilule sur « jarvitel », ALPHA (3195401) ouverte. Apres l'ecriture
        // confirmee, la page recoit « jarvitel-ecriture » et l'ecran se relit par sa session (« Relire », EcranCommandesWebBase.cs).
        var ecran = (await EcranCommandesWeb.OuvrirAsync(client, Greffe)).Session;
        JsonElement Json(object? valeur) => JsonSerializer.SerializeToElement(valeur);
        await EcranCommandesWeb.AgirAsync(client, Greffe, ecran, "FiltrerRapide", Json("jarvitel"));
        var ecranAvant = await EcranCommandesWeb.AgirAsync(client, Greffe, ecran, "Choisir", Json(3195401));
        var confirmee = await Agir("commandes-web-traiter", """{"seulementRecuesAujourdhui":true}""");
        var idConfirme = Texte(confirmee.Corps, "id");
        var avantConfirmer = DateTimeOffset.Now;
        Exiger(confirmee.Code == 202 && PorteJarvitel.Decider(idConfirme, true), "l'agent confirme la carte");
        var finConfirme = await Fin(idConfirme);
        var bilan = Resultat(finConfirme);
        var validees = bilan.ValueKind == JsonValueKind.Object
            ? bilan.GetProperty("validees").EnumerateArray().Select(v => v.GetProperty("commande").GetInt32()).ToArray() : [];
        Exiger(Texte(finConfirme, "statut") == "execute" && validees.SequenceEqual([3195401, 3195402])
               && bilan.GetProperty("refusees").GetArrayLength() == 0,
            $"execute : 2 validees, 0 refusee ({Texte(finConfirme, "statut")}, « {Texte(bilan, "resume")}{Texte(finConfirme, "erreur")} »)");
        Exiger(await Etats() == $"3195401=V/{IdV2Agent},3195402=V/{IdV2Agent},3195403=A/-,3195404=A/-,3195405=A/-,3195406=T/-,3195408=A/-",
            $"etats : 3195401 et 3195402 validees par l'agent (son identifiant RIG v2), l'ambigue, la guichet et l'attente intactes ({await Etats()})");
        // L'ecran ouvert, relu : 2 de moins « à traiter », 2 de plus « Validée » ; son onglet, sa pilule et ALPHA ouverte (validee) gardes.
        // Sans « Relire », il montrait encore 3195401 et 3195402 a traiter.
        var ecranRelu = await EcranCommandesWeb.AgirAsync(client, Greffe, ecran, "Relire", Json(null));
        EcranCommandesWeb.Fermer(ecran);
        static int Nombre(VueCommandesWeb v, string tuile) => v.Tuiles.Single(t => t.Etat == tuile).Nombre;
        static string Vu(VueCommandesWeb v)
            => $"{v.Tableau}, « {v.Rapide} », ouverte {v.Panneau?.Id.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "-"}, "
               + $"{string.Join("/", v.Tuiles.Select(t => t.Nombre))}, lignes [{string.Join(",", v.Lignes.Select(l => l.Id))}]";
        Exiger(ecranAvant.Lignes.Any(l => l.Id == 3195402) && ecranAvant.Panneau?.Id == 3195401
               && Nombre(ecranRelu, "ATraiter") == Nombre(ecranAvant, "ATraiter") - 2 && Nombre(ecranRelu, "Validee") == Nombre(ecranAvant, "Validee") + 2
               && ecranRelu.Tableau == ecranAvant.Tableau && ecranRelu.Rapide == "jarvitel" && ecranRelu.Panneau?.Id == 3195401
               && !ecranRelu.Lignes.Any(l => l.Id == 3195402),
            $"l'ecran Commandes web ouvert se relit apres l'ecriture de Jarvitel, onglet, pilule et commande ouverte gardes "
            + $"(avant : {Vu(ecranAvant)} ; relu : {Vu(ecranRelu)})");
        var auteurs = await Lignes("""
            SELECT CONCAT(w.CMDWB_ID_CMDWB, '|', d.DMND_NOM_UTILISATEUR, '|', ISNULL(CAST(d.DMND_ID_UTLST AS varchar(10)), '-'), '|', d.DMND_ID_DSRCS)
            FROM v2.COMMANDE_WEB AS w JOIN v2.DEMANDE AS d ON d.DMND_ID_DMND = w.CMDWB_ID_DMND WHERE w.CMDWB_ETAT = 'V' ORDER BY w.CMDWB_ID_CMDWB
            """);
        Exiger(auteurs.SequenceEqual([$"3195401|{SessionAgent.NomAgent}|{IdV2Agent}|3195001", $"3195402|{SessionAgent.NomAgent}|{IdV2Agent}|3195002"]),
            $"les demandes de validation portent le nom de l'agent, pas celui de l'automate ([{string.Join(" ; ", auteurs)}])");
        var journal = await Lignes($"SELECT CONCAT(Ecran, '|', Agent, '|', Verbe, '|', IdObjet) FROM soc.Journal WHERE Ecran = '{EcritureCommandesWeb.Ecran}' ORDER BY Id");
        var passages = await Valeur($"SELECT COUNT(*) FROM soc.Journal WHERE Ecran = '{AutomateCommandesWeb.Ecran}' OR Agent = '{AutomateCommandesWeb.Ecran}'");
        Exiger(journal.Count == 2 && journal.All(l => l.EndsWith("|a modifie|3195401", StringComparison.Ordinal) || l.EndsWith("|a modifie|3195402", StringComparison.Ordinal))
               && passages == "0"
               && await Valeur("SELECT COUNT(*) FROM soc.Compte WHERE CompteWindows = 'rigv3.automate-commandes-web'") == "0",
            $"journal : les deux Valider, a l'ecran Commandes web, au nom de l'agent ; aucun passage ni compte de l'automate ([{string.Join(" ; ", journal)}])");
        var editions = await Valeur("SELECT COUNT(*) FROM v2.DEMANDE_EDITION");
        Exiger(editions == "4", $"les editions de chaque validation (lettre et etat) sont posees : {editions}");
        // TRACE : l'auteur reste l'agent (son nom, son identifiant), la ligne porte en plus le fil de l'echange Jarvitel.
        var idAgent = await Valeur($"SELECT Id FROM soc.Compte WHERE CompteWindows = '{Agent}'");
        var traces = await Traces(Lignes);
        Exiger(traces.SequenceEqual([$"3195401|{SessionAgent.NomAgent}|{idAgent}|{Fil}", $"3195402|{SessionAgent.NomAgent}|{idAgent}|{Fil}"]),
            $"journal des deux Valider par la porte : l'agent ET la mention Jarvitel (son fil) ([{string.Join(" ; ", traces)}])");
        // La conversation du fil note l'ecriture confirmee : son heure, le resume de la carte, le resultat.
        var notees = Ecritures();
        Exiger(notees is [var ecriture] && ecriture.Texte == Texte(confirmee.Corps, "resume") && ecriture.Resultat == Texte(bilan, "resume")
               && ecriture.Instant >= avantConfirmer && ecriture.Instant <= DateTimeOffset.Now,
            $"conversation {Fil} : l'écriture confirmée y est notée, heure, résumé et résultat "
            + $"([{string.Join(" ; ", notees.Select(m => $"{m.Instant:HH:mm:ss} « {m.Texte} » → « {m.Resultat} »"))}])");

        // --- F. UN RATTACHEMENT CHOISI : 3195404 (aucun debiteur) validee sur EPSILON, le dossier que l'agent a choisi.
        var rattachee = await Agir("commandes-web-traiter", """{"commandes":[3195404],"rattachements":[{"commande":3195404,"dossier":"D3195005"}]}""");
        var lignesChoix = Liste(rattachee.Corps, "lignes");
        Exiger(rattachee.Code == 202 && lignesChoix is [var seule] && seule.Contains("sur le dossier 2023B19505 EPSILON JARVITEL SA (choisi)", StringComparison.Ordinal),
            $"rattachement choisi : la carte le dit ([{string.Join(" | ", lignesChoix)}])");
        PorteJarvitel.Decider(Texte(rattachee.Corps, "id"), true);
        var finChoix = await Fin(Texte(rattachee.Corps, "id"));
        Exiger(Texte(finChoix, "statut") == "execute"
               && await Valeur("SELECT CONCAT(w.CMDWB_ETAT, '|', d.DMND_ID_DSRCS) FROM v2.COMMANDE_WEB AS w JOIN v2.DEMANDE AS d ON d.DMND_ID_DMND = w.CMDWB_ID_DMND WHERE w.CMDWB_ID_CMDWB = 3195404") == "V|3195005",
            $"rattachement choisi : 3195404 validee sur EPSILON ({Texte(finChoix, "statut")})");
        var mauvaiseCle = await Agir("commandes-web-traiter", """{"commandes":[3195403],"rattachements":[{"commande":3195403,"dossier":"3195003"}]}""");
        Exiger(mauvaiseCle.Code == 500 && Texte(mauvaiseCle.Corps, "erreur").Contains("« D… »", StringComparison.Ordinal),
            $"une cle de dossier illisible est refusee, rien n'est prepare ({mauvaiseCle.Code} « {Texte(mauvaiseCle.Corps, "erreur")} »)");

        // --- G. METTRE EN ATTENTE puis REJETER 3195408 ; un rejet sans motif est refuse avant toute carte.
        var etatsAvant = await Etats();
        // G0. SEUL LE SERVEUR REFUSE (objection du juge final, lot 8) : Preparer joue le geste en « Vérifier » sur le serveur, apres ses
        //     controles locaux. Ici un AUTRE POSTE traite la commande entre la lecture de Jarvitel (encore « à traiter ») et ce geste :
        //     les controles locaux passent, le serveur refuse avec son motif, et AUCUNE carte n'est montree. Sans le geste « Vérifier »,
        //     la carte proposerait une ecriture deja impossible.
        async Task<(int Code, JsonElement Corps, string[] Attente)> SeulLeServeurRefuse(string route, string outil, string corps, string etatAutrePoste,
                                                                                         string etatRendu)
        {
            OutilsJarvitelCommandesWeb.Serveur = () => avecAutrePoste(RoutesEcransMain.Pour(route, Greffe), async () =>
                await Valeur($"UPDATE v2.COMMANDE_WEB SET CMDWB_ETAT = '{etatAutrePoste}' WHERE CMDWB_ID_CMDWB = 3195408"));
            try
            {
                var (code, reponse) = await Agir(outil, corps);
                string[] enAttente = [.. PorteJarvitel.EnAttente().Select(d => d.Outil)];
                if (code == 202) PorteJarvitel.Decider(Texte(reponse, "id"), false);
                return (code, reponse, enAttente);
            }
            finally
            {
                OutilsJarvitelCommandesWeb.Serveur = () => client;
                await Valeur($"UPDATE v2.COMMANDE_WEB SET CMDWB_ETAT = '{etatRendu}' WHERE CMDWB_ID_CMDWB = 3195408");
            }
        }
        var ecritAvantCourse = await Ecrit();
        var courseAttente = await SeulLeServeurRefuse(RoutesTraitementCommandesWeb.MettreEnAttente, "commandes-web-mettre-en-attente",
                                                      """{"commande":3195408,"motif":"Pièce manquante"}""", "T", "A");
        Exiger(courseAttente.Code == 500 && Texte(courseAttente.Corps, "erreur").EndsWith(EcritureCommandesWeb.DejaEnAttente, StringComparison.Ordinal)
               && courseAttente.Attente.Length == 0 && await Ecrit() == ecritAvantCourse,
            $"mise en attente deja faite sur un autre poste : le serveur la refuse a la preparation (« Vérifier »), aucune carte, rien d'ecrit "
            + $"({courseAttente.Code} « {Texte(courseAttente.Corps, "erreur")} », cartes [{string.Join(", ", courseAttente.Attente)}])");
        var attente = await Agir("commandes-web-mettre-en-attente", """{"commande":3195408,"motif":"Pièce manquante"}""");
        var apresCarte = await Valeur("SELECT CONCAT(CMDWB_ETAT, '|', ISNULL(CMDWB_MOTIF, '-')) FROM v2.COMMANDE_WEB WHERE CMDWB_ID_CMDWB = 3195408");
        Exiger(attente.Code == 202 && Liste(attente.Corps, "lignes") is [_, "Motif : « Pièce manquante ».", OutilsJarvitelCommandesWeb.VerifiePar]
               && apresCarte == "A|-" && await Ecrit() == ecritAvantCourse,
            $"mettre en attente : la carte, verifiee par le serveur, et rien d'ecrit avant l'accord ({apresCarte} ; {attente.Corps})");
        PorteJarvitel.Decider(Texte(attente.Corps, "id"), true);
        var finAttente = await Fin(Texte(attente.Corps, "id"));
        Exiger(Texte(finAttente, "statut") == "execute"
               && await Valeur("SELECT CONCAT(CMDWB_ETAT, '|', CMDWB_MOTIF, '|', CMDWB_ID_UTLST) FROM v2.COMMANDE_WEB WHERE CMDWB_ID_CMDWB = 3195408") == $"T|Pièce manquante|{IdV2Agent}",
            $"mise en attente au nom de l'agent ({Texte(finAttente, "statut")} {Texte(finAttente, "erreur")})");
        var deuxFois = await Agir("commandes-web-mettre-en-attente", """{"commande":3195408}""");
        var sansMotif = await Agir("commandes-web-rejeter", """{"commande":3195408}""");
        var motifVide = await Agir("commandes-web-rejeter", """{"commande":3195408,"motif":"   "}""");
        Exiger(deuxFois.Code == 500 && Texte(deuxFois.Corps, "erreur").Contains("déjà en attente", StringComparison.Ordinal)
               && sansMotif.Code == 400 && motifVide.Code == 500 && Texte(motifVide.Corps, "erreur") == OutilsJarvitelCommandesWeb.MotifRejetRequis
               && PorteJarvitel.EnAttente().Length == 0,
            $"deja en attente, rejet sans motif ou motif vide : refuses avant toute carte ({deuxFois.Code}, {sansMotif.Code}, {motifVide.Code} « {Texte(motifVide.Corps, "erreur")} »)");
        // Le rejet : la commande VALIDEE entre-temps sur un autre poste, seul le serveur le sait ; puis le vrai rejet, verifie de meme.
        var ecritAvantRejet = await Ecrit();
        var courseRejet = await SeulLeServeurRefuse(RoutesTraitementCommandesWeb.Rejeter, "commandes-web-rejeter",
                                                    """{"commande":3195408,"motif":"Le dossier n'est pas de ce greffe."}""", "V", "T");
        Exiger(courseRejet.Code == 500 && Texte(courseRejet.Corps, "erreur").EndsWith(EcritureCommandesWeb.DejaTraitee, StringComparison.Ordinal)
               && courseRejet.Attente.Length == 0 && await Ecrit() == ecritAvantRejet,
            $"rejet d'une commande validee sur un autre poste : le serveur le refuse a la preparation (« Vérifier »), aucune carte, rien d'ecrit "
            + $"({courseRejet.Code} « {Texte(courseRejet.Corps, "erreur")} », cartes [{string.Join(", ", courseRejet.Attente)}])");
        var rejet = await Agir("commandes-web-rejeter", """{"commande":3195408,"motif":"Le dossier n'est pas de ce greffe."}""");
        Exiger(rejet.Code == 202 && Liste(rejet.Corps, "lignes") is [.., OutilsJarvitelCommandesWeb.VerifiePar] && await Ecrit() == ecritAvantRejet
               && await Valeur("SELECT CMDWB_ETAT FROM v2.COMMANDE_WEB WHERE CMDWB_ID_CMDWB = 3195408") == "T",
            $"rejeter : la carte, verifiee par le serveur, et rien d'ecrit ni envoye avant l'accord ({rejet.Corps})");
        PorteJarvitel.Decider(Texte(rejet.Corps, "id"), true);
        var finRejet = await Fin(Texte(rejet.Corps, "id"));
        Exiger(Texte(finRejet, "statut") == "execute"
               && Texte(Resultat(finRejet), "message").StartsWith("Commande IG-61218-J8 rejetée.", StringComparison.Ordinal)
               && await Valeur("SELECT CONCAT(CMDWB_ETAT, '|', CMDWB_MOTIF) FROM v2.COMMANDE_WEB WHERE CMDWB_ID_CMDWB = 3195408") == "R|Le dossier n'est pas de ce greffe.",
            $"rejet au nom de l'agent, le message du serveur (celui de l'ecran) rendu ({Texte(finRejet, "statut")} « {Texte(Resultat(finRejet), "message")}{Texte(finRejet, "erreur")} »)");
        Exiger(await Etats() == $"3195401=V/{IdV2Agent},3195402=V/{IdV2Agent},3195403=A/-,3195404=V/{IdV2Agent},3195405=A/-,3195406=T/-,3195408=R/{IdV2Agent}",
            $"a la fin : l'ambigue reste a traiter, la saisie au guichet et l'attente d'origine ne sont jamais touchees ({etatsAvant} -> {await Etats()})");
        // Les quatre ecritures confirmees (traiter, rattachement choisi, attente, rejet) sont dans la conversation, dans l'ordre ; les
        // demandes refusees avant toute carte (deja en attente, rejet sans motif) n'y sont pas.
        var toutes = Ecritures();
        Exiger(toutes.Length == 4 && toutes[0].Resultat == Texte(bilan, "resume") && toutes[2].Texte.StartsWith("Mettre en attente", StringComparison.Ordinal)
               && toutes[3].Resultat == Texte(Resultat(finRejet), "message") && toutes.Zip(toutes.Skip(1)).All(p => p.First.Instant <= p.Second.Instant),
            $"conversation {Fil} : les 4 écritures confirmées, dans l'ordre ([{string.Join(" ; ", toutes.Select(m => $"« {m.Texte} » → « {m.Resultat} »"))}])");
    }

    /// <summary>
    /// H. LE MEME GESTE A LA MAIN : Valider, par le client du pont (comme l'ecran : la preparation de l'automate puis
    /// EcranGenere.EnvoyerGesteAsync), sans la porte. Sa ligne du journal porte l'agent, sans mention Jarvitel ; un en-tete
    /// X-RigV3-Jarvitel illisible est ignore. Le journal lu par le serveur dit « (par Jarvitel) » des seules lignes de la porte.
    /// </summary>
    private static async Task AlaMainAsync(ClientServeur client, string connexion, Action<bool, string> Exiger, Func<string, Task<string>> Valeur,
                                           Func<string, Task<List<string>>> Lignes,
                                           Func<int, string, string, string, string?, string, bool, Task> commande)
    {
        // La regle du fil, partagee par la porte et le serveur : « conv- » et 1 a 12 chiffres ASCII, rien d'autre.
        string?[] lus = [.. new string?[] { Fil, " conv-7 ", "conv-", "conv-1234567890123", "conv-12,conv-13", "CONV-12", "conv-\u0661\u0662", "conv-12;x", null }
            .Select(RoutesIdentite.FilJarvitel)];
        Exiger(lus.SequenceEqual([Fil, "conv-7", null, null, null, null, null, null, null]),
            $"fil Jarvitel : « conv-<1 à 12 chiffres> » lisible, toute autre valeur ignorée ([{string.Join(", ", lus.Select(l => l ?? "null"))}])");

        async Task<ResultatGeste> ValiderAlaMain(int id, RattachementCommandeWeb[]? rattachements = null)
        {
            var preparees = await client.EnvoyerAsync<PreparationCommandesWeb, CommandesPreparees>(
                RoutesEcransMain.Pour(RoutesTraitementCommandesWeb.Preparer, Greffe), new PreparationCommandesWeb([id], rattachements));
            var c = preparees.Commandes.Single();
            if (c.Manque is not null || c.Valeurs is null) return new ResultatGeste(false, $"préparation de {id} : {c.Manque}");
            return await EcranGenere.EnvoyerGesteAsync(client, Greffe, RoutesEcransMain.Pour(RoutesTraitementCommandesWeb.Valider, Greffe),
                new GesteEcran(TypeGeste.Decider, [id.ToString(System.Globalization.CultureInfo.InvariantCulture)], c.Valeurs) { Nom = "Valider" });
        }

        var avant = (await Traces(Lignes)).Count;
        var main = await ValiderAlaMain(3195403, [new RattachementCommandeWeb(3195403, 3195003)]);
        // Un en-tete illisible (ici « ; » dans le fil) : la porte ne l'enverrait jamais, le serveur l'ignore s'il arrive.
        await commande(3195409, "IG", "IG-61218-J9", "A", "419500002", "BETA JARVITEL SARL", false);
        ResultatGeste illisible;
        using (ClientServeur.AuNomDeJarvitel("conv-3195;x")) illisible = await ValiderAlaMain(3195409);
        var idAgent = await Valeur($"SELECT Id FROM soc.Compte WHERE CompteWindows = '{Agent}'");
        var traces = (await Traces(Lignes)).Skip(avant).ToArray();
        Exiger(main.Fait && illisible.Fait
               && traces.SequenceEqual([$"3195403|{SessionAgent.NomAgent}|{idAgent}|-", $"3195409|{SessionAgent.NomAgent}|{idAgent}|-"]),
            $"le meme Valider a la main : l'agent, sans mention Jarvitel, meme avec un en-tete illisible "
            + $"({main.Message} / {illisible.Message} ; [{string.Join(" ; ", traces)}])");

        // Le journal tel que l'ecran « Journal des gestes » le lit : « Agent BANC (par Jarvitel) » pour les lignes de la porte seules.
        await using var cn = new SqlConnection(connexion);
        await cn.OpenAsync();
        var nom = SessionAgent.NomAgent!;
        var vue = await JournalGestes.LireAsync(cn, new Appelant(int.Parse(idAgent, System.Globalization.CultureInfo.InvariantCulture), Agent, nom,
                                                                 false, false, false), toutLeGreffe: true, null, null, null, null, CancellationToken.None);
        var ecran = vue.Lignes.Where(l => l.Ecran == EcritureCommandesWeb.Ecran).ToArray();
        var parJarvitel = ecran.Count(l => l.Qui == nom + JournalGestes.MentionJarvitel && l.Phrase.StartsWith(l.Qui + " ", StringComparison.Ordinal));
        var aLaMain = ecran.Count(l => l.Qui == nom && l.Phrase.StartsWith(nom + " a ", StringComparison.Ordinal));
        var marquees = await Valeur($"SELECT COUNT(*) FROM soc.Journal WHERE Ecran = '{EcritureCommandesWeb.Ecran}' AND Jarvitel = '{Fil}'");
        Exiger(parJarvitel.ToString(System.Globalization.CultureInfo.InvariantCulture) == marquees && parJarvitel >= 3 && aLaMain == 2
               && parJarvitel + aLaMain == ecran.Length,
            $"journal lu : « {nom}{JournalGestes.MentionJarvitel} » pour les {marquees} lignes de la porte, « {nom} » pour les 2 faites a la main "
            + $"([{string.Join(" ; ", ecran.Select(l => l.Phrase))}])");
    }
}
