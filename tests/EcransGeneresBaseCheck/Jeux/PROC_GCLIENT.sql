-- fix-ok: causes mesurees au banc EcransGeneresBaseCheck du 04/12/2026 (3 passes) : (1) « Cannot insert explicit value for identity column
-- in table PROCEDURE_COLLECTIVE » : PROC_CHM la cree avec PRCLL_ID_PRCLL en IDENTITY -> pas d'insertion de procedure ici, un UPDATE de la
-- CHM IOTA ; (2) « Invalid column name PRTRP_ABREGE » a PROC_MODIF_REPER : REPERTORIE creee avec les colonnes de PROC_MODIF_REPER, sinon sa
-- creation est sautee ; (3) PROC_MPC.attendu : une ligne PREVENTION de test entrait dans la liste de toutes les preventions -> pas de
-- prevention ici (refus non joue, nomme dans PROC_GCLIENT.gestes).
-- Jeu de LecteurClientsEnCompte (« Clients en compte », PROC_GCLIENT), lot 21 du plan-0b5d53ce (Expresso 2/6, 04/12/2026), source VB6
-- frmListeClients.frm (ChargeList :842-930). Identifiants 2100101-2100109 et abreges « L21... » : ce jeu ne touche a aucun autre client.
-- rec.Client est la fiche partagee de la V3 (Base/migrations/REC-012) : la liste la lit comme la fiche (LectureClients.cs).
-- Le client divers (CLIEN_TYPE « D », L21DIV) porte un abrege : il ne doit JAMAIS apparaitre (CLIEN_TYPE = 'C', ChargeList :879).
SET IDENTITY_INSERT rec.Client ON;
INSERT INTO rec.Client (Id, Abrege, NumeroCompte, Nom, Type, Statut, Groupe, EstComptePc, EstCompteWeb, CodeGreffe) VALUES
    (2100101, 'L21ALPHA', 'C21A01', 'CLIENT ALPHA LOT21', 'C', 'A', NULL, 0, 0, NULL),
    (2100102, 'L21BETA', 'C21B02', 'CLIENT BETA LOT21', 'C', 'B', NULL, 0, 0, NULL),
    (2100103, 'L21GREF', 'C21G03', 'CLIENT GREFFE LOT21', 'C', 'A', NULL, 0, 0, 'GR01'),
    (2100104, 'L21SOMM', 'C21S04', 'CLIENT SOMMEIL LOT21', 'C', 'S', NULL, 0, 0, NULL),
    (2100105, 'L21WEB', 'C21W05', 'CLIENT WEB LOT21', 'C', 'A', NULL, 0, 1, NULL),
    (2100106, 'L21PC', 'C21P06', 'CLIENT PC LOT21', 'C', 'A', 'PC', 1, 0, NULL),
    (2100107, 'L21PREV', 'C21R07', 'CLIENT PREVENTION LOT21', 'C', 'A', 'PR', 1, 0, NULL),
    (2100109, 'L21DIV', 'D21D09', 'CLIENT DIVERS LOT21', 'D', 'A', NULL, 0, 0, NULL);
SET IDENTITY_INSERT rec.Client OFF;

-- Suppression (cmdSupprimer_Click :566-699, geste de PROC_GCLIENT.gestes) : identifiants 2100120-2100129, abreges « SUPCLI.. »
-- (hors de la recherche « L21 » des blocs .recherches). Un compte par refus VB6, deux comptes supprimables (seul, puis en lot).
SET IDENTITY_INSERT rec.Client ON;
INSERT INTO rec.Client (Id, Abrege, NumeroCompte, Nom, Type, Statut, Groupe, EstComptePc, EstCompteWeb, CodeGreffe) VALUES
    (2100120, 'SUPCLI01', 'S21C01', 'CLIENT A SUPPRIMER 1', 'C', 'A', 'PC', 1, 0, NULL),
    (2100121, 'SUPCLI02', 'S21C02', 'CLIENT AVEC FACTURE', 'C', 'A', 'PC', 1, 0, NULL),
    (2100122, 'SUPCLI03', 'S21C03', 'CLIENT AVEC ENCAISSEMENT', 'C', 'A', 'PC', 1, 0, NULL),
    (2100123, 'SUPCLI04', 'S21C04', 'CLIENT AVEC PC METIER', 'C', 'A', 'PC', 1, 0, NULL),
    (2100125, 'SUPCLI06', 'S21C06', 'CLIENT REPERTORIE', 'C', 'A', 'PC', 1, 0, NULL),
    (2100126, 'SUPCLI07', 'S21C07', 'CLIENT A SUPPRIMER 7', 'C', 'A', 'PC', 1, 0, NULL),
    (2100127, 'SUPCLI08', 'S21C08', 'CLIENT A SUPPRIMER 8', 'C', 'A', 'PC', 1, 0, NULL),
    (2100128, 'SUPCLI09', 'S21C09', 'CLIENT A SOLDE', 'C', 'A', 'PC', 1, 0, NULL),
    (2100129, 'SUPCLI10', 'S21C10', 'CLIENT STANDARD', 'C', 'A', NULL, 0, 0, NULL),
    -- 2100124 : compte PC lie a une prevention par PROC_PREVENTION_CLIENT.sql (refus du bloc 12) ; 2100130 : son jumeau, sans lien (bloc 13).
    (2100124, 'SUPCLI05', 'S21C05', 'CLIENT AVEC PREVENTION', 'C', 'A', 'PC', 1, 0, NULL),
    (2100130, 'SUPCLI11', 'S21C11', 'CLIENT SANS PREVENTION', 'C', 'A', 'PC', 1, 0, NULL);
SET IDENTITY_INSERT rec.Client OFF;

-- Les tables que la suppression consulte. Les jeux voisins les creent aussi, avec les memes colonnes : chaque creation est gardee.
IF OBJECT_ID(N'v2.FACTURE') IS NULL
    CREATE TABLE v2.FACTURE (FACTU_NUMERO_FACTURE varchar(25) NOT NULL PRIMARY KEY, FACTU_NUM_DEMANDE varchar(32) NOT NULL);
IF COL_LENGTH('v2.FACTURE', 'FACTU_ID_CLIEN') IS NULL ALTER TABLE v2.FACTURE ADD FACTU_ID_CLIEN int NULL;
IF OBJECT_ID(N'v2.VENTILATION') IS NULL
    CREATE TABLE v2.VENTILATION (VENTI_ID_VENTI int NOT NULL PRIMARY KEY, VENTI_ID_PYEUR int NULL, VENTI_ID_ENCMT int NULL,
        VENTI_ID_AFFRE int NULL, VENTI_ID_CLIEN int NULL, VENTI_MONTANT money NOT NULL, VENTI_DATE_VENTILATION datetime NULL);
IF COL_LENGTH('v2.VENTILATION', 'VENTI_ID_CLIEN') IS NULL ALTER TABLE v2.VENTILATION ADD VENTI_ID_CLIEN int NULL;
IF OBJECT_ID(N'v2.REPERTORIE') IS NULL
    CREATE TABLE v2.REPERTORIE (PRTRP_ID_PRTRP int NOT NULL PRIMARY KEY, PRTRP_ABREGE varchar(16) NOT NULL, PRTRP_CIVILITE varchar(7) NOT NULL,
        PRTRP_DESIGNATION varchar(512) NULL, PRTRP_ADRESSE_MAIL varchar(70) NULL, PRTRP_ACTIF bit NOT NULL, PRTRP_ID_CLIEN int NULL,
        PRTRP_ID_MNDTR_POS int NULL, PRTRP_MODE_PRESENTATION varchar(3) NULL, PRTRP_TEXTE_ASSISTANCE nvarchar(max) NULL);
IF COL_LENGTH('v2.REPERTORIE', 'PRTRP_ID_CLIEN') IS NULL ALTER TABLE v2.REPERTORIE ADD PRTRP_ID_CLIEN int NULL;
IF OBJECT_ID(N'v2.CLIENT_SOLDE') IS NULL
    CREATE TABLE v2.CLIENT_SOLDE (CLISO_ID_CLISO int IDENTITY PRIMARY KEY, CLISO_DATE_SOLDE datetime NOT NULL, CLISO_MONTANT money NOT NULL,
        CLISO_ID_CLIEN int NOT NULL, CLISO_ID_UTLST int NOT NULL);
IF COL_LENGTH('v2.PROCEDURE_COLLECTIVE', 'PRCLL_ID_CLIEN') IS NULL ALTER TABLE v2.PROCEDURE_COLLECTIVE ADD PRCLL_ID_CLIEN int NULL;

-- Les liens des refus. Ils suivent les ALTER ci-dessus : une colonne ajoutee par ALTER dans le meme lot n'existe pas encore a la
-- compilation, d'ou EXEC sp_executesql (cause mesuree au banc, PROC_GESTTIERSPAYEURS.sql).
-- La procedure collective « PC métier » : la CHM IOTA (1990P14109) n'avait aucun client ; elle reçoit ici le client 2100123. La liste
-- PROC_MPC montre toutes les procedures sans leur client : son attendu ne bouge pas. Une ligne PREVENTION de test, elle, se verrait
-- dans PROC_MPC.attendu : le refus « prévention » n'est donc pas joué ici (voir PROC_GCLIENT.gestes).
EXEC sp_executesql N'
INSERT INTO v2.FACTURE (FACTU_NUMERO_FACTURE, FACTU_NUM_DEMANDE, FACTU_ID_CLIEN) VALUES (''F21S0001'', ''D21S0001'', 2100121);
INSERT INTO v2.VENTILATION (VENTI_ID_VENTI, VENTI_ID_CLIEN, VENTI_MONTANT) VALUES (2100291, 2100122, 10);
UPDATE v2.PROCEDURE_COLLECTIVE SET PRCLL_ID_CLIEN = 2100123 WHERE PRCLL_NUM_PC = ''1990P14109'' AND PRCLL_ID_CLIEN IS NULL;
INSERT INTO v2.REPERTORIE (PRTRP_ID_PRTRP, PRTRP_ABREGE, PRTRP_CIVILITE, PRTRP_ACTIF, PRTRP_ID_CLIEN) VALUES (2100251, ''REP21'', ''M'', 1, 2100125);
INSERT INTO v2.CLIENT_SOLDE (CLISO_DATE_SOLDE, CLISO_MONTANT, CLISO_ID_CLIEN, CLISO_ID_UTLST) VALUES (''20260101'', 100, 2100128, 1);
';

-- Adresse et contact du client 2100126 : supprimes avec lui (frmListeClients.frm:669, :683).
INSERT INTO rec.ClientAdresse (IdClient, LigneAdresse, ParDefaut) VALUES (2100126, '1 RUE DU TEST', 1);
INSERT INTO rec.ClientContact (IdClient, Nom) VALUES (2100126, 'CONTACT TEST');
