-- apres: EDI-001_bodacc-anterieurs, EDI-001_bodacc-envois, EDI-001_bodacc-transmission, EDI-001_cle-envois, EDI-001_flux-sortants, EDI-065_flux-entrants-statuts-la-poste, EDI-067_inpi-depots, EDI-068_flux-entrants, EDI-074_preuves-lrar, SOC-008_noms-contraintes
-- Regles du modele neuf (docs/reconstruction/modele-v3/regles.md, lot 2 du plan plan-ed72ac5b, 21/12/2026) pour le schema edi (echanges).
-- Genere a partir du catalogue d'une base ou toutes les migrations precedentes sont jouees, puis relu ; banc tests/ModeleV3Check.
--   types : 57 colonne(s) de 12 table(s) (13 datetime, 44 varchar) :
--     varchar(n) -> nvarchar(n) (au-dela de 4000 : nvarchar(max) et un CHECK garde la borne), char(n) -> nchar(n), datetime -> datetime2(3),
--     smalldatetime -> datetime2(0), float -> decimal(38,12). datetime2(3) et non (7) : .NET lit un datetime arrondi a la
--     milliseconde ; datetime2(3) garde exactement cette valeur, (7) garderait les 1/300 s (.0033333) et la ferait changer.
--   Les index, contraintes (PK, UQ, CHECK, DEFAULT) et colonnes calculees qui tiennent une colonne changee sont defaits
--   puis refaits a l'identique, sous le meme nom (litteraux des filtres et CHECK en N'...').
--   index : 2 cle(s) etrangere(s) sans index en recoivent un (IX_<Table>_<Colonnes>).

-- edi.BodaccAnterieur : CodeEdi varchar(20) -> nvarchar(20), CodeGreffe varchar(20) -> nvarchar(20), CreeLe datetime -> datetime2(3), Reference varchar(1024) -> nvarchar(1024)
ALTER TABLE edi.BodaccAnterieur DROP CONSTRAINT [CK_BodaccAnterieur_CodeEdi];
ALTER TABLE edi.BodaccAnterieur ALTER COLUMN [CodeEdi] nvarchar(20) NOT NULL;
ALTER TABLE edi.BodaccAnterieur ALTER COLUMN [CodeGreffe] nvarchar(20) NOT NULL;
ALTER TABLE edi.BodaccAnterieur ALTER COLUMN [CreeLe] datetime2(3) NOT NULL;
ALTER TABLE edi.BodaccAnterieur ALTER COLUMN [Reference] nvarchar(1024) NULL;

-- edi.BodaccApplication : CodeGreffe varchar(20) -> nvarchar(20)
ALTER TABLE edi.BodaccApplication ALTER COLUMN [CodeGreffe] nvarchar(20) NOT NULL;

-- edi.BodaccSource : CodeEdi varchar(20) -> nvarchar(20), CodeGreffe varchar(20) -> nvarchar(20)
DROP INDEX [IX_BodaccSource_Fichier] ON edi.BodaccSource;
ALTER TABLE edi.BodaccSource DROP CONSTRAINT [UQ_BodaccSource_RigId];
ALTER TABLE edi.BodaccSource ALTER COLUMN [CodeEdi] nvarchar(20) NOT NULL;
ALTER TABLE edi.BodaccSource ALTER COLUMN [CodeGreffe] nvarchar(20) NOT NULL;

-- edi.DemandeLrar : Nature varchar(16) -> nvarchar(16), CodeGreffe varchar(5) -> nvarchar(5), Numero varchar(13) -> nvarchar(13), DateStatut datetime -> datetime2(3)
ALTER TABLE edi.DemandeLrar DROP CONSTRAINT [PK_DemandeLrar];
ALTER TABLE edi.DemandeLrar DROP CONSTRAINT [CK_DemandeLrar];
ALTER TABLE edi.DemandeLrar DROP CONSTRAINT [CK_DemandeLrar_Nature];
ALTER TABLE edi.DemandeLrar ALTER COLUMN [Nature] nvarchar(16) NOT NULL;
ALTER TABLE edi.DemandeLrar ALTER COLUMN [CodeGreffe] nvarchar(5) NOT NULL;
ALTER TABLE edi.DemandeLrar ALTER COLUMN [Numero] nvarchar(13) NOT NULL;
ALTER TABLE edi.DemandeLrar ALTER COLUMN [DateStatut] datetime2(3) NOT NULL;

-- edi.FichierEntrant : CodeEdi varchar(20) -> nvarchar(20), Nom varchar(128) -> nvarchar(128), Type varchar(3) -> nvarchar(3), CreeLe datetime -> datetime2(3), TraiteLe datetime -> datetime2(3), Erreur varchar(max) -> nvarchar(max), IdfCft varchar(128) -> nvarchar(128), IdtCft varchar(128) -> nvarchar(128), NomXmlt varchar(128) -> nvarchar(128)
ALTER TABLE edi.FichierEntrant ALTER COLUMN [CodeEdi] nvarchar(20) NOT NULL;
ALTER TABLE edi.FichierEntrant ALTER COLUMN [Nom] nvarchar(128) NULL;
ALTER TABLE edi.FichierEntrant ALTER COLUMN [Type] nvarchar(3) NULL;
ALTER TABLE edi.FichierEntrant ALTER COLUMN [CreeLe] datetime2(3) NOT NULL;
ALTER TABLE edi.FichierEntrant ALTER COLUMN [TraiteLe] datetime2(3) NULL;
ALTER TABLE edi.FichierEntrant ALTER COLUMN [Erreur] nvarchar(max) NULL;
ALTER TABLE edi.FichierEntrant ALTER COLUMN [IdfCft] nvarchar(128) NULL;
ALTER TABLE edi.FichierEntrant ALTER COLUMN [IdtCft] nvarchar(128) NULL;
ALTER TABLE edi.FichierEntrant ALTER COLUMN [NomXmlt] nvarchar(128) NULL;

-- edi.FichierSortant : CodeEdi varchar(20) -> nvarchar(20), Nom varchar(128) -> nvarchar(128), Type varchar(3) -> nvarchar(3), CreeLe datetime -> datetime2(3), IdfCft varchar(128) -> nvarchar(128), Erreur varchar(max) -> nvarchar(max), NomXmlt varchar(128) -> nvarchar(128)
ALTER TABLE edi.FichierSortant ALTER COLUMN [CodeEdi] nvarchar(20) NOT NULL;
ALTER TABLE edi.FichierSortant ALTER COLUMN [Nom] nvarchar(128) NULL;
ALTER TABLE edi.FichierSortant ALTER COLUMN [Type] nvarchar(3) NULL;
ALTER TABLE edi.FichierSortant ALTER COLUMN [CreeLe] datetime2(3) NOT NULL;
ALTER TABLE edi.FichierSortant ALTER COLUMN [IdfCft] nvarchar(128) NULL;
ALTER TABLE edi.FichierSortant ALTER COLUMN [Erreur] nvarchar(max) NULL;
ALTER TABLE edi.FichierSortant ALTER COLUMN [NomXmlt] nvarchar(128) NULL;

-- edi.FluxEntrant : CodeEdi varchar(20) -> nvarchar(20), CodeGreffe varchar(20) -> nvarchar(20), Type varchar(3) -> nvarchar(3), Reference varchar(1024) -> nvarchar(1024), CreeLe datetime -> datetime2(3), IntegreLe datetime -> datetime2(3), Erreur varchar(max) -> nvarchar(max)
DROP INDEX [IX_FluxEntrant_Statut] ON edi.FluxEntrant;
DROP INDEX [IX_FluxEntrant_AIntegrer] ON edi.FluxEntrant;
ALTER TABLE edi.FluxEntrant ALTER COLUMN [CodeEdi] nvarchar(20) NOT NULL;
ALTER TABLE edi.FluxEntrant ALTER COLUMN [CodeGreffe] nvarchar(20) NOT NULL;
ALTER TABLE edi.FluxEntrant ALTER COLUMN [Type] nvarchar(3) NULL;
ALTER TABLE edi.FluxEntrant ALTER COLUMN [Reference] nvarchar(1024) NULL;
ALTER TABLE edi.FluxEntrant ALTER COLUMN [CreeLe] datetime2(3) NOT NULL;
ALTER TABLE edi.FluxEntrant ALTER COLUMN [IntegreLe] datetime2(3) NULL;
ALTER TABLE edi.FluxEntrant ALTER COLUMN [Erreur] nvarchar(max) NULL;

-- edi.FluxSortant : CodeEdi varchar(20) -> nvarchar(20), CodeGreffe varchar(20) -> nvarchar(20), Type varchar(3) -> nvarchar(3), Reference varchar(1024) -> nvarchar(1024), CreeLe datetime -> datetime2(3), FichierLe datetime -> datetime2(3), Erreur varchar(max) -> nvarchar(max)
DROP INDEX [IX_FluxSortant_Ligne] ON edi.FluxSortant;
DROP INDEX [IX_FluxSortant_AReunir] ON edi.FluxSortant;
ALTER TABLE edi.FluxSortant ALTER COLUMN [CodeEdi] nvarchar(20) NOT NULL;
ALTER TABLE edi.FluxSortant ALTER COLUMN [CodeGreffe] nvarchar(20) NOT NULL;
ALTER TABLE edi.FluxSortant ALTER COLUMN [Type] nvarchar(3) NULL;
ALTER TABLE edi.FluxSortant ALTER COLUMN [Reference] nvarchar(1024) NULL;
ALTER TABLE edi.FluxSortant ALTER COLUMN [CreeLe] datetime2(3) NOT NULL;
ALTER TABLE edi.FluxSortant ALTER COLUMN [FichierLe] datetime2(3) NULL;
ALTER TABLE edi.FluxSortant ALTER COLUMN [Erreur] nvarchar(max) NULL;

-- edi.NumTransmission : CodeNumTransmission varchar(20) -> nvarchar(20), CodeGreffe varchar(20) -> nvarchar(20)
ALTER TABLE edi.NumTransmission DROP CONSTRAINT [PK_NumTransmission];
ALTER TABLE edi.NumTransmission ALTER COLUMN [CodeNumTransmission] nvarchar(20) NOT NULL;
ALTER TABLE edi.NumTransmission ALTER COLUMN [CodeGreffe] nvarchar(20) NOT NULL;

-- edi.PieceJointeEntrant : Nom varchar(128) -> nvarchar(128), Type varchar(3) -> nvarchar(3), Reference varchar(128) -> nvarchar(128), CreeLe datetime -> datetime2(3)
ALTER TABLE edi.PieceJointeEntrant ALTER COLUMN [Nom] nvarchar(128) NULL;
ALTER TABLE edi.PieceJointeEntrant ALTER COLUMN [Type] nvarchar(3) NULL;
ALTER TABLE edi.PieceJointeEntrant ALTER COLUMN [Reference] nvarchar(128) NULL;
ALTER TABLE edi.PieceJointeEntrant ALTER COLUMN [CreeLe] datetime2(3) NOT NULL;

-- edi.PieceJointeSortant : Nom varchar(128) -> nvarchar(128), Type varchar(3) -> nvarchar(3), BaseVidiged varchar(20) -> nvarchar(20), GuidVidiged varchar(40) -> nvarchar(40), GreffeBaseVidiged varchar(20) -> nvarchar(20), ArchiveLe datetime -> datetime2(3), CreeLe datetime -> datetime2(3)
ALTER TABLE edi.PieceJointeSortant ALTER COLUMN [Nom] nvarchar(128) NULL;
ALTER TABLE edi.PieceJointeSortant ALTER COLUMN [Type] nvarchar(3) NULL;
ALTER TABLE edi.PieceJointeSortant ALTER COLUMN [BaseVidiged] nvarchar(20) NULL;
ALTER TABLE edi.PieceJointeSortant ALTER COLUMN [GuidVidiged] nvarchar(40) NULL;
ALTER TABLE edi.PieceJointeSortant ALTER COLUMN [GreffeBaseVidiged] nvarchar(20) NULL;
ALTER TABLE edi.PieceJointeSortant ALTER COLUMN [ArchiveLe] datetime2(3) NULL;
ALTER TABLE edi.PieceJointeSortant ALTER COLUMN [CreeLe] datetime2(3) NOT NULL;

-- edi.PieceLrar : Nature varchar(16) -> nvarchar(16), Numero varchar(13) -> nvarchar(13), DatePiece datetime -> datetime2(3)
ALTER TABLE edi.PieceLrar DROP CONSTRAINT [UQ_PieceLrar_Numero];
ALTER TABLE edi.PieceLrar DROP CONSTRAINT [PK_PieceLrar];
ALTER TABLE edi.PieceLrar DROP CONSTRAINT [CK_PieceLrar_Nature];
ALTER TABLE edi.PieceLrar ALTER COLUMN [Nature] nvarchar(16) NOT NULL;
ALTER TABLE edi.PieceLrar ALTER COLUMN [Numero] nvarchar(13) NOT NULL;
ALTER TABLE edi.PieceLrar ALTER COLUMN [DatePiece] datetime2(3) NOT NULL;

GO
-- Ce qui a ete defait est refait a l'identique, sous le meme nom.

-- edi.BodaccAnterieur
ALTER TABLE edi.BodaccAnterieur WITH CHECK ADD CONSTRAINT [CK_BodaccAnterieur_CodeEdi] CHECK ([CodeEdi]=N'BODACC_C' OR [CodeEdi]=N'BODACC_PCL' OR [CodeEdi]=N'BODACC_B' OR [CodeEdi]=N'BODACC_A');

-- edi.BodaccSource
ALTER TABLE edi.BodaccSource ADD CONSTRAINT [UQ_BodaccSource_RigId] UNIQUE NONCLUSTERED ([CodeEdi], [CodeGreffe], [RigId]);
CREATE NONCLUSTERED INDEX [IX_BodaccSource_Fichier] ON edi.BodaccSource ([IdFichier], [CodeGreffe]);

-- edi.DemandeLrar
ALTER TABLE edi.DemandeLrar ADD CONSTRAINT [PK_DemandeLrar] PRIMARY KEY CLUSTERED ([IdEnveloppe], [Nature]);
ALTER TABLE edi.DemandeLrar WITH CHECK ADD CONSTRAINT [CK_DemandeLrar] CHECK ([Nature]=N'Remboursement' AND [IdDiligence] IS NULL AND [Editions] IS NULL OR [Nature]=N'Renvoi' AND [IdDiligence] IS NOT NULL AND [Editions] IS NOT NULL AND isjson([Editions])=(1) AND [Editions]<>N'[]');
ALTER TABLE edi.DemandeLrar WITH CHECK ADD CONSTRAINT [CK_DemandeLrar_Nature] CHECK ([Nature]=N'Renvoi' OR [Nature]=N'Remboursement');

-- edi.FluxEntrant
CREATE NONCLUSTERED INDEX [IX_FluxEntrant_AIntegrer] ON edi.FluxEntrant ([CodeEdi], [Etat], [CodeGreffe], [CreeLe]);
CREATE NONCLUSTERED INDEX [IX_FluxEntrant_Statut] ON edi.FluxEntrant ([CodeEdi], [RigId]);

-- edi.FluxSortant
CREATE NONCLUSTERED INDEX [IX_FluxSortant_AReunir] ON edi.FluxSortant ([CodeEdi], [Etat], [CodeGreffe], [CreeLe]);
CREATE NONCLUSTERED INDEX [IX_FluxSortant_Ligne] ON edi.FluxSortant ([CodeEdi], [CodeGreffe], [RigId]);

-- edi.NumTransmission
ALTER TABLE edi.NumTransmission ADD CONSTRAINT [PK_NumTransmission] PRIMARY KEY CLUSTERED ([CodeNumTransmission], [CodeGreffe]);

-- edi.PieceLrar
ALTER TABLE edi.PieceLrar ADD CONSTRAINT [PK_PieceLrar] PRIMARY KEY CLUSTERED ([IdEnveloppe], [Nature]);
ALTER TABLE edi.PieceLrar ADD CONSTRAINT [UQ_PieceLrar_Numero] UNIQUE NONCLUSTERED ([Numero], [Nature]);
ALTER TABLE edi.PieceLrar WITH CHECK ADD CONSTRAINT [CK_PieceLrar_Nature] CHECK ([Nature]=N'AvisReception' OR [Nature]=N'PreuveDepot');

-- R4 : un index pour chaque cle etrangere qui n'en avait pas (2).
CREATE INDEX [IX_BodaccEnvoi_IdFichier] ON edi.BodaccEnvoi ([IdFichier]);   -- FK_BodaccEnvoi_Application
CREATE INDEX [IX_FluxEntrant_IdFichier] ON edi.FluxEntrant ([IdFichier]);   -- FK_FluxEntrant_Fichier
GO
-- Les vues qui lisent ces tables relisent le type de leurs colonnes.
EXEC sys.sp_refreshview N'edi.BodaccEnAttenteDeReprise';
