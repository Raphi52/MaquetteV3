-- EDI-030 : LES NOTIFICATIONS AUX AUTRES GREFFES (lot 8 du plan-ed72ac5b, 01/01/2027 ; docs/reconstruction/modele-v3/echanges.md § 7, modele-cible.md § 4.16).
-- apres: EDI-900, EDI-028, RCS-014, RCS-017, PCOL-012, FAC-006_factures-et-encaissements
--
--     edi.NotificationGreffe   une notification a un autre greffe : du registre (Rcs), d'une procedure collective (Judiciaire), ou partie sur papier avant 2011 (Courrier)
--     edi.NotificationObjet    ce qu'une notification du registre annonce, avec sa date d'effet
--     edi.TypeNotification     les types de notification, et ce que le greffe destinataire facture
--
-- Identifiant est le numero sous lequel les flux et les reponses des autres greffes la connaissent : celui de RIG v2, puis la sequence, qui part au-dela. Deux domaines ont pu donner le meme.

CREATE SEQUENCE edi.NumeroNotification AS int START WITH 1000001 INCREMENT BY 1;
GO

CREATE TABLE edi.TypeNotification (
    Code nvarchar(5) NOT NULL CONSTRAINT PK_TypeNotification PRIMARY KEY,
    Libelle nvarchar(150) NULL,
    Montant decimal(19, 4) NULL,                -- ce que le destinataire facture ; 0 : rien
    CodeTarif nvarchar(18) NULL,
    EstActif bit NOT NULL CONSTRAINT DF_TypeNotification_EstActif DEFAULT 1
);

CREATE TABLE edi.NotificationGreffe (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_NotificationGreffe PRIMARY KEY,
    Domaine nvarchar(10) NOT NULL CONSTRAINT CK_NotificationGreffe_Domaine CHECK (Domaine IN (N'Rcs', N'Judiciaire', N'Courrier')),
    Identifiant int NOT NULL CONSTRAINT DF_NotificationGreffe_Identifiant DEFAULT (NEXT VALUE FOR edi.NumeroNotification),
    TypeNotification nvarchar(5) NOT NULL CONSTRAINT FK_NotificationGreffe_TypeNotification REFERENCES edi.TypeNotification (Code),
    CodeGreffe nvarchar(4) NOT NULL CONSTRAINT FK_NotificationGreffe_CodeGreffe REFERENCES ref.Greffe (Code),           -- le destinataire
    TypeDestinataire nvarchar(3) NULL,          -- ce que le debiteur a chez lui : siege (SIE), secondaire (SEC), ancien siege (ASI)
    Etat nvarchar(2) NULL CONSTRAINT CK_NotificationGreffe_Etat CHECK (Etat IN (N'2', N'3', N'4', N'5', N'6', N'8', N'9', N'10')),   -- ListeDeCodes.Fermees["ETAT_TRAITMENT"] ; vide : ne part pas par flux
    IdAction int NULL CONSTRAINT FK_NotificationGreffe_Action REFERENCES rcs.Action (Id),                              -- l'inscription au registre qu'elle annonce
    IdProcedure int NULL CONSTRAINT FK_NotificationGreffe_Procedure REFERENCES pcol.ProcedureCollective (Id),
    IdEvenement int NULL CONSTRAINT FK_NotificationGreffe_Evenement REFERENCES pcol.Evenement (Id),                     -- vide des que l'evenement est supprime
    TypeEvenement nvarchar(10) NULL CONSTRAINT FK_NotificationGreffe_TypeEvenement REFERENCES pcol.TypeEvenement (Code),
    IdDossier int NULL CONSTRAINT FK_NotificationGreffe_Dossier REFERENCES rcs.Dossier (Id),                           -- le debiteur, inscrit ici ou non
    IdDemande int NULL CONSTRAINT FK_NotificationGreffe_Demande REFERENCES rcs.Demande (Id),
    Texte nvarchar(max) NULL,                   -- la mention
    Commentaire nvarchar(max) NULL,
    Motif nvarchar(200) NULL,                   -- pourquoi elle est refusee, en erreur ou close sans envoi
    CreeLe datetime2(3) NULL,
    EnvoyeeLe datetime2(3) NULL,
    RecueLe datetime2(3) NULL,
    TraiteeLe datetime2(3) NULL,                -- la date de la reponse du greffe destinataire
    -- Ce que le greffe doit au destinataire (registre seulement).
    Reglement nvarchar(12) NULL CONSTRAINT CK_NotificationGreffe_Reglement CHECK (Reglement IN (N'ARegler', N'AReglerEdi', N'Rejetee', N'Supprimee', N'Reglee')),
    IdEncaissement int NULL CONSTRAINT FK_NotificationGreffe_Encaissement REFERENCES fac.Encaissement (Id),
    -- Le mandataire du dossier, a qui le destinataire repond.
    Mandataire nvarchar(500) NULL,
    CiviliteMandataire nvarchar(7) NULL,
    NomMandataire nvarchar(70) NULL,
    PrenomMandataire nvarchar(70) NULL,
    IdAdresseMandataire int NULL CONSTRAINT FK_NotificationGreffe_AdresseMandataire REFERENCES rcs.Adresse (Id),
    DestinatairePaiement nvarchar(1) NULL,
    -- L'evenement supprime : sa notification en a une autre, qui l'annule.
    IdNotificationSupprimee int NULL,           -- sa cle est posee plus bas : SQL Server refuse une suite en valeur par defaut dans une table qui se vise elle-meme
    NumeroEvenementSupprime int NULL,           -- il n'existe plus : son numero, pour le flux
    SupprimeePar nvarchar(100) NULL,
    SupprimeeLe datetime2(3) NULL,
    IdV2 int NULL,
    TableV2 nvarchar(128) NULL,
    CONSTRAINT UQ_NotificationGreffe_Identifiant UNIQUE (Domaine, Identifiant),
    CONSTRAINT CK_NotificationGreffe_Cible CHECK (Domaine = N'Judiciaire' AND IdProcedure IS NOT NULL OR Domaine <> N'Judiciaire' AND IdProcedure IS NULL),
    CONSTRAINT CK_NotificationGreffe_Encaissement CHECK (IdEncaissement IS NULL OR Reglement = N'Reglee'),
    CONSTRAINT CK_NotificationGreffe_ARegler CHECK (Domaine <> N'Rcs' OR Reglement IS NOT NULL)
);
ALTER TABLE edi.NotificationGreffe ADD CONSTRAINT FK_NotificationGreffe_NotificationSupprimee FOREIGN KEY (IdNotificationSupprimee) REFERENCES edi.NotificationGreffe (Id);
CREATE UNIQUE INDEX UX_NotificationGreffe_IdV2 ON edi.NotificationGreffe (TableV2, IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_NotificationGreffe_TypeNotification ON edi.NotificationGreffe (TypeNotification);
CREATE INDEX IX_NotificationGreffe_CodeGreffe ON edi.NotificationGreffe (CodeGreffe);
CREATE INDEX IX_NotificationGreffe_IdAction ON edi.NotificationGreffe (IdAction) WHERE IdAction IS NOT NULL;
CREATE INDEX IX_NotificationGreffe_IdProcedure ON edi.NotificationGreffe (IdProcedure) WHERE IdProcedure IS NOT NULL;
CREATE INDEX IX_NotificationGreffe_IdEvenement ON edi.NotificationGreffe (IdEvenement) WHERE IdEvenement IS NOT NULL;
CREATE INDEX IX_NotificationGreffe_TypeEvenement ON edi.NotificationGreffe (TypeEvenement) WHERE TypeEvenement IS NOT NULL;
CREATE INDEX IX_NotificationGreffe_IdDossier ON edi.NotificationGreffe (IdDossier) WHERE IdDossier IS NOT NULL;
CREATE INDEX IX_NotificationGreffe_IdDemande ON edi.NotificationGreffe (IdDemande) WHERE IdDemande IS NOT NULL;
CREATE INDEX IX_NotificationGreffe_IdEncaissement ON edi.NotificationGreffe (IdEncaissement) WHERE IdEncaissement IS NOT NULL;
CREATE INDEX IX_NotificationGreffe_IdAdresseMandataire ON edi.NotificationGreffe (IdAdresseMandataire) WHERE IdAdresseMandataire IS NOT NULL;
CREATE INDEX IX_NotificationGreffe_IdNotificationSupprimee ON edi.NotificationGreffe (IdNotificationSupprimee) WHERE IdNotificationSupprimee IS NOT NULL;
CREATE INDEX IX_NotificationGreffe_Etat ON edi.NotificationGreffe (Etat, CreeLe);

CREATE TABLE edi.NotificationObjet (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_NotificationObjet PRIMARY KEY,
    IdNotificationGreffe int NOT NULL CONSTRAINT FK_NotificationObjet_NotificationGreffe REFERENCES edi.NotificationGreffe (Id) ON DELETE CASCADE,
    Evenement nvarchar(3) NOT NULL,             -- le code du partenaire (TSS, TPE, IMS...)
    DateEffet datetime2(3) NULL,
    TypeEtablissement nvarchar(1) NULL,         -- P principal, S secondaire
    SortActivite nvarchar(1) NULL,
    GreffeOrigine nvarchar(4) NULL CONSTRAINT FK_NotificationObjet_GreffeOrigine REFERENCES ref.Greffe (Code),   -- d'ou vient l'etablissement transfere
    IdAdresseOrigine int NULL CONSTRAINT FK_NotificationObjet_AdresseOrigine REFERENCES rcs.Adresse (Id),
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_NotificationObjet_IdV2 ON edi.NotificationObjet (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_NotificationObjet_IdNotificationGreffe ON edi.NotificationObjet (IdNotificationGreffe);
CREATE INDEX IX_NotificationObjet_GreffeOrigine ON edi.NotificationObjet (GreffeOrigine) WHERE GreffeOrigine IS NOT NULL;
CREATE INDEX IX_NotificationObjet_IdAdresseOrigine ON edi.NotificationObjet (IdAdresseOrigine) WHERE IdAdresseOrigine IS NOT NULL;
