-- « Évolution du CA » (PROC_CLIEVOLSOLDE, lot 40 du plan-0b5d53ce, 09/12/2026) : les articles facturés (v2.ARTICLE_UTILISE) que frmClientEvolSolde.frm
-- additionne par client et par mois (cmdImprimer_Click :191-205). Période de test : janvier à mars 1974 (aucun autre jeu n'y facture d'article).
-- Clients (plage 25402xx, propre au jeu) et articles (plage 25403xx) :
--   2540201 EVSTD  en compte, standard : 15/01/1974 100,00 (A1) + 20/01/1974 50,00 (A2) = janvier 150,00 ; 10/02/1974 30,00 (code WEB : hors
--                   « standard », dans « WEB », la règle est sur l'ARTICLE, :196 et :201) ; 31/12/1973 999,00 (avant la période) ;
--                   01/04/1974 00:00 888,00 (après le dernier jour du mois de fin) ; 20/03/1974 70,00 (dans mars : la fin du 15/03 va jusqu'au 31).
--   2540202 EVPC   compte PC : 05/01/1974 200,00 (A1) -- seul des comptes PC (:199).
--   2540203 EVWEB  compte WEB : 12/03/1974 40,00 (WEB).
--   2540204 EVDIV  client DIVERS (CLIEN_TYPE 'D'), hors PC : 15/02/1974 20,00 (A1) -- compté parmi les standard, RIG v2 ne filtre pas le type.
-- Colonnes et types : ceux de PROC_CLIBALANCE.sql (RIG_DEV), créées ici si ce jeu passe seul.

IF OBJECT_ID(N'v2.ARTICLE_UTILISE') IS NULL
    CREATE TABLE v2.ARTICLE_UTILISE (ARTUT_ID_ARTUT int NOT NULL PRIMARY KEY, ARTUT_ID_AFFRE int NULL, ARTUT_MONTANT_TTC money NOT NULL,
        ARTUT_ID_INSTN int NULL, ARTUT_ID_CLIEN int NULL, ARTUT_CODE_ARTICLE varchar(32) NULL, ARTUT_DATE_CREATION datetime NULL);
IF COL_LENGTH('v2.ARTICLE_UTILISE', 'ARTUT_ID_CLIEN') IS NULL ALTER TABLE v2.ARTICLE_UTILISE ADD ARTUT_ID_CLIEN int NULL;
IF COL_LENGTH('v2.ARTICLE_UTILISE', 'ARTUT_CODE_ARTICLE') IS NULL ALTER TABLE v2.ARTICLE_UTILISE ADD ARTUT_CODE_ARTICLE varchar(32) NULL;
IF COL_LENGTH('v2.ARTICLE_UTILISE', 'ARTUT_DATE_CREATION') IS NULL ALTER TABLE v2.ARTICLE_UTILISE ADD ARTUT_DATE_CREATION datetime NULL;

SET IDENTITY_INSERT rec.Client ON;
INSERT INTO rec.Client (Id, Abrege, NumeroCompte, Nom, Prenom, Civilite, Type, Statut, Groupe, ReleveFacture, EstComptePc, EstCompteWeb) VALUES
    (2540201, 'EVSTD', '41140201', 'EVOLUTION STANDARD', NULL, NULL, 'C', 'A', 'ST', 0, 0, 0),
    (2540202, 'EVPC', '41140202', 'EVOLUTION PC', NULL, NULL, 'C', 'A', 'ST', 0, 1, 0),
    (2540203, 'EVWEB', '41140203', 'EVOLUTION WEB', 'Paul', 'M.', 'C', 'A', 'ST', 0, 0, 1),
    (2540204, 'EVDIV', '41140204', 'EVOLUTION DIVERS', NULL, NULL, 'D', 'A', 'ST', 0, 0, 0);
SET IDENTITY_INSERT rec.Client OFF;

EXEC sp_executesql N'
INSERT INTO v2.ARTICLE_UTILISE (ARTUT_ID_ARTUT, ARTUT_ID_CLIEN, ARTUT_CODE_ARTICLE, ARTUT_MONTANT_TTC, ARTUT_DATE_CREATION) VALUES
    (2540301, 2540201, ''A1'', 100.00, ''19740115 10:00''),
    (2540302, 2540201, ''A2'', 50.00, ''19740120 18:30''),
    (2540303, 2540201, ''WEB'', 30.00, ''19740210 09:00''),
    (2540304, 2540201, ''A1'', 999.00, ''19731231 23:00''),
    (2540305, 2540201, ''A1'', 888.00, ''19740401 00:00''),
    (2540306, 2540201, ''A1'', 70.00, ''19740320 11:00''),
    (2540307, 2540202, ''A1'', 200.00, ''19740105 08:00''),
    (2540308, 2540203, ''WEB'', 40.00, ''19740312 14:00''),
    (2540309, 2540204, ''A1'', 20.00, ''19740215 16:00'');';
