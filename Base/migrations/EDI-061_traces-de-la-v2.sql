-- EDI-061 : LES TRACES DE DEUX TRAITEMENTS DE RIG v2 (lot 33 du plan-ed72ac5b, 01/01/2027 ; docs/reconstruction/modele-v3/echanges.md § 8).
-- apres: SOC-900, SOC-016_journal-jarvitel, SOC-017_erreurs
--
--     soc.Journal           AUDIT_IMPORT_RAPTURE : les valeurs changees par un retour d'audience
--     soc.ErreurTechnique   BODACC_AUTO_ERREUR : l'erreur d'un envoi automatique
--
-- Aucun ecran ne lisait ces deux tables ; les journaux de la V3 recoivent leurs lignes, l'origine en plus.

ALTER TABLE soc.Journal ADD IdV2 int NULL, TableV2 nvarchar(128) NULL;
ALTER TABLE soc.ErreurTechnique ADD IdV2 int NULL, TableV2 nvarchar(128) NULL;
GO
CREATE UNIQUE INDEX UX_Journal_IdV2 ON soc.Journal (TableV2, IdV2) WHERE IdV2 IS NOT NULL;
CREATE UNIQUE INDEX UX_ErreurTechnique_IdV2 ON soc.ErreurTechnique (TableV2, IdV2) WHERE IdV2 IS NOT NULL;
