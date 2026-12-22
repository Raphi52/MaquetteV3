using Microsoft.Data.SqlClient;

namespace RigV3.Bancs;

/// <summary>
/// LES LIENS D'UN JEU D'ESSAI (lot 18 du plan-ed72ac5b, 22/12/2026). Les tables du registre (schema rcs) ont des cles etrangeres que les tables V2 n'avaient pas : un
/// jeu pose ses lignes dans l'ordre qui l'arrange, puis la base verifie TOUT d'un coup, comme l'import le fait d'un greffe.
///   1. <see cref="PoserAsync"/> suspend les cles des tables rcs, joue le jeu, puis les retablit en relisant chaque ligne (WITH CHECK) ;
///   2. un CODE que sa liste (rcs ou ref) n'a pas y entre inactif, son code pour seul nom (la regle de l'import : regles.md § 5) ; un jeu qui veut son libelle l'ecrit ;
///      Y entrent de meme les codes que les gestes de la V3 posent, tous lus dans les listes de RIG_DEV le 22/12/2026 : un greffe les a, un jeu les oubliait ;
///   3. toute autre ligne visee qui manque est une erreur du jeu : le banc s'arrete en nommant la cle.
/// Les gestes joues ensuite trouvent donc les cles actives et fiables, comme en production.
/// </summary>
internal static class LiensDuJeu
{
    private const string Suspendre = """
        DECLARE @s nvarchar(max) = N'';
        SELECT @s += N'ALTER TABLE ' + QUOTENAME(OBJECT_SCHEMA_NAME(object_id)) + N'.' + QUOTENAME(name) + N' NOCHECK CONSTRAINT ALL;' FROM sys.tables AS t
        WHERE SCHEMA_NAME(schema_id) = N'rcs' AND EXISTS (SELECT 1 FROM sys.foreign_keys AS k WHERE k.parent_object_id = t.object_id);
        EXEC (@s);
        """;

    private const string Codes = """
        DECLARE @s nvarchar(max) = N'';
        SELECT @s += N'INSERT INTO ' + v.Visee + N' (Code' + CASE WHEN COL_LENGTH(v.Visee, N'EstActif') IS NULL THEN N'' ELSE N', EstActif' END + N') SELECT DISTINCT x.' + v.Colonne +
                     CASE WHEN COL_LENGTH(v.Visee, N'EstActif') IS NULL THEN N'' ELSE N', 0' END + N' FROM ' + v.Fille + N' AS x WHERE x.' + v.Colonne +
                     N' IS NOT NULL AND NOT EXISTS (SELECT 1 FROM ' + v.Visee + N' AS c WHERE c.Code = x.' + v.Colonne + N');'
        FROM (SELECT OBJECT_SCHEMA_NAME(k.referenced_object_id) + N'.' + OBJECT_NAME(k.referenced_object_id) AS Visee,
                     OBJECT_SCHEMA_NAME(k.parent_object_id) + N'.' + OBJECT_NAME(k.parent_object_id) AS Fille, COL_NAME(k.parent_object_id, k.parent_column_id) AS Colonne
              FROM sys.foreign_key_columns AS k
              WHERE OBJECT_SCHEMA_NAME(k.parent_object_id) = N'rcs' AND OBJECT_SCHEMA_NAME(k.referenced_object_id) IN (N'rcs', N'ref') AND COL_NAME(k.referenced_object_id, k.referenced_column_id) = N'Code') AS v;
        EXEC (@s);
        SET @s = N'';
        SELECT @s += N'INSERT INTO rcs.' + l.Liste + N' (Code' + CASE WHEN COL_LENGTH(N'rcs.' + l.Liste, N'EstActif') IS NULL THEN N'' ELSE N', EstActif' END + N') SELECT x.value' +
                     CASE WHEN COL_LENGTH(N'rcs.' + l.Liste, N'EstActif') IS NULL THEN N'' ELSE N', 0' END + N' FROM STRING_SPLIT(N''' + l.Lus + N''', N'' '') AS x ' +
                     N'WHERE NOT EXISTS (SELECT 1 FROM rcs.' + l.Liste + N' AS c WHERE c.Code = x.value);'
        FROM (VALUES
            (N'TypeInscriptionRegistre', N'B C I M N R S'), (N'TypeExercice', N'1 2 3 4 5'), (N'MotifImmatriculation', N'1 2 3 4 5 6 C E F L N T'), (N'CategorieDepot', N'A B P'),
            (N'TypeActe', N'BILA BILAS CONFI RESUL SIMPL AVIS BANQ BEN DAP DAPCPT DCEIRLAG DCEIRLRM DIV EXP LSOU PV RIMPO STC STE STMJ ACTE AGE AGO BILA1 CONC DASU FICHE ORD ORDP'),
            (N'TypeEvenementRegistre', N'9999 APAF ASSO BEF BEN BENH BENM CAC CAPI CCREB CES CES40 CESM CLOT DAP DBEN DCA DCACO DECES DENO DISS DIV DOMID DSTE EXER ICRE INSAI IRCRE ISCRB ITRCB MBE MOF NACO NANT NANTD OETSC PEEXE PEXE PFUS PFUTR PSCIS PTRAT RADIA RCAP RIMPO ROSS SEPR TEPMH TEPPM TSSEP TUPA AACT CONS CPAR DELAI DURE IEPCB ISACB ISLGB MACTM OETSA OETSL ORDRE PERT RLUNI UNIRL'),
            (N'TypeMention', N'AAAAC ADM AIRM APAF ASCS ASCS2 ASNC ASSO BEF CAC CAPI CCREB CES40 CESM COP DAP DECES DENO DISS DIV DOMID DSTE DUREE EXER ICRE INSAI IRCRE ISCRB ITRCB JAL MBE OETSC PEEXE RAD ROSS SEPR TEPPM TSSEP TUPA AACT CONS DURE IEPCB ISACB ISLGB MACTM OETSA OETSL PERT RLUNI UNIRL')) AS l (Liste, Lus);
        EXEC (@s);

        """;

    private const string Clefs = """
        SET @s = N'';
        SELECT @s += N'/*essai*/ALTER TABLE ' + QUOTENAME(OBJECT_SCHEMA_NAME(k.parent_object_id)) + N'.' + QUOTENAME(OBJECT_NAME(k.parent_object_id)) + N' WITH CHECK CHECK CONSTRAINT ' + QUOTENAME(k.name) + N';/*fin*/'
        FROM sys.foreign_keys AS k WHERE OBJECT_SCHEMA_NAME(k.parent_object_id) = N'rcs';
        EXEC (@s);
        """;

    /// <summary>Joue <paramref name="jeu"/>, un pas d'un jeu pose en plusieurs fois ; ses cles ne sont suspendues que si <paramref name="sql"/> pose des lignes du
    /// registre. Une cle qu'une ligne contredit encore attend le pas suivant (le depot d'une action, pose apres elle) ; <see cref="RetablirAsync"/>, a la fin, exige tout.</summary>
    public static async Task PoserAsync(string connexion, string sql, Func<Task> jeu)
    {
        if (!sql.Contains("INSERT INTO rcs.", StringComparison.Ordinal)) { await jeu(); return; }
        await SuspendreAsync(connexion);
        await jeu();
        await ExecuterAsync(connexion, Codes + Clefs.Replace("/*essai*/", "BEGIN TRY ", StringComparison.Ordinal).Replace("/*fin*/", " END TRY BEGIN CATCH END CATCH;", StringComparison.Ordinal));
    }

    /// <summary>Joue <paramref name="jeu"/> sur cette base, les cles du schema rcs suspendues, puis retablies et verifiees.</summary>
    public static async Task PoserAsync(string connexion, Func<Task> jeu)
    {
        await SuspendreAsync(connexion);
        await jeu();
        await RetablirAsync(connexion);
    }

    /// <summary>Les cles suspendues, pour plusieurs jeux de suite ; <see cref="RetablirAsync"/> les remet, et verifie.</summary>
    public static Task SuspendreAsync(string connexion) => ExecuterAsync(connexion, Suspendre);

    /// <summary>Les codes manquants ajoutes a leur liste, les cles remises et chaque ligne relue : une SqlException nomme la cle qu'une ligne contredit.</summary>
    public static Task RetablirAsync(string connexion) => ExecuterAsync(connexion, Codes + Clefs);

    private static async Task ExecuterAsync(string connexion, string sql)
    {
        await using var cn = new SqlConnection(connexion);
        await cn.OpenAsync();
        await using var cmd = new SqlCommand(sql, cn) { CommandTimeout = 0 };
        await cmd.ExecuteNonQueryAsync();
    }
}
