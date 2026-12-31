-- Jeu des « Statistiques internes » (PROC_STATINTERNES ; LecteurStatistiquesInternes et EcrivainStatistiquesInternes), lot 26 du plan-0b5d53ce.
-- AUCUNE LIGNE n'est écrite : les procédures et les instances de ce jeu entreraient dans les listes des autres écrans. Le jeu complète seulement
-- les colonnes que les requêtes de frmStatInternes.frm lisent (les tables sont créées par les jeux cités en tête de chaque table), pour que le banc
-- prouve que chacune tourne ; les chiffres sont comparés à RIG v2 sur la copie de RIG_DEV (voir le compte rendu du lot 26).
IF OBJECT_ID(N'v2.EQUIV_NAF') IS NULL CREATE TABLE v2.EQUIV_NAF (EQNAF_NIV_5 varchar(10) NOT NULL PRIMARY KEY);
IF OBJECT_ID(N'v2.SOUS_RUBRIQUE_NAF') IS NULL CREATE TABLE v2.SOUS_RUBRIQUE_NAF (SRNAF_CODE varchar(10) NOT NULL PRIMARY KEY);
IF COL_LENGTH('v2.EQUIV_NAF', 'EQNAF_NIV_1') IS NULL ALTER TABLE v2.EQUIV_NAF ADD EQNAF_NIV_1 varchar(10) NULL;
IF COL_LENGTH('v2.EQUIV_NAF', 'EQNAF_NIV_2') IS NULL ALTER TABLE v2.EQUIV_NAF ADD EQNAF_NIV_2 varchar(10) NULL;
IF COL_LENGTH('v2.EQUIV_NAF', 'EQNAF_NIV_3') IS NULL ALTER TABLE v2.EQUIV_NAF ADD EQNAF_NIV_3 varchar(10) NULL;
IF COL_LENGTH('v2.EQUIV_NAF', 'EQNAF_NIV_4') IS NULL ALTER TABLE v2.EQUIV_NAF ADD EQNAF_NIV_4 varchar(10) NULL;
IF COL_LENGTH('v2.SOUS_RUBRIQUE_NAF', 'SRNAF_LIBELLE') IS NULL ALTER TABLE v2.SOUS_RUBRIQUE_NAF ADD SRNAF_LIBELLE varchar(255) NULL;
