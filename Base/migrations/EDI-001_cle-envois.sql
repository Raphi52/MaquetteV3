-- apres: EDI-001_bodacc-envois
-- edi.BodaccEnvoi n'avait pas de cle primaire. Sa cle naturelle (IdBordereau, IdAnnonce) ne peut pas l'etre :
-- IdAnnonce est NULL pour un bordereau PCL entier ; elle reste tenue par la contrainte d'unicite.
-- Toutes les ecritures nomment leurs colonnes (BodaccAnnonces.cs) : la colonne ajoutee ne les change pas.
-- Relecture de la base du 21/12/2026.
ALTER TABLE edi.BodaccEnvoi ADD Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_BodaccEnvoi PRIMARY KEY;
