-- apres: NUM-001_compteurs, NUM-005_cle-ecarts, NUM-005_reprise, SOC-018_chaines
-- Regles du modele neuf (docs/reconstruction/modele-v3/regles.md, lot 2 du plan plan-ed72ac5b, 21/12/2026) pour le schema num (numerotation).
-- Genere a partir du catalogue d'une base ou toutes les migrations precedentes sont jouees, puis relu ; banc tests/ModeleV3Check.
--   types : 41 colonne(s) de 9 table(s) (2 char, 1 smalldatetime, 38 varchar) :
--     varchar(n) -> nvarchar(n) (au-dela de 4000 : nvarchar(max) et un CHECK garde la borne), char(n) -> nchar(n), datetime -> datetime2(3),
--     smalldatetime -> datetime2(0), float -> decimal(38,12). datetime2(3) et non (7) : .NET lit un datetime arrondi a la
--     milliseconde ; datetime2(3) garde exactement cette valeur, (7) garderait les 1/300 s (.0033333) et la ferait changer.
--   Les index, contraintes (PK, UQ, CHECK, DEFAULT) et colonnes calculees qui tiennent une colonne changee sont defaits
--   puis refaits a l'identique, sous le meme nom (litteraux des filtres et CHECK en N'...').
--   modules refaits : num.DeclarerManquant (1 DATALENGTH), num.ReleverHeritage (1 DATALENGTH), num.Reprendre (1 DATALENGTH, 1 comparaison binaire), num.Restituer (2 DATALENGTH).

-- Les 1 cle(s) etrangere(s) qui tiennent une colonne changee : defaites ici, refaites (WITH CHECK) a la fin.
ALTER TABLE num.NumeroRendu DROP CONSTRAINT [FK_NumeroRendu_Compteur];

-- num.Archive : Type varchar(5) -> nvarchar(5), Libelle varchar(50) -> nvarchar(50), Structure varchar(16) -> nvarchar(16), CodeGreffe varchar(5) -> nvarchar(5), Lettre varchar(16) -> nvarchar(16), DateAttribution smalldatetime -> datetime2(0), Explication varchar(50) -> nvarchar(50), Redirection varchar(5) -> nvarchar(5), Separateur varchar(5) -> nvarchar(5), TableCible varchar(32) -> nvarchar(32), ColonneCible varchar(32) -> nvarchar(32)
ALTER TABLE num.Archive ALTER COLUMN [Type] nvarchar(5) NULL;
ALTER TABLE num.Archive ALTER COLUMN [Libelle] nvarchar(50) NULL;
ALTER TABLE num.Archive ALTER COLUMN [Structure] nvarchar(16) NULL;
ALTER TABLE num.Archive ALTER COLUMN [CodeGreffe] nvarchar(5) NULL;
ALTER TABLE num.Archive ALTER COLUMN [Lettre] nvarchar(16) NULL;
ALTER TABLE num.Archive ALTER COLUMN [DateAttribution] datetime2(0) NULL;
ALTER TABLE num.Archive ALTER COLUMN [Explication] nvarchar(50) NULL;
ALTER TABLE num.Archive ALTER COLUMN [Redirection] nvarchar(5) NULL;
ALTER TABLE num.Archive ALTER COLUMN [Separateur] nvarchar(5) NULL;
ALTER TABLE num.Archive ALTER COLUMN [TableCible] nvarchar(32) NULL;
ALTER TABLE num.Archive ALTER COLUMN [ColonneCible] nvarchar(32) NULL;

-- num.CodeLiaison : Code varchar(5) -> nvarchar(5); colonnes calculees Lettre, Greffe
ALTER TABLE num.CodeLiaison DROP CONSTRAINT [PK_CodeLiaison];
ALTER TABLE num.CodeLiaison DROP COLUMN [Lettre];
ALTER TABLE num.CodeLiaison DROP COLUMN [Greffe];
ALTER TABLE num.CodeLiaison ALTER COLUMN [Code] nvarchar(5) NOT NULL;

-- num.Compteur : Type varchar(5) -> nvarchar(5), Libelle varchar(50) -> nvarchar(50), Structure varchar(16) -> nvarchar(16), Lettre varchar(16) -> nvarchar(16), Separateur varchar(5) -> nvarchar(5), CodeGreffe varchar(5) -> nvarchar(5), Redirection varchar(5) -> nvarchar(5), TableCible varchar(32) -> nvarchar(32), ColonneCible varchar(32) -> nvarchar(32)
ALTER TABLE num.Compteur DROP CONSTRAINT [UQ_Compteur_Cle];
ALTER TABLE num.Compteur ALTER COLUMN [Type] nvarchar(5) NOT NULL;
ALTER TABLE num.Compteur ALTER COLUMN [Libelle] nvarchar(50) NULL;
ALTER TABLE num.Compteur ALTER COLUMN [Structure] nvarchar(16) NOT NULL;
ALTER TABLE num.Compteur ALTER COLUMN [Lettre] nvarchar(16) NULL;
ALTER TABLE num.Compteur ALTER COLUMN [Separateur] nvarchar(5) NULL;
ALTER TABLE num.Compteur ALTER COLUMN [CodeGreffe] nvarchar(5) NULL;
ALTER TABLE num.Compteur ALTER COLUMN [Redirection] nvarchar(5) NULL;
ALTER TABLE num.Compteur ALTER COLUMN [TableCible] nvarchar(32) NULL;
ALTER TABLE num.Compteur ALTER COLUMN [ColonneCible] nvarchar(32) NULL;

-- num.Journal : Evenement varchar(30) -> nvarchar(30), TypeDemande varchar(5) -> nvarchar(5), Serie varchar(5) -> nvarchar(5), Numero varchar(40) -> nvarchar(40), Logiciel char(2) -> nchar(2)
DROP INDEX [IX_Journal_Numero] ON num.Journal;
ALTER TABLE num.Journal DROP CONSTRAINT [CK_Journal_Evenement];
ALTER TABLE num.Journal DROP CONSTRAINT [CK_Journal_Logiciel];
ALTER TABLE num.Journal ALTER COLUMN [Evenement] nvarchar(30) NOT NULL;
ALTER TABLE num.Journal ALTER COLUMN [TypeDemande] nvarchar(5) NOT NULL;
ALTER TABLE num.Journal ALTER COLUMN [Serie] nvarchar(5) NOT NULL;
ALTER TABLE num.Journal ALTER COLUMN [Numero] nvarchar(40) NULL;
ALTER TABLE num.Journal ALTER COLUMN [Logiciel] nchar(2) NOT NULL;

-- num.NumeroRendu : Serie varchar(5) -> nvarchar(5), Numero varchar(40) -> nvarchar(40), Explication varchar(50) -> nvarchar(50), Logiciel char(2) -> nchar(2)
ALTER TABLE num.NumeroRendu DROP CONSTRAINT [PK_NumeroRendu];
ALTER TABLE num.NumeroRendu DROP CONSTRAINT [CK_NumeroRendu_Logiciel];
ALTER TABLE num.NumeroRendu ALTER COLUMN [Serie] nvarchar(5) NOT NULL;
ALTER TABLE num.NumeroRendu ALTER COLUMN [Numero] nvarchar(40) NOT NULL;
ALTER TABLE num.NumeroRendu ALTER COLUMN [Explication] nvarchar(50) NULL;
ALTER TABLE num.NumeroRendu ALTER COLUMN [Logiciel] nchar(2) NOT NULL;

-- num.OrdreFiche : Fiche varchar(40) -> nvarchar(40)
ALTER TABLE num.OrdreFiche DROP CONSTRAINT [PK_OrdreFiche];
ALTER TABLE num.OrdreFiche ALTER COLUMN [Fiche] nvarchar(40) NOT NULL;

-- num.RepriseEcart : Type varchar(5) -> nvarchar(5), Quoi varchar(40) -> nvarchar(40)
ALTER TABLE num.RepriseEcart ALTER COLUMN [Type] nvarchar(5) NULL;
ALTER TABLE num.RepriseEcart ALTER COLUMN [Quoi] nvarchar(40) NOT NULL;

-- num.Signalement : Sujet varchar(40) -> nvarchar(40), Referent varchar(30) -> nvarchar(30), Serie varchar(5) -> nvarchar(5), Valeur varchar(60) -> nvarchar(60)
ALTER TABLE num.Signalement DROP CONSTRAINT [CK_Signalement_Sujet];
ALTER TABLE num.Signalement ALTER COLUMN [Sujet] nvarchar(40) NOT NULL;
ALTER TABLE num.Signalement ALTER COLUMN [Referent] nvarchar(30) NOT NULL;
ALTER TABLE num.Signalement ALTER COLUMN [Serie] nvarchar(5) NULL;
ALTER TABLE num.Signalement ALTER COLUMN [Valeur] nvarchar(60) NULL;

-- num.ValeurHeritee : Fiche varchar(40) -> nvarchar(40), Colonne varchar(40) -> nvarchar(40), Valeur varchar(60) -> nvarchar(60), Motif varchar(40) -> nvarchar(40)
ALTER TABLE num.ValeurHeritee DROP CONSTRAINT [PK_ValeurHeritee];
ALTER TABLE num.ValeurHeritee ALTER COLUMN [Fiche] nvarchar(40) NOT NULL;
ALTER TABLE num.ValeurHeritee ALTER COLUMN [Colonne] nvarchar(40) NOT NULL;
ALTER TABLE num.ValeurHeritee ALTER COLUMN [Valeur] nvarchar(60) NOT NULL;
ALTER TABLE num.ValeurHeritee ALTER COLUMN [Motif] nvarchar(40) NOT NULL;

GO
-- Ce qui a ete defait est refait a l'identique, sous le meme nom.

-- num.CodeLiaison
ALTER TABLE num.CodeLiaison ADD [Lettre] AS (CONVERT([nchar](1),left([Code],(1))));
ALTER TABLE num.CodeLiaison ADD [Greffe] AS (CONVERT([nvarchar](4),substring([Code],(2),(4))));
ALTER TABLE num.CodeLiaison ADD CONSTRAINT [PK_CodeLiaison] PRIMARY KEY CLUSTERED ([Code]);

-- num.Compteur
ALTER TABLE num.Compteur ADD CONSTRAINT [UQ_Compteur_Cle] UNIQUE CLUSTERED ([Type], [Annee], [Jour]);

-- num.Journal
CREATE NONCLUSTERED INDEX [IX_Journal_Numero] ON num.Journal ([Serie], [Annee], [Jour], [Chrono]);
ALTER TABLE num.Journal WITH CHECK ADD CONSTRAINT [CK_Journal_Evenement] CHECK ([Evenement]=N'manquant' OR [Evenement]=N'reprise' OR [Evenement]=N'refus' OR [Evenement]=N'restitution en double' OR [Evenement]=N'restitution non redonnable' OR [Evenement]=N'restitution' OR [Evenement]=N'reattribution' OR [Evenement]=N'attribution');
ALTER TABLE num.Journal WITH CHECK ADD CONSTRAINT [CK_Journal_Logiciel] CHECK ([Logiciel]=N'V3' OR [Logiciel]=N'V2');

-- num.NumeroRendu
ALTER TABLE num.NumeroRendu ADD CONSTRAINT [PK_NumeroRendu] PRIMARY KEY CLUSTERED ([Serie], [Annee], [Jour], [Chrono]);
ALTER TABLE num.NumeroRendu WITH CHECK ADD CONSTRAINT [CK_NumeroRendu_Logiciel] CHECK ([Logiciel]=N'V3' OR [Logiciel]=N'V2');

-- num.OrdreFiche
ALTER TABLE num.OrdreFiche ADD CONSTRAINT [PK_OrdreFiche] PRIMARY KEY CLUSTERED ([Fiche], [Cle]);

-- num.Signalement
ALTER TABLE num.Signalement WITH CHECK ADD CONSTRAINT [CK_Signalement_Sujet] CHECK ([Sujet]=N'forme partagee' OR [Sujet]=N'doublon herite' OR [Sujet]=N'numero hors format' OR [Sujet]=N'annee future' OR [Sujet]=N'numero porte deux fois' OR [Sujet]=N'compteur en double');

-- num.ValeurHeritee
ALTER TABLE num.ValeurHeritee ADD CONSTRAINT [PK_ValeurHeritee] PRIMARY KEY CLUSTERED ([Fiche], [Colonne], [Valeur]);

-- Les cles etrangeres defaites en tete, refaites et verifiees sur les lignes en place.
ALTER TABLE num.NumeroRendu WITH CHECK ADD CONSTRAINT [FK_NumeroRendu_Compteur] FOREIGN KEY ([Serie], [Annee], [Jour]) REFERENCES num.Compteur ([Type], [Annee], [Jour]);
GO
-- num.DeclarerManquant : DATALENGTH(CodeGreffe) compte des octets ; en nvarchar, deux par caractere, d'ou « / 2 ».
-- Le reste est la definition jouee jusqu'ici, inchangee.


-- ============================================================================
-- num.DeclarerManquant : un numéro donné qui ne sera pas utilisé (acte abandonné…), avec son motif
-- (NUM-013 CA03). Il entre dans la liste des numéros manquants (num.NumeroManquant), sauf s'il est rendu.
-- Codes : 0 déclaré ; -2 type inconnu ; -3 illisible ; -4 jamais donné. Motif obligatoire (51000).
-- ============================================================================
CREATE OR ALTER PROCEDURE num.DeclarerManquant
    @Type     varchar(5),
    @Numero   varchar(40),
    @Motif    nvarchar(max),
    @Logiciel char(2)       = 'V3',
    @Compte   nvarchar(128) = NULL,
    @Poste    nvarchar(128) = NULL,
    @Message  nvarchar(400) = NULL OUTPUT
AS
BEGIN
    SET NOCOUNT ON;
    SET @Message = NULL;
    SET @Motif = NULLIF(LTRIM(RTRIM(@Motif)), N'');
    IF @Motif IS NULL THROW 51000, N'num.DeclarerManquant : le motif est obligatoire (NUM-013).', 1;
    IF @Logiciel IS NULL OR @Logiciel NOT IN ('V2', 'V3') THROW 51000, N'num.DeclarerManquant : @Logiciel attend « V2 » ou « V3 ».', 1;
    SET @Numero = LTRIM(RTRIM(ISNULL(@Numero, '')));
    DECLARE @Serie varchar(5), @Redirection varchar(5);
    SELECT TOP (1) @Serie = Type, @Redirection = Redirection FROM num.Compteur WHERE Type = @Type ORDER BY Annee DESC, Jour DESC;
    IF @Serie IS NULL BEGIN SET @Message = N'Type de numéro inconnu : « ' + ISNULL(@Type, N'') + N' ».'; RETURN -2; END;
    IF ISNULL(@Redirection, '') <> '' SET @Serie = @Redirection;

    -- Le compteur qui l'a donné : même format, l'année lue dans le numéro, le jour d'une série par jour.
    DECLARE @Annee smallint, @Jour smallint, @Chrono int, @Dernier int, @Debut int;
    SELECT TOP (1) @Annee = c.Annee, @Jour = c.Jour, @Chrono = l.Chrono, @Dernier = c.Chrono, @Debut = c.Debut
    FROM num.Compteur AS c
    CROSS APPLY num.LireNumero(@Numero, c.Structure, c.CodageAnnee, c.Lettre, c.Separateur, c.TailleChrono,
                               DATALENGTH(ISNULL(c.CodeGreffe, N'')) / 2) AS l
    WHERE c.Type = @Serie
      AND c.Jour = CASE WHEN CHARINDEX('Q', c.Structure) > 0 THEN l.Jour ELSE 0 END
      AND (l.CodeAnnee = '' OR RIGHT(CAST(c.Annee AS varchar(5)), LEN(l.CodeAnnee)) = l.CodeAnnee)
    ORDER BY c.Annee DESC;
    IF @Chrono IS NULL
    BEGIN
        SET @Message = N'Numéro illisible : « ' + @Numero + N' » ne suit le format d''aucun compteur de la série ' + @Serie + N'.';
        RETURN -3;
    END;
    IF @Dernier IS NULL OR @Chrono > @Dernier OR @Chrono < @Debut
    BEGIN
        SET @Message = N'« ' + @Numero + N' » n''a jamais été donné : il ne peut pas manquer.';
        RETURN -4;
    END;
    INSERT num.Journal (Evenement, TypeDemande, Serie, Annee, Jour, Chrono, Numero, Code, Logiciel, Compte, Poste, Explication)
    VALUES ('manquant', @Type, @Serie, @Annee, @Jour, @Chrono, @Numero, 0, @Logiciel,
            ISNULL(@Compte, ORIGINAL_LOGIN()), ISNULL(@Poste, HOST_NAME()), @Motif);
    RETURN 0;
END;
GO
-- num.ReleverHeritage : DATALENGTH(CodeGreffe) compte des octets ; en nvarchar, deux par caractere, d'ou « / 2 ».
-- Le reste est la definition jouee jusqu'ici, inchangee.


-- ============================================================================
-- num.ReleverHeritage : après num.Reprendre, en LECTURE dans la base V2 (hors du blocage), les valeurs
-- héritées que la V3 doit accepter et ce que le référent doit voir :
--   - rôles portés par plusieurs instances (NUM-009 CA03 : 2004IP00330, 2009JC13469 dans RIG_DEV) ;
--   - numéros de gestion sans année (NUM-012 CA02 : AP… ; tous les formats RG* commencent par l'année) ;
--   - factures qu'aucun format de la série FACTU ne peut écrire (NUM-020 CA04 : ASTRA-AF…) ;
--   - numéros d'un jour aux compteurs en double, portés deux fois dans leur table (NUM-005 CA03) ;
--   - paires de séries de même forme qui ont déjà donné les mêmes numéros (formes partagées).
-- Une table ou une colonne absente de la base V2 est sautée. Rend le nombre de signalements.
-- ============================================================================
CREATE OR ALTER PROCEDURE num.ReleverHeritage
    @BaseV2    sysname,
    @IdReprise int = NULL,
    @Signales  int = NULL OUTPUT
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @Base nvarchar(300) = QUOTENAME(@BaseV2), @sql nvarchar(max), @Avant int;
    SELECT @Avant = ISNULL(MAX(Id), 0) FROM num.Signalement;
    IF DB_ID(@BaseV2) IS NULL THROW 51000, N'num.ReleverHeritage : base V2 introuvable.', 1;
    CREATE TABLE #H (Fiche varchar(40) COLLATE DATABASE_DEFAULT, Colonne varchar(40) COLLATE DATABASE_DEFAULT,
                     Valeur varchar(60) COLLATE DATABASE_DEFAULT, Porteurs int);

    -- Rôles en double (NUM-009 CA03).
    IF COL_LENGTH(@Base + N'.dbo.INSTANCE', 'INSTN_NUM_ROLE') IS NOT NULL
    BEGIN
        SET @sql = N'INSERT #H SELECT ''INSTANCE'', ''NUM_ROLE'', INSTN_NUM_ROLE, COUNT(*) FROM ' + @Base + N'.dbo.INSTANCE
                     WHERE INSTN_NUM_ROLE IS NOT NULL AND INSTN_NUM_ROLE <> '''' GROUP BY INSTN_NUM_ROLE HAVING COUNT(*) > 1;';
        EXEC sys.sp_executesql @sql;
        INSERT num.ValeurHeritee (Fiche, Colonne, Valeur, Motif, Porteurs, IdReprise)
        SELECT h.Fiche, h.Colonne, h.Valeur, 'doublon herite', h.Porteurs, @IdReprise FROM #H AS h
        WHERE h.Fiche = 'INSTANCE' AND NOT EXISTS (SELECT 1 FROM num.ValeurHeritee AS v
                                                   WHERE v.Fiche = h.Fiche AND v.Colonne = h.Colonne AND v.Valeur = h.Valeur);
        INSERT num.Signalement (IdReprise, Sujet, Referent, Valeur, Detail)
        SELECT @IdReprise, 'doublon herite', 'Judiciaire', Valeur,
               CONCAT(N'Numéro de rôle porté par ', Porteurs, N' instances dans la V2 : repris tel quel, accepté comme doublon hérité ; ',
                      N'le compteur, déjà au-delà, ne le redonne jamais.')
        FROM #H WHERE Fiche = 'INSTANCE';
    END;

    -- Numéros de gestion sans année (NUM-012 CA02).
    IF COL_LENGTH(@Base + N'.dbo.DOSSIER_RCS', 'DSSRC_NUM_GESTION') IS NOT NULL
    BEGIN
        SET @sql = N'INSERT #H SELECT ''DOSSIER_RCS'', ''NUM_GESTION'', DSSRC_NUM_GESTION, COUNT(*) FROM ' + @Base + N'.dbo.DOSSIER_RCS
                     WHERE DSSRC_NUM_GESTION <> '''' AND DSSRC_NUM_GESTION NOT LIKE ''[12][0-9][0-9][0-9]%'' GROUP BY DSSRC_NUM_GESTION;';
        EXEC sys.sp_executesql @sql;
        INSERT num.ValeurHeritee (Fiche, Colonne, Valeur, Motif, Porteurs, IdReprise)
        SELECT h.Fiche, h.Colonne, h.Valeur, 'hors format', h.Porteurs, @IdReprise FROM #H AS h
        WHERE h.Fiche = 'DOSSIER_RCS' AND NOT EXISTS (SELECT 1 FROM num.ValeurHeritee AS v
                                                      WHERE v.Fiche = h.Fiche AND v.Colonne = h.Colonne AND v.Valeur = h.Valeur);
        INSERT num.Signalement (IdReprise, Sujet, Referent, Valeur, Detail)
        SELECT @IdReprise, 'numero hors format', 'RCS', Valeur,
               N'Numéro de gestion sans année : aucun compteur ne l''a produit, aucune série n''est touchée ; la V3 l''accepte comme valeur héritée et ne compose jamais ce format.'
        FROM #H WHERE Fiche = 'DOSSIER_RCS';
    END;

    -- Factures hors du format de la série FACTU (NUM-020 CA04).
    IF COL_LENGTH(@Base + N'.dbo.FACTURE', 'FACTU_NUMERO_FACTURE') IS NOT NULL AND EXISTS (SELECT 1 FROM num.Compteur WHERE Type = 'FACTU')
    BEGIN
        DECLARE @Formats nvarchar(max) = (
            SELECT STRING_AGG(N'FACTU_NUMERO_FACTURE NOT LIKE ''' + REPLACE(m.Motif, '''', '''''') + N'''', N' AND ')
            FROM (SELECT DISTINCT num.MotifLike(Structure, CodageAnnee, Lettre, Separateur, TailleChrono,
                                                DATALENGTH(ISNULL(CodeGreffe, N'')) / 2) AS Motif
                  FROM num.Compteur WHERE Type = 'FACTU') AS m);
        SET @sql = N'INSERT #H SELECT ''FACTURE'', ''NUMERO_FACTURE'', FACTU_NUMERO_FACTURE, COUNT(*) FROM ' + @Base + N'.dbo.FACTURE
                     WHERE FACTU_NUMERO_FACTURE <> '''' AND ' + @Formats + N' GROUP BY FACTU_NUMERO_FACTURE;';
        EXEC sys.sp_executesql @sql;
        INSERT num.ValeurHeritee (Fiche, Colonne, Valeur, Motif, Porteurs, IdReprise)
        SELECT h.Fiche, h.Colonne, h.Valeur, 'hors format', h.Porteurs, @IdReprise FROM #H AS h
        WHERE h.Fiche = 'FACTURE' AND NOT EXISTS (SELECT 1 FROM num.ValeurHeritee AS v
                                                  WHERE v.Fiche = h.Fiche AND v.Colonne = h.Colonne AND v.Valeur = h.Valeur);
        INSERT num.Signalement (IdReprise, Sujet, Referent, Serie, Valeur, Detail)
        SELECT @IdReprise, 'numero hors format', 'Facturation', 'FACTU', Valeur,
               N'Facture hors du format de la série FACTU : reprise telle quelle, elle n''entre dans la continuité d''aucune série ; sa chaîne signée reste dans la V2 (Q6).'
        FROM #H WHERE Fiche = 'FACTURE';
    END;

    -- Compteurs en double (NUM-005 CA03) : les numéros que les deux lignes ont donnés (de Debut au plus
    -- petit des deux chronos), cherchés dans la table qu'ils numérotent. La V2 ne renseigne pas toujours sa
    -- table cible : ARRD numérote ARRIVEE.ARRV_NUM_ARRIVEE (Arrivee.cs:34).
    DECLARE @Serie varchar(5), @Annee int, @Jour int, @Haut int, @Table sysname, @Colonne sysname, @Vrai sysname;
    DECLARE doublons CURSOR LOCAL FAST_FORWARD FOR
        SELECT c.Type, c.Annee, c.Jour, IIF(ISNULL(c.Chrono, 0) < ISNULL(j.Chrono, 0), ISNULL(c.Chrono, 0), ISNULL(j.Chrono, 0)),
               COALESCE(c.TableCible, CASE c.Type WHEN 'ARRD' THEN 'ARRIVEE' END),
               COALESCE(c.ColonneCible, CASE c.Type WHEN 'ARRD' THEN 'NUM_ARRIVEE' END)
        FROM num.Journal AS j
        JOIN num.Compteur AS c ON c.Type = j.Serie AND c.Annee = j.Annee AND c.Jour = j.Jour
        WHERE j.Evenement = 'reprise' AND j.Explication LIKE N'compteur en double%';
    OPEN doublons;
    FETCH NEXT FROM doublons INTO @Serie, @Annee, @Jour, @Haut, @Table, @Colonne;
    WHILE @@FETCH_STATUS = 0
    BEGIN
        -- La colonne réelle : celle de la table dont le nom finit par « _<attribut> » (INSTN_NUM_ROLE).
        SET @Vrai = NULL;
        IF @Table IS NOT NULL AND @Colonne IS NOT NULL AND OBJECT_ID(@Base + N'.dbo.' + QUOTENAME(@Table)) IS NOT NULL
        BEGIN
            SET @sql = N'SELECT TOP (1) @v = name FROM ' + @Base + N'.sys.columns
                         WHERE object_id = OBJECT_ID(@t) AND (name = @c OR name LIKE ''%[_]'' + @c) ORDER BY LEN(name);';
            DECLARE @NomComplet nvarchar(600) = @Base + N'.dbo.' + QUOTENAME(@Table);
            EXEC sys.sp_executesql @sql, N'@v sysname OUTPUT, @t nvarchar(600), @c sysname', @Vrai OUTPUT, @NomComplet, @Colonne;
        END;
        IF @Vrai IS NOT NULL AND @Haut > 0
        BEGIN
            CREATE TABLE #N (Numero varchar(40) COLLATE DATABASE_DEFAULT PRIMARY KEY);
            INSERT #N (Numero)
            SELECT DISTINCT num.Composer(c.Structure, c.CodageAnnee, c.Lettre, c.Separateur, c.TailleChrono, c.CodeGreffe, c.Annee, c.Jour, n.Chrono)
            FROM num.Compteur AS c
            CROSS APPLY (SELECT TOP (@Haut - c.Debut + 1) c.Debut - 1 + ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) AS Chrono
                         FROM sys.all_columns AS a CROSS JOIN sys.all_columns AS b) AS n
            WHERE c.Type = @Serie AND c.Annee = @Annee AND c.Jour = @Jour AND @Haut >= c.Debut;
            SET @sql = N'INSERT num.Signalement (IdReprise, Sujet, Referent, Serie, Annee, Jour, Valeur, Detail)
                         SELECT @Id, ''numero porte deux fois'', ''Socle'', @s, @a, @j, t.' + QUOTENAME(@Vrai) + N',
                                CONCAT(N''Porté par '', COUNT(*), N'' fiches de '', @tab, N'' : donné par les deux compteurs '', @s, N'' du même jour dans la V2.'')
                         FROM ' + @Base + N'.dbo.' + QUOTENAME(@Table) + N' AS t
                         JOIN #N AS n ON n.Numero = t.' + QUOTENAME(@Vrai) + N'
                         GROUP BY t.' + QUOTENAME(@Vrai) + N' HAVING COUNT(*) > 1;';
            EXEC sys.sp_executesql @sql, N'@Id int, @s varchar(5), @a int, @j int, @tab sysname', @IdReprise, @Serie, @Annee, @Jour, @Table;
            DROP TABLE #N;
        END;
        FETCH NEXT FROM doublons INTO @Serie, @Annee, @Jour, @Haut, @Table, @Colonne;
    END;
    CLOSE doublons;
    DEALLOCATE doublons;

    -- Formes partagées : une ligne par paire de séries qui a déjà donné des numéros identiques.
    INSERT num.Signalement (IdReprise, Sujet, Referent, Serie, Valeur, Detail)
    SELECT @IdReprise, 'forme partagee', 'Socle', SerieA, SerieB,
           CONCAT(SerieA, N' et ', SerieB, N' écrivent la même forme de numéro : ', SUM(NumerosCommuns),
                  N' numéros identiques déjà donnés par les deux (', COUNT(*), N' compteurs). La V3 identifie un numéro par sa série et sa valeur.')
    FROM num.FormePartagee
    WHERE NumerosCommuns > 0
    GROUP BY SerieA, SerieB;

    SELECT @Signales = COUNT(*) FROM num.Signalement WHERE Id > @Avant;
    RETURN 0;
END;
GO
-- num.Reprendre : DATALENGTH(CodeGreffe) compte des octets ; en nvarchar, deux par caractere, d'ou « / 2 ».
-- num.Reprendre : le rapprochement compare la V2 (varchar) et la V3 (nvarchar) octet par octet : les deux cotes passent en nvarchar avant varbinary.
-- Le reste est la definition jouee jusqu'ici, inchangee.


-- ============================================================================
-- num.Reprendre : le passage d'une base (NUM-005 T01-T03). Recopie la table des compteurs de la V2
-- (NUMERO_METIER) dans le compteur de la V3, et ce qui en dépend, dans UNE transaction :
--
--   1. la table de la V2 est bloquée (TABLOCKX, HOLDLOCK) jusqu'à la fin : GENERER_NUMERO et
--      RESTITUER_NUMERO attendent ; aucun numéro ne peut être donné entre la copie et le branchement
--      (NUM-005 CA01). Appelé dans la transaction du passage (lot 7 : remplacement des trois programmes),
--      il y travaille (point de sauvegarde) et le blocage dure jusqu'à SON commit ;
--   2. les compteurs : une ligne par (type, année, jour) ; deux lignes pour une même clé (ARRD 2014 jour 282,
--      ARRD 2018 jour 137, JGOP 2004 jour 1 dans RIG_DEV) : le plus grand chrono est gardé, l'autre ligne
--      va au journal et au référent (CA03) ; chrono 0 (« rien donné » de la V2) devient NULL ;
--      années futures copiées telles quelles et signalées (CA04) ;
--   3. les lignes « attribution erronée » : lisible, sous le compteur, série qui redonne -> num.NumeroRendu,
--      une fois même en double, « sans explication (reprise de la V2) » si elle n'en a pas ; illisible
--      (chrono ou jour à 0), au-delà du compteur, sans compteur, série qui ne redonne pas, en double ->
--      journal seulement (CA05) ;
--   4. NUMERO_METIER_SAVE_CDU -> num.Archive (CA06) ; NUMERO_CHRONO_MANQUANT -> journal « manquant »
--      (NUM-013 CA02) ; GREFFE_NUMERO_LIAISON -> num.CodeLiaison (NUM-019 T03) ; le plus grand ordre des
--      mentions de chaque dossier -> num.OrdreFiche (NUM-021 CA01) ;
--   5. le rapprochement (CA02) : pour chaque (type, année, jour) de la V2, même chrono, même format, même
--      réglage, même nombre de lignes et de lignes rendues ; mêmes comptes pour le reste. Un écart :
--      tout est annulé, code -1, écarts dans num.RepriseEcart ;
--   6. ouvre ce que la V3 tient en plus : la série des factures de la V3 (FACV3, préfixe propre, NUM-020
--      CA02) et le compteur des non-inscrits de la Banque de France (BDFNI, au plus grand numéro de
--      l'année, NUM-021 CA04).
--
-- Codes : 0 validée ; -1 écart (annulée) ; -10 la base V3 a déjà des compteurs ; -11 base V2 introuvable.
-- Une erreur SQL annule et LÈVE. Le rapport : num.Reprise (@IdReprise), num.RepriseEcart, num.Signalement.
-- ============================================================================
CREATE OR ALTER PROCEDURE num.Reprendre
    @BaseV2            sysname,
    -- NUM-020 CA02 : le préfixe de la série des factures de la V3. Il doit porter un caractère qui n'est pas
    -- un chiffre : la série de la V2 (« 26-022768 ») ne peut alors jamais l'écrire. Choix du référent
    -- Facturation, provisoire ici.
    @PrefixeFacturesV3 varchar(16) = 'V3-',
    @IdReprise         int           = NULL OUTPUT,
    @Message           nvarchar(400) = NULL OUTPUT
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @Debut datetime2(3) = SYSDATETIME(), @Entree int = @@TRANCOUNT,
            @AnneePassage smallint = YEAR(SYSDATETIME()), @Base nvarchar(300) = QUOTENAME(@BaseV2),
            @sql nvarchar(max), @JournalAvant bigint, @Code int;
    SELECT @IdReprise = NULL, @Message = NULL;

    IF @PrefixeFacturesV3 IS NULL OR @PrefixeFacturesV3 COLLATE Latin1_General_BIN NOT LIKE '%[^0-9]%'
        THROW 51000, N'num.Reprendre : le préfixe des factures de la V3 doit porter au moins un caractère qui n''est pas un chiffre (NUM-020 CA02).', 1;
    IF DB_ID(@BaseV2) IS NULL OR OBJECT_ID(@Base + N'.dbo.NUMERO_METIER') IS NULL
    BEGIN
        SET @Message = N'Base V2 introuvable, ou sans table NUMERO_METIER : « ' + ISNULL(@BaseV2, N'') + N' ».';
        INSERT num.Reprise (BaseV2, Debut, Fin, Code, Message) VALUES (ISNULL(@BaseV2, N''), @Debut, SYSDATETIME(), -11, @Message);
        SET @IdReprise = SCOPE_IDENTITY();
        RETURN -11;
    END;
    IF EXISTS (SELECT 1 FROM num.Compteur)
    BEGIN
        SET @Message = N'La base V3 a déjà des compteurs : une base ne se reprend qu''une fois (NUM-005). Rien n''a été fait.';
        INSERT num.Reprise (BaseV2, Debut, Fin, Code, Message) VALUES (@BaseV2, @Debut, SYSDATETIME(), -10, @Message);
        SET @IdReprise = SCOPE_IDENTITY();
        RETURN -10;
    END;

    -- La copie de la table de la V2 (même colonnes, collation de cette base pour les comparaisons).
    CREATE TABLE #V2 (
        Id int NOT NULL, Type varchar(5) COLLATE DATABASE_DEFAULT NOT NULL, Libelle varchar(50) COLLATE DATABASE_DEFAULT NULL,
        Structure varchar(16) COLLATE DATABASE_DEFAULT NOT NULL, CodeGreffe varchar(5) COLLATE DATABASE_DEFAULT NULL,
        Annee int NOT NULL, CodageAnnee tinyint NOT NULL, Lettre varchar(16) COLLATE DATABASE_DEFAULT NULL,
        TailleChrono smallint NOT NULL, Debut int NOT NULL, Chrono int NOT NULL, DateAttribution smalldatetime NULL,
        Quantieme smallint NULL, Gestion bit NOT NULL, Erronee bit NOT NULL, Explication varchar(50) COLLATE DATABASE_DEFAULT NULL,
        Redirection varchar(5) COLLATE DATABASE_DEFAULT NULL, Separateur varchar(5) COLLATE DATABASE_DEFAULT NULL,
        TableCible varchar(32) COLLATE DATABASE_DEFAULT NULL, ColonneCible varchar(32) COLLATE DATABASE_DEFAULT NULL,
        -- La clé du compteur dans la V3 : le jour pour une série dont le format porte « Q », sinon 0.
        JourCle AS (CASE WHEN CHARINDEX('Q', Structure) > 0 THEN ISNULL(CAST(Quantieme AS int), 0) ELSE 0 END)
    );
    DECLARE @Ecarts TABLE (Type varchar(5), Annee int, Jour int, Quoi varchar(40), V2 nvarchar(400), V3 nvarchar(400));
    DECLARE @Lignes int, @Compteurs int, @Rendus int, @Journalisees int, @Archivees int = 0, @Manquants int = 0,
            @Codes int = 0, @Ordres int = 0, @Attendu int;

    BEGIN TRY
        IF @Entree = 0 BEGIN TRANSACTION; ELSE SAVE TRANSACTION NumReprendre;
        INSERT num.Reprise (BaseV2, Debut) VALUES (@BaseV2, @Debut);
        SET @IdReprise = SCOPE_IDENTITY();
        SELECT @JournalAvant = ISNULL(MAX(Id), 0) FROM num.Journal;

        -- 1. Le blocage et la copie (CA01).
        SET @sql = N'INSERT #V2 (Id, Type, Libelle, Structure, CodeGreffe, Annee, CodageAnnee, Lettre, TailleChrono, Debut, Chrono,
                         DateAttribution, Quantieme, Gestion, Erronee, Explication, Redirection, Separateur, TableCible, ColonneCible)
                     SELECT NMMTR_ID_NMMTR, NMMTR_TYPE_METIER, NMMTR_LIBELLE, NMMTR_STRUCTURE_NUMERO, NMMTR_CODE_GREFFE, NMMTR_ANNEE,
                         NMMTR_CODAGE_ANNEE, NMMTR_LETTRE_CATEGORIE, NMMTR_TAILLE_CHRONO, NMMTR_CHRONO_DEBUT, NMMTR_CHRONO,
                         NMMTR_DATE_ATTRIBUTION, NMMTR_QUANTIEME, NMMTR_GESTION_NUM_ERR, NMMTR_ATTRIBUTION_ERRONEE, NMMTR_EXPLICATION,
                         NMMTR_FILE_REDIRECTION, NMMTR_SEPARATEUR, NMMTR_TABLE_AFFECTEE, NMMTR_ATTRIBUT_AFFECTE
                     FROM ' + @Base + N'.dbo.NUMERO_METIER WITH (TABLOCKX, HOLDLOCK);';
        EXEC sys.sp_executesql @sql;
        SET @Lignes = @@ROWCOUNT;
        IF EXISTS (SELECT 1 FROM #V2 WHERE Type IN ('FACV3', 'BDFNI'))
            THROW 51000, N'num.Reprendre : la V2 a déjà un type FACV3 ou BDFNI, que la V3 réserve à ses propres séries.', 1;

        -- 2. Les compteurs : une ligne par clé, le plus grand chrono (CA03).
        SELECT *, Rang = ROW_NUMBER() OVER (PARTITION BY Type, Annee, JourCle ORDER BY Chrono DESC, Id DESC)
        INTO #C FROM #V2 WHERE Erronee = 0;

        INSERT num.Compteur (Type, Annee, Jour, Libelle, Structure, CodageAnnee, Lettre, Separateur, TailleChrono,
                             CodeGreffe, Debut, Chrono, GestionRendus, Redirection, TableCible, ColonneCible,
                             DerniereAttribution, IdV2)
        SELECT Type, Annee, JourCle, Libelle, Structure, CodageAnnee, Lettre, Separateur, TailleChrono,
               CodeGreffe, Debut, NULLIF(Chrono, 0), Gestion, Redirection, TableCible, ColonneCible,
               DateAttribution, Id
        FROM #C WHERE Rang = 1;
        SET @Compteurs = @@ROWCOUNT;

        INSERT num.Journal (Evenement, TypeDemande, Serie, Annee, Jour, Chrono, Code, Logiciel, Compte, Poste, Explication)
        SELECT 'reprise', d.Type, d.Type, d.Annee, d.JourCle, d.Chrono, 0, 'V2', ORIGINAL_LOGIN(), HOST_NAME(),
               CONCAT(N'compteur en double : la ligne V2 ', d.Id, N' (chrono ', d.Chrono, N') est écartée, la V3 garde la ligne ',
                      k.Id, N' (chrono ', k.Chrono, N'), le plus grand (NUM-005 CA03).')
        FROM #C AS d JOIN #C AS k ON k.Type = d.Type AND k.Annee = d.Annee AND k.JourCle = d.JourCle AND k.Rang = 1
        WHERE d.Rang > 1;

        INSERT num.Signalement (IdReprise, Sujet, Referent, Serie, Annee, Jour, Detail)
        SELECT @IdReprise, 'compteur en double', 'Socle', d.Type, d.Annee, d.JourCle,
               CONCAT(N'Deux compteurs ', d.Type, N' ', d.Annee, CASE WHEN d.JourCle > 0 THEN CONCAT(N' jour ', d.JourCle) END,
                      N' dans la V2 (lignes ', k.Id, N' à ', k.Chrono, N' et ', d.Id, N' à ', d.Chrono,
                      N') : la V3 garde ', k.Chrono, N'. Les numéros donnés deux fois sont relevés par num.ReleverHeritage.')
        FROM #C AS d JOIN #C AS k ON k.Type = d.Type AND k.Annee = d.Annee AND k.JourCle = d.JourCle AND k.Rang = 1
        WHERE d.Rang > 1;

        -- Années au-delà de l'année suivante (CA04) : copiées telles quelles, listées au référent.
        INSERT num.Signalement (IdReprise, Sujet, Referent, Serie, Annee, Jour, Valeur, Detail)
        SELECT @IdReprise, 'annee future', 'Socle', Type, Annee, JourCle, CAST(Chrono AS varchar(60)),
               CONCAT(N'Ligne V2 ', Id, CASE WHEN Erronee = 1 THEN N' (attribution erronée)' END, N' : ', Type, N' ', Annee,
                      N', chrono ', Chrono, N'. Reprise telle quelle ; la V3 refuse toute demande au-delà de ',
                      @AnneePassage + 1, N' (données d''essai possibles, H6).')
        FROM #V2 WHERE Annee > @AnneePassage + 1;

        -- 3. Les lignes « attribution erronée » (CA05).
        SELECT e.Id, e.Type, e.Annee, e.JourCle, e.Quantieme, e.Chrono, e.Explication,
               c.Id AS IdCompteur, c.Structure, c.CodageAnnee, c.Lettre, c.Separateur, c.TailleChrono, c.CodeGreffe,
               Motif = CASE
                   WHEN e.Chrono <= 0 OR (CHARINDEX('Q', e.Structure) > 0 AND (e.Quantieme IS NULL OR e.Quantieme NOT BETWEEN 1 AND 366))
                       THEN N'illisible (chrono ou jour à 0), la V2 ne le redonnait jamais'
                   WHEN c.Id IS NULL THEN N'aucun compteur pour son année ou son jour'
                   WHEN c.Chrono IS NULL OR e.Chrono > c.Chrono OR e.Chrono < c.Debut THEN N'au-delà du compteur : jamais donné (NUM-004 CA04)'
                   WHEN CHARINDEX('Q', c.Structure) = 0 AND c.GestionRendus = 0 THEN N'série qui ne redonne pas ses numéros'
                   END,
               Rang = ROW_NUMBER() OVER (PARTITION BY e.Type, e.Annee, e.JourCle, e.Chrono ORDER BY e.Id)
        INTO #R
        FROM #V2 AS e
        LEFT JOIN num.Compteur AS c ON c.Type = e.Type AND c.Annee = e.Annee AND c.Jour = e.JourCle
        WHERE e.Erronee = 1;

        INSERT num.NumeroRendu (Serie, Annee, Jour, Chrono, Numero, Explication, Logiciel, IdV2)
        SELECT Type, Annee, JourCle, Chrono,
               num.Composer(Structure, CodageAnnee, Lettre, Separateur, TailleChrono, CodeGreffe, Annee, JourCle, Chrono),
               ISNULL(NULLIF(LTRIM(RTRIM(Explication)), ''), 'sans explication (reprise de la V2)'), 'V2', Id
        FROM #R WHERE Motif IS NULL AND Rang = 1;
        SET @Rendus = @@ROWCOUNT;

        INSERT num.Journal (Evenement, TypeDemande, Serie, Annee, Jour, Chrono, Numero, Code, Logiciel, Compte, Poste, Explication)
        SELECT 'reprise', Type, Type, Annee, JourCle, Chrono,
               CASE WHEN IdCompteur IS NOT NULL AND Chrono > 0
                    THEN num.Composer(Structure, CodageAnnee, Lettre, Separateur, TailleChrono, CodeGreffe, Annee, JourCle, Chrono) END,
               0, 'V2', ORIGINAL_LOGIN(), HOST_NAME(),
               CONCAT(N'rendu non redonnable : ligne « attribution erronée » V2 ', Id, N', ',
                      ISNULL(Motif, N'déjà rendue par une autre ligne (une seule fois, NUM-004 CA05)'),
                      N'. Explication V2 : ', ISNULL(NULLIF(LTRIM(RTRIM(Explication)), ''), N'(aucune)'), N'.')
        FROM #R WHERE Motif IS NOT NULL OR Rang > 1;
        SET @Journalisees = @@ROWCOUNT;

        -- 4. Ce qui accompagne les compteurs.
        IF OBJECT_ID(@Base + N'.dbo.NUMERO_METIER_SAVE_CDU') IS NOT NULL
        BEGIN
            SET @sql = N'INSERT num.Archive (Source, IdReprise, IdV2, Type, Libelle, Structure, CodeGreffe, Annee, CodageAnnee, Lettre,
                             TailleChrono, Debut, Chrono, DateAttribution, Quantieme, GestionRendus, Erronee, Explication,
                             Redirection, Separateur, TableCible, ColonneCible)
                         SELECT ''NUMERO_METIER_SAVE_CDU'', @Id, NMMTR_ID_NMMTR, NMMTR_TYPE_METIER, NMMTR_LIBELLE, NMMTR_STRUCTURE_NUMERO,
                             NMMTR_CODE_GREFFE, NMMTR_ANNEE, NMMTR_CODAGE_ANNEE, NMMTR_LETTRE_CATEGORIE, NMMTR_TAILLE_CHRONO,
                             NMMTR_CHRONO_DEBUT, NMMTR_CHRONO, NMMTR_DATE_ATTRIBUTION, NMMTR_QUANTIEME, NMMTR_GESTION_NUM_ERR,
                             NMMTR_ATTRIBUTION_ERRONEE, NMMTR_EXPLICATION, NMMTR_FILE_REDIRECTION, NMMTR_SEPARATEUR,
                             NMMTR_TABLE_AFFECTEE, NMMTR_ATTRIBUT_AFFECTE
                         FROM ' + @Base + N'.dbo.NUMERO_METIER_SAVE_CDU;
                         SET @n = @@ROWCOUNT;';
            EXEC sys.sp_executesql @sql, N'@Id int, @n int OUTPUT', @IdReprise, @Archivees OUTPUT;
        END;

        -- fix-ok: créée même sans table V2 à lire, car le rapprochement la compte : une base V2 sans
        -- NUMERO_CHRONO_MANQUANT faisait échouer la reprise sur « Invalid object name '#M' » (mesuré le 2026-11-21,
        -- banc NumerotationSeriesCheck, base V2 réduite à NUMERO_METIER).
        CREATE TABLE #M (Id int, Type varchar(5) COLLATE DATABASE_DEFAULT, Annee int, Numero varchar(40) COLLATE DATABASE_DEFAULT);
        IF OBJECT_ID(@Base + N'.dbo.NUMERO_CHRONO_MANQUANT') IS NOT NULL
        BEGIN
            SET @sql = N'INSERT #M SELECT NMCHM_ID_NMCHM, COALESCE(NULLIF(NMCHM_TYPE_METIER, ''''), NMCHM_TYPE), NMCHM_ANNEE,
                             LTRIM(RTRIM(NMCHM_NUMERO_CHRONO))
                         FROM ' + @Base + N'.dbo.NUMERO_CHRONO_MANQUANT;';
            EXEC sys.sp_executesql @sql;
            -- NUM-013 CA02 : au journal, jamais redonné (un registre chronologique ne redonne pas un numéro
            -- après les suivants). Lu avec le format du compteur de son année.
            INSERT num.Journal (Evenement, TypeDemande, Serie, Annee, Jour, Chrono, Numero, Code, Logiciel, Explication)
            SELECT 'manquant', ISNULL(m.Type, '?'), ISNULL(m.Type, '?'), m.Annee, l.Jour, l.Chrono, m.Numero, 0, 'V2',
                   N'manquant constaté par la V2, motif inconnu'
            FROM #M AS m
            OUTER APPLY (SELECT TOP (1) x.Jour, x.Chrono
                         FROM num.Compteur AS c
                         CROSS APPLY num.LireNumero(m.Numero, c.Structure, c.CodageAnnee, c.Lettre, c.Separateur, c.TailleChrono,
                                                    DATALENGTH(ISNULL(c.CodeGreffe, N'')) / 2) AS x
                         WHERE c.Type = m.Type AND c.Annee = m.Annee) AS l;
            SET @Manquants = @@ROWCOUNT;
        END;

        IF OBJECT_ID(@Base + N'.dbo.GREFFE_NUMERO_LIAISON') IS NOT NULL
        BEGIN
            SET @sql = N'INSERT num.CodeLiaison (Code, IdReprise)
                         SELECT DISTINCT LTRIM(RTRIM(GRNLN_CODE)), @Id FROM ' + @Base + N'.dbo.GREFFE_NUMERO_LIAISON
                         WHERE LTRIM(RTRIM(GRNLN_CODE)) <> '''';
                         SET @n = @@ROWCOUNT;';
            EXEC sys.sp_executesql @sql, N'@Id int, @n int OUTPUT', @IdReprise, @Codes OUTPUT;
        END;

        IF OBJECT_ID(@Base + N'.dbo.MENTION_OBSERVATION') IS NOT NULL
        BEGIN
            SET @sql = N'INSERT num.OrdreFiche (Fiche, Cle, Dernier)
                         SELECT ''MENTION_OBSERVATION'', MNTOB_ID_DSRCS, MAX(ISNULL(MNTOB_NUM_ORDRE, 0))
                         FROM ' + @Base + N'.dbo.MENTION_OBSERVATION WHERE MNTOB_ID_DSRCS IS NOT NULL
                         GROUP BY MNTOB_ID_DSRCS;
                         SET @n = @@ROWCOUNT;';
            EXEC sys.sp_executesql @sql, N'@n int OUTPUT', @Ordres OUTPUT;
        END;
        IF COL_LENGTH(@Base + N'.dbo.ETABLISSEMENT', 'ETBLS_NUM_ORDRE') IS NOT NULL
        BEGIN
            -- Le périmètre de la V2 : établissements NQ non supprimés (frmREQUI.cs:3140-3142).
            DECLARE @OrdresEtab int = 0;
            SET @sql = N'INSERT num.OrdreFiche (Fiche, Cle, Dernier)
                         SELECT ''ETABLISSEMENT'', ETBLS_ID_DSRCS, MAX(ISNULL(ETBLS_NUM_ORDRE, 0))
                         FROM ' + @Base + N'.dbo.ETABLISSEMENT
                         WHERE ETBLS_ID_DSRCS IS NOT NULL AND ETBLS_SUPPRIME = 0 AND ETBLS_TYPE_ADRESSE = ''NQ''
                         GROUP BY ETBLS_ID_DSRCS;
                         SET @n = @@ROWCOUNT;';
            EXEC sys.sp_executesql @sql, N'@n int OUTPUT', @OrdresEtab OUTPUT;
            SET @Ordres += @OrdresEtab;
        END;

        -- 5. Le rapprochement (CA02), relu dans les tables de la V3.
        --    a. Chaque clé de la V2 a son compteur : le plus grand chrono, le format et le réglage de sa ligne.
        INSERT @Ecarts (Type, Annee, Jour, Quoi, V2, V3)
        SELECT k.Type, k.Annee, k.JourCle, 'compteur',
               CONCAT_WS('|', k.Chrono, k.Structure, k.CodageAnnee, k.Lettre, k.Separateur, k.TailleChrono, k.CodeGreffe,
                         k.Debut, k.Gestion, k.Redirection, k.TableCible, k.ColonneCible),
               CONCAT_WS('|', ISNULL(c.Chrono, 0), c.Structure, c.CodageAnnee, c.Lettre, c.Separateur, c.TailleChrono, c.CodeGreffe,
                         c.Debut, c.GestionRendus, c.Redirection, c.TableCible, c.ColonneCible)
        FROM #C AS k
        LEFT JOIN num.Compteur AS c ON c.Type = k.Type AND c.Annee = k.Annee AND c.Jour = k.JourCle
        WHERE k.Rang = 1
          AND (c.Id IS NULL
               OR CAST(CAST(CONCAT_WS('|', k.Chrono, k.Structure, k.CodageAnnee, k.Lettre, k.Separateur, k.TailleChrono, k.CodeGreffe,
                                 k.Debut, k.Gestion, k.Redirection, k.TableCible, k.ColonneCible) AS nvarchar(400)) AS varbinary(800))
                  <> CAST(CAST(CONCAT_WS('|', ISNULL(c.Chrono, 0), c.Structure, c.CodageAnnee, c.Lettre, c.Separateur, c.TailleChrono,
                                    c.CodeGreffe, c.Debut, c.GestionRendus, c.Redirection, c.TableCible, c.ColonneCible) AS nvarchar(400)) AS varbinary(800)));

        --    b. Même nombre de lignes de compteur par clé : 1 gardée + les doublons au journal.
        INSERT @Ecarts (Type, Annee, Jour, Quoi, V2, V3)
        SELECT v.Type, v.Annee, v.JourCle, 'lignes de compteur', CAST(v.n AS nvarchar(12)), CAST(ISNULL(w.n, 0) AS nvarchar(12))
        FROM (SELECT Type, Annee, JourCle, COUNT(*) AS n FROM #C GROUP BY Type, Annee, JourCle) AS v
        LEFT JOIN (SELECT c.Type, c.Annee, c.Jour, 1 + (SELECT COUNT(*) FROM num.Journal AS j
                                                         WHERE j.Id > @JournalAvant AND j.Evenement = 'reprise'
                                                           AND j.Explication LIKE N'compteur en double%'
                                                           AND j.Serie = c.Type AND j.Annee = c.Annee AND j.Jour = c.Jour) AS n
                   FROM num.Compteur AS c) AS w ON w.Type = v.Type AND w.Annee = v.Annee AND w.Jour = v.JourCle
        WHERE ISNULL(w.n, 0) <> v.n;

        --    c. Même nombre de lignes rendues par clé : redonnables + journalisées.
        INSERT @Ecarts (Type, Annee, Jour, Quoi, V2, V3)
        SELECT v.Type, v.Annee, v.JourCle, 'lignes rendues', CAST(v.n AS nvarchar(12)),
               CAST(ISNULL(r.n, 0) + ISNULL(j.n, 0) AS nvarchar(12))
        FROM (SELECT Type, Annee, JourCle, COUNT(*) AS n FROM #V2 WHERE Erronee = 1 GROUP BY Type, Annee, JourCle) AS v
        LEFT JOIN (SELECT Serie, Annee, Jour, COUNT(*) AS n FROM num.NumeroRendu WHERE IdV2 IS NOT NULL GROUP BY Serie, Annee, Jour) AS r
               ON r.Serie = v.Type AND r.Annee = v.Annee AND r.Jour = v.JourCle
        LEFT JOIN (SELECT Serie, Annee, Jour, COUNT(*) AS n FROM num.Journal
                   WHERE Id > @JournalAvant AND Evenement = 'reprise' AND Explication LIKE N'rendu non redonnable%'
                   GROUP BY Serie, Annee, Jour) AS j
               ON j.Serie = v.Type AND j.Annee = v.Annee AND j.Jour = v.JourCle
        WHERE ISNULL(r.n, 0) + ISNULL(j.n, 0) <> v.n;

        --    d. Aucun compteur de la V3 sans ligne de la V2, et les totaux.
        INSERT @Ecarts (Type, Annee, Jour, Quoi, V2, V3)
        SELECT c.Type, c.Annee, c.Jour, 'compteur sans ligne V2', NULL, CAST(ISNULL(c.Chrono, 0) AS nvarchar(12))
        FROM num.Compteur AS c
        WHERE NOT EXISTS (SELECT 1 FROM #V2 AS v WHERE v.Erronee = 0 AND v.Type = c.Type AND v.Annee = c.Annee AND v.JourCle = c.Jour);

        SELECT @Attendu = (SELECT COUNT(*) FROM num.Compteur)
                        + (SELECT COUNT(*) FROM num.NumeroRendu WHERE IdV2 IS NOT NULL)
                        + (SELECT COUNT(*) FROM num.Journal WHERE Id > @JournalAvant AND Evenement = 'reprise');
        IF @Attendu <> @Lignes
            INSERT @Ecarts (Quoi, V2, V3) VALUES ('lignes au total', CAST(@Lignes AS nvarchar(12)), CAST(@Attendu AS nvarchar(12)));

        IF OBJECT_ID(@Base + N'.dbo.NUMERO_METIER_SAVE_CDU') IS NOT NULL
        BEGIN
            SET @sql = N'SELECT @n = COUNT(*) FROM ' + @Base + N'.dbo.NUMERO_METIER_SAVE_CDU;';
            EXEC sys.sp_executesql @sql, N'@n int OUTPUT', @Attendu OUTPUT;
            IF @Attendu <> (SELECT COUNT(*) FROM num.Archive WHERE IdReprise = @IdReprise)
                INSERT @Ecarts (Quoi, V2, V3) VALUES ('archive', CAST(@Attendu AS nvarchar(12)), CAST(@Archivees AS nvarchar(12)));
        END;
        IF (SELECT COUNT(*) FROM #M) <> (SELECT COUNT(*) FROM num.Journal WHERE Id > @JournalAvant AND Evenement = 'manquant')
            INSERT @Ecarts (Quoi, V2, V3)
            VALUES ('numeros manquants', (SELECT CAST(COUNT(*) AS nvarchar(12)) FROM #M), CAST(@Manquants AS nvarchar(12)));

        IF EXISTS (SELECT 1 FROM @Ecarts)
        BEGIN
            -- Tout est annulé : la base reste sur ses anciens programmes (CA02).
            IF @Entree = 0 ROLLBACK TRANSACTION; ELSE ROLLBACK TRANSACTION NumReprendre;
            SET @Message = CONCAT(N'Reprise annulée : ', (SELECT COUNT(*) FROM @Ecarts), N' écart(s) au rapprochement avec la V2 ; ',
                                  N'la base V2 garde ses compteurs et ses programmes. Détail : num.RepriseEcart.');
            INSERT num.Reprise (BaseV2, Debut, Fin, DureeMs, Code, LignesV2, Ecarts, Message)
            VALUES (@BaseV2, @Debut, SYSDATETIME(), DATEDIFF(millisecond, @Debut, SYSDATETIME()), -1, @Lignes,
                    (SELECT COUNT(*) FROM @Ecarts), @Message);
            SET @IdReprise = SCOPE_IDENTITY();
            INSERT num.RepriseEcart (IdReprise, Type, Annee, Jour, Quoi, V2, V3)
            SELECT @IdReprise, Type, Annee, Jour, Quoi, V2, V3 FROM @Ecarts;
            RETURN -1;
        END;

        -- 6. Ce que la V3 tient en plus de la V2, ouvert pour l'année du passage.
        INSERT num.Compteur (Type, Annee, Jour, Libelle, Structure, CodageAnnee, Lettre, Separateur, TailleChrono,
                             CodeGreffe, Debut, Chrono, GestionRendus, Redirection, TableCible, ColonneCible)
        VALUES ('FACV3', @AnneePassage, 0, 'Factures de la V3 (NUM-020)', 'LA-C', 2, @PrefixeFacturesV3, NULL, 6,
                NULL, 1, NULL, 0, NULL, 'FACTURE', 'NUMERO_FACTURE');

        -- NUM-021 CA04 : la V2 calculait « <année>F » + 5 chiffres par le plus grand numéro de l'année dans
        -- ses avis à la Banque de France (EdiBanqueFranceAvisJUDEdiSortant.cs:105-114) ; la V3 le tient.
        -- fix-ok: sp_executesql refuse une expression en paramètre (« Incorrect syntax near '@AnneePassage' », lot 13,
        -- mesuré au premier passage du migrateur le 2026-11-21) : le motif passe par une variable. Même passage :
        -- un DECLARE mêlant scalaire et table (@Pris de num.AttribuerOrdre) refusé, séparé en deux.
        DECLARE @MaxBdf varchar(60) = NULL, @ChronoBdf int = NULL, @MotifBdf varchar(10) = CONCAT(@AnneePassage, 'F%');
        IF OBJECT_ID(@Base + N'.dbo.EDI_BDF') IS NOT NULL
        BEGIN
            SET @sql = N'SELECT @m = MAX(EDIBDF_NUM_GESTION) FROM ' + @Base + N'.dbo.EDI_BDF WHERE EDIBDF_NUM_GESTION LIKE @motif;';
            EXEC sys.sp_executesql @sql, N'@m varchar(60) OUTPUT, @motif varchar(10)', @MaxBdf OUTPUT, @MotifBdf;
            SET @ChronoBdf = TRY_CAST(SUBSTRING(@MaxBdf, 6, 5) AS int);
            IF @MaxBdf IS NOT NULL AND @ChronoBdf IS NULL
                THROW 51000, N'num.Reprendre : le plus grand numéro de gestion des non-inscrits de l''année (EDI_BDF) ne se lit pas comme « <année>F » + 5 chiffres.', 1;
        END;
        INSERT num.Compteur (Type, Annee, Jour, Libelle, Structure, CodageAnnee, Lettre, Separateur, TailleChrono,
                             CodeGreffe, Debut, Chrono, GestionRendus, Redirection, TableCible, ColonneCible)
        VALUES ('BDFNI', @AnneePassage, 0, 'Banque de France : non-inscrits (NUM-021)', 'ALC', 4, 'F', NULL, 5,
                NULL, 1, NULLIF(@ChronoBdf, 0), 0, NULL, 'EDI_BDF', 'NUM_GESTION');

        UPDATE num.Reprise
        SET Fin = SYSDATETIME(), DureeMs = DATEDIFF(millisecond, @Debut, SYSDATETIME()), Code = 0, LignesV2 = @Lignes,
            Compteurs = @Compteurs, Rendus = @Rendus, Journalisees = @Journalisees, Archivees = @Archivees,
            Manquants = @Manquants, CodesLiaison = @Codes, OrdresFiche = @Ordres, Ecarts = 0,
            Message = CONCAT(N'Reprise validée : ', @Lignes, N' lignes de la V2, ', @Compteurs, N' compteurs, ', @Rendus,
                             N' numéros rendus redonnables, ', @Journalisees, N' lignes au journal seulement, zéro écart.')
        WHERE Id = @IdReprise;
        SELECT @Message = Message FROM num.Reprise WHERE Id = @IdReprise;

        IF @Entree = 0 COMMIT TRANSACTION;
        RETURN 0;
    END TRY
    BEGIN CATCH
        DECLARE @Erreur nvarchar(400) = LEFT(ERROR_MESSAGE(), 400);
        IF @Entree = 0 AND XACT_STATE() <> 0 ROLLBACK TRANSACTION;
        ELSE IF @Entree > 0 AND XACT_STATE() = 1 ROLLBACK TRANSACTION NumReprendre;
        IF XACT_STATE() <> -1
        BEGIN
            INSERT num.Reprise (BaseV2, Debut, Fin, Code, LignesV2, Message)
            VALUES (@BaseV2, @Debut, SYSDATETIME(), -99, @Lignes, N'Reprise annulée sur erreur : ' + @Erreur);
            SET @IdReprise = SCOPE_IDENTITY();
        END;
        THROW;
    END CATCH;
END;
GO
-- num.Restituer : DATALENGTH(CodeGreffe) compte des octets ; en nvarchar, deux par caractere, d'ou « / 2 ».
-- Le reste est la definition jouee jusqu'ici, inchangee.


-- ============================================================================
-- num.Restituer : rendre un numéro donné par erreur, pour qu'il soit redonné (remplace RESTITUER_NUMERO).
--
-- Codes rendus (RETURN, NUM-004 CA09) et @Issue :
--    0  'rendu'           le numéro sera redonné au prochain demandeur de sa série ;
--    0  'non redonnable'  série à restitution inactive : rien n'est redonné (comme la V2), la demande est journalisée ;
--    0  'deja rendu'      il attendait déjà d'être redonné : la demande est journalisée, rien de plus ;
--   -2  'type inconnu'    comme la V2 ; rien n'est écrit ;
--   -3  'illisible'       le numéro ne suit le format d'aucun compteur de la série ; rien n'est écrit ;
--   -4  'jamais donne'    lisible, mais au-delà du compteur ou sans compteur : refus journalisé.
-- Une erreur LÈVE, comme num.Attribuer (51001 : compteur tenu au-delà de @DelaiVerrouMs).
-- Le compteur n'est jamais diminué ni effacé (RESTITUER_NUMERO.sql:114-123, note Brain
-- rig-v3-deux-lignes-numero-metier-apres-restitution).
-- ============================================================================
CREATE OR ALTER PROCEDURE num.Restituer
    @Type          varchar(5),
    @Numero        varchar(40),
    @Annee         smallint      = 0,          -- utile seulement si le format ne porte pas l'année (NUM-004 CA07)
    @Explication   nvarchar(max) = NULL,
    @Logiciel      char(2)       = 'V3',
    @Compte        nvarchar(128) = NULL,
    @Poste         nvarchar(128) = NULL,
    @DelaiVerrouMs int           = 10000,
    @Serie         varchar(5)    = NULL OUTPUT,
    @Issue         varchar(20)   = NULL OUTPUT,
    @Message       nvarchar(400) = NULL OUTPUT
AS
BEGIN
    SET NOCOUNT ON;
    SET @DelaiVerrouMs = ISNULL(@DelaiVerrouMs, 10000);

    DECLARE @Entree int = @@TRANCOUNT, @AnneeCourante smallint = YEAR(SYSDATETIME());
    SELECT @Serie = NULL, @Issue = NULL, @Message = NULL;

    IF @Logiciel IS NULL OR @Logiciel NOT IN ('V2', 'V3')
        THROW 51000, N'num.Restituer : @Logiciel attend « V2 » ou « V3 ».', 1;
    SET @Numero = LTRIM(RTRIM(ISNULL(@Numero, '')));
    SET @Compte = ISNULL(@Compte, ORIGINAL_LOGIN());
    SET @Poste = ISNULL(@Poste, HOST_NAME());
    -- NUM-004 CA08 : sans explication, le journal le dit ; avec, il garde le texte entier.
    SET @Explication = NULLIF(LTRIM(RTRIM(@Explication)), N'');
    IF @Explication IS NULL
        SET @Explication = N'sans explication (demande de la ' + @Logiciel + N')';

    -- 1. La série (RESTITUER_NUMERO.sql:29-42).
    DECLARE @Redirection varchar(5);
    SELECT TOP (1) @Serie = Type, @Redirection = Redirection
    FROM num.Compteur WITH (NOLOCK)
    WHERE Type = @Type
    ORDER BY Annee DESC, Jour DESC;
    IF @Serie IS NULL
    BEGIN
        SELECT @Issue = 'type inconnu', @Message = N'Type de numéro inconnu : « ' + ISNULL(@Type, N'') + N' ».';
        RETURN -2;
    END;
    IF ISNULL(@Redirection, '') <> '' SET @Serie = @Redirection;

    -- 2. Lire le numéro avec chaque format de la série : année, jour, chrono.
    DECLARE @Lectures TABLE (Structure varchar(16), CodageAnnee tinyint, Lettre varchar(16), Separateur varchar(5),
                             TailleChrono smallint, LongueurGreffe int, CodeAnnee varchar(4), Jour smallint, Chrono int);
    INSERT @Lectures
    SELECT f.Structure, f.CodageAnnee, f.Lettre, f.Separateur, f.TailleChrono, f.LongueurGreffe, l.CodeAnnee, l.Jour, l.Chrono
    FROM (SELECT DISTINCT Structure, CodageAnnee, ISNULL(Lettre, '') AS Lettre, ISNULL(Separateur, '') AS Separateur,
                 TailleChrono, DATALENGTH(ISNULL(CodeGreffe, N'')) / 2 AS LongueurGreffe
          FROM num.Compteur WITH (NOLOCK)
          WHERE Type = @Serie) AS f
    CROSS APPLY num.LireNumero(@Numero, f.Structure, f.CodageAnnee, f.Lettre, f.Separateur, f.TailleChrono, f.LongueurGreffe) AS l;
    IF NOT EXISTS (SELECT 1 FROM @Lectures)
    BEGIN
        SELECT @Issue = 'illisible',
               @Message = N'Numéro illisible : « ' + @Numero + N' » ne suit le format d''aucun compteur de la série ' + @Serie + N'.';
        RETURN -3;
    END;

    -- 3. Le compteur qui l'a donné : même format, même jour, et l'année lue dans le numéro ; si le format
    --    ne porte pas l'année, @Annee, sinon l'année en cours (NUM-004 CA07). Un code d'année court
    --    (1 ou 2 chiffres) désigne l'année demandée si elle concorde, sinon la plus récente qui concorde.
    DECLARE @AnneeParDefaut smallint = CASE WHEN ISNULL(@Annee, 0) > 0 THEN @Annee ELSE @AnneeCourante END;
    DECLARE @AnneeLue smallint, @JourLu smallint, @ChronoLu int;
    SELECT TOP (1) @AnneeLue = c.Annee, @JourLu = c.Jour, @ChronoLu = l.Chrono
    FROM @Lectures AS l
    JOIN num.Compteur AS c WITH (NOLOCK)
      ON c.Type = @Serie
     AND c.Structure = l.Structure AND c.CodageAnnee = l.CodageAnnee AND c.TailleChrono = l.TailleChrono
     AND ISNULL(c.Lettre, '') = l.Lettre AND ISNULL(c.Separateur, '') = l.Separateur
     AND DATALENGTH(ISNULL(c.CodeGreffe, N'')) / 2 = l.LongueurGreffe
     AND c.Jour = CASE WHEN CHARINDEX('Q', l.Structure) > 0 THEN l.Jour ELSE 0 END
     AND (   (l.CodeAnnee = '' AND c.Annee = @AnneeParDefaut)
          OR (l.CodeAnnee <> '' AND RIGHT(CAST(c.Annee AS varchar(5)), LEN(l.CodeAnnee)) = l.CodeAnnee))
    ORDER BY CASE WHEN c.Annee = @Annee THEN 0 ELSE 1 END, c.Annee DESC;

    IF @AnneeLue IS NULL
    BEGIN
        -- Lisible, mais aucun compteur pour cette année ou ce jour : jamais donné.
        SELECT TOP (1) @JourLu = l.Jour, @ChronoLu = l.Chrono,
               @AnneeLue = CASE WHEN l.CodeAnnee = '' THEN @AnneeParDefaut
                                WHEN LEN(l.CodeAnnee) = 4 THEN CAST(l.CodeAnnee AS smallint) END
        FROM @Lectures AS l;
        SELECT @Issue = 'jamais donne',
               @Message = N'Restitution refusée : « ' + @Numero + N' » n''a jamais été donné (aucun compteur '
                        + @Serie + N' pour son année ou son jour).';
        INSERT num.Journal (Evenement, TypeDemande, Serie, Annee, Jour, Chrono, Numero, Code, Logiciel, Compte, Poste, Explication)
        VALUES ('refus', @Type, @Serie, @AnneeLue, @JourLu, @ChronoLu, @Numero, -4, @Logiciel, @Compte, @Poste,
                @Message + N' Explication donnée : ' + @Explication);
        RETURN -4;
    END;

    DECLARE @Dernier int, @Debut int, @Gestion bit, @Verrou int,
            @Ressource nvarchar(255) = N'num:' + @Serie + N':' + CAST(@AnneeLue AS nvarchar(6)) + N':' + CAST(@JourLu AS nvarchar(3));
    BEGIN TRY
        IF @Entree = 0 BEGIN TRANSACTION; ELSE SAVE TRANSACTION NumRestituer;

        -- 4. Le compteur, avec le même verrou qu'une attribution : une restitution et une demande du même
        --    compteur passent l'une après l'autre.
        EXEC @Verrou = sp_getapplock @Resource = @Ressource, @LockMode = 'Exclusive', @LockOwner = 'Transaction',
                                     @LockTimeout = @DelaiVerrouMs;
        IF @Verrou < 0
        BEGIN
            SET @Message = N'Numérotation : le compteur ' + @Serie + N' ' + CAST(@AnneeLue AS nvarchar(6))
                         + N' est tenu par une autre transaction depuis plus de ' + CAST(@DelaiVerrouMs AS nvarchar(12))
                         + N' ms ; le numéro n''a pas été rendu. Réessayer.'
                         + CASE WHEN @Verrou = -3 THEN N' (interblocage)' ELSE N'' END;
            THROW 51001, @Message, 1;
        END;
        SELECT @Dernier = Chrono, @Debut = Debut, @Gestion = GestionRendus
        FROM num.Compteur WITH (UPDLOCK, ROWLOCK)
        WHERE Type = @Serie AND Annee = @AnneeLue AND Jour = @JourLu;

        DECLARE @Code int = 0, @Evenement varchar(30);
        IF @Dernier IS NULL OR @ChronoLu > @Dernier OR @ChronoLu < @Debut
        BEGIN
            -- NUM-004 CA04 : la V2 l'accepterait et le redonnerait avant le suivant (la série sauterait).
            SELECT @Code = -4, @Evenement = 'refus', @Issue = 'jamais donne',
                   @Message = N'Restitution refusée : « ' + @Numero + N' » n''a jamais été donné (compteur ' + @Serie + N' '
                            + CAST(@AnneeLue AS nvarchar(6)) + CASE WHEN @JourLu > 0 THEN N' jour ' + CAST(@JourLu AS nvarchar(3)) ELSE N'' END
                            + N' : ' + ISNULL(N'dernier numéro donné ' + CAST(@Dernier AS nvarchar(11)), N'aucun numéro donné') + N').';
        END
        ELSE IF @Gestion = 0
            -- NUM-004 CA03 : comme la V2, rien n'est redonné (RESTITUER_NUMERO.sql:63-67) ; le trou est expliqué.
            SELECT @Evenement = 'restitution non redonnable', @Issue = 'non redonnable',
                   @Message = N'La série ' + @Serie + N' ne redonne pas ses numéros : « ' + @Numero + N' » reste un trou, expliqué au journal.';
        ELSE IF EXISTS (SELECT 1 FROM num.NumeroRendu
                        WHERE Serie = @Serie AND Annee = @AnneeLue AND Jour = @JourLu AND Chrono = @ChronoLu)
            -- NUM-004 CA05 : la V2 ajouterait une ligne de plus (jusqu'à 157 pour un même numéro).
            SELECT @Evenement = 'restitution en double', @Issue = 'deja rendu',
                   @Message = N'« ' + @Numero + N' » attend déjà d''être redonné : demande journalisée, rien de plus.';
        ELSE
        BEGIN
            INSERT num.NumeroRendu (Serie, Annee, Jour, Chrono, Numero, Explication, Logiciel, Compte, Poste)
            VALUES (@Serie, @AnneeLue, @JourLu, @ChronoLu, @Numero, LEFT(@Explication, 50), @Logiciel, @Compte, @Poste);
            SELECT @Evenement = 'restitution', @Issue = 'rendu',
                   @Message = N'« ' + @Numero + N' » sera redonné au prochain numéro demandé dans la série ' + @Serie + N'.';
        END;

        INSERT num.Journal (Evenement, TypeDemande, Serie, Annee, Jour, Chrono, Numero, Code, Logiciel, Compte, Poste, Explication)
        VALUES (@Evenement, @Type, @Serie, @AnneeLue, @JourLu, @ChronoLu, @Numero, @Code, @Logiciel, @Compte, @Poste, @Explication);

        IF @Entree = 0 COMMIT TRANSACTION;
        RETURN @Code;
    END TRY
    BEGIN CATCH
        DECLARE @Erreur int = ERROR_NUMBER();
        IF @Entree = 0 AND XACT_STATE() <> 0 ROLLBACK TRANSACTION;
        ELSE IF @Entree > 0 AND XACT_STATE() = 1 ROLLBACK TRANSACTION NumRestituer;
        SET @Issue = NULL;
        IF @Erreur = 1222
        BEGIN
            SET @Message = N'Numérotation : le compteur ' + @Serie + N' ' + CAST(@AnneeLue AS nvarchar(6))
                         + N' est tenu par une autre transaction depuis plus de ' + CAST(@DelaiVerrouMs AS nvarchar(12))
                         + N' ms ; le numéro n''a pas été rendu. Réessayer.';
            THROW 51001, @Message, 1;
        END;
        THROW;
    END CATCH;
END;
GO
-- Les vues qui lisent ces tables relisent le type de leurs colonnes.
EXEC sys.sp_refreshview N'num.FormePartagee';
EXEC sys.sp_refreshview N'num.NumeroManquant';
EXEC sys.sp_refreshview N'num.PlageAEpuiser';
