-- apres: RCS-002_modele-cible, REF-002_modele-cible
-- RCS-003 -- LES ADRESSES (lot 17 du plan-ed72ac5b, 22/12/2026 ; docs/reconstruction/modele-v3/modele-cible.md § 2.2, explique dans personnes.md).
--   Une ligne = un lieu, ecrit une fois pour toutes. JAMAIS MODIFIEE : demenager, c'est viser une autre ligne. En V2, une adresse servait a plusieurs
--   fiches, et la corriger pour l'une la changeait pour toutes. Remplace rec.Adresse (REC-012), copie d'ADRESSE_BASE ; les numeros V2 sont gardes dans
--   Id : les tables encore en v2 et rec les visent toujours.

CREATE TABLE rcs.Adresse (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Adresse PRIMARY KEY,
    NumeroVoie nvarchar(15) NULL,
    ComplementNumero nvarchar(7) NULL,
    TypeVoie nvarchar(4) NULL CONSTRAINT FK_Adresse_TypeVoie REFERENCES ref.TypeVoie (Code),
    NomVoie nvarchar(70) NULL,
    CodePostal nvarchar(10) NULL,
    Localite nvarchar(70) NULL,
    Pays nvarchar(3) NULL CONSTRAINT FK_Adresse_Pays REFERENCES ref.Pays (Code),
    PreAdresse nvarchar(255) NULL,
    SuiteAdresse nvarchar(255) NULL,
    BoitePostale nvarchar(7) NULL,
    Cedex nvarchar(5) NULL,
    DivisionTerritoriale nvarchar(9) NULL,
    TypeSpecial nvarchar(1) NULL,
    ValeurSpecial nvarchar(32) NULL,
    CodeInsee nvarchar(6) NULL,
    EstInconnue bit NOT NULL CONSTRAINT DF_Adresse_EstInconnue DEFAULT 0,
    TableV2 nvarchar(128) NULL,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_Adresse_Inconnue ON rcs.Adresse (EstInconnue) WHERE EstInconnue = 1;
CREATE UNIQUE INDEX UX_Adresse_IdV2 ON rcs.Adresse (TableV2, IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_Adresse_TypeVoie ON rcs.Adresse (TypeVoie);
CREATE INDEX IX_Adresse_Pays ON rcs.Adresse (Pays);
