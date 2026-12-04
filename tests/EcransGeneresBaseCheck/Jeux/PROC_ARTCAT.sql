-- Jeu de LecteurCategoriesArticles / EcrivainCategoriesArticles (« Catégories d'articles », PROC_ARTCAT), lot 15 du plan-0b5d53ce (04/12/2026).
-- Identifiants 23159xx. Ce qui est retenu ou ecarte, et pourquoi : PROC_ARTCAT.attendu et .gestes.
-- Types : ceux de RIG_DEV (INFORMATION_SCHEMA de SQL-DEV\DEV, lu le 04/12/2026) : ARTICLE_CATEGORIE (ARTCA_ID_ARTCA int, ARTCA_LIBELLE varchar(50)).
-- Ce jeu passe avant PROC_ARTICLE.sql, qui cree les categories L15 RCS (2315901, portee par la lignee 24-L15V -> 26-L15V et la ventilation
-- de 26-L15V) et L15 Nantissement (2315902, sans article) ; Retires/PROC_TARIFS.sql cree L6 RCS (1600821).
IF OBJECT_ID(N'v2.ARTICLE_CATEGORIE') IS NULL
    CREATE TABLE v2.ARTICLE_CATEGORIE (ARTCA_ID_ARTCA int NOT NULL PRIMARY KEY, ARTCA_LIBELLE varchar(50) NULL);
-- une categorie sans article, a SUPPRIMER ; une categorie a RENOMMER.
INSERT INTO v2.ARTICLE_CATEGORIE (ARTCA_ID_ARTCA, ARTCA_LIBELLE) VALUES (2315903, 'L15 sans article'), (2315904, 'L15 à renommer');
