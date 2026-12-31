-- Jeu de LecteurSuiviEncaissements et EcrivainSuiviEncaissements (« Suivi des encaissements », PROC_SUIVIENCAISS), lot 22 du plan-0b5d53ce
-- (09/12/2026). Identifiants 22660xx (banques), 22662xx (encaissements), 22663xx (ventilations), 22664xx (lignes d'écriture). Comptes
-- 51222101 à 51222103, modes L22SCH, L22SCB, L22SPR, L22SVI (absents de MODE_PAIEMENT : la remise en banque et les modes de paiement ne
-- les voient pas ; les encaissements sont datés d'avant le jour, hors des listes du jour, et leurs ventilations sans client ni affaire).
-- L'exercice L22EX1 « Ouvert » contient le jour (de J-30 à J+30) ; L22EX0 « Clôturé » aussi, écarté (m_RecupExoEnCours :157-176).
--   51222101 (banque L22SUIA, modes L22SCB et L22SCH) : solde = -(crédit - débit) de L22EX1 = 500,00 (la ligne de L22EX0, 999,00, écartée) ;
--            remis à comptabiliser 50,00 (2266202) ; non remis 100,00 (2266201) ; ECARTES des sommes : 2266203 comptabilisé -- jumeau 2266201 ;
--            2266204 encaissé avant l'exercice -- jumeau 2266201 (mais l'état de RIG v2 le prend : sa requête n'a pas de date, :20-33) ;
--   51222102 (banque L22SUIP, mode L22SPR), compte PRIVÉ : écarté sans l'habilitation EXPBANKSPE (frmSuiviEncaiss.frm:116) -- jumeau 51222101 ;
--   51222103 (banque L22SUIB, mode L22SVI) : un seul encaissement, remis : rien à imprimer (« Aucun mouvements non remis… »).
IF OBJECT_ID(N'v2.ENCAISSEMENT') IS NULL
    CREATE TABLE v2.ENCAISSEMENT (ENCMT_ID_ENCMT int NOT NULL PRIMARY KEY, ENCMT_MONTANT money NOT NULL, ENCMT_DATE_ENCAISSEMENT datetime NOT NULL,
        ENCMT_DESIGNATION_PAYEUR varchar(100) NULL, ENCMT_NUMERO_TITRE varchar(32) NULL, ENCMT_MODE_PAIEMENT varchar(8) NULL,
        ENCMT_DESIGNATION_BANQUE varchar(100) NULL, ENCMT_DATE_COMPTABILISATION datetime NULL, ENCMT_ID_UTLST int NULL,
        ENCMT_REMIS int NULL, ENCMT_COMMENTAIRE varchar(255) NULL);
IF OBJECT_ID(N'v2.VENTILATION') IS NULL
    CREATE TABLE v2.VENTILATION (VENTI_ID_VENTI int NOT NULL PRIMARY KEY, VENTI_ID_PYEUR int NULL, VENTI_ID_ENCMT int NULL,
        VENTI_ID_AFFRE int NULL, VENTI_ID_CLIEN int NULL, VENTI_MONTANT money NOT NULL, VENTI_DATE_VENTILATION datetime NULL);

EXEC sp_executesql N'
INSERT INTO fac.ExerciceComptable (Code, EtatComptable, DateOuverture, DateCloture) VALUES
    (''L22EX0'', ''Clôturé'', DATEADD(DAY, -30, @aujourdhui), DATEADD(DAY, 30, @aujourdhui)),
    (''L22EX1'', ''Ouvert'', DATEADD(DAY, -30, @aujourdhui), DATEADD(DAY, 30, @aujourdhui));
INSERT INTO fac.Compte (Code, Libelle, Nature, EstCentralisable, EstPointable, SensSaisie, EstPrive) VALUES
    (''51222101'', ''Banque suivi 22'', ''DIV'', 0, 1, ''D'', 0),
    (''51222102'', ''Banque privée 22'', ''DIV'', 0, 1, ''D'', 1),
    (''51222103'', ''Banque virements 22'', ''DIV'', 0, 1, ''D'', 0);
SET IDENTITY_INSERT fac.Banque ON;
INSERT INTO fac.Banque (Id, Code, Nom, NumeroCompte, Usage) VALUES
    (2266001, ''L22SUIA'', ''BANQUE SUIVI 22'', ''51222101'', ''Greffe''), (2266002, ''L22SUIP'', ''BANQUE PRIVEE 22'', ''51222102'', ''Greffe''),
    (2266003, ''L22SUIB'', ''BANQUE VIREMENTS 22'', ''51222103'', ''Greffe'');
SET IDENTITY_INSERT fac.Banque OFF;
INSERT INTO fac.ModePaiement (Code, Libelle, EstActif, IdBanque, TypeMode) VALUES (''L22SCH'', ''Chèque suivi (banc 22)'', 0, 2266001, ''CH''), (''L22SCB'', ''Carte suivi (banc 22)'', 0, 2266001, ''CB''), (''L22SPR'', ''Compte privé suivi (banc 22)'', 0, 2266002, ''DIV''),
    (''L22SVI'', ''Virement suivi (banc 22)'', 0, 2266003, ''VI'');
SET IDENTITY_INSERT fac.LigneEcriture ON;
INSERT INTO fac.LigneEcriture (Id, NumeroCompte, CodeExercice, Debit, Credit, CodeJournal, NumeroPiece, DateComptable, CreeLe, ModifieLe) VALUES
    (2266401, ''51222101'', ''L22EX1'', 600.00, 0, ''L22SANS'', 1, ''20110101'', ''20110101'', ''20110101''), (2266402, ''51222101'', ''L22EX1'', 0, 100.00, ''L22SANS'', 1, ''20110101'', ''20110101'', ''20110101''), (2266403, ''51222101'', ''L22EX0'', 999.00, 0, ''L22SANS'', 1, ''20110101'', ''20110101'', ''20110101''),
    (2266404, ''51222102'', ''L22EX1'', 1000.00, 0, ''L22SANS'', 1, ''20110101'', ''20110101'', ''20110101'');
SET IDENTITY_INSERT fac.LigneEcriture OFF;
INSERT INTO v2.ENCAISSEMENT (ENCMT_ID_ENCMT, ENCMT_MONTANT, ENCMT_DATE_ENCAISSEMENT, ENCMT_DESIGNATION_PAYEUR, ENCMT_NUMERO_TITRE, ENCMT_MODE_PAIEMENT,
    ENCMT_DESIGNATION_BANQUE, ENCMT_DATE_COMPTABILISATION, ENCMT_REMIS) VALUES
    (2266201, 100.00, DATEADD(DAY, -5, @aujourdhui), ''PAYEUR SUIVI A'', ''L22S01'', ''L22SCH'', ''BANQUE SUIVI 22'', NULL, NULL),
    (2266202, 50.00, DATEADD(DAY, -5, @aujourdhui), ''PAYEUR SUIVI B'', ''L22S02'', ''L22SCB'', ''BANQUE SUIVI 22'', NULL, 777),
    (2266203, 30.00, DATEADD(DAY, -5, @aujourdhui), ''PAYEUR SUIVI C'', ''L22S03'', ''L22SCH'', ''BANQUE SUIVI 22'', DATEADD(DAY, -1, @aujourdhui), NULL),
    (2266204, 20.00, DATEADD(DAY, -31, @aujourdhui), ''PAYEUR SUIVI D'', ''L22S04'', ''L22SCH'', ''BANQUE SUIVI 22'', NULL, NULL),
    (2266205, 70.00, DATEADD(DAY, -5, @aujourdhui), ''PAYEUR SUIVI P'', ''L22S05'', ''L22SPR'', ''BANQUE PRIVEE 22'', NULL, NULL),
    (2266206, 40.00, DATEADD(DAY, -5, @aujourdhui), ''PAYEUR SUIVI V'', ''L22S06'', ''L22SVI'', ''BANQUE VIREMENTS 22'', NULL, 778);
INSERT INTO v2.VENTILATION (VENTI_ID_VENTI, VENTI_ID_ENCMT, VENTI_ID_AFFRE, VENTI_ID_CLIEN, VENTI_MONTANT, VENTI_DATE_VENTILATION) VALUES
    (2266301, 2266201, NULL, NULL, 100.00, DATEADD(DAY, -5, @aujourdhui)), (2266302, 2266202, NULL, NULL, 50.00, DATEADD(DAY, -5, @aujourdhui)),
    (2266303, 2266203, NULL, NULL, 30.00, DATEADD(DAY, -5, @aujourdhui)), (2266304, 2266204, NULL, NULL, 20.00, DATEADD(DAY, -31, @aujourdhui)),
    (2266305, 2266205, NULL, NULL, 70.00, DATEADD(DAY, -5, @aujourdhui)), (2266306, 2266206, NULL, NULL, 40.00, DATEADD(DAY, -5, @aujourdhui));
',
    N'@aujourdhui datetime', @aujourdhui;
