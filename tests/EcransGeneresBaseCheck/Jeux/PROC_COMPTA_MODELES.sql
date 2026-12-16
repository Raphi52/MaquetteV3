-- « Modèles d'écritures » (lot 23 du plan-0b5d53ce, 11/12/2026) : COMPTA_MODELE et COMPTA_LIGNE_MODELE aux colonnes et aux types de RIG v2
-- (RigApplication\Source\BaseDeDonnées\RigDatabase\dbo\Tables\COMPTA_MODELE.sql et COMPTA_LIGNE_MODELE.sql : identifiants IDENTITY). Joué après
-- PROC_CLOTJOURNAUX.sql (les journaux L23OD et L23BQ, les comptes du banc 23). Identifiants 23001xx.
--   2300101 « Abonnement banc 23 » : automatisé (le 31 de chaque mois de 2090) -> EnCours ; « Supprimer l'automatisation » le garde (gestes 3 et 4) ;
--   2300102 « Loyer banc 23 » : sans automatisation -> AFaire ; automatisé par le geste 2 (son jumeau refusé : geste 1) ;
--   2300103 « Ancien abonnement 23 » : automatisé jusqu'au 31/12/2010 (terminé) -> AFaire ; supprimé, avec ses lignes (geste 5).
IF OBJECT_ID(N'v2.COMPTA_MODELE') IS NULL
    CREATE TABLE v2.COMPTA_MODELE (CMODL_ID_CMODL int IDENTITY(1, 1) NOT NULL PRIMARY KEY, CMODL_LIBELLE varchar(128) NULL, CMODL_DATE_PROCHAINE datetime NULL,
        CMODL_DATE_FIN datetime NULL, CMODL_PERIODE_NOMBRE int NULL, CMODL_PERIODE_TYPE varchar(1) NULL);
IF OBJECT_ID(N'v2.COMPTA_LIGNE_MODELE') IS NULL
    CREATE TABLE v2.COMPTA_LIGNE_MODELE (CLMOD_ID_CLMOD bigint IDENTITY(1, 1) NOT NULL PRIMARY KEY, CLMOD_NUMERO_COMPTE varchar(17) NOT NULL,
        CLMOD_CODE_JOURNAL varchar(8) NOT NULL, CLMOD_LIBELLE varchar(255) NULL, CLMOD_DEBIT money NULL, CLMOD_CREDIT money NULL, CLMOD_REFERENCE varchar(255) NULL,
        CLMOD_DATE_CREATION datetime NOT NULL, CLMOD_ID_CMODL int NOT NULL, CLMOD_ID_CFOUR_LC int NULL);
EXEC sp_executesql N'
SET IDENTITY_INSERT v2.COMPTA_MODELE ON;
INSERT INTO v2.COMPTA_MODELE (CMODL_ID_CMODL, CMODL_LIBELLE, CMODL_DATE_PROCHAINE, CMODL_DATE_FIN, CMODL_PERIODE_NOMBRE, CMODL_PERIODE_TYPE) VALUES
    (2300101, ''Abonnement banc 23'', ''20900131'', ''20901231'', 1, ''3''),
    (2300102, ''Loyer banc 23'', NULL, NULL, NULL, NULL),
    (2300103, ''Ancien abonnement 23'', ''20100131'', ''20101231'', 1, ''3'');
SET IDENTITY_INSERT v2.COMPTA_MODELE OFF;
SET IDENTITY_INSERT v2.COMPTA_LIGNE_MODELE ON;
INSERT INTO v2.COMPTA_LIGNE_MODELE (CLMOD_ID_CLMOD, CLMOD_NUMERO_COMPTE, CLMOD_CODE_JOURNAL, CLMOD_LIBELLE, CLMOD_DEBIT, CLMOD_CREDIT, CLMOD_REFERENCE,
                                    CLMOD_DATE_CREATION, CLMOD_ID_CMODL) VALUES
    (2300111, ''62623000'', ''L23OD'', ''Abonnement banc 23'', 50, 0, '''', ''20110101'', 2300101),
    (2300112, ''41123000'', ''L23OD'', ''Abonnement banc 23'', 0, 50, '''', ''20110101'', 2300101),
    (2300121, ''62623000'', ''L23BQ'', ''Loyer banc 23'', 80, 0, ''LOYER'', ''20110101'', 2300102),
    (2300122, ''51203000'', ''L23BQ'', ''Loyer banc 23'', 0, 80, ''LOYER'', ''20110101'', 2300102),
    (2300131, ''62623000'', ''L23OD'', ''Ancien abonnement 23'', 20, 0, '''', ''20100101'', 2300103),
    (2300132, ''41123000'', ''L23OD'', ''Ancien abonnement 23'', 0, 20, '''', ''20100101'', 2300103);
SET IDENTITY_INSERT v2.COMPTA_LIGNE_MODELE OFF;
';
