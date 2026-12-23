-- apres: RCS-007_non-inscrits
-- RCS-008 -- LES DIRIGEANTS (lot 26 du plan-ed72ac5b, 23/12/2026 ; docs/reconstruction/modele-v3/modele-cible.md § 4.1, explique dans personnes.md).
--   RIG v2 lisait trois tables pour un nom : DIRIGEANT, puis DIRIGEANT_PP ou DIRIGEANT_PM. Ici la fonction exercee est sur rcs.Dirigeant, et qui l'exerce est une identite :
--   une personne physique a la sienne a elle (deux homonymes restent deux personnes), une societe rejoint la sienne quand son SIREN est valide et son nom le meme.
--     rcs.Dirigeant             une fonction exercee par quelqu'un dans un dossier
--     rcs.RepresentantPermanent qui represente une societe dirigeante
--     rcs.SituationMatrimoniale une situation declaree, et le conjoint, qui a son identite
--     rcs.DirigeantNomme, rcs.RepresentantNomme : les vues qui rendent la fonction et le nom d'un coup. Une vue ne s'ecrit pas.
--   Ecart avec le modele cible : la situation matrimoniale vise le DOSSIER du commercant, et le dirigeant vise SA situation ; le modele la rattachait a une identite.
--   Une identite ne change jamais : un nom corrige en ajoute une, et la situation serait restee sur l'ancienne.

-- ---------------------------------------------------------------------------------------------------- Les listes
CREATE TABLE rcs.FonctionDirigeant (
    Code nvarchar(5) NOT NULL CONSTRAINT PK_FonctionDirigeant PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_FonctionDirigeant_EstActif DEFAULT 1,
    CodeInfogreffe nvarchar(15) NULL,
    EstRepresentantLegal bit NOT NULL CONSTRAINT DF_FonctionDirigeant_EstRepresentantLegal DEFAULT 0,
    AvecCasier bit NOT NULL CONSTRAINT DF_FonctionDirigeant_AvecCasier DEFAULT 1,                              -- son casier judiciaire est demande, sauf mention contraire
    EstRecopieAuJudiciaire bit NOT NULL CONSTRAINT DF_FonctionDirigeant_EstRecopieAuJudiciaire DEFAULT 0       -- il devient un acteur de la procedure collective
);
CREATE TABLE rcs.OrganeCollegial (
    Code nvarchar(5) NOT NULL CONSTRAINT PK_OrganeCollegial PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_OrganeCollegial_EstActif DEFAULT 1
);
CREATE TABLE rcs.RegimeMatrimonial (
    Code nvarchar(5) NOT NULL CONSTRAINT PK_RegimeMatrimonial PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_RegimeMatrimonial_EstActif DEFAULT 1
);

-- ---------------------------------------------------------------------------------------------------- Qui est au repertoire
-- 368 000 dirigeants, 26 000 conjoints et 74 000 beneficiaires deviennent des personnes. La recherche d'une entreprise ne les propose pas : elle ne montre que celles
-- qui ont une fiche a elles au greffe (un dossier, une dette, une procedure), comme ENTREPRISE de RIG v2.
ALTER TABLE rcs.Personne ADD EstEntreprise bit NOT NULL CONSTRAINT DF_Personne_EstEntreprise DEFAULT 1;
GO

-- ---------------------------------------------------------------------------------------------------- SITUATION_MATRIMO
CREATE TABLE rcs.SituationMatrimoniale (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_SituationMatrimoniale PRIMARY KEY,
    IdDossier int NULL CONSTRAINT FK_SituationMatrimoniale_DossierPhysique REFERENCES rcs.DossierPhysique (IdDossier),   -- celle d'un commercant ; un dirigeant vise la sienne
    IdIdentiteConjoint int NULL CONSTRAINT FK_SituationMatrimoniale_Conjoint REFERENCES rcs.Identite (Id),
    IdAdresse int NULL CONSTRAINT FK_SituationMatrimoniale_Adresse REFERENCES rcs.Adresse (Id),
    EstAdresseOccultee bit NOT NULL CONSTRAINT DF_SituationMatrimoniale_EstAdresseOccultee DEFAULT 0,
    DateSituation date NULL,
    LieuSituation nvarchar(35) NULL,
    DepartementSituation nvarchar(3) NULL,
    PaysSituation nvarchar(3) NULL CONSTRAINT FK_SituationMatrimoniale_Pays REFERENCES ref.Pays (Code),
    Autorite nvarchar(100) NULL,
    TexteSituation nvarchar(max) NULL,
    RegimeMatrimonial nvarchar(5) NULL CONSTRAINT FK_SituationMatrimoniale_Regime REFERENCES rcs.RegimeMatrimonial (Code),
    DateRegime date NULL,
    TexteRegime nvarchar(max) NULL,
    PaysRegime nvarchar(3) NULL CONSTRAINT FK_SituationMatrimoniale_PaysRegime REFERENCES ref.Pays (Code),
    AvecClausesRestrictives bit NOT NULL CONSTRAINT DF_SituationMatrimoniale_AvecClausesRestrictives DEFAULT 0,
    TexteClausesRestrictives nvarchar(max) NULL,
    AvecMesuresJudiciaires bit NOT NULL CONSTRAINT DF_SituationMatrimoniale_AvecMesuresJudiciaires DEFAULT 0,
    TexteMesuresJudiciaires nvarchar(max) NULL,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_SituationMatrimoniale_IdV2 ON rcs.SituationMatrimoniale (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_SituationMatrimoniale_IdDossier ON rcs.SituationMatrimoniale (IdDossier);
CREATE INDEX IX_SituationMatrimoniale_IdIdentiteConjoint ON rcs.SituationMatrimoniale (IdIdentiteConjoint);
CREATE INDEX IX_SituationMatrimoniale_IdAdresse ON rcs.SituationMatrimoniale (IdAdresse);
CREATE INDEX IX_SituationMatrimoniale_PaysSituation ON rcs.SituationMatrimoniale (PaysSituation);
CREATE INDEX IX_SituationMatrimoniale_PaysRegime ON rcs.SituationMatrimoniale (PaysRegime);
CREATE INDEX IX_SituationMatrimoniale_RegimeMatrimonial ON rcs.SituationMatrimoniale (RegimeMatrimonial);

-- ---------------------------------------------------------------------------------------------------- DIRIGEANT, DIRIGEANT_PP, DIRIGEANT_PM
CREATE TABLE rcs.Dirigeant (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Dirigeant PRIMARY KEY,
    IdDossier int NOT NULL CONSTRAINT FK_Dirigeant_Dossier REFERENCES rcs.Dossier (Id),
    Ordre int NOT NULL,
    IdIdentite int NOT NULL CONSTRAINT FK_Dirigeant_Identite REFERENCES rcs.Identite (Id),
    IdAdresse int NULL CONSTRAINT FK_Dirigeant_Adresse REFERENCES rcs.Adresse (Id),
    EstAdresseOccultee bit NOT NULL CONSTRAINT DF_Dirigeant_EstAdresseOccultee DEFAULT 0,
    IdAction int NULL CONSTRAINT FK_Dirigeant_Action REFERENCES rcs.Action (Id),
    IdSituationMatrimoniale int NULL CONSTRAINT FK_Dirigeant_SituationMatrimoniale REFERENCES rcs.SituationMatrimoniale (Id),
    Fonction nvarchar(5) NOT NULL CONSTRAINT FK_Dirigeant_Fonction REFERENCES rcs.FonctionDirigeant (Code),
    AncienneFonction nvarchar(5) NULL CONSTRAINT FK_Dirigeant_AncienneFonction REFERENCES rcs.FonctionDirigeant (Code),
    EstOrganeCollegial bit NOT NULL CONSTRAINT DF_Dirigeant_EstOrganeCollegial DEFAULT 0,
    OrganeCollegial nvarchar(5) NULL CONSTRAINT FK_Dirigeant_OrganeCollegial REFERENCES rcs.OrganeCollegial (Code),
    EstAssocie bit NOT NULL CONSTRAINT DF_Dirigeant_EstAssocie DEFAULT 0,
    EstAssocieUnique bit NOT NULL CONSTRAINT DF_Dirigeant_EstAssocieUnique DEFAULT 0,
    EstDirection bit NOT NULL CONSTRAINT DF_Dirigeant_EstDirection DEFAULT 0,
    EstSurveillance bit NOT NULL CONSTRAINT DF_Dirigeant_EstSurveillance DEFAULT 0,
    EstControleExterne bit NOT NULL CONSTRAINT DF_Dirigeant_EstControleExterne DEFAULT 0,
    EngagementSociete nvarchar(1) NULL CONSTRAINT CK_Dirigeant_EngagementSociete CHECK (EngagementSociete IN (N'S', N'C', N'N', N'X')),   -- seul, conjointement, non, inconnu
    DateEntree date NULL,
    DateFin date NULL,
    DateExpiration date NULL,
    EstSupprime bit NOT NULL CONSTRAINT DF_Dirigeant_EstSupprime DEFAULT 0,
    ModificationCfe nvarchar(1) NULL CONSTRAINT CK_Dirigeant_ModificationCfe CHECK (ModificationCfe IN (N'C', N'F', N'M', N'N', N'P', N'T', N'X', N'Z')),
    DateEffetModification date NULL,
    NumeroInfogreffe smallint NULL,
    CodeGreffe nvarchar(4) NULL,                -- le greffe ou il est lui-meme immatricule
    NumeroGestion nvarchar(10) NULL,
    CodeSituation nvarchar(5) NULL CONSTRAINT FK_Dirigeant_CodeSituation REFERENCES ref.CodeSituation (Code),
    TypeConjoint nvarchar(1) NULL CONSTRAINT CK_Dirigeant_TypeConjoint CHECK (TypeConjoint IN (N'1', N'2', N'3', N'4')),
    NomConjoint nvarchar(100) NULL,
    EstSousTutelle bit NOT NULL CONSTRAINT DF_Dirigeant_EstSousTutelle DEFAULT 0,
    EstSousCuratelle bit NOT NULL CONSTRAINT DF_Dirigeant_EstSousCuratelle DEFAULT 0,
    ChambreMetiers nvarchar(5) NULL,
    TexteRepresentation nvarchar(max) NULL,
    MontantParticipation decimal(19, 4) NULL,
    IdPhysiqueV2 int NULL,                      -- son numero DIRIGEANT_PP : sa declaration sociale (v2.TNS, 2 683 dirigeants) le vise ; part avec elle
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_Dirigeant_IdV2 ON rcs.Dirigeant (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_Dirigeant_IdDossier ON rcs.Dirigeant (IdDossier, Ordre);
CREATE INDEX IX_Dirigeant_IdIdentite ON rcs.Dirigeant (IdIdentite);
CREATE INDEX IX_Dirigeant_IdAdresse ON rcs.Dirigeant (IdAdresse);
CREATE INDEX IX_Dirigeant_IdAction ON rcs.Dirigeant (IdAction);
CREATE INDEX IX_Dirigeant_IdSituationMatrimoniale ON rcs.Dirigeant (IdSituationMatrimoniale);
CREATE INDEX IX_Dirigeant_Fonction ON rcs.Dirigeant (Fonction);
CREATE INDEX IX_Dirigeant_AncienneFonction ON rcs.Dirigeant (AncienneFonction);
CREATE INDEX IX_Dirigeant_OrganeCollegial ON rcs.Dirigeant (OrganeCollegial);
CREATE INDEX IX_Dirigeant_CodeSituation ON rcs.Dirigeant (CodeSituation);

-- ---------------------------------------------------------------------------------------------------- REPRESENTANT_PM
CREATE TABLE rcs.RepresentantPermanent (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_RepresentantPermanent PRIMARY KEY,
    IdDirigeant int NOT NULL CONSTRAINT FK_RepresentantPermanent_Dirigeant REFERENCES rcs.Dirigeant (Id),
    Ordre int NOT NULL,
    IdIdentite int NOT NULL CONSTRAINT FK_RepresentantPermanent_Identite REFERENCES rcs.Identite (Id),
    IdAdresse int NULL CONSTRAINT FK_RepresentantPermanent_Adresse REFERENCES rcs.Adresse (Id),
    EstAdresseOccultee bit NOT NULL CONSTRAINT DF_RepresentantPermanent_EstAdresseOccultee DEFAULT 0,
    EstSupprime bit NOT NULL CONSTRAINT DF_RepresentantPermanent_EstSupprime DEFAULT 0,
    Fonction nvarchar(5) NULL CONSTRAINT FK_RepresentantPermanent_Fonction REFERENCES rcs.FonctionDirigeant (Code),
    EngagementSociete nvarchar(1) NULL CONSTRAINT CK_RepresentantPermanent_EngagementSociete CHECK (EngagementSociete IN (N'S', N'C', N'N', N'X')),
    ModificationCfe nvarchar(1) NULL CONSTRAINT CK_RepresentantPermanent_ModificationCfe CHECK (ModificationCfe IN (N'C', N'F', N'M', N'N', N'P', N'T', N'X', N'Z')),
    CodeGreffe nvarchar(4) NULL,
    TitreSejour nvarchar(128) NULL,
    DateExpirationTitre date NULL,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_RepresentantPermanent_IdV2 ON rcs.RepresentantPermanent (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_RepresentantPermanent_IdDirigeant ON rcs.RepresentantPermanent (IdDirigeant, Ordre);
CREATE INDEX IX_RepresentantPermanent_IdIdentite ON rcs.RepresentantPermanent (IdIdentite);
CREATE INDEX IX_RepresentantPermanent_IdAdresse ON rcs.RepresentantPermanent (IdAdresse);
CREATE INDEX IX_RepresentantPermanent_Fonction ON rcs.RepresentantPermanent (Fonction);
GO

-- ---------------------------------------------------------------------------------------------------- Les vues
CREATE VIEW rcs.DirigeantNomme AS
SELECT g.Id, g.IdDossier, g.Ordre, g.IdIdentite, i.IdPersonne, CONVERT(bit, CASE WHEN p.Nature = N'Physique' THEN 1 ELSE 0 END) AS EstPhysique,
       i.Civilite, i.Patronyme, i.Prenoms, i.NomUsage, i.Prenom, i.Pseudonyme, i.PrenomPseudonyme, i.Surnom, i.DateNaissance, i.NaissanceNonControlee, i.LieuNaissance,
       i.DepartementNaissance, i.ArrondissementNaissance, i.PaysNaissance, i.Nationalite, i.SecondeNationalite, i.TypePieceIdentite, i.DatePieceIdentite, i.NumeroPieceIdentite,
       i.Denomination, i.DenominationStatuts, i.Sigle, i.FormeJuridique, i.NomCommercial, i.SirenDeclare AS Siren,
       g.IdAdresse, g.EstAdresseOccultee, g.IdAction, g.IdSituationMatrimoniale, g.Fonction, g.AncienneFonction, g.EstOrganeCollegial, g.OrganeCollegial, g.EstAssocie,
       g.EstAssocieUnique, g.EstDirection, g.EstSurveillance, g.EstControleExterne, g.EngagementSociete, g.DateEntree, g.DateFin, g.DateExpiration, g.EstSupprime, g.ModificationCfe,
       g.DateEffetModification, g.NumeroInfogreffe, g.CodeGreffe, g.NumeroGestion, g.CodeSituation, g.TypeConjoint, g.NomConjoint, g.EstSousTutelle, g.EstSousCuratelle,
       g.ChambreMetiers, g.TexteRepresentation, g.MontantParticipation, g.IdPhysiqueV2
FROM rcs.Dirigeant AS g JOIN rcs.Identite AS i ON i.Id = g.IdIdentite JOIN rcs.Personne AS p ON p.Id = i.IdPersonne;
GO
CREATE VIEW rcs.RepresentantNomme AS
SELECT r.Id, r.IdDirigeant, r.Ordre, r.IdIdentite, i.IdPersonne, i.Civilite, i.Patronyme, i.Prenoms, i.NomUsage, i.DateNaissance, i.LieuNaissance, i.DepartementNaissance,
       i.ArrondissementNaissance, i.PaysNaissance, i.Nationalite, i.TypePieceIdentite, i.DatePieceIdentite, i.NumeroPieceIdentite, i.Denomination, i.FormeJuridique,
       i.SirenDeclare AS Siren, r.IdAdresse, r.EstAdresseOccultee, r.EstSupprime, r.Fonction, r.EngagementSociete, r.ModificationCfe, r.CodeGreffe, r.TitreSejour, r.DateExpirationTitre
FROM rcs.RepresentantPermanent AS r JOIN rcs.Identite AS i ON i.Id = r.IdIdentite;
GO
CREATE VIEW rcs.SituationNommee AS
SELECT s.Id, s.IdDossier, s.IdIdentiteConjoint, i.Civilite, i.Patronyme, i.Prenoms, i.NomUsage, i.DateNaissance, i.NaissanceNonControlee, i.LieuNaissance, i.DepartementNaissance,
       i.ArrondissementNaissance, i.PaysNaissance, i.Nationalite, i.TypePieceIdentite, i.DatePieceIdentite, i.NumeroPieceIdentite, s.IdAdresse, s.EstAdresseOccultee, s.DateSituation,
       s.LieuSituation, s.DepartementSituation, s.PaysSituation, s.Autorite, s.TexteSituation, s.RegimeMatrimonial, s.DateRegime, s.TexteRegime, s.PaysRegime, s.AvecClausesRestrictives,
       s.TexteClausesRestrictives, s.AvecMesuresJudiciaires, s.TexteMesuresJudiciaires
FROM rcs.SituationMatrimoniale AS s LEFT JOIN rcs.Identite AS i ON i.Id = s.IdIdentiteConjoint;
