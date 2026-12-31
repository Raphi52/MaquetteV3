-- « Passage en comptabilité » (lot 23 du plan-0b5d53ce, 10/12/2026) : trois remis de MAI 2011, dans l'exercice L23EX de PROC_CLOTJOURNAUX.sql et
-- hors des périodes des autres jeux (autour du jour). Joué après PROC_GCOM.sql (le mode L22CH, groupé par défaut : EstGroupe vaut 1,
-- PROC_GESTMODEPAIEMENT.sql) et PROC_GESTBANQ.sql (la banque BQ22M, compte 51222000, contrepartie du journal L23BQM, et BQ22S sans compte ;
-- aucune banque n'est ajoutée : la liste de PROC_GESTBANQ.attendu ne bouge pas). BQ22G n'a AUCUN encaissement ici : PROC_GESTBANQ.gestes
-- bloc 5 la supprime (« sans remis », frmLstBanq.frm:221-340).
-- Identifiants 23902xx (les 23002xx sont pris par un autre jeu).
--   239011 : deux chèques de BQ22M, les 10 et 11/05/2011 (150,00 + 50,00) -> une pièce au journal L23BQM, non groupée : une ligne de banque par encaissement ;
--   239012 : un chèque de BQ22M et un de BQ22S -> deux banques : l'anomalie de RIG v2, la ligne est rouge ;
--   239013 : un chèque de BQ22M le 12/05/2011 (80,00) -> groupé comme son mode : une ligne de banque.
EXEC sp_executesql N'
INSERT INTO v2.ENCAISSEMENT (ENCMT_ID_ENCMT, ENCMT_MONTANT, ENCMT_DATE_ENCAISSEMENT, ENCMT_DESIGNATION_PAYEUR, ENCMT_NUMERO_TITRE, ENCMT_MODE_PAIEMENT,
                             ENCMT_DATE_COMPTABILISATION, ENCMT_REMIS, ENCMT_ID_BANQU) VALUES
    (2390201, 150, ''20110510 10:00'', ''PAYEUR P23A'', ''P23CH01'', ''L22CH'', NULL, 239011, 2268902),
    (2390202, 50, ''20110511 11:00'', ''PAYEUR P23B'', ''P23CH02'', ''L22CH'', NULL, 239011, 2268902),
    (2390203, 30, ''20110510 10:00'', ''PAYEUR P23C'', ''P23CH03'', ''L22CH'', NULL, 239012, 2268902),
    (2390204, 40, ''20110510 10:00'', ''PAYEUR P23D'', ''P23CH04'', ''L22CH'', NULL, 239012, 2268903),
    (2390205, 80, ''20110512 09:00'', ''PAYEUR P23E'', ''P23CH05'', ''L22CH'', NULL, 239013, 2268902);
';
-- « LC des fournisseurs » (PROC_COMPTA_LCFOURN, lot 23, 11/12/2026) : ses données sont posées ICI, parce que la banque BQ22M n'existe qu'après
-- PROC_GESTBANQ.sql et que PROC_COMPTA_LCFOURN.sql passerait avant lui (ordre des noms). BQ22M fait les lettres-chèques fournisseurs
-- (EstPourLettreChequeFournisseur, une colonne que ni la liste ni les gestes de PROC_GESTBANQ ne lisent) ; deux paiements par lettre-chèque au fournisseur
-- F23A (PROC_COMPTAFOURN.sql), au crédit de son compte 51222000, dans l'exercice clôturé L23EC (hors des listes des autres jeux) :
--   2300021 (pièce 2, 20/06/2009, 60,00, référence FA-23) et 2300023 (pièce 3, 10/07/2009, 25,50, sans référence) : à éditer ;
--   2300025 (pièce 4, 15/07/2009, 12,00) : déjà éditée le 16/07/2009 -- hors de la liste ;
--   2300027 (pièce 5, 01/08/2009, 33,00) : à éditer, aucun geste ne l'édite (la liste du banc garde une ligne après les gestes).
EXEC sp_executesql N'
UPDATE fac.Banque SET EstPourLettreChequeFournisseur = 1 WHERE Id = 2268902;
SET IDENTITY_INSERT fac.LigneEcriture ON;
INSERT INTO fac.LigneEcriture (Id, NumeroCompte, CodeJournal, CodeExercice, NumeroPiece, Libelle, Debit, Credit, EstModifiable, Reference, DateComptable, CreeLe, IdFournisseur, LettreChequeEditeeLe, ModifieLe) VALUES
    (2300021, ''51222000'', ''L23BQM'', ''L23EC'', 2, ''Facture F23A juin'', 0, 60, 0, ''FA-23'', ''20090620'', ''20090620'', 2300501, NULL, ''20090620''),
    (2300022, ''62623000'', ''L23BQM'', ''L23EC'', 2, ''Facture F23A juin'', 60, 0, 0, ''FA-23'', ''20090620'', ''20090620'', NULL, NULL, ''20090620''),
    (2300023, ''51222000'', ''L23BQM'', ''L23EC'', 3, ''Facture F23A juillet'', 0, 25.5, 0, NULL, ''20090710'', ''20090710'', 2300501, NULL, ''20090710''),
    (2300024, ''62623000'', ''L23BQM'', ''L23EC'', 3, ''Facture F23A juillet'', 25.5, 0, 0, NULL, ''20090710'', ''20090710'', NULL, NULL, ''20090710''),
    (2300025, ''51222000'', ''L23BQM'', ''L23EC'', 4, ''Facture F23A éditée'', 0, 12, 0, NULL, ''20090715'', ''20090715'', 2300501, ''20090716'', ''20090715''),
    (2300026, ''62623000'', ''L23BQM'', ''L23EC'', 4, ''Facture F23A éditée'', 12, 0, 0, NULL, ''20090715'', ''20090715'', NULL, NULL, ''20090715''),
    (2300027, ''51222000'', ''L23BQM'', ''L23EC'', 5, ''Facture F23A août'', 0, 33, 0, ''FA-24'', ''20090801'', ''20090801'', 2300501, NULL, ''20090801''),
    (2300028, ''62623000'', ''L23BQM'', ''L23EC'', 5, ''Facture F23A août'', 33, 0, 0, ''FA-24'', ''20090801'', ''20090801'', NULL, NULL, ''20090801'');
SET IDENTITY_INSERT fac.LigneEcriture OFF;
';
