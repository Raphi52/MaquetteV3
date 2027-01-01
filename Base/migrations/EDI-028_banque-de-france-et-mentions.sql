-- EDI-028 : LES AVIS A LA BANQUE DE FRANCE, LES MENTIONS D'OFFICE DU TRIBUNAL, LES NOTIFICATIONS DES REGISTRES EUROPEENS (lot 8 du plan-ed72ac5b, 01/01/2027 ; docs/reconstruction/modele-v3/echanges.md § 5,
-- modele-cible.md § 4.16).
-- apres: EDI-900, EDI-027, PCOL-003, RCS-017
--
--     edi.AvisBanqueFrance      un avis a la Banque de France, sur un jugement ou sur une formalite du registre
--     edi.MentionTransmise      une mention d'office que le tribunal demande au registre
--     edi.NotificationBris      une notification recue des registres europeens, et la reponse du greffe
--
-- RIG v2 avait deux tables d'avis : EDI_BDF (jugements) et EDI_BDF_RCS (registre). Une seule ici, Nature dit laquelle. Un avis du registre garde son numero ; un avis de jugement en prend un neuf (les deux
-- suites se croisaient), le sien reste dans IdV2. Les numeros de gestion et de procedure restent ecrits : c'est ce que l'avis a dit, et un debiteur non inscrit n'a que le numero « F » que son avis lui a donne.

CREATE TABLE edi.AvisBanqueFrance (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_AvisBanqueFrance PRIMARY KEY,
    Nature nvarchar(10) NOT NULL CONSTRAINT CK_AvisBanqueFrance_Nature CHECK (Nature IN (N'Jugement', N'Rcs')),
    Etat nvarchar(10) NOT NULL CONSTRAINT CK_AvisBanqueFrance_Etat CHECK (Etat IN (N'ATraiter', N'AEnvoyer', N'Envoye', N'Ecarte')),
    IdDossier int NULL CONSTRAINT FK_AvisBanqueFrance_Dossier REFERENCES rcs.Dossier (Id),                            -- vide : un debiteur non inscrit, ou un dossier disparu
    IdProcedure int NULL CONSTRAINT FK_AvisBanqueFrance_Procedure REFERENCES pcol.ProcedureCollective (Id),           -- un avis de jugement
    NumeroGestion nvarchar(10) NULL,            -- « 2019B00123 », ou « 2019F00001 » pour un non-inscrit
    NumeroProcedure nvarchar(10) NULL,
    Siren nvarchar(9) NULL,
    TypeEntite nvarchar(1) NULL CONSTRAINT CK_AvisBanqueFrance_TypeEntite CHECK (TypeEntite IN (N'M', N'P', N'F')),     -- morale, physique, non inscrite
    CodeProcessus nvarchar(40) NULL,            -- la formalite du registre (MB2, RA1...)
    TypeEvenement nvarchar(10) NULL CONSTRAINT FK_AvisBanqueFrance_TypeEvenement REFERENCES pcol.TypeEvenement (Code), -- l'evenement de la procedure
    CodeJugement nvarchar(3) NULL,              -- le jugement chez la Banque de France
    EstAnnulation bit NOT NULL CONSTRAINT DF_AvisBanqueFrance_EstAnnulation DEFAULT 0,                                 -- annule un avis deja envoye
    DateEffet date NULL,
    DateEcheance date NULL,
    DateCessationPaiement date NULL,
    Texte nvarchar(max) NULL,                   -- un avis du registre : ses lignes, telles qu'elles partent ; un avis de jugement : son recit
    CreeLe datetime2(3) NULL,                   -- vide sur un avis du registre : RIG v2 ne la notait pas
    NumeroFichier bigint NULL,                  -- le fichier qui l'a porte
    EnvoyeLe datetime2(3) NULL,
    TableV2 nvarchar(128) NULL,
    IdV2 int NULL,
    CONSTRAINT CK_AvisBanqueFrance_Jugement CHECK (Nature <> N'Jugement' OR (NumeroProcedure IS NOT NULL AND CodeProcessus IS NULL)),
    CONSTRAINT CK_AvisBanqueFrance_Rcs CHECK (Nature <> N'Rcs' OR (NumeroGestion IS NOT NULL AND CodeProcessus IS NOT NULL AND IdProcedure IS NULL AND EstAnnulation = 0))
);
CREATE UNIQUE INDEX UX_AvisBanqueFrance_IdV2 ON edi.AvisBanqueFrance (TableV2, IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_AvisBanqueFrance_IdDossier ON edi.AvisBanqueFrance (IdDossier) WHERE IdDossier IS NOT NULL;
CREATE INDEX IX_AvisBanqueFrance_IdProcedure ON edi.AvisBanqueFrance (IdProcedure) WHERE IdProcedure IS NOT NULL;
CREATE INDEX IX_AvisBanqueFrance_TypeEvenement ON edi.AvisBanqueFrance (TypeEvenement) WHERE TypeEvenement IS NOT NULL;
CREATE INDEX IX_AvisBanqueFrance_AEnvoyer ON edi.AvisBanqueFrance (Nature, DateEffet) INCLUDE (IdDossier, IdProcedure) WHERE Etat = N'AEnvoyer';
CREATE INDEX IX_AvisBanqueFrance_EnvoyeLe ON edi.AvisBanqueFrance (Nature, EnvoyeLe) INCLUDE (NumeroFichier, EstAnnulation) WHERE EnvoyeLe IS NOT NULL;
CREATE INDEX IX_AvisBanqueFrance_NumeroGestion ON edi.AvisBanqueFrance (Nature, NumeroGestion) INCLUDE (Siren, NumeroProcedure) WHERE NumeroGestion IS NOT NULL;

CREATE TABLE edi.MentionTransmise (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_MentionTransmise PRIMARY KEY,
    IdEvenement int NULL CONSTRAINT FK_MentionTransmise_Evenement REFERENCES pcol.Evenement (Id),      -- vide : l'evenement est supprime depuis
    IdDossier int NULL CONSTRAINT FK_MentionTransmise_Dossier REFERENCES rcs.Dossier (Id),             -- le dossier a mentionner
    IdNotification int NULL,                    -- la notification d'un autre greffe qui l'a demandee (v2.DEMAT_NOTIF, jusqu'au lot 33)
    NumeroProcedure nvarchar(10) NOT NULL,
    NumeroGestion nvarchar(10) NOT NULL,
    TypeEvenement nvarchar(10) NOT NULL CONSTRAINT FK_MentionTransmise_TypeEvenement REFERENCES pcol.TypeEvenement (Code),
    TypeMention nvarchar(2) NOT NULL CONSTRAINT CK_MentionTransmise_TypeMention CHECK (TypeMention IN (N'C', N'R', N'CR', N'S')),  -- mention, radiation, mention puis radiation, sans effet
    Texte nvarchar(max) NOT NULL,
    DateEffet date NOT NULL,
    DateJugement date NULL,
    DureeMois int NULL,                         -- d'une interdiction de gerer
    EstInscrite bit NOT NULL CONSTRAINT DF_MentionTransmise_EstInscrite DEFAULT 0,                     -- la formalite est faite au registre
    EstEvenementSupprime bit NOT NULL CONSTRAINT DF_MentionTransmise_EstEvenementSupprime DEFAULT 0,
    InscriteLe datetime2(3) NULL,               -- vide sur les plus anciennes
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_MentionTransmise_IdV2 ON edi.MentionTransmise (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_MentionTransmise_IdEvenement ON edi.MentionTransmise (IdEvenement) WHERE IdEvenement IS NOT NULL;
CREATE INDEX IX_MentionTransmise_IdDossier ON edi.MentionTransmise (IdDossier) WHERE IdDossier IS NOT NULL;
CREATE INDEX IX_MentionTransmise_IdNotification ON edi.MentionTransmise (IdNotification) WHERE IdNotification IS NOT NULL;
CREATE INDEX IX_MentionTransmise_TypeEvenement ON edi.MentionTransmise (TypeEvenement);
CREATE INDEX IX_MentionTransmise_AInscrire ON edi.MentionTransmise (DateEffet) INCLUDE (NumeroGestion) WHERE EstInscrite = 0 AND EstEvenementSupprime = 0;
CREATE INDEX IX_MentionTransmise_InscriteLe ON edi.MentionTransmise (InscriteLe) WHERE InscriteLe IS NOT NULL;

CREATE TABLE edi.NotificationBris (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_NotificationBris PRIMARY KEY,
    IdentifiantBris nvarchar(50) NULL,
    TypeFormalite nvarchar(50) NULL,            -- REGISTER_BRANCH, UPDATE_BRANCH...
    Etat nvarchar(10) NOT NULL CONSTRAINT CK_NotificationBris_Etat CHECK (Etat IN (N'Recue', N'Traitee', N'Repondue', N'EnErreur')),
    Resultat nvarchar(25) NULL,                 -- ce que le greffe repond : TRAITE_OK, REJET_AUTRE
    MotifRejet nvarchar(max) NULL,
    IdDemande int NULL CONSTRAINT FK_NotificationBris_Demande REFERENCES rcs.Demande (Id),
    GuidDocument uniqueidentifier NULL,         -- son PDF au coffre du greffe (jusqu'a doc.Document, lot 9)
    RecueLe datetime2(3) NOT NULL,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_NotificationBris_IdV2 ON edi.NotificationBris (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_NotificationBris_IdDemande ON edi.NotificationBris (IdDemande) WHERE IdDemande IS NOT NULL;
CREATE INDEX IX_NotificationBris_IdentifiantBris ON edi.NotificationBris (IdentifiantBris) WHERE IdentifiantBris IS NOT NULL;
