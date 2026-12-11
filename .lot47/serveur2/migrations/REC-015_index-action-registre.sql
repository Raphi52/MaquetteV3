-- apres: REC-012
-- REC-015 : l'index de rec.ActionRegistre par depot (plan-0b5d53ce, lot 33, 07/12/2026).
--
-- Pourquoi : la recherche « Dossier RCS » par numero (LecteurDossierRcs.ChercherAsync) retrouve un dossier par le numero de
-- l'un de ses DEPOTS : rec.ActionRegistre (IdDossier, IdDepot) joint a v2.DEPOT_RCS. REC-012 n'indexait que IdDossier :
-- partant d'un depot, la base devait lire toute la table pour retrouver ses actions. La fiche d'un dossier (ses depots :
-- WHERE p.DPTRC_ID_DPTRC IN (SELECT a.IdDepot ...)) fait le chemin inverse, par IdDossier, deja couvert.
-- L'index couvre la jointure (IdDepot -> IdDossier) sans lire la table.
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_ActionRegistre_Depot' AND object_id = OBJECT_ID('rec.ActionRegistre'))
    CREATE INDEX IX_ActionRegistre_Depot ON rec.ActionRegistre (IdDepot) INCLUDE (IdDossier);
