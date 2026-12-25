using System.Data;
using Microsoft.Data.SqlClient;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Import;

/// <summary>
/// CE QUE LA BASE V3 A DEJA RECU, LIGNE PAR LIGNE (lot 25 du plan-ed72ac5b, 23/12/2026). Une base de developpement vit : sa copie V2 recoit des lignes
/// apres un import (Outils/Repetition/CompleterCopie.cs), et ses agents creent, corrigent et suppriment des lignes dans la V3. Le passage suivant
/// (<see cref="OptionsImport.SeulementNouveaux"/>) AJOUTE aux tables deja importees les lignes V2 que la V3 ne connait pas, et ne touche a aucune autre.
///
/// CONNUE : la ligne est dans la table neuve, ou imp.Correspondance dit qu'elle y est entree (reprise ou reunie). Une ligne importee puis supprimee dans
/// la V3 est connue : elle ne revient pas. Une ligne ecartee par sa regle ne l'est pas : une adresse que rien ne visait entre le jour ou une fiche la vise.
///
/// fix-ok: cause mesuree le 22/12/2026 (imp.Import 15 de la base partagee) : 13 entreprises ajoutees a la copie apres l'import de rcs.Identite, jamais
/// importees ; RCS-005 jouee, leurs 13 dossiers rejetes, le domaine rcs annule, rcs.Dossier vide.
/// </summary>
internal static class LignesEnPlace
{
    /// <summary>Pourquoi une ligne V2 n'entre pas : celle qu'elle vise a ete supprimee dans la V3 (imp.Correspondance, sort « Ecartee »).</summary>
    public const string Suit = "vise une ligne supprimee dans la V3 depuis son import";

    /// <summary>Casse et blancs de fin ignores, comme <see cref="ValeurImport.Cle"/> et comme SQL Server joint les cles.</summary>
    private const string Classement = "COLLATE Latin1_General_CI_AS";

    /// <summary>La table que lisent les regles qui CHOISISSENT une ligne (<see cref="EnPlace"/>), sur la connexion de lecture de la V2. Vide au premier import.</summary>
    public static async Task PreparerAsync(SqlConnection v2, string connexionV3, IEnumerable<RegleImport> enPlace, CancellationToken ct)
    {
        await ExecuterAsync(v2, null, $"CREATE TABLE {EnPlace.Table} (TableV3 nvarchar(128) {Classement} NOT NULL, TableV2 nvarchar(128) {Classement} NOT NULL, IdV2 nvarchar(400) {Classement} NOT NULL, " +
                                      "INDEX IX_EnPlace NONCLUSTERED (TableV3, TableV2, IdV2));", ct);
        await using var v3 = new SqlConnection(connexionV3);
        await v3.OpenAsync(ct);
        foreach (var r in enPlace.Where(Choisit))
            await PrefererAsync(v2, r, await ClesAsync(Commande(v3, null, "SELECT IdV2 FROM imp.Correspondance WHERE TableV3 = @cible AND TableV2 = @source AND Sort = N'Reprise';", r), ct), ct);
    }

    /// <summary>La regle garde une ligne V2 parmi plusieurs, ou une autre choisit parmi les siennes.</summary>
    private static bool Choisit(RegleImport r) => r.Table.Origine is { Reunions.Count: > 0 } or { EstChoisie: true };

    /// <summary>Ces lignes-la sont dans la V3 : la regle, si elle choisit, les prefere (une ligne qu'un --refaire a gardee en est aussi).</summary>
    public static async Task PrefererAsync(SqlConnection v2, RegleImport r, IReadOnlyCollection<string> cles, CancellationToken ct)
    {
        if (!Choisit(r) || cles.Count == 0) return;
        var lignes = new DataTable();
        foreach (var c in new[] { "TableV3", "TableV2", "IdV2" }) lignes.Columns.Add(c, typeof(string));
        foreach (var cle in cles) lignes.Rows.Add(r.Table.Cible, r.Table.Etiquette, cle);
        await CopierAsync(v2, null, EnPlace.Table, lignes, ct);
    }

    /// <summary>Les cles V2 que la V3 connait pour cette regle.</summary>
    public static async Task<HashSet<string>> ConnuesAsync(SqlConnection v3, SqlTransaction? tx, RegleImport r, TableV3 t, CancellationToken ct)
    {
        var connues = await PorteesAsync(v3, tx, r, t, ct);
        var cmd = Commande(v3, tx, "SELECT IdV2 FROM imp.Correspondance WHERE TableV3 = @cible AND TableV2 = @source AND (Sort <> N'Ecartee' OR Raison = @suit);", r);
        cmd.Parameters.Add(new SqlParameter("@suit", SqlDbType.NVarChar, 400) { Value = Suit });
        connues.UnionWith(await ClesAsync(cmd, ct));
        return connues;
    }

    /// <summary>Les cles V2 des lignes importees de cette regle qui sont dans la table neuve (pour une liste de codes : tous ses codes).</summary>
    public static async Task<HashSet<string>> PorteesAsync(SqlConnection v3, SqlTransaction? tx, RegleImport r, TableV3 t, CancellationToken ct)
        => await ClesAsync(Commande(v3, tx, $"SELECT CAST(e.{t.SqlReprise} AS nvarchar(400)) FROM {t.NomSql} AS e WHERE {(t with { CodesAjoutes = [] }).Importees(r.Table.TableV2 is not null, "e.")};", r), ct);

    /// <summary>
    /// Les regles deja importees dont la V2 prend des lignes que la V3 ne connait pas, et leur nombre. Une table qu'imp.Correspondance ne suit pas (une liste de
    /// codes, une table importee avant IMP-002) ne dit pas si une ligne manque parce qu'elle est neuve ou parce qu'un agent l'a supprimee : elle n'est
    /// completee que si la V2 en a plus qu'au dernier import (<paramref name="lues"/>), et une ligne supprimee y revient alors. Completee, elle est suivie.
    /// 4 s pour 100 tables et 300 000 cles (23/12/2026, poste charge) : le prix de chaque donnees-dev.ps1 quand il n'y a rien de nouveau.
    /// </summary>
    public static async Task<Dictionary<RegleImport, int>> ACompleterAsync(SqlConnection v2, string connexionV3, IEnumerable<RegleImport> importees,
        IReadOnlyDictionary<string, TableV3> catalogue, IReadOnlyDictionary<string, long> lues, CancellationToken ct)
    {
        var aCompleter = new Dictionary<RegleImport, int>();
        await using var v3 = new SqlConnection(connexionV3);
        await v3.OpenAsync(ct);
        foreach (var r in importees.Where(r => catalogue.ContainsKey(r.Table.Cible)))
        {
            var o = r.Table.Origine!;
            var sql = $"SELECT CAST({o.ExpressionCle} AS nvarchar(400)) FROM {o.De} WHERE {o.Prises}";
            LectureV2.ExigerLecture(sql);
            var prises = await ClesAsync(new SqlCommand(sql, v2) { CommandTimeout = 0 }, ct);
            var suivie = (int)(await Commande(v3, null, "SELECT COUNT(*) FROM (SELECT TOP (1) 1 AS n FROM imp.Correspondance WHERE TableV3 = @cible AND TableV2 = @source) AS x;", r).ExecuteScalarAsync(ct))! > 0;
            if (!suivie && prises.Count <= lues[r.Table.Nom]) continue;
            var connues = await ConnuesAsync(v3, null, r, catalogue[r.Table.Cible], ct);
            if (prises.Count(k => !connues.Contains(k)) is > 0 and var nouvelles) aCompleter[r] = nouvelles;
        }
        foreach (var r in importees.Where(r => catalogue.ContainsKey(r.Table.Cible)))
            if (await FonduesArriveesAsync(v2, v3, r, catalogue[r.Table.Cible], ct) is > 0 and var fondues) aCompleter[r] = aCompleter.GetValueOrDefault(r) + fondues;
        return aCompleter;
    }

    // ------------------------------------------------------------------------------------------------ La ligne gardee qui arrive apres la ligne reunie

    /// <summary>
    /// LA LIGNE GARDEE ARRIVE APRES LA LIGNE REUNIE (lot 28 du plan-ed72ac5b, 25/12/2026) : la formalite d'une mention, la fiche d'une societe dirigeante, ajoutees a la copie quand la mention ou la
    /// dirigeante est deja importee pour elle-meme. Un import neuf n'en aurait fait qu'une ligne : celle en place devient donc celle qui arrive, sous le meme numero V3 ; ce que l'autre source
    /// donnait seule reprend sa valeur par defaut, et <see cref="MoteurImport"/> remplit ce qui est vide. Rend les cles V2 des lignes ainsi prises. A jouer avant d'ecrire celles de <paramref name="r"/>.
    /// </summary>
    public static async Task<HashSet<string>> AdopterAsync(SqlConnection v2, SqlConnection cn, SqlTransaction tx, RegleImport r, IEnumerable<RegleImport> toutes, TableV3 t, CancellationToken ct)
    {
        var adoptees = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        HashSet<string>? connues = null;
        foreach (var x in toutes.Where(x => x != r && string.Equals(x.Table.Cible, r.Table.Cible, StringComparison.OrdinalIgnoreCase)))
        {
            if (x.Table.Origine!.Reunions.Where(u => u.TableV2Gardee == r.Table.TableV2).ToList() is not { Count: > 0 } reunions) continue;
            var siennes = r.Table.Origine!.Colonnes.Select(c => c.V3).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var parDefaut = string.Concat(x.Table.Origine.Colonnes.Where(c => !siennes.Contains(c.V3)).Select(c => $", {SqlNom.Q(c.V3)} = DEFAULT"));
            var seules = await PorteesAsync(cn, tx, x, t, ct);
            foreach (var u in reunions)
            {
                var sql = $"SELECT CAST(u.IdReunie AS nvarchar(400)), CAST(u.IdGardee AS nvarchar(400)) FROM ({u.SourceV2}) AS u (IdReunie, IdGardee) WHERE u.IdGardee IS NOT NULL ORDER BY u.IdReunie";
                LectureV2.ExigerLecture(sql);
                var paires = new List<(string Reunie, string Gardee)>();
                await using (var lire = new SqlCommand(sql, v2) { CommandTimeout = 0 })
                await using (var l = await lire.ExecuteReaderAsync(ct))
                    while (await l.ReadAsync(ct)) if (seules.Contains(l.GetString(0))) paires.Add((l.GetString(0), l.GetString(1)));
                if (paires.Count == 0) continue;
                connues ??= await ConnuesAsync(cn, tx, r, t, ct);
                foreach (var (reunie, gardee) in paires.Where(p => !connues.Contains(p.Gardee)))
                {
                    if (!adoptees.Add(gardee)) continue;   // une seconde ligne reunie a la meme reste ce qu'elle est
                    await using var cmd = Commande(cn, tx, $"""
                        UPDATE {t.NomSql} SET TableV2 = @source, IdV2 = @gardee{parDefaut} WHERE TableV2 = @autre AND IdV2 = @reunie;
                        DELETE FROM imp.Correspondance WHERE TableV3 = @cible AND TableV2 = @autre AND IdV2 = @reunie;
                        INSERT INTO imp.Correspondance (TableV3, TableV2, IdV2, IdV3, Sort, Raison)
                        SELECT @cible, @autre, @reunie, {SqlNom.Q(t.ClePrimaire!)}, N'Reunie', @raison FROM {t.NomSql} WHERE TableV2 = @source AND IdV2 = @gardee;
                        """, r);
                    cmd.Parameters.AddWithValue("@autre", x.Table.TableV2!);
                    cmd.Parameters.AddWithValue("@reunie", reunie);
                    cmd.Parameters.AddWithValue("@gardee", gardee);
                    cmd.Parameters.AddWithValue("@raison", u.Raison);
                    await cmd.ExecuteNonQueryAsync(ct);
                }
            }
        }
        return adoptees;
    }

    // ------------------------------------------------------------------------------------------------ Une ligne fondue qui arrive apres la sienne

    /// <summary>
    /// UNE LIGNE FONDUE (<see cref="TableFondue"/>) ARRIVEE DANS LA V2 APRES LA LIGNE QUI LA PREND : le capital d'une societe deja importee sans lui. Les lignes en place dont tout ce que cette
    /// table donne est vide attendent la leur ; <see cref="MoteurImport"/> n'ecrit que ces colonnes-la, et seulement quand la V2 en donne une. Une valeur posee par un agent n'est jamais touchee.
    ///
    /// fix-ok: cause mesuree le 25/12/2026 (lot 28 du plan-ed72ac5b) : la copie avait la societe du dossier 1977B00240, son CAPITAL est arrive ensuite ; « deja la », donc ignoree sans un mot,
    /// et le Kbis n'avait plus de ligne « Capital social ».
    /// </summary>
    public static async Task<List<(IReadOnlyList<string> Colonnes, HashSet<string> SansElle)>> EnAttenteAsync(SqlConnection v3, SqlTransaction? tx, RegleImport r, TableV3 t, CancellationToken ct)
    {
        var enAttente = new List<(IReadOnlyList<string>, HashSet<string>)>();
        foreach (var colonnes in ColonnesFondues(r, t))
            enAttente.Add((colonnes, await ClesAsync(Commande(v3, tx, $"SELECT CAST(e.{t.SqlReprise} AS nvarchar(400)) FROM {t.NomSql} AS e WHERE {t.Importees(r.Table.TableV2 is not null, "e.")} " +
                                                                      $"AND {string.Join(" AND ", colonnes.Select(c => $"e.{SqlNom.Q(c)} IS NULL"))};", r), ct)));
        return enAttente;
    }

    /// <summary>Les lignes en place dont la V2 donne maintenant la ligne fondue.</summary>
    private static async Task<int> FonduesArriveesAsync(SqlConnection v2, SqlConnection v3, RegleImport r, TableV3 t, CancellationToken ct)
    {
        var arrivees = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (colonnes, sansElle) in await EnAttenteAsync(v3, null, r, t, ct))
        {
            var sql = $"SELECT CAST(s.{t.SqlReprise} AS nvarchar(400)) FROM ({r.Table.Source}) AS s WHERE {string.Join(" OR ", colonnes.Select(c => $"s.{SqlNom.Q(c)} IS NOT NULL"))}";
            LectureV2.ExigerLecture(sql);
            sansElle.IntersectWith(await ClesAsync(new SqlCommand(sql, v2) { CommandTimeout = 0 }, ct));
            arrivees.UnionWith(sansElle);
        }
        return arrivees.Count;
    }

    /// <summary>Par table fondue, les colonnes neuves qu'elle seule donne (reconnues au prefixe de sa cle) et qui peuvent etre vides.</summary>
    private static IEnumerable<IReadOnlyList<string>> ColonnesFondues(RegleImport r, TableV3 t)
    {
        static string Prefixe(string cle) => cle[..(cle.IndexOf('_') + 1)];
        var o = r.Table.Origine!;
        foreach (var fondue in o.Jointes)
        {
            bool Donne(ColonneReprise c) => $"{c.V2} {c.Conversion?.Expression}" is var lue && lue.Contains(Prefixe(fondue.Cle), StringComparison.OrdinalIgnoreCase)
                                            && !lue.Contains(Prefixe(o.Cle), StringComparison.OrdinalIgnoreCase);
            var colonnes = o.Colonnes.Where(c => Donne(c) && t.Colonne(c.V3) is { Nulle: true }).Select(c => c.V3).ToList();
            if (colonnes.Count > 0) yield return colonnes;
        }
    }

    /// <summary>Les lignes V2 de cette table qui n'ont plus de ligne V3 : importees puis supprimees, ou deja ecartees parce qu'elles en visaient une.</summary>
    public static async Task<HashSet<string>> SupprimeesAsync(SqlConnection v3, SqlTransaction tx, TableV3 visee, string? tableV2, CancellationToken ct)
    {
        if (!visee.CleEntiere) return new(StringComparer.OrdinalIgnoreCase);
        var selon = tableV2 == LienImport.SelonLaLigne;
        if (selon) tableV2 = null;
        var cmd = new SqlCommand($"SELECT {(selon ? "CONCAT(c.TableV2, N'|', c.IdV2)" : "c.IdV2")} FROM imp.Correspondance AS c WHERE c.TableV3 = @cible{(tableV2 is null ? "" : " AND c.TableV2 = @source")} AND (c.Raison = @suit " +
                                 $"OR (c.Sort <> N'Ecartee' AND NOT EXISTS (SELECT 1 FROM {visee.NomSql} AS e WHERE e.{SqlNom.Q(visee.ClePrimaire!)} = c.IdV3)));", v3, tx) { CommandTimeout = 0 };
        cmd.Parameters.Add(new SqlParameter("@cible", SqlDbType.NVarChar, 128) { Value = visee.Nom });
        cmd.Parameters.Add(new SqlParameter("@suit", SqlDbType.NVarChar, 400) { Value = Suit });
        if (tableV2 is not null) cmd.Parameters.Add(new SqlParameter("@source", SqlDbType.NVarChar, 128) { Value = tableV2 });
        return await ClesAsync(cmd, ct);
    }

    // ------------------------------------------------------------------------------------------------ Le controle des seules lignes ajoutees

    /// <summary>La condition (SQL, des deux cotes) qui laisse hors du controle les lignes deja la : ce que les agents en ont fait n'est pas un ecart.</summary>
    public static string HorsControle(string cle) => $" AND NOT EXISTS (SELECT 1 FROM #HorsControle AS hc WHERE hc.IdV2 = CAST({cle} AS nvarchar(400)) {Classement})";

    /// <summary>Pose, sur une connexion, les cles laissees hors du controle.</summary>
    public static async Task PoserHorsControleAsync(SqlConnection cn, SqlTransaction? tx, IEnumerable<string> cles, CancellationToken ct)
    {
        var lignes = new DataTable();
        lignes.Columns.Add("IdV2", typeof(string));
        foreach (var k in cles) lignes.Rows.Add(k);
        await ExecuterAsync(cn, tx, $"DROP TABLE IF EXISTS #HorsControle; CREATE TABLE #HorsControle (IdV2 nvarchar(400) {Classement} NOT NULL, INDEX IX_HorsControle NONCLUSTERED (IdV2));", ct);
        await CopierAsync(cn, tx, "#HorsControle", lignes, ct);
    }

    // ------------------------------------------------------------------------------------------------ Les acces

    private static SqlCommand Commande(SqlConnection cn, SqlTransaction? tx, string sql, RegleImport r)
    {
        var cmd = new SqlCommand(sql, cn, tx) { CommandTimeout = 0 };
        cmd.Parameters.Add(new SqlParameter("@cible", SqlDbType.NVarChar, 128) { Value = r.Table.Cible });
        cmd.Parameters.Add(new SqlParameter("@source", SqlDbType.NVarChar, 128) { Value = r.Table.Etiquette });
        if (r.Table.TableV2 is { } source) cmd.Parameters.Add(new SqlParameter("@tableV2", SqlDbType.NVarChar, 128) { Value = source });
        return cmd;
    }

    /// <summary>Des cles, comparees comme SQL Server les joint.</summary>
    private static async Task<HashSet<string>> ClesAsync(SqlCommand cmd, CancellationToken ct)
    {
        var cles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        await using (cmd)
        await using (var l = await cmd.ExecuteReaderAsync(ct))
            while (await l.ReadAsync(ct))
                if (ValeurImport.Cle(l.GetValue(0)) is { } k) cles.Add(k);
        return cles;
    }

    private static async Task CopierAsync(SqlConnection cn, SqlTransaction? tx, string table, DataTable lignes, CancellationToken ct)
    {
        using var bulk = new SqlBulkCopy(cn, SqlBulkCopyOptions.Default, tx) { DestinationTableName = table, BulkCopyTimeout = 0 };
        await bulk.WriteToServerAsync(lignes, ct);
    }

    private static async Task ExecuterAsync(SqlConnection cn, SqlTransaction? tx, string sql, CancellationToken ct)
    {
        await using var cmd = new SqlCommand(sql, cn, tx) { CommandTimeout = 0 };
        await cmd.ExecuteNonQueryAsync(ct);
    }
}
