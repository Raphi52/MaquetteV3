-- apres: EDI-043, EDI-024, EDI-026, FAC-007, RCS-012
-- CE QUI DESIGNE UNE EDITION LA DESIGNE PAR SA CLE (lot 34 du plan-ed72ac5b, 01/01/2027) : ces quatre tables attendaient edi.Edition et edi.LigneEdition. Une edition supprimee laisse sa lettre, son envoi,
-- son document du Tresor et son registre, sans elle. fac.RelanceFacture.IdEdition garde le numero que RIG v2 cite, sans cle : il designe des editions que RIG v2 a purgees (200 sur 200 dans RIG_DEV).
-- Une base deja importee recoit la cle sans relire ses lignes : l'import suivant, qui remplit les editions, la rend fiable (MoteurImport.FiabiliserClesAsync).
SET XACT_ABORT ON;
CREATE INDEX IX_EditionDemandeTresor_IdEdition ON fac.EditionDemandeTresor (IdEdition) WHERE IdEdition IS NOT NULL;

IF EXISTS (SELECT 1 FROM edi.LettreRecommandee WHERE IdEdition IS NOT NULL)
    ALTER TABLE edi.LettreRecommandee WITH NOCHECK ADD CONSTRAINT FK_LettreRecommandee_Edition FOREIGN KEY (IdEdition) REFERENCES edi.Edition (Id) ON DELETE SET NULL;
ELSE
    ALTER TABLE edi.LettreRecommandee ADD CONSTRAINT FK_LettreRecommandee_Edition FOREIGN KEY (IdEdition) REFERENCES edi.Edition (Id) ON DELETE SET NULL;

IF EXISTS (SELECT 1 FROM edi.EnvoiTribunalDigital WHERE IdEdition IS NOT NULL)
    ALTER TABLE edi.EnvoiTribunalDigital WITH NOCHECK ADD CONSTRAINT FK_EnvoiTribunalDigital_Edition FOREIGN KEY (IdEdition) REFERENCES edi.Edition (Id) ON DELETE SET NULL;
ELSE
    ALTER TABLE edi.EnvoiTribunalDigital ADD CONSTRAINT FK_EnvoiTribunalDigital_Edition FOREIGN KEY (IdEdition) REFERENCES edi.Edition (Id) ON DELETE SET NULL;

IF EXISTS (SELECT 1 FROM fac.EditionDemandeTresor WHERE IdEdition IS NOT NULL)
    ALTER TABLE fac.EditionDemandeTresor WITH NOCHECK ADD CONSTRAINT FK_EditionDemandeTresor_Edition FOREIGN KEY (IdEdition) REFERENCES edi.Edition (Id) ON DELETE SET NULL;
ELSE
    ALTER TABLE fac.EditionDemandeTresor ADD CONSTRAINT FK_EditionDemandeTresor_Edition FOREIGN KEY (IdEdition) REFERENCES edi.Edition (Id) ON DELETE SET NULL;

IF EXISTS (SELECT 1 FROM rcs.RegistreAuthentique WHERE IdLigneEdition IS NOT NULL)
    ALTER TABLE rcs.RegistreAuthentique WITH NOCHECK ADD CONSTRAINT FK_RegistreAuthentique_LigneEdition FOREIGN KEY (IdLigneEdition) REFERENCES edi.LigneEdition (Id) ON DELETE SET NULL;
ELSE
    ALTER TABLE rcs.RegistreAuthentique ADD CONSTRAINT FK_RegistreAuthentique_LigneEdition FOREIGN KEY (IdLigneEdition) REFERENCES edi.LigneEdition (Id) ON DELETE SET NULL;
