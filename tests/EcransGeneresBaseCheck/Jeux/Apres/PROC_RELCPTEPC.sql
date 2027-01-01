-- Les critères de la procédure de « Gestion des comptes PC » (Apres/PROC_RELCPTEPC.gestes, lot 25 du plan-30d57fd7, 01/01/2027), posés après les autres jeux pour ne
-- pas changer leurs listes : 26PR7521, le compte d'une prévention ; 26RJ7522, le compte d'une PC clôturée à J-10, sans adresse par défaut. Identifiants 22510xx.
EXEC sp_executesql N'
INSERT INTO jeu.Client (Id, Abrege, NumeroCompte, Nom, Prenom, Civilite, Type, Statut, EstComptePc, EstCompteWeb, Groupe, ReleveFacture) VALUES
    (2251021, ''26PR7521'', ''41126PR7521'', ''ETRAVE CONSEIL'', NULL, ''PM'', ''C'', ''A'', 1, 0, ''PR'', 1), (2251022, ''26RJ7522'', ''41126RJ7522'', ''FILIERE BOIS'', NULL, ''PM'', ''C'', ''A'', 1, 0, ''PC'', 1);
INSERT INTO jeu.ClientAdresse (IdClient, LigneAdresse, SuiteAdresse, CodePostal, Localite, ParDefaut) VALUES (2251021, ''21 rue des Comptes'', NULL, ''38000'', ''GRENOBLE'', 1);
INSERT INTO jeu.PreventionV2 (PREVE_ID_PREVE, PREVE_NUM_PRV, PREVE_NOM_AFFAIRE, PREVE_DATE_OUVERTURE, PREVE_ID_CLIEN) VALUES (2251121, ''2026PR7521'', ''ETRAVE CONSEIL'', DATEADD(DAY, -60, @aujourdhui), 2251021);
INSERT INTO jeu.ProcedureCollectiveV2 (PRCLL_ID_PRCLL, PRCLL_NUM_PC, PRCLL_ID_CLIEN, PRCLL_ID_PYEUR, PRCLL_NOM_AFFAIRE, PRCLL_DATE_OUVERTURE, PRCLL_DATE_CLOTURE) VALUES
    (2251122, ''2026RJ7522'', 2251022, NULL, ''FILIERE BOIS'', DATEADD(DAY, -300, @aujourdhui), DATEADD(DAY, -10, @aujourdhui));', N'@aujourdhui datetime', @aujourdhui;
