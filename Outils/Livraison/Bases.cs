using System.Data;
using System.Text;
using Microsoft.Data.SqlClient;
using RigV3.Base;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Livraison;

// ============================================================
// LES BASES D'UN SITE, DE LA CREATION AUX DROITS (lot 12 du plan-30d57fd7, 26/12/2026).
//
// Une installation a blanc n'avait aucune commande pour naitre : RigV3.Migrations --creer refuse tout serveur distant, et la
// creation de la base d'un greffe (BaseGreffe.CreerPourGreffeAsync) comme la reprise du catalogue (RepriseCatalogue) n'etaient
// appelees que par des bancs. Ici : la base commune, le catalogue, la base V3 d'un greffe, et les droits du compte de service.
//
// LES DROITS DU COMPTE DE SERVICE : membre de rigv3_serveur dans la base commune et dans chaque base V3, et rien d'autre. Le role
// lit et ecrit des lignes et execute ; il ne cree, ne modifie ni ne supprime aucun objet, n'ouvre aucune autre base, n'a aucun
// role de l'instance. Les livraisons, le passage et les sauvegardes se jouent sous le compte de l'EXPLOITANT, jamais celui-la.
// ============================================================

/// <summary>Ce que le compte de service a de trop ou ce qui lui manque, base par base.</summary>
public sealed record DroitsCompte(string Compte, IReadOnlyList<string> Bases, IReadOnlyList<string> Problemes);

public static class Bases
{
    public const string RoleServeur = "rigv3_serveur";

    /// <summary>Cree la base commune si elle manque : classement de la V3, journal complet (restauration a l'heure), lecture sans attente. Rend faux si elle existait.</summary>
    public static async Task<bool> CreerCommuneAsync(string connexion, CancellationToken ct = default)
    {
        var nom = new SqlConnectionStringBuilder(connexion).InitialCatalog;
        if (string.IsNullOrWhiteSpace(nom)) throw new ArgumentException("--commune ne nomme pas de base (Database=...).");
        await using var master = await OuvrirAsync(connexion, "master", ct);
        if (await ScalaireAsync(master, "SELECT DB_ID(@n);", ct, ("@n", nom)) is int) return false;
        await ExecuterAsync(master, $"CREATE DATABASE {Q(nom)} COLLATE {BaseJetable.Collation};", ct);
        await ExecuterAsync(master, $"ALTER DATABASE {Q(nom)} SET RECOVERY FULL;", ct);
        await ExecuterAsync(master, $"ALTER DATABASE {Q(nom)} SET READ_COMMITTED_SNAPSHOT ON;", ct);
        return true;
    }

    /// <summary>
    /// Met le compte de service dans <see cref="RoleServeur"/> de chaque base, et l'y met SEUL : un compte deja proprietaire de la base ou administrateur de l'instance est
    /// dit, pas corrige (c'est a l'administrateur de l'instance de le retirer). La connexion Windows est creee si elle manque ; une connexion SQL doit exister.
    /// </summary>
    public static async Task<DroitsCompte> DonnerAsync(string compte, IReadOnlyList<string> connexions, bool poser, CancellationToken ct = default)
    {
        var (bases, problemes) = (new List<string>(), new List<string>());
        foreach (var connexion in connexions)
        {
            var b = new SqlConnectionStringBuilder(connexion);
            await using var cn = new SqlConnection(connexion);
            await cn.OpenAsync(ct);
            if (await ScalaireAsync(cn, "SELECT SUSER_ID(@c);", ct, ("@c", compte)) is not int)
            {
                if (!poser || !compte.Contains('\\')) { problemes.Add($"{b.DataSource} : la connexion {compte} n'existe pas."); continue; }
                await ExecuterAsync(cn, $"CREATE LOGIN {Q(compte)} FROM WINDOWS;", ct);
            }
            if (poser)
                await ExecuterAsync(cn, $"IF USER_ID({N(compte)}) IS NULL CREATE USER {Q(compte)} FOR LOGIN {Q(compte)}; ALTER ROLE {RoleServeur} ADD MEMBER {Q(compte)};", ct);
            // Administrateur de l'instance : il entre partout sans utilisateur ni role, le controle de la base n'en dirait rien.
            foreach (var role in await ListeAsync(cn, "SELECT r.name FROM sys.server_role_members m JOIN sys.server_principals r ON r.principal_id = m.role_principal_id WHERE m.member_principal_id = SUSER_ID(@c) ORDER BY r.name;", ct, ("@c", compte)))
                if (!problemes.Contains($"{b.DataSource} : {compte} a le role d'instance {role}.")) problemes.Add($"{b.DataSource} : {compte} a le role d'instance {role}.");
            var roles = await ListeAsync(cn, "SELECT r.name FROM sys.database_role_members m JOIN sys.database_principals r ON r.principal_id = m.role_principal_id JOIN sys.database_principals u ON u.principal_id = m.member_principal_id " +
                                             "WHERE u.sid = SUSER_SID(@c) ORDER BY r.name;", ct, ("@c", compte));
            if (!roles.Contains(RoleServeur)) problemes.Add($"{b.InitialCatalog} : {compte} n'est pas dans {RoleServeur}.");
            foreach (var trop in roles.Where(r => r != RoleServeur)) problemes.Add($"{b.InitialCatalog} : {compte} est aussi {trop}, de trop.");
            bases.Add($"{b.InitialCatalog} sur {b.DataSource}");
        }
        return new DroitsCompte(compte, bases, problemes);
    }

    // --- Outils SQL, partages avec Sauvegardes.cs -------------------------------------------------------------------

    internal static async Task<SqlConnection> OuvrirAsync(string connexion, string nomBase, CancellationToken ct)
    {
        var cn = new SqlConnection(new SqlConnectionStringBuilder(connexion) { InitialCatalog = nomBase, Pooling = false }.ConnectionString);
        try { await cn.OpenAsync(ct); return cn; }
        catch { await cn.DisposeAsync(); throw; }
    }

    internal static async Task ExecuterAsync(SqlConnection cn, string sql, CancellationToken ct, params (string Nom, object Valeur)[] p)
    {
        await using var cmd = Commande(cn, sql, p);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    internal static async Task<object?> ScalaireAsync(SqlConnection cn, string sql, CancellationToken ct, params (string Nom, object Valeur)[] p)
    {
        await using var cmd = Commande(cn, sql, p);
        return await cmd.ExecuteScalarAsync(ct) is var v && v is DBNull ? null : v;
    }

    internal static async Task<List<string>> ListeAsync(SqlConnection cn, string sql, CancellationToken ct, params (string Nom, object Valeur)[] p)
    {
        await using var cmd = Commande(cn, sql, p);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        var l = new List<string>();
        while (await r.ReadAsync(ct)) l.Add(r.GetString(0));
        return l;
    }

    internal static SqlCommand Commande(SqlConnection cn, string sql, params (string Nom, object Valeur)[] p)
    {
        var cmd = new SqlCommand(sql, cn) { CommandTimeout = 0 };
        foreach (var (nom, valeur) in p) cmd.Parameters.AddWithValue(nom, valeur);
        return cmd;
    }

    internal static string Q(string nom) => "[" + nom.Replace("]", "]]") + "]";
    internal static string N(string texte) => "N'" + texte.Replace("'", "''") + "'";
}
