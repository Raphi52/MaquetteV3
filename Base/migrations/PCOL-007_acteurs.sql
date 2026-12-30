-- PCOL-007 : LES PERSONNES AUTOUR D'UNE PROCEDURE (lot 30 du plan-ed72ac5b, 30/12/2026 ; docs/reconstruction/modele-v3/procedures.md, « Les personnes autour de la procedure »).
-- apres: PCOL-006, RCS-219_intervenants-habituels
--     pcol.ActeurProcedure   un dirigeant (DIRIGEANT_PC), quelqu'un de l'entourage (ENTOURAGE_PC) ou un intervenant designe (INTERVENANT_PC), dans une procedure ou une prevention
-- Son nom est une identite (rcs.Identite), que seul PersonnesRcs ecrit ; une vue par qualite le rend a cote.

CREATE TABLE pcol.ActeurProcedure (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_ActeurProcedure PRIMARY KEY,
    Qualite nvarchar(12) NOT NULL CONSTRAINT CK_ActeurProcedure_Qualite CHECK (Qualite IN (N'Dirigeant', N'Entourage', N'Intervenant')),
    IdProcedure int NULL CONSTRAINT FK_ActeurProcedure_Procedure REFERENCES pcol.ProcedureCollective (Id),
    IdPrevention int NULL,                      -- v2.PREVENTION, jusqu'a sa table neuve
    IdDebiteurEtendu int NULL CONSTRAINT FK_ActeurProcedure_DebiteurEtendu REFERENCES pcol.DebiteurEtendu (Id),    -- le dirigeant d'un debiteur a qui la procedure est etendue
    Ordre smallint NULL,
    IdIdentite int NOT NULL CONSTRAINT FK_ActeurProcedure_Identite REFERENCES rcs.Identite (Id),
    IdAdresse int NULL CONSTRAINT FK_ActeurProcedure_Adresse REFERENCES rcs.Adresse (Id),
    -- Ce qu'il est, dans la liste de sa qualite
    FonctionDirigeant nvarchar(5) NULL CONSTRAINT FK_ActeurProcedure_FonctionDirigeant REFERENCES rcs.FonctionDirigeant (Code),
    RoleEntourage nvarchar(5) NULL CONSTRAINT FK_ActeurProcedure_RoleEntourage REFERENCES rcs.RoleEntourage (Code),
    FonctionOrgane nvarchar(5) NULL CONSTRAINT FK_ActeurProcedure_FonctionOrgane REFERENCES pcol.FonctionOrgane (Code),
    FonctionEnClair nvarchar(128) NULL,         -- la fonction d'un dirigeant, dans les mots de l'agent
    TexteRepresentation nvarchar(max) NULL,     -- qui represente un dirigeant personne morale
    QualificationProfession nvarchar(5) NULL CONSTRAINT FK_ActeurProcedure_QualificationProfession REFERENCES ref.QualificationProfession (Code),
    IdRepertoire int NULL CONSTRAINT FK_ActeurProcedure_Repertoire REFERENCES rcs.Repertoire (Id),   -- l'intervenant habituel qu'il est
    DateDebut date NULL,
    DateFin date NULL,
    CodeGreffe nvarchar(4) NULL CONSTRAINT FK_ActeurProcedure_CodeGreffe REFERENCES ref.Greffe (Code),
    NumeroGestion nvarchar(10) NULL,            -- le dossier du dirigeant chez ce greffe
    Telephone nvarchar(15) NULL,
    Fax nvarchar(15) NULL,
    Courriel nvarchar(70) NULL,
    EstConsentementElectronique bit NOT NULL CONSTRAINT DF_ActeurProcedure_EstConsentementElectronique DEFAULT 0,
    NumeroSource nvarchar(36) NULL,             -- ce que cite un courrier ou un partenaire
    TableV2 nvarchar(128) NULL,
    IdV2 int NULL,
    CONSTRAINT CK_ActeurProcedure_Porteur CHECK (IdProcedure IS NOT NULL AND IdPrevention IS NULL OR IdProcedure IS NULL AND IdPrevention IS NOT NULL),
    CONSTRAINT CK_ActeurProcedure_Fonction CHECK ((FonctionDirigeant IS NULL OR Qualite = N'Dirigeant') AND (RoleEntourage IS NULL OR Qualite = N'Entourage') AND (FonctionOrgane IS NULL OR Qualite = N'Intervenant'))
);
CREATE UNIQUE INDEX UX_ActeurProcedure_IdV2 ON pcol.ActeurProcedure (TableV2, IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_ActeurProcedure_IdProcedure ON pcol.ActeurProcedure (IdProcedure, Qualite, Ordre);
CREATE INDEX IX_ActeurProcedure_IdPrevention ON pcol.ActeurProcedure (IdPrevention, Qualite, Ordre) WHERE IdPrevention IS NOT NULL;
CREATE INDEX IX_ActeurProcedure_IdDebiteurEtendu ON pcol.ActeurProcedure (IdDebiteurEtendu);
CREATE INDEX IX_ActeurProcedure_IdIdentite ON pcol.ActeurProcedure (IdIdentite);
CREATE INDEX IX_ActeurProcedure_IdAdresse ON pcol.ActeurProcedure (IdAdresse);
CREATE INDEX IX_ActeurProcedure_FonctionDirigeant ON pcol.ActeurProcedure (FonctionDirigeant);
CREATE INDEX IX_ActeurProcedure_RoleEntourage ON pcol.ActeurProcedure (RoleEntourage);
CREATE INDEX IX_ActeurProcedure_FonctionOrgane ON pcol.ActeurProcedure (FonctionOrgane);
CREATE INDEX IX_ActeurProcedure_QualificationProfession ON pcol.ActeurProcedure (QualificationProfession);
CREATE INDEX IX_ActeurProcedure_IdRepertoire ON pcol.ActeurProcedure (IdRepertoire);
CREATE INDEX IX_ActeurProcedure_CodeGreffe ON pcol.ActeurProcedure (CodeGreffe);
CREATE INDEX IX_ActeurProcedure_NumeroSource ON pcol.ActeurProcedure (NumeroSource) WHERE NumeroSource IS NOT NULL;
GO

CREATE VIEW pcol.DirigeantProcedure AS
SELECT a.Id, a.IdProcedure, a.IdPrevention, a.IdDebiteurEtendu, a.Ordre, a.IdIdentite, i.IdPersonne, i.Civilite, i.Patronyme, i.Prenoms, i.NomUsage, i.DateNaissance, i.LieuNaissance,
       i.DepartementNaissance, i.ArrondissementNaissance, i.PaysNaissance, i.Nationalite, i.Denomination, i.Sigle, i.SirenDeclare AS Siren, a.IdAdresse, a.FonctionDirigeant, a.FonctionEnClair,
       a.TexteRepresentation, a.DateDebut, a.DateFin, a.CodeGreffe, a.NumeroGestion, a.Telephone, a.Fax, a.Courriel, a.EstConsentementElectronique, a.NumeroSource
FROM pcol.ActeurProcedure AS a JOIN rcs.Identite AS i ON i.Id = a.IdIdentite WHERE a.Qualite = N'Dirigeant';
GO
CREATE VIEW pcol.EntourageProcedure AS
SELECT a.Id, a.IdProcedure, a.IdPrevention, a.Ordre, a.IdIdentite, i.IdPersonne, i.Civilite, i.Patronyme, i.Prenoms, i.NomUsage, i.Denomination, i.SirenDeclare AS Siren, a.IdAdresse,
       a.RoleEntourage, a.Telephone, a.Fax, a.Courriel, a.NumeroSource
FROM pcol.ActeurProcedure AS a JOIN rcs.Identite AS i ON i.Id = a.IdIdentite WHERE a.Qualite = N'Entourage';
GO
CREATE VIEW pcol.IntervenantProcedure AS
SELECT a.Id, a.IdProcedure, a.Ordre, a.IdIdentite, i.IdPersonne, i.Civilite, i.Denomination, i.ComplementDenomination, i.SirenDeclare AS Siren, a.IdAdresse, a.FonctionOrgane,
       a.QualificationProfession, a.IdRepertoire, a.DateDebut, a.DateFin, a.Telephone, a.Fax, a.Courriel, a.NumeroSource
FROM pcol.ActeurProcedure AS a JOIN rcs.Identite AS i ON i.Id = a.IdIdentite WHERE a.Qualite = N'Intervenant';
