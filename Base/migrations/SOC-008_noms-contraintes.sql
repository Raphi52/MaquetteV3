-- apres: EDI-001_bodacc-anterieurs, EDI-001_bodacc-envois, EDI-074_preuves-lrar, REC-018_pli-ordonnance, SOC-028_modifications-dossier
-- SOC-008 : la base V3 du greffe. Ailleurs, chaque contrainte porte un nom choisi (PK_, FK_, CK_, DF_, UQ_).
-- Ces cinq scripts les laissaient nommer par SQL Server (« PK__BodaccAn__013960F1DB4E5BA8 ») : le nom
-- differe d'une base de greffe a l'autre, et une migration qui voudrait en modifier une devrait d'abord la
-- chercher. Relecture de la base du 21/12/2026 ; tests/ServeurCheck refuse desormais tout nom invente.
--
-- Chaque contrainte est retrouvee par sa table, sa sorte et sa colonne, jamais par son nom :
--   PK, UQ : la seule de la table dont le nom est invente ;
--   F, D, C : celle de la colonne (premiere colonne pour une cle etrangere) ;
--   CT : un CHECK ecrit au niveau de la table, reconnu a une colonne que sa definition cite.
-- Une contrainte introuvable ou trouvee deux fois arrete la migration (annulee en entier).
DECLARE @voulu TABLE (Tbl nvarchar(256) NOT NULL, Sorte varchar(2) NOT NULL, Col sysname NULL, Nom sysname NOT NULL PRIMARY KEY);
INSERT @voulu (Tbl, Sorte, Col, Nom) VALUES
    (N'edi.BodaccAnterieur',     'PK', NULL,                   N'PK_BodaccAnterieur'),
    (N'edi.BodaccAnterieur',     'F',  N'IdFlux',              N'FK_BodaccAnterieur_Flux'),
    (N'edi.BodaccAnterieur',     'C',  N'CodeEdi',             N'CK_BodaccAnterieur_CodeEdi'),
    (N'edi.BodaccAnterieur',     'D',  N'ReleveLe',            N'DF_BodaccAnterieur_ReleveLe'),
    (N'edi.BodaccAnterieur',     'C',  N'JustificatifNonEnvoi', N'CK_BodaccAnterieur_Justificatif'),
    (N'edi.BodaccAnterieur',     'CT', N'ReprisLe',            N'CK_BodaccAnterieur_Reprise'),
    (N'edi.BodaccApplication',   'PK', NULL,                   N'PK_BodaccApplication'),
    (N'edi.BodaccEnvoi',         'F',  N'IdFichier',           N'FK_BodaccEnvoi_Application'),
    (N'edi.BodaccEnvoi',         'UQ', NULL,                   N'UQ_BodaccEnvoi_Bordereau'),
    (N'edi.BodaccSource',        'PK', NULL,                   N'PK_BodaccSource'),
    (N'edi.BodaccSource',        'F',  N'IdFlux',              N'FK_BodaccSource_Flux'),
    (N'edi.BodaccSource',        'F',  N'IdFichier',           N'FK_BodaccSource_Transmission'),
    (N'edi.BodaccSource',        'UQ', NULL,                   N'UQ_BodaccSource_RigId'),
    (N'edi.BodaccTransmission',  'PK', NULL,                   N'PK_BodaccTransmission'),
    (N'edi.BodaccTransmission',  'F',  N'IdFichier',           N'FK_BodaccTransmission_Fichier'),
    (N'edi.BodaccTransmission',  'C',  N'NombreFlux',          N'CK_BodaccTransmission_NombreFlux'),
    (N'edi.BodaccTransmission',  'D',  N'Applique',            N'DF_BodaccTransmission_Applique'),
    (N'edi.BodaccTransmission',  'CT', N'DeposeLe',            N'CK_BodaccTransmission_Confirmation'),
    (N'edi.BodaccTransmission',  'CT', N'Applique',            N'CK_BodaccTransmission_Application'),
    (N'edi.DemandeLrar',         'C',  N'Nature',              N'CK_DemandeLrar_Nature'),
    (N'edi.PieceLrar',           'C',  N'Nature',              N'CK_PieceLrar_Nature'),
    (N'rec.AnnexeOrdonnance',    'PK', NULL,                   N'PK_AnnexeOrdonnance'),
    (N'rec.AnnexeOrdonnance',    'C',  N'Nature',              N'CK_AnnexeOrdonnance_Nature'),
    (N'soc.ModificationDossier', 'PK', NULL,                   N'PK_ModificationDossier'),
    (N'soc.ModificationDossier', 'F',  N'Auteur',              N'FK_ModificationDossier_Auteur'),
    (N'soc.ModificationDossier', 'F',  N'Destinataire',        N'FK_ModificationDossier_Destinataire'),
    (N'soc.ModificationDossier', 'C',  N'Corrections',         N'CK_ModificationDossier_Corrections'),
    (N'soc.ModificationDossier', 'D',  N'DeposeeLe',           N'DF_ModificationDossier_DeposeeLe'),
    (N'soc.ModificationDossier', 'CT', N'Auteur',              N'CK_ModificationDossier_Destinataire'),
    (N'soc.ModificationDossier', 'CT', N'Accord',              N'CK_ModificationDossier_Decision');

DECLARE @trouve TABLE (Nom sysname NOT NULL, Ancien sysname NOT NULL, SchemaSql sysname NOT NULL);
INSERT @trouve (Nom, Ancien, SchemaSql)
SELECT v.Nom, c.name, SCHEMA_NAME(c.schema_id)
FROM @voulu AS v
JOIN (SELECT name, schema_id, parent_object_id, CONVERT(varchar(2), type) COLLATE DATABASE_DEFAULT AS Sorte, CAST(NULL AS int) AS IdCol,
             CAST(NULL AS nvarchar(max)) AS Def
      FROM sys.key_constraints WHERE is_system_named = 1
      UNION ALL
      SELECT f.name, f.schema_id, f.parent_object_id, 'F', fc.parent_column_id, NULL
      FROM sys.foreign_keys AS f
      JOIN sys.foreign_key_columns AS fc ON fc.constraint_object_id = f.object_id AND fc.constraint_column_id = 1
      WHERE f.is_system_named = 1
      UNION ALL
      SELECT name, schema_id, parent_object_id, 'D', parent_column_id, NULL FROM sys.default_constraints WHERE is_system_named = 1
      UNION ALL
      SELECT name, schema_id, parent_object_id, CASE parent_column_id WHEN 0 THEN 'CT' ELSE 'C' END, NULLIF(parent_column_id, 0), definition
      FROM sys.check_constraints WHERE is_system_named = 1) AS c
  ON c.parent_object_id = OBJECT_ID(v.Tbl) AND c.Sorte = v.Sorte
 AND (   v.Sorte IN ('PK', 'UQ')
      OR (v.Sorte = 'CT' AND c.Def LIKE N'%[[]' + v.Col + N']%')
      OR (v.Sorte IN ('F', 'D', 'C') AND c.IdCol = COLUMNPROPERTY(OBJECT_ID(v.Tbl), v.Col, 'ColumnId')));

IF (SELECT COUNT(*) FROM @trouve) <> (SELECT COUNT(*) FROM @voulu)
   OR EXISTS (SELECT 1 FROM @trouve GROUP BY Nom HAVING COUNT(*) > 1)
   OR EXISTS (SELECT 1 FROM @trouve GROUP BY SchemaSql, Ancien HAVING COUNT(*) > 1)
BEGIN
    DECLARE @ecart nvarchar(2048) = N'SOC-008_noms-contraintes : contrainte introuvable ou ambigue, rien n''est renomme. Nom voulu (trouvees) : '
        + ISNULL((SELECT STRING_AGG(CONVERT(nvarchar(max), v.Nom + N' (' + CONVERT(nvarchar(10), n.Trouvees) + N')'), N', ')
                  FROM @voulu AS v CROSS APPLY (SELECT COUNT(*) AS Trouvees FROM @trouve AS t WHERE t.Nom = v.Nom) AS n
                  WHERE n.Trouvees <> 1), N'une meme contrainte visee deux fois');
    THROW 51090, @ecart, 1;
END;

DECLARE @renommer nvarchar(max) = (
    SELECT STRING_AGG(CONVERT(nvarchar(max),
               N'EXEC sys.sp_rename @objname = N''' + REPLACE(QUOTENAME(SchemaSql) + N'.' + QUOTENAME(Ancien), N'''', N'''''')
               + N''', @newname = N''' + Nom + N''', @objtype = N''OBJECT'';'), NCHAR(10))
    FROM @trouve);
EXEC sys.sp_executesql @renommer;
