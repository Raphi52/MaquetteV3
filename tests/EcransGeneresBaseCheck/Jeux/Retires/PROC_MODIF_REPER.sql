-- Jeu de LecteurRepertoire et EcrivainRepertoire (« Répertoire », PROC_MODIF_REPER), lot 3 du plan « RIG v3 100 % fonctionnel »
-- (plan-676a4b19). Identifiants 1 315 xxx. Tables aux types de RIG_DEV (INFORMATION_SCHEMA.COLUMNS de SQL-DEV\DEV, lu le
-- 26/11/2026), creees si absentes, completees sinon ; lignes par sp_executesql (voir PROC_MJUD.sql).
-- Aucun mandataire postulant : v2.MANDATAIRE est la liste de PROC_MANDATAIRE (une ligne ajoutee ici entrerait dans son ecran).
-- La partie liee au repertorie 1315001 est posee par PROC_PARTIES.sql (1312102, joue apres ce jeu, avant les gestes).
-- Le client, le mandataire postulant et l'adresse des gestes sont ceux d'autres jeux, joues avant les gestes : le client
-- 1316601 MPCDIV (PROC_MPC.sql), le mandataire 1500101 ARD15 (PROC_MANDATAIRE.sql), l'adresse 1312501 (PROC_PARTIES.sql) --
-- une ligne ajoutee ici a rec.Client ou v2.MANDATAIRE entrerait dans les ecrans qui les listent.
IF OBJECT_ID(N'v2.REPERTORIE') IS NULL
    CREATE TABLE v2.REPERTORIE (PRTRP_ID_PRTRP int NOT NULL PRIMARY KEY, PRTRP_ABREGE varchar(16) NOT NULL, PRTRP_CIVILITE varchar(7) NOT NULL,
        PRTRP_DESIGNATION varchar(512) NULL, PRTRP_ADRESSE_MAIL varchar(70) NULL, PRTRP_ACTIF bit NOT NULL, PRTRP_ID_CLIEN int NULL,
        PRTRP_ID_MNDTR_POS int NULL, PRTRP_MODE_PRESENTATION varchar(3) NULL, PRTRP_TEXTE_ASSISTANCE nvarchar(max) NULL);
IF COL_LENGTH('v2.REPERTORIE', 'PRTRP_ID_ADRBS') IS NULL ALTER TABLE v2.REPERTORIE ADD PRTRP_ID_ADRBS int NULL;
-- Les dix autres zones de la fiche V2 (OPE_EDITION_MODIF_REPER.cs:401-412), aux types de RIG_DEV.
IF COL_LENGTH('v2.REPERTORIE', 'PRTRP_EDITION_JUGEMENT') IS NULL ALTER TABLE v2.REPERTORIE ADD PRTRP_EDITION_JUGEMENT varchar(5) NULL;
IF COL_LENGTH('v2.REPERTORIE', 'PRTRP_FORME_JURIDIQUE_UTI') IS NULL ALTER TABLE v2.REPERTORIE ADD PRTRP_FORME_JURIDIQUE_UTI varchar(10) NULL;
IF COL_LENGTH('v2.REPERTORIE', 'PRTRP_ORGANE') IS NULL ALTER TABLE v2.REPERTORIE ADD PRTRP_ORGANE varchar(32) NULL;
IF COL_LENGTH('v2.REPERTORIE', 'PRTRP_SIREN') IS NULL ALTER TABLE v2.REPERTORIE ADD PRTRP_SIREN varchar(10) NULL;
IF COL_LENGTH('v2.REPERTORIE', 'PRTRP_DATE_NAISSANCE') IS NULL ALTER TABLE v2.REPERTORIE ADD PRTRP_DATE_NAISSANCE datetime NULL;
IF COL_LENGTH('v2.REPERTORIE', 'PRTRP_NATIONALITE') IS NULL ALTER TABLE v2.REPERTORIE ADD PRTRP_NATIONALITE varchar(3) NULL;
IF COL_LENGTH('v2.REPERTORIE', 'PRTRP_PROFESSION') IS NULL ALTER TABLE v2.REPERTORIE ADD PRTRP_PROFESSION varchar(128) NULL;
IF COL_LENGTH('v2.REPERTORIE', 'PRTRP_TELEPHONE') IS NULL ALTER TABLE v2.REPERTORIE ADD PRTRP_TELEPHONE varchar(22) NULL;
IF COL_LENGTH('v2.REPERTORIE', 'PRTRP_FAX') IS NULL ALTER TABLE v2.REPERTORIE ADD PRTRP_FAX varchar(22) NULL;
IF COL_LENGTH('v2.REPERTORIE', 'PRTRP_TEXTE_ESQUALITE') IS NULL ALTER TABLE v2.REPERTORIE ADD PRTRP_TEXTE_ESQUALITE ntext NULL;
-- Leurs listes (Outils.makeSqlStandard : _VALEUR, _UTILISABLE_SAISIE). FORME_JURIDIQUE_UTI et NATIONALITE sont posees par
-- PROC_BE.sql (joue avant, ordre des noms) ; creees ici si absentes.
IF OBJECT_ID(N'v2.EDITION_JUGEMENT') IS NULL
    CREATE TABLE v2.EDITION_JUGEMENT (R_EDITIONJUG_VALEUR varchar(5) NOT NULL PRIMARY KEY, R_EDITIONJUG_UTILISABLE_SAISIE bit NULL);
IF OBJECT_ID(N'v2.MODE_PRESENTATION') IS NULL
    CREATE TABLE v2.MODE_PRESENTATION (R_MODEPRESEN_VALEUR varchar(3) NOT NULL PRIMARY KEY, R_MODEPRESEN_SAISIE_REPRESENTANT bit NULL,
        R_MODEPRESEN_SAISIE_ASSISTANT bit NULL);
IF COL_LENGTH('v2.MODE_PRESENTATION', 'R_MODEPRESEN_UTILISABLE_SAISIE') IS NULL ALTER TABLE v2.MODE_PRESENTATION ADD R_MODEPRESEN_UTILISABLE_SAISIE bit NULL;
IF OBJECT_ID(N'v2.MANDATAIRE') IS NULL
    CREATE TABLE v2.MANDATAIRE (MNDTR_ID_MNDTR int NOT NULL PRIMARY KEY, MNDTR_NOM varchar(128) NOT NULL, MNDTR_ACTIF bit NOT NULL);
IF COL_LENGTH('v2.MANDATAIRE', 'MNDTR_ABREGE') IS NULL ALTER TABLE v2.MANDATAIRE ADD MNDTR_ABREGE varchar(16) NULL;
IF OBJECT_ID(N'v2.CODE_AFFAIRE') IS NULL
    CREATE TABLE v2.CODE_AFFAIRE (R_CODEAFFAIR_VALEUR varchar(10) NOT NULL PRIMARY KEY, R_CODEAFFAIR_LIBELLE_ECRAN varchar(100) NOT NULL,
        R_CODEAFFAIR_TYPE_NUM_ROLE varchar(5) NULL, R_CODEAFFAIR_TYPE_INSTANCE varchar(2) NOT NULL);
IF COL_LENGTH('v2.CODE_AFFAIRE', 'R_CODEAFFAIR_ABREGE_DEMANDEUR') IS NULL ALTER TABLE v2.CODE_AFFAIRE ADD R_CODEAFFAIR_ABREGE_DEMANDEUR varchar(16) NULL;
IF OBJECT_ID(N'v2.PARTIE') IS NULL
    CREATE TABLE v2.PARTIE (PRT_ID_PRT int NOT NULL PRIMARY KEY, PRT_ID_INSTN int NOT NULL, PRT_NUM_ORDRE smallint NOT NULL,
        PRT_CIVILITE varchar(7) NOT NULL, PRT_DESIGNATION varchar(512) NULL, PRT_NOM varchar(512) NULL, PRT_SIREN varchar(10) NULL,
        PRT_MODE_PRESENTATION varchar(3) NULL, PRT_QUALIF_PARTIE varchar(5) NOT NULL, PRT_DATE_ACTE datetime NULL);
IF COL_LENGTH('v2.PARTIE', 'PRT_ID_PRTRP') IS NULL ALTER TABLE v2.PARTIE ADD PRT_ID_PRTRP int NULL;
IF COL_LENGTH('v2.PARTIE', 'PRT_ABREGE') IS NULL ALTER TABLE v2.PARTIE ADD PRT_ABREGE varchar(16) NULL;

-- Les modes de presentation, aux valeurs de RIG_DEV (MODE_PRESENTATION lue le 26/11/2026) : RA represente par avocat (saisie du
-- representant), EA en personne et assiste (saisie de l'assistant), EP present en personne (ni l'un ni l'autre : le client), R
-- « Représenté(e) par », le seul mode de RIG_DEV qui n'est plus utilisable en saisie (R_MODEPRESEN_UTILISABLE_SAISIE = 0).
EXEC sp_executesql N'
INSERT INTO v2.MODE_PRESENTATION (R_MODEPRESEN_VALEUR, R_MODEPRESEN_SAISIE_REPRESENTANT, R_MODEPRESEN_SAISIE_ASSISTANT, R_MODEPRESEN_UTILISABLE_SAISIE)
    VALUES (''RA'', 1, 0, 1), (''EA'', 0, 1, 1), (''EP'', 0, 0, 1), (''R'', 1, 0, 0);';

-- Editions de jugement, formes juridiques et nationalites, aux valeurs de RIG_DEV (lues le 26/11/2026) : D « par défaut », E
-- « expédition » (toutes les editions y sont utilisables) ; RL utilisable, SARL qui ne l'est plus ; FRA et ZZZ « autre » (non
-- utilisable), deja posees par PROC_BE.sql.
EXEC sp_executesql N'
INSERT INTO v2.EDITION_JUGEMENT (R_EDITIONJUG_VALEUR, R_EDITIONJUG_UTILISABLE_SAISIE) VALUES (''D'', 1), (''E'', 1);
UPDATE ref.FormeJuridique SET EstActif = CASE Code WHEN ''RL'' THEN 1 ELSE 0 END WHERE Code IN (''RL'', ''SARL'');
INSERT INTO ref.FormeJuridique (Code, EstActif) SELECT v.c, v.a FROM (VALUES (''RL'', 1), (''SARL'', 0)) AS v (c, a) WHERE NOT EXISTS (SELECT 1 FROM ref.FormeJuridique WHERE Code = v.c);
INSERT INTO ref.Nationalite (Code, EstActif)
    SELECT v.Valeur, v.Saisie FROM (VALUES (''FRA'', 1), (''ZZZ'', 0)) AS v (Valeur, Saisie)
    WHERE NOT EXISTS (SELECT 1 FROM ref.Nationalite AS n WHERE n.Code = v.Valeur);';

-- Les repertories. 1315001 represente par avocat (RA) : un client pose a tort, que Valider efface (OPE_EDITION_MODIF_REPER.cs:215-218),
-- et un texte d'assistance que RA ne demande pas. 1315002 inactif. 1315003 sans mode : client et texte effaces a la sauvegarde.
-- 1315004 en personne et assiste (EA) : son client (1316601) et son texte d'assistance restent ; son adresse 1312501.
-- Le code affaire RP13 a 1315001 pour demandeur ; il n'a pas de type de numero de role : aucune instance n'en entre dans MJUD.
-- Tous ont l'edition de jugement D, comme les 2 302 repertories de RIG_DEV qui n'ont pas E.
EXEC sp_executesql N'
INSERT INTO v2.REPERTORIE (PRTRP_ID_PRTRP, PRTRP_ABREGE, PRTRP_CIVILITE, PRTRP_DESIGNATION, PRTRP_ADRESSE_MAIL, PRTRP_ACTIF, PRTRP_ID_CLIEN,
    PRTRP_ID_MNDTR_POS, PRTRP_MODE_PRESENTATION, PRTRP_TEXTE_ASSISTANCE, PRTRP_ID_ADRBS, PRTRP_EDITION_JUGEMENT) VALUES
    (1315001, ''REP-ALPHA'', ''Me'', ''Cabinet Alpha'', ''alpha@banc.fr'', 1, 99, NULL, ''RA'', N''assiste par X'', NULL, ''D''),
    (1315002, ''REP-BETA'', ''M.'', ''Beta Conseil'', NULL, 0, NULL, NULL, NULL, NULL, NULL, ''D''),
    (1315003, ''REP-GAMMA'', ''Mme'', ''Gamma'', NULL, 1, 77, NULL, NULL, N''assistee par Y'', NULL, ''D''),
    (1315004, ''REP-DELTA'', ''M.'', ''Delta Assiste'', NULL, 1, 1316601, NULL, ''EA'', N''assiste par Z'', 1312501, ''D'');
INSERT INTO v2.CODE_AFFAIRE (R_CODEAFFAIR_VALEUR, R_CODEAFFAIR_LIBELLE_ECRAN, R_CODEAFFAIR_TYPE_NUM_ROLE, R_CODEAFFAIR_TYPE_INSTANCE, R_CODEAFFAIR_ABREGE_DEMANDEUR)
    VALUES (''RP13'', ''Code du repertorie du banc lot 3'', NULL, ''07'', ''REP-ALPHA'');';
