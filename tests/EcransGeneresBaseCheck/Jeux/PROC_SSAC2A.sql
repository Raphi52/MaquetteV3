-- « Relances des sociétés sans activité » (PROC_SSAC2A ; SSAC2A de RIG v2, lot 32 du plan-30d57fd7, 02/01/2027). Identifiants 9794xxx, noms fictifs, numéros de gestion 1988 : la liste se lit sur eux seuls (.recherches).
-- ALPHA et BETA : sans activité depuis 1988. GAMMA : une activité. DELTA : dissoute. EPSILON : en cessation. ZETA : encore une activité ici ; Apres/PROC_SSAC2A.sql la lui retire et la dit déjà relancée. ETA : un établissement secondaire (B2). THETA : à relancer, mais sans siège.
EXEC sp_executesql N'
SET IDENTITY_INSERT rcs.Adresse ON;
INSERT INTO rcs.Adresse (Id, NumeroVoie, TypeVoie, NomVoie, CodePostal, Localite, Pays) VALUES (9794001, ''7'', ''R'', ''du Sommeil'', ''38000'', ''GRENOBLE'', ''FRA''), (9794002, ''9'', ''R'', ''du Repos'', ''38100'', ''GRENOBLE'', ''FRA'');
SET IDENTITY_INSERT rcs.Adresse OFF;
SET IDENTITY_INSERT rcs.Personne ON; INSERT INTO rcs.Personne (Id, Nature) SELECT v.i, ''Morale'' FROM (VALUES (9794001), (9794002), (9794003), (9794004), (9794005), (9794006), (9794007), (9794008)) AS v (i); SET IDENTITY_INSERT rcs.Personne OFF;
SET IDENTITY_INSERT rcs.Identite ON;
INSERT INTO rcs.Identite (IdPersonne, Id, Civilite, Denomination) VALUES (9794001, 9794001, ''PM'', N''SOMMEIL ALPHA''), (9794002, 9794002, ''PM'', N''SOMMEIL BETA''), (9794003, 9794003, ''PM'', N''SOMMEIL GAMMA''), (9794004, 9794004, ''PM'', N''SOMMEIL DELTA''),
    (9794005, 9794005, ''PM'', N''SOMMEIL EPSILON''), (9794006, 9794006, ''PM'', N''SOMMEIL ZETA''), (9794007, 9794007, ''PM'', N''SOMMEIL ETA''), (9794008, 9794008, ''PM'', N''SOMMEIL THETA'');
SET IDENTITY_INSERT rcs.Identite OFF;
SET IDENTITY_INSERT rcs.Dossier ON;
INSERT INTO rcs.Dossier (Id, IdIdentite, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation, EstSansActivite, DateCessation, DateFormaliteCessation, ModifieLe, EtatDossier, EstSirenProvisoire, EstAccre, EstAutoEntrepreneur, EstEirl, EstAutoEntrepreneurRegularise) VALUES
    (9794001, 9794001, ''B1'', ''1988B97941'', ''597940011'', ''19880105'', ''C'', 1, NULL, NULL, ''19880105'', ''1'', 0, 0, 0, 0, 0), (9794002, 9794002, ''B1'', ''1988B97942'', ''597940029'', ''19880205'', ''C'', 1, NULL, NULL, ''19880205'', ''1'', 0, 0, 0, 0, 0),
    (9794003, 9794003, ''B1'', ''1988B97943'', ''597940037'', ''19880105'', ''C'', 0, NULL, NULL, ''19880105'', ''1'', 0, 0, 0, 0, 0), (9794004, 9794004, ''B1'', ''1988B97944'', ''597940045'', ''19880105'', ''C'', 1, NULL, NULL, ''19880105'', ''1'', 0, 0, 0, 0, 0),
    (9794005, 9794005, ''B1'', ''1988B97945'', ''597940052'', ''19880105'', ''C'', 1, ''19890101'', ''19890102'', ''19880105'', ''2'', 0, 0, 0, 0, 0), (9794006, 9794006, ''B1'', ''1988B97946'', ''597940060'', ''19880105'', ''C'', 0, NULL, NULL, ''19880105'', ''1'', 0, 0, 0, 0, 0),
    (9794007, 9794007, ''B2'', ''1988B97947'', ''597940078'', ''19880105'', ''C'', 1, NULL, NULL, ''19880105'', ''1'', 0, 0, 0, 0, 0), (9794008, 9794008, ''B1'', ''1988B97948'', ''597940086'', ''19880105'', ''C'', 1, NULL, NULL, ''19880105'', ''1'', 0, 0, 0, 0, 0);
SET IDENTITY_INSERT rcs.Dossier OFF;
INSERT INTO jeu.InscritMoral (IdDossier, IdInscrit, Denomination, EstDissoute) VALUES (9794001, 9794001, ''SOMMEIL ALPHA'', 0), (9794002, 9794002, ''SOMMEIL BETA'', 0), (9794003, 9794003, ''SOMMEIL GAMMA'', 0), (9794004, 9794004, ''SOMMEIL DELTA'', 1),
    (9794005, 9794005, ''SOMMEIL EPSILON'', 0), (9794006, 9794006, ''SOMMEIL ZETA'', 0), (9794007, 9794007, ''SOMMEIL ETA'', 0), (9794008, 9794008, ''SOMMEIL THETA'', 0);
INSERT INTO jeu.Etablissement (Id, IdDossier, IdAdresse, TypeAdresse, EstSupprime, Ordre) VALUES (9794001, 9794001, 9794001, ''SPM'', 0, 1), (9794002, 9794002, 9794002, ''SPM'', 0, 1);';
