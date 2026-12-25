-- RCS-130 : QUAND LE GREFFE A ETE ALERTE D'UNE PIECE COMMANDEE QUI N'EST PAS NUMERISEE (lot 30 du plan-9ec7f16d, 25/12/2026).
-- apres: RCS-005
--
-- RCS-005 l'avait laisse de cote (« que la V3 deduit de ses dates ») : la relance part sept jours apres la DERNIERE alerte, que rien d'autre ne garde (RIG v2,
-- EdiTraitementCommandeBilanActe.cs, ACTDP_CMDWEB_DATE_ALERTE). Reprise a l'import (Serveur/Import/ReglesRegistre.cs) ; vide sur une base deja importee : l'alerte repart une fois.
ALTER TABLE rcs.ActeDepose ADD AlerteCommandeWebLe datetime2(3) NULL;
GO
CREATE INDEX IX_ActeDepose_AlerteCommandeWeb ON rcs.ActeDepose (AlerteCommandeWebLe) INCLUDE (IdFluxCommandeWeb) WHERE AlerteCommandeWebLe IS NOT NULL;
