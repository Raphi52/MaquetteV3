-- « Passage en comptabilité » (lot 23 du plan-0b5d53ce, 10/12/2026) : trois remis de MAI 2011, dans l'exercice L23EX de PROC_CLOTJOURNAUX.sql et
-- hors des périodes des autres jeux (autour du jour). Joué après PROC_GCOM.sql (le mode L22CH, groupé par défaut : R_MODEPAIEME_GROUPE vaut 1,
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
