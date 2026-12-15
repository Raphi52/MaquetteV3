-- Jeu de « Gestion du BODACC » (PROC_BODACCGESTION ; LecteurGestionBodacc et EcrivainGestionBodacc), lot 26 du plan-0b5d53ce (11/12/2026).
-- Identifiants 26261xx. BODACC est créé ici à la forme de PROC_DCA.sql (sa séquence, ses colonnes), qui passe après ; BODACC_PAIEMENT aux types de
-- RIG_DEV (BODPA_NUM_FACTURE varchar(9), BODPA_DATE_PAIEMENT date, BODPA_MONTANT money). Aucun autre jeu ne facture une annonce (BDCCR_NUM_FACTURE).
--   262601 : deux annonces A facturées il y a 10 jours (7 + 7), à payer -> EnCours « à payer » ;
--   262602 : une annonce B facturée il y a 20 jours, payée il y a 5 jours (chèque CHQ26) -> « Payées » ;
--   262603 : une annonce P facturée il y a 400 jours, à payer mais hors des six mois par défaut (jumeau écarté) ;
--   2626104 : une annonce C envoyée il y a 3 jours, non facturée.
IF OBJECT_ID(N'v2.SEQ_BANC_BODACC') IS NULL EXEC sp_executesql N'CREATE SEQUENCE v2.SEQ_BANC_BODACC AS int START WITH 2604001';
IF OBJECT_ID(N'v2.BODACC') IS NULL
    CREATE TABLE v2.BODACC (BDCCR_ID_BDCCR int NOT NULL CONSTRAINT DF_BANC_BODACC_ID DEFAULT (NEXT VALUE FOR v2.SEQ_BANC_BODACC) PRIMARY KEY,
        BDCCR_TYPE_BODACC varchar(5) NULL, BDCCR_DATE_PUBLICITE datetime NULL, BDCCR_COUT_BODACC float NULL, BDCCR_TYPE_ANNONCE varchar(1) NULL);
IF COL_LENGTH('v2.BODACC', 'BDCCR_NUM_FACTURE') IS NULL ALTER TABLE v2.BODACC ADD BDCCR_NUM_FACTURE varchar(9) NULL;
IF COL_LENGTH('v2.BODACC', 'BDCCR_DATE_FACTURE') IS NULL ALTER TABLE v2.BODACC ADD BDCCR_DATE_FACTURE datetime NULL;
IF COL_LENGTH('v2.BODACC', 'BDCCR_MONTANT_FACTURE') IS NULL ALTER TABLE v2.BODACC ADD BDCCR_MONTANT_FACTURE float NULL;
IF COL_LENGTH('v2.BODACC', 'BDCCR_DATE_ENVOI') IS NULL ALTER TABLE v2.BODACC ADD BDCCR_DATE_ENVOI datetime NULL;
IF COL_LENGTH('v2.BODACC', 'BDCCR_CONTROLE_QUALITE') IS NULL ALTER TABLE v2.BODACC ADD BDCCR_CONTROLE_QUALITE varchar(255) NULL;
IF OBJECT_ID(N'v2.BODACC_PAIEMENT') IS NULL
    CREATE TABLE v2.BODACC_PAIEMENT (BODPA_ID_BODPA int NOT NULL PRIMARY KEY, BODPA_NUM_FACTURE varchar(9) NOT NULL, BODPA_DATE_PAIEMENT date NOT NULL,
        BODPA_NUM_TITRE varchar(32) NULL, BODPA_MONTANT money NOT NULL, BODPA_NUMERO_PIECE int NULL);
EXEC sp_executesql N'
INSERT INTO v2.BODACC (BDCCR_ID_BDCCR, BDCCR_TYPE_BODACC, BDCCR_NUM_FACTURE, BDCCR_DATE_FACTURE, BDCCR_MONTANT_FACTURE, BDCCR_DATE_ENVOI, BDCCR_COUT_BODACC) VALUES
    (2626101, ''A'', ''262601'', DATEADD(day, -10, @aujourdhui), 7, DATEADD(day, -12, @aujourdhui), 7),
    (2626102, ''A2'', ''262601'', DATEADD(day, -10, @aujourdhui), 7, DATEADD(day, -12, @aujourdhui), 7),
    (2626103, ''B'', ''262602'', DATEADD(day, -20, @aujourdhui), 5.5, DATEADD(day, -22, @aujourdhui), 5.5),
    (2626104, ''C'', NULL, NULL, NULL, DATEADD(day, -3, @aujourdhui), 3),
    (2626105, ''P'', ''262603'', DATEADD(day, -400, @aujourdhui), 4, DATEADD(day, -401, @aujourdhui), 4);
INSERT INTO v2.BODACC_PAIEMENT (BODPA_ID_BODPA, BODPA_NUM_FACTURE, BODPA_DATE_PAIEMENT, BODPA_NUM_TITRE, BODPA_MONTANT, BODPA_NUMERO_PIECE) VALUES
    (2626151, ''262602'', DATEADD(day, -5, @aujourdhui), ''CHQ26'', 5.5, NULL);
', N'@aujourdhui datetime', @aujourdhui = @aujourdhui;
