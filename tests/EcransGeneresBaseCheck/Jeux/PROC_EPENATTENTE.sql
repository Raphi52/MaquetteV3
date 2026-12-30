-- Jeu de LecteurPublicitesEnAttente et EcrivainPublicitesEnAttente (« Publicités en attente », PROC_EPENATTENTE), lot 2 du plan-72560f4a
-- (19/12/2026). Identifiants 7 202 xxx, roles 2025J72xxx. Les PC sont celles de Retires/PROC_CHM.sql, joue avant (CHM BETA 1400102 et
-- CHM EPSILON 1400105) : une PC neuve entrerait dans la liste de PROC_MPC, qui les montre toutes. Les instances n'ont PAS de code affaire
-- (hors des listes d'instances des autres lots), leurs audiences sont il y a plus d'un an (hors des fenetres des audiences : RETAUD, MPCS,
-- COMPO, PREAUD...). Les codes, le type BODACC PB015 et les colonnes du BODACC et de la publicite : ceux de PROC_DEP.sql, joue avant.
-- Une table deja creee recoit les colonnes qui lui manquent (aux types de RIG_DEV, ceux des jeux qui les creent) ; les lignes passent par
-- sp_executesql (une colonne ajoutee dans ce lot d'instructions n'existe pas encore quand SQL Server le compile). PAS d'IDENTITY.
-- Ce qui est retenu ou ecarte, et pourquoi : PROC_EPENATTENTE.attendu ; le geste : PROC_EPENATTENTE.gestes.

IF OBJECT_ID(N'v2.INSTANCE') IS NULL
    CREATE TABLE v2.INSTANCE (INSTN_ID_INSTN int NOT NULL PRIMARY KEY, INSTN_NUM_ROLE varchar(11) NULL, INSTN_NOM_COURANT varchar(250) NULL);
IF COL_LENGTH('v2.INSTANCE', 'INSTN_ID_PRCLL') IS NULL ALTER TABLE v2.INSTANCE ADD INSTN_ID_PRCLL int NULL;
IF COL_LENGTH('v2.INSTANCE', 'INSTN_NUM_REP_GENERAL') IS NULL ALTER TABLE v2.INSTANCE ADD INSTN_NUM_REP_GENERAL varchar(20) NULL;
IF COL_LENGTH('v2.INSTANCE', 'INSTN_NUMERO_SOURCE') IS NULL ALTER TABLE v2.INSTANCE ADD INSTN_NUMERO_SOURCE varchar(36) NULL;

-- Le code de l'evenement des publicites : jugement d'ouverture du banc, sans depot (une publicite n'est pas un depot), annonce BODACC au
-- type PB015 de PROC_DEP.sql, publicite JAL (type JAL). Pas de masque narratif : le texte de mention de la publicite est pose tel quel.
-- Les audiences : 7202001 le delibere de ALPHA (J-400), 7202002 son prononce (J-390) ; 7202003 le delibere de BETA (J-300), 7202004 son
-- prononce (J-290) ; 7202005 le delibere de GAMMA et de DELTA (J-350), 7202006 le « prononce » de GAMMA, SANS DATE ; 7202007 le prononce de
-- DELTA (J-340). Les instances : ALPHA 7202101 (PC EPSILON 1400105), BETA 7202102 (PC BETA 1400102, ses evenements deja crees : 7202201
-- sur l'instance, 7202202 sur la PC), SANS PC 7202103, GAMMA 7202104 (PC EPSILON), DELTA 7202105 (PC BETA, sa publicite deja traitee).
EXEC sp_executesql N'
INSERT INTO jeu.TypeEvenementV2 (R_CODEEVEPRO_VALEUR, R_CODEEVEPRO_LIBELLE_ECRAN, R_CODEEVEPRO_TYPE_EVE_PRO, R_CODEEVEPRO_DEVELOPPE_EDIT,
    R_CODEEVEPRO_TYPE_BODACC, R_CODEEVEPRO_AVEC_PUB_RESSORT, R_CODEEVEPRO_TYPE_PUB_RESSORT) VALUES
    (''EPA72'', ''Ouverture publiée du banc'', ''1'', ''jugement d''''ouverture publié du banc'', ''PB015'', ''1'', ''JAL'');
SET IDENTITY_INSERT pcol.Audience ON; INSERT INTO pcol.Audience (Id, DateAudience, Heure, EstAudience, TypeAudience) VALUES
    (7202001, DATEADD(day, -400, @aujourdhui), ''09:30'', 1, ''AUD''), (7202002, DATEADD(day, -390, @aujourdhui), ''14:00'', 1, ''AUD''),
    (7202003, DATEADD(day, -300, @aujourdhui), ''09:30'', 1, ''AUD''), (7202004, DATEADD(day, -290, @aujourdhui), ''14:00'', 1, ''AUD''),
    (7202005, DATEADD(day, -350, @aujourdhui), ''10:00'', 1, ''AUD''), (7202006, NULL, NULL, 1, ''AUD''), (7202007, DATEADD(day, -340, @aujourdhui), ''11:00'', 1, ''AUD''); SET IDENTITY_INSERT pcol.Audience OFF;
INSERT INTO v2.INSTANCE (INSTN_ID_INSTN, INSTN_NUM_ROLE, INSTN_NOM_COURANT, INSTN_ID_PRCLL, INSTN_NUM_REP_GENERAL, INSTN_NUMERO_SOURCE) VALUES
    (7202101, ''2025J72101'', ''EPA ALPHA'', 1400105, ''2025072101'', ''7202101A-0000-0000-0000-000000000000''),
    (7202102, ''2025J72102'', ''EPA BETA'', 1400102, ''2025072102'', ''7202102A-0000-0000-0000-000000000000''),
    (7202103, ''2025J72103'', ''EPA SANS PC'', NULL, ''2025072103'', NULL),
    (7202104, ''2025J72104'', ''EPA GAMMA'', 1400105, ''2025072104'', NULL),
    (7202105, ''2025J72105'', ''EPA DELTA'', 1400102, ''2025072105'', NULL);
SET IDENTITY_INSERT pcol.AppelAffaire ON; INSERT INTO pcol.AppelAffaire (Id, IdInstance, NumeroOrdre, IdAudience, NumeroAppel, CodePlumitif, TypeClassement) VALUES
    (7202401, 7202101, 1, 7202001, ''J_1'', ''DEL'', ''''), (7202402, 7202101, 2, 7202002, ''J_1'', NULL, ''''),
    (7202403, 7202102, 1, 7202003, ''J_1'', ''DEL'', ''''), (7202404, 7202102, 2, 7202004, ''J_1'', NULL, ''''),
    (7202405, 7202103, 1, 7202005, ''J_3'', ''DEL'', ''''), (7202406, 7202103, 2, 7202007, ''J_3'', NULL, ''''),
    (7202407, 7202104, 1, 7202005, ''J_1'', ''DEL'', ''''), (7202408, 7202104, 2, 7202006, ''J_1'', NULL, ''''),
    (7202409, 7202105, 1, 7202005, ''J_2'', ''DEL'', ''''), (7202410, 7202105, 2, 7202007, ''J_2'', NULL, ''''); SET IDENTITY_INSERT pcol.AppelAffaire OFF;
INSERT INTO jeu.EvenementV2 (EVNPR_ID_EVNPR, EVNPR_ID_INSTN, EVNPR_ID_PRCLL, EVNPR_NUM_ORDRE, EVNPR_CODE_EVE_PRO, EVNPR_DATE, EVNPR_SURVENU,
    EVNPR_DELAI_EXPIRE, EVNPR_NUMERO_SOURCE) VALUES
    (7202201, 7202102, NULL, 1, ''EPA72'', DATEADD(day, -290, @aujourdhui), 1, 0, ''72022010-0000-0000-0000-000000000000''),
    (7202202, NULL, 1400102, 1, ''EPA72'', DATEADD(day, -290, @aujourdhui), 1, 0, ''72022020-0000-0000-0000-000000000000'');
INSERT INTO jeu.EvenementEnAttenteV2 (EVNPA_ID_EVNPA, EVNPA_ID_APPAF_DELIBERER, EVNPA_ID_APPAF_PRONONCER, EVNPA_CODE_EVE_PRO,
    EVNPA_TEXTE_MOF, EVNPA_NOM_JAL, EVNPA_TEXTE_BODACC, EVNPA_DATE_TRAITEMENT, EVNPA_EP_FUTUR_PC_A_CREER, EVNPA_DATE_PACT,
    EVNPA_ID_EVNPR_INST, EVNPA_ID_EVNPR_PC) VALUES
    (7202301, 7202401, 7202402, ''EPA72'', ''Ouverture de la liquidation du banc (mention).'', ''JOURNAL DU BANC'',
        ''Jugement d''''ouverture de liquidation judiciaire du banc.'', NULL, 0, DATEADD(day, -420, @aujourdhui), NULL, NULL),
    (7202302, 7202403, 7202404, ''EPA72'', NULL, NULL, NULL, NULL, 0, NULL, 7202201, 7202202),
    (7202303, 7202405, 7202406, ''EPA72'', NULL, NULL, NULL, NULL, 0, NULL, NULL, NULL),
    (7202304, 7202407, 7202408, ''EPA72'', NULL, NULL, NULL, NULL, 0, NULL, NULL, NULL),
    (7202305, 7202409, 7202410, ''EPA72'', NULL, NULL, NULL, DATEADD(day, -330, @aujourdhui), 0, NULL, NULL, NULL);',
    N'@aujourdhui datetime', @aujourdhui;
