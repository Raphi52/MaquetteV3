-- EDI-050 : LES MAQUETTES ET CE QUI S'Y POSE (lot 35 du plan-ed72ac5b, 01/01/2027 ; docs/reconstruction/modele-v3/maquettes-modele.md).
-- apres: EDI-041
--
--     edi.Maquette            le gabarit d'un document ; son fichier reste range sous son numero (GED, lot 9)
--     edi.SectionMaquette     un bloc de donnees fourni aux maquettes de redaction
--     edi.ModeleDocument      un document que le greffe redige ; edi.CompositionModele : ses maquettes, dans l'ordre
--     edi.ElementFusion       une image posee dans les documents (sceau, signature, tampon)
--     edi.ModeEnvoi           la liste des facons d'envoyer un document
SET XACT_ABORT ON;

CREATE TABLE edi.Maquette (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Maquette PRIMARY KEY,
    Code nvarchar(40) NOT NULL,
    Libelle nvarchar(200) NOT NULL,
    Genre nvarchar(10) NULL CONSTRAINT CK_Maquette_Genre CHECK (Genre IN (N'RIG', N'REDA', N'CRYSTAL', N'EXCEL', N'ASPOSE')),   -- ce qui la remplit ; vide : RIG v2 ne l'a pas dit
    Extension nvarchar(10) NULL,
    CodeProcessus nvarchar(40) NULL,            -- le traitement auquel elle est reservee
    NumeroDocument nvarchar(40) NULL,           -- son fichier d'origine
    NumeroDocumentWord nvarchar(40) NULL,       -- le meme, en .docx
    NumeroDocumentHtml nvarchar(40) NULL,       -- le meme, en HTML
    EstWord bit NOT NULL CONSTRAINT DF_Maquette_EstWord DEFAULT 0,                                       -- le .docx la remplace
    AvecEnTetePlieuse bit NOT NULL CONSTRAINT DF_Maquette_AvecEnTetePlieuse DEFAULT 0,                   -- l'adresse est placee pour la fenetre de l'enveloppe
    IdV2 nvarchar(40) NULL
);
CREATE UNIQUE INDEX UX_Maquette_Code ON edi.Maquette (Code);
CREATE UNIQUE INDEX UX_Maquette_IdV2 ON edi.Maquette (IdV2) WHERE IdV2 IS NOT NULL;

CREATE TABLE edi.SectionMaquette (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_SectionMaquette PRIMARY KEY,
    Code nvarchar(32) NOT NULL,
    Libelle nvarchar(200) NOT NULL,
    NiveauFusion int NOT NULL,                  -- 2 : calculee pour chaque decision
    NiveauOccurrence int NOT NULL CONSTRAINT DF_SectionMaquette_NiveauOccurrence DEFAULT 1,              -- une ligne, ou plusieurs
    NiveauPersistance int NOT NULL CONSTRAINT DF_SectionMaquette_NiveauPersistance DEFAULT 0,
    RequeteOrigine nvarchar(max) NOT NULL,      -- la requete de RIG v2, JAMAIS jouee : la V3 a la sienne, et refuse la minute si celle du greffe differe de celle qu'elle a reprise
    IdV2 nvarchar(32) NULL
);
CREATE UNIQUE INDEX UX_SectionMaquette_Code ON edi.SectionMaquette (Code);
CREATE UNIQUE INDEX UX_SectionMaquette_IdV2 ON edi.SectionMaquette (IdV2) WHERE IdV2 IS NOT NULL;

CREATE TABLE edi.ModeleDocument (
    Code nvarchar(30) NOT NULL CONSTRAINT PK_ModeleDocument PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_ModeleDocument_EstActif DEFAULT 1,
    Type nvarchar(2) NULL CONSTRAINT CK_ModeleDocument_Type CHECK (Type IN (N'CX', N'PC', N'PR'))      -- contentieux, procedure collective, president
);

CREATE TABLE edi.CompositionModele (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_CompositionModele PRIMARY KEY,
    ModeleDocument nvarchar(30) NOT NULL CONSTRAINT FK_CompositionModele_ModeleDocument REFERENCES edi.ModeleDocument (Code),
    IdMaquette int NOT NULL CONSTRAINT FK_CompositionModele_Maquette REFERENCES edi.Maquette (Id),
    Ordre int NOT NULL,                         -- pas unique : un modele de RIG v2 a deux maquettes au meme rang
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_CompositionModele_IdV2 ON edi.CompositionModele (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_CompositionModele_ModeleDocument ON edi.CompositionModele (ModeleDocument, Ordre);
CREATE INDEX IX_CompositionModele_IdMaquette ON edi.CompositionModele (IdMaquette);

CREATE TABLE edi.ElementFusion (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_ElementFusion PRIMARY KEY,
    Reference nvarchar(32) NOT NULL,            -- le nom que la maquette lui donne
    Version nvarchar(32) NOT NULL,
    NumeroDocument nvarchar(40) NOT NULL,       -- le fichier de l'image
    EstParDefaut bit NOT NULL CONSTRAINT DF_ElementFusion_EstParDefaut DEFAULT 0,
    LargeurMaximale int NOT NULL,               -- en millimetres
    HauteurMaximale int NOT NULL,
    Rognage int NOT NULL,                       -- le bord coupe, en millimetres
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_ElementFusion_IdV2 ON edi.ElementFusion (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_ElementFusion_Reference ON edi.ElementFusion (Reference, Version);

CREATE TABLE edi.ModeEnvoi (
    Code nvarchar(30) NOT NULL CONSTRAINT PK_ModeEnvoi PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_ModeEnvoi_EstActif DEFAULT 1
);
