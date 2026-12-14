-- Jeu des « Statistiques » (PROC_STATS ; LecteurStatistiquesExpresso et EcrivainStatistiquesExpresso), lot 26 du plan-0b5d53ce. Identifiants 26264xx,
-- en mars 2001 (et mars 2000 pour l'année précédente) : aucun autre jeu n'y écrit. ENCAISSEMENT : PROC_CLIBALANCE.sql ; FACTURE : PROC_CLIBALANCE.sql.
--   Encaissements de mars 2001 : CH 100 (05/03), CH 300 (06/03), ES 50 (10/03) ; CH 999 du 01/04 écarté (jumeau).
--   Factures : F26401 (120) et F26402 (30) le 05/03/2001, F26403 (60) le 20/03/2001 ; F26404 (10) le 05/03/2000 (l'année précédente).
EXEC sp_executesql N'
INSERT INTO v2.ENCAISSEMENT (ENCMT_ID_ENCMT, ENCMT_MONTANT, ENCMT_DATE_ENCAISSEMENT, ENCMT_MODE_PAIEMENT) VALUES
    (2626401, 100, ''20010305 10:00'', ''CH''), (2626402, 300, ''20010306 11:00'', ''CH''), (2626403, 50, ''20010310 09:00'', ''ES''), (2626404, 999, ''20010401'', ''CH'');
INSERT INTO v2.FACTURE (FACTU_NUMERO_FACTURE, FACTU_NUM_DEMANDE, FACTU_DATE_CREATION, FACTU_MONTANT_TTC) VALUES
    (''F26401'', ''D26401'', ''20010305 10:00'', 120), (''F26402'', ''D26402'', ''20010305 15:00'', 30), (''F26403'', ''D26403'', ''20010320'', 60),
    (''F26404'', ''D26404'', ''20000305'', 10);
';
