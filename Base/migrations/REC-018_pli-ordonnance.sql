-- apres: REC-012
-- Un lien par annexe effectivement retenue à la signature. Il doit survivre
-- à la disparition d'une édition pour empêcher le départ de sa lettre seule.
CREATE TABLE rec.AnnexeOrdonnance (
    IdNotification int NOT NULL,
    IdEdition int NOT NULL PRIMARY KEY,
    Nature varchar(10) NOT NULL CHECK (Nature IN ('Scan', 'Facture')),
    CONSTRAINT UQ_AnnexeOrdonnance UNIQUE (IdNotification, Nature),
    CONSTRAINT CK_AnnexeOrdonnance CHECK (IdEdition > IdNotification)
);
