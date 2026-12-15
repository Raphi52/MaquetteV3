-- « Fournisseurs » (lot 23 du plan-0b5d53ce, 10/12/2026) : la table COMPTA_FOURNISSEUR aux colonnes de RIG v2 (RigDatabase\dbo\Tables\
-- COMPTA_FOURNISSEUR.sql) ; joué AVANT PROC_ENCPERDUS.sql (ordre des noms), qui y insère un identifiant et une désignation seuls : le code reste
-- NULL-able et l'identifiant n'est pas une IDENTITY ici (geste.InsererAsync prend alors MAX + 1 sous verrou). Joué APRÈS PROC_CLOTJOURNAUX.sql.
--   2300501 F23A : compte 62623000, payé par lettre-chèque (une écriture de l'exercice clôturé L23EC, hors des listes des autres jeux) ;
--   2300502 F23B : sans compte associé, sans écriture (supprimable).
IF OBJECT_ID(N'v2.COMPTA_FOURNISSEUR') IS NULL
    CREATE TABLE v2.COMPTA_FOURNISSEUR (CFOUR_ID_CFOUR int NOT NULL PRIMARY KEY, CFOUR_CODE_FOURNISSEUR varchar(8) NULL, CFOUR_NUMERO_COMPTE_ASSOCIE varchar(8) NULL,
        CFOUR_DESIGNATION varchar(100) NULL, CFOUR_LIGNE_ADRESSE varchar(255) NULL, CFOUR_SUITE_ADRESSE varchar(255) NULL, CFOUR_CODE_POSTAL varchar(30) NULL,
        CFOUR_VILLE varchar(100) NULL);
EXEC sp_executesql N'
INSERT INTO v2.COMPTA_FOURNISSEUR (CFOUR_ID_CFOUR, CFOUR_CODE_FOURNISSEUR, CFOUR_NUMERO_COMPTE_ASSOCIE, CFOUR_DESIGNATION, CFOUR_LIGNE_ADRESSE, CFOUR_SUITE_ADRESSE,
                                   CFOUR_CODE_POSTAL, CFOUR_VILLE) VALUES
    (2300501, ''F23A'', ''62623000'', ''FOURNISSEUR ALPHA 23'', ''1 rue du Banc'', NULL, ''38000'', ''GRENOBLE''),
    (2300502, ''F23B'', '''', ''FOURNISSEUR BETA 23'', ''2 rue du Banc'', ''Bâtiment B'', ''26000'', ''VALENCE'');
INSERT INTO v2.COMPTA_LIGNE_ECRITURE (CLECR_ID_LIGNE_ECRITURE, CLECR_NUMERO_COMPTE, CLECR_CODE_JOURNAL, CLECR_CODE_EXERCICE, CLECR_NUMERO_PIECE, CLECR_LIBELLE,
        CLECR_DEBIT, CLECR_CREDIT, CLECR_MODIFIABLE, CLECR_DATE_COMPTABLE, CLECR_DATE_CREATION, CLECR_ID_CFOUR_LC) VALUES
    (2300015, ''62623000'', ''L23OD'', ''L23EC'', 1, ''Lettre-chèque F23A'', 0, 45, 0, ''20090615'', ''20090615'', 2300501);
';
