-- apres: EDI-024
-- Les files d'impression et ce qui en sort (lot 34 du plan-ed72ac5b, 01/01/2027) :
--     edi.FileImpression   une file ou les documents attendent : les files d'edition de RIG v2 et ses lots, le meme objet en deux generations
--     edi.Impression       un paquet imprime d'un coup : un groupe d'un lot, ou un passage d'une file d'edition
-- L'imprimante est son nom logique jusqu'a la table des imprimantes (lot 35). Explique : docs/reconstruction/modele-v3/editions-modele.md.
SET XACT_ABORT ON;

CREATE TABLE edi.FileImpression (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_FileImpression PRIMARY KEY,
    Genre nvarchar(4) NOT NULL CONSTRAINT CK_FileImpression_Genre CHECK (Genre IN (N'File', N'Lot')),   -- file d'edition (ses lignes), ou lot (ses demandes d'edition)
    Nom nvarchar(255) NOT NULL,
    Code nvarchar(30) NULL,                     -- le nom que le programme donne a une file d'edition (AMIDCA, BODCP) ; un lot se trouve par son nom
    Ordre int NULL,
    EstActive bit NOT NULL CONSTRAINT DF_FileImpression_EstActive DEFAULT 1,
    EstDirecte bit NULL,                        -- imprime a l'emission, n'accumule pas ; vide : pas dit, le lot n'est ni offert ni direct
    EstVisible bit NOT NULL CONSTRAINT DF_FileImpression_EstVisible DEFAULT 1,                          -- dans « Editions differees »
    EstAutomatique bit NOT NULL CONSTRAINT DF_FileImpression_EstAutomatique DEFAULT 0,
    HeureAutomatique time(0) NULL,
    NomImprimante nvarchar(255) NULL,
    CodeModeleRecapitulatif nvarchar(40) NULL,  -- le bordereau imprime a la fermeture du lot
    TableV2 nvarchar(128) NULL,
    IdV2 nvarchar(255) NULL
);
CREATE UNIQUE INDEX UX_FileImpression_IdV2 ON edi.FileImpression (TableV2, IdV2) WHERE IdV2 IS NOT NULL;
CREATE UNIQUE INDEX UX_FileImpression_Nom ON edi.FileImpression (Nom) WHERE Genre = N'Lot';
CREATE INDEX IX_FileImpression_Code ON edi.FileImpression (Code) WHERE Code IS NOT NULL;

CREATE TABLE edi.Impression (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Impression PRIMARY KEY,
    IdFileImpression int NULL CONSTRAINT FK_Impression_FileImpression REFERENCES edi.FileImpression (Id),   -- vide : imprime sans passer par une file
    NumeroGroupe nvarchar(40) NULL,             -- le groupe d'un lot ; vide : un passage d'une file d'edition
    Etat nvarchar(2) NOT NULL CONSTRAINT DF_Impression_Etat DEFAULT N'I',
    DebuteeLe datetime2(3) NULL,
    FinieLe datetime2(3) NULL,                  -- fermee : plus rien n'y entre
    DemandeeLe datetime2(3) NULL,               -- un agent a demande l'impression du passage
    PrevueLe datetime2(3) NULL,                 -- l'heure a laquelle le passage s'imprime seul
    NomImprimante nvarchar(255) NULL,
    TableV2 nvarchar(128) NULL,
    IdV2 nvarchar(40) NULL,
    CONSTRAINT CK_Impression_Etat CHECK (Etat IN (N'I', N'IT', N'IZ', N'C', N'CT', N'CZ', N'G', N'GT', N'GZ', N'P', N'PT', N'PZ', N'E', N'EZ'))    -- les phases de RIG v2 : I ouverte, P prete, E emise ; T en cours, Z en erreur
);
CREATE UNIQUE INDEX UX_Impression_IdV2 ON edi.Impression (TableV2, IdV2) WHERE IdV2 IS NOT NULL;
CREATE UNIQUE INDEX UX_Impression_NumeroGroupe ON edi.Impression (NumeroGroupe) WHERE NumeroGroupe IS NOT NULL;
CREATE INDEX IX_Impression_IdFileImpression ON edi.Impression (IdFileImpression, FinieLe) INCLUDE (Etat, DebuteeLe, NumeroGroupe);
CREATE INDEX IX_Impression_Etat ON edi.Impression (Etat) INCLUDE (IdFileImpression, FinieLe, NomImprimante) WHERE Etat <> N'E';
