-- ZETA (9794006, PROC_SSAC2A.sql) : sans activité, et déjà relancée ; posée juste avant les gestes, sa diligence n'entre ainsi dans la liste d'aucun autre écran.
EXEC sp_executesql N'
UPDATE rcs.Dossier SET EstSansActivite = 1 WHERE Id = 9794006;
SET IDENTITY_INSERT rcs.Action ON; INSERT INTO rcs.Action (Id, IdDossier, CodeProcessus, EtatAction) VALUES (9794001, 9794006, ''SSAC2A'', ''2''); SET IDENTITY_INSERT rcs.Action OFF;
SET IDENTITY_INSERT rcs.Diligence ON; INSERT INTO rcs.Diligence (Id, IdActionRcs, NatureDiligence, EtatDiligence, EtatRelance) VALUES (9794001, 9794001, ''SSAC2A'', ''1'', ''2''); SET IDENTITY_INSERT rcs.Diligence OFF;';
