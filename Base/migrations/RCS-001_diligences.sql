-- apres: IMP-001_journal-import
-- RCS-001 -- LES DILIGENCES ET RELANCES DU RCS AU MODELE NEUF (lot 5 du plan-ed72ac5b, 21/12/2026 : premier sous-domaine du domaine
-- « dossiers RCS » de docs/reconstruction/modele-v3/inventaire.md). Les 15 tables V2 des diligences (DILIGENCE_RCS, RELANCE_RCS, leurs
-- parametres, les natures et leur parametrage, les listes d'etats, de types et de motifs) dans le schema rcs, aux regles de
-- docs/reconstruction/modele-v3/regles.md. Remplies par l'import a sens unique (Serveur/Import/ReglesDiligencesRcs.cs : la
-- correspondance colonne par colonne). Ce qui a ete decide et mesure : docs/reconstruction/modele-v3/dossiers-rcs.md.
--
-- LA CLE DES TABLES A IDENTIFIANT : Id = l'identifiant V2 de la ligne (DLGRC_ID_DLGRC...), sans IDENTITY ; une ligne neuve recoit
-- MAX + 1 sous verrou (EcrivainEcran.InsererAsync). Pendant le chantier, des tables encore en v2 visent ces lignes par leur identifiant
-- V2 (EXERCICE.EXRCC_ID_DLGRC, DOCUMENT_FIGE.DCMFG_ID_RLCRC) : une ligne creee apres l'import doit y etre designee de la meme facon
-- qu'une ligne importee. IdV2 (= Id pour une ligne importee, NULL pour une ligne neuve) reste la trace de l'import (regles.md § 8).
-- Les tables de codes (natures, etats, types, motifs) ont, comme ref, un Id IDENTITY et leur code unique, que les autres visent.
--
-- CLES ETRANGERES : celles que RIG v2 posait (relance -> diligence, diligence -> parametres, natures -> groupe et gestion, parametres
-- et indicateurs -> nature). Les colonnes qui visent une table d'un domaine pas encore au modele neuf (action RCS, instance, dossier,
-- exercice, agent) gardent l'identifiant V2 sans cle etrangere : elle se pose quand la table visee passe au modele neuf, sans recopie
-- (son Id sera l'identifiant V2). Les codes sans cle etrangere en V2 (nature, motif, etats de la diligence, type de la relance) n'en ont
-- pas ici : voir dossiers-rcs.md § 3.

CREATE TABLE rcs.GestionDiligence (
    Id int NOT NULL CONSTRAINT PK_GestionDiligence PRIMARY KEY,
    TypeGestion nvarchar(64) NOT NULL,
    Libelle nvarchar(128) NULL,
    Description nvarchar(256) NULL,
    IdV2 int NULL
);

CREATE TABLE rcs.ParametreGestionDiligence (
    Id int NOT NULL CONSTRAINT PK_ParametreGestionDiligence PRIMARY KEY,
    IdGestionDiligence int NOT NULL,
    NatureDiligence nvarchar(10) NULL,
    CodeParametre nvarchar(128) NOT NULL,
    Valeur nvarchar(max) NOT NULL,
    IdV2 int NULL
);

CREATE TABLE rcs.GroupeDiligence (
    Id int NOT NULL CONSTRAINT PK_GroupeDiligence PRIMARY KEY,
    IdGestionDiligence int NOT NULL,
    Code nvarchar(50) NOT NULL,
    Libelle nvarchar(128) NULL,
    Description nvarchar(256) NULL,
    NumeroOrdre int NOT NULL,
    EstActif bit NOT NULL CONSTRAINT DF_GroupeDiligence_EstActif DEFAULT 1,
    IdV2 int NULL
);

CREATE TABLE rcs.ParametreGroupeDiligence (
    Id int NOT NULL CONSTRAINT PK_ParametreGroupeDiligence PRIMARY KEY,
    IdGroupeDiligence int NOT NULL,
    CodeParametre nvarchar(128) NOT NULL,
    Valeur nvarchar(max) NOT NULL,
    IdV2 int NULL
);

CREATE TABLE rcs.NatureDiligence (
    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_NatureDiligence PRIMARY KEY,
    Code nvarchar(10) NOT NULL,
    LibelleEcran nvarchar(128) NULL,
    CodeIso nvarchar(20) NULL,
    Synonyme nvarchar(16) NULL,
    SynonymeAmitel nvarchar(16) NULL,
    SynonymeAgora nvarchar(16) NULL,
    SynonymeGagi nvarchar(16) NULL,
    SynonymeParis nvarchar(16) NULL,
    ReceptionFrequenceExpert nvarchar(1) NULL,
    ReceptionAutorisation int NULL,
    ReceptionArret int NULL,
    ReceptionNiveau tinyint NULL,
    EmissionFrequenceExpert nvarchar(1) NULL,
    EmissionAutorisation int NULL,
    EmissionArret int NULL,
    AideEnLigne nvarchar(100) NULL,
    Consignes nvarchar(max) NULL,
    TextesLegaux nvarchar(70) NULL,
    TextesParDefaut nvarchar(max) NULL,
    EditionAbregee nvarchar(5) NULL,
    EditionSimplifiee nvarchar(70) NULL,
    EditionDeveloppee nvarchar(max) NULL,
    EditionExhaustive nvarchar(max) NULL,
    EstMasculin bit NOT NULL CONSTRAINT DF_NatureDiligence_EstMasculin DEFAULT 1,
    EstSingulier bit NOT NULL CONSTRAINT DF_NatureDiligence_EstSingulier DEFAULT 1,
    CreeLe datetime2(3) NOT NULL CONSTRAINT DF_NatureDiligence_CreeLe DEFAULT SYSDATETIME(),
    CreePar nvarchar(16) NULL,
    ModifieLe datetime2(3) NULL,
    ModifiePar nvarchar(16) NULL,
    DesactiveLe datetime2(3) NULL,
    Etat nvarchar(1) NULL CONSTRAINT CK_NatureDiligence_Etat CHECK (Etat LIKE N'[0-9A-Z]'),
    EstUtilisableEnSaisie bit NOT NULL CONSTRAINT DF_NatureDiligence_EstUtilisableEnSaisie DEFAULT 1,
    IdGroupeDiligence int NULL,
    IdGestionDiligence int NULL,
    IdV2 nvarchar(10) NULL,
    CONSTRAINT UQ_NatureDiligence_Code UNIQUE (Code)
);

CREATE TABLE rcs.ParametreNatureDiligence (
    Id int NOT NULL CONSTRAINT PK_ParametreNatureDiligence PRIMARY KEY,
    NatureDiligence nvarchar(10) NOT NULL,
    CodeProcessus nvarchar(64) NULL,
    NumeroOrdre int NULL,
    EstAmitelSeulement bit NULL CONSTRAINT DF_ParametreNatureDiligence_EstAmitelSeulement DEFAULT 0,
    TypeParametre nvarchar(32) NULL,
    CodeParametre nvarchar(128) NOT NULL,
    Valeur nvarchar(max) NOT NULL,
    Libelle nvarchar(128) NULL,
    Description nvarchar(256) NULL,
    IdV2 int NULL
);

CREATE TABLE rcs.IndicateurNatureDiligence (
    Id int NOT NULL CONSTRAINT PK_IndicateurNatureDiligence PRIMARY KEY,
    NatureDiligence nvarchar(10) NOT NULL,
    DateHeure datetime2(3) NOT NULL,
    JeuInfogreffe nvarchar(40) NULL,
    DonneesInfogreffe nvarchar(max) NULL,
    NombreARelancer int NULL,
    NombreAEnjoindre int NULL,
    NombreARadier int NULL,
    DerniereRelanceLe datetime2(3) NULL,
    DerniereInjonctionLe datetime2(3) NULL,
    DerniereRadiationLe datetime2(3) NULL,
    IdV2 int NULL
);

CREATE TABLE rcs.ParametreDiligence (
    Id int NOT NULL CONSTRAINT PK_ParametreDiligence PRIMARY KEY,
    AEditionsDifferees bit NULL CONSTRAINT DF_ParametreDiligence_AEditionsDifferees DEFAULT 0,
    NonDistribue nvarchar(32) NULL,
    AAstreinte bit NULL CONSTRAINT DF_ParametreDiligence_AAstreinte DEFAULT 0,
    TauxAstreinte decimal(38,12) NULL,
    Npai nvarchar(32) NULL,
    RetraitRole nvarchar(32) NULL,
    RetraitRoleMentionNpai nvarchar(10) NULL,
    RetraitRoleMentionDepot nvarchar(10) NULL,
    RetraitRoleOrdonnanceNpai nvarchar(10) NULL,
    RetraitRoleOrdonnanceDepot nvarchar(10) NULL,
    EstTarifee bit NULL CONSTRAINT DF_ParametreDiligence_EstTarifee DEFAULT 0,
    IdV2 int NULL
);

CREATE TABLE rcs.Diligence (
    Id int NOT NULL CONSTRAINT PK_Diligence PRIMARY KEY,
    IdActionRcs int NULL,
    OrigineInformation nvarchar(3) NULL,
    NatureDiligence nvarchar(10) NOT NULL,
    MotifDiligence nvarchar(5) NULL,
    EtatDiligence nvarchar(1) NULL,
    EtatRelance nvarchar(1) NULL,
    DateRegularisation datetime2(3) NULL,
    TexteDiligence nvarchar(max) NULL,
    TexteFinal nvarchar(max) NULL,
    EtatEdi nvarchar(2) NULL,
    DateEdi datetime2(3) NULL,
    NumeroEnvoi int NULL CONSTRAINT DF_Diligence_NumeroEnvoi DEFAULT 1,
    IdParametreDiligence int NULL,
    ValeurAttendue nvarchar(max) NULL,
    IdV2 int NULL
);

CREATE TABLE rcs.Relance (
    Id int NOT NULL CONSTRAINT PK_Relance PRIMARY KEY,
    IdDiligence int NULL,
    NumeroOrdre smallint NOT NULL,
    Auteur nvarchar(1) NULL,
    Intervenant nvarchar(1) NOT NULL CONSTRAINT DF_Relance_Intervenant DEFAULT N'1',
    DateRelance datetime2(3) NOT NULL,
    TypeRelance nvarchar(16) NOT NULL,
    DateLimite datetime2(3) NULL,
    TexteRelance nvarchar(max) NULL,
    EstFacturee bit NOT NULL CONSTRAINT DF_Relance_EstFacturee DEFAULT 0,
    IdInstance int NULL,
    TypeDocument nvarchar(10) NULL,
    LoginForcage nvarchar(128) NULL,
    ForceeLe datetime2(3) NULL,
    IdV2 int NULL
);

CREATE TABLE rcs.DiligenceExclue (
    Id int NOT NULL CONSTRAINT PK_DiligenceExclue PRIMARY KEY,
    IdDossier int NOT NULL,
    IdExercice int NULL,
    NatureDiligence nvarchar(10) NOT NULL,
    ExclueLe datetime2(3) NOT NULL,
    IdUtilisateur int NOT NULL,
    ValeurExistante nvarchar(max) NULL,
    ValeurAttendue nvarchar(max) NULL,
    InformationsCourrier nvarchar(max) NULL,
    IdV2 int NULL
);

CREATE TABLE rcs.EtatDiligence (
    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_EtatDiligence PRIMARY KEY,
    Code nvarchar(5) NOT NULL,
    LibelleEcran nvarchar(35) NULL,
    CodeIso nvarchar(20) NULL,
    Synonyme nvarchar(16) NULL,
    SynonymeAmitel nvarchar(16) NULL,
    SynonymeAgora nvarchar(16) NULL,
    SynonymeGagi nvarchar(16) NULL,
    SynonymeParis nvarchar(16) NULL,
    ReceptionFrequenceExpert nvarchar(1) NULL,
    ReceptionAutorisation int NULL,
    ReceptionArret int NULL,
    ReceptionNiveau tinyint NULL,
    EmissionFrequenceExpert nvarchar(1) NULL,
    EmissionAutorisation int NULL,
    EmissionArret int NULL,
    EditionAbregee nvarchar(5) NULL,
    EditionSimplifiee nvarchar(35) NULL,
    EditionDeveloppee nvarchar(70) NULL,
    EditionExhaustive nvarchar(128) NULL,
    EstUtilisableEnSaisie bit NOT NULL CONSTRAINT DF_EtatDiligence_EstUtilisableEnSaisie DEFAULT 0,
    IdV2 nvarchar(5) NULL,
    CONSTRAINT UQ_EtatDiligence_Code UNIQUE (Code)
);

CREATE TABLE rcs.EtatRelance (
    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_EtatRelance PRIMARY KEY,
    Code nvarchar(5) NOT NULL,
    LibelleEcran nvarchar(35) NULL,
    CodeIso nvarchar(20) NULL,
    Synonyme nvarchar(16) NULL,
    ReceptionFrequenceExpert nvarchar(1) NULL,
    ReceptionAutorisation int NULL,
    ReceptionArret int NULL,
    ReceptionNiveau tinyint NULL,
    EmissionFrequenceExpert nvarchar(1) NULL,
    EmissionAutorisation int NULL,
    EmissionArret int NULL,
    EditionAbregee nvarchar(5) NULL,
    EditionSimplifiee nvarchar(35) NULL,
    EditionDeveloppee nvarchar(70) NULL,
    EditionExhaustive nvarchar(128) NULL,
    EstUtilisableEnSaisie bit NOT NULL CONSTRAINT DF_EtatRelance_EstUtilisableEnSaisie DEFAULT 0,
    IdV2 nvarchar(5) NULL,
    CONSTRAINT UQ_EtatRelance_Code UNIQUE (Code)
);

CREATE TABLE rcs.TypeRelance (
    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_TypeRelance PRIMARY KEY,
    Code nvarchar(16) NOT NULL,
    LibelleEcran nvarchar(35) NULL,
    CodeIso nvarchar(20) NULL,
    Synonyme nvarchar(16) NULL,
    ReceptionFrequenceExpert nvarchar(1) NULL,
    ReceptionAutorisation int NULL,
    ReceptionArret int NULL,
    ReceptionNiveau tinyint NULL,
    EmissionFrequenceExpert nvarchar(1) NULL,
    EmissionAutorisation int NULL,
    EmissionArret int NULL,
    EditionAbregee nvarchar(16) NULL,
    EditionSimplifiee nvarchar(35) NULL,
    EditionDeveloppee nvarchar(70) NULL,
    EditionExhaustive nvarchar(128) NULL,
    EstUtilisableEnSaisie bit NOT NULL CONSTRAINT DF_TypeRelance_EstUtilisableEnSaisie DEFAULT 0,
    IdV2 nvarchar(16) NULL,
    CONSTRAINT UQ_TypeRelance_Code UNIQUE (Code)
);

CREATE TABLE rcs.MotifDiligence (
    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_MotifDiligence PRIMARY KEY,
    Code nvarchar(5) NOT NULL,
    LibelleEcran nvarchar(35) NULL,
    CodeIso nvarchar(20) NULL,
    Synonyme nvarchar(16) NULL,
    SynonymeAmitel nvarchar(16) NULL,
    SynonymeAgora nvarchar(16) NULL,
    SynonymeGagi nvarchar(16) NULL,
    SynonymeParis nvarchar(16) NULL,
    ReceptionFrequenceExpert nvarchar(1) NULL,
    ReceptionAutorisation int NULL,
    ReceptionArret int NULL,
    ReceptionNiveau tinyint NULL,
    EmissionFrequenceExpert nvarchar(1) NULL,
    EmissionAutorisation int NULL,
    EmissionArret int NULL,
    AideEnLigne nvarchar(100) NULL,
    Consignes nvarchar(max) NULL,
    TextesLegaux nvarchar(70) NULL,
    EditionAbregee nvarchar(5) NULL,
    EditionSimplifiee nvarchar(35) NULL,
    EditionDeveloppee nvarchar(70) NULL,
    EditionExhaustive nvarchar(256) NULL,
    EstMasculin bit NOT NULL CONSTRAINT DF_MotifDiligence_EstMasculin DEFAULT 1,
    EstSingulier bit NOT NULL CONSTRAINT DF_MotifDiligence_EstSingulier DEFAULT 1,
    CreeLe datetime2(3) NOT NULL CONSTRAINT DF_MotifDiligence_CreeLe DEFAULT SYSDATETIME(),
    CreePar nvarchar(16) NULL,
    ModifieLe datetime2(3) NULL,
    ModifiePar nvarchar(16) NULL,
    DesactiveLe datetime2(3) NULL,
    Etat nvarchar(1) NULL CONSTRAINT CK_MotifDiligence_Etat CHECK (Etat LIKE N'[0-9A-Z]'),
    EstUtilisableEnSaisie bit NOT NULL CONSTRAINT DF_MotifDiligence_EstUtilisableEnSaisie DEFAULT 1,
    IdV2 nvarchar(5) NULL,
    CONSTRAINT UQ_MotifDiligence_Code UNIQUE (Code)
);

-- IdV2 : la cle V2 de la ligne importee (regles.md § 8).
CREATE UNIQUE INDEX UX_GestionDiligence_IdV2 ON rcs.GestionDiligence (IdV2) WHERE IdV2 IS NOT NULL;
CREATE UNIQUE INDEX UX_ParametreGestionDiligence_IdV2 ON rcs.ParametreGestionDiligence (IdV2) WHERE IdV2 IS NOT NULL;
CREATE UNIQUE INDEX UX_GroupeDiligence_IdV2 ON rcs.GroupeDiligence (IdV2) WHERE IdV2 IS NOT NULL;
CREATE UNIQUE INDEX UX_ParametreGroupeDiligence_IdV2 ON rcs.ParametreGroupeDiligence (IdV2) WHERE IdV2 IS NOT NULL;
CREATE UNIQUE INDEX UX_NatureDiligence_IdV2 ON rcs.NatureDiligence (IdV2) WHERE IdV2 IS NOT NULL;
CREATE UNIQUE INDEX UX_ParametreNatureDiligence_IdV2 ON rcs.ParametreNatureDiligence (IdV2) WHERE IdV2 IS NOT NULL;
CREATE UNIQUE INDEX UX_IndicateurNatureDiligence_IdV2 ON rcs.IndicateurNatureDiligence (IdV2) WHERE IdV2 IS NOT NULL;
CREATE UNIQUE INDEX UX_ParametreDiligence_IdV2 ON rcs.ParametreDiligence (IdV2) WHERE IdV2 IS NOT NULL;
CREATE UNIQUE INDEX UX_Diligence_IdV2 ON rcs.Diligence (IdV2) WHERE IdV2 IS NOT NULL;
CREATE UNIQUE INDEX UX_Relance_IdV2 ON rcs.Relance (IdV2) WHERE IdV2 IS NOT NULL;
CREATE UNIQUE INDEX UX_DiligenceExclue_IdV2 ON rcs.DiligenceExclue (IdV2) WHERE IdV2 IS NOT NULL;
CREATE UNIQUE INDEX UX_EtatDiligence_IdV2 ON rcs.EtatDiligence (IdV2) WHERE IdV2 IS NOT NULL;
CREATE UNIQUE INDEX UX_EtatRelance_IdV2 ON rcs.EtatRelance (IdV2) WHERE IdV2 IS NOT NULL;
CREATE UNIQUE INDEX UX_TypeRelance_IdV2 ON rcs.TypeRelance (IdV2) WHERE IdV2 IS NOT NULL;
CREATE UNIQUE INDEX UX_MotifDiligence_IdV2 ON rcs.MotifDiligence (IdV2) WHERE IdV2 IS NOT NULL;

-- Les index des cles etrangeres (R4) et des lectures par dossier, action et instance (ceux de RIG v2 : IDX_DLGRC_ID_ACTRC,
-- IDX_RLCRC_ID_DLGRC, IDX_RLCRC_ID_INSTN, IDX_NDILIND_IFG_DATASET).
CREATE INDEX IX_ParametreGestionDiligence_IdGestionDiligence ON rcs.ParametreGestionDiligence (IdGestionDiligence);
CREATE INDEX IX_GroupeDiligence_IdGestionDiligence ON rcs.GroupeDiligence (IdGestionDiligence);
CREATE INDEX IX_ParametreGroupeDiligence_IdGroupeDiligence ON rcs.ParametreGroupeDiligence (IdGroupeDiligence);
CREATE INDEX IX_NatureDiligence_IdGroupeDiligence ON rcs.NatureDiligence (IdGroupeDiligence);
CREATE INDEX IX_NatureDiligence_IdGestionDiligence ON rcs.NatureDiligence (IdGestionDiligence);
CREATE INDEX IX_ParametreNatureDiligence_NatureDiligence ON rcs.ParametreNatureDiligence (NatureDiligence);
CREATE INDEX IX_IndicateurNatureDiligence_NatureDiligence ON rcs.IndicateurNatureDiligence (NatureDiligence);
CREATE INDEX IX_IndicateurNatureDiligence_JeuInfogreffe ON rcs.IndicateurNatureDiligence (JeuInfogreffe);
CREATE INDEX IX_Diligence_IdActionRcs ON rcs.Diligence (IdActionRcs);
CREATE INDEX IX_Diligence_IdParametreDiligence ON rcs.Diligence (IdParametreDiligence);
CREATE INDEX IX_Relance_IdDiligence ON rcs.Relance (IdDiligence);
CREATE INDEX IX_Relance_IdInstance ON rcs.Relance (IdInstance) WHERE IdInstance IS NOT NULL;
CREATE INDEX IX_DiligenceExclue_IdDossier ON rcs.DiligenceExclue (IdDossier);

ALTER TABLE rcs.ParametreGestionDiligence ADD CONSTRAINT FK_ParametreGestionDiligence_GestionDiligence FOREIGN KEY (IdGestionDiligence) REFERENCES rcs.GestionDiligence (Id);
ALTER TABLE rcs.GroupeDiligence ADD CONSTRAINT FK_GroupeDiligence_GestionDiligence FOREIGN KEY (IdGestionDiligence) REFERENCES rcs.GestionDiligence (Id);
ALTER TABLE rcs.ParametreGroupeDiligence ADD CONSTRAINT FK_ParametreGroupeDiligence_GroupeDiligence FOREIGN KEY (IdGroupeDiligence) REFERENCES rcs.GroupeDiligence (Id);
ALTER TABLE rcs.NatureDiligence ADD CONSTRAINT FK_NatureDiligence_GroupeDiligence FOREIGN KEY (IdGroupeDiligence) REFERENCES rcs.GroupeDiligence (Id);
ALTER TABLE rcs.NatureDiligence ADD CONSTRAINT FK_NatureDiligence_GestionDiligence FOREIGN KEY (IdGestionDiligence) REFERENCES rcs.GestionDiligence (Id);
ALTER TABLE rcs.ParametreNatureDiligence ADD CONSTRAINT FK_ParametreNatureDiligence_NatureDiligence FOREIGN KEY (NatureDiligence) REFERENCES rcs.NatureDiligence (Code);
ALTER TABLE rcs.IndicateurNatureDiligence ADD CONSTRAINT FK_IndicateurNatureDiligence_NatureDiligence FOREIGN KEY (NatureDiligence) REFERENCES rcs.NatureDiligence (Code);
ALTER TABLE rcs.Diligence ADD CONSTRAINT FK_Diligence_ParametreDiligence FOREIGN KEY (IdParametreDiligence) REFERENCES rcs.ParametreDiligence (Id);
ALTER TABLE rcs.Relance ADD CONSTRAINT FK_Relance_Diligence FOREIGN KEY (IdDiligence) REFERENCES rcs.Diligence (Id);
