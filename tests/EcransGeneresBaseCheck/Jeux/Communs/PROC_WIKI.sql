-- « Aide du greffe » (PROC_WIKI) : les tables WIKI_* de la base WIKI du support (RigGreffe.cs:44), au schema commun de la base du
-- greffe (Base\migrations\REC-001_base-commune.sql). Lot 3 du plan « Copie de dev de RIG v3 enrichie » : identifiants 300 0xx. Lues
-- par LectureCommune.ArticlesWikiAsync (Serveur\Recopie\LectureCommune.cs), le filtre de SectionSearchResults.cs:540-641, par
-- identifiant decroissant. La V2 NE FILTRE PAS par greffe : le wiki du support est le meme pour tous. Lignes attendues, controlees
-- par tests\RepriseCommuneCheck :
--   non archives (defaut V2)          300004, 300002, 300001     refus : 300003 (archive)
--   archives                          300003                     jumeau de 300003
--   domaine Exploitation (300001)     300002, 300001             refus : 300004 (Developpement)
--   categorie Impression (300001)     300002                     refus : 300001 (Sauvegarde seule)
--   texte « incident »                300004                     (mots-cles) ; « attestation » : 300002 (titre)
--   texte « 4521 »                    300001                     (fiche Team) ; « 300004 » : 300004 (identifiant)
-- 300002 porte les categories « Impression, Sauvegarde » et le domaine « Exploitation ».
IF NOT EXISTS (SELECT 1 FROM commun.Reprise WHERE TableV2 = 'WIKI_ARTICLE')
    INSERT INTO commun.Reprise (TableV2, Source, CodeGreffe, Lues, Ecrites, Issue, Detail, Auteur) VALUES
    ('WIKI_ARTICLE', N'jeu du banc', '9201', 4, 4, 'reprise', N'tests\EcransGeneresBaseCheck\Jeux\Communs\PROC_WIKI.sql', N'banc');

SET IDENTITY_INSERT commun.WIKI_DOMAINE ON;
INSERT INTO commun.WIKI_DOMAINE (WDOM_ID_DOMAINE, WDOM_LIBELLE) VALUES (300001, 'Exploitation'), (300002, 'Developpement');
SET IDENTITY_INSERT commun.WIKI_DOMAINE OFF;

SET IDENTITY_INSERT commun.WIKI_CATEGORIE ON;
INSERT INTO commun.WIKI_CATEGORIE (WCAT_ID_CATEGORIE, WCAT_LIBELLE) VALUES (300001, 'Impression'), (300002, 'Sauvegarde');
SET IDENTITY_INSERT commun.WIKI_CATEGORIE OFF;

SET IDENTITY_INSERT commun.WIKI_ARTICLE ON;
INSERT INTO commun.WIKI_ARTICLE (WART_ID_ARTICLE, WART_TITRE, WART_MOTS_CLES, WART_DATE_CREATION, WART_DATE_MODIFICATION, WART_FICHE_TEAM,
    WART_ID_UTLST, WART_ID_DOMAINE, WART_ID_UTLST_EN_COURS, WART_DATE_ARCHIVAGE) VALUES
(300001, 'Sauvegarde du poste', 'sauvegarde disque', DATEADD(day, -500, @aujourdhui), NULL, 4521, 12, 300001, NULL, NULL),
(300002, 'Imprimer une attestation', 'impression', DATEADD(day, -200, @aujourdhui), DATEADD(day, -20, @aujourdhui), NULL, 12, 300001, NULL, NULL),
(300003, 'Notes de version 2019', 'version', DATEADD(day, -2000, @aujourdhui), NULL, NULL, 14, 300002, NULL, DATEADD(day, -100, @aujourdhui)),
(300004, 'Reprise apres un arret', 'incident redemarrage', DATEADD(day, -50, @aujourdhui), NULL, NULL, 14, 300002, 14, NULL);
SET IDENTITY_INSERT commun.WIKI_ARTICLE OFF;

SET IDENTITY_INSERT commun.WIKI_ARTICLE_CATEGORIE ON;
INSERT INTO commun.WIKI_ARTICLE_CATEGORIE (WARTC_ID_CATEGORIE_ARTICLE, WARTC_ID_ARTICLE, WARTC_ID_CATEGORIE) VALUES
(300001, 300001, 300002), (300002, 300002, 300001), (300003, 300002, 300002);
SET IDENTITY_INSERT commun.WIKI_ARTICLE_CATEGORIE OFF;

SET IDENTITY_INSERT commun.WIKI_ARTICLE_FILE ON;
INSERT INTO commun.WIKI_ARTICLE_FILE (WARTF_ID_FILE, WARTF_TYPE, WARTF_DATE_CREATION, WARTF_DATE_MODIFICATION, WARTF_ID_ARTICLE, WARTF_FILE, WARTF_FILETEXT) VALUES
(300001, 'PDF', DATEADD(day, -200, @aujourdhui), NULL, 300002, 0x255044462D, 'attestation');
SET IDENTITY_INSERT commun.WIKI_ARTICLE_FILE OFF;
