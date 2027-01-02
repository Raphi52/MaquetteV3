-- « Retours du casier judiciaire » (PROC_TRCJNRET de RIG v2, lot 24 du plan-9ec7f16d, 24/12/2026). Casiers 973xxxx, noms fictifs : un casier neant, un a communiquer au juge, un agent commercial
-- sans casier (dans deux listes), un rejete ; et le jumeau ecarte, un casier pas encore revenu.
EXEC sp_executesql N'
INSERT INTO jeu.FileEditionV2 (FLEDT_ID_FLEDT, FLEDT_NOM_RIG, FLEDT_IMPRESSION_AUTO) VALUES (9730001, ''CASIER_JUDICIAIRE'', 0);
INSERT INTO jeu.DemandeCasier (Id, Ordre, Sexe, Patronyme, Prenoms, Etat, Numero, Registre, RecueLe) VALUES
    (9730001, 1, ''M'', ''NEANT'', ''Paul'', ''8'', ''2026CJ97301'', ''IRC'', @aujourdhui), (9730002, 1, ''F'', ''JUGE'', ''Anne'', ''3'', ''2026CJ97302'', ''IRC'', @aujourdhui),
    (9730003, 1, ''M'', ''AGENT'', ''Luc'', ''8'', ''2026CJ97303'', ''IRAC'', @aujourdhui), (9730004, 1, ''F'', ''REJET'', ''Lise'', ''2'', ''2026CJ97304'', ''IRC'', @aujourdhui),
    (9730005, 1, ''M'', ''ATTENTE'', ''Jean'', ''1'', ''2026CJ97305'', ''IRC'', NULL);
', N'@aujourdhui date', @aujourdhui;
