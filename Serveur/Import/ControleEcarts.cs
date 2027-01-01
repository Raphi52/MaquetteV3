using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Import;

/// <summary>
/// LE CONTROLE DES ECARTS (lots 3 et 15 du plan plan-ed72ac5b) : pour chaque table neuve, ce que sa regle declare egal a la V2 est relu des
/// deux cotes et compare : le nombre de lignes, les sommes, les numeros legaux, les liens, CHAQUE VALEUR de chaque colonne reprise
/// (<see cref="ControleValeurs"/>), le compteur des identifiants ; puis, depuis la table V2, que chacune de ses lignes et de ses colonnes a une
/// place (<see cref="ControleOrigines"/>). Cote V2 : l'instantane. Cote V3 : les lignes importees de la cible (sa cle de reprise renseignee, et sa
/// <c>TableV2</c>), dans la transaction de l'import s'il y en a une (le controle voit ce qui va etre valide, ou annule). Un ecart nomme la
/// table, le controle, les deux valeurs, et pour un ensemble ce qui manque et ce qui est en trop.
/// </summary>
internal static class ControleEcarts
{
    /// <summary>Valeurs citees par ecart d'ensemble (numeros, liens) ; le nombre total est toujours dit.</summary>
    private const int Citees = 10;

    /// <param name="regles">Les regles controlees ; <paramref name="toutes"/> : toutes les regles declarees (une ligne V2 peut etre prise ailleurs).</param>
    /// <param name="horsControle">Les regles dont la table etait deja la (<see cref="LignesEnPlace"/>), et leurs cles V2 deja connues : seules les autres lignes sont
    /// comparees, une par une et valeur par valeur. Un nombre, une somme ou un ensemble de la table entiere y melerait ce que les agents ont change.</param>
    /// <returns>Les ecarts, et le nombre de controles faits par domaine.</returns>
    public static async Task<(List<Ecart> Ecarts, Dictionary<string, int> Controles)> ControlerAsync(SqlConnection v2, SqlConnection v3, SqlTransaction? tx,
        IReadOnlyList<RegleImport> regles, IReadOnlyList<RegleImport> toutes, IReadOnlyDictionary<string, TableV3> catalogue,
        IReadOnlyDictionary<string, Dictionary<string, ColonneV2>> catalogueV2, IReadOnlyDictionary<RegleImport, HashSet<string>> horsControle, CancellationToken ct)
    {
        var ecarts = new List<Ecart>();
        var parDomaine = regles.Select(r => r.Domaine).Distinct().ToDictionary(d => d, _ => 0);
        foreach (var r in regles)
        {
            var controles = 0;
            var t = catalogue[r.Table.Cible];
            var tableV2 = r.Table.TableV2;
            var filtre = t.Importees(tableV2 is not null);
            void Ecart(string controle, string? valeurV2, string? valeurV3, string detail) => ecarts.Add(new Ecart(r.Domaine, r.Table.Nom, controle, valeurV2, valeurV3, detail));

            var ajoutees = horsControle.TryGetValue(r, out var hors);
            if (ajoutees)
            {
                await LignesEnPlace.PoserHorsControleAsync(v2, null, hors!, ct);
                await LignesEnPlace.PoserHorsControleAsync(v3, tx, hors!, ct);
            }

            // Le nombre de lignes. D'une table qui a recu des lignes, les valeurs, plus bas, le disent : une ligne absente ou en trop y est un ecart.
            if (!ajoutees)
            {
                controles++;
                var n2 = Convert.ToInt64(await ValeurV2Async(v2, r.Table.Lignes, ct) ?? 0L, CultureInfo.InvariantCulture);
                var n3 = Convert.ToInt64(await ValeurV3Async(v3, tx, $"SELECT COUNT_BIG(*) FROM {t.NomSql} WHERE {filtre};", tableV2, ct) ?? 0L, CultureInfo.InvariantCulture);
                if (n2 != n3)
                    Ecart("lignes", n2.ToString(CultureInfo.InvariantCulture), n3.ToString(CultureInfo.InvariantCulture),
                          $"{n2} ligne(s) dans la V2, {n3} dans la V3 : {Math.Abs(n2 - n3)} {(n3 < n2 ? "perdue(s)" : "en trop")}");
            }

            // Les codes ajoutes a la liste : la base doit les porter, sinon une cle etrangere refuserait la prochaine ligne.
            if (t.CodesAjoutes.Count > 0)
            {
                controles++;
                var portes = (await ListeV3Async(v3, tx, $"SELECT {t.SqlReprise} FROM {t.NomSql};", null, 1, ct)).Select(c => c?.TrimEnd(' ')).ToHashSet(StringComparer.OrdinalIgnoreCase);
                if (t.CodesAjoutes.Where(c => !portes.Contains(c.Code)).ToList() is { Count: > 0 } manquants)
                    Ecart("codes hors liste", $"{t.CodesAjoutes.Count} code(s)", $"{t.CodesAjoutes.Count - manquants.Count} code(s)",
                          $"code(s) absent(s) de {t.Nom} : {string.Join(" ; ", manquants.Select(c => $"« {c.Code} », {c.Raison}"))}");
            }

            // La somme de chaque montant (une somme vide vaut 0 des deux cotes).
            foreach (var s in ajoutees ? [] : r.Table.Sommes)
            {
                controles++;
                var s2 = Decimal(await ValeurV2Async(v2, s.SourceV2, ct));
                var s3 = Decimal(await ValeurV3Async(v3, tx, $"SELECT SUM({SqlNom.Q(s.Colonne)}) FROM {t.NomSql} WHERE {filtre};", tableV2, ct));
                if (s2 != s3)
                    Ecart($"somme {s.Colonne}", Texte(s2), Texte(s3), $"somme V2 {Texte(s2)}, somme V3 {Texte(s3)} (difference {Texte(s3 - s2)})");
            }

            // La somme de chaque groupe : les lignes de CHAQUE facture, les ventilations de CHAQUE encaissement, au centime.
            foreach (var g in ajoutees ? [] : r.Table.SommesParGroupe)
            {
                controles++;
                var l2 = await ListeV2Async(v2, g.SourceV2, 2, ct);
                var l3 = await ListeV3Async(v3, tx, $"SELECT par.Groupe, CAST(SUM(par.Montant) AS decimal(38,4)) FROM (SELECT {g.GroupeV3} AS Groupe, e.{SqlNom.Q(g.Colonne)} AS Montant FROM {t.NomSql} AS e " +
                    $"WHERE {t.Importees(tableV2 is not null, "e.")}) AS par GROUP BY par.Groupe;", tableV2, 2, ct);
                if (Difference(l2, l3, StringComparer.OrdinalIgnoreCase) is { } d)
                    Ecart($"somme {g.Colonne} par {g.Groupe}", $"{l2.Count} groupe(s)", $"{l3.Count} groupe(s)", d + $" (paire : {g.Groupe} -> somme)");
            }

            // L'ensemble des numeros legaux, caractere pour caractere (regles.md R10 : ni espace retire ni zero ajoute).
            foreach (var n in ajoutees ? [] : r.Table.Numeros)
            {
                controles++;
                var l2 = await ListeV2Async(v2, n.SourceV2, 1, ct);
                var l3 = await ListeV3Async(v3, tx, $"SELECT {SqlNom.Q(n.Colonne)} FROM {t.NomSql} WHERE {filtre};", tableV2, 1, ct);
                if (Difference(l2, l3, StringComparer.Ordinal) is { } d)
                    Ecart($"numeros {n.Colonne}", $"{l2.Count} numero(s)", $"{l3.Count} numero(s)", d);
            }

            // Les liens : chaque ligne vise, dans la V3 par sa cle etrangere, la ligne dont l'IdV2 est celle que la V2 designe (ou celle a laquelle
            // cette ligne V2 a ete reunie).
            foreach (var l in ajoutees ? [] : r.Table.Liens)
            {
                controles++;
                var cle = t.Cles.First(k => string.Equals(k.Colonne, l.Colonne, StringComparison.OrdinalIgnoreCase));
                var visee = catalogue[cle.Visee];
                var gardees = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                if (ControleValeurs.LiensReunis(l, t, toutes) is { } reunions)
                    await LirePairesAsync(v2, $"SELECT reu.IdReunie, reu.IdGardee FROM ({reunions}) AS reu (IdReunie, IdGardee)", gardees, ct);
                var l2 = await ListeV2Async(v2, l.SourceV2, 2, ct, v => ValeurImport.Cle(v) is { } k ? gardees.GetValueOrDefault(k, k) : null);
                var l3 = await ListeV3Async(v3, tx,
                    $"SELECT e.{t.SqlReprise}, {visee.SqlVisee(l, "p")} FROM {t.NomSql} e LEFT JOIN {visee.NomSql} p ON p.{SqlNom.Q(cle.ColonneVisee)} = e.{SqlNom.Q(cle.Colonne)} " +
                    $"WHERE {t.Importees(tableV2 is not null, "e.")};", tableV2, 2, ct);
                if (Difference(l2, l3, StringComparer.OrdinalIgnoreCase) is { } d)
                    Ecart($"liens {l.Colonne}", $"{l2.Count} lien(s)", $"{l3.Count} lien(s)", d + $" (paire : IdV2 de la ligne -> IdV2 de la ligne visee dans {visee.Nom})");
            }

            // Les reunions : chaque ligne V2 reunie a une autre est inscrite avec la ligne V3 qui porte celle-ci (imp.Correspondance).
            if (r.Table.Origine!.Reunions.Count > 0)
            {
                controles++;
                var l2 = await ListeV2Async(v2, $"SELECT reu.IdReunie, reu.IdGardee FROM ({r.Table.Origine.SourceReunions}) AS reu (IdReunie, IdGardee){(ajoutees ? " WHERE 1 = 1" + LignesEnPlace.HorsControle("reu.IdReunie") : "")}", 2, ct);
                var l3 = await ListeV3Async(v3, tx,
                    $"SELECT c.IdV2, e.{t.SqlReprise} FROM imp.Correspondance c LEFT JOIN {t.NomSql} e ON e.{SqlNom.Q(t.ClePrimaire!)} = c.IdV3 " +
                    $"WHERE c.TableV3 = @cible AND c.TableV2 = @tableV2 AND c.Sort = N'Reunie'{(ajoutees ? LignesEnPlace.HorsControle("c.IdV2") : "")};", r.Table.Etiquette, 2, ct, cible: r.Table.Cible);
                if (Difference(l2, l3, StringComparer.OrdinalIgnoreCase) is { } d)
                    Ecart("reunions", $"{l2.Count} ligne(s)", $"{l3.Count} ligne(s)", d + " (paire : IdV2 de la ligne reunie -> IdV2 de la ligne gardee)");
            }

            // Chaque valeur de chaque colonne reprise.
            controles += await ControleValeurs.ControlerAsync(v2, v3, tx, r, toutes, catalogue, catalogueV2[r.Table.Origine.Table], ajoutees, Ecart, ct);

            // Le compteur : le prochain identifiant automatique n'a jamais servi, ni en V3 ni en V2 (la V2 a pu en donner un, puis supprimer la ligne).
            if (t.Identite is { } id)
            {
                controles++;
                var plusGrand = Entier(await ValeurV3Async(v3, tx, $"SELECT MAX({SqlNom.Q(id.Nom)}) FROM {t.NomSql};", null, ct));
                var dernierV2 = r.Table.ReprendIdentifiant ? await DernierIdentifiantV2Async(v2, r.Table.Origine, id.Nom, ct) : 0;
                var prochain = Entier(await ValeurV3Async(v3, tx, ProchainIdentifiant(t), null, ct));
                if (prochain <= Math.Max(plusGrand, dernierV2))
                    Ecart($"compteur {id.Nom}", Math.Max(plusGrand, dernierV2).ToString(CultureInfo.InvariantCulture), prochain.ToString(CultureInfo.InvariantCulture),
                          $"la prochaine ligne de {t.Nom} recevrait le numero {prochain}, deja donne : dernier numero {(dernierV2 > plusGrand ? $"de la V2 {dernierV2} (sa ligne a pu etre supprimee)" : $"en place {plusGrand}")}");
            }
            parDomaine[r.Domaine] += controles;
        }

        // Depuis la V2 : aucune ligne perdue ni comptee deux fois entre plusieurs tables neuves, aucune colonne qui porte une valeur laissee de cote.
        foreach (var g in regles.GroupBy(r => r.Domaine))
            parDomaine[g.Key] += await ControleOrigines.ControlerAsync(v2, [.. g], toutes, catalogueV2, (table, controle, valeurV2, valeurV3, detail)
                => ecarts.Add(new Ecart(g.Key, table, controle, valeurV2, valeurV3, detail)), ct);
        return (ecarts, parDomaine);
    }

    /// <summary>Le numero que recevrait la prochaine ligne de la table : une table qui n'en a jamais donne donne sa graine, les autres la suivante.</summary>
    internal static string ProchainIdentifiant(TableV3 t)
        => $"SELECT IDENT_CURRENT(N'{t.Nom}') + CASE WHEN (SELECT last_value FROM sys.identity_columns WHERE object_id = OBJECT_ID(N'{t.Nom}')) IS NULL THEN 0 ELSE IDENT_INCR(N'{t.Nom}') END;";

    /// <summary>Le dernier numero que la V2 a donne dans la colonne reprise comme identifiant, meme si sa ligne a ete supprimee depuis ; 0 si la
    /// colonne V2 n'est pas numerotee par SQL Server.</summary>
    internal static async Task<long> DernierIdentifiantV2Async(SqlConnection v2, OrigineV2 origine, string identifiant, CancellationToken ct)
    {
        var colonne = origine.Colonnes.First(c => string.Equals(c.V3, identifiant, StringComparison.OrdinalIgnoreCase)).V2;
        const string sql = "SELECT CAST(last_value AS bigint) FROM sys.identity_columns WHERE object_id = OBJECT_ID(@table) AND name = @colonne";
        LectureV2.ExigerLecture(sql);
        await using var cmd = new SqlCommand(sql, v2);
        cmd.Parameters.Add(new SqlParameter("@table", System.Data.SqlDbType.NVarChar, 300) { Value = $"dbo.{SqlNom.Q(origine.Table)}" });
        cmd.Parameters.Add(new SqlParameter("@colonne", System.Data.SqlDbType.NVarChar, 128) { Value = colonne });
        return Entier(await cmd.ExecuteScalarAsync(ct));
    }

    private static long Entier(object? v) => v is null or DBNull ? 0 : Convert.ToInt64(v, CultureInfo.InvariantCulture);

    private static async Task LirePairesAsync(SqlConnection v2, string sql, Dictionary<string, string> paires, CancellationToken ct)
    {
        LectureV2.ExigerLecture(sql);
        await using var cmd = new SqlCommand(sql, v2) { CommandTimeout = 0 };
        await using var l = await cmd.ExecuteReaderAsync(ct);
        while (await l.ReadAsync(ct)) paires[ValeurImport.Cle(l.GetValue(0))!] = ValeurImport.Cle(l.GetValue(1))!;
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
        string? cible = null)
    {
        await using var cmd = new SqlCommand(sql, v3, tx) { CommandTimeout = 0 };
        if (tableV2 is not null) cmd.Parameters.Add(new SqlParameter("@tableV2", System.Data.SqlDbType.NVarChar, 128) { Value = tableV2 });
        if (cible is not null) cmd.Parameters.Add(new SqlParameter("@cible", System.Data.SqlDbType.NVarChar, 128) { Value = cible });
        return await LireAsync(cmd, colonnes, ValeurImport.Cle, ct);
    }

    /// <summary>Une colonne : la valeur exacte. Deux : « cle -> cle visee », chacune comparee comme SQL Server la joint (<paramref name="seconde"/>).</summary>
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
