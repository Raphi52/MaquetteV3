-- EDI-228 : LES NANTISSEMENTS TRANSMIS CHAQUE SOIR A EXPERIAN (lot 28 du plan-30d57fd7, 01/01/2027).
-- apres: EDI-029, EDI-900, RCS-013_suretes, SOC-900_regles-modele
--
-- RIG v2 tient l'etat d'envoi sur l'inscription (INEDT_ETAT_TRANSMISSION), pose par le declencheur T_INSCRIPTION_MAJ_ETAT_TRANSMISSION et par le programme du soir. Ici une ligne par inscription suivie, ecrite par
-- les gestes de l'agent (Serveur/Socle/EcransGeneres/SuretesRcs.cs) et par l'envoi (Serveur/Socle/Echanges/EnvoiExperian.cs). Une inscription sans ligne n'est jamais partie et ne part pas.
CREATE TABLE rcs.EnvoiExperian (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_EnvoiExperian PRIMARY KEY,
    IdSurete int NOT NULL CONSTRAINT FK_EnvoiExperian_Surete REFERENCES rcs.Surete (Id) CONSTRAINT UQ_EnvoiExperian_IdSurete UNIQUE,
    Etat nvarchar(2) NOT NULL CONSTRAINT CK_EnvoiExperian_Etat CHECK (Etat IN (N'M', N'G', N'F', N'MZ', N'MT', N'N')),   -- a transmettre, transmise, close, en erreur (trop longue, autre), jamais transmise
    ChangeLe datetime2(3) NULL,                 -- le dernier envoi, ou la derniere remise en attente
    TableV2 nvarchar(128) NULL,
    IdV2 nvarchar(50) NULL
);
CREATE UNIQUE INDEX UX_EnvoiExperian_IdV2 ON rcs.EnvoiExperian (TableV2, IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_EnvoiExperian_Etat ON rcs.EnvoiExperian (Etat, IdSurete);

-- Le numero sous lequel Experian connait le debiteur d'une inscription. Il vaut tant que la personne et l'adresse du debiteur sont celles du numero ; l'envoi refait les autres. Un lien plutot qu'un rapprochement :
-- deux entreprises de RIG v2 reunies en une personne ont chacune leur numero, parfois a la meme adresse.
CREATE TABLE edi.DebiteurExperian (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_DebiteurExperian PRIMARY KEY,
    IdPartieSurete int NOT NULL CONSTRAINT FK_DebiteurExperian_PartieSurete REFERENCES rcs.PartieSurete (Id) ON DELETE CASCADE CONSTRAINT UQ_DebiteurExperian_IdPartieSurete UNIQUE,
    IdSocieteSurveillee int NOT NULL CONSTRAINT FK_DebiteurExperian_SocieteSurveillee REFERENCES edi.SocieteSurveillee (Id),
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_DebiteurExperian_IdV2 ON edi.DebiteurExperian (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_DebiteurExperian_IdSocieteSurveillee ON edi.DebiteurExperian (IdSocieteSurveillee);

ALTER TABLE edi.SocieteSurveillee ADD OrphelinEnvoyeLe datetime2(3) NULL;   -- le jour ou Experian a su que plus aucune inscription ne vise ce numero

-- Ce qu'Experian lit d'un debiteur et qu'aucun ecran ne montre.
ALTER TABLE rcs.PartieSurete ADD
    Activite nvarchar(128) NULL,
    CodeInseeNaissance nvarchar(5) NULL,
    ChambreMetiers nvarchar(5) NULL,
    IdAdresseDomicile int NULL CONSTRAINT FK_PartieSurete_AdresseDomicile REFERENCES rcs.Adresse (Id),
    SuiteDomicileElu nvarchar(200) NULL;        -- d'un creancier : l'adresse de son domicile elu telle qu'un ancien logiciel l'ecrivait a la suite du texte
CREATE INDEX IX_PartieSurete_IdAdresseDomicile ON rcs.PartieSurete (IdAdresseDomicile);

-- Ce qu'Experian a refuse d'une inscription transmise : une ligne par erreur de son compte rendu (INTERRM). Ecrivain : Serveur/Socle/Echanges/RejetsExperian.cs ; ecran : PROC_RSERP.
CREATE TABLE edi.RejetExperian (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_RejetExperian PRIMARY KEY,
    EstTraite bit NOT NULL CONSTRAINT DF_RejetExperian_EstTraite DEFAULT 0,
    CreeLe datetime2(3) NOT NULL,
    TraiteLe datetime2(3) NULL,
    IdCompte int NULL CONSTRAINT FK_RejetExperian_Compte REFERENCES soc.Compte (Id),                            -- qui l'a declare traite
    IdSocieteSurveillee int NULL CONSTRAINT FK_RejetExperian_SocieteSurveillee REFERENCES edi.SocieteSurveillee (Id),
    IdSurete int NULL CONSTRAINT FK_RejetExperian_Surete REFERENCES rcs.Surete (Id) ON DELETE SET NULL,
    NumeroEnvoi int NULL,
    EnvoyeLe datetime2(3) NULL,
    CompteRenduLe datetime2(3) NULL,
    TypeSegment nvarchar(2) NULL,
    CodeRubrique nvarchar(2) NULL,
    CodeErreur nvarchar(2) NULL,
    LibelleErreur nvarchar(80) NULL,
    LigneRejetee nvarchar(80) NULL,
    IdFlux int NULL,                            -- le rejet recu (base commune) : rejouer le compte rendu ne le double pas
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_RejetExperian_IdV2 ON edi.RejetExperian (IdV2) WHERE IdV2 IS NOT NULL;
CREATE UNIQUE INDEX UX_RejetExperian_IdFlux ON edi.RejetExperian (IdFlux) WHERE IdFlux IS NOT NULL;
CREATE INDEX IX_RejetExperian_CompteRenduLe ON edi.RejetExperian (EstTraite, CompteRenduLe);
CREATE INDEX IX_RejetExperian_IdCompte ON edi.RejetExperian (IdCompte);
CREATE INDEX IX_RejetExperian_IdSocieteSurveillee ON edi.RejetExperian (IdSocieteSurveillee);
CREATE INDEX IX_RejetExperian_IdSurete ON edi.RejetExperian (IdSurete);
