-- Jeu de LecteurBanques et EcrivainBanques (« Banques », PROC_GESTBANQ), lot 22 du plan-0b5d53ce (09/12/2026). Identifiants 22689xx.
-- BANQUE aux colonnes et aux types de RIG_DEV (lus le 09/12/2026 sur la copie de dev : NumeroCompte varchar(8), CodeJournal varchar(8),
-- CompteurLettreCheque bigint, ModeleLettreCheque varchar(60)...) ; la table est créée par PROC_GESTMODEPAIEMENT.sql et PROC_REMBANQ.sql avec
-- trois colonnes : les autres sont ajoutées ici. Le compte du plan 51222000 (classe 5) sert aux créations des gestes.
--   2268901 BQ22G : avec compte, sans mode de paiement -> EnCours « Sans mode de paiement » ; se supprime (jumeau accepté) ;
--   2268902 BQ22M : avec compte et un mode (L22ES de PROC_GCOM.sql) -> Validee « Utilisée » ; sa suppression est refusée (associée à un mode de paiement) ;
--   2268903 BQ22S : sans compte -> AFaire « Sans compte » (sa modification exige un compte en comptabilité de trésorerie).
-- Joué avant PROC_GESTMODEPAIEMENT.sql et PROC_REMBANQ.sql (ordre des noms) : la table est créée ici si elle manque, à leur forme.

EXEC sp_executesql N'
IF NOT EXISTS (SELECT 1 FROM v2.COMPTA_COMPTE WHERE CCPTE_NUMERO_COMPTE = ''51222000'')
    INSERT INTO v2.COMPTA_COMPTE (CCPTE_NUMERO_COMPTE, CCPTE_LIBELLE, CCPTE_NATURE, CCPTE_CENTRALISABLE, CCPTE_POINTABLE, CCPTE_SENS_SAISIE)
    VALUES (''51222000'', ''Banque du banc 22'', ''DIV'', 0, 0, ''D'');
SET IDENTITY_INSERT fac.Banque ON;
INSERT INTO fac.Banque (Id, Code, Nom, NumeroCompte, EstPourLettreCheque, CompteurLettreCheque, ModeleLettreCheque, Usage) VALUES
    (2268901, ''BQ22G'', ''BANQUE GESTION 22'', ''51222000'', 0, 1, NULL, ''Greffe''),
    (2268902, ''BQ22M'', ''BANQUE MODE 22'', ''51222000'', 1, 300, ''Expresso_LC_CA'', ''Greffe''),
    (2268903, ''BQ22S'', ''BANQUE SANS COMPTE 22'', NULL, 0, 1, NULL, ''Greffe'');
SET IDENTITY_INSERT fac.Banque OFF;
UPDATE fac.ModePaiement SET IdBanque = 2268902 WHERE Code = ''L22ES'';
';
