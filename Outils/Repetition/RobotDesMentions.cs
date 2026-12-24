using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using RigV3.Base;
using RigV3.Contrats.Socle;
using RigV3.Serveur;
using RigV3.Serveur.Numerotation.Compteur;
using RigV3.Serveur.Socle.Echanges;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Supervision;

namespace RigV3.Repetition;

/// <summary>
/// LE ROBOT DES MENTIONS D'OFFICE SUR UN JEU A SOI (lot 14 du plan-9ec7f16d, 24/12/2026) : MentionsOfficeAutomatiques tel que le serveur le monte, pour ce seul greffe,
/// contre une base commune jetable dont le catalogue ne connait que la base V3 du jeu. Rien d'autre ne tourne.
/// </summary>
internal sealed class RobotDesMentions : IAsyncDisposable
{
    private sealed class A16H05 : TimeProvider
    {
        private static readonly TimeZoneInfo Paris = TimeZoneInfo.FindSystemTimeZoneById("Romance Standard Time");
        public override TimeZoneInfo LocalTimeZone => Paris;
        public override DateTimeOffset GetUtcNow() => new(TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(DateTime.Today.AddHours(16).AddMinutes(5), DateTimeKind.Unspecified), Paris), TimeSpan.Zero);
    }

    private readonly BaseJetable commune;
    private readonly CatalogueGreffes catalogue;
    private readonly MentionsOfficeAutomatiques robot;
    private readonly A16H05 horloge = new();
    private readonly string greffe;

    private RobotDesMentions(BaseJetable commune, SqlConnectionStringBuilder serveur, string greffe)
    {
        (this.commune, this.greffe) = (commune, greffe);
        var configuration = new ConfigurationBuilder().AddInMemoryCollection([new(CatalogueGreffes.CleAuthentification, serveur.ConnectionString), new(MentionsOfficeAutomatiques.CleGreffes, greffe)]).Build();
        var bases = new BaseRig(commune.Connexion);
        catalogue = new CatalogueGreffes(bases, configuration);
        robot = new MentionsOfficeAutomatiques(catalogue, bases, new DistributeurNumeros(), new JournalErreurs(bases, NullLogger<JournalErreurs>.Instance), new ReglagesSupervision(), configuration, horloge);
    }

    public static async Task<RobotDesMentions> OuvrirAsync(string baseV3, string greffe)
    {
        var serveur = new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs()) { InitialCatalog = "" };
        var commune = await BaseJetable.CreerAsync("RobotMentions");
        await Migrateur.AppliquerAsync(commune.Connexion, Migrations());
        await using var cn = new SqlConnection(commune.Connexion);
        await cn.OpenAsync();
        await using var cmd = new SqlCommand("""
            INSERT INTO soc.Greffe (CodeGreffe, Nom, Serveur, BaseV2, BaseV3, BaseV3CreeeLe, EstBeta, EstOutreMer, Fuseau, ModifiePar, ModifieLe)
            VALUES (@c, @c, @s, @c, @b, SYSDATETIME(), 0, 0, 'Romance Standard Time', 'rejeu', SYSDATETIME());
            """, cn);
        cmd.Parameters.AddWithValue("@c", greffe);
        cmd.Parameters.AddWithValue("@s", serveur.DataSource);
        cmd.Parameters.AddWithValue("@b", baseV3);
        await cmd.ExecuteNonQueryAsync();
        return new RobotDesMentions(commune, serveur, greffe);
    }

    private static string Migrations()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent)
            if (Path.Combine(d.FullName, "Base", "migrations") is var m && Directory.Exists(m)) return m;
        throw new DirectoryNotFoundException("Base/migrations introuvable au-dessus de l'outil.");
    }

    /// <summary>La ligne etait-elle due, ce que le robot a mis au journal technique, et s'il reste quelque chose de du.</summary>
    public async Task<(bool Due, List<string> Erreurs, bool Encore)> PasserAsync()
    {
        var fiche = (await catalogue.ListerAsync()).Single(f => f.Code == greffe);
        async Task<bool> DueAsync() => (await robot.ChargesDuesAsync(fiche, horloge.GetUtcNow().UtcDateTime, default)).Count > 0;
        var due = await DueAsync();
        await robot.TraiterAsync(new ElementFile(1, MentionsOfficeAutomatiques.NomTraitement, greffe, MentionsOfficeAutomatiques.Charge, 0), default);
        var erreurs = new List<string>();
        await using var cn = new SqlConnection(commune.Connexion);
        await cn.OpenAsync();
        await using var cmd = new SqlCommand("SELECT Message FROM soc.ErreurTechnique ORDER BY Id", cn);
        await using (var r = await cmd.ExecuteReaderAsync()) while (await r.ReadAsync()) erreurs.Add(r.GetString(0));
        return (due, erreurs, await DueAsync());
    }

    public ValueTask DisposeAsync() => commune.DisposeAsync();
}
