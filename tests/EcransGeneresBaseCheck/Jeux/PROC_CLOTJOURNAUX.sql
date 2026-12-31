-- Jeu COMMUN de la comptabilité générale de l'Expresso (lot 23 du plan-0b5d53ce, 10/12/2026), posé par le premier de ses jeux dans l'ordre des noms
-- (PROC_CLOTJOURNAUX.sql) : « Clôture des journaux », « Saisie des écritures », « Éditions comptables », « Exercices comptables », « Journaux
-- comptables », « Plan comptable », « Rapprochement bancaire », « Édition de TVA » et « Passage en comptabilité » s'en servent. Identifiants 23000xx.
-- Tables : Base/migrations/FAC-004_comptabilite.sql.
-- LES DATES sont de 2011, hors des exercices d'autres jeux (L22EX0, L22EX1 : autour du jour) : chaque liste se lit par une recherche (.recherches).
--   L23EC « Clôturé » (2009), L23EP « Pré-clôturé » (2010), L23EX « Ouvert » (2011) ; compteur GENERAL de L23EX au n° 5 ; L23E90 « Ouvert »
--   (2090), le dernier par date d'ouverture : ses compteurs sont ceux qu'un exercice créé recopie (PROC_COMPTA_EXERCICE.gestes).
--   Journaux : L23BQ (trésorerie, contrepartie 51203000), L23BQM (trésorerie, contrepartie 51222000, le compte de la banque BQ22M de
--   PROC_GESTBANQ.sql), L23CAI (trésorerie, 53023000), L23OD (opérations diverses, 70623002 interdit), L23SOM (en sommeil).
--   Pièces de L23EX : 1 (L23BQ, 10/02/2011, frais 100,00), 2 (L23BQ, 15/02/2011, virement 250,00), 3 (L23BQ, 05/03/2011, intérêts 40,00, pointée
--   et figée), 4 (L23OD, 31/03/2011, facture 120,00 dont TVA 20,00), 5 (L23OD, 31/03/2011, achat 60,00 dont TVA 10,00) ; de L23EP : 1 (L23BQ,
--   01/06/2010, 70,00, figée).

EXEC sp_executesql N'
INSERT INTO fac.ExerciceComptable (Code, Libelle, DateOuverture, DateCloture, EtatComptable) VALUES
    (''L23EC'', ''EXERCICE 2009 BANC 23'', ''20090101'', ''20091231'', ''Clôturé''),
    (''L23EP'', ''EXERCICE 2010 BANC 23'', ''20100101'', ''20101231'', ''Pré-clôturé''),
    (''L23EX'', ''EXERCICE 2011 BANC 23'', ''20110101'', ''20111231'', ''Ouvert''),
    (''L23E90'', ''EXERCICE 2090 BANC 23'', ''20900101'', ''20901231'', ''Ouvert'');
INSERT INTO fac.CompteurPiece (CodeCompteur, CodeExercice, DernierNumero) VALUES
    (''GENERAL'', ''L23EX'', 5), (''GENERAL'', ''L23EP'', 1), (''GENERAL'', ''L23EC'', 0), (''A NOUVEAUX'', ''L23EX'', 0),
    (''GENERAL'', ''L23E90'', 0), (''A NOUVEAUX'', ''L23E90'', 0);
INSERT INTO fac.Compte (Code, Libelle, Nature, EstCentralisable, EstPointable, SensSaisie, EnSommeilLe, IdTauxTva) VALUES
    (''41123000'', ''Clients banc 23'', ''DIV'', 1, 0, ''M'', NULL, NULL), (''44551000'', ''TVA à décaisser'', ''DIV'', 0, 0, ''C'', NULL, NULL),
    (''44566023'', ''TVA déductible banc 23'', ''DIV'', 0, 0, ''D'', NULL, NULL), (''44567000'', ''Crédit de TVA'', ''DIV'', 0, 0, ''D'', NULL, NULL),
    (''44571023'', ''TVA collectée banc 23'', ''DIV'', 0, 0, ''C'', NULL, NULL), (''47199999'', ''Attente des remises en banque'', ''DIV'', 0, 0, ''M'', NULL, NULL),
    (''51222000'', ''Banque du banc 22'', ''DIV'', 0, 0, ''D'', NULL, NULL), (''51203000'', ''Banque rapprochement 23'', ''BAN'', 0, 1, ''D'', NULL, NULL), (''51423000'', ''Banque CCP 23'', ''BAN'', 0, 1, ''D'', NULL, NULL),
    (''53023000'', ''Caisse banc 23'', ''CAI'', 0, 1, ''D'', NULL, NULL), (''62623000'', ''Frais banc 23'', ''CHA'', 0, 0, ''D'', NULL, NULL),
    (''62823000'', ''Charge en sommeil 23'', ''CHA'', 0, 0, ''D'', ''20110102'', NULL), (''70623000'', ''Produits banc 23'', ''PRO'', 0, 0, ''C'', NULL, NULL),
    (''70623001'', ''Débours BODACC 23'', ''PRO'', 0, 0, ''C'', NULL, NULL), (''70623002'', ''Produit interdit 23'', ''PRO'', 0, 0, ''C'', NULL, NULL);
INSERT INTO fac.JournalComptable (Code, CodeCompteur, Libelle, NumeroCompteContrepartie, Nature, ComptesInterdits, CreeLe, EnSommeilLe) VALUES
    (''L23BQ'', ''GENERAL'', ''BANQUE RAPPROCHEMENT 23'', ''51203000'', ''TRE'', NULL, ''20110101'', NULL),
    (''L23BQM'', ''GENERAL'', ''BANQUE BQ22M 23'', ''51222000'', ''TRE'', NULL, ''20110101'', NULL),
    (''L23CAI'', ''GENERAL'', ''CAISSE BANC 23'', ''53023000'', ''TRE'', NULL, ''20110101'', NULL),
    (''L23OD'', ''GENERAL'', ''JOURNAL OD BANC 23'', NULL, ''OD'', ''70623002'', ''20110101'', NULL),
    (''L23SOM'', ''GENERAL'', ''JOURNAL EN SOMMEIL 23'', NULL, ''OD'', NULL, ''20110101'', ''20110102'');
SET IDENTITY_INSERT fac.LigneEcriture ON;
INSERT INTO fac.LigneEcriture (Id, NumeroCompte, CodeJournal, CodeExercice, NumeroPiece, Libelle, Debit, Credit, EstModifiable, Reference, DateComptable, CreeLe, ModifieLe, PointeLe, ReferencePointage) VALUES
    (2300001, ''62623000'', ''L23BQ'', ''L23EX'', 1, ''Frais bancaires 23'', 100, 0, 1, ''R1'', ''20110210'', ''20110210'', ''20110210'', NULL, NULL),
    (2300002, ''51203000'', ''L23BQ'', ''L23EX'', 1, ''Frais bancaires 23'', 0, 100, 1, ''R1'', ''20110210'', ''20110210'', ''20110210'', NULL, NULL),
    (2300003, ''51203000'', ''L23BQ'', ''L23EX'', 2, ''Virement client 23'', 250, 0, 1, NULL, ''20110215'', ''20110215'', ''20110215'', NULL, NULL),
    (2300004, ''41123000'', ''L23BQ'', ''L23EX'', 2, ''Virement client 23'', 0, 250, 1, NULL, ''20110215'', ''20110215'', ''20110215'', NULL, NULL),
    (2300005, ''51203000'', ''L23BQ'', ''L23EX'', 3, ''Intérêts 23'', 40, 0, 0, NULL, ''20110305'', ''20110305'', ''20110305'', ''20110320 10:00'', ''05/03/2011''),
    (2300006, ''70623000'', ''L23BQ'', ''L23EX'', 3, ''Intérêts 23'', 0, 40, 0, NULL, ''20110305'', ''20110305'', ''20110305'', NULL, NULL),
    (2300007, ''41123000'', ''L23OD'', ''L23EX'', 4, ''Facture 23'', 120, 0, 1, NULL, ''20110331'', ''20110331'', ''20110331'', NULL, NULL),
    (2300008, ''70623000'', ''L23OD'', ''L23EX'', 4, ''Facture 23'', 0, 100, 1, NULL, ''20110331'', ''20110331'', ''20110331'', NULL, NULL),
    (2300009, ''44571023'', ''L23OD'', ''L23EX'', 4, ''Facture 23'', 0, 20, 1, NULL, ''20110331'', ''20110331'', ''20110331'', NULL, NULL),
    (2300010, ''62623000'', ''L23OD'', ''L23EX'', 5, ''Achat 23'', 50, 0, 1, NULL, ''20110331'', ''20110331'', ''20110331'', NULL, NULL),
    (2300011, ''44566023'', ''L23OD'', ''L23EX'', 5, ''Achat 23'', 10, 0, 1, NULL, ''20110331'', ''20110331'', ''20110331'', NULL, NULL),
    (2300012, ''41123000'', ''L23OD'', ''L23EX'', 5, ''Achat 23'', 0, 60, 1, NULL, ''20110331'', ''20110331'', ''20110331'', NULL, NULL),
    (2300013, ''51203000'', ''L23BQ'', ''L23EP'', 1, ''Ancien virement 23'', 70, 0, 0, NULL, ''20100601'', ''20100601'', ''20100601'', NULL, NULL),
    (2300014, ''41123000'', ''L23BQ'', ''L23EP'', 1, ''Ancien virement 23'', 0, 70, 0, NULL, ''20100601'', ''20100601'', ''20100601'', NULL, NULL);
SET IDENTITY_INSERT fac.LigneEcriture OFF;
';
