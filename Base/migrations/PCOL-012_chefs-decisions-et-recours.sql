-- PCOL-012 : CE QU'ON DEMANDE, CE QUI EST DECIDE, ET LES RECOURS (lot 31 du plan-ed72ac5b, 31/12/2026 ; docs/reconstruction/modele-v3/instances.md § 6).
-- apres: PCOL-010, PCOL-011, PCOL-005, RCS-014, REF-132
--
--     pcol.ChefDemande           ce qu'une partie demande : une somme, une mesure, un delai (CHEF_DEMANDE)
--     pcol.ChefDecision          ce que le tribunal repond a ce chef (CHEF_DECISION)
--     pcol.Decision              une decision rendue ou attendue (DECISION_JUDICIAIRE)
--     pcol.Annotation            ce qui est ecrit en marge de sa minute (ANNOTATION)
--     pcol.DestinataireDecision  un destinataire ajoute a la main, son adresse figee (DESTINATAIRE_DIVERS)
--     pcol.VoieRecours           un recours contre elle (VOIE_RECOURS)

CREATE TABLE pcol.ChefDemande (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_ChefDemande PRIMARY KEY,
    IdInstance int NOT NULL CONSTRAINT FK_ChefDemande_Instance REFERENCES pcol.Instance (Id),
    NumeroOrdre smallint NOT NULL,
    TypeChef nvarchar(10) NOT NULL CONSTRAINT FK_ChefDemande_TypeChef REFERENCES pcol.TypeChef (Code),
    Montant decimal(19, 4) NULL,                -- en euros
    MontantSecond decimal(19, 4) NULL,          -- la seconde somme d'un texte qui en porte deux
    DateDebut date NULL,                        -- depuis quand : les interets, ou l'exercice dont on demande a reporter l'assemblee
    DateFin date NULL,                          -- jusqu'a quand
    TypeInteret nvarchar(5) NULL,
    TauxInteret decimal(5, 2) NULL,
    Precisions nvarchar(1000) NULL,             -- ce que l'agent a ajoute, repris dans le texte
    TexteDemande nvarchar(max) NULL,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_ChefDemande_IdV2 ON pcol.ChefDemande (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_ChefDemande_IdInstance ON pcol.ChefDemande (IdInstance, NumeroOrdre);
CREATE INDEX IX_ChefDemande_TypeChef ON pcol.ChefDemande (TypeChef);

CREATE TABLE pcol.ChefDecision (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_ChefDecision PRIMARY KEY,
    IdChefDemande int NOT NULL CONSTRAINT FK_ChefDecision_ChefDemande REFERENCES pcol.ChefDemande (Id),
    SensDecision nvarchar(5) NULL CONSTRAINT FK_ChefDecision_SensDecision REFERENCES pcol.SensDecision (Code),
    Montant decimal(19, 4) NULL,                -- en euros
    DateDebut date NULL,
    DateFin date NULL,
    TypeInteret nvarchar(5) NULL,
    TauxInteret decimal(5, 2) NULL,
    Precisions nvarchar(1000) NULL,
    TexteMotif nvarchar(max) NULL,
    TexteDispositif nvarchar(max) NULL,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_ChefDecision_IdV2 ON pcol.ChefDecision (IdV2) WHERE IdV2 IS NOT NULL;
CREATE UNIQUE INDEX UX_ChefDecision_IdChefDemande ON pcol.ChefDecision (IdChefDemande); -- une reponse par chef
CREATE INDEX IX_ChefDecision_SensDecision ON pcol.ChefDecision (SensDecision);

CREATE TABLE pcol.Decision (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Decision PRIMARY KEY,
    NumeroSource nvarchar(36) NULL,             -- ce que cite une edition ou un partenaire
    IdInstance int NOT NULL CONSTRAINT FK_Decision_Instance REFERENCES pcol.Instance (Id),
    NumeroOrdre smallint NOT NULL,
    NumeroRepertoire nvarchar(10) NULL,         -- la minute ; un numero resservait d'une serie a l'autre avant les annees 2000 : il n'est pas unique
    TypeDecision nvarchar(10) NULL CONSTRAINT FK_Decision_TypeDecision REFERENCES pcol.TypeDecision (Code),
    Categorie nvarchar(1) NOT NULL CONSTRAINT CK_Decision_Categorie CHECK (Categorie IN (N'I', N'O', N'X')), -- O : une ordonnance de la redaction en masse ; X : la cloture sans date des procedures reprises
    DatePrevue date NULL,
    DateDecision date NULL,                     -- vide : pas encore rendue
    IdAppelDelibere int NULL CONSTRAINT FK_Decision_AppelDelibere REFERENCES pcol.AppelAffaire (Id),  -- l'audience ou l'affaire est mise en delibere
    IdAppelPrononce int NULL CONSTRAINT FK_Decision_AppelPrononce REFERENCES pcol.AppelAffaire (Id),  -- celle ou la decision est prononcee
    IdJuge int NULL CONSTRAINT FK_Decision_Magistrat REFERENCES pcol.Magistrat (Id),
    IdGreffierAssermente int NULL CONSTRAINT FK_Decision_GreffierAssermente REFERENCES ref.GreffierAssermente (Id),
    SensDecision nvarchar(5) NULL CONSTRAINT FK_Decision_SensDecision REFERENCES pcol.SensDecision (Code),
    AvantDireDroit nvarchar(1) NULL CONSTRAINT FK_Decision_AvantDireDroit REFERENCES pcol.AvantDireDroit (Code),
    Contradictoire nvarchar(1) NULL CONSTRAINT FK_Decision_Contradictoire REFERENCES pcol.Contradictoire (Code),
    Ressort nvarchar(1) NULL CONSTRAINT CK_Decision_Ressort CHECK (Ressort IN (N'0', N'1', N'2')), -- comme pcol.TypeDecision
    ExecutionProvisoire nvarchar(1) NOT NULL CONSTRAINT DF_Decision_ExecutionProvisoire DEFAULT N'0' CONSTRAINT FK_Decision_ExecutionProvisoire REFERENCES pcol.ExecutionProvisoire (Code),
    EstPublique bit NOT NULL CONSTRAINT DF_Decision_EstPublique DEFAULT 0,
    EstDebatPublic bit NOT NULL CONSTRAINT DF_Decision_EstDebatPublic DEFAULT 0,
    EtatRedaction nvarchar(1) NOT NULL CONSTRAINT DF_Decision_EtatRedaction DEFAULT N'0' CONSTRAINT CK_Decision_EtatRedaction CHECK (EtatRedaction IN (N'0', N'1', N'2', N'3', N'4', N'5')),
    EtatStabilite nvarchar(1) NOT NULL CONSTRAINT DF_Decision_EtatStabilite DEFAULT N'0' CONSTRAINT CK_Decision_EtatStabilite CHECK (EtatStabilite IN (N'0', N'1', N'2', N'3')),
    EtatDiffusion nvarchar(1) NOT NULL CONSTRAINT DF_Decision_EtatDiffusion DEFAULT N'0' CONSTRAINT CK_Decision_EtatDiffusion CHECK (EtatDiffusion IN (N'0', N'1', N'2', N'3', N'4', N'5')),
    Localisation nvarchar(16) NULL,             -- ou est la minute
    NombreCopies int NULL,                      -- celles que la facture de l'intervenant compte
    ACopieExecutoireDemandeur bit NOT NULL CONSTRAINT DF_Decision_ACopieExecutoireDemandeur DEFAULT 0,
    APieceNumerisee bit NOT NULL CONSTRAINT DF_Decision_APieceNumerisee DEFAULT 0, -- la piece attendue, connue avant d'etre numerisee ; une fois la, elle est dans doc.Piece
    NaturePiece nvarchar(50) NULL,
    TypeDeposant nvarchar(50) NULL,
    IdDeposant int NULL,                        -- la ligne que TypeDeposant dit (juge, mandataire judiciaire...)
    NomDeposant nvarchar(100) NULL,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_Decision_IdV2 ON pcol.Decision (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_Decision_IdInstance ON pcol.Decision (IdInstance, NumeroOrdre) INCLUDE (TypeDecision, DateDecision, DatePrevue);
CREATE INDEX IX_Decision_NumeroSource ON pcol.Decision (NumeroSource) WHERE NumeroSource IS NOT NULL;
CREATE INDEX IX_Decision_NumeroRepertoire ON pcol.Decision (NumeroRepertoire) WHERE NumeroRepertoire IS NOT NULL;
CREATE INDEX IX_Decision_DateDecision ON pcol.Decision (DateDecision) INCLUDE (IdInstance, TypeDecision);
CREATE INDEX IX_Decision_TypeDecision ON pcol.Decision (TypeDecision);
CREATE INDEX IX_Decision_IdAppelDelibere ON pcol.Decision (IdAppelDelibere) WHERE IdAppelDelibere IS NOT NULL;
CREATE INDEX IX_Decision_IdAppelPrononce ON pcol.Decision (IdAppelPrononce) WHERE IdAppelPrononce IS NOT NULL;
CREATE INDEX IX_Decision_IdJuge ON pcol.Decision (IdJuge) WHERE IdJuge IS NOT NULL;
CREATE INDEX IX_Decision_IdGreffierAssermente ON pcol.Decision (IdGreffierAssermente) WHERE IdGreffierAssermente IS NOT NULL;
CREATE INDEX IX_Decision_SensDecision ON pcol.Decision (SensDecision) WHERE SensDecision IS NOT NULL;
CREATE INDEX IX_Decision_AvantDireDroit ON pcol.Decision (AvantDireDroit);
CREATE INDEX IX_Decision_Contradictoire ON pcol.Decision (Contradictoire);
CREATE INDEX IX_Decision_ExecutionProvisoire ON pcol.Decision (ExecutionProvisoire);

CREATE TABLE pcol.Annotation (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Annotation PRIMARY KEY,
    IdDecision int NOT NULL CONSTRAINT FK_Annotation_Decision REFERENCES pcol.Decision (Id),
    AnnoteeLe datetime2(3) NOT NULL,            -- l'heure range deux annotations du meme jour
    Nature nvarchar(1) NOT NULL CONSTRAINT CK_Annotation_Nature CHECK (Nature IN (N'E', N'U')), -- E : a qui la copie executoire est partie ; U : une annotation libre
    Texte nvarchar(max) NOT NULL,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_Annotation_IdV2 ON pcol.Annotation (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_Annotation_IdDecision ON pcol.Annotation (IdDecision, AnnoteeLe);

CREATE TABLE pcol.DestinataireDecision (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_DestinataireDecision PRIMARY KEY,
    IdDecision int NOT NULL CONSTRAINT FK_DestinataireDecision_Decision REFERENCES pcol.Decision (Id),
    Nature nvarchar(20) NULL,                   -- ce qu'il est a l'affaire (representant des salaries, comptable public...)
    Designation nvarchar(255) NULL,
    BlocAdresse nvarchar(max) NULL,
    PresenceJugement nvarchar(5) NULL,          -- l'exemplaire qu'il recoit
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_DestinataireDecision_IdV2 ON pcol.DestinataireDecision (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_DestinataireDecision_IdDecision ON pcol.DestinataireDecision (IdDecision);

CREATE TABLE pcol.VoieRecours (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_VoieRecours PRIMARY KEY,
    NumeroSource nvarchar(36) NULL,             -- ce qu'un evenement de la procedure nomme (pcol.Evenement.NumeroSourceRecours)
    IdDecision int NOT NULL CONSTRAINT FK_VoieRecours_Decision REFERENCES pcol.Decision (Id),
    NumeroOrdre smallint NOT NULL,
    TypeRecours nvarchar(5) NOT NULL CONSTRAINT FK_VoieRecours_TypeRecours REFERENCES pcol.TypeRecours (Code),
    TypeActeProcedure nvarchar(3) NULL CONSTRAINT FK_VoieRecours_TypeActeProcedure REFERENCES pcol.TypeActeProcedure (Code),
    DateActe date NULL,
    AuteurActe nvarchar(35) NULL,
    TexteActe nvarchar(255) NULL,
    QualiteJuridiction nvarchar(3) NULL,        -- comme pcol.Instance
    Juridiction nvarchar(10) NULL CONSTRAINT FK_VoieRecours_Juridiction REFERENCES ref.Juridiction (Code), -- celle qui en est saisie
    DateReception date NULL,
    DateEnvoi date NULL,
    DateDecision date NULL,
    SensDecision nvarchar(5) NULL CONSTRAINT FK_VoieRecours_SensDecision REFERENCES pcol.SensDecision (Code),
    TexteRecours nvarchar(max) NULL,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_VoieRecours_IdV2 ON pcol.VoieRecours (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_VoieRecours_IdDecision ON pcol.VoieRecours (IdDecision, NumeroOrdre);
CREATE INDEX IX_VoieRecours_NumeroSource ON pcol.VoieRecours (NumeroSource) WHERE NumeroSource IS NOT NULL;
CREATE INDEX IX_VoieRecours_TypeRecours ON pcol.VoieRecours (TypeRecours);
CREATE INDEX IX_VoieRecours_TypeActeProcedure ON pcol.VoieRecours (TypeActeProcedure) WHERE TypeActeProcedure IS NOT NULL;
CREATE INDEX IX_VoieRecours_Juridiction ON pcol.VoieRecours (Juridiction) WHERE Juridiction IS NOT NULL;
CREATE INDEX IX_VoieRecours_SensDecision ON pcol.VoieRecours (SensDecision) WHERE SensDecision IS NOT NULL;
GO

-- ---------------------------------------------------------------------------------------------------- Ceux qui attendaient la decision
-- Une base deja importee recoit les cles sans relire ses lignes, l'import suivant les rend fiables (comme PCOL-009).
IF EXISTS (SELECT 1 FROM pcol.ChangementJuge WHERE IdDecision IS NOT NULL)
    ALTER TABLE pcol.ChangementJuge WITH NOCHECK ADD CONSTRAINT FK_ChangementJuge_Decision FOREIGN KEY (IdDecision) REFERENCES pcol.Decision (Id);
ELSE
    ALTER TABLE pcol.ChangementJuge ADD CONSTRAINT FK_ChangementJuge_Decision FOREIGN KEY (IdDecision) REFERENCES pcol.Decision (Id);
IF EXISTS (SELECT 1 FROM rcs.DemandeObjet WHERE IdDecision IS NOT NULL)
    ALTER TABLE rcs.DemandeObjet WITH NOCHECK ADD CONSTRAINT FK_DemandeObjet_Decision FOREIGN KEY (IdDecision) REFERENCES pcol.Decision (Id);
ELSE
    ALTER TABLE rcs.DemandeObjet ADD CONSTRAINT FK_DemandeObjet_Decision FOREIGN KEY (IdDecision) REFERENCES pcol.Decision (Id);
