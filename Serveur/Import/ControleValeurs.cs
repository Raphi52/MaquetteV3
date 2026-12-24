using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Import;

/// <summary>
/// LE CONTROLE DES VALEURS (lot 15 du plan-ed72ac5b, 21/12/2026) : chaque colonne reprise, ligne par ligne (par IdV2), entre la V2 relue et la V3.
/// La valeur V2 vient de la colonne que la CARTE nomme (<see cref="OrigineV2"/>), jamais de la source de l'import.
///
///  1. UNE EMPREINTE PAR TRANCHE d'IdV2 (10 000 identifiants, ou une part des cles en texte), calculee par SQL Server des deux cotes : chaque
///     valeur mise sous une forme unique (<see cref="Forme"/>), SHA-256 de la ligne, somme des empreintes. Une table de millions de lignes se
///     compare en deux lectures, sans qu'une ligne passe par le reseau.
///  2. LE DETAIL des seules tranches qui different : les lignes absentes ou en trop, et par colonne 10 lignes avec leurs deux valeurs.
///  3. L'INVERSION : une colonne qui differe est comparee aux AUTRES colonnes V2 du meme type ; si l'une porte exactement les valeurs de la
///     colonne V3, l'ecart la nomme.
///
/// CE QUI EST EGAL (a la precision du type V3) : un texte caractere pour caractere, blancs de fin et casse compris ; une date a la precision de la
/// colonne V3, et une heure perdue par une colonne date est un ecart ; un nombre a l'echelle de la colonne V3 ; un fichier par son empreinte ; un
/// lien par la ligne visee. Une conversion voulue se declare (<see cref="Conversion"/>) ; sinon elle est un ecart.
/// </summary>
internal static class ControleValeurs
{
    /// <summary>Identifiants par tranche (cle entiere) ; parts d'une cle en texte, reparties par empreinte.</summary>
    private const int ParTranche = 10_000, PartsTexte = 512;

    /// <summary>Lignes citees par ecart ; lignes relues au plus pour le detail (une tranche au moins).</summary>
    private const int Citees = 10, LignesDetaillees = 20_000;

    /// <summary>Un texte dont la colonne V3 est plus etroite que cela se compare en nvarchar borne : en nvarchar(max), SQL Server range chaque valeur de chaque
    /// ligne a part (mesure le 22/12/2026, 61 636 adresses de 17 colonnes, serveur a court de memoire : plus de 170 s et 1 900 pages lues par ligne, 19 s borne). Aucun
    /// ecart n'est cache : une valeur V2 plus longue, coupee ici, reste plus longue que tout ce que la colonne V3 peut porter.</summary>
    private const int TexteBorne = 4000;

    private enum Famille { Texte, Nombre, Date, Heure, Binaire, Autre }

    /// <summary>Une colonne comparee : son expression V2 et V3, mises sous la meme forme.</summary>
    private sealed record Comparee(ColonneReprise Colonne, ColonneV3 V3, string FormeV2, string FormeV3, Func<string, string> FormeDe);

    /// <summary>Un ecart trouve : le controle, une valeur V2, une valeur V3, le detail.</summary>
    internal delegate void Signaler(string controle, string? valeurV2, string? valeurV3, string detail);

    /// <summary>Compare les valeurs d'une regle ; rend le nombre de controles (un par colonne reprise). <paramref name="ajoutees"/> : seulement les lignes que la V3
    /// ne connaissait pas (<see cref="LignesEnPlace.HorsControle"/>, pose sur les deux connexions).</summary>
    public static async Task<int> ControlerAsync(SqlConnection v2, SqlConnection v3, SqlTransaction? tx, RegleImport regle, IReadOnlyList<RegleImport> toutes,
        IReadOnlyDictionary<string, TableV3> catalogue, IReadOnlyDictionary<string, ColonneV2> colonnesV2, bool ajoutees, Signaler ecart, CancellationToken ct)
    {
        var o = regle.Table.Origine!;
        var t = catalogue[regle.Table.Cible];
        var cleEntiere = EstEntier(t.Reprise!.Type);

        // Les deux cotes : la cle, puis chaque colonne sous sa forme.
        var jointures = new List<string>();
        var comparees = new List<Comparee>();
        foreach (var c in o.Colonnes)
        {
            var cible = t.Colonne(c.V3)!;
            var lien = regle.Table.Liens.FirstOrDefault(l => string.Equals(l.Colonne, c.V3, StringComparison.OrdinalIgnoreCase));
            var valeurV3 = "e." + SqlNom.Q(cible.Nom);
            var typeV3 = cible;
            if (lien is not null)
            {
                var cle = t.Cles.First(k => string.Equals(k.Colonne, c.V3, StringComparison.OrdinalIgnoreCase));
                var p = $"p{jointures.Count}";
                jointures.Add($" LEFT JOIN {catalogue[cle.Visee].NomSql} AS {p} ON {p}.{SqlNom.Q(cle.ColonneVisee)} = {valeurV3}");
                valeurV3 = catalogue[cle.Visee].SqlVisee(lien, p);
                typeV3 = catalogue[cle.Visee].ColonneVisee(lien);
            }
            else if (cible.Identite && t.AIdV2 && o.Cles.Count == 1 && string.Equals(c.V2, o.Cles[0], StringComparison.OrdinalIgnoreCase))
                // Le numero V2 qu'une ligne creee dans la V3 a pris : la ligne importee en a recu un neuf (MoteurImport), sa cle V2 reste dans IdV2. Pas un ecart.
                valeurV3 = $"CASE WHEN {valeurV3} <> e.[IdV2] AND EXISTS (SELECT 1 FROM {t.NomSql} AS pris WHERE pris.{SqlNom.Q(cible.Nom)} = e.[IdV2] AND (pris.[IdV2] IS NULL" +
                           $"{(regle.Table.TableV2 is null ? "" : " OR pris.TableV2 <> e.TableV2")})) THEN e.[IdV2] ELSE {valeurV3} END";
            var reunions = lien is null ? null : LiensReunis(lien, t, toutes);
            var typeV2 = c.Conversion is null && c.V2.Length > 0 ? colonnesV2[c.V2] : null;
            string FormeDe(string colonneV2)
            {
                var brute = colonneV2.Length == 0 ? "NULL" : SqlNom.Q(colonneV2);
                var valeur = c.Conversion?.Sql(brute) ?? brute;
                if (reunions is not null) valeur = $"ISNULL((SELECT MAX(reu.IdGardee) FROM ({reunions}) AS reu (IdReunie, IdGardee) WHERE reu.IdReunie = {valeur}), {valeur})";
                var forme = typeV2 is null ? Forme(valeur, FamilleDe(typeV3.Type), typeV3, null, lien is not null)
                                           : Forme(valeur, FamilleDe(typeV2.Type), typeV3, typeV2, lien is not null);
                if (c.Conversion is null || colonneV2.Length == 0) return forme;
                var vides = c.Conversion.SqlVides(brute);
                return $"CASE WHEN {brute} IS NOT NULL AND ({valeur}) IS NULL{(vides is null ? "" : $" AND NOT ({vides})")} " +
                       $"THEN N'(la conversion ne sait pas lire) ' + CAST({brute} AS nvarchar(200)) ELSE {forme} END";
            }
            comparees.Add(new Comparee(c, cible, FormeDe(c.V2), Forme(valeurV3, FamilleDe(typeV3.Type), typeV3, typeV2, lien is not null), FormeDe));
        }

        string Lignes(string cle, IEnumerable<string> formes, string de, string ou)
            => $"SELECT {(cleEntiere ? $"CAST({cle} AS bigint)" : $"CAST({cle} AS nvarchar(400))")} AS k{string.Concat(formes.Select((f, i) => $", {f} AS c{i}"))} FROM {de} WHERE {ou}";
        var lignesV2 = Lignes(o.ExpressionCle, comparees.Select(c => c.FormeV2), o.De, o.Ecrites + (ajoutees ? LignesEnPlace.HorsControle(o.ExpressionCle) : ""));
        var lignesV3 = Lignes("e." + t.SqlReprise, comparees.Select(c => c.FormeV3), $"{t.NomSql} AS e{string.Concat(jointures)}",
                              t.Importees(regle.Table.TableV2 is not null, "e.") + (ajoutees ? LignesEnPlace.HorsControle("e." + t.SqlReprise) : ""));
        var tranche = cleEntiere ? $"s.k / {ParTranche}" : $"ABS(CAST(SUBSTRING(HASHBYTES('SHA2_256', s.k), 1, 4) AS int) % {PartsTexte})";

        // 1. Une empreinte par tranche. Le premier terme est nvarchar(max) : sans lui, SQL Server couperait la ligne a 4 000 caracteres. Chaque valeur
        // porte sa longueur devant elle : « | » dans un texte ne se confond pas avec le separateur, et NULL (sans longueur) n'est pas un texte vide.
        // Des CONCAT a plat (254 arguments au plus chacun) : la meme ligne ecrite en une chaine de « + » se compilait en plusieurs minutes pour les
        // tables larges (mesure le 22/12/2026 : INFO_GREFFE et ses voisines, 400 s de controle dont 5 d'execution).
        var ligne = "CONCAT(CAST(N'' AS nvarchar(max)) COLLATE Latin1_General_BIN2, " + string.Join(", ", new[] { "CAST(s.k AS nvarchar(400)) COLLATE Latin1_General_BIN2" }
            .Concat(comparees.Select((_, i) => $"N'|', DATALENGTH(s.c{i}), N':', s.c{i}").Chunk(60).Select(c => $"CONCAT(CAST(N'' AS nvarchar(max)), {string.Join(", ", c)})"))) + ")";
        string Empreintes(string lignes) =>
            $"SELECT x.t, COUNT_BIG(*), SUM(CAST(CAST(SUBSTRING(x.h, 1, 8) AS bigint) AS decimal(38, 0))), SUM(CAST(CAST(SUBSTRING(x.h, 9, 8) AS bigint) AS decimal(38, 0))) " +
            $"FROM (SELECT {tranche} AS t, HASHBYTES('SHA2_256', {ligne}) AS h FROM ({lignes}) AS s) AS x GROUP BY x.t";
        var e2 = await LireEmpreintesAsync(CommandeV2(v2, Empreintes(lignesV2)), ct);
        var e3 = await LireEmpreintesAsync(CommandeV3(v3, tx, Empreintes(lignesV3), regle.Table.TableV2), ct);
        var differentes = e2.Keys.Union(e3.Keys).Where(k => e2.GetValueOrDefault(k) != e3.GetValueOrDefault(k)).Order().ToList();
        if (differentes.Count == 0) return comparees.Count;

        // 2. Le detail des tranches qui different.
        var absentes = new List<string>();
        var enTrop = new List<string>();
        var differences = comparees.Select(_ => (Nombre: 0L, Exemples: new List<(string Cle, string? V2, string? V3)>())).ToArray();
        long comparables = 0, relues = 0;
        var tranchesRelues = new List<long>();
        var gardees = new Dictionary<string, string?[]>(StringComparer.Ordinal);
        foreach (var tr in differentes)
        {
            if (tranchesRelues.Count > 0 && relues + Math.Max(e2.GetValueOrDefault(tr).Lignes, e3.GetValueOrDefault(tr).Lignes) > LignesDetaillees) break;
            tranchesRelues.Add(tr);
            var l2 = await LireLignesAsync(CommandeV2(v2, $"SELECT s.* FROM ({lignesV2}) AS s WHERE {tranche} = {tr}"), ct);
            var l3 = await LireLignesAsync(CommandeV3(v3, tx, $"SELECT s.* FROM ({lignesV3}) AS s WHERE {tranche} = {tr}", regle.Table.TableV2), ct);
            relues += Math.Max(l2.Count, l3.Count);
            absentes.AddRange(l2.Keys.Where(k => !l3.ContainsKey(k)));
            enTrop.AddRange(l3.Keys.Where(k => !l2.ContainsKey(k)));
            foreach (var cle in l2.Keys.Where(l3.ContainsKey).OrderBy(k => k.Length).ThenBy(k => k, StringComparer.Ordinal))
            {
                comparables++;
                gardees[cle] = l3[cle];
                for (var i = 0; i < comparees.Count; i++)
                {
                    if (string.Equals(l2[cle][i], l3[cle][i], StringComparison.Ordinal)) continue;
                    differences[i].Nombre++;
                    if (differences[i].Exemples.Count < Citees) differences[i].Exemples.Add((cle, l2[cle][i], l3[cle][i]));
                }
            }
        }
        var reste = differentes.Count - tranchesRelues.Count;
        var auMoins = reste > 0 ? "au moins " : "";
        if (absentes.Count + enTrop.Count > 0)
            ecart("lignes par IdV2", absentes.Count == 0 ? null : absentes[0], enTrop.Count == 0 ? null : enTrop[0],
                string.Join(" ; ", new[]
                {
                    absentes.Count == 0 ? null : $"{auMoins}{absentes.Count} ligne(s) de {o.Table} sans ligne V3 : IdV2 {Liste(absentes)}",
                    enTrop.Count == 0 ? null : $"{auMoins}{enTrop.Count} ligne(s) V3 sans ligne de {o.Table} : IdV2 {Liste(enTrop)}",
                }.OfType<string>()));

        for (var i = 0; i < comparees.Count; i++)
        {
            var (nombre, exemples) = differences[i];
            if (nombre == 0) continue;
            var c = comparees[i];
            var origine = c.Colonne.V2.Length == 0 ? "valeur calculee" : $"{o.Table}.{c.Colonne.V2}";
            var paires = exemples.Select(x => (x.Cle, Textes: CiterPaire(x.V2, x.V3))).ToList();
            var detail = $"{origine} : {auMoins}{nombre} ligne(s) differente(s) sur {comparables} comparee(s) : " +
                         string.Join(" ; ", paires.Select(x => $"IdV2 {x.Cle} : V2 {x.Textes.V2}, V3 {x.Textes.V3}")) + (nombre > exemples.Count ? " ; ..." : "");
            // 3. L'inversion : une autre colonne V2 du meme type porte-t-elle les valeurs de la colonne V3 ?
            var inversees = await InversionAsync(v2, o, colonnesV2, c, i, gardees, tranchesRelues, tranche, cleEntiere, ct);
            if (inversees.Count > 0)
                detail += $" ; INVERSION : {t.Nom}.{c.V3.Nom} porte les valeurs de {string.Join(", ", inversees.Select(n => $"{o.Table}.{n}"))} sur les {comparables} ligne(s) comparee(s), la carte dit {c.Colonne.V2}";
            ecart($"valeurs {c.V3.Nom}", paires[0].Textes.V2, paires[0].Textes.V3, detail);
        }
        if (reste > 0)
            ecart("valeurs (tranches)", $"{e2.Count} tranche(s)", $"{differentes.Count} differente(s)",
                  $"{differentes.Count} tranche(s) d'IdV2 different ; {tranchesRelues.Count} detaillee(s) ci-dessus, {reste} non relue(s) : corriger, puis relancer le controle");
        return comparees.Count;
    }

    /// <summary>Les colonnes V2 du meme type que la colonne declaree, qui portent sur TOUTES les lignes relues la valeur de la colonne V3.</summary>
    private static async Task<List<string>> InversionAsync(SqlConnection v2, OrigineV2 o, IReadOnlyDictionary<string, ColonneV2> colonnesV2, Comparee c, int rang,
        Dictionary<string, string?[]> lignesV3, List<long> tranches, string tranche, bool cleEntiere, CancellationToken ct)
    {
        if (c.Colonne.V2.Length == 0 || !lignesV3.Values.Any(l => l[rang] is not null)) return [];
        var type = colonnesV2[c.Colonne.V2].Type;
        var candidates = colonnesV2.Values.Where(x => x.Type == type && !string.Equals(x.Nom, c.Colonne.V2, StringComparison.OrdinalIgnoreCase)).Select(x => x.Nom).ToList();
        if (candidates.Count == 0) return [];
        var sql = $"SELECT s.* FROM (SELECT {(cleEntiere ? $"CAST({o.ExpressionCle} AS bigint)" : $"CAST({o.ExpressionCle} AS nvarchar(400))")} AS k" +
                  $"{string.Concat(candidates.Select((n, i) => $", {c.FormeDe(n)} AS c{i}"))} FROM {o.De} WHERE {o.Ecrites}) AS s WHERE {tranche} IN ({string.Join(", ", tranches)})";
        var l2 = await LireLignesAsync(CommandeV2(v2, sql), ct);
        return [.. candidates.Where((_, i) => lignesV3.All(l => l2.TryGetValue(l.Key, out var valeurs) && string.Equals(valeurs[i], l.Value[rang], StringComparison.Ordinal)))];
    }

    /// <summary>Les reunions qui deplacent un lien : la ligne que la V2 designe est portee en V3 par une autre (null : la table visee n'en a pas).</summary>
    internal static string? LiensReunis(LienImport lien, TableV3 t, IReadOnlyList<RegleImport> toutes)
    {
        var visee = t.Cles.First(k => string.Equals(k.Colonne, lien.Colonne, StringComparison.OrdinalIgnoreCase)).Visee;
        var regles = toutes.Where(r => string.Equals(r.Table.Cible, visee, StringComparison.OrdinalIgnoreCase) && r.Table.Origine is { Reunions.Count: > 0 }).Select(r => r.Table);
        var sources = (lien.EstSelonLaLigne
            ? regles.SelectMany(r => r.Origine!.Reunions.Select(u => $"SELECT CONCAT(N'{r.TableV2}|', d.IdReunie), CONCAT(N'{u.TableV2Gardee ?? r.TableV2}|', d.IdGardee) FROM ({u.SourceV2}) AS d (IdReunie, IdGardee)"))
            : regles.Where(r => r.TableV2 == lien.TableV2Visee).Select(r => r.Origine!.SourceReunions)).ToList();
        return sources.Count == 0 ? null : string.Join(" UNION ALL ", sources);
    }

    // ------------------------------------------------------------------------------------------------------------------- La forme unique

    private static bool EstEntier(string type) => type is "int" or "bigint" or "smallint" or "tinyint" or "bit";

    private static Famille FamilleDe(string type) => type switch
    {
        "varchar" or "char" or "text" or "nvarchar" or "nchar" or "ntext" or "sysname" => Famille.Texte,
        "int" or "bigint" or "smallint" or "tinyint" or "bit" or "decimal" or "numeric" or "money" or "smallmoney" or "real" or "float" => Famille.Nombre,
        "date" or "datetime" or "smalldatetime" or "datetime2" => Famille.Date,
        "time" => Famille.Heure,
        "binary" or "varbinary" or "image" or "timestamp" => Famille.Binaire,
        _ => Famille.Autre,
    };

    /// <summary>
    /// Une valeur mise en texte de la meme facon des deux cotes. <paramref name="typeV3"/> donne la precision (l'echelle d'un nombre, la fraction
    /// d'une seconde) ; <paramref name="typeV2"/> (null : une conversion declaree, qui rend le type V3) dit ce que la V2 porte de plus : des
    /// decimales qu'un entier V3 perdrait restent visibles. Un lien se compare comme SQL Server le joint (casse et blancs de fin ignores).
    /// </summary>
    private static string Forme(string valeur, Famille famille, ColonneV3 typeV3, ColonneV2? typeV2, bool lien)
    {
        switch (famille)
        {
            case Famille.Texte:
                // Un seul classement pour toutes les colonnes : une table V2 qui en melange deux ne se laisse pas mettre bout a bout.
                var texte = $"CAST({valeur} AS nvarchar({(typeV3.Largeur < TexteBorne ? $"{TexteBorne}" : "max")}))";
                return $"{(lien ? $"UPPER(RTRIM({texte}))" : texte)} COLLATE Latin1_General_BIN2";
            case Famille.Nombre:
                var echelle = typeV3.Type is "decimal" or "numeric" ? typeV3.Echelle
                    : typeV2 is null || EstEntier(typeV2.Type) || FamilleDe(typeV2.Type) != Famille.Nombre ? 0
                    : typeV2.Type is "real" or "float" ? 6 : typeV2.Echelle;
                return $"CAST(CAST({valeur} AS decimal(38, {echelle})) AS nvarchar(60))";
            case Famille.Date:
                // « 2026-01-08 10:00:00.003 » coupe a la precision V3. Une colonne V3 « date » garde l'heure V2 dans la comparaison : la perdre est un ecart.
                var garde = typeV3.Type == "datetime2" && typeV3.Echelle < 3 ? typeV3.Echelle == 0 ? 19 : 20 + typeV3.Echelle : 23;
                return $"LEFT(CONVERT(nvarchar(23), CAST({valeur} AS datetime2(3)), 121), {garde})";
            case Famille.Heure:
                return $"CAST(CAST({valeur} AS time(3)) AS nvarchar(20))";
            case Famille.Binaire:
                return $"CONVERT(nvarchar(64), HASHBYTES('SHA2_256', CAST({valeur} AS varbinary(max))), 2)";
            default:
                return $"CAST({valeur} AS nvarchar(max)) COLLATE Latin1_General_BIN2";
        }
    }

    // ------------------------------------------------------------------------------------------------------------------- Les lectures

    private static SqlCommand CommandeV2(SqlConnection v2, string sql)
    {
        LectureV2.ExigerLecture(sql);
        return new SqlCommand(sql, v2) { CommandTimeout = 0 };
    }

    private static SqlCommand CommandeV3(SqlConnection v3, SqlTransaction? tx, string sql, string? tableV2)
    {
        var cmd = new SqlCommand(sql, v3, tx) { CommandTimeout = 0 };
        if (tableV2 is not null) cmd.Parameters.Add(new SqlParameter("@tableV2", System.Data.SqlDbType.NVarChar, 128) { Value = tableV2 });
        return cmd;
    }

    private static async Task<Dictionary<long, (long Lignes, decimal A, decimal B)>> LireEmpreintesAsync(SqlCommand cmd, CancellationToken ct)
    {
        var empreintes = new Dictionary<long, (long, decimal, decimal)>();
        await using (cmd)
        await using (var l = await cmd.ExecuteReaderAsync(ct))
            while (await l.ReadAsync(ct))
                empreintes[Convert.ToInt64(l.GetValue(0), CultureInfo.InvariantCulture)] = (l.GetInt64(1), l.GetDecimal(2), l.GetDecimal(3));
        return empreintes;
    }

    /// <summary>Les lignes par cle. Une cle V2 en double (table V2 sans cle primaire) garde sa premiere ligne : l'autre est refusee par l'index
    /// unique d'IdV2, et le nombre de lignes le dit.</summary>
    private static async Task<Dictionary<string, string?[]>> LireLignesAsync(SqlCommand cmd, CancellationToken ct)
    {
        var lignes = new Dictionary<string, string?[]>(StringComparer.Ordinal);
        await using (cmd)
        await using (var l = await cmd.ExecuteReaderAsync(ct))
            while (await l.ReadAsync(ct))
            {
                var valeurs = new string?[l.FieldCount - 1];
                for (var i = 0; i < valeurs.Length; i++) valeurs[i] = l.IsDBNull(i + 1) ? null : l.GetString(i + 1);
                lignes.TryAdd(l.IsDBNull(0) ? "NULL" : ValeurImport.Exacte(l.GetValue(0))!, valeurs);
            }
        return lignes;
    }

    // ------------------------------------------------------------------------------------------------------------------- Les citations

    internal static string Liste(IReadOnlyCollection<string> cles)
        => string.Join(", ", cles.OrderBy(k => k.Length).ThenBy(k => k, StringComparer.Ordinal).Take(Citees)) + (cles.Count > Citees ? ", ..." : "");

    /// <summary>Deux valeurs citees cote a cote ; un texte long est cite autour de sa premiere difference, avec sa longueur.</summary>
    private static (string V2, string V3) CiterPaire(string? v2, string? v3)
    {
        const int Large = 60;
        var debut = 0;
        if (v2 is not null && v3 is not null)
        {
            while (debut < v2.Length && debut < v3.Length && v2[debut] == v3[debut]) debut++;
            debut = Math.Max(0, debut - 20);
        }
        string Citer(string? v)
        {
            if (v is null) return "NULL";
            if (v.EndsWith(" 00:00:00.000", StringComparison.Ordinal)) v = v[..10];
            if (v.Length <= Large) return $"« {v} »";
            var extrait = v.Substring(Math.Min(debut, v.Length), Math.Min(Large, v.Length - Math.Min(debut, v.Length)));
            return $"« {(debut > 0 ? "…" : "")}{extrait}{(debut + Large < v.Length ? "…" : "")} » ({v.Length} caracteres)";
        }
        return (Citer(v2), Citer(v3));
    }
}
