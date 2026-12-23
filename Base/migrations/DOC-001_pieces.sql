-- apres: RCS-009_beneficiaires
-- DOC-001 -- LES PIECES (lot 26 du plan-ed72ac5b, 23/12/2026 ; docs/reconstruction/modele-v3/modele-cible.md § 4.17, explique dans personnes.md § 6).
--   RIG v2 a neuf tables de pieces, une par objet qu'elles accompagnent (une divergence, une action, un depot, une affaire...). Une seule ici : une ligne dit a quoi un
--   document est rattache. Premiere source : DIVERGENCE_PJ, les pieces d'un signalement (sa synthese, ses justificatifs, l'accuse de reception de la lettre envoyee).
--   Le lot 9 ajoute les autres rattachements (une colonne chacun, un seul rempli par ligne : il elargit CK_Piece_Rattachement et CK_Piece_TypePiece) et doc.Document ;
--   d'ici la, GuidDocument designe le fichier dans la GED, comme rcs.ActeDepose.GuidDocument.

CREATE TABLE doc.Piece (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Piece PRIMARY KEY,
    IdDivergence int NULL CONSTRAINT FK_Piece_Divergence REFERENCES rcs.Divergence (Id),
    Ordre smallint NOT NULL,
    TypePiece nvarchar(20) NOT NULL,
    NomFichier nvarchar(128) NOT NULL,
    GuidDocument uniqueidentifier NULL,
    NombrePages int NULL,
    Taille int NULL,                            -- en octets
    EstDematerialisee bit NOT NULL CONSTRAINT DF_Piece_EstDematerialisee DEFAULT 0,     -- recue avec le signalement, par le portail
    CreeLe datetime2(3) NOT NULL,
    TableV2 nvarchar(128) NULL,
    IdV2 int NULL,
    CONSTRAINT CK_Piece_Rattachement CHECK (IdDivergence IS NOT NULL),
    CONSTRAINT CK_Piece_TypePiece CHECK (TypePiece IN (N'Synthese', N'Justif', N'ARN_LRAR'))
);
CREATE UNIQUE INDEX UX_Piece_IdV2 ON doc.Piece (TableV2, IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_Piece_IdDivergence ON doc.Piece (IdDivergence);
