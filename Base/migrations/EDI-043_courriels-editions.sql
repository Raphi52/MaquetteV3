-- apres: EDI-042, SOC-900_regles-modele, SED-900_regles-modele
-- LES COURRIELS D'UNE EDITION ET SON SUIVI (lot 34 du plan-ed72ac5b, 01/01/2027). Explique : docs/reconstruction/modele-v3/editions-modele.md.
SET XACT_ABORT ON;

-- Un courriel, prepare puis parti : RIG v2 en avait trois tables (DEMANDE_EDITION_EMAIL la file, DEMANDE_EMAIL, EMAIL_ENVOYE les partis). L'etat se lit des dates, il ne se contredit pas.
ALTER TABLE soc.CourrielEnvoye ALTER COLUMN Sujet nvarchar(200) NULL;    -- un courriel prepare sans objet ni texte prend ceux de son modele a l'envoi
ALTER TABLE soc.CourrielEnvoye ALTER COLUMN Corps nvarchar(4000) NULL;
ALTER TABLE soc.CourrielEnvoye ALTER COLUMN Copie nvarchar(max) NULL;
ALTER TABLE soc.CourrielEnvoye ALTER COLUMN Destinataires nvarchar(max) NULL;
ALTER TABLE soc.CourrielEnvoye ADD
    IdEdition int NULL CONSTRAINT FK_CourrielEnvoye_Edition REFERENCES edi.Edition (Id),    -- le document qu'il porte, prepare dans la file
    IdDemande int NULL CONSTRAINT FK_CourrielEnvoye_Demande REFERENCES rcs.Demande (Id),
    PrepareLe datetime2(3) NULL,
    Erreur nvarchar(1000) NULL,
    NombreRelances int NULL,
    RelanceLe datetime2(3) NULL,
    AnnuleLe datetime2(3) NULL,
    AnnulePar nvarchar(50) NULL,
    Etat AS (CASE WHEN AnnuleLe IS NOT NULL THEN N'Annule' WHEN DateEnvoi IS NOT NULL THEN N'Envoye' WHEN Erreur IS NOT NULL THEN N'Echec' ELSE N'AEnvoyer' END) PERSISTED NOT NULL,
    TableV2 nvarchar(128) NULL,
    IdV2 int NULL;
GO
CREATE UNIQUE INDEX UX_CourrielEnvoye_IdV2 ON soc.CourrielEnvoye (TableV2, IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_CourrielEnvoye_IdEdition ON soc.CourrielEnvoye (IdEdition) WHERE IdEdition IS NOT NULL;
CREATE INDEX IX_CourrielEnvoye_IdDemande ON soc.CourrielEnvoye (IdDemande) WHERE IdDemande IS NOT NULL;
CREATE INDEX IX_CourrielEnvoye_Etat ON soc.CourrielEnvoye (Etat, PrepareLe);

-- Le courriel parti qui a porte une edition, ou une ligne commandee : l'historique de RIG v2 et le lien que la V3 tenait a part (sed.CourrielDocument, SED-008).
CREATE TABLE edi.EditionCourriel (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_EditionCourriel PRIMARY KEY,
    IdEdition int NULL CONSTRAINT FK_EditionCourriel_Edition REFERENCES edi.Edition (Id),
    IdLigneEdition int NULL CONSTRAINT FK_EditionCourriel_LigneEdition REFERENCES edi.LigneEdition (Id),
    IdCourriel int NOT NULL CONSTRAINT FK_EditionCourriel_Courriel REFERENCES soc.CourrielEnvoye (Id),
    IdCourrielPrepare int NULL CONSTRAINT FK_EditionCourriel_CourrielPrepare REFERENCES soc.CourrielEnvoye (Id),    -- sa ligne dans la file
    Lien nvarchar(1000) NULL,    -- le lien du document dans le courriel
    EnvoyeLe datetime2(3) NULL,
    Agent nvarchar(80) NULL,    -- NULL : un passage de la file
    TableV2 nvarchar(128) NULL,
    IdV2 int NULL,
    CONSTRAINT CK_EditionCourriel_Objet CHECK (IdEdition IS NOT NULL AND IdLigneEdition IS NULL OR IdEdition IS NULL AND IdLigneEdition IS NOT NULL)
);
CREATE UNIQUE INDEX UX_EditionCourriel_IdV2 ON edi.EditionCourriel (TableV2, IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_EditionCourriel_IdEdition ON edi.EditionCourriel (IdEdition) WHERE IdEdition IS NOT NULL;
CREATE INDEX IX_EditionCourriel_IdLigneEdition ON edi.EditionCourriel (IdLigneEdition) WHERE IdLigneEdition IS NOT NULL;
CREATE INDEX IX_EditionCourriel_IdCourriel ON edi.EditionCourriel (IdCourriel);
CREATE INDEX IX_EditionCourriel_IdCourrielPrepare ON edi.EditionCourriel (IdCourrielPrepare) WHERE IdCourrielPrepare IS NOT NULL;

-- Un lien dont l'edition n'est pas la (creee par la V3 dans l'ancienne table, que l'import refait) n'a plus rien a relier : le courriel reste, et le geste dans soc.Journal.
INSERT INTO edi.EditionCourriel (IdEdition, IdCourriel, Lien, EnvoyeLe, Agent)
SELECT d.IdEdition, d.IdCourriel, d.Lien, d.EnvoyeLe, d.Agent FROM sed.CourrielDocument AS d JOIN edi.Edition AS e ON e.Id = d.IdEdition ORDER BY d.Id;
DROP TABLE sed.CourrielDocument;

-- Ce qui est arrive a une edition dans RIG v2 : validee, reimprimee. La V3 tient les siens dans soc.Journal.
CREATE TABLE edi.EditionSuivi (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_EditionSuivi PRIMARY KEY,
    IdEdition int NOT NULL CONSTRAINT FK_EditionSuivi_Edition REFERENCES edi.Edition (Id),
    Nature nvarchar(12) NOT NULL CONSTRAINT CK_EditionSuivi_Nature CHECK (Nature IN (N'Evenement', N'Reimpression')),
    Libelle nvarchar(200) NULL,
    EstImprimee bit NOT NULL,
    SurvenuLe datetime2(3) NOT NULL,
    Etat nvarchar(2) NULL CONSTRAINT CK_EditionSuivi_Etat CHECK (Etat IN (N'I', N'IT', N'IZ', N'C', N'CT', N'CZ', N'G', N'GT', N'GZ', N'P', N'PT', N'PZ', N'E', N'EZ')),
    ImprimeeLe datetime2(3) NULL,
    NomImprimante nvarchar(255) NULL,
    NumeroGroupe nvarchar(40) NULL,
    TableV2 nvarchar(128) NULL,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_EditionSuivi_IdV2 ON edi.EditionSuivi (TableV2, IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_EditionSuivi_IdEdition ON edi.EditionSuivi (IdEdition);

-- La date d'impression voulue (DEMANDE_EDITION_IMPRESSION_DIFFEREE) et les courriels partis, maintenant que soc.CourrielEnvoye les a.
ALTER TABLE edi.Edition ADD ImpressionPrevueLe datetime2(3) NULL;
ALTER TABLE edi.Edition ADD CONSTRAINT FK_Edition_Courriel FOREIGN KEY (IdCourriel) REFERENCES soc.CourrielEnvoye (Id);
ALTER TABLE edi.LigneEdition ADD CONSTRAINT FK_LigneEdition_Courriel FOREIGN KEY (IdCourriel) REFERENCES soc.CourrielEnvoye (Id);

-- Un nouvel essai d'envoi de RIG v2 (DEMANDE_EDITION_EMAIL_RETRY) est une trace.
ALTER TABLE soc.TraceEnvoi ADD EnvoyeLe datetime2(3) NULL, EstARenvoyer bit NULL, TableV2 nvarchar(128) NULL, IdV2 int NULL;
GO
CREATE UNIQUE INDEX UX_TraceEnvoi_IdV2 ON soc.TraceEnvoi (TableV2, IdV2) WHERE IdV2 IS NOT NULL;
ALTER TABLE soc.TraceEnvoi ADD CONSTRAINT FK_TraceEnvoi_Courriel FOREIGN KEY (IdCourriel) REFERENCES soc.CourrielEnvoye (Id);
ALTER TABLE soc.TraceEnvoi ADD CONSTRAINT FK_TraceEnvoi_LigneEdition FOREIGN KEY (IdLigneEdition) REFERENCES edi.LigneEdition (Id);
