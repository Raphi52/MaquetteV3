-- Jeu de LecteurChequesPerdus et EcrivainChequesPerdus (« Chèques émis perdus », PROC_ENCPERDUS), lot 22 du plan-0b5d53ce (09/12/2026).
-- Identifiants 22670xx (chèques perdus), 22671xx (clients rec.Client), 22672xx (affaires), 22673xx (banque), 22674xx (fournisseur et ligne
-- d'écriture). Types : RIG_DEV (ENCAISSEMENT_EMIS_RATES : ENCER_ID_ENCER identité, titre varchar(32), montant money, motif varchar(150)).
--   2267001 du jour à 0 h, client 2267101 et affaire 2267201 : Validee « Enregistré » ;
--   2267002 du jour à 1 h, son client 2267199 absent de rec.Client (196 des 200 lignes de la copie de RIG_DEV) : AFaire « Sans client » ;
--   2267003 du jour à 2 h, une lettre-chèque de fournisseur (sans affaire, ligne d'écriture 2267401 du fournisseur 2267402) : EnCours ;
-- ECARTE de la liste à l'ouverture (du 1er janvier à aujourd'hui, frmEncRemisRates.frm:269-270) : 2267004, il y a un an (l'année d'avant) --
-- jumeau retenu 2267001 (du jour) ; la recherche par son numéro de titre le retrouve (PROC_ENCPERDUS.recherches).
IF OBJECT_ID(N'v2.ENCAISSEMENT_EMIS_RATES') IS NULL
    CREATE TABLE v2.ENCAISSEMENT_EMIS_RATES (ENCER_ID_ENCER int IDENTITY(1, 1) NOT NULL PRIMARY KEY, ENCER_NUM_TITRE varchar(32) NOT NULL,
        ENCER_DATE_CREATION datetime NOT NULL, ENCER_MONTANT money NOT NULL, ENCER_RAISON_ECHEC varchar(150) NULL, ENCER_ID_CLIENT int NULL,
        ENCER_ID_AFFAIRE int NULL, ENCER_ID_BANQUE int NOT NULL, ENCER_ID_CLECR int NULL);
IF OBJECT_ID(N'v2.COMPTA_FOURNISSEUR') IS NULL
    CREATE TABLE v2.COMPTA_FOURNISSEUR (CFOUR_ID_CFOUR int NOT NULL PRIMARY KEY, CFOUR_DESIGNATION varchar(100) NULL);
IF OBJECT_ID(N'v2.COMPTA_LIGNE_ECRITURE') IS NULL
    CREATE TABLE v2.COMPTA_LIGNE_ECRITURE (CLECR_ID_LIGNE_ECRITURE int NOT NULL PRIMARY KEY, CLECR_NUMERO_COMPTE varchar(8) NULL,
        CLECR_CODE_EXERCICE varchar(10) NULL, CLECR_DEBIT money NULL, CLECR_CREDIT money NULL, CLECR_ID_CFOUR_LC int NULL);
IF COL_LENGTH('v2.COMPTA_LIGNE_ECRITURE', 'CLECR_ID_CFOUR_LC') IS NULL ALTER TABLE v2.COMPTA_LIGNE_ECRITURE ADD CLECR_ID_CFOUR_LC int NULL;
IF OBJECT_ID(N'v2.BANQUE') IS NULL
    CREATE TABLE v2.BANQUE (BANQU_ID_BANQU int NOT NULL PRIMARY KEY, BANQU_CODE varchar(10) NOT NULL, BANQU_NOM varchar(100) NOT NULL);

EXEC sp_executesql N'
INSERT INTO v2.BANQUE (BANQU_ID_BANQU, BANQU_CODE, BANQU_NOM) VALUES (2267301, ''L22PERD'', ''BANQUE PERTES 22'');
INSERT INTO jeu.Affaire (Id, CreeLe, Libelle) VALUES (2267201, DATEADD(DAY, -60, @aujourdhui), ''AFF PERDUS 22'');
SET IDENTITY_INSERT rec.Client ON;
INSERT INTO rec.Client (Id, Abrege, NumeroCompte, Nom, Prenom, Type, Statut, EstComptePc, EstCompteWeb) VALUES
    (2267101, ''L22PER1'', ''411L22PER1'', ''PERDU ALPHA'', ''Paul'', ''D'', ''A'', 0, 0);
SET IDENTITY_INSERT rec.Client OFF;
INSERT INTO v2.COMPTA_FOURNISSEUR (CFOUR_ID_CFOUR, CFOUR_DESIGNATION) VALUES (2267402, ''FOURNISSEUR PERDU 22'');
INSERT INTO v2.COMPTA_LIGNE_ECRITURE (CLECR_ID_LIGNE_ECRITURE, CLECR_NUMERO_COMPTE, CLECR_ID_CFOUR_LC) VALUES (2267401, ''40100000'', 2267402);
SET IDENTITY_INSERT v2.ENCAISSEMENT_EMIS_RATES ON;
INSERT INTO v2.ENCAISSEMENT_EMIS_RATES (ENCER_ID_ENCER, ENCER_NUM_TITRE, ENCER_DATE_CREATION, ENCER_MONTANT, ENCER_RAISON_ECHEC, ENCER_ID_CLIENT,
    ENCER_ID_AFFAIRE, ENCER_ID_BANQUE, ENCER_ID_CLECR) VALUES
    (2267001, ''7806901'', @aujourdhui, 38.87, ''Problème lors de l''''impression (Lettres chèques des trop perçus)'',
        2267101, 2267201, 2267301, NULL),
    (2267002, ''7806902'', DATEADD(HOUR, 1, @aujourdhui), 12.40, ''Chèque déchiré'', 2267199, 2267201, 2267301, NULL),
    (2267003, ''0045903'', DATEADD(HOUR, 2, @aujourdhui), 420.00, ''Problème lors de l''''impression (Lettres chèques des fournisseurs)'',
        NULL, NULL, 2267301, 2267401),
    (2267004, ''7806904'', DATEADD(YEAR, -1, @aujourdhui), 7.72, ''Erreur de montant'', 2267101, 2267201, 2267301, NULL);
SET IDENTITY_INSERT v2.ENCAISSEMENT_EMIS_RATES OFF;
',
    N'@aujourdhui datetime', @aujourdhui;
