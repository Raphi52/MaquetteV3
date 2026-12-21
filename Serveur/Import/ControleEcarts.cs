using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Import;

/// <summary>
/// LE CONTROLE DES ECARTS (lot 3 du plan plan-ed72ac5b) : pour chaque table neuve, ce que sa regle declare egal a la V2 est relu des
/// deux cotes et compare. Cote V2 : le SELECT de la regle, dans l'instantane. Cote V3 : les lignes importees de la cible
/// (<c>IdV2 IS NOT NULL</c>, et sa <c>TableV2</c>), dans la transaction de l'import s'il y en a une (le controle voit ce qui va etre
/// valide, ou annule). Un ecart nomme la table, le controle, les deux valeurs, et pour un ensemble ce qui manque et ce qui est en trop.
/// </summary>
internal static class ControleEcarts
{
    /// <summary>Valeurs citees par ecart d'ensemble (numeros, liens) ; le nombre total est toujours dit.</summary>
    private const int Citees = 10;

    public static async Task<(List<Ecart> Ecarts, int Controles)> ControlerAsync(SqlConnection v2, SqlConnection v3, SqlTransaction? tx, string domaine,
        IReadOnlyList<RegleImport> regles, IReadOnlyDictionary<string, TableV3> catalogue, CancellationToken ct)
    {
        var ecarts = new List<Ecart>();
        var controles = 0;
        foreach (var r in regles)
        {
            var t = catalogue[r.Table.Cible];
            var tableV2 = r.Table.TableV2;
            var filtre = "IdV2 IS NOT NULL" + (tableV2 is null ? "" : " AND TableV2 = @tableV2");
            void Ecart(string controle, string? valeurV2, string? valeurV3, string detail) => ecarts.Add(new Ecart(domaine, r.Table.Nom, controle, valeurV2, valeurV3, detail));

            // Le nombre de lignes.
            controles++;
            var n2 = Convert.ToInt64(await ValeurV2Async(v2, r.Table.Lignes, ct) ?? 0L, CultureInfo.InvariantCulture);
            var n3 = Convert.ToInt64(await ValeurV3Async(v3, tx, $"SELECT COUNT_BIG(*) FROM {t.NomSql} WHERE {filtre};", tableV2, ct) ?? 0L, CultureInfo.InvariantCulture);
            if (n2 != n3)
                Ecart("lignes", n2.ToString(CultureInfo.InvariantCulture), n3.ToString(CultureInfo.InvariantCulture),
                      $"{n2} ligne(s) dans la V2, {n3} dans la V3 : {Math.Abs(n2 - n3)} {(n3 < n2 ? "perdue(s)" : "en trop")}");

            // La somme de chaque montant (une somme vide vaut 0 des deux cotes).
            foreach (var s in r.Table.Sommes)
            {
                controles++;
                var s2 = Decimal(await ValeurV2Async(v2, s.SourceV2, ct));
                var s3 = Decimal(await ValeurV3Async(v3, tx, $"SELECT SUM({TableV3.Q(s.Colonne)}) FROM {t.NomSql} WHERE {filtre};", tableV2, ct));
                if (s2 != s3)
                    Ecart($"somme {s.Colonne}", Texte(s2), Texte(s3), $"somme V2 {Texte(s2)}, somme V3 {Texte(s3)} (difference {Texte(s3 - s2)})");
            }

            // L'ensemble des numeros legaux, caractere pour caractere (regles.md R10 : ni espace retire ni zero ajoute).
            foreach (var n in r.Table.Numeros)
            {
                controles++;
                var l2 = await ListeV2Async(v2, n.SourceV2, 1, ct);
                var l3 = await ListeV3Async(v3, tx, $"SELECT {TableV3.Q(n.Colonne)} FROM {t.NomSql} WHERE {filtre};", tableV2, 1, ct);
                if (Difference(l2, l3, StringComparer.Ordinal) is { } d)
                    Ecart($"numeros {n.Colonne}", $"{l2.Count} numero(s)", $"{l3.Count} numero(s)", d);
            }

            // Les liens : chaque ligne vise, dans la V3 par sa cle etrangere, la ligne dont l'IdV2 est celle que la V2 designe.
            foreach (var l in r.Table.Liens)
            {
                controles++;
                var cle = t.Cles.First(k => string.Equals(k.Colonne, l.Colonne, StringComparison.OrdinalIgnoreCase));
                var visee = catalogue[cle.Visee];
                var l2 = await ListeV2Async(v2, l.SourceV2, 2, ct);
                var l3 = await ListeV3Async(v3, tx,
                    $"SELECT e.IdV2, p.IdV2 FROM {t.NomSql} e LEFT JOIN {visee.NomSql} p ON p.{TableV3.Q(cle.ColonneVisee)} = e.{TableV3.Q(cle.Colonne)} " +
                    $"WHERE e.IdV2 IS NOT NULL{(tableV2 is null ? "" : " AND e.TableV2 = @tableV2")};", tableV2, 2, ct);
                if (Difference(l2, l3, StringComparer.OrdinalIgnoreCase) is { } d)
                    Ecart($"liens {l.Colonne}", $"{l2.Count} lien(s)", $"{l3.Count} lien(s)", d + $" (paire : IdV2 de la ligne -> IdV2 de la ligne visee dans {visee.Nom})");
            }

            // Les jours : chaque ligne garde sa date, au jour pres, sans heure perdue (ValeurImport.Jour).
            foreach (var j in r.Table.Jours)
            {
                controles++;
                var l2 = await ListeV2Async(v2, j.SourceV2, 2, ct, ValeurImport.Jour);
                var l3 = await ListeV3Async(v3, tx, $"SELECT IdV2, {TableV3.Q(j.Colonne)} FROM {t.NomSql} WHERE {filtre};", tableV2, 2, ct, ValeurImport.Jour);
                if (Difference(l2, l3, StringComparer.OrdinalIgnoreCase) is { } d)
                    Ecart($"jours {j.Colonne}", $"{l2.Count} date(s)", $"{l3.Count} date(s)", d + " (paire : IdV2 de la ligne -> sa date)");
            }
        }
        return (ecarts, controles);
    }

    /// <summary>« 2 absent(s) de la V3 : « A », « B » ; 1 en trop dans la V3 : « C » », ou null si les deux ensembles sont egaux
    /// (avec leurs repetitions : un numero en double d'un seul cote est un ecart).</summary>
    internal static string? Difference(IReadOnlyList<string?> v2, IReadOnlyList<string?> v3, StringComparer comparaison)
    {
        const string Nulle = "\0NULL";
        var compte = new Dictionary<string, long>(comparaison);
        foreach (var x in v2) compte[x ?? Nulle] = compte.GetValueOrDefault(x ?? Nulle) + 1;
        foreach (var x in v3) compte[x ?? Nulle] = compte.GetValueOrDefault(x ?? Nulle) - 1;
        var absents = compte.Where(c => c.Value > 0).OrderBy(c => c.Key, StringComparer.Ordinal).ToList();
        var enTrop = compte.Where(c => c.Value < 0).OrderBy(c => c.Key, StringComparer.Ordinal).ToList();
        if (absents.Count == 0 && enTrop.Count == 0) return null;
        static string Citer(IEnumerable<KeyValuePair<string, long>> valeurs)
            => string.Join(", ", valeurs.Take(Citees).Select(v => (v.Key == Nulle ? "NULL" : $"« {v.Key} »") + (Math.Abs(v.Value) > 1 ? $" x{Math.Abs(v.Value)}" : "")))
               + (valeurs.Count() > Citees ? ", ..." : "");
        var parties = new List<string>();
        if (absents.Count > 0) parties.Add($"{absents.Sum(a => a.Value)} absent(s) de la V3 : {Citer(absents)}");
        if (enTrop.Count > 0) parties.Add($"{enTrop.Sum(a => -a.Value)} en trop dans la V3 : {Citer(enTrop)}");
        return string.Join(" ; ", parties);
    }

    private static async Task<object?> ValeurV2Async(SqlConnection v2, string sql, CancellationToken ct)
    {
        LectureV2.ExigerLecture(sql);
        await using var cmd = new SqlCommand(sql, v2) { CommandTimeout = 0 };
        var v = await cmd.ExecuteScalarAsync(ct);
        return v is DBNull ? null : v;
    }

    private static async Task<object?> ValeurV3Async(SqlConnection v3, SqlTransaction? tx, string sql, string? tableV2, CancellationToken ct)
    {
        await using var cmd = new SqlCommand(sql, v3, tx) { CommandTimeout = 0 };
        if (tableV2 is not null) cmd.Parameters.Add(new SqlParameter("@tableV2", System.Data.SqlDbType.NVarChar, 128) { Value = tableV2 });
        var v = await cmd.ExecuteScalarAsync(ct);
        return v is DBNull ? null : v;
    }

    private static async Task<List<string?>> ListeV2Async(SqlConnection v2, string sql, int colonnes, CancellationToken ct, Func<object?, string?>? seconde = null)
    {
        LectureV2.ExigerLecture(sql);
        await using var cmd = new SqlCommand(sql, v2) { CommandTimeout = 0 };
        return await LireAsync(cmd, colonnes, seconde ?? ValeurImport.Cle, ct);
    }

    private static async Task<List<string?>> ListeV3Async(SqlConnection v3, SqlTransaction? tx, string sql, string? tableV2, int colonnes, CancellationToken ct,
        Func<object?, string?>? seconde = null)
    {
        await using var cmd = new SqlCommand(sql, v3, tx) { CommandTimeout = 0 };
        if (tableV2 is not null) cmd.Parameters.Add(new SqlParameter("@tableV2", System.Data.SqlDbType.NVarChar, 128) { Value = tableV2 });
        return await LireAsync(cmd, colonnes, seconde ?? ValeurImport.Cle, ct);
    }

    /// <summary>Une colonne : la valeur exacte. Deux : « cle -> seconde valeur » (cle comparee comme SQL Server la joint ; la seconde par
    /// <paramref name="seconde"/> : une cle visee, ou un jour).</summary>
    private static async Task<List<string?>> LireAsync(SqlCommand cmd, int colonnes, Func<object?, string?> seconde, CancellationToken ct)
    {
        var valeurs = new List<string?>();
        await using var l = await cmd.ExecuteReaderAsync(ct);
        if (l.FieldCount != colonnes)
            throw new RefusImport([$"le controle doit rendre {colonnes} colonne(s), il en rend {l.FieldCount} : {cmd.CommandText}"]);
        while (await l.ReadAsync(ct))
            valeurs.Add(colonnes == 1 ? ValeurImport.Exacte(l.GetValue(0))
                                      : $"{ValeurImport.Cle(l.GetValue(0)) ?? "NULL"} -> {seconde(l.GetValue(1)) ?? "NULL"}");
        return valeurs;
    }

    private static decimal Decimal(object? v) => v is null ? 0m : Convert.ToDecimal(v, CultureInfo.InvariantCulture);

    private static string Texte(decimal d) => d.ToString("0.####", CultureInfo.InvariantCulture);
}

/// <summary>Les valeurs de la V2 et de la V3 mises en texte, pour les comparer et les citer.</summary>
internal static class ValeurImport
{
    /// <summary>Une cle (IdV2) : comparee comme SQL Server la joint sous le classement des bases (casse ignoree, blancs de fin ignores).</summary>
    public static string? Cle(object? v) => v switch
    {
        null or DBNull => null,
        string s => s.TrimEnd(' '),
        IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
        _ => v.ToString(),
    };

    /// <summary>Une date du controle des jours : « 2023-05-17 » si elle n'a pas d'heure, sinon l'instant entier (« 2023-05-17 14:30:00.000 ») --
    /// une date V2 qui porte une heure ne se lit donc jamais egale a un jour V3 (type date) qui l'a perdue.</summary>
    public static string? Jour(object? v) => v switch
    {
        null or DBNull => null,
        DateTime d => d.TimeOfDay == TimeSpan.Zero ? d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : d.ToString("yyyy-MM-dd HH:mm:ss.fffffff", CultureInfo.InvariantCulture),
        DateTimeOffset o => o.ToString("O", CultureInfo.InvariantCulture),
        DateOnly j => j.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        _ => $"(pas une date : {Exacte(v)})",
    };

    /// <summary>Une valeur exacte (numero legal) : telle quelle, blancs compris.</summary>
    public static string? Exacte(object? v) => v switch
    {
        null or DBNull => null,
        string s => s,
        IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
        _ => v.ToString(),
    };
}

/// <summary>Un refus avant ecriture (ou du domaine en cours, annule) : ses motifs, chacun complet.</summary>
internal sealed class RefusImport(IReadOnlyList<string> motifs) : Exception(string.Join(" ; ", motifs))
{
    public IReadOnlyList<string> Motifs { get; } = motifs;
}
