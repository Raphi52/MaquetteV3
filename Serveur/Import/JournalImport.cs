using System.Data;
using Microsoft.Data.SqlClient;

namespace RigV3.Serveur.Import;

/// <summary>
/// LE JOURNAL D'UN IMPORT (migration IMP-001) : debut, fin, etat, totaux par table, rejets avec motif, ecarts du controle. Il s'ecrit sur
/// ses propres connexions, HORS de la transaction des donnees : un domaine refuse sur un ecart annule ses lignes, son journal reste.
/// </summary>
internal sealed class JournalImport
{
    /// <summary>Rejets gardes par table (imp.ImportTable.Rejetees les compte tous).</summary>
    public const int RejetsParTable = 10_000;

    public int Id { get; }
    private readonly string Connexion;
    private readonly Action<string>? Suivre;

    private JournalImport(int id, string connexion, Action<string>? suivre) => (Id, Connexion, Suivre) = (id, connexion, suivre);

    /// <summary>La base V3 a-t-elle le journal (IMP-001) et la correspondance des lignes (IMP-002) ?</summary>
    public static async Task<bool> PresentAsync(string connexionV3, CancellationToken ct)
        => await ValeurAsync(connexionV3, "SELECT CASE WHEN OBJECT_ID(N'imp.ImportRejet', N'U') IS NULL OR OBJECT_ID(N'imp.Correspondance', N'U') IS NULL THEN 0 ELSE 1 END;", ct) is 1;

    /// <summary>Un passage « en cours » trouve sous le verrou est celui d'un processus disparu : il est dit interrompu (ses
    /// transactions de donnees sont annulees par SQL Server avec sa session). Rend leur nombre.</summary>
    public static async Task<int> CloreLesPerdusAsync(string connexionV3, CancellationToken ct)
    {
        await using var cn = new SqlConnection(connexionV3);
        await cn.OpenAsync(ct);
        await using var cmd = new SqlCommand("""
            UPDATE imp.ImportDomaine SET Etat = N'Interrompu', Fin = SYSDATETIME(), Motif = N'processus disparu (verrou libre, etat en cours) : rien de ce domaine n''est garde'
            WHERE Etat = N'EnCours';
            UPDATE imp.Import SET Etat = N'Interrompu', Fin = SYSDATETIME(), Motif = N'processus disparu (verrou libre, etat en cours)'
            WHERE Etat = N'EnCours';
            SELECT @@ROWCOUNT;
            """, cn);
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct));
    }

    /// <summary>Les instantanes de cette base V2 que des imports interrompus ont pu laisser : un import qui finit ou echoue supprime le sien, un processus arrete non.</summary>
    public static async Task<List<string>> InstantanesPerdusAsync(string connexionV3, string baseV2, CancellationToken ct)
    {
        var noms = new List<string>();
        await using var cn = new SqlConnection(connexionV3);
        await cn.OpenAsync(ct);
        await using var cmd = new SqlCommand("SELECT Instantane FROM imp.Import WHERE Etat = N'Interrompu' AND Instantane IS NOT NULL AND BaseV2 = @base ORDER BY Id;", cn);
        cmd.Parameters.Add(new SqlParameter("@base", SqlDbType.NVarChar, 128) { Value = baseV2 });
        await using var l = await cmd.ExecuteReaderAsync(ct);
        while (await l.ReadAsync(ct)) noms.Add(l.GetString(0));
        return noms;
    }

    /// <summary>Les domaines deja importes dans cette base V3 (un import fini), et de quelle base V2.</summary>
    public static async Task<List<(string Domaine, string BaseV2, int IdImport, DateTime Fin)>> ImportesAsync(string connexionV3, CancellationToken ct)
    {
        var importes = new List<(string, string, int, DateTime)>();
        await using var cn = new SqlConnection(connexionV3);
        await cn.OpenAsync(ct);
        await using var cmd = new SqlCommand("""
            SELECT d.Domaine, i.BaseV2, i.Id, d.Fin FROM imp.ImportDomaine d JOIN imp.Import i ON i.Id = d.IdImport
            WHERE i.Mode = N'Import' AND d.Etat = N'Fini' ORDER BY d.Fin;
            """, cn);
        await using var l = await cmd.ExecuteReaderAsync(ct);
        while (await l.ReadAsync(ct)) importes.Add((l.GetString(0), l.GetString(1), l.GetInt32(2), l.GetDateTime(3)));
        return importes;
    }

    /// <summary>Les tables neuves deja importees dans cette base V3 (leur nom de regle, TableImport.Nom), par un import dont le domaine a fini :
    /// un domaine migre par sous-domaines (lot 5 du plan-ed72ac5b, rcs) recoit ses tables nouvelles sans refaire les autres. Avec chacune, les lignes V2
    /// lues par son dernier import fini (<see cref="LignesEnPlace.ACompleterAsync"/>).</summary>
    public static async Task<Dictionary<string, long>> TablesImporteesAsync(string connexionV3, CancellationToken ct)
    {
        var tables = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        await using var cn = new SqlConnection(connexionV3);
        await cn.OpenAsync(ct);
        await using var cmd = new SqlCommand("""
            SELECT t.TableV3, t.Lues FROM imp.ImportTable t
            JOIN imp.ImportDomaine d ON d.IdImport = t.IdImport AND d.Domaine = t.Domaine
            JOIN imp.Import i ON i.Id = t.IdImport
            WHERE i.Mode = N'Import' AND d.Etat = N'Fini' ORDER BY t.IdImport;
            """, cn);
        await using var l = await cmd.ExecuteReaderAsync(ct);
        while (await l.ReadAsync(ct)) tables[l.GetString(0)] = l.GetInt64(1);
        return tables;
    }

    public static async Task<JournalImport> OuvrirAsync(string connexionV3, string mode, string baseV2, string serveurV2, IReadOnlyList<string> domaines,
                                                       bool refaire, Action<string>? suivre, CancellationToken ct)
    {
        await using var cn = new SqlConnection(connexionV3);
        await cn.OpenAsync(ct);
        await using var cmd = new SqlCommand("""
            INSERT INTO imp.Import (Mode, BaseV2, ServeurV2, Domaines, EstRefait, Lanceur, Etat)
            OUTPUT INSERTED.Id VALUES (@mode, @base, @serveur, @domaines, @refaire, @lanceur, N'EnCours');
            """, cn);
        cmd.Parameters.Add(new SqlParameter("@mode", SqlDbType.NVarChar, 10) { Value = mode });
        cmd.Parameters.Add(new SqlParameter("@base", SqlDbType.NVarChar, 128) { Value = baseV2 });
        cmd.Parameters.Add(new SqlParameter("@serveur", SqlDbType.NVarChar, 256) { Value = serveurV2 });
        cmd.Parameters.Add(new SqlParameter("@domaines", SqlDbType.NVarChar, 400) { Value = string.Join(", ", domaines) });
        cmd.Parameters.Add(new SqlParameter("@refaire", SqlDbType.Bit) { Value = refaire });
        cmd.Parameters.Add(new SqlParameter("@lanceur", SqlDbType.NVarChar, 256) { Value = $"{Environment.MachineName}\\{Environment.UserName}" });
        var journal = new JournalImport((int)(await cmd.ExecuteScalarAsync(ct))!, connexionV3, suivre);
        journal.Dire("debut", $"{(mode == "Import" ? "Import" : "Controle seul")} {journal.Id} de la base V2 {baseV2} ({serveurV2}) : " +
                              (domaines.Count == 0 ? "aucun domaine" : $"domaines {string.Join(", ", domaines)}") + (refaire ? " (--refaire)" : ""));
        return journal;
    }

    /// <summary>Une ligne de suivi (console de l'outil, sortie de donnees-dev) ; le journal en base garde les faits, pas ces phrases.</summary>
    public void Dire(string genre, string message) => Suivre?.Invoke($"{genre,-10} {message}");

    public async Task InstantaneAsync(string nom, DateTime le, CancellationToken ct)
    {
        await ExecuterAsync("UPDATE imp.Import SET Instantane = @n, InstantaneLe = @le WHERE Id = @id;", ct,
            new SqlParameter("@n", SqlDbType.NVarChar, 128) { Value = nom }, new SqlParameter("@le", SqlDbType.DateTime2) { Scale = 3, Value = le });
        Dire("instantane", $"base V2 figee au {le:yyyy-MM-dd HH:mm:ss.fff} : instantane {nom}");
    }

    public async Task DomaineAsync(string domaine, int rang, CancellationToken ct)
    {
        await ExecuterAsync("INSERT INTO imp.ImportDomaine (IdImport, Domaine, Rang, Etat) VALUES (@id, @d, @rang, N'EnCours');", ct,
            new SqlParameter("@d", SqlDbType.NVarChar, 5) { Value = domaine }, new SqlParameter("@rang", SqlDbType.Int) { Value = rang });
        Dire("domaine", $"{domaine} : debut");
    }

    public async Task DomaineFinAsync(string domaine, int rang, string etat, string? motif, CancellationToken ct)
    {
        await ExecuterAsync("""
            UPDATE imp.ImportDomaine SET Etat = @etat, Fin = SYSDATETIME(), Motif = @motif WHERE IdImport = @id AND Domaine = @d;
            IF @@ROWCOUNT = 0 INSERT INTO imp.ImportDomaine (IdImport, Domaine, Rang, Etat, Fin, Motif) VALUES (@id, @d, @rang, @etat, SYSDATETIME(), @motif);
            """, ct,
            new SqlParameter("@d", SqlDbType.NVarChar, 5) { Value = domaine }, new SqlParameter("@rang", SqlDbType.Int) { Value = rang },
            new SqlParameter("@etat", SqlDbType.NVarChar, 10) { Value = etat }, new SqlParameter("@motif", SqlDbType.NVarChar, -1) { Value = (object?)motif ?? DBNull.Value });
        Dire("domaine", $"{domaine} : {etat}{(motif is null ? "" : $" — {motif}")}");
    }

    public async Task TableAsync(TableImportee t, int rang, CancellationToken ct)
    {
        await ExecuterAsync("""
            INSERT INTO imp.ImportTable (IdImport, TableV3, Domaine, Rang, Lues, Ecrites, Rejetees, DureeMs)
            VALUES (@id, @t, @d, @rang, @lues, @ecrites, @rejetees, @duree);
            """, ct,
            new SqlParameter("@t", SqlDbType.NVarChar, 128) { Value = t.TableV3 }, new SqlParameter("@d", SqlDbType.NVarChar, 5) { Value = t.Domaine },
            new SqlParameter("@rang", SqlDbType.Int) { Value = rang }, new SqlParameter("@lues", SqlDbType.BigInt) { Value = t.Lues },
            new SqlParameter("@ecrites", SqlDbType.BigInt) { Value = t.Ecrites }, new SqlParameter("@rejetees", SqlDbType.BigInt) { Value = t.Rejetees },
            new SqlParameter("@duree", SqlDbType.BigInt) { Value = t.DureeMs });
        Dire("table", $"{t.TableV3} : {t.Lues} lues, {t.EnClair}, {t.DureeMs} ms");
    }

    public async Task RejetsAsync(IReadOnlyList<Rejet> rejets, CancellationToken ct)
    {
        if (rejets.Count == 0) return;
        var dt = new DataTable();
        dt.Columns.Add("IdImport", typeof(int));
        dt.Columns.Add("TableV3", typeof(string));
        dt.Columns.Add("IdV2", typeof(string));
        dt.Columns.Add("Motif", typeof(string));
        foreach (var r in rejets) dt.Rows.Add(Id, r.TableV3, (object?)Couper(r.IdV2, 400) ?? DBNull.Value, Couper(r.Motif, 2000));
        await using var cn = new SqlConnection(Connexion);
        await cn.OpenAsync(ct);
        using var bulk = new SqlBulkCopy(cn, SqlBulkCopyOptions.CheckConstraints, null) { DestinationTableName = "imp.ImportRejet", BulkCopyTimeout = 0 };
        foreach (DataColumn c in dt.Columns) bulk.ColumnMappings.Add(c.ColumnName, c.ColumnName);
        await bulk.WriteToServerAsync(dt, ct);
    }

    public async Task EcartsAsync(IReadOnlyList<Ecart> ecarts, CancellationToken ct)
    {
        foreach (var e in ecarts)
        {
            await ExecuterAsync("""
                INSERT INTO imp.ImportEcart (IdImport, Domaine, TableV3, Controle, ValeurV2, ValeurV3, Detail)
                VALUES (@id, @d, @t, @c, @v2, @v3, @detail);
                """, ct,
                new SqlParameter("@d", SqlDbType.NVarChar, 5) { Value = e.Domaine }, new SqlParameter("@t", SqlDbType.NVarChar, 128) { Value = e.TableV3 },
                new SqlParameter("@c", SqlDbType.NVarChar, 200) { Value = Couper(e.Controle, 200) },
                new SqlParameter("@v2", SqlDbType.NVarChar, 400) { Value = (object?)Couper(e.ValeurV2, 400) ?? DBNull.Value },
                new SqlParameter("@v3", SqlDbType.NVarChar, 400) { Value = (object?)Couper(e.ValeurV3, 400) ?? DBNull.Value },
                new SqlParameter("@detail", SqlDbType.NVarChar, -1) { Value = e.Detail });
            Dire("ecart", e.Texte);
        }
    }

    public async Task TerminerAsync(string etat, string? motif, (long Lues, long Ecrites, long Rejetees) totaux, int ecarts, long dureeMs)
    {
        // Sans jeton d'annulation : une annulation demandee doit encore laisser son etat au journal.
        await ExecuterAsync("""
            UPDATE imp.Import SET Etat = @etat, Motif = @motif, Fin = SYSDATETIME(), Lues = @lues, Ecrites = @ecrites, Rejetees = @rejetees,
                                  Ecarts = @ecarts, DureeMs = @duree
            WHERE Id = @id;
            """, CancellationToken.None,
            new SqlParameter("@etat", SqlDbType.NVarChar, 10) { Value = etat }, new SqlParameter("@motif", SqlDbType.NVarChar, -1) { Value = (object?)motif ?? DBNull.Value },
            new SqlParameter("@lues", SqlDbType.BigInt) { Value = totaux.Lues }, new SqlParameter("@ecrites", SqlDbType.BigInt) { Value = totaux.Ecrites },
            new SqlParameter("@rejetees", SqlDbType.BigInt) { Value = totaux.Rejetees }, new SqlParameter("@ecarts", SqlDbType.Int) { Value = ecarts },
            new SqlParameter("@duree", SqlDbType.BigInt) { Value = dureeMs });
        Dire("fin", $"{etat}{(motif is null ? "" : $" — {motif}")} ; {totaux.Lues} lues, {totaux.Ecrites} ecrites, {totaux.Rejetees} rejetees, {ecarts} ecart(s), {dureeMs} ms");
    }

    private async Task ExecuterAsync(string sql, CancellationToken ct, params SqlParameter[] parametres)
    {
        await using var cn = new SqlConnection(Connexion);
        await cn.OpenAsync(ct);
        await using var cmd = new SqlCommand(sql, cn);
        cmd.Parameters.Add(new SqlParameter("@id", SqlDbType.Int) { Value = Id });
        cmd.Parameters.AddRange(parametres);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static async Task<object?> ValeurAsync(string connexion, string sql, CancellationToken ct)
    {
        await using var cn = new SqlConnection(connexion);
        await cn.OpenAsync(ct);
        await using var cmd = new SqlCommand(sql, cn);
        return await cmd.ExecuteScalarAsync(ct);
    }

    private static string? Couper(string? s, int n) => s is null || s.Length <= n ? s : s[..(n - 1)] + "…";
}
