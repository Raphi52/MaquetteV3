-- « Actualites » (PROC_ACTUALITES) : les tables NEWS_RIG et NEWS_RIG_GREFFE de COMMUN_RIG, au schema commun de la base du greffe
-- (Base\migrations\REC-001_base-commune.sql). Lot 3 du plan « Copie de dev de RIG v3 enrichie » : identifiants 300 0xx.
-- Lues par LectureCommune.ActualitesAsync (Serveur\Recopie\LectureCommune.cs), le filtre de NewsRig.GetListeNewsNonObsoleteGreffe
-- (code, date) de la V2 (NewsRig.cs:216-229) ; le greffe du banc est 9201. Lignes attendues, dans l'ordre (date de debut
-- decroissante) : 300006, 300008, 300012, 300001, 300010 -- tests\RepriseCommuneCheck le controle. Chaque refus et son jumeau :
--   300002 liee au seul greffe 7501                       refusee   jumeau 300001 (liee a 9201)
--   300003 obsolete                                       refusee   jumeau 300001
--   300004 inactive                                       refusee   jumeau 300001
--   300005 finie hier                                     refusee   jumeau 300006 (finie aujourd'hui : la borne est le jour a 0 h)
--   300007 commence demain                                refusee   jumeau 300008 (commence aujourd'hui a 0 h)
--   300009 commence aujourd'hui a 8 h                     refusee   jumeau 300008 (DBDate de la V2 compare au jour a 0 h)
--   300011 ancien champ NEWSR_CODE_GREFFE = 7501          refusee   jumeau 300010 (= 9201 : ni date ni activite exigees)
--   300012 liee a 9201 ET 7501, sans date de fin          retenue
-- Les types sont ceux de RIG v2 (TypeNewsRig.eTypeNews, TypeNewsRig.cs:11-24) : INFO, et LETTRE_RIG pour 300012, la lettre de la
-- version qu'Amitel publie (un agent de greffe ne la modifie pas et, s'il la duplique, choisit un autre type : ETP_SAISIE_NEWS.cs:95-97).
-- Les rangs de commun.Reprise disent de quel greffe est cette base (LectureCommune.GreffeAsync), comme la reprise l'ecrit.
IF NOT EXISTS (SELECT 1 FROM commun.Reprise WHERE TableV2 = 'NEWS_RIG')
    INSERT INTO commun.Reprise (TableV2, Source, CodeGreffe, Lues, Ecrites, Issue, Detail, Auteur) VALUES
    ('NEWS_RIG', N'jeu du banc', '9201', 12, 12, 'reprise', N'tests\EcransGeneresBaseCheck\Jeux\Communs\PROC_ACTUALITES.sql', N'banc'),
    ('NEWS_RIG_GREFFE', N'jeu du banc', '9201', 11, 11, 'reprise', N'tests\EcransGeneresBaseCheck\Jeux\Communs\PROC_ACTUALITES.sql', N'banc');

SET IDENTITY_INSERT commun.NEWS_RIG ON;
INSERT INTO commun.NEWS_RIG (NEWSR_ID_NEWS_RIG, NEWSR_ID_NEWS_ORIGINE, NEWSR_ORIGINE_NEWS, NEWSR_TYPE_NEWS, NEWSR_DATE_CREATION,
    NEWSR_NOM_AUTEUR_CREATION, NEWSR_DATE_DEBUT, NEWSR_DATE_FIN, NEWSR_ACTIF, NEWSR_TITRE, NEWSR_DESCRIPTION, NEWSR_LIEN, NEWSR_OBSOLETE,
    NEWSR_CODE_GREFFE, NEWSR_SERVICES_GREFFE) VALUES
(300001, 300001, 'AMITEL', 'INFO', DATEADD(day, -20, @aujourdhui), 'support', DATEADD(day, -10, CAST(@aujourdhui AS date)), DATEADD(day, 10, CAST(@aujourdhui AS date)), 1, 'Maintenance du serveur d''impression', 'Coupure de 12 h a 13 h.', NULL, 0, NULL, NULL),
(300002, 300002, 'AMITEL', 'INFO', DATEADD(day, -20, @aujourdhui), 'support', DATEADD(day, -9, CAST(@aujourdhui AS date)), DATEADD(day, 10, CAST(@aujourdhui AS date)), 1, 'Nouveau tarif postal (greffe 7501)', NULL, NULL, 0, NULL, NULL),
(300003, 300003, 'AMITEL', 'INFO', DATEADD(day, -20, @aujourdhui), 'support', DATEADD(day, -8, CAST(@aujourdhui AS date)), NULL, 1, 'Ancienne version de la note', NULL, NULL, 1, NULL, NULL),
(300004, 300004, 'AMITEL', 'INFO', DATEADD(day, -20, @aujourdhui), 'support', DATEADD(day, -7, CAST(@aujourdhui AS date)), NULL, 0, 'Note desactivee', NULL, NULL, 0, NULL, NULL),
(300005, 300005, 'AMITEL', 'INFO', DATEADD(day, -20, @aujourdhui), 'support', DATEADD(day, -6, CAST(@aujourdhui AS date)), DATEADD(day, -1, CAST(@aujourdhui AS date)), 1, 'Fermeture exceptionnelle (finie hier)', NULL, NULL, 0, NULL, NULL),
(300006, 300006, 'AMITEL', 'INFO', DATEADD(day, -20, @aujourdhui), 'support', DATEADD(day, 0, CAST(@aujourdhui AS date)), CAST(@aujourdhui AS date), 1, 'Derniere journee de la campagne', NULL, NULL, 0, NULL, NULL),
(300007, 300007, 'AMITEL', 'LIVRAISON_ANNONCE', DATEADD(day, -1, @aujourdhui), 'support', DATEADD(day, 1, CAST(@aujourdhui AS date)), NULL, 1, 'Livraison de demain', NULL, NULL, 0, NULL, NULL),
(300008, 300008, 'AMITEL', 'INFO', DATEADD(day, -1, @aujourdhui), 'support', DATEADD(day, -1, CAST(@aujourdhui AS date)), NULL, 1, 'Formation des agents', NULL, 'https://intranet.example/formation', 0, NULL, NULL),
(300009, 300009, 'AMITEL', 'INFO', DATEADD(day, -1, @aujourdhui), 'support', DATEADD(hour, 8, CAST(CAST(@aujourdhui AS date) AS datetime)), NULL, 1, 'Note de ce matin 8 h', NULL, NULL, 0, NULL, NULL),
(300010, 300010, 'GREFFE', 'INFO', DATEADD(day, -40, @aujourdhui), 'greffier', DATEADD(day, -30, CAST(@aujourdhui AS date)), DATEADD(day, -20, CAST(@aujourdhui AS date)), 0, 'Note interne du greffe 9201', NULL, NULL, 0, '9201', 'ACC'),
(300011, 300011, 'GREFFE', 'INFO', DATEADD(day, -40, @aujourdhui), 'greffier', DATEADD(day, -29, CAST(@aujourdhui AS date)), NULL, 1, 'Note interne du greffe 7501', NULL, NULL, 0, '7501', NULL),
(300012, 300012, 'AMITEL', 'LETTRE_RIG', DATEADD(day, -5, @aujourdhui), 'support', DATEADD(day, -3, CAST(@aujourdhui AS date)), NULL, 1, 'Nouveautes de la version', 'Deux greffes concernes.', NULL, 0, NULL, NULL);
SET IDENTITY_INSERT commun.NEWS_RIG OFF;

SET IDENTITY_INSERT commun.NEWS_RIG_GREFFE ON;
INSERT INTO commun.NEWS_RIG_GREFFE (NEWSR_ID_NEWSR, NEWSR_ID_NWSRG, NEWSR_CODE_GREFFE) VALUES
(300101, 300001, '9201'), (300102, 300002, '7501'), (300103, 300003, '9201'), (300104, 300004, '9201'), (300105, 300005, '9201'),
(300106, 300006, '9201'), (300107, 300007, '9201'), (300108, 300008, '9201'), (300109, 300009, '9201'), (300112, 300012, '9201'),
(300113, 300012, '7501');
SET IDENTITY_INSERT commun.NEWS_RIG_GREFFE OFF;
