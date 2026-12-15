-- Jeu de LecteurClientsDivers et EcrivainClientsDivers (« Clients divers », PROC_CLIDIVERS), lot 45 du plan-0b5d53ce (11/12/2026). Source :
-- frmGestClienDivers.frm (cmdRecherche_Click :2011-2154, CmdMiseAjour_Click :1889-2010, FusionClientDivers :3794-3889). Identifiants 25452xx
-- (clients) ; la facture, l'encaissement, l'affaire et la demande de DI45D sont écrits par PROC_TROPPERCU.sql (leurs tables v2.* naissent dans des
-- jeux joués après celui-ci : AFFAIRE dans PROC_DAS.sql). Six clients divers (type D), aux noms propres au banc :
--   2545201 DI45A  M. BANCQCINQ Jean, actif, 1 rue du Banc 45 38000 GRENOBLE, modifié le 04/05/2020 ;
--   2545202 DI45B  MME BANCQCINQUE Jeanne, EN SOMMEIL, 2 rue du Banc 45 38000 GRENOBLE, modifié le 04/05/2020 ;
--   2545203 DI45C  PM BANC45 SARL, actif, SANS ADRESSE, modifié le 05/05/2020 ;
--   2545204 DI45D  M. BANKCINQ Jean (le doublon de DI45A, un nom proche : une facture, une ventilation et une demande, que la fusion fait passer à DI45A) ;
--   2545205 DI45E  M. ZYGOMAR45 Xavier, actif, modifié le 06/05/2020 ;
--   2545206 DI45G  M. QWERTZ45 Yves (un nom très différent de celui de DI45A : sa fusion est refusée sans la case, puis faite avec elle).
-- Les civilités de la liste (CIVILITE utilisable en saisie, Form_Load :2785-2791) : M., MME, PM -- « XX » n'y est pas. La table, si elle manque :
-- la définition de PROC_GCONV.sql, et la colonne R_CIVILITE_UTILISABLE_SAISIE de RIG_DEV.
IF OBJECT_ID(N'v2.CIVILITE') IS NULL
    CREATE TABLE v2.CIVILITE (R_CIVILITE_VALEUR varchar(7) NOT NULL PRIMARY KEY, R_CIVILITE_ABREGE_EDIT varchar(5) NOT NULL);
IF COL_LENGTH('v2.CIVILITE', 'R_CIVILITE_UTILISABLE_SAISIE') IS NULL ALTER TABLE v2.CIVILITE ADD R_CIVILITE_UTILISABLE_SAISIE bit NULL;

EXEC sp_executesql N'
IF NOT EXISTS (SELECT 1 FROM v2.CIVILITE WHERE R_CIVILITE_VALEUR = ''M.'') INSERT INTO v2.CIVILITE (R_CIVILITE_VALEUR, R_CIVILITE_ABREGE_EDIT) VALUES (''M.'', ''M.'');
IF NOT EXISTS (SELECT 1 FROM v2.CIVILITE WHERE R_CIVILITE_VALEUR = ''MME'') INSERT INTO v2.CIVILITE (R_CIVILITE_VALEUR, R_CIVILITE_ABREGE_EDIT) VALUES (''MME'', ''Mme'');
IF NOT EXISTS (SELECT 1 FROM v2.CIVILITE WHERE R_CIVILITE_VALEUR = ''PM'') INSERT INTO v2.CIVILITE (R_CIVILITE_VALEUR, R_CIVILITE_ABREGE_EDIT) VALUES (''PM'', '''');
UPDATE v2.CIVILITE SET R_CIVILITE_UTILISABLE_SAISIE = 1 WHERE R_CIVILITE_VALEUR IN (''M.'', ''MME'', ''PM'');
SET IDENTITY_INSERT rec.Client ON;
INSERT INTO rec.Client (Id, Abrege, NumeroCompte, Nom, Prenom, Civilite, Type, Statut, EstComptePc, EstCompteWeb, DateDerniereModification) VALUES
    (2545201, ''DI45A'', ''41100100'', ''BANCQCINQ'', ''Jean'', ''M.'', ''D'', ''A'', 0, 0, ''2020-05-04T10:00:00''),
    (2545202, ''DI45B'', ''41100100'', ''BANCQCINQUE'', ''Jeanne'', ''MME'', ''D'', ''S'', 0, 0, ''2020-05-04T11:00:00''),
    (2545203, ''DI45C'', ''41100100'', ''BANC45 SARL'', NULL, ''PM'', ''D'', ''A'', 0, 0, ''2020-05-05T09:00:00''),
    (2545204, ''DI45D'', ''41100100'', ''BANKCINQ'', ''Jean'', ''M.'', ''D'', ''A'', 0, 0, ''2020-05-06T09:00:00''),
    (2545205, ''DI45E'', ''41100100'', ''ZYGOMAR45'', ''Xavier'', ''M.'', ''D'', ''A'', 0, 0, ''2020-05-06T10:00:00''),
    (2545206, ''DI45G'', ''41100100'', ''QWERTZ45'', ''Yves'', ''M.'', ''D'', ''A'', 0, 0, ''2020-05-07T10:00:00'');
SET IDENTITY_INSERT rec.Client OFF;
INSERT INTO rec.ClientAdresse (IdClient, LigneAdresse, SuiteAdresse, CodePostal, Localite, ParDefaut, TypeAdresse) VALUES
    (2545201, ''1 rue du Banc 45'', NULL, ''38000'', ''GRENOBLE'', 1, ''P''),
    (2545202, ''2 rue du Banc 45'', NULL, ''38000'', ''GRENOBLE'', 1, ''P''),
    (2545204, ''1 rue du Banc 45'', NULL, ''38000'', ''GRENOBLE'', 1, ''P''),
    (2545205, ''9 avenue Autre 45'', NULL, ''69001'', ''LYON'', 1, ''P''),
    (2545206, ''4 allée Loin 45'', NULL, ''13001'', ''MARSEILLE'', 1, ''P'');
',
    N'@aujourdhui datetime', @aujourdhui;
