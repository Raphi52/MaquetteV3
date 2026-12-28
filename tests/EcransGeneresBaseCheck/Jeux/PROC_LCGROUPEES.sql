-- Jeu de LecteurLettresChequesGroupees et EcrivainLettresChequesGroupees (« Lettres-chèques groupées », PROC_LCGROUPEES), lot 22 du
-- plan-0b5d53ce (09/12/2026). Identifiants 22650xx (encaissements), 22651xx (ventilations), 22652xx (clients), 22653xx (affaires), 22654xx
-- (demandes, au code XLC22 qu'aucun écran ne liste), 22655xx (articles), 22659xx (banques). Types : RIG_DEV (SSDT ENCAISSEMENT.sql, VENTILATION.sql, FACTURE.sql, DEMANDE.sql,
-- ARTICLE_UTILISE.sql, BANQUE.sql, MODE_PAIEMENT_BANQUE.sql). Le client divers L22DIV (type D) a ventilé sur cinq affaires :
--   2265301 encaissé 100,00, facturé 60,00 (demande validée) : à rembourser 40,00 -- retenue ;
--   2265302 encaissé 50,00, facturé 49,00 : 1,00 sous le rompu (1,30) -- ECARTEE, jumeau retenu 2265301 (même règle, au-dessus du rompu) ;
--   2265303 encaissé 30,00, une demande en cours (état A) : l'affaire n'est pas terminée (VerifFinAffaire) -- ECARTEE, jumeau 2265301 ;
--   2265304 encaissé 25,00, sans demande ni facture : terminée, à rembourser 25,00 -- retenue ;
--   2265305 encaissé 20,00, un article tarifé non facturé au client : pas terminée (VerifFinAffaire) -- ECARTEE, jumeau 2265304 ;
--   2265306 encaissé 10,00, sans demande : à rembourser 10,00 -- retenue (le virement des gestes).
-- L'intitulé du greffe, payeur de l'encaissement de remboursement (g_Greffe_Intitule, ModGeneral.bas:606-624) : Nom du greffe
-- 9201 d'INFO_GREFFE (PROC_DEP.sql), ajouté ici s'il manque.
-- La banque de remboursement BQ22 (BANQU_POUR_LC = 1, mode L22RBT de type RBT, compteur 4500, modèle Expresso_LC_BQ22) ; la banque BQ22N
-- (mode L22RBN, de type RBT aussi) n'est pas pour les lettres-chèques (BANQU_POUR_LC = 0) : elle n'est pas proposée (frmLCGroupees.frm:1824-1834).
IF OBJECT_ID(N'v2.BANQUE') IS NULL
    CREATE TABLE v2.BANQUE (BANQU_ID_BANQU int NOT NULL PRIMARY KEY, BANQU_CODE varchar(10) NOT NULL, BANQU_NOM varchar(100) NOT NULL);
IF COL_LENGTH('v2.BANQUE', 'BANQU_POUR_LC') IS NULL ALTER TABLE v2.BANQUE ADD BANQU_POUR_LC bit NULL;
IF COL_LENGTH('v2.BANQUE', 'BANQU_LC_COMPTEUR') IS NULL ALTER TABLE v2.BANQUE ADD BANQU_LC_COMPTEUR int NULL;
IF COL_LENGTH('v2.BANQUE', 'BANQU_LC_MODELE') IS NULL ALTER TABLE v2.BANQUE ADD BANQU_LC_MODELE varchar(255) NULL;
IF OBJECT_ID(N'v2.MODE_PAIEMENT_BANQUE') IS NULL
    CREATE TABLE v2.MODE_PAIEMENT_BANQUE (MODBQ_MODE_PAIEMENT varchar(8) NOT NULL, MODBQ_ID_BANQU int NOT NULL);
IF COL_LENGTH('v2.ENCAISSEMENT', 'ENCMT_DATE_TVA') IS NULL ALTER TABLE v2.ENCAISSEMENT ADD ENCMT_DATE_TVA datetime NULL;
-- La file NF525 que tout encaissement ecrit ou modifie remplit (SignatureNf525V2.cs, trg_AfterInsertEncaissement de RIG v2) : colonnes
-- de la copie de dev (sans DEFAULT), et la signature lue (ENCMT_SIGN_ELEC, nvarchar(max) de RIG_DEV). Lot 22 du plan-0b5d53ce.
IF OBJECT_ID(N'v2.FILE_TRAITEMENT') IS NULL
    CREATE TABLE v2.FILE_TRAITEMENT (ID_FILE_TRAITEMENT int IDENTITY(1, 1) NOT NULL PRIMARY KEY, ID_DOCUMENT nvarchar(25) NOT NULL,
        TABLE_SOURCE nvarchar(15) NOT NULL, DATE_CREATION datetime NOT NULL, STATUT tinyint NOT NULL, DATE_TRAITEMENT datetime NULL);
IF COL_LENGTH('v2.ENCAISSEMENT', 'ENCMT_SIGN_ELEC') IS NULL ALTER TABLE v2.ENCAISSEMENT ADD ENCMT_SIGN_ELEC nvarchar(max) NULL;
IF COL_LENGTH('v2.FACTURE', 'FACTU_ID_CLIEN') IS NULL ALTER TABLE v2.FACTURE ADD FACTU_ID_CLIEN int NULL;
IF COL_LENGTH('v2.FACTURE', 'FACTU_MONTANT_TTC') IS NULL ALTER TABLE v2.FACTURE ADD FACTU_MONTANT_TTC money NULL;
IF COL_LENGTH('v2.FACTURE', 'FACTU_DATE_CREATION') IS NULL ALTER TABLE v2.FACTURE ADD FACTU_DATE_CREATION datetime NULL;
IF COL_LENGTH('v2.FACTURE', 'FACTU_REFERENCES_CLIENT') IS NULL ALTER TABLE v2.FACTURE ADD FACTU_REFERENCES_CLIENT varchar(255) NULL;
IF COL_LENGTH('v2.ARTICLE_UTILISE', 'ARTUT_NUMERO_FACTURE') IS NULL ALTER TABLE v2.ARTICLE_UTILISE ADD ARTUT_NUMERO_FACTURE varchar(25) NULL;

EXEC sp_executesql N'
UPDATE ref.Greffe SET Nom = ''Greffe du banc 22'' WHERE Code = ''9201'' AND ISNULL(Nom, '''') = '''';
INSERT INTO v2.MODE_PAIEMENT (R_MODEPAIEME_VALEUR, R_MODEPAIEME_LIBELLE_ECRAN, R_MODEPAIEME_UTILISABLE_SAISIE, R_MODEPAIEME_TYPE, R_MODEPAIEME_REMIS_VISIBLE) VALUES
    (''L22RBT'', ''Remboursement LC (banc 22)'', 0, ''RBT'', 1),
    (''L22RBN'', ''Remboursement sans LC (banc 22)'', 0, ''RBT'', 1);
INSERT INTO v2.BANQUE (BANQU_ID_BANQU, BANQU_CODE, BANQU_NOM, BANQU_POUR_LC, BANQU_LC_COMPTEUR, BANQU_LC_MODELE) VALUES
    (2265901, ''BQ22'', ''BANQUE DES LETTRES 22'', 1, 4500, ''Expresso_LC_BQ22''),
    (2265902, ''BQ22N'', ''BANQUE SANS LETTRES 22'', 0, 10, NULL);
INSERT INTO v2.MODE_PAIEMENT_BANQUE (MODBQ_MODE_PAIEMENT, MODBQ_ID_BANQU) VALUES (''L22RBT'', 2265901), (''L22RBN'', 2265902);
SET IDENTITY_INSERT rec.Client ON;
INSERT INTO rec.Client (Id, Abrege, NumeroCompte, Nom, Prenom, Civilite, Type, Statut, EstComptePc, EstCompteWeb) VALUES
    (2265201, ''L22DIV'', ''411L22DIV'', ''TROPPERCU'', ''Paul'', ''M.'', ''D'', ''A'', 0, 0);
SET IDENTITY_INSERT rec.Client OFF;
INSERT INTO rec.ClientAdresse (IdClient, LigneAdresse, SuiteAdresse, CodePostal, Localite, ParDefaut) VALUES
    (2265201, ''3 place du Remboursement'', NULL, ''38100'', ''GRENOBLE'', 1);
INSERT INTO v2.AFFAIRE (AFFRE_ID_AFFRE, AFFRE_DATE_CREATION, AFFRE_LIBELLE) VALUES
    (2265301, DATEADD(DAY, -30, @aujourdhui), ''LC22 A''), (2265302, DATEADD(DAY, -29, @aujourdhui), ''LC22 B''),
    (2265303, DATEADD(DAY, -28, @aujourdhui), ''LC22 C''), (2265304, DATEADD(DAY, -27, @aujourdhui), ''LC22 D''),
    (2265305, DATEADD(DAY, -26, @aujourdhui), ''LC22 E''), (2265306, DATEADD(DAY, -24, @aujourdhui), ''LC22 F'');
INSERT INTO jeu.Demande (Id, NumeroDemande, Etat, CodeFonction, IdAffaire, IdArrivee) VALUES
    (2265401, ''26226540001'', ''V'', ''XLC22'', 2265301, 2265801),
    (2265402, ''26226540002'', ''V'', ''XLC22'', 2265302, NULL),
    (2265403, ''26226540003'', ''A'', ''XLC22'', 2265303, NULL),
    (2265405, ''26226540005'', ''V'', ''XLC22'', 2265305, NULL);
INSERT INTO v2.FACTURE (FACTU_NUMERO_FACTURE, FACTU_NUM_DEMANDE, FACTU_ID_CLIEN, FACTU_MONTANT_TTC, FACTU_DATE_CREATION, FACTU_REFERENCES_CLIENT) VALUES
    (''26-LC22-001'', ''26226540001'', 2265201, 60.00, DATEADD(DAY, -20, @aujourdhui), ''REF LC22''),
    (''26-LC22-002'', ''26226540002'', 2265201, 49.00, DATEADD(DAY, -19, @aujourdhui), NULL);
INSERT INTO v2.ARTICLE_UTILISE (ARTUT_ID_ARTUT, ARTUT_ID_AFFRE, ARTUT_MONTANT_TTC, ARTUT_ID_CLIEN, ARTUT_CODE_ARTICLE, ARTUT_NUMERO_FACTURE) VALUES
    (2265501, 2265305, 12.00, 2265201, ''KBIS'', NULL);
INSERT INTO v2.ENCAISSEMENT (ENCMT_ID_ENCMT, ENCMT_MONTANT, ENCMT_DATE_ENCAISSEMENT, ENCMT_DESIGNATION_PAYEUR, ENCMT_NUMERO_TITRE, ENCMT_MODE_PAIEMENT) VALUES
    (2265001, 100.00, DATEADD(DAY, -25, @aujourdhui), ''PAYEUR LC22A'', ''LC22CH01'', ''L22CH''),
    (2265002, 50.00, DATEADD(DAY, -25, @aujourdhui), ''PAYEUR LC22B'', ''LC22CH02'', ''L22CH''),
    (2265003, 30.00, DATEADD(DAY, -25, @aujourdhui), ''PAYEUR LC22C'', ''LC22CH03'', ''L22CH''),
    (2265004, 25.00, DATEADD(DAY, -25, @aujourdhui), ''PAYEUR LC22D'', ''LC22CH04'', ''L22CH''),
    (2265005, 20.00, DATEADD(DAY, -25, @aujourdhui), ''PAYEUR LC22E'', ''LC22CH05'', ''L22CH''),
    (2265006, 10.00, DATEADD(DAY, -24, @aujourdhui), ''PAYEUR LC22F'', ''LC22CH06'', ''L22CH'');
INSERT INTO v2.VENTILATION (VENTI_ID_VENTI, VENTI_ID_ENCMT, VENTI_ID_AFFRE, VENTI_ID_CLIEN, VENTI_MONTANT, VENTI_DATE_VENTILATION) VALUES
    (2265101, 2265001, 2265301, 2265201, 100.00, DATEADD(DAY, -25, @aujourdhui)),
    (2265102, 2265002, 2265302, 2265201, 50.00, DATEADD(DAY, -25, @aujourdhui)),
    (2265103, 2265003, 2265303, 2265201, 30.00, DATEADD(DAY, -25, @aujourdhui)),
    (2265104, 2265004, 2265304, 2265201, 25.00, DATEADD(DAY, -25, @aujourdhui)),
    (2265105, 2265005, 2265305, 2265201, 20.00, DATEADD(DAY, -25, @aujourdhui)),
    (2265106, 2265006, 2265306, 2265201, 10.00, DATEADD(DAY, -24, @aujourdhui));
',
    N'@aujourdhui datetime', @aujourdhui;
