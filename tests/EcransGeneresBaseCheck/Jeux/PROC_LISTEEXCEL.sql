-- Jeu de LecteurListesExcel (« Export Excel », PROC_LISTEEXCEL), lot 11 du plan « RIG v3 100 % fonctionnel » (plan-676a4b19).
-- Listes parametrees 2110501-2110503, codes de champ BANC11_*. Ce qui est retenu ou ecarte, et pourquoi : PROC_LISTEEXCEL.attendu.
-- Les tables du parametrage des listes Excel, aux types de RIG_DEV (sys.columns de SQL-DEV\DEV, lu le 27/11/2026) ; aucun autre jeu
-- ni ecran ne les lit. Leur cle (RIG_DEV n'en declare pas sur PARAMETRAGE_LISTE_XLS) : le code du champ, unique dans RIG_DEV.
IF OBJECT_ID(N'v2.PARAMETRAGE_LISTE_XLS_TYPE_LISTE') IS NULL
    CREATE TABLE v2.PARAMETRAGE_LISTE_XLS_TYPE_LISTE (PRMLLXTYP_CODE varchar(50) NOT NULL PRIMARY KEY, PRMLLXCMP_LIBELLE varchar(50) NOT NULL);
IF OBJECT_ID(N'v2.PARAMETRAGE_LISTE_XLS') IS NULL
    CREATE TABLE v2.PARAMETRAGE_LISTE_XLS (PRMLX_TYPE_LISTE varchar(50) NOT NULL, PRMLX_TEXTE varchar(7000) NOT NULL, PRMLX_NUM_ORDRE int NULL,
        PRMLX_LIBELLE varchar(50) NOT NULL, PRMLX_TYPE_TEXTE varchar(10) NOT NULL, PRMLX_NUM_ORDRE_INIT int NOT NULL,
        PRMLX_CODE_CHAMP varchar(30) NOT NULL PRIMARY KEY);
IF OBJECT_ID(N'v2.PARAMETRAGE_LISTE_XLS_LISTE') IS NULL
    CREATE TABLE v2.PARAMETRAGE_LISTE_XLS_LISTE (PRMLLXLIST_ID_PRMLLXLIST int NOT NULL PRIMARY KEY, PRMLLXLIST_CODE varchar(50) NOT NULL,
        PRMLLXLIST_LIBELLE varchar(100) NULL, PRMLLXLIST_TYPE varchar(50) NOT NULL);
IF OBJECT_ID(N'v2.PARAMETRAGE_LISTE_XLS_COMPOSITION') IS NULL
    CREATE TABLE v2.PARAMETRAGE_LISTE_XLS_COMPOSITION (PRMLLXCMP_ID_PRMLLXCMP int NOT NULL PRIMARY KEY, PRMLLXCMP_ID_LISTE int NOT NULL,
        PRMLLXCMP_CODE_CHAMPS varchar(30) NOT NULL, PRMLLXCMP_NUM_ORDRE int NOT NULL);

-- Les types (libelles de RIG_DEV) : quatre de l'ecran, et PC, les procedures, d'un autre ecran (ecarte -- jumeau INS).
INSERT INTO v2.PARAMETRAGE_LISTE_XLS_TYPE_LISTE (PRMLLXTYP_CODE, PRMLLXCMP_LIBELLE) VALUES
    ('AFF', 'Liste affaires en cours'), ('GIE', 'Liste citations/affaires signifiées'), ('IDJ', 'Liste des instances par date DJ'),
    ('INS', 'Liste des instances'), ('PC', 'Liste procédures');
-- Les champs : INS a trois SELECT dont deux ordonnes (la liste par defaut), son FROM (ecarte du compte des colonnes -- jumeau les
-- SELECT) et sa ligne LISTE qui nomme la liste par defaut BANC11DEF ; IDJ un SELECT ordonne ; AFF sa ligne LISTE « RIEN », comme
-- RIG_DEV (aucune liste de ce code : pas de liste par defaut) ; GIE aucun champ.
INSERT INTO v2.PARAMETRAGE_LISTE_XLS (PRMLX_TYPE_LISTE, PRMLX_TEXTE, PRMLX_NUM_ORDRE, PRMLX_LIBELLE, PRMLX_TYPE_TEXTE, PRMLX_NUM_ORDRE_INIT, PRMLX_CODE_CHAMP) VALUES
    ('INS', 'INSTN_NUM_ROLE AS [Num Rôle]', 1, 'Num Rôle', 'SELECT', 1, 'BANC11_C1'),
    ('INS', 'INSTN_DATE_ENROLEMENT AS [Date enrôl.]', 2, 'Date enrôl.', 'SELECT', 2, 'BANC11_C2'),
    ('INS', 'INSTN_NOM_COURANT AS Nom', NULL, 'Nom', 'SELECT', 3, 'BANC11_C3'),
    ('INS', ' FROM INSTANCE', 1, 'FROM', 'FROM', 1, 'BANC11_FROM'),
    ('INS', '', 1, 'BANC11DEF', 'LISTE', 1, 'BANC11_LISTE'),
    ('IDJ', 'DCJDC_DATE AS [Date DJ]', 1, 'Date DJ', 'SELECT', 1, 'BANC11_IDJ1'),
    ('AFF', '', 1, 'RIEN', 'LISTE', 1, 'BANC11_AFFL');
-- Pour le CLASSEUR de « Lancer l'export Excel » (lot 21 du plan-f4fb097f, PROC_LISTEEXCEL.gestes) -- la requete de la V2 : celle de la
-- liste par defaut (sa composition sur la clause FROM du type), sinon PARAMETRAGE_LISTE.PRMLS_REQUETE (OPE_RECHERCHE.cs:444-452) :
--   INS : sa liste par defaut BANC11DEF (plus haut, « Num Rôle » puis « Nom ») sur sa clause FROM « FROM INSTANCE » ;
--   IDJ : sa ligne LISTE nomme BANC21IDJ, une liste SANS colonne (comme ENTRETIENPREV, liste par defaut d'IEP dans RIG_DEV) ;
--   AFF : pas de liste par defaut (« RIEN ») -> sa requete RANGEE ; aucun champ, comme SDJ dans RIG_DEV (lu le 28/11/2026). Sa forme
--         est celle de RIG_DEV : une date (format date courte), la duree jusqu'a « ##DateExcel## » (la date de debut, :450), une
--         sous-requete sur « dbo.DECISION_JUDICIAIRE » et « TYPE_DECISION With (nolock) » (les tables de la V2 prennent le schema v2), un
--         decimal (format « 0.00 », derniere colonne : la ligne de total en fait la somme) ;
--   GIE : une requete rangee BROUILLEE, comme les textes de la copie de dev (son anonymisation, segment « TEXTE ») : SQL Server la refuse ;
--   SDJ : une ligne sans requete (le titre se lit, la requete manque) ; SDJ n'est pas un type declare du jeu : l'ecran ne la montre pas.
-- Les lignes de PARAMETRAGE_LISTE ne nomment pas leur liste LISTEXLS_<type> : l'export les lit par leur valeur (GetParametrageListeXls,
-- :224 et :446), et « Listes Excel » (PROC_PARAM_LISTEEXCEL, jeu suivant, meme definition de table) ne montre que les LISTEXLS_*.
INSERT INTO v2.PARAMETRAGE_LISTE_XLS (PRMLX_TYPE_LISTE, PRMLX_TEXTE, PRMLX_NUM_ORDRE, PRMLX_LIBELLE, PRMLX_TYPE_TEXTE, PRMLX_NUM_ORDRE_INIT, PRMLX_CODE_CHAMP) VALUES
    ('IDJ', '', 1, 'BANC21IDJ', 'LISTE', 1, 'BANC21_IDJL');
INSERT INTO v2.PARAMETRAGE_LISTE_XLS_LISTE (PRMLLXLIST_ID_PRMLLXLIST, PRMLLXLIST_CODE, PRMLLXLIST_LIBELLE, PRMLLXLIST_TYPE) VALUES
    (2110504, 'BANC21IDJ', 'Liste vide du banc 21', 'IDJ');
IF OBJECT_ID(N'v2.PARAMETRAGE_LISTE') IS NULL
    CREATE TABLE v2.PARAMETRAGE_LISTE (PRMLS_ID_PRMLS int NOT NULL PRIMARY KEY, PRMLS_VALEUR varchar(50) NULL, PRMLS_SYNONYME varchar(20) NULL,
        PRMLS_LIBELLE varchar(100) NULL, PRMLS_REQUETE varchar(max) NULL, PRMLS_LISTE varchar(50) NULL);
INSERT INTO v2.PARAMETRAGE_LISTE (PRMLS_ID_PRMLS, PRMLS_VALEUR, PRMLS_SYNONYME, PRMLS_LIBELLE, PRMLS_REQUETE, PRMLS_LISTE) VALUES
    (2110701, 'AFF', NULL, 'Liste affaires en cours',
     'SELECT INSTN_DATE_ENROLEMENT AS [Date Enrôlement], INSTN_NUM_ROLE AS [Num Rôle], dateDiff(day,INSTN_DATE_ENROLEMENT,convert(datetime,''##DateExcel##'',103)) as [Durée en jours], (SELECT TOP 1 R_TYPEDECISI_LIBELLE_ECRAN FROM dbo.DECISION_JUDICIAIRE INNER JOIN TYPE_DECISION With (nolock) ON R_TYPEDECISI_VALEUR = DCJDC_TYPE_DECISION WHERE DCJDC_ID_INSTN = INSTN_ID_INSTN) AS [Dernière DJ], (SELECT CAST(COUNT(*) AS decimal(9,2)) FROM DECISION_JUDICIAIRE WHERE DCJDC_ID_INSTN = INSTN_ID_INSTN) AS [Nb DJ] FROM INSTANCE WITH (nolock)',
     NULL),
    (2110702, 'GIE', NULL, 'Liste citations/affaires signifiées', 'SELECT IKTOG_FMLF_TJKITFXCOF PC [Fmlf gooïr.] FROM  INSTANCE', NULL),
    (2110703, 'SDJ', NULL, 'Liste des instances sans DJ', NULL, NULL);
-- Les listes parametrees : BANC11DEF (la liste par defaut d'INS, deux colonnes), BANC11B sans libelle (son code tient lieu de nom,
-- aucune colonne), BANC11PC d'un type d'un autre ecran (ecartee -- jumelle BANC11DEF).
INSERT INTO v2.PARAMETRAGE_LISTE_XLS_LISTE (PRMLLXLIST_ID_PRMLLXLIST, PRMLLXLIST_CODE, PRMLLXLIST_LIBELLE, PRMLLXLIST_TYPE) VALUES
    (2110501, 'BANC11DEF', 'Liste du banc 11', 'INS'), (2110502, 'BANC11B', NULL, 'INS'), (2110503, 'BANC11PC', 'Procédures du banc 11', 'PC');
INSERT INTO v2.PARAMETRAGE_LISTE_XLS_COMPOSITION (PRMLLXCMP_ID_PRMLLXCMP, PRMLLXCMP_ID_LISTE, PRMLLXCMP_CODE_CHAMPS, PRMLLXCMP_NUM_ORDRE) VALUES
    (2110511, 2110501, 'BANC11_C1', 1), (2110512, 2110501, 'BANC11_C3', 2), (2110513, 2110503, 'BANC11_C1', 1);

-- Pour le COMPTAGE (PROC_LISTEEXCEL.recherches, ExcelInstance.CountNbOccurence) : des instances RA et RC (pas de role J, que les
-- statistiques de PROC_STATCA comptent dans leur stock) et des decisions de 1968, une annee
-- qu'aucun autre jeu ne touche (instances 2110601-2110605, decisions 2110611-2110613, types de decision BANC11F et BANC11S). Les
-- colonnes lues, ajoutees si un jeu precedent ne les a pas posees, aux types de RIG_DEV.
IF COL_LENGTH('v2.INSTANCE', 'INSTN_DATE_ENROLEMENT') IS NULL ALTER TABLE v2.INSTANCE ADD INSTN_DATE_ENROLEMENT datetime NULL;
IF COL_LENGTH('v2.DECISION_JUDICIAIRE', 'DCJDC_DATE') IS NULL ALTER TABLE v2.DECISION_JUDICIAIRE ADD DCJDC_DATE datetime NULL;
IF COL_LENGTH('v2.DECISION_JUDICIAIRE', 'DCJDC_DATE_PREVUE') IS NULL ALTER TABLE v2.DECISION_JUDICIAIRE ADD DCJDC_DATE_PREVUE datetime NULL;
IF COL_LENGTH('v2.DECISION_JUDICIAIRE', 'DCJDC_TYPE_DECISION') IS NULL ALTER TABLE v2.DECISION_JUDICIAIRE ADD DCJDC_TYPE_DECISION varchar(10) NULL;
IF COL_LENGTH('v2.DECISION_JUDICIAIRE', 'DCJDC_AVANT_DIRE_DROIT') IS NULL ALTER TABLE v2.DECISION_JUDICIAIRE ADD DCJDC_AVANT_DIRE_DROIT varchar(1) NULL;
IF OBJECT_ID(N'v2.TYPE_DECISION') IS NULL
    CREATE TABLE v2.TYPE_DECISION (R_TYPEDECISI_VALEUR varchar(10) NOT NULL PRIMARY KEY, R_TYPEDECISI_LIBELLE_ECRAN varchar(100) NOT NULL);
IF COL_LENGTH('v2.TYPE_DECISION', 'R_TYPEDECISI_SURSIS_STATUER') IS NULL ALTER TABLE v2.TYPE_DECISION ADD R_TYPEDECISI_SURSIS_STATUER bit NULL;
IF COL_LENGTH('v2.TYPE_DECISION', 'R_TYPEDECISI_ADD_EXPERTISE') IS NULL ALTER TABLE v2.TYPE_DECISION ADD R_TYPEDECISI_ADD_EXPERTISE bit NULL;
-- Les INSERT dans un EXEC : les colonnes ajoutees ci-dessus ne sont connues du lot qu'a l'execution (comme PROC_STATCA.sql).
    -- enrolees en mars 1968 : INS et GIE les comptent ; types RA et RC (INSTN_NUM_ROLE LIKE '%[0-9]RA[0-9]%')
    -- en avril : hors periode (jumeau 2110602)
    -- enrolees avant mars : AFF compte 2110604 (aucune decision) et ecarte 2110605 (decision definitive le 10/01/1968)
    -- IDJ : rendue le 10/03, et prevue le 25/03 (sans date : ISNULL prend la prevue), cette derniere un sursis a statuer
EXEC(N'
INSERT INTO v2.TYPE_DECISION (R_TYPEDECISI_VALEUR, R_TYPEDECISI_LIBELLE_ECRAN, R_TYPEDECISI_SURSIS_STATUER, R_TYPEDECISI_ADD_EXPERTISE) VALUES
    (''BANC11F'', ''Jugement du banc 11'', 0, 0), (''BANC11S'', ''Sursis du banc 11'', 1, 0);
INSERT INTO v2.INSTANCE (INSTN_ID_INSTN, INSTN_NUM_ROLE, INSTN_NOM_COURANT, INSTN_DATE_ENROLEMENT) VALUES
    (2110601, ''1968RA00001'', ''EXCEL BANC 11 UN'', ''19680305''), (2110602, ''1968RC00002'', ''EXCEL BANC 11 DEUX'', ''19680320''),
    (2110603, ''1968RC00003'', ''EXCEL BANC 11 TROIS'', ''19680402''),
    (2110604, ''1967RA00004'', ''EXCEL BANC 11 QUATRE'', ''19671201''), (2110605, ''1967RC00005'', ''EXCEL BANC 11 CINQ'', ''19671101'');
INSERT INTO v2.DECISION_JUDICIAIRE (DCJDC_ID_DCJDC, DCJDC_ID_INSTN, DCJDC_NUM_ORDRE, DCJDC_DATE, DCJDC_DATE_PREVUE, DCJDC_TYPE_DECISION) VALUES
    (2110611, 2110601, 1, ''19680310'', NULL, ''BANC11F''), (2110612, 2110602, 1, NULL, ''19680325'', ''BANC11S''),
    (2110613, 2110605, 1, ''19680110'', NULL, ''BANC11F'');
');
-- Pour « Lancer l'export Excel » (PROC_LISTEEXCEL.gestes, EcrivainListesExcel, lot 5 du plan-f4fb097f) : la file des editions, ou
-- l'export est pose (aucune ligne ici : PROC_POOLEDITION lit toute la table). Definition de PROC_JCAISSE.sql, colonnes ecrites ajoutees
-- si absentes, aux types de RIG_DEV (INFORMATION_SCHEMA.COLUMNS de SQL-DEV\DEV, lu le 28/11/2026). Pas de PARAMETRAGE_LISTE : le jeu
-- de PROC_PARAM_LISTEEXCEL la cree (ses lignes LISTEXLS_* entrent dans son ecran) ; le titre prend alors le libelle du type.
IF OBJECT_ID(N'v2.DEMANDE_EDITION') IS NULL
    CREATE TABLE v2.DEMANDE_EDITION (DMNED_ID_DMNED int NOT NULL PRIMARY KEY, DMNED_ID_DMND int NULL, DMNED_ID_DSRCS int NULL,
        DMNED_LOT varchar(255) NULL, DMNED_PHASE_TRAITEMENT varchar(10) NOT NULL, DMNED_DATE_PRE_EMISSION datetime NULL,
        DMNED_DESIGNATION_DESTINATAIRE varchar(255) NULL, DMNED_LIBELLE_DOCUMENT varchar(255) NOT NULL,
        DMNED_LIBELLE_ERREUR varchar(255) NULL, DMNED_DATE_CREATION datetime NULL, DMNED_ID_EMAIL_ENVOYE int NULL,
        DMNED_MODE_ENVOI int NULL);
IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_CODE_PROCESSUS') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_CODE_PROCESSUS varchar(40) NULL;
IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_TYPE_GENERATION') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_TYPE_GENERATION varchar(40) NULL;
IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_LIBELLE_SOURCE') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_LIBELLE_SOURCE varchar(max) NULL;
