-- REC-001 : les tables des BASES COMMUNES de l'ancien RIG, transferees TELLES QUELLES dans la base V3 du greffe
-- (carnet\recopie.json, REC-001 « Transferer chaque base de l'ancien RIG en une nuit, telle qu'elle est »). Lot 3 du plan
-- « Copie de dev de RIG v3 enrichie » (plan-a07e514f, 29/11/2026).
--
-- Pourquoi : sept ecrans lisent en RIG v2 des tables qui ne sont PAS dans la base du greffe (RIG_<GREFFE>), donc ni dans la
-- copie V2 -> V3 (schema v2, REC-001_transfert.sql) ni dans la copie de dev (Outils\Anonymisation\Copie.cs, CreerModulesAsync) :
--   COMMUN_RIG          REQUETE, REQUETE_CRITERE         Requetes metier      (Requete.cs:107-160, Common.CodeGreffeBaseCommmunRig)
--                       BORNE_LOG, BORNE_LOG_PARAMETRE   Bornes d'accueil     (OPE_BORNE_LOG.cs:25, [COMMUN_RIG].[dbo].[BORNE_LOG_PARAMETRE])
--                       NEWS_RIG, NEWS_RIG_GREFFE        Actualites           (NewsRig.cs:216-229, RigGreffe.CodeGreffeCommon)
--                       PAPERCUT                         File d'impression    (OPE_VUE_GLOBALE.cs:162, [COMMUN_RIG].[dbo].[PAPERCUT])
--                       CONTROLE_VIDIGED(_EN_COURS)      Controle des scans   (OPE_RESULTATS.cs:62, Common.CodeGreffeBaseCommmunRig)
--   service d'impression TRAVAIL_IMPRESSION               Suivi d'impression   (TravailImpressionBD.cs:256, RigGreffe.CodeGreffeCommon :
--                                                                               la meme base que COMMUN_RIG par defaut, Common.cs:116)
--   base WIKI           WIKI_ARTICLE, _CATEGORIE, _FILE,  Aide du greffe       (RigGreffe.cs:44, CodeGreffeWiki_Exploit = « WIKI »)
--                       WIKI_CATEGORIE, WIKI_DOMAINE
--
-- Ou : le schema « commun » de CHAQUE base V3 (toutes les migrations se jouent partout, SOC-008 CA02). La base du greffe est la
-- seule que lisent les lecteurs des ecrans (ILecteurEcran recoit la base du greffe, Serveur\Socle\EcransGeneres\LecteurEcran.cs)
-- et la seule ou les bancs posent leurs jeux (tests\EcransGeneresBaseCheck\Jeux). Un schema a part, et non v2 : v2 porte ce que le
-- TRANSFERT de la base du greffe a ecrit (tests\RecopieTransfertCheck exige « 0 tables v2 » avant transfert) ; commun porte ce que
-- la REPRISE DES BASES COMMUNES ecrit (Serveur\Recopie\RepriseCommune.cs), depuis les bases designees par reglage.
--
-- Comment : noms de tables et de colonnes de la V2, types, tailles, NULL et valeurs par defaut des classes generees de RIG v2
-- (« Champs X de type T NULL/NOT NULL dans la BD (Default : v) ») :
--   D:\RigApplication\Source\Outils\DLL\RigTools\SQL\COMMON\{REQUETE,REQUETE_CRITERE,BORNE_LOG,BORNE_LOG_PARAMETRE,NEWS_RIG,
--     NEWS_RIG_GREFFE,PAPERCUT,TRAVAIL_IMPRESSION}.cs ; ...\RigBaseGreffe\GREFFE\CONTROLE_VIDIGED(_EN_COURS).cs ;
--   ...\RigBaseWiki\WIKI\WIKI_{ARTICLE,ARTICLE_CATEGORIE,ARTICLE_FILE,CATEGORIE,DOMAINE}.cs.
-- Chaque table a sa cle (ChampsID de la classe, IDENTITY : HaveAutoIdentity) ; la reprise garde les identifiants de la V2
-- (SqlBulkCopy KeepIdentity). Ni cle etrangere ni declencheur, comme la copie telle quelle (CopieTelleQuelle.cs, point 1) : un lien
-- casse de la V2 est garde tel quel. Le banc tests\RepriseCommuneCheck compare ces colonnes aux classes de la V2, une par une.
--
-- NON REPRIS (nomme) : la table UTILISATEUR de la base WIKI (le nom de l'auteur d'un article, SectionSearchResults.cs:629) --
-- des noms d'agents du support, hors de la liste du plan ; WART_ID_UTLST est garde. IMPRIMANTE_WINDOWS (COMMUN_RIG), par
-- laquelle la V2 borne la file PaperCut aux imprimantes du greffe (OPE_RECHERCHE.cs:30) : hors de la liste du plan.

IF SCHEMA_ID(N'commun') IS NULL EXEC (N'CREATE SCHEMA [commun]');
GO

CREATE TABLE commun.REQUETE (
    REQ_ID_REQ              int             IDENTITY(1, 1) NOT NULL CONSTRAINT PK_commun_REQUETE PRIMARY KEY,
    REQ_CODE_GREFFE         varchar(400)    NULL,
    REQ_NOM                 varchar(128)    NOT NULL,
    REQ_DOMAINE             varchar(20)     NULL,
    REQ_SQL                 varchar(max)    NOT NULL,
    REQ_DESCRIPTION         varchar(1024)   NULL,
    REQ_DESACTIVEE          bit             NOT NULL CONSTRAINT DF_commun_REQUETE_DESACTIVEE DEFAULT (0),
    REQ_DATE_CREATION       datetime        NOT NULL,
    REQ_USER_CREATION       varchar(40)     NULL
);

CREATE TABLE commun.REQUETE_CRITERE (
    REQCRIT_ID_REQCRIT      int             IDENTITY(1, 1) NOT NULL CONSTRAINT PK_commun_REQUETE_CRITERE PRIMARY KEY,
    REQCRIT_REQUETE_ID      int             NOT NULL,
    REQCRIT_NOM             varchar(40)     NOT NULL,
    REQCRIT_LIBELLE         varchar(40)     NOT NULL,
    REQCRIT_TYPE_DATA       varchar(20)     NOT NULL,
    REQCRIT_DEFAULT_VALUE   varchar(64)     NULL,
    REQCRIT_DESCRIPTION     varchar(1024)   NULL,
    REQCRIT_NUM_ORDRE       int             NOT NULL
);

CREATE TABLE commun.BORNE_LOG (
    BRNLG_ID                int             IDENTITY(1, 1) NOT NULL CONSTRAINT PK_commun_BORNE_LOG PRIMARY KEY,
    BRNLG_FONCTION          varchar(50)     NULL,
    BRNLG_CODE_GREFFE       varchar(5)      NULL,
    BRNLG_DATE_CREATION     datetime        NULL
);

CREATE TABLE commun.BORNE_LOG_PARAMETRE (
    BRNLP_ID                int             IDENTITY(1, 1) NOT NULL CONSTRAINT PK_commun_BORNE_LOG_PARAMETRE PRIMARY KEY,
    BRNLP_BORNE_LOG_ID      int             NOT NULL,
    BRNLP_NOM_PARAMETRE     varchar(20)     NULL,
    BRNLP_VALEUR_PARAMETRE  varchar(8000)   NULL,
    BRNLP_DATE_CREATION     datetime        NULL CONSTRAINT DF_commun_BORNE_LOG_PARAMETRE_DATE DEFAULT (GETDATE())
);

CREATE TABLE commun.NEWS_RIG (
    NEWSR_ID_NEWS_RIG       int             IDENTITY(1, 1) NOT NULL CONSTRAINT PK_commun_NEWS_RIG PRIMARY KEY,
    NEWSR_ID_NEWS_ORIGINE   int             NULL,
    NEWSR_ORIGINE_NEWS      varchar(10)     NOT NULL,
    NEWSR_TYPE_NEWS         varchar(20)     NULL,
    NEWSR_DATE_CREATION     datetime        NOT NULL,
    NEWSR_NOM_AUTEUR_CREATION varchar(40)   NOT NULL,
    NEWSR_DATE_DEBUT        datetime        NOT NULL,
    NEWSR_DATE_FIN          datetime        NULL,
    NEWSR_ACTIF             bit             NOT NULL CONSTRAINT DF_commun_NEWS_RIG_ACTIF DEFAULT (1),
    NEWSR_TITRE             varchar(150)    NULL,
    NEWSR_DESCRIPTION       varchar(max)    NULL,
    NEWSR_LIEN              varchar(250)    NULL,
    NEWSR_OBSOLETE          bit             NOT NULL CONSTRAINT DF_commun_NEWS_RIG_OBSOLETE DEFAULT (0),
    NEWSR_CODE_GREFFE       varchar(4)      NULL,
    NEWSR_SERVICES_GREFFE   varchar(64)     NULL
);

CREATE TABLE commun.NEWS_RIG_GREFFE (
    NEWSR_ID_NEWSR          int             IDENTITY(1, 1) NOT NULL CONSTRAINT PK_commun_NEWS_RIG_GREFFE PRIMARY KEY,
    NEWSR_ID_NWSRG          int             NOT NULL,
    NEWSR_CODE_GREFFE       varchar(20)     NOT NULL
);

CREATE TABLE commun.TRAVAIL_IMPRESSION (
    TRVIMPR_ID              int             IDENTITY(1, 1) NOT NULL CONSTRAINT PK_commun_TRAVAIL_IMPRESSION PRIMARY KEY,
    TRVIMPR_DESCRIPTION_LOT varchar(max)    NULL,
    TRVIMPR_NOM_IMPRIMANTE  varchar(32)     NOT NULL,
    TRVIMPR_DATE_SOUMISSION datetime        NOT NULL,
    TRVIMPR_DATE_DEBUT_ETAPE datetime       NULL,
    TRVIMPR_DATE_FIN        datetime        NULL,
    TRVIMPR_STATUS          varchar(32)     NOT NULL,
    TRVIMPR_NB_FICHIERS     int             NOT NULL,
    TRVIMPR_NB_FICHIERS_RECUPERES int       NOT NULL CONSTRAINT DF_commun_TRAVAIL_IMPRESSION_RECUPERES DEFAULT (0),
    TRVIMPR_NB_PAGES        int             NOT NULL CONSTRAINT DF_commun_TRAVAIL_IMPRESSION_PAGES DEFAULT (0),
    TRVIMPR_NB_FICHIERS_IMPRIMES int        NOT NULL CONSTRAINT DF_commun_TRAVAIL_IMPRESSION_IMPRIMES DEFAULT (0),
    TRVIMPR_TIMEOUT_ETAPE   bit             NOT NULL CONSTRAINT DF_commun_TRAVAIL_IMPRESSION_TIMEOUT DEFAULT (0),
    TRVIMPR_RAISON_ECHEC    varchar(max)    NULL,
    TRVIMPR_MACHINE_SERVEUR varchar(20)     NULL,
    TRVIMPR_MACHINE_EMETTRICE varchar(20)   NULL,
    TRVIMPR_UTILISATEUR     varchar(35)     NULL,
    TRVIMPR_CODE_GREFFE     varchar(20)     NULL,
    TRVIMPR_TITRE           varchar(80)     NULL,
    TRVIMPR_PROGRAMME_EMETTEUR varchar(80)  NULL,
    TRVIMPR_FULLTEXT        varchar(max)    NULL
);

CREATE TABLE commun.PAPERCUT (
    PPC_ID_PPC              int             IDENTITY(1, 1) NOT NULL CONSTRAINT PK_commun_PAPERCUT PRIMARY KEY,
    PPC_ID_TRVIMPR          int             NOT NULL,
    PPC_NUM_ORDRE           int             NOT NULL CONSTRAINT DF_commun_PAPERCUT_NUM_ORDRE DEFAULT (1),
    PPC_DATE_CREATION       datetime        NOT NULL,
    PPC_UTILISATEUR         varchar(35)     NOT NULL,
    PPC_NOM_IMPRIMANTE      varchar(32)     NOT NULL,
    PPC_DATE_IMPRESSION     datetime        NULL,
    PPC_TITRE_LOT           varchar(80)     NOT NULL,
    PPC_TITRE               varchar(200)    NOT NULL,
    PPC_NB_DOCUMENTS        int             NOT NULL,
    PPC_NB_FEUILLES         int             NOT NULL,
    PPC_NE_PAS_IMPRIMER     bit             NOT NULL CONSTRAINT DF_commun_PAPERCUT_NE_PAS_IMPRIMER DEFAULT (0),
    PPC_FICHIER             varbinary(max)  NULL
);

CREATE TABLE commun.CONTROLE_VIDIGED (
    CTRVD_KEY_CTRVD         int             IDENTITY(1, 1) NOT NULL CONSTRAINT PK_commun_CONTROLE_VIDIGED PRIMARY KEY,
    CTRVD_GUID              uniqueidentifier NOT NULL,
    CTRVD_GREFFE            varchar(16)     NULL,
    CTRVD_TYPE              varchar(100)    NULL,
    CTRVD_CD                varchar(100)    NULL,
    CTRVD_ID_CD             int             NOT NULL,
    CTRVD_DATE              datetime        NOT NULL,
    CTRVD_DATE_ARCHIVAGE    datetime        NULL,
    CTRVD_TAILLE            int             NOT NULL,
    CTRVD_INFO              varchar(1000)   NULL
);

CREATE TABLE commun.CONTROLE_VIDIGED_EN_COURS (
    CTRVE_ID_CTRVE          int             IDENTITY(1, 1) NOT NULL CONSTRAINT PK_commun_CONTROLE_VIDIGED_EN_COURS PRIMARY KEY,
    CTRVE_GUID_BASE         uniqueidentifier NOT NULL,
    CTRVE_GREFFE            varchar(16)     NULL,
    CTRVE_TYPE              varchar(100)    NULL,
    CTRVE_ID_DERNIER_TRAITEMENT int         NULL,
    CTRVE_INFO              varchar(1000)   NULL
);

CREATE TABLE commun.WIKI_DOMAINE (
    WDOM_ID_DOMAINE         int             IDENTITY(1, 1) NOT NULL CONSTRAINT PK_commun_WIKI_DOMAINE PRIMARY KEY,
    WDOM_LIBELLE            varchar(50)     NOT NULL
);

CREATE TABLE commun.WIKI_CATEGORIE (
    WCAT_ID_CATEGORIE       int             IDENTITY(1, 1) NOT NULL CONSTRAINT PK_commun_WIKI_CATEGORIE PRIMARY KEY,
    WCAT_LIBELLE            varchar(50)     NOT NULL
);

CREATE TABLE commun.WIKI_ARTICLE (
    WART_ID_ARTICLE         int             IDENTITY(1, 1) NOT NULL CONSTRAINT PK_commun_WIKI_ARTICLE PRIMARY KEY,
    WART_TITRE              varchar(256)    NOT NULL,
    WART_MOTS_CLES          varchar(max)    NULL,
    WART_DATE_CREATION      datetime        NOT NULL,
    WART_DATE_MODIFICATION  datetime        NULL,
    WART_FICHE_TEAM         int             NULL,
    WART_ID_UTLST           int             NOT NULL,
    WART_ID_DOMAINE         int             NOT NULL,
    WART_ID_UTLST_EN_COURS  int             NULL,
    WART_DATE_ARCHIVAGE     datetime        NULL
);

CREATE TABLE commun.WIKI_ARTICLE_CATEGORIE (
    WARTC_ID_CATEGORIE_ARTICLE int          IDENTITY(1, 1) NOT NULL CONSTRAINT PK_commun_WIKI_ARTICLE_CATEGORIE PRIMARY KEY,
    WARTC_ID_ARTICLE        int             NOT NULL,
    WARTC_ID_CATEGORIE      int             NOT NULL
);

CREATE TABLE commun.WIKI_ARTICLE_FILE (
    WARTF_ID_FILE           int             IDENTITY(1, 1) NOT NULL CONSTRAINT PK_commun_WIKI_ARTICLE_FILE PRIMARY KEY,
    WARTF_TYPE              varchar(3)      NOT NULL,
    WARTF_DATE_CREATION     datetime        NOT NULL,
    WARTF_DATE_MODIFICATION datetime        NULL,
    WARTF_ID_ARTICLE        int             NOT NULL,
    WARTF_FILE              varbinary(max)  NULL,
    WARTF_FILETEXT          varchar(max)    NULL
);

-- Le journal de la reprise (Serveur\Recopie\RepriseCommune.cs) : une ligne par table et par passage -- d'ou elle vient
-- (serveur et base, jamais la chaine de connexion), pour quel greffe la base V3 l'a recue, combien de lignes lues et
-- ecrites, l'issue. CodeGreffe dit aussi aux lectures de quel greffe est cette base (LectureCommune.GreffeAsync) : la base
-- V3 du greffe ne porte pas son code ailleurs (EditionsEvenement.cs:329), et le filtre par greffe de la V2 en a besoin.
CREATE TABLE commun.Reprise (
    Id                      int             IDENTITY(1, 1) NOT NULL CONSTRAINT PK_commun_Reprise PRIMARY KEY,
    TableV2                 varchar(128)    NOT NULL,
    Source                  nvarchar(300)   NULL,
    CodeGreffe              varchar(20)     NOT NULL,
    Lues                    int             NOT NULL,
    Ecrites                 int             NOT NULL,
    -- reprise : copiee et comparee ligne a ligne ; absente : la base source n'a pas la table ; non designee : aucune base
    -- source reglee pour sa famille ; ecart : la copie ne relit pas la source (table remise dans son etat d'avant).
    Issue                   varchar(20)     NOT NULL CONSTRAINT CK_commun_Reprise_Issue
                                CHECK (Issue IN ('reprise', 'absente', 'non designee', 'ecart')),
    Detail                  nvarchar(max)   NULL,
    Auteur                  nvarchar(128)   NOT NULL,
    ReprisLe                datetime2(0)    NOT NULL CONSTRAINT DF_commun_Reprise_Le DEFAULT (SYSDATETIME())
);
