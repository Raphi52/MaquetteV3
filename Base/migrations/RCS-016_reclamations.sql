-- apres: RCS-015_affaires
-- RCS-016 -- LES RECLAMATIONS (lot 29 du plan-ed72ac5b, 29/12/2026 ; docs/reconstruction/modele-v3/modele-cible.md § 4.6, explique dans guichet.md).
--     rcs.TypeReclamation     ce qui manque a la demande : une piece, une information, une provision (TYPE_EVENEMENT)
--     ref.Motif               les motifs que l'agent choisit, et les decisions ou chacun s'emploie (CODE_MOTIF)
--     rcs.Reclamation         une demande mise en attente, reclamee ou refusee, avec ses frais (EVENEMENT_ATTENDU)
--     rcs.ReclamationMotif    un motif de la reclamation, avec son texte (MOTIF_EVENEMENT)
--     rcs.ReclamationSuite    chaque fois que la demande a ete reclamee, mise en attente ou refusee, et quand la reponse est venue (EVENEMENT_ATTENDU_DETAIL)

CREATE TABLE rcs.TypeReclamation (
    Code nvarchar(10) NOT NULL CONSTRAINT PK_TypeReclamation PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,       -- la phrase du courrier (« Votre demande fait apparaître les irrégularités suivantes : »)
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_TypeReclamation_EstActif DEFAULT 1
);

CREATE TABLE ref.Motif (
    Code nvarchar(10) NOT NULL CONSTRAINT PK_Motif PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,       -- le texte propose a l'agent (963 caracteres au plus dans RIG_DEV)
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_Motif_EstActif DEFAULT 1,
    -- Ou l'agent peut le choisir : une reclamation ou un refus, selon ce que la demande traite.
    EstReclamationRegistre bit NOT NULL CONSTRAINT DF_Motif_EstReclamationRegistre DEFAULT 0,
    EstRefusRegistre bit NOT NULL CONSTRAINT DF_Motif_EstRefusRegistre DEFAULT 0,
    EstReclamationComptes bit NOT NULL CONSTRAINT DF_Motif_EstReclamationComptes DEFAULT 0,
    EstRefusComptes bit NOT NULL CONSTRAINT DF_Motif_EstRefusComptes DEFAULT 0,
    EstReclamationActes bit NOT NULL CONSTRAINT DF_Motif_EstReclamationActes DEFAULT 0,
    EstRefusActes bit NOT NULL CONSTRAINT DF_Motif_EstRefusActes DEFAULT 0,
    EstInscription bit NOT NULL CONSTRAINT DF_Motif_EstInscription DEFAULT 0,
    EstJudiciaire bit NOT NULL CONSTRAINT DF_Motif_EstJudiciaire DEFAULT 0,
    MotifInpi int NULL,                         -- le numero du motif de l'INPI qui lui repond ; NULL : l'INPI n'en a pas
    MotifInfogreffe int NULL                    -- celui d'Infogreffe, pour une formalite de surete recue d'eux
);

CREATE TABLE rcs.Reclamation (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Reclamation PRIMARY KEY,
    IdDemande int NOT NULL CONSTRAINT FK_Reclamation_Demande REFERENCES rcs.Demande (Id),
    TypeReclamation nvarchar(10) NOT NULL CONSTRAINT FK_Reclamation_TypeReclamation REFERENCES rcs.TypeReclamation (Code),
    EstSurvenue bit NOT NULL CONSTRAINT DF_Reclamation_EstSurvenue DEFAULT 0,   -- « état survenu » ; 0 : une mise en attente, rien n'est encore parti
    TransmiseLe datetime2(3) NULL,
    DossierAttendu nvarchar(10) NULL,           -- le numero du dossier, ou de la demande, que l'on attend : du texte tape, pas un lien
    DemandeAttendue nvarchar(10) NULL,
    FraisReclamation decimal(19, 4) NULL,
    FraisRefus decimal(19, 4) NULL,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_Reclamation_IdV2 ON rcs.Reclamation (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_Reclamation_IdDemande ON rcs.Reclamation (IdDemande, Id) INCLUDE (TypeReclamation, TransmiseLe);
CREATE INDEX IX_Reclamation_TypeReclamation ON rcs.Reclamation (TypeReclamation);

CREATE TABLE rcs.ReclamationMotif (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_ReclamationMotif PRIMARY KEY,
    IdReclamation int NOT NULL CONSTRAINT FK_ReclamationMotif_Reclamation REFERENCES rcs.Reclamation (Id),
    Ordre int NOT NULL,                         -- PAS unique dans la reclamation : 96 rangs en double dans RIG_DEV
    Motif nvarchar(10) NOT NULL CONSTRAINT FK_ReclamationMotif_Motif REFERENCES ref.Motif (Code),
    Texte nvarchar(max) NULL,                   -- tel que l'agent l'a ecrit (5 734 caracteres au plus dans RIG_DEV)
    EstLeve bit NOT NULL CONSTRAINT DF_ReclamationMotif_EstLeve DEFAULT 0,      -- la reponse est venue : il ne s'imprime plus
    MontantManquant decimal(19, 4) NULL,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_ReclamationMotif_IdV2 ON rcs.ReclamationMotif (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_ReclamationMotif_IdReclamation ON rcs.ReclamationMotif (IdReclamation, Ordre) INCLUDE (Motif, EstLeve);
CREATE INDEX IX_ReclamationMotif_Motif ON rcs.ReclamationMotif (Motif);

CREATE TABLE rcs.ReclamationSuite (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_ReclamationSuite PRIMARY KEY,
    IdReclamation int NOT NULL CONSTRAINT FK_ReclamationSuite_Reclamation REFERENCES rcs.Reclamation (Id),
    TraiteeLe datetime2(3) NULL,
    -- L'etat ou la demande est passee ce jour-la, un de ceux de rcs.Demande.
    EtatDemande nvarchar(1) NULL CONSTRAINT CK_ReclamationSuite_EtatDemande CHECK (EtatDemande IN (N'A', N'Q', N'I', N'N', N'W', N'V', N'T', N'O', N'R', N'X')),
    RecueLe datetime2(3) NULL,                  -- la reponse du demandeur ; NULL : on l'attend encore
    FraisReclamation decimal(19, 4) NULL,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_ReclamationSuite_IdV2 ON rcs.ReclamationSuite (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_ReclamationSuite_IdReclamation ON rcs.ReclamationSuite (IdReclamation, Id) INCLUDE (EtatDemande, TraiteeLe, RecueLe);
