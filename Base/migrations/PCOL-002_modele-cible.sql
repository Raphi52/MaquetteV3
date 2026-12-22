-- apres: PCOL-001_audiences, REF-002_modele-cible, SOC-029_lignes-supprimees
-- PCOL-002 -- LES AUDIENCES ET LEURS ROLES AU MODELE CIBLE (lot 16 du plan-ed72ac5b, 22/12/2026 ; docs/reconstruction/modele-v3/modele-cible.md §§ 2.3 et 4.9).
--   1. Les 4 listes de codes prennent leur forme unique ; Chambre et Cabinet gardent leurs reglages lus, pas l'horaire type (aucun lecteur) ;
--   2. Audience et AppelAffaire : cle IDENTITY, numeros gardes ;
--   3. l'audience designe son type, sa chambre, sa section et son cabinet par une cle etrangere ; ses etats et ceux de l'appel sont bornes. Comptes dans
--      RIG_DEV (22/12/2026, 27 664 audiences, 436 081 appels) : etat de l'audience « 0 » (411) et du cabinet « 0 » (871) absents de leur liste V2, gardes
--      (audiences creees par un ancien logiciel) ; 3 chambres (49 audiences) et 1 section (47) d'essai hors liste, ajoutees a la liste par l'import ;
--   4. pcol.AudienceSupprimee rejoint soc.LigneSupprimee, que l'import remplit.

SELECT * INTO #TypeAudience FROM pcol.TypeAudience;
SELECT * INTO #Chambre FROM pcol.Chambre;
SELECT * INTO #Section FROM pcol.Section;
SELECT * INTO #Cabinet FROM pcol.Cabinet;
SELECT * INTO #Audience FROM pcol.Audience;
SELECT * INTO #AppelAffaire FROM pcol.AppelAffaire;

-- Une audience supprimee en V3 (sans IdV2) suit ; celles de RIG v2 reviennent par l'import (domaine soc).
INSERT INTO soc.LigneSupprimee (TableV3, IdLigne, Contenu, SupprimeePar, SupprimeeLe)
SELECT N'pcol.Audience', s.IdAudience,
       (SELECT s.EstAudience, s.TypeAudience, s.TypesClassementAdmis, s.DateAudience, s.Heure, s.NombreAppels, s.ANumerosAppelAttribues, s.EstPublique, s.Chambre,
               s.Section, s.EtatAudience, s.DebutReel, s.IdJuge, s.IdGreffierAssermente, s.Cabinet, s.EtatCabinet, s.EstDiffusee, s.EstNonDisponibleWeb,
               s.DiffuseeLe FOR JSON PATH, WITHOUT_ARRAY_WRAPPER),
       s.SupprimeePar, s.SupprimeeLe
FROM pcol.AudienceSupprimee AS s WHERE s.IdV2 IS NULL;

DROP TABLE pcol.AppelAffaire, pcol.Audience, pcol.AudienceSupprimee, pcol.TypeAudience, pcol.Chambre, pcol.Section, pcol.Cabinet;
GO

CREATE TABLE pcol.TypeAudience (
    Code nvarchar(5) NOT NULL CONSTRAINT PK_TypeAudience PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_TypeAudience_EstActif DEFAULT 1,
    AParametrageChambre bit NOT NULL CONSTRAINT DF_TypeAudience_AParametrageChambre DEFAULT 0,
    AParametrageCabinet bit NOT NULL CONSTRAINT DF_TypeAudience_AParametrageCabinet DEFAULT 0,
    EstAudience bit NOT NULL CONSTRAINT DF_TypeAudience_EstAudience DEFAULT 1,
    EstPublique bit NOT NULL CONSTRAINT DF_TypeAudience_EstPublique DEFAULT 0
);

CREATE TABLE pcol.Chambre (
    Code nvarchar(5) NOT NULL CONSTRAINT PK_Chambre PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_Chambre_EstActif DEFAULT 1,
    AParametrageSection bit NOT NULL CONSTRAINT DF_Chambre_AParametrageSection DEFAULT 0,
    AComposition bit NOT NULL CONSTRAINT DF_Chambre_AComposition DEFAULT 1,
    ACalculNumeroAppel bit NOT NULL CONSTRAINT DF_Chambre_ACalculNumeroAppel DEFAULT 0,
    APreaudienceOrdreCroissant bit NOT NULL CONSTRAINT DF_Chambre_APreaudienceOrdreCroissant DEFAULT 1
);

CREATE TABLE pcol.Section (
    Code nvarchar(10) NOT NULL CONSTRAINT PK_Section PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_Section_EstActif DEFAULT 1,
    ACalculNumeroAppel bit NOT NULL CONSTRAINT DF_Section_ACalculNumeroAppel DEFAULT 0,
    APreaudienceOrdreCroissant bit NOT NULL CONSTRAINT DF_Section_APreaudienceOrdreCroissant DEFAULT 1
);

CREATE TABLE pcol.Cabinet (
    Code nvarchar(10) NOT NULL CONSTRAINT PK_Cabinet PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_Cabinet_EstActif DEFAULT 1,
    ACalculNumeroAppel bit NOT NULL CONSTRAINT DF_Cabinet_ACalculNumeroAppel DEFAULT 0,
    APreaudienceOrdreCroissant bit NOT NULL CONSTRAINT DF_Cabinet_APreaudienceOrdreCroissant DEFAULT 1
);

CREATE TABLE pcol.Audience (
    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_Audience PRIMARY KEY,
    EstAudience bit NOT NULL CONSTRAINT DF_Audience_EstAudience DEFAULT 1,
    TypeAudience nvarchar(5) NOT NULL,
    TypesClassementAdmis nvarchar(128) NULL,
    DateAudience date NULL,
    Heure nvarchar(5) NULL,
    NombreAppels smallint NOT NULL CONSTRAINT DF_Audience_NombreAppels DEFAULT 0,
    ANumerosAppelAttribues bit NOT NULL CONSTRAINT DF_Audience_ANumerosAppelAttribues DEFAULT 0,
    EstPublique bit NOT NULL CONSTRAINT DF_Audience_EstPublique DEFAULT 1,
    Chambre nvarchar(5) NULL,
    Section nvarchar(10) NULL,
    EtatAudience nvarchar(1) NULL CONSTRAINT DF_Audience_EtatAudience DEFAULT N'1' CONSTRAINT CK_Audience_EtatAudience CHECK (EtatAudience IN (N'0', N'1', N'2', N'3', N'7', N'8', N'9')),
    DebutReel nvarchar(5) NULL,  -- l'heure relevee au retour d'audience
    IdJuge int NULL,
    IdGreffierAssermente int NULL,
    Cabinet nvarchar(10) NULL,
    EtatCabinet nvarchar(1) NULL CONSTRAINT DF_Audience_EtatCabinet DEFAULT N'1' CONSTRAINT CK_Audience_EtatCabinet CHECK (EtatCabinet IN (N'0', N'1', N'2', N'3', N'4', N'5')),
    EstDiffusee bit NOT NULL CONSTRAINT DF_Audience_EstDiffusee DEFAULT 0,
    EstNonDisponibleWeb bit NOT NULL CONSTRAINT DF_Audience_EstNonDisponibleWeb DEFAULT 0,
    IdV2 int NULL
);

CREATE TABLE pcol.AppelAffaire (
    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_AppelAffaire PRIMARY KEY,
    IdInstance int NULL,
    NumeroOrdre smallint NOT NULL,
    IdAudience int NOT NULL,
    IdComposition int NULL,
    TypeClassement nvarchar(5) NOT NULL,
    NumeroAppel nvarchar(6) NULL,
    HeureAppel nvarchar(5) NULL,
    EtatPreparation nvarchar(1) NOT NULL CONSTRAINT DF_AppelAffaire_EtatPreparation DEFAULT N'0' CONSTRAINT CK_AppelAffaire_EtatPreparation CHECK (EtatPreparation IN (N'0', N'1', N'2', N'6', N'C', N'R', N'T')),
    EtatRetour nvarchar(1) NOT NULL CONSTRAINT DF_AppelAffaire_EtatRetour DEFAULT N'0' CONSTRAINT CK_AppelAffaire_EtatRetour CHECK (EtatRetour IN (N'0', N'A', N'M', N'P')),
    CodePlumitif nvarchar(16) NULL,
    NoteAudience nvarchar(4000) NULL,
    IdMesure int NULL,
    IdV2 int NULL
);

GO

INSERT INTO pcol.TypeAudience (Code, Libelle, LibelleAbrege, LibelleEdition, LibelleDeveloppe, EstActif, AParametrageChambre, AParametrageCabinet, EstAudience,
       EstPublique)
SELECT x.Code, x.LibelleEcran AS Libelle, x.EditionAbregee AS LibelleAbrege, x.EditionSimplifiee AS LibelleEdition, x.EditionDeveloppee AS LibelleDeveloppe,
       x.EstUtilisableEnSaisie AS EstActif, x.AParametrageChambre, x.AParametrageCabinet, x.EstAudience, x.EstPublique
FROM #TypeAudience AS x;

INSERT INTO pcol.Chambre (Code, Libelle, LibelleAbrege, LibelleEdition, LibelleDeveloppe, EstActif, AParametrageSection, AComposition, ACalculNumeroAppel,
       APreaudienceOrdreCroissant)
SELECT x.Code, x.LibelleEcran AS Libelle, x.EditionAbregee AS LibelleAbrege, x.EditionSimplifiee AS LibelleEdition, x.EditionDeveloppee AS LibelleDeveloppe,
       x.EstUtilisableEnSaisie AS EstActif, x.AParametrageSection, x.AComposition, x.ACalculNumeroAppel, x.APreaudienceOrdreCroissant
FROM #Chambre AS x;

INSERT INTO pcol.Section (Code, Libelle, LibelleAbrege, LibelleEdition, LibelleDeveloppe, EstActif, ACalculNumeroAppel, APreaudienceOrdreCroissant)
SELECT x.Code, x.LibelleEcran AS Libelle, x.EditionAbregee AS LibelleAbrege, x.EditionSimplifiee AS LibelleEdition, x.EditionDeveloppee AS LibelleDeveloppe,
       x.EstUtilisableEnSaisie AS EstActif, x.ACalculNumeroAppel, x.APreaudienceOrdreCroissant
FROM #Section AS x;

INSERT INTO pcol.Cabinet (Code, Libelle, LibelleAbrege, LibelleEdition, LibelleDeveloppe, EstActif, ACalculNumeroAppel, APreaudienceOrdreCroissant)
SELECT x.Code, x.LibelleEcran AS Libelle, x.EditionAbregee AS LibelleAbrege, x.EditionSimplifiee AS LibelleEdition, x.EditionDeveloppee AS LibelleDeveloppe,
       x.EstUtilisableEnSaisie AS EstActif, x.ACalculNumeroAppel, x.APreaudienceOrdreCroissant
FROM #Cabinet AS x;

SET IDENTITY_INSERT pcol.Audience ON;
INSERT INTO pcol.Audience (Id, EstAudience, TypeAudience, TypesClassementAdmis, DateAudience, Heure, NombreAppels, ANumerosAppelAttribues, EstPublique, Chambre,
       Section, EtatAudience, DebutReel, IdJuge, IdGreffierAssermente, Cabinet, EtatCabinet, EstDiffusee, EstNonDisponibleWeb, IdV2)
SELECT x.Id, x.EstAudience, x.TypeAudience, x.TypesClassementAdmis, x.DateAudience, x.Heure, x.NombreAppels, x.ANumerosAppelAttribues, x.EstPublique, x.Chambre,
       x.Section, x.EtatAudience, x.DebutReel, x.IdJuge, x.IdGreffierAssermente, x.Cabinet, x.EtatCabinet, x.EstDiffusee, x.EstNonDisponibleWeb, x.IdV2
FROM #Audience AS x;
SET IDENTITY_INSERT pcol.Audience OFF;

SET IDENTITY_INSERT pcol.AppelAffaire ON;
INSERT INTO pcol.AppelAffaire (Id, IdInstance, NumeroOrdre, IdAudience, IdComposition, TypeClassement, NumeroAppel, HeureAppel, EtatPreparation, EtatRetour,
       CodePlumitif, NoteAudience, IdMesure, IdV2)
SELECT x.Id, x.IdInstance, x.NumeroOrdre, x.IdAudience, x.IdComposition, x.TypeClassement, x.NumeroAppel, x.HeureAppel, x.EtatPreparation, x.EtatRetour,
       x.CodePlumitif, x.NoteAudience, x.IdMesure, x.IdV2
FROM #AppelAffaire AS x;
SET IDENTITY_INSERT pcol.AppelAffaire OFF;

-- Les codes que des audiences portent sans que leur liste les ait : ajoutes, inactifs, sans blanc de fin (comme l'import, CodesAjoutesV2).
INSERT INTO pcol.TypeAudience (Code, Libelle, EstActif)
SELECT DISTINCT RTRIM(a.TypeAudience), RTRIM(a.TypeAudience), 0 FROM pcol.Audience AS a WHERE a.TypeAudience IS NOT NULL AND NOT EXISTS (SELECT 1 FROM pcol.TypeAudience AS t WHERE t.Code = a.TypeAudience);
INSERT INTO pcol.Chambre (Code, Libelle, EstActif)
SELECT DISTINCT RTRIM(a.Chambre), RTRIM(a.Chambre), 0 FROM pcol.Audience AS a WHERE a.Chambre IS NOT NULL AND NOT EXISTS (SELECT 1 FROM pcol.Chambre AS t WHERE t.Code = a.Chambre);
INSERT INTO pcol.Section (Code, Libelle, EstActif)
SELECT DISTINCT RTRIM(a.Section), RTRIM(a.Section), 0 FROM pcol.Audience AS a WHERE a.Section IS NOT NULL AND NOT EXISTS (SELECT 1 FROM pcol.Section AS t WHERE t.Code = a.Section);
INSERT INTO pcol.Cabinet (Code, Libelle, EstActif)
SELECT DISTINCT RTRIM(a.Cabinet), RTRIM(a.Cabinet), 0 FROM pcol.Audience AS a WHERE a.Cabinet IS NOT NULL AND NOT EXISTS (SELECT 1 FROM pcol.Cabinet AS t WHERE t.Code = a.Cabinet);

CREATE UNIQUE INDEX UX_Audience_IdV2 ON pcol.Audience (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_Audience_DateAudience ON pcol.Audience (DateAudience);
CREATE INDEX IX_Audience_IdJuge ON pcol.Audience (IdJuge);
CREATE INDEX IX_Audience_TypeAudience ON pcol.Audience (TypeAudience);
CREATE INDEX IX_Audience_Chambre ON pcol.Audience (Chambre);
CREATE INDEX IX_Audience_Section ON pcol.Audience (Section);
CREATE INDEX IX_Audience_Cabinet ON pcol.Audience (Cabinet);
CREATE INDEX IX_Audience_IdGreffierAssermente ON pcol.Audience (IdGreffierAssermente);
CREATE UNIQUE INDEX UX_AppelAffaire_IdV2 ON pcol.AppelAffaire (IdV2) WHERE IdV2 IS NOT NULL;
CREATE UNIQUE INDEX UX_AppelAffaire_IdInstance_NumeroOrdre ON pcol.AppelAffaire (IdInstance, NumeroOrdre) WHERE IdInstance IS NOT NULL;
CREATE INDEX IX_AppelAffaire_IdComposition ON pcol.AppelAffaire (IdComposition) WHERE IdComposition IS NOT NULL;
CREATE INDEX IX_AppelAffaire_IdMesure ON pcol.AppelAffaire (IdMesure) WHERE IdMesure IS NOT NULL;
CREATE INDEX IX_AppelAffaire_IdAudience ON pcol.AppelAffaire (IdAudience);

ALTER TABLE pcol.Audience ADD CONSTRAINT FK_Audience_TypeAudience FOREIGN KEY (TypeAudience) REFERENCES pcol.TypeAudience (Code);
ALTER TABLE pcol.Audience ADD CONSTRAINT FK_Audience_Chambre FOREIGN KEY (Chambre) REFERENCES pcol.Chambre (Code);
ALTER TABLE pcol.Audience ADD CONSTRAINT FK_Audience_Section FOREIGN KEY (Section) REFERENCES pcol.Section (Code);
ALTER TABLE pcol.Audience ADD CONSTRAINT FK_Audience_Cabinet FOREIGN KEY (Cabinet) REFERENCES pcol.Cabinet (Code);
ALTER TABLE pcol.Audience ADD CONSTRAINT FK_Audience_GreffierAssermente FOREIGN KEY (IdGreffierAssermente) REFERENCES ref.GreffierAssermente (Id);
ALTER TABLE pcol.AppelAffaire ADD CONSTRAINT FK_AppelAffaire_Audience FOREIGN KEY (IdAudience) REFERENCES pcol.Audience (Id);
