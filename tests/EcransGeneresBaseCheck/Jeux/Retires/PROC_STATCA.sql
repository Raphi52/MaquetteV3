-- « Statistiques cour d'appel » (LecteurStatistiquesCourAppel) : les colonnes qu'il lit, aux types de RIG_DEV (lu le
-- 26/11/2026), et des affaires de MARS 1971, une periode qu'aucun autre jeu ne touche : PROC_STATCA.recherches y calcule le
-- tableau, cellule par cellule. Les quatre lignes de la periode par defaut (PROC_STATCA.attendu) comptent aussi les instances
-- des autres jeux : elles n'y sont comparees que par leur categorie et leur periode, jamais par leurs chiffres.
-- Pas de procedure collective ici : PROC_MPC lit toutes celles de la base (decision du lot 3) ; les quatre compteurs du haut
-- de l'ecran sont controles contre RIG v2 sur RIG_DEV (statca_v2.sortie.txt / statca_v3.sortie.txt du compte rendu du lot 9).
IF OBJECT_ID(N'v2.INSTANCE') IS NULL
    CREATE TABLE v2.INSTANCE (INSTN_ID_INSTN int NOT NULL PRIMARY KEY, INSTN_NUM_ROLE varchar(11) NULL, INSTN_NOM_COURANT varchar(250) NULL);
IF COL_LENGTH('v2.INSTANCE', 'INSTN_DATE_ENROLEMENT') IS NULL ALTER TABLE v2.INSTANCE ADD INSTN_DATE_ENROLEMENT datetime NULL;
IF OBJECT_ID(N'v2.DECISION_JUDICIAIRE') IS NULL
    CREATE TABLE v2.DECISION_JUDICIAIRE (DCJDC_ID_DCJDC int NOT NULL PRIMARY KEY, DCJDC_ID_INSTN int NOT NULL, DCJDC_NUM_ORDRE smallint NOT NULL);
IF COL_LENGTH('v2.DECISION_JUDICIAIRE', 'DCJDC_DATE') IS NULL ALTER TABLE v2.DECISION_JUDICIAIRE ADD DCJDC_DATE datetime NULL;
IF COL_LENGTH('v2.DECISION_JUDICIAIRE', 'DCJDC_DATE_PREVUE') IS NULL ALTER TABLE v2.DECISION_JUDICIAIRE ADD DCJDC_DATE_PREVUE datetime NULL;
IF COL_LENGTH('v2.DECISION_JUDICIAIRE', 'DCJDC_AVANT_DIRE_DROIT') IS NULL ALTER TABLE v2.DECISION_JUDICIAIRE ADD DCJDC_AVANT_DIRE_DROIT varchar(1) NULL;
IF COL_LENGTH('v2.DECISION_JUDICIAIRE', 'DCJDC_TYPE_DECISION') IS NULL ALTER TABLE v2.DECISION_JUDICIAIRE ADD DCJDC_TYPE_DECISION varchar(10) NULL;
IF COL_LENGTH('v2.DECISION_JUDICIAIRE', 'DCJDC_ID_APPAF_DELIBERER') IS NULL ALTER TABLE v2.DECISION_JUDICIAIRE ADD DCJDC_ID_APPAF_DELIBERER int NULL;
IF COL_LENGTH('v2.DECISION_JUDICIAIRE', 'DCJDC_ID_APPAF_PRONONCER') IS NULL ALTER TABLE v2.DECISION_JUDICIAIRE ADD DCJDC_ID_APPAF_PRONONCER int NULL;
IF OBJECT_ID(N'v2.TYPE_DECISION') IS NULL
    CREATE TABLE v2.TYPE_DECISION (R_TYPEDECISI_VALEUR varchar(10) NOT NULL PRIMARY KEY, R_TYPEDECISI_LIBELLE_ECRAN varchar(100) NOT NULL);
IF COL_LENGTH('v2.TYPE_DECISION', 'R_TYPEDECISI_SURSIS_STATUER') IS NULL ALTER TABLE v2.TYPE_DECISION ADD R_TYPEDECISI_SURSIS_STATUER bit NULL;
IF COL_LENGTH('v2.TYPE_DECISION', 'R_TYPEDECISI_ADD_EXPERTISE') IS NULL ALTER TABLE v2.TYPE_DECISION ADD R_TYPEDECISI_ADD_EXPERTISE bit NULL;
-- Les colonnes des quatre compteurs (OPE_GENERER.cs:146-174), sur PROCEDURE_COLLECTIVE que d'autres jeux creent.

-- Les types de decision du banc : une decision « terminante » (ni sursis a statuer, ni expertise, ni avant-dire-droit,
-- OPE_GENERER.cs:187), un sursis a statuer (un jugement ADD, :375-432).
EXEC sp_executesql N'
INSERT INTO v2.TYPE_DECISION (R_TYPEDECISI_VALEUR, R_TYPEDECISI_LIBELLE_ECRAN, R_TYPEDECISI_SURSIS_STATUER, R_TYPEDECISI_ADD_EXPERTISE) VALUES
    (''B9TERM'', ''Jugement du banc 9'', 0, 0), (''B9SURS'', ''Sursis du banc 9'', 1, 0);';

-- Mars 1971 (01/03 au 31/03). Contentieux general (role J) :
--   J01 enrolee avant le debut, sans decision : EN COURS (B) ; jumeau refuse J02, enrolee avant, terminee le 15/02 (avant le debut).
--   J03 enrolee le 05/03 : NOUVELLE (C), terminee le 20/03 : TERMINEE (D), deliberee le 10/01 et prononcee le 20/03, deux mois
--       complets : DELIBERE DE PLUS DE DEUX MOIS (G). Jumeau refuse de C : J04, enrolee le 01/04 (apres la fin).
--   J05 enrolee avant, un sursis a statuer prevu le 10/03 : JUGEMENT ADD (E), et toujours en cours au debut (B).
--   J06 enrolee avant, appelee au plumitif « dX » sans decision : A DELIVRER (H), et en cours (B) ; jumeau refuse J07, plumitif
--       « di » (exclu, :528-577), en cours (B).
--   J08 enrolee avant, terminee le 25/03 (D), deliberee le 01/02 et prononcee le 25/03 : un seul mois complet, jumeau refuse de G ;
--       en cours au debut (B : sa decision suit le debut).
--   => B 5 (J01 J05 J06 J07 J08), C 1, D 2 (J03 J08), E 1, F = 5 + 1 - (2 + 1) = 3, G 1, H 1.
-- Procedure collective (role F) : F01 enrolee le 02/03 (C 1), plumitif « dp » sans decision (H 1) ; F = 1.
-- Referes (role R) : R01 enrolee le 20/01, sans decision (B 1), plumitif « df » (H 1) ; F = 1.
-- Injonctions de payer (role IP) : P01 enrolee le 03/03 (C 1), plumitif « d1 » sans decision : G et H valent 0 pour les IP
--   (:457-577, jumeau de H : J06) ; F = 1.
EXEC sp_executesql N'
INSERT INTO v2.INSTANCE (INSTN_ID_INSTN, INSTN_NUM_ROLE, INSTN_NOM_COURANT, INSTN_DATE_ENROLEMENT) VALUES
    (1909101, ''1971J190901'', ''STATCA J01'', ''19710110''), (1909102, ''1971J190902'', ''STATCA J02'', ''19710111''),
    (1909103, ''1971J190903'', ''STATCA J03'', ''19710305''), (1909104, ''1971J190904'', ''STATCA J04'', ''19710401''),
    (1909105, ''1971J190905'', ''STATCA J05'', ''19710201''), (1909106, ''1971J190906'', ''STATCA J06'', ''19710202''),
    (1909107, ''1971J190907'', ''STATCA J07'', ''19710203''), (1909108, ''1971J190908'', ''STATCA J08'', ''19710204''),
    (1909111, ''1971F190911'', ''STATCA F01'', ''19710302''), (1909121, ''1971R190921'', ''STATCA R01'', ''19710120''),
    (1909131, ''1971IP19093'', ''STATCA P01'', ''19710303'');
SET IDENTITY_INSERT pcol.Audience ON; INSERT INTO pcol.Audience (Id, DateAudience, TypeAudience) VALUES
    (1909141, ''19710110'', ''AUD''), (1909142, ''19710320'', ''AUD''), (1909143, ''19710201'', ''AUD''), (1909144, ''19710325'', ''AUD''), (1909145, ''19710305'', ''AUD''); SET IDENTITY_INSERT pcol.Audience OFF;
SET IDENTITY_INSERT pcol.AppelAffaire ON; INSERT INTO pcol.AppelAffaire (Id, IdInstance, NumeroOrdre, IdAudience, CodePlumitif, TypeClassement) VALUES
    (1909151, 1909103, 1, 1909141, NULL, ''''), (1909152, 1909103, 2, 1909142, NULL, ''''),
    (1909153, 1909108, 1, 1909143, NULL, ''''), (1909154, 1909108, 2, 1909144, NULL, ''''),
    (1909155, 1909106, 1, 1909145, ''dX'', ''''), (1909156, 1909107, 1, 1909145, ''di'', ''''),
    (1909157, 1909111, 1, 1909145, ''dp'', ''''), (1909158, 1909121, 1, 1909145, ''df'', ''''), (1909159, 1909131, 1, 1909145, ''d1'', ''''); SET IDENTITY_INSERT pcol.AppelAffaire OFF;
INSERT INTO v2.DECISION_JUDICIAIRE (DCJDC_ID_DCJDC, DCJDC_ID_INSTN, DCJDC_NUM_ORDRE, DCJDC_DATE, DCJDC_DATE_PREVUE, DCJDC_TYPE_DECISION,
    DCJDC_AVANT_DIRE_DROIT, DCJDC_ID_APPAF_DELIBERER, DCJDC_ID_APPAF_PRONONCER) VALUES
    (1909161, 1909102, 1, ''19710215'', ''19710215'', ''B9TERM'', ''0'', NULL, NULL),
    (1909162, 1909103, 1, ''19710320'', ''19710320'', ''B9TERM'', ''0'', 1909151, 1909152),
    (1909163, 1909105, 1, NULL, ''19710310'', ''B9SURS'', ''0'', NULL, NULL),
    (1909164, 1909108, 1, ''19710325'', ''19710325'', ''B9TERM'', ''0'', 1909153, 1909154);';
