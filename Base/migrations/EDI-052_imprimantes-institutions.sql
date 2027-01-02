-- EDI-052 : LES IMPRIMANTES, LES INSTITUTIONS, LE NOM DU GREFFE SUR SES DOCUMENTS, LES REQUETES DE L'OBSERVATOIRE (lot 35 du plan-ed72ac5b, 01/01/2027 ; docs/reconstruction/modele-v3/maquettes-modele.md).
-- apres: EDI-051, REF-106
SET XACT_ABORT ON;

-- RIG v2 a deux listes d'imprimantes, une par generation d'editions ; un meme nom peut etre dans les deux, avec des reglages differents.
CREATE TABLE edi.Imprimante (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Imprimante PRIMARY KEY,
    Genre nvarchar(10) NOT NULL CONSTRAINT DF_Imprimante_Genre DEFAULT N'Edition' CONSTRAINT CK_Imprimante_Genre CHECK (Genre IN (N'Edition', N'Ligne')),   -- celle des editions, ou des lignes de la premiere generation
    Nom nvarchar(255) NOT NULL,                 -- le nom que les documents appellent
    NomPhysique nvarchar(255) NULL,             -- l'imprimante ou il part ; les lignes n'en ont pas
    EstReserveeAmitel bit NOT NULL CONSTRAINT DF_Imprimante_EstReserveeAmitel DEFAULT 0,
    EstActive bit NOT NULL CONSTRAINT DF_Imprimante_EstActive DEFAULT 1,
    TableV2 nvarchar(128) NULL,
    IdV2 nvarchar(255) NULL
);
CREATE UNIQUE INDEX UX_Imprimante_Nom ON edi.Imprimante (Genre, Nom);
CREATE UNIQUE INDEX UX_Imprimante_IdV2 ON edi.Imprimante (TableV2, IdV2) WHERE IdV2 IS NOT NULL;

CREATE TABLE edi.PapierImprimante (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_PapierImprimante PRIMARY KEY,
    IdImprimante int NOT NULL CONSTRAINT FK_PapierImprimante_Imprimante REFERENCES edi.Imprimante (Id) ON DELETE CASCADE,
    TypePapier nvarchar(50) NOT NULL,           -- NORMAL, SECURISE, LRAR...
    IdV2 nvarchar(600) NULL,
    CONSTRAINT UQ_PapierImprimante UNIQUE (IdImprimante, TypePapier)
);
CREATE UNIQUE INDEX UX_PapierImprimante_IdV2 ON edi.PapierImprimante (IdV2) WHERE IdV2 IS NOT NULL;

CREATE TABLE ref.Institution (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Institution PRIMARY KEY,
    Code nvarchar(10) NOT NULL,                 -- PROC, TPG, URSSAF...
    Type nvarchar(10) NOT NULL,                 -- sa famille : PROC parquet, JAL journal, BARR barreau, DESTPR...
    Libelle nvarchar(200) NOT NULL,
    BlocAdresse nvarchar(150) NULL,
    Civilite nvarchar(500) NULL,                -- comment une lettre s'adresse a elle
    FormulePolitesse nvarchar(1000) NULL,
    Courriel nvarchar(1000) NULL,               -- une ou plusieurs adresses
    NomCoffre nvarchar(100) NULL,               -- son coffre-fort electronique
    TypeCoffre nvarchar(10) NULL,
    CoffreOuvertLe datetime2(3) NULL,
    NomEchange nvarchar(20) NULL,               -- le nom d'un journal dans les fichiers d'annonces
    EstActive bit NOT NULL CONSTRAINT DF_Institution_EstActive DEFAULT 1,
    IdV2 nvarchar(10) NULL
);
CREATE UNIQUE INDEX UX_Institution_Code ON ref.Institution (Code);
CREATE UNIQUE INDEX UX_Institution_IdV2 ON ref.Institution (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_Institution_Type ON ref.Institution (Type, EstActive);

-- Le nom du greffe tel que ses documents l'ecrivent : la meme ligne que le greffe.
ALTER TABLE ref.InformationGreffe ADD
    Nom nvarchar(128) NULL, NomMajuscule nvarchar(128) NULL, DeNom nvarchar(128) NULL, DeNomMajuscule nvarchar(128) NULL,
    VilleEdition nvarchar(35) NULL, VilleMajuscule nvarchar(35) NULL, DeVille nvarchar(35) NULL, DeVilleMajuscule nvarchar(35) NULL,
    NomAbrege nvarchar(35) NULL, NomAbregeMajuscule nvarchar(35) NULL,
    AdresseComplete nvarchar(max) NULL, AdresseMajuscule nvarchar(max) NULL, AdresseEnTete nvarchar(max) NULL, AdresseEnTeteSuite nvarchar(max) NULL, AdresseTribunal nvarchar(max) NULL,
    Telephone nvarchar(30) NULL, Telecopie nvarchar(30) NULL;

CREATE TABLE edi.RequeteStatistique (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_RequeteStatistique PRIMARY KEY,
    Element nvarchar(100) NOT NULL,             -- la case du tableau
    Ordre int NULL,
    EstRequete bit NOT NULL CONSTRAINT DF_RequeteStatistique_EstRequete DEFAULT 1,                       -- sinon un titre ou un calcul
    Requete nvarchar(max) NULL,                 -- en noms de RIG v2, propre au greffe : jouee sur les tables neuves (ModeleNeuf.AvecTablesCommunes)
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_RequeteStatistique_IdV2 ON edi.RequeteStatistique (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_RequeteStatistique_Element ON edi.RequeteStatistique (Element, Ordre);

-- Les copies de pieces que le guichet vend, chacune avec son article.
CREATE TABLE edi.TypeCopie (
    Code nvarchar(30) NOT NULL CONSTRAINT PK_TypeCopie PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_TypeCopie_EstActif DEFAULT 1,
    CodeTarif nvarchar(15) NULL                 -- l'article facture (fac.Article)
);
GO
-- Une base deja importee garde sa ligne du greffe : ses noms se remplissent depuis sa copie de PARAM_EDITIONS. Une base neuve n'a rien ici, l'import les donne.
IF OBJECT_ID(N'v2.PARAM_EDITIONS') IS NOT NULL
    EXEC (N'UPDATE g SET Nom = p.PRMED_NOM_MIN, NomMajuscule = p.PRMED_NOM_MAJ, DeNom = p.PRMED_DE_NOM_MIN, DeNomMajuscule = p.PRMED_DE_NOM_MAJ, VilleEdition = p.PRMED_VILLE_MIN, VilleMajuscule = p.PRMED_VILLE_MAJ, DeVille = p.PRMED_DE_VILLE_MIN, DeVilleMajuscule = p.PRMED_DE_VILLE_MAJ, NomAbrege = p.PRMED_ABREGE_MIN, NomAbregeMajuscule = p.PRMED_ABREGE_MAJ, AdresseComplete = p.PRMED_ADRESSE_MIN, AdresseMajuscule = p.PRMED_ADRESSE_MAJ, AdresseEnTete = p.PRMED_ADRESSE_ENTETE1, AdresseEnTeteSuite = p.PRMED_ADRESSE_ENTETE2, AdresseTribunal = p.PRMED_ADRESSE_TRIBUNAL, Telephone = p.PRMED_TELEPHONE, Telecopie = p.PRMED_TELECOPIE
        FROM ref.InformationGreffe AS g CROSS JOIN (SELECT TOP (1) * FROM v2.PARAM_EDITIONS) AS p WHERE g.IdV2 IS NOT NULL;');
