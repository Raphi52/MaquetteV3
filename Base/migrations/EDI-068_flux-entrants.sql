-- apres: EDI-001
-- EDI-068 : les fichiers et les flux que la V3 RECOIT de l'exterieur (lot 8 du plan-e9308773, 19/12/2026 : depots dematerialises,
-- docs\reconstruction\couverture-v2\traitements.md). Pendant des flux SORTANTS d'EDI-001.
--
-- La V2 : la base EDI (EDI_GREFFE, une archive par annee : EDI_GREFFE_2025...) garde chaque FICHIER_ENTRANT recu (un zip de l'INPI,
-- une reponse JSON du controle des pieces...), les FLUX_ENTRANT que son traitement en tire (un par greffe et par depot) et leurs
-- PIECE_JOINTE_ENTRANT (le XML du depot, ses PDF). L'integration ecrit ensuite la base du greffe et note sur le flux ce qu'elle a fait.
-- Classes : Edi\DLL\EdiTools\FichierEntrant.cs, FluxEntrant.cs, PieceJointeEntrant.cs ; types lus dans INFORMATION_SCHEMA.COLUMNS
-- de EDI_GREFFE_2025 (SQL-DEV\DEV) le 19/12/2026. La V3 : les memes trois tables dans la base COMMUNE (un fichier peut viser
-- plusieurs greffes). Seules les colonnes que la V3 remplit sont reprises (nom V2 en commentaire) : l'accuse de reception, le
-- compte rendu et l'archivage VidiGED de la V2 n'ont pas de colonne. Mode d'emploi : Serveur\Socle\Echanges\FluxEntrants.cs.

-- Un fichier recu, tel quel.
CREATE TABLE edi.FichierEntrant (
    Id          int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_FichierEntrant PRIMARY KEY,  -- FICENT_ID_FICENT
    CodeEdi     varchar(20)    NOT NULL,  -- FICENT_CODE_EDI (« INPI_DCA », « DEMAT_PJ_CONTROLE »)
    Etat        int            NOT NULL,  -- FICENT_ETAT : 0 annule, 1 recu, 2 traite, 6 erreur de reception, 7 erreur de traitement
    Nom         varchar(128)   NULL,      -- FICENT_NOM_FICHIER (« 3801_DCA_2841034.zip »)
    Type        varchar(3)     NULL,      -- FICENT_FICHIER_TYPE (« ZIP », « TXT »)
    Contenu     varbinary(max) NULL,      -- FICENT_FICHIER : les octets recus
    CreeLe      datetime       NOT NULL,  -- FICENT_DATE_CREATION
    TraiteLe    datetime       NULL,      -- FICENT_DATE_TRAITEMENT
    Erreur      varchar(max)   NULL,      -- FICENT_ERREUR
    IdfCft      varchar(128)   NULL,      -- FICENT_IDF_CFT (le dossier de reception pour le controle des pieces)
    IdtCft      varchar(128)   NULL,      -- FICENT_IDT_CFT (l'identifiant du controle des pieces)
    Xmlt        varbinary(max) NULL,      -- FICENT_FICHIER_XMLT : le XML technique du fichier (« dca_inpi.xml »)
    NomXmlt     varchar(128)   NULL,      -- FICENT_FICHIER_XMLT_NOM
    Origine     nvarchar(400)  NULL       -- V3 : le fichier du dossier de reception d'ou il a ete pris
);

-- Un flux tire d'un fichier recu, pour un greffe, en attente d'etre integre dans la base de ce greffe.
CREATE TABLE edi.FluxEntrant (
    Id          int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_FluxEntrant PRIMARY KEY,  -- FLUENT_ID_FLUENT
    CodeEdi     varchar(20)    NOT NULL,  -- FLUENT_CODE_EDI
    CodeGreffe  varchar(20)    NOT NULL,  -- FLUENT_CODE_GREFFE (char(4) dans la V2)
    Etat        int            NOT NULL,  -- FLUENT_ETAT : 0 annule, 1 extrait, 2 integre, 7 erreur d'integration
    Flux        varbinary(max) NULL,      -- FLUENT_FLUX
    Type        varchar(3)     NULL,      -- FLUENT_FLUX_TYPE (« XML », « TXT »)
    RigId       int            NULL,      -- FLUENT_RIG_ID : la ligne du greffe (DMND_ID_DMND du depot, DMCTLPJ_ID_DMCTLPJ du controle)
    Reference   varchar(1024)  NULL,      -- FLUENT_REFERENCE (« IdRequest=...;NumLiasse=...;NumDemande=... »)
    IdFichier   int            NULL CONSTRAINT FK_FluxEntrant_Fichier REFERENCES edi.FichierEntrant (Id),  -- FLUENT_ID_FICENT
    CreeLe      datetime       NOT NULL,  -- FLUENT_DATE_CREATION
    IntegreLe   datetime       NULL,      -- FLUENT_DATE_RIG
    Erreur      varchar(max)   NULL       -- FLUENT_ERREUR
);
CREATE INDEX IX_FluxEntrant_AIntegrer ON edi.FluxEntrant (CodeEdi, Etat, CodeGreffe, CreeLe);

-- Une piece d'un flux recu (le XML du depot, un PDF, la reponse JSON...).
CREATE TABLE edi.PieceJointeEntrant (
    Id          int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_PieceJointeEntrant PRIMARY KEY,  -- PIJOEN_ID_PIJOEN
    IdFlux      int            NOT NULL CONSTRAINT FK_PieceJointeEntrant_Flux REFERENCES edi.FluxEntrant (Id),  -- PIJOEN_ID_FLUENT
    Nom         varchar(128)   NULL,      -- PIJOEN_PIECE_NOM (« 288326850-bilan_et_compte_de_resultat.pdf »)
    Type        varchar(3)     NULL,      -- PIJOEN_PIECE_TYPE (« PDF », « XML », « TXT »)
    Reference   varchar(128)   NULL,      -- PIJOEN_REFERENCE (« PJ_231 », « XML-TECHNIQUE »)
    Contenu     varbinary(max) NULL,      -- PIJOEN_PIECE_JOINTE
    CreeLe      datetime       NOT NULL   -- PIJOEN_DATE_CREATION
);
CREATE INDEX IX_PieceJointeEntrant_Flux ON edi.PieceJointeEntrant (IdFlux);
