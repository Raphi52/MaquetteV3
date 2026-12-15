-- Jeu de LecteurLettresChequesComptes et EcrivainLettresChequesComptes (« LC des clients en compte », PROC_LCCLTCPTE), lot 22 du
-- plan-0b5d53ce (09/12/2026). Identifiants 22690xx (encaissements), 22691xx (ventilations), 22692xx (clients), 22693xx (affaires),
-- 22694xx (demandes, au code XLC22 qu'aucun écran ne liste). Types : RIG_DEV (SSDT CLIENT_SOLDE.sql, ENCAISSEMENT.sql, VENTILATION.sql,
-- FACTURE.sql, DEMANDE.sql). La banque de remboursement est BQ22 de PROC_LCGROUPEES.sql (mode L22RBT, modèle Expresso_LC_BQ22) : les
-- gestes (Jeux/Apres/PROC_LCCLTCPTE.gestes) écrivent des demandes et passent après les autres jeux ; ils saisissent leurs numéros de
-- lettre-chèque, le compteur de la banque est celui que PROC_LCGROUPEES.gestes laisse.
-- Les clients en compte (type C), soldes calculés par m_CalculSoldeCltCompte (frmLCCltComptes.frm:1780-1831) :
--   2269201 L22CPA, standard : dernier solde +50,00 (crédit) à J-60, puis une ventilation +30,00 (J-30) et une facture 20,00 TTC (J-20) :
--           crédit 80,00, débit 20,00, à rembourser 60,00 -- retenu. ECARTEES du calcul : la ventilation +500,00 (J-90) et la facture 70,00
--           (J-100), d'avant le solde (jumeaux : celles d'après) ; et l'ancien solde -999,00 de J-200 (le DERNIER solde compte, ORDER BY DESC) ;
--   2269202 L22CPB, standard : dernier solde +5,00, rien après : à rembourser 5,00 -- retenu au minimum 1, ECARTE au minimum 5 (strictement
--           au-dessus, :657) ;
--   2269203 L22CPC, en sommeil (statut S) : solde +100,00 -- ECARTE (CLIEN_STATUT = 'A', :569), jumeau L22CPA ;
--   2269204 L22CPD, standard sans CLIENT_SOLDE, une ventilation +40,00 : ECARTE (sans solde, « >= NULL » ne prend rien), jumeau L22CPA ;
--   2269205 L22CPE, compte PC : TOUTES ses ventilations (+70,00, J-400) moins TOUTES ses factures (25,00, J-380) : 45,00 -- retenu ; son
--           solde +999,00 de CLIENT_SOLDE n'est pas lu (jumeau : L22CPA, standard, qui le lit) ;
--   2269206 L22CPF, standard : dernier solde +12,00 -- retenu, et jamais remboursé par les gestes (le contrôle du lecteur contre son
--           descripteur relit les recherches APRÈS les gestes : il lui reste une ligne).
-- Aucune PC ni payeur : l'ordre est le client (« civilité nom prénom », sans « PM »).
IF OBJECT_ID(N'v2.CLIENT_SOLDE') IS NULL
    CREATE TABLE v2.CLIENT_SOLDE (CLISO_ID_CLISO int IDENTITY PRIMARY KEY, CLISO_DATE_SOLDE datetime NOT NULL, CLISO_MONTANT money NOT NULL,
        CLISO_ID_CLIEN int NOT NULL, CLISO_ID_UTLST int NOT NULL);
IF COL_LENGTH('v2.FACTURE', 'FACTU_ID_CLIEN') IS NULL ALTER TABLE v2.FACTURE ADD FACTU_ID_CLIEN int NULL;
IF COL_LENGTH('v2.FACTURE', 'FACTU_MONTANT_TTC') IS NULL ALTER TABLE v2.FACTURE ADD FACTU_MONTANT_TTC money NULL;
IF COL_LENGTH('v2.FACTURE', 'FACTU_DATE_CREATION') IS NULL ALTER TABLE v2.FACTURE ADD FACTU_DATE_CREATION datetime NULL;
IF COL_LENGTH('v2.VENTILATION', 'VENTI_ID_PYEUR') IS NULL ALTER TABLE v2.VENTILATION ADD VENTI_ID_PYEUR int NULL;
IF COL_LENGTH('v2.DEMANDE', 'DMND_ID_AFFRE') IS NULL ALTER TABLE v2.DEMANDE ADD DMND_ID_AFFRE int NULL;
IF COL_LENGTH('v2.DEMANDE', 'DMND_NOM') IS NULL ALTER TABLE v2.DEMANDE ADD DMND_NOM varchar(255) NULL;
-- La file NF525 que tout encaissement ecrit ou modifie remplit (SignatureNf525V2.cs, trg_AfterInsertEncaissement de RIG v2) : colonnes
-- de la copie de dev (sans DEFAULT), et la signature lue (ENCMT_SIGN_ELEC, nvarchar(max) de RIG_DEV). Lot 22 du plan-0b5d53ce.
IF OBJECT_ID(N'v2.FILE_TRAITEMENT') IS NULL
    CREATE TABLE v2.FILE_TRAITEMENT (ID_FILE_TRAITEMENT int IDENTITY(1, 1) NOT NULL PRIMARY KEY, ID_DOCUMENT nvarchar(25) NOT NULL,
        TABLE_SOURCE nvarchar(15) NOT NULL, DATE_CREATION datetime NOT NULL, STATUT tinyint NOT NULL, DATE_TRAITEMENT datetime NULL);
IF COL_LENGTH('v2.ENCAISSEMENT', 'ENCMT_SIGN_ELEC') IS NULL ALTER TABLE v2.ENCAISSEMENT ADD ENCMT_SIGN_ELEC nvarchar(max) NULL;

EXEC sp_executesql N'
SET IDENTITY_INSERT rec.Client ON;
INSERT INTO rec.Client (Id, Abrege, NumeroCompte, Nom, Prenom, Civilite, Type, Statut, EstComptePc, EstCompteWeb) VALUES
    (2269201, ''L22CPA'', ''411L22CPA'', ''COMPTE CREDITEUR A'', NULL, ''M.'', ''C'', ''A'', 0, 0),
    (2269202, ''L22CPB'', ''411L22CPB'', ''COMPTE CREDITEUR B'', NULL, ''M.'', ''C'', ''A'', 0, 0),
    (2269203, ''L22CPC'', ''411L22CPC'', ''COMPTE EN SOMMEIL C'', NULL, ''M.'', ''C'', ''S'', 0, 0),
    (2269204, ''L22CPD'', ''411L22CPD'', ''COMPTE SANS SOLDE D'', NULL, ''M.'', ''C'', ''A'', 0, 0),
    (2269205, ''L22CPE'', ''411L22CPE'', ''PC EN COMPTE E'', NULL, NULL, ''C'', ''A'', 1, 0),
    (2269206, ''L22CPF'', ''411L22CPF'', ''COMPTE CREDITEUR F'', NULL, ''M.'', ''C'', ''A'', 0, 0);
SET IDENTITY_INSERT rec.Client OFF;
INSERT INTO rec.ClientAdresse (IdClient, LigneAdresse, SuiteAdresse, CodePostal, Localite, ParDefaut) VALUES
    (2269201, ''5 rue du Crédit'', NULL, ''38000'', ''GRENOBLE'', 1),
    (2269202, ''6 rue du Crédit'', ''Bâtiment B'', ''38000'', ''GRENOBLE'', 1),
    (2269203, ''7 rue du Crédit'', NULL, ''38000'', ''GRENOBLE'', 1),
    (2269204, ''8 rue du Crédit'', NULL, ''38000'', ''GRENOBLE'', 1),
    (2269205, ''9 rue du Crédit'', NULL, ''38100'', ''GRENOBLE'', 1),
    (2269206, ''10 rue du Crédit'', NULL, ''38000'', ''GRENOBLE'', 1);
INSERT INTO v2.CLIENT_SOLDE (CLISO_DATE_SOLDE, CLISO_MONTANT, CLISO_ID_CLIEN, CLISO_ID_UTLST) VALUES
    (DATEADD(HOUR, 15, DATEADD(DAY, -200, @aujourdhui)), -999.00, 2269201, 1),
    (DATEADD(HOUR, 15, DATEADD(DAY, -60, @aujourdhui)), 50.00, 2269201, 1),
    (DATEADD(DAY, -60, @aujourdhui), 5.00, 2269202, 1),
    (DATEADD(DAY, -60, @aujourdhui), 100.00, 2269203, 1),
    (DATEADD(DAY, -60, @aujourdhui), 999.00, 2269205, 1),
    (DATEADD(DAY, -60, @aujourdhui), 12.00, 2269206, 1);
INSERT INTO v2.AFFAIRE (AFFRE_ID_AFFRE, AFFRE_DATE_CREATION, AFFRE_LIBELLE) VALUES (2269301, DATEADD(DAY, -400, @aujourdhui), ''LCC22 A'');
INSERT INTO v2.DEMANDE (DMND_ID_DMND, DMND_NUM_DEMANDE, DMND_ETAT_DEMANDE, DMND_CODE_PROSS, DMND_ID_AFFRE) VALUES
    (2269401, ''26226940001'', ''V'', ''XLC22'', 2269301);
INSERT INTO v2.FACTURE (FACTU_NUMERO_FACTURE, FACTU_NUM_DEMANDE, FACTU_ID_CLIEN, FACTU_MONTANT_TTC, FACTU_DATE_CREATION) VALUES
    (''26-LCC22-001'', ''26226940001'', 2269201, 20.00, DATEADD(DAY, -20, @aujourdhui)),
    (''26-LCC22-002'', ''26226940001'', 2269201, 70.00, DATEADD(DAY, -100, @aujourdhui)),
    (''26-LCC22-003'', ''26226940001'', 2269205, 25.00, DATEADD(DAY, -380, @aujourdhui));
INSERT INTO v2.ENCAISSEMENT (ENCMT_ID_ENCMT, ENCMT_MONTANT, ENCMT_DATE_ENCAISSEMENT, ENCMT_DESIGNATION_PAYEUR, ENCMT_NUMERO_TITRE, ENCMT_MODE_PAIEMENT) VALUES
    (2269001, 30.00, DATEADD(DAY, -30, @aujourdhui), ''PAYEUR LCC22A'', ''LCC22CH01'', ''L22CH''),
    (2269002, 500.00, DATEADD(DAY, -90, @aujourdhui), ''PAYEUR LCC22B'', ''LCC22CH02'', ''L22CH''),
    (2269003, 40.00, DATEADD(DAY, -30, @aujourdhui), ''PAYEUR LCC22D'', ''LCC22CH03'', ''L22CH''),
    (2269004, 70.00, DATEADD(DAY, -400, @aujourdhui), ''PAYEUR LCC22E'', ''LCC22CH04'', ''L22CH'');
INSERT INTO v2.VENTILATION (VENTI_ID_VENTI, VENTI_ID_ENCMT, VENTI_ID_AFFRE, VENTI_ID_CLIEN, VENTI_MONTANT, VENTI_DATE_VENTILATION) VALUES
    (2269101, 2269001, 2269301, 2269201, 30.00, DATEADD(DAY, -30, @aujourdhui)),
    (2269102, 2269002, 2269301, 2269201, 500.00, DATEADD(DAY, -90, @aujourdhui)),
    (2269103, 2269003, 2269301, 2269204, 40.00, DATEADD(DAY, -30, @aujourdhui)),
    (2269104, 2269004, 2269301, 2269205, 70.00, DATEADD(DAY, -400, @aujourdhui));
',
    N'@aujourdhui datetime', @aujourdhui;
