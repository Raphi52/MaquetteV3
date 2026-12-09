-- Jeu de LecteurConsoleSurveillances et EcrivainConsoleSurveillances (« Console des surveillances », PROC_SURV), lot 14 du
-- plan-0b5d53ce (04/12/2026). Parametres 14003xx. Ce qui est retenu ou ecarte, et pourquoi : PROC_SURV.attendu.
-- Les gestions, les trois groupes et les natures SAGREM, S123-125, S123-136 sont poses par PROC_RNSURVDEMAT.sql (joue avant) ; SDBE et
-- son groupe 1 par PROC_DBE_RELANCE.sql, completes ici ; SDCA, SDUREE, S123-124, SPERT et deux natures ecartees sont ajoutees (SPERT :
-- refus du chef, lot 31 ; groupe 1 et gestion 1 poses ici comme pour SAGREM, NON lus de RIG_DEV). Les libelles de
-- SDCA et SDBE restent vides : « Diligences RCS » (PROC_MDIL.attendu) les montre par leur code. Aucun autre ecran ne lit les indicateurs
-- ni les parametres de groupe. Tables aux types de RIG_DEV (INFORMATION_SCHEMA.COLUMNS de SQL-DEV\DEV, lu le 04/12/2026).
IF OBJECT_ID(N'v2.NATURE_DILIGENCE_INDICATEURS') IS NULL
    CREATE TABLE v2.NATURE_DILIGENCE_INDICATEURS (NDILIND_ID_NDILIND int NOT NULL PRIMARY KEY, NDILIND_NATURE_DILIGENCE varchar(10) NOT NULL,
        NDILIND_DATEHEURE datetime NOT NULL, NDILIND_NB_DOSSIERS_A_RELANCER int NULL, NDILIND_NB_DOSSIERS_A_ENJOINDRE int NULL,
        NDILIND_NB_DOSSIERS_A_RADIER int NULL, NDILIND_DATE_LAST_RELANCE datetime NULL, NDILIND_DATE_LAST_INJONCTION datetime NULL,
        NDILIND_DATE_LAST_RADIATION datetime NULL);
IF OBJECT_ID(N'v2.NATURE_DILIGENCE_GROUPE_PARAM') IS NULL
    CREATE TABLE v2.NATURE_DILIGENCE_GROUPE_PARAM (NDILGRPP_ID_NDILGRPP int NOT NULL PRIMARY KEY, NDILGRPP_ID_NDILGRP int NOT NULL,
        NDILGRPP_CODE_PARAM varchar(128) NOT NULL, NDILGRPP_VALEUR_PARAM varchar(max) NOT NULL);

EXEC sp_executesql N'
-- SDBE (PROC_DBE_RELANCE.sql) : une surveillance du president, a injonction, utilisable en saisie.
UPDATE v2.NATURE_DILIGENCE SET R_NATUREDILI_ID_NDILGEST = 1, R_NATUREDILI_UTILISABLE_SAISIE = 1 WHERE R_NATUREDILI_VALEUR = ''SDBE'';
-- SDCA (president), SDUREE (juge commis), S123-124 (greffe, sans relance) ; SNONVIS, que son parametre VisibleConsole cache, et
-- SNOSAI, non utilisable en saisie : ecartees -- jumeaux retenus SDCA et SDUREE.
INSERT INTO v2.NATURE_DILIGENCE (R_NATUREDILI_VALEUR, R_NATUREDILI_LIBELLE_ECRAN, R_NATUREDILI_ID_NDILGRP, R_NATUREDILI_ID_NDILGEST,
                                 R_NATUREDILI_UTILISABLE_SAISIE)
SELECT v.n, v.l, v.g, v.ge, v.u FROM (VALUES (''SDCA'', NULL, 1, 1, 1), (''SPERT'', NULL, 1, 1, 1), (''SDUREE'', ''Durée de la société expirée'', 2, 1, 1),
    (''S123-124'', ''Commerçant décédé'', 3, 2, 1), (''SNONVIS'', ''Surveillance cachée du banc 14'', 1, 1, 1),
    (''SNOSAI'', ''Surveillance hors saisie du banc 14'', 2, 1, 0)) AS v (n, l, g, ge, u)
WHERE NOT EXISTS (SELECT 1 FROM v2.NATURE_DILIGENCE AS x WHERE x.R_NATUREDILI_VALEUR = v.n);
UPDATE v2.NATURE_DILIGENCE SET R_NATUREDILI_ID_NDILGRP = 1, R_NATUREDILI_ID_NDILGEST = 1, R_NATUREDILI_UTILISABLE_SAISIE = 1
WHERE R_NATUREDILI_VALEUR = ''SDCA'';
-- Les parametres des natures (NATURE_DILIGENCE_PARAM de RIG_DEV) : S123-124 sans relance, S123-125 sans radiation (comme RIG_DEV),
-- SNONVIS cachee de la console, SDCA visible (le jumeau).
INSERT INTO v2.NATURE_DILIGENCE_PARAM (NADIP_ID_NADIP, NADIP_NATURE_DILIGENCE, NADIP_CODE_PROCESSUS, NADIP_NUM_ORDRE, NADIP_TYPE_PARAM,
                                       NADIP_CODE_PARAM, NADIP_VALEUR_PARAM) VALUES
    (1400301, ''S123-124'', NULL, NULL, ''Metier'', ''SansRelance'', ''1''), (1400302, ''S123-125'', NULL, NULL, ''Metier'', ''SansRadiation'', ''1''),
    (1400303, ''SNONVIS'', ''SURV'', NULL, ''ParamMetier'', ''VisibleConsole'', ''0''), (1400304, ''SDCA'', ''SURV'', NULL, ''ParamMetier'', ''VisibleConsole'', ''1'');
-- Les parametres des groupes (NATURE_DILIGENCE_GROUPE_PARAM de RIG_DEV) : delais de 90 jours ; pas de delai de radiation au greffe.
INSERT INTO v2.NATURE_DILIGENCE_GROUPE_PARAM (NDILGRPP_ID_NDILGRPP, NDILGRPP_ID_NDILGRP, NDILGRPP_CODE_PARAM, NDILGRPP_VALEUR_PARAM) VALUES
    (1400311, 1, ''DelaiDateLastRelance'', ''90''), (1400312, 1, ''DelaiDateLastInjonction'', ''90''), (1400313, 1, ''NbRelancesMaxARechercher'', ''500''),
    (1400314, 2, ''DelaiDateLastRelance'', ''90''), (1400315, 2, ''DelaiDateLastInjonction'', ''90''), (1400316, 3, ''DelaiDateLastRelance'', ''90'');
-- Les indicateurs du calcul de nuit (un par nature ; SAGREM n''en a pas : « < Erreur > »).
INSERT INTO v2.NATURE_DILIGENCE_INDICATEURS (NDILIND_ID_NDILIND, NDILIND_NATURE_DILIGENCE, NDILIND_DATEHEURE, NDILIND_NB_DOSSIERS_A_RELANCER,
    NDILIND_NB_DOSSIERS_A_ENJOINDRE, NDILIND_NB_DOSSIERS_A_RADIER, NDILIND_DATE_LAST_RELANCE, NDILIND_DATE_LAST_INJONCTION, NDILIND_DATE_LAST_RADIATION) VALUES
    (1400321, ''SDBE'', ''20260324 12:35:06'', 169, 5799, NULL, DATEADD(DAY, -100, @aujourdhui), DATEADD(DAY, -10, @aujourdhui), NULL),
    (1400322, ''SDCA'', ''20260324 12:35:35'', 0, 0, NULL, DATEADD(DAY, -5, @aujourdhui), DATEADD(DAY, -5, @aujourdhui), NULL),
    (1400323, ''SDUREE'', ''20260324 12:35:39'', 7, 13, NULL, DATEADD(DAY, -60, @aujourdhui), NULL, NULL),
    (1400324, ''S123-124'', ''20260324 12:35:40'', NULL, NULL, 4, NULL, NULL, NULL),
    (1400325, ''S123-125'', ''20260324 12:35:41'', 3, NULL, 2, DATEADD(DAY, -91, @aujourdhui), NULL, NULL),
    (1400326, ''S123-136'', ''20260324 12:35:42'', 0, NULL, 0, NULL, NULL, NULL),
    (1400327, ''SNONVIS'', ''20260324 12:35:43'', 9, 9, NULL, NULL, NULL, NULL), (1400328, ''SNOSAI'', ''20260324 12:35:44'', 9, 9, NULL, NULL, NULL, NULL);',
    N'@aujourdhui datetime', @aujourdhui;
