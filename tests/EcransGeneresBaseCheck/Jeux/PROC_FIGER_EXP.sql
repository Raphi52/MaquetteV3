-- « Comptabilisation des journées » (lot 23 du plan-0b5d53ce, 10/12/2026) : trois factures non comptabilisées, sans client ni article (hors des
-- listes des clients et des créances des autres jeux). Le banc est en comptabilité de trésorerie, de type EXPRESSO (PROC_PARAM.sql) : aucune
-- pièce de transfert, les factures du jour seules se figent.
--   02/01/1900 : 2 factures de l'affaire 2300401, libre -- la journée la plus ancienne du banc, en tête de la liste (« Comptabilisez d'abord
--                toutes les périodes précédentes ») ; PROC_FIGER_EXP.gestes bloc 4 la fige ;
--   01/02/2000 : 1 facture de l'affaire 2300402, tenue par un agent (AFFRE_ID_UTLST_EN_COURS) -> la journée est rouge, sa comptabilisation
--                refusée, et la facture reste à comptabiliser. Elle partage la journée de la facture de PROC_RELCLI.sql du 01/02/2000, la
--                suivante de la liste : la validation des soldes de Apres/PROC_RELCLI.gestes (bloc 4) s'arrête au même mois qu'avant ce jeu
--                (la facture non comptabilisée la plus ancienne, prise au premier du mois : 01/02/2000). Datée en 1900 (avant le 10/12/2026),
--                elle arrêtait cette validation en décembre 1899.
IF COL_LENGTH('v2.AFFAIRE', 'AFFRE_ID_UTLST_EN_COURS') IS NULL ALTER TABLE v2.AFFAIRE ADD AFFRE_ID_UTLST_EN_COURS int NULL;
EXEC sp_executesql N'
INSERT INTO v2.AFFAIRE (AFFRE_ID_AFFRE, AFFRE_DATE_CREATION, AFFRE_LIBELLE, AFFRE_ID_UTLST_EN_COURS) VALUES
    (2300401, ''19000102'', ''FIGEAGE 23 LIBRE'', NULL), (2300402, ''20000201'', ''FIGEAGE 23 TENUE'', 2300499);
INSERT INTO v2.DEMANDE (DMND_ID_DMND, DMND_NUM_DEMANDE, DMND_ETAT_DEMANDE, DMND_CODE_PROSS, DMND_ID_AFFRE) VALUES
    (2300411, ''D23FG0001'', ''V'', ''XFG23'', 2300401), (2300412, ''D23FG0002'', ''V'', ''XFG23'', 2300402);
INSERT INTO v2.FACTURE (FACTU_NUMERO_FACTURE, FACTU_NUM_DEMANDE, FACTU_MONTANT_TTC, FACTU_DATE_CREATION) VALUES
    (''00-FG23-001'', ''D23FG0001'', 12.00, ''19000102 10:00''), (''00-FG23-002'', ''D23FG0001'', 6.00, ''19000102 11:00''),
    (''00-FG23-003'', ''D23FG0002'', 24.00, ''20000201 09:00'');
';
