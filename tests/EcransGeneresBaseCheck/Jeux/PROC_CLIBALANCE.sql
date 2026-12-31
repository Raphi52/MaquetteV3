-- « Balance des clients » (PROC_CLIBALANCE, lot 21 du plan-0b5d53ce, 05/12/2026) : la balance des comptes clients en compte (type standard).
-- fix-ok: causes MESUREES au banc (05/12/2026, deux passages). (1) « Invalid column name 'ARTUT_NUMERO_FACTURE' » (banc1.txt:77) : un INSERT
-- citait une colonne ajoutee par ALTER dans le meme lot -> INSERT emballes dans EXEC sp_executesql. (2) Un CREATE TABLE fac.Encaissement a trois
-- colonnes, joue AVANT PROC_EDCHQEMIS et PROC_RELCLI (ordre des noms), faisait echouer huit jeux (« Invalid column name 'ENCMT_DESIGNATION_PAYEUR' »,
-- banc2.txt:96-209) -> definition complete, celle de PROC_RELCLI.sql:68-72.
-- Periode de test : MARS 1973 (aucun autre jeu ne porte de mouvement en 1973 : grep du 05/12/2026). Les soldes precedents sont au 15/02/1973.
-- Chaque regle de frmBalanceClients.frm a son client (LecteurBalanceClients.cs, en tete) :
--   BALA  merge : articles (HT, INPI, BODACC, AUTRES) + facture (TVA, TTC), solde precedent credit 100, debit net
--   BALB  fusion par la provision seule (Insere_Prov) : provision 500, pas d'article
--   BALC  paiement PV (chkPV) : provision 360 payee en PV, solde precedent debit 40
--   BALD  sans mouvement, solde 250 (client sans mouvement, phase 2)
--   BALE  sans mouvement, solde debiteur 80
--   BALZ  sans mouvement, solde nul : ecarte par « soldes nuls ecartes »
--   BALT  mouvement a solde nul : ecarte par defaut, retenu par « non soldees ou soldees durant la periode »
--   BALTH compte d'attente 99999999 : exclu sans « Compte attente inclus »
--   BALPC compte PC, BALWEB compte WEB, BALGR greffe (groupe GR) : hors « Cptes standard »
--   BALSO sommeil (statut S, modifie en 1966) : exclu sans « En sommeil inclus »
--   BALNU sommeil modifie apres le debut de periode : retenu (CLIEN_DATE_DERNIERE_MODIF > debut)
-- Les tables sont creees ici si un jeu anterieur ne l'a pas fait (IF OBJECT_ID), et leurs colonnes ajoutees une a une (IF COL_LENGTH) :
-- les jeux de ce banc creent les memes tables avec des colonnes differentes (PROC_RELCLI.sql, PROC_ARTICLE.sql, PROC_GCLIENT.sql).
-- Les INSERT des tables v2 passent par EXEC sp_executesql : une colonne ajoutee par ALTER dans CE jeu n'est resolue qu'a l'execution (comme
-- PROC_RELCLI.sql), sinon le lot entier echoue a la compilation (« Invalid column name », mesure au banc du 05/12/2026).

-- Les deux tables ci-dessous sont creees COMPLETES, comme leur createur des autres jeux (PROC_RELCLI.sql:68-72, PROC_ARTICLE.sql:76-79) : ce jeu
-- passe avant PROC_EDCHQEMIS, PROC_GINPI... qui s'attendent a ces colonnes (« Invalid column name », mesure au banc du 05/12/2026).

-- Les clients (Id explicites, plage 2309xxx : aucun autre jeu ne l'emploie). Colonnes comme PROC_GCLIENT.sql.
INSERT INTO jeu.Client (Id, Abrege, NumeroCompte, Nom, Prenom, Type, Civilite, Statut, Groupe, ModePaiement, SeuilCompte, ReleveFacture,
                        EstComptePc, EstCompteWeb, Siren, Email, BlocNotes, EtatEdi, CodeGreffe, DateDerniereModification) VALUES
    (2309001, 'BALA',   '41973001', 'ALPHA BALANCE',   NULL, 'C', 'PM', 'A', 'STD', 'CH', NULL, 0,0, 0, NULL, NULL, NULL, NULL, NULL, '1973-01-01'),
    (2309002, 'BALB',   '41973002', 'BETA BALANCE',    NULL, 'C', 'PM', 'A', 'STD', 'CH', NULL, 0,0, 0, NULL, NULL, NULL, NULL, NULL, '1973-01-01'),
    (2309003, 'BALC',   '41973003', 'GAMMA BALANCE',   NULL, 'C', 'PM', 'A', 'STD', 'CH', NULL, 0,0, 0, NULL, NULL, NULL, NULL, NULL, '1973-01-01'),
    (2309004, 'BALD',   '41973004', 'DELTA BALANCE',   NULL, 'C', 'PM', 'A', 'STD', 'CH', NULL, 0,0, 0, NULL, NULL, NULL, NULL, NULL, '1973-01-01'),
    (2309005, 'BALE',   '41973005', 'EPSILON BALANCE', NULL, 'C', 'PM', 'A', 'STD', 'CH', NULL, 0,0, 0, NULL, NULL, NULL, NULL, NULL, '1973-01-01'),
    (2309006, 'BALZ',   '41973006', 'ZETA BALANCE',    NULL, 'C', 'PM', 'A', 'STD', 'CH', NULL, 0,0, 0, NULL, NULL, NULL, NULL, NULL, '1973-01-01'),
    (2309007, 'BALT',   '41973007', 'ETA BALANCE',     NULL, 'C', 'PM', 'A', 'STD', 'CH', NULL, 0,0, 0, NULL, NULL, NULL, NULL, NULL, '1973-01-01'),
    (2309008, 'BALTH',  '99999999', 'THETA ATTENTE',   NULL, 'C', 'PM', 'A', 'STD', 'CH', NULL, 0,0, 0, NULL, NULL, NULL, NULL, NULL, '1973-01-01'),
    (2309009, 'BALPC',  '41973009', 'PSI COMPTE PC',   NULL, 'C', 'PM', 'A', 'PC',  'CH', NULL, 0,1, 0, NULL, NULL, NULL, NULL, NULL, '1973-01-01'),
    (2309010, 'BALWEB', '41973010', 'KAPPA COMPTE WEB', NULL, 'C', 'PM', 'A', 'STD', 'CH', NULL, 0,0, 1, NULL, NULL, NULL, NULL, NULL, '1973-01-01'),
    (2309011, 'BALGR',  '41973011', 'LAMBDA GREFFE',   NULL, 'C', 'PM', 'A', 'GR',  'CH', NULL, 0,0, 0, NULL, NULL, NULL, NULL, '1234', '1973-01-01'),
    (2309012, 'BALSO',  '41973012', 'MU SOMMEIL',      NULL, 'C', 'PM', 'S', 'STD', 'CH', NULL, 0,0, 0, NULL, NULL, NULL, NULL, NULL, '1966-01-01'),
    (2309013, 'BALNU',  '41973013', 'NU SOMMEIL RECENT', NULL, 'C', 'PM', 'S', 'STD', 'CH', NULL, 0,0, 0, NULL, NULL, NULL, NULL, NULL, '1973-03-05');

-- Les soldes precedents (CLIENT_SOLDE, au 15/02/1973 : avant la periode).
INSERT INTO fac.SoldeClient (DateSolde, Montant, IdClient, IdCompte) VALUES
    ('1973-02-15', 100.00, 2309001, NULL),
    ('1973-02-15', -40.00, 2309003, NULL),
    ('1973-02-15', 250.00, 2309004, NULL),
    ('1973-02-15', -80.00, 2309005, NULL),
    ('1973-02-15', 30.00, 2309012, NULL),
    ('1973-02-15', 10.00, 2309013, NULL);

-- Les factures de mars (TVA et TTC par facture), les articles des factures, les encaissements et leurs ventilations.
EXEC sp_executesql N'
-- Pieces COMPTABILISEES (date renseignee) : une facture non comptabilisee bloque la validation des soldes du releve de TOUS les comptes
-- (EcrivainRelevesClients.cs:286 et :291) ; ce jeu ne doit pas bloquer PROC_RELCLI. (Ce commentaire est dans la chaine dynamique : sans guillemet ici.)
INSERT INTO jeu.Facture (NumeroFacture, NumeroDemande, IdClient, DateFacture, MontantTtc, MontantTva, DateComptabilisation) VALUES
    (''BALF1'', ''BALD1'', 2309001, ''1973-03-05 10:00'', 1200.00, 200.00, ''1973-03-31''),
    (''BALF3'', ''BALD3'', 2309003, ''1973-03-12 10:00'', 360.00, 60.00, ''1973-03-31''),
    (''BALF7'', ''BALD7'', 2309007, ''1973-03-18 10:00'', 200.00, 0.00, ''1973-03-31'');
INSERT INTO jeu.LigneFacture (Id, MontantTtc, NumeroFacture, IdClient, PrixUnitaire, Quantite,
                                MontantInpi, MontantBodacc, MontantAutre, CreeLe) VALUES
    (96300001, 1000.00, ''BALF1'', 2309001, 1000.00, 1, 0.00, 0.00, 0.00, ''1973-03-05''),
    (96300002, 45.00, ''BALF1'', 2309001, 0.00, 1, 25.00, 15.00, 5.00, ''1973-03-05''),
    (96300003, 300.00, ''BALF3'', 2309003, 300.00, 1, 0.00, 0.00, 0.00, ''1973-03-12''),
    (96300004, 200.00, ''BALF7'', 2309007, 200.00, 1, 0.00, 0.00, 0.00, ''1973-03-18'');
INSERT INTO jeu.Encaissement (Id, Montant, DateEncaissement, ModePaiement, DateComptabilisation) VALUES
    (96100001, 500.00, ''1973-03-10'', ''CH'', ''1973-03-31''),
    (96100003, 360.00, ''1973-03-12'', ''PV'', ''1973-03-31''),
    (96100007, 200.00, ''1973-03-20'', ''CH'', ''1973-03-31''),
    (96100008, 50.00, ''1973-03-15'', ''CH'', ''1973-03-31''),
    (96100009, 100.00, ''1973-03-16'', ''CH'', ''1973-03-31''),
    (96100010, 70.00, ''1973-03-16'', ''CH'', ''1973-03-31''),
    (96100011, 80.00, ''1973-03-16'', ''CH'', ''1973-03-31'');
INSERT INTO jeu.Ventilation (Id, IdEncaissement, IdClient, Montant, DateVentilation) VALUES
    (96200002, 96100001, 2309002, 500.00, ''1973-03-10''),
    (96200003, 96100003, 2309003, 360.00, ''1973-03-12''),
    (96200007, 96100007, 2309007, 200.00, ''1973-03-20''),
    (96200008, 96100008, 2309008, 50.00, ''1973-03-15''),
    (96200009, 96100009, 2309009, 100.00, ''1973-03-16''),
    (96200010, 96100010, 2309010, 70.00, ''1973-03-16''),
    (96200011, 96100011, 2309011, 80.00, ''1973-03-16'');
';
