-- apres: EDI-040
-- Un type d'edition et ses reglages (lot 34 du plan-ed72ac5b, 01/01/2027) : la maquette, le nombre d'exemplaires, le papier, la file ou il part. Son code le designe partout.
-- Une file peut y etre « USER » ou « LRAR_USER » (celle de l'agent) : son nom est garde, il ne designe pas toujours une ligne d'edi.FileImpression.
-- La maquette et l'imprimante sont leur code et leur nom jusqu'a leurs tables (lot 35). Explique : docs/reconstruction/modele-v3/editions-modele.md.
SET XACT_ABORT ON;

CREATE TABLE edi.ModeleEdition (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_ModeleEdition PRIMARY KEY,
    Code nvarchar(40) NOT NULL,
    Libelle nvarchar(100) NOT NULL,
    Parametres nvarchar(max) NOT NULL CONSTRAINT DF_ModeleEdition_Parametres DEFAULT N'',               -- les valeurs qu'il donne au document (« <PARAMETRES A="x" /> »)
    EstAuCatalogue bit NOT NULL CONSTRAINT DF_ModeleEdition_EstAuCatalogue DEFAULT 1,                     -- offert a l'ajout d'un document
    EntiteSource nvarchar(16) NULL,             -- ce sur quoi il porte : un evenement, une instance, un dossier...
    CodeProcessus nvarchar(40) NULL,
    CodeMaquette nvarchar(40) NULL,
    CodeDocument nvarchar(20) NULL,
    LibelleDocument nvarchar(300) NULL,
    TypeGeneration nvarchar(15) NULL,
    NatureEdition nvarchar(32) NULL,
    NatureTribunalDigital nvarchar(50) NULL,
    CodePieceCoffre nvarchar(50) NULL,
    NombreExemplaires int NOT NULL CONSTRAINT DF_ModeleEdition_NombreExemplaires DEFAULT 1,
    TypePapier nvarchar(30) NULL,
    NomImprimante nvarchar(50) NULL,
    NomFile nvarchar(30) NULL,                  -- la file ou il part
    NomFileRecommande nvarchar(30) NULL,        -- celle de sa lettre recommandee
    NomFileRecommandeInternational nvarchar(30) NULL,
    NomFileSubstitution nvarchar(30) NULL,      -- celle prise quand la file dite n'est pas active
    EstImprime bit NOT NULL CONSTRAINT DF_ModeleEdition_EstImprime DEFAULT 1,
    EstRectoVerso bit NOT NULL CONSTRAINT DF_ModeleEdition_EstRectoVerso DEFAULT 0,
    EstAgrafe bit NOT NULL CONSTRAINT DF_ModeleEdition_EstAgrafe DEFAULT 0,
    EstAfficheAvantImpression bit NOT NULL CONSTRAINT DF_ModeleEdition_EstAfficheAvantImpression DEFAULT 0,
    EstLectureSeule bit NOT NULL CONSTRAINT DF_ModeleEdition_EstLectureSeule DEFAULT 0,
    EstGroupeAutomatiquement bit NOT NULL CONSTRAINT DF_ModeleEdition_EstGroupeAutomatiquement DEFAULT 0,
    EstNonSupprimable bit NOT NULL CONSTRAINT DF_ModeleEdition_EstNonSupprimable DEFAULT 0,
    AvecObservation bit NOT NULL CONSTRAINT DF_ModeleEdition_AvecObservation DEFAULT 0,
    TableV2 nvarchar(128) NULL,
    IdV2 nvarchar(40) NULL
);
CREATE UNIQUE INDEX UX_ModeleEdition_Code ON edi.ModeleEdition (Code);
CREATE UNIQUE INDEX UX_ModeleEdition_IdV2 ON edi.ModeleEdition (TableV2, IdV2) WHERE IdV2 IS NOT NULL;
