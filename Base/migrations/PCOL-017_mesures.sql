-- PCOL-017 : LES MESURES D'INSTRUCTION, CEUX QUI LES MENENT ET LEUR ARGENT (lot 22 du plan-ed72ac5b, 31/12/2026 ; docs/reconstruction/modele-v3/instances.md).
-- apres: PCOL-016, FAC-001
--
--     pcol.Expert                un expert de la liste du tribunal (EXPERT)
--     pcol.Mesure                une expertise ordonnee par une decision (MESURE)
--     pcol.ParticipantMesure     qui y est designe, sous le nom de ce jour-la (PARTICIPANT)
--     pcol.OperationMesure       une consignation, une taxation, un versement (COMPTE_MESURE)

CREATE TABLE pcol.Expert (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Expert PRIMARY KEY,
    Abrege nvarchar(16) NOT NULL,  -- ce que l'agent tape pour le retrouver
    IdIdentite int NOT NULL CONSTRAINT FK_Expert_Identite REFERENCES rcs.Identite (Id),
    IdAdresse int NULL CONSTRAINT FK_Expert_Adresse REFERENCES rcs.Adresse (Id),
    QualificationProfession nvarchar(5) NULL CONSTRAINT FK_Expert_QualificationProfession REFERENCES ref.QualificationProfession (Code),
    Courriel nvarchar(70) NULL,
    Telephone nvarchar(15) NULL,
    Fax nvarchar(15) NULL,
    EstActif bit NOT NULL CONSTRAINT DF_Expert_EstActif DEFAULT 1,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_Expert_IdV2 ON pcol.Expert (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_Expert_Abrege ON pcol.Expert (Abrege);
CREATE INDEX IX_Expert_IdIdentite ON pcol.Expert (IdIdentite);
CREATE INDEX IX_Expert_IdAdresse ON pcol.Expert (IdAdresse) WHERE IdAdresse IS NOT NULL;
CREATE INDEX IX_Expert_QualificationProfession ON pcol.Expert (QualificationProfession) WHERE QualificationProfession IS NOT NULL;

CREATE TABLE pcol.Mesure (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Mesure PRIMARY KEY,
    NumeroSource nvarchar(36) NULL,  -- ce que cite une edition
    IdInstance int NOT NULL CONSTRAINT FK_Mesure_Instance REFERENCES pcol.Instance (Id),
    IdDecision int NOT NULL CONSTRAINT FK_Mesure_Decision REFERENCES pcol.Decision (Id),  -- celle qui l'ordonne
    Ordre smallint NOT NULL,
    IdJuge int NULL CONSTRAINT FK_Mesure_Magistrat REFERENCES pcol.Magistrat (Id),  -- le juge charge du controle
    TypeMesure nvarchar(5) NOT NULL CONSTRAINT FK_Mesure_TypeMesure REFERENCES pcol.TypeMesure (Code),
    NumeroMesure nvarchar(11) NULL,
    Informations nvarchar(max) NULL,
    CoutPrevu decimal(19,4) NULL,
    DateOuverture date NULL,
    DateLimiteRapport date NULL,
    DatePrevueRapport date NULL,
    DateDepotRapport date NULL,
    DateLimiteDiligences date NULL,
    DateDepotDiligences date NULL,
    DateSansSuite date NULL,
    DateCaducite date NULL,
    DateCloture date NULL,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_Mesure_IdV2 ON pcol.Mesure (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_Mesure_IdInstance ON pcol.Mesure (IdInstance, Ordre);
CREATE INDEX IX_Mesure_NumeroMesure ON pcol.Mesure (NumeroMesure) WHERE NumeroMesure IS NOT NULL;
CREATE INDEX IX_Mesure_NumeroSource ON pcol.Mesure (NumeroSource) WHERE NumeroSource IS NOT NULL;
CREATE INDEX IX_Mesure_IdDecision ON pcol.Mesure (IdDecision);
CREATE INDEX IX_Mesure_IdJuge ON pcol.Mesure (IdJuge) WHERE IdJuge IS NOT NULL;
CREATE INDEX IX_Mesure_TypeMesure ON pcol.Mesure (TypeMesure);

CREATE TABLE pcol.ParticipantMesure (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_ParticipantMesure PRIMARY KEY,
    IdMesure int NOT NULL CONSTRAINT FK_ParticipantMesure_Mesure REFERENCES pcol.Mesure (Id),
    Ordre smallint NOT NULL,
    IdExpert int NULL CONSTRAINT FK_ParticipantMesure_Expert REFERENCES pcol.Expert (Id),  -- l'expert de la liste dont il vient
    IdIdentite int NOT NULL CONSTRAINT FK_ParticipantMesure_Identite REFERENCES rcs.Identite (Id),
    IdAdresse int NULL CONSTRAINT FK_ParticipantMesure_Adresse REFERENCES rcs.Adresse (Id),
    TypeParticipant nvarchar(5) NULL CONSTRAINT FK_ParticipantMesure_TypeParticipant REFERENCES pcol.TypeParticipant (Code),
    QualificationProfession nvarchar(5) NULL CONSTRAINT FK_ParticipantMesure_QualificationProfession REFERENCES ref.QualificationProfession (Code),
    Courriel nvarchar(70) NULL,
    DateReponse date NULL,  -- il a accepte ou refuse sa mission
    EstActif bit NOT NULL CONSTRAINT DF_ParticipantMesure_EstActif DEFAULT 1,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_ParticipantMesure_IdV2 ON pcol.ParticipantMesure (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_ParticipantMesure_IdMesure ON pcol.ParticipantMesure (IdMesure, Ordre);
CREATE INDEX IX_ParticipantMesure_IdExpert ON pcol.ParticipantMesure (IdExpert) WHERE IdExpert IS NOT NULL;
CREATE INDEX IX_ParticipantMesure_IdIdentite ON pcol.ParticipantMesure (IdIdentite);
CREATE INDEX IX_ParticipantMesure_IdAdresse ON pcol.ParticipantMesure (IdAdresse) WHERE IdAdresse IS NOT NULL;
CREATE INDEX IX_ParticipantMesure_TypeParticipant ON pcol.ParticipantMesure (TypeParticipant) WHERE TypeParticipant IS NOT NULL;
CREATE INDEX IX_ParticipantMesure_QualificationProfession ON pcol.ParticipantMesure (QualificationProfession) WHERE QualificationProfession IS NOT NULL;

CREATE TABLE pcol.OperationMesure (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_OperationMesure PRIMARY KEY,
    IdMesure int NOT NULL CONSTRAINT FK_OperationMesure_Mesure REFERENCES pcol.Mesure (Id),
    TypeOperationMesure nvarchar(10) NOT NULL CONSTRAINT FK_OperationMesure_TypeOperationMesure REFERENCES pcol.TypeOperationMesure (Code),
    IdPartie int NULL CONSTRAINT FK_OperationMesure_Partie REFERENCES pcol.Partie (Id),  -- qui consigne
    IdParticipant int NULL CONSTRAINT FK_OperationMesure_Participant REFERENCES pcol.ParticipantMesure (Id),  -- qui est paye
    IdOperationLiee int NULL CONSTRAINT FK_OperationMesure_OperationLiee REFERENCES pcol.OperationMesure (Id),
    IdSecondeOperationLiee int NULL CONSTRAINT FK_OperationMesure_SecondeOperationLiee REFERENCES pcol.OperationMesure (Id),  -- la seconde demande qu'une meme consignation regle
    OpereeLe datetime2(3) NULL,
    LimiteLe datetime2(3) NULL,  -- 1 018 de ces instants portent une heure, que l'edition reprend
    MontantTtc decimal(19,4) NULL,
    MontantTva decimal(19,4) NULL,
    EstAcquittee bit NOT NULL CONSTRAINT DF_OperationMesure_EstAcquittee DEFAULT 0,
    RelanceeLe datetime2(3) NULL,
    NiveauRelance smallint NULL,
    PointeeLe datetime2(3) NULL,
    ReferencePointage nvarchar(255) NULL,
    Libelle nvarchar(255) NULL,
    NomTireur nvarchar(100) NULL,
    BanqueTireur nvarchar(100) NULL,
    NumeroTitre nvarchar(32) NULL,
    IdBanque int NULL CONSTRAINT FK_OperationMesure_Banque REFERENCES fac.Banque (Id),
    ModePaiement nvarchar(3) NULL,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_OperationMesure_IdV2 ON pcol.OperationMesure (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_OperationMesure_IdMesure ON pcol.OperationMesure (IdMesure, TypeOperationMesure);
CREATE INDEX IX_OperationMesure_TypeOperationMesure ON pcol.OperationMesure (TypeOperationMesure);
CREATE INDEX IX_OperationMesure_IdPartie ON pcol.OperationMesure (IdPartie) WHERE IdPartie IS NOT NULL;
CREATE INDEX IX_OperationMesure_IdParticipant ON pcol.OperationMesure (IdParticipant) WHERE IdParticipant IS NOT NULL;
CREATE INDEX IX_OperationMesure_IdOperationLiee ON pcol.OperationMesure (IdOperationLiee) WHERE IdOperationLiee IS NOT NULL;
CREATE INDEX IX_OperationMesure_IdSecondeOperationLiee ON pcol.OperationMesure (IdSecondeOperationLiee) WHERE IdSecondeOperationLiee IS NOT NULL;
CREATE INDEX IX_OperationMesure_IdBanque ON pcol.OperationMesure (IdBanque) WHERE IdBanque IS NOT NULL;

GO

-- Ce que le code lit : le nom a cote du role.
CREATE VIEW pcol.ExpertNomme AS
SELECT e.Id, e.Abrege, e.IdIdentite, i.IdPersonne, i.Civilite, i.Denomination, i.ComplementDenomination, e.IdAdresse, e.QualificationProfession, e.Courriel, e.Telephone, e.Fax, e.EstActif
FROM pcol.Expert AS e JOIN rcs.Identite AS i ON i.Id = e.IdIdentite;
GO
CREATE VIEW pcol.ParticipantNomme AS
SELECT p.Id, p.IdMesure, p.Ordre, p.IdExpert, p.IdIdentite, i.IdPersonne, i.Civilite, i.Denomination, i.ComplementDenomination, p.IdAdresse, p.TypeParticipant, p.QualificationProfession, p.Courriel, p.DateReponse, p.EstActif
FROM pcol.ParticipantMesure AS p JOIN rcs.Identite AS i ON i.Id = p.IdIdentite;
GO

-- ---------------------------------------------------------------------------------------------------- Ceux qui les visaient deja
-- Une base deja importee recoit les cles sans relire ses lignes, l'import suivant les rend fiables (comme PCOL-010).
IF EXISTS (SELECT 1 FROM pcol.AppelAffaire WHERE IdMesure IS NOT NULL)
    ALTER TABLE pcol.AppelAffaire WITH NOCHECK ADD CONSTRAINT FK_AppelAffaire_Mesure FOREIGN KEY (IdMesure) REFERENCES pcol.Mesure (Id);
ELSE
    ALTER TABLE pcol.AppelAffaire ADD CONSTRAINT FK_AppelAffaire_Mesure FOREIGN KEY (IdMesure) REFERENCES pcol.Mesure (Id);
IF EXISTS (SELECT 1 FROM pcol.Evenement WHERE IdMesure IS NOT NULL)
    ALTER TABLE pcol.Evenement WITH NOCHECK ADD CONSTRAINT FK_Evenement_Mesure FOREIGN KEY (IdMesure) REFERENCES pcol.Mesure (Id);
ELSE
    ALTER TABLE pcol.Evenement ADD CONSTRAINT FK_Evenement_Mesure FOREIGN KEY (IdMesure) REFERENCES pcol.Mesure (Id);
IF EXISTS (SELECT 1 FROM rcs.DemandeObjet WHERE IdMesure IS NOT NULL)
    ALTER TABLE rcs.DemandeObjet WITH NOCHECK ADD CONSTRAINT FK_DemandeObjet_Mesure FOREIGN KEY (IdMesure) REFERENCES pcol.Mesure (Id);
ELSE
    ALTER TABLE rcs.DemandeObjet ADD CONSTRAINT FK_DemandeObjet_Mesure FOREIGN KEY (IdMesure) REFERENCES pcol.Mesure (Id);
IF EXISTS (SELECT 1 FROM pcol.Evenement WHERE IdOperationMesure IS NOT NULL)
    ALTER TABLE pcol.Evenement WITH NOCHECK ADD CONSTRAINT FK_Evenement_OperationMesure FOREIGN KEY (IdOperationMesure) REFERENCES pcol.OperationMesure (Id);
ELSE
    ALTER TABLE pcol.Evenement ADD CONSTRAINT FK_Evenement_OperationMesure FOREIGN KEY (IdOperationMesure) REFERENCES pcol.OperationMesure (Id);
IF EXISTS (SELECT 1 FROM pcol.Evenement WHERE IdOperationMesureLiee IS NOT NULL)
    ALTER TABLE pcol.Evenement WITH NOCHECK ADD CONSTRAINT FK_Evenement_OperationMesureLiee FOREIGN KEY (IdOperationMesureLiee) REFERENCES pcol.OperationMesure (Id);
ELSE
    ALTER TABLE pcol.Evenement ADD CONSTRAINT FK_Evenement_OperationMesureLiee FOREIGN KEY (IdOperationMesureLiee) REFERENCES pcol.OperationMesure (Id);
