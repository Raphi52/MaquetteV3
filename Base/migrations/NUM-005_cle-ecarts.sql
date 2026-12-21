-- apres: NUM-005_reprise
-- num.RepriseEcart n'avait ni cle primaire ni index : rien n'y designait une ligne, et le rapport d'une
-- reprise (RepriseNumerotation.cs, WHERE IdReprise = @id) relisait les ecarts de toutes les reprises.
-- Les ecarts n'ont pas de cle naturelle (deux ecarts d'une reprise peuvent etre identiques) : un numero.
-- Toutes les ecritures nomment leurs colonnes (num.Reprendre) : la colonne ajoutee ne les change pas.
-- Relecture de la base du 21/12/2026.
ALTER TABLE num.RepriseEcart ADD Id bigint IDENTITY(1, 1) NOT NULL CONSTRAINT PK_RepriseEcart PRIMARY KEY;
CREATE INDEX IX_RepriseEcart_Reprise ON num.RepriseEcart (IdReprise);
