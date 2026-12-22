-- apres: RCS-003_adresses, REF-002_modele-cible
-- RCS-004 -- LES PERSONNES ET LEURS NOMS (lot 17 du plan-ed72ac5b, 22/12/2026 ; modele-cible.md §§ 2.1 et 4.1, explique dans personnes.md).
--   1. rcs.Personne : quelqu'un, une seule fois. Son SIREN y est unique, et sa cle de controle juste ;
--   2. rcs.Identite : comment cette personne se presentait a partir d'une date -- son nom ET son adresse. JAMAIS MODIFIEE : un changement ajoute une
--      ligne et la declare courante. Un role vise une identite, pas une personne : un acte passe garde le nom et l'adresse de sa date.
--   Remplacent rec.Entreprise (REC-012), copie d'ENTREPRISE, dont les numeros sont gardes dans Identite.Id : les tables encore en v2 et rec les visent.

CREATE TABLE rcs.Personne (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Personne PRIMARY KEY,
    Nature nvarchar(8) NOT NULL CONSTRAINT CK_Personne_Nature CHECK (Nature IN (N'Physique', N'Morale')),
    Siren nvarchar(9) NULL CONSTRAINT CK_Personne_Siren CHECK (Siren LIKE N'[0-9][0-9][0-9][0-9][0-9][0-9][0-9][0-9][0-9]'),
    TableV2 nvarchar(128) NULL,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_Personne_Siren ON rcs.Personne (Siren) WHERE Siren IS NOT NULL;
CREATE UNIQUE INDEX UX_Personne_IdV2 ON rcs.Personne (TableV2, IdV2) WHERE IdV2 IS NOT NULL;

CREATE TABLE rcs.Identite (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Identite PRIMARY KEY,
    IdPersonne int NOT NULL CONSTRAINT FK_Identite_Personne REFERENCES rcs.Personne (Id),
    DepuisLe date NULL,                         -- NULL : reprise de RIG v2, qui ne disait pas depuis quand
    EstCourante bit NOT NULL CONSTRAINT DF_Identite_EstCourante DEFAULT 1,
    IdAdresse int NULL CONSTRAINT FK_Identite_Adresse REFERENCES rcs.Adresse (Id),   -- celle qu'elle declarait sous ce nom
    Civilite nvarchar(7) NULL CONSTRAINT FK_Identite_Civilite REFERENCES ref.Civilite (Code),
    Patronyme nvarchar(100) NULL,
    Prenom nvarchar(100) NULL,
    NomUsage nvarchar(100) NULL,
    DateNaissance date NULL,
    Denomination nvarchar(max) NULL,
    ComplementDenomination nvarchar(max) NULL,
    Sigle nvarchar(128) NULL,
    FormeJuridique nvarchar(10) NULL CONSTRAINT FK_Identite_FormeJuridique REFERENCES ref.FormeJuridique (Code),
    CodeNaf nvarchar(6) NULL,
    SirenDeclare nvarchar(10) NULL,             -- le SIREN tel qu'il est ecrit, meme faux : celui de Personne est le bon
    TableV2 nvarchar(128) NULL,
    IdV2 int NULL,
    CONSTRAINT CK_Identite_Nommee CHECK (Patronyme IS NOT NULL OR Denomination IS NOT NULL)
);
CREATE INDEX IX_Identite_IdPersonne ON rcs.Identite (IdPersonne);
CREATE UNIQUE INDEX UX_Identite_IdV2 ON rcs.Identite (TableV2, IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_Identite_SirenDeclare ON rcs.Identite (SirenDeclare) WHERE SirenDeclare IS NOT NULL;
CREATE UNIQUE INDEX UX_Identite_Courante ON rcs.Identite (IdPersonne) WHERE EstCourante = 1;
CREATE INDEX IX_Identite_IdAdresse ON rcs.Identite (IdAdresse);
CREATE INDEX IX_Identite_Civilite ON rcs.Identite (Civilite);
CREATE INDEX IX_Identite_FormeJuridique ON rcs.Identite (FormeJuridique);
