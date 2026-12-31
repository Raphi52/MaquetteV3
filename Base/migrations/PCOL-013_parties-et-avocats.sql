-- PCOL-013 : LES PARTIES D'UNE INSTANCE ET LEURS AVOCATS (lot 31 du plan-ed72ac5b, 31/12/2026 ; docs/reconstruction/modele-v3/instances.md § 6).
-- apres: PCOL-012, RCS-221
--
--     pcol.Mandataire       un avocat ou un representant connu du greffe (MANDATAIRE)
--     pcol.Partie           la place d'une personne dans une instance, sous le nom et l'adresse portes aux actes (PARTIE)
--     pcol.Representation   qui la represente : l'avocat postulant, l'avocat plaidant (PRT_ID_MNDTR_POS, PRT_ID_MNDTR_PLAI)
-- Un nom est une identite (rcs.Identite), que seul PersonnesRcs ecrit et qui ne se modifie jamais : une vieille affaire garde le nom de sa date. Deux vues le rendent a cote.

CREATE TABLE pcol.Mandataire (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Mandataire PRIMARY KEY,
    Abrege nvarchar(16) NULL,                   -- ce que l'agent tape pour le retrouver
    IdIdentite int NOT NULL CONSTRAINT FK_Mandataire_Identite REFERENCES rcs.Identite (Id),
    IdAdresse int NULL CONSTRAINT FK_Mandataire_Adresse REFERENCES rcs.Adresse (Id),
    IdClient int NULL,                          -- le compte qui paie pour lui : rec.Client, jusqu'a fac.Client
    QualificationProfession nvarchar(5) NULL CONSTRAINT FK_Mandataire_QualificationProfession REFERENCES ref.QualificationProfession (Code),
    NumeroCnbf nvarchar(6) NULL,                -- son numero a la caisse des avocats : c'est lui que cite un acte electronique
    NumeroCnbfStructure nvarchar(6) NULL,       -- celui de son cabinet
    Courriel nvarchar(70) NULL,
    Telephone nvarchar(15) NULL,
    NumeroSource nvarchar(36) NULL,             -- ce que cite un partenaire
    EstActif bit NOT NULL CONSTRAINT DF_Mandataire_EstActif DEFAULT 1,   -- 0 : plus propose a la saisie, toujours lisible
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_Mandataire_IdV2 ON pcol.Mandataire (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_Mandataire_Abrege ON pcol.Mandataire (Abrege) WHERE Abrege IS NOT NULL;
CREATE INDEX IX_Mandataire_IdIdentite ON pcol.Mandataire (IdIdentite);
CREATE INDEX IX_Mandataire_IdAdresse ON pcol.Mandataire (IdAdresse);
CREATE INDEX IX_Mandataire_QualificationProfession ON pcol.Mandataire (QualificationProfession);
CREATE INDEX IX_Mandataire_NumeroCnbf ON pcol.Mandataire (NumeroCnbf) WHERE NumeroCnbf IS NOT NULL;

ALTER TABLE rcs.Repertoire ADD CONSTRAINT FK_Repertoire_Mandataire FOREIGN KEY (IdMandataire) REFERENCES pcol.Mandataire (Id);   -- la colonne est neuve (RCS-221) : vide
CREATE INDEX IX_Repertoire_IdMandataire ON rcs.Repertoire (IdMandataire) WHERE IdMandataire IS NOT NULL;

CREATE TABLE pcol.Partie (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Partie PRIMARY KEY,
    NumeroSource nvarchar(36) NULL,             -- ce que cite une edition ou un partenaire
    IdInstance int NOT NULL CONSTRAINT FK_Partie_Instance REFERENCES pcol.Instance (Id),
    QualitePartie nvarchar(5) NOT NULL CONSTRAINT FK_Partie_QualitePartie REFERENCES pcol.QualitePartie (Code),
    Ordre smallint NOT NULL,                    -- quatre instances reprises de RIG v2 portent deux fois le meme : pas d'index unique
    IdIdentite int NOT NULL CONSTRAINT FK_Partie_Identite REFERENCES rcs.Identite (Id),
    IdAdresse int NULL CONSTRAINT FK_Partie_Adresse REFERENCES rcs.Adresse (Id),
    IdDossier int NULL CONSTRAINT FK_Partie_Dossier REFERENCES rcs.Dossier (Id),   -- inscrit au registre, ou non-inscrit
    IdRepertoire int NULL CONSTRAINT FK_Partie_Repertoire REFERENCES rcs.Repertoire (Id),   -- la partie habituelle qu'elle est
    IdClient int NULL,                          -- le compte qui paie pour elle : rec.Client, jusqu'a fac.Client
    Abrege nvarchar(16) NULL,
    CodeGreffe nvarchar(4) NULL CONSTRAINT FK_Partie_CodeGreffe REFERENCES ref.Greffe (Code),   -- ou elle est immatriculee
    ModePresentation nvarchar(3) NULL,          -- comment elle comparait : v2.MODE_PRESENTATION, jusqu'a sa liste neuve
    TexteAssistance nvarchar(max) NULL,
    TexteEsQualite nvarchar(max) NULL,
    Courriel nvarchar(70) NULL,
    Telephone nvarchar(22) NULL,
    ReferencesPartie nvarchar(32) NULL,         -- les siennes
    ReferencesMandataire nvarchar(32) NULL,     -- celles de son avocat
    PresenceJugement nvarchar(5) NOT NULL CONSTRAINT DF_Partie_PresenceJugement DEFAULT N'D',   -- l'exemplaire du jugement qu'elle recoit
    AvecCopieDecision bit NOT NULL CONSTRAINT DF_Partie_AvecCopieDecision DEFAULT 1,
    ModeDelivrance nvarchar(5) NULL CONSTRAINT FK_Partie_ModeDelivrance REFERENCES pcol.ModeDelivrance (Code),   -- comment l'acte lui a ete remis
    DateActe date NULL,                         -- et quand
    AAideTotale bit NOT NULL CONSTRAINT DF_Partie_AAideTotale DEFAULT 0,       -- l'aide juridictionnelle
    AAidePartielle bit NOT NULL CONSTRAINT DF_Partie_AAidePartielle DEFAULT 0,
    NumeroAide nvarchar(30) NULL,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_Partie_IdV2 ON pcol.Partie (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_Partie_IdInstance ON pcol.Partie (IdInstance, QualitePartie, Ordre) INCLUDE (IdIdentite);
CREATE INDEX IX_Partie_IdIdentite ON pcol.Partie (IdIdentite) INCLUDE (IdInstance);
CREATE INDEX IX_Partie_IdAdresse ON pcol.Partie (IdAdresse);
CREATE INDEX IX_Partie_IdDossier ON pcol.Partie (IdDossier) WHERE IdDossier IS NOT NULL;
CREATE INDEX IX_Partie_IdRepertoire ON pcol.Partie (IdRepertoire) WHERE IdRepertoire IS NOT NULL;
CREATE INDEX IX_Partie_QualitePartie ON pcol.Partie (QualitePartie);
CREATE INDEX IX_Partie_CodeGreffe ON pcol.Partie (CodeGreffe) WHERE CodeGreffe IS NOT NULL;
CREATE INDEX IX_Partie_ModeDelivrance ON pcol.Partie (ModeDelivrance) WHERE ModeDelivrance IS NOT NULL;
CREATE INDEX IX_Partie_NumeroSource ON pcol.Partie (NumeroSource) WHERE NumeroSource IS NOT NULL;

CREATE TABLE pcol.Representation (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Representation PRIMARY KEY,
    IdPartie int NOT NULL CONSTRAINT FK_Representation_Partie REFERENCES pcol.Partie (Id) ON DELETE CASCADE,
    Qualite nvarchar(9) NOT NULL CONSTRAINT CK_Representation_Qualite CHECK (Qualite IN (N'Postulant', N'Plaidant')),
    IdMandataire int NOT NULL CONSTRAINT FK_Representation_Mandataire REFERENCES pcol.Mandataire (Id),
    PresenceJugement nvarchar(5) NOT NULL CONSTRAINT DF_Representation_PresenceJugement DEFAULT N'D',   -- l'exemplaire du jugement qu'il recoit
    TableV2 nvarchar(128) NULL,
    IdV2 int NULL                               -- le numero de la partie : une ligne de PARTIE en donne jusqu'a deux
);
CREATE UNIQUE INDEX UX_Representation_IdPartie ON pcol.Representation (IdPartie, Qualite) INCLUDE (IdMandataire, PresenceJugement);
CREATE UNIQUE INDEX UX_Representation_IdV2 ON pcol.Representation (TableV2, IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_Representation_IdMandataire ON pcol.Representation (IdMandataire);
GO

-- Ce que le code lit : le nom a cote. Un avocat n'est pas un mandataire judiciaire (pcol.MandataireNomme).
CREATE VIEW pcol.AvocatNomme AS
SELECT m.Id, m.Abrege, m.IdIdentite, i.IdPersonne, i.Civilite, i.Denomination, i.SirenDeclare AS Siren, m.IdAdresse, m.IdClient, m.QualificationProfession, m.NumeroCnbf, m.NumeroCnbfStructure,
       m.Courriel, m.Telephone, m.NumeroSource, m.EstActif
FROM pcol.Mandataire AS m JOIN rcs.Identite AS i ON i.Id = m.IdIdentite;
GO
-- IdEntreprise : l'identite courante de la personne quand elle est une entreprise du registre. La partie, elle, garde IdIdentite, le nom de sa date : pour retrouver les parties d'une
-- entreprise, on cherche sur IdIdentite par la personne (PersonnesRcs.MemePersonne), jamais sur IdEntreprise.
CREATE VIEW pcol.PartieNommee AS
SELECT p.Id, p.NumeroSource, p.IdInstance, p.QualitePartie, p.Ordre, p.IdIdentite, i.IdPersonne,
       (SELECT c.Id FROM rcs.Identite AS c WHERE c.IdPersonne = i.IdPersonne AND c.EstCourante = 1 AND n.EstEntreprise = 1) AS IdEntreprise,
       i.Civilite, i.Denomination, i.FormeJuridique, i.SirenDeclare AS Siren, i.DateNaissance, i.LieuNaissance,
       i.DepartementNaissance, i.ArrondissementNaissance, i.PaysNaissance, i.Nationalite,
       p.IdAdresse, p.IdDossier, CASE WHEN d.Genre = N'Rcs' THEN p.IdDossier END AS IdDossierRcs, d.NumeroNonInscrit, p.IdRepertoire, p.IdClient, p.Abrege, p.CodeGreffe,
       p.ModePresentation, p.TexteAssistance, p.TexteEsQualite, p.Courriel, p.Telephone, p.ReferencesPartie, p.ReferencesMandataire, p.PresenceJugement, p.AvecCopieDecision,
       p.ModeDelivrance, p.DateActe, p.AAideTotale, p.AAidePartielle, p.NumeroAide,
       pos.IdMandataire AS IdPostulant, ISNULL(pos.PresenceJugement, N'D') AS PresencePostulant, pla.IdMandataire AS IdPlaidant, ISNULL(pla.PresenceJugement, N'D') AS PresencePlaidant
FROM pcol.Partie AS p
JOIN rcs.Identite AS i ON i.Id = p.IdIdentite
JOIN rcs.Personne AS n ON n.Id = i.IdPersonne
LEFT JOIN rcs.Dossier AS d ON d.Id = p.IdDossier
LEFT JOIN pcol.Representation AS pos ON pos.IdPartie = p.Id AND pos.Qualite = N'Postulant'
LEFT JOIN pcol.Representation AS pla ON pla.IdPartie = p.Id AND pla.Qualite = N'Plaidant';
