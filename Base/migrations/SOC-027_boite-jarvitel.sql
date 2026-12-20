-- SOC-027 : la boite Jarvitel, dans la base COMMUNE du serveur (plan-9741df71 « Jarvitel chez les greffiers », lot 1, 19/12/2026).
--
-- Le serveur RIG V3 est le point de rencontre entre l'application de l'agent (sur les serveurs RDS du greffe) et Autowin
-- (chez Amitel, sur une machine qui change). L'application depose le message de l'agent ; un relais pose a cote d'Autowin
-- (Outils/Jarvitel/relais.mjs) vient le prendre, le porte dans un fil Autowin et poste la reponse ; l'application la lit.
-- Tout passe par ces deux tables : rien ne se perd quand le serveur ou le relais redemarre.
-- Lecture et ecriture : Serveur\Socle\Jarvitel\BoiteJarvitel.cs ; routes : Contrats\Jarvitel\BoiteJarvitel.cs.

-- Un echange = un fil Autowin, rattache a l'agent, au greffe et a la session de l'application qui l'a ouvert.
-- Agent : le compte Windows tel que la base V3 du greffe l'enregistre (soc.Compte.CompteWindows de CE greffe ; pas de cle
-- etrangere : le compte vit dans la base du greffe, pas ici). L'agent ne lit et ne vise que les echanges de son compte
-- dans ce greffe.
CREATE TABLE soc.EchangeJarvitel (
    Id               bigint IDENTITY(1, 1) NOT NULL CONSTRAINT PK_EchangeJarvitel PRIMARY KEY,
    Agent            varchar(35)   NOT NULL,   -- soc.Compte.CompteWindows (UTLST_LOGIN de la V2)
    Greffe           varchar(20)   NOT NULL,   -- soc.Greffe.CodeGreffe, le greffe de l'adresse
    SessionApp       varchar(64)   NOT NULL,   -- la session de l'application qui l'a ouvert (seule a y deposer)
    FilAutowin       varchar(17)   NULL,       -- « conv-N », pose par le relais (RoutesIdentite.FilJarvitel)
    OuvertLe         datetime2(3)  NOT NULL CONSTRAINT DF_EchangeJarvitel_OuvertLe DEFAULT (SYSUTCDATETIME()),
    DernierMessageLe datetime2(3)  NOT NULL CONSTRAINT DF_EchangeJarvitel_DernierMessageLe DEFAULT (SYSUTCDATETIME()),
    CONSTRAINT CK_EchangeJarvitel_Fil CHECK (FilAutowin IS NULL OR FilAutowin LIKE 'conv-[0-9]%')
);
GO
CREATE INDEX IX_EchangeJarvitel_Agent ON soc.EchangeJarvitel (Agent, Greffe);
GO
-- Un fil Autowin = un echange : les mains de Jarvitel (lot 4) retrouvent l'echange, donc l'application, par son fil.
CREATE UNIQUE INDEX UX_EchangeJarvitel_Fil ON soc.EchangeJarvitel (FilAutowin) WHERE FilAutowin IS NOT NULL;
GO

-- Les messages d'un echange, dans les deux sens. Toutes les dates sont en heure universelle (SYSUTCDATETIME) : le delai
-- de reprise se juge sur l'horloge de la base, la meme pour tous les serveurs.
--  - Sens « agent » : attente (depose) -> pris (le relais l'a, PrisLe, Prises) -> repondu (FiniLe). Un message pris sans
--    reponse depuis 15 min redevient a prendre (relais mort) : aucune tache de fond, la prise le juge a chaque fois.
--  - Sens « jarvitel » : la reponse au message RepondA, nouveau -> lu (FiniLe : premiere lecture par l'agent).
CREATE TABLE soc.MessageJarvitel (
    Id         bigint IDENTITY(1, 1) NOT NULL CONSTRAINT PK_MessageJarvitel PRIMARY KEY,
    IdEchange  bigint          NOT NULL CONSTRAINT FK_MessageJarvitel_Echange REFERENCES soc.EchangeJarvitel (Id) ON DELETE CASCADE,
    Sens       varchar(8)      NOT NULL,
    Texte      nvarchar(max)   NOT NULL,
    Capture    varbinary(max)  NULL,       -- PNG de l'ecran de l'agent, 2 Mo au plus
    Etat       varchar(8)      NOT NULL,
    RepondA    bigint          NULL CONSTRAINT FK_MessageJarvitel_RepondA REFERENCES soc.MessageJarvitel (Id),
    CreeLe     datetime2(3)    NOT NULL CONSTRAINT DF_MessageJarvitel_CreeLe DEFAULT (SYSUTCDATETIME()),
    PrisLe     datetime2(3)    NULL,
    Prises     int             NOT NULL CONSTRAINT DF_MessageJarvitel_Prises DEFAULT (0),
    FiniLe     datetime2(3)    NULL,
    CONSTRAINT CK_MessageJarvitel_Sens CHECK (
        (Sens = 'agent' AND Etat IN ('attente', 'pris', 'repondu') AND RepondA IS NULL)
        OR (Sens = 'jarvitel' AND Etat IN ('nouveau', 'lu') AND RepondA IS NOT NULL AND Capture IS NULL)),
    CONSTRAINT CK_MessageJarvitel_Capture CHECK (Capture IS NULL OR DATALENGTH(Capture) <= 2097152)
);
GO
-- Ce que le relais prend : les messages d'agent pas encore repondus.
CREATE INDEX IX_MessageJarvitel_APrendre ON soc.MessageJarvitel (Id) INCLUDE (IdEchange, Etat, PrisLe) WHERE Sens = 'agent' AND Etat <> 'repondu';
GO
-- Une seule reponse par message d'agent.
CREATE UNIQUE INDEX UX_MessageJarvitel_RepondA ON soc.MessageJarvitel (RepondA) WHERE RepondA IS NOT NULL;
GO
CREATE INDEX IX_MessageJarvitel_Echange ON soc.MessageJarvitel (IdEchange);
