using System.Data;
using System.Globalization;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using RigV3.Bancs;
using RigV3.Base;
using RigV3.Serveur.Numerotation.Compteur;
using RigV3.Serveur;
using RigV3.Serveur.Socle.Echanges;
using RigV3.Serveur.Socle.Exploitation;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Supervision;

// LE PASSAGE DU SOIR DE L'INTERCONNEXION DES JURIDICTIONS (lot 18 du plan-30d57fd7) : « EchangesCheck --interjct SOIR [n] ». Les n premières lignes tirées de chaque extraction dans une seule base V3, le passage
// planifié en entier, ses fichiers remis à une doublure du partenaire (deux dossiers de ce poste), puis le même soir rejoué.
internal static partial class BancDemat
{
    private static async Task SoirInterjctAsync(string racine, string graine, int combien, Action<bool, string> exiger)
    {
        var essais = new List<(EssaiInterjct, string)>();
        foreach (var essai in EssaisInterjct.Where(e => InterJuridictions.Extractions.Single(x => x.Code == "INTERJCT_" + e.Nom).LeSoir))
            essais.Add((essai, string.Join(",", (await Lignes(RigDev, TirageDe(essai, combien, graine))).Select(l => (int)l["id"]!))));
        await using var v2 = await BaseJetable.CreerAsync("InterjctSoirV2");
        await CopierCasAsync(v2.Connexion, essais, graine);
        await using var v3 = await BaseJetable.CreerAsync("InterjctSoirV3");
        await Migrateur.AppliquerAsync(v3.Connexion, Path.Combine(racine, "Base", "migrations"));
        await ChargerInterjctAsync(v3.Connexion, v2.Connexion, [.. essais.SelectMany(e => e.Item1.Lignes.Select(l => l.Table)).Distinct()]);
        var serveur = new SqlConnectionStringBuilder(v3.Connexion);
        await Jouer(v3.Connexion, $"""
            DELETE FROM soc.Greffe WHERE CodeGreffe = '{Greffe}';
            INSERT INTO soc.Greffe (CodeGreffe, Nom, Serveur, BaseV2, BaseV3, BaseV3CreeeLe, EstBeta, EstOutreMer, Fuseau, ModifiePar, ModifieLe)
            VALUES ('{Greffe}', 'Greffe du banc', '{serveur.DataSource}', 'AUCUNE', '{v3.Nom}', SYSDATETIME(), 0, 0, 'Romance Standard Time', 'banc', SYSDATETIME())
            """);

        var tmp = Directory.CreateTempSubdirectory("Interjct_").FullName;
        try
        {
            string sortie = Path.Combine(tmp, "sortie"), depot = Path.Combine(tmp, "partenaire"), accuses = Path.Combine(tmp, "accuses");
            Directory.CreateDirectory(depot);
            Directory.CreateDirectory(accuses);
            serveur.Remove("Data Source");
            serveur.Remove("Initial Catalog");
            var horloge = new HorlogeDuSoir();
            var log = new ErreursDuSoir();
            InterconnexionJuridictions Service(string? greffes)
            {
                var c = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
                {
                    [CatalogueGreffes.CleAuthentification] = serveur.ConnectionString, ["Exploitation:InterconnexionJuridictions:Greffes"] = greffes, [EnvoiAvisRcsBanqueDeFrance.CleDossierSortie] = sortie,
                }).Build();
                var b = new BaseRig(v3.Connexion);
                return new InterconnexionJuridictions(new SocleDeNuit(new CatalogueGreffes(b, c), b, new JournalErreurs(b, NullLogger<JournalErreurs>.Instance), new ReglagesSupervision(), new DistributeurNumeros(), c, horloge), log);
            }
            var fiche = (await new CatalogueGreffes(new BaseRig(v3.Connexion), new ConfigurationBuilder().Build()).LireAsync(Greffe))!;
            async Task<int> Passer(InterconnexionJuridictions s)
            {
                var dues = await s.ChargesDuesAsync(fiche, horloge.GetUtcNow().UtcDateTime, default);
                foreach (var d in dues) await s.TraiterAsync(new ElementFile(1, s.Nom, Greffe, d, 0), default);
                return dues.Count;
            }

            horloge.Local = DateTime.Today.AddHours(19.5);
            var eteint = Service(null);
            await eteint.TraiterAsync(new ElementFile(1, eteint.Nom, Greffe, "forcé", 0), default);
            exiger(!eteint.EstActif(Greffe) && await Passer(eteint) == 0 && await Compter("edi.FluxSortant") == 0 && !Directory.Exists(sortie), "interconnexion, éteinte par défaut : ni passage dû, ni flux, ni fichier, même demandée");

            var allume = Service(Greffe);
            horloge.Local = DateTime.Today.AddHours(18.9);
            exiger(await Passer(allume) == 0, "interconnexion : rien avant 19 h");
            horloge.Local = DateTime.Today.AddHours(19.5);
            var montre = System.Diagnostics.Stopwatch.StartNew();
            var faits = await Passer(allume);
            montre.Stop();
            var bilan = (await Lignes(v3.Connexion, "SELECT Bilan b, NombreErreurs e, CASE WHEN FinLe IS NULL THEN 0 ELSE 1 END f FROM soc.PassageTraitement")).Single();
            var codes = await Lignes(v3.Connexion, "SELECT CodeEdi c, COUNT(*) n, COUNT(DISTINCT IdFichier) f FROM edi.FluxSortant WHERE Etat = 2 GROUP BY CodeEdi ORDER BY CodeEdi");
            var total = codes.Sum(c => (int)c["n"]!);
            Console.WriteLine($"  le soir, graine {graine} : {bilan["b"]}");
            exiger(faits == 1 && (int)bilan["f"]! == 1 && codes.Count == 6 && codes.All(c => (int)c["f"]! == 1) && await Compter("edi.FluxSortant WHERE Etat <> 2") == 0 && Directory.GetFiles(sortie).Length == 6,
                $"interconnexion, le soir complet : {total} flux des six codes en six fichiers, en {montre.Elapsed.TotalSeconds:0.0} s ({string.Join(", ", codes.Select(c => $"{c["c"]} {c["n"]}"))}), {bilan["e"]} erreur(s)"
                + string.Concat((await Lignes(v3.Connexion, "SELECT TOP (5) Message m FROM soc.ErreurTechnique ORDER BY Id")).Select(l => "\n    " + l["m"])));

            // La remise : le transport de la V3, contre deux dossiers de ce poste.
            await using var cn = new SqlConnection(v3.Connexion);
            await cn.OpenAsync();
            var reglages = new ReglagesTransport([.. codes.Select(c => new PartenaireTransport((string)c["c"]!, depot))], accuses, 1, TimeSpan.FromHours(24), DateTime.Today);
            var remis = await TransportFichiers.DeposerAsync(cn, reglages, () => horloge.Local, default);
            var recus = Directory.GetFiles(depot).ToDictionary(f => Path.GetFileName(f), File.ReadAllBytes);
            foreach (var f in Directory.GetFiles(depot)) File.Delete(f);
            exiger(remis.Erreurs.Count == 0 && recus.Count == 6 && recus.All(r => r.Value.AsSpan().SequenceEqual(File.ReadAllBytes(Path.Combine(sortie, r.Key)))),
                $"interconnexion : la doublure du partenaire a reçu les six fichiers, octet pour octet ({recus.Values.Sum(o => o.Length) / 1024} Ko)" + string.Concat(remis.Erreurs.Select(e => "\n    " + e)));

            // Le même soir : le passage n'est plus dû ; redemandé de force, il ne refait rien, et rien ne repart.
            var dus = await Passer(allume);
            await Jouer(v3.Connexion, "DELETE FROM soc.PassageTraitement");
            montre.Restart();
            await Passer(allume);
            var second = await TransportFichiers.DeposerAsync(cn, reglages, () => horloge.Local, default);
            exiger(dus == 0 && await Compter("edi.FluxSortant") == total && await Compter("edi.FichierSortant") == 6 && second.Deposes.Count == 0 && Directory.GetFiles(depot).Length == 0,
                $"interconnexion, le soir rejoué : aucun flux, aucun fichier, aucune remise de plus ({await Compter("edi.FluxSortant") - total} flux, {await Compter("edi.FichierSortant") - 6} fichier, en {montre.Elapsed.TotalSeconds:0.0} s)");

            // Ce qu'un agent modifie ensuite repart (InterJuridictionsRenvoi.cs).
            await RenvoiDuSoirAsync(v3.Connexion, async () => { await Jouer(v3.Connexion, "DELETE FROM soc.PassageTraitement"); await Passer(allume); }, horloge.Local, exiger);

            // Une ligne en échec : l'erreur entière est signalée, la ligne reste à envoyer, les autres partent (SOC-017 CA03).
            var remises = (await Lignes(v3.Connexion, "SELECT TOP (2) i.Id i FROM pcol.Instance i WHERE i.EstEnvoyeeExperian = 1 AND EXISTS (SELECT 1 FROM edi.FluxSortant x WHERE x.CodeEdi = 'INTERJCT_AFFAIRE' AND x.RigId = i.Id) ORDER BY i.Id")).Select(l => (int)l["i"]!).ToList();
            await Jouer(v3.Connexion, $"UPDATE pcol.Instance SET EstEnvoyeeExperian = 0 WHERE Id IN ({string.Join(", ", remises)}); DELETE FROM soc.PassageTraitement");
            await Jouer(v3.Connexion, $"CREATE TRIGGER pcol.PanneDuBanc ON pcol.Instance AFTER UPDATE AS IF EXISTS (SELECT 1 FROM inserted WHERE Id = {remises[0]}) THROW 50001, 'panne du banc', 1;");
            var avant = log.Recues.Count;
            await Passer(allume);
            exiger(avant == 0 && log.Recues is [SqlException { Number: 50001 } panne] && panne.StackTrace!.Contains(nameof(InterJuridictions.EcrireAsync), StringComparison.Ordinal)
                    && await Compter($"pcol.Instance WHERE Id = {remises[0]} AND EstEnvoyeeExperian = 0") == 1 && await Compter($"pcol.Instance WHERE Id = {remises[1]} AND EstEnvoyeeExperian = 1") == 1
                    && await Compter($"soc.ErreurTechnique WHERE Message LIKE '%la ligne {remises[0]} n''est pas extraite%panne du banc%'") == 1,
                $"interconnexion, une affaire en échec : signalée une fois avec sa pile, encore à envoyer, l'autre partie ({log.Recues.Count} erreur(s) : {string.Join(" / ", log.Recues.Select(e => e.Message))})");
        }
        finally { Directory.Delete(tmp, recursive: true); }

        async Task<int> Compter(string quoi) => Convert.ToInt32((await Lignes(v3.Connexion, $"SELECT COUNT(*) n FROM {quoi}")).Single()["n"], CultureInfo.InvariantCulture);
    }

    /// <summary>Les exceptions que le passage signale : entières, leur pile comprise.</summary>
    private sealed class ErreursDuSoir : ILogger<InterconnexionJuridictions>
    {
        public readonly List<Exception> Recues = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel niveau) => true;
        public void Log<TState>(LogLevel niveau, EventId evenement, TState state, Exception? e, Func<TState, Exception?, string> formater) { if (e is not null) Recues.Add(e); }
    }

    /// <summary>L'heure de Paris que le banc choisit.</summary>
    private sealed class HorlogeDuSoir : TimeProvider
    {
        private static readonly TimeZoneInfo Paris = TimeZoneInfo.FindSystemTimeZoneById("Romance Standard Time");
        public DateTime Local { get; set; }
        public override TimeZoneInfo LocalTimeZone => Paris;
        public override DateTimeOffset GetUtcNow() => TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(Local, DateTimeKind.Unspecified), Paris);
    }
}
