-- RCS-221 : LES PARTIES SOUVENT SAISIES (lot 31 du plan-ed72ac5b, 31/12/2026 ; docs/reconstruction/modele-v3/instances.md § 6).
-- apres: RCS-219
--     rcs.Repertoire   creee par RCS-218 pour les creanciers, completee par RCS-219 pour les intervenants ; les parties habituelles (REPERTORIE) y ont leur usage, et ce qu'une saisie en recopie.

ALTER TABLE rcs.Repertoire ALTER COLUMN Telephone nvarchar(22) NULL;
ALTER TABLE rcs.Repertoire ADD
    IdClient int NULL,                          -- le compte qui paie pour elle : rec.Client, jusqu'a fac.Client
    ModePresentation nvarchar(3) NULL,          -- comment elle comparait d'ordinaire : v2.MODE_PRESENTATION, jusqu'a sa liste neuve
    TexteAssistance nvarchar(max) NULL,
    TexteEsQualite nvarchar(max) NULL,
    IdMandataire int NULL;                      -- son avocat habituel : pcol.Mandataire
GO

-- Ce que le code lit : le nom a cote.
CREATE VIEW rcs.PartieHabituelle AS
SELECT r.Id, r.IdIdentite, i.IdPersonne, r.Abrege, i.Civilite, i.Denomination, i.FormeJuridique, i.SirenDeclare AS Siren, i.DateNaissance, i.Nationalite, r.IdAdresse, r.IdClient, r.ModePresentation,
       r.TexteAssistance, r.TexteEsQualite, r.Courriel, r.Telephone, r.IdMandataire, r.EstActif
FROM rcs.Repertoire AS r JOIN rcs.Identite AS i ON i.Id = r.IdIdentite WHERE r.Usage = N'Partie';
