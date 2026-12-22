-- Jeu de LecteurComposition (« Composition », PROC_COMPO), lot 7 du plan « RIG v3 100 % fonctionnel » (plan-676a4b19).
-- Identifiants 1 702 xxx. Les tables des audiences ont les MEMES definitions que dans PROC_RETAUD.sql (le premier jeu joue les
-- cree, les suivants y ajoutent leurs colonnes), aux types de RIG_DEV (RigDatabase\dbo\Tables\*.sql) ; SIEGER (les juges d'une
-- composition) en plus. Ce qui est retenu ou ecarte, et pourquoi : PROC_COMPO.attendu ; recherches : PROC_COMPO.recherches.
IF OBJECT_ID(N'v2.JUGE') IS NULL
    CREATE TABLE v2.JUGE (JUG_ID_JUG int NOT NULL PRIMARY KEY, JUG_CIVILITE varchar(7) NOT NULL, JUG_NOM varchar(35) NOT NULL, JUG_PRENOM varchar(20) NULL);
IF COL_LENGTH('v2.JUGE', 'JUG_ACTIF') IS NULL ALTER TABLE v2.JUGE ADD JUG_ACTIF bit NOT NULL DEFAULT (1);
IF OBJECT_ID(N'v2.COMPOSITION') IS NULL
    CREATE TABLE v2.COMPOSITION (CMPST_ID_CMAUD int NOT NULL PRIMARY KEY, CMPST_ID_ADNC int NOT NULL, CMPST_NUM_ORDRE smallint NOT NULL,
        CMPST_ID_PRTRP int NULL, CMPST_ID_GRASS int NOT NULL, CMPST_ID_PRQTR int NULL, CMPST_PAR_DEFAUT bit NOT NULL);
IF COL_LENGTH('v2.JUGE', 'JUG_ABREGE') IS NULL ALTER TABLE v2.JUGE ADD JUG_ABREGE varchar(16) NULL;
-- SIEGER a sa cle SGR_ID_SGR, comme RIG_DEV (SIEGER.sql) : l'ecrivain garde la ligne d'un siegeant et n'en change que le juge.
IF OBJECT_ID(N'v2.SIEGER') IS NULL
    CREATE TABLE v2.SIEGER (SGR_ID_SGR int NOT NULL PRIMARY KEY, SGR_ID_CMAUD int NOT NULL, SGR_ID_JUG int NOT NULL, SGR_NUM_ORDRE smallint NOT NULL,
        SGR_TITRE_SIEGEANT varchar(3) NOT NULL);
IF OBJECT_ID(N'v2.PARQUETIER') IS NULL
    CREATE TABLE v2.PARQUETIER (PRQTR_ID_PRQTR int NOT NULL PRIMARY KEY, PRQTR_ABREGE varchar(16) NOT NULL, PRQTR_CIVILITE varchar(7) NOT NULL,
        PRQTR_NOM varchar(35) NOT NULL, PRQTR_PRENOM varchar(20) NULL, PRQTR_ACTIF bit NOT NULL DEFAULT (1));

-- La fenetre de RIG v2, [J+1 ; J+15] (PROC_COMPO.cs:139-140) : 1702101 a J+1 et 1702102 a J+15 (bornes retenues ; jumeaux ecartes :
-- 1702105 aujourd'hui, 1702106 a J+16) ; 1702103 a J+5 ; 1702104 un CABINET a J+5 (ecarte : type audience, PROC_COMPO.cs:134).
-- Compositions : 1702201 sur 1702102 avec un juge (Composée) ; 1702202 sur 1702103 sans juge (En cours) ; 1702101 sans (À composer).
-- Pour les recherches (dates fixes) : 1702110 le 05/06/2001 composee, chambre C17C ; 1702111 le 05/06/2001, chambre C17D.
-- Pour les gestes (PROC_COMPO.gestes, dates fixes de juillet 2001, hors de toute fenetre) : 1702120 sans composition ; 1702121 une
-- composition 1702204 (numero 2, pas par defaut, trois siegeants 1702601-1702603, parquetier P17A) ; 1702122 un cabinet ; 1702123
-- deux compositions. Juges J17A, J17B, J17C actifs ; J17X inactif ; J17D porte par deux juges. Greffiers G17A, G17B actifs, G17X
-- inactif ; parquetiers P17A actif, P17X inactif.
EXEC sp_executesql N'
INSERT INTO pcol.Chambre (Code, Libelle, AComposition) VALUES
    (''C17C'', ''Composition du banc'', 1), (''C17D'', ''Autre du banc'', 1);
INSERT INTO v2.JUGE (JUG_ID_JUG, JUG_CIVILITE, JUG_NOM, JUG_PRENOM, JUG_ACTIF) VALUES (1702301, ''MR'', ''JUGECOMPO'', ''Luc'', 1);
INSERT INTO v2.JUGE (JUG_ID_JUG, JUG_ABREGE, JUG_CIVILITE, JUG_NOM, JUG_PRENOM, JUG_ACTIF) VALUES
    (1702311, ''J17A'', ''MR'', ''JUGEA'', ''Paul'', 1), (1702312, ''J17B'', ''MME'', ''JUGEB'', ''Anne'', 1), (1702313, ''J17C'', ''MR'', ''JUGEC'', NULL, 1),
    (1702314, ''J17X'', ''MR'', ''JUGEX'', NULL, 0), (1702315, ''J17D'', ''MR'', ''JUGED'', NULL, 1), (1702316, ''J17D'', ''MME'', ''JUGEDBIS'', NULL, 1);
SET IDENTITY_INSERT ref.GreffierAssermente ON; INSERT INTO ref.GreffierAssermente (Id, Abrege, Civilite, Nom, EstActif) VALUES
    (1702501, ''G17Z'', ''MR'', ''GREFFIERZ'', 1), (1702511, ''G17A'', ''MME'', ''GREFFIERA'', 1), (1702512, ''G17B'', ''MR'', ''GREFFIERB'', 1),
    (1702513, ''G17X'', ''MR'', ''GREFFIERX'', 0); SET IDENTITY_INSERT ref.GreffierAssermente OFF;
-- Le cabinet 2400401 de Retires/PROC_CABINET.sql (joue avant) a pour greffier G17A, cree ici : pose ici (cle etrangere, PCOL-001).
UPDATE pcol.Audience SET IdGreffierAssermente = 1702511 WHERE Id = 2400401;
INSERT INTO v2.PARQUETIER (PRQTR_ID_PRQTR, PRQTR_ABREGE, PRQTR_CIVILITE, PRQTR_NOM, PRQTR_ACTIF) VALUES
    (1702701, ''P17A'', ''MME'', ''PARQUETA'', 1), (1702702, ''P17X'', ''MR'', ''PARQUETX'', 0);
SET IDENTITY_INSERT pcol.Audience ON; INSERT INTO pcol.Audience (Id, EstAudience, DateAudience, Heure, Chambre, TypeAudience) VALUES
    (1702101, 1, DATEADD(day, 1, @aujourdhui), ''09:00'', ''C17C'', ''AUD''), (1702102, 1, DATEADD(day, 15, @aujourdhui), ''14:00'', ''C17C'', ''AUD''),
    (1702103, 1, DATEADD(day, 5, @aujourdhui), ''09:00'', ''C17D'', ''AUD''), (1702104, 0, DATEADD(day, 5, @aujourdhui), ''10:00'', NULL, ''CAB''),
    (1702105, 1, @aujourdhui, ''09:00'', ''C17C'', ''AUD''), (1702106, 1, DATEADD(day, 16, @aujourdhui), ''09:00'', ''C17C'', ''AUD''),
    (1702110, 1, ''20010605'', ''09:00'', ''C17C'', ''AUD''), (1702111, 1, ''20010605'', ''14:00'', ''C17D'', ''AUD''),
    (1702120, 1, ''20010702'', ''09:00'', ''C17C'', ''AUD''), (1702121, 1, ''20010703'', ''09:00'', ''C17C'', ''AUD''), (1702122, 0, ''20010704'', ''10:00'', NULL, ''CAB''),
    (1702123, 1, ''20010705'', ''09:00'', ''C17C'', ''AUD''); SET IDENTITY_INSERT pcol.Audience OFF;
SET IDENTITY_INSERT pcol.AppelAffaire ON; INSERT INTO pcol.AppelAffaire (Id, IdInstance, NumeroOrdre, IdAudience, TypeClassement) VALUES (1702401, NULL, 1, 1702101, ''''), (1702402, NULL, 1, 1702110, ''''); SET IDENTITY_INSERT pcol.AppelAffaire OFF;
INSERT INTO v2.COMPOSITION (CMPST_ID_CMAUD, CMPST_ID_ADNC, CMPST_NUM_ORDRE, CMPST_ID_GRASS, CMPST_PAR_DEFAUT) VALUES
    (1702201, 1702102, 1, 1702501, 1), (1702202, 1702103, 1, 1702501, 1), (1702203, 1702110, 1, 1702501, 1),
    (1702205, 1702123, 1, 1702511, 1), (1702206, 1702123, 2, 1702511, 0);
INSERT INTO v2.COMPOSITION (CMPST_ID_CMAUD, CMPST_ID_ADNC, CMPST_NUM_ORDRE, CMPST_ID_GRASS, CMPST_ID_PRQTR, CMPST_PAR_DEFAUT) VALUES
    (1702204, 1702121, 2, 1702511, 1702701, 0);
INSERT INTO v2.SIEGER (SGR_ID_SGR, SGR_ID_CMAUD, SGR_ID_JUG, SGR_NUM_ORDRE, SGR_TITRE_SIEGEANT) VALUES
    (1702600, 1702201, 1702301, 1, ''P''), (1702604, 1702203, 1702301, 1, ''P''),
    (1702601, 1702204, 1702311, 1, ''PAU''), (1702602, 1702204, 1702312, 2, ''JAU''), (1702603, 1702204, 1702313, 3, ''JAU'');',
    N'@aujourdhui datetime', @aujourdhui;
