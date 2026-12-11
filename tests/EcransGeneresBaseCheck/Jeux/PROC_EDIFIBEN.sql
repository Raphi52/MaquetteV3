-- Jeu du « Rapport FIBEN » (PROC_EDIFIBEN ; LecteurFibenExpresso et EcrivainFibenExpresso), lot 26 du plan-0b5d53ce. Identifiants 26263xx, en
-- février 2001 (aucun autre jeu n'y écrit). EDI_BDF_RCS est créée ici à la forme de Retires/PROC_FIBEN.sql (joué après) ; EDI_BDF : PROC_DEP.sql.
-- frmEDI_FIBEN.frm m_InsererLigneGreffe (:483-560) : avis RCS envoyés hors « REGUL », avis PC créés moins annulés, premier et dernier fichier.
--   RCS : 2626301 (fichier 501), 2626302 (502), 2626303 un « REGUL » (fichier 503 : compté dans les fichiers, pas dans les avis), 2626304 le 01/03 (écarté).
--   PC : 2626311 et 2626312 créés (fichiers 71 et 72), 2626313 annulé (fichier 90 : ni avis ni fichier), 2626314 créé le 01/03 (écarté).
IF OBJECT_ID(N'v2.EDI_BDF_RCS') IS NULL
    CREATE TABLE v2.EDI_BDF_RCS (DBDRC_ID_DBDRC int NOT NULL PRIMARY KEY, DBDRC_ID_TRANSMISSION int NULL, DBDRC_AVIS varchar(max) NULL,
        DBDRC_DATE_ENVOI datetime NULL);
EXEC sp_executesql N'
INSERT INTO v2.EDI_BDF_RCS (DBDRC_ID_DBDRC, DBDRC_ID_TRANSMISSION, DBDRC_AVIS, DBDRC_DATE_ENVOI) VALUES
    (2626301, 501, ''AVIS  IMMAT  '', ''20010205''), (2626302, 502, ''AVIS  MODIF  '', ''20010228 23:00''), (2626303, 503, ''AVIS  REGUL  '', ''20010210''),
    (2626304, 504, ''AVIS  IMMAT  '', ''20010301'');
INSERT INTO v2.EDI_BDF (EDIBDF_ID_EDIBDF, EDIBDF_NUMFICHIER, EDIBDF_DATE_INSERTION_DANS_FICHIER, EDIBDF_CODE_ACTION) VALUES
    (2626311, 71, ''20010203'', ''C''), (2626312, 72, ''20010215'', ''C''), (2626313, 90, ''20010220'', ''A''), (2626314, 73, ''20010301'', ''C'');
';
