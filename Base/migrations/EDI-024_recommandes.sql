-- EDI-024 : LES LETTRES RECOMMANDEES ET CE QUE LA POSTE EN DIT (lot 24 du plan-ed72ac5b, 01/01/2027 ; docs/reconstruction/modele-v3/echanges.md, modele-cible.md § 4.13).
-- apres: EDI-900, EDI-074, FAC-006, RCS-017
--
--     edi.TypeRetourRecommande  ce qu'est devenue une lettre : recue, refusee, non reclamee...
--     edi.CodeStatutPoste       un statut de suivi de La Poste, et le retour qu'il vaut
--     edi.LettreRecommandee     une lettre recommandee, son numero, et son retour
--     edi.StatutRecommande      un statut recu de La Poste pour une lettre
--
-- RIG v2 ecrivait une meme lettre a deux endroits : son envoi (LETTRE_RECOMMANDEE) et son suivi (LRAR_INFOS), relies par le numero. Une seule ligne ici. Le numero d'une lettre suivie est unique ;
-- celui d'une lettre tapee a la main ne l'est pas (La Poste a redonne en 2008 des plages de 2003) : TypeLettre, vide sur celles-la, dit lesquelles sont suivies.

CREATE TABLE edi.TypeRetourRecommande (
    Code nvarchar(20) NOT NULL CONSTRAINT PK_TypeRetourRecommande PRIMARY KEY,
    Libelle nvarchar(50) NOT NULL,
    EstAGerer bit NOT NULL CONSTRAINT DF_TypeRetourRecommande_EstAGerer DEFAULT 0,   -- un agent doit s'occuper de ce retour
    EstActif bit NOT NULL CONSTRAINT DF_TypeRetourRecommande_EstActif DEFAULT 1
);

CREATE TABLE edi.CodeStatutPoste (
    Code nvarchar(40) NOT NULL CONSTRAINT PK_CodeStatutPoste PRIMARY KEY,
    Libelle nvarchar(200) NOT NULL,
    TypeRetour nvarchar(20) NULL CONSTRAINT FK_CodeStatutPoste_TypeRetour REFERENCES edi.TypeRetourRecommande (Code),
    EstActif bit NOT NULL CONSTRAINT DF_CodeStatutPoste_EstActif DEFAULT 1
);
CREATE INDEX IX_CodeStatutPoste_TypeRetour ON edi.CodeStatutPoste (TypeRetour) WHERE TypeRetour IS NOT NULL;

CREATE TABLE edi.LettreRecommandee (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_LettreRecommandee PRIMARY KEY,
    Numero nvarchar(13) NULL,                   -- sans espaces ; vide : la lettre n'a pas encore son numero
    TypeLettre nvarchar(15) NULL CONSTRAINT CK_LettreRecommandee_TypeLettre CHECK (TypeLettre IN (N'LRAR', N'LR', N'CIPREMIUM_LRAR')),  -- avec avis, simple, pliee et postee par le centre ; vide : pas suivie
    DateEnvoi date NULL,
    EstAvecAccuse bit NOT NULL CONSTRAINT DF_LettreRecommandee_EstAvecAccuse DEFAULT 1,
    TauxRecommandation nvarchar(2) NULL,
    EstCitation bit NOT NULL CONSTRAINT DF_LettreRecommandee_EstCitation DEFAULT 0,      -- citee par commissaire de justice apres son retour
    IdAdresse int NULL CONSTRAINT FK_LettreRecommandee_Adresse REFERENCES rcs.Adresse (Id),
    IdDossier int NULL CONSTRAINT FK_LettreRecommandee_Dossier REFERENCES rcs.Dossier (Id),
    IdAction int NULL CONSTRAINT FK_LettreRecommandee_Action REFERENCES rcs.Action (Id),
    IdDemande int NULL CONSTRAINT FK_LettreRecommandee_Demande REFERENCES rcs.Demande (Id),
    IdEdition int NULL,                         -- v2.DEMANDE_EDITION, jusqu'a edi.Edition
    IdCollection int NULL,                      -- la collection V2 de la lettre
    Civilite nvarchar(7) NULL,                  -- le destinataire tel qu'ecrit sur l'enveloppe ce jour-la
    Nom nvarchar(70) NULL,
    Prenom nvarchar(35) NULL,
    Denomination nvarchar(70) NULL,
    ComplementNom nvarchar(70) NULL,
    Reference1 nvarchar(15) NULL,
    Reference2 nvarchar(15) NULL,
    Reference3 nvarchar(15) NULL,
    TypeRetour nvarchar(20) NULL CONSTRAINT FK_LettreRecommandee_TypeRetour REFERENCES edi.TypeRetourRecommande (Code),
    DateRetour datetime2(3) NULL,
    ModeTraitement nvarchar(40) NULL,           -- SURV : une diligence du registre suit cette lettre
    DateValidation datetime2(3) NULL,           -- un agent a valide le retour
    ModifiePar nvarchar(max) NULL,              -- l'agent qui a corrige le retour a la main : il fait foi
    IdEnveloppe int NULL,                       -- chez le centre d'editions
    Timbre nvarchar(80) NULL,
    IdPliCip nvarchar(14) NULL,
    NumeroRenvoi nvarchar(13) NULL,             -- la lettre qui a remplace celle-ci, perdue
    TableV2 nvarchar(128) NULL,
    IdV2 nvarchar(50) NULL,
    CONSTRAINT CK_LettreRecommandee_Suivie CHECK (TypeLettre IS NULL OR Numero IS NOT NULL)
);
CREATE UNIQUE INDEX UX_LettreRecommandee_IdV2 ON edi.LettreRecommandee (TableV2, IdV2) WHERE IdV2 IS NOT NULL;
CREATE UNIQUE INDEX UX_LettreRecommandee_Suivie ON edi.LettreRecommandee (Numero) WHERE TypeLettre IS NOT NULL;
CREATE INDEX IX_LettreRecommandee_Numero ON edi.LettreRecommandee (Numero) INCLUDE (TypeLettre, TypeRetour, DateRetour);
CREATE INDEX IX_LettreRecommandee_IdEnveloppe ON edi.LettreRecommandee (IdEnveloppe) WHERE IdEnveloppe IS NOT NULL;
CREATE INDEX IX_LettreRecommandee_IdAdresse ON edi.LettreRecommandee (IdAdresse) WHERE IdAdresse IS NOT NULL;
CREATE INDEX IX_LettreRecommandee_IdDossier ON edi.LettreRecommandee (IdDossier) WHERE IdDossier IS NOT NULL;
CREATE INDEX IX_LettreRecommandee_IdAction ON edi.LettreRecommandee (IdAction) WHERE IdAction IS NOT NULL;
CREATE INDEX IX_LettreRecommandee_IdDemande ON edi.LettreRecommandee (IdDemande) WHERE IdDemande IS NOT NULL;
CREATE INDEX IX_LettreRecommandee_IdEdition ON edi.LettreRecommandee (IdEdition) WHERE IdEdition IS NOT NULL;
CREATE INDEX IX_LettreRecommandee_TypeRetour ON edi.LettreRecommandee (TypeRetour) WHERE TypeRetour IS NOT NULL;
CREATE INDEX IX_LettreRecommandee_NumeroRenvoi ON edi.LettreRecommandee (NumeroRenvoi) WHERE NumeroRenvoi IS NOT NULL;

CREATE TABLE edi.StatutRecommande (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_StatutRecommande PRIMARY KEY,
    IdLettreRecommandee int NOT NULL CONSTRAINT FK_StatutRecommande_LettreRecommandee REFERENCES edi.LettreRecommandee (Id),
    CodeStatut nvarchar(40) NOT NULL CONSTRAINT FK_StatutRecommande_CodeStatut REFERENCES edi.CodeStatutPoste (Code),
    DateDepot date NULL,
    DateStatut datetime2(3) NULL,
    Site nvarchar(30) NULL,
    EnregistreLe datetime2(3) NULL,             -- au centre d'editions
    RecuLe datetime2(3) NULL,                   -- au greffe
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_StatutRecommande_IdV2 ON edi.StatutRecommande (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_StatutRecommande_IdLettreRecommandee ON edi.StatutRecommande (IdLettreRecommandee, DateStatut) INCLUDE (CodeStatut, DateDepot);
CREATE INDEX IX_StatutRecommande_CodeStatut ON edi.StatutRecommande (CodeStatut);
