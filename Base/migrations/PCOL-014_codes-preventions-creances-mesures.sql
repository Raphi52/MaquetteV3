-- PCOL-014 : LES CODES DES PREVENTIONS, DES CREANCES ET DES MESURES (lot 22 du plan-ed72ac5b, 31/12/2026 ; docs/reconstruction/modele-v3/procedures.md).
-- apres: PCOL-013
--
-- Dix listes de RIG v2 a la forme unique (modele-cible.md § 2.3), avec les seuls reglages que l'application lit, et les origines d'une instance dematerialisee.

-- ETAT_CREANCE : ou en est une creance (admise, contestee, rejetee...).
CREATE TABLE pcol.EtatCreance (
    Code nvarchar(5) NOT NULL CONSTRAINT PK_EtatCreance PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_EtatCreance_EstActif DEFAULT 1
);

-- TYPE_MESURE : ce que le tribunal ordonne pour s'instruire (expertise, constatation, mediation...).
CREATE TABLE pcol.TypeMesure (
    Code nvarchar(5) NOT NULL CONSTRAINT PK_TypeMesure PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_TypeMesure_EstActif DEFAULT 1
);

-- TYPE_OPERATION : une consignation, une taxation, un versement a l'expert.
CREATE TABLE pcol.TypeOperationMesure (
    Code nvarchar(10) NOT NULL CONSTRAINT PK_TypeOperationMesure PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_TypeOperationMesure_EstActif DEFAULT 1,
    TypeEvenement nvarchar(10) NULL CONSTRAINT FK_TypeOperationMesure_TypeEvenement REFERENCES pcol.TypeEvenement (Code)  -- l'evenement que l'operation ajoute au dossier
);

-- TYPE_PARTICIPANT : a quel titre une personne intervient dans une mesure.
CREATE TABLE pcol.TypeParticipant (
    Code nvarchar(5) NOT NULL CONSTRAINT PK_TypeParticipant PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_TypeParticipant_EstActif DEFAULT 1
);

-- TYPE_PRV : mandat ad hoc, conciliation, prevention.
CREATE TABLE pcol.TypePrevention (
    Code nvarchar(5) NOT NULL CONSTRAINT PK_TypePrevention PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_TypePrevention_EstActif DEFAULT 1
);

-- CODE_CHIFFRE : ce que mesure un chiffre libre d'une procedure.
CREATE TABLE pcol.TypeChiffre (
    Code nvarchar(10) NOT NULL CONSTRAINT PK_TypeChiffre PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_TypeChiffre_EstActif DEFAULT 1,
    EstTaxe bit NOT NULL CONSTRAINT DF_TypeChiffre_EstTaxe DEFAULT 0,
    EstAcompte bit NOT NULL CONSTRAINT DF_TypeChiffre_EstAcompte DEFAULT 0
);

-- CODE_ETAPE_CALENDRIER : une etape du calendrier de procedure (conclusions, replique, cloture...).
CREATE TABLE pcol.TypeEtapeCalendrier (
    Code nvarchar(10) NOT NULL CONSTRAINT PK_TypeEtapeCalendrier PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_TypeEtapeCalendrier_EstActif DEFAULT 1
);

-- MODE_PRESENTATION : comment une partie comparait, et l'exemplaire de la decision qui revient a chacun.
CREATE TABLE pcol.ModePresentation (
    Code nvarchar(3) NOT NULL CONSTRAINT PK_ModePresentation PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_ModePresentation_EstActif DEFAULT 1,
    AvecRepresentant bit NOT NULL CONSTRAINT DF_ModePresentation_AvecRepresentant DEFAULT 0,
    AvecAssistant bit NOT NULL CONSTRAINT DF_ModePresentation_AvecAssistant DEFAULT 0,
    DocumentDemandeur nvarchar(5) NULL,
    DocumentDefendeur nvarchar(5) NULL,
    DocumentMandataireDemandeur nvarchar(5) NULL,
    DocumentMandataireDefendeur nvarchar(5) NULL
);

-- QUALIF_JURIDICTION : en quelle qualite le tribunal est saisi.
CREATE TABLE pcol.QualiteJuridiction (
    Code nvarchar(3) NOT NULL CONSTRAINT PK_QualiteJuridiction PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_QualiteJuridiction_EstActif DEFAULT 1
);

-- QUALIF_PROCEDURE : la nature de la procedure suivie.
CREATE TABLE pcol.QualiteProcedure (
    Code nvarchar(3) NOT NULL CONSTRAINT PK_QualiteProcedure PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_QualiteProcedure_EstActif DEFAULT 1
);

-- DEMAT_ORIGINE : par quel canal une instance est arrivee.
CREATE TABLE pcol.OrigineInstance (
    Code nvarchar(40) NOT NULL CONSTRAINT PK_OrigineInstance PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_OrigineInstance_EstActif DEFAULT 1,
    EstTribunalDigital bit NOT NULL CONSTRAINT DF_OrigineInstance_EstTribunalDigital DEFAULT 0
);
CREATE INDEX IX_TypeOperationMesure_TypeEvenement ON pcol.TypeOperationMesure (TypeEvenement) WHERE TypeEvenement IS NOT NULL;
GO

-- ---------------------------------------------------------------------------------------------------- Ceux qui les nommaient deja
-- Une base deja importee recoit les cles sans relire ses lignes, l'import suivant les rend fiables (comme PCOL-010).
UPDATE pcol.Instance SET QualiteJuridiction = NULL WHERE QualiteJuridiction = N'';
CREATE INDEX IX_Instance_QualiteJuridiction ON pcol.Instance (QualiteJuridiction) WHERE QualiteJuridiction IS NOT NULL;
IF EXISTS (SELECT 1 FROM pcol.Instance WHERE QualiteJuridiction IS NOT NULL)
    ALTER TABLE pcol.Instance WITH NOCHECK ADD CONSTRAINT FK_Instance_QualiteJuridiction FOREIGN KEY (QualiteJuridiction) REFERENCES pcol.QualiteJuridiction (Code);
ELSE
    ALTER TABLE pcol.Instance ADD CONSTRAINT FK_Instance_QualiteJuridiction FOREIGN KEY (QualiteJuridiction) REFERENCES pcol.QualiteJuridiction (Code);
UPDATE pcol.Instance SET QualiteProcedure = NULL WHERE QualiteProcedure = N'';
CREATE INDEX IX_Instance_QualiteProcedure ON pcol.Instance (QualiteProcedure) WHERE QualiteProcedure IS NOT NULL;
IF EXISTS (SELECT 1 FROM pcol.Instance WHERE QualiteProcedure IS NOT NULL)
    ALTER TABLE pcol.Instance WITH NOCHECK ADD CONSTRAINT FK_Instance_QualiteProcedure FOREIGN KEY (QualiteProcedure) REFERENCES pcol.QualiteProcedure (Code);
ELSE
    ALTER TABLE pcol.Instance ADD CONSTRAINT FK_Instance_QualiteProcedure FOREIGN KEY (QualiteProcedure) REFERENCES pcol.QualiteProcedure (Code);
UPDATE pcol.Instance SET OrigineInstance = NULL WHERE OrigineInstance = N'';
CREATE INDEX IX_Instance_OrigineInstance ON pcol.Instance (OrigineInstance) WHERE OrigineInstance IS NOT NULL;
IF EXISTS (SELECT 1 FROM pcol.Instance WHERE OrigineInstance IS NOT NULL)
    ALTER TABLE pcol.Instance WITH NOCHECK ADD CONSTRAINT FK_Instance_OrigineInstance FOREIGN KEY (OrigineInstance) REFERENCES pcol.OrigineInstance (Code);
ELSE
    ALTER TABLE pcol.Instance ADD CONSTRAINT FK_Instance_OrigineInstance FOREIGN KEY (OrigineInstance) REFERENCES pcol.OrigineInstance (Code);
UPDATE pcol.TypeAffaire SET QualiteJuridiction = NULL WHERE QualiteJuridiction = N'';
CREATE INDEX IX_TypeAffaire_QualiteJuridiction ON pcol.TypeAffaire (QualiteJuridiction) WHERE QualiteJuridiction IS NOT NULL;
IF EXISTS (SELECT 1 FROM pcol.TypeAffaire WHERE QualiteJuridiction IS NOT NULL)
    ALTER TABLE pcol.TypeAffaire WITH NOCHECK ADD CONSTRAINT FK_TypeAffaire_QualiteJuridiction FOREIGN KEY (QualiteJuridiction) REFERENCES pcol.QualiteJuridiction (Code);
ELSE
    ALTER TABLE pcol.TypeAffaire ADD CONSTRAINT FK_TypeAffaire_QualiteJuridiction FOREIGN KEY (QualiteJuridiction) REFERENCES pcol.QualiteJuridiction (Code);
UPDATE pcol.TypeAffaire SET QualiteProcedure = NULL WHERE QualiteProcedure = N'';
CREATE INDEX IX_TypeAffaire_QualiteProcedure ON pcol.TypeAffaire (QualiteProcedure) WHERE QualiteProcedure IS NOT NULL;
IF EXISTS (SELECT 1 FROM pcol.TypeAffaire WHERE QualiteProcedure IS NOT NULL)
    ALTER TABLE pcol.TypeAffaire WITH NOCHECK ADD CONSTRAINT FK_TypeAffaire_QualiteProcedure FOREIGN KEY (QualiteProcedure) REFERENCES pcol.QualiteProcedure (Code);
ELSE
    ALTER TABLE pcol.TypeAffaire ADD CONSTRAINT FK_TypeAffaire_QualiteProcedure FOREIGN KEY (QualiteProcedure) REFERENCES pcol.QualiteProcedure (Code);
UPDATE pcol.VoieRecours SET QualiteJuridiction = NULL WHERE QualiteJuridiction = N'';
CREATE INDEX IX_VoieRecours_QualiteJuridiction ON pcol.VoieRecours (QualiteJuridiction) WHERE QualiteJuridiction IS NOT NULL;
IF EXISTS (SELECT 1 FROM pcol.VoieRecours WHERE QualiteJuridiction IS NOT NULL)
    ALTER TABLE pcol.VoieRecours WITH NOCHECK ADD CONSTRAINT FK_VoieRecours_QualiteJuridiction FOREIGN KEY (QualiteJuridiction) REFERENCES pcol.QualiteJuridiction (Code);
ELSE
    ALTER TABLE pcol.VoieRecours ADD CONSTRAINT FK_VoieRecours_QualiteJuridiction FOREIGN KEY (QualiteJuridiction) REFERENCES pcol.QualiteJuridiction (Code);
UPDATE pcol.TypeDecision SET TypeMesure = NULL WHERE TypeMesure = N'';
CREATE INDEX IX_TypeDecision_TypeMesure ON pcol.TypeDecision (TypeMesure) WHERE TypeMesure IS NOT NULL;
IF EXISTS (SELECT 1 FROM pcol.TypeDecision WHERE TypeMesure IS NOT NULL)
    ALTER TABLE pcol.TypeDecision WITH NOCHECK ADD CONSTRAINT FK_TypeDecision_TypeMesure FOREIGN KEY (TypeMesure) REFERENCES pcol.TypeMesure (Code);
ELSE
    ALTER TABLE pcol.TypeDecision ADD CONSTRAINT FK_TypeDecision_TypeMesure FOREIGN KEY (TypeMesure) REFERENCES pcol.TypeMesure (Code);
UPDATE pcol.Partie SET ModePresentation = NULL WHERE ModePresentation = N'';
CREATE INDEX IX_Partie_ModePresentation ON pcol.Partie (ModePresentation) WHERE ModePresentation IS NOT NULL;
IF EXISTS (SELECT 1 FROM pcol.Partie WHERE ModePresentation IS NOT NULL)
    ALTER TABLE pcol.Partie WITH NOCHECK ADD CONSTRAINT FK_Partie_ModePresentation FOREIGN KEY (ModePresentation) REFERENCES pcol.ModePresentation (Code);
ELSE
    ALTER TABLE pcol.Partie ADD CONSTRAINT FK_Partie_ModePresentation FOREIGN KEY (ModePresentation) REFERENCES pcol.ModePresentation (Code);
UPDATE rcs.Repertoire SET ModePresentation = NULL WHERE ModePresentation = N'';
CREATE INDEX IX_Repertoire_ModePresentation ON rcs.Repertoire (ModePresentation) WHERE ModePresentation IS NOT NULL;
IF EXISTS (SELECT 1 FROM rcs.Repertoire WHERE ModePresentation IS NOT NULL)
    ALTER TABLE rcs.Repertoire WITH NOCHECK ADD CONSTRAINT FK_Repertoire_ModePresentation FOREIGN KEY (ModePresentation) REFERENCES pcol.ModePresentation (Code);
ELSE
    ALTER TABLE rcs.Repertoire ADD CONSTRAINT FK_Repertoire_ModePresentation FOREIGN KEY (ModePresentation) REFERENCES pcol.ModePresentation (Code);
