-- FAC-001 : LES BANQUES DES EXPERTISES ET LES DEMANDES DE PAIEMENT AU TRESOR (lot 22 du plan-ed72ac5b, 31/12/2026 ; docs/reconstruction/modele-v3/modele-cible.md § 4.9).
-- apres: PCOL-015
--
--     fac.Banque                 une banque et son carnet de lettres-cheques : celles des expertises ici (BANQUE_EXPERTISE) ; celles du greffe (BANQUE) arrivent au lot 23, d'ou TableV2
--     fac.DemandeTresor          une demande de paiement envoyee a la tresorerie generale (TPG_DEMANDE_TRESOR)
--     fac.LigneDemandeTresor     l'ordonnance ou la procedure dont elle demande le paiement (TPG_ORDONNANCE) : une decision qui y figure ne se supprime plus
-- Les ecritures et paiements de RIG v2 (TPG_ECRITURE, TPG_PAIEMENT) visent des factures : ils passent avec elles, au lot 7.
CREATE TABLE fac.Banque (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Banque PRIMARY KEY,
    Usage nvarchar(16) NOT NULL CONSTRAINT CK_Banque_Usage CHECK (Usage IN (N'Greffe', N'Expertise')),
    Code nvarchar(10) NOT NULL,
    Nom nvarchar(100) NULL,
    LigneAdresse nvarchar(255) NULL,
    SuiteAdresse nvarchar(255) NULL,
    CodePostal nvarchar(32) NULL,
    Localite nvarchar(255) NULL,
    EstPourLettreCheque bit NOT NULL CONSTRAINT DF_Banque_EstPourLettreCheque DEFAULT 0,
    CompteurLettreCheque bigint NULL,  -- le numero du dernier cheque parti
    ModeleLettreCheque nvarchar(60) NULL,
    EstParDefaut bit NOT NULL CONSTRAINT DF_Banque_EstParDefaut DEFAULT 0,
    TableV2 nvarchar(128) NULL,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_Banque_IdV2 ON fac.Banque (TableV2, IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_Banque_Code ON fac.Banque (Usage, Code);

CREATE TABLE fac.DemandeTresor (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_DemandeTresor PRIMARY KEY,
    NumeroDemande nvarchar(11) NOT NULL,
    Etat nvarchar(1) NOT NULL,  -- la lettre de RIG v2 (A, E, P, T)
    IdDemande int NULL CONSTRAINT FK_DemandeTresor_Demande REFERENCES rcs.Demande (Id),
    ValideeLe datetime2(3) NOT NULL,
    IdCompteValidation int NULL CONSTRAINT FK_DemandeTresor_CompteValidation REFERENCES soc.Compte (Id),
    TransmiseLe datetime2(3) NULL,
    AnnuleeLe datetime2(3) NULL,
    IdCompteAnnulation int NULL CONSTRAINT FK_DemandeTresor_CompteAnnulation REFERENCES soc.Compte (Id),
    PaiementAnnuleLe datetime2(3) NULL,
    IdComptePaiementAnnule int NULL CONSTRAINT FK_DemandeTresor_ComptePaiementAnnule REFERENCES soc.Compte (Id),
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_DemandeTresor_IdV2 ON fac.DemandeTresor (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_DemandeTresor_IdDemande ON fac.DemandeTresor (IdDemande) WHERE IdDemande IS NOT NULL;
CREATE INDEX IX_DemandeTresor_IdCompteValidation ON fac.DemandeTresor (IdCompteValidation) WHERE IdCompteValidation IS NOT NULL;
CREATE INDEX IX_DemandeTresor_IdCompteAnnulation ON fac.DemandeTresor (IdCompteAnnulation) WHERE IdCompteAnnulation IS NOT NULL;
CREATE INDEX IX_DemandeTresor_IdComptePaiementAnnule ON fac.DemandeTresor (IdComptePaiementAnnule) WHERE IdComptePaiementAnnule IS NOT NULL;

CREATE TABLE fac.LigneDemandeTresor (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_LigneDemandeTresor PRIMARY KEY,
    IdDemandeTresor int NOT NULL CONSTRAINT FK_LigneDemandeTresor_DemandeTresor REFERENCES fac.DemandeTresor (Id),
    IdDecision int NULL CONSTRAINT FK_LigneDemandeTresor_Decision REFERENCES pcol.Decision (Id),
    IdProcedure int NULL CONSTRAINT FK_LigneDemandeTresor_Procedure REFERENCES pcol.ProcedureCollective (Id),
    TotalDemande decimal(19,4) NOT NULL,
    TotalPaye decimal(19,4) NULL,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_LigneDemandeTresor_IdV2 ON fac.LigneDemandeTresor (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_LigneDemandeTresor_IdDemandeTresor ON fac.LigneDemandeTresor (IdDemandeTresor);
CREATE INDEX IX_LigneDemandeTresor_IdDecision ON fac.LigneDemandeTresor (IdDecision) WHERE IdDecision IS NOT NULL;
CREATE INDEX IX_LigneDemandeTresor_IdProcedure ON fac.LigneDemandeTresor (IdProcedure) WHERE IdProcedure IS NOT NULL;
