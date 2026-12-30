-- Jeu de LecteurDossierJudiciaire (« Dossier judiciaire », PROC_VJUD), lot 6 du plan-676a4b19. Identifiants 16011xx. Ce qui est
-- retenu ou ecarte, et pourquoi : PROC_VJUD.attendu et .recherches.
-- Ce jeu ne pose QUE des instances, d'un code affaire (VJ16) absent de CODE_AFFAIRE : les lecteurs qui choisissent leurs
-- instances par type de numero de role (MJUD, XXAFF, JOIN, MDJUD...) ne les voient pas, et aucune ligne n'entre dans PARTIE,
-- PROCEDURE_COLLECTIVE ni PREVENTION (lues sans filtre par PROC_PARTIES et PROC_MPC). La procedure collective cherchee dans
-- PROC_VJUD.recherches est celle de PROC_VNOTIF.sql (1400211, « 2026P00211 »).
-- Colonnes lues ajoutees aux tables du banc et des jeux precedents, aux types de RIG_DEV (SSDT INSTANCE.sql,
-- PROCEDURE_COLLECTIVE.sql, PREVENTION.sql, EVENEMENT_PROCEDURE.sql).
IF OBJECT_ID(N'v2.PREVENTION') IS NULL
    CREATE TABLE v2.PREVENTION (PREVE_ID_PREVE int NOT NULL PRIMARY KEY, PREVE_NUM_PRV varchar(10) NULL, PREVE_NOM_AFFAIRE varchar(250) NULL);
IF COL_LENGTH('v2.PREVENTION', 'PREVE_DATE_OUVERTURE') IS NULL ALTER TABLE v2.PREVENTION ADD PREVE_DATE_OUVERTURE date NULL;
IF COL_LENGTH('v2.PREVENTION', 'PREVE_DATE_ACTE') IS NULL ALTER TABLE v2.PREVENTION ADD PREVE_DATE_ACTE datetime NULL;
-- Les tables de la fiche (parties, decisions) : leurs colonnes lues.
IF OBJECT_ID(N'v2.PARTIE') IS NULL
    CREATE TABLE v2.PARTIE (PRT_ID_PRT int NOT NULL PRIMARY KEY, PRT_ID_INSTN int NOT NULL, PRT_QUALIF_PARTIE varchar(5) NOT NULL);
IF COL_LENGTH('v2.PARTIE', 'PRT_DESIGNATION') IS NULL ALTER TABLE v2.PARTIE ADD PRT_DESIGNATION varchar(512) NULL;
IF COL_LENGTH('v2.PARTIE', 'PRT_NOM') IS NULL ALTER TABLE v2.PARTIE ADD PRT_NOM varchar(512) NULL;
IF OBJECT_ID(N'v2.DECISION_JUDICIAIRE') IS NULL
    CREATE TABLE v2.DECISION_JUDICIAIRE (DCJDC_ID_DCJDC int NOT NULL PRIMARY KEY, DCJDC_ID_INSTN int NOT NULL);
IF COL_LENGTH('v2.DECISION_JUDICIAIRE', 'DCJDC_DATE') IS NULL ALTER TABLE v2.DECISION_JUDICIAIRE ADD DCJDC_DATE datetime NULL;
IF COL_LENGTH('v2.DECISION_JUDICIAIRE', 'DCJDC_DATE_PREVUE') IS NULL ALTER TABLE v2.DECISION_JUDICIAIRE ADD DCJDC_DATE_PREVUE datetime NULL;
IF COL_LENGTH('v2.DECISION_JUDICIAIRE', 'DCJDC_TYPE_DECISION') IS NULL ALTER TABLE v2.DECISION_JUDICIAIRE ADD DCJDC_TYPE_DECISION varchar(10) NULL;
IF COL_LENGTH('v2.DECISION_JUDICIAIRE', 'DCJDC_NUM_REPERTOIRE') IS NULL ALTER TABLE v2.DECISION_JUDICIAIRE ADD DCJDC_NUM_REPERTOIRE varchar(10) NULL;

-- Les colonnes viennent peut-etre d'etre ajoutees : insertion compilee a part.
EXEC sp_executesql N'
INSERT INTO jeu.InstanceV2 (INSTN_ID_INSTN, INSTN_NUM_ROLE, INSTN_NOM_COURANT, INSTN_CODE_AFFAIRE, INSTN_DATE_ENROLEMENT, INSTN_DATE_ACTE) VALUES
    -- enrolee le jour du banc, sans evenement : AFaire
    (1601101, ''2026V01101'', ''VJUD UN'', ''VJ16'', @aujourdhui, ''20260101''),
    -- enrolee le jour du banc, un evenement attendu (sans date) : EnCours
    (1601102, ''2026V01102'', ''VJUD DEUX'', ''VJ16'', @aujourdhui, NULL),
    -- enrolee le jour du banc, ses deux evenements survenus : Validee
    (1601103, ''2026V01103'', ''VJUD TROIS'', ''VJ16'', @aujourdhui, NULL),
    -- enrolee un autre jour, jamais enrolee : retrouvees par leur numero ou leur nom (PROC_VJUD.recherches)
    (1601104, ''2026V01104'', ''VJUD QUATRE'', ''VJ16'', ''20250101'', NULL),
    (1601105, ''2026V01105'', ''VJUD CINQ'', ''VJ16'', NULL, NULL);
INSERT INTO jeu.EvenementV2 (EVNPR_ID_EVNPR, EVNPR_ID_INSTN, EVNPR_CODE_EVE_PRO, EVNPR_DATE, EVNPR_DATE_MINI, EVNPR_DATE_MAXI) VALUES
    (1601121, 1601102, ''VJ16A'', NULL, DATEADD(DAY, 1, @aujourdhui), DATEADD(DAY, 10, @aujourdhui)),
    (1601122, 1601103, ''VJ16A'', ''20260301'', NULL, NULL),
    (1601123, 1601103, ''VJ16B'', ''20260315'', NULL, NULL);', N'@aujourdhui datetime', @aujourdhui = @aujourdhui;
