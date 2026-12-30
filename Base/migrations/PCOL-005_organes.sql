-- PCOL-005 : QUI SURVEILLE ET QUI MENE UNE PROCEDURE (lot 30 du plan-ed72ac5b, 30/12/2026 ; docs/reconstruction/modele-v3/procedures.md, « Les personnes autour de la procedure »).
-- apres: PCOL-004, RCS-018_saisies-traitements
--     pcol.Magistrat              un juge (JUGE) ou un parquetier (PARQUETIER), et ce que le greffe lui confie
--     pcol.MandataireJudiciaire   un professionnel que le tribunal nomme : liquidateur, administrateur, conciliateur... (MANDATAIRE_PC)
--     pcol.OrganeProcedure        l'un ou l'autre, nomme dans une procedure ou une prevention (ETRE_JUGE_COMM, GERER_PC)
--     pcol.ChangementJuge         un juge remplace par une ordonnance, applique a sa signature (ETRE_JUGE_COMM_EN_ATTENTE)
-- Leur nom est une identite (rcs.Identite), que seul PersonnesRcs ecrit ; les vues ...Nomme le rendent a cote du role.

CREATE TABLE pcol.Magistrat (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Magistrat PRIMARY KEY,
    IdIdentite int NOT NULL CONSTRAINT FK_Magistrat_Identite REFERENCES rcs.Identite (Id),
    IdAdresse int NULL CONSTRAINT FK_Magistrat_Adresse REFERENCES rcs.Adresse (Id),
    EstParquet bit NOT NULL CONSTRAINT DF_Magistrat_EstParquet DEFAULT 0,          -- du parquet ; sinon un juge du tribunal
    Abrege nvarchar(16) NULL,
    Statut nvarchar(3) NULL CONSTRAINT FK_Magistrat_Statut REFERENCES ref.Statut (Code),
    Chambre nvarchar(5) NULL CONSTRAINT FK_Magistrat_Chambre REFERENCES pcol.Chambre (Code),
    Section nvarchar(10) NULL CONSTRAINT FK_Magistrat_Section REFERENCES pcol.Section (Code),
    TexteLie nvarchar(128) NULL,
    Bureau nvarchar(100) NULL,
    Telephone nvarchar(15) NULL,
    Fax nvarchar(15) NULL,
    Courriel nvarchar(70) NULL,
    EstActif bit NOT NULL CONSTRAINT DF_Magistrat_EstActif DEFAULT 1,
    DateDebut date NULL,
    DateFin date NULL,
    -- Ce qu'il peut tenir : 1 oui, 0 non, 9 indetermine. Trois reponses, que la fiche du juge propose : pas un oui/non.
    PresidenceJuridiction nvarchar(1) NOT NULL CONSTRAINT DF_Magistrat_PresidenceJuridiction DEFAULT N'9' CONSTRAINT CK_Magistrat_PresidenceJuridiction CHECK (PresidenceJuridiction IN (N'0', N'1', N'9')),
    PresidenceAudience nvarchar(1) NOT NULL CONSTRAINT DF_Magistrat_PresidenceAudience DEFAULT N'9' CONSTRAINT CK_Magistrat_PresidenceAudience CHECK (PresidenceAudience IN (N'0', N'1', N'9')),
    PresidenceRefere nvarchar(1) NOT NULL CONSTRAINT DF_Magistrat_PresidenceRefere DEFAULT N'9' CONSTRAINT CK_Magistrat_PresidenceRefere CHECK (PresidenceRefere IN (N'0', N'1', N'9')),
    JugeOrdonnances nvarchar(1) NOT NULL CONSTRAINT DF_Magistrat_JugeOrdonnances DEFAULT N'9' CONSTRAINT CK_Magistrat_JugeOrdonnances CHECK (JugeOrdonnances IN (N'0', N'1', N'9')),
    JugeInjonctions nvarchar(1) NOT NULL CONSTRAINT DF_Magistrat_JugeInjonctions DEFAULT N'9' CONSTRAINT CK_Magistrat_JugeInjonctions CHECK (JugeInjonctions IN (N'0', N'1', N'9')),
    JugeExpertises nvarchar(1) NOT NULL CONSTRAINT DF_Magistrat_JugeExpertises DEFAULT N'9' CONSTRAINT CK_Magistrat_JugeExpertises CHECK (JugeExpertises IN (N'0', N'1', N'9')),
    JugeRapporteur nvarchar(1) NOT NULL CONSTRAINT DF_Magistrat_JugeRapporteur DEFAULT N'9' CONSTRAINT CK_Magistrat_JugeRapporteur CHECK (JugeRapporteur IN (N'0', N'1', N'9')),
    JugeRcsCommerce nvarchar(1) NOT NULL CONSTRAINT DF_Magistrat_JugeRcsCommerce DEFAULT N'9' CONSTRAINT CK_Magistrat_JugeRcsCommerce CHECK (JugeRcsCommerce IN (N'0', N'1', N'9')),
    JugeRcsCivil nvarchar(1) NOT NULL CONSTRAINT DF_Magistrat_JugeRcsCivil DEFAULT N'9' CONSTRAINT CK_Magistrat_JugeRcsCivil CHECK (JugeRcsCivil IN (N'0', N'1', N'9')),
    JugeCommissaire nvarchar(1) NOT NULL CONSTRAINT DF_Magistrat_JugeCommissaire DEFAULT N'9' CONSTRAINT CK_Magistrat_JugeCommissaire CHECK (JugeCommissaire IN (N'0', N'1', N'9')),
    JugeCommissaireSuppleant nvarchar(1) NOT NULL CONSTRAINT DF_Magistrat_JugeCommissaireSuppleant DEFAULT N'9' CONSTRAINT CK_Magistrat_JugeCommissaireSuppleant CHECK (JugeCommissaireSuppleant IN (N'0', N'1', N'9')),
    JugePrevention nvarchar(1) NOT NULL CONSTRAINT DF_Magistrat_JugePrevention DEFAULT N'9' CONSTRAINT CK_Magistrat_JugePrevention CHECK (JugePrevention IN (N'0', N'1', N'9')),
    TypesInstanceSignes nvarchar(100) NULL,     -- les types d'instance qu'il signe par voie electronique, « IP;RP;JC; »
    TableV2 nvarchar(128) NULL,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_Magistrat_IdV2 ON pcol.Magistrat (TableV2, IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_Magistrat_IdIdentite ON pcol.Magistrat (IdIdentite);
CREATE INDEX IX_Magistrat_IdAdresse ON pcol.Magistrat (IdAdresse);
CREATE INDEX IX_Magistrat_Statut ON pcol.Magistrat (Statut);
CREATE INDEX IX_Magistrat_Chambre ON pcol.Magistrat (Chambre);
CREATE INDEX IX_Magistrat_Section ON pcol.Magistrat (Section);
CREATE INDEX IX_Magistrat_Abrege ON pcol.Magistrat (Abrege);

CREATE TABLE pcol.MandataireJudiciaire (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_MandataireJudiciaire PRIMARY KEY,
    IdIdentite int NOT NULL CONSTRAINT FK_MandataireJudiciaire_Identite REFERENCES rcs.Identite (Id),
    IdAdresse int NULL CONSTRAINT FK_MandataireJudiciaire_Adresse REFERENCES rcs.Adresse (Id),
    Abrege nvarchar(16) NOT NULL,
    QualificationProfession nvarchar(5) NULL CONSTRAINT FK_MandataireJudiciaire_QualificationProfession REFERENCES ref.QualificationProfession (Code),
    Telephone nvarchar(15) NULL,
    Fax nvarchar(15) NULL,
    Courriel nvarchar(1000) NULL,
    EstActif bit NOT NULL CONSTRAINT DF_MandataireJudiciaire_EstActif DEFAULT 1,
    NomCoffre nvarchar(100) NULL,               -- son coffre-fort electronique, ou le greffe depose ses documents
    DateDebutCoffre date NULL,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_MandataireJudiciaire_IdV2 ON pcol.MandataireJudiciaire (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_MandataireJudiciaire_IdIdentite ON pcol.MandataireJudiciaire (IdIdentite);
CREATE INDEX IX_MandataireJudiciaire_IdAdresse ON pcol.MandataireJudiciaire (IdAdresse);
CREATE INDEX IX_MandataireJudiciaire_QualificationProfession ON pcol.MandataireJudiciaire (QualificationProfession);
CREATE INDEX IX_MandataireJudiciaire_Abrege ON pcol.MandataireJudiciaire (Abrege);

CREATE TABLE pcol.OrganeProcedure (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_OrganeProcedure PRIMARY KEY,
    IdProcedure int NULL CONSTRAINT FK_OrganeProcedure_Procedure REFERENCES pcol.ProcedureCollective (Id),
    IdPrevention int NULL,                      -- v2.PREVENTION, jusqu'a sa table neuve
    IdMagistrat int NULL CONSTRAINT FK_OrganeProcedure_Magistrat REFERENCES pcol.Magistrat (Id),
    IdMandataireJudiciaire int NULL CONSTRAINT FK_OrganeProcedure_MandataireJudiciaire REFERENCES pcol.MandataireJudiciaire (Id),
    FonctionOrgane nvarchar(5) NOT NULL CONSTRAINT FK_OrganeProcedure_FonctionOrgane REFERENCES pcol.FonctionOrgane (Code),
    TypeMission nvarchar(10) NULL CONSTRAINT FK_OrganeProcedure_TypeMission REFERENCES pcol.TypeMission (Code),
    Ordre int NULL,
    DateDebut date NULL,
    DateFin date NULL,
    EstMissionTerminee bit NOT NULL CONSTRAINT DF_OrganeProcedure_EstMissionTerminee DEFAULT 0,
    NumeroInterne nvarchar(15) NULL,            -- le numero que le mandataire donne lui-meme au dossier
    TableV2 nvarchar(128) NULL,
    IdV2 int NULL,
    CONSTRAINT CK_OrganeProcedure_Porteur CHECK (IdProcedure IS NOT NULL AND IdPrevention IS NULL OR IdProcedure IS NULL AND IdPrevention IS NOT NULL),
    CONSTRAINT CK_OrganeProcedure_Tenant CHECK (IdMagistrat IS NOT NULL AND IdMandataireJudiciaire IS NULL OR IdMagistrat IS NULL AND IdMandataireJudiciaire IS NOT NULL)
);
CREATE UNIQUE INDEX UX_OrganeProcedure_IdV2 ON pcol.OrganeProcedure (TableV2, IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_OrganeProcedure_IdProcedure ON pcol.OrganeProcedure (IdProcedure, FonctionOrgane) INCLUDE (IdMagistrat, IdMandataireJudiciaire, EstMissionTerminee, Ordre);
CREATE INDEX IX_OrganeProcedure_IdPrevention ON pcol.OrganeProcedure (IdPrevention) WHERE IdPrevention IS NOT NULL;
CREATE INDEX IX_OrganeProcedure_IdMagistrat ON pcol.OrganeProcedure (IdMagistrat);
CREATE INDEX IX_OrganeProcedure_IdMandataireJudiciaire ON pcol.OrganeProcedure (IdMandataireJudiciaire);
CREATE INDEX IX_OrganeProcedure_FonctionOrgane ON pcol.OrganeProcedure (FonctionOrgane);
CREATE INDEX IX_OrganeProcedure_TypeMission ON pcol.OrganeProcedure (TypeMission);

CREATE TABLE pcol.ChangementJuge (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_ChangementJuge PRIMARY KEY,
    IdDecision int NOT NULL,                    -- v2.DECISION_JUDICIAIRE, l'ordonnance qui l'ordonne, jusqu'a sa table neuve
    IdProcedure int NOT NULL CONSTRAINT FK_ChangementJuge_Procedure REFERENCES pcol.ProcedureCollective (Id),
    IdMagistratAncien int NOT NULL CONSTRAINT FK_ChangementJuge_MagistratAncien REFERENCES pcol.Magistrat (Id),
    IdMagistratNouveau int NOT NULL CONSTRAINT FK_ChangementJuge_MagistratNouveau REFERENCES pcol.Magistrat (Id),
    Nature nvarchar(5) NOT NULL CONSTRAINT CK_ChangementJuge_Nature CHECK (Nature IN (N'JCT', N'JCS')),   -- le titulaire, ou le suppleant
    CreeLe datetime2(3) NOT NULL,
    CreePar nvarchar(128) NOT NULL,
    SigneLe datetime2(3) NULL,                  -- l'ordonnance est signee : le changement est applique
    SignePar nvarchar(128) NULL,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_ChangementJuge_IdV2 ON pcol.ChangementJuge (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_ChangementJuge_IdDecision ON pcol.ChangementJuge (IdDecision);
CREATE INDEX IX_ChangementJuge_IdProcedure ON pcol.ChangementJuge (IdProcedure);
CREATE INDEX IX_ChangementJuge_IdMagistratAncien ON pcol.ChangementJuge (IdMagistratAncien);
CREATE INDEX IX_ChangementJuge_IdMagistratNouveau ON pcol.ChangementJuge (IdMagistratNouveau);
GO

-- Le juge d'une audience. Une base deja importee recoit la cle sans relire ses lignes, l'import suivant la rend fiable (comme PCOL-003).
IF EXISTS (SELECT 1 FROM pcol.Audience WHERE IdJuge IS NOT NULL)
    ALTER TABLE pcol.Audience WITH NOCHECK ADD CONSTRAINT FK_Audience_Magistrat FOREIGN KEY (IdJuge) REFERENCES pcol.Magistrat (Id);
ELSE
    ALTER TABLE pcol.Audience ADD CONSTRAINT FK_Audience_Magistrat FOREIGN KEY (IdJuge) REFERENCES pcol.Magistrat (Id);
GO

-- Ce que le code lit : un role par vue, son nom a cote.
CREATE VIEW pcol.Juge AS
SELECT m.Id, m.IdIdentite, i.IdPersonne, i.Civilite, i.Patronyme, i.Prenom, m.IdAdresse, m.Abrege, m.Statut, m.Chambre, m.Section, m.TexteLie, m.Bureau, m.Telephone, m.Fax, m.Courriel, m.EstActif,
       m.DateDebut, m.DateFin, m.PresidenceJuridiction, m.PresidenceAudience, m.PresidenceRefere, m.JugeOrdonnances, m.JugeInjonctions, m.JugeExpertises, m.JugeRapporteur, m.JugeRcsCommerce,
       m.JugeRcsCivil, m.JugeCommissaire, m.JugeCommissaireSuppleant, m.JugePrevention, m.TypesInstanceSignes
FROM pcol.Magistrat AS m JOIN rcs.Identite AS i ON i.Id = m.IdIdentite WHERE m.EstParquet = 0;
GO
-- Numero : celui que visent encore les tables de RIG v2 (v2.COMPOSITION nomme un parquetier par son numero V2, que la ligne neuve n'a pas garde).
CREATE VIEW pcol.Parquetier AS
SELECT m.Id, m.IdIdentite, i.IdPersonne, i.Civilite, i.Patronyme, i.Prenom, m.IdAdresse, m.Abrege, m.Statut, m.TexteLie, m.Telephone, m.Fax, m.Courriel, m.EstActif, ISNULL(m.IdV2, m.Id) AS Numero
FROM pcol.Magistrat AS m JOIN rcs.Identite AS i ON i.Id = m.IdIdentite WHERE m.EstParquet = 1;
GO
CREATE VIEW pcol.MandataireNomme AS
SELECT m.Id, m.IdIdentite, i.IdPersonne, i.Civilite, i.Denomination, i.ComplementDenomination, i.SirenDeclare AS Siren, m.IdAdresse, m.Abrege, m.QualificationProfession, m.Telephone, m.Fax,
       m.Courriel, m.EstActif, m.NomCoffre, m.DateDebutCoffre
FROM pcol.MandataireJudiciaire AS m JOIN rcs.Identite AS i ON i.Id = m.IdIdentite;
GO
CREATE VIEW pcol.JugeDesigne AS
SELECT o.Id, o.IdProcedure, o.IdPrevention, o.IdMagistrat, o.FonctionOrgane, o.Ordre, o.DateDebut, o.DateFin, o.EstMissionTerminee
FROM pcol.OrganeProcedure AS o WHERE o.IdMagistrat IS NOT NULL;
GO
CREATE VIEW pcol.MandataireDesigne AS
SELECT o.Id, o.IdProcedure, o.IdPrevention, o.IdMandataireJudiciaire, o.FonctionOrgane, o.TypeMission, o.Ordre, o.DateDebut, o.DateFin, o.EstMissionTerminee, o.NumeroInterne
FROM pcol.OrganeProcedure AS o WHERE o.IdMandataireJudiciaire IS NOT NULL;
