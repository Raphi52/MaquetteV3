-- Jeu de LecteurArticles / EcrivainArticles (« Articles tarifaires », PROC_ARTICLE), lot 13 du plan-676a4b19. Identifiants 23001xx,
-- codes « L13... ». Ce qui est retenu ou ecarte, et pourquoi : PROC_ARTICLE.attendu, .recherches et .gestes.
-- Types : ceux de RIG_DEV (INFORMATION_SCHEMA de SQL-DEV\DEV, lu le 27/11/2026 : ARTICLE, ARTICLE_GROUPE, ARTICLE_TVA), colonnes lues
-- ou ecrites. fac.Article a la definition de PROC_TARIFS.sql et PROC_RETAUD.sql (joues apres), plus les colonnes que la creation ecrit
-- (nullables ou a DEFAULT : les autres jeux y inserent sans elles) ; les lignes passent par sp_executesql (une colonne ajoutee dans ce
-- lot n'est pas connue a la compilation du lot).
-- La grille lit TOUS les articles PR et TI actifs de la base : ceux de PROC_RETAUD.sql et PROC_TARIFS.sql entrent dans son .attendu ;
-- les principaux actifs de ce jeu entrent dans le bloc « Type d'article = PR » de PROC_TARIFS.recherches.
-- Pas de titre (TI) ici : un titre actif entrerait dans la liste par defaut des Tarifs. Les titres de la grille sont ceux de
-- PROC_TARIFS.sql (L6TI01, compose de ses principaux : 25,50).

-- Trois taux, trois groupes : la creation prend le groupe PR du taux le plus recent (2300191, PROC_ARTICLE.cs:115-117) ; le groupe
-- TI 2300193 a un taux plus recent encore, mais il n'est pas un groupe d'articles principaux -- jumeau ecarte.
SET IDENTITY_INSERT fac.TauxTva ON;
INSERT INTO fac.TauxTva (Id, Code, Taux, DateApplication) VALUES
    (2300181, 'L13T19', 19.6, '20000101'), (2300182, 'L13T20', 20, '20140101'), (2300183, 'L13T21', 21, '20300101');
SET IDENTITY_INSERT fac.TauxTva OFF;
SET IDENTITY_INSERT fac.GroupeArticle ON;
INSERT INTO fac.GroupeArticle (Id, TypeArticle, IdTauxTva) VALUES
    (2300190, 'PR', 2300181), (2300191, 'PR', 2300182), (2300193, 'TI', 2300183);
SET IDENTITY_INSERT fac.GroupeArticle OFF;

EXEC sp_executesql N'
SET IDENTITY_INSERT fac.Article ON;
INSERT INTO fac.Article (Id, CodeArticle, Libelle, PrixUnitaire, TypeArticle, DateApplication, Statut, CreeLe, IdCompte, IdGroupeArticle) VALUES
    -- un principal en vigueur, deux versions : la plus recente (2300102, 2025) est la ligne -- jumeau ecarte 2300101 (2024)
    (2300101, ''L13PR01'', ''Copie banc 2024'', 1.50, ''PR'', ''20240101'', ''A'', ''20240101'', (SELECT Id FROM soc.Compte WHERE IdV2 = 7), 2300191),
    (2300102, ''L13PR01'', ''Copie banc'', 2.25, ''PR'', ''20250101'', ''A'', ''20250101'', (SELECT Id FROM soc.Compte WHERE IdV2 = 7), 2300191),
    -- un principal applicable dans un an : « À venir »
    (2300103, ''L13PR03'', ''Extrait banc futur'', 3.10, ''PR'', DATEADD(YEAR, 1, @aujourdhui), ''A'', ''20250101'', (SELECT Id FROM soc.Compte WHERE IdV2 = 7), 2300191),
    -- ECARTE a l''ouverture : en sommeil (S) -- jumeau retenu 2300102 (A) ; retrouve par « Statut = tous »
    (2300104, ''L13PR04'', ''Ancien tarif banc'', 4.00, ''PR'', ''20200101'', ''S'', ''20200101'', (SELECT Id FROM soc.Compte WHERE IdV2 = 7), 2300191),
    -- ECARTE de la grille a l''ouverture : une charge (BO) -- jumeau retenu 2300102 (PR) ; retrouvee par son type ou son code (lot 24)
    (2300106, ''L13BO06'', ''Frais banc'', 1.00, ''BO'', ''20250101'', ''A'', ''20250101'', (SELECT Id FROM soc.Compte WHERE IdV2 = 7), 2300191);
SET IDENTITY_INSERT fac.Article OFF;', N'@aujourdhui datetime', @aujourdhui;

-- ============================================================================ LOT 15 DU PLAN-0b5d53ce (04/12/2026) : LA FENETRE ENTIERE
-- Les colonnes de RIG_DEV (INFORMATION_SCHEMA de SQL-DEV\DEV, lu le 04/12/2026) que la fiche lit et que les gestes ecrivent ; les tables
-- des versions, categories, ventilations, evenements et utilisations, a la definition du premier jeu qui les cree (PROC_CINS.sql,
-- PROC_DCA.sql, Retires/PROC_TARIFS.sql : ce jeu passe avant eux, leurs IF OBJECT_ID les sautent puis leurs ALTER completent). Les
-- periodes tarifaires 1 a 6 sont celles de PROC_DCA.sql (celles de RIG_DEV). Identifiants 2315xxx, codes « L15… ».
IF OBJECT_ID(N'v2.ARTICLE_UTILISE') IS NULL
    CREATE TABLE v2.ARTICLE_UTILISE (ARTUT_ID_ARTUT int NOT NULL PRIMARY KEY, ARTUT_ID_AFFRE int NULL, ARTUT_MONTANT_TTC money NOT NULL,
        ARTUT_ID_INSTN int NULL, ARTUT_ID_CLIEN int NULL, ARTUT_CODE_ARTICLE varchar(32) NULL, ARTUT_PRIX_UHT money NULL,
        ARTUT_QUANTITE smallint NULL, ARTUT_MONTANT_INPI money NULL, ARTUT_MONTANT_BODACC money NULL, ARTUT_MONTANT_AUTRE money NULL,
        ARTUT_DATE_CREATION datetime NULL);

EXEC sp_executesql N'
SET IDENTITY_INSERT fac.CategorieArticle ON;
INSERT INTO fac.CategorieArticle (Id, Libelle) VALUES (2315901, ''L15 RCS''), (2315902, ''L15 Nantissement'');
SET IDENTITY_INSERT fac.CategorieArticle OFF;
SET IDENTITY_INSERT fac.Article ON;
INSERT INTO fac.Article (Id, CodeArticle, Libelle, PrixUnitaire, TypeArticle, DateApplication, Statut, CreeLe, IdCompte, IdGroupeArticle, IdCategorieArticle, Service, TypeRcs, Registre, TypeRequisition, TypeJudiciaire, NombreTauxBase, NombreTauxBaseFrais) VALUES
    -- une LIGNEE de deux versions, Tarif 2024 -> Tarif 2026 (le lien 2315401) : la categorie et le service sur les deux
    (2315101, ''24-L15V'', ''Version banc'', 3.00, ''PR'', ''20240501'', ''A'', ''20240501'', (SELECT Id FROM soc.Compte WHERE IdV2 = 7), 2300191, 2315901, ''RCS'', NULL, NULL, NULL, NULL, NULL, NULL),
    (2315102, ''26-L15V'', ''Version banc'', 3.30, ''PR'', ''20260302'', ''A'', ''20260302'', (SELECT Id FROM soc.Compte WHERE IdV2 = 7), 2300191, 2315901, ''RCS'', NULL, NULL, NULL, NULL, 1.5, 1),
    -- un article SEUL, hors periode : il prend une periode et une version dans le meme geste
    (2315110, ''L15SOLO'', ''Solo banc'', 2.00, ''PR'', ''20250101'', ''A'', ''20250101'', (SELECT Id FROM soc.Compte WHERE IdV2 = 7), 2300191, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL),
    -- un article FACTURE (ARTICLE_UTILISE 2315802), en sommeil (hors de la grille) : ni renomme ni supprime
    (2315111, ''L15USE'', ''Utilisé banc'', 4.00, ''PR'', ''20250101'', ''S'', ''20250101'', (SELECT Id FROM soc.Compte WHERE IdV2 = 7), 2300191, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL),
    -- deux articles seuls de meme famille : 26-L15OR, actif et compatible, se RATTACHE a la lignee de 24-L15OR
    (2315112, ''24-L15OR'', ''Rattaché banc'', 1.00, ''PR'', ''20240501'', ''A'', ''20240501'', (SELECT Id FROM soc.Compte WHERE IdV2 = 7), 2300191, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL),
    (2315113, ''26-L15OR'', ''Rattaché banc'', 1.10, ''PR'', ''20260302'', ''A'', ''20260302'', (SELECT Id FROM soc.Compte WHERE IdV2 = 7), 2300191, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL),
    -- la SOURCE des reglages copies (en sommeil, hors de la grille) : ses cinq parametres divers
    (2315114, ''L15SRC'', ''Source banc'', 1.00, ''PR'', ''20250101'', ''S'', ''20250101'', (SELECT Id FROM soc.Compte WHERE IdV2 = 7), 2300191, NULL, ''JUDICIAIRE'', ''FORMALITE'', ''RCS'', ''KBIS'', ''IP'', NULL, NULL),
    -- un article jamais facture, a SUPPRIMER
    (2315115, ''L15DEL'', ''À supprimer banc'', 1.00, ''PR'', ''20250101'', ''A'', ''20250101'', (SELECT Id FROM soc.Compte WHERE IdV2 = 7), 2300191, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL),
    -- un TITRE compose d''un principal (L6PR02 de Retires/PROC_TARIFS.sql, 5,50) : sa composition change
    (2315120, ''L15TI0'', ''Titre banc'', 0, ''TI'', ''20250101'', ''A'', ''20250101'', (SELECT Id FROM soc.Compte WHERE IdV2 = 7), 2300191, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL);
SET IDENTITY_INSERT fac.Article OFF;
SET IDENTITY_INSERT fac.CorrespondanceArticle ON;
INSERT INTO fac.CorrespondanceArticle (Id, CodeArticleRemplace, CodeArticle, DateDebut, Regroupement, IdPeriodeTarif)
    VALUES (2315401, ''24-L15V'', ''26-L15V'', ''20260302'', ''R-L15V'', 6);
SET IDENTITY_INSERT fac.CorrespondanceArticle OFF;
INSERT INTO fac.ArticleVentilation (IdArticle, IdCategorieArticle, Taux) VALUES (2315102, 2315901, 100);
INSERT INTO pcol.TypeEvenement (Code, EstActif) SELECT t.c, 0 FROM (VALUES (''L15EV'')) AS t (c) WHERE NOT EXISTS (SELECT 1 FROM pcol.TypeEvenement AS x WHERE x.Code = t.c);
SET IDENTITY_INSERT fac.ArticleParEvenement ON;
INSERT INTO fac.ArticleParEvenement (Id, TypeEvenement, CodeArticle, Ordre) VALUES (2315701, ''L15EV'', ''24-L15V'', 1);
SET IDENTITY_INSERT fac.ArticleParEvenement OFF;
INSERT INTO v2.ARTICLE_UTILISE (ARTUT_ID_ARTUT, ARTUT_MONTANT_TTC, ARTUT_CODE_ARTICLE, ARTUT_PRIX_UHT, ARTUT_QUANTITE, ARTUT_DATE_CREATION) VALUES
    (2315801, 3.60, ''24-L15V'', 3.00, 1, ''20250301''), (2315802, 4.80, ''L15USE'', 4.00, 1, ''20250301'');';
