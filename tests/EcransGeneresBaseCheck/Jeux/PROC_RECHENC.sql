-- Jeu de LecteurEncaissements (« Encaissements », PROC_RECHENC), lot 6 du plan-676a4b19. Identifiants 16004xx. Ce qui est
-- retenu ou ecarte, et pourquoi : PROC_RECHENC.attendu et PROC_RECHENC.recherches. Aucun autre jeu ne touche ces tables.
-- Types : ceux de RIG_DEV (SSDT, RigDatabase\dbo\Tables\ENCAISSEMENT.sql, VENTILATION.sql, PAYEUR.sql, MODE_PAIEMENT.sql),
-- colonnes lues ; CLIENT est la fiche fac.ClientNomme (REC-013).
IF OBJECT_ID(N'v2.ENCAISSEMENT') IS NULL
    CREATE TABLE v2.ENCAISSEMENT (ENCMT_ID_ENCMT int NOT NULL PRIMARY KEY, ENCMT_MONTANT money NOT NULL, ENCMT_DATE_ENCAISSEMENT datetime NOT NULL,
        ENCMT_DESIGNATION_PAYEUR varchar(100) NULL, ENCMT_NUMERO_TITRE varchar(32) NULL, ENCMT_MODE_PAIEMENT varchar(8) NULL,
        ENCMT_DESIGNATION_BANQUE varchar(100) NULL, ENCMT_DATE_COMPTABILISATION datetime NULL, ENCMT_ID_UTLST int NULL,
        ENCMT_REMIS int NULL, ENCMT_COMMENTAIRE varchar(255) NULL);
-- VENTI_ID_ENCMT est NOT NULL dans RIG_DEV ; nullable ici, a la forme de PROC_XXAFF.sql (joue apres), qui pose une ventilation
-- sans encaissement (une provision de l'affaire) : elle n'entre pas dans cet ecran, qui part des encaissements.
IF OBJECT_ID(N'v2.VENTILATION') IS NULL
    CREATE TABLE v2.VENTILATION (VENTI_ID_VENTI int NOT NULL PRIMARY KEY, VENTI_ID_PYEUR int NULL, VENTI_ID_ENCMT int NULL,
        VENTI_ID_AFFRE int NULL, VENTI_ID_CLIEN int NULL, VENTI_MONTANT money NOT NULL, VENTI_DATE_VENTILATION datetime NULL);

INSERT INTO fac.ModePaiement (Code, Libelle, EstActif, TypeMode)
SELECT v.c, v.l, 0, v.t FROM (VALUES ('CHQ', 'Chèque', 'CH'), ('VIR', 'Virement', 'VI')) AS v (c, l, t)
WHERE NOT EXISTS (SELECT 1 FROM fac.ModePaiement AS m WHERE m.Code = v.c);
UPDATE fac.ModePaiement SET Libelle = 'Virement', TypeMode = 'VI' WHERE Code = 'VIR' AND Libelle IS NULL;
INSERT INTO jeu.Client (Id, Abrege, NumeroCompte, Nom, Type, EstComptePc, EstCompteWeb) VALUES
    (1600421, 'L6ALPHA', '411L6ALPHA', 'CLI ALPHA', 'C', 0, 0), (1600422, 'L6GAMMA', '411L6GAMMA', 'CLI GAMMA', 'C', 0, 0),
    (1600423, 'L6DELTA', '411L6DELTA', 'CLI DELTA', 'C', 0, 0);
INSERT INTO jeu.Payeur (Id, Libelle, EstPrincipal) VALUES (1600441, 'TIERS PAYEUR BANC', 0);

INSERT INTO v2.ENCAISSEMENT (ENCMT_ID_ENCMT, ENCMT_MONTANT, ENCMT_DATE_ENCAISSEMENT, ENCMT_DESIGNATION_PAYEUR, ENCMT_NUMERO_TITRE,
    ENCMT_MODE_PAIEMENT, ENCMT_DESIGNATION_BANQUE, ENCMT_DATE_COMPTABILISATION, ENCMT_REMIS, ENCMT_COMMENTAIRE) VALUES
    -- aujourd'hui a 10 h, deux ventilations (une ligne chacune) : Validee
    (1600401, 1200, DATEADD(HOUR, 10, @aujourdhui), 'PAYEUR ALPHA', 'L6CHQ001', 'CHQ', 'BANQUE BANC', '18000101', 12, 'reglement du jour'),
    -- aujourd'hui a 9 h, sans ventilation : AFaire, « sans ventilation »
    (1600402, 850, DATEADD(HOUR, 9, @aujourdhui), 'PAYEUR BETA', 'L6VIR002', 'VIR', NULL, NULL, NULL, NULL),
    -- aujourd'hui a 0 h (borne basse retenue), une ventilation a 0 : AFaire (la V2 la met en rouge) ; pas de remise (-1)
    (1600403, 50, @aujourdhui, NULL, NULL, 'ESP', NULL, NULL, -1, NULL),
    -- ECARTE de l'ouverture : la veille a 23 h -- jumeau retenu 1600403 (le jour a 0 h)
    (1600406, 70, DATEADD(HOUR, -1, @aujourdhui), 'PAYEUR VEILLE', 'L6VEILLE', 'CHQ', NULL, NULL, NULL, NULL),
    -- ECARTE de l'ouverture : le lendemain a 0 h -- jumeau retenu 1600401 (le jour a 10 h)
    (1600407, 80, DATEADD(DAY, 1, @aujourdhui), 'PAYEUR DEMAIN', 'L6DEMAIN', 'CHQ', NULL, NULL, NULL, NULL),
    -- dates fixes, pour la recherche (PROC_RECHENC.recherches) : le 10/03/2025 ventile a CLI DELTA, le 11/03/2025 sans ventilation
    (1600404, 300, '20250310 14:00', 'PAYEUR DELTA', 'L6CHQ004', 'CHQ', 'BANQUE DELTA', NULL, 7, 'acompte'),
    (1600405, 1500, '20250311', 'PAYEUR OMEGA', 'L6REM005', 'VIR', NULL, NULL, NULL, NULL);
INSERT INTO v2.VENTILATION (VENTI_ID_VENTI, VENTI_ID_PYEUR, VENTI_ID_ENCMT, VENTI_ID_AFFRE, VENTI_ID_CLIEN, VENTI_MONTANT, VENTI_DATE_VENTILATION) VALUES
    (1600411, NULL, 1600401, 1600431, 1600421, 1000, @aujourdhui),
    (1600412, 1600441, 1600401, NULL, NULL, 200, @aujourdhui),
    (1600413, NULL, 1600403, NULL, 1600422, 0, @aujourdhui),
    (1600414, NULL, 1600404, 1600432, 1600423, 300, '20250310');
-- Lot 23 du plan-0b5d53ce (11/12/2026) : les quatre criteres-listes de la V2 (OPE_CRITERES.cs:194-226). Colonnes de RIG_DEV (ENCAISSEMENT.sql:20-21,
-- PAYEUR.sql:4), ajoutees si un jeu joue avant ne les a pas. 1600405 vient d'une commande web (source WCOUR, identifiant L6WEB0405) ; 1600404 est
-- saisi par l'agent banc.l6.rechenc (IdV2 1600451) et ventile sur le payeur PRINCIPAL L6TPP (1600442) ; 1600408 (le 12/03/2025) est ventile
-- sur le payeur NON principal 1600441 (la valeur « * DEBITEUR * » de la liste).
IF COL_LENGTH('v2.ENCAISSEMENT', 'ENCMT_EXT_SOURCE') IS NULL ALTER TABLE v2.ENCAISSEMENT ADD ENCMT_EXT_SOURCE varchar(5) NULL;
IF COL_LENGTH('v2.ENCAISSEMENT', 'ENCMT_EXT_ID') IS NULL ALTER TABLE v2.ENCAISSEMENT ADD ENCMT_EXT_ID varchar(32) NULL;
INSERT INTO soc.Compte (IdV2, CompteWindows, Nom, Prenom, Abrege, Civilite, Desactive) VALUES (1600451, 'banc.l6.rechenc', 'RECHERCHE', 'Rémi', 'L6RE', 'M.', 0);
INSERT INTO v2.ENCAISSEMENT (ENCMT_ID_ENCMT, ENCMT_MONTANT, ENCMT_DATE_ENCAISSEMENT, ENCMT_DESIGNATION_PAYEUR, ENCMT_NUMERO_TITRE,
    ENCMT_MODE_PAIEMENT, ENCMT_DESIGNATION_BANQUE, ENCMT_DATE_COMPTABILISATION, ENCMT_REMIS, ENCMT_COMMENTAIRE) VALUES
    (1600408, 90, '20250312', 'PAYEUR EPSILON', 'L6CHQ008', 'CHQ', NULL, NULL, NULL, NULL);
INSERT INTO v2.VENTILATION (VENTI_ID_VENTI, VENTI_ID_PYEUR, VENTI_ID_ENCMT, VENTI_ID_AFFRE, VENTI_ID_CLIEN, VENTI_MONTANT, VENTI_DATE_VENTILATION) VALUES
    (1600415, 1600441, 1600408, NULL, 1600422, 90, '20250312');
EXEC sp_executesql N'
INSERT INTO jeu.Payeur (Id, Abrege, Libelle, EstPrincipal) VALUES (1600442, ''L6TPP'', ''TP PRINCIPAL BANC'', 1);
UPDATE v2.VENTILATION SET VENTI_ID_PYEUR = 1600442 WHERE VENTI_ID_VENTI = 1600414;
UPDATE v2.ENCAISSEMENT SET ENCMT_EXT_SOURCE = ''WCOUR'', ENCMT_EXT_ID = ''L6WEB0405'' WHERE ENCMT_ID_ENCMT = 1600405;
UPDATE v2.ENCAISSEMENT SET ENCMT_ID_UTLST = 1600451 WHERE ENCMT_ID_ENCMT = 1600404;
-- Lot 24 du plan-30d57fd7 (31/12/2026) : la colonne « Instance » de RIG v2 2026.6.6 ; l''affaire 1600432 en porte deux, 1600431 aucune (jumeau).
INSERT INTO jeu.InstanceV2 (INSTN_ID_INSTN, INSTN_ID_AFFRE, INSTN_NUM_ROLE, INSTN_NOM_COURANT) VALUES
    (1600461, 1600432, ''2025L00461'', ''L6 DELTA''), (1600462, 1600432, ''2025L00462'', ''L6 DELTA'');
';
