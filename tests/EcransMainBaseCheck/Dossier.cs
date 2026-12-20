using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using RigV3.Base;
using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Socle.EcransMain;
using RigV3Desktop.Pont;

/// <summary>
/// Le banc d'UN DOSSIER RCS PAR SON NUMÉRO (Serveur/Socle/EcransMain/LectureDossier.cs, plan-000b8029, lot 3, 17/12/2026).
///
/// <see cref="JouerAsync"/> : une base à lui, chaque règle avec sa ligne retenue et sa jumelle écartée (le siège supprimé, l'inscrit
/// remplacé, l'établissement d'un autre ressort) ; puis la route et le pont.
///
/// <see cref="ComparerCopieAsync"/> : « EcransMainBaseCheck.exe dossier-copie [numéro...] », sur les données de développement de ce poste.
/// En face de ce que la page montre, un SELECT écrit à part sur la copie de RIG_DEV, aux tables de RIG v2. Les dossiers témoins du plan
/// sont montrés champ par champ ; puis 400 autres dossiers sont comparés sans être montrés. Sort 1 s'il y a un écart.
/// </summary>
internal sealed class BancDossier(Action<bool, string> exiger, string racine, string connexionCommune, ClientServeur client, HttpClient http, JsonSerializerOptions json, string agent)
{
    private const string Greffe = "9214", GreffeAbsent = "9299";

    private static async Task<SqlConnection> OuvrirAsync(string connexion)
    {
        var cn = new SqlConnection(connexion);
        await cn.OpenAsync();
        return cn;
    }

    private static async Task ExecuterAsync(SqlConnection cn, string sql, params (string Nom, object Valeur)[] p)
    {
        await using var cmd = new SqlCommand(sql, cn);
        foreach (var (nom, valeur) in p) cmd.Parameters.AddWithValue(nom, valeur);
        await cmd.ExecuteNonQueryAsync();
    }

    // Les tables de RIG v2 que la lecture touche, aux types de RIG_DEV, réduites à ses colonnes. Un libellé du Kbis (R_xxx_DEVELOPPE_EDIT, R_xxx_LIBELLE_1MAJ)
    // n'est pas celui de l'écran (R_xxx_LIBELLE_ECRAN) : les deux y sont, différents.
    private const string Tables = """
        CREATE TABLE v2.INSCRIT_PM (INSPM_ID_INSPM int NOT NULL PRIMARY KEY, INSPM_ID_DSRCS int NULL, INSPM_DENOMINATION_STATUT varchar(max) NULL,
            INSPM_DENOMINATION_USAGE varchar(max) NOT NULL, INSPM_SIGLE varchar(128) NULL, INSPM_NOM_COMMERCIAL varchar(2048) NULL, INSPM_FORME_JURIDIQUE_UTI varchar(10) NOT NULL,
            INSPM_ASSOCIE_UNIQUE bit NULL, INSPM_EXPIRATION_PM datetime NULL, INSPM_ABSENCE_DUREE bit NULL, INSPM_CODE_DUREE_SOCIETE varchar(5) NULL, INSPM_CLOTURE_STATUTAIRE varchar(4) NULL,
            INSPM_CARENCE_DIRI bit NULL, INSPM_ECO_SOCI_SOLI bit NULL, INSPM_SOCI_A_MISSION bit NULL);
        CREATE TABLE v2.INSCRIT_PP (INSPP_ID_INSPP int NOT NULL PRIMARY KEY, INSPP_ID_DSRCS int NULL, INSPP_ID_ADRBS int NULL, INSPP_CIVILITE varchar(7) NOT NULL,
            INSPP_PATRONYME varchar(70) NOT NULL, INSPP_PRENOMS_ETAT_CIVIL varchar(70) NOT NULL, INSPP_NOM_USAGE varchar(70) NULL, INSPP_PRENOM_USAGE varchar(70) NULL,
            INSPP_NOM_COMMERCIAL varchar(512) NULL, INSPP_DATE_NAISSANCE datetime NULL, INSPP_LIEU_NAISSANCE varchar(50) NULL, INSPP_DEPARTEMENT_NAISS varchar(3) NULL,
            INSPP_PAYS varchar(3) NULL, INSPP_NATIONALITE varchar(15) NULL, INSPP_PSEUDONYME varchar(35) NULL, INSPP_PRENOM_PSEUDO varchar(35) NULL, INSPP_DATE_NAISSANCE_NC varchar(4) NULL,
            INSPP_ARROND_NAISSANCE varchar(2) NULL, INSPP_FORAIN bit NULL, INSPP_CONJOINT_COLLABO bit NULL, INSPP_CONJOINT_SALARIE bit NULL);
        CREATE TABLE v2.ETABLISSEMENT (ETBLS_ID_ETBLS int NOT NULL PRIMARY KEY, ETBLS_ID_DSRCS int NULL, ETBLS_TYPE_ADRESSE varchar(10) NULL, ETBLS_NUM_ORDRE int NOT NULL,
            ETBLS_SUPPRIME bit NOT NULL, ETBLS_CODE_GREFFE varchar(4) NULL, ETBLS_ID_ADRBS int NULL, ETBLS_ID_ACTVT int NULL, ETBLS_DATE_DEBUT datetime NULL,
            ETBLS_NOM_COMMERCIAL varchar(2048) NULL, ETBLS_ENSEIGNE varchar(512) NULL, ETBLS_ORIGINE_FONDS varchar(5) NULL, ETBLS_MODE_EXPLOITATION varchar(5) NULL,
            ETBLS_NUM_INFOGREFFE smallint NULL, ETBLS_NIC varchar(5) NULL, ETBLS_STATUT_LOCAL varchar(1) NULL, ETBLS_DOMICILIATAIRE varchar(128) NULL, ETBLS_SIREN_DOMICI varchar(9) NULL,
            ETBLS_CODE_GREFFE_2 varchar(4) NULL, ETBLS_TEXTE_ORIGINE varchar(max) NULL, ETBLS_TEXTE_EXPLOITATION varchar(max) NULL, ETBLS_ID_MTFND int NULL, ETBLS_ID_LOI56 int NULL,
            ETBLS_ATTENTE_PIECE bit NULL, ETBLS_NOM_DOMAINE varchar(120) NULL, ETBLS_COMMERCIAL bit NULL, ETBLS_CATEGORIE_ETBLS_CFE varchar(5) NULL, ETBLS_ID_ACTRC_FIN int NULL,
            ETBLS_AMBULANT bit NULL, ETBLS_NUM_ETRANGER varchar(50) NULL, ETBLS_LIEU_ETRANGER varchar(256) NULL, ETBLS_CODE_REGISTRE_BRIS varchar(256) NULL);
        CREATE TABLE v2.ACTIVITE (ACTVT_ID_ACTVT int NOT NULL PRIMARY KEY, ACTVT_ID_DSRCS int NULL, ACTVT_ACTIVITE_DECLAREE varchar(max) NULL, ACTVT_DATE_DEBUT datetime NULL,
            ACTVT_CODE_NAF varchar(6) NULL, ACTVT_SUPPRIM_DATE_FIN datetime NULL, ACTVT_CODE_APE varchar(4) NULL, ACTVT_ACTIVITE_AMBULANTE bit NULL, ACTVT_SAISONNIERE bit NULL);
        CREATE TABLE v2.BRANCHE_ACTIVITE (BRACT_ID_ANACT int NOT NULL PRIMARY KEY, BRACT_ID_ETBLS int NULL, BRACT_NUM_ORDRE int NULL, BRACT_PARTIE_ACTIVITE varchar(1024) NULL, BRACT_ENSEIGNE varchar(128) NULL,
            BRACT_ACTIVITE_AMBULANTE bit NULL, BRACT_SAISONNIERE bit NULL, BRACT_DATE_DEBUT datetime NULL, BRACT_ATTENTE_PIECE bit NULL, BRACT_ORIGINE_FONDS varchar(5) NULL,
            BRACT_MODE_EXPLOITATION varchar(5) NULL, BRACT_SUPPRIME bit NOT NULL, BRACT_TYPE_ADRESSE varchar(10) NULL);
        CREATE TABLE v2.CAPITAL (CPTL_ID_CPTL int NOT NULL PRIMARY KEY, CPTL_ID_INSPM int NULL, CPTL_MONNAIE varchar(3) NULL, CPTL_MONTANT money NULL, CPTL_VARIABLE bit NULL,
            CPTL_DATE_EFFET datetime NULL, CPTL_MINIMUM_STATUTAIRE money NULL);
        CREATE TABLE v2.DIRIGEANT (DRGNT_ID_DRGNT int NOT NULL PRIMARY KEY, DRGNT_ID_DSRCS int NULL, DRGNT_ID_ADRBS int NULL, DRGNT_FONCTION_DIRIGEANT varchar(5) NULL, DRGNT_NUM_ORDRE int NULL,
            DRGNT_SUPPRIME bit NOT NULL, DRGNT_ADRESSE_OCCULTEE bit NULL);
        CREATE TABLE v2.DIRIGEANT_PP (DRGPP_ID_DRGPP int NOT NULL PRIMARY KEY, DRGPP_ID_DRGNT int NULL, DRGPP_ID_MTRMN int NULL, DRGPP_TYPE_CONJOINT varchar(1) NULL, DRGPP_PATRONYME varchar(70) NULL,
            DRGPP_PRENOMS_ETAT_CIVIL varchar(62) NULL, DRGPP_NOM_USAGE varchar(70) NULL, DRGPP_PSEUDONYME varchar(35) NULL, DRGPP_PRENOM_PSEUDO varchar(35) NULL, DRGPP_DATE_NAISSANCE datetime NULL,
            DRGPP_DATE_NAISSANCE_NC varchar(4) NULL, DRGPP_LIEU_NAISSANCE varchar(50) NULL, DRGPP_DEPARTEMENT_NAISS varchar(3) NULL, DRGPP_ARROND_NAISSANCE varchar(2) NULL, DRGPP_PAYS varchar(3) NULL,
            DRGPP_NATIONALITE varchar(15) NULL, DRGPP_ENGAGE_STE varchar(1) NULL, DRGPP_TEXTE_RPPP varchar(max) NULL);
        CREATE TABLE v2.DIRIGEANT_PM (DRGPM_ID_DRGPM int NOT NULL PRIMARY KEY, DRGPM_ID_DRGNT int NULL, DRGPM_DENOMINATION_USAGE varchar(max) NULL, DRGPM_SIGLE varchar(35) NULL,
            DRGPM_FORME_JURIDIQUE_UTI varchar(10) NULL, DRGPM_ASSOCIE_UNIQUE bit NULL, DRGPM_NUM_SIREN varchar(9) NULL, DRGPM_CODE_GREFFE varchar(4) NULL, DRGPM_TEXTE_RPPM varchar(max) NULL);
        CREATE TABLE v2.REPRESENTANT_PM (RPPM_ID_RPPM int NOT NULL PRIMARY KEY, RPPM_ID_DRGPM int NULL, RPPM_ID_ADRBS int NULL, RPPM_CIVILITE varchar(7) NULL, RPPM_PATRONYME varchar(70) NULL,
            RPPM_PRENOMS_ETAT_CIVIL varchar(70) NULL, RPPM_NOM_USAGE varchar(70) NULL, RPPM_NATIONALITE varchar(15) NULL, RPPM_DATE_NAISSANCE datetime NULL, RPPM_LIEU_NAISSANCE varchar(50) NULL,
            RPPM_DEPARTEMENT_NAISS varchar(3) NULL, RPPM_ARROND_NAISSANCE varchar(2) NULL, RPPM_PAYS varchar(3) NULL, RPPM_NUM_ORDRE int NULL, RPPM_SUPPRIME bit NOT NULL, RPPM_DENOMINATION varchar(max) NULL,
            RPPM_FORME_JURIDIQUE_UTI varchar(10) NULL, RPPM_NUM_SIREN varchar(9) NULL, RPPM_CODE_GREFFE varchar(4) NULL, RPPM_ADRESSE_OCCULTEE bit NULL);
        CREATE TABLE v2.SITUATION_MATRIMO (MTRMN_ID_MTRMN int NOT NULL PRIMARY KEY, MTRMN_ID_INSPP int NULL, MTRMN_ID_ADRBS int NULL, MTRMN_NOM_CONJOINT varchar(35) NULL, MTRMN_NOM_USAGE_CONJOINT varchar(35) NULL,
            MTRMN_PRENOMS_CONJOINT varchar(70) NULL, MTRMN_DATE_NAISSANCE datetime NULL, MTRMN_DATE_NAISSANCE_NC varchar(4) NULL, MTRMN_LIEU_NAISSANCE_CONJ varchar(50) NULL, MTRMN_DEPART_NAISS_CONJ varchar(3) NULL,
            MTRMN_ARROND_NAISS_CONJ varchar(2) NULL, MTRMN_PAYS_2 varchar(3) NULL, MTRMN_NATIONALITE varchar(15) NULL, MTRMN_ADRESSE_OCCULTEE bit NULL);
        CREATE TABLE v2.MUTATION_FONDS (MTFND_ID_MTFND int NOT NULL PRIMARY KEY, MTFND_ID_ANACT int NULL, MTFND_ID_ENTRG int NULL, MTFND_TEXTE_ACTE varchar(200) NULL, MTFND_JOURNAL_ANNONCES varchar(5) NULL,
            MTFND_DATE_JAL_1 datetime NULL, MTFND_LIEN_DATES_JAL varchar(2) NULL, MTFND_DATE_JAL_2 datetime NULL, MTFND_MONTANT money NULL);
        CREATE TABLE v2.LOI_1956 (LOI56_ID_LOI56 int NOT NULL PRIMARY KEY, LOI56_ID_ANACT int NULL, LOI56_ID_ENTRG int NULL, LOI56_TEXTE_ACTE varchar(200) NULL, LOI56_JOURNAL_ANNONCES varchar(5) NULL,
            LOI56_DATE_JAL_1 datetime NULL, LOI56_LIEN_DATES_JAL varchar(2) NULL, LOI56_DATE_JAL_2 datetime NULL, LOI56_DATE_EFFET datetime NULL, LOI56_DATE_EXPIRATION datetime NULL,
            LOI56_TACITE_RECONDUC bit NULL, LOI56_TEXTE_DEROGATION varchar(156) NULL);
        CREATE TABLE v2.ENTOURAGE (ENTRG_ID_ENTRG int NOT NULL PRIMARY KEY, ENTRG_ID_INSPM int NULL, ENTRG_ID_ETBLS int NULL, ENTRG_ID_ANACT int NULL, ENTRG_ROLE_ENTOURAGE varchar(5) NULL, ENTRG_NUM_ORDRE int NULL, ENTRG_CIVILITE varchar(7) NULL,
            ENTRG_PATRONYME varchar(70) NULL, ENTRG_PRENOMS varchar(70) NULL, ENTRG_NOM_USAGE varchar(70) NULL, ENTRG_DENOMINATION varchar(max) NULL, ENTRG_SIGLE varchar(35) NULL, ENTRG_CODE_GREFFE varchar(4) NULL,
            ENTRG_NUM_SIREN varchar(9) NULL, ENTRG_TEXTE_ENTOURAGE varchar(max) NULL, ENTRG_FORME_JURIDIQUE_UTI varchar(10) NULL, ENTRG_DATE_NAISSANCE datetime NULL, ENTRG_LIEU_NAISSANCE varchar(50) NULL,
            ENTRG_DEPARTEMENT_NAISS varchar(3) NULL, ENTRG_ARROND_NAISSANCE varchar(2) NULL, ENTRG_PAYS varchar(3) NULL, ENTRG_NATIONALITE varchar(15) NULL, ENTRG_SUPPRIME bit NOT NULL, ENTRG_ID_ADRBS int NULL,
            ENTRG_NUM_ETRANGER varchar(256) NULL, ENTRG_LIEU_ETRANGER varchar(256) NULL, ENTRG_CODE_REGISTRE_BRIS varchar(256) NULL);
        CREATE TABLE v2.ACTIVITE_CONDITIONS_EXERCICE (ACTCE_ID_ACTCE int NOT NULL PRIMARY KEY, ACTCE_ID_ETBLS int NULL, ACTCE_ID_ANACT int NULL, ACTCE_AUTORITE varchar(500) NULL, ACTCE_DATE_DELIVRANCE datetime NULL, ACTCE_DATE_ECHEANCE datetime NULL);
        CREATE TABLE v2.EVENEMENT_RCS (EVNRC_ID_EVNRC int NOT NULL PRIMARY KEY, EVNRC_ID_ACTRC int NULL, EVNRC_DATE_EFFET datetime NULL, EVNRC_TEXTE_EVENEMENT varchar(max) NULL);
        CREATE TABLE v2.HORS_RESSORT (HRRSS_ID_HRRSS int NOT NULL PRIMARY KEY, HRRSS_ID_DSRCS int NULL, HRRSS_NUM_ORDRE int NULL, HRRSS_CODE_GREFFE varchar(4) NULL, HRRSS_TYPE_RCS varchar(3) NULL, HRRSS_SUPPRIME bit NULL,
            HRRSS_ID_ADRBS int NULL, HRRSS_ACTIVITE varchar(255) NULL, HRRSS_NUM_ETRANGER varchar(50) NULL, HRRSS_LIEU_REGISTRE varchar(max) NULL, HRRSS_CODE_REGISTRE_BRIS varchar(256) NULL, HRRSS_PAYS varchar(3) NULL);
        CREATE TABLE v2.MENTION_OBSERVATION (MNTOB_ID_MNOBS int NOT NULL PRIMARY KEY, MNTOB_ID_DSRCS int NULL, MNTOB_ID_OBSRC int NULL, MNTOB_ID_OFFPC int NULL, MNTOB_ID_OFFAU int NULL, MNTOB_NUM_ORDRE smallint NULL,
            MNTOB_DIFFUSABLE bit NULL, MNTOB_DIFFUSABLE_HISTO bit NULL, MNTOB_DATE_MENTION datetime NULL, MNTOB_CODE_MENTION varchar(5) NULL, MNTOB_NUM_MENTION varchar(10) NULL);
        CREATE TABLE v2.OBSERVATION_RCS (OBSRC_ID_OBSRC int NOT NULL PRIMARY KEY, OBSRC_TEXTE_MENTION varchar(max) NULL);
        CREATE TABLE v2.OFFICE_PC (OFFPC_ID_OFFPC int NOT NULL PRIMARY KEY, OFFPC_TEXTE_MENTION varchar(max) NULL);
        CREATE TABLE v2.OFFICE_AUTRE (OFFAU_ID_OFFAU int NOT NULL PRIMARY KEY, OFFAU_TEXTE_MENTION varchar(max) NULL);
        CREATE TABLE v2.CODE_MENTION (R_CODEMENTIO_VALEUR varchar(5) NOT NULL PRIMARY KEY, R_CODEMENTIO_INFOGREFFE_AGREGE varchar(50) NULL);
        CREATE TABLE v2.NOMDOMAINE_PM (NODOMPM_ID_NODOMPM int NOT NULL PRIMARY KEY, NODOMPM_ID_INSPM int NULL, NODOMPM_NOMDOMAINE varchar(120) NULL, NODOMPM_ETAT varchar(8) NULL);
        CREATE TABLE v2.AFFECTATION_PATRIMOINE (AFFPA_ID_AFFPA int NOT NULL PRIMARY KEY, AFFPA_ID_DSRCS int NULL, AFFPA_NUM_ORDRE int NULL, AFFPA_DENOMINATION varchar(max) NULL, AFFPA_OBJET varchar(max) NULL,
            AFFPA_DATE_CLOTURE varchar(4) NULL, AFFPA_DATE_RENONCEMENT datetime NULL, AFFPA_DATE_DEPOT_INITIAL datetime NULL, AFFPA_ID_ADRBS int NULL);
        CREATE TABLE v2.EXERCICE (EXRCC_ID_EXRCC int NOT NULL PRIMARY KEY, EXRCC_ID_DSRCS int NULL, EXRCC_TYPE_EXERCICE varchar(1) NULL, EXRCC_DATE_CLOTURE datetime NULL);
        CREATE TABLE v2.FONCTION_DIRIGEANT (R_FONCTIONDI_VALEUR varchar(5) NOT NULL PRIMARY KEY, R_FONCTIONDI_INFOGREFFE varchar(15) NULL, R_FONCTIONDI_DEVELOPPE_EDIT varchar(100) NULL);
        CREATE TABLE v2.ENGAGE_STE (R_ENGAGE_STE_VALEUR varchar(1) NOT NULL PRIMARY KEY, R_ENGAGE_STE_INFOGREFFE varchar(15) NULL);
        CREATE TABLE v2.FORME_JURIDIQUE_UTI (R_FORMEJURID_VALEUR varchar(10) NOT NULL PRIMARY KEY, R_FORMEJURID_LIBELLE_ECRAN varchar(35) NULL, R_FORMEJURID_SIEGE_ETRANGER varchar(1) NULL,
            R_FORMEJURID_INFOGREFFE varchar(15) NULL, R_FORMEJURID_DEVELOPPE_EDIT varchar(100) NULL);
        CREATE TABLE v2.PAYS (R_PAYS_VALEUR varchar(3) NOT NULL PRIMARY KEY, R_PAYS_LIBELLE_ECRAN varchar(35) NULL, R_PAYS_INFOGREFFE varchar(15) NULL, R_PAYS_DEVELOPPE_EDIT varchar(70) NULL, R_PAYS_CEE bit NULL);
        CREATE TABLE v2.NATIONALITE (R_NATIONALIT_VALEUR varchar(15) NOT NULL PRIMARY KEY, R_NATIONALIT_INFOGREFFE varchar(15) NULL, R_NATIONALIT_LIBELLE_1MAJ varchar(250) NULL);
        CREATE TABLE v2.CIVILITE (R_CIVILITE_VALEUR varchar(7) NOT NULL PRIMARY KEY, R_CIVILITE_LIBELLE_ECRAN varchar(35) NULL, R_CIVILITE_TOUJOURS_PP bit NULL, R_CIVILITE_TOUJOURS_PM bit NULL);
        CREATE TABLE v2.DEPARTEMENT (R_DEPARTEMEN_VALEUR varchar(3) NOT NULL PRIMARY KEY);
        CREATE TABLE v2.MONNAIE (R_MONNAIE_VALEUR varchar(3) NOT NULL PRIMARY KEY, R_MONNAIE_INFOGREFFE varchar(15) NULL, R_MONNAIE_LIBELLE_1MAJ varchar(250) NULL);
        CREATE TABLE v2.CODE_DUREE_SOCIETE (R_CODEDUREES_VALEUR varchar(5) NOT NULL PRIMARY KEY, R_CODEDUREES_DEVELOPPE_EDIT varchar(70) NULL);
        CREATE TABLE v2.JOURNAL_ANNONCES (R_JOURNALANN_VALEUR varchar(5) NOT NULL PRIMARY KEY, R_JOURNALANN_DEVELOPPE_EDIT varchar(70) NULL);
        CREATE TABLE v2.ROLE_ENTOURAGE (R_ROLEENTOUR_VALEUR varchar(5) NOT NULL PRIMARY KEY, R_ROLEENTOUR_INFOGREFFE varchar(25) NULL, R_ROLEENTOUR_DEVELOPPE_EDIT varchar(255) NULL);
        CREATE TABLE v2.COMMUNE (R_COMMUNE_ID_COMMN int NOT NULL PRIMARY KEY, R_COMMUNE_COMMUNE varchar(50) NULL, R_COMMUNE_COMMUNE_MIN varchar(50) NULL, R_COMMUNE_DEPARTEMENT varchar(3) NULL,
            R_COMMUNE_CODE_POSTAL varchar(6) NULL, R_COMMUNE_CODE_PERIME bit NULL);
        CREATE TABLE v2.ORIGINE_FONDS (R_ORIGINEFON_VALEUR varchar(5) NOT NULL PRIMARY KEY, R_ORIGINEFON_INFOGREFFE varchar(15) NULL, R_ORIGINEFON_DEVELOPPE_EDIT varchar(256) NULL);
        CREATE TABLE v2.MODE_EXPLOITATION (R_MODEEXPLOI_VALEUR varchar(5) NOT NULL PRIMARY KEY, R_MODEEXPLOI_INFOGREFFE varchar(15) NULL, R_MODEEXPLOI_DEVELOPPE_EDIT varchar(70) NULL);
        CREATE TABLE v2.TYPE_VOIE (R_TYPEVOIE_VALEUR varchar(5) NOT NULL PRIMARY KEY, R_TYPEVOIE_LIBELLE_ECRAN varchar(35) NULL);
        CREATE TABLE v2.INFO_GREFFE (CODE_GREFFE varchar(4) NOT NULL PRIMARY KEY, CODE_GREFFE_POURADRESSE varchar(4) NULL);
        CREATE TABLE v2.CODE_GREFFE (R_CODEGREFFE_VALEUR varchar(4) NOT NULL PRIMARY KEY, R_CODEGREFFE_NOM_GREFFE varchar(100) NULL, R_CODEGREFFE_VILLE varchar(50) NULL,
            R_CODEGREFFE_NUM_VOIE varchar(10) NULL, R_CODEGREFFE_COMPLEMENT_NO varchar(5) NULL, R_CODEGREFFE_TYPE_VOIE varchar(5) NULL, R_CODEGREFFE_NOM_VOIE varchar(50) NULL,
            R_CODEGREFFE_BOITE_POSTALE varchar(7) NULL, R_CODEGREFFE_SUITE_ADRESSE varchar(50) NULL, R_CODEGREFFE_CODE_POSTAL varchar(10) NULL,
            R_CODEGREFFE_LOCALITE_POSTALE varchar(50) NULL, R_CODEGREFFE_CEDEX varchar(5) NULL, R_CODEGREFFE_INFOGREFFE varchar(15) NULL);
        """;

    // Les dossiers (même identifiant que leur entreprise) : 1 société au siège ici ; 2 personne physique ; 3 immatriculation secondaire, siège à
    // Lyon ; 4 radié, sans établissement ; 5 agent commercial ; 6 société étrangère ; 7 sans inscrit. Une jumelle écartée le dit sur sa ligne.
    private const string Lignes = """
        INSERT INTO v2.INFO_GREFFE VALUES ('9995', '9214');
        INSERT INTO v2.CODE_GREFFE VALUES
            ('9214', 'Greffe du Tribunal de Commerce du Banc', 'Le Banc', NULL, NULL, 'PL', 'du Palais - CS 1', NULL, NULL, '38019', 'LE BANC', '1', '9214'),
            ('6901', 'Greffe du Tribunal de Commerce de Lyon', 'Lyon', '44', NULL, 'R', 'de Bonnel', NULL, NULL, '69433', 'LYON', '.', '6901');
        INSERT INTO v2.TYPE_VOIE VALUES ('R', 'Rue'), ('PL', 'Place'), ('IMP', 'Impasse');
        INSERT INTO v2.PAYS VALUES ('FRA', 'France', 'FR', 'France', 1), ('DZA', 'Algérie', 'DZ', 'Algérie', 0), ('GBR', 'Royaume-Uni', 'GB', 'Royaume-Uni', 0);
        INSERT INTO v2.NATIONALITE VALUES ('DZA', 'DZ', 'Algérienne'), ('FRA', 'FR', 'Française');
        INSERT INTO v2.CIVILITE VALUES ('PM', 'Personne Morale', 0, 1), ('MME', 'Madame', 1, 0), ('MR', 'Monsieur', 1, 0);
        INSERT INTO v2.DEPARTEMENT VALUES ('38'), ('69');
        INSERT INTO v2.COMMUNE VALUES (1, 'GRENOBLE', 'Ancienne Grenoble', '38', '38000', 1), (2, 'GRENOBLE', 'Grenoble', '38', '38000', 0),   -- la commune périmée ne passe pas devant
            (3, 'SAINT MARTIN D HERES', 'Saint-Martin-d''Hères', '38', '38400', 0), (4, 'LYON', 'Lyon d''ailleurs', '42', '42000', 0), (5, 'LYON', 'Lyon', '69', '69002', 0);
        INSERT INTO v2.MONNAIE VALUES ('EUR', 'EUR', 'Euros');
        INSERT INTO v2.CODE_DUREE_SOCIETE VALUES ('IL', 'Durée illimitée'), ('ND', 'durée non déclarée');
        INSERT INTO v2.JOURNAL_ANNONCES VALUES ('AFF', 'Les Affiches du Banc');
        INSERT INTO v2.ROLE_ENTOURAGE VALUES ('PE', 'PRECEDENT_EXPLOIT', 'précédent exploitant'), ('LF', 'LOUEUR', 'loueur du fonds'), ('PPRO', 'PRECEDENT_PROPRIO', 'précédent propriétaire'),
            ('XX', 'IMPO', 'ne se transmet pas');
        INSERT INTO v2.ENGAGE_STE VALUES ('S', 'SEUL');
        INSERT INTO v2.FORME_JURIDIQUE_UTI VALUES ('AS', 'Sté par actions simplifiée', '0', 'SASh', 'Société par actions simplifiée'), ('DE', 'Sté de droit étranger', '1', 'SDEh', 'Société de droit étranger'),
            ('PP', 'Personne Physique', '0', NULL, NULL), ('SA', 'Sté anonyme', '0', 'SAh', 'Société anonyme'), ('RL', 'Sarl', '0', 'SARLh', 'Société à responsabilité limitée');
        INSERT INTO v2.ORIGINE_FONDS VALUES ('C', 'CRE', 'Création'), ('A', 'ACH', 'Achat');
        INSERT INTO v2.MODE_EXPLOITATION VALUES ('D', 'EXPL_DIR', 'Exploitation directe'), ('L', 'LOC_GER', 'Location-gérance');
        INSERT INTO v2.FONCTION_DIRIGEANT VALUES ('PRPM', 'PREh', 'président'), ('ADM', 'ADMh', 'administrateur'), ('DG', 'DIRGENh', 'directeur général'), ('CCT', 'CACTITh', 'commissaire aux comptes titulaire');
        INSERT INTO v2.CODE_MENTION VALUES ('CAP', 'CAPITAL'), ('RJ', 'JUDICIAIRE'), ('DIV', NULL);
        SET IDENTITY_INSERT rec.Adresse ON;
        INSERT INTO rec.Adresse (Id, NumeroVoie, ComplementNumero, TypeVoie, NomVoie, CodePostal, Localite, Pays, EtatInfo, BoitePostale, SuiteAdresse, Cedex, PreAdresse) VALUES
            (1, '3', 'bis', 'R', 'Blanc Fontaine', '38000', 'GRENOBLE', 'FRA', '1', NULL, NULL, NULL, NULL),
            (2, '9', NULL, 'R', 'Aimé Requet', '38000', 'GRENOBLE', 'FRA', '1', NULL, NULL, NULL, NULL),
            (3, '1', NULL, 'PL', 'Bellecour', '69002', 'LYON', 'FRA', '1', '12', 'Bâtiment B', '.', 'Chez Durand'),
            (4, '10', NULL, NULL, 'Downing Street', 'SW1A', 'LONDON', 'GBR', '1', NULL, NULL, NULL, NULL),
            (5, '99', NULL, 'R', 'du mauvais choix', '38000', 'GRENOBLE', 'FRA', '1', NULL, NULL, NULL, NULL),
            (6, '13', NULL, 'IMP', 'du Secret', '38000', 'GRENOBLE', 'FRA', '1', NULL, NULL, NULL, NULL),   -- occultée : jamais dans une réponse
            (7, '55', NULL, 'R', 'de la Mogne', '38400', 'ST MARTIN D''HERES', 'FRA', '1', NULL, NULL, NULL, NULL);
        SET IDENTITY_INSERT rec.Adresse OFF;
        SET IDENTITY_INSERT rec.Entreprise ON;
        INSERT INTO rec.Entreprise (Id, Siren, Civilite, Denomination, Patronyme, Prenom, FormeJuridique, EtatInfo, FicheSommaire) VALUES
            (1, '908738420', 'PM', 'ANCIEN NOM', NULL, NULL, 'AS', 'C', 0), (2, '107492001', 'MME', 'HADDAD Lina', 'HADDAD', 'Lina', 'PP', 'C', 0),
            (3, '392000111', 'PM', 'SECONDAIRE', NULL, NULL, 'AS', 'C', 0), (4, '439000222', 'PM', 'RADIEE', NULL, NULL, 'AS', 'C', 0),
            (5, '500000005', 'MR', 'AGENT Paul', 'AGENT', 'Paul', 'PP', 'C', 0), (6, '600000006', 'PM', 'LIMITED', NULL, NULL, 'DE', 'C', 0),
            (7, '', 'PM', 'SANS INSCRIT', NULL, NULL, NULL, 'C', 0);
        SET IDENTITY_INSERT rec.Entreprise OFF;
        SET IDENTITY_INSERT rec.DossierRcs ON;
        INSERT INTO rec.DossierRcs (Id, IdEntreprise, TypeRcs, NumeroGestion, Siren, DateImmatriculation, NumeroAnterieur, DateCessation, DateRadiation, MotifImmatriculation,
            ProvisoirementSans, CompteurMaj, DateMaj, EtatDossier, EtatInfo, InscritRegistreMetiers, ModificationInterne, SirenProvisoire, Accre, AutoEntrepreneur, Eirl,
            AutoEntrepreneurRegularise)
            SELECT Id, Id, CASE Id WHEN 2 THEN 'A1' WHEN 3 THEN 'B2' WHEN 5 THEN 'AC' ELSE 'B1' END,
                   CASE Id WHEN 2 THEN '2026A00002' WHEN 5 THEN '2015AC0005' ELSE '2022B0000' + CONVERT(varchar, Id) END, Siren, DATEADD(day, Id, '20220102'),
                   CASE Id WHEN 1 THEN '2019B00712' END, CASE Id WHEN 4 THEN '20240630' END, CASE Id WHEN 4 THEN '20250701' END, 'C', 0, 0, '20260507', '1', 'C', 0, 0, 0, 0, 0, 0, 0
            FROM rec.Entreprise;
        SET IDENTITY_INSERT rec.DossierRcs OFF;
        UPDATE rec.DossierRcs SET Euid = 'FR9214.908738420', DatePremiereImmatriculation = '20150601' WHERE Id = 1;
        INSERT INTO v2.INSCRIT_PM (INSPM_ID_INSPM, INSPM_ID_DSRCS, INSPM_DENOMINATION_USAGE, INSPM_SIGLE, INSPM_FORME_JURIDIQUE_UTI) VALUES
            (10, 1, 'NOM REMPLACE', 'OLD', 'AS'),   -- écarté : remplacé par 11, plus récent
            (11, 1, 'ZEIT', 'ZT', 'SA'), (13, 3, 'SECONDAIRE', NULL, 'AS'), (14, 4, 'RADIEE', NULL, 'AS'), (16, 6, 'LIMITED', NULL, 'DE');
        UPDATE v2.INSCRIT_PM SET INSPM_ASSOCIE_UNIQUE = 1, INSPM_EXPIRATION_PM = '21210103', INSPM_ABSENCE_DUREE = 0, INSPM_CLOTURE_STATUTAIRE = '3006', INSPM_ECO_SOCI_SOLI = 1 WHERE INSPM_ID_INSPM = 11;
        UPDATE v2.INSCRIT_PM SET INSPM_CODE_DUREE_SOCIETE = 'IL', INSPM_CLOTURE_STATUTAIRE = '3112' WHERE INSPM_ID_INSPM = 14;
        INSERT INTO v2.INSCRIT_PP (INSPP_ID_INSPP, INSPP_ID_DSRCS, INSPP_ID_ADRBS, INSPP_CIVILITE, INSPP_PATRONYME, INSPP_PRENOMS_ETAT_CIVIL, INSPP_NOM_USAGE, INSPP_PRENOM_USAGE, INSPP_NOM_COMMERCIAL,
            INSPP_DATE_NAISSANCE, INSPP_LIEU_NAISSANCE, INSPP_DEPARTEMENT_NAISS, INSPP_PAYS, INSPP_NATIONALITE) VALUES
            (20, 2, 5, 'MME', 'BENALI', 'Lina Sarah', 'HADDAD', 'Lina', 'Chez Lina', '19900412', 'ORAN', NULL, 'DZA', 'DZA'),
            (25, 5, 2, 'MR', 'AGENT', 'Paul', NULL, NULL, NULL, NULL, 'GRENOBLE', '38', 'FRA', NULL),
            (21, 1, 5, 'MR', 'FANTOME', 'Dossier', NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL);   -- écarté : la personne morale du dossier 1 prime
        INSERT INTO v2.ACTIVITE (ACTVT_ID_ACTVT, ACTVT_ID_DSRCS, ACTVT_ACTIVITE_DECLAREE, ACTVT_CODE_NAF, ACTVT_SAISONNIERE) VALUES
            (30, 1, 'pâtisserie et salon de thé', '1071D', 0), (31, NULL, 'Pâtisserie', '1071D', 1), (32, NULL, 'Livraison de repas', '5320Z', 0), (33, 2, NULL, '5320Z', 0);
        INSERT INTO v2.ETABLISSEMENT (ETBLS_ID_ETBLS, ETBLS_ID_DSRCS, ETBLS_TYPE_ADRESSE, ETBLS_NUM_ORDRE, ETBLS_SUPPRIME, ETBLS_CODE_GREFFE, ETBLS_ID_ADRBS, ETBLS_ID_ACTVT,
            ETBLS_DATE_DEBUT, ETBLS_NOM_COMMERCIAL, ETBLS_ENSEIGNE, ETBLS_ORIGINE_FONDS, ETBLS_MODE_EXPLOITATION, ETBLS_NUM_INFOGREFFE) VALUES
            (40, 1, 'SPM', 1, 1, '9214', 5, NULL, NULL, NULL, NULL, NULL, NULL, 1),           -- écarté : siège supprimé, remplacé sous le même numéro Infogreffe
            (41, 1, 'SPM', 1, 0, '9214', 1, NULL, NULL, NULL, NULL, NULL, NULL, 1),
            (42, 1, 'EC', 1, 0, '9214', 7, NULL, '20240101', NULL, 'ZEIT GARE', 'A', 'D', 3),   -- complémentaire, après le principal
            (43, 1, 'EPM', 2, 0, NULL, 1, 31, '20220103', 'Zeit pâtisserie', 'ZEIT', 'C', 'D', 2),
            (44, 1, 'EPM', 1, 0, '6901', 5, NULL, NULL, 'Ailleurs', NULL, NULL, NULL, 4),     -- dans le ressort d'un autre greffe : une immatriculation, pas une adresse
            (39, 1, 'ASM', 1, 1, '6901', 3, NULL, NULL, NULL, NULL, NULL, NULL, 5),          -- l'ancien siège, à Lyon : le transfert
            (45, 2, 'EPP', 1, 0, '9214', 2, 32, '20260720', NULL, NULL, 'C', 'D', 1),
            (46, 3, 'HRM', 1, 0, '6901', 3, NULL, NULL, NULL, NULL, NULL, NULL, 1), (47, 3, 'ESM', 1, 0, '9214', 2, NULL, '20100101', NULL, NULL, NULL, NULL, 2),
            (48, 5, 'APA', 1, 0, '9214', 2, NULL, NULL, NULL, NULL, NULL, NULL, 1), (49, 6, 'SPM', 1, 0, '9999', 4, NULL, NULL, NULL, NULL, NULL, NULL, 1),
            (50, 6, 'EPM', 1, 0, '9214', 2, NULL, NULL, NULL, NULL, NULL, NULL, 2);
        UPDATE v2.ETABLISSEMENT SET ETBLS_ID_ACTRC_FIN = 900 WHERE ETBLS_ID_ETBLS = 39;
        UPDATE v2.ETABLISSEMENT SET ETBLS_ID_MTFND = 80 WHERE ETBLS_ID_ETBLS = 42;
        INSERT INTO v2.EVENEMENT_RCS VALUES (901, 900, '20210101', 'Autre chose'), (902, 900, '20211215', 'Transfert du siège');
        INSERT INTO v2.MUTATION_FONDS (MTFND_ID_MTFND, MTFND_TEXTE_ACTE, MTFND_JOURNAL_ANNONCES, MTFND_DATE_JAL_1, MTFND_LIEN_DATES_JAL, MTFND_DATE_JAL_2, MTFND_MONTANT) VALUES
            (80, NULL, 'AFF', '20231201', 'RE', '20231208', 50000), (81, 'mutation sans montant', 'AFF', '20231201', NULL, NULL, -1);
        INSERT INTO v2.ENTOURAGE (ENTRG_ID_ENTRG, ENTRG_ID_ETBLS, ENTRG_ROLE_ENTOURAGE, ENTRG_NUM_ORDRE, ENTRG_CIVILITE, ENTRG_DENOMINATION, ENTRG_NUM_SIREN, ENTRG_FORME_JURIDIQUE_UTI, ENTRG_SUPPRIME) VALUES
            (90, 42, 'PE', 1, 'PM', 'ANCIEN BOULANGER', '111222333', 'RL', 0), (91, 42, 'PE', 2, 'PM', 'PARTI', NULL, NULL, 1),   -- écarté : supprimé
            (92, 42, 'PPRO', 3, 'PM', 'PROPRIETAIRE', NULL, NULL, 0), (93, 42, 'XX', 4, 'PM', 'NE SE TRANSMET PAS', NULL, NULL, 0);
        INSERT INTO v2.CAPITAL VALUES (60, 11, 'EUR', 1000, 0, NULL, NULL);
        INSERT INTO v2.EXERCICE VALUES (61, 1, '1', '20230630'), (62, 1, '2', '20240630');
        -- Les dirigeants, lus dans l'ordre de RIG v2 (1 à 5) et non dans celui de leur saisie ; le sixième est supprimé.
        INSERT INTO v2.DIRIGEANT (DRGNT_ID_DRGNT, DRGNT_ID_DSRCS, DRGNT_ID_ADRBS, DRGNT_FONCTION_DIRIGEANT, DRGNT_NUM_ORDRE, DRGNT_SUPPRIME, DRGNT_ADRESSE_OCCULTEE) VALUES
            (70, 1, 7, 'CCT', 5, 0, 0), (71, 1, 2, 'PRPM', 1, 0, 0), (72, 1, 7, 'ADM', 2, 0, 0), (73, 1, 6, 'DG', 3, 0, 1), (74, 1, 2, 'ADM', 4, 0, NULL), (75, 1, 5, 'DG', 100006, 1, 0);
        INSERT INTO v2.DIRIGEANT_PP (DRGPP_ID_DRGPP, DRGPP_ID_DRGNT, DRGPP_PATRONYME, DRGPP_PRENOMS_ETAT_CIVIL, DRGPP_NOM_USAGE, DRGPP_DATE_NAISSANCE, DRGPP_LIEU_NAISSANCE, DRGPP_DEPARTEMENT_NAISS,
            DRGPP_PAYS, DRGPP_NATIONALITE, DRGPP_ENGAGE_STE, DRGPP_ID_MTRMN, DRGPP_TYPE_CONJOINT) VALUES
            (701, 71, 'DELAUNAY', 'Andréa', 'DELAUNAY', '19850312', 'GRENOBLE', '38', 'FRA', 'FRA', 'S', NULL, NULL), (703, 73, 'DISCRET', 'Luc', 'PRUDENT', '19800102', 'LYON', '69', 'FRA', 'FRA', NULL, 63, 'C'),
            (705, 75, 'PARTI', 'Ancien', NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL);
        INSERT INTO v2.DIRIGEANT_PM VALUES (702, 72, 'HOLDING DU BANC', 'HB', 'RL', 1, '980950646', '9214', 'texte de complément'), (704, 74, 'SANS NUMERO', NULL, 'RL', 0, '', NULL, NULL),
            (700, 70, 'LES COMPTES JUSTES', NULL, 'SA', 0, '443997325', '6901', NULL);
        INSERT INTO v2.REPRESENTANT_PM (RPPM_ID_RPPM, RPPM_ID_DRGPM, RPPM_ID_ADRBS, RPPM_CIVILITE, RPPM_PATRONYME, RPPM_PRENOMS_ETAT_CIVIL, RPPM_NOM_USAGE, RPPM_NATIONALITE, RPPM_NUM_ORDRE, RPPM_SUPPRIME, RPPM_ADRESSE_OCCULTEE) VALUES
            (710, 702, 6, 'MME', 'CACHEE', 'Rose', NULL, 'FRA', 1, 0, 1), (711, 702, 5, 'MR', 'SUPPRIME', 'Jean', NULL, NULL, 2, 1, 0);
        -- Le conjoint du dirigeant occulté, au même domicile, sans être marqué lui-même.
        INSERT INTO v2.SITUATION_MATRIMO (MTRMN_ID_MTRMN, MTRMN_ID_ADRBS, MTRMN_NOM_CONJOINT, MTRMN_PRENOMS_CONJOINT, MTRMN_ADRESSE_OCCULTEE) VALUES (63, 6, 'EPOUSE', 'Nora', 0);
        INSERT INTO v2.HORS_RESSORT (HRRSS_ID_HRRSS, HRRSS_ID_DSRCS, HRRSS_NUM_ORDRE, HRRSS_CODE_GREFFE, HRRSS_TYPE_RCS, HRRSS_SUPPRIME) VALUES (95, 1, 1, '6901', 'B2', 0), (96, 1, 2, '6901', 'B2', 1), (97, 1, 3, '6901', NULL, 0);
        INSERT INTO v2.OBSERVATION_RCS VALUES (1, 'Non révélable.'), (2, 'Première ligne.' + CHAR(13) + CHAR(10) + '- Seconde ligne.'), (3, 'Réduction du capital.'), (4, 'Jamais transmise.');
        INSERT INTO v2.OFFICE_PC VALUES (5, 'Jugement du tribunal.');
        INSERT INTO v2.MENTION_OBSERVATION VALUES (1, 1, 1, NULL, NULL, 1, 0, 1, '20220103', 'DIV', 'F22/000094'), (2, 1, 2, NULL, NULL, 2, 1, 1, '20230405', 'DIV', 'F23/000012'),
            (3, 1, 3, NULL, NULL, 3, 1, 1, '20240506', 'CAP', 'F24/000001'), (4, 1, 4, NULL, NULL, 4, 0, 0, '20240506', 'DIV', 'F24/000002'), (5, 1, NULL, 5, NULL, 5, 1, 0, '20250607', 'RJ', NULL);
        """;

    public async Task JouerAsync()
    {
        await using var b = await BaseJetable.CreerAsync("EcrMainDossier");
        await Migrateur.AppliquerAsync(b.Connexion, Path.Combine(racine, "Base", "migrations"));
        await using var cn = await OuvrirAsync(b.Connexion);
        await ExecuterAsync(cn, Tables);
        await ExecuterAsync(cn, Lignes);
        Task<DossierLu?> Lire(string numero) => LectureDossier.LireAsync(cn, Greffe, numero, CancellationToken.None);

        var zeit = (await Lire("2022 b 00001"))!;
        exiger(zeit is { Id: 1, Numero: "2022B00001", Siren: "908738420", Designation: "ZEIT", Physique: false, Registre: { Code: "RCS", Secondaire: false } },
            $"dossier : trouvé par son numéro espacé, au nom de son inscrit le plus récent ({zeit.Numero} {zeit.Designation})");
        exiger(zeit.Identite == new IdentiteDossierLue("Sté anonyme", "ZT", "", "Personne Morale", "3 bis Rue Blanc Fontaine 38000 GRENOBLE", "2019B00712",
                                                       new DateTime(2022, 1, 3), null, null, new DateTime(2026, 5, 7)),
            $"dossier : l'identité d'une société est celle de son siège vivant, la voie en toutes lettres ({zeit.Identite})");
        exiger(zeit.Registre.Greffe == new GreffeLu("Greffe du Tribunal de Commerce du Banc", "Le Banc", "Place du Palais - CS 1 38019 LE BANC CEDEX 1"),
            $"dossier : le greffe en tête est celui de la base ({zeit.Registre.Greffe})");

        // ---- L'extrait entier, ligne par ligne : ce que RIG v2 imprimerait de ces tables, rien de plus.
        string[] Extraites(DossierLu d) => [.. d.Extrait.SelectMany(r => r.Lignes.Where(l => l.Genre != "saut")
            .Select(l => l.Genre == "filet" ? "----" : $"{(l.Gras ? "*" : "")}{(l.Retrait ? ">" : "")}{l.Genre switch { "" => l.Titre + " = ", "suite" => "... ", _ => "" }}{l.Libelle}").Prepend("## " + r.Titre))];
        void Extrait(DossierLu d, string quoi, params string[] attendues)
        {
            var lues = Extraites(d);
            var i = lues.Zip(attendues).TakeWhile(p => p.First == p.Second).Count();
            exiger(lues.SequenceEqual(attendues), $"extrait {quoi} : {lues.Length} lignes" + (i == lues.Length && i == attendues.Length ? "" : $" ; ligne {i + 1} : « {lues.ElementAtOrDefault(i)} » au lieu de « {attendues.ElementAtOrDefault(i)} »"));
        }
        const string Confidentiel = "Confidentialité des informations relatives à l’adresse personnelle en application de l’article R. 123-54-1 du code de commerce";
        Extrait(zeit, "d'une société, dirigeants vivants dans l'ordre de RIG v2, adresses occultées tues",
            "## IDENTIFICATION DE LA PERSONNE MORALE", "Immatriculation au RCS, numéro = 908 738 420 R.C.S. Le Banc", "Date d'immatriculation = 03/01/2022",
            "Transfert du = R.C.S. de Lyon en date du 15/12/2021", "Date d'immatriculation d'origine = 01/06/2015", "*Dénomination ou raison sociale = ZEIT", "Sigle = ZT",
            "Forme juridique = Société anonyme (Société à associé unique)", "... Entreprise de l'économie sociale et solidaire", "Capital social = 1 000,00 Euros",
            "- Mention n° F24/000001 du 06/05/2024 = Réduction du capital.", "Numéro d’identification Européen - EUID = FR9214.908738420", "Adresse du siège = 3 bis Rue Blanc Fontaine 38000 Grenoble",
            "Activités principales = Pâtisserie et salon de thé", "Durée de la personne morale = Jusqu'au 03/01/2121",
            "Date de clôture de l'exercice social = 30 juin",
            "## GESTION, DIRECTION, ADMINISTRATION, CONTROLE, ASSOCIES OU MEMBRES",
            "*Président", ">Nom, prénoms = DELAUNAY Andréa", ">Date et lieu de naissance = Le 12/03/1985 à Grenoble (38)", ">Nationalité = Française", ">Domicile personnel = 9 Rue Aimé Requet 38000 Grenoble",
            ">Ayant pouvoir d'engager seul la société", "----",
            "*Administrateur", ">Dénomination = HOLDING DU BANC", ">Forme juridique = Société à responsabilité limitée (Société à associé unique)", ">Adresse = 55 Rue de la Mogne 38400 Saint-Martin-d'Hères",
            ">Immatriculation au RCS, numéro = 980 950 646 RCS Le Banc", ">Représentant permanent", ">Nom, prénoms = CACHEE Rose", ">Nationalité = Française", ">Domicile personnel = " + Confidentiel,
            "... texte de complément", "----",
            "*Directeur général", ">Nom, prénoms = DISCRET Luc", ">Nom d'usage = PRUDENT", ">Date et lieu de naissance = Le 02/01/1980 à Lyon (69)", ">Nationalité = Française", ">Domicile personnel = " + Confidentiel, "----",
            "*Administrateur", ">Dénomination = SANS NUMERO", ">Forme juridique = Société à responsabilité limitée", ">Adresse = 9 Rue Aimé Requet 38000 Grenoble", "----",
            "*Commissaire aux comptes titulaire", ">Dénomination = LES COMPTES JUSTES", ">Forme juridique = Société anonyme", ">Adresse = 55 Rue de la Mogne 38400 Saint-Martin-d'Hères",
            ">Immatriculation au RCS, numéro = 443 997 325 RCS Lyon",
            "## IDENTIFICATION DU CONJOINT, DE LA PERSONNE LIEE PAR UN PACTE CIVIL DE SOLIDARITE OU VIVANT EN CONCUBINAGE AVEC LE GERANT ASSOCIE UNIQUE OU GERANT ASSOCIE MAJORITAIRE, QUI EXERCE UNE ACTIVITE PROFESSIONNELLE REGULIERE DANS L'ENTREPRISE",
            "Nom, prénoms = EPOUSE Nora",
            "## RENSEIGNEMENTS RELATIFS A L'ACTIVITE ET A L'ETABLISSEMENT PRINCIPAL", "Adresse de l'établissement = 3 bis Rue Blanc Fontaine 38000 Grenoble", "Nom commercial = Zeit pâtisserie", "Enseigne = ZEIT",
            "Activité(s) exercée(s) = Pâtisserie", "Type d'activité = Activité Saisonnière", "Date de commencement d'activité = 03/01/2022",
            "Origine du fonds ou de l'activité = Création", "Mode d'exploitation = Exploitation directe",
            "## RENSEIGNEMENTS RELATIFS A L'AUTRE ETABLISSEMENT DANS LE RESSORT", "Adresse de l'établissement = 55 Rue de la Mogne 38400 Saint-Martin-d'Hères", "Enseigne = ZEIT GARE",
            "Date de commencement d'activité = 01/01/2024", "Origine du fonds ou de l'activité = Achat", "précédent exploitant", "Dénomination = ANCIEN BOULANGER", "Numéro unique d'identification = 111 222 333",
            "Nom du journal d'annonces légales = Les Affiches du Banc", "Date de parution = 01/12/2023 rectifié le 08/12/2023", "Mode d'exploitation = Exploitation directe",
            "## IMMATRICULATIONS HORS RESSORT", "R.C.S. Lyon = Etablissement principal", "R.C.S. Lyon",
            "## MENTIONS DES DECISIONS INTERVENUES DANS DES PROCEDURES DE SAUVEGARDE, DE REDRESSEMENT JUDICIAIRE, DE LIQUIDATION JUDICIAIRE, DE REGLEMENT JUDICIAIRE OU DE LIQUIDATION DES BIENS",
            "- Mention du 07/06/2025 = Jugement du tribunal.",
            "## OBSERVATIONS ET RENSEIGNEMENTS COMPLEMENTAIRES", "- Mention n° F23/000012 du 05/04/2023 = Première ligne.", "... Seconde ligne.");

        var lina = (await Lire("2026A00002"))!;
        exiger(lina is { Designation: "HADDAD Lina", Physique: true, Identite: { Civilite: "Madame", NomCommercial: "Chez Lina", Adresse: "9 Rue Aimé Requet 38000 GRENOBLE", FormeJuridique: "Personne Physique" } },
            $"personne physique : désignée par son nom d'usage, à l'adresse de son établissement et non de son domicile ({lina.Designation}, {lina.Identite.Adresse})");
        Extrait(lina, "d'une personne physique", "## IDENTIFICATION DE LA PERSONNE PHYSIQUE", "Immatriculation au RCS, numéro = 107 492 001 R.C.S. Le Banc", "Date d'immatriculation = 04/01/2022",
            "*Nom, prénoms = BENALI Lina Sarah", "Nom d'usage = HADDAD", "Date et lieu de naissance = Le 12/04/1990 à Oran (Algérie)", "Nationalité = Algérienne",
            "Domicile personnel = 99 Rue du mauvais choix 38000 Grenoble",
            "## RENSEIGNEMENTS RELATIFS A L'ACTIVITE ET A L'ETABLISSEMENT PRINCIPAL", "Adresse de l'établissement = 9 Rue Aimé Requet 38000 Grenoble", "Activité(s) exercée(s) = Livraison de repas",
            "Date de commencement d'activité = 20/07/2026", "Origine du fonds ou de l'activité = Création", "Mode d'exploitation = Exploitation directe");

        var secondaire = (await Lire("2022B00003"))!;
        exiger(secondaire is { Registre.Secondaire: true, Registre.Greffe.Ville: "Le Banc", Identite.Adresse: "9 Rue Aimé Requet 38000 GRENOBLE" }, "immatriculation secondaire : l'adresse de l'établissement d'ici");
        Extrait(secondaire, "d'une immatriculation secondaire : la ville du greffe du siège", "## IDENTIFICATION DE LA PERSONNE MORALE", "Immatriculation au RCS, numéro = 392 000 111 R.C.S. Lyon",
            "*Dénomination ou raison sociale = SECONDAIRE", "Forme juridique = Société par actions simplifiée", "Adresse du siège = Chez Durand 1 Place Bellecour BP 12 Bâtiment B 69002 Lyon Cedex",
            "Numéro d’identification Européen - EUID = FR6901.392000111", "## RENSEIGNEMENTS RELATIFS A L'ACTIVITE ET A L'ETABLISSEMENT PRINCIPAL", "Date d'immatriculation = 05/01/2022",
            "Adresse de l'établissement = 9 Rue Aimé Requet 38000 Grenoble", "Date de commencement d'activité = 01/01/2010");
        var radiee = (await Lire("2022B00004"))!;
        exiger(radiee.Identite is { Adresse: "", Cessation: not null } && radiee.Identite.Radiation == new DateTime(2025, 7, 1), "dossier radié, sans établissement : sa date, une adresse vide");
        Extrait(radiee, "d'un dossier radié", "## IDENTIFICATION DE LA PERSONNE MORALE", "Immatriculation au RCS, numéro = 439 000 222 R.C.S. Le Banc", "Date d'immatriculation = 06/01/2022",
            "Immatriculation radiée le = 01/07/2025", "*Dénomination ou raison sociale = RADIEE", "Forme juridique = Société par actions simplifiée", "Durée de la personne morale = Durée illimitée",
            "Date de clôture de l'exercice social = 31 décembre", "## RENSEIGNEMENTS RELATIFS A L'ACTIVITE ET A L'ETABLISSEMENT PRINCIPAL", "Sans activité à compter du = 30/06/2024",
            "## RADIATION", "Date de radiation = 01/07/2025", "Date de cessation totale de l'activité = 30/06/2024");
        var agentCommercial = (await Lire("2015AC0005"))!;
        exiger(agentCommercial is { Designation: "AGENT Paul", Registre.Code: "RSAC" } && agentCommercial.Identite.Adresse.StartsWith("9 Rue", StringComparison.Ordinal), "agent commercial : son registre, son adresse professionnelle");
        Extrait(agentCommercial, "d'un agent commercial", "## IDENTIFICATION DE LA PERSONNE PHYSIQUE", "Immatriculation au RSAC, numéro = 500 000 005 R.S.A.C. Le Banc", "Date d'immatriculation = 07/01/2022",
            "*Nom, prénoms = AGENT Paul", "Lieu de naissance = Grenoble (38)", "Domicile personnel = 9 Rue Aimé Requet 38000 Grenoble", "## RENSEIGNEMENTS RELATIFS A L'ACTIVITE",
            "Adresse professionnelle = 9 Rue Aimé Requet 38000 Grenoble");
        var etrangere = (await Lire("2022B00006"))!;
        exiger(etrangere.Identite.Adresse == "9 Rue Aimé Requet 38000 GRENOBLE" && Extraites(etrangere).Contains("Adresse du siège = 10 Downing Street SW1A London (Royaume-Uni)")
               && etrangere.Extrait.Any(r => r.Titre.EndsWith("AU PREMIER ETABLISSEMENT IMMATRICULE EN FRANCE", StringComparison.Ordinal)),
            $"société au siège étranger : l'établissement d'ici au bandeau, Londres au siège de l'extrait ({etrangere.Identite.Adresse})");
        exiger(await Lire("2022B00007") is { Designation: "SANS INSCRIT", Siren: "", Identite: { FormeJuridique: "", Adresse: "" }, Physique: false, Extrait: not null },
            "dossier sans inscrit : le nom de la fiche d'entreprise, le reste vide");
        exiger(await Lire("2026B09999") is null && await Lire("2023RJ0021") is null, "un numéro que la base n'a pas : aucun dossier");

        // ---- La route et le pont, au nom d'un agent admis.
        var serveur = new SqlConnectionStringBuilder(b.Connexion);
        await using (var commune = await OuvrirAsync(connexionCommune))
            await ExecuterAsync(commune, """
                INSERT INTO soc.Greffe (CodeGreffe, Nom, Serveur, BaseV2, BaseV3, EstBeta, EstOutreMer, Fuseau, ModifiePar, ModifieLe)
                VALUES (@g, 'DOSSIERS', @s, 'AUCUNE', @b, 0, 0, 'Romance Standard Time', 'banc', SYSDATETIME());
                """, ("@g", Greffe), ("@s", serveur.DataSource), ("@b", serveur.InitialCatalog));
        await ExecuterAsync(cn, """
            INSERT INTO soc.Service (CodeGreffe, Abrege, Nom) VALUES (@g, 'DOSSIERS', N'Dossiers');
            INSERT INTO soc.Role (Nom, Libelle) VALUES ('BANC', 'Banc des dossiers');
            INSERT INTO soc.Compte (IdV2, CompteWindows, Nom, Prenom, Abrege, Civilite, CodeGreffe, IdService, Desactive)
            SELECT 1, @a, 'BANC', 'Dossiers', 'BANCDOSS', 'M.', @g, Id, 0 FROM soc.Service;
            INSERT INTO soc.Compte (IdV2, CompteWindows, Nom, Prenom, Abrege, Civilite, CodeGreffe, IdService, Desactive)
            SELECT 2, 'banc.direction', 'BANC', 'Validation', 'DIRTEST', 'M.', @g, Id, 0 FROM soc.Service;
            INSERT INTO soc.CompteRole (IdCompte, Role) SELECT Id, 'BANC' FROM soc.Compte;
            INSERT INTO soc.Fonction (Code, Libelle, TypeV2) VALUES ('VDOSSIER','Dossier','DLL'), ('XBCORRI','Correction PM','DLL');
            INSERT INTO soc.CompteFonction (IdCompte,Fonction,Origine)
            SELECT Id,'VDOSSIER','ancien' FROM soc.Compte
            UNION ALL SELECT Id,'XBCORRI','ancien' FROM soc.Compte WHERE IdV2=2;
            CREATE TABLE v2.DEMANDE (DMND_ID_DSRCS int, DMND_EN_COURS bit, DMND_ETAT_DEMANDE varchar(1));
            """, ("@g", Greffe), ("@a", agent));
        var parRoute = (await http.GetFromJsonAsync<DossierDemande>(RoutesDossier.Pour(Greffe, "2022 B 00001"), json))!.Dossier;
        exiger(parRoute is { Designation: "ZEIT" } && parRoute.Identite == zeit.Identite && parRoute.Registre == zeit.Registre && Extraites(parRoute).SequenceEqual(Extraites(zeit)), "route d'un dossier : ce que lit la lecture, sous le greffe de l'adresse");
        // Une adresse occultée : celle du dirigeant, de son conjoint au même domicile et du représentant permanent. Témoin : celle d'un dirigeant qui n'a rien demandé.
        var reponse = await http.GetStringAsync(RoutesDossier.Pour(Greffe, "2022B00001"));
        exiger(!reponse.Contains("Secret", StringComparison.OrdinalIgnoreCase) && reponse.Contains("de la Mogne", StringComparison.Ordinal) && reponse.Contains("DISCRET", StringComparison.Ordinal) && reponse.Contains("CACHEE", StringComparison.Ordinal),
            "route : les dirigeants à l'adresse occultée y sont nommés, leur adresse nulle part dans la réponse du serveur");
        exiger((await http.GetFromJsonAsync<DossierDemande>(RoutesDossier.Pour(Greffe, "2026B09999"), json))!.Dossier is null, "route : un numéro inconnu n'est pas une panne, la réponse le dit");
        exiger((await http.GetAsync(RoutesDossier.Pour(GreffeAbsent, "2022B00001"))).StatusCode == HttpStatusCode.NotFound, "route : greffe absent -> 404, sans repli");
        exiger(await LectureEcransMain.LireAsync(client, Greffe, "ce dossier", (s, g) => s.LireAsync<DossierDemande>(RoutesDossier.Pour(g, "2026A00002"))) is { DuServeur: true, Valeur.Dossier.Designation: "HADDAD Lina" },
            "pont : la même lecture par le client de l'application");
        // La page elle-même, de son numéro à son extrait.
        var etatAvant = Environment.GetEnvironmentVariable("RIGV3_ETAT");
        var etat = Path.Combine(Path.GetTempPath(), "rigv3-dossierbase-" + Guid.NewGuid().ToString("N") + ".json");
        Environment.SetEnvironmentVariable("RIGV3_ETAT", etat);
        try
        {
            await using var page = new SessionPlanTravail(null, null) { BaseDuGreffe = () => (client, Greffe) };
            page.Initialiser();
            page.Agir("ouvrirNumero", JsonSerializer.SerializeToElement("2022B00001"));
            await page.LectureDuDossier;
            var v = page.Vue().Dossier;
            exiger(v is { Objet: "ZEIT", Avis: null, Fiche: not null, Bandeau: null, Pieces: 1 } && v.Apercu?.Apercu?.Kbis is { GreffeLibelle: "Greffe du Tribunal de Commerce du Banc", VilleRcs: "Le Banc" } k
                   && k.Sections.SelectMany(s => s.Lignes).Any(l => l is { Titre: "Adresse du siège", Libelle: "3 bis Rue Blanc Fontaine 38000 Grenoble" }),
                $"la page, par la route et la base : {v?.Numero} {v?.Objet}, l'extrait au greffe de sa base, ses informations lues {v?.Avis?.Texte}");

            // Le vrai branchement de la page : ni accès direct à une session de démonstration ni délégué de test.
            var session = v!.Fiche!.Session;
            var brouillon = await FicheInformationsDossier.AgirAsync(session, "demanderModification", JsonSerializer.SerializeToElement<object?>(null));
            var champ = Array.FindIndex(RigV3Desktop.InformationsDossier.Sections[0].Champs, c => c.Colonne == "PROVISOIREMENT_SANS");
            await FicheInformationsDossier.AgirAsync(session, "saisir", JsonSerializer.SerializeToElement(new { s = 0, c = champ, valeur = "Oui" }));
            var envoi = await FicheInformationsDossier.AgirAsync(session, "envoyerDemande", JsonSerializer.SerializeToElement<object?>(null));
            var relu = await client.LireAsync<InformationsDossierDemande>(RoutesInformationsDossier.Pour(Greffe, "2022B00001"));
            exiger(brouillon.Verrou is { EnEdition: true } && envoi.Verrou is { EnAttente: true, Demande.Destinataire: "banc.direction" }
                && relu.Circuit?.Attente?.Id == envoi.Verrou.Demande.Id
                && relu.Informations!.Blocs.Single(b => b.Table == "DOSSIER_RCS").Lignes.Single().Valeurs["PROVISOIREMENT_SANS"] == "Non",
                "page dossier : demande du pont retrouvée au serveur, KBIS inchangé");
        }
        finally
        {
            Environment.SetEnvironmentVariable("RIGV3_ETAT", etatAvant);
            File.Delete(etat);
        }
    }

    // ================= Face à la copie de RIG_DEV =================

    private sealed record DonneesDev(string Serveur, string Copie, string BaseV3, string Commune, string Greffe);

    /// <summary>Les dossiers témoins du plan, puis ce que la copie a d'autre : radiés (société, personne physique), immatriculation secondaire.</summary>
    private static readonly string[] Temoins = ["2022B00004", "2026A00932", "2022B00003", "2014B01417", "1990B00687", "2001B01015", "1994A00994", "1997B00271"];

    // Écrit à part de la lecture, sur les tables de RIG v2 : le siège vivant d'une société de type 1, sinon le premier établissement du ressort.
    private const string RequeteV2 = """
        SELECT s.DSSRC_NUM_GESTION AS Numero, ISNULL(s.DSSRC_SIREN, '') AS Siren,
               CASE WHEN pm.INSPM_ID_INSPM IS NOT NULL THEN pm.INSPM_DENOMINATION_USAGE
                    WHEN pp.INSPP_ID_INSPP IS NOT NULL THEN CONCAT(ISNULL(NULLIF(pp.INSPP_NOM_USAGE, ''), pp.INSPP_PATRONYME), ' ', ISNULL(NULLIF(pp.INSPP_PRENOM_USAGE, ''), pp.INSPP_PRENOMS_ETAT_CIVIL))
                    ELSE e.ENTRP_DESIGNATION END AS Nom,
               ISNULL((SELECT f.R_FORMEJURID_LIBELLE_ECRAN FROM dbo.FORME_JURIDIQUE_UTI AS f WHERE f.R_FORMEJURID_VALEUR = ISNULL(pm.INSPM_FORME_JURIDIQUE_UTI, e.ENTRP_FORME_JURIDIQUE_UTI)), '') AS Forme,
               ISNULL(CASE WHEN pm.INSPM_ID_INSPM IS NOT NULL AND s.DSSRC_TYPE_RCS LIKE '_1' AND ISNULL(fj.R_FORMEJURID_SIEGE_ETRANGER, '0') = '0' THEN siege.Adresse ELSE premier.Adresse END, '') AS Adresse,
               CONVERT(varchar(10), s.DSSRC_DATE_IMMAT, 103) AS Immatriculation, ISNULL(CONVERT(varchar(10), s.DSSRC_DATE_RADIATION, 103), '') AS Radiation
        FROM dbo.DOSSIER_RCS AS s
        LEFT JOIN dbo.ENTREPRISE AS e ON e.ENTRP_ID_RPRTR = s.DSSRC_ID_RPRTR
        OUTER APPLY (SELECT TOP (1) * FROM dbo.INSCRIT_PM AS p WHERE p.INSPM_ID_DSRCS = s.DSSRC_ID_DSRCS ORDER BY p.INSPM_ID_INSPM DESC) AS pm
        OUTER APPLY (SELECT TOP (1) * FROM dbo.INSCRIT_PP AS p WHERE p.INSPP_ID_DSRCS = s.DSSRC_ID_DSRCS ORDER BY p.INSPP_ID_INSPP DESC) AS pp
        LEFT JOIN dbo.FORME_JURIDIQUE_UTI AS fj ON fj.R_FORMEJURID_VALEUR = pm.INSPM_FORME_JURIDIQUE_UTI
        OUTER APPLY (SELECT TOP (1) ad.Adresse FROM dbo.ETABLISSEMENT AS x OUTER APPLY (/*adresse*/) AS ad
                     WHERE x.ETBLS_ID_DSRCS = s.DSSRC_ID_DSRCS AND x.ETBLS_SUPPRIME = 0 AND x.ETBLS_TYPE_ADRESSE IN ('SPM', 'HRM') AND pm.INSPM_ID_INSPM IS NOT NULL
                     ORDER BY x.ETBLS_ID_ETBLS) AS siege
        OUTER APPLY (SELECT TOP (1) ad.Adresse FROM dbo.ETABLISSEMENT AS x OUTER APPLY (/*adresse*/) AS ad
                     WHERE x.ETBLS_ID_DSRCS = s.DSSRC_ID_DSRCS AND x.ETBLS_SUPPRIME = 0 AND x.ETBLS_TYPE_ADRESSE IN ('EPP', 'EPM', 'ESM', 'APA', 'EC', 'SPM')
                           AND (x.ETBLS_CODE_GREFFE IS NULL OR x.ETBLS_CODE_GREFFE = (SELECT CODE_GREFFE_POURADRESSE FROM dbo.INFO_GREFFE))
                     ORDER BY CASE WHEN x.ETBLS_TYPE_ADRESSE IN ('EPP', 'EPM', 'ESM', 'APA') THEN 1 WHEN x.ETBLS_TYPE_ADRESSE = 'EC' THEN 2 ELSE 3 END, x.ETBLS_NUM_ORDRE, x.ETBLS_ID_ETBLS) AS premier
        WHERE s.DSSRC_NUM_GESTION = @numero
        """;

    internal const string AdresseV2 = """
        SELECT CONCAT_WS(' ', NULLIF(a.ADRBS_PRE_ADRESSE, ''), NULLIF(a.ADRBS_NUM_VOIE, ''), NULLIF(a.ADRBS_COMPLEMENT_NO, ''), NULLIF(v.R_TYPEVOIE_LIBELLE_ECRAN, ''), NULLIF(a.ADRBS_NOM_VOIE, ''),
                      'BP ' + NULLIF(a.ADRBS_BOITE_POSTALE, ''), NULLIF(a.ADRBS_SUITE_ADRESSE, ''), NULLIF(a.ADRBS_CODE_POSTAL, ''), NULLIF(a.ADRBS_LOCALITE_POSTALE, ''),
                      'CEDEX' + CASE WHEN a.ADRBS_CEDEX = '.' THEN '' ELSE ' ' + NULLIF(a.ADRBS_CEDEX, '') END,
                      CASE WHEN ISNULL(a.ADRBS_PAYS, '') NOT IN ('', 'FRA') THEN (SELECT p.R_PAYS_LIBELLE_ECRAN FROM dbo.PAYS AS p WHERE p.R_PAYS_VALEUR = a.ADRBS_PAYS) END) AS Adresse
        FROM dbo.ADRESSE_BASE AS a LEFT JOIN dbo.TYPE_VOIE AS v ON v.R_TYPEVOIE_VALEUR = a.ADRBS_TYPE_VOIE WHERE a.ADRBS_ID_ADRBS = x.ETBLS_ID_ADRBS
        """;

    private static readonly string[] Champs = ["Siren", "Nom", "Forme", "Adresse", "Immatriculation", "Radiation"];

    /// <summary>Les blancs doubles de la saisie ne sont pas un écart : l'écran n'en montre qu'un.</summary>
    private static string Serre(string texte) => string.Join(' ', texte.Split(' ', StringSplitOptions.RemoveEmptyEntries));

    /// <param name="numeros">Les dossiers à montrer ; aucun : les témoins.</param>
    public static async Task<int> ComparerCopieAsync(string[] numeros)
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        var d = JsonSerializer.Deserialize<DonneesDev>(
            await File.ReadAllTextAsync(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RigV3", "donnees-dev.json")), new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        string Connexion(string nomBase) => new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs()) { DataSource = d.Serveur, InitialCatalog = nomBase }.ConnectionString;
        await using var copie = await OuvrirAsync(Connexion(d.Copie));
        await using var v3 = await OuvrirAsync(Connexion(d.BaseV3));

        async Task<Dictionary<string, string>?> EnV2(string numero)
        {
            await using var cmd = new SqlCommand(RequeteV2.Replace("/*adresse*/", AdresseV2, StringComparison.Ordinal), copie) { CommandTimeout = 60 };
            cmd.Parameters.AddWithValue("@numero", numero);
            await using var r = await cmd.ExecuteReaderAsync();
            return await r.ReadAsync() ? Champs.ToDictionary(c => c, c => Serre(Convert.ToString(r[c], CultureInfo.InvariantCulture)!)) : null;
        }
        // Le bandeau de la page. L'extrait, lui, se compare rubrique par rubrique à celui de RIG v2 : mode « kbis-v2 ».
        async Task<Dictionary<string, string>?> EnV3(string numero)
        {
            if (await LectureDossier.LireAsync(v3, d.Greffe, numero, CancellationToken.None) is not { } x) return null;
            static string Jour(DateTime? jour) => jour?.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) ?? "";
            var lus = new Dictionary<string, string>
            {
                ["Siren"] = x.Siren, ["Nom"] = x.Designation, ["Forme"] = x.Identite.FormeJuridique, ["Adresse"] = x.Identite.Adresse,
                ["Immatriculation"] = Jour(x.Identite.Immatriculation), ["Radiation"] = Jour(x.Identite.Radiation),
            };
            return lus.ToDictionary(p => p.Key, p => Serre(p.Value));
        }

        var ecarts = 0;
        Console.WriteLine($"Greffe {d.Greffe}. RIG v2 : {d.Copie}. La page : {d.BaseV3}.\n\n| Dossier | Champ | SELECT RIG v2 sur la copie | La page de RIG V3 | |\n|---|---|---|---|---|");
        foreach (var numero in numeros.Length > 0 ? numeros : Temoins)
        {
            var (v2, lu) = (await EnV2(numero), await EnV3(numero));
            if (v2 is null || lu is null) { ecarts++; Console.WriteLine($"| {numero} | | {(v2 is null ? "absent" : "présent")} | {(lu is null ? "absent" : "présent")} | ÉCART |"); continue; }
            foreach (var c in Champs)
            {
                if (v2[c] != lu[c]) ecarts++;
                if (v2[c].Length + lu[c].Length > 0) Console.WriteLine($"| {numero} | {c} | {v2[c]} | {lu[c]} | {(v2[c] == lu[c] ? "égal" : "ÉCART")} |");
            }
        }

        // D'autres dossiers : ceux qui ont un établissement dans la copie d'abord, puis un échantillon des autres.
        var autres = new List<string>();
        await using (var cmd = new SqlCommand("""
            SELECT TOP (400) s.DSSRC_NUM_GESTION FROM dbo.DOSSIER_RCS AS s
            ORDER BY CASE WHEN EXISTS (SELECT 1 FROM dbo.ETABLISSEMENT AS x WHERE x.ETBLS_ID_DSRCS = s.DSSRC_ID_DSRCS) THEN 0 ELSE 1 END, s.DSSRC_ID_DSRCS % 101, s.DSSRC_ID_DSRCS
            """, copie))
        await using (var r = await cmd.ExecuteReaderAsync()) while (await r.ReadAsync()) autres.Add(r.GetString(0));
        var fautifs = new List<string>();
        foreach (var numero in autres)
        {
            var (v2, lu) = (await EnV2(numero), await EnV3(numero));
            if (v2 is null || lu is null) fautifs.Add($"{numero} : absent d'un côté");
            else fautifs.AddRange(Champs.Where(c => v2[c] != lu[c]).Select(c => $"{numero} {c} : « {v2[c]} » / « {lu[c]} »"));
        }
        Console.WriteLine($"\n{autres.Count} autres dossiers comparés sur {Champs.Length} champs : {(fautifs.Count == 0 ? "aucun écart." : $"{fautifs.Count} ÉCART(S) : {string.Join(" ; ", fautifs.Take(12))}")}");
        return ecarts + fautifs.Count == 0 ? 0 : 1;
    }
}
