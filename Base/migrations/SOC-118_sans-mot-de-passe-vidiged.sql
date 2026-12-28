-- apres: REC-013, SOC-901
-- SOC-118 : aucun mot de passe dans la base V3 (SOC-001 CA08). Lot 18 du plan-9ec7f16d, 26/12/2026.
--
-- REC-013 avait recopie le catalogue des bases VidiGED avec ses deux mots de passe chiffres, que lisait l'ecran du titre executoire.
-- Depuis le lot 1 du plan-e7d4ca9f, plus aucun ecran n'ouvre VidiGED : le seul lecteur est la reprise des pieces numerisees
-- (Serveur\Import\ImportPiecesNumerisees.cs), le jour du passage. Elle lit desormais ce compte la ou il vit, dans la base commune de
-- RIG v2 (dbo.VIDIGED_BASE, reglage RepriseCommune:CommunV2), et la V3 n'en garde rien.
-- Le reste du catalogue (greffe, nom, serveur, base) demeure : il est repris par Serveur\Recopie\RepriseCommune.cs.

ALTER TABLE commun.VIDIGED_BASE DROP COLUMN VIDB_PWD_BD, VIDB_PWD_DIRECT;
