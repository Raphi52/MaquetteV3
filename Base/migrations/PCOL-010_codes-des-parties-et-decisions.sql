-- PCOL-010 : LES CODES DES PARTIES, DES DEMANDES ET DES DECISIONS (lot 31 du plan-ed72ac5b, 31/12/2026 ; docs/reconstruction/modele-v3/instances.md § 6).
-- apres: PCOL-009, RCS-012
--
-- Dix listes de RIG v2 a la forme unique (modele-cible.md § 2.3), avec les seuls reglages que l'application lit. Le ressort est une liste fermee : ses trois codes sont bornes ici, leurs libelles
-- sont dans ListeDeCodes.Fermees.

-- QUALIF_PARTIE : ce qu'une partie est au proces. Sa premiere lettre dit son camp : D demandeur, F defendeur, I intervenant.
CREATE TABLE pcol.QualitePartie (
    Code nvarchar(5) NOT NULL CONSTRAINT PK_QualitePartie PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_QualitePartie_EstActif DEFAULT 1
);

-- NAT_AFF_PART : ce qu'une affaire a de particulier (incident, exequatur...) ; 0A : rien.
CREATE TABLE pcol.NatureParticuliere (
    Code nvarchar(5) NOT NULL CONSTRAINT PK_NatureParticuliere PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_NatureParticuliere_EstActif DEFAULT 1
);

-- SENS_GENERAL : ce que le tribunal repond a la demande (acceptee, rejetee, en partie).
CREATE TABLE pcol.SensDecision (
    Code nvarchar(5) NOT NULL CONSTRAINT PK_SensDecision PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_SensDecision_EstActif DEFAULT 1
);

-- CODE_CHEF : ce qu'une partie demande (principal, interets, frais...).
CREATE TABLE pcol.TypeChef (
    Code nvarchar(10) NOT NULL CONSTRAINT PK_TypeChef PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_TypeChef_EstActif DEFAULT 1,
    TexteDemande nvarchar(max) NULL  -- le texte propose quand la demande est saisie
);

-- DELIVRANCE : comment un acte a touche son destinataire (a personne, a domicile, a l'etude...).
CREATE TABLE pcol.ModeDelivrance (
    Code nvarchar(5) NOT NULL CONSTRAINT PK_ModeDelivrance PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_ModeDelivrance_EstActif DEFAULT 1,
    CodeInfogreffe nvarchar(15) NULL
);

-- TYPE_RECOURS : une voie de recours, ou la decision de la cour qui y repond.
CREATE TABLE pcol.TypeRecours (
    Code nvarchar(5) NOT NULL CONSTRAINT PK_TypeRecours PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_TypeRecours_EstActif DEFAULT 1,
    Synonyme nvarchar(16) NULL,  -- avec la rubrique, lus par les requetes de l'observatoire
    RubriqueCng nvarchar(5) NULL,
    TypeEvenement nvarchar(10) NULL CONSTRAINT FK_TypeRecours_TypeEvenement REFERENCES pcol.TypeEvenement (Code)  -- celui que le recours inscrit a la procedure
);
CREATE INDEX IX_TypeRecours_TypeEvenement ON pcol.TypeRecours (TypeEvenement);

-- AVANT_DIRE_DROIT : la decision prepare le jugement, ou tranche au fond.
CREATE TABLE pcol.AvantDireDroit (
    Code nvarchar(1) NOT NULL CONSTRAINT PK_AvantDireDroit PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_AvantDireDroit_EstActif DEFAULT 1
);

-- CONTRADICTOIRE : la decision est contradictoire, reputee telle ou par defaut.
CREATE TABLE pcol.Contradictoire (
    Code nvarchar(1) NOT NULL CONSTRAINT PK_Contradictoire PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_Contradictoire_EstActif DEFAULT 1
);

-- EXECUTION_PROVISOIRE : la decision s'execute-t-elle malgre un recours ?
CREATE TABLE pcol.ExecutionProvisoire (
    Code nvarchar(1) NOT NULL CONSTRAINT PK_ExecutionProvisoire PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_ExecutionProvisoire_EstActif DEFAULT 1
);

-- CODE_REPONSE : ce que le defendeur repond.
CREATE TABLE pcol.TypeReponse (
    Code nvarchar(10) NOT NULL CONSTRAINT PK_TypeReponse PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_TypeReponse_EstActif DEFAULT 1,
    TexteReponse nvarchar(max) NULL  -- le texte propose quand la reponse est saisie
);
GO

-- ---------------------------------------------------------------------------------------------------- Ceux qui les nommaient deja
-- Une base deja importee recoit les cles sans relire ses lignes, l'import suivant les rend fiables (comme PCOL-009).
-- La liste n'a pas de code vide : six types d'affaire en portaient un.
UPDATE pcol.TypeAffaire SET NatureParticuliere = NULL WHERE NatureParticuliere = N'';
UPDATE pcol.Instance SET ModeDelivrance = NULL WHERE ModeDelivrance = N'';
CREATE INDEX IX_TypeAffaire_NatureParticuliere ON pcol.TypeAffaire (NatureParticuliere);
IF EXISTS (SELECT 1 FROM pcol.TypeAffaire WHERE NatureParticuliere IS NOT NULL)
    ALTER TABLE pcol.TypeAffaire WITH NOCHECK ADD CONSTRAINT FK_TypeAffaire_NatureParticuliere FOREIGN KEY (NatureParticuliere) REFERENCES pcol.NatureParticuliere (Code);
ELSE
    ALTER TABLE pcol.TypeAffaire ADD CONSTRAINT FK_TypeAffaire_NatureParticuliere FOREIGN KEY (NatureParticuliere) REFERENCES pcol.NatureParticuliere (Code);
CREATE INDEX IX_Instance_NatureParticuliere ON pcol.Instance (NatureParticuliere);
IF EXISTS (SELECT 1 FROM pcol.Instance WHERE NatureParticuliere IS NOT NULL)
    ALTER TABLE pcol.Instance WITH NOCHECK ADD CONSTRAINT FK_Instance_NatureParticuliere FOREIGN KEY (NatureParticuliere) REFERENCES pcol.NatureParticuliere (Code);
ELSE
    ALTER TABLE pcol.Instance ADD CONSTRAINT FK_Instance_NatureParticuliere FOREIGN KEY (NatureParticuliere) REFERENCES pcol.NatureParticuliere (Code);
CREATE INDEX IX_Instance_ModeDelivrance ON pcol.Instance (ModeDelivrance) WHERE ModeDelivrance IS NOT NULL;
IF EXISTS (SELECT 1 FROM pcol.Instance WHERE ModeDelivrance IS NOT NULL)
    ALTER TABLE pcol.Instance WITH NOCHECK ADD CONSTRAINT FK_Instance_ModeDelivrance FOREIGN KEY (ModeDelivrance) REFERENCES pcol.ModeDelivrance (Code);
ELSE
    ALTER TABLE pcol.Instance ADD CONSTRAINT FK_Instance_ModeDelivrance FOREIGN KEY (ModeDelivrance) REFERENCES pcol.ModeDelivrance (Code);
CREATE INDEX IX_TypeDecision_AvantDireDroit ON pcol.TypeDecision (AvantDireDroit);
IF EXISTS (SELECT 1 FROM pcol.TypeDecision WHERE AvantDireDroit IS NOT NULL)
    ALTER TABLE pcol.TypeDecision WITH NOCHECK ADD CONSTRAINT FK_TypeDecision_AvantDireDroit FOREIGN KEY (AvantDireDroit) REFERENCES pcol.AvantDireDroit (Code);
ELSE
    ALTER TABLE pcol.TypeDecision ADD CONSTRAINT FK_TypeDecision_AvantDireDroit FOREIGN KEY (AvantDireDroit) REFERENCES pcol.AvantDireDroit (Code);
CREATE INDEX IX_TypeDecision_Contradictoire ON pcol.TypeDecision (Contradictoire);
IF EXISTS (SELECT 1 FROM pcol.TypeDecision WHERE Contradictoire IS NOT NULL)
    ALTER TABLE pcol.TypeDecision WITH NOCHECK ADD CONSTRAINT FK_TypeDecision_Contradictoire FOREIGN KEY (Contradictoire) REFERENCES pcol.Contradictoire (Code);
ELSE
    ALTER TABLE pcol.TypeDecision ADD CONSTRAINT FK_TypeDecision_Contradictoire FOREIGN KEY (Contradictoire) REFERENCES pcol.Contradictoire (Code);
CREATE INDEX IX_SaisineJuge_SensDecision ON rcs.SaisineJuge (SensDecision);
IF EXISTS (SELECT 1 FROM rcs.SaisineJuge WHERE SensDecision IS NOT NULL)
    ALTER TABLE rcs.SaisineJuge WITH NOCHECK ADD CONSTRAINT FK_SaisineJuge_SensDecision FOREIGN KEY (SensDecision) REFERENCES pcol.SensDecision (Code);
ELSE
    ALTER TABLE rcs.SaisineJuge ADD CONSTRAINT FK_SaisineJuge_SensDecision FOREIGN KEY (SensDecision) REFERENCES pcol.SensDecision (Code);
ALTER TABLE pcol.TypeDecision ADD CONSTRAINT CK_TypeDecision_Ressort CHECK (Ressort IN (N'0', N'1', N'2')); -- 0 inapplicable ou inconnu, 1 premier ressort, 2 dernier ressort
