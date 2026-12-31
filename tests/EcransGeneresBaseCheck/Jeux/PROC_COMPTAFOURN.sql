-- « Fournisseurs » (lot 23 du plan-0b5d53ce, 10/12/2026) : fac.Fournisseur, son adresse dans rcs.Adresse. Joué APRÈS PROC_CLOTJOURNAUX.sql.
--   2300501 F23A : compte 62623000, payé par lettre-chèque (une écriture de l'exercice clôturé L23EC, hors des listes des autres jeux) ;
--   2300502 F23B : sans compte associé, sans écriture (supprimable).
EXEC sp_executesql N'
SET IDENTITY_INSERT rcs.Adresse ON;
INSERT INTO rcs.Adresse (Id, NomVoie, SuiteAdresse, CodePostal, Localite) VALUES
    (2300501, ''1 rue du Banc'', NULL, ''38000'', ''GRENOBLE''), (2300502, ''2 rue du Banc'', ''Bâtiment B'', ''26000'', ''VALENCE'');
SET IDENTITY_INSERT rcs.Adresse OFF;
SET IDENTITY_INSERT fac.Fournisseur ON;
INSERT INTO fac.Fournisseur (Id, Code, NumeroCompte, Designation, IdAdresse) VALUES
    (2300501, ''F23A'', ''62623000'', ''FOURNISSEUR ALPHA 23'', 2300501), (2300502, ''F23B'', NULL, ''FOURNISSEUR BETA 23'', 2300502);
SET IDENTITY_INSERT fac.Fournisseur OFF;
SET IDENTITY_INSERT fac.LigneEcriture ON;
INSERT INTO fac.LigneEcriture (Id, NumeroCompte, CodeJournal, CodeExercice, NumeroPiece, Libelle, Debit, Credit, EstModifiable, DateComptable, CreeLe, IdFournisseur, ModifieLe) VALUES
    (2300015, ''62623000'', ''L23OD'', ''L23EC'', 1, ''Lettre-chèque F23A'', 0, 45, 0, ''20090615'', ''20090615'', 2300501, ''20090615'');
SET IDENTITY_INSERT fac.LigneEcriture OFF;
';
