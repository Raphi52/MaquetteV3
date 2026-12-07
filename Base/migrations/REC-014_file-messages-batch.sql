-- apres: REC-013_vidiged-base
-- Lot 18 du plan-0b5d53ce (04/12/2026) : LA FILE DES MESSAGES BATCH DE RIG v2 dans la base V3.
--
-- RIG v2 pose un message batch dans COMMUN_RIG.dbo.AMIMESSAGE (RigTools\SERVICE\RigMessageBatch.cs : CreateRigMessageBatch ; une ligne
-- « NonTraite », type BATCH) ; un service de RIG v2 le reprend. Exemple : KBisXML2PDF, « Regeneration KBIS de <dossier> » (RigMetier
-- DossierRCS.GenererKBisXml, DossierRCS.cs:2838-2852). Un geste de la V3 pose son message ICI, dans sa transaction (EcrivainEcran.cs,
-- JouerAsync) ; le relais MessagesBatchV2.TransfererAsync le recopie dans COMMUN_RIG, puis KBisXML2PDF le reprend.
--
-- Etat : 'A' a transmettre ; 'E' reclame par un relais, pas encore confirme (une ligne 'E' restee la est a VERIFIER dans
-- COMMUN_RIG.dbo.AMIMESSAGE avant toute reprise : le relais ne la renvoie jamais seul) ; 'T' transmis, IdCommun = AMIMS_ID_AMIMS.
CREATE TABLE rec.FileMessageBatch (
    Id          bigint         NOT NULL CONSTRAINT PK_FileMessageBatch PRIMARY KEY IDENTITY(1, 1),
    -- Le code greffe du message (AMIMS_CODEGREFFE, varchar(20)) : commun.Reprise, comme BodaccV2.CodeGreffeAsync.
    CodeGreffe  varchar(20)    NOT NULL,
    -- Le programme que RIG v2 lance (AMIMS_PROGRAMME_EXEC, varchar(100)), son libelle (AMIMS_LIBELLE, varchar(200)) et ses
    -- parametres « cle=valeur;cle=valeur » (AMIMS_PARAMETRES, varchar(1000)) : AmiSystem.ListeParametre.ToString.
    Programme   varchar(100)   NOT NULL,
    Libelle     varchar(200)   NOT NULL,
    Parametres  varchar(1000)  NULL,
    -- AMIMS_PRIORITE (int NOT NULL) : RigMessage.PrioriteIdleLong = 1 pour une regeneration de KBIS.
    Priorite    int            NOT NULL,
    Etat        char(1)        NOT NULL CONSTRAINT DF_FileMessageBatch_Etat DEFAULT ('A') CONSTRAINT CK_FileMessageBatch_Etat CHECK (Etat IN ('A', 'E', 'T')),
    CreeLe      datetime2(3)   NOT NULL CONSTRAINT DF_FileMessageBatch_Cree DEFAULT (SYSDATETIME()),
    ReclameLe   datetime2(3)   NULL,
    TransmisLe  datetime2(3)   NULL,
    -- L'identifiant de la ligne dans COMMUN_RIG.dbo.AMIMESSAGE (AMIMS_ID_AMIMS), une fois transmise.
    IdCommun    bigint         NULL,
    -- Le dernier refus, pose par le relais : une base injoignable AVANT la reclamation laisse la ligne 'A' (la file la reprend) ; une ligne
-- refusee APRES sa reclamation reste 'E' avec ce message, a verifier dans COMMUN_RIG (voir l'en-tete du fichier).
    Erreur      nvarchar(2000) NULL
);
GO
CREATE INDEX IX_FileMessageBatch_Attente ON rec.FileMessageBatch (Etat, Id) INCLUDE (CodeGreffe, Programme, Libelle, Parametres, Priorite);
