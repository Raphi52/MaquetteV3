-- apres: EDI-001_bodacc-transmission
-- Dans le greffe, date du retour positif appliqué dans la transaction du reçu.
-- PCL concerne tout le bordereau (IdAnnonce NULL). A/B/C concerne un avis.
-- Les anciens envois restent dans les tables historiques, sans date reconstituée.
CREATE TABLE edi.BodaccEnvoi (
    IdFichier    int NOT NULL REFERENCES edi.BodaccApplication(IdFichier),
    IdBordereau  int NOT NULL,
    IdAnnonce    int NULL,
    ConfirmeLe   datetime2 NOT NULL,
    UNIQUE (IdBordereau, IdAnnonce)
);

-- Borner les verrous de composition au fichier relu.
CREATE INDEX IX_FluxSortant_Fichier ON edi.FluxSortant(IdFichier) WHERE IdFichier IS NOT NULL;
