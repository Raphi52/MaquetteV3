-- Jeu de LecteurParametresGreffe / EcrivainParametresGreffe (« Paramètres du greffe », PROC_PARAM), lot 15 du plan-0b5d53ce (04/12/2026).
-- soc.ParametreGreffe (SOC-003) : une ligne par colonne de GREFFE_PARAMETRE, la valeur typee comme dans RIG_DEV (INFORMATION_SCHEMA lu le
-- 04/12/2026 : money, bit, varchar). Joue AVANT PROC_PARAMEXPRESSO.sql (ordre des noms), qui pose aussi GRPAR_ROMPU : meme valeur (1,52,
-- le DEFAULT de RIG_DEV), d'ou le IF NOT EXISTS des deux cotes. Ce jeu ne pose ni ne change les parametres que d'autres jeux relisent
-- (GRPAR_USE_LC_TROP_PERCU, GRPAR_COMPTA_TRESO_USED, GRPAR_TPG_NOM_GREFFIER, GRPAR_COMPTE_CLT_DIVERS) ; ses gestes ne changent pas GRPAR_ROMPU.
IF NOT EXISTS (SELECT 1 FROM soc.ParametreGreffe WHERE Colonne = 'GRPAR_ROMPU')
    INSERT INTO soc.ParametreGreffe (Colonne, Valeur, TypeV2) VALUES ('GRPAR_ROMPU', CAST(CAST(1.52 AS money) AS sql_variant), 'money');
-- Chaque valeur passe en sql_variant AVANT le VALUES : sinon SQL Server donne a la colonne le type le plus fort de la liste (money).
INSERT INTO soc.ParametreGreffe (Colonne, Valeur, TypeV2) VALUES
    ('GRPAR_GREFFE_ADR_COMPLETE', CAST(CAST('Greffe du banc - 1 place du Palais' AS varchar(512)) AS sql_variant), 'varchar'),
    ('GRPAR_USE_TX_BASE', CAST(CAST(1 AS bit) AS sql_variant), 'bit'),
    -- le taux de base est VIDE : l'onglet « Taux de base » est « À renseigner », sa ligne en rouge (jumeau : « Trésor public », complet)
    ('GRPAR_TX_BASE', CAST(NULL AS sql_variant), 'money'),
    ('GRPAR_TX_BASE_FRAIS', CAST(CAST(1.30 AS money) AS sql_variant), 'money'),
    ('GRPAR_TPG_FONCTION_SIGNATAIRE_ORDONNANCE', CAST(CAST('Président' AS varchar(50)) AS sql_variant), 'varchar'),
    ('GRPAR_TPG_DOMICILIATION_BANCAIRE', CAST(CAST('Banque de France banc' AS varchar(100)) AS sql_variant), 'varchar'),
    ('GRPAR_TPG_CODE_BANQUE', CAST(NULL AS sql_variant), 'varchar'), ('GRPAR_TPG_CODE_GUICHET', NULL, 'varchar'),
    ('GRPAR_TPG_NUM_COMPT', NULL, 'varchar'), ('GRPAR_TPG_CLE_RIB', NULL, 'varchar'),
    ('GRPAR_COMPTA_TYPE_COMPTA', CAST(CAST('EXPRESSO' AS varchar(20)) AS sql_variant), 'varchar');
-- La centralisation des avocats : PROC_CENTRAVOC.sql (lot 45, joué AVANT ce jeu, ordre des noms) la pose active sur le compte central 45450000, que
-- ses gestes lisent ; d'où le IF NOT EXISTS, comme GRPAR_ROMPU. Les gestes de ce jeu partent de cet état (onglet « Comptabilité »).
IF NOT EXISTS (SELECT 1 FROM soc.ParametreGreffe WHERE Colonne = 'GRPAR_CENTRALISATION')
    INSERT INTO soc.ParametreGreffe (Colonne, Valeur, TypeV2) VALUES ('GRPAR_CENTRALISATION', CAST(CAST(0 AS bit) AS sql_variant), 'bit');
IF NOT EXISTS (SELECT 1 FROM soc.ParametreGreffe WHERE Colonne = 'GRPAR_CENTRALISATION_COMPTE')
    INSERT INTO soc.ParametreGreffe (Colonne, Valeur, TypeV2) VALUES ('GRPAR_CENTRALISATION_COMPTE', NULL, 'varchar');
