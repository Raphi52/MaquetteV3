-- Jeu de LecteurTauxTva / EcrivainTauxTva (« Taux de TVA », PROC_ARTTVA), lot 15 du plan-0b5d53ce (04/12/2026). Identifiants 15001xx,
-- codes « L15... ». Ce qui est retenu ou ecarte, et pourquoi : PROC_ARTTVA.attendu et .gestes.
-- Types : ceux de RIG_DEV (INFORMATION_SCHEMA de SQL-DEV\DEV, lu le 04/12/2026) : ARTICLE_TVA (ARTTV_LIBELLE varchar(60), ARTTV_COMPTE et
-- ARTTV_COMPTE_EMOL varchar(15)), COMPTA_COMPTE (cle CCPTE_NUMERO_COMPTE varchar(8), sans identifiant). v2.ARTICLE_TVA et v2.ARTICLE_GROUPE
-- sont crees par PROC_ARTICLE.sql (joue avant) : ce jeu leur ajoute les colonnes que la V2 lit et ecrit.
-- La grille lit TOUS les taux de la base : les trois de PROC_ARTICLE.sql (L13T19, L13T20, L13T21) entrent dans son .attendu.
-- AUCUN taux de ce jeu ne devient le taux des factures (le plus recent deja applique, hors « D… », non nul : L13T20 du 01/01/2014) --
-- les factures des autres jeux (PROC_DCA...) gardent leur TVA : un taux plus ancien, un « D… », un taux nul, un taux a venir.
IF COL_LENGTH('v2.ARTICLE_TVA', 'ARTTV_LIBELLE') IS NULL ALTER TABLE v2.ARTICLE_TVA ADD ARTTV_LIBELLE varchar(60) NULL;
IF COL_LENGTH('v2.ARTICLE_TVA', 'ARTTV_COMPTE') IS NULL ALTER TABLE v2.ARTICLE_TVA ADD ARTTV_COMPTE varchar(15) NULL;
IF COL_LENGTH('v2.ARTICLE_TVA', 'ARTTV_COMPTE_EMOL') IS NULL ALTER TABLE v2.ARTICLE_TVA ADD ARTTV_COMPTE_EMOL varchar(15) NULL;
IF OBJECT_ID(N'v2.COMPTA_COMPTE') IS NULL
    CREATE TABLE v2.COMPTA_COMPTE (CCPTE_NUMERO_COMPTE varchar(8) NOT NULL PRIMARY KEY, CCPTE_LIBELLE varchar(70) NOT NULL, CCPTE_NATURE varchar(3) NULL,
        CCPTE_CENTRALISABLE bit NOT NULL, CCPTE_POINTABLE bit NOT NULL, CCPTE_SENS_SAISIE varchar(1) NOT NULL, CCPTE_ID_TVA int NULL,
        CCPTE_DATE_SOMMEIL datetime NULL, CCPTE_ID_UTILISATEUR int NULL, CCPTE_DATE_MODIF datetime NULL, CCPTE_BLOC_NOTES varchar(2500) NULL,
        CCPTE_SOLDE_EN_BANQUE money NULL, CCPTE_REPORT_AUTO bit NULL, CCPTE_PRIVE bit NULL);

-- Le plan comptable : deux comptes de TVA et un d'emoluments existent ; 44570000 et 70600000 n'y sont pas (la creation, .gestes).
INSERT INTO v2.COMPTA_COMPTE (CCPTE_NUMERO_COMPTE, CCPTE_LIBELLE, CCPTE_NATURE, CCPTE_CENTRALISABLE, CCPTE_POINTABLE, CCPTE_SENS_SAISIE) VALUES
    ('44571400', 'TVA collectee 5.5 banc', 'DIV', 0, 0, 'C'), ('44566000', 'TVA deductible banc', 'DIV', 0, 0, 'D'),
    ('70600005', 'Emolument HT a 0 banc', 'PRO', 0, 0, 'C');

EXEC sp_executesql N'
INSERT INTO v2.ARTICLE_TVA (ARTTV_ID_ARTTV, ARTTV_CODE, ARTTV_LIBELLE, ARTTV_TAUX_TVA, ARTTV_DATE_APPLICATION, ARTTV_COMPTE, ARTTV_COMPTE_EMOL) VALUES
    -- un taux deductible (code « D… », ici DL15D20) recent : Achat (4456) -- jamais le taux des factures (jumeau : L13T20, code sans D)
    (1500101, ''DL15D20'', ''TVA déductible banc'', 20, ''20140117'', ''44566000'', NULL),
    -- un taux nul : Vente (4457), porte par le groupe 1500190 -- sa suppression est refusee (jumeau supprime : 1500103)
    (1500102, ''L15T00'', ''TVA à 0 banc'', 0, ''20000101'', ''44571500'', ''70600005''),
    -- un taux ancien, sans groupe : supprimable
    (1500103, ''L15T55'', ''TVA à 5.5 banc'', 5.5, ''20100101'', ''44571400'', NULL),
    -- un taux applicable dans un an : « À venir »
    (1500104, ''L15T22'', ''TVA à 22 banc'', 22, DATEADD(YEAR, 1, @aujourdhui), ''44571400'', NULL),
    -- un taux sans compte de TVA : « À compléter », Mixte (ni 4456 ni 4457) -- jumeau : 1500103 (compte 4457, Applicable)
    (1500105, ''L15SANS'', ''TVA sans compte banc'', 10, ''20050101'', NULL, NULL);', N'@aujourdhui datetime', @aujourdhui;
INSERT INTO v2.ARTICLE_GROUPE (ARTGR_ID_ARTGR, ARTGR_TYPE_ARTICLE, ARTGR_ID_ARTTV) VALUES (1500190, 'DE', 1500102);
