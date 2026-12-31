-- Jeu de LecteurGroupesArticles / EcrivainGroupesArticles (« Groupes d'articles », PROC_ARTGROUPE), lot 15 du plan-0b5d53ce (04/12/2026).
-- Identifiants 23158xx, libelles « L15 … ». Ce qui est retenu ou ecarte, et pourquoi : PROC_ARTGROUPE.attendu et .gestes.
-- Types : ceux de RIG v2 (Source\BaseDeDonnées\RigDatabase\dbo\Tables\ARTICLE_GROUPE.sql : Libelle varchar(50),
-- NumeroCompteVente varchar(10), LibelleCompteVente varchar(35) ; ARTICLE_TVA.sql : Libelle varchar(60), NumeroCompteTva
-- varchar(15)). fac.GroupeArticle et fac.TauxTva sont crees par PROC_ARTGESTION2.sql (joue avant) ; ce jeu leur ajoute les colonnes que
-- la grille lit (PROC_ARTTVA.sql, joue apres, pose les memes par IF COL_LENGTH). Les taux viennent de PROC_ARTTVA.sql (L15T55, 5,5 %,
-- compte 44571400) : AUCUN groupe de ce jeu ne devient le groupe des articles crees (le PR du taux le plus recent reste 2300191, L13T20 du
-- 01/01/2014, PROC_ARTICLE.sql) -- les gestes n'emploient jamais L15T22 (applicable dans un an).

-- un groupe d'articles principaux sans article, a RENOMMER (puis choisi par un article, PROC_ARTICLE.gestes) ; un groupe de debours soumis
-- a TVA sans article, a SUPPRIMER. Leur taux (1500103, L15T55) est cree par PROC_ARTTVA.sql : la cle etrangere de RIG v2 n'est pas dans la base
-- du banc, la jointure de la grille les lit une fois tous les .sql joues.
EXEC sp_executesql N'
SET IDENTITY_INSERT fac.GroupeArticle ON;
INSERT INTO fac.GroupeArticle (Id, TypeArticle, IdTauxTva, Libelle, NumeroCompteVente, LibelleCompteVente) VALUES
    (2315801, ''PR'', 1500102, ''L15 à renommer'', ''706100'', ''Emoluments banc''),
    (2315802, ''DS'', 1500102, ''L15 sans article'', NULL, NULL);
SET IDENTITY_INSERT fac.GroupeArticle OFF;';
