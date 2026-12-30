-- RCS-219 : LES INTERVENANTS SOUVENT SAISIS (lot 30 du plan-ed72ac5b, 30/12/2026 ; docs/reconstruction/modele-v3/procedures.md, « Les personnes autour de la procedure »).
-- apres: RCS-018_saisies-traitements, RCS-218_repertoire-des-creanciers
--     rcs.Repertoire   creee par RCS-218 pour les creanciers ; les intervenants (INTERVENANT_PC_REPER) y ont leur usage, et ce que le greffe garde pour les joindre.

ALTER TABLE rcs.Repertoire ADD
    IdAdresse int NULL CONSTRAINT FK_Repertoire_Adresse REFERENCES rcs.Adresse (Id),   -- ou lui ecrire en tant qu'intervenant ; un creancier a l'adresse de son identite
    QualificationProfession nvarchar(5) NULL CONSTRAINT FK_Repertoire_QualificationProfession REFERENCES ref.QualificationProfession (Code),
    Telephone nvarchar(15) NULL,
    Fax nvarchar(15) NULL,
    Courriel nvarchar(70) NULL,
    NomCoffre nvarchar(100) NULL,               -- son coffre-fort electronique, ou le greffe depose ses documents
    DateDebutCoffre date NULL;
GO

CREATE INDEX IX_Repertoire_IdAdresse ON rcs.Repertoire (IdAdresse);
CREATE INDEX IX_Repertoire_QualificationProfession ON rcs.Repertoire (QualificationProfession);
GO

-- Ce que le code lit : le nom a cote.
CREATE VIEW rcs.IntervenantHabituel AS
SELECT r.Id, r.IdIdentite, i.IdPersonne, r.Abrege, i.Civilite, i.Denomination, i.ComplementDenomination, r.IdAdresse, r.QualificationProfession, r.Telephone, r.Fax, r.Courriel, r.NomCoffre,
       r.DateDebutCoffre
FROM rcs.Repertoire AS r JOIN rcs.Identite AS i ON i.Id = r.IdIdentite WHERE r.Usage = N'Intervenant';
