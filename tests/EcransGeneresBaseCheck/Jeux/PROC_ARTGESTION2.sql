-- Jeu de LecteurCharges / EcrivainCharges (« Charges », PROC_ARTGESTION2), lot 15 du plan-0b5d53ce (04/12/2026). Identifiants 15002xx,
-- codes « L15... ». Ce qui est retenu ou ecarte, et pourquoi : PROC_ARTGESTION2.attendu et .gestes.
-- Joue AVANT PROC_ARTICLE.sql (ordre des noms) : les tables fac.Article, ARTICLE_COMPOSITION, ARTICLE_GROUPE et ARTICLE_TVA sont creees ici
-- des migrations ; ARTICLE_GROUPE recoit le libelle du groupe
-- (Libelle varchar(50), INFORMATION_SCHEMA de RIG_DEV lu le 04/12/2026), que la liste et la saisie d'une charge lisent.
-- La grille lit TOUTES les charges de la base (ni PR ni TI) : celles des autres jeux entrent dans son .attendu.

-- Trois groupes de charges (un debours, un BODACC, un debours soumis a TVA) ; le groupe PR 1500294 n'est pas un groupe de charge (jumeau
-- ecarte : la saisie d'une charge le refuse, .gestes bloc 2).
SET IDENTITY_INSERT fac.TauxTva ON;
INSERT INTO fac.TauxTva (Id, Code, Libelle, Taux, DateApplication, NumeroCompteTva, NumeroCompteEmolument) VALUES
    (1500102, 'L15T00', 'TVA à 0 banc', 0, '20000101', '44571500', '70600005');
SET IDENTITY_INSERT fac.TauxTva OFF;
EXEC sp_executesql N'
SET IDENTITY_INSERT fac.GroupeArticle ON;
INSERT INTO fac.GroupeArticle (Id, TypeArticle, IdTauxTva, Libelle) VALUES
    (1500291, ''DE'', 1500102, ''Débours banc''), (1500292, ''BO'', 1500102, ''BODACC banc''), (1500293, ''DS'', 1500102, ''Forfait banc''),
    (1500294, ''PR'', 1500102, ''Emoluments banc'');
SET IDENTITY_INSERT fac.GroupeArticle OFF;';

EXEC sp_executesql N'
SET IDENTITY_INSERT fac.Article ON;
INSERT INTO fac.Article (Id, CodeArticle, Libelle, PrixUnitaire, TypeArticle, DateApplication, Statut, CreeLe, IdCompte, IdGroupeArticle) VALUES
    -- un debours en deux versions : la plus recente (1500202, 2025) est la ligne -- jumeau ecarte 1500201 (2024)
    (1500201, ''L15DE01'', ''Lettre banc 2024'', 1.00, ''DE'', ''20240101'', ''A'', ''20240101'', (SELECT Id FROM soc.Compte WHERE IdV2 = 7), 1500291),
    (1500202, ''L15DE01'', ''Lettre banc'', 1.29, ''DE'', ''20250101'', ''A'', ''20250101'', (SELECT Id FROM soc.Compte WHERE IdV2 = 7), 1500291),
    -- une annonce BODACC en vigueur
    (1500203, ''L15BO01'', ''Annonce banc'', 6.00, ''BO'', ''20250101'', ''A'', ''20250101'', (SELECT Id FROM soc.Compte WHERE IdV2 = 7), 1500292),
    -- ECARTEE a l''ouverture : en sommeil (S) -- jumeau retenu 1500203 (A) ; retrouvee par « Statut = tous »
    (1500204, ''L15DS01'', ''Forfait banc'', 2.00, ''DS'', ''20250101'', ''S'', ''20250101'', (SELECT Id FROM soc.Compte WHERE IdV2 = 7), 1500293),
    -- un debours applicable dans un an : « À venir »
    (1500205, ''L15DE05'', ''Débours futur banc'', 3.00, ''DE'', DATEADD(YEAR, 1, @aujourdhui), ''A'', ''20250101'', (SELECT Id FROM soc.Compte WHERE IdV2 = 7), 1500291),
    -- ECARTE de la grille : un article principal -- jumeau retenu 1500202 (charge) ; il porte la charge L15DE01 (2025)
    (1500250, ''L15PR50'', ''Article lié banc'', 10.00, ''PR'', ''20250101'', ''A'', ''20250101'', (SELECT Id FROM soc.Compte WHERE IdV2 = 7), 1500294);
SET IDENTITY_INSERT fac.Article OFF;', N'@aujourdhui datetime', @aujourdhui;
INSERT INTO fac.ArticleComposant (IdArticle, IdArticleCompris, Quantite, Ordre) VALUES (1500250, 1500202, 1, 1);
