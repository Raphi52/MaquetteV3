-- FAC-002 : LES ARTICLES ET LEURS TARIFS (lot 23 du plan-ed72ac5b, 31/12/2026 ; docs/reconstruction/modele-v3/modele-cible.md § 4.10).
-- apres: FAC-001
--
--     fac.TauxTva                un taux de TVA et le jour ou il s'applique (ARTICLE_TVA) : un taux qui change est une ligne de plus, jamais une ligne reecrite
--     fac.GroupeArticle          un groupe d'articles, son taux de TVA et son compte de vente (ARTICLE_GROUPE)
--     fac.CategorieArticle       une categorie de la ventilation, tenue par un ecran du greffe (ARTICLE_CATEGORIE)
--     fac.Article                un article a UN prix, a partir d'un jour (ARTICLE) : un prix qui change est une ligne de plus, et une facture passee garde les siens
--     fac.ArticleComposant       un article compris dans un autre (ARTICLE_COMPOSITION)
--     fac.ArticleVentilation     la part d'un article imputee a une categorie (ARTICLE_VENTIL_CATEGORIE)
--     fac.PeriodeTarif           une periode de tarif (ARTICLE_CORRESP_PERIODE)
--     fac.CorrespondanceArticle  l'article qui en remplace un autre sur une periode (ARTICLE_CORRESP)
--     fac.ArticleParEvenement    un article facture d'office par un evenement de procedure (CEP_ARTICLE)
-- Un numero de compte (vente, TVA) est celui du logiciel comptable du greffe, qui n'est pas toujours celui de RIG : un texte, sans cle etrangere vers le plan comptable.
CREATE TABLE fac.TauxTva (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_TauxTva PRIMARY KEY,
    Code nvarchar(10) NOT NULL,
    Libelle nvarchar(60) NULL,
    DateApplication date NOT NULL,
    Taux decimal(5, 2) NOT NULL CONSTRAINT CK_TauxTva_Taux CHECK (Taux BETWEEN 0 AND 100),
    NumeroCompteTva nvarchar(20) NULL,
    NumeroCompteEmolument nvarchar(20) NULL,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_TauxTva_IdV2 ON fac.TauxTva (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_TauxTva_Code ON fac.TauxTva (Code, DateApplication);

CREATE TABLE fac.GroupeArticle (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_GroupeArticle PRIMARY KEY,
    Libelle nvarchar(50) NULL,
    TypeArticle nvarchar(10) NOT NULL,
    IdTauxTva int NOT NULL CONSTRAINT FK_GroupeArticle_TauxTva REFERENCES fac.TauxTva (Id),
    NumeroCompteVente nvarchar(20) NULL,
    LibelleCompteVente nvarchar(35) NULL,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_GroupeArticle_IdV2 ON fac.GroupeArticle (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_GroupeArticle_IdTauxTva ON fac.GroupeArticle (IdTauxTva);

CREATE TABLE fac.CategorieArticle (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_CategorieArticle PRIMARY KEY,
    Libelle nvarchar(50) NOT NULL,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_CategorieArticle_IdV2 ON fac.CategorieArticle (IdV2) WHERE IdV2 IS NOT NULL;

CREATE TABLE fac.Article (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Article PRIMARY KEY,
    CodeArticle nvarchar(18) NOT NULL,
    DateApplication date NOT NULL,
    Libelle nvarchar(512) NOT NULL,
    LibelleComplementaire nvarchar(255) NULL,
    TypeArticle nvarchar(10) NOT NULL,  -- DE debours, PR prestation, TI titre compose...
    PrixUnitaire decimal(19, 4) NOT NULL,
    Statut nvarchar(1) NOT NULL CONSTRAINT CK_Article_Statut CHECK (Statut IN (N'A', N'S')),  -- actif, en sommeil
    IdGroupeArticle int NOT NULL CONSTRAINT FK_Article_GroupeArticle REFERENCES fac.GroupeArticle (Id),
    IdCategorieArticle int NULL CONSTRAINT FK_Article_CategorieArticle REFERENCES fac.CategorieArticle (Id),
    NombreTauxBase decimal(13, 4) NULL,
    NombreTauxBaseFrais decimal(13, 4) NULL,
    Nomenclature nvarchar(18) NULL,
    Service nvarchar(50) NULL,
    TypeRcs nvarchar(50) NULL,
    Registre nvarchar(50) NULL,
    TypeRequisition nvarchar(50) NULL,
    TypeJudiciaire nvarchar(50) NULL,
    EstHuissier bit NOT NULL CONSTRAINT DF_Article_EstHuissier DEFAULT 0,
    EstRegroupeEnFacture bit NOT NULL CONSTRAINT DF_Article_EstRegroupeEnFacture DEFAULT 0,
    CreeLe datetime2(3) NOT NULL CONSTRAINT DF_Article_CreeLe DEFAULT SYSDATETIME(),
    IdCompte int NULL CONSTRAINT FK_Article_Compte REFERENCES soc.Compte (Id),
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_Article_IdV2 ON fac.Article (IdV2) WHERE IdV2 IS NOT NULL;
-- Deux articles de RIG_DEV ont deux lignes pour le meme jour : l'ecran d'aujourd'hui le refuse, la base ne peut pas l'interdire.
CREATE INDEX IX_Article_CodeArticle ON fac.Article (CodeArticle, DateApplication DESC) INCLUDE (Statut, TypeArticle, PrixUnitaire, IdGroupeArticle);
CREATE INDEX IX_Article_IdGroupeArticle ON fac.Article (IdGroupeArticle);
CREATE INDEX IX_Article_IdCategorieArticle ON fac.Article (IdCategorieArticle) WHERE IdCategorieArticle IS NOT NULL;
CREATE INDEX IX_Article_IdCompte ON fac.Article (IdCompte) WHERE IdCompte IS NOT NULL;

CREATE TABLE fac.ArticleComposant (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_ArticleComposant PRIMARY KEY,
    IdArticle int NOT NULL CONSTRAINT FK_ArticleComposant_Article REFERENCES fac.Article (Id),
    IdArticleCompris int NOT NULL CONSTRAINT FK_ArticleComposant_ArticleCompris REFERENCES fac.Article (Id),
    Quantite int NOT NULL CONSTRAINT DF_ArticleComposant_Quantite DEFAULT 1,
    Ordre int NULL,
    IdV2 nvarchar(30) NULL,  -- « 1004|989 » : RIG v2 n'avait que le couple
    CONSTRAINT UQ_ArticleComposant_Article UNIQUE (IdArticle, IdArticleCompris)
);
CREATE UNIQUE INDEX UX_ArticleComposant_IdV2 ON fac.ArticleComposant (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_ArticleComposant_IdArticleCompris ON fac.ArticleComposant (IdArticleCompris);

CREATE TABLE fac.ArticleVentilation (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_ArticleVentilation PRIMARY KEY,
    IdArticle int NOT NULL CONSTRAINT FK_ArticleVentilation_Article REFERENCES fac.Article (Id),
    IdCategorieArticle int NOT NULL CONSTRAINT FK_ArticleVentilation_CategorieArticle REFERENCES fac.CategorieArticle (Id),
    Taux decimal(9, 4) NOT NULL,
    IdV2 nvarchar(30) NULL,
    CONSTRAINT UQ_ArticleVentilation_Article UNIQUE (IdArticle, IdCategorieArticle)
);
CREATE UNIQUE INDEX UX_ArticleVentilation_IdV2 ON fac.ArticleVentilation (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_ArticleVentilation_IdCategorieArticle ON fac.ArticleVentilation (IdCategorieArticle);

CREATE TABLE fac.PeriodeTarif (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_PeriodeTarif PRIMARY KEY,
    Libelle nvarchar(255) NOT NULL,
    DateDebut date NULL,  -- vide : le tarif d'origine
    DateFin date NULL,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_PeriodeTarif_IdV2 ON fac.PeriodeTarif (IdV2) WHERE IdV2 IS NOT NULL;

CREATE TABLE fac.CorrespondanceArticle (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_CorrespondanceArticle PRIMARY KEY,
    CodeArticle nvarchar(18) NULL,  -- vide : l'article remplace n'a pas de suite
    CodeArticleRemplace nvarchar(18) NULL,  -- vide : l'article nait avec la periode
    IdPeriodeTarif int NULL CONSTRAINT FK_CorrespondanceArticle_PeriodeTarif REFERENCES fac.PeriodeTarif (Id),
    DateDebut date NOT NULL,
    DateFin date NULL,
    Regroupement nvarchar(512) NULL,  -- la lignee : tous les codes qu'un meme article a eus
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_CorrespondanceArticle_IdV2 ON fac.CorrespondanceArticle (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_CorrespondanceArticle_IdPeriodeTarif ON fac.CorrespondanceArticle (IdPeriodeTarif);
CREATE INDEX IX_CorrespondanceArticle_CodeArticle ON fac.CorrespondanceArticle (CodeArticle);
CREATE INDEX IX_CorrespondanceArticle_CodeArticleRemplace ON fac.CorrespondanceArticle (CodeArticleRemplace);

CREATE TABLE fac.ArticleParEvenement (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_ArticleParEvenement PRIMARY KEY,
    TypeEvenement nvarchar(10) NULL CONSTRAINT FK_ArticleParEvenement_TypeEvenement REFERENCES pcol.TypeEvenement (Code),
    Famille nvarchar(1) NULL,  -- la lettre de RIG v2 : I instance, P procedure...
    CodeArticle nvarchar(20) NULL,
    Nombre nvarchar(100) NULL,  -- un nombre, ou ce qu'il faut compter (« PRV »)
    Condition nvarchar(250) NULL,
    Ordre smallint NOT NULL CONSTRAINT DF_ArticleParEvenement_Ordre DEFAULT 0,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_ArticleParEvenement_IdV2 ON fac.ArticleParEvenement (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_ArticleParEvenement_TypeEvenement ON fac.ArticleParEvenement (TypeEvenement);
