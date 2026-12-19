-- apres: EDI-001
-- EDI-067 : la transmission des depots a l'INPI (EDI INPI_SUPDOUBLE_DEPOT, lot 7 du plan-e9308773, 19/12/2026 ;
-- docs\reconstruction\couverture-v2\traitements.md, ligne INPI / RNE). Mode d'emploi : Serveur\Socle\Echanges\InpiImr.cs.
--
-- La V2 : chaque flux sortant de cet EDI porte deux PIECE_JOINTE_SORTANT (le bordereau XML, et la REFERENCE du PDF de l'acte dans
-- VidiGED : base, GUID, greffe, sans le contenu -- Edi\DLL\EdiTools\PieceJointeSortant.cs:85-94) ; le fichier sortant garde a part son
-- XML technique (FICSOR_FICHIER_XMLT_NOM, FICSOR_FICHIER_XMLT : INPISupDoubleOrigDepotEdiSortant.cs:424-426) ; les numeros de
-- transmission Extelia sont comptes par code et par greffe dans NUM_TRANSMISSION (Edi\DLL\EdiTools\NumTransmission.cs:17-45).
-- La V3 : les memes donnees dans la base COMMUNE, a cote d'edi.FluxSortant et edi.FichierSortant (EDI-001).

CREATE TABLE edi.PieceJointeSortant (
    Id                  int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_PieceJointeSortant PRIMARY KEY,  -- PIJOSO_ID_PIJOSO
    IdFlux              int            NOT NULL CONSTRAINT FK_PieceJointeSortant_Flux REFERENCES edi.FluxSortant (Id),  -- PIJOSO_ID_FLUSOR
    Nom                 varchar(128)   NULL,      -- PIJOSO_PIECE_NOM
    Type                varchar(3)     NULL,      -- PIJOSO_PIECE_TYPE (« XML », « PDF »)
    Contenu             varbinary(max) NULL,      -- PIJOSO_PIECE_JOINTE (NULL : la piece est dans VidiGED)
    BaseVidiged         varchar(20)    NULL,      -- PIJOSO_BASE_VIDIGED (« DEPOT »)
    GuidVidiged         varchar(40)    NULL,      -- PIJOSO_GUID_VIDIGED
    GreffeBaseVidiged   varchar(20)    NULL,      -- PIJOSO_GREFFE_BASE_VIDIGED
    ArchiveLe           datetime       NULL,      -- PIJOSO_DATE_ARCHIVAGE
    CreeLe              datetime       NOT NULL   -- PIJOSO_DATE_CREATION
);
CREATE INDEX IX_PieceJointeSortant_Flux ON edi.PieceJointeSortant (IdFlux);

ALTER TABLE edi.FichierSortant ADD
    NomXmlt             varchar(128)   NULL,      -- FICSOR_FICHIER_XMLT_NOM
    Xmlt                varbinary(max) NULL;      -- FICSOR_FICHIER_XMLT

CREATE TABLE edi.NumTransmission (
    CodeNumTransmission varchar(20)    NOT NULL,  -- NUMTRA_CODE_NUMTRA (EDISOR_CODE_NUMTRA de l'EDI)
    CodeGreffe          varchar(20)    NOT NULL,  -- NUMTRA_CODE_GREFFE
    Numero              int            NOT NULL,  -- NUMTRA_NUM_TRANSMISSION : le dernier numero donne
    CONSTRAINT PK_NumTransmission PRIMARY KEY (CodeNumTransmission, CodeGreffe)
);
