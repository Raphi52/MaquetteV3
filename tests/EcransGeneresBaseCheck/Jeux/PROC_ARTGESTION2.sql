-- Jeu de LecteurCharges / EcrivainCharges (« Charges », PROC_ARTGESTION2), lot 15 du plan-0b5d53ce (04/12/2026). Identifiants 15002xx,
-- codes « L15... ». Ce qui est retenu ou ecarte, et pourquoi : PROC_ARTGESTION2.attendu et .gestes.
-- Joue AVANT PROC_ARTICLE.sql (ordre des noms) : les tables v2.ARTICLE, ARTICLE_COMPOSITION, ARTICLE_GROUPE et ARTICLE_TVA sont creees ici
-- si elles manquent, a la definition de PROC_ARTICLE.sql (meme colonnes, memes defauts) ; ARTICLE_GROUPE recoit le libelle du groupe
-- (ARTGR_LIBELLE_GROUPE varchar(50), INFORMATION_SCHEMA de RIG_DEV lu le 04/12/2026), que la liste et la saisie d'une charge lisent.
-- La grille lit TOUTES les charges de la base (ni PR ni TI) : celles des autres jeux entrent dans son .attendu.
IF OBJECT_ID(N'v2.ARTICLE') IS NULL
    CREATE TABLE v2.ARTICLE (ARTCL_ID_ARTCL int NOT NULL PRIMARY KEY, ARTCL_CODE_ARTICLE_RIG varchar(18) NOT NULL, ARTCL_LIBELLE varchar(512) NOT NULL,
        ARTCL_PRIX_UHT money NOT NULL, ARTCL_TYPE_ARTICLE varchar(10) NOT NULL, ARTCL_DATE_APPLICATION datetime NOT NULL, ARTCL_STATUT varchar(1) NULL,
        ARTCL_CODE_ARTICLE_GREFFE varchar(18) NOT NULL, ARTCL_ID_ARTCA int NULL);
IF COL_LENGTH('v2.ARTICLE', 'ARTCL_DATE_CREATION') IS NULL ALTER TABLE v2.ARTICLE ADD ARTCL_DATE_CREATION datetime NULL;
IF COL_LENGTH('v2.ARTICLE', 'ARTCL_ID_UTLST') IS NULL ALTER TABLE v2.ARTICLE ADD ARTCL_ID_UTLST int NULL;
IF COL_LENGTH('v2.ARTICLE', 'ARTCL_ID_ARTGR') IS NULL ALTER TABLE v2.ARTICLE ADD ARTCL_ID_ARTGR int NULL;
IF COL_LENGTH('v2.ARTICLE', 'ARTCL_HUISSIER') IS NULL ALTER TABLE v2.ARTICLE ADD ARTCL_HUISSIER bit NOT NULL CONSTRAINT DF_L13_HUISSIER DEFAULT (0);
IF COL_LENGTH('v2.ARTICLE', 'ARTCL_REGROUPE_FACTURE') IS NULL ALTER TABLE v2.ARTICLE ADD ARTCL_REGROUPE_FACTURE bit NOT NULL CONSTRAINT DF_L13_REGROUPE DEFAULT (0);
IF OBJECT_ID(N'v2.ARTICLE_COMPOSITION') IS NULL
    CREATE TABLE v2.ARTICLE_COMPOSITION (X_ARTCP_ID_ARTCL_PERE int NOT NULL, X_ARTCP_ID_ARTCL_FILS int NOT NULL, X_ARTCP_QUANTITE int NULL,
        X_ARTCP_CLASSEMENT int NULL);
IF OBJECT_ID(N'v2.ARTICLE_TVA') IS NULL
    CREATE TABLE v2.ARTICLE_TVA (ARTTV_ID_ARTTV int NOT NULL PRIMARY KEY, ARTTV_CODE varchar(10) NOT NULL, ARTTV_TAUX_TVA real NULL,
        ARTTV_DATE_APPLICATION datetime NULL);
IF OBJECT_ID(N'v2.ARTICLE_GROUPE') IS NULL
    CREATE TABLE v2.ARTICLE_GROUPE (ARTGR_ID_ARTGR int NOT NULL PRIMARY KEY, ARTGR_TYPE_ARTICLE varchar(10) NOT NULL, ARTGR_ID_ARTTV int NOT NULL);
IF COL_LENGTH('v2.ARTICLE_GROUPE', 'ARTGR_LIBELLE_GROUPE') IS NULL ALTER TABLE v2.ARTICLE_GROUPE ADD ARTGR_LIBELLE_GROUPE varchar(50) NULL;

-- Trois groupes de charges (un debours, un BODACC, un debours soumis a TVA) ; le groupe PR 1500294 n'est pas un groupe de charge (jumeau
-- ecarte : la saisie d'une charge le refuse, .gestes bloc 2).
EXEC sp_executesql N'
INSERT INTO v2.ARTICLE_GROUPE (ARTGR_ID_ARTGR, ARTGR_TYPE_ARTICLE, ARTGR_ID_ARTTV, ARTGR_LIBELLE_GROUPE) VALUES
    (1500291, ''DE'', 1500102, ''Débours banc''), (1500292, ''BO'', 1500102, ''BODACC banc''), (1500293, ''DS'', 1500102, ''Forfait banc''),
    (1500294, ''PR'', 1500102, ''Emoluments banc'');';

EXEC sp_executesql N'
INSERT INTO v2.ARTICLE (ARTCL_ID_ARTCL, ARTCL_CODE_ARTICLE_RIG, ARTCL_LIBELLE, ARTCL_PRIX_UHT, ARTCL_TYPE_ARTICLE, ARTCL_DATE_APPLICATION,
    ARTCL_STATUT, ARTCL_CODE_ARTICLE_GREFFE, ARTCL_DATE_CREATION, ARTCL_ID_UTLST, ARTCL_ID_ARTGR) VALUES
    -- un debours en deux versions : la plus recente (1500202, 2025) est la ligne -- jumeau ecarte 1500201 (2024)
    (1500201, ''L15DE01'', ''Lettre banc 2024'', 1.00, ''DE'', ''20240101'', ''A'', ''L15DE01'', ''20240101'', 7, 1500291),
    (1500202, ''L15DE01'', ''Lettre banc'', 1.29, ''DE'', ''20250101'', ''A'', ''L15DE01'', ''20250101'', 7, 1500291),
    -- une annonce BODACC en vigueur
    (1500203, ''L15BO01'', ''Annonce banc'', 6.00, ''BO'', ''20250101'', ''A'', ''L15BO01'', ''20250101'', 7, 1500292),
    -- ECARTEE a l''ouverture : en sommeil (S) -- jumeau retenu 1500203 (A) ; retrouvee par « Statut = tous »
    (1500204, ''L15DS01'', ''Forfait banc'', 2.00, ''DS'', ''20250101'', ''S'', ''L15DS01'', ''20250101'', 7, 1500293),
    -- un debours applicable dans un an : « À venir »
    (1500205, ''L15DE05'', ''Débours futur banc'', 3.00, ''DE'', DATEADD(YEAR, 1, @aujourdhui), ''A'', ''L15DE05'', ''20250101'', 7, 1500291),
    -- ECARTE de la grille : un article principal -- jumeau retenu 1500202 (charge) ; il porte la charge L15DE01 (2025)
    (1500250, ''L15PR50'', ''Article lié banc'', 10.00, ''PR'', ''20250101'', ''A'', ''L15PR50'', ''20250101'', 7, 1500294);', N'@aujourdhui datetime', @aujourdhui;
INSERT INTO v2.ARTICLE_COMPOSITION (X_ARTCP_ID_ARTCL_PERE, X_ARTCP_ID_ARTCL_FILS, X_ARTCP_QUANTITE, X_ARTCP_CLASSEMENT) VALUES (1500250, 1500202, 1, 1);
