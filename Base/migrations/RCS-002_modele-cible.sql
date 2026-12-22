-- apres: RCS-001_diligences, REF-002_modele-cible, SOC-001_comptes
-- RCS-002 -- LES DILIGENCES ET RELANCES AU MODELE CIBLE (lot 16 du plan-ed72ac5b, 22/12/2026 ; docs/reconstruction/modele-v3/modele-cible.md §§ 2.3 et 4.4).
--   1. Les 5 listes de codes prennent leur forme unique (REF-002, en tete). Un groupe et une gestion se designent par leur code, plus par un numero ;
--   2. chaque cle entiere devient IDENTITY et garde ses numeros : MAX + 1 redonnait celui d'une ligne supprimee (regles.md R13) ;
--   3. rcs.ReglageDiligence remplace trois tables nom/valeur (gestion, groupe, nature), avec le niveau vise. L'import la remplit : elle est neuve ;
--   4. LES CODES ONT LEUR CLE. Comptes dans RIG_DEV (SELECT seul, 22/12/2026 ; 156 699 diligences, 213 827 relances) :
--        nature 0 hors liste, motif 0 : cles etrangeres ;
--        type de relance : IDBE (456 relances) manque a la liste V2, alors que RIG v2 et la V3 l'ecrivent pour chaque injonction des beneficiaires
--        effectifs (NatureDiligence.cs:18-24) : il entre dans la liste ;
--        etat de la diligence (liste fermee 1, 8, 9) et etat de la relance (0 a 6, 8) : CHECK, libelles dans le code (LecteurDiligencesRcs.cs). « N » en
--        plus dans les deux : une diligence de RIG_DEV le porte, dans ses deux etats ; la refuser arreterait l'import d'un greffe pour une ligne.
--      Un code qu'un autre greffe porterait hors de sa liste s'y ajoute a l'import (CodesHorsListe, Serveur/Import/OrigineV2.cs) ;
--   5. non repris, avec leur raison dans ReglesDiligencesRcs.cs : le texte des relances, l'envoi a Infogreffe (edi.Transmission, lot 24)...

SELECT * INTO #GestionDiligence FROM rcs.GestionDiligence;
SELECT * INTO #GroupeDiligence FROM rcs.GroupeDiligence;
SELECT * INTO #NatureDiligence FROM rcs.NatureDiligence;
SELECT * INTO #TypeRelance FROM rcs.TypeRelance;
SELECT * INTO #MotifDiligence FROM rcs.MotifDiligence;
SELECT * INTO #IndicateurNatureDiligence FROM rcs.IndicateurNatureDiligence;
SELECT * INTO #ParametreDiligence FROM rcs.ParametreDiligence;
SELECT * INTO #Diligence FROM rcs.Diligence;
SELECT * INTO #Relance FROM rcs.Relance;
SELECT * INTO #DiligenceExclue FROM rcs.DiligenceExclue;

DROP TABLE rcs.Relance, rcs.Diligence, rcs.ParametreDiligence, rcs.DiligenceExclue, rcs.IndicateurNatureDiligence,
           rcs.ParametreNatureDiligence, rcs.ParametreGroupeDiligence, rcs.ParametreGestionDiligence, rcs.NatureDiligence, rcs.GroupeDiligence,
           rcs.GestionDiligence, rcs.TypeRelance, rcs.MotifDiligence, rcs.EtatDiligence, rcs.EtatRelance;
GO

CREATE TABLE rcs.GestionDiligence (
    Code nvarchar(64) NOT NULL CONSTRAINT PK_GestionDiligence PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_GestionDiligence_EstActif DEFAULT 1
);

CREATE TABLE rcs.GroupeDiligence (
    Code nvarchar(50) NOT NULL CONSTRAINT PK_GroupeDiligence PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_GroupeDiligence_EstActif DEFAULT 1,
    GestionDiligence nvarchar(64) NOT NULL
);

CREATE TABLE rcs.NatureDiligence (
    Code nvarchar(10) NOT NULL CONSTRAINT PK_NatureDiligence PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_NatureDiligence_EstActif DEFAULT 1,
    GroupeDiligence nvarchar(50) NULL,
    GestionDiligence nvarchar(64) NULL
);

CREATE TABLE rcs.TypeRelance (
    Code nvarchar(16) NOT NULL CONSTRAINT PK_TypeRelance PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_TypeRelance_EstActif DEFAULT 1
);

CREATE TABLE rcs.MotifDiligence (
    Code nvarchar(5) NOT NULL CONSTRAINT PK_MotifDiligence PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_MotifDiligence_EstActif DEFAULT 1
);

CREATE TABLE rcs.IndicateurNatureDiligence (
    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_IndicateurNatureDiligence PRIMARY KEY,
    NatureDiligence nvarchar(10) NOT NULL,
    DateHeure datetime2(3) NOT NULL,
    NombreARelancer int NULL,
    NombreAEnjoindre int NULL,
    NombreARadier int NULL,
    DerniereRelanceLe datetime2(3) NULL,
    DerniereInjonctionLe datetime2(3) NULL,
    DerniereRadiationLe datetime2(3) NULL,
    IdV2 int NULL
);

CREATE TABLE rcs.ParametreDiligence (
    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_ParametreDiligence PRIMARY KEY,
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
    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_Diligence PRIMARY KEY,
    IdActionRcs int NULL,
    OrigineInformation nvarchar(3) NULL,
    NatureDiligence nvarchar(10) NOT NULL,
    MotifDiligence nvarchar(5) NULL,
    EtatDiligence nvarchar(1) NULL CONSTRAINT CK_Diligence_EtatDiligence CHECK (EtatDiligence IN (N'1', N'8', N'9', N'N')),  -- 1 en cours, 8 clos non regularise, 9 clos regularise ; N : voir en tete
    EtatRelance nvarchar(1) NULL CONSTRAINT CK_Diligence_EtatRelance CHECK (EtatRelance IN (N'0', N'1', N'2', N'3', N'4', N'5', N'6', N'8', N'N')),  -- 0 non pertinent, pair : relance faite, impair : relance a faire ; N : voir en tete
    DateRegularisation datetime2(3) NULL,
    EtatEdi nvarchar(2) NULL,
    IdParametreDiligence int NULL,
    ValeurAttendue nvarchar(max) NULL,
    IdV2 int NULL
);

CREATE TABLE rcs.Relance (
    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_Relance PRIMARY KEY,
    IdDiligence int NOT NULL,
    NumeroOrdre smallint NOT NULL,
    Auteur nvarchar(1) NULL,
    Intervenant nvarchar(1) NOT NULL CONSTRAINT DF_Relance_Intervenant DEFAULT N'1',
    DateRelance datetime2(3) NOT NULL,
    TypeRelance nvarchar(16) NOT NULL,
    DateLimite datetime2(3) NULL,
    EstFacturee bit NOT NULL CONSTRAINT DF_Relance_EstFacturee DEFAULT 0,
    IdInstance int NULL,
    TypeDocument nvarchar(10) NULL,
    IdV2 int NULL
);

CREATE TABLE rcs.DiligenceExclue (
    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_DiligenceExclue PRIMARY KEY,
    IdDossier int NOT NULL,
    IdExercice int NULL,
    NatureDiligence nvarchar(10) NOT NULL,
    ExclueLe datetime2(3) NOT NULL,
    IdCompte int NULL,
    IdV2 int NULL
);

-- Un reglage d'une gestion, d'un groupe ou d'une nature de diligences (V2 : NATURE_DILIGENCE_GESTION_PARAM, _GROUPE_PARAM, _PARAM). Niveau dit de quoi ; un
-- reglage de gestion peut ne valoir que pour une nature (« INJ », « SDCA » : SansRelance). Un meme nom revient par ecran et par rang de relance (Ordre).
CREATE TABLE rcs.ReglageDiligence (
    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_ReglageDiligence PRIMARY KEY,
    Niveau nvarchar(7) NOT NULL CONSTRAINT CK_ReglageDiligence_Niveau CHECK (Niveau IN (N'Gestion', N'Groupe', N'Nature')),
    GestionDiligence nvarchar(64) NULL,
    GroupeDiligence nvarchar(50) NULL,
    NatureDiligence nvarchar(10) NULL,
    CodeProcessus nvarchar(64) NULL,
    TypeParametre nvarchar(32) NULL,
    Nom nvarchar(128) NOT NULL,
    Ordre int NULL,
    Valeur nvarchar(max) NOT NULL,
    Libelle nvarchar(128) NULL,
    TableV2 nvarchar(128) NULL,
    IdV2 int NULL,
    CONSTRAINT CK_ReglageDiligence_Vise CHECK ((Niveau = N'Gestion' AND GestionDiligence IS NOT NULL AND GroupeDiligence IS NULL)
                                            OR (Niveau = N'Groupe' AND GroupeDiligence IS NOT NULL AND GestionDiligence IS NULL AND NatureDiligence IS NULL)
                                            OR (Niveau = N'Nature' AND NatureDiligence IS NOT NULL AND GestionDiligence IS NULL AND GroupeDiligence IS NULL))
);
GO

INSERT INTO rcs.GestionDiligence (Code, Libelle)
SELECT x.TypeGestion AS Code, x.Libelle
FROM #GestionDiligence AS x;

INSERT INTO rcs.GroupeDiligence (Code, Libelle, Ordre, EstActif, GestionDiligence)
SELECT x.Code, x.Libelle, x.NumeroOrdre AS Ordre, x.EstActif, (SELECT p.TypeGestion FROM #GestionDiligence AS p WHERE p.Id = x.IdGestionDiligence) AS GestionDiligence
FROM #GroupeDiligence AS x;

INSERT INTO rcs.NatureDiligence (Code, Libelle, LibelleAbrege, LibelleEdition, LibelleDeveloppe, EstActif, GroupeDiligence, GestionDiligence)
SELECT x.Code, x.LibelleEcran AS Libelle, x.EditionAbregee AS LibelleAbrege, x.EditionSimplifiee AS LibelleEdition, x.EditionDeveloppee AS LibelleDeveloppe,
       x.EstUtilisableEnSaisie AS EstActif, (SELECT p.Code FROM #GroupeDiligence AS p WHERE p.Id = x.IdGroupeDiligence) AS GroupeDiligence,
       (SELECT p.TypeGestion FROM #GestionDiligence AS p WHERE p.Id = x.IdGestionDiligence) AS GestionDiligence
FROM #NatureDiligence AS x;

INSERT INTO rcs.TypeRelance (Code, Libelle, LibelleAbrege, LibelleEdition, LibelleDeveloppe, EstActif)
SELECT x.Code, x.LibelleEcran AS Libelle, x.EditionAbregee AS LibelleAbrege, x.EditionSimplifiee AS LibelleEdition, x.EditionDeveloppee AS LibelleDeveloppe,
       x.EstUtilisableEnSaisie AS EstActif
FROM #TypeRelance AS x;

INSERT INTO rcs.MotifDiligence (Code, Libelle, LibelleAbrege, LibelleEdition, LibelleDeveloppe, EstActif)
SELECT x.Code, x.LibelleEcran AS Libelle, x.EditionAbregee AS LibelleAbrege, x.EditionSimplifiee AS LibelleEdition, x.EditionDeveloppee AS LibelleDeveloppe,
       x.EstUtilisableEnSaisie AS EstActif
FROM #MotifDiligence AS x;

SET IDENTITY_INSERT rcs.IndicateurNatureDiligence ON;
INSERT INTO rcs.IndicateurNatureDiligence (Id, NatureDiligence, DateHeure, NombreARelancer, NombreAEnjoindre, NombreARadier, DerniereRelanceLe,
       DerniereInjonctionLe, DerniereRadiationLe, IdV2)
SELECT x.Id, x.NatureDiligence, x.DateHeure, x.NombreARelancer, x.NombreAEnjoindre, x.NombreARadier, x.DerniereRelanceLe, x.DerniereInjonctionLe,
       x.DerniereRadiationLe, x.IdV2
FROM #IndicateurNatureDiligence AS x;
SET IDENTITY_INSERT rcs.IndicateurNatureDiligence OFF;

SET IDENTITY_INSERT rcs.ParametreDiligence ON;
INSERT INTO rcs.ParametreDiligence (Id, AEditionsDifferees, NonDistribue, AAstreinte, TauxAstreinte, Npai, RetraitRole, RetraitRoleMentionNpai,
       RetraitRoleMentionDepot, RetraitRoleOrdonnanceNpai, RetraitRoleOrdonnanceDepot, EstTarifee, IdV2)
SELECT x.Id, x.AEditionsDifferees, x.NonDistribue, x.AAstreinte, x.TauxAstreinte, x.Npai, x.RetraitRole, x.RetraitRoleMentionNpai, x.RetraitRoleMentionDepot,
       x.RetraitRoleOrdonnanceNpai, x.RetraitRoleOrdonnanceDepot, x.EstTarifee, x.IdV2
FROM #ParametreDiligence AS x;
SET IDENTITY_INSERT rcs.ParametreDiligence OFF;

SET IDENTITY_INSERT rcs.Diligence ON;
INSERT INTO rcs.Diligence (Id, IdActionRcs, OrigineInformation, NatureDiligence, MotifDiligence, EtatDiligence, EtatRelance, DateRegularisation, EtatEdi,
       IdParametreDiligence, ValeurAttendue, IdV2)
SELECT x.Id, x.IdActionRcs, x.OrigineInformation, x.NatureDiligence, x.MotifDiligence, x.EtatDiligence, x.EtatRelance, x.DateRegularisation, x.EtatEdi,
       x.IdParametreDiligence, x.ValeurAttendue, x.IdV2
FROM #Diligence AS x;
SET IDENTITY_INSERT rcs.Diligence OFF;

SET IDENTITY_INSERT rcs.Relance ON;
INSERT INTO rcs.Relance (Id, IdDiligence, NumeroOrdre, Auteur, Intervenant, DateRelance, TypeRelance, DateLimite, EstFacturee, IdInstance, TypeDocument, IdV2)
SELECT x.Id, x.IdDiligence, x.NumeroOrdre, x.Auteur, x.Intervenant, x.DateRelance, x.TypeRelance, x.DateLimite, x.EstFacturee, x.IdInstance, x.TypeDocument, x.IdV2
FROM #Relance AS x;
SET IDENTITY_INSERT rcs.Relance OFF;

SET IDENTITY_INSERT rcs.DiligenceExclue ON;
INSERT INTO rcs.DiligenceExclue (Id, IdDossier, IdExercice, NatureDiligence, ExclueLe, IdCompte, IdV2)
SELECT x.Id, x.IdDossier, x.IdExercice, x.NatureDiligence, x.ExclueLe, (SELECT c.Id FROM soc.Compte AS c WHERE c.IdV2 = x.IdUtilisateur) AS IdCompte, x.IdV2
FROM #DiligenceExclue AS x;
SET IDENTITY_INSERT rcs.DiligenceExclue OFF;

-- Les codes que des lignes portent sans que leur liste les ait. IDBE a son libelle ; un autre porte son code, inactif (jamais propose a la saisie).
INSERT INTO rcs.TypeRelance (Code, Libelle, EstActif)
SELECT N'IDBE', N'Injonction de DBE', 1 WHERE EXISTS (SELECT 1 FROM rcs.TypeRelance) AND NOT EXISTS (SELECT 1 FROM rcs.TypeRelance WHERE Code = N'IDBE');
INSERT INTO rcs.TypeRelance (Code, Libelle, EstActif)
SELECT DISTINCT RTRIM(r.TypeRelance), RTRIM(r.TypeRelance), 0 FROM rcs.Relance AS r WHERE NOT EXISTS (SELECT 1 FROM rcs.TypeRelance AS t WHERE t.Code = r.TypeRelance);
INSERT INTO rcs.MotifDiligence (Code, Libelle, EstActif)
SELECT DISTINCT RTRIM(d.MotifDiligence), RTRIM(d.MotifDiligence), 0 FROM rcs.Diligence AS d
WHERE d.MotifDiligence IS NOT NULL AND NOT EXISTS (SELECT 1 FROM rcs.MotifDiligence AS t WHERE t.Code = d.MotifDiligence);
INSERT INTO rcs.NatureDiligence (Code, Libelle, EstActif)
SELECT DISTINCT RTRIM(d.NatureDiligence), RTRIM(d.NatureDiligence), 0 FROM (SELECT NatureDiligence FROM rcs.Diligence UNION SELECT NatureDiligence FROM rcs.DiligenceExclue) AS d
WHERE NOT EXISTS (SELECT 1 FROM rcs.NatureDiligence AS t WHERE t.Code = d.NatureDiligence);

CREATE INDEX IX_GroupeDiligence_GestionDiligence ON rcs.GroupeDiligence (GestionDiligence);
CREATE INDEX IX_NatureDiligence_GestionDiligence ON rcs.NatureDiligence (GestionDiligence);
CREATE INDEX IX_NatureDiligence_GroupeDiligence ON rcs.NatureDiligence (GroupeDiligence);
CREATE UNIQUE INDEX UX_IndicateurNatureDiligence_IdV2 ON rcs.IndicateurNatureDiligence (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_IndicateurNatureDiligence_NatureDiligence ON rcs.IndicateurNatureDiligence (NatureDiligence);
CREATE UNIQUE INDEX UX_ParametreDiligence_IdV2 ON rcs.ParametreDiligence (IdV2) WHERE IdV2 IS NOT NULL;
CREATE UNIQUE INDEX UX_Diligence_IdV2 ON rcs.Diligence (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_Diligence_IdActionRcs ON rcs.Diligence (IdActionRcs);
CREATE INDEX IX_Diligence_NatureDiligence ON rcs.Diligence (NatureDiligence);
CREATE INDEX IX_Diligence_MotifDiligence ON rcs.Diligence (MotifDiligence);
CREATE INDEX IX_Diligence_IdParametreDiligence ON rcs.Diligence (IdParametreDiligence);
CREATE UNIQUE INDEX UX_Relance_IdV2 ON rcs.Relance (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_Relance_IdInstance ON rcs.Relance (IdInstance) WHERE IdInstance IS NOT NULL;
CREATE INDEX IX_Relance_IdDiligence ON rcs.Relance (IdDiligence);
CREATE INDEX IX_Relance_TypeRelance ON rcs.Relance (TypeRelance);
CREATE UNIQUE INDEX UX_DiligenceExclue_IdV2 ON rcs.DiligenceExclue (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_DiligenceExclue_IdDossier ON rcs.DiligenceExclue (IdDossier);
CREATE INDEX IX_DiligenceExclue_NatureDiligence ON rcs.DiligenceExclue (NatureDiligence);
CREATE INDEX IX_DiligenceExclue_IdCompte ON rcs.DiligenceExclue (IdCompte);
CREATE UNIQUE INDEX UX_ReglageDiligence_IdV2 ON rcs.ReglageDiligence (TableV2, IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_ReglageDiligence_GestionDiligence ON rcs.ReglageDiligence (GestionDiligence);
CREATE INDEX IX_ReglageDiligence_GroupeDiligence ON rcs.ReglageDiligence (GroupeDiligence);
CREATE INDEX IX_ReglageDiligence_NatureDiligence ON rcs.ReglageDiligence (NatureDiligence, Nom);

ALTER TABLE rcs.GroupeDiligence ADD CONSTRAINT FK_GroupeDiligence_GestionDiligence FOREIGN KEY (GestionDiligence) REFERENCES rcs.GestionDiligence (Code);
ALTER TABLE rcs.NatureDiligence ADD CONSTRAINT FK_NatureDiligence_GestionDiligence FOREIGN KEY (GestionDiligence) REFERENCES rcs.GestionDiligence (Code);
ALTER TABLE rcs.NatureDiligence ADD CONSTRAINT FK_NatureDiligence_GroupeDiligence FOREIGN KEY (GroupeDiligence) REFERENCES rcs.GroupeDiligence (Code);
ALTER TABLE rcs.IndicateurNatureDiligence ADD CONSTRAINT FK_IndicateurNatureDiligence_NatureDiligence FOREIGN KEY (NatureDiligence) REFERENCES rcs.NatureDiligence (Code);
ALTER TABLE rcs.Diligence ADD CONSTRAINT FK_Diligence_NatureDiligence FOREIGN KEY (NatureDiligence) REFERENCES rcs.NatureDiligence (Code);
ALTER TABLE rcs.Diligence ADD CONSTRAINT FK_Diligence_MotifDiligence FOREIGN KEY (MotifDiligence) REFERENCES rcs.MotifDiligence (Code);
ALTER TABLE rcs.Diligence ADD CONSTRAINT FK_Diligence_ParametreDiligence FOREIGN KEY (IdParametreDiligence) REFERENCES rcs.ParametreDiligence (Id);
ALTER TABLE rcs.Relance ADD CONSTRAINT FK_Relance_Diligence FOREIGN KEY (IdDiligence) REFERENCES rcs.Diligence (Id);
ALTER TABLE rcs.Relance ADD CONSTRAINT FK_Relance_TypeRelance FOREIGN KEY (TypeRelance) REFERENCES rcs.TypeRelance (Code);
ALTER TABLE rcs.DiligenceExclue ADD CONSTRAINT FK_DiligenceExclue_NatureDiligence FOREIGN KEY (NatureDiligence) REFERENCES rcs.NatureDiligence (Code);
ALTER TABLE rcs.DiligenceExclue ADD CONSTRAINT FK_DiligenceExclue_Compte FOREIGN KEY (IdCompte) REFERENCES soc.Compte (Id);
ALTER TABLE rcs.ReglageDiligence ADD CONSTRAINT FK_ReglageDiligence_GestionDiligence FOREIGN KEY (GestionDiligence) REFERENCES rcs.GestionDiligence (Code);
ALTER TABLE rcs.ReglageDiligence ADD CONSTRAINT FK_ReglageDiligence_GroupeDiligence FOREIGN KEY (GroupeDiligence) REFERENCES rcs.GroupeDiligence (Code);
ALTER TABLE rcs.ReglageDiligence ADD CONSTRAINT FK_ReglageDiligence_NatureDiligence FOREIGN KEY (NatureDiligence) REFERENCES rcs.NatureDiligence (Code);
