-- PCOL-015 : LES PREVENTIONS, ET CE QUI ENTOURE UNE INSTANCE (lot 22 du plan-ed72ac5b, 31/12/2026 ; docs/reconstruction/modele-v3/procedures.md).
-- apres: PCOL-014
--
--     pcol.Prevention            un mandat ad hoc, une conciliation ou une prevention : CONFIDENTIELLE (code de commerce, art. L. 611-15), ses droits de lecture sont ceux du code
--     pcol.EtapeCalendrier       une date du calendrier de procedure d'une instance ; pcol.ModeleCalendrier : les etapes que propose un calendrier type
--     pcol.InstanceMagistrat     un juge charge de l'instance
--     pcol.DossierJudiciaire     les instances que le greffe range ensemble
--     pcol.Occultation           ce qui se masque dans une decision diffusee ; pcol.MotOcculte : ses mots

-- Le meme objet qu'une procedure collective a son ouverture : le debiteur est un dossier du registre, inscrit ou non, sous le nom et l'adresse de la date.
CREATE TABLE pcol.Prevention (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Prevention PRIMARY KEY,
    NumeroPrevention nvarchar(10) NOT NULL,  -- « 2023PV0021 »
    TypePrevention nvarchar(5) NOT NULL CONSTRAINT FK_Prevention_TypePrevention REFERENCES pcol.TypePrevention (Code),
    IdDossier int NULL CONSTRAINT FK_Prevention_Dossier REFERENCES rcs.Dossier (Id),  -- le debiteur, inscrit ou non
    IdIdentite int NOT NULL CONSTRAINT FK_Prevention_Identite REFERENCES rcs.Identite (Id),  -- son nom a l'ouverture
    IdAdresse int NULL CONSTRAINT FK_Prevention_Adresse REFERENCES rcs.Adresse (Id),
    IdClient int NULL,  -- le compte ouvert : rec.Client, jusqu'a fac.Client
    IdPayeur int NULL,  -- v2.PAYEUR, jusqu'a fac.Payeur
    IdPreventionJointe int NULL CONSTRAINT FK_Prevention_PreventionJointe REFERENCES pcol.Prevention (Id),
    LienProcedure nvarchar(3) NULL CONSTRAINT FK_Prevention_LienProcedure REFERENCES pcol.LienProcedure (Code),  -- son lien avec la prevention principale
    NomAffaire nvarchar(250) NOT NULL,
    TypeActeProcedure nvarchar(3) NULL CONSTRAINT FK_Prevention_TypeActeProcedure REFERENCES pcol.TypeActeProcedure (Code),  -- l'acte qui a saisi le tribunal
    DateActe date NULL,
    DateOuverture date NULL,
    DateCessationPaiements date NULL,
    Solution nvarchar(5) NULL CONSTRAINT FK_Prevention_Solution REFERENCES pcol.Solution (Code),
    DateSolution date NULL,
    SecondeSolution nvarchar(5) NULL CONSTRAINT FK_Prevention_SecondeSolution REFERENCES pcol.Solution (Code),
    DateSecondeSolution date NULL,
    MotifCloture nvarchar(5) NULL CONSTRAINT FK_Prevention_MotifCloture REFERENCES pcol.MotifCloture (Code),
    DateCloture date NULL,
    CategorieJuridique nvarchar(5) NULL CONSTRAINT FK_Prevention_CategorieJuridique REFERENCES ref.CategorieJuridique (Code),
    NombreEtablissements int NULL,
    EstInscriteMetiers bit NOT NULL CONSTRAINT DF_Prevention_EstInscriteMetiers DEFAULT 0,  -- au repertoire des metiers
    NumeroMetiers nvarchar(10) NULL,
    DepartementMetiers nvarchar(3) NULL,
    DependanceMetiers nvarchar(30) NULL,
    EstTae bit NOT NULL CONSTRAINT DF_Prevention_EstTae DEFAULT 0,  -- competence du tribunal des activites economiques
    EstEnvoyeeExperian bit NOT NULL CONSTRAINT DF_Prevention_EstEnvoyeeExperian DEFAULT 0,  -- le suivi de l'envoi reste ici jusqu'a edi.Transmission (lot 24)
    EnvoyeeExperianLe datetime2(3) NULL,
    NumeroSource nvarchar(36) NULL,  -- ce que cite une edition
    ModifieeLe datetime2(3) NOT NULL CONSTRAINT DF_Prevention_ModifieeLe DEFAULT SYSDATETIME(),
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_Prevention_IdV2 ON pcol.Prevention (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_Prevention_NumeroPrevention ON pcol.Prevention (NumeroPrevention);
CREATE INDEX IX_Prevention_IdClient ON pcol.Prevention (IdClient) WHERE IdClient IS NOT NULL;
CREATE INDEX IX_Prevention_NumeroSource ON pcol.Prevention (NumeroSource) WHERE NumeroSource IS NOT NULL;
CREATE INDEX IX_Prevention_TypePrevention ON pcol.Prevention (TypePrevention);
CREATE INDEX IX_Prevention_IdDossier ON pcol.Prevention (IdDossier) WHERE IdDossier IS NOT NULL;
CREATE INDEX IX_Prevention_IdIdentite ON pcol.Prevention (IdIdentite);
CREATE INDEX IX_Prevention_IdAdresse ON pcol.Prevention (IdAdresse) WHERE IdAdresse IS NOT NULL;
CREATE INDEX IX_Prevention_IdPreventionJointe ON pcol.Prevention (IdPreventionJointe) WHERE IdPreventionJointe IS NOT NULL;
CREATE INDEX IX_Prevention_LienProcedure ON pcol.Prevention (LienProcedure) WHERE LienProcedure IS NOT NULL;
CREATE INDEX IX_Prevention_TypeActeProcedure ON pcol.Prevention (TypeActeProcedure) WHERE TypeActeProcedure IS NOT NULL;
CREATE INDEX IX_Prevention_Solution ON pcol.Prevention (Solution) WHERE Solution IS NOT NULL;
CREATE INDEX IX_Prevention_SecondeSolution ON pcol.Prevention (SecondeSolution) WHERE SecondeSolution IS NOT NULL;
CREATE INDEX IX_Prevention_MotifCloture ON pcol.Prevention (MotifCloture) WHERE MotifCloture IS NOT NULL;
CREATE INDEX IX_Prevention_CategorieJuridique ON pcol.Prevention (CategorieJuridique) WHERE CategorieJuridique IS NOT NULL;

CREATE TABLE pcol.EtapeCalendrier (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_EtapeCalendrier PRIMARY KEY,
    IdInstance int NOT NULL CONSTRAINT FK_EtapeCalendrier_Instance REFERENCES pcol.Instance (Id),
    Ordre smallint NOT NULL,
    TypeEtapeCalendrier nvarchar(10) NULL CONSTRAINT FK_EtapeCalendrier_TypeEtapeCalendrier REFERENCES pcol.TypeEtapeCalendrier (Code),
    DateEtape date NOT NULL,
    Libelle nvarchar(500) NULL,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_EtapeCalendrier_IdV2 ON pcol.EtapeCalendrier (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_EtapeCalendrier_IdInstance ON pcol.EtapeCalendrier (IdInstance, Ordre);
CREATE INDEX IX_EtapeCalendrier_TypeEtapeCalendrier ON pcol.EtapeCalendrier (TypeEtapeCalendrier) WHERE TypeEtapeCalendrier IS NOT NULL;

CREATE TABLE pcol.ModeleCalendrier (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_ModeleCalendrier PRIMARY KEY,
    Calendrier nvarchar(5) NOT NULL CONSTRAINT FK_ModeleCalendrier_Calendrier REFERENCES ref.Calendrier (Code),
    NumeroEtape int NOT NULL,
    TypeEtapeCalendrier nvarchar(10) NOT NULL CONSTRAINT FK_ModeleCalendrier_TypeEtapeCalendrier REFERENCES pcol.TypeEtapeCalendrier (Code),
    Delai int NOT NULL,  -- en jours, depuis l'etape d'avant
    TypeClassement nvarchar(5) NULL CONSTRAINT FK_ModeleCalendrier_TypeClassement REFERENCES pcol.TypeClassement (Code),
    TypeEvenement nvarchar(10) NULL CONSTRAINT FK_ModeleCalendrier_TypeEvenement REFERENCES pcol.TypeEvenement (Code),
    Chambre nvarchar(5) NULL CONSTRAINT FK_ModeleCalendrier_Chambre REFERENCES pcol.Chambre (Code),
    Section nvarchar(10) NULL CONSTRAINT FK_ModeleCalendrier_Section REFERENCES pcol.Section (Code),
    JoursRechercheAudience int NULL,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_ModeleCalendrier_IdV2 ON pcol.ModeleCalendrier (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_ModeleCalendrier_Calendrier ON pcol.ModeleCalendrier (Calendrier, NumeroEtape);
CREATE INDEX IX_ModeleCalendrier_TypeEtapeCalendrier ON pcol.ModeleCalendrier (TypeEtapeCalendrier);
CREATE INDEX IX_ModeleCalendrier_TypeClassement ON pcol.ModeleCalendrier (TypeClassement) WHERE TypeClassement IS NOT NULL;
CREATE INDEX IX_ModeleCalendrier_TypeEvenement ON pcol.ModeleCalendrier (TypeEvenement) WHERE TypeEvenement IS NOT NULL;
CREATE INDEX IX_ModeleCalendrier_Chambre ON pcol.ModeleCalendrier (Chambre) WHERE Chambre IS NOT NULL;
CREATE INDEX IX_ModeleCalendrier_Section ON pcol.ModeleCalendrier (Section) WHERE Section IS NOT NULL;

CREATE TABLE pcol.InstanceMagistrat (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_InstanceMagistrat PRIMARY KEY,
    IdInstance int NOT NULL CONSTRAINT FK_InstanceMagistrat_Instance REFERENCES pcol.Instance (Id),
    IdJuge int NOT NULL CONSTRAINT FK_InstanceMagistrat_Magistrat REFERENCES pcol.Magistrat (Id),
    Qualite nvarchar(16) NOT NULL,  -- PRINC, INTCOMP, MARD... : ce que RIG v2 y ecrit
    Ordre int NOT NULL,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_InstanceMagistrat_IdV2 ON pcol.InstanceMagistrat (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_InstanceMagistrat_IdInstance ON pcol.InstanceMagistrat (IdInstance, Ordre);
CREATE INDEX IX_InstanceMagistrat_IdJuge ON pcol.InstanceMagistrat (IdJuge);

CREATE TABLE pcol.DossierJudiciaire (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_DossierJudiciaire PRIMARY KEY,
    Numero nvarchar(11) NOT NULL,
    Nom nvarchar(max) NOT NULL,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_DossierJudiciaire_IdV2 ON pcol.DossierJudiciaire (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_DossierJudiciaire_Numero ON pcol.DossierJudiciaire (Numero);

CREATE TABLE pcol.Occultation (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Occultation PRIMARY KEY,
    IdDecision int NOT NULL CONSTRAINT FK_Occultation_Decision REFERENCES pcol.Decision (Id),
    AInteretParticulier bit NOT NULL CONSTRAINT DF_Occultation_AInteretParticulier DEFAULT 0,
    OcculterPersonnesMorales bit NOT NULL CONSTRAINT DF_Occultation_OcculterPersonnesMorales DEFAULT 0,
    OcculterPersonnesPhysiques bit NOT NULL CONSTRAINT DF_Occultation_OcculterPersonnesPhysiques DEFAULT 0,
    OcculterAdresses bit NOT NULL CONSTRAINT DF_Occultation_OcculterAdresses DEFAULT 0,
    OcculterDatesCiviles bit NOT NULL CONSTRAINT DF_Occultation_OcculterDatesCiviles DEFAULT 0,
    OcculterPlaques bit NOT NULL CONSTRAINT DF_Occultation_OcculterPlaques DEFAULT 0,
    OcculterCadastre bit NOT NULL CONSTRAINT DF_Occultation_OcculterCadastre DEFAULT 0,
    OcculterIdentifiants bit NOT NULL CONSTRAINT DF_Occultation_OcculterIdentifiants DEFAULT 0,
    OcculterCoordonnees bit NOT NULL CONSTRAINT DF_Occultation_OcculterCoordonnees DEFAULT 0,
    OcculterMagistrats bit NOT NULL CONSTRAINT DF_Occultation_OcculterMagistrats DEFAULT 0,
    OcculterMotifs bit NOT NULL CONSTRAINT DF_Occultation_OcculterMotifs DEFAULT 0,
    OcculterSecretAffaires bit NOT NULL CONSTRAINT DF_Occultation_OcculterSecretAffaires DEFAULT 0,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_Occultation_IdV2 ON pcol.Occultation (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_Occultation_IdDecision ON pcol.Occultation (IdDecision);

CREATE TABLE pcol.MotOcculte (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_MotOcculte PRIMARY KEY,
    IdOccultation int NOT NULL CONSTRAINT FK_MotOcculte_Occultation REFERENCES pcol.Occultation (Id),
    Mot nvarchar(max) NOT NULL,
    AMasquer bit NOT NULL CONSTRAINT DF_MotOcculte_AMasquer DEFAULT 0,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_MotOcculte_IdV2 ON pcol.MotOcculte (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_MotOcculte_IdOccultation ON pcol.MotOcculte (IdOccultation);

GO

-- ---------------------------------------------------------------------------------------------------- Ceux qui les visaient deja
-- Une base deja importee recoit les cles sans relire ses lignes, l'import suivant les rend fiables (comme PCOL-010).
IF EXISTS (SELECT 1 FROM pcol.Instance WHERE IdPrevention IS NOT NULL)
    ALTER TABLE pcol.Instance WITH NOCHECK ADD CONSTRAINT FK_Instance_Prevention FOREIGN KEY (IdPrevention) REFERENCES pcol.Prevention (Id);
ELSE
    ALTER TABLE pcol.Instance ADD CONSTRAINT FK_Instance_Prevention FOREIGN KEY (IdPrevention) REFERENCES pcol.Prevention (Id);
IF EXISTS (SELECT 1 FROM pcol.Evenement WHERE IdPrevention IS NOT NULL)
    ALTER TABLE pcol.Evenement WITH NOCHECK ADD CONSTRAINT FK_Evenement_Prevention FOREIGN KEY (IdPrevention) REFERENCES pcol.Prevention (Id);
ELSE
    ALTER TABLE pcol.Evenement ADD CONSTRAINT FK_Evenement_Prevention FOREIGN KEY (IdPrevention) REFERENCES pcol.Prevention (Id);
IF EXISTS (SELECT 1 FROM pcol.OrganeProcedure WHERE IdPrevention IS NOT NULL)
    ALTER TABLE pcol.OrganeProcedure WITH NOCHECK ADD CONSTRAINT FK_OrganeProcedure_Prevention FOREIGN KEY (IdPrevention) REFERENCES pcol.Prevention (Id);
ELSE
    ALTER TABLE pcol.OrganeProcedure ADD CONSTRAINT FK_OrganeProcedure_Prevention FOREIGN KEY (IdPrevention) REFERENCES pcol.Prevention (Id);
IF EXISTS (SELECT 1 FROM pcol.EtablissementProcedure WHERE IdPrevention IS NOT NULL)
    ALTER TABLE pcol.EtablissementProcedure WITH NOCHECK ADD CONSTRAINT FK_EtablissementProcedure_Prevention FOREIGN KEY (IdPrevention) REFERENCES pcol.Prevention (Id);
ELSE
    ALTER TABLE pcol.EtablissementProcedure ADD CONSTRAINT FK_EtablissementProcedure_Prevention FOREIGN KEY (IdPrevention) REFERENCES pcol.Prevention (Id);
IF EXISTS (SELECT 1 FROM pcol.ActeurProcedure WHERE IdPrevention IS NOT NULL)
    ALTER TABLE pcol.ActeurProcedure WITH NOCHECK ADD CONSTRAINT FK_ActeurProcedure_Prevention FOREIGN KEY (IdPrevention) REFERENCES pcol.Prevention (Id);
ELSE
    ALTER TABLE pcol.ActeurProcedure ADD CONSTRAINT FK_ActeurProcedure_Prevention FOREIGN KEY (IdPrevention) REFERENCES pcol.Prevention (Id);
IF EXISTS (SELECT 1 FROM pcol.Note WHERE IdPrevention IS NOT NULL)
    ALTER TABLE pcol.Note WITH NOCHECK ADD CONSTRAINT FK_Note_Prevention FOREIGN KEY (IdPrevention) REFERENCES pcol.Prevention (Id);
ELSE
    ALTER TABLE pcol.Note ADD CONSTRAINT FK_Note_Prevention FOREIGN KEY (IdPrevention) REFERENCES pcol.Prevention (Id);
IF EXISTS (SELECT 1 FROM rcs.DemandeObjet WHERE IdPrevention IS NOT NULL)
    ALTER TABLE rcs.DemandeObjet WITH NOCHECK ADD CONSTRAINT FK_DemandeObjet_Prevention FOREIGN KEY (IdPrevention) REFERENCES pcol.Prevention (Id);
ELSE
    ALTER TABLE rcs.DemandeObjet ADD CONSTRAINT FK_DemandeObjet_Prevention FOREIGN KEY (IdPrevention) REFERENCES pcol.Prevention (Id);
IF EXISTS (SELECT 1 FROM pcol.Instance WHERE IdDossierJudiciaire IS NOT NULL)
    ALTER TABLE pcol.Instance WITH NOCHECK ADD CONSTRAINT FK_Instance_DossierJudiciaire FOREIGN KEY (IdDossierJudiciaire) REFERENCES pcol.DossierJudiciaire (Id);
ELSE
    ALTER TABLE pcol.Instance ADD CONSTRAINT FK_Instance_DossierJudiciaire FOREIGN KEY (IdDossierJudiciaire) REFERENCES pcol.DossierJudiciaire (Id);
