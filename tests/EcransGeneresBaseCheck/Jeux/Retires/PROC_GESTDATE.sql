-- Jeu de LecteurDatesTravail / EcrivainDatesTravail (« Dates de travail », PROC_GESTDATE), lot 14 du plan-676a4b19. La table aux types
-- de RIG_DEV (DATE_TRAVAIL.cs de RigBaseGreffe) ; aucun autre jeu ne la cree. Codes WINS et DATW (ceux que la V2 controle,
-- OPE_DATE_TRAVAIL.cs:50) et « L14... ». Les dates sont FIXES (2099 = futur, 2026 avant novembre = passe) : les messages des gestes, que le
-- banc lit tels quels, les citent.

EXEC sp_executesql N'
INSERT INTO ref.DateTravail (Code, Libelle, DateTravail, AncienneDateTravail, DateFraicheur,
                             EstAutomatique, EstActif, EstAutomatiqueFraicheur) VALUES
    -- WINS : fraicheur future -> « Fraîcheur à vérifier » ; DATW : date de travail future -> « Date à corriger ».
    (''WINS'', ''Inscriptions'', ''20260210'', NULL, ''20990101'', 0, 1, 0),
    (''DATW'', ''RCS'', ''20991231'', NULL, NULL, 0, 1, 0),
    -- L14F : des dates futures hors WINS / DATW ne sont pas controlees (jumeau de DATW) ; L14P : passee ; L14I : inactive, ecartee.
    (''L14F'', ''DATE BANC FUTURE'', ''20990630'', ''20260101'', ''20990701'', 1, 1, 0),
    (''L14P'', ''DATE BANC PASSEE'', ''20260105'', NULL, NULL, 0, 1, 0),
    (''L14I'', ''DATE BANC INACTIVE'', ''20260105'', NULL, NULL, 0, 0, 0);
';
