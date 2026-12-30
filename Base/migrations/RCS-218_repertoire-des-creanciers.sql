-- RCS-218 : LE REPERTOIRE DES PERSONNES SOUVENT SAISIES (lot 6 du plan-502d009e, 30/12/2026 ; modele-cible.md, « rcs.Repertoire »).
-- apres: RCS-004
--
-- RIG v2 tient les creanciers habituels dans CREANCIER_REPERTO. Leur nom et leur adresse etaient deja repris (rcs.Identite) ; ici, ce qui n'appartient qu'au repertoire :
-- l'abrege, le greffe ou le creancier est immatricule, et s'il est encore propose a la saisie.
-- L'adresse est celle de l'identite visee (rcs.Identite.IdAdresse). Corriger une entree lui donne une identite neuve : une inscription passee garde la sienne.
-- AUCUN INDEX UNIQUE sur l'abrege : 1 085 entrees de RIG_DEV n'en ont que 1 030 distincts (30/12/2026). L'ecrivain refuse un doublon neuf (EcrivainCreanciersRepertories.cs).
-- Une base deja importee garde la table vide jusqu'a son prochain import (Serveur/Import/ReglesSuretes.cs).
CREATE TABLE rcs.Repertoire (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Repertoire PRIMARY KEY,
    Usage nvarchar(16) NOT NULL CONSTRAINT CK_Repertoire_Usage CHECK (Usage IN (N'Partie', N'Creancier', N'Intervenant')),
    Abrege nvarchar(16) NOT NULL,
    IdIdentite int NOT NULL CONSTRAINT FK_Repertoire_Identite REFERENCES rcs.Identite (Id),
    CodeGreffe nvarchar(4) NULL,                -- le greffe ou la personne est immatriculee
    EstActif bit NOT NULL CONSTRAINT DF_Repertoire_EstActif DEFAULT 1,   -- 0 : plus propose a la saisie, toujours lisible
    TableV2 nvarchar(128) NULL,
    IdV2 int NULL
);
CREATE INDEX IX_Repertoire_Abrege ON rcs.Repertoire (Usage, Abrege);
CREATE INDEX IX_Repertoire_IdIdentite ON rcs.Repertoire (IdIdentite);
CREATE UNIQUE INDEX UX_Repertoire_IdV2 ON rcs.Repertoire (TableV2, IdV2) WHERE IdV2 IS NOT NULL;
