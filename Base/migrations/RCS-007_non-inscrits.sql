-- apres: RCS-006_inscrits
-- RCS-007 -- LES NON-INSCRITS (lot 26 du plan-ed72ac5b, 23/12/2026 ; docs/reconstruction/modele-v3/modele-cible.md § 4.1, explique dans personnes.md).
--   Une personne que le greffe suit sans qu'elle soit au registre (procedure collective, prevention, certificat de non-inscription) a un dossier comme une autre : un
--   numero, une personne, des dates. NON_INSCRIT de RIG v2 rejoint donc rcs.Dossier, Genre = « NonInscrit ». Ce qu'elle declare est une identite, sa situation ou son
--   capital est sur rcs.DossierMorale ou rcs.DossierPhysique, comme pour un inscrit (RCS-006).
--     rcs.NonInscrit : la vue qui les lit d'un coup. Une vue ne s'ecrit pas.
--   Une recherche de dossiers DU REGISTRE (par numero, SIREN, personne, ou une liste entiere) dit desormais Genre = N'Rcs'.
--   rcs.Action.IdNonInscrit devient un lien vers ce dossier. Il portait le numero de RIG v2 : il est vide ici, et l'import le repose (« liens posés après coup »,
--   MoteurImport.cs). Mesure sur la base de dev le 23/12/2026 : 0 action en portait un.

-- TYPE_NON_INSCRIT
CREATE TABLE rcs.MotifNonInscrit (
    Code nvarchar(5) NOT NULL CONSTRAINT PK_MotifNonInscrit PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_MotifNonInscrit_EstActif DEFAULT 1
);

-- Ce qu'un dossier du registre a toujours, et qu'un non-inscrit n'a pas.
ALTER TABLE rcs.Dossier DROP CONSTRAINT CK_Dossier_EtatDossier;
ALTER TABLE rcs.Dossier ALTER COLUMN TypeRcs nvarchar(3) NULL;
ALTER TABLE rcs.Dossier ALTER COLUMN DateImmatriculation date NULL;
ALTER TABLE rcs.Dossier ALTER COLUMN MotifImmatriculation nvarchar(5) NULL;
ALTER TABLE rcs.Dossier ALTER COLUMN ModifieLe datetime2(3) NULL;
ALTER TABLE rcs.Dossier ALTER COLUMN EtatDossier nvarchar(1) NULL;
DROP INDEX UX_Dossier_NumeroGestion ON rcs.Dossier;
ALTER TABLE rcs.Dossier ALTER COLUMN NumeroGestion nvarchar(11) NOT NULL;   -- un numero de non-inscrit compte onze caracteres
CREATE UNIQUE INDEX UX_Dossier_NumeroGestion ON rcs.Dossier (Genre, NumeroGestion);
ALTER TABLE rcs.Dossier ADD
    MotifNonInscrit nvarchar(5) NULL CONSTRAINT FK_Dossier_MotifNonInscrit REFERENCES rcs.MotifNonInscrit (Code),
    EstPrincipal bit NULL,                      -- deux non-inscrits au meme SIREN : le principal est repris d'abord
    NumeroNonInscrit AS (CASE WHEN Genre = N'NonInscrit' THEN ISNULL(IdV2, Id) END) PERSISTED,
    CONSTRAINT CK_Dossier_EtatDossier CHECK (EtatDossier IN (N'1', N'2', N'3', N'5')),
    CONSTRAINT CK_Dossier_DuRegistre CHECK (Genre <> N'Rcs' OR (TypeRcs IS NOT NULL AND DateImmatriculation IS NOT NULL AND MotifImmatriculation IS NOT NULL
                                            AND ModifieLe IS NOT NULL AND EtatDossier IS NOT NULL));
GO
CREATE INDEX IX_Dossier_MotifNonInscrit ON rcs.Dossier (MotifNonInscrit);
CREATE INDEX IX_Dossier_NumeroNonInscrit ON rcs.Dossier (NumeroNonInscrit);

-- 153 non-inscrits de RIG_DEV n'ont ni nom ni denomination : une identite REPRISE peut etre sans nom, une identite creee en V3 jamais.
ALTER TABLE rcs.Identite DROP CONSTRAINT CK_Identite_Nommee;
ALTER TABLE rcs.Identite ADD CONSTRAINT CK_Identite_Nommee CHECK (Patronyme IS NOT NULL OR Denomination IS NOT NULL OR TableV2 IS NOT NULL);

UPDATE rcs.Action SET IdNonInscrit = NULL WHERE IdNonInscrit IS NOT NULL;
ALTER TABLE rcs.Action ADD CONSTRAINT FK_Action_NonInscrit FOREIGN KEY (IdNonInscrit) REFERENCES rcs.Dossier (Id);
GO
-- Id : le numero que visent encore les tables de RIG v2 (procedures, parties, etablissements... : lots 20 a 27), et celui que rendent les ecrans ; IdDossier : le sien ici.
CREATE VIEW rcs.NonInscrit AS
SELECT d.NumeroNonInscrit AS Id, d.Id AS IdDossier, d.IdIdentite, d.NumeroGestion AS Numero, d.Siren, d.TypeRcs, d.MotifNonInscrit, d.EstPrincipal, d.DateRadiation, d.ModifieLe,
       CONVERT(bit, CASE WHEN m.IdDossier IS NULL THEN 0 ELSE 1 END) AS EstMorale, i.IdAdresse, i.Civilite, i.Denomination, i.Sigle, i.FormeJuridique, i.NomCommercial, i.Enseigne,
       i.Patronyme, i.NomUsage, i.Prenoms, i.DateNaissance, i.NaissanceNonControlee, i.LieuNaissance, i.DepartementNaissance, i.ArrondissementNaissance, i.PaysNaissance,
       i.Nationalite, m.MontantCapital, m.MonnaieCapital
FROM rcs.Dossier AS d
LEFT JOIN rcs.DossierMorale AS m ON m.IdDossier = d.Id
LEFT JOIN rcs.DossierPhysique AS p ON p.IdDossier = d.Id
LEFT JOIN rcs.Identite AS i ON i.Id = COALESCE(m.IdIdentite, p.IdIdentite)
WHERE d.Genre = N'NonInscrit';
