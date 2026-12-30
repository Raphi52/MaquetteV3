-- « Courriers en masse » (LecteurCourriersEnMasse, EcrivainCourriersEnMasse), lot 10 du plan « RIG v3 100 % fonctionnel » (plan-676a4b19).
-- Identifiants 2 000 2xx, roles 2026CM202xx, audiences 2000201+. Joue avant PROC_GCONV.sql, PROC_DCA_RELANCE.sql et PROC_PREAUD.sql : les
-- tables qu'ils creent aussi le sont ici avec LEURS definitions (aux types de RIG_DEV), s'il est le premier. La fenetre de la recherche par
-- defaut vient de PROC_PREAUD.sql (INTERV_AUD_DATE_MIN_PREAUD 30, MAX -25 : du jour -30 au jour -25). Les files et imprimantes de la sortie :
-- celles de PROC_GESTLOT.sql (BANC9_COURRIERS active, BANC9_DIRECT directe, AMI_BANC9 d'Amitel), jouees avant les gestes.
-- Ce qui est retenu ou ecarte, et pourquoi : PROC_COURRIERM.attendu.
IF OBJECT_ID(N'v2.PREVENTION') IS NULL
    CREATE TABLE v2.PREVENTION (PREVE_ID_PREVE int NOT NULL PRIMARY KEY, PREVE_NUM_PRV varchar(10) NULL, PREVE_NOM_AFFAIRE varchar(250) NULL);
IF OBJECT_ID(N'v2.MESURE') IS NULL
    CREATE TABLE v2.MESURE (MSINS_ID_MSINS int NOT NULL PRIMARY KEY, MSINS_ID_INSTN int NOT NULL, MSINS_ID_DCJDC int NOT NULL, MSINS_NUM_MESURE varchar(11) NULL);
-- La demande et la demande d'edition (definition de PROC_GCONV.sql ; les colonnes que l'ecrivain ecrit, s'il manque).
IF OBJECT_ID(N'v2.DEMANDE_EDITION') IS NULL
    CREATE TABLE v2.DEMANDE_EDITION (DMNED_ID_DMNED int NOT NULL PRIMARY KEY, DMNED_ID_DMND int NULL, DMNED_ID_DSRCS int NULL,
        DMNED_LOT varchar(255) NULL, DMNED_PHASE_TRAITEMENT varchar(10) NOT NULL, DMNED_DATE_PRE_EMISSION datetime NULL,
        DMNED_DESIGNATION_DESTINATAIRE varchar(255) NULL, DMNED_LIBELLE_DOCUMENT varchar(255) NOT NULL,
        DMNED_LIBELLE_ERREUR varchar(255) NULL, DMNED_DATE_CREATION datetime NULL, DMNED_ID_EMAIL_ENVOYE int NULL,
        DMNED_MODE_ENVOI int NULL);
IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_ID_DMND') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_ID_DMND int NULL;
IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_LOT') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_LOT varchar(255) NULL;
IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_IMPRIMANTE') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_IMPRIMANTE varchar(255) NULL;
IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_CODE_ENTITE_SOURCE') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_CODE_ENTITE_SOURCE varchar(16) NULL;
IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_VALEUR_ID_SOURCE') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_VALEUR_ID_SOURCE varchar(40) NULL;
-- Les parametres d'edition (definition de PROC_DCA_RELANCE.sql).
IF OBJECT_ID(N'v2.PARAMETRE_EDITION') IS NULL
    CREATE TABLE v2.PARAMETRE_EDITION (PRMED_CODE varchar(40) NOT NULL PRIMARY KEY, PRMED_LIBELLE varchar(100) NOT NULL,
        PRMED_RECTO_VERSO bit NOT NULL DEFAULT 0, PRMED_AFFICHER_AVANT_IMPRESSION bit NOT NULL DEFAULT 0, PRMED_CODE_CFECP varchar(50) NULL,
        PRMED_LISTE varchar(4000) NOT NULL DEFAULT '', PRMED_CODE_ENTITE_SOURCE varchar(16) NULL, PRMED_CODE_PROCESSUS varchar(40) NULL,
        PRMED_CODE_MAQUETTE varchar(40) NULL, PRMED_TYPE_GENERATION varchar(15) NULL, PRMED_NOMBRE_EXEMPLAIRES int NOT NULL DEFAULT 1,
        PRMED_READ_ONLY bit NOT NULL DEFAULT 0, PRMED_NUM_GROUPE_IMPRESSION varchar(30) NULL, PRMED_TRIBUNAL_DIGITAL_NATURE_DOC varchar(50) NULL);
IF OBJECT_ID(N'v2.IMPRIMANTE_EDITION') IS NULL
    CREATE TABLE v2.IMPRIMANTE_EDITION (IMPED_NOM_LOGIQUE varchar(100) NOT NULL PRIMARY KEY, IMPED_NOM_PHYSIQUE varchar(255) NULL, IMPED_ONLY_AMITEL bit NULL);

-- Les compteurs DMD (s'il manque) et les fiches et secondes editions des volets Instances (EDIT_INS) et Procedures (EDIT_PC). FICHE_PC
-- manque : « Générer la fiche » d'une procedure est refuse. Une imprimante du greffe et une d'Amitel.
EXEC sp_executesql N'
IF NOT EXISTS (SELECT 1 FROM num.Compteur WHERE Type = ''DMD'')
    INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, TailleChrono, Debut) VALUES (''DMD'', 2026, ''LAQC'', 2, ''D'', 5, 1);
INSERT INTO v2.PARAMETRE_EDITION (PRMED_CODE, PRMED_LIBELLE, PRMED_CODE_PROCESSUS, PRMED_TYPE_GENERATION) VALUES
    (''FICHE_INSTANCE'', ''Fiche instance'', ''EDIT_INS'', ''FUSION_RIG''),
    (''CONVOC20'', ''Convocation du banc lot 10'', ''EDIT_INS'', ''FUSION_RIG''),
    (''LETTREPC20'', ''Lettre procédure du banc lot 10'', ''EDIT_PC'', ''FUSION_RIG'');
INSERT INTO v2.IMPRIMANTE_EDITION (IMPED_NOM_LOGIQUE, IMPED_NOM_PHYSIQUE, IMPED_ONLY_AMITEL) VALUES
    (''Imprimante banc 10'', ''RL'', 0), (''Imprimante Amitel banc 10'', ''RL'', 1);
INSERT INTO jeu.TypeAffaireV2 (R_CODEAFFAIR_VALEUR, R_CODEAFFAIR_LIBELLE_ECRAN, R_CODEAFFAIR_TYPE_INSTANCE, R_CODEAFFAIR_SYNONYME) VALUES
    (''CM20'', ''Affaire du banc lot 10'', ''CX'', ''CM20'');';

-- Les audiences, en mai 1990 : hors de la fenetre par defaut (jour -30 a jour -25, PROC_PREAUD.sql) et de celles des autres ecrans
-- d'audience ; la recherche par leur date les choisit (PROC_COURRIERM.recherches). 2000201 et 2000204 le 14/05/1990 (une audience, un
-- cabinet), 2000202 le 15/05/1990, 2000203 le 13/05/1990.
EXEC sp_executesql N'
SET IDENTITY_INSERT pcol.Audience ON; INSERT INTO pcol.Audience (Id, DateAudience, Heure, EstAudience, TypeAudience) VALUES
    (2000201, ''1990-05-14'', ''09:00'', 1, ''AUD''), (2000202, ''1990-05-15'', ''09:00'', 1, ''AUD''),
    (2000203, ''1990-05-13'', ''09:00'', 1, ''AUD''), (2000204, ''1990-05-14'', ''14:00'', 0, ''CAB''); SET IDENTITY_INSERT pcol.Audience OFF;
INSERT INTO jeu.ProcedureCollectiveV2 (PRCLL_ID_PRCLL, PRCLL_NUM_PC, PRCLL_NOM_AFFAIRE, PRCLL_NUMERO_SOURCE, PRCLL_DATE_OUVERTURE) VALUES
    (2000201, ''2026PC2020'', ''COURRIER PC'', ''00000000-0000-0000-0000-000002000201'', ''2026-02-02'');
INSERT INTO jeu.InstanceV2 (INSTN_ID_INSTN, INSTN_NUM_ROLE, INSTN_NOM_COURANT, INSTN_CODE_AFFAIRE, INSTN_ID_PRCLL, INSTN_NUMERO_SOURCE) VALUES
    (2000201, ''2026CM20201'', ''COURRIER A'', ''CM20'', NULL, ''00000000-0000-0000-0000-000002000201''),
    (2000202, ''2026CM20202'', ''COURRIER B'', NULL, 2000201, NULL),
    (2000203, ''2026CM20203'', ''COURRIER C'', NULL, NULL, NULL),
    (2000204, ''2026CM20204'', ''COURRIER D'', NULL, NULL, NULL),
    (2000205, ''2026CM20205'', ''COURRIER E'', NULL, NULL, NULL);
SET IDENTITY_INSERT pcol.AppelAffaire ON; INSERT INTO pcol.AppelAffaire (Id, IdInstance, NumeroOrdre, IdAudience, NumeroAppel, TypeClassement) VALUES
    (2000201, 2000201, 1, 2000201, ''1'', ''''), (2000202, 2000202, 2, 2000201, ''2'', ''''), (2000203, 2000201, 3, 2000201, ''3'', ''''),
    (2000204, 2000203, 1, 2000202, ''1'', ''''), (2000205, 2000204, 1, 2000203, ''1'', ''''), (2000206, 2000205, 1, 2000204, ''1'', ''''); SET IDENTITY_INSERT pcol.AppelAffaire OFF;';

-- LES VOLETS PRÉVENTIONS ET MESURES (lot 10, apres la reception du chef) : une prevention et une mesure par leur numero
-- (MetierProcPrevention.cs:20-38, MetierProcMesure.cs:20-30). Elles viennent d'autres jeux, joues apres celui-ci : la prevention
-- 1311201 « 2026V13121 » (PROC_MDJUD.sql) et la mesure 1500901 « 2026M15901 » (PROC_MESIN.sql, AUT15, ouverte le 02/03/2026, instance
-- « MESIN ALPHA # MESIN BETA ») ; aucune ligne n'est ajoutee a PREVENTION ni a MESURE, que d'autres ecrans lisent sans filtre. Les
-- colonnes et tables que les deux requetes lisent, aux types de RIG_DEV (lu le 27/11/2026), s'il manque : ETRE_JUGE_COMM, GERER_PC,
-- MANDATAIRE_PC, JUGE et CODE_SOLUTION viennent de PROC_CHM.sql (joue avant) ; TYPE_MESURE a la definition de PROC_MESIN.sql (joue apres,
-- qui ne la recree pas), plus son synonyme.
IF COL_LENGTH('v2.PREVENTION', 'PREVE_DATE_OUVERTURE') IS NULL ALTER TABLE v2.PREVENTION ADD PREVE_DATE_OUVERTURE datetime NULL;
IF COL_LENGTH('v2.PREVENTION', 'PREVE_CODE_SOLUTION') IS NULL ALTER TABLE v2.PREVENTION ADD PREVE_CODE_SOLUTION varchar(5) NULL;
IF COL_LENGTH('v2.PREVENTION', 'PREVE_DATE_SOLUTION') IS NULL ALTER TABLE v2.PREVENTION ADD PREVE_DATE_SOLUTION datetime NULL;
IF COL_LENGTH('v2.PREVENTION', 'PREVE_CODE_CLOTURE') IS NULL ALTER TABLE v2.PREVENTION ADD PREVE_CODE_CLOTURE varchar(5) NULL;
IF COL_LENGTH('v2.PREVENTION', 'PREVE_DATE_CLOTURE') IS NULL ALTER TABLE v2.PREVENTION ADD PREVE_DATE_CLOTURE datetime NULL;
IF COL_LENGTH('v2.PREVENTION', 'PREVE_NUMERO_SOURCE') IS NULL ALTER TABLE v2.PREVENTION ADD PREVE_NUMERO_SOURCE varchar(36) NULL;
-- CODE_CLOTURE : celle du banc (Program.cs:143, sans libelle ni synonyme), completee.
IF COL_LENGTH('v2.MESURE', 'MSINS_TYPE_MESURE') IS NULL ALTER TABLE v2.MESURE ADD MSINS_TYPE_MESURE varchar(5) NULL;
IF COL_LENGTH('v2.MESURE', 'MSINS_NUMERO_SOURCE') IS NULL ALTER TABLE v2.MESURE ADD MSINS_NUMERO_SOURCE varchar(36) NULL;
IF COL_LENGTH('v2.MESURE', 'MSINS_DATE_OUVERTURE') IS NULL ALTER TABLE v2.MESURE ADD MSINS_DATE_OUVERTURE datetime NULL;
IF COL_LENGTH('v2.MESURE', 'MSINS_DATE_CLOTURE') IS NULL ALTER TABLE v2.MESURE ADD MSINS_DATE_CLOTURE datetime NULL;
IF OBJECT_ID(N'v2.TYPE_MESURE') IS NULL
    CREATE TABLE v2.TYPE_MESURE (R_TYPEMESURE_VALEUR varchar(5) NOT NULL PRIMARY KEY, R_TYPEMESURE_LIBELLE_ECRAN varchar(35) NOT NULL);
IF COL_LENGTH('v2.TYPE_MESURE', 'R_TYPEMESURE_SYNONYME') IS NULL ALTER TABLE v2.TYPE_MESURE ADD R_TYPEMESURE_SYNONYME varchar(16) NULL;
IF OBJECT_ID(N'v2.PARTICIPANT') IS NULL
    CREATE TABLE v2.PARTICIPANT (PRTCP_ID_PRTCP int NOT NULL PRIMARY KEY, PRTCP_ID_MSINS int NULL, PRTCP_NOM varchar(100) NOT NULL,
        PRTCP_COMPLEMENT_NOM varchar(100) NULL, PRTCP_ACTIF bit NOT NULL DEFAULT (1), PRTCP_NUM_ORDRE smallint NULL);
-- Les experts de la mesure 1500901 : l'actif (rang 1) est le premier participant ACTIF ; l'inactif, de rang 0, est ecarte (« PRTCP_ACTIF
-- = 1 », MetierProcMesure.cs:22) -- jumeau : l'actif.
EXEC sp_executesql N'
INSERT INTO v2.PARTICIPANT (PRTCP_ID_PRTCP, PRTCP_ID_MSINS, PRTCP_NOM, PRTCP_COMPLEMENT_NOM, PRTCP_ACTIF, PRTCP_NUM_ORDRE) VALUES
    (2000201, 1500901, ''EXPERT COURRIER'', ''BANC'', 1, 1), (2000202, 1500901, ''EXPERT INACTIF'', NULL, 0, 0);';
-- Les editions des deux volets : la fiche prevention (FICHE_PRV), deux secondes editions des preventions (EDIT_PRV) et une des mesures
-- (EDIT_MESUR) ; les reglages par defaut des preventions, LISTEPRV_2EDITION puis LISTEPR_2EDITION (le premier trouve l'emporte :
-- OPE_RESULTAT_COURRIERM_PREVENTION.cs:49-50, :58).
EXEC sp_executesql N'
INSERT INTO v2.PARAMETRE_EDITION (PRMED_CODE, PRMED_LIBELLE, PRMED_CODE_PROCESSUS, PRMED_TYPE_GENERATION) VALUES
    (''FICHE_PRV'', ''Fiche prévention'', ''EDIT_PRV'', ''FUSION_RIG''),
    (''LETTREPRV20'', ''Lettre prévention du banc lot 10'', ''EDIT_PRV'', ''FUSION_RIG''),
    (''AUTREPRV20'', ''Autre lettre prévention du banc'', ''EDIT_PRV'', ''FUSION_RIG''),
    (''EXPMES20'', ''Courrier à l''''expert du banc lot 10'', ''EDIT_MESUR'', ''FUSION_RIG'');';
INSERT INTO soc.Reglage (Code, Libelle, Valeur)
SELECT c, 'Banc EcransGeneresBase lot 10', v FROM (VALUES ('LISTEPRV_2EDITION', 'LETTREPRV20'), ('LISTEPR_2EDITION', 'AUTREPRV20')) AS r (c, v)
WHERE NOT EXISTS (SELECT 1 FROM soc.Reglage AS x WHERE x.Code = r.c);
