-- Jeu de LecteurTropPercus et EcrivainTropPercus (« Trop-perçus », PROC_TROPPERCU), lot 45 du plan-0b5d53ce (11/12/2026), ET les lignes v2.* des autres
-- jeux du lot (PROC_CLIDIVERS, PROC_CLIPROVI, PROC_CPTEMANDATAIRE, PROC_CENTRAVOC) : leurs tables (AFFAIRE, EXPRIMER, MODE_PAIEMENT, BANQUE, PAYEUR,
-- CLIENT_SOLDE...) naissent dans des jeux joués avant celui-ci et après les leurs (ordre des noms) ; leurs clients (fac.ClientNomme) sont dans leurs jeux.
-- Identifiants 25450xx (encaissements), 25451xx (ventilations), 25452xx (clients), 25453xx (affaires), 25454xx (demandes), 25455xx (articles),
-- 25459xx (banques, payeurs). Les dates sont fixes (2019-2020), loin des autres jeux.
--
-- TROP-PERÇUS (frmGestTropPercus.frm, CalculerAffairesRemb :836-994, TraiterAffaire :996-1119) : le client divers L45TPD (M. TROPQCINQ Luc) et
-- L45TPV (sans nom), ventilés le 15/02/2019 :
--   2545321 encaissé 100,00, facturé 70,00 (demande V) : 30,00 -- retenue ;
--   2545322 encaissé 50,00, facturé 49,50 : 0,50 sous le rompu (1,00 aux recherches) -- ECARTEE, jumeau 2545321 ;
--   2545323 encaissé 40,00, une demande en cours (A) : pas terminée (VerifFinAffaire) -- ECARTEE, jumeau 2545321 ;
--   2545324 encaissé 20,00, sans demande : 20,00 -- retenue ;
--   2545325 encaissé 15,00 le 10/01/2019 (HORS période), facturé 5,00 le 15/02/2019 : retenue avec « Recherche étendue » seulement ;
--   2545326 encaissé 12,00, client L45TPV SANS NOM : 12,00 -- EnCours « Bénéficiaire à compléter ».
-- La banque de remboursement BQ45 (EstPourLettreCheque = 1, mode L45RBT de type RBT, compteur 7001, modèle Expresso_LC_BQ45) et le mode de passage en
-- profit L45PR.

EXEC sp_executesql N'
-- Les modes de paiement du lot : L45CH (chèque, utilisable en saisie, le mode des clients de PROC_CLIPROVI), L45RB (remboursement utilisable en
-- saisie), L45RBT (le mode de la banque de remboursement BQ45), L45PR (le passage en profit).
DELETE FROM fac.ModePaiement WHERE Code = ''L45CH''; -- entre inactif avec les clients de PROC_CLIPROVI
INSERT INTO fac.ModePaiement (Code, Libelle, EstActif, TypeMode, EstRemisVisible) VALUES
    (''L45CH'', ''Chèque (banc 45)'', 1, ''CH'', 1), (''L45RB'', ''Remboursement saisi (banc 45)'', 1, ''RBT'', 1),
    (''L45RBT'', ''Remboursement LC (banc 45)'', 0, ''RBT'', 1), (''L45PR'', ''Profit (banc 45)'', 0, ''REG'', 0);
SET IDENTITY_INSERT fac.Banque ON;
INSERT INTO fac.Banque (Id, Code, Nom, EstPourLettreCheque, CompteurLettreCheque, ModeleLettreCheque, Usage) VALUES
    (2545901, ''BQ45'', ''BANQUE DES TROP PERCUS 45'', 1, 7001, ''Expresso_LC_BQ45'', ''Greffe'');
SET IDENTITY_INSERT fac.Banque OFF;
UPDATE fac.ModePaiement SET IdBanque = 2545901 WHERE Code = ''L45RBT'';

-- Trop-perçus : les clients divers, leurs affaires, demandes, factures, encaissements et ventilations.
INSERT INTO jeu.Client (Id, Abrege, NumeroCompte, Nom, Prenom, Civilite, Type, Statut, EstComptePc, EstCompteWeb) VALUES
    (2545221, ''L45TPD'', ''41100100'', ''TROPQCINQ'', ''Luc'', ''M.'', ''D'', ''A'', 0, 0),
    (2545222, ''L45TPV'', ''41100100'', '''', NULL, NULL, ''D'', ''A'', 0, 0);
INSERT INTO jeu.ClientAdresse (IdClient, LigneAdresse, SuiteAdresse, CodePostal, Localite, ParDefaut, TypeAdresse) VALUES
    (2545221, ''5 rue du Trop Perçu'', NULL, ''38000'', ''GRENOBLE'', 1, ''P'');
INSERT INTO jeu.Affaire (Id, CreeLe, Libelle) VALUES
    (2545321, ''2019-02-01'', ''TP45 A''), (2545322, ''2019-02-02'', ''TP45 B''), (2545323, ''2019-02-03'', ''TP45 C''),
    (2545324, ''2019-02-04'', ''TP45 D''), (2545325, ''2019-01-05'', ''TP45 E''), (2545326, ''2019-02-06'', ''TP45 F'');
INSERT INTO jeu.Demande (Id, NumeroDemande, Etat, CodeFonction, IdAffaire) VALUES
    (2545421, ''19454540021'', ''V'', ''XTP45'', 2545321), (2545422, ''19454540022'', ''V'', ''XTP45'', 2545322),
    (2545423, ''19454540023'', ''A'', ''XTP45'', 2545323), (2545425, ''19454540025'', ''V'', ''XTP45'', 2545325);
INSERT INTO jeu.Facture (NumeroFacture, NumeroDemande, IdClient, MontantTtc, DateFacture) VALUES
    (''19-TP45-001'', ''19454540021'', 2545221, 70.00, ''2019-02-10''),
    (''19-TP45-002'', ''19454540022'', 2545221, 49.50, ''2019-02-11''),
    (''19-TP45-005'', ''19454540025'', 2545221, 5.00, ''2019-02-15T10:00:00'');
INSERT INTO jeu.Encaissement (Id, Montant, DateEncaissement, NomPayeur, NumeroTitre, ModePaiement) VALUES
    (2545021, 100.00, ''2019-02-15'', ''M. TROPQCINQ Luc'', ''TP45CH1'', ''L45CH''), (2545022, 50.00, ''2019-02-15'', ''M. TROPQCINQ Luc'', ''TP45CH2'', ''L45CH''),
    (2545023, 40.00, ''2019-02-15'', ''M. TROPQCINQ Luc'', ''TP45CH3'', ''L45CH''), (2545024, 20.00, ''2019-02-15'', ''M. TROPQCINQ Luc'', ''TP45CH4'', ''L45CH''),
    (2545025, 15.00, ''2019-01-10'', ''M. TROPQCINQ Luc'', ''TP45CH5'', ''L45CH''), (2545026, 12.00, ''2019-02-15'', ''SANS NOM'', ''TP45CH6'', ''L45CH'');
INSERT INTO jeu.Ventilation (Id, IdEncaissement, IdAffaire, IdClient, Montant, DateVentilation) VALUES
    (2545121, 2545021, 2545321, 2545221, 100.00, ''2019-02-15''), (2545122, 2545022, 2545322, 2545221, 50.00, ''2019-02-15''),
    (2545123, 2545023, 2545323, 2545221, 40.00, ''2019-02-15''), (2545124, 2545024, 2545324, 2545221, 20.00, ''2019-02-15''),
    (2545125, 2545025, 2545325, 2545221, 15.00, ''2019-01-10''), (2545126, 2545026, 2545326, 2545222, 12.00, ''2019-02-15'');

-- PROC_CLIDIVERS : la facture, l encaissement, la demande expédiée et l affaire de DI45D (2545204), que la fusion fait passer à DI45A.
INSERT INTO jeu.Affaire (Id, CreeLe, Libelle) VALUES (2545301, ''2020-05-06'', ''CD45 A'');
INSERT INTO jeu.Demande (Id, NumeroDemande, Etat, CodeFonction, IdAffaire, IdClientExpedition) VALUES
    (2545401, ''20454540001'', ''V'', ''XCD45'', 2545301, 2545204);
INSERT INTO jeu.Facture (NumeroFacture, NumeroDemande, IdClient, MontantTtc, DateFacture) VALUES
    (''20-CD45-001'', ''20454540001'', 2545204, 12.00, ''2020-05-06T09:30:00'');
INSERT INTO jeu.Encaissement (Id, Montant, DateEncaissement, NomPayeur, ModePaiement) VALUES
    (2545001, 12.00, ''2020-05-06'', ''M. BANKCINQ Jean'', ''L45CH'');
INSERT INTO jeu.Ventilation (Id, IdEncaissement, IdAffaire, IdClient, Montant, DateVentilation) VALUES
    (2545101, 2545001, 2545301, 2545204, 12.00, ''2020-05-06'');

-- PROC_CLIPROVI : deux provisions déjà saisies sur L45CPA (2545211), comme AjoutProvision les écrit -- celle du 10/03/2020 avec son encaissement,
-- celle du 09/03/2020 sans (la saisie annulée). La procédure du compte PC 26PC0045 (2545215), payeur 2545932.
INSERT INTO jeu.Affaire (Id, CreeLe, Libelle) VALUES
    (2545311, ''2020-03-10T10:00:00'', ''VENTILATION du compte client : 2545211 (L45CPA)''),
    (2545312, ''2020-03-09T10:00:00'', ''VENTILATION du compte client : 2545211 (L45CPA)'');
INSERT INTO jeu.Demande (Id, NumeroDemande, Etat, CodeFonction, IdAffaire, Nom, CreeLe) VALUES
    (2545411, ''20454540011'', ''V'', ''FACT'', 2545311, ''VENTILATION du Cmpt N° 2545211'', ''2020-03-10T10:00:00''),
    (2545412, ''20454540012'', ''V'', ''FACT'', 2545312, ''VENTILATION du Cmpt N° 2545211'', ''2020-03-09T10:00:00'');
INSERT INTO jeu.DemandeurV2 (X_EXPRM_ID_DMND, X_EXPRM_ID_CLIEN) VALUES (2545411, 2545211), (2545412, 2545211);
INSERT INTO jeu.Encaissement (Id, Montant, DateEncaissement, NomPayeur, NumeroTitre, ModePaiement) VALUES
    (2545011, 250.00, ''2020-03-10'', ''M. COMPTE PROVISION A'', ''0045001'', ''L45CH'');
INSERT INTO jeu.Ventilation (Id, IdEncaissement, IdAffaire, IdClient, Montant, DateVentilation) VALUES
    (2545111, 2545011, 2545311, 2545211, 250.00, ''2020-03-10'');

-- PROC_CPTEMANDATAIRE : le payeur principal MAND45 (2545931) et deux comptes PC qu il paie, arrêtés au 31/01/2020 :
--   26PC4531 (2545231), PC OUVERTE : facture de 120,00 (TVA 20,00 ; article 80,00 HT et 20,00 de débours), encaissé 50,00 -- solde -70,00 ;
--   26PC4532 (2545232), PC CLÔTURÉE : facture de 60,00 (TVA 10,00 ; article 50,00 HT), encaissé 60,00 -- solde 0,00.
-- Le payeur 2545932 (PAYEUR PC 45, principal) de la procédure du compte PC 26PC0045 de PROC_CLIPROVI.
INSERT INTO jeu.Payeur (Id, Abrege, Libelle, LigneAdresse, SuiteAdresse, CodePostal, Localite, EstPrincipal) VALUES
    (2545931, ''MAND45'', ''MAITRE MANDATAIRE 45'', ''8 boulevard des Mandats'', NULL, ''38000'', ''GRENOBLE'', 1),
    (2545932, ''PAYPC45'', ''PAYEUR PC 45'', NULL, NULL, NULL, NULL, 1);
INSERT INTO jeu.Client (Id, Abrege, NumeroCompte, Nom, Prenom, Civilite, Type, Statut, EstComptePc, EstCompteWeb) VALUES
    (2545231, ''26PC4531'', ''26PC4531'', ''DEBITEUR UN 45'', NULL, ''PM'', ''C'', ''A'', 1, 0),
    (2545232, ''26PC4532'', ''26PC4532'', ''DEBITEUR DEUX 45'', NULL, ''PM'', ''C'', ''A'', 1, 0);
INSERT INTO jeu.ProcedureCollectiveV2 (PRCLL_ID_PRCLL, PRCLL_ID_CLIEN, PRCLL_ID_PYEUR, PRCLL_NUM_PC, PRCLL_DATE_CLOTURE) VALUES
    (2545931, 2545231, 2545931, ''2026PC4531'', NULL), (2545932, 2545232, 2545931, ''2026PC4532'', ''2020-01-05''),
    (2545933, 2545215, 2545932, ''2026PC0045'', NULL);
INSERT INTO jeu.Facture (NumeroFacture, NumeroDemande, IdClient, IdPayeur, MontantTtc, MontantTva, DateFacture) VALUES
    (''20-MD45-001'', ''20454540031'', 2545231, 2545931, 120.00, 20.00, ''2020-01-15''),
    (''20-MD45-002'', ''20454540032'', 2545232, 2545931, 60.00, 10.00, ''2020-01-16'');
INSERT INTO jeu.LigneFacture (Id, MontantTtc, IdClient, CodeArticle, PrixUnitaire, Quantite, MontantInpi,
                                MontantBodacc, MontantAutre, CreeLe, NumeroFacture, Libelle) VALUES
    (2545531, 120.00, 2545231, ''PCDEP45'', 80.00, 1, 0, 0, 20.00, ''2020-01-15'', ''20-MD45-001'', ''Dépôt PC 45''),
    (2545532, 60.00, 2545232, ''PCDEP45'', 50.00, 1, 0, 0, 0, ''2020-01-16'', ''20-MD45-002'', ''Dépôt PC 45'');
INSERT INTO jeu.Encaissement (Id, Montant, DateEncaissement, NomPayeur, ModePaiement) VALUES
    (2545031, 50.00, ''2020-01-20'', ''MAITRE MANDATAIRE 45'', ''L45CH''), (2545032, 60.00, ''2020-01-21'', ''MAITRE MANDATAIRE 45'', ''L45CH'');
INSERT INTO jeu.Ventilation (Id, IdEncaissement, IdClient, IdPayeur, Montant, DateVentilation) VALUES
    (2545131, 2545031, 2545231, 2545931, 50.00, ''2020-01-20''), (2545132, 2545032, 2545232, 2545931, 60.00, ''2020-01-21'');

-- PROC_CENTRAVOC : le compte central 45450000 (CENTRAL45, 2545241) validé au 01/03/2020 (solde 100,00, février 2020 validé) ; mars 2020 : les
-- factures 20-AV45-001 (AV45A, 120,00 TTC dont 20,00 de TVA ; un article de 80,00 HT et 20,00 de débours) et 20-AV45-002 (AV45B, 60,00 TTC dont
-- 10,00 de TVA ; un article de 50,00 HT), la provision du compte central (200,00 le 15/03/2020) et l encaissement de AV45A (120,00 le 20/03/2020).
INSERT INTO fac.SoldeClient (DateSolde, Montant, IdClient, IdCompte) VALUES (''2020-03-01'', 100.00, 2545241, (SELECT MIN(Id) FROM soc.Compte WHERE IdV2 = 2000901));
INSERT INTO jeu.Facture (NumeroFacture, NumeroDemande, IdClient, MontantTtc, MontantTva, DateFacture) VALUES
    (''20-AV45-001'', ''20454540041'', 2545242, 120.00, 20.00, ''2020-03-05T10:00:00''),
    (''20-AV45-002'', ''20454540042'', 2545243, 60.00, 10.00, ''2020-03-12T10:00:00'');
INSERT INTO jeu.LigneFacture (Id, MontantTtc, IdClient, CodeArticle, PrixUnitaire, Quantite, MontantInpi,
                                MontantBodacc, MontantAutre, CreeLe, NumeroFacture, Libelle, Commentaire) VALUES
    (2545541, 120.00, 2545242, ''AVDEP45'', 80.00, 1, 0, 0, 20.00, ''2020-03-05'', ''20-AV45-001'', ''DEPOT ACTES'', ''Dossier Alpha''),
    (2545542, 60.00, 2545243, ''AVKBIS45'', 50.00, 1, 0, 0, 0, ''2020-03-12'', ''20-AV45-002'', ''EXTRAIT KBIS'', NULL);
INSERT INTO jeu.Encaissement (Id, Montant, DateEncaissement, NomPayeur, NumeroTitre, ModePaiement) VALUES
    (2545041, 200.00, ''2020-03-15'', ''CENTRALISATION AVOCATS 45'', NULL, ''L45CH''), (2545042, 120.00, ''2020-03-20'', ''ME Anne ALPHA45'', ''0045777'', ''L45CH'');
INSERT INTO jeu.Ventilation (Id, IdEncaissement, IdClient, Montant, DateVentilation) VALUES
    (2545141, 2545041, 2545241, 200.00, ''2020-03-15T12:00:00''), (2545142, 2545042, 2545242, 120.00, ''2020-03-20T12:00:00'');

-- PROC_CLIDIVSTATS : la ventilation qui « utilise » DI45S07 (2545607) ; la facture de 10 € de DI45S08 (2545608) et son encaissement de 10 € en 2019
-- (soldé, sans mouvement depuis deux ans) ; la facture impayée de DI45S09 (2545609).
INSERT INTO jeu.Facture (NumeroFacture, NumeroDemande, IdClient, MontantTtc, DateFacture) VALUES
    (''19-ST45-008'', ''19454560008'', 2545608, 10.00, ''2019-01-02T10:00:00''),
    (''19-ST45-009'', ''19454560009'', 2545609, 10.00, ''2019-01-02T11:00:00'');
-- Leurs lignes d''articles : une facture de RIG v2 cite son client dans ARTICLE_UTILISE (IdClient), et c''est elle que « Inutilisés » lit
-- (frmGestClienDivers.frm:2187, aucune lecture de FACTURE) ; sans elles, DI45S09 sortait « inutilisé » (EcransGeneresBaseCheck, 11/12/2026).
INSERT INTO jeu.LigneFacture (Id, MontantTtc, IdClient, CodeArticle, PrixUnitaire, Quantite, MontantInpi,
                                MontantBodacc, MontantAutre, CreeLe, NumeroFacture, Libelle) VALUES
    (2545561, 10.00, 2545608, ''PCDEP45'', 10.00, 1, 0, 0, 0, ''2019-01-02'', ''19-ST45-008'', ''Copie 45''),
    (2545562, 10.00, 2545609, ''PCDEP45'', 10.00, 1, 0, 0, 0, ''2019-01-02'', ''19-ST45-009'', ''Copie 45'');
INSERT INTO jeu.Encaissement (Id, Montant, DateEncaissement, NomPayeur, NumeroTitre, ModePaiement) VALUES
    (2545061, 10.00, ''2019-01-03'', ''M. STATQDORT Leo'', ''ST45CH8'', ''L45CH''), (2545062, 5.00, ''2026-11-06'', ''M. STATQUSAGE Marc'', ''ST45CH7'', ''L45CH'');
INSERT INTO jeu.Ventilation (Id, IdEncaissement, IdClient, Montant, DateVentilation) VALUES
    (2545161, 2545061, 2545608, 10.00, ''2019-01-03''), (2545162, 2545062, 2545607, 5.00, ''2026-11-06'');
',
    N'@aujourdhui datetime', @aujourdhui;
