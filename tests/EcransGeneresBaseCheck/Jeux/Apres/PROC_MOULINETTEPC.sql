-- Jeu de Jeux/Apres/PROC_MOULINETTEPC.gestes (lot 18 du plan-9ec7f16d, 26/12/2026) : une PC sans compte client dont le débiteur a une adresse
-- (FrmTraitement.frm, m_CreeCLiCompteFromEntreprise :760-860). Identifiants 1893xxx. Colonnes : celles de PROC_CINS.sql et PROC_GCLIENT.sql.
EXEC sp_executesql N'
INSERT INTO ref.Civilite (Code) SELECT ''PM'' WHERE NOT EXISTS (SELECT 1 FROM ref.Civilite WHERE Code = ''PM'');
SET IDENTITY_INSERT rcs.Adresse ON;
INSERT INTO rcs.Adresse (Id, NomVoie, CodePostal, Localite, Pays) VALUES (1893501, ''8 quai du Banc'', ''38000'', ''GRENOBLE'', ''FRA'');
SET IDENTITY_INSERT rcs.Adresse OFF;
SET IDENTITY_INSERT rcs.Personne ON;
INSERT INTO rcs.Personne (Id, Nature) VALUES (1893301, ''Morale'');
SET IDENTITY_INSERT rcs.Personne OFF;
SET IDENTITY_INSERT rcs.Identite ON;
INSERT INTO rcs.Identite (IdPersonne, Id, SirenDeclare, Civilite, Denomination, IdAdresse) VALUES (1893301, 1893301, ''518933010'', ''PM'', ''MOULINETTE DU BANC'', 1893501);
SET IDENTITY_INSERT rcs.Identite OFF;
SET IDENTITY_INSERT v2.PROCEDURE_COLLECTIVE ON;
INSERT INTO v2.PROCEDURE_COLLECTIVE (PRCLL_ID_PRCLL, PRCLL_NUM_PC, PRCLL_NOM_AFFAIRE, PRCLL_FORFAIT_FACTURE, PRCLL_EXTERIEUR, PRCLL_ID_CLIEN, PRCLL_ID_RPRTR,
    PRCLL_CODE_SOLUTION, PRCLL_DATE_SOLUTION) VALUES (1893001, ''1990P18931'', ''MOULINETTE DU BANC'', 0, 0, NULL, 1893301, ''S14'', ''20260115'');
SET IDENTITY_INSERT v2.PROCEDURE_COLLECTIVE OFF;';
