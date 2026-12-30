using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Import;

/// <summary>
/// CE QUE LA V2 PORTE ET QUE LA V3 DOIT RETROUVER, vu depuis la table V2 (lot 15 du plan-ed72ac5b, 21/12/2026) :
///  - LA REPARTITION : une table V2 qui donne plusieurs tables V3 doit donner chacune de ses lignes UNE fois. Une ligne qu'aucune regle ne prend
///    (ni declaree ecartee) est perdue ; une ligne que deux regles prennent est comptee deux fois. Une regle qui prend d'autres colonnes de
///    lignes deja prises le dit (<see cref="OrigineV2.EstComplement"/>), et si personne ne prend encore ces lignes, <see cref="OrigineV2.EstEncoreEnV2"/>.
///  - LES COLONNES : une colonne V2 qui porte une valeur est reprise, ou ecartee avec sa raison. Recompte a chaque import : une colonne vide dans
///    un greffe peut etre pleine dans un autre.
/// Toutes les regles declarees comptent, meme celles d'un autre domaine.
/// </summary>
internal static class ControleOrigines
{
    private const int Citees = 10;

    /// <param name="ecart">(table du modele neuf citee, controle, valeur V2, valeur V3, detail)</param>
    public static async Task<int> ControlerAsync(SqlConnection v2, IReadOnlyList<RegleImport> regles, IReadOnlyList<RegleImport> toutes,
        IReadOnlyDictionary<string, Dictionary<string, ColonneV2>> catalogueV2, Action<string, string, string?, string?, string> ecart, CancellationToken ct)
    {
        var controles = 0;
        foreach (var table in regles.Select(r => r.Table.Origine!.Table).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var siennes = toutes.Where(r => r.Table.Origine is { } o && string.Equals(o.Table, table, StringComparison.OrdinalIgnoreCase)).ToList();
            var cible = regles.First(r => string.Equals(r.Table.Origine!.Table, table, StringComparison.OrdinalIgnoreCase)).Table.Nom;
            if (siennes.Any(r => r.Table.Origine!.EstEncoreEnV2))
            {
                controles++;
                if (siennes.Where(r => !r.Table.Origine!.EstComplement).Select(r => r.Table.Nom).ToList() is { Count: > 0 } reprise)
                    ecart(cible, $"repartition {table}", null, null, $"{table} est dite encore lue dans v2, mais {string.Join(", ", reprise)} la reprend : retirer EstEncoreEnV2");
                else continue;
            }
            if (await RepartitionAsync(v2, table, cible, siennes, ecart, ct)) controles++;
            controles++;
            var (reprises, ecartees) = Reprises(siennes);
            await ColonnesAsync(v2, table, cible, reprises, ecartees, catalogueV2[table], ecart, ct);
            foreach (var jointe in siennes.SelectMany(r => r.Table.Origine!.Jointes).DistinctBy(j => j.Table))
            {
                controles += 2;
                await ColonnesAsync(v2, jointe.Table, cible, new HashSet<string>([.. reprises, jointe.Cle, .. Noms(jointe.Lien)], StringComparer.OrdinalIgnoreCase), jointe.Ecartees.ToDictionary(e => e.V2, StringComparer.OrdinalIgnoreCase),
                                    catalogueV2[jointe.Table], ecart, ct);
                var sql = $"SELECT COUNT_BIG(*) FROM dbo.{SqlNom.Q(jointe.Table)} WHERE NOT EXISTS (SELECT 1 FROM dbo.{SqlNom.Q(table)} WHERE {jointe.Lien})" +
                    (jointe.Seules is { } seulesPrevues ? $" AND {OrigineV2.Vraie(seulesPrevues.Filtre)} = 0" : "");
                LectureV2.ExigerLecture(sql);
                await using var cmd = new SqlCommand(sql, v2) { CommandTimeout = 0 };
                if ((long)(await cmd.ExecuteScalarAsync(ct))! is > 0 and var seules)
                    ecart(cible, $"lignes {jointe.Table}", seules.ToString(CultureInfo.InvariantCulture), "0", $"{seules} ligne(s) de {jointe.Table} PERDUE(S) : elles ne rejoignent aucune ligne de {table} ({jointe.Lien})");
            }
        }
        return controles;
    }

    private static async Task<bool> RepartitionAsync(SqlConnection v2, string table, string cible, List<RegleImport> siennes,
        Action<string, string, string?, string?, string> ecart, CancellationToken ct)
    {
        var principales = siennes.Where(r => !r.Table.Origine!.EstComplement).ToList();
        // Une seule regle qui repond de tout (le cas courant) : rien a repartir, le nombre de lignes suffit.
        if (principales.Count == 1 && principales[0].Table.Origine!.Filtre is null) return false;
        var fois = string.Join(" + ", principales.Select(r => OrigineV2.Vraie(r.Table.Origine!.Visees)).DefaultIfEmpty("0"));
        var o = siennes[0].Table.Origine!;
        var perdues = await ClesAsync("x.n = 0");
        var doublees = await ClesAsync("x.n > 1");
        var prises = principales.Count == 0 ? "aucune regle" : string.Join(", ", principales.Select(r => r.Table.Nom));
        if (perdues.Nombre > 0)
            ecart(cible, $"repartition {o.Table}", perdues.Nombre.ToString(CultureInfo.InvariantCulture), "0",
                  $"{perdues.Nombre} ligne(s) de {o.Table} PERDUE(S), qu'aucune regle ne prend ni n'ecarte ({prises}) : IdV2 {perdues.Cles}");
        if (doublees.Nombre > 0)
            ecart(cible, $"repartition {o.Table}", "1", ">1",
                  $"{doublees.Nombre} ligne(s) de {o.Table} COMPTEE(S) DEUX FOIS ({prises}) : IdV2 {doublees.Cles} (une regle qui prend d'autres colonnes d'une ligne deja prise se declare EstComplement)");
        return true;

        async Task<(long Nombre, string Cles)> ClesAsync(string condition)
        {
            var sql = $"SELECT TOP ({Citees + 1}) CAST(x.k AS nvarchar(400)), COUNT_BIG(*) OVER () FROM (SELECT {o.ExpressionCle} AS k, {fois} AS n FROM {o.De}) AS x WHERE {condition} ORDER BY x.k";
            LectureV2.ExigerLecture(sql);
            await using var cmd = new SqlCommand(sql, v2) { CommandTimeout = 0 };
            await using var l = await cmd.ExecuteReaderAsync(ct);
            var cles = new List<string>();
            var nombre = 0L;
            while (await l.ReadAsync(ct))
            {
                cles.Add(l.IsDBNull(0) ? "NULL" : l.GetString(0));
                nombre = l.GetInt64(1);
            }
            return (nombre, ControleValeurs.Liste(cles));
        }
    }

    private static IEnumerable<string> Noms(string sql) => Regex.Matches(sql, @"\w+").Select(m => m.Value);

    /// <summary>Les colonnes que ces regles reprennent, et celles qu'elles ecartent.</summary>
    private static (HashSet<string> Reprises, Dictionary<string, ColonneEcartee> Ecartees) Reprises(List<RegleImport> siennes)
    {
        var reprises = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var ecartees = new Dictionary<string, ColonneEcartee>(StringComparer.OrdinalIgnoreCase);
        foreach (var o in siennes.Select(r => r.Table.Origine!))
        {
            reprises.UnionWith(o.Cles);
            foreach (var c in o.Colonnes)
            {
                reprises.Add(c.V2);
                // Une colonne que nomme l'expression d'une conversion (« nom, prenom » en une seule valeur) est reprise aussi.
                if (c.Conversion is not null) reprises.UnionWith(Noms(c.Conversion.Expression));
            }
            foreach (var e in o.ColonnesEcartees) ecartees.TryAdd(e.V2, e);
        }
        return (reprises, ecartees);
    }

    private static async Task ColonnesAsync(SqlConnection v2, string table, string cible, IReadOnlySet<string> reprises, IReadOnlyDictionary<string, ColonneEcartee> ecartees,
        Dictionary<string, ColonneV2> colonnes, Action<string, string, string?, string?, string> ecart, CancellationToken ct)
    {
        var aCompter = colonnes.Values.Where(c => !reprises.Contains(c.Nom) && c.Type != "timestamp" && ecartees.GetValueOrDefault(c.Nom)?.Prevues != ColonneEcartee.Toutes)
                                      .OrderBy(c => c.Nom, StringComparer.Ordinal).ToList();
        if (aCompter.Count == 0) return;
        string Compte(ColonneV2 c)
        {
            var q = SqlNom.Q(c.Nom);
            var porte = c.Type is "varchar" or "char" or "nvarchar" or "nchar" ? $"LTRIM(RTRIM({q})) <> ''"
                : c.Type is "text" or "ntext" or "image" or "varbinary" or "binary" ? $"DATALENGTH({q}) > 0" : $"{q} IS NOT NULL";
            var prevues = ecartees.GetValueOrDefault(c.Nom)?.Prevues?.Replace("{0}", q, StringComparison.Ordinal);
            return $"CASE WHEN {porte}{(prevues is null ? "" : $" AND NOT ({prevues})")} THEN 1 ELSE 0 END";
        }
        // Compte dans une table derivee : SQL Server refuse une sous-requete (la condition d'une colonne ecartee peut en avoir une) dans SUM.
        var sql = $"SELECT {string.Join(", ", aCompter.Select((_, i) => $"ISNULL(SUM(CAST(s.n{i} AS bigint)), 0)"))} " +
                  $"FROM (SELECT {string.Join(", ", aCompter.Select((c, i) => $"{Compte(c)} AS n{i}"))} FROM dbo.{SqlNom.Q(table)}) AS s";
        LectureV2.ExigerLecture(sql);
        await using var cmd = new SqlCommand(sql, v2) { CommandTimeout = 0 };
        await using var l = await cmd.ExecuteReaderAsync(ct);
        await l.ReadAsync(ct);
        for (var i = 0; i < aCompter.Count; i++)
            if (l.GetInt64(i) is > 0 and var n)
            {
                var c = aCompter[i];
                ecart(cible, $"colonne {c.Nom}", $"{n} valeur(s)", null, ecartees.TryGetValue(c.Nom, out var e)
                    ? $"{table}.{c.Nom} est ecartee ({e.Raison}), mais elle porte {n} valeur(s) que la carte n'a pas prevues dans ce greffe"
                    : $"{table}.{c.Nom} porte {n} valeur(s) et n'est ni reprise ni ecartee : la reprendre, ou l'ecarter avec sa raison (OrigineV2.ColonnesEcartees)");
            }
    }
}
