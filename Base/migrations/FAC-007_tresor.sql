-- FAC-007 : LES DEMANDES AU TRESOR PUBLIC, LEURS FACTURES ET LEURS PAIEMENTS (lot 7 du plan-ed72ac5b, 31/12/2026 ; modele-cible.md § 4.11).
-- apres: FAC-006
--
-- RIG v2 tenait deux fois la meme chose : TPG_* pour les ordonnances des procedures collectives, OTIJ_* pour les memoires d'injonction de payer. Une demande dit sa Nature.

DROP INDEX UX_DemandeTresor_IdV2 ON fac.DemandeTresor;
DROP INDEX UX_LigneDemandeTresor_IdV2 ON fac.LigneDemandeTresor;
ALTER TABLE fac.DemandeTresor ADD
    Nature nvarchar(20) NOT NULL CONSTRAINT DF_DemandeTresor_Nature DEFAULT N'ProcedureCollective' CONSTRAINT CK_DemandeTresor_Nature CHECK (Nature IN (N'ProcedureCollective', N'InjonctionPayer')),
    Annee int NULL,
    NumeroBordereau int NULL,
    ModeSignature nvarchar(1) NULL,
    SigneeLe datetime2(3) NULL,
    IdJuge int NULL CONSTRAINT FK_DemandeTresor_Magistrat REFERENCES pcol.Magistrat (Id),
    IdGreffierAssermente int NULL CONSTRAINT FK_DemandeTresor_GreffierAssermente REFERENCES ref.GreffierAssermente (Id),
    TableV2 nvarchar(128) NULL;
ALTER TABLE fac.LigneDemandeTresor ADD
    IdInstance int NULL CONSTRAINT FK_LigneDemandeTresor_Instance REFERENCES pcol.Instance (Id),
    TableV2 nvarchar(128) NULL;
GO
-- Les lignes deja importees sont celles des ordonnances.
UPDATE fac.DemandeTresor SET TableV2 = N'TPG_DEMANDE_TRESOR' WHERE IdV2 IS NOT NULL;
UPDATE fac.LigneDemandeTresor SET TableV2 = N'TPG_ORDONNANCE' WHERE IdV2 IS NOT NULL;
CREATE UNIQUE INDEX UX_DemandeTresor_IdV2 ON fac.DemandeTresor (TableV2, IdV2) WHERE IdV2 IS NOT NULL;
CREATE UNIQUE INDEX UX_LigneDemandeTresor_IdV2 ON fac.LigneDemandeTresor (TableV2, IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_DemandeTresor_IdJuge ON fac.DemandeTresor (IdJuge) WHERE IdJuge IS NOT NULL;
CREATE INDEX IX_DemandeTresor_IdGreffierAssermente ON fac.DemandeTresor (IdGreffierAssermente) WHERE IdGreffierAssermente IS NOT NULL;
CREATE INDEX IX_LigneDemandeTresor_IdInstance ON fac.LigneDemandeTresor (IdInstance) WHERE IdInstance IS NOT NULL;

-- La facture qu'une ligne couvre, ou la part d'encaissement qui l'a reglee.
CREATE TABLE fac.FactureDemandeTresor (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_FactureDemandeTresor PRIMARY KEY,
    IdLigneDemandeTresor int NOT NULL CONSTRAINT FK_FactureDemandeTresor_Ligne REFERENCES fac.LigneDemandeTresor (Id),
    NumeroFacture nvarchar(25) NULL CONSTRAINT FK_FactureDemandeTresor_Facture REFERENCES fac.Facture (NumeroFacture),
    IdVentilation int NULL CONSTRAINT FK_FactureDemandeTresor_Ventilation REFERENCES fac.Ventilation (Id),
    TableV2 nvarchar(128) NULL,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_FactureDemandeTresor_IdV2 ON fac.FactureDemandeTresor (TableV2, IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_FactureDemandeTresor_IdLigneDemandeTresor ON fac.FactureDemandeTresor (IdLigneDemandeTresor);
CREATE INDEX IX_FactureDemandeTresor_NumeroFacture ON fac.FactureDemandeTresor (NumeroFacture) WHERE NumeroFacture IS NOT NULL;
CREATE INDEX IX_FactureDemandeTresor_IdVentilation ON fac.FactureDemandeTresor (IdVentilation) WHERE IdVentilation IS NOT NULL;

CREATE TABLE fac.PaiementTresor (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_PaiementTresor PRIMARY KEY,
    IdLigneDemandeTresor int NOT NULL CONSTRAINT FK_PaiementTresor_Ligne REFERENCES fac.LigneDemandeTresor (Id),
    IdVentilation int NOT NULL CONSTRAINT FK_PaiementTresor_Ventilation REFERENCES fac.Ventilation (Id),
    PayeLe datetime2(3) NULL,
    IdCompte int NULL CONSTRAINT FK_PaiementTresor_Compte REFERENCES soc.Compte (Id),
    TableV2 nvarchar(128) NULL,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_PaiementTresor_IdV2 ON fac.PaiementTresor (TableV2, IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_PaiementTresor_IdLigneDemandeTresor ON fac.PaiementTresor (IdLigneDemandeTresor);
CREATE INDEX IX_PaiementTresor_IdVentilation ON fac.PaiementTresor (IdVentilation);
CREATE INDEX IX_PaiementTresor_IdCompte ON fac.PaiementTresor (IdCompte) WHERE IdCompte IS NOT NULL;

-- Le document produit : pour une ligne (une ordonnance), ou pour la demande entiere (un memoire).
CREATE TABLE fac.EditionDemandeTresor (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_EditionDemandeTresor PRIMARY KEY,
    IdDemandeTresor int NOT NULL CONSTRAINT FK_EditionDemandeTresor_DemandeTresor REFERENCES fac.DemandeTresor (Id),
    IdLigneDemandeTresor int NULL CONSTRAINT FK_EditionDemandeTresor_Ligne REFERENCES fac.LigneDemandeTresor (Id),
    IdEdition int NULL,     -- DEMANDE_EDITION, jusqu'a edi.Edition (lot 8)
    TableV2 nvarchar(128) NULL,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_EditionDemandeTresor_IdV2 ON fac.EditionDemandeTresor (TableV2, IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_EditionDemandeTresor_IdDemandeTresor ON fac.EditionDemandeTresor (IdDemandeTresor);
CREATE INDEX IX_EditionDemandeTresor_IdLigneDemandeTresor ON fac.EditionDemandeTresor (IdLigneDemandeTresor) WHERE IdLigneDemandeTresor IS NOT NULL;
