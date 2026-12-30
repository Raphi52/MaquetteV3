-- PCOL-009 : LES INSTANCES ET CEUX QUI Y SIEGENT (lot 21 du plan-ed72ac5b, 30/12/2026 ; docs/reconstruction/modele-v3/instances.md).
-- apres: PCOL-008, PCOL-007_acteurs, RCS-015_affaires, REF-132
--
--     pcol.Instance      une affaire portee devant le tribunal (INSTANCE)
--     pcol.Composition   une formation d'une audience : son greffier, son parquetier (COMPOSITION)
--     pcol.Siege         un magistrat qui siege dans une composition (SIEGER)
-- Leurs identifiants sont ceux de la V2 : les parties, les decisions et les mesures, encore en v2 (lots 22 et 31), les visent par eux.

CREATE TABLE pcol.Instance (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Instance PRIMARY KEY,
    NumeroSource nvarchar(36) NULL,             -- ce que cite une edition, une lettre recommandee ou un partenaire
    NumeroRole nvarchar(11) NULL,               -- deux doublons sur 495 005 dans RIG_DEV : pas d'unicite
    NumeroRepertoire nvarchar(10) NULL,
    IdAffaire int NOT NULL CONSTRAINT FK_Instance_Affaire REFERENCES rcs.Affaire (Id),
    IdProcedure int NULL CONSTRAINT FK_Instance_Procedure REFERENCES pcol.ProcedureCollective (Id),
    IdPrevention int NULL,                      -- vise v2.PREVENTION, jusqu'a pcol.Prevention (lot 22)
    IdCreance int NULL,                         -- vise v2.CREANCE_PC, jusqu'au lot 22
    IdCreanceTransitoire int NULL,              -- vise v2.CREANCE_TRANSITOIRE, jusqu'au lot 22
    IdDossierJudiciaire int NULL,               -- vise v2.DOSSIER_JUDICIAIRE, jusqu'au lot 31
    IdInstancePrincipale int NULL CONSTRAINT FK_Instance_InstancePrincipale REFERENCES pcol.Instance (Id), -- celle a qui elle est jointe
    DateJonction date NULL,
    IdJuge int NULL CONSTRAINT FK_Instance_Magistrat REFERENCES pcol.Magistrat (Id),
    TypeInstance nvarchar(2) NOT NULL CONSTRAINT DF_Instance_TypeInstance DEFAULT N'CX', -- celui de son type d'affaire
    TypeAffaire nvarchar(10) NOT NULL CONSTRAINT FK_Instance_TypeAffaire REFERENCES pcol.TypeAffaire (Code),
    NatureAffaire nvarchar(10) NOT NULL CONSTRAINT FK_Instance_NatureAffaire REFERENCES pcol.NatureAffaire (Code),
    NatureParticuliere nvarchar(5) NOT NULL CONSTRAINT DF_Instance_NatureParticuliere DEFAULT N'0A', -- liste NAT_AFF_PART, jusqu'au lot 31
    QualiteJuridiction nvarchar(3) NULL,        -- listes QUALIF_JURIDICTION et QUALIF_PROCEDURE, jusqu'au lot 31
    QualiteProcedure nvarchar(3) NULL,
    NomCourant nvarchar(250) NULL,
    TypeActeProcedure nvarchar(3) NULL CONSTRAINT FK_Instance_TypeActeProcedure REFERENCES pcol.TypeActeProcedure (Code),
    DateActe date NULL,
    TexteActe nvarchar(255) NULL,
    ModeDelivrance nvarchar(5) NULL,            -- liste DELIVRANCE, jusqu'au lot 31
    DateSaisine date NULL,
    DateEnrolement date NULL,
    DatePremiereAudience date NULL,
    Calendrier nvarchar(5) NULL CONSTRAINT FK_Instance_Calendrier REFERENCES ref.Calendrier (Code),
    DateDebutCalendrier date NULL,
    NumeroEtapeCalendrier smallint NULL,
    Etat nvarchar(1) NOT NULL CONSTRAINT DF_Instance_Etat DEFAULT N'0' CONSTRAINT CK_Instance_Etat CHECK (Etat IN (N'0', N'1', N'Z')), -- 0 en cours, 1 terminee, Z reprise d'un titre du Tresor
    EstInjonctionEuropeenne bit NOT NULL CONSTRAINT DF_Instance_EstInjonctionEuropeenne DEFAULT 0,
    OrigineInstance nvarchar(40) NULL,          -- liste DEMAT_ORIGINE, jusqu'au lot 31 ; vide : le guichet
    NoteAudience nvarchar(max) NULL,
    EstTimbreAideJuridictionnelle bit NOT NULL CONSTRAINT DF_Instance_EstTimbreAideJuridictionnelle DEFAULT 0, -- ces quatre-la : les requetes de l'observatoire
    EstExonereeTimbre bit NOT NULL CONSTRAINT DF_Instance_EstExonereeTimbre DEFAULT 0,
    EstTimbreDematerialise bit NOT NULL CONSTRAINT DF_Instance_EstTimbreDematerialise DEFAULT 0,
    DateSaisieAideJuridictionnelle date NULL,
    EstEnvoyeeExperian bit NOT NULL CONSTRAINT DF_Instance_EstEnvoyeeExperian DEFAULT 0, -- l'interconnexion des juridictions l'a recue dans son etat actuel
    EnvoyeeExperianLe datetime2(3) NULL,
    ModifieeLe datetime2(3) NULL,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_Instance_IdV2 ON pcol.Instance (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_Instance_NumeroRole ON pcol.Instance (NumeroRole);
CREATE INDEX IX_Instance_NumeroRepertoire ON pcol.Instance (NumeroRepertoire);
CREATE INDEX IX_Instance_NumeroSource ON pcol.Instance (NumeroSource);
CREATE INDEX IX_Instance_IdAffaire ON pcol.Instance (IdAffaire);
CREATE INDEX IX_Instance_IdProcedure ON pcol.Instance (IdProcedure);
CREATE INDEX IX_Instance_IdPrevention ON pcol.Instance (IdPrevention) WHERE IdPrevention IS NOT NULL;
CREATE INDEX IX_Instance_IdCreance ON pcol.Instance (IdCreance) WHERE IdCreance IS NOT NULL;
CREATE INDEX IX_Instance_IdCreanceTransitoire ON pcol.Instance (IdCreanceTransitoire) WHERE IdCreanceTransitoire IS NOT NULL;
CREATE INDEX IX_Instance_IdDossierJudiciaire ON pcol.Instance (IdDossierJudiciaire) WHERE IdDossierJudiciaire IS NOT NULL;
CREATE INDEX IX_Instance_IdInstancePrincipale ON pcol.Instance (IdInstancePrincipale) WHERE IdInstancePrincipale IS NOT NULL;
CREATE INDEX IX_Instance_IdJuge ON pcol.Instance (IdJuge);
CREATE INDEX IX_Instance_TypeAffaire ON pcol.Instance (TypeAffaire);
CREATE INDEX IX_Instance_NatureAffaire ON pcol.Instance (NatureAffaire);
CREATE INDEX IX_Instance_TypeActeProcedure ON pcol.Instance (TypeActeProcedure);
CREATE INDEX IX_Instance_Calendrier ON pcol.Instance (Calendrier) WHERE Calendrier IS NOT NULL;
CREATE INDEX IX_Instance_EstEnvoyeeExperian ON pcol.Instance (EstEnvoyeeExperian, EnvoyeeExperianLe);

CREATE TABLE pcol.Composition (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Composition PRIMARY KEY,
    IdAudience int NOT NULL CONSTRAINT FK_Composition_Audience REFERENCES pcol.Audience (Id),
    NumeroOrdre smallint NOT NULL,
    IdGreffierAssermente int NOT NULL CONSTRAINT FK_Composition_GreffierAssermente REFERENCES ref.GreffierAssermente (Id),
    IdParquetier int NULL CONSTRAINT FK_Composition_Parquetier REFERENCES pcol.Magistrat (Id),
    EstParDefaut bit NOT NULL CONSTRAINT DF_Composition_EstParDefaut DEFAULT 0,
    IdV2 int NULL,
    CONSTRAINT UQ_Composition_IdAudience_NumeroOrdre UNIQUE (IdAudience, NumeroOrdre)
);
CREATE UNIQUE INDEX UX_Composition_IdV2 ON pcol.Composition (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_Composition_IdGreffierAssermente ON pcol.Composition (IdGreffierAssermente);
CREATE INDEX IX_Composition_IdParquetier ON pcol.Composition (IdParquetier);

CREATE TABLE pcol.Siege (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Siege PRIMARY KEY,
    IdComposition int NOT NULL CONSTRAINT FK_Siege_Composition REFERENCES pcol.Composition (Id),
    IdJuge int NOT NULL CONSTRAINT FK_Siege_Magistrat REFERENCES pcol.Magistrat (Id),
    NumeroOrdre smallint NOT NULL,
    TitreSiegeant nvarchar(3) NOT NULL CONSTRAINT CK_Siege_TitreSiegeant CHECK (TitreSiegeant IN (N'PAU', N'JAU')), -- president, juge a l'audience
    IdV2 int NULL,
    CONSTRAINT UQ_Siege_IdComposition_NumeroOrdre UNIQUE (IdComposition, NumeroOrdre)
);
CREATE UNIQUE INDEX UX_Siege_IdV2 ON pcol.Siege (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_Siege_IdJuge ON pcol.Siege (IdJuge);
GO

-- ---------------------------------------------------------------------------------------------------- Ceux qui les visaient deja
-- Une base deja importee recoit les cles sans relire ses lignes, l'import suivant les rend fiables (comme PCOL-003).
ALTER TABLE pcol.EffetEtat ALTER COLUMN TypeDecision nvarchar(10) NULL; -- la longueur du code qu'elle vise
GO
IF EXISTS (SELECT 1 FROM pcol.AppelAffaire WHERE IdInstance IS NOT NULL)
    ALTER TABLE pcol.AppelAffaire WITH NOCHECK ADD CONSTRAINT FK_AppelAffaire_Instance FOREIGN KEY (IdInstance) REFERENCES pcol.Instance (Id);
ELSE
    ALTER TABLE pcol.AppelAffaire ADD CONSTRAINT FK_AppelAffaire_Instance FOREIGN KEY (IdInstance) REFERENCES pcol.Instance (Id);
IF EXISTS (SELECT 1 FROM pcol.AppelAffaire WHERE IdComposition IS NOT NULL)
    ALTER TABLE pcol.AppelAffaire WITH NOCHECK ADD CONSTRAINT FK_AppelAffaire_Composition FOREIGN KEY (IdComposition) REFERENCES pcol.Composition (Id);
ELSE
    ALTER TABLE pcol.AppelAffaire ADD CONSTRAINT FK_AppelAffaire_Composition FOREIGN KEY (IdComposition) REFERENCES pcol.Composition (Id);
CREATE INDEX IX_AppelAffaire_TypeClassement ON pcol.AppelAffaire (TypeClassement);
IF EXISTS (SELECT 1 FROM pcol.AppelAffaire WHERE TypeClassement IS NOT NULL)
    ALTER TABLE pcol.AppelAffaire WITH NOCHECK ADD CONSTRAINT FK_AppelAffaire_TypeClassement FOREIGN KEY (TypeClassement) REFERENCES pcol.TypeClassement (Code);
ELSE
    ALTER TABLE pcol.AppelAffaire ADD CONSTRAINT FK_AppelAffaire_TypeClassement FOREIGN KEY (TypeClassement) REFERENCES pcol.TypeClassement (Code);
CREATE INDEX IX_AppelAffaire_CodePlumitif ON pcol.AppelAffaire (CodePlumitif);
IF EXISTS (SELECT 1 FROM pcol.AppelAffaire WHERE CodePlumitif IS NOT NULL)
    ALTER TABLE pcol.AppelAffaire WITH NOCHECK ADD CONSTRAINT FK_AppelAffaire_TypePlumitif FOREIGN KEY (CodePlumitif) REFERENCES pcol.TypePlumitif (Code);
ELSE
    ALTER TABLE pcol.AppelAffaire ADD CONSTRAINT FK_AppelAffaire_TypePlumitif FOREIGN KEY (CodePlumitif) REFERENCES pcol.TypePlumitif (Code);
IF EXISTS (SELECT 1 FROM pcol.Evenement WHERE IdInstance IS NOT NULL)
    ALTER TABLE pcol.Evenement WITH NOCHECK ADD CONSTRAINT FK_Evenement_Instance FOREIGN KEY (IdInstance) REFERENCES pcol.Instance (Id);
ELSE
    ALTER TABLE pcol.Evenement ADD CONSTRAINT FK_Evenement_Instance FOREIGN KEY (IdInstance) REFERENCES pcol.Instance (Id);
CREATE INDEX IX_EffetEtat_TypeDecision ON pcol.EffetEtat (TypeDecision);
IF EXISTS (SELECT 1 FROM pcol.EffetEtat WHERE TypeDecision IS NOT NULL)
    ALTER TABLE pcol.EffetEtat WITH NOCHECK ADD CONSTRAINT FK_EffetEtat_TypeDecision FOREIGN KEY (TypeDecision) REFERENCES pcol.TypeDecision (Code);
ELSE
    ALTER TABLE pcol.EffetEtat ADD CONSTRAINT FK_EffetEtat_TypeDecision FOREIGN KEY (TypeDecision) REFERENCES pcol.TypeDecision (Code);
CREATE INDEX IX_SaisineJuge_TypeDecision ON rcs.SaisineJuge (TypeDecision);
IF EXISTS (SELECT 1 FROM rcs.SaisineJuge WHERE TypeDecision IS NOT NULL)
    ALTER TABLE rcs.SaisineJuge WITH NOCHECK ADD CONSTRAINT FK_SaisineJuge_TypeDecision FOREIGN KEY (TypeDecision) REFERENCES pcol.TypeDecision (Code);
ELSE
    ALTER TABLE rcs.SaisineJuge ADD CONSTRAINT FK_SaisineJuge_TypeDecision FOREIGN KEY (TypeDecision) REFERENCES pcol.TypeDecision (Code);
IF EXISTS (SELECT 1 FROM rcs.Relance WHERE IdInstance IS NOT NULL)
    ALTER TABLE rcs.Relance WITH NOCHECK ADD CONSTRAINT FK_Relance_Instance FOREIGN KEY (IdInstance) REFERENCES pcol.Instance (Id);
ELSE
    ALTER TABLE rcs.Relance ADD CONSTRAINT FK_Relance_Instance FOREIGN KEY (IdInstance) REFERENCES pcol.Instance (Id);
IF EXISTS (SELECT 1 FROM rcs.Action WHERE IdInstance IS NOT NULL)
    ALTER TABLE rcs.Action WITH NOCHECK ADD CONSTRAINT FK_Action_Instance FOREIGN KEY (IdInstance) REFERENCES pcol.Instance (Id);
ELSE
    ALTER TABLE rcs.Action ADD CONSTRAINT FK_Action_Instance FOREIGN KEY (IdInstance) REFERENCES pcol.Instance (Id);
IF EXISTS (SELECT 1 FROM rcs.DemandeObjet WHERE IdInstance IS NOT NULL)
    ALTER TABLE rcs.DemandeObjet WITH NOCHECK ADD CONSTRAINT FK_DemandeObjet_Instance FOREIGN KEY (IdInstance) REFERENCES pcol.Instance (Id);
ELSE
    ALTER TABLE rcs.DemandeObjet ADD CONSTRAINT FK_DemandeObjet_Instance FOREIGN KEY (IdInstance) REFERENCES pcol.Instance (Id);
