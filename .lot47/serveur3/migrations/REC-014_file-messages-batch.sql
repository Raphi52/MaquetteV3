-- apres: REC-002
-- REC-014 : la FILE DES MESSAGES BATCH de RIG v2 dans la base V3 du greffe (plan-0b5d53ce, lot 18, 04/12/2026).
--
-- Ce que RIG v2 pose dans COMMUN_RIG.dbo.AMIMESSAGE pour que son service le reprenne (BatchMessage.SendDemande,
-- RigMessageBatch.CreateRigMessageBatch, RigTools\TOOLS\BatchMessage.cs:116-136 et :203-213) : la V3 n'appelle AUCUN service. Elle pose
-- le message dans CETTE table, dans la transaction du geste qui le demande (un geste annule ne pose rien), puis l'acheminement
-- (MessagesBatchV2.AcheminerAsync) le range dans COMMUN_RIG.dbo.AMIMESSAGE, dans l'ordre de la file.
--
-- Pourquoi une table de la base du greffe et pas commun.* : le schema commun ne porte que les tables reprises des bases communes, ni plus
-- ni moins (tests\RepriseCommuneCheck\Program.cs:90-93), et AMIMESSAGE en compte 18 millions (SOC-011_supervision.sql:6).
--
-- Les colonnes reprennent les AMIMS_* utiles de RigTools\SQL\COMMON\AMIMESSAGE.cs. Etat : « en attente » jusqu'au depart ; « envoye »
-- une fois la ligne de COMMUN_RIG ecrite (IdCommun) ; « mise de cote » apres trois essais refuses (REC-005 CA02, meme seuil que la recopie).
CREATE TABLE rec.FileMessageBatch (
    Id           int            NOT NULL CONSTRAINT PK_FileMessageBatch PRIMARY KEY IDENTITY(1,1),
    CodeGreffe   varchar(20)    NOT NULL,           -- AMIMS_CODEGREFFE : le greffe du message
    Libelle      varchar(200)   NOT NULL,           -- AMIMS_LIBELLE (« Regeneration KBIS de 1314001 »)
    Programme    varchar(100)   NOT NULL,           -- AMIMS_PROGRAMME_EXEC (« KBisXML2PDF »)
    Parametres   varchar(1000)  NOT NULL,           -- AMIMS_PARAMETRES : « cle=valeur;cle=valeur » (AmiSystem.ListeParametre)
    Priorite     int            NOT NULL,           -- AMIMS_PRIORITE
    TimeOut      int            NOT NULL,           -- AMIMS_TIMEOUT
    Auteur       nvarchar(128)  NOT NULL,           -- AMIMS_UTILISATEUR : le compte de l'agent du geste
    Le           datetime2(3)   NOT NULL CONSTRAINT DF_FileMessageBatch_Le DEFAULT (SYSDATETIME()),
    Etat         varchar(16)    NOT NULL CONSTRAINT DF_FileMessageBatch_Etat DEFAULT ('en attente')
                 CONSTRAINT CK_FileMessageBatch_Etat CHECK (Etat IN ('en attente', 'envoye', 'mise de cote')),
    EnvoyeLe     datetime2(3)   NULL,
    IdCommun     bigint         NULL,               -- AMIMS_ID_AMIMS de la ligne ecrite dans COMMUN_RIG
    Essais       int            NOT NULL CONSTRAINT DF_FileMessageBatch_Essais DEFAULT (0),
    Erreur       nvarchar(2000) NULL
);
CREATE INDEX IX_FileMessageBatch_Attente ON rec.FileMessageBatch (Id) WHERE Etat = 'en attente';
