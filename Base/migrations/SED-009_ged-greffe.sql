-- apres: SOC-016_gestes
-- SED-009, SED-010, SED-011 « La GED du greffe » (lot 15 du plan-78e3a1ea, 21/12/2026) : ranger chaque document produit ou recu et le
-- retrouver, classer / lier / diffuser ceux d'une affaire judiciaire, controler que les documents ranges sont presents et lisibles.
--
-- OU VIT LA GED. RIG v2 range ses documents a deux endroits : GED_RIG, dans sa base (l'archive ZIP du fichier, GedRig.CreateGedRig), et
-- VidiGED, des bases a part par greffe (commun.VIDIGED_BASE, REC-013) ou partent les scans et les documents archives. La V3 n'a pas
-- VidiGED : sa GED est dans la base du greffe. Le FICHIER reste dans v2.GED_RIG (le moteur commun du lot 1 y ecrit deja chaque PDF,
-- comme RIG v2, et toutes les lectures de la V3 l'y prennent : FichierGed) ; le classement JUDICIAIRE reste dans v2.VIDIGED_INDEX,
-- VIDIGED_DJ et VIDIGED_HISTO (tables de RIG v2 reprises telles quelles). Ce qui manquait, et que voici : le RANGEMENT de chaque
-- document -- a quelle affaire il appartient (quel que soit son domaine), d'ou il vient (produit, recu, repris de RIG v2), qui le
-- reference, et son empreinte au moment du rangement, sans laquelle « lisible » ne veut pas dire « intact ».
-- Mode d'emploi : docs/reconstruction/editions-ged.md ; le service : Serveur\Socle\Ged.

CREATE TABLE sed.DocumentGed (
    Id            int              IDENTITY(1, 1) NOT NULL CONSTRAINT PK_DocumentGed PRIMARY KEY,
    Numero        varchar(50)      NOT NULL CONSTRAINT UQ_DocumentGed_Numero UNIQUE,  -- GDRG_NUM_DOCUMENT de v2.GED_RIG (le GUID de VidiGED tant
                                                                                     -- qu'un document repris n'a pas son fichier dans la base)
    Libelle       nvarchar(255)    NOT NULL,
    Extension     varchar(10)      NOT NULL,
    Pages         int              NULL,
    Taille        int              NULL,       -- octets de l'archive rangee (DATALENGTH(GDRG_FICHIER)), celle que l'empreinte couvre
    Empreinte     binary(32)       NULL,       -- SHA-256 de l'archive rangee (HASHBYTES('SHA2_256', GDRG_FICHIER)) ; NULL : rien a couvrir
    Origine       varchar(10)      NOT NULL CONSTRAINT CK_DocumentGed_Origine CHECK (Origine IN ('PRODUIT', 'RECU', 'REPRIS')),
    Reference     varchar(100)     NULL,       -- la table et la colonne qui le referencent, comme GDRG_REFERENCE
    IdSource      int              NULL,       -- la ligne qui le reference (DMNED_ID_DMNED, VGIDX_ID_VGIDX)
    TypeEntite    varchar(30)      NULL,       -- l'affaire : INSTANCE, PROCEDURE_COLLECTIVE, PREVENTION, MESURE, AUDIENCE, DOSSIER_RCS
    IdEntite      int              NULL,
    DateDocument  datetime         NOT NULL,   -- production, reception, ou celle que RIG v2 lui donnait
    RangeLe       datetime         NOT NULL,
    RangePar      varchar(80)      NOT NULL,   -- le compte de l'agent du geste
    BaseVidiged   varchar(50)      NULL,       -- repris sans son fichier : la base VidiGED et le GUID ou RIG v2 le garde
    GuidVidiged   uniqueidentifier NULL
);
GO
CREATE INDEX IX_DocumentGed_Entite ON sed.DocumentGed (TypeEntite, IdEntite);
CREATE INDEX IX_DocumentGed_Source ON sed.DocumentGed (Reference, IdSource);
CREATE INDEX IX_DocumentGed_Vidiged ON sed.DocumentGed (GuidVidiged) WHERE GuidVidiged IS NOT NULL;
GO

-- Un controle du stockage (« Contrôle des scans » de RIG v2, sur la GED de la V3) : les documents lus, d'Id croissant, jusqu'au plafond ;
-- « Poursuivre » repart apres DernierDocument, « Reprendre de zero » du premier (CONTROLE_VIDIGED_EN_COURS.CTRVE_ID_DERNIER_TRAITEMENT).
CREATE TABLE sed.ControleGed (
    Id               int          IDENTITY(1, 1) NOT NULL CONSTRAINT PK_ControleGed PRIMARY KEY,
    Le               datetime     NOT NULL,
    Par              varchar(80)  NOT NULL,
    Documents        int          NOT NULL,
    Presents         int          NOT NULL,
    Lisibles         int          NOT NULL,
    DernierDocument  int          NOT NULL,
    Reste            bit          NOT NULL
);
GO
CREATE TABLE sed.AnomalieGed (
    Id          int            IDENTITY(1, 1) NOT NULL CONSTRAINT PK_AnomalieGed PRIMARY KEY,
    IdControle  int            NOT NULL CONSTRAINT FK_AnomalieGed_Controle REFERENCES sed.ControleGed (Id),
    IdDocument  int            NOT NULL,   -- sed.DocumentGed.Id (sans cle : l'anomalie reste lisible si le document est retire)
    Numero      varchar(50)    NOT NULL,
    Nature      varchar(10)    NOT NULL CONSTRAINT CK_AnomalieGed_Nature CHECK (Nature IN ('ABSENT', 'ILLISIBLE', 'ALTERE', 'VIDIGED')),
    Detail      nvarchar(400)  NOT NULL
);
GO
CREATE INDEX IX_AnomalieGed_Controle ON sed.AnomalieGed (IdControle);
GO

-- La famille des gestes de la GED au journal (soc.Journal exige une famille de soc.FamilleJournal, FK_Journal_Famille de SOC-016) ;
-- conservation : les 6 ans par defaut de SOC-016 (a valider avec le metier, comme les autres familles hors facturation).
INSERT INTO soc.FamilleJournal (Famille, Libelle, Facturation, ConservationAns) VALUES
    ('document-ged', 'Document de la GED du greffe', 0, 6);
