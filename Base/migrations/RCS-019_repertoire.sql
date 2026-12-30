-- RCS-019 : LES PERSONNES SOUVENT SAISIES, RETROUVEES PAR LEUR ABREGE (lot 30 du plan-ed72ac5b, 30/12/2026 ; docs/reconstruction/modele-v3/procedures.md, « Les personnes autour de la procedure »).
-- apres: RCS-018_saisies-traitements
--     rcs.Repertoire   une partie, un creancier ou un intervenant habituel, selon son usage. Ici les intervenants (INTERVENANT_PC_REPER) ; les autres usages y viendront avec leurs tables.

CREATE TABLE rcs.Repertoire (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Repertoire PRIMARY KEY,
    Usage nvarchar(15) NOT NULL CONSTRAINT CK_Repertoire_Usage CHECK (Usage IN (N'Partie', N'Creancier', N'Intervenant')),
    Abrege nvarchar(16) NULL,
    IdIdentite int NOT NULL CONSTRAINT FK_Repertoire_Identite REFERENCES rcs.Identite (Id),
    IdAdresse int NULL CONSTRAINT FK_Repertoire_Adresse REFERENCES rcs.Adresse (Id),
    QualificationProfession nvarchar(5) NULL CONSTRAINT FK_Repertoire_QualificationProfession REFERENCES ref.QualificationProfession (Code),
    Telephone nvarchar(15) NULL,
    Fax nvarchar(15) NULL,
    Courriel nvarchar(70) NULL,
    NomCoffre nvarchar(100) NULL,               -- son coffre-fort electronique, ou le greffe depose ses documents
    DateDebutCoffre date NULL,
    TableV2 nvarchar(128) NULL,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_Repertoire_IdV2 ON rcs.Repertoire (TableV2, IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_Repertoire_Usage ON rcs.Repertoire (Usage, Abrege);
CREATE INDEX IX_Repertoire_IdIdentite ON rcs.Repertoire (IdIdentite);
CREATE INDEX IX_Repertoire_IdAdresse ON rcs.Repertoire (IdAdresse);
CREATE INDEX IX_Repertoire_QualificationProfession ON rcs.Repertoire (QualificationProfession);
GO

-- Ce que le code lit : le nom a cote.
CREATE VIEW rcs.IntervenantHabituel AS
SELECT r.Id, r.IdIdentite, i.IdPersonne, r.Abrege, i.Civilite, i.Denomination, i.ComplementDenomination, r.IdAdresse, r.QualificationProfession, r.Telephone, r.Fax, r.Courriel, r.NomCoffre,
       r.DateDebutCoffre
FROM rcs.Repertoire AS r JOIN rcs.Identite AS i ON i.Id = r.IdIdentite WHERE r.Usage = N'Intervenant';
