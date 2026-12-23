-- RCS-116 : LE NUMERO QU'INFOGREFFE CONNAIT D'UN ACTE DEPOSE (lot 16 du plan-9ec7f16d, 23/12/2026).
-- apres: RCS-005
--
-- RCS-005 l'avait laisse de cote (« envoi au partenaire »). L'index d'un acte envoye a Infogreffe le porte (chronoActe) quand il existe, l'ordre de l'acte sinon
-- (RIG v2, GEIDEDeCIxRCSXmlSortant.cs, objInfosBase) : ACTDP_NUM_INFOGREFFE, que RIG v2 pose en composant l'extrait Kbis complet.
-- L'import (Serveur/Import/ReglesRegistre.cs) le remplit ; une base deja importee le garde vide jusqu'a son prochain import.
ALTER TABLE rcs.ActeDepose ADD NumeroInfogreffe smallint NULL;
-- Ce que le Kbis XML complet porte et que RCS-005 et RCS-006 avaient laisse a la V2 (Serveur/Socle/Echanges/KbisXml.cs) : le numero d'une mention, le code Infogreffe
-- d'une mention et d'une decision, la confidentialite d'un type d'acte, le debut de la premiere activite et la date d'agrement.
ALTER TABLE rcs.Mention ADD NumeroInfogreffe int NULL;
ALTER TABLE rcs.TypeMention ADD CodeInfogreffe nvarchar(15) NULL;
ALTER TABLE rcs.TypeEvenementRegistre ADD DecisionInfogreffe nvarchar(15) NULL;
ALTER TABLE rcs.TypeActe ADD EstConfidentielRne bit NULL;
ALTER TABLE rcs.Dossier ADD DateDebutActivite date NULL;
ALTER TABLE rcs.DossierMorale ADD DateAgrement date NULL;
GO
-- Les actes « a envoyer » : quelques centaines sur deux millions, relus a chaque passage de la transmission.
CREATE INDEX IX_ActeDepose_AEnvoyerInfogreffe ON rcs.ActeDepose (IdDepot) INCLUDE (TypeActe, GuidDocument, EstImageATransferer) WHERE EtatInfogreffe = N'1';
