-- Jeu de LecteurFormalitesInpi et EcrivainFormalitesInpi (« Formalites INPI », PROC_GINPI), lot 12 du plan-676a4b19. Identifiants
-- 22053xx (affaires), 22054xx (demandes), 22002xx (encaissements INPI), 22003xx (ventilations) ; factures « F12G* ». Types : RIG_DEV
-- (SSDT AFFAIRE.sql, DEMANDE.sql, FACTURE.sql, ENCAISSEMENT.sql, VENTILATION.sql) ; tables partagees, colonnes ajoutees NULLables.
-- Les dates sont celles du MOIS PRECEDENT le jour du banc (la periode de l'ouverture, OPE_SAISIE.cs:64-71) : rien du jour, rien
-- dans « Encaissements » ni « Remise en banque » ; le mode de l'encaissement INPI n'a pas de type (pas dans « Rejets »).
-- FACTURE a la forme minimale des autres jeux (PROC_ORDOSIGN.sql, PROC_XXAFF.sql : numero et demande) ; ses autres colonnes, NOT NULL
-- dans RIG_DEV, sont ajoutees NULLables : ces jeux posent des factures sans montant.
IF OBJECT_ID(N'v2.FACTURE') IS NULL
    CREATE TABLE v2.FACTURE (FACTU_NUMERO_FACTURE varchar(25) NOT NULL PRIMARY KEY, FACTU_NUM_DEMANDE varchar(32) NOT NULL);
IF COL_LENGTH('v2.FACTURE', 'FACTU_MONTANT_TTC') IS NULL ALTER TABLE v2.FACTURE ADD FACTU_MONTANT_TTC money NULL;
IF COL_LENGTH('v2.FACTURE', 'FACTU_DATE_CREATION') IS NULL ALTER TABLE v2.FACTURE ADD FACTU_DATE_CREATION datetime NULL;
IF COL_LENGTH('v2.FACTURE', 'FACTU_ID_CLIEN') IS NULL ALTER TABLE v2.FACTURE ADD FACTU_ID_CLIEN int NULL;
IF OBJECT_ID(N'v2.ENCAISSEMENT') IS NULL
    CREATE TABLE v2.ENCAISSEMENT (ENCMT_ID_ENCMT int NOT NULL PRIMARY KEY, ENCMT_MONTANT money NOT NULL, ENCMT_DATE_ENCAISSEMENT datetime NOT NULL,
        ENCMT_DESIGNATION_PAYEUR varchar(100) NULL, ENCMT_NUMERO_TITRE varchar(32) NULL, ENCMT_MODE_PAIEMENT varchar(8) NULL,
        ENCMT_DESIGNATION_BANQUE varchar(100) NULL, ENCMT_DATE_COMPTABILISATION datetime NULL, ENCMT_ID_UTLST int NULL,
        ENCMT_REMIS int NULL, ENCMT_COMMENTAIRE varchar(255) NULL);
IF COL_LENGTH('v2.ENCAISSEMENT', 'ENCMT_EXT_SOURCE') IS NULL ALTER TABLE v2.ENCAISSEMENT ADD ENCMT_EXT_SOURCE varchar(5) NULL;
IF OBJECT_ID(N'v2.VENTILATION') IS NULL
    CREATE TABLE v2.VENTILATION (VENTI_ID_VENTI int NOT NULL PRIMARY KEY, VENTI_ID_PYEUR int NULL, VENTI_ID_ENCMT int NULL,
        VENTI_ID_AFFRE int NULL, VENTI_ID_CLIEN int NULL, VENTI_MONTANT money NOT NULL, VENTI_DATE_VENTILATION datetime NULL);
-- Le n° de liaison (MetierGinpi.cs:69-74) : la demande et sa dematerialisation a numero national INPI (SSDT DEMANDE.sql,
-- DEMAT_LIASSE_CFE.sql, DEMAT_DAS.sql, DEMAT_DCA.sql ; tables creees ici si absentes, PROC_INPIPAY.sql les partage). Identifiants 22055xx.
IF OBJECT_ID(N'v2.DEMAT_LIASSE_CFE') IS NULL
    CREATE TABLE v2.DEMAT_LIASSE_CFE (DMTLCF_ID_DMTLCF int NOT NULL PRIMARY KEY, DMTLCF_ID_DMND int NULL, DMTLCF_NUMERO_NATIONAL_INPI varchar(50) NULL);
IF OBJECT_ID(N'v2.DEMAT_DAS') IS NULL
    CREATE TABLE v2.DEMAT_DAS (DMTDAS_ID_DMTDAS int NOT NULL PRIMARY KEY, DMTDAS_ID_DMND int NULL, DMTDAS_NUMERO_NATIONAL_INPI varchar(50) NULL);
IF COL_LENGTH('v2.DEMAT_DCA', 'DMTDCA_NUMERO_NATIONAL_INPI') IS NULL ALTER TABLE v2.DEMAT_DCA ADD DMTDCA_NUMERO_NATIONAL_INPI varchar(50) NULL;

EXEC sp_executesql N'
DECLARE @mois datetime = DATEADD(MONTH, -1, DATEFROMPARTS(YEAR(@aujourdhui), MONTH(@aujourdhui), 1));
INSERT INTO jeu.Affaire (Id, CreeLe, Libelle, MontantInpi) VALUES
    -- facturee 120 dans la periode, rien recu de l INPI : « En attente de paiement de l INPI »
    (2205301, DATEADD(DAY, 4, @mois), ''GINPI ATTENTE'', 120.00),
    -- facturee 100, l INPI a verse 40 : « Paiement INPI partiel »
    (2205302, DATEADD(DAY, 4, @mois), ''GINPI PARTIEL'', 100.00),
    -- ECARTEE : facturee 50, l INPI a verse 50 (solde, hors des deux criteres de l ouverture) -- jumeau retenu 2205302
    (2205303, DATEADD(DAY, 4, @mois), ''GINPI SOLDEE'', 50.00),
    -- ECARTEE : sa seule facture est du mois d avant la periode -- jumeau retenu 2205301
    (2205304, DATEADD(MONTH, -1, @mois), ''GINPI HORS PERIODE'', 80.00),
    -- ECARTEE : aucun montant attendu de l INPI (MetierGinpi.cs:88) -- jumeau retenu 2205301
    (2205305, DATEADD(DAY, 4, @mois), ''GINPI SANS INPI'', NULL);
INSERT INTO jeu.Demande (Id, NumeroDemande, Etat, CodeFonction, CreeLe, IdAffaire) VALUES
    (2205401, ''D12GINPI001'', ''V'', ''IMM'', DATEADD(DAY, 4, @mois), 2205301), (2205402, ''D12GINPI002'', ''V'', ''IMM'', DATEADD(DAY, 4, @mois), 2205302),
    (2205403, ''D12GINPI003'', ''V'', ''IMM'', DATEADD(DAY, 4, @mois), 2205303), (2205404, ''D12GINPI004'', ''V'', ''IMM'', DATEADD(MONTH, -1, @mois), 2205304),
    (2205405, ''D12GINPI005'', ''V'', ''IMM'', DATEADD(DAY, 4, @mois), 2205305),
    -- une seconde demande de 2205302, sans facture : celle de son n° de liaison (DAS)
    (2205406, ''D12GINPI006'', ''V'', ''IMM'', DATEADD(DAY, 4, @mois), 2205302);
-- N° de liaison : 2205301 -- sa liasse a un numero national, L12GLIA001 ; 2205302 -- la liasse de D12GINPI002 n a PAS de numero
-- national (ecartee, jumeau 2205301), aucun DCA, le DAS de D12GINPI006 en a un : L12GLIA006 (la cascade liasse, DCA, DAS).
UPDATE jeu.Demande SET NumeroLiaison = ''L12GLIA00'' + RIGHT(NumeroDemande, 1) WHERE Id IN (2205401, 2205402, 2205406);
INSERT INTO v2.DEMAT_LIASSE_CFE (DMTLCF_ID_DMTLCF, DMTLCF_ID_DMND, DMTLCF_NUMERO_NATIONAL_INPI) VALUES
    (2205501, 2205401, ''ENT12GINPI01''), (2205502, 2205402, NULL);
INSERT INTO v2.DEMAT_DAS (DMTDAS_ID_DMTDAS, DMTDAS_ID_DMND, DMTDAS_NUMERO_NATIONAL_INPI) VALUES (2205506, 2205406, ''A12GINPI06'');
INSERT INTO v2.FACTURE (FACTU_NUMERO_FACTURE, FACTU_MONTANT_TTC, FACTU_DATE_CREATION, FACTU_NUM_DEMANDE, FACTU_ID_CLIEN) VALUES
    (''F12G001'', 120.00, DATEADD(DAY, 5, @mois), ''D12GINPI001'', 2204201), (''F12G002'', 100.00, DATEADD(DAY, 5, @mois), ''D12GINPI002'', 2204201),
    (''F12G003'', 50.00, DATEADD(DAY, 5, @mois), ''D12GINPI003'', 2204201), (''F12G004'', 80.00, DATEADD(DAY, 5, DATEADD(MONTH, -1, @mois)), ''D12GINPI004'', 2204201),
    (''F12G005'', 70.00, DATEADD(DAY, 5, @mois), ''D12GINPI005'', 2204201);
INSERT INTO v2.ENCAISSEMENT (ENCMT_ID_ENCMT, ENCMT_MONTANT, ENCMT_DATE_ENCAISSEMENT, ENCMT_DESIGNATION_PAYEUR, ENCMT_NUMERO_TITRE, ENCMT_MODE_PAIEMENT,
    ENCMT_EXT_SOURCE) VALUES
    (2200201, 90.00, DATEADD(DAY, 10, @mois), ''INPI'', ''VIR12INPI'', ''L12VIRI'', ''INPI'');
INSERT INTO v2.VENTILATION (VENTI_ID_VENTI, VENTI_ID_ENCMT, VENTI_ID_AFFRE, VENTI_ID_CLIEN, VENTI_MONTANT, VENTI_DATE_VENTILATION) VALUES
    (2200301, 2200201, 2205302, 2204201, 40.00, DATEADD(DAY, 10, @mois)),
    (2200302, 2200201, 2205303, 2204201, 50.00, DATEADD(DAY, 10, @mois));
',
    N'@aujourdhui datetime', @aujourdhui;
