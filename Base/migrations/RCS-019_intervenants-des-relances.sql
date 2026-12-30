-- RCS-019 : QUI ENVOIE UNE RELANCE ET QUI LA RECOIT (lot 21 du plan-ed72ac5b, 30/12/2026 ; docs/reconstruction/modele-v3/instances.md).
-- apres: RCS-018_saisies-traitements
--
-- RIG v2 avait deux listes : INTERVENANT (six codes) et AUTEUR, qui en repete trois sous les memes codes. Une seule liste, visee deux fois par la relance.
CREATE TABLE rcs.IntervenantRelance (
    Code nvarchar(5) NOT NULL CONSTRAINT PK_IntervenantRelance PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_IntervenantRelance_EstActif DEFAULT 1
);
GO

-- La longueur du code qu'elles visent. Une base deja importee recoit les cles sans relire ses lignes, l'import suivant les rend fiables (comme PCOL-003).
ALTER TABLE rcs.Relance ALTER COLUMN Auteur nvarchar(5) NULL;
ALTER TABLE rcs.Relance ALTER COLUMN Intervenant nvarchar(5) NOT NULL;
GO
CREATE INDEX IX_Relance_Auteur ON rcs.Relance (Auteur);
CREATE INDEX IX_Relance_Intervenant ON rcs.Relance (Intervenant);
IF EXISTS (SELECT 1 FROM rcs.Relance)
BEGIN
    ALTER TABLE rcs.Relance WITH NOCHECK ADD CONSTRAINT FK_Relance_Auteur FOREIGN KEY (Auteur) REFERENCES rcs.IntervenantRelance (Code);
    ALTER TABLE rcs.Relance WITH NOCHECK ADD CONSTRAINT FK_Relance_Intervenant FOREIGN KEY (Intervenant) REFERENCES rcs.IntervenantRelance (Code);
END
ELSE
BEGIN
    ALTER TABLE rcs.Relance ADD CONSTRAINT FK_Relance_Auteur FOREIGN KEY (Auteur) REFERENCES rcs.IntervenantRelance (Code);
    ALTER TABLE rcs.Relance ADD CONSTRAINT FK_Relance_Intervenant FOREIGN KEY (Intervenant) REFERENCES rcs.IntervenantRelance (Code);
END
