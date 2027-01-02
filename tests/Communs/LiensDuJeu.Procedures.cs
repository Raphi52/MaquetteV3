using RigV3.Serveur.Import;

namespace RigV3.Bancs;

/// <summary>
/// LES PROCEDURES COLLECTIVES D'UN JEU (lot 20 du plan-ed72ac5b, 29/12/2026) : chaque table des cartes Import.Procedures (une procedure, un evenement, un etat, une liste de codes) se pose, se corrige
/// et se relit sous ses noms de RIG v2 dans jeu.&lt;table V3&gt;V2 : jeu.ProcedureCollectiveV2 (PRCLL_*), jeu.EvenementV2 (EVNPR_*), jeu.TypeEvenementV2 (R_CODEEVEPRO_*)... Un jeu y ecrit ce qu'il
/// ecrivait dans la table V2 (sans SET IDENTITY_INSERT, sans CREATE ni ALTER) :
///   - une ligne sans numero prend le suivant, une ligne deja la est completee, une colonne obligatoire non dite vaut son DEFAULT, sinon 0 ou vide ;
///   - une colonne que la carte ecarte (PRCLL_ETAT_INFO, PRCLL_COMPTEUR_MAJ) s'accepte et ne se garde pas : elle se relit NULL ;
///   - PRCLL_ID_NINSC est le numero V2 du non-inscrit, pose avant sa procedure ; une procedure dont le jeu ne dit pas l'entreprise prend celle de son dossier, sinon une societe a son nom d'affaire,
///     au numero negatif ;
///   - un code que sa liste n'a pas y entre inactif, son code pour seul nom, comme a l'import (regles.md § 5) ; jeu.&lt;liste&gt;V2 ne le montre pas tant que le jeu ne l'a pas defini.
/// </summary>
internal static partial class LiensDuJeu
{
    /// <summary>
    /// Une base jetable SANS les migrations, faite de quelques tables recopiees de RIG v2 (<paramref name="sql"/> y lit) : <paramref name="table"/>, si elle est
    /// des procedures ou des inscriptions recues, recoit chaque colonne sous le nom et la valeur que lui donne la carte de l'import. Son schema est cree. Une autre table : rien ne change.
    /// </summary>
    public static async Task<(string Sql, string Table)> EnTableNeuveAsync(string sql, Microsoft.Data.SqlClient.SqlConnection cible, string table)
    {
        if (DesProcedures.Concat(InscriptionsDesCreanciers.Tables).Concat([Editions.Edition, Editions.Ligne, Editions.Destinataire])
                .Concat([Maquettes.Maquette, Maquettes.Section, Maquettes.Element, Maquettes.Variable]).FirstOrDefault(t => t.Cible == table) is not { } neuve
            || sql.Contains($" FROM {table}", StringComparison.Ordinal)) return (sql, table);   // lue dans une base V3 : deja sous ses noms
        await using (var schema = new Microsoft.Data.SqlClient.SqlCommand($"IF SCHEMA_ID('{neuve.Schema}') IS NULL EXEC ('CREATE SCHEMA {neuve.Schema}')", cible)) await schema.ExecuteNonQueryAsync();
        // L'import vise la ligne du dossier ; ici, sans dossiers importes, le non-inscrit porte son numero en negatif, comme dans la base V3.
        // Une recopie qui nomme ses colonnes n'a que celles-la.
        var toutes = System.Text.RegularExpressions.Regex.IsMatch(sql, @"^\s*SELECT (TOP \(\d+\) )?(\w+\.)?\*");
        var colonnes = neuve.Colonnes.Where(c => toutes || neuve.Schema != Editions.Edition.Schema || sql[..sql.IndexOf("FROM", StringComparison.Ordinal)].Contains(c.V2, StringComparison.Ordinal)).Select(c => DuDebiteur(c.V2) ? $"COALESCE(x.{c.V2}, -x.{c.V2[..5]}_ID_NINSC) AS IdDossier" : $"{neuve.Conversions.GetValueOrDefault(c.V2)?.Sql("x." + c.V2) ?? "x." + c.V2} AS {c.V3}");
        if (!neuve.EstListe && neuve.ColonneV3(neuve.CleV2) is null) colonnes = colonnes.Prepend($"x.{neuve.CleV2} AS Id");
        if (EstAnnonce(neuve)) colonnes = colonnes.Concat(((Recommandes.Table)neuve).Complements.Select(c => $"{c.Conversion!.Sql(c.V2)} AS {c.V3}"));
        return ($"SELECT {string.Join(", ", colonnes)} FROM ({sql}) AS x {(toutes ? neuve.Jointure : "")}", neuve.Cible);
    }

    /// <summary>Le nom du greffe que RIG v2 ecrit sur ses documents, sous les noms de ref.InformationGreffe : pour une base jetable sans migrations.</summary>
    public static string NomDuGreffeDeV2 => $"SELECT 1 AS Id, {string.Join(", ", Maquettes.DuGreffe.Select(c => $"{c.V2} AS {c.V3}"))} FROM dbo.PARAM_EDITIONS";

    private static IEnumerable<string> ProceduresSousNomsV2() => DesProcedures.SelectMany(t => new[] { VueDe(t), Pose(t), Correction(t),
        $"IF OBJECT_ID(N'jeu.{Nom(t)}V2') IS NOT NULL AND OBJECT_ID(N'jeu.Retirer{Nom(t)}V2') IS NULL EXEC (N'CREATE TRIGGER jeu.Retirer{Nom(t)}V2 ON jeu.{Nom(t)}V2 INSTEAD OF DELETE AS SET NOCOUNT ON; DELETE d FROM {Ecrite(t)} AS d JOIN deleted AS i ON {Echappe(EstLaLigne(t, "d", "i." + t.CleV2))};');" }).Concat(CodesDesDecisions).Concat(LesCreanciers);

    /// <summary>Les codes que les gestes de la V3 ecrivent en dur dans une decision, et que toute base de RIG v2 a : « 0 » (sans objet ; 357 460 decisions sur 446 632 pour « avant dire droit »), et les deux sens que donne un type de decision, accepte ou refuse.</summary>
    private static IEnumerable<string> CodesDesDecisions => new[] { ("AvantDireDroit", "0"), ("Contradictoire", "0"), ("ExecutionProvisoire", "0"), ("SensDecision", "ACCTT"), ("SensDecision", "REJTT") }.Select(c =>
        $"IF OBJECT_ID(N'pcol.{c.Item1}') IS NOT NULL AND NOT EXISTS (SELECT 1 FROM pcol.{c.Item1} WHERE Code = N'{c.Item2}') INSERT INTO pcol.{c.Item1} (Code, EstActif) VALUES (N'{c.Item2}', 0);");

    private static string Cle(CarteTable t) => t.EstListe ? "Code" : "Id";

    /// <summary>Un code qu'une ligne du jeu a nomme avant que sa liste l'ait est, pour RIG v2, un code absent : la vue ne le montre pas, et le jeu qui le definit ensuite (WHERE NOT EXISTS) le complete.</summary>
    private static string Definis(CarteTable t) => t.EstListe && t.Colonnes.Any(c => c.V3 == "Libelle") && t.Colonnes.Any(c => c.V3 == "EstActif") ? $" AND ({(t.Schema == Recommandes.Schema ? "f.Libelle <> f.Code" : "f.Libelle IS NOT NULL")} OR f.EstActif = 1)" : "";

    private static string VueDe(CarteTable t)
    {
        var ecartees = t.Ecartees.Where(e => !t.Rendues.ContainsKey(e.V2)).Select(e => e.V2).Concat(t is Organes.Role ? SansSuite.GetValueOrDefault(t.V2, []) : []).Select(e => $", CAST(NULL AS sql_variant) AS {e}");   // sql_variant : une recopie en masse de RIG v2 y pose un nombre comme un texte
        var colonnes = t.Conversions.Where(c => c.Value == Conversion.OuiNon).Aggregate(SansIdentite(t), (s, c) => s.Replace($"f.{t.ColonneV3(c.Key)} AS [{c.Key}]", $"CAST(f.{t.ColonneV3(c.Key)} AS varchar(5)) AS [{c.Key}]", StringComparison.Ordinal));   // un oui/non que RIG v2 ecrit en texte
        return $"""
            IF SCHEMA_ID(N'jeu') IS NULL EXEC (N'CREATE SCHEMA jeu');
            IF OBJECT_ID(N'{t.Cible}') IS NOT NULL AND OBJECT_ID(N'jeu.{Nom(t)}V2') IS NULL
                EXEC (N'{Echappe($"CREATE VIEW jeu.{Nom(t)}V2 AS SELECT {colonnes}{string.Concat(ecartees)} FROM (SELECT 1 AS u) AS u LEFT JOIN {t.Cible} AS f ON 1 = 1 WHERE f.{t.ColonneV3(t.CleV2) ?? Cle(t)} IS NOT NULL{Definis(t)}{(t.Filtre is null ? "" : " AND " + t.FiltreSur("f"))}")}');
            """;
    }

    /// <summary>La valeur qu'un jeu dit pour cette colonne, en V3 (<paramref name="i"/> : la ligne posee, sous ses noms V2).</summary>
    private static string Dite(CarteTable t, (string V2, string V3) c, string i) => DiteParLAnnonce(t, c, i) ?? c.V2 switch
    {
        "CMPST_ID_PRQTR" => $"(SELECT q.Id FROM pcol.Parquetier AS q WHERE q.Numero = {i}.{c.V2})",
        _ when DuDebiteur(c.V2) => $"ISNULL({i}.{c.V2}, (SELECT n.Id FROM rcs.Dossier AS n WHERE n.NumeroNonInscrit = {i}.{c.V2[..5]}_ID_NINSC))",
        _ when c.V2.StartsWith("CREPC_", StringComparison.Ordinal) => $"ISNULL({i}.{c.V2}, (SELECT cre.{c.V2} FROM jeu.CreancierPose AS cre WHERE cre.CREPC_ID_CREPC = {i}.CRNPC_ID_CREPC))",
        "PRT_DESIGNATION" => $"COALESCE(NULLIF({i}.PRT_DESIGNATION, ''), {i}.PRT_NOM)",
        "PRTRP_DESIGNATION" => $"COALESCE(NULLIF({i}.PRTRP_DESIGNATION, ''), {i}.PRTRP_NOM)",
        _ when c.V3.StartsWith("IdCompte", StringComparison.Ordinal) => $"(SELECT MIN(k.Id) FROM soc.Compte AS k WHERE k.IdV2 = {i}.{c.V2})",
        _ when t is Organes.Role && CodesDunRole.Contains(c.V3) => $"NULLIF({i}.{c.V2}, '')",
        _ when ReferenceEquals(t.Conversions.GetValueOrDefault(c.V2), Conversion.VideEnNull) => $"NULLIF({i}.{c.V2}, '')",
        _ when t.Conversions.GetValueOrDefault(c.V2) == Conversion.OuiNon => Conversion.OuiNon.Sql($"{i}.{c.V2}"),
        _ => $"{i}.{c.V2}",
    };

    /// <summary>La colonne V2 du dossier de qui est vise, a cote de laquelle RIG v2 ecrit le numero du non-inscrit (..._ID_NINSC).</summary>
    private static bool DuDebiteur(string v2) => v2 is "PRCLL_ID_DSRCS" or "DBTAT_ID_DSRCS" or "PREVE_ID_DSRCS";

    /// <summary>Une procedure ou une prevention sans non-inscrit connu est une faute du jeu ; sans entreprise, elle prend celle de son dossier, sinon une societe a elle.</summary>
    private static string Entreprise(CarteTable t) => $"""
        DECLARE @sans nvarchar(200) = (SELECT N'jeu.{Nom(t)}V2 : son non-inscrit (jeu.NonInscrit) se pose avant elle : ' + CAST(MIN(i.{t.CleV2[..5]}_ID_NINSC) AS nvarchar(20)) + N', ' + CAST(COUNT(*) AS nvarchar(20)) + N' ligne(s)' FROM inserted AS i
            WHERE i.{t.CleV2[..5]}_ID_DSRCS IS NULL AND i.{t.CleV2[..5]}_ID_NINSC IS NOT NULL AND NOT EXISTS (SELECT 1 FROM rcs.Dossier AS n WHERE n.NumeroNonInscrit = i.{t.CleV2[..5]}_ID_NINSC));
        IF @sans IS NOT NULL THROW 51000, @sans, 1;
        UPDATE l SET IdIdentite = d.IdIdentite FROM #l{t.V3} AS l JOIN rcs.Dossier AS d ON d.Id = l.IdDossier WHERE l.IdIdentite IS NULL;
        IF EXISTS (SELECT 1 FROM #l{t.V3} WHERE IdIdentite IS NULL)
        BEGIN
            -- Sous le million : jeu.Numero, qui numerote les autres personnes d'un jeu, n'y descend pas.
            DECLARE @p int = (SELECT MIN(v.Id) FROM (SELECT MIN(Id) AS Id FROM rcs.Personne UNION ALL SELECT MIN(Id) FROM rcs.Identite UNION ALL SELECT -1000000) AS v);
            UPDATE #l{t.V3} SET @p = IdIdentite = @p - 1 WHERE IdIdentite IS NULL;
            SET IDENTITY_INSERT rcs.Personne ON;
            INSERT INTO rcs.Personne (Id, Nature) SELECT l.IdIdentite, N'Morale' FROM #l{t.V3} AS l WHERE l.IdIdentite < -1000000 AND NOT EXISTS (SELECT 1 FROM rcs.Personne AS p WHERE p.Id = l.IdIdentite);
            SET IDENTITY_INSERT rcs.Personne OFF;
            SET IDENTITY_INSERT rcs.Identite ON;
            INSERT INTO rcs.Identite (Id, IdPersonne, EstCourante, Civilite, Denomination) SELECT l.IdIdentite, l.IdIdentite, 1, (SELECT Code FROM ref.Civilite WHERE Code = N'PM'), ISNULL(l.NomAffaire, N'PROCEDURE DU JEU')
            FROM #l{t.V3} AS l WHERE l.IdIdentite < -1000000 AND NOT EXISTS (SELECT 1 FROM rcs.Identite AS p WHERE p.Id = l.IdIdentite);
            SET IDENTITY_INSERT rcs.Identite OFF;
        END;
        """;

    /// <summary>L'affaire qu'une instance nomme sans que le jeu l'ait posee entre vide, comme celle d'une demande (LiensDuJeu.cs) ; celle qui n'en nomme pas porte la 0.</summary>
    private const string AffairesNommees = """
        SET IDENTITY_INSERT rcs.Affaire ON;
        INSERT INTO rcs.Affaire (Id) SELECT DISTINCT ISNULL(l.IdAffaire, 0) FROM #lInstance AS l WHERE NOT EXISTS (SELECT 1 FROM rcs.Affaire AS a WHERE a.Id = ISNULL(l.IdAffaire, 0));
        SET IDENTITY_INSERT rcs.Affaire OFF;
        """;

    private static string Pose(CarteTable t)
    {
        var (vue, cle, dites) = ($"{Nom(t)}V2", Cle(t), string.Join(", ", t.Colonnes.Select(c => $"{Dite(t, c, "i")} AS {c.V3}").Concat(EnPlus(t).Select(c => $"{c.Valeur} AS {c.V3}"))));
        // La valeur gardee d'une colonne : celle du jeu, sinon, si elle est obligatoire, son DEFAULT, 0 ou vide ; le code qu'elle nomme entre dans sa liste comme les autres.
        var valeur = $"""
            LEFT JOIN sys.default_constraints AS k ON k.object_id = c.default_object_id
            CROSS APPLY (SELECT CASE WHEN c.is_nullable = 1 OR c.name = N'{cle}' THEN N'l.' + c.name
                ELSE N'ISNULL(l.' + c.name + N', ' + ISNULL(k.definition, CASE WHEN c.name = N'Etat' THEN N'N''1''' WHEN c.name IN (N'NomAffaire', N'Abrege') THEN N'N''''' WHEN TYPE_NAME(c.system_type_id) LIKE N'date%' THEN N'''20260101''' ELSE N'0' END) + N')' END AS Valeur) AS n
            """;
        // Le corps du declencheur, a trous : @u, @d et @x sont les colonnes de la table, lues dans la base (leur DEFAULT, leur type).
        var numeros = t.EstListe ? "" : $"DECLARE @n int = (SELECT ISNULL(MAX(Id), 0) FROM {Ecrite(t)}); UPDATE #l{t.V3} SET @n = Id = @n + 1 WHERE Id IS NULL;";
        // Une table porte plusieurs roles : les colonnes d'un autre role ne sont pas dans la ligne posee.
        var posees = string.Join(", ", t.Colonnes.Select(c => c.V3).Concat(EnPlus(t).Select(c => c.V3)).Select(c => $"N'{c}'"));
        string Identite(string etat) => t.EstListe ? "" : $"SET IDENTITY_INSERT {Ecrite(t)} {etat};";
        return $"""
            IF OBJECT_ID(N'jeu.{vue}') IS NULL OR OBJECT_ID(N'jeu.Poser{vue}') IS NOT NULL RETURN;
            DECLARE @d nvarchar(max), @x nvarchar(max), @u nvarchar(max), @c nvarchar(max), @s nvarchar(max);
            SELECT @d = STRING_AGG(CAST(c.name AS nvarchar(max)), N', ') WITHIN GROUP (ORDER BY c.column_id), @x = STRING_AGG(CAST(n.Valeur AS nvarchar(max)), N', ') WITHIN GROUP (ORDER BY c.column_id),
                   @u = STRING_AGG(CAST(CASE WHEN c.name <> N'{cle}' THEN c.name + N' = ' + n.Valeur END AS nvarchar(max)), N', ')
            FROM sys.columns AS c {valeur}
            WHERE c.object_id = OBJECT_ID(N'{Ecrite(t)}') AND c.name IN ({posees});
            -- Les codes que les lignes posees nomment et que leur liste n'a pas.
            SELECT @c = STRING_AGG(CAST(N'INSERT INTO ' + v.Liste + N' (Code' + v.Actif + N') SELECT x.Code' + v.Zero + N' FROM (SELECT DISTINCT ' + v.Valeur + N' AS Code FROM #l{t.V3} AS l) AS x WHERE x.Code IS NOT NULL AND NOT EXISTS (SELECT 1 FROM '
                + v.Liste + N' AS c WHERE c.Code = x.Code);' AS nvarchar(max)), N' ')
            FROM (SELECT f.Liste, n.Valeur, IIF(COL_LENGTH(f.Liste, N'EstActif') IS NULL, N'', N', EstActif') + o.Libelle AS Actif, IIF(COL_LENGTH(f.Liste, N'EstActif') IS NULL, N'', N', 0') + o.Nom AS Zero
                  FROM sys.foreign_key_columns AS e CROSS APPLY (SELECT OBJECT_SCHEMA_NAME(e.referenced_object_id) + N'.' + OBJECT_NAME(e.referenced_object_id) AS Liste) AS f
                  CROSS APPLY (SELECT IIF(COLUMNPROPERTY(e.referenced_object_id, N'Libelle', 'AllowsNull') = 0, N', Libelle', N'') AS Libelle, IIF(COLUMNPROPERTY(e.referenced_object_id, N'Libelle', 'AllowsNull') = 0, N', x.Code', N'') AS Nom) AS o
                  JOIN sys.columns AS c ON c.object_id = e.parent_object_id AND c.column_id = e.parent_column_id {valeur}
                  WHERE e.parent_object_id = OBJECT_ID(N'{Ecrite(t)}') AND COL_NAME(e.referenced_object_id, e.referenced_column_id) = N'Code' AND c.name IN ({posees})
                    AND NOT EXISTS (SELECT 1 FROM sys.foreign_key_columns AS a WHERE a.constraint_object_id = e.constraint_object_id AND a.constraint_column_id > 1)) AS v;
            SET @s = N'CREATE TRIGGER jeu.Poser{vue} ON jeu.{vue} INSTEAD OF INSERT AS
                SET NOCOUNT ON;
                IF NOT EXISTS (SELECT 1 FROM inserted) RETURN;
                SELECT {Echappe(dites)} INTO #l{t.V3} FROM inserted AS i;
                {numeros}
                {Echappe(t == Procedures.Procedure || t == Preventions.Prevention ? Entreprise(t) : Preparer(t))}
                ' + ISNULL(@c, N'') + N'
                UPDATE t SET ' + @u + N' FROM {Ecrite(t)} AS t JOIN #l{t.V3} AS l ON l.{cle} = t.{cle};
                DELETE l FROM #l{t.V3} AS l WHERE EXISTS (SELECT 1 FROM {Ecrite(t)} AS t WHERE t.{cle} = l.{cle});
                {Identite("ON")}
                INSERT INTO {Ecrite(t)} (' + @d + N') SELECT ' + @x + N' FROM #l{t.V3} AS l;
                {Identite("OFF")}
                {(t == PartiesInstance.Partie ? Echappe(PoserAvocats) : "")}';
            EXEC (@s);
            """;
    }

    /// <summary>Un UPDATE ne corrige que les colonnes qu'il nomme : les autres (le numero d'agent, l'heure d'un envoi) ne sont pas reecrites a l'identique.</summary>
    private static string Correction(CarteTable t)
    {
        var (vue, cle) = ($"{Nom(t)}V2", t.ColonneV3(t.CleV2) ?? Cle(t));
        var gestes = t.Colonnes.Where(c => c.V3 != cle && !(t == PartiesInstance.Partie && AutrePart.Contains(c.V3)))
            .Select(c => $"IF UPDATE({c.V2}){(DuDebiteur(c.V2) ? $" OR UPDATE({c.V2[..5]}_ID_NINSC)" : "")} UPDATE {(t is Organes.Role && DuNom.Contains(c.V3) ? $"n SET {(c.V3 == "Siren" ? "SirenDeclare" : c.V3)}" : $"d SET {c.V3}")} = {Dite(t, c, "i")}"
                + $" FROM {Ecrite(t)} AS d JOIN inserted AS i ON {EstLaLigne(t, "d", "i." + t.CleV2)}{(t is Organes.Role && DuNom.Contains(c.V3) ? " JOIN rcs.Identite AS n ON n.Id = d.IdIdentite" : "")};");
        return $"IF OBJECT_ID(N'jeu.{vue}') IS NOT NULL AND OBJECT_ID(N'jeu.Corriger{vue}') IS NULL EXEC (N'CREATE TRIGGER jeu.Corriger{vue} ON jeu.{vue} INSTEAD OF UPDATE AS SET NOCOUNT ON; {(t == PartiesInstance.Partie ? Echappe(CorrigerPartie.Replace("@dossier", SonDossier("i"), StringComparison.Ordinal).Replace("@avocats", PoserAvocats, StringComparison.Ordinal)) : "")}{(t.V2 == "INSTANCE" ? "SELECT INSTN_ID_AFFRE AS IdAffaire INTO #lInstance FROM inserted; " + AffairesNommees : "")}{Echappe(string.Join(" ", gestes) + EtatDeLEnvoi(t))}');";
    }
}
