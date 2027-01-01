using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using RigV3.Bancs;
using RigV3.Base;
using RigV3.Serveur.Recopie;
using RigV3.Serveur.Socle.EcransMain;

/// <summary>
/// « EcransMainBaseCheck.exe volume [--garder] [--sans-avant] [--base <nom>] » : les lectures de l'accueil et de la page du dossier sur une base V3 AU VOLUME DE
/// RIG_DEV, sans puis avec les index de Serveur/Recopie/IndexDesLectures.cs (plan-000b8029, lot 8, 18/12/2026).
///
/// POURQUOI : la copie de dev n'a que 200 lignes par table (et les dossiers entiers des taches) ; une lecture qui parcourt une table entiere y
/// passe en quelques millisecondes. Sur RIG_DEV entier, les alertes de l'accueil prenaient 34 s en parcours force, au-dela du delai de 25 s.
///
/// LA BASE JETABLE (BaseJetable, supprimee a la fin sauf --garder) : la base V3 de dev de ce poste (donnees-dev.json), restauree telle quelle,
/// puis chaque table de Jeux/volumes-rig-dev.json portee a son nombre de lignes dans RIG_DEV (sys.partitions) par des COPIES de ses lignes :
///   - la copie k d'une ligne recoit une cle neuve (au-dela de la plus grande), et chacun de ses liens vise une ligne de la copie (k modulo le
///     nombre de copies de la table visee) : celle qu'il visait au premier tour, une autre aux tours suivants (Ecart). Tout lien tient, et les
///     enfants se repartissent sur toutes les lignes visees au nombre moyen de RIG_DEV (5 082 237 demandes pour 210 873 dossiers : 24 par
///     dossier), au lieu de s'entasser sur celles qui en ont dans la copie de dev. Un lien est une colonne XXX_ID_<code> dont le code est celui
///     de la cle d'une table copiee (IdDossier -> DSSRC_ID_DSRCS, rec.DossierRcs), ou une colonne d'une fiche reprise (Fiches, ci-dessous) ;
///     VGIDX_ID_ENTITE suit VGIDX_TYPE_ENTITE ;
///   - le SIREN, joint par valeur (alerte 231), change dans chaque copie (« Z<k> » en tete) : sinon un avis viserait chaque copie du dossier ;
///     l'agent d'une demande (IdCompte) devient un agent fictif de la copie : les agents temoins gardent leur nombre de demandes ;
///   - les grandes valeurs (max, texte, image, xml) que les lectures ne citent pas restent vides dans les copies : leur taille ne change pas ce
///     que parcourt une lecture, et la base tient sur le poste ;
///   - les declencheurs et les cles etrangeres des tables copiees sont coupes, leurs index uniques autres que la cle retires (la seule adresse
///     inconnue de rcs.Adresse) : la base sert a lire.
/// Les etats, les codes, les dates et les agents des lignes sont ceux de la copie de dev : ses proportions, pas celles de RIG_DEV. Le banc
/// imprime donc ce que compte chaque alerte, a comparer aux comptes de RIG_DEV.
///
/// MESURES, a froid (CHECKPOINT et DBCC DROPCLEANBUFFERS avant chacune) : AVANT, la base sans les index du lot ; POSE, la migration
/// REC-012_index-lectures et IndexDesLectures.PoserAsync, chronometrees ; une seconde pose, qui ne doit rien creer ; APRES. Les alertes par
/// LectureAlertes.LireAsync, avec ses delais (Delai, DelaiTotal), puis une a une ; la page du dossier par LectureDossier, LectureInformationsDossier,
/// LecturePiecesDossier sur les dossiers temoins ; LectureDossierJudiciaire ; LectureTaches pour trois agents.
/// CRITERE (sort 1 sinon) : APRES, toutes les alertes comptees en moins de 10 s au total, chaque lecture de la page en moins de 2 s, les delais
/// inchanges, la seconde pose sans ecriture. Le rapport (Markdown) est ecrit dans %TEMP%.
/// </summary>
internal static class BancVolume
{
    private sealed record DonneesDev(string Serveur, string BaseV3, string Greffe);
    private sealed record Volumes(string Source, Dictionary<string, long> Lignes);

    /// <summary>Les fiches reprises : leur table dans la V3, le code de leur cle, et leurs liens (FichesV3.cs : IdDossier = ACTRC_ID_DSRCS...).</summary>
    private static readonly Dictionary<string, (string TableV3, string Code, Dictionary<string, string> Liens)> Fiches = new(StringComparer.OrdinalIgnoreCase)
    {
        ["DOSSIER_RCS"] = ("rcs.Dossier", "DSRCS", new() { ["IdIdentite"] = "RPRTR" }),
        ["ACTION_RCS"] = ("rcs.Action", "ACTRC", new()
        {
            ["IdDossier"] = "DSRCS", ["IdDepot"] = "DPTRC", ["IdAnnonceBodacc"] = "BDCRC", ["IdInscriptionRegistre"] = "INSRC",
            ["IdPassageCfe"] = "PSSCF", ["IdInstance"] = "INSTN",
        }),
        ["ENTREPRISE"] = ("rcs.Identite", "RPRTR", new() { ["IdAdresse"] = "ADRBS" }),
        ["INSCRIPTION"] = ("rcs.Surete", "INSCR", new() { ["IdSuretePrecedente"] = "INSCR" }),
        ["ADRESSE_BASE"] = ("rcs.Adresse", "ADRBS", new()),
        ["PROCEDURE_COLLECTIVE"] = ("pcol.ProcedureCollective", "PRCLL", new() { ["IdDossier"] = "DSRCS", ["IdIdentite"] = "RPRTR", ["IdAdresse"] = "ADRBS", ["IdProcedureJointe"] = "PRCLL" }),
        ["EVENEMENT_PROCEDURE"] = ("pcol.Evenement", "EVNPR", new() { ["IdProcedure"] = "PRCLL", ["IdPrevention"] = "PREVE", ["IdInstance"] = "INSTN", ["IdMesure"] = "MSINS" }),
    };

    /// <summary>Les SIREN joints par valeur : la table, la colonne, et le code de la table dont la copie decide (null : la sienne).</summary>
    private static readonly (string Table, string Colonne, string? CopieDe)[] Sirens =
        [("rcs.Dossier", "Siren", null), ("rcs.Identite", "SirenDeclare", null), ("edi.AvisInsee", "Siren", "DSRCS")];

    /// <summary>Les numéros par lesquels la page trouve un dossier ou une affaire. Une copie qui gardait le sien passait devant le témoin (« le
    /// plus récent, si deux portent le numéro ») : le 18/12/2026, 2014B01417 lisait « SCI SIMO » et ses 6 pièces, pas GRENOBLE FOOT 38 et ses 213
    /// (objection du juge du plan-000b8029). Dans la copie k, ses quatre premiers caractères deviennent « Z » et k sur trois chiffres.</summary>
    private static readonly (string Table, string Colonne)[] Numeros =
        [("rcs.Dossier", "NumeroGestion"), ("rcs.Surete", "NumeroInscription"), ("pcol.ProcedureCollective", "NumeroProcedure"), ("pcol.Instance", "NumeroRole")];

    private static readonly string[] Dossiers = ["2022B00004", "2022B00003", "2014B01417", "2026A00932", "1990B00687", "2021B01590"];
    private static readonly string[] Judiciaires = ["2023RJ0021", "2024G000001"];
    private static readonly string[] Agents = ["arthur.lepley", "BENIER", "pierre.dufour"];
    private static readonly TimeSpan SeuilAlertes = TimeSpan.FromSeconds(10), SeuilPage = TimeSpan.FromSeconds(2);

    /// <summary>Le decalage de rang d'un tour de copies a l'autre (un nombre premier : il ne retombe pas sur le meme rang).</summary>
    private const int Ecart = 7919;

    private sealed record Colonne(string Nom, bool Identite, bool Calculee, bool Lob, bool Nullable, bool Entier);

    private sealed class Table
    {
        public required string V2 { get; init; }
        public required string Nom { get; init; }          // « rcs.Demande », « rec.DossierRcs »
        public required string Cle { get; init; }
        public required string Code { get; init; }
        public required long Cible { get; init; }
        public required List<Colonne> Colonnes { get; init; }
        public long Lignes { get; set; }
        public long Decalage { get; set; }
        public int Copies { get; set; }
        public string Sql => string.Join(".", Nom.Split('.').Select(p => $"[{p}]"));
        public string Rang => $"banc.[R_{Nom.Replace('.', '_')}]";
        public string Source => $"banc.[S_{Nom.Replace('.', '_')}]";
    }

    private sealed record Mesure(string Lecture, string Quoi, long Ms, string Resultat, bool Seuil);

    public static async Task<int> JouerAsync(string racine, string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        var garder = args.Contains("--garder");
        var sansAvant = args.Contains("--sans-avant");
        var json = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        var d = JsonSerializer.Deserialize<DonneesDev>(await File.ReadAllTextAsync(JeuDeDev.Fichier), json)!;
        var volumes = JsonSerializer.Deserialize<Volumes>(await File.ReadAllTextAsync(Path.Combine(racine, "tests", "EcransMainBaseCheck", "Jeux", "volumes-rig-dev.json")), json)!;
        var chrono = Stopwatch.StartNew();
        void Noter(string ligne) => Console.WriteLine($"{chrono.Elapsed:mm\\:ss} {ligne}");
        var echecs = new List<string>();
        void Exiger(bool ok, string quoi)
        {
            Console.WriteLine((ok ? "OK   " : "ECHEC") + " : " + quoi);
            if (!ok) echecs.Add(quoi);
        }

        // « --base <nom> » : une base deja portee au volume par un passage precedent (--garder) ; ni restauree ni remplie, supprimee a la fin
        // comme toute base jetable, sauf --garder.
        var reprise = args.SkipWhile(a => a != "--base").Skip(1).FirstOrDefault();
        if (reprise is not null && !reprise.StartsWith(BaseJetable.Prefixe, StringComparison.Ordinal))
            throw new ArgumentException($"--base {reprise} : seule une base jetable ({BaseJetable.Prefixe}...) se reprend ici");
        var banc = reprise is null ? await BaseJetable.CreerAsync("VolumeLectures") : null;
        var nomBase = banc?.Nom ?? reprise!;
        var connexion = banc?.Connexion ?? new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs()) { InitialCatalog = reprise }.ConnectionString;
        var rapport = new StringBuilder();
        try
        {
            if (banc is not null) await RestaurerAsync(d.BaseV3, banc.Nom, Noter);
            // Ce que les témoins sont dans la base de dev : la mesure doit lire CES dossiers, pas une de leurs copies.
            var temoins = new Dictionary<string, string>();
            await using (var dev = new SqlConnection(new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs()) { InitialCatalog = d.BaseV3 }.ConnectionString))
            {
                await dev.OpenAsync();
                foreach (var numero in Dossiers)
                    temoins[numero] = (await LectureDossier.LireAsync(dev, d.Greffe, numero, CancellationToken.None))?.Designation ?? "absent";
                foreach (var numero in Judiciaires)
                    temoins[numero] = (await LectureDossierJudiciaire.LireAsync(dev, numero, CancellationToken.None))?.Nom ?? "absent";
            }
            await using var cn = new SqlConnection(connexion);
            await cn.OpenAsync();
            if (banc is not null) await PorterAuVolumeAsync(cn, volumes, racine, Noter);
            rapport.AppendLine($"# Les lectures de l'accueil et de la page du dossier au volume de RIG_DEV — {DateTime.Now:dd/MM/yyyy HH:mm}");
            rapport.AppendLine();
            rapport.AppendLine($"Base jetable `{nomBase}` : la base V3 de dev `{d.BaseV3}`, chaque table portée à son volume dans RIG_DEV ({volumes.Source}).");
            rapport.AppendLine($"Greffe {d.Greffe}. Mesures à froid (DBCC DROPCLEANBUFFERS avant chacune). Délais de LectureAlertes : {LectureAlertes.Delai.TotalSeconds} s par alerte, {LectureAlertes.DelaiTotal.TotalSeconds} s en tout.");
            rapport.AppendLine();
            rapport.AppendLine("| Table | Lignes (RIG_DEV) | Lignes de la base |");
            rapport.AppendLine("|---|---:|---:|");
            foreach (var (v2, cible) in volumes.Lignes.OrderByDescending(v => v.Value))
            {
                var nom = Fiches.TryGetValue(v2, out var fiche) ? fiche.TableV3 : $"v2.{v2}";
                var lignes = await NombreAsync(cn, $"SELECT ISNULL(SUM(p.rows), 0) FROM sys.partitions AS p WHERE p.object_id = OBJECT_ID(N'{nom}') AND p.index_id IN (0, 1)");
                rapport.AppendLine($"| {nom} | {cible:N0} | {lignes:N0} |");
            }
            rapport.AppendLine();

            // AVANT : sans les index du lot.
            await RetirerIndexDuLotAsync(cn, Noter);
            List<Mesure> avant = sansAvant ? [] : await MesurerAsync(cn, d.Greffe, "avant", Noter);

            // POSE : la migration des fiches reprises, puis les index des tables v2.*, comme a la fin d'un transfert.
            var pose = Stopwatch.StartNew();
            var migration = await File.ReadAllTextAsync(Path.Combine(racine, "Base", "migrations", "REC-012_index-lectures.sql"));
            await using (var cmd = new SqlCommand(migration, cn) { CommandTimeout = 0 }) await cmd.ExecuteNonQueryAsync();
            var dureeMigration = pose.ElapsedMilliseconds;
            var poses = new List<string>();
            var bilan = await IndexDesLectures.PoserAsync(connexion, default, l => { poses.Add(l); Noter(l); });
            Noter($"pose : migration REC-012_index-lectures en {dureeMigration} ms ; {bilan.Detail}");
            var second = await IndexDesLectures.PoserAsync(connexion, default);
            Exiger(bilan.Crees.Count == IndexDesLectures.Tous.Length && bilan.Absents.Count == 0,
                $"pose au volume de RIG_DEV : {bilan.Crees.Count} index sur {IndexDesLectures.Tous.Length} en {bilan.DureeMs / 1000.0:0.0} s, aucun sans sa table ({string.Join(", ", bilan.Absents)})");
            Exiger(second.Crees.Count == 0 && second.DejaLa.Count == IndexDesLectures.Tous.Length,
                $"second passage sans ecriture : {second.Crees.Count} cree, {second.DejaLa.Count} deja la");

            var apres = await MesurerAsync(cn, d.Greffe, "apres", Noter);

            // Le critere, sur les mesures d'APRES.
            var totalAlertes = apres.Single(m => m.Quoi == "toutes (LireAsync)");
            Exiger(totalAlertes.Seuil, $"APRES : alertes de l'accueil {totalAlertes.Ms} ms ({totalAlertes.Resultat}), moins de {SeuilAlertes.TotalSeconds} s, toutes comptees");
            foreach (var m in apres.Where(m => m.Lecture != "alertes"))
                Exiger(m.Seuil, $"APRES : {m.Lecture} {m.Quoi} en {m.Ms} ms, moins de {SeuilPage.TotalSeconds} s ({m.Resultat})");
            foreach (var (numero, nom) in temoins)
                Exiger(apres.Any(m => (m.Quoi == $"{numero} : bandeau et Kbis" || m.Lecture == "judiciaire" && m.Quoi == numero) && m.Resultat.StartsWith(nom + ",", StringComparison.Ordinal)),
                    $"APRES : {numero} est bien le témoin « {nom} », pas une de ses copies ({apres.FirstOrDefault(m => m.Quoi.StartsWith(numero, StringComparison.Ordinal))?.Resultat})");
            Exiger(LectureAlertes.Delai == TimeSpan.FromSeconds(12) && LectureAlertes.DelaiTotal == TimeSpan.FromSeconds(25),
                $"delais inchanges : {LectureAlertes.Delai.TotalSeconds} s par alerte, {LectureAlertes.DelaiTotal.TotalSeconds} s en tout");

            rapport.AppendLine("| Lecture | Quoi | Avant (ms) | Après (ms) | Avant | Après |");
            rapport.AppendLine("|---|---|---:|---:|---|---|");
            foreach (var m in apres)
            {
                var a = avant.FirstOrDefault(x => x.Lecture == m.Lecture && x.Quoi == m.Quoi);
                rapport.AppendLine($"| {m.Lecture} | {m.Quoi} | {(a is null ? "—" : a.Ms.ToString("N0", CultureInfo.GetCultureInfo("fr-FR")))} | {m.Ms.ToString("N0", CultureInfo.GetCultureInfo("fr-FR"))} | {a?.Resultat ?? "—"} | {m.Resultat} |");
            }
            rapport.AppendLine();
            rapport.AppendLine($"Pose : migration REC-012_index-lectures en {dureeMigration} ms ; {bilan.Detail}. Second passage : {second.Detail}.");
            rapport.AppendLine();
            foreach (var l in poses) rapport.AppendLine($"- {l}");
        }
        finally
        {
            if (garder) Noter($"base gardee : {nomBase} (reprise par « volume --base {nomBase} » ; supprimee par BaseJetable au-dela de 24 h)");
            else if (banc is not null) await banc.DisposeAsync();
            else
            {
                await using var master = new SqlConnection(new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs()) { InitialCatalog = "master" }.ConnectionString);
                await master.OpenAsync();
                await BaseJetable.SupprimerAvecInstantanesAsync(master, nomBase);
                Noter($"base {nomBase} supprimee");
            }
        }
        var fichier = Path.Combine(Path.GetTempPath(), $"volume-lectures-{DateTime.Now:yyyyMMdd-HHmmss}.md");
        rapport.AppendLine();
        rapport.AppendLine(echecs.Count == 0 ? "**Vert** : le critère est tenu." : $"**Rouge** : {echecs.Count} échec(s) : {string.Join(" ; ", echecs)}");
        await File.WriteAllTextAsync(fichier, rapport.ToString());
        Console.WriteLine();
        Console.WriteLine($"rapport : {fichier}");
        Console.WriteLine(echecs.Count == 0 ? $"volume : vert en {chrono.Elapsed:mm\\:ss}." : $"volume : {echecs.Count} echec(s).");
        return echecs.Count == 0 ? 0 : 1;
    }

    // ============================================================ LA BASE

    /// <summary>La base V3 de dev restauree dans la base jetable (sauvegarde COPY_ONLY : la chaine de sauvegarde de la source ne bouge pas).</summary>
    private static async Task RestaurerAsync(string source, string cible, Action<string> noter)
    {
        await using var master = new SqlConnection(new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs()) { InitialCatalog = "master" }.ConnectionString);
        await master.OpenAsync();
        async Task<string> Propriete(string nom) => (string)(await new SqlCommand($"SELECT CONVERT(nvarchar(400), SERVERPROPERTY('{nom}'))", master).ExecuteScalarAsync())!;
        string Joindre(string dossier, string fichier) => dossier.Contains('/') ? dossier.TrimEnd('/') + "/" + fichier : dossier.TrimEnd('\\') + "\\" + fichier;
        var sauvegarde = Joindre(await Propriete("InstanceDefaultBackupPath"), $"{cible}.bak");
        var donnees = await Propriete("InstanceDefaultDataPath");
        await Executer(master, $"BACKUP DATABASE [{source}] TO DISK = N'{sauvegarde}' WITH COPY_ONLY, INIT, FORMAT, COMPRESSION;");
        var fichiers = new List<(string Logique, string Type)>();
        await using (var r = await new SqlCommand($"RESTORE FILELISTONLY FROM DISK = N'{sauvegarde}';", master) { CommandTimeout = 0 }.ExecuteReaderAsync())
            while (await r.ReadAsync()) fichiers.Add(((string)r["LogicalName"], (string)r["Type"]));
        var deplacements = string.Join(", ", fichiers.Select((f, i) => $"MOVE N'{f.Logique.Replace("'", "''")}' TO N'{Joindre(donnees, $"{cible}_{i}.{(f.Type == "L" ? "ldf" : "mdf")}")}'"));
        await Executer(master, $"ALTER DATABASE [{cible}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; " +
                               $"RESTORE DATABASE [{cible}] FROM DISK = N'{sauvegarde}' WITH REPLACE, {deplacements}; " +
                               $"ALTER DATABASE [{cible}] SET MULTI_USER; ALTER DATABASE [{cible}] SET RECOVERY SIMPLE; ALTER DATABASE [{cible}] SET DELAYED_DURABILITY = FORCED; ALTER DATABASE [{cible}] SET QUERY_STORE = OFF;");
        try { await Executer(master, $"EXEC master.sys.xp_delete_files N'{sauvegarde}';"); }
        catch (SqlException e) { noter($"sauvegarde {sauvegarde} non supprimee ({e.Message})"); }
        noter($"base V3 de dev {source} restauree dans {cible}");
    }

    /// <summary>Chaque table de <paramref name="volumes"/> portee a son nombre de lignes dans RIG_DEV (voir l'en-tete).</summary>
    private static async Task PorterAuVolumeAsync(SqlConnection cn, Volumes volumes, string racine, Action<string> noter)
    {
        // Les colonnes que les lectures citent : leurs grandes valeurs restent dans les copies.
        var citees = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var f in Directory.GetFiles(Path.Combine(racine, "Serveur", "Socle", "EcransMain"), "Lecture*.cs")
                     .Append(Path.Combine(racine, "Serveur", "Socle", "EcransGeneres", "LecteurKbisInterne.cs")))
            foreach (Match m in Regex.Matches(await File.ReadAllTextAsync(f), @"\b[A-Za-z][A-Za-z0-9_]*\b")) citees.Add(m.Value);

        var colonnes = new Dictionary<string, List<Colonne>>(StringComparer.OrdinalIgnoreCase);
        await using (var r = await new SqlCommand("""
            SELECT s.name + '.' + t.name, c.name, c.is_identity, c.is_computed, TYPE_NAME(c.system_type_id), c.max_length, c.is_nullable
            FROM sys.columns AS c JOIN sys.tables AS t ON t.object_id = c.object_id JOIN sys.schemas AS s ON s.schema_id = t.schema_id
            WHERE s.name IN ('v2', 'rec') ORDER BY t.object_id, c.column_id;
            """, cn).ExecuteReaderAsync())
            while (await r.ReadAsync())
            {
                var type = r.GetString(4);
                if (type == "timestamp") continue;
                if (!colonnes.TryGetValue(r.GetString(0), out var l)) colonnes[r.GetString(0)] = l = [];
                l.Add(new Colonne(r.GetString(1), r.GetBoolean(2), r.GetBoolean(3),
                    r.GetInt16(5) == -1 || type is "text" or "ntext" or "image" or "xml", r.GetBoolean(6), type is "int" or "bigint"));
            }
        var cles = new Dictionary<string, (string Colonne, int Nombre)>(StringComparer.OrdinalIgnoreCase);
        await using (var r = await new SqlCommand("""
            SELECT s.name + '.' + t.name, c.name,
                   (SELECT COUNT(*) FROM sys.index_columns AS x WHERE x.object_id = i.object_id AND x.index_id = i.index_id AND x.key_ordinal > 0)
            FROM sys.indexes AS i JOIN sys.tables AS t ON t.object_id = i.object_id JOIN sys.schemas AS s ON s.schema_id = t.schema_id
            JOIN sys.index_columns AS ic ON ic.object_id = i.object_id AND ic.index_id = i.index_id AND ic.key_ordinal = 1
            JOIN sys.columns AS c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
            WHERE i.is_primary_key = 1 AND s.name IN ('v2', 'rec');
            """, cn).ExecuteReaderAsync())
            while (await r.ReadAsync()) cles[r.GetString(0)] = (r.GetString(1), r.GetInt32(2));

        var tables = new List<Table>();
        foreach (var (v2, cible) in volumes.Lignes)
        {
            var nom = Fiches.TryGetValue(v2, out var fiche) ? fiche.TableV3 : $"v2.{v2}";
            if (!colonnes.TryGetValue(nom, out var siennes) || !cles.TryGetValue(nom, out var cle) || cle.Nombre != 1
                || !siennes.Single(c => c.Nom.Equals(cle.Colonne, StringComparison.OrdinalIgnoreCase)).Entier)
            {
                noter($"{nom} : absente, ou sans cle entiere d'une colonne -- laissee telle quelle");
                continue;
            }
            var code = fiche.Code ?? (cle.Colonne.IndexOf("_ID_", StringComparison.Ordinal) is var p and >= 0 ? cle.Colonne[(p + 4)..] : cle.Colonne);
            tables.Add(new Table { V2 = v2, Nom = nom, Cle = cle.Colonne, Code = code, Cible = cible, Colonnes = siennes });
        }
        await Executer(cn, "IF SCHEMA_ID('banc') IS NULL EXEC('CREATE SCHEMA banc');");
        foreach (var t in tables)
        {
            await using var r = await new SqlCommand($"SELECT COUNT_BIG(*), ISNULL(MAX(CONVERT(bigint, [{t.Cle}])), 0) FROM {t.Sql}", cn) { CommandTimeout = 0 }.ExecuteReaderAsync();
            await r.ReadAsync();
            t.Lignes = r.GetInt64(0);
            t.Decalage = r.GetInt64(1) + 1;
            t.Copies = t.Lignes == 0 ? 1 : (int)Math.Max(1, (t.Cible + t.Lignes - 1) / t.Lignes);
        }
        var copiees = tables.Where(t => t.Copies > 1).ToList();
        // Un code porte par deux tables copiees (DEMAT_MAJFO et DEMAT_MAJFO_DCA : MAJFO_ID_MAJFO) ne designe aucune des deux.
        var parCode = copiees.GroupBy(t => t.Code, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() == 1).ToDictionary(g => g.Key, g => g.Single(), StringComparer.OrdinalIgnoreCase);

        await Executer(cn, $"""
            CREATE TABLE banc.Nombres (n int NOT NULL PRIMARY KEY);
            INSERT INTO banc.Nombres (n) SELECT TOP ({copiees.Select(t => t.Copies).DefaultIfEmpty(1).Max()}) ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) - 1
            FROM sys.all_columns AS a CROSS JOIN sys.all_columns AS b;
            """);
        foreach (var t in copiees)
        {
            // La copie 0 (les lignes de la copie de dev), et le rang de chaque ligne : la copie k de la ligne de rang r a la cle Decalage + (k-1)*Lignes + r.
            await Executer(cn, $"""
                SELECT * INTO {t.Source} FROM {t.Sql};
                SELECT CONVERT(bigint, [{t.Cle}]) AS IdOrig, ROW_NUMBER() OVER (ORDER BY [{t.Cle}]) - 1 AS Rang INTO {t.Rang} FROM {t.Sql};
                ALTER TABLE {t.Rang} ALTER COLUMN IdOrig bigint NOT NULL;
                ALTER TABLE {t.Rang} ADD PRIMARY KEY (IdOrig);
                ALTER TABLE {t.Sql} DISABLE TRIGGER ALL;
                ALTER TABLE {t.Sql} NOCHECK CONSTRAINT ALL;
                """);
            await using (var r = await new SqlCommand($"""
                SELECT i.name, i.is_unique_constraint FROM sys.indexes AS i
                WHERE i.object_id = OBJECT_ID(N'{t.Nom}') AND i.is_unique = 1 AND i.is_primary_key = 0;
                SELECT 1 FROM sys.change_tracking_tables WHERE object_id = OBJECT_ID(N'{t.Nom}');
                """, cn).ExecuteReaderAsync())
            {
                var uniques = new List<(string Nom, bool Contrainte)>();
                while (await r.ReadAsync()) uniques.Add((r.GetString(0), r.GetBoolean(1)));
                await r.NextResultAsync();
                var suivi = await r.ReadAsync();
                await r.CloseAsync();
                foreach (var u in uniques)
                {
                    await Executer(cn, u.Contrainte ? $"ALTER TABLE {t.Sql} DROP CONSTRAINT [{u.Nom}];" : $"DROP INDEX [{u.Nom}] ON {t.Sql};");
                    noter($"{t.Nom} : index unique {u.Nom} retire (la base jetable sert a lire)");
                }
                if (suivi) await Executer(cn, $"ALTER TABLE {t.Sql} DISABLE CHANGE_TRACKING;");
            }
        }

        foreach (var t in copiees)
        {
            var debut = Stopwatch.StartNew();
            var jointures = new StringBuilder();
            var expressions = new List<string>();
            var n = 0;
            string Lien(string colonne, Table visee)
            {
                var alias = $"p{++n}";
                jointures.AppendLine($"LEFT JOIN {visee.Rang} AS {alias} ON {alias}.IdOrig = s.[{colonne}]");
                // La copie k vise la copie (k modulo Copies) de la table visee ; au-dela d'un tour (k / Copies > 0), une AUTRE ligne de la
                // copie, decalee de Ecart rangs par tour : les enfants se repartissent sur toutes les lignes visees, comme dans RIG_DEV, au lieu
                // de s'entasser sur celles qui en avaient dans la copie de dev (391 dossiers sur 10 519 y ont une personne morale).
                return $"CASE WHEN {alias}.IdOrig IS NULL OR k.n % {visee.Copies} = 0 THEN s.[{colonne}] " +
                       $"ELSE {visee.Decalage} + CONVERT(bigint, k.n % {visee.Copies} - 1) * {visee.Lignes} " +
                       $"+ ({alias}.Rang + CONVERT(bigint, k.n / {visee.Copies}) * {Ecart}) % {visee.Lignes} END";
            }
            Table? Vise(string colonne)
            {
                if (Fiches.TryGetValue(t.V2, out var f))
                    return f.Liens.TryGetValue(colonne, out var c) && parCode.TryGetValue(c, out var v) ? v : null;
                var m = Regex.Match(colonne, "^[A-Za-z0-9]+?_ID_(?<s>.+)$");
                if (!m.Success) return null;
                var s = m.Groups["s"].Value;
                return parCode.TryGetValue(s, out var a) ? a : parCode.GetValueOrDefault(s.Split('_')[0]);
            }
            var colonnesInserees = t.Colonnes.Where(c => !c.Calculee).ToList();
            foreach (var c in colonnesInserees)
            {
                var siren = Sirens.FirstOrDefault(s => s.Table.Equals(t.Nom, StringComparison.OrdinalIgnoreCase) && s.Colonne.Equals(c.Nom, StringComparison.OrdinalIgnoreCase));
                if (c.Nom.Equals(t.Cle, StringComparison.OrdinalIgnoreCase))
                    expressions.Add($"{t.Decalage} + CONVERT(bigint, k.n - 1) * {t.Lignes} + r.Rang");
                else if (Numeros.Any(n => n.Table.Equals(t.Nom, StringComparison.OrdinalIgnoreCase) && n.Colonne.Equals(c.Nom, StringComparison.OrdinalIgnoreCase)))
                {
                    if (t.Copies > 1000) throw new InvalidOperationException($"{t.Nom} : {t.Copies} copies, trois chiffres ne les distinguent plus dans {c.Nom}");
                    expressions.Add($"CASE WHEN s.[{c.Nom}] IS NULL OR LEN(s.[{c.Nom}]) < 5 THEN s.[{c.Nom}] " +
                                    $"ELSE 'Z' + RIGHT('00' + CONVERT(varchar(4), k.n), 3) + SUBSTRING(s.[{c.Nom}], 5, 100) END");
                }
                else if (siren.Table is not null)
                {
                    var copie = siren.CopieDe is { } code && parCode.TryGetValue(code, out var de) ? $"k.n % {de.Copies}" : "k.n";
                    expressions.Add($"CASE WHEN s.[{c.Nom}] IS NULL OR LEN(s.[{c.Nom}]) < 4 OR {copie} = 0 OR {copie} > 99 THEN s.[{c.Nom}] " +
                                    $"ELSE 'Z' + RIGHT('0' + CONVERT(varchar(3), {copie}), 2) + SUBSTRING(s.[{c.Nom}], 4, 100) END");
                }
                else if (t.Nom == "rcs.Demande" && c.Nom == "IdCompte")
                    // Les comptes ne sont pas copies : la demande d'un agent va, dans la copie k, a un agent fictif (-k). Sinon chacun aurait
                    // 525 fois ses demandes de la copie de dev (RIG_DEV : 847 pour arthur.lepley, 1 420 pour BENIER, 18/12/2026).
                    expressions.Add($"CASE WHEN s.[{c.Nom}] IS NULL THEN NULL ELSE -k.n END");
                else if (t.Nom == "v2.VIDIGED_INDEX" && c.Nom == "VGIDX_ID_ENTITE")
                {
                    var pc = parCode.GetValueOrDefault("PRCLL");
                    var instance = parCode.GetValueOrDefault("INSTN");
                    expressions.Add("CASE s.VGIDX_TYPE_ENTITE" +
                        (pc is null ? "" : $" WHEN 'PROCEDURE_COLLECTIVE' THEN {Lien(c.Nom, pc)}") +
                        (instance is null ? "" : $" WHEN 'INSTANCE' THEN {Lien(c.Nom, instance)}") + $" ELSE s.[{c.Nom}] END");
                }
                else if (c.Entier && Vise(c.Nom) is { } visee)
                    expressions.Add(Lien(c.Nom, visee));
                else if (c.Lob && c.Nullable && !citees.Contains(c.Nom))
                    expressions.Add("NULL");
                else
                    expressions.Add($"s.[{c.Nom}]");
            }
            var liste = string.Join(", ", colonnesInserees.Select(c => $"[{c.Nom}]"));
            var identite = colonnesInserees.Any(c => c.Identite);
            var reste = t.Cible - t.Lignes;
            var parLot = (int)Math.Max(1, 500_000 / Math.Max(1, t.Lignes));
            for (var k1 = 1; k1 < t.Copies; k1 += parLot)
            {
                var k2 = Math.Min(t.Copies, k1 + parLot);
                await Executer(cn, $"""
                    {(identite ? $"SET IDENTITY_INSERT {t.Sql} ON;" : "")}
                    INSERT INTO {t.Sql} WITH (TABLOCK) ({liste})
                    SELECT {string.Join(", ", expressions)}
                    FROM {t.Source} AS s
                    JOIN {t.Rang} AS r ON r.IdOrig = s.[{t.Cle}]
                    JOIN banc.Nombres AS k ON k.n >= {k1} AND k.n < {k2}
                    {jointures}
                    WHERE CONVERT(bigint, k.n - 1) * {t.Lignes} + r.Rang < {reste};
                    {(identite ? $"SET IDENTITY_INSERT {t.Sql} OFF;" : "")}
                    """);
            }
            noter($"{t.Nom} : {t.Lignes:N0} lignes x {t.Copies} copies -> {t.Cible:N0} ({debut.Elapsed.TotalSeconds:0} s ; liens : " +
                  $"{string.Join(", ", colonnesInserees.Where(c => c.Entier && !c.Nom.Equals(t.Cle, StringComparison.OrdinalIgnoreCase) && Vise(c.Nom) is not null).Select(c => $"{c.Nom}->{Vise(c.Nom)!.Nom}"))})");
        }
        await Executer(cn, "EXEC sp_updatestats;");
        noter("statistiques mises a jour (sp_updatestats)");
    }

    /// <summary>La base sans les index du lot : ceux d'IndexDesLectures et celui de REC-012_index-lectures, s'ils sont deja la.</summary>
    private static async Task RetirerIndexDuLotAsync(SqlConnection cn, Action<string> noter)
    {
        var noms = IndexDesLectures.Tous.Select(i => (Table: i.NomTable, i.Nom)).Append(("rcs.Dossier", "IX_Dossier_IdIdentite")).ToList();
        var retires = 0;
        foreach (var (table, nom) in noms)
        {
            await using var cmd = new SqlCommand($"IF INDEXPROPERTY(OBJECT_ID(N'{table.Replace("[", "").Replace("]", "")}'), N'{nom}', 'IndexID') IS NOT NULL " +
                                                 $"BEGIN DROP INDEX [{nom}] ON {table}; SELECT 1; END ELSE SELECT 0;", cn) { CommandTimeout = 0 };
            retires += Convert.ToInt32(await cmd.ExecuteScalarAsync(), CultureInfo.InvariantCulture);
        }
        noter($"avant : {retires} index du lot retires de la base restauree");
    }

    // ============================================================ LES MESURES

    private static async Task<List<Mesure>> MesurerAsync(SqlConnection cn, string greffe, string quand, Action<string> noter)
    {
        var mesures = new List<Mesure>();
        async Task Froid() => await Executer(cn, "CHECKPOINT; DBCC DROPCLEANBUFFERS WITH NO_INFOMSGS;");
        async Task Chrono(string lecture, string quoi, Func<CancellationToken, Task<string>> lire, TimeSpan seuil)
        {
            await Froid();
            using var limite = new CancellationTokenSource(TimeSpan.FromMinutes(3));
            var c = Stopwatch.StartNew();
            string resultat;
            try { resultat = await lire(limite.Token); }
            catch (Exception e) when (e is SqlException or OperationCanceledException) { resultat = $"PANNE : {e.GetType().Name} {e.Message.Split('\n')[0]}"; }
            c.Stop();
            var m = new Mesure(lecture, quoi, c.ElapsedMilliseconds, resultat, c.Elapsed < seuil && !resultat.StartsWith("PANNE", StringComparison.Ordinal));
            mesures.Add(m);
            noter($"{quand} : {lecture} {quoi} : {m.Ms} ms -- {m.Resultat}");
        }

        // L'accueil : toutes les alertes, comme le serveur les lit (ses delais), puis une a une.
        await Chrono("alertes", "toutes (LireAsync)", async ct =>
        {
            var ratees = new List<string>();
            var lues = await LectureAlertes.LireAsync(cn, greffe, ct, (code, e) => ratees.Add($"{code} ({(e is OperationCanceledException ? "délai" : e.GetType().Name)})"));
            var nulles = lues.Comptes.Where(c => c.Nombre is null).Select(c => c.Code).ToList();
            return nulles.Count == 0 ? $"{lues.Comptes.Length} comptées, total {lues.Comptes.Sum(c => c.Nombre)}"
                                     : $"{nulles.Count} NON COMPTÉE(S) : {string.Join(", ", ratees)}";
        }, SeuilAlertes);
        if (mesures[^1].Resultat.Contains("NON COMPT", StringComparison.Ordinal)) mesures[^1] = mesures[^1] with { Seuil = false };
        foreach (var r in LectureAlertes.Requetes.Where(r => r.Greffes.Length == 0 || r.Greffes.Contains(greffe)))
            await Chrono("alertes", $"alerte {r.Code}", async ct => $"{await LectureAlertes.CompterAsync(cn, r.Depuis, ct)}", TimeSpan.MaxValue);

        // La page du dossier.
        foreach (var numero in Dossiers)
        {
            await Chrono("dossier", $"{numero} : bandeau et Kbis", async ct => (await LectureDossier.LireAsync(cn, greffe, numero, ct)) is { } d ? $"{d.Designation}, {d.Extrait.Length} rubriques" : "absent", SeuilPage);
            await Chrono("dossier", $"{numero} : informations", async ct => (await LectureInformationsDossier.LireAsync(cn, numero, ct)) is not null ? "lu" : "absent", SeuilPage);
            await Chrono("dossier", $"{numero} : pièces", async ct => (await LecturePiecesDossier.LireAsync(cn, numero, ct)) is { } p ? $"{p.Length} éléments" : "absent", SeuilPage);
        }
        var instance = Convert.ToString(await new SqlCommand("""
            SELECT TOP (1) i.INSTN_NUM_ROLE FROM jeu.InstanceV2 AS i JOIN pcol.ProcedureCollective AS p ON p.Id = i.INSTN_ID_PRCLL
            WHERE p.NumeroProcedure = '2023RJ0021' AND i.INSTN_NUM_ROLE IS NOT NULL ORDER BY i.INSTN_ID_INSTN;
            """, cn) { CommandTimeout = 0 }.ExecuteScalarAsync(), CultureInfo.InvariantCulture);
        foreach (var numero in Judiciaires.Append(instance).OfType<string>().Where(n => n.Length > 0))
            await Chrono("judiciaire", numero, async ct => (await LectureDossierJudiciaire.LireAsync(cn, numero, ct)) is { } a ? $"{a.Nom}, lu" : "absent", SeuilPage);

        // Les taches de l'agent.
        foreach (var agent in Agents)
        {
            var id = await new SqlCommand($"SELECT Id FROM soc.Compte WHERE CompteWindows = N'{agent}'", cn).ExecuteScalarAsync();
            if (id is int compte)
                await Chrono("tâches", agent, async ct => { var t = await LectureTaches.LireAsync(cn, compte, DateTime.Today, ct); return $"{t.Total} tâches"; }, SeuilPage);
        }
        return mesures;
    }

    private static async Task Executer(SqlConnection cn, string sql)
    {
        await using var cmd = new SqlCommand(sql, cn) { CommandTimeout = 0 };
        await cmd.ExecuteNonQueryAsync();
    }

    private static async Task<long> NombreAsync(SqlConnection cn, string sql)
        => Convert.ToInt64(await new SqlCommand(sql, cn) { CommandTimeout = 0 }.ExecuteScalarAsync(), CultureInfo.InvariantCulture);
}
