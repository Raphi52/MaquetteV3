-- apres: SOC-001
-- Validation hierarchique de la fiche RCS, dans la base V3 du greffe.
-- Les valeurs soumises et les deux comptes restent identifies apres la decision.
CREATE TABLE soc.ModificationDossier (
    Id int IDENTITY PRIMARY KEY,
    Dossier int NOT NULL,
    Numero varchar(30) NOT NULL,
    Processus varchar(40) NOT NULL,
    VersionLue char(64) NOT NULL,
    Auteur int NOT NULL REFERENCES soc.Compte(Id),
    Destinataire int NOT NULL REFERENCES soc.Compte(Id),
    Corrections nvarchar(max) NOT NULL CHECK (ISJSON(Corrections) = 1),
    DeposeeLe datetime2 NOT NULL DEFAULT SYSDATETIME(),
    Accord bit NULL,
    DecideeLe datetime2 NULL,
    CHECK (Auteur <> Destinataire),
    CHECK ((Accord IS NULL AND DecideeLe IS NULL) OR (Accord IS NOT NULL AND DecideeLe IS NOT NULL))
);
GO
CREATE UNIQUE INDEX UX_ModificationDossier_Ouverte ON soc.ModificationDossier(Dossier) WHERE Accord IS NULL;
CREATE INDEX IX_ModificationDossier_Destinataire ON soc.ModificationDossier(Destinataire, DeposeeLe) WHERE Accord IS NULL;
