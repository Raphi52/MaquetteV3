-- RCS-116 : LE NUMERO QU'INFOGREFFE CONNAIT D'UN ACTE DEPOSE (lot 16 du plan-9ec7f16d, 23/12/2026).
-- apres: RCS-005
--
-- RCS-005 l'avait laisse de cote (« envoi au partenaire »). L'index d'un acte envoye a Infogreffe le porte (chronoActe) quand il existe, l'ordre de l'acte sinon
-- (RIG v2, GEIDEDeCIxRCSXmlSortant.cs, objInfosBase) : ACTDP_NUM_INFOGREFFE, que RIG v2 pose en composant l'extrait Kbis complet.
-- L'import (Serveur/Import/ReglesRegistre.cs) le remplit ; une base deja importee le garde vide jusqu'a son prochain import.
ALTER TABLE rcs.ActeDepose ADD NumeroInfogreffe smallint NULL;
GO
-- Les actes « a envoyer » : quelques centaines sur deux millions, relus a chaque passage de la transmission.
CREATE INDEX IX_ActeDepose_AEnvoyerInfogreffe ON rcs.ActeDepose (IdDepot) INCLUDE (TypeActe, GuidDocument, EstImageATransferer) WHERE EtatInfogreffe = N'1';
