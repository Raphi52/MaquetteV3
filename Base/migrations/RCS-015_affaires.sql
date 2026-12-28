-- apres: RCS-014_demandes
-- RCS-015 -- L'AFFAIRE, L'ARRIVEE, LES PASSAGES DES AGENTS (lot 29 du plan-ed72ac5b, 28/12/2026 ; docs/reconstruction/modele-v3/modele-cible.md § 4.6, explique dans guichet.md).
--     rcs.Affaire          les demandes que l'on facture ensemble (AFFAIRE)
--     rcs.Arrivee          un pli, un depot, un envoi recu au greffe, avec son numero (ARRIVEE)
--     rcs.DemandePassage   un agent a ouvert une demande : quand, et dans quel etat il l'a laissee (LIGNE_RAPP_GENE, le « rapport general »)
--   L'agent est son compte V3 (soc.Compte.Id), jamais son numero de RIG v2. La demande vise enfin son affaire et son arrivee par une vraie cle.

CREATE TABLE rcs.Affaire (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Affaire PRIMARY KEY,
    Libelle nvarchar(70) NULL,
    NoteInterne nvarchar(200) NULL,
    IdClient int NULL,                          -- le client facture ; vise v2.CLIENT, jusqu'a fac.Client (lot 23)
    IdCompteCreateur int NULL CONSTRAINT FK_Affaire_CompteCreateur REFERENCES soc.Compte (Id),
    IdCompteEnCours int NULL CONSTRAINT FK_Affaire_CompteEnCours REFERENCES soc.Compte (Id),   -- l'agent qui la tient ouverte ; NULL : libre
    MontantInpi decimal(19, 4) NULL,            -- TTC, annonce par le guichet unique (INPI) ; NULL : l'affaire n'en vient pas
    MontantPortefeuille decimal(19, 4) NULL,    -- TTC, regle par le portefeuille du site (« WALLI » de RIG v2)
    CreeLe datetime2(3) NOT NULL CONSTRAINT DF_Affaire_CreeLe DEFAULT SYSDATETIME(),
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_Affaire_IdV2 ON rcs.Affaire (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_Affaire_IdClient ON rcs.Affaire (IdClient) WHERE IdClient IS NOT NULL;
CREATE INDEX IX_Affaire_IdCompteCreateur ON rcs.Affaire (IdCompteCreateur);
CREATE INDEX IX_Affaire_IdCompteEnCours ON rcs.Affaire (IdCompteEnCours) WHERE IdCompteEnCours IS NOT NULL;

CREATE TABLE rcs.Arrivee (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Arrivee PRIMARY KEY,
    NumeroArrivee nvarchar(11) NULL,            -- PAS unique : 8 453 lignes de RIG v2 portent un numero deja pris ; 18 n'en ont pas
    ModeArrivee nvarchar(5) NULL CONSTRAINT FK_Arrivee_ModeArrivee REFERENCES rcs.ModeArrivee (Code),
    ArriveeLe datetime2(3) NULL,
    Nom nvarchar(255) NULL,                     -- l'expediteur
    ReferenceExpediteur nvarchar(35) NULL,
    CaseCourrier nvarchar(10) NULL,
    EstPaiementJoint bit NOT NULL CONSTRAINT DF_Arrivee_EstPaiementJoint DEFAULT 0,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_Arrivee_IdV2 ON rcs.Arrivee (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_Arrivee_NumeroArrivee ON rcs.Arrivee (NumeroArrivee);
CREATE INDEX IX_Arrivee_ModeArrivee ON rcs.Arrivee (ModeArrivee);
CREATE INDEX IX_Arrivee_ArriveeLe ON rcs.Arrivee (ArriveeLe);

CREATE TABLE rcs.DemandePassage (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_DemandePassage PRIMARY KEY,
    IdDemande int NOT NULL CONSTRAINT FK_DemandePassage_Demande REFERENCES rcs.Demande (Id),
    Ordre int NOT NULL,                         -- PAS unique dans la demande : RIG v2 numerote 1 chaque reprise d'une inscription
    IdCompte int NULL CONSTRAINT FK_DemandePassage_Compte REFERENCES soc.Compte (Id),          -- NULL : un automate sans compte
    DateEffective date NOT NULL,                -- le jour ou le travail compte ; parfois le lendemain (260 passages apres l'arret du jour)
    DebuteLe datetime2(3) NOT NULL,
    FiniLe datetime2(3) NULL,                   -- NULL : la demande est encore ouverte, ou l'ecran s'est ferme sans la rendre
    -- L'etat ou l'agent l'a laissee, un de ceux de rcs.Demande ; NULL : il ne l'a pas encore rendue.
    EtatSortie nvarchar(1) NULL CONSTRAINT CK_DemandePassage_EtatSortie CHECK (EtatSortie IN (N'A', N'Q', N'I', N'N', N'W', N'V', N'T', N'O', N'R', N'X')),
    Poste nvarchar(255) NULL,                   -- le poste et la session, ou le programme
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_DemandePassage_IdV2 ON rcs.DemandePassage (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_DemandePassage_IdDemande ON rcs.DemandePassage (IdDemande, Ordre) INCLUDE (IdCompte, EtatSortie, DebuteLe, FiniLe);
CREATE INDEX IX_DemandePassage_IdCompte ON rcs.DemandePassage (IdCompte, DateEffective);
CREATE INDEX IX_DemandePassage_DateEffective ON rcs.DemandePassage (DateEffective) INCLUDE (IdDemande, IdCompte, EtatSortie, DebuteLe, FiniLe);

-- La demande les visait par leur numero de RIG v2, qui est le leur ici. Une base deja importee recoit la cle sans relire ses lignes : les affaires et les arrivees n'arrivent qu'a l'import suivant,
-- qui la rend fiable (MoteurImport.FiabiliserClesAsync).
IF EXISTS (SELECT 1 FROM rcs.Demande WHERE IdAffaire IS NOT NULL)
    ALTER TABLE rcs.Demande WITH NOCHECK ADD CONSTRAINT FK_Demande_Affaire FOREIGN KEY (IdAffaire) REFERENCES rcs.Affaire (Id);
ELSE
    ALTER TABLE rcs.Demande ADD CONSTRAINT FK_Demande_Affaire FOREIGN KEY (IdAffaire) REFERENCES rcs.Affaire (Id);
IF EXISTS (SELECT 1 FROM rcs.Demande WHERE IdArrivee IS NOT NULL)
    ALTER TABLE rcs.Demande WITH NOCHECK ADD CONSTRAINT FK_Demande_Arrivee FOREIGN KEY (IdArrivee) REFERENCES rcs.Arrivee (Id);
ELSE
    ALTER TABLE rcs.Demande ADD CONSTRAINT FK_Demande_Arrivee FOREIGN KEY (IdArrivee) REFERENCES rcs.Arrivee (Id);
