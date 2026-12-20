-- apres: EDI-001_flux-sortants
-- EdiTools/EdiSortant.cs:437-469,519-545 (ResultatEnvoi). Le depot et le retour CFT sont distincts.
-- Base commune uniquement. Une reprise ne deduit ni la composition de l'archive, ni une confirmation
-- de la seule presence d'un fichier. Les anciens flux restent sans justificatif et ne sont pas confirmables.
CREATE TABLE edi.BodaccTransmission (
    IdFichier      int NOT NULL PRIMARY KEY REFERENCES edi.FichierSortant(Id),
    Empreinte      binary(32) NOT NULL,
    NombreFlux     int NOT NULL CHECK (NombreFlux > 0),
    DeposeLe       datetime2 NULL,
    IdtCft         nvarchar(128) NULL,       -- FICSOR_IDT_CFT
    ConfirmeLe     datetime2 NULL,           -- FICSOR_DATE_ENVOI_CFT (succes seulement)
    Applique       bit NOT NULL DEFAULT 0,
    CHECK (ConfirmeLe IS NULL OR (DeposeLe IS NOT NULL AND IdtCft IS NOT NULL)),
    CHECK (Applique = 0 OR ConfirmeLe IS NOT NULL)
);
CREATE UNIQUE INDEX UX_BodaccTransmission_Idt ON edi.BodaccTransmission(IdtCft) WHERE IdtCft IS NOT NULL;

-- Le lien avec le bordereau et les donnees au moment de l'extraction doit survivre
-- a une reaffectation ou une modification dans le greffe avant le retour du partenaire.
CREATE TABLE edi.BodaccSource (
    IdFlux         int NOT NULL PRIMARY KEY REFERENCES edi.FluxSortant(Id),
    CodeEdi        varchar(20) NOT NULL,
    CodeGreffe     varchar(20) NOT NULL,
    RigId          int NOT NULL,
    IdBordereau    int NOT NULL,
    Empreinte      binary(32) NOT NULL, -- donnees du greffe
    EmpreinteFlux  binary(32) NOT NULL, -- XML effectivement extrait et valide
    IdFichier      int NULL REFERENCES edi.BodaccTransmission(IdFichier),
    UNIQUE (CodeEdi, CodeGreffe, RigId)
);
CREATE INDEX IX_BodaccSource_Fichier ON edi.BodaccSource(IdFichier, CodeGreffe);

-- Dans chaque base de greffe : ce recu est valide DANS la transaction des annonces.
-- Apres une coupure avant acquittement dans la commune, le meme retour est sans effet.
CREATE TABLE edi.BodaccApplication (
    IdFichier      int NOT NULL PRIMARY KEY,
    CodeGreffe     varchar(20) NOT NULL,
    Empreinte      binary(32) NOT NULL
);
