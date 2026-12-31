-- Jeu de LecteurTarifs (« Tarifs », PROC_TARIFS), lot 6 du plan-676a4b19. Identifiants 16008xx, codes « L6... ». Ce qui est
-- retenu ou ecarte, et pourquoi : PROC_TARIFS.attendu et .recherches. Aucun autre jeu ne touche ces tables.
-- Types : ceux de RIG_DEV (SSDT, RigDatabase\dbo\Tables\ARTICLE.sql, ARTICLE_COMPOSITION.sql, ARTICLE_CATEGORIE.sql,
-- CEP_ARTICLE.sql, ARTICLE_CORRESP.sql, ARTICLE_CORRESP_INCOHERENCE_JUSTIF.sql), colonnes lues.
IF OBJECT_ID(N'v2.ARTICLE_CORRESP_INCOHERENCE_JUSTIF') IS NULL
    CREATE TABLE v2.ARTICLE_CORRESP_INCOHERENCE_JUSTIF (ARCIN_ID_ARCIN int NOT NULL PRIMARY KEY, ARCIN_REGROUPEMENT varchar(512) NOT NULL,
        ARCIN_DATE_MODIFICATION datetime NOT NULL, ARCIN_ID_UTLST int NOT NULL);

SET IDENTITY_INSERT fac.CategorieArticle ON;
INSERT INTO fac.CategorieArticle (Id, Libelle) VALUES (1600821, 'L6 RCS');
SET IDENTITY_INSERT fac.CategorieArticle OFF;
SET IDENTITY_INSERT fac.Article ON;
INSERT INTO fac.Article (Id, CodeArticle, Libelle, PrixUnitaire, TypeArticle, DateApplication, Statut, IdCategorieArticle, IdGroupeArticle) VALUES
    -- un titre (TI) actif : son prix est celui de ses principaux (2 x 10,00 + 1 x 5,50)
    (1600801, 'L6TI01', 'Inscription banc', 0, 'TI', '20250101', 'A', NULL, 1500291),
    -- ECARTE : une version plus ancienne du meme article (ROW_NUMBER par code greffe) -- jumeau retenu 1600801
    (1600802, 'L6TI01', 'Inscription banc 2024', 0, 'TI', '20240101', 'A', NULL, 1500291),
    -- ECARTE a l'ouverture : en sommeil (S) -- jumeau retenu 1600801 (A) ; retrouve par « Statut = tous »
    (1600803, 'L6TI03', 'Copie banc', 0, 'TI', '20250101', 'S', NULL, 1500291),
    -- un titre derive de L6TI01 (ARTICLE_CORRESP) : « Article dérivé »
    (1600804, 'L6TI04', 'Inscription derivee', 0, 'TI', '20250101', 'A', NULL, 1500291),
    -- un titre d'une categorie, avec deux codes evenement
    (1600805, 'L6TI05', 'Recherche banc', 0, 'TI', '20250101', 'A', 1600821, 1500291),
    -- ECARTES a l'ouverture : des articles principaux (PR) -- jumeau retenu 1600801 (TI) ; retrouves par « Type d'article = PR »
    (1600811, 'L6PR01', 'Principal un', 10, 'PR', '20250101', 'A', NULL, 1500291),
    (1600812, 'L6PR02', 'Principal deux', 5.5, 'PR', '20250101', 'A', NULL, 1500291);
SET IDENTITY_INSERT fac.Article OFF;
INSERT INTO fac.ArticleComposant (IdArticle, IdArticleCompris, Quantite, Ordre) VALUES
    (1600801, 1600811, 2, 1), (1600801, 1600812, 1, 2), (2315120, 1600812, 1, 1), (1600803, 1600811, 1, 1), (1600805, 1600812, 4, 1);
INSERT INTO pcol.TypeEvenement (Code, EstActif) SELECT t.c, 0 FROM (VALUES ('E1'), ('E2')) AS t (c) WHERE NOT EXISTS (SELECT 1 FROM pcol.TypeEvenement AS x WHERE x.Code = t.c);
SET IDENTITY_INSERT fac.ArticleParEvenement ON;
INSERT INTO fac.ArticleParEvenement (Id, TypeEvenement, CodeArticle, Ordre) VALUES
    (1600831, 'E1', 'L6TI05', 1), (1600832, 'E2', 'L6TI05', 2);
SET IDENTITY_INSERT fac.ArticleParEvenement OFF;
-- La famille L6TI01 -> L6TI04, dont l'incoherence est justifiee : les deux articles sont « Incohérence justifiée ».
SET IDENTITY_INSERT fac.CorrespondanceArticle ON;
INSERT INTO fac.CorrespondanceArticle (Id, CodeArticle, CodeArticleRemplace, DateDebut, Regroupement) VALUES
    (1600841, 'L6TI01', 'L6TI04', '20250101', 'L6FAMILLE');
SET IDENTITY_INSERT fac.CorrespondanceArticle OFF;
INSERT INTO v2.ARTICLE_CORRESP_INCOHERENCE_JUSTIF (ARCIN_ID_ARCIN, ARCIN_REGROUPEMENT, ARCIN_DATE_MODIFICATION, ARCIN_ID_UTLST) VALUES
    (1600851, 'L6FAMILLE', '20250115', 1);
