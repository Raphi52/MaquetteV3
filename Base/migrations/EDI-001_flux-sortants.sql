-- EDI-001 : les flux et les fichiers que la V3 echange avec l'exterieur (lot 3 du plan-72560f4a, 19/12/2026 :
-- docs\reconstruction\couverture-v2\traitements.md).
--
-- La V2 : la base EDI du serveur (EDI_GREFFE, et une archive par annee : EDI_GREFFE_2025...) garde chaque FLUX_SORTANT (une
-- ligne extraite de la base d'un greffe, ex. un avis RCS pour la Banque de France) et chaque FICHIER_SORTANT (les flux de
-- TOUS les greffes reunis en un fichier, envoye par CFT). Classes : Edi\DLL\EdiTools\FluxSortant.cs, FichierSortant.cs ;
-- types lus dans INFORMATION_SCHEMA.COLUMNS de EDI_GREFFE_2025 (SQL-DEV\DEV) le 19/12/2026.
-- La V3 : les memes deux tables dans la base COMMUNE (un fichier reunit plusieurs greffes) ; elles existent vides dans
-- chaque base de greffe (meme schema, SOC-008 CA02). Seules les colonnes que la V3 remplit sont reprises (nom V2 en
-- commentaire) : l'envoi CFT, l'accuse de reception et l'archivage VidiGED de la V2 n'ont pas encore de colonne.
-- Mode d'emploi : Serveur\Socle\Echanges\FluxSortants.cs.

-- Un fichier construit. Son identifiant fait le numero du nom de fichier (BDF_RCS_<Id sur 10 chiffres>1.txt) : au jour J, il
-- continue celui de la base EDI de la V2 (FluxSortants.ReprendreNumerotationAsync).
CREATE TABLE edi.FichierSortant (
    Id          int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_FichierSortant PRIMARY KEY,  -- FICSOR_ID_FICSOR
    CodeEdi     varchar(20)    NOT NULL,  -- FICSOR_CODE_EDI (« BDF_RCS »)
    Etat        int            NOT NULL,  -- FICSOR_ETAT : 1 construit, 2 envoye, 6 erreur de construction (FichierSortant.cs:196)
    Nom         varchar(128)   NULL,      -- FICSOR_NOM_FICHIER
    Type        varchar(3)     NULL,      -- FICSOR_FICHIER_TYPE (« TXT »)
    Contenu     varbinary(max) NULL,      -- FICSOR_FICHIER : les octets du fichier, tels qu'envoyes
    CreeLe      datetime       NOT NULL,  -- FICSOR_DATE_CREATION
    IdfCft      varchar(128)   NULL,      -- FICSOR_IDF_CFT : le partenaire CFT (« FB29 » pour la Banque de France)
    Erreur      varchar(max)   NULL,      -- FICSOR_ERREUR
    Chemin      nvarchar(400)  NULL       -- V3 : ou le fichier a ete depose (Echanges:DossierSortie) ; la V3 n'envoie rien
);

-- Un flux extrait de la base d'un greffe, en attente d'etre reuni dans un fichier.
CREATE TABLE edi.FluxSortant (
    Id          int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_FluxSortant PRIMARY KEY,  -- FLUSOR_ID_FLUSOR
    CodeEdi     varchar(20)    NOT NULL,  -- FLUSOR_CODE_EDI
    CodeGreffe  varchar(20)    NOT NULL,  -- FLUSOR_CODE_GREFFE (char(4) dans la V2)
    Etat        int            NOT NULL,  -- FLUSOR_ETAT : 1 extrait, 2 dans un fichier, 6 erreur d'extraction, 7 erreur d'integration
    Flux        varbinary(max) NULL,      -- FLUSOR_FLUX : les octets du flux (Windows-1252 comme la V2)
    Type        varchar(3)     NULL,      -- FLUSOR_FLUX_TYPE
    RigId       int            NULL,      -- FLUSOR_RIG_ID : la ligne du greffe (ex. DBDRC_ID_DBDRC de v2.EDI_BDF_RCS)
    Reference   varchar(1024)  NULL,      -- FLUSOR_REFERENCE
    IdFichier   int            NULL CONSTRAINT FK_FluxSortant_Fichier REFERENCES edi.FichierSortant (Id),  -- FLUSOR_ID_FICSOR
    CreeLe      datetime       NOT NULL,  -- FLUSOR_DATE_CREATION (datetime comme la V2 : meme ordre des flux dans le fichier)
    FichierLe   datetime       NULL,      -- FLUSOR_DATE_FICHIER
    Erreur      varchar(max)   NULL       -- FLUSOR_ERREUR
);
CREATE INDEX IX_FluxSortant_AReunir ON edi.FluxSortant (CodeEdi, Etat, CodeGreffe, CreeLe);
CREATE INDEX IX_FluxSortant_Ligne ON edi.FluxSortant (CodeEdi, CodeGreffe, RigId);
