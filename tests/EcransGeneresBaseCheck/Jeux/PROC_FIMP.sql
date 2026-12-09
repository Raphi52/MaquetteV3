-- fix-ok: cause mesurée au banc (04/12/2026, banc-ecrans : « jeu PROC_FIMP.sql : Incorrect syntax near '@aujourdhui' ») : sp_executesql
-- ne prend pas une expression en paramètre ; la date du jour passe par la variable @jourDu, déclarée avant l'appel.
-- Jeu de PROC_FIMP (relance des factures impayées de l'Expresso, plan-0b5d53ce, lot 21, 04/12/2026). Lecteur : LecteurRelancesFactures.cs ;
-- écrivain : EcrivainRelancesFactures.cs. Source : frmRelFacImp.frm (#LA :2538-2557, imputation :2714-2810) et RIG v2 (PROC_FIMP,
-- ImputationFacturesImpayees.cs). Types : RIG_DEV (FACTURE, VENTILATION, DEMANDE), comme PROC_DCA, PROC_GCLIENT et PROC_RELCLI.
--
-- LES COUPLES (affaire / client) :
--   A = affaire 2100701, client « FIMPA » (divers) : factures FIMPF1 (900, niveau 0), FIMPF2 (500, niveau 1), FIMPF6 (300, datée du
--       15/06/2025, hors de la période par défaut) ; un encaissement de 300 ventilé sur le couple. Reste dû du couple : 1 400.
--   B = affaire 2100702, client « FIMPB » (divers) : FIMPF3 (200, niveau 0), FIMPF4 (800, niveau 2) et l'avoir FIMPF5 (-100) ; aucune
--       ventilation : l'avoir devient un règlement de 100 sur le couple. Reste dû du couple : 900.
--   C = affaire 2100703, client « FIMPC » : un client EN COMPTE (CLIEN_TYPE « C ») : FIMPF7 (900) ne sort jamais de la liste.
--   D = affaire 2100704, client « FIMPD » (divers) : FIMPF8 (50, niveau 3), FIMPF9 (60, niveau 1), FIMPF10 (70, niveau 0) ; sans règlement.
--       L'écrivain agit sur ces trois factures (les gestes ne touchent pas les blocs de recherche, qui tournent avant eux).
--   E = client « FIMPE » (divers), affaires 2100705 et 2100706 : la facture FIMPG00001 (40, niveau 2, datée du 10/03/2025, hors période par défaut ;
--       son numéro a 9 caractères ou plus : une saisie plus courte se complète, CompletionNumeroFacture)
--       est rattachée aux DEUX affaires par la demande DFIMP0005 (deux lignes sur 2100705, une sur 2100706 : une ligne par rattachement, VB6
--       #FD). Sur 2100706, une ventilation de 10 datée de 2099 : elle compte en recherche normale, jamais en mode Créances (date de fin).
--
-- L'ORDRE des factures est celui du numéro en texte : FIMPF10 passe avant FIMPF8 et FIMPF9 (le tri ne reconnaît pas les nombres).
-- Les montants en TTC, les dates de création : @aujourdhui (le jour du banc), sauf FIMPF6 (15/06/2025).
-- Ids : clients 2100601-2100605, demandes 2100801-2100807, affaires 2100701-2100706, ventilations 2100901-2100902 (aucun autre jeu ne les prend).

IF OBJECT_ID(N'v2.DEMANDE') IS NULL
    CREATE TABLE v2.DEMANDE (DMND_ID_DMND int NOT NULL PRIMARY KEY, DMND_NUM_DEMANDE varchar(32) NOT NULL);
IF COL_LENGTH('v2.DEMANDE', 'DMND_ID_AFFRE') IS NULL ALTER TABLE v2.DEMANDE ADD DMND_ID_AFFRE int NULL;
IF OBJECT_ID(N'v2.FACTURE') IS NULL
    CREATE TABLE v2.FACTURE (FACTU_NUMERO_FACTURE varchar(25) NOT NULL PRIMARY KEY, FACTU_NUM_DEMANDE varchar(32) NOT NULL);
IF COL_LENGTH('v2.FACTURE', 'FACTU_MONTANT_TTC') IS NULL ALTER TABLE v2.FACTURE ADD FACTU_MONTANT_TTC money NULL;
IF COL_LENGTH('v2.FACTURE', 'FACTU_DATE_CREATION') IS NULL ALTER TABLE v2.FACTURE ADD FACTU_DATE_CREATION datetime NULL;
IF COL_LENGTH('v2.FACTURE', 'FACTU_ID_CLIEN') IS NULL ALTER TABLE v2.FACTURE ADD FACTU_ID_CLIEN int NULL;
IF COL_LENGTH('v2.FACTURE', 'FACTU_NIVEAU_RELANCE') IS NULL ALTER TABLE v2.FACTURE ADD FACTU_NIVEAU_RELANCE tinyint NOT NULL DEFAULT (0);
IF OBJECT_ID(N'v2.VENTILATION') IS NULL
    CREATE TABLE v2.VENTILATION (VENTI_ID_VENTI int NOT NULL PRIMARY KEY, VENTI_ID_PYEUR int NULL, VENTI_ID_ENCMT int NULL,
        VENTI_ID_AFFRE int NULL, VENTI_ID_CLIEN int NULL, VENTI_MONTANT money NOT NULL, VENTI_DATE_VENTILATION datetime NULL);

-- Les INSERT passent par sp_executesql : ils nomment des colonnes ajoutées par ALTER ci-dessus (le lot compilé avant son exécution).
-- sp_executesql ne prend pas d'expression en paramètre : la date du jour passe par une variable (@jourDu).
DECLARE @jourDu datetime = CAST(@aujourdhui AS datetime);
EXEC sp_executesql N'
SET IDENTITY_INSERT rec.Client ON;
INSERT INTO rec.Client (Id, Abrege, NumeroCompte, Nom, Type, Statut, Groupe, ReleveFacture, EstComptePc, EstCompteWeb) VALUES
    (2100601, ''FIMPA'', ''411FIMPA'', ''DIVERS RELANCE A'', ''D'', ''A'', ''ST'', 0, 0, 0),
    (2100602, ''FIMPB'', ''411FIMPB'', ''DIVERS RELANCE B'', ''D'', ''A'', ''ST'', 0, 0, 0),
    (2100603, ''FIMPC'', ''411FIMPC'', ''EN COMPTE R'', ''C'', ''A'', ''ST'', 0, 0, 0),
    (2100604, ''FIMPD'', ''411FIMPD'', ''DIVERS RELANCE D'', ''D'', ''A'', ''ST'', 0, 0, 0),
    (2100605, ''FIMPE'', ''411FIMPE'', ''DIVERS RELANCE E'', ''D'', ''A'', ''ST'', 0, 0, 0);
SET IDENTITY_INSERT rec.Client OFF;
INSERT INTO v2.DEMANDE (DMND_ID_DMND, DMND_NUM_DEMANDE, DMND_ETAT_DEMANDE, DMND_CODE_PROSS, DMND_EN_COURS, DMND_ID_INSCR, DMND_NOM,
    DMND_DATE_CREATION, DMND_DATE_VALIDATION, DMND_ID_DMND_MERE, DMND_ID_AFFRE) VALUES
    (2100801, ''DFIMP0001'', ''V'', ''FIMP'', 0, NULL, ''RELANCE A'', ''20260101'', ''20260101'', NULL, 2100701),
    (2100802, ''DFIMP0002'', ''V'', ''FIMP'', 0, NULL, ''RELANCE B'', ''20260101'', ''20260101'', NULL, 2100702),
    (2100803, ''DFIMP0003'', ''V'', ''FIMP'', 0, NULL, ''EN COMPTE R'', ''20260101'', ''20260101'', NULL, 2100703),
    (2100804, ''DFIMP0004'', ''V'', ''FIMP'', 0, NULL, ''RELANCE D'', ''20260101'', ''20260101'', NULL, 2100704),
    (2100805, ''DFIMP0005'', ''V'', ''FIMP'', 0, NULL, ''RELANCE E1'', ''20260101'', ''20260101'', NULL, 2100705),
    (2100806, ''DFIMP0005'', ''V'', ''FIMP'', 0, NULL, ''RELANCE E2'', ''20260101'', ''20260101'', NULL, 2100706),
    (2100807, ''DFIMP0005'', ''V'', ''FIMP'', 0, NULL, ''RELANCE E1 bis'', ''20260101'', ''20260101'', NULL, 2100705);
INSERT INTO v2.VENTILATION (VENTI_ID_VENTI, VENTI_ID_PYEUR, VENTI_ID_ENCMT, VENTI_ID_AFFRE, VENTI_ID_CLIEN, VENTI_MONTANT, VENTI_DATE_VENTILATION)
    VALUES (2100901, NULL, NULL, 2100701, 2100601, 300.00, @jour),
    (2100902, NULL, NULL, 2100706, 2100605, 10.00, ''20990101'');
INSERT INTO v2.FACTURE (FACTU_NUMERO_FACTURE, FACTU_NUM_DEMANDE, FACTU_ID_CLIEN, FACTU_MONTANT_TTC, FACTU_DATE_CREATION, FACTU_NIVEAU_RELANCE) VALUES
    (''FIMPF1'', ''DFIMP0001'', 2100601, 900.00, @jour, 0),
    (''FIMPF2'', ''DFIMP0001'', 2100601, 500.00, @jour, 1),
    (''FIMPF6'', ''DFIMP0001'', 2100601, 300.00, ''20250615'', 0),
    (''FIMPF3'', ''DFIMP0002'', 2100602, 200.00, @jour, 0),
    (''FIMPF4'', ''DFIMP0002'', 2100602, 800.00, @jour, 2),
    (''FIMPF5'', ''DFIMP0002'', 2100602, -100.00, @jour, 0),
    (''FIMPF7'', ''DFIMP0003'', 2100603, 900.00, @jour, 0),
    (''FIMPF8'', ''DFIMP0004'', 2100604, 50.00, @jour, 3),
    (''FIMPF9'', ''DFIMP0004'', 2100604, 60.00, @jour, 1),
    (''FIMPF10'', ''DFIMP0004'', 2100604, 70.00, @jour, 0),
    (''FIMPG00001'', ''DFIMP0005'', 2100605, 40.00, ''20250310'', 2);
', N'@jour datetime', @jour = @jourDu;

-- LES LETTRES DE RELANCE (lot 40 du plan-0b5d53ce, 09/12/2026 ; Jeux/Apres/PROC_FIMP.gestes) : ce que la lettre d'une facture imprime
-- (frmRelFacImp.frm, m_RemplirLigneLsv :986-1005 et m_RemplirCrystal :1494-1641). Colonnes et types : ceux de PROC_DCA.sql (RIG_DEV).
--   - FIMPA n'a pas d'adresse client : ses lettres prennent la désignation et l'adresse de FACTURATION de la facture (:999-1004) ;
--   - FIMPD a une adresse client (2100611) : ses lettres prennent civilité nom prénom du client et cette adresse (:986-997) ;
--   - FIMPF1 a deux articles (2100951, 2100952) : libellés « - libellé - commentaire », HT = prix x quantité, débours ; TVA = TTC - le reste
--     (900 - 700 - 50 = 150, :1019) ; ses références client « REF-A1 ».
IF COL_LENGTH('v2.FACTURE', 'FACTU_DESIGNATION_FACTURATION') IS NULL ALTER TABLE v2.FACTURE ADD FACTU_DESIGNATION_FACTURATION varchar(255) NULL;
IF COL_LENGTH('v2.FACTURE', 'FACTU_LIGNE_ADRESSE_FACTURATION') IS NULL ALTER TABLE v2.FACTURE ADD FACTU_LIGNE_ADRESSE_FACTURATION varchar(255) NULL;
IF COL_LENGTH('v2.FACTURE', 'FACTU_SUITE_ADRESSE_FACTURATION') IS NULL ALTER TABLE v2.FACTURE ADD FACTU_SUITE_ADRESSE_FACTURATION varchar(255) NULL;
IF COL_LENGTH('v2.FACTURE', 'FACTU_CODE_POSTAL_FACTURATION') IS NULL ALTER TABLE v2.FACTURE ADD FACTU_CODE_POSTAL_FACTURATION varchar(10) NULL;
IF COL_LENGTH('v2.FACTURE', 'FACTU_LOCALITE_POSTALE_FACTURATION') IS NULL ALTER TABLE v2.FACTURE ADD FACTU_LOCALITE_POSTALE_FACTURATION varchar(255) NULL;
IF COL_LENGTH('v2.FACTURE', 'FACTU_REFERENCES_CLIENT') IS NULL ALTER TABLE v2.FACTURE ADD FACTU_REFERENCES_CLIENT varchar(100) NULL;
IF COL_LENGTH('v2.FACTURE', 'FACTU_ALATTENTION') IS NULL ALTER TABLE v2.FACTURE ADD FACTU_ALATTENTION varchar(100) NULL;
IF COL_LENGTH('v2.FACTURE', 'FACTU_ID_UTLST') IS NULL ALTER TABLE v2.FACTURE ADD FACTU_ID_UTLST int NULL;
IF OBJECT_ID(N'v2.ARTICLE_UTILISE') IS NULL
    CREATE TABLE v2.ARTICLE_UTILISE (ARTUT_ID_ARTUT int NOT NULL PRIMARY KEY, ARTUT_ID_AFFRE int NULL, ARTUT_MONTANT_TTC money NOT NULL);
IF COL_LENGTH('v2.ARTICLE_UTILISE', 'ARTUT_NUMERO_FACTURE') IS NULL ALTER TABLE v2.ARTICLE_UTILISE ADD ARTUT_NUMERO_FACTURE varchar(25) NULL;
IF COL_LENGTH('v2.ARTICLE_UTILISE', 'ARTUT_LIBELLE') IS NULL ALTER TABLE v2.ARTICLE_UTILISE ADD ARTUT_LIBELLE varchar(512) NULL;
IF COL_LENGTH('v2.ARTICLE_UTILISE', 'ARTUT_COMMENTAIRE') IS NULL ALTER TABLE v2.ARTICLE_UTILISE ADD ARTUT_COMMENTAIRE varchar(8000) NULL;
IF COL_LENGTH('v2.ARTICLE_UTILISE', 'ARTUT_PRIX_UHT') IS NULL ALTER TABLE v2.ARTICLE_UTILISE ADD ARTUT_PRIX_UHT money NULL;
IF COL_LENGTH('v2.ARTICLE_UTILISE', 'ARTUT_QUANTITE') IS NULL ALTER TABLE v2.ARTICLE_UTILISE ADD ARTUT_QUANTITE smallint NULL;
IF COL_LENGTH('v2.ARTICLE_UTILISE', 'ARTUT_MONTANT_INPI') IS NULL ALTER TABLE v2.ARTICLE_UTILISE ADD ARTUT_MONTANT_INPI money NULL;
IF COL_LENGTH('v2.ARTICLE_UTILISE', 'ARTUT_MONTANT_BODACC') IS NULL ALTER TABLE v2.ARTICLE_UTILISE ADD ARTUT_MONTANT_BODACC money NULL;
IF COL_LENGTH('v2.ARTICLE_UTILISE', 'ARTUT_MONTANT_AUTRE') IS NULL ALTER TABLE v2.ARTICLE_UTILISE ADD ARTUT_MONTANT_AUTRE money NULL;
EXEC sp_executesql N'
UPDATE v2.FACTURE SET FACTU_DESIGNATION_FACTURATION = ''PM SOCIETE RELANCE A'', FACTU_LIGNE_ADRESSE_FACTURATION = ''10 RUE DES IMPAYES'',
    FACTU_SUITE_ADRESSE_FACTURATION = ''ESCALIER B'', FACTU_CODE_POSTAL_FACTURATION = ''38000'', FACTU_LOCALITE_POSTALE_FACTURATION = ''GRENOBLE''
WHERE FACTU_NUMERO_FACTURE IN (''FIMPF1'', ''FIMPF2'');
UPDATE v2.FACTURE SET FACTU_REFERENCES_CLIENT = ''REF-A1'' WHERE FACTU_NUMERO_FACTURE = ''FIMPF1'';
UPDATE rec.Client SET Civilite = ''M.'', Prenom = ''Luc'' WHERE Id = 2100604;
SET IDENTITY_INSERT rec.ClientAdresse ON;
INSERT INTO rec.ClientAdresse (Id, IdClient, LigneAdresse, SuiteAdresse, CodePostal, Localite, ParDefaut) VALUES
    (2100611, 2100604, ''4 PLACE DES RELANCES'', NULL, ''69002'', ''LYON'', 1);
SET IDENTITY_INSERT rec.ClientAdresse OFF;
INSERT INTO v2.ARTICLE_UTILISE (ARTUT_ID_ARTUT, ARTUT_NUMERO_FACTURE, ARTUT_LIBELLE, ARTUT_COMMENTAIRE, ARTUT_PRIX_UHT, ARTUT_QUANTITE,
    ARTUT_MONTANT_BODACC, ARTUT_MONTANT_INPI, ARTUT_MONTANT_AUTRE, ARTUT_MONTANT_TTC) VALUES
    (2100951, ''FIMPF1'', ''Dépôt des comptes annuels'', ''exercice 2025'', 350.00, 2, 0, 0, 0, 840.00),
    (2100952, ''FIMPF1'', ''Frais de port'', NULL, 0, 1, 0, 0, 50.00, 60.00);';
