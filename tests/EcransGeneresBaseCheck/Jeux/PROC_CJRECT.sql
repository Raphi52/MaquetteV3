-- Jeu de LecteurCorrectionCasier et EcrivainCorrectionCasier (« Correction du casier judiciaire », PROC_CJRECT), lot 14 du
-- plan-0b5d53ce (04/12/2026). Casiers 14001xx, numeros 2026CJ014xx. Ce qui est retenu ou ecarte, et pourquoi : PROC_CJRECT.attendu.
-- Aucune ligne n'entre dans un autre ecran branche : CASIER_JUDICIAIRE, ETAT_CJN et CODE_REJET ne sont lus par aucun autre lecteur
-- (les demandes FNIG lisent CASIER_JUDICIAIRE_FNIG) ; les communes et les pays ajoutes ne sont lus que par recherche de code.
-- La demande CJRECT d'une correction (DMND_ID_AUTRE) : v2.DEMANDE est creee par PROC_DCA_INJ.sql, joue apres ce jeu ; sa colonne
-- DMND_ID_AUTRE est ajoutee par PROC_RNSURVDEMAT.sql (joue apres eux).
-- Les tables aux types de RIG_DEV (INFORMATION_SCHEMA.COLUMNS de SQL-DEV\DEV, lu le 04/12/2026), colonnes lues et ecrites ; l'Id du
-- casier (IDENTITY dans RIG_DEV) est ici une cle simple, pour poser les identifiants du jeu.
IF OBJECT_ID(N'v2.CASIER_JUDICIAIRE') IS NULL
    CREATE TABLE v2.CASIER_JUDICIAIRE (CSRJD_ID_CSRJD int NOT NULL PRIMARY KEY, CSRJD_ID_ACTRC int NULL, CSRJD_NUM_ORDRE smallint NOT NULL,
        CSRJD_SEXE varchar(1) NOT NULL, CSRJD_PATRONYME varchar(35) NOT NULL, CSRJD_PRENOMS_ETAT_CIVIL varchar(62) NOT NULL,
        CSRJD_NOM_USAGE varchar(35) NULL, CSRJD_DATE_NAISSANCE datetime NULL, CSRJD_DATE_NAISSANCE_NC varchar(4) NULL,
        CSRJD_LIEU_NAISSANCE varchar(50) NULL, CSRJD_DEPARTEMENT_NAISS varchar(3) NULL, CSRJD_ARROND_NAISSANCE varchar(2) NULL,
        CSRJD_PAYS varchar(3) NULL, CSRJD_NOM_PERE varchar(30) NULL, CSRJD_PRENOMS_PERE varchar(25) NULL, CSRJD_NOM_MERE varchar(30) NULL,
        CSRJD_PRENOMS_MERE varchar(25) NULL, CSRJD_DATE_RECEP_REJET datetime NULL, CSRJD_CODE_REJET varchar(10) NULL,
        CSRJD_ETAT_CJN varchar(2) NULL, CSRJD_ETAT_INFO varchar(1) NOT NULL, CSRJD_NUM_CHRONO varchar(11) NULL, CSRJD_COM_INSEE varchar(6) NULL,
        CSRJD_CODE_MOTIF varchar(5) NULL);
IF OBJECT_ID(N'v2.ETAT_CJN') IS NULL
    CREATE TABLE v2.ETAT_CJN (R_ETATCJN_VALEUR varchar(2) NOT NULL PRIMARY KEY, R_ETATCJN_LIBELLE_ECRAN varchar(35) NOT NULL);
IF OBJECT_ID(N'v2.CODE_REJET') IS NULL
    CREATE TABLE v2.CODE_REJET (R_CODEREJET_VALEUR varchar(10) NOT NULL PRIMARY KEY, R_CODEREJET_LIBELLE_ECRAN varchar(100) NOT NULL);
-- Les pays, a l'identique des jeux qui les creent plus loin (PROC_DBE_INJ.sql, PROC_DBE_RELANCE.sql).
IF OBJECT_ID(N'v2.PAYS') IS NULL CREATE TABLE v2.PAYS (R_PAYS_VALEUR varchar(3) NOT NULL PRIMARY KEY, R_PAYS_CEE bit NULL);
-- Les communes : la table de PROC_BE.sql (joue avant), completee des colonnes que lisent 0GCOMINSEE et 0CJNPOSTE.
IF OBJECT_ID(N'v2.COMMUNE') IS NULL
    CREATE TABLE v2.COMMUNE (R_COMMUNE_ID_COMMN int NOT NULL PRIMARY KEY, R_COMMUNE_COMMUNE varchar(50) NULL, R_COMMUNE_CODE_POSTAL varchar(6) NOT NULL,
        R_COMMUNE_DEPARTEMENT varchar(3) NULL);
IF COL_LENGTH('v2.COMMUNE', 'R_COMMUNE_CODE_INSEE') IS NULL ALTER TABLE v2.COMMUNE ADD R_COMMUNE_CODE_INSEE varchar(5) NULL;
IF COL_LENGTH('v2.COMMUNE', 'R_COMMUNE_ARRONDISSEMENT') IS NULL ALTER TABLE v2.COMMUNE ADD R_COMMUNE_ARRONDISSEMENT varchar(2) NULL;
IF COL_LENGTH('v2.COMMUNE', 'R_COMMUNE_CJN_COURRIER') IS NULL ALTER TABLE v2.COMMUNE ADD R_COMMUNE_CJN_COURRIER bit NULL;

EXEC sp_executesql N'
-- Les etats du casier et les codes rejet utilises, aux libelles de RIG_DEV (ETAT_CJN et CODE_REJET lus le 04/12/2026).
INSERT INTO v2.ETAT_CJN (R_ETATCJN_VALEUR, R_ETATCJN_LIBELLE_ECRAN)
SELECT v.v, v.l FROM (VALUES (''0'', ''à envoyer par la poste''), (''1'', ''à envoyer CJN''), (''2'', ''rejet casier (à corriger)''),
    (''8'', ''pas de casier'')) AS v (v, l) WHERE NOT EXISTS (SELECT 1 FROM v2.ETAT_CJN AS e WHERE e.R_ETATCJN_VALEUR = v.v);
INSERT INTO v2.CODE_REJET (R_CODEREJET_VALEUR, R_CODEREJET_LIBELLE_ECRAN)
SELECT v.v, v.l FROM (VALUES (''12'', ''nom patronymique alphabétique''), (''22'', ''ville étrangère alphabétique''),
    (''34'', ''code insee naissance inconnu''), (''40'', ''format date de naissance'')) AS v (v, l)
WHERE NOT EXISTS (SELECT 1 FROM v2.CODE_REJET AS c WHERE c.R_CODEREJET_VALEUR = v.v);
INSERT INTO v2.PAYS (R_PAYS_VALEUR, R_PAYS_CEE)
SELECT v.p, v.c FROM (VALUES (''FRA'', 1), (''AFG'', 0)) AS v (p, c) WHERE NOT EXISTS (SELECT 1 FROM v2.PAYS WHERE R_PAYS_VALEUR = v.p);
-- Les communes : TULLE (19), LYON 3e (69, arrondissement 03), FORT DE FRANCE (972, traitee par courrier par le casier national :
-- R_COMMUNE_CJN_COURRIER = 1), SAINT FLOUR (15) pour la recherche « ST » -> « SAINT ». Codes INSEE de RIG_DEV.
INSERT INTO v2.COMMUNE (R_COMMUNE_ID_COMMN, R_COMMUNE_COMMUNE, R_COMMUNE_CODE_POSTAL, R_COMMUNE_DEPARTEMENT, R_COMMUNE_CODE_INSEE,
                        R_COMMUNE_ARRONDISSEMENT, R_COMMUNE_CJN_COURRIER) VALUES
    (1400001, ''TULLE'', ''19000'', ''19'', ''19272'', NULL, 0), (1400002, ''LYON'', ''69003'', ''69'', ''69383'', ''03'', 0),
    (1400003, ''FORT DE FRANCE'', ''97200'', ''972'', ''97209'', NULL, 1), (1400004, ''SAINT FLOUR'', ''15100'', ''15'', ''15187'', NULL, 0);
INSERT INTO v2.CASIER_JUDICIAIRE (CSRJD_ID_CSRJD, CSRJD_NUM_ORDRE, CSRJD_SEXE, CSRJD_PATRONYME, CSRJD_PRENOMS_ETAT_CIVIL, CSRJD_NOM_USAGE,
    CSRJD_DATE_NAISSANCE, CSRJD_LIEU_NAISSANCE, CSRJD_DEPARTEMENT_NAISS, CSRJD_ARROND_NAISSANCE, CSRJD_PAYS, CSRJD_NOM_PERE, CSRJD_PRENOMS_PERE,
    CSRJD_NOM_MERE, CSRJD_PRENOMS_MERE, CSRJD_DATE_RECEP_REJET, CSRJD_CODE_REJET, CSRJD_ETAT_CJN, CSRJD_ETAT_INFO, CSRJD_NUM_CHRONO,
    CSRJD_COM_INSEE, CSRJD_CODE_MOTIF) VALUES
    -- rejete (nom patronymique alphabetique : un chiffre dans le nom), au RCS, ne a TULLE : a corriger (blocs 4 et 5 du .gestes)
    (1400101, 1, ''M'', ''DUPONT1'', ''Jean'', NULL, ''19800501'', ''TULLE'', ''19'', NULL, ''FRA'', ''DUPONT'', ''Paul'', ''MARTIN'', ''Anne'',
     DATEADD(DAY, -2, @aujourdhui), ''1200000000'', ''2'', ''1'', ''2026CJ01401'', ''00000'', ''IRC''),
    -- rejete (code insee inconnu : « TULE »), agent commercial : le lieu reste en rouge (bloc 6)
    (1400102, 1, ''F'', ''LEROY'', ''Marie Claire'', ''DURAND'', ''19750312'', ''TULE'', ''19'', NULL, ''FRA'', NULL, NULL, NULL, NULL,
     DATEADD(DAY, -3, @aujourdhui), ''3400000000'', ''2'', ''1'', ''2026CJ01402'', ''00000'', ''IRAC''),
    -- rejete (22 ville etrangere alphabetique, 99 inconnu de CODE_REJET), sans registre : « Registre a saisir » (bloc 7)
    (1400103, 1, ''M'', ''KARIMI'', ''Ahmad'', NULL, ''19900101'', ''KABUL 3'', NULL, NULL, ''AFG'', NULL, NULL, NULL, NULL,
     DATEADD(DAY, -4, @aujourdhui), ''2299000000'', ''2'', ''1'', ''2026CJ01403'', ''00000'', NULL),
    -- pas de casier (etat 8), jamais corrige : ecarte de la file -- jumeau retenu 1400101 ; la recherche le trouve (.recherches)
    (1400105, 1, ''F'', ''BLANC'', ''Lucie'', NULL, ''19850707'', ''TULLE'', ''19'', NULL, ''FRA'', NULL, NULL, NULL, NULL,
     NULL, NULL, ''8'', ''1'', ''2026CJ01405'', ''19272'', ''IRC''),
    -- rejete sans motif (que des « 00 »), ne a FORT DE FRANCE (972) : corrige « a envoyer CJN », il passe « a envoyer par la poste » (bloc 10)
    (1400106, 1, ''M'', ''LUCIEN'', ''Marc'', NULL, ''19700220'', ''FORT DE FRANCE'', ''972'', NULL, ''FRA'', NULL, NULL, NULL, NULL,
     DATEADD(DAY, -5, @aujourdhui), ''0000000000'', ''2'', ''1'', ''2026CJ01406'', ''00000'', ''IRC''),
    -- rejete (format date de naissance), ne a LYON : un arrondissement hors 1-20 reste en rouge (bloc 8)
    (1400107, 1, ''F'', ''GIRARD'', ''Julie'', NULL, ''19920909'', ''LYON'', ''69'', ''03'', ''FRA'', NULL, NULL, NULL, NULL,
     DATEADD(DAY, -6, @aujourdhui), ''4000000000'', ''2'', ''1'', ''2026CJ01407'', ''00000'', ''IRAC'');',
    N'@aujourdhui datetime', @aujourdhui;
