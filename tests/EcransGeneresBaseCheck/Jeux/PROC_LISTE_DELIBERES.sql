-- Jeu de LecteurListeDeliberes (« Délibérés », PROC_LISTE_DELIBERES), lot 7 du plan « RIG v3 100 % fonctionnel » (plan-676a4b19).
-- Identifiants 1 701 xxx, roles 2026x171xx, sans code affaire (hors des listes d'instances des autres lots). Les tables des
-- audiences ont les MEMES definitions que dans PROC_RETAUD.sql (le premier jeu joue les cree, les suivants y ajoutent leurs
-- colonnes), aux types de RIG_DEV (RigDatabase\dbo\Tables\*.sql), plus les colonnes de la decision judiciaire et de l'instance que la
-- liste lit. La date de reference de RIG v2 est le dernier jour du mois precedent (frmListeDelibere.cs:61-63) : @ref, ci-dessous.
-- Ce qui est retenu ou ecarte, et pourquoi : PROC_LISTE_DELIBERES.attendu.
IF OBJECT_ID(N'v2.DECISION_JUDICIAIRE') IS NULL
    CREATE TABLE v2.DECISION_JUDICIAIRE (DCJDC_ID_DCJDC int NOT NULL PRIMARY KEY, DCJDC_ID_INSTN int NOT NULL, DCJDC_NUM_ORDRE smallint NOT NULL);
IF COL_LENGTH('v2.DECISION_JUDICIAIRE', 'DCJDC_DATE_PREVUE') IS NULL ALTER TABLE v2.DECISION_JUDICIAIRE ADD DCJDC_DATE_PREVUE datetime NULL;
IF COL_LENGTH('v2.DECISION_JUDICIAIRE', 'DCJDC_DATE') IS NULL ALTER TABLE v2.DECISION_JUDICIAIRE ADD DCJDC_DATE datetime NULL;
IF COL_LENGTH('v2.DECISION_JUDICIAIRE', 'DCJDC_TYPE_DECISION') IS NULL ALTER TABLE v2.DECISION_JUDICIAIRE ADD DCJDC_TYPE_DECISION varchar(10) NULL;
IF COL_LENGTH('v2.DECISION_JUDICIAIRE', 'DCJDC_LOCALISATION') IS NULL ALTER TABLE v2.DECISION_JUDICIAIRE ADD DCJDC_LOCALISATION varchar(100) NULL;

-- Codes : DL17 delibere (DELIBERE = 1, REPOUSSE = 0), DR17 delibere repousse (ecarte de la date de delibere, :141). Un type de
-- decision JGT17 (synonyme JGT). Le juge de 1701001.
EXEC sp_executesql N'
INSERT INTO jeu.TypePlumitifV2 (R_CODEPLUMIT_VALEUR, R_CODEPLUMIT_LIBELLE_ECRAN, R_CODEPLUMIT_DELIBERE, R_CODEPLUMIT_DELIBERE_REPOUSSE)
    VALUES (''DL17'', ''Délibéré du banc'', 1, 0), (''DR17'', ''Délibéré repoussé du banc'', 1, 1);
INSERT INTO jeu.TypeClassementV2 (R_TYPECLASSE_VALEUR, R_TYPECLASSE_LIBELLE_ECRAN, R_TYPECLASSE_PRONONCE) VALUES (''TD17'', ''Délibérés du banc'', 0);
INSERT INTO jeu.TypeDecisionV2 (R_TYPEDECISI_VALEUR, R_TYPEDECISI_LIBELLE_ECRAN, R_TYPEDECISI_SYNONYME) VALUES (''JGT17'', ''Jugement du banc'', ''JGT'');
INSERT INTO jeu.JugeV2 (JUG_ID_JUG, JUG_CIVILITE, JUG_NOM, JUG_PRENOM, JUG_ACTIF) VALUES (1701301, ''MME'', ''JUGEDELIB'', ''Anne'', 1);';

-- Les instances, enrolees 200 jours avant la reference, contentieux (07) sauf 1701005 (PC, 08) ; 1701007 enrolee apres la
-- reference. 1701009 est jointe a 1701001. Les audiences de delibere et leurs appels au code DL17, sauf 1701006 (DR17 seul).
-- 1701003 : une decision RENDUE 10 jours avant la reference, apres son delibere. 1701004 : une decision PREVUE 5 jours apres.
-- 1701108 est un CABINET (la liste ne filtre pas le mode) : a ref + 3, une audience tomberait dans la fenetre du retour
-- d'audience (PROC_RETAUD.attendu, [J-10 ; J]).
-- fix-ok: calcule -- @ref est entre J-31 et J-1, donc ref + 3 est entre J-28 et J+2 : du 4 au 13 du mois, une AUDIENCE a ref + 3
-- entrait dans la fenetre de PROC_RETAUD et y ajoutait une ligne ; en cabinet, elle n'y entre pas (mode audience par defaut).
EXEC sp_executesql N'
DECLARE @ref datetime = DATEADD(day, -DAY(@aujourdhui), @aujourdhui);
INSERT INTO jeu.InstanceV2 (INSTN_ID_INSTN, INSTN_NUM_ROLE, INSTN_NOM_COURANT, INSTN_TYPE_INSTANCE, INSTN_DATE_ENROLEMENT, INSTN_ID_JUG,
    INSTN_ID_INSTN_INSTANCE_PRINCIPA) VALUES
    (1701001, ''2026J17101'', ''DELIB A'', ''07'', DATEADD(day, -200, @ref), 1701301, NULL),
    (1701002, ''2026J17102'', ''DELIB B'', ''07'', DATEADD(day, -200, @ref), NULL, NULL),
    (1701003, ''2026J17103'', ''DELIB C'', ''07'', DATEADD(day, -200, @ref), NULL, NULL),
    (1701004, ''2026J17104'', ''DELIB D'', ''07'', DATEADD(day, -200, @ref), NULL, NULL),
    (1701005, ''2026P17105'', ''DELIB PC'', ''08'', DATEADD(day, -200, @ref), NULL, NULL),
    (1701006, ''2026J17106'', ''DELIB REPOUSSE'', ''07'', DATEADD(day, -200, @ref), NULL, NULL),
    (1701007, ''2026J17107'', ''DELIB ENROLEE APRES'', ''07'', DATEADD(day, 1, @ref), NULL, NULL),
    (1701008, ''2026J17108'', ''DELIB APRES REF'', ''07'', DATEADD(day, -200, @ref), NULL, NULL),
    (1701009, ''2026J17109'', ''DELIB JOINTE'', ''07'', DATEADD(day, -200, @ref), NULL, 1701001);
SET IDENTITY_INSERT pcol.Audience ON; INSERT INTO pcol.Audience (Id, EstAudience, DateAudience, Heure, Chambre, TypeAudience) VALUES
    (1701101, 1, DATEADD(day, -60, @ref), ''09:00'', NULL, ''AUD''), (1701102, 1, DATEADD(day, -59, @ref), ''09:00'', NULL, ''AUD''),
    (1701103, 1, DATEADD(day, -90, @ref), ''09:00'', NULL, ''AUD''), (1701108, 0, DATEADD(day, 3, @ref), ''09:00'', NULL, ''CAB''); SET IDENTITY_INSERT pcol.Audience OFF;
SET IDENTITY_INSERT pcol.AppelAffaire ON; INSERT INTO pcol.AppelAffaire (Id, IdInstance, NumeroOrdre, IdAudience, TypeClassement, EtatPreparation,
    EtatRetour, CodePlumitif) VALUES
    (1701201, 1701001, 1, 1701101, ''TD17'', ''0'', ''M'', ''DL17''), (1701202, 1701002, 1, 1701102, ''TD17'', ''0'', ''M'', ''DL17''),
    (1701203, 1701003, 1, 1701103, ''TD17'', ''0'', ''M'', ''DL17''), (1701204, 1701004, 1, 1701103, ''TD17'', ''0'', ''M'', ''DL17''),
    (1701205, 1701005, 1, 1701103, ''TD17'', ''0'', ''M'', ''DL17''), (1701206, 1701006, 1, 1701103, ''TD17'', ''0'', ''M'', ''DR17''),
    (1701207, 1701007, 1, 1701103, ''TD17'', ''0'', ''M'', ''DL17''), (1701208, 1701008, 1, 1701108, ''TD17'', ''0'', ''M'', ''DL17''); SET IDENTITY_INSERT pcol.AppelAffaire OFF;
INSERT INTO v2.DECISION_JUDICIAIRE (DCJDC_ID_DCJDC, DCJDC_ID_INSTN, DCJDC_NUM_ORDRE, DCJDC_DATE_PREVUE, DCJDC_DATE, DCJDC_TYPE_DECISION,
    DCJDC_LOCALISATION) VALUES
    (1701401, 1701003, 1, NULL, DATEADD(day, -10, @ref), ''JGT17'', NULL),
    (1701402, 1701004, 1, DATEADD(day, 5, @ref), NULL, ''JGT17'', ''Salle 2'');', N'@aujourdhui datetime', @aujourdhui;
