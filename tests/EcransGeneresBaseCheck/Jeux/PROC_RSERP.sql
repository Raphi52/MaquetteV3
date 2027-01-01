-- Jeu des « Rejets Serpent » (LecteurRejetsSerpent, EcrivainRejetsSerpent ; lot 28 du plan-30d57fd7). Identifiants 11070xx. Les inscriptions et leurs débiteurs sont ceux de PROC_RADINS.sql, joué avant : une
-- inscription de plus changerait les listes des autres écrans.
-- Trois numéros Experian : 1107101 (une inscription), 1107102 (deux inscriptions), 1107103 (aucune).
SET IDENTITY_INSERT edi.SocieteSurveillee ON;
INSERT INTO edi.SocieteSurveillee (Id, IdIdentite, IdAdresse)
    SELECT 1107100 + v.n, p.IdIdentite, p.IdAdresse FROM (VALUES (1, 1102001), (2, 1102002), (3, 1102009)) AS v (n, IdSurete) JOIN rcs.PartieSurete AS p ON p.IdSurete = v.IdSurete AND p.Qualite = N'Debiteur';
SET IDENTITY_INSERT edi.SocieteSurveillee OFF;
INSERT INTO edi.DebiteurExperian (IdPartieSurete, IdSocieteSurveillee)
    SELECT p.Id, v.Numero FROM (VALUES (1102001, 1107101), (1102002, 1107102), (1102003, 1107102)) AS v (IdSurete, Numero) JOIN rcs.PartieSurete AS p ON p.IdSurete = v.IdSurete AND p.Qualite = N'Debiteur';
SET IDENTITY_INSERT edi.RejetExperian ON;
INSERT INTO edi.RejetExperian (Id, EstTraite, CreeLe, TraiteLe, IdCompte, IdSocieteSurveillee, IdSurete, NumeroEnvoi, EnvoyeLe, CompteRenduLe, TypeSegment, CodeRubrique, CodeErreur, LibelleErreur) VALUES
    (1107001, 0, @aujourdhui, NULL, NULL, 1107101, 1102001, 412, DATEADD(DAY, -3, @aujourdhui), DATEADD(DAY, -2, @aujourdhui), 'PS', 'IQ', '07', N'RUBRIQUE OBLIGATOIRE ABSENTE'),
    -- déjà traité : hors de la liste d'ouverture (jumeau montré : 1107001)
    (1107002, 1, @aujourdhui, DATEADD(DAY, -1, @aujourdhui), (SELECT MIN(Id) FROM soc.Compte), 1107101, 1102001, 412, DATEADD(DAY, -3, @aujourdhui), DATEADD(DAY, -2, @aujourdhui), 'PS', 'IR', '07', N'RUBRIQUE OBLIGATOIRE ABSENTE'),
    -- inscription non identifiée : son débiteur en a une, deux, aucune
    (1107003, 0, @aujourdhui, NULL, NULL, 1107101, NULL, 410, DATEADD(DAY, -5, @aujourdhui), DATEADD(DAY, -4, @aujourdhui), 'AA', 'BM', '12', N'CODE POSTAL ERRONÉ'),
    (1107004, 0, @aujourdhui, NULL, NULL, 1107102, NULL, 410, DATEADD(DAY, -5, @aujourdhui), DATEADD(DAY, -4, @aujourdhui), 'AA', NULL, '31', N'DOSSIER REFUSÉ'),
    (1107005, 0, @aujourdhui, NULL, NULL, 1107103, NULL, NULL, NULL, DATEADD(DAY, -6, @aujourdhui), NULL, NULL, '99', N'DOSSIER INCONNU');
SET IDENTITY_INSERT edi.RejetExperian OFF;
