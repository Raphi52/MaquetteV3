-- apres: REC-012_fiches-partagees
-- REC-012 : l'index des dossiers RCS par entreprise, que lit la page d'un dossier judiciaire (plan-000b8029, lot 8, 18/12/2026).
--
-- Pourquoi : LectureDossierJudiciaire retrouve le dossier RCS d'une entreprise debitrice d'une inscription par
-- rec.DossierRcs.IdEntreprise (« OUTER APPLY ... WHERE d.IdEntreprise = b.DBEND_ID_RPRTR »). REC-012 n'indexait que le numero de
-- gestion et le SIREN : sur un greffe entier (210 873 dossiers dans RIG_DEV), chaque debiteur faisait lire toute la table.
-- RIG v2 a le meme index : IDX_DSSRC_ID_RPRTR sur DOSSIER_RCS (DSSRC_ID_RPRTR), sys.indexes de RIG_DEV (SQL-DEV\DEV), lu le
-- 18/12/2026. Les autres fiches lues par l'accueil et la page du dossier ont deja le leur (REC-012_fiches-partagees : numero de
-- gestion, SIREN, numero d'inscription, actions par dossier ; REC-015 : actions par depot). Les tables v2.* recoivent les leurs
-- a la fin du transfert : Serveur\Recopie\IndexDesLectures.cs.
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_DossierRcs_Entreprise' AND object_id = OBJECT_ID('rec.DossierRcs'))
    CREATE INDEX IX_DossierRcs_Entreprise ON rec.DossierRcs (IdEntreprise);
