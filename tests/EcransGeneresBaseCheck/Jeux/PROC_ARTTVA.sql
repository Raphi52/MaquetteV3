-- Jeu de LecteurTauxTva / EcrivainTauxTva (« Taux de TVA », PROC_ARTTVA), lot 15 du plan-0b5d53ce (04/12/2026). Identifiants 15001xx,
-- codes « L15... ». Ce qui est retenu ou ecarte, et pourquoi : PROC_ARTTVA.attendu et .gestes.
-- Types : ceux de RIG_DEV (INFORMATION_SCHEMA de SQL-DEV\DEV, lu le 04/12/2026) : ARTICLE_TVA (Libelle varchar(60), NumeroCompteTva et
-- NumeroCompteEmolument varchar(15)), COMPTA_COMPTE (cle CCPTE_NUMERO_COMPTE varchar(8), sans identifiant). fac.TauxTva et fac.GroupeArticle
-- sont crees par PROC_ARTICLE.sql (joue avant) : ce jeu leur ajoute les colonnes que la V2 lit et ecrit.
-- La grille lit TOUS les taux de la base : les trois de PROC_ARTICLE.sql (L13T19, L13T20, L13T21) entrent dans son .attendu.
-- AUCUN taux de ce jeu ne devient le taux des factures (le plus recent deja applique, hors « D… », non nul : L13T20 du 01/01/2014) --
-- les factures des autres jeux (PROC_DCA...) gardent leur TVA : un taux plus ancien, un « D… », un taux nul, un taux a venir.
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
SET IDENTITY_INSERT fac.TauxTva ON;
INSERT INTO fac.TauxTva (Id, Code, Libelle, Taux, DateApplication, NumeroCompteTva, NumeroCompteEmolument) VALUES
    -- un taux deductible (code « D… », ici DL15D20) recent : Achat (4456) -- jamais le taux des factures (jumeau : L13T20, code sans D)
    (1500101, ''DL15D20'', ''TVA déductible banc'', 20, ''20140117'', ''44566000'', NULL),
    -- le taux nul 1500102 (L15T00), Vente (4457), porte par le groupe 1500190 (sa suppression est refusee ; jumeau supprime : 1500103) :
    -- pose par PROC_ARTGESTION2.sql, joue avant, dont les groupes le visent
    -- un taux ancien, sans groupe : supprimable
    (1500103, ''L15T55'', ''TVA à 5.5 banc'', 5.5, ''20100101'', ''44571400'', NULL),
    -- un taux applicable dans un an : « À venir »
    (1500104, ''L15T22'', ''TVA à 22 banc'', 22, DATEADD(YEAR, 1, @aujourdhui), ''44571400'', NULL),
    -- un taux sans compte de TVA : « À compléter », Mixte (ni 4456 ni 4457) -- jumeau : 1500103 (compte 4457, Applicable)
    (1500105, ''L15SANS'', ''TVA sans compte banc'', 10, ''20050101'', NULL, NULL);
SET IDENTITY_INSERT fac.TauxTva OFF;', N'@aujourdhui datetime', @aujourdhui;
SET IDENTITY_INSERT fac.GroupeArticle ON;
INSERT INTO fac.GroupeArticle (Id, TypeArticle, IdTauxTva) VALUES (1500190, 'DE', 1500102);
SET IDENTITY_INSERT fac.GroupeArticle OFF;
