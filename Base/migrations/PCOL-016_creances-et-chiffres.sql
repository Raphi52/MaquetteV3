-- PCOL-016 : LES CREANCES, LES CHIFFRES ET LES ACTIFS D'UNE PROCEDURE (lot 22 du plan-ed72ac5b, 31/12/2026 ; docs/reconstruction/modele-v3/procedures.md).
-- apres: PCOL-015
--
--     pcol.Creance               une creance portee au passif et son creancier (CREANCE_PC et CREANCIER_PC : 155 107 creances de RIG_DEV, un creancier chacune, jamais partage)
--     pcol.CreanceRecue          une ligne du fichier d'un mandataire judiciaire, telle qu'il l'envoie (CREANCE_TRANSITOIRE) : ses noms ne sont pas ceux d'une personne connue
--     pcol.ChiffresProcedure     les chiffres d'une procedure ou d'une prevention, et pcol.AutreChiffre ses chiffres libres (CHIFFRES_PC, AUTRE_CHIFFRE)
--     pcol.ElementActif          un bien a ceder

CREATE TABLE pcol.Creance (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Creance PRIMARY KEY,
    IdProcedure int NOT NULL CONSTRAINT FK_Creance_Procedure REFERENCES pcol.ProcedureCollective (Id),
    Ordre smallint NOT NULL,
    IdIdentite int NOT NULL CONSTRAINT FK_Creance_Identite REFERENCES rcs.Identite (Id),  -- le creancier, sous le nom qu'il a declare
    IdAdresse int NULL CONSTRAINT FK_Creance_Adresse REFERENCES rcs.Adresse (Id),
    IdMandataire int NULL CONSTRAINT FK_Creance_Mandataire REFERENCES pcol.Mandataire (Id),  -- qui le represente
    ModePresentation nvarchar(3) NULL CONSTRAINT FK_Creance_ModePresentation REFERENCES pcol.ModePresentation (Code),
    ReferencesCreancier nvarchar(32) NULL,
    ReferencesMandataire nvarchar(32) NULL,
    EtatCreance nvarchar(5) NOT NULL CONSTRAINT FK_Creance_EtatCreance REFERENCES pcol.EtatCreance (Code),
    NatureCreance nvarchar(128) NULL,
    NatureAdmise nvarchar(128) NULL,
    AdmisSuperPrivilegie decimal(19,4) NULL,
    AdmisPrivilegieEchu decimal(19,4) NULL,
    AdmisPrivilegieNonEchu decimal(19,4) NULL,
    AdmisPrivilegieProvisionnel decimal(19,4) NULL,
    AdmisChirographaireEchu decimal(19,4) NULL,
    AdmisChirographaireNonEchu decimal(19,4) NULL,
    AdmisChirographaireProvisionnel decimal(19,4) NULL,
    MontantRejete decimal(19,4) NULL,
    EnvoyeeLe datetime2(3) NULL,  -- l'avis d'admission est parti
    Observations nvarchar(max) NULL,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_Creance_IdV2 ON pcol.Creance (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_Creance_IdProcedure ON pcol.Creance (IdProcedure, Ordre);
CREATE INDEX IX_Creance_IdIdentite ON pcol.Creance (IdIdentite);
CREATE INDEX IX_Creance_IdAdresse ON pcol.Creance (IdAdresse) WHERE IdAdresse IS NOT NULL;
CREATE INDEX IX_Creance_IdMandataire ON pcol.Creance (IdMandataire) WHERE IdMandataire IS NOT NULL;
CREATE INDEX IX_Creance_ModePresentation ON pcol.Creance (ModePresentation) WHERE ModePresentation IS NOT NULL;
CREATE INDEX IX_Creance_EtatCreance ON pcol.Creance (EtatCreance);

CREATE TABLE pcol.CreanceRecue (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_CreanceRecue PRIMARY KEY,
    RecueLe datetime2(3) NOT NULL,
    IntegreeLe datetime2(3) NULL,
    NomFichier nvarchar(80) NULL,
    TypeFichier nvarchar(10) NULL,
    AuteurImport nvarchar(128) NULL,
    NumeroProcedure nvarchar(10) NULL,  -- tel que le mandataire l'ecrit : il peut ne designer aucune procedure du greffe
    NomDebiteur nvarchar(100) NULL,
    CiviliteCreancier nvarchar(7) NULL,
    NomCreancier nvarchar(512) NULL,
    SirenCreancier nvarchar(9) NULL,
    LigneAdresseCreancier nvarchar(255) NULL,
    SuiteAdresseCreancier nvarchar(255) NULL,
    CodePostalCreancier nvarchar(32) NULL,
    VilleCreancier nvarchar(255) NULL,
    PaysCreancier nvarchar(3) NULL,
    IdAdresseCreancier int NULL CONSTRAINT FK_CreanceRecue_AdresseCreancier REFERENCES rcs.Adresse (Id),  -- l'adresse corrigee par le greffe
    ReferencesCreancier nvarchar(32) NULL,
    CiviliteMandataire nvarchar(7) NULL,
    NomMandataire nvarchar(512) NULL,
    LigneAdresseMandataire nvarchar(255) NULL,
    SuiteAdresseMandataire nvarchar(255) NULL,
    CodePostalMandataire nvarchar(32) NULL,
    VilleMandataire nvarchar(255) NULL,
    PaysMandataire nvarchar(3) NULL,
    IdAdresseMandataire int NULL CONSTRAINT FK_CreanceRecue_AdresseMandataire REFERENCES rcs.Adresse (Id),
    IdMandataire int NULL CONSTRAINT FK_CreanceRecue_Mandataire REFERENCES pcol.Mandataire (Id),
    ReferencesMandataire nvarchar(32) NULL,
    EtatCreance nvarchar(5) NULL CONSTRAINT FK_CreanceRecue_EtatCreance REFERENCES pcol.EtatCreance (Code),
    TotalDeclare decimal(19,4) NULL,
    DeclarePrivilegieEchu decimal(19,4) NULL,
    DeclarePrivilegieNonEchu decimal(19,4) NULL,
    DeclareChirographaireEchu decimal(19,4) NULL,
    DeclareChirographaireNonEchu decimal(19,4) NULL,
    AdmisSuperPrivilegie decimal(19,4) NULL,
    AdmisPrivilegieEchu decimal(19,4) NULL,
    AdmisPrivilegieNonEchu decimal(19,4) NULL,
    AdmisPrivilegieProvisionnel decimal(19,4) NULL,
    AdmisChirographaireEchu decimal(19,4) NULL,
    AdmisChirographaireNonEchu decimal(19,4) NULL,
    AdmisChirographaireProvisionnel decimal(19,4) NULL,
    MontantRejete decimal(19,4) NULL,
    NatureAdmise nvarchar(128) NULL,
    NaturePrivilegiee nvarchar(50) NULL,
    NatureChirographaire nvarchar(50) NULL,
    NatureProvisionnelle nvarchar(50) NULL,
    NatureNonEchue nvarchar(50) NULL,
    NatureContestation nvarchar(50) NULL,
    Article nvarchar(20) NULL,
    Observations nvarchar(1000) NULL,
    EstContestee bit NULL CONSTRAINT DF_CreanceRecue_EstContestee DEFAULT 0,
    ADefautReponse bit NULL CONSTRAINT DF_CreanceRecue_ADefautReponse DEFAULT 0,
    EstIntegreeApres bit NOT NULL CONSTRAINT DF_CreanceRecue_EstIntegreeApres DEFAULT 0,
    IdAudience int NULL CONSTRAINT FK_CreanceRecue_Audience REFERENCES pcol.Audience (Id),  -- ou la contestation est appelee
    TypeClassement nvarchar(5) NULL CONSTRAINT FK_CreanceRecue_TypeClassement REFERENCES pcol.TypeClassement (Code),
    DateConvocation date NULL,
    HeureConvocation nvarchar(20) NULL,
    LieuConvocation nvarchar(255) NULL,
    DateActe date NULL,
    NatureErreur nvarchar(100) NULL,  -- ce que le controle du fichier a releve
    ErreurIntegration nvarchar(max) NULL,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_CreanceRecue_IdV2 ON pcol.CreanceRecue (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_CreanceRecue_NumeroProcedure ON pcol.CreanceRecue (NumeroProcedure);
CREATE INDEX IX_CreanceRecue_NomFichier ON pcol.CreanceRecue (NomFichier);
CREATE INDEX IX_CreanceRecue_IdAdresseCreancier ON pcol.CreanceRecue (IdAdresseCreancier) WHERE IdAdresseCreancier IS NOT NULL;
CREATE INDEX IX_CreanceRecue_IdAdresseMandataire ON pcol.CreanceRecue (IdAdresseMandataire) WHERE IdAdresseMandataire IS NOT NULL;
CREATE INDEX IX_CreanceRecue_IdMandataire ON pcol.CreanceRecue (IdMandataire) WHERE IdMandataire IS NOT NULL;
CREATE INDEX IX_CreanceRecue_EtatCreance ON pcol.CreanceRecue (EtatCreance) WHERE EtatCreance IS NOT NULL;
CREATE INDEX IX_CreanceRecue_IdAudience ON pcol.CreanceRecue (IdAudience) WHERE IdAudience IS NOT NULL;
CREATE INDEX IX_CreanceRecue_TypeClassement ON pcol.CreanceRecue (TypeClassement) WHERE TypeClassement IS NOT NULL;

CREATE TABLE pcol.ChiffresProcedure (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_ChiffresProcedure PRIMARY KEY,
    IdProcedure int NULL CONSTRAINT FK_ChiffresProcedure_Procedure REFERENCES pcol.ProcedureCollective (Id),
    IdPrevention int NULL CONSTRAINT FK_ChiffresProcedure_Prevention REFERENCES pcol.Prevention (Id),
    SalariesOuverture int NULL,
    SalariesPlan int NULL,
    ChiffreAffaires decimal(19,4) NULL,
    Monnaie nvarchar(3) NULL CONSTRAINT FK_ChiffresProcedure_Monnaie REFERENCES ref.Monnaie (Code),
    ActifDeclare decimal(19,4) NULL,
    ActifVerifie decimal(19,4) NULL,
    DeclareChirographaire decimal(19,4) NULL,
    DeclarePrivilegie decimal(19,4) NULL,
    DeclareSuperPrivilegie decimal(19,4) NULL,
    DeclareTotal decimal(19,4) NULL,
    VerifieChirographaire decimal(19,4) NULL,
    VerifiePrivilegie decimal(19,4) NULL,
    VerifieSuperPrivilegie decimal(19,4) NULL,
    VerifieTotal decimal(19,4) NULL,
    AgeEntreprise smallint NULL,
    AvecPoursuiteActivite bit NOT NULL CONSTRAINT DF_ChiffresProcedure_AvecPoursuiteActivite DEFAULT 0,
    AvecComiteEntreprise bit NOT NULL CONSTRAINT DF_ChiffresProcedure_AvecComiteEntreprise DEFAULT 0,
    AvecDeleguesPersonnel bit NOT NULL CONSTRAINT DF_ChiffresProcedure_AvecDeleguesPersonnel DEFAULT 0,
    AvecDemandeLiquidation bit NOT NULL CONSTRAINT DF_ChiffresProcedure_AvecDemandeLiquidation DEFAULT 0,
    AvecComiteCreanciers bit NOT NULL CONSTRAINT DF_ChiffresProcedure_AvecComiteCreanciers DEFAULT 0,
    NombreCreances int NULL,
    IdV2 int NULL,
    CONSTRAINT CK_ChiffresProcedure_Porteur CHECK (IdProcedure IS NOT NULL AND IdPrevention IS NULL OR IdProcedure IS NULL AND IdPrevention IS NOT NULL)
);
CREATE UNIQUE INDEX UX_ChiffresProcedure_IdV2 ON pcol.ChiffresProcedure (IdV2) WHERE IdV2 IS NOT NULL;
CREATE UNIQUE INDEX UX_ChiffresProcedure_IdProcedure ON pcol.ChiffresProcedure (IdProcedure) WHERE IdProcedure IS NOT NULL;
CREATE UNIQUE INDEX UX_ChiffresProcedure_IdPrevention ON pcol.ChiffresProcedure (IdPrevention) WHERE IdPrevention IS NOT NULL;
CREATE INDEX IX_ChiffresProcedure_Monnaie ON pcol.ChiffresProcedure (Monnaie) WHERE Monnaie IS NOT NULL;

CREATE TABLE pcol.AutreChiffre (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_AutreChiffre PRIMARY KEY,
    IdChiffresProcedure int NOT NULL CONSTRAINT FK_AutreChiffre_ChiffresProcedure REFERENCES pcol.ChiffresProcedure (Id),
    Ordre smallint NOT NULL,
    TypeChiffre nvarchar(10) NOT NULL CONSTRAINT FK_AutreChiffre_TypeChiffre REFERENCES pcol.TypeChiffre (Code),
    EstLogiqueExercice bit NOT NULL CONSTRAINT DF_AutreChiffre_EstLogiqueExercice DEFAULT 0,
    DateChiffre date NULL,
    Duree nvarchar(2) NULL,
    Nombre decimal(19,4) NULL,
    Monnaie nvarchar(3) NULL CONSTRAINT FK_AutreChiffre_Monnaie REFERENCES ref.Monnaie (Code),
    EstHorsTaxe bit NULL CONSTRAINT DF_AutreChiffre_EstHorsTaxe DEFAULT 0,
    Montant decimal(19,4) NULL,
    MontantAnterieur decimal(19,4) NULL,
    FonctionOrgane nvarchar(5) NULL CONSTRAINT FK_AutreChiffre_FonctionOrgane REFERENCES pcol.FonctionOrgane (Code),
    AbregeOrgane nvarchar(16) NULL,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_AutreChiffre_IdV2 ON pcol.AutreChiffre (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_AutreChiffre_IdChiffresProcedure ON pcol.AutreChiffre (IdChiffresProcedure, Ordre);
CREATE INDEX IX_AutreChiffre_TypeChiffre ON pcol.AutreChiffre (TypeChiffre);
CREATE INDEX IX_AutreChiffre_Monnaie ON pcol.AutreChiffre (Monnaie) WHERE Monnaie IS NOT NULL;
CREATE INDEX IX_AutreChiffre_FonctionOrgane ON pcol.AutreChiffre (FonctionOrgane) WHERE FonctionOrgane IS NOT NULL;

CREATE TABLE pcol.ElementActif (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_ElementActif PRIMARY KEY,
    IdProcedure int NOT NULL CONSTRAINT FK_ElementActif_Procedure REFERENCES pcol.ProcedureCollective (Id),
    Ordre smallint NOT NULL,
    EstAReprendre bit NOT NULL CONSTRAINT DF_ElementActif_EstAReprendre DEFAULT 0,
    Monnaie nvarchar(3) NULL CONSTRAINT FK_ElementActif_Monnaie REFERENCES ref.Monnaie (Code),
    DateLimite date NULL,
    DateDecision date NULL,
    EstCede bit NOT NULL CONSTRAINT DF_ElementActif_EstCede DEFAULT 0,
    Cessionnaire nvarchar(125) NULL,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_ElementActif_IdV2 ON pcol.ElementActif (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_ElementActif_IdProcedure ON pcol.ElementActif (IdProcedure, Ordre);
CREATE INDEX IX_ElementActif_Monnaie ON pcol.ElementActif (Monnaie) WHERE Monnaie IS NOT NULL;

GO

-- Ce que le code lit : le nom du creancier a cote de sa creance.
CREATE VIEW pcol.CreanceNommee AS
SELECT c.Id, c.IdProcedure, c.Ordre, c.IdIdentite, i.IdPersonne, i.Civilite, i.Denomination, i.SirenDeclare AS Siren, c.IdAdresse, c.IdMandataire, c.ModePresentation, c.ReferencesCreancier, c.ReferencesMandataire,
       c.EtatCreance, c.NatureCreance, c.NatureAdmise, c.AdmisSuperPrivilegie, c.AdmisPrivilegieEchu, c.AdmisPrivilegieNonEchu, c.AdmisPrivilegieProvisionnel, c.AdmisChirographaireEchu,
       c.AdmisChirographaireNonEchu, c.AdmisChirographaireProvisionnel, c.MontantRejete, c.EnvoyeeLe, c.Observations
FROM pcol.Creance AS c JOIN rcs.Identite AS i ON i.Id = c.IdIdentite;
GO

-- ---------------------------------------------------------------------------------------------------- Ceux qui les visaient deja
-- Une base deja importee recoit les cles sans relire ses lignes, l'import suivant les rend fiables (comme PCOL-010).
IF EXISTS (SELECT 1 FROM pcol.Instance WHERE IdCreance IS NOT NULL)
    ALTER TABLE pcol.Instance WITH NOCHECK ADD CONSTRAINT FK_Instance_Creance FOREIGN KEY (IdCreance) REFERENCES pcol.Creance (Id);
ELSE
    ALTER TABLE pcol.Instance ADD CONSTRAINT FK_Instance_Creance FOREIGN KEY (IdCreance) REFERENCES pcol.Creance (Id);
IF EXISTS (SELECT 1 FROM pcol.Instance WHERE IdCreanceTransitoire IS NOT NULL)
    ALTER TABLE pcol.Instance WITH NOCHECK ADD CONSTRAINT FK_Instance_CreanceTransitoire FOREIGN KEY (IdCreanceTransitoire) REFERENCES pcol.CreanceRecue (Id);
ELSE
    ALTER TABLE pcol.Instance ADD CONSTRAINT FK_Instance_CreanceTransitoire FOREIGN KEY (IdCreanceTransitoire) REFERENCES pcol.CreanceRecue (Id);
