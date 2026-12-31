-- FAC-004 : LA COMPTABILITE DU GREFFE (lot 23 du plan-ed72ac5b, 31/12/2026 ; docs/reconstruction/modele-v3/modele-cible.md § 4.12).
-- apres: FAC-003
--
--     fac.Compte               le plan comptable : une liste, son code est le numero du compte (« 41100100 »)
--     fac.JournalComptable     les journaux
--     fac.ExerciceComptable    les exercices
--     fac.CompteurPiece        le dernier numero de piece donne, par compteur et par exercice (pas num.Compteur, dont la serie est l'annee civile : un exercice peut durer quatorze mois)
--     fac.Fournisseur          les fournisseurs ; leur adresse est une ligne de rcs.Adresse
--     fac.LigneEcriture        un debit ou un credit sur un compte
--     fac.ModeleEcriture       une ecriture a repeter, et ses lignes (fac.LigneModeleEcriture)
--
-- Des ecritures et des fournisseurs de RIG v2 designent des comptes que son plan n'a plus : l'import les y ajoute, EstActif = 0. EnSommeilLe est autre chose : un compte du plan que le greffe a endormi.
--
-- Une adresse de RIG v2 ecrite en toutes lettres (fournisseur, client, payeur) tient sur une seule ligne, sans numero de voie a part : NomVoie la recoit, a la longueur que RIG v2 lui donne.
ALTER TABLE rcs.Adresse ALTER COLUMN NomVoie nvarchar(255) NULL;
ALTER TABLE rcs.Adresse ALTER COLUMN Localite nvarchar(255) NULL;
ALTER TABLE rcs.Adresse ALTER COLUMN CodePostal nvarchar(32) NULL;
GO

CREATE TABLE fac.Compte (
    Code nvarchar(20) NOT NULL CONSTRAINT PK_Compte PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_Compte_EstActif DEFAULT 1,               -- 0 : ce compte n'est pas au plan, une ecriture ou un fournisseur le designe
    Nature nvarchar(3) NULL,                -- BAN (banque), CAI (caisse), CHA (charge), DIV (divers)
    EstCentralisable bit NOT NULL CONSTRAINT DF_Compte_EstCentralisable DEFAULT 0,
    EstPointable bit NOT NULL CONSTRAINT DF_Compte_EstPointable DEFAULT 0,
    SensSaisie nvarchar(1) NULL CONSTRAINT CK_Compte_SensSaisie CHECK (SensSaisie IN (N'D', N'C', N'M')),   -- debit, credit, mixte
    IdTauxTva int NULL CONSTRAINT FK_Compte_TauxTva REFERENCES fac.TauxTva (Id),
    SoldeEnBanque decimal(19,4) NULL,       -- celui du dernier etat de rapprochement
    EstReportAuto bit NOT NULL CONSTRAINT DF_Compte_EstReportAuto DEFAULT 0,
    EstPrive bit NOT NULL CONSTRAINT DF_Compte_EstPrive DEFAULT 0,
    BlocNotes nvarchar(2500) NULL,
    EnSommeilLe datetime2(3) NULL,
    ModifieLe datetime2(3) NULL,
    IdCompte int NULL CONSTRAINT FK_Compte_Compte REFERENCES soc.Compte (Id)
);
CREATE INDEX IX_Compte_IdTauxTva ON fac.Compte (IdTauxTva) WHERE IdTauxTva IS NOT NULL;
CREATE INDEX IX_Compte_IdCompte ON fac.Compte (IdCompte) WHERE IdCompte IS NOT NULL;

CREATE TABLE fac.JournalComptable (
    Code nvarchar(20) NOT NULL CONSTRAINT PK_JournalComptable PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_JournalComptable_EstActif DEFAULT 1,
    Nature nvarchar(3) NULL,                -- OD (operations diverses), TRE (tresorerie), ANO (a nouveaux), CLO (cloture), OUV (ouverture)
    CodeCompteur nvarchar(20) NULL,         -- plusieurs journaux partagent un compteur (GENERAL) : fac.CompteurPiece
    NumeroCompteContrepartie nvarchar(20) NULL CONSTRAINT FK_JournalComptable_Compte_NumeroCompteContrepartie REFERENCES fac.Compte (Code),
    ComptesInterdits nvarchar(2500) NULL,   -- « 512;53 » : des racines de comptes
    ComptesFavoris nvarchar(2500) NULL,
    CreeLe datetime2(3) NULL,
    EnSommeilLe datetime2(3) NULL,
    IdCompte int NULL CONSTRAINT FK_JournalComptable_Compte REFERENCES soc.Compte (Id)
);
CREATE INDEX IX_JournalComptable_NumeroCompteContrepartie ON fac.JournalComptable (NumeroCompteContrepartie) WHERE NumeroCompteContrepartie IS NOT NULL;
CREATE INDEX IX_JournalComptable_IdCompte ON fac.JournalComptable (IdCompte) WHERE IdCompte IS NOT NULL;

CREATE TABLE fac.ExerciceComptable (
    Code nvarchar(20) NOT NULL CONSTRAINT PK_ExerciceComptable PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_ExerciceComptable_EstActif DEFAULT 1,
    DateOuverture date NOT NULL,
    DateCloture date NULL,                  -- son dernier jour, compris
    EtatComptable nvarchar(20) NOT NULL CONSTRAINT DF_ExerciceComptable_EtatComptable DEFAULT N'Ouvert'
        CONSTRAINT CK_ExerciceComptable_EtatComptable CHECK (EtatComptable IN (N'Ouvert', N'Pré-clôturé', N'Clôturé'))
);

CREATE TABLE fac.CompteurPiece (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_CompteurPiece PRIMARY KEY,
    CodeCompteur nvarchar(20) NOT NULL,
    CodeExercice nvarchar(20) NOT NULL CONSTRAINT FK_CompteurPiece_ExerciceComptable REFERENCES fac.ExerciceComptable (Code),
    DernierNumero int NOT NULL CONSTRAINT DF_CompteurPiece_DernierNumero DEFAULT 0,
    IdV2 nvarchar(41) NULL,
    CONSTRAINT UQ_CompteurPiece_CodeCompteur_CodeExercice UNIQUE (CodeCompteur, CodeExercice)
);
CREATE UNIQUE INDEX UX_CompteurPiece_IdV2 ON fac.CompteurPiece (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_CompteurPiece_CodeExercice ON fac.CompteurPiece (CodeExercice);

CREATE TABLE fac.Fournisseur (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Fournisseur PRIMARY KEY,
    Code nvarchar(8) NOT NULL,
    Designation nvarchar(100) NULL,
    NumeroCompte nvarchar(20) NULL CONSTRAINT FK_Fournisseur_Compte REFERENCES fac.Compte (Code),
    IdAdresse int NULL CONSTRAINT FK_Fournisseur_Adresse REFERENCES rcs.Adresse (Id),
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_Fournisseur_IdV2 ON fac.Fournisseur (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_Fournisseur_NumeroCompte ON fac.Fournisseur (NumeroCompte) WHERE NumeroCompte IS NOT NULL;
CREATE INDEX IX_Fournisseur_IdAdresse ON fac.Fournisseur (IdAdresse) WHERE IdAdresse IS NOT NULL;

CREATE TABLE fac.LigneEcriture (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_LigneEcriture PRIMARY KEY,
    CodeExercice nvarchar(20) NOT NULL CONSTRAINT FK_LigneEcriture_ExerciceComptable REFERENCES fac.ExerciceComptable (Code),
    CodeJournal nvarchar(20) NOT NULL CONSTRAINT FK_LigneEcriture_JournalComptable REFERENCES fac.JournalComptable (Code),
    NumeroPiece int NOT NULL,
    NumeroCompte nvarchar(20) NOT NULL CONSTRAINT FK_LigneEcriture_Compte REFERENCES fac.Compte (Code),
    DateComptable date NOT NULL,
    Libelle nvarchar(255) NULL,
    Debit decimal(19,4) NOT NULL CONSTRAINT DF_LigneEcriture_Debit DEFAULT 0,
    Credit decimal(19,4) NOT NULL CONSTRAINT DF_LigneEcriture_Credit DEFAULT 0,
    Reference nvarchar(255) NULL,
    EstModifiable bit NOT NULL CONSTRAINT DF_LigneEcriture_EstModifiable DEFAULT 1,
    PointeLe datetime2(3) NULL,
    ReferencePointage nvarchar(255) NULL,
    DateOrigine date NULL,                  -- une ligne reportee d'un exercice a l'autre garde la date de la premiere
    TexteValidationTva nvarchar(50) NULL,
    IdFournisseur int NULL CONSTRAINT FK_LigneEcriture_Fournisseur REFERENCES fac.Fournisseur (Id),   -- a payer par lettre-cheque
    LettreChequeEditeeLe datetime2(3) NULL,
    CreeLe datetime2(3) NOT NULL,
    ModifieLe datetime2(3) NOT NULL,
    IdCompte int NULL CONSTRAINT FK_LigneEcriture_Compte_IdCompte REFERENCES soc.Compte (Id),
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_LigneEcriture_IdV2 ON fac.LigneEcriture (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_LigneEcriture_CodeExercice ON fac.LigneEcriture (CodeExercice, CodeJournal, DateComptable) INCLUDE (NumeroCompte, NumeroPiece, Libelle, Debit, Credit, Reference);
CREATE INDEX IX_LigneEcriture_CodeJournal ON fac.LigneEcriture (CodeJournal);
CREATE INDEX IX_LigneEcriture_NumeroCompte ON fac.LigneEcriture (NumeroCompte, CodeExercice);
CREATE INDEX IX_LigneEcriture_IdFournisseur ON fac.LigneEcriture (IdFournisseur) WHERE IdFournisseur IS NOT NULL;
CREATE INDEX IX_LigneEcriture_IdCompte ON fac.LigneEcriture (IdCompte) WHERE IdCompte IS NOT NULL;

CREATE TABLE fac.ModeleEcriture (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_ModeleEcriture PRIMARY KEY,
    Libelle nvarchar(128) NULL,
    DateProchaine date NULL,
    DateFin date NULL,
    PeriodeNombre int NULL,
    PeriodeType nvarchar(1) NULL,           -- 1 jour, 2 semaine, 3 mois, 4 annee
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_ModeleEcriture_IdV2 ON fac.ModeleEcriture (IdV2) WHERE IdV2 IS NOT NULL;

CREATE TABLE fac.LigneModeleEcriture (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_LigneModeleEcriture PRIMARY KEY,
    IdModeleEcriture int NOT NULL CONSTRAINT FK_LigneModeleEcriture_ModeleEcriture REFERENCES fac.ModeleEcriture (Id),
    CodeJournal nvarchar(20) NOT NULL CONSTRAINT FK_LigneModeleEcriture_JournalComptable REFERENCES fac.JournalComptable (Code),
    NumeroCompte nvarchar(20) NOT NULL CONSTRAINT FK_LigneModeleEcriture_Compte REFERENCES fac.Compte (Code),
    Libelle nvarchar(255) NULL,
    Debit decimal(19,4) NULL,
    Credit decimal(19,4) NULL,
    Reference nvarchar(255) NULL,
    IdFournisseur int NULL CONSTRAINT FK_LigneModeleEcriture_Fournisseur REFERENCES fac.Fournisseur (Id),
    CreeLe datetime2(3) NOT NULL,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_LigneModeleEcriture_IdV2 ON fac.LigneModeleEcriture (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_LigneModeleEcriture_IdModeleEcriture ON fac.LigneModeleEcriture (IdModeleEcriture);
CREATE INDEX IX_LigneModeleEcriture_CodeJournal ON fac.LigneModeleEcriture (CodeJournal);
CREATE INDEX IX_LigneModeleEcriture_NumeroCompte ON fac.LigneModeleEcriture (NumeroCompte);
CREATE INDEX IX_LigneModeleEcriture_IdFournisseur ON fac.LigneModeleEcriture (IdFournisseur) WHERE IdFournisseur IS NOT NULL;
