-- SED-016 : purger les demandes abandonnees et leurs editions sans perdre ce qui doit rester (R\carnet\socle-editions.json), lot 17 du
-- plan « Reconstruction de RIG -- phase 3 » (plan-78e3a1ea, 19/12/2026). Le code : Serveur\Socle\Exploitation\PurgeDemandes.cs ; mode
-- d'emploi : docs\reconstruction\editions-exploitation.md.
--
-- RIG v2 purge par son menage de nuit (Outils\Exe\OutilExploit\MenageBD -> RigArchivage.Menage.Demande.DeleteDemandeEnX) et ne garde
-- de son passage qu'un fichier de trace sur le serveur. La V3 garde, dans la base du greffe, le compte rendu de chaque purge : quand
-- (heure LOCALE du greffe, SED-015), par qui (un agent, ou la purge de nuit au nom de son compte de service), et chaque demande
-- abandonnee examinee -- purgee avec ce qu'elle emportait, ou gardee avec son motif. La purge de nuit y lit aussi si le greffe a deja
-- eu la sienne ce jour-la (jour LOCAL).

CREATE TABLE sed.Purge (
    Id          int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Purge PRIMARY KEY,
    CodeGreffe  varchar(20)    NOT NULL,
    DebutLocal  datetime2(0)   NOT NULL,     -- heure LOCALE du greffe au debut (son fuseau du catalogue)
    FinLocal    datetime2(0)   NULL,         -- NULL : purge interrompue (une erreur a arrete un lot ; les lots d'avant sont faits)
    DebutUtc    datetime2(0)   NOT NULL CONSTRAINT DF_Purge_DebutUtc DEFAULT (SYSUTCDATETIME()),
    Fuseau      varchar(64)    NOT NULL,
    Site        varchar(40)    NOT NULL,     -- le site de la partie serveur qui l'a faite (« Reunion », « developpement »)
    Origine     varchar(10)    NOT NULL CONSTRAINT CK_Purge_Origine CHECK (Origine IN ('agent', 'nuit')),
    Auteur      varchar(35)    NOT NULL,     -- compte Windows de l'agent, ou du compte de service de la purge de nuit
    Remises     int            NOT NULL CONSTRAINT DF_Purge_Remises DEFAULT (0),
    Purgees     int            NOT NULL CONSTRAINT DF_Purge_Purgees DEFAULT (0),
    Gardees     int            NOT NULL CONSTRAINT DF_Purge_Gardees DEFAULT (0),
    Editions    int            NOT NULL CONSTRAINT DF_Purge_Editions DEFAULT (0),
    Documents   int            NOT NULL CONSTRAINT DF_Purge_Documents DEFAULT (0)
);
CREATE INDEX IX_Purge_Greffe ON sed.Purge (CodeGreffe, DebutLocal DESC);

-- Chaque demande abandonnee examinee : le numero et le nom restent lisibles apres sa purge.
CREATE TABLE sed.PurgeDemande (
    Id          int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_PurgeDemande PRIMARY KEY,
    IdPurge     int            NOT NULL CONSTRAINT FK_PurgeDemande_Purge REFERENCES sed.Purge (Id),
    IdDemande   int            NOT NULL,     -- DMND_ID_DMND (la ligne n'existe plus pour une demande purgee)
    Numero      varchar(11)    NOT NULL,     -- DMND_NUM_DEMANDE
    Nom         varchar(255)   NULL,         -- DMND_NOM
    Decision    varchar(10)    NOT NULL CONSTRAINT CK_PurgeDemande_Decision CHECK (Decision IN ('purgee', 'gardee')),
    Motif       varchar(80)    NULL,         -- gardee : pourquoi (la regle de RIG v2 qui la retient)
    Editions    int            NOT NULL CONSTRAINT DF_PurgeDemande_Editions DEFAULT (0),
    Documents   int            NOT NULL CONSTRAINT DF_PurgeDemande_Documents DEFAULT (0),
    CONSTRAINT CK_PurgeDemande_Motif CHECK ((Decision = 'gardee' AND Motif IS NOT NULL) OR (Decision = 'purgee' AND Motif IS NULL))
);
CREATE INDEX IX_PurgeDemande_Purge ON sed.PurgeDemande (IdPurge);
CREATE INDEX IX_PurgeDemande_Numero ON sed.PurgeDemande (Numero);
