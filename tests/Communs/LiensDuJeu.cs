using Microsoft.Data.SqlClient;
using RigV3.Serveur.Import;

namespace RigV3.Bancs;

/// <summary>
/// LES LIENS D'UN JEU D'ESSAI (lot 18 du plan-ed72ac5b, 22/12/2026). Les tables du registre (schema rcs) ont des cles etrangeres que les tables V2 n'avaient pas : un
/// jeu pose ses lignes dans l'ordre qui l'arrange, puis la base verifie TOUT d'un coup, comme l'import le fait d'un greffe.
///   1. <see cref="PoserAsync"/> suspend les cles des tables rcs, joue le jeu, puis les retablit en relisant chaque ligne (WITH CHECK) ;
///   2. un CODE que sa liste (rcs ou ref) n'a pas y entre inactif, son code pour seul nom (la regle de l'import : regles.md § 5) ; un jeu qui veut son libelle l'ecrit ;
///      Y entrent de meme les codes que les gestes de la V3 posent, tous lus dans les listes de RIG_DEV le 22/12/2026 : un greffe les a, un jeu les oubliait ;
///   3. toute autre ligne visee qui manque est une erreur du jeu : le banc s'arrete en nommant la cle.
/// Les gestes joues ensuite trouvent donc les cles actives et fiables, comme en production.
/// UN INSCRIT SE POSE D'UN COUP (lot 26, 23/12/2026) : ce qu'il declare est une identite de la personne du dossier, le reste est sur le dossier (RCS-006). Un jeu l'ecrit
/// dans jeu.InscritMoral, jeu.InscritPhysique, jeu.Capital ou jeu.NonInscrit, aux colonnes des vues rcs.* du meme nom : un declencheur repartit la ligne dans les vraies
/// tables. Les lignes ainsi posees ont un numero NEGATIF : aucune n'occupe celui qu'un jeu ou qu'un geste attend.
/// UN DIRIGEANT, un representant permanent, une situation matrimoniale ou un beneficiaire de meme : jeu.Dirigeant, jeu.Representant, jeu.Situation, jeu.Beneficiaire, aux colonnes de leur vue, sous
/// le numero du jeu ; leur personne a un numero negatif. Un jeu qui pose la fonction d'abord dit ensuite QUI l'exerce : jeu.DirigeantPhysique ou jeu.DirigeantMoral, au meme Id.
/// UN ETABLISSEMENT ou une activite (lot 27, 24/12/2026) : jeu.Etablissement, jeu.Activite ; ce que le jeu ne dit pas prend le defaut de la table, et une activite dit seule si elle est celle d'un
/// etablissement (IdEtablissement) ou de l'inscrit. IdNonInscrit : le numero V2 d'un non-inscrit, a la place de son dossier. Qui est de l'entourage : jeu.Entourage, comme un dirigeant.
/// LES PARTIES d'une surete (lot 28, 25/12/2026) : jeu.PartieSurete (sa Qualite : Debiteur, Creancier, SocieteEmettrice, Autre) et jeu.PartsNanties, aux colonnes de leur vue. IdEntreprise, sur chaque
/// role : l'identite d'une entreprise deja posee, dont la partie est la personne (DBEND_ID_RPRTR de RIG v2) ; sans elle, une personne a part.
/// UNE DEMANDE (lot 19, 25/12/2026) : jeu.Demande, aux colonnes de rcs.DemandeLiee, s'ecrit et se corrige (UPDATE) d'un coup ; ce qu'elle concerne va dans rcs.DemandeObjet, sa mere et celle qui la
/// bloque dans rcs.LienDemande. IdNonInscrit : le numero V2 du non-inscrit, ou son dossier. jeu.DemandeObjet (IdDemande, Nature, Valeur) : une ligne par objet, a poser ou a relire.
/// UNE AFFAIRE, UNE ARRIVEE, UN PASSAGE (lot 29, 28/12/2026) : jeu.Affaire, jeu.Arrivee, jeu.DemandePassage (<see cref="Simples"/>), aux colonnes de leur table, au numero du jeu ou au suivant. L'affaire et
/// l'arrivee qu'une demande nomme sans que le jeu les ait posees entrent vides, comme son type ; le jeu qui les pose ensuite les complete. LE DEMANDEUR (EXPRIMER) est a la demande : jeu.Demande, ou jeu.DemandeurV2.
/// UNE PROCEDURE COLLECTIVE, ses evenements, ses etats et leurs listes de codes (lot 20, 29/12/2026) : LiensDuJeu.Procedures.cs.
/// UN JUGE, UN PARQUETIER, UN MANDATAIRE, et qui est nomme dans une procedure (lot 30, 30/12/2026) : LiensDuJeu.Organes.cs. UN CLIENT, son adresse, un payeur (lot 23) : LiensDuJeu.Clients.cs. UNE FACTURE, UN ENCAISSEMENT (lot 7) : LiensDuJeu.Factures.cs.
/// UNE LETTRE RECOMMANDEE (lot 24, 01/01/2027) : LiensDuJeu.Recommandes.cs. UNE COMMANDE WEB : LiensDuJeu.CommandesWeb.cs.
/// </summary>
internal static partial class LiensDuJeu
{
    private const string Suspendre = """
        DECLARE @s nvarchar(max) = N'';
        SELECT @s += N'ALTER TABLE ' + QUOTENAME(OBJECT_SCHEMA_NAME(object_id)) + N'.' + QUOTENAME(name) + N' NOCHECK CONSTRAINT ALL;' FROM sys.tables AS t
        WHERE SCHEMA_NAME(schema_id) IN (N'rcs', N'pcol', N'fac', N'edi') AND EXISTS (SELECT 1 FROM sys.foreign_keys AS k WHERE k.parent_object_id = t.object_id);
        EXEC (@s);
        """;

    private const string Inscrits = """
        IF OBJECT_ID(N'rcs.InscritMoral') IS NULL OR OBJECT_ID(N'jeu.InscritMoral') IS NOT NULL RETURN;
        IF SCHEMA_ID(N'jeu') IS NULL EXEC (N'CREATE SCHEMA jeu');
        EXEC (N'CREATE SEQUENCE jeu.Numero AS int START WITH -1 INCREMENT BY -1');
        SELECT TOP (0) v.* INTO jeu.InscritMoral FROM (SELECT 1 AS u) AS u LEFT JOIN rcs.InscritMoral AS v ON 1 = 0;
        SELECT TOP (0) v.* INTO jeu.InscritPhysique FROM (SELECT 1 AS u) AS u LEFT JOIN rcs.InscritPhysique AS v ON 1 = 0;
        SELECT TOP (0) v.IdInscrit, v.EstCapitalVariable, v.MontantCapital, v.MonnaieCapital, v.CapitalMinimum, v.CapitalMaximum, v.DateEffetCapital
            INTO jeu.Capital FROM (SELECT 1 AS u) AS u LEFT JOIN rcs.InscritMoral AS v ON 1 = 0;
        DECLARE @s nvarchar(max), @v sysname, @t sysname, @n sysname, @i nvarchar(max), @d nvarchar(max), @x nvarchar(max);
        DECLARE vues CURSOR LOCAL FAST_FORWARD FOR SELECT v, t, n FROM (VALUES (N'InscritMoral', N'DossierMorale', N'INSCRIT_PM'), (N'InscritPhysique', N'DossierPhysique', N'INSCRIT_PP')) AS l (v, t, n);
        OPEN vues;
        FETCH NEXT FROM vues INTO @v, @t, @n;
        WHILE @@FETCH_STATUS = 0
        BEGIN
            -- Les colonnes de la vue qui sont celles de l'identite, et celles du dossier (un NOT NULL non dit par le jeu vaut 0).
            SELECT @i = STRING_AGG(CAST(c.name AS nvarchar(max)), N', ') FROM sys.columns AS c WHERE c.object_id = OBJECT_ID(N'rcs.Identite') AND COL_LENGTH(N'jeu.' + @v, c.name) IS NOT NULL AND c.name NOT LIKE N'Id%';
            SELECT @d = STRING_AGG(CAST(c.name AS nvarchar(max)), N', '), @x = STRING_AGG(CAST(CASE WHEN c.is_nullable = 1 THEN N'l.' + c.name ELSE N'ISNULL(l.' + c.name + N', 0)' END AS nvarchar(max)), N', ')
            FROM sys.columns AS c WHERE c.object_id = OBJECT_ID(N'rcs.' + @t) AND COL_LENGTH(N'jeu.' + @v, c.name) IS NOT NULL AND c.name NOT IN (N'IdDossier', N'IdIdentite');
            SET @s = N'CREATE TRIGGER jeu.Poser' + @v + N' ON jeu.' + @v + N' AFTER INSERT AS
                SET NOCOUNT ON;
                IF NOT EXISTS (SELECT 1 FROM inserted) RETURN;
                IF EXISTS (SELECT 1 FROM inserted AS l WHERE NOT EXISTS (SELECT 1 FROM rcs.Dossier AS d WHERE d.Id = l.IdDossier)) THROW 51000, N''jeu.' + @v + N' : le dossier se pose avant son inscrit'', 1;
                DECLARE @p TABLE (IdDossier int, Identite int);
                INSERT INTO @p SELECT IdDossier, NEXT VALUE FOR jeu.Numero FROM inserted;
                SET IDENTITY_INSERT rcs.Identite ON;
                INSERT INTO rcs.Identite (Id, IdPersonne, EstCourante, ' + @i + N')
                SELECT p.Identite, i.IdPersonne, 0, l.' + REPLACE(@i, N', ', N', l.') + N' FROM inserted AS l JOIN @p AS p ON p.IdDossier = l.IdDossier
                JOIN rcs.Dossier AS d ON d.Id = l.IdDossier JOIN rcs.Identite AS i ON i.Id = d.IdIdentite;
                SET IDENTITY_INSERT rcs.Identite OFF;
                INSERT INTO rcs.' + @t + N' (IdDossier, IdIdentite, TableV2, IdV2, ' + @d + N')
                SELECT l.IdDossier, p.Identite, CASE WHEN l.IdInscrit IS NOT NULL THEN N''' + @n + N''' END, l.IdInscrit, ' + @x + N' FROM inserted AS l JOIN @p AS p ON p.IdDossier = l.IdDossier;';
            EXEC (@s);
            FETCH NEXT FROM vues INTO @v, @t, @n;
        END;
        EXEC (N'CREATE TRIGGER jeu.PoserCapital ON jeu.Capital AFTER INSERT AS
            SET NOCOUNT ON;
            UPDATE m SET EstCapitalVariable = ISNULL(l.EstCapitalVariable, 0), MontantCapital = l.MontantCapital, MonnaieCapital = l.MonnaieCapital, CapitalMinimum = l.CapitalMinimum,
                CapitalMaximum = l.CapitalMaximum, DateEffetCapital = l.DateEffetCapital
            FROM rcs.DossierMorale AS m JOIN inserted AS l ON l.IdInscrit = ISNULL(m.IdV2, m.IdDossier);
            IF @@ROWCOUNT <> (SELECT COUNT(*) FROM inserted) THROW 51000, N''jeu.Capital : un capital par societe deja posee'', 1;');
        SELECT TOP (0) v.* INTO jeu.NonInscrit FROM (SELECT 1 AS u) AS u LEFT JOIN rcs.NonInscrit AS v ON 1 = 0;
        SELECT @i = STRING_AGG(CAST(c.name AS nvarchar(max)), N', ') FROM sys.columns AS c WHERE c.object_id = OBJECT_ID(N'rcs.Identite') AND COL_LENGTH(N'jeu.NonInscrit', c.name) IS NOT NULL AND c.name NOT LIKE N'Id%';
        SET @s = N'CREATE TRIGGER jeu.PoserNonInscrit ON jeu.NonInscrit AFTER INSERT AS
            SET NOCOUNT ON;
            IF NOT EXISTS (SELECT 1 FROM inserted) RETURN;
            IF EXISTS (SELECT 1 FROM inserted AS l WHERE l.IdIdentite IS NOT NULL AND NOT EXISTS (SELECT 1 FROM rcs.Identite AS i WHERE i.Id = l.IdIdentite))
                THROW 51000, N''jeu.NonInscrit : son entreprise se pose avant lui'', 1;
            DECLARE @p TABLE (Id int, Numero int, Personne int);
            INSERT INTO @p SELECT l.Id, NEXT VALUE FOR jeu.Numero, i.IdPersonne FROM inserted AS l LEFT JOIN rcs.Identite AS i ON i.Id = l.IdIdentite;
            SET IDENTITY_INSERT rcs.Personne ON;
            INSERT INTO rcs.Personne (Id, Nature) SELECT p.Numero, CASE WHEN l.EstMorale = 1 THEN N''Morale'' ELSE N''Physique'' END FROM @p AS p JOIN inserted AS l ON l.Id = p.Id WHERE p.Personne IS NULL;
            SET IDENTITY_INSERT rcs.Personne OFF;
            SET IDENTITY_INSERT rcs.Identite ON;
            INSERT INTO rcs.Identite (Id, IdPersonne, EstCourante, TableV2, IdV2, IdAdresse, ' + @i + N')
            SELECT p.Numero, ISNULL(p.Personne, p.Numero), CASE WHEN p.Personne IS NULL THEN 1 ELSE 0 END, N''NON_INSCRIT'', l.Id, l.IdAdresse, l.' + REPLACE(@i, N', ', N', l.') + N' FROM inserted AS l JOIN @p AS p ON p.Id = l.Id;
            SET IDENTITY_INSERT rcs.Identite OFF;
            SET IDENTITY_INSERT rcs.Dossier ON;
            INSERT INTO rcs.Dossier (Id, Genre, IdIdentite, NumeroGestion, Siren, TypeRcs, MotifNonInscrit, EstPrincipal, DateRadiation, ModifieLe, CodeGreffe, TableV2, IdV2)
            SELECT p.Numero, N''NonInscrit'', ISNULL(l.IdIdentite, p.Numero), ISNULL(l.Numero, CONCAT(N''NI'', l.Id)), l.Siren, l.TypeRcs, l.MotifNonInscrit, l.EstPrincipal, l.DateRadiation, l.ModifieLe, l.CodeGreffe, N''NON_INSCRIT'', l.Id
            FROM inserted AS l JOIN @p AS p ON p.Id = l.Id;
            SET IDENTITY_INSERT rcs.Dossier OFF;
            INSERT INTO rcs.DossierMorale (IdDossier, IdIdentite, MontantCapital, MonnaieCapital, TableV2, IdV2)
            SELECT p.Numero, p.Numero, l.MontantCapital, l.MonnaieCapital, N''NON_INSCRIT'', l.Id FROM inserted AS l JOIN @p AS p ON p.Id = l.Id WHERE l.EstMorale = 1;
            INSERT INTO rcs.DossierPhysique (IdDossier, IdIdentite, TableV2, IdV2)
            SELECT p.Numero, p.Numero, N''NON_INSCRIT'', l.Id FROM inserted AS l JOIN @p AS p ON p.Id = l.Id WHERE ISNULL(l.EstMorale, 0) = 0;';
        EXEC (@s);
        DECLARE @y nvarchar(max), @c sysname, @j sysname;
        DECLARE roles CURSOR LOCAL FAST_FORWARD FOR SELECT v, j, t, n, c FROM (VALUES (N'DirigeantNomme', N'Dirigeant', N'Dirigeant', N'DIRIGEANT', N'IdIdentite'),
            (N'RepresentantNomme', N'Representant', N'RepresentantPermanent', N'REPRESENTANT_PM', N'IdIdentite'), (N'SituationNommee', N'Situation', N'SituationMatrimoniale', N'SITUATION_MATRIMO', N'IdIdentiteConjoint'),
            (N'BeneficiaireNomme', N'Beneficiaire', N'BeneficiaireEffectif', N'BENEFICIAIRE_EFFECTIF', N'IdIdentite'), (N'EntourageNomme', N'Entourage', N'Entourage', N'ENTOURAGE', N'IdIdentite'),
            (N'DemandeCasierNommee', N'DemandeCasier', N'DemandeCasier', N'CASIER_JUDICIAIRE', N'IdIdentite'), (N'InterdictionGererNommee', N'InterdictionGerer', N'InterdictionGerer', N'CASIER_JUDICIAIRE_FNIG', N'IdIdentite'),
            (N'InterdictionEntrepriseNommee', N'InterdictionEntreprise', N'InterdictionEntreprise', N'CASIER_JUDICIAIRE_FNIG_ENTREPRISE', N'IdIdentite'),
            (N'PartieSureteNommee', N'PartieSurete', N'PartieSurete', N'PARTIE_SURETE', N'IdIdentite'), (N'PartsNantiesNommees', N'PartsNanties', N'PartsNanties', N'PARTS_NANTIES', N'IdIdentite'),
            (N'ContratAppuiNomme', N'ContratAppui', N'ContratAppui', N'CONTRAT_APPUI', N'IdIdentiteResponsable')) AS l (v, j, t, n, c);
        OPEN roles;
        FETCH NEXT FROM roles INTO @v, @j, @t, @n, @c;
        WHILE @@FETCH_STATUS = 0
        BEGIN
            SET @s = N'SELECT TOP (0) v.*, CAST(NULL AS int) AS IdEntreprise INTO jeu.' + @j + N' FROM (SELECT 1 AS u) AS u LEFT JOIN rcs.' + @v + N' AS v ON 1 = 0;';
            EXEC (@s);
            -- Les colonnes de l'identite (le SIREN de la vue est celui qu'elle declare), et celles du role.
            SELECT @i = STRING_AGG(CAST(c.name AS nvarchar(max)), N', '), @x = STRING_AGG(CAST(N'l.' + CASE c.name WHEN N'SirenDeclare' THEN N'Siren' ELSE c.name END AS nvarchar(max)), N', ')
            FROM sys.columns AS c WHERE c.object_id = OBJECT_ID(N'rcs.Identite') AND COL_LENGTH(N'jeu.' + @j, CASE c.name WHEN N'SirenDeclare' THEN N'Siren' ELSE c.name END) IS NOT NULL AND c.name NOT LIKE N'Id%';
            SELECT @d = STRING_AGG(CAST(c.name AS nvarchar(max)), N', '), @y = STRING_AGG(CAST(CASE WHEN c.is_nullable = 1 THEN N'l.' + c.name ELSE N'ISNULL(l.' + c.name + N', 0)' END AS nvarchar(max)), N', ')
            FROM sys.columns AS c WHERE c.object_id = OBJECT_ID(N'rcs.' + @t) AND COL_LENGTH(N'jeu.' + @j, c.name) IS NOT NULL AND c.name <> @c;
            SET @s = N'CREATE TRIGGER jeu.Poser' + @j + N' ON jeu.' + @j + N' AFTER INSERT AS
                SET NOCOUNT ON;
                IF NOT EXISTS (SELECT 1 FROM inserted) RETURN;
                IF EXISTS (SELECT 1 FROM inserted AS l WHERE l.IdEntreprise IS NOT NULL AND NOT EXISTS (SELECT 1 FROM rcs.Identite AS e WHERE e.Id = l.IdEntreprise)) THROW 51000, N''jeu.' + @j + N' : son entreprise se pose avant elle'', 1;
                DECLARE @p TABLE (Id int, Numero int, Personne int);
                INSERT INTO @p SELECT l.Id, NEXT VALUE FOR jeu.Numero, e.IdPersonne FROM inserted AS l LEFT JOIN rcs.Identite AS e ON e.Id = l.IdEntreprise;
                SET IDENTITY_INSERT rcs.Personne ON;
                INSERT INTO rcs.Personne (Id, Nature, EstEntreprise) SELECT Numero, N''Physique'', 0 FROM @p WHERE Personne IS NULL;
                SET IDENTITY_INSERT rcs.Personne OFF;
                SET IDENTITY_INSERT rcs.Identite ON;
                INSERT INTO rcs.Identite (Id, IdPersonne, EstCourante, TableV2, IdV2, ' + @i + N') SELECT p.Numero, ISNULL(p.Personne, p.Numero), CASE WHEN p.Personne IS NULL THEN 1 ELSE 0 END, N''' + @n + N''', l.Id, ' + @x + N' FROM inserted AS l JOIN @p AS p ON p.Id = l.Id;
                SET IDENTITY_INSERT rcs.Identite OFF;
                SET IDENTITY_INSERT rcs.' + @t + N' ON;
                INSERT INTO rcs.' + @t + N' (' + @c + N', ' + @d + N') SELECT p.Numero, ' + @y + N' FROM inserted AS l JOIN @p AS p ON p.Id = l.Id;
                SET IDENTITY_INSERT rcs.' + @t + N' OFF;';
            EXEC (@s);
            FETCH NEXT FROM roles INTO @v, @j, @t, @n, @c;
        END;
        -- Qui exerce une fonction deja posee : seules les colonnes que le jeu dit changent.
        SELECT @i = STRING_AGG(CAST(N'i.' + c.name + N' = ISNULL(l.' + CASE c.name WHEN N'SirenDeclare' THEN N'Siren' ELSE c.name END + N', i.' + c.name + N')' AS nvarchar(max)), N', ')
        FROM sys.columns AS c WHERE c.object_id = OBJECT_ID(N'rcs.Identite') AND COL_LENGTH(N'jeu.Dirigeant', CASE c.name WHEN N'SirenDeclare' THEN N'Siren' ELSE c.name END) IS NOT NULL AND c.name NOT LIKE N'Id%';
        SELECT @d = STRING_AGG(CAST(N'g.' + c.name + N' = ISNULL(l.' + c.name + N', g.' + c.name + N')' AS nvarchar(max)), N', ')
        FROM sys.columns AS c WHERE c.object_id = OBJECT_ID(N'rcs.Dirigeant') AND COL_LENGTH(N'jeu.Dirigeant', c.name) IS NOT NULL AND c.name NOT IN (N'Id', N'IdIdentite', N'IdDossier');
        DECLARE natures CURSOR LOCAL FAST_FORWARD FOR SELECT j, n FROM (VALUES (N'DirigeantPhysique', N'Physique'), (N'DirigeantMoral', N'Morale')) AS l (j, n);
        OPEN natures;
        FETCH NEXT FROM natures INTO @j, @n;
        WHILE @@FETCH_STATUS = 0
        BEGIN
            SET @s = N'SELECT TOP (0) v.* INTO jeu.' + @j + N' FROM jeu.Dirigeant AS v;';
            EXEC (@s);
            SET @s = N'CREATE TRIGGER jeu.Poser' + @j + N' ON jeu.' + @j + N' AFTER INSERT AS
                SET NOCOUNT ON;
                IF EXISTS (SELECT 1 FROM inserted AS l WHERE NOT EXISTS (SELECT 1 FROM rcs.Dirigeant AS g WHERE g.Id = l.Id)) THROW 51000, N''jeu.' + @j + N' : la fonction (jeu.Dirigeant) se pose avant la personne'', 1;
                UPDATE i SET ' + @i + N' FROM rcs.Identite AS i JOIN rcs.Dirigeant AS g ON g.IdIdentite = i.Id JOIN inserted AS l ON l.Id = g.Id;
                UPDATE p SET Nature = N''' + @n + N''' FROM rcs.Personne AS p JOIN rcs.Identite AS i ON i.IdPersonne = p.Id JOIN rcs.Dirigeant AS g ON g.IdIdentite = i.Id JOIN inserted AS l ON l.Id = g.Id;
                UPDATE g SET ' + @d + N' FROM rcs.Dirigeant AS g JOIN inserted AS l ON l.Id = g.Id;';
            EXEC (@s);
            FETCH NEXT FROM natures INTO @j, @n;
        END;
        DECLARE lieux CURSOR LOCAL FAST_FORWARD FOR SELECT t FROM (VALUES (N'Etablissement'), (N'Activite')) AS l (t);
        OPEN lieux;
        FETCH NEXT FROM lieux INTO @t;
        WHILE @@FETCH_STATUS = 0
        BEGIN
            -- UNION ALL : la copie ne reprend pas la numerotation automatique de la table.
            SET @s = N'SELECT TOP (0) v.*, CAST(NULL AS int) AS IdNonInscrit FROM (SELECT 1 AS u) AS u LEFT JOIN rcs.' + @t + N' AS v ON 1 = 0';
            SET @s = N'SELECT * INTO jeu.' + @t + N' FROM (' + @s + N' UNION ALL ' + @s + N') AS t;';
            EXEC (@s);
            SELECT @d = STRING_AGG(CAST(c.name AS nvarchar(max)), N', '), @y = STRING_AGG(CAST(CASE
                WHEN c.name = N'IdDossier' THEN N'COALESCE(l.IdDossier, (SELECT n.Id FROM rcs.Dossier AS n WHERE n.NumeroNonInscrit = l.IdNonInscrit)' + CASE @t WHEN N'Activite' THEN N', (SELECT e.IdDossier FROM rcs.Etablissement AS e WHERE e.Id = l.IdEtablissement)' ELSE N'' END + N')'
                WHEN c.name = N'Niveau' THEN N'COALESCE(l.Niveau, CASE WHEN l.IdEtablissement IS NULL THEN N''Inscrit'' ELSE N''Etablissement'' END)'
                WHEN c.is_nullable = 1 OR c.name = N'Id' THEN N'l.' + c.name ELSE N'ISNULL(l.' + c.name + N', ' + ISNULL(k.definition, N'1') + N')' END AS nvarchar(max)), N', ')
            FROM sys.columns AS c LEFT JOIN sys.default_constraints AS k ON k.object_id = c.default_object_id WHERE c.object_id = OBJECT_ID(N'rcs.' + @t);
            SET @s = N'CREATE TRIGGER jeu.Poser' + @t + N' ON jeu.' + @t + N' AFTER INSERT AS
                SET NOCOUNT ON;
                IF NOT EXISTS (SELECT 1 FROM inserted) RETURN;
                SET IDENTITY_INSERT rcs.' + @t + N' ON;
                INSERT INTO rcs.' + @t + N' (' + @d + N') SELECT ' + @y + N' FROM inserted AS l;
                SET IDENTITY_INSERT rcs.' + @t + N' OFF;';
            EXEC (@s);
            FETCH NEXT FROM lieux INTO @t;
        END;
        """;

    /// <summary>Les tables d'une seule ligne par numero : leur nom V2, leur nom V3. Un jeu ecrit jeu.&lt;V3&gt; (sans SET IDENTITY_INSERT) ; un banc qui recopie RIG v2, jeu.&lt;V3&gt;V2, sous les noms de RIG v2.</summary>
    private static readonly (string V2, string V3)[] Simples = [("AFFAIRE", "Affaire"), ("ARRIVEE", "Arrivee"), ("LIGNE_RAPP_GENE", "DemandePassage"),
        ("EVENEMENT_ATTENDU", "Reclamation"), ("MOTIF_EVENEMENT", "ReclamationMotif"), ("EVENEMENT_ATTENDU_DETAIL", "ReclamationSuite"), ("CATEGORIE", "TypeDemande"), ("COMMANDE", "Commande")];

    /// <summary>jeu.&lt;table&gt; : une ligne sans numero prend le suivant, une ligne deja la est completee, une colonne obligatoire non dite vaut son DEFAULT, sinon 0 ou le 1er janvier 2026.</summary>
    private const string Simple = """
        IF OBJECT_ID(N'{1}.{0}') IS NULL OR OBJECT_ID(N'jeu.{0}') IS NOT NULL RETURN;
        IF SCHEMA_ID(N'jeu') IS NULL EXEC (N'CREATE SCHEMA jeu');
        DECLARE @v nvarchar(max), @d nvarchar(max), @x nvarchar(max), @u nvarchar(max), @s nvarchar(max);
        SELECT @v = STRING_AGG(CAST(CASE c.name WHEN N'Id' THEN N'v.Id + 0 AS Id' ELSE N'v.' + c.name END AS nvarchar(max)), N', ') WITHIN GROUP (ORDER BY c.column_id),
               @d = STRING_AGG(CAST(c.name AS nvarchar(max)), N', ') WITHIN GROUP (ORDER BY c.column_id),
               @x = STRING_AGG(CAST(n.Valeur AS nvarchar(max)), N', ') WITHIN GROUP (ORDER BY c.column_id),
               @u = STRING_AGG(CAST(CASE WHEN c.name <> N'Id' THEN c.name + N' = ' + n.Valeur END AS nvarchar(max)), N', ')
        FROM sys.columns AS c LEFT JOIN sys.default_constraints AS k ON k.object_id = c.default_object_id
        CROSS APPLY (SELECT CASE WHEN c.is_nullable = 1 AND TYPE_NAME(c.system_type_id) LIKE N'n%char' THEN N'NULLIF(l.' + c.name + N', N'''')' WHEN c.name LIKE N'IdCompte%' THEN N'ISNULL((SELECT MIN(k.Id) FROM soc.Compte AS k WHERE k.IdV2 = l.' + c.name + N'), ' + CASE WHEN N'{1}' = N'fac' THEN N'(SELECT k.Id FROM soc.Compte AS k WHERE k.Id = l.' + c.name + N')' ELSE N'l.' + c.name END + N')' WHEN c.is_nullable = 1 OR c.name = N'Id' THEN N'l.' + c.name
            ELSE N'ISNULL(l.' + c.name + N', ' + ISNULL(k.definition, CASE WHEN TYPE_NAME(c.system_type_id) LIKE N'date%' THEN N'''20260101''' WHEN N'{1}' = N'fac' AND TYPE_NAME(c.system_type_id) LIKE N'n%char' THEN N'N''''' ELSE N'0' END) + N')' END AS Valeur) AS n
        WHERE c.object_id = OBJECT_ID(N'{1}.{0}');
        SET @s = N'CREATE VIEW jeu.{0} AS SELECT ' + @v + N'/*enplus*/ FROM (SELECT 1 AS u) AS u LEFT JOIN {1}.{0} AS v ON 1 = 1 WHERE v.Id IS NOT NULL;';
        EXEC (@s);
        SET @s = N'CREATE TRIGGER jeu.Poser{0} ON jeu.{0} INSTEAD OF INSERT AS
            SET NOCOUNT ON; -- #l{0} : ce declencheur part aussi de celui de jeu.Demande, qui a deja son #l
            SELECT * INTO #l{0} FROM inserted;
            /*avant*/
            DECLARE @n int = (SELECT ISNULL(MAX(Id), 0) FROM {1}.{0});
            UPDATE #l{0} SET @n = Id = @n + 1 WHERE Id IS NULL;
            UPDATE t SET ' + @u + N' FROM {1}.{0} AS t JOIN #l{0} AS l ON l.Id = t.Id;
            DELETE l FROM #l{0} AS l WHERE EXISTS (SELECT 1 FROM {1}.{0} AS t WHERE t.Id = l.Id);
            SET IDENTITY_INSERT {1}.{0} ON;
            INSERT INTO {1}.{0} (' + @d + N') SELECT ' + @x + N' FROM #l{0} AS l;
            SET IDENTITY_INSERT {1}.{0} OFF;';
        EXEC (@s);
        """;

    private static string EcrireSimple(string schema, string table) => Simple.Replace("{0}", table, StringComparison.Ordinal).Replace("{1}", schema, StringComparison.Ordinal);

    /// <summary>Une demande, ses objets et ses liens : deux vues a ecrire (declencheurs INSTEAD OF), pour les jeux seuls. Le code du serveur, lui, ecrit les trois tables (DemandesRcs).</summary>
    private const string Demandes = """
        IF OBJECT_ID(N'rcs.DemandeLiee') IS NULL OR OBJECT_ID(N'jeu.Demande') IS NOT NULL RETURN;
        IF SCHEMA_ID(N'jeu') IS NULL EXEC (N'CREATE SCHEMA jeu');
        -- Les moyens d'arrivee de RIG_DEV (28/12/2026) : tout greffe les a, et un geste en pose un sans que le banc ait rien pose.
        IF OBJECT_ID(N'rcs.ModeArrivee') IS NOT NULL
            INSERT INTO rcs.ModeArrivee (Code) SELECT x.value FROM STRING_SPLIT(N'ACC AUT EDI FAX MAL PTT REC TAX', N' ') AS x WHERE NOT EXISTS (SELECT 1 FROM rcs.ModeArrivee AS m WHERE m.Code = x.value);
        DECLARE @o nvarchar(max), @v nvarchar(max), @d nvarchar(max), @x nvarchar(max), @u nvarchar(max), @s nvarchar(max);
        -- Une ligne par sorte d'objet : sa nature, son role, sa colonne dans la vue ; IdNonInscrit accepte le numero V2 du non-inscrit.
        SELECT @o = STRING_AGG(CAST(N'SELECT l.Id AS IdDemande, N''' + o.Nature + N''' AS Nature, N''' + o.Role + N''' AS Role, ' + o.Valeur + N' AS Valeur FROM #l AS l' AS nvarchar(max)), N' UNION ALL ')
        FROM (VALUES (N'Dossier', N'Principal', N'l.IdDossier'), (N'NonInscrit', N'Principal', N'ISNULL((SELECT n.Id FROM rcs.Dossier AS n WHERE n.NumeroNonInscrit = l.IdNonInscrit), l.IdNonInscrit)'),
            (N'Action', N'Principal', N'l.IdAction'), (N'Action', N'Secondaire', N'l.IdActionSecondaire'), (N'Surete', N'Principal', N'l.IdSurete'), (N'FormaliteSurete', N'Principal', N'l.IdFormaliteSurete'),
            (N'DemandeCasier', N'Principal', N'l.IdDemandeCasier'), (N'Entreprise', N'Principal', N'l.IdEntreprise'), (N'Demande', N'Principal', N'l.IdDemandeVisee')) AS o (Nature, Role, Valeur);
        -- La colonne de chaque nature, pour ecrire une valeur ou la relire.
        SELECT @d = STRING_AGG(CAST(c.name AS nvarchar(max)), N', '), @v = STRING_AGG(CAST(N'o.' + c.name AS nvarchar(max)), N', '),
               @x = STRING_AGG(CAST(N'CASE WHEN v.Nature IN (' + CASE c.name WHEN N'IdDossier' THEN N'N''Dossier'', N''NonInscrit''' WHEN N'IdIdentite' THEN N'N''Entreprise''' WHEN N'IdDemandeVisee' THEN N'N''Demande'''
                                          ELSE N'N''' + STUFF(c.name, 1, 2, N'') + N'''' END + N') THEN v.Valeur END' AS nvarchar(max)), N', ')
        FROM sys.columns AS c WHERE c.object_id = OBJECT_ID(N'rcs.DemandeObjet') AND c.name LIKE N'Id%' AND c.name NOT IN (N'Id', N'IdDemande', N'IdV2');
        SET @s = N'CREATE VIEW jeu.DemandeObjet AS SELECT o.Id AS IdObjet, o.IdDemande, o.Nature, o.Role, CAST(COALESCE(' + @v + N') AS varchar(12)) AS Valeur FROM (SELECT 1 AS u) AS u LEFT JOIN rcs.DemandeObjet AS o ON 1 = 1 WHERE o.Id IS NOT NULL;';
        EXEC (@s);
        SET @s = N'CREATE TRIGGER jeu.PoserDemandeObjet ON jeu.DemandeObjet INSTEAD OF INSERT AS
            SET NOCOUNT ON;
            INSERT INTO rcs.DemandeObjet (IdDemande, Nature, Role, ' + @d + N') SELECT v.IdDemande, v.Nature, ISNULL(v.Role, N''Principal''), ' + @x + N' FROM inserted AS v;';
        EXEC (@s);
        -- « + 0 » : une copie en bloc (SqlBulkCopy) refuse une vue dont une colonne est un IDENTITY.
        SELECT @s = STRING_AGG(CAST(CASE c.name WHEN N'Id' THEN N'v.Id + 0 AS Id' ELSE N'v.' + c.name END AS nvarchar(max)), N', ') WITHIN GROUP (ORDER BY c.column_id) FROM sys.columns AS c WHERE c.object_id = OBJECT_ID(N'rcs.DemandeLiee');
        SET @s = N'CREATE VIEW jeu.Demande AS SELECT ' + @s + N' FROM (SELECT 1 AS u) AS u LEFT JOIN rcs.DemandeLiee AS v ON 1 = 1 WHERE v.Id IS NOT NULL;';
        EXEC (@s);
        SELECT @d = STRING_AGG(CAST(c.name AS nvarchar(max)), N', '), @x = STRING_AGG(CAST(CASE WHEN c.is_nullable = 1 OR c.name = N'Id' THEN N'l.' + c.name ELSE N'ISNULL(l.' + c.name + N', ' + CASE WHEN TYPE_NAME(c.system_type_id) LIKE N'date%' THEN N'''20260101''' WHEN c.name = N'Etat' THEN N'''Q''' ELSE N'0' END + N')' END AS nvarchar(max)), N', '),
               @u = STRING_AGG(CAST(CASE WHEN c.name <> N'Id' THEN c.name + N' = l.' + c.name END AS nvarchar(max)), N', ')
        FROM sys.columns AS c WHERE c.object_id = OBJECT_ID(N'rcs.Demande') AND COL_LENGTH(N'rcs.DemandeLiee', c.name) IS NOT NULL;
        SET @o = N'
            DECLARE @o TABLE (IdDemande int, Nature nvarchar(16), Role nvarchar(10), Valeur int);
            INSERT INTO @o ' + @o + N';
            DELETE o FROM rcs.DemandeObjet AS o JOIN @o AS v ON v.IdDemande = o.IdDemande AND v.Nature = o.Nature AND v.Role = o.Role;
            INSERT INTO jeu.DemandeObjet (IdDemande, Nature, Role, Valeur) SELECT IdDemande, Nature, Role, Valeur FROM @o WHERE Valeur IS NOT NULL;
            DELETE k FROM rcs.LienDemande AS k JOIN #l AS l ON l.Id = k.IdDemande;
            INSERT INTO rcs.LienDemande (IdDemande, IdDemandeOrigine, Nature) SELECT l.Id, l.IdDemandeMere, N''Fille'' FROM #l AS l WHERE l.IdDemandeMere IS NOT NULL
            UNION ALL SELECT l.Id, l.IdDemandeBloquante, N''Bloquante'' FROM #l AS l WHERE l.IdDemandeBloquante IS NOT NULL;';
        DECLARE @a nvarchar(max) = N'
            INSERT INTO jeu.Affaire (Id) SELECT DISTINCT l.IdAffaire FROM #l AS l WHERE l.IdAffaire IS NOT NULL AND NOT EXISTS (SELECT 1 FROM rcs.Affaire AS a WHERE a.Id = l.IdAffaire);
            INSERT INTO jeu.Arrivee (Id) SELECT DISTINCT l.IdArrivee FROM #l AS l WHERE l.IdArrivee IS NOT NULL AND NOT EXISTS (SELECT 1 FROM rcs.Arrivee AS a WHERE a.Id = l.IdArrivee);
            INSERT INTO jeu.TypeDemande (Id, Reference, LibelleEcran) SELECT DISTINCT l.IdTypeDemande, N'''', N'''' FROM #l AS l WHERE l.IdTypeDemande IS NOT NULL AND NOT EXISTS (SELECT 1 FROM rcs.TypeDemande AS a WHERE a.Id = l.IdTypeDemande);';
        SET @s = N'CREATE TRIGGER jeu.PoserDemande ON jeu.Demande INSTEAD OF INSERT AS
            SET NOCOUNT ON;
            SELECT * INTO #l FROM inserted;' + @a + N'
            -- Sans numero : le suivant de la table.
            DECLARE @n int = (SELECT ISNULL(MAX(Id), 0) FROM rcs.Demande);
            UPDATE #l SET @n = Id = @n + 1 WHERE Id IS NULL;
            SET IDENTITY_INSERT rcs.Demande ON;
            INSERT INTO rcs.Demande (' + @d + N') SELECT ' + @x + N' FROM #l AS l;
            SET IDENTITY_INSERT rcs.Demande OFF;' + @o;
        EXEC (@s);
        SET @s = N'CREATE TRIGGER jeu.CorrigerDemande ON jeu.Demande INSTEAD OF UPDATE AS
            SET NOCOUNT ON;
            SELECT * INTO #l FROM inserted;' + @a + N'
            UPDATE d SET ' + @u + N' FROM rcs.Demande AS d JOIN #l AS l ON l.Id = d.Id;' + @o;
        EXEC (@s);
        """;

    private const string Codes = """
        DECLARE @s nvarchar(max) = N'';
        SELECT @s += N'INSERT INTO ' + v.Visee + N' (Code' + CASE WHEN COL_LENGTH(v.Visee, N'EstActif') IS NULL THEN N'' ELSE N', EstActif' END + CASE v.SansLibelle WHEN 0 THEN N', Libelle' ELSE N'' END + N') SELECT DISTINCT x.' + v.Colonne +
                     CASE WHEN COL_LENGTH(v.Visee, N'EstActif') IS NULL THEN N'' ELSE N', 0' END + CASE v.SansLibelle WHEN 0 THEN N', x.' + v.Colonne ELSE N'' END + N' FROM ' + v.Fille + N' AS x WHERE x.' + v.Colonne +
                     N' IS NOT NULL AND NOT EXISTS (SELECT 1 FROM ' + v.Visee + N' AS c WHERE c.Code = x.' + v.Colonne + N');'
        FROM (SELECT OBJECT_SCHEMA_NAME(k.referenced_object_id) + N'.' + OBJECT_NAME(k.referenced_object_id) AS Visee,
                     OBJECT_SCHEMA_NAME(k.parent_object_id) + N'.' + OBJECT_NAME(k.parent_object_id) AS Fille, COL_NAME(k.parent_object_id, k.parent_column_id) AS Colonne,
                     COLUMNPROPERTY(k.referenced_object_id, N'Libelle', 'AllowsNull') AS SansLibelle
              FROM sys.foreign_key_columns AS k
              WHERE OBJECT_SCHEMA_NAME(k.parent_object_id) IN (N'rcs', N'pcol', N'fac', N'edi') AND OBJECT_SCHEMA_NAME(k.referenced_object_id) IN (N'rcs', N'ref', N'pcol', N'fac', N'edi') AND COL_NAME(k.referenced_object_id, k.referenced_column_id) = N'Code'
                AND NOT EXISTS (SELECT 1 FROM sys.foreign_key_columns AS a WHERE a.constraint_object_id = k.constraint_object_id AND a.constraint_column_id > 1)) AS v;
        EXEC (@s);
        -- Un type d'annonce se nomme par son support et son code : la cle a deux colonnes, la boucle ci-dessus ne le voit pas.
        IF OBJECT_ID(N'edi.TypeAnnonce') IS NOT NULL EXEC (N'INSERT INTO edi.TypeAnnonce (Support, Code, Libelle, EstActif) SELECT DISTINCT x.Support, x.TypeAnnonce, x.TypeAnnonce, 0 FROM edi.Annonce AS x
            WHERE x.TypeAnnonce IS NOT NULL AND NOT EXISTS (SELECT 1 FROM edi.TypeAnnonce AS c WHERE c.Support = x.Support AND c.Code = x.TypeAnnonce);');
        SET @s = N'';
        SELECT @s += N'INSERT INTO ' + n.Liste + N' (Code' + CASE WHEN COL_LENGTH(n.Liste, N'EstActif') IS NULL THEN N'' ELSE N', EstActif' END + CASE n.SansLibelle WHEN 0 THEN N', Libelle' ELSE N'' END + N') SELECT x.value' +
                     CASE WHEN COL_LENGTH(n.Liste, N'EstActif') IS NULL THEN N'' ELSE N', 0' END + CASE n.SansLibelle WHEN 0 THEN N', x.value' ELSE N'' END + N' FROM STRING_SPLIT(N''' + l.Lus + N''', N'' '') AS x ' +
                     N'WHERE NOT EXISTS (SELECT 1 FROM ' + n.Liste + N' AS c WHERE c.Code = x.value);'
        FROM (VALUES
            (N'ref.TypeAdresse', N'SPM EPM EC EPP ESM APA APS HRM HRP NQ NQS ASM AEPM AEC AEPP AESM AAPA AAPS AHRM AHRP'), (N'EtatEtablissement', N'C F L M O R S T X Y'),
            (N'CategorieEtablissement', N'EP ES PEF S SEP'), (N'DestinationEtablissement', N'A F S SI V'), (N'TypeOrigineFonds', N'A AFA AP C LG'), (N'ModeExploitation', N'D LG'), (N'RoleEntourage', N'ASU'), (N'TypeReclamation', N'RINFO PDCA EIMQPIE RATT JURECLAM RETOURNER'),
            (N'TypeInscriptionRegistre', N'B C I M N R S'), (N'TypeExercice', N'1 2 3 4 5'), (N'TypeCommande', N'AN CB CNF CNO CNRAC CNRCS D DAS DCA DCAN DJCOPIE DJEXPE F G HF HISTO IN JF K KBIS L LDAS NJA NP PECN PNOM PT PV Q R SCZ SF SM SP SS U W WA X'), (N'MotifImmatriculation', N'1 2 3 4 5 6 C E F L N T'), (N'CategorieDepot', N'A B P'),
            (N'TypeActe', N'BILA BILAS CONFI RESUL SIMPL AVIS BANQ BEN DAP DAPCPT DCEIRLAG DCEIRLRM DIV EXP LSOU PV RIMPO STC STE STMJ ACTE AGE AGO BILA1 CONC DASU FICHE ORD ORDP'),
            (N'TypeEvenementRegistre', N'9999 APAF ASSO BEF BEN BENH BENM CAC CAPI CCREB CES CES40 CESM CLOT DAP DBEN DCA DCACO DECES DENO DISS DIV DOMID DSTE EXER ICRE INSAI IRCRE ISCRB ITRCB MBE MOF NACO NANT NANTD OETSC PEEXE PEXE PFUS PFUTR PSCIS PTRAT RADIA RCAP RIMPO ROSS SEPR TEPMH TEPPM TSSEP TUPA AACT CONS CPAR DELAI DURE IEPCB ISACB ISLGB MACTM OETSA OETSL ORDRE PERT RLUNI UNIRL'),
            (N'TypeMention', N'AAAAC ADM AIRM APAF ASCS ASCS2 ASNC ASSO BEF CAC CAPI CCREB CES40 CESM COP DAP DECES DENO DISS DIV DOMID DSTE DUREE EXER ICRE INSAI IRCRE ISCRB ITRCB JAL MBE OETSC PEEXE RAD ROSS SEPR TEPPM TSSEP TUPA AACT CONS DURE IEPCB ISACB ISLGB MACTM OETSA OETSL PERT RLUNI UNIRL'),
            (N'TypeLiasse', N'AC0 AC2 AC4 BE C1 C2 C3 C4 C5 C6 G0 G3 M0 M2 M3 M3A M3B M3RL M4 N O P0 P0Aut P0Mic P0pl P2 P2Aut P2pl P4 P4Aut P4pl RMic'),
            (N'edi.CategorieAnnonce', N'CGAEC CPMAU CPMI CPMSA CPP CPPAU DCA DCACO IACHA ICREA IDEUR IPMAP IPMAU IPMLG IPMT IPPAP IPPAU IPPCJ IPPDI IPPLG IPPRL IPPT MODIF RADPM RADPP VAAU VAAUM VAAUP VACTI VPMA VPMAC VPMAP VPMAS VPMLG VPMPS VPPAC VPPAP VPPAS VPPDO VPPLG VPPPA')) AS l (Nom, Lus)
            CROSS APPLY (SELECT CASE WHEN l.Nom LIKE N'%.%' THEN l.Nom ELSE N'rcs.' + l.Nom END) AS nom (Liste) CROSS APPLY (SELECT nom.Liste, COLUMNPROPERTY(OBJECT_ID(nom.Liste), N'Libelle', 'AllowsNull')) AS n (Liste, SansLibelle)
        WHERE OBJECT_ID(n.Liste) IS NOT NULL;
        EXEC (@s);

        """;

    private const string Clefs = """
        SET @s = N'';
        SELECT @s += N'/*essai*/ALTER TABLE ' + QUOTENAME(OBJECT_SCHEMA_NAME(k.parent_object_id)) + N'.' + QUOTENAME(OBJECT_NAME(k.parent_object_id)) + N' WITH CHECK CHECK CONSTRAINT ' + QUOTENAME(k.name) + N';/*fin*/'
        FROM sys.foreign_keys AS k WHERE OBJECT_SCHEMA_NAME(k.parent_object_id) IN (N'rcs', N'pcol', N'fac', N'edi');
        -- Les regles de valeur (CHECK) aussi : une ligne du jeu peut les ignorer, ce qu'un geste ecrit ensuite, non.
        SELECT @s += N'ALTER TABLE ' + OBJECT_SCHEMA_NAME(k.parent_object_id) + N'.' + QUOTENAME(OBJECT_NAME(k.parent_object_id)) + N' WITH NOCHECK CHECK CONSTRAINT ' + QUOTENAME(k.name) + N';'
        FROM sys.check_constraints AS k WHERE OBJECT_SCHEMA_NAME(k.parent_object_id) IN (N'rcs', N'pcol', N'fac', N'edi');
        EXEC (@s);
        """;

    /// <summary>Joue <paramref name="jeu"/>, un pas d'un jeu pose en plusieurs fois ; ses cles ne sont suspendues que si <paramref name="sql"/> pose des lignes du
    /// registre. Une cle qu'une ligne contredit encore attend le pas suivant (le depot d'une action, pose apres elle) ; <see cref="RetablirAsync"/>, a la fin, exige tout.</summary>
    public static async Task PoserAsync(string connexion, string sql, Func<Task> jeu)
    {
        if (!sql.Contains("INSERT INTO rcs.", StringComparison.Ordinal) && !sql.Contains("INSERT INTO jeu.", StringComparison.Ordinal)) { await jeu(); return; }
        await SuspendreAsync(connexion);
        await jeu();
        await ExecuterAsync(connexion, PiecesNommees + Codes + Clefs.Replace("/*essai*/", "BEGIN TRY ", StringComparison.Ordinal).Replace("/*fin*/", " END TRY BEGIN CATCH END CATCH;", StringComparison.Ordinal));
    }

    /// <summary>Joue <paramref name="jeu"/> sur cette base, les cles du schema rcs suspendues, puis retablies et verifiees.</summary>
    public static async Task PoserAsync(string connexion, Func<Task> jeu)
    {
        await SuspendreAsync(connexion);
        await jeu();
        await RetablirAsync(connexion);
    }

    /// <summary>Les cles suspendues, pour plusieurs jeux de suite ; <see cref="RetablirAsync"/> les remet, et verifie.</summary>
    public static async Task SuspendreAsync(string connexion)
    {
        await ExecuterAsync(connexion, Suspendre);
        await ExecuterAsync(connexion, Inscrits);
        await DemandesAsync(connexion);
    }

    /// <summary>jeu.Demande et jeu.DemandeObjet seules, cles en place : pour un banc qui ne pose que des demandes.</summary>
    public static async Task DemandesAsync(string connexion)
    {
        foreach (var (_, table) in Simples) await ExecuterAsync(connexion, EcrireSimple("rcs", table));
        await ExecuterAsync(connexion, Demandes);
        foreach (var ordre in DemandesSousNomsV2().Concat(Simples.SelectMany(t => SousNomsV2("rcs", t))).Concat(ProceduresSousNomsV2()).Concat(LesClients)
            .Concat(LesPieces.Select(p => VueDeLaPiece(p.V3))).Concat(PiecesDeV2.SelectMany(p => SousNomsV2("fac", p))).Concat(RecommandesSousNomsV2()).Concat(EditionsSousNomsV2()).Concat(DemandesEditionSousNomsV2()).Concat(AvisSousNomsV2()).Concat(CommandesWebSousNomsV2()).Concat(MaquettesSousNomsV2()).Concat(DepotsSousNomsV2())) await ExecuterAsync(connexion, ordre);
    }

    /// <summary>Pour un extrait de RIG_DEV : <see cref="DemandesAsync"/>, les cles des demandes suspendues (l'extrait n'a pas tout ce qu'une demande nomme).</summary>
    public static async Task DemandesDUnExtraitAsync(string connexion)
    {
        await ExecuterAsync(connexion, Inscrits);   // un extrait pose aussi ses non-inscrits (jeu.NonInscrit)
        await DemandesAsync(connexion);
        await ExecuterAsync(connexion, string.Concat(new[] { "Demande", "DemandeObjet", "LienDemande" }.Concat(Simples.Select(s => s.V3)).Select(t => $"ALTER TABLE rcs.{t} NOCHECK CONSTRAINT ALL;")
            .Concat(DesProcedures.Select(Ecrite).Append("pcol.Representation").Concat(LesPieces.Select(p => $"fac.{p.V3}")).Concat(Recues.Select(r => $"edi.{r.Table}")).Concat(LesDemandesEdition.Select(e => $"{e.Schema}.{e.V3}")).Concat(TablesDesDepots).Distinct().Select(t => $"IF OBJECT_ID(N'{t}') IS NOT NULL ALTER TABLE {t} NOCHECK CONSTRAINT ALL;"))));
    }

    /// <summary>Ou un banc pose une table V2 qui n'existe plus : les demandes, leurs objets et les tables <see cref="Simples"/> vont dans leur vue (jeu.DemandeV2, jeu.AffaireV2...) ; toute autre reste elle-meme.</summary>
    public static string CibleDe(string table) => Vues.FirstOrDefault(v => string.Equals(v.V2, table, StringComparison.OrdinalIgnoreCase)).Vue ?? table;

    private static (string V2, string Vue)[]? _vues;

    // Dite a l'usage, pas au chargement : les listes qu'elle lit sont dans les autres fichiers de la classe, charges dans un ordre que C# ne fixe pas.
    private static (string V2, string Vue)[] Vues => _vues ??=
        [("v2.DEMANDE", "jeu.DemandeV2"), ("v2.DOSSIER_DEMANDE", "jeu.DossierDemandeV2"), ("v2.EXPRIMER", "jeu.DemandeurV2"), .. Simples.Concat(PiecesDeV2).Select(s => ($"v2.{s.V2}", $"jeu.{s.V3}V2")),
            .. DesProcedures.Select(t => ($"v2.{t.V2}", $"jeu.{Nom(t)}V2")), ("v2.CREANCIER_PC", "jeu.CreancierV2"), .. LesRecommandes, .. LesEditions, .. LesAvis, .. LesRecues, .. LesNotifications, .. LesMaquettes, .. LesDepots, ("v2.COMMANDE_WEB", "jeu.CommandeWebV2")];

    /// <summary>Une vue pose le numero que la ligne dit : SET IDENTITY_INSERT n'y a pas cours.</summary>
    private static readonly System.Text.RegularExpressions.Regex SansNumeroImpose = new(@"SET IDENTITY_INSERT (v2\.\w+) (?:ON|OFF);");

    /// <summary>Une requete ecrite pour RIG v2 et rejouee sur la base V3 (« v2. » devant ses tables) : elle lit ces tables dans leur vue.</summary>
    public static string SurLesVues(string sql) => Vues.Aggregate(SansNumeroImpose.Replace(sql, m => CibleDe(m.Groups[1].Value) == m.Groups[1].Value ? m.Value : ""), (s, v) => System.Text.RegularExpressions.Regex.Replace(s, System.Text.RegularExpressions.Regex.Escape(v.V2) + @"\b", v.Vue));

    /// <summary>
    /// LES DEMANDES SOUS LES NOMS DE RIG v2, pour un banc qui recopie des lignes de RIG_DEV ou compare la V3 a RIG v2 colonne par colonne : jeu.DemandeV2 (DMND_*) et
    /// jeu.DossierDemandeV2 (DSSDM_*), a lire comme a ecrire. Les noms viennent de la carte de l'import (ModeleNeuf) ; l'agent est son numero V2, « autre » n'est repris
    /// que s'il est un non-inscrit. Corriger une ligne ne touche que ses propres colonnes : un lien se corrige dans jeu.Demande.
    /// </summary>
    private static IEnumerable<string> DemandesSousNomsV2()
    {
        CarteTable d = ModeleNeuf.DeV2("DEMANDE")!, o = ModeleNeuf.DeV2("DOSSIER_DEMANDE")!;
        string[] liens = ["DMND_ID_DSRCS", "DMND_ID_ACTRC", "DMND_ID_ACTION_2", "DMND_ID_INSCR", "DMND_ID_FMEDT", "DMND_ID_DMND_MERE", "DMND_ID_DMND_INHIBITRICE"];
        const string compte = "(SELECT MIN(c.Id) FROM soc.Compte AS c WHERE c.IdV2 = i.DMND_ID_UTLST)";
        yield return $"""
            IF OBJECT_ID(N'jeu.Demande') IS NOT NULL AND OBJECT_ID(N'jeu.DemandeV2') IS NULL EXEC (N'{Echappe($"""
                CREATE VIEW jeu.DemandeV2 AS SELECT {SansIdentite(d)}, CAST(NULL AS bit) AS DMND_FOCUS, CAST(NULL AS varchar(3)) AS DMND_ETAT_PROSS, CAST(NULL AS int) AS DMND_ID_ADRBS,
                    CAST(NULL AS varchar(10)) AS DMND_CODE_PARTENAIRE
                FROM (SELECT 1 AS u) AS u LEFT JOIN rcs.DemandeLiee AS f ON 1 = 1 WHERE f.Id IS NOT NULL
                """)}');
            IF OBJECT_ID(N'jeu.DemandeObjet') IS NOT NULL AND OBJECT_ID(N'jeu.DossierDemandeV2') IS NULL EXEC (N'{Echappe($"""
                CREATE VIEW jeu.DossierDemandeV2 AS SELECT {SansIdentite(o)} FROM (SELECT 1 AS u) AS u LEFT JOIN rcs.DemandeObjet AS f ON {o.FiltreSur("f")} WHERE f.Id IS NOT NULL
                """)}');
            """;
        yield return Declencheur("PoserDemandeV2", "DemandeV2", "INSERT", $"""
            INSERT INTO jeu.Demande ({string.Join(", ", d.Colonnes.Select(c => c.V3))}, IdCompte, IdNonInscrit)
            SELECT {string.Join(", ", d.Colonnes.Select(c => "i." + c.V2))}, {compte},
                CASE WHEN EXISTS (SELECT 1 FROM rcs.Dossier AS n WHERE n.NumeroNonInscrit = i.DMND_ID_AUTRE AND n.NumeroGestion = i.DMND_NUM_INDICATIF) THEN i.DMND_ID_AUTRE END
            FROM inserted AS i;
            """);
        yield return Declencheur("CorrigerDemandeV2", "DemandeV2", "UPDATE", $"""
            UPDATE d SET {string.Join(", ", d.Colonnes.Where(c => c.V3 != "Id" && !liens.Contains(c.V2)).Select(c => $"{c.V3} = i.{c.V2}"))}, IdCompte = {compte} FROM rcs.Demande AS d JOIN inserted AS i ON i.DMND_ID_DMND = d.Id;
            """);
        yield return Declencheur("RetirerDemandeV2", "DemandeV2", "DELETE", """
            DELETE FROM rcs.LienDemande WHERE IdDemande IN (SELECT DMND_ID_DMND FROM deleted) OR IdDemandeOrigine IN (SELECT DMND_ID_DMND FROM deleted);
            DELETE FROM rcs.Demande WHERE Id IN (SELECT DMND_ID_DMND FROM deleted);
            """);
        yield return Declencheur("PoserDossierDemandeV2", "DossierDemandeV2", "INSERT", $"""
            INSERT INTO jeu.DemandeObjet (IdDemande, Nature, Valeur) SELECT v.IdDemande, v.Nature, v.Valeur
            FROM (SELECT i.DSSDM_ID_DMND AS IdDemande, CASE RTRIM(i.DSSDM_CODE_SEQUENCEUR) {string.Join(" ", ReglesDemandes.CodesDesObjets.Select(c => $"WHEN '{c.Code}' THEN '{c.Nature}'"))} END AS Nature, i.DSSDM_VALEUR_SEQUENCEUR AS Valeur FROM inserted AS i) AS v
            WHERE v.Nature IS NOT NULL AND NOT EXISTS (SELECT 1 FROM rcs.DemandeObjet AS x WHERE x.IdDemande = v.IdDemande AND x.Nature = v.Nature AND x.Role = 'Principal');
            """);
        // Le demandeur : une ligne d'EXPRIMER est sur sa demande. Son nom et son adresse ne sont pas repris : ils se lisent NULL.
        yield return """
            IF COL_LENGTH(N'rcs.Demande', N'IdClient') IS NOT NULL AND OBJECT_ID(N'jeu.DemandeurV2') IS NULL EXEC (N'
                CREATE VIEW jeu.DemandeurV2 AS SELECT f.Id + 0 AS X_EXPRM_ID_DMND, f.IdClient AS X_EXPRM_ID_CLIEN, f.ReferenceClient AS X_EXPRM_REFERENCES, f.AttentionClient AS X_EXPRM_ALATTENTION, CAST(NULL AS varchar(255)) AS X_EXPRM_DESIGNATION,
                    CAST(NULL AS varchar(35)) AS X_EXPRM_LOCALITE_POSTALE, CAST(NULL AS varchar(15)) AS X_EXPRM_CATEGORIE_CLIENT, CAST(NULL AS varchar(1)) AS X_EXPRM_TYPE_ADRESSE
                FROM (SELECT 1 AS u) AS u LEFT JOIN rcs.Demande AS f ON 1 = 1 WHERE f.IdClient IS NOT NULL');
            """;
        yield return Declencheur("PoserDemandeurV2", "DemandeurV2", "INSERT", """
            IF EXISTS (SELECT 1 FROM inserted AS i WHERE NOT EXISTS (SELECT 1 FROM rcs.Demande AS d WHERE d.Id = i.X_EXPRM_ID_DMND)) THROW 51000, N'jeu.DemandeurV2 : la demande se pose avant son demandeur', 1;
            UPDATE d SET IdClient = i.X_EXPRM_ID_CLIEN, ReferenceClient = NULLIF(i.X_EXPRM_REFERENCES, ''), AttentionClient = NULLIF(i.X_EXPRM_ALATTENTION, '') FROM rcs.Demande AS d JOIN inserted AS i ON i.X_EXPRM_ID_DMND = d.Id;
            """);
        yield return Declencheur("RetirerDemandeurV2", "DemandeurV2", "DELETE", "UPDATE rcs.Demande SET IdClient = NULL, ReferenceClient = NULL, AttentionClient = NULL WHERE Id IN (SELECT X_EXPRM_ID_DMND FROM deleted);");
    }

    /// <summary>Une table <see cref="Simples"/> sous ses noms de RIG v2, a lire comme a ecrire : les noms viennent de la carte de l'import, un agent (IdCompte...) est son numero V2.</summary>
    private static IEnumerable<string> SousNomsV2(string schema, (string V2, string V3) table)
    {
        var (t, vue) = (ModeleNeuf.DeV2(table.V2)!, table.V3 + "V2");
        var (cle, cleV3) = t.Colonnes.First(c => c.V3 is "Id" or "NumeroFacture");
        // Une commande vise un dossier du registre ou celui d'un non-inscrit : une seule colonne, au numero du dossier.
        string Ecrite((string V2, string V3) c) => c.V2 == "CMMDE_ID_DSRCS" ? "ISNULL(i.CMMDE_ID_DSRCS, (SELECT n.Id FROM rcs.Dossier AS n WHERE n.NumeroNonInscrit = i.CMMDE_ID_NINSC))" : c.V3.StartsWith("IdCompte", StringComparison.Ordinal) ? $"(SELECT MIN(c.Id) FROM soc.Compte AS c WHERE c.IdV2 = i.{c.V2})" : $"i.{c.V2}";
        yield return $"IF OBJECT_ID(N'jeu.{table.V3}') IS NOT NULL AND OBJECT_ID(N'jeu.{vue}') IS NULL EXEC (N'{Echappe($"CREATE VIEW jeu.{vue} AS SELECT {SansIdentite(t)} FROM (SELECT 1 AS u) AS u LEFT JOIN {schema}.{table.V3} AS f ON 1 = 1 WHERE f.Id IS NOT NULL")}');";
        yield return Declencheur("Poser" + vue, vue, "INSERT", $"INSERT INTO jeu.{table.V3} ({string.Join(", ", t.Colonnes.Select(c => c.V3))}) SELECT {string.Join(", ", t.Colonnes.Select(Ecrite))} FROM inserted AS i;");
        yield return Declencheur("Corriger" + vue, vue, "UPDATE", $"UPDATE d SET {string.Join(", ", t.Colonnes.Where(c => c.V3 != cleV3).Select(c => $"{c.V3} = {Ecrite(c)}"))} FROM {schema}.{table.V3} AS d JOIN inserted AS i ON i.{cle} = d.{cleV3};");
        yield return Declencheur("Retirer" + vue, vue, "DELETE", $"DELETE FROM {schema}.{table.V3} WHERE {cleV3} IN (SELECT {cle} FROM deleted);");
    }

    // Une copie en bloc (SqlBulkCopy) refuse une vue dont une colonne est un IDENTITY : « + 0 » n'en est plus un.
    private static string SansIdentite(CarteTable t) => t.ColonnesSousNomsV2("f").Replace("f.Id AS ", "f.Id + 0 AS ", StringComparison.Ordinal);
    private static string Echappe(string sql) => sql.Replace("'", "''", StringComparison.Ordinal);
    private static string Declencheur(string nom, string vue, string geste, string corps)
        => $"IF OBJECT_ID(N'jeu.{vue}') IS NOT NULL AND OBJECT_ID(N'jeu.{nom}') IS NULL EXEC (N'CREATE TRIGGER jeu.{nom} ON jeu.{vue} INSTEAD OF {geste} AS SET NOCOUNT ON; {Echappe(corps)}');";

    /// <summary>Les codes manquants ajoutes a leur liste, les cles remises et chaque ligne relue : une SqlException nomme la cle qu'une ligne contredit.</summary>
    public static Task RetablirAsync(string connexion) => ExecuterAsync(connexion, PiecesNommees + Codes + Clefs);

    private static async Task ExecuterAsync(string connexion, string sql)
    {
        await using var cn = new SqlConnection(connexion);
        await cn.OpenAsync();
        await using var cmd = new SqlCommand(sql, cn) { CommandTimeout = 0 };
        await cmd.ExecuteNonQueryAsync();
    }
}
