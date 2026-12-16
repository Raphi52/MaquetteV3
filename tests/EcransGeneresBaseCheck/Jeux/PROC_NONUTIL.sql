-- Jeu de LecteurEncaissementsNonUtilises et EcrivainEncaissementsNonUtilises (« Encaissements non utilisés », PROC_NONUTIL), lot 22 du
-- plan-0b5d53ce (09/12/2026). Identifiants 22710xx (encaissements), 22711xx (ventilations), 22712xx (client), 22713xx (affaires), 22714xx
-- (demandes, au code XNU22 qu'aucun écran ne liste). Types : RIG_DEV (SSDT ENCAISSEMENT.sql, VENTILATION.sql, FACTURE.sql, DEMANDE.sql). Tout
-- est daté de janvier et février 2017 (aucun autre jeu n'y ventile). Le client divers L22NUD (type D) :
--   2271301 : +100,00 (05/02), +50,00 (10/02), -10,00 (15/02) ; facture 120,00 ; demande validée : non utilisé 20,00 sur la ventilation du
--             10/02 (la négative s'ajoute aux factures : 130,00 consommés par 100,00 puis 30,00 des 50,00, TraitNonUtil :358-393), À REMBOURSER ;
--   2271302 : +40,00 (12/02), aucune facture, une demande EN COURS (état A) : non utilisé 40,00, affaire en cours (VerifFinAffaire) ;
--   2271303 : +20,00 (12/02), facture 19,50 : 0,50 SOUS le rompu 1,00 -- ECARTEE, jumeau 2271301 ; retenue au rompu 0,40 (.recherches) ;
--   2271304 : +30,00 le 15/01 (HORS de la période sur la date d'encaissement -- ECARTEE, jumeau 2271302), facture 10,00 du 20/02 : retenue
--             « sur date d'affaire » (affaires facturées dans la période, :266-270), non utilisé 20,00, à rembourser.
IF COL_LENGTH('v2.FACTURE', 'FACTU_ID_CLIEN') IS NULL ALTER TABLE v2.FACTURE ADD FACTU_ID_CLIEN int NULL;
IF COL_LENGTH('v2.FACTURE', 'FACTU_MONTANT_TTC') IS NULL ALTER TABLE v2.FACTURE ADD FACTU_MONTANT_TTC money NULL;
IF COL_LENGTH('v2.FACTURE', 'FACTU_DATE_CREATION') IS NULL ALTER TABLE v2.FACTURE ADD FACTU_DATE_CREATION datetime NULL;
IF COL_LENGTH('v2.DEMANDE', 'DMND_ID_AFFRE') IS NULL ALTER TABLE v2.DEMANDE ADD DMND_ID_AFFRE int NULL;

EXEC sp_executesql N'
SET IDENTITY_INSERT rec.Client ON;
INSERT INTO rec.Client (Id, Abrege, NumeroCompte, Nom, Prenom, Civilite, Type, Statut, EstComptePc, EstCompteWeb) VALUES
    (2271201, ''L22NUD'', ''411L22NUD'', ''DIVERS NON UTILISE'', NULL, NULL, ''D'', ''A'', 0, 0);
SET IDENTITY_INSERT rec.Client OFF;
INSERT INTO v2.AFFAIRE (AFFRE_ID_AFFRE, AFFRE_DATE_CREATION, AFFRE_LIBELLE) VALUES
    (2271301, ''20170101'', ''NU22 A''), (2271302, ''20170101'', ''NU22 B''), (2271303, ''20170101'', ''NU22 C''), (2271304, ''20170101'', ''NU22 D'');
INSERT INTO v2.DEMANDE (DMND_ID_DMND, DMND_NUM_DEMANDE, DMND_ETAT_DEMANDE, DMND_CODE_PROSS, DMND_ID_AFFRE) VALUES
    (2271401, ''26227140001'', ''V'', ''XNU22'', 2271301), (2271402, ''26227140002'', ''A'', ''XNU22'', 2271302),
    (2271403, ''26227140003'', ''V'', ''XNU22'', 2271303), (2271404, ''26227140004'', ''V'', ''XNU22'', 2271304);
INSERT INTO v2.FACTURE (FACTU_NUMERO_FACTURE, FACTU_NUM_DEMANDE, FACTU_ID_CLIEN, FACTU_MONTANT_TTC, FACTU_DATE_CREATION) VALUES
    (''26-NU22-001'', ''26227140001'', 2271201, 120.00, ''20170220''),
    (''26-NU22-003'', ''26227140003'', 2271201, 19.50, ''20170220''),
    (''26-NU22-004'', ''26227140004'', 2271201, 10.00, ''20170220'');
INSERT INTO v2.ENCAISSEMENT (ENCMT_ID_ENCMT, ENCMT_MONTANT, ENCMT_DATE_ENCAISSEMENT, ENCMT_DESIGNATION_PAYEUR, ENCMT_NUMERO_TITRE, ENCMT_MODE_PAIEMENT) VALUES
    (2271001, 100.00, ''20170205'', ''PAYEUR NU22'', ''NU22A'', ''L22CH''), (2271002, 50.00, ''20170210'', ''PAYEUR NU22'', ''NU22B'', ''L22CH''),
    (2271003, -10.00, ''20170215'', ''PAYEUR NU22'', ''NU22C'', ''L22CH''), (2271004, 40.00, ''20170212'', ''PAYEUR NU22'', ''NU22D'', ''L22CH''),
    (2271005, 20.00, ''20170212'', ''PAYEUR NU22'', ''NU22E'', ''L22CH''), (2271006, 30.00, ''20170115'', ''PAYEUR NU22'', ''NU22F'', ''L22CH'');
INSERT INTO v2.VENTILATION (VENTI_ID_VENTI, VENTI_ID_ENCMT, VENTI_ID_AFFRE, VENTI_ID_CLIEN, VENTI_MONTANT, VENTI_DATE_VENTILATION) VALUES
    (2271101, 2271001, 2271301, 2271201, 100.00, ''20170205''), (2271102, 2271002, 2271301, 2271201, 50.00, ''20170210''),
    (2271103, 2271003, 2271301, 2271201, -10.00, ''20170215''), (2271104, 2271004, 2271302, 2271201, 40.00, ''20170212''),
    (2271105, 2271005, 2271303, 2271201, 20.00, ''20170212''), (2271106, 2271006, 2271304, 2271201, 30.00, ''20170115'');
';
