-- apres: REC-012_fiches-partagees
-- REC-014 : la creance d'une inscription (rec.Creance) garde CNEND_DEPLACABLE_CHOSES_FONGIBLES, colonne apparue dans
-- RIG_DEV.dbo.CREANCE_END apres REC-012_fiches-partagees.sql (21/11/2026) : bit NOT NULL DEFAULT 0, une creance a 1 sur
-- 196 722 (lu le 18/12/2026). Meme type et meme defaut que la V2, comme sa voisine AlienableChosesFongibles ; recopiee dans
-- les deux sens par Serveur\Recopie\FichesV3.cs (famille des inscriptions).
--
-- A valider : aucun code de la V2 de D:\RigApplication ne cite encore cette colonne (relu le 18/12/2026) ; son sens metier
-- ne se lit que dans son nom. Lot 19 du plan-78e3a1ea : tests\RecopieFichesCheck (REC-012 a REC-019 T01/T02) la voyait
-- laissee a la V2 sans raison.

ALTER TABLE rec.Creance ADD DeplacableChosesFongibles bit NOT NULL
    CONSTRAINT DF_rec_Creance_DeplacableChosesFongibles DEFAULT (0);
