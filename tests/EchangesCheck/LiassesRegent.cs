using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using RigV3.Bancs;
using RigV3.Base;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur;
using RigV3.Serveur.Import;
using RigV3.Serveur.Socle.Comptes;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.Echanges;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Supervision;

// La liasse REGENT que le greffe émet (lot 15 du plan-9ec7f16d, Serveur/Socle/Echanges/LiassesRegent.cs). De vraies liasses de RIG v2, tirées au sort par évènement dans RIG_DEV :
// la V3 part des DONNÉES du dossier et son XML est comparé caractère par caractère à celui que RIG v2 a gardé (CFE_LIASSE_XML_FILE.LIAFILE_XML), organismes compris.
//   --regent [n]        n liasses par évènement (20 par défaut), avec RIGV3_FORMALITES_REFERENCE=RIG_DEV ;
//   --regent-refus      toutes celles depuis le 01/07/2025 : ce que la V3 refuse encore, compté par motif.
internal static partial class BancDemat
{
    private static readonly string[] TablesRegent = ["DEMANDE", "DEMAT_LIASSE_CFE", "JOURNAL_ANNONCES", "CFE_LIASSE_XML_FILE", "CFE_LIASSE_XML"];
    private const string EvenementsRegent = "'29M','94M','40M','94P','51M','40P','96M','29P','21P','96P','61M','52M','41P','60M'";

    // Sans RIGV3_FORMALITES_REFERENCE=RIG_DEV (le banc par défaut) : la copie de dev du poste, celle des autres sections.
    private static string sourceRegent = "";

    private static async Task<bool> ChoisirSourceAsync()
    {
        var reelles = Environment.GetEnvironmentVariable("RIGV3_FORMALITES_REFERENCE") == "RIG_DEV";
        if (reelles) sourceRegent = RigDev;
        else
        {
            var copie = JsonNode.Parse(await File.ReadAllTextAsync(Environment.GetEnvironmentVariable("RIGV3_DONNEES_DEV") is { Length: > 0 } f ? f
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RigV3", "donnees-dev.json")))!;
            var b = new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs());
            if (!string.Equals(b.DataSource, (string)copie["serveur"]!, StringComparison.OrdinalIgnoreCase)) b = new(BaseJetable.ServeurDeveloppement) { DataSource = (string)copie["serveur"]! };
            b.InitialCatalog = (string)copie["copie"]!;
            sourceRegent = b.ConnectionString;
        }
        return reelles;
    }

    public static async Task RegentAsync(string racine, Action<bool, string> exiger, int parEvenement, bool refus)
    {
        await using var commune = await BaseJetable.CreerAsync("RegentEdi");
        await using var greffe = await BaseJetable.CreerAsync("RegentGreffe");
        var (edi, cn) = (commune.Connexion, greffe.Connexion);
        foreach (var b in new[] { commune, greffe }) await Migrateur.AppliquerAsync(b.Connexion, Path.Combine(racine, "Base", "migrations"));
        var reelles = await ChoisirSourceAsync();
        await StructureRegentAsync(cn);
        // Hors des liasses recalculées dans la base d'essai (émetteur « GIMPO ») après la copie de production.
        var tirees = await Lignes(sourceRegent, $"""
            SELECT * FROM (SELECT f.LIAFILE_ID_LIAFILE id, f.LIAFILE_ID_ACTRC action_, f.LIAFILE_LISTE_CODE_EVT evt, f.LIAFILE_XML x, a.ACTRC_ID_DSRCS dossier, a.ACTRC_ID_PSSCF passage,
                    ROW_NUMBER() OVER (PARTITION BY f.LIAFILE_LISTE_CODE_EVT ORDER BY HASHBYTES('MD5', CONCAT('{Graine}', f.LIAFILE_ID_LIAFILE))) rang, COUNT(*) OVER (PARTITION BY f.LIAFILE_LISTE_CODE_EVT) total
                FROM dbo.CFE_LIASSE_XML_FILE f JOIN dbo.ACTION_RCS a ON a.ACTRC_ID_ACTRC = f.LIAFILE_ID_ACTRC
                WHERE f.LIAFILE_DATE_CREATION BETWEEN '20250701' AND '20260401' AND f.LIAFILE_XML LIKE '%<Emetteur>G3802</Emetteur>%' {(refus ? "" : $"AND f.LIAFILE_LISTE_CODE_EVT IN ({EvenementsRegent})")}) t
            WHERE rang <= {(refus ? 100000 : parEvenement)} ORDER BY total DESC, evt, rang
            """);
        var bilan = new List<(string Evt, int Total, bool Egal, string? Motif)>();
        var redigees = new HashSet<int>();   // de quoi jouer le passage du soir : des formalités que la V3 rédige
        await using var cnGreffe = new SqlConnection(cn);
        await cnGreffe.OpenAsync();
        foreach (var lot in tirees.Chunk(200))
        {
            await DossiersRegentAsync(cn, lot);
            var organismes = (await Lignes(cn, "SELECT LIAXML_ID_LIAFILE f, RTRIM(LIAXML_DESTINATAIRE) d FROM v2.CFE_LIASSE_XML ORDER BY LIAXML_ID_LIAXML")).ToLookup(l => (int)l["f"]!, l => (string)l["d"]!);
            foreach (var t in lot)
            {
                var (evt, attendu, id) = ((string)t["evt"]!, (string)t["x"]!, (int)t["id"]!);
                string? motif;
                await using (var tx = (SqlTransaction)await cnGreffe.BeginTransactionAsync())
                {
                    await RemonterAsync(cnGreffe, tx, (int)t["dossier"]!, (int)t["action_"]!);
                    var g = new GesteEnCours(cnGreffe, tx, new GesteEcran(TypeGeste.Creer, [], new Dictionary<string, string>()), new Appelant(0, "banc", "banc", false, false, false), DateTime.Now, null!);
                    var emission = DateTime.ParseExact(XDocument.Parse(attendu).Root!.Element("DateHeureEmission")!.Value, "yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture);
                    try
                    {
                        var l = await LiassesRegent.RedigerAsync(g, Greffe, (int)t["action_"]!, emission, default);
                        motif = l is null ? "aucun évènement transmis" : l.Xml != attendu ? EcartRegent(attendu, l.Xml) : !l.Destinataires.SequenceEqual(organismes[id]) ? "organismes" : string.Join(";", l.Evenements) != evt ? "évènements" : null;
                    }
                    catch (InvalidDataException e) { motif = "refusée : " + e.Message; }
                }
                bilan.Add((evt, (int)t["total"]!, motif is null, motif));
                if (motif is null) redigees.Add((int)t["action_"]!);
                if (motif is null || refus && Environment.GetEnvironmentVariable("RIGV3_REGENT_DETAIL") is not ("1" or "2")) continue;
                Console.WriteLine($"  écart {evt} liasse {id} action {t["action_"]} : {motif}");
                if (Environment.GetEnvironmentVariable("RIGV3_REGENT_DETAIL") != "1") continue;
                // De quoi trancher un écart : l'état d'aujourd'hui des lieux et des évènements (numéros et codes seuls, aucune donnée personnelle).
                foreach (var l in await Lignes(cn, $"SELECT Id i, TypeAdresse t, Etat e, IdActionOuverture d, IdActionFermeture f, EstSupprime s, Categorie c, IdAdresse a FROM rcs.Etablissement WHERE IdDossier = {t["dossier"]}"))
                    Console.WriteLine($"      action {t["action_"]} lieu {string.Join(" | ", l.Select(x => $"{x.Key}={x.Value}"))}");
                foreach (var code in System.Text.RegularExpressions.Regex.Matches(motif, @"\.3 « (\d{5}) »").Select(m => m.Groups[1].Value).Distinct())
                    foreach (var l in await Lignes(cn, $"SELECT Id, Nom, CodePostal, CodeInsee, EstPerime FROM ref.Commune WHERE CodeInsee = '{code}'"))
                        Console.WriteLine($"      commune {string.Join(" | ", l.Select(x => $"{x.Key}={x.Value}"))}");
                foreach (var l in await Lignes(cn, $"SELECT e.TypeEvenement c, t.CodePartenaire n FROM rcs.EvenementRegistre e LEFT JOIN edi.EquivalenceCode t ON t.Liste = 'rcs.TypeEvenementRegistre' AND t.CodeGreffe = e.TypeEvenement WHERE e.IdAction = {t["action_"]}"))
                    Console.WriteLine($"      évènement {l["c"]} -> {l["n"]}");
            }
        }
        if (refus)
        {
            foreach (var m in bilan.Where(b => b.Motif is not null).GroupBy(b => b.Motif!.StartsWith("refusée") ? b.Motif! : "écart : " + string.Join(", ", b.Motif!.Split(", ").Select(x => x.Split(" « ")[0]))).OrderByDescending(m => m.Count()))
                Console.WriteLine($"  {m.Count(),5}  {m.Key}");
        }
        foreach (var e in bilan.GroupBy(b => b.Evt).Where(e => !refus || e.Any(b => !b.Egal))) Console.WriteLine($"  {e.Key,-6} {e.First().Total,5} liasses depuis le 01/07/2025 : {e.Count(b => b.Egal)} identiques sur {e.Count()}");
        var egales = bilan.Count(b => b.Egal);
        var usage = bilan.GroupBy(b => b.Evt).Sum(e => e.First().Total * (double)e.Count(b => b.Egal) / e.Count()) / Math.Max(1, bilan.GroupBy(b => b.Evt).Sum(e => e.First().Total));
        if (reelles) exiger(bilan.Count > 0 && egales >= 0.9 * bilan.Count && usage >= 0.9, $"liasses REGENT {(refus ? "toutes" : "tirées au sort")} : {egales}/{bilan.Count} au caractère près comme RIG v2, {100 * usage:0.0} % en usage");
        if (refus) return;
        if (reelles) await FichiersRegentAsync(exiger);
        // La copie de dev du poste n'a pas les liasses gardées : cinq formalités transmises y suffisent au passage du soir.
        if (tirees.Count == 0) tirees = await Lignes(sourceRegent, $"""
            SELECT TOP (5) 0 id, a.ACTRC_ID_ACTRC action_, a.ACTRC_ID_DSRCS dossier, a.ACTRC_ID_PSSCF passage FROM dbo.ACTION_RCS a JOIN dbo.PASSAGE_CFE p ON p.PSSGC_ID_PSSCF = a.ACTRC_ID_PSSCF JOIN dbo.INSCRIPTION_RCS i ON i.INSRC_ID_INSRC = a.ACTRC_ID_INSRC
            WHERE a.ACTRC_ETAT_ACTION = '2' AND p.PSSGC_EMISSION_EDI = 1 AND p.PSSGC_NUM_LIAISON LIKE 'G%' AND i.INSRC_DATE_FORMALITE >= '20250701'
              AND NOT EXISTS (SELECT 1 FROM dbo.EVENEMENT_RCS e JOIN dbo.CODE_EVENEMENT_RCS c ON c.R_CODEEVENEM_VALEUR = e.EVNRC_CODE_EVENEMENT_RCS WHERE e.EVNRC_ID_ACTRC = a.ACTRC_ID_ACTRC AND ISNULL(c.R_CODEEVENEM_VALEUR_NFEAI_EMIS, '') NOT IN ('', '29M', '94M', '29P', '94P'))
              AND EXISTS (SELECT 1 FROM dbo.EVENEMENT_RCS e JOIN dbo.CODE_EVENEMENT_RCS c ON c.R_CODEEVENEM_VALEUR = e.EVNRC_CODE_EVENEMENT_RCS WHERE e.EVNRC_ID_ACTRC = a.ACTRC_ID_ACTRC AND c.R_CODEEVENEM_VALEUR_NFEAI_EMIS IN ('29M', '94M', '29P', '94P'))
            ORDER BY HASHBYTES('MD5', CONCAT('{Graine}', a.ACTRC_ID_ACTRC))
            """);
        await EnvoiRegentAsync(commune, greffe, redigees.Count < 5 ? tirees : [.. tirees.Where(t => redigees.Contains((int)t["action_"]!))], exiger);
    }

    /// <summary>Les vrais flux et les vrais fichiers LIASSE_CFE de RIG v2 (EDI_GREFFE_2025) : le flux tiré de la liasse, sa référence, et le fichier qui réunit ceux d'un organisme.</summary>
    private static async Task FichiersRegentAsync(Action<bool, string> exiger)
    {
        var fichiers = await Lignes(EdiDev, $"""
            SELECT TOP (20) f.FICSOR_ID_FICSOR id, f.FICSOR_FICHIER x, f.FICSOR_NOM_FICHIER nom FROM dbo.FICHIER_SORTANT f WHERE f.FICSOR_CODE_EDI = 'LIASSE_CFE' AND f.FICSOR_FICHIER IS NOT NULL
              AND EXISTS (SELECT 1 FROM dbo.FLUX_SORTANT x WHERE x.FLUSOR_ID_FICSOR = f.FICSOR_ID_FICSOR AND x.FLUSOR_CODE_GREFFE = '3801') ORDER BY HASHBYTES('MD5', CONCAT('{Graine}', f.FICSOR_ID_FICSOR))
            """);
        static DateTime Emission(XElement racine) => DateTime.ParseExact(racine.Element("DateHeureEmission")!.Value, "yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture);
        int flux = 0, fluxEgaux = 0, references = 0, egaux = 0;
        foreach (var f in fichiers)
        {
            var parts = await Lignes(EdiDev, $"SELECT FLUSOR_RIG_ID rig, FLUSOR_FLUX x, FLUSOR_REFERENCE r FROM dbo.FLUX_SORTANT WHERE FLUSOR_ID_FICSOR = {f["id"]} ORDER BY FLUSOR_DATE_CREATION, FLUSOR_ID_FLUSOR");
            var liasses = (await Lignes(RigDev, $"""
                SELECT x.LIAXML_ID_LIAXML id, f.LIAFILE_XML x, RTRIM(x.LIAXML_DESTINATAIRE) d, f.LIAFILE_ID_ACTRC a, RTRIM(p.PSSGC_NUM_LIAISON) n, d.DSSRC_NUM_GESTION g, f.LIAFILE_LISTE_CODE_EVT e
                FROM dbo.CFE_LIASSE_XML x JOIN dbo.CFE_LIASSE_XML_FILE f ON f.LIAFILE_ID_LIAFILE = x.LIAXML_ID_LIAFILE JOIN dbo.ACTION_RCS a ON a.ACTRC_ID_ACTRC = f.LIAFILE_ID_ACTRC
                JOIN dbo.PASSAGE_CFE p ON p.PSSGC_ID_PSSCF = a.ACTRC_ID_PSSCF JOIN dbo.DOSSIER_RCS d ON d.DSSRC_ID_DSRCS = a.ACTRC_ID_DSRCS WHERE x.LIAXML_ID_LIAXML IN ({string.Join(",", parts.Select(x => x["rig"]))})
                """)).ToDictionary(l => (int)l["id"]!);
            foreach (var x in parts)
            {
                flux++;
                if (!liasses.TryGetValue(Convert.ToInt32(x["rig"]), out var l)) { Console.WriteLine($"  flux du fichier {f["id"]} : liasse {x["rig"]} absente de RIG_DEV"); continue; }
                var attendu = Encoding.UTF8.GetString((byte[])x["x"]!);
                var obtenu = LiassesRegent.Pour((string)l["d"]!, Emission(XDocument.Parse(attendu.TrimStart('\uFEFF')).Root!), [(string)l["x"]!]);
                if (attendu == obtenu) fluxEgaux++;
                else Console.WriteLine($"  écart flux, fichier {f["id"]} liasse {x["rig"]} : {EcartRegent(attendu.TrimStart('\uFEFF'), obtenu)}");
                var r = new ParametresV2().Fixer("Destinataire", (string)l["d"]!).Fixer("IdActionRcs", $"{l["a"]}").Fixer("NumeroLiasseInitiale", (string)l["n"]!).Fixer("NumDossierRcs", (string)l["g"]!).Fixer("Evts", ((string)l["e"]!).Replace(';', '-')).ToString();
                if (r == (string)x["r"]!) references++; else Console.WriteLine($"  écart référence, liasse {x["rig"]}");
            }
            var octets = (byte[])f["x"]!;
            var racine = XDocument.Parse(Encoding.UTF8.GetString(octets).TrimStart('\uFEFF')).Root!;
            var fichier = LiassesRegent.Pour(racine.Element("Destinataire")!.Value, Emission(racine), [.. parts.Select(x => Encoding.UTF8.GetString((byte[])x["x"]!).TrimStart('\uFEFF'))]);
            if (Encoding.UTF8.GetBytes(fichier).AsSpan().SequenceEqual(octets)) egaux++;
            else Console.WriteLine($"  écart fichier {f["id"]} ({octets.Length} octets, {parts.Count} liasses) : {EcartRegent(Encoding.UTF8.GetString(octets).TrimStart('\uFEFF'), fichier)}");
        }
        exiger(flux > 0 && fluxEgaux >= 0.9 * flux && references >= 0.9 * flux, $"liasses REGENT, vrais flux par organisme : {fluxEgaux}/{flux} identiques à l'octet, {references}/{flux} références");
        exiger(fichiers.Count > 0 && egaux >= 0.9 * fichiers.Count, $"liasses REGENT, vrais fichiers par organisme : {egaux}/{fichiers.Count} identiques à l'octet");
    }

    /// <summary>Le passage du soir de bout en bout, sur les dossiers restés dans la base d'essai : éteint par défaut, une seule fois, une formalité refusée n'arrête pas les autres, une coupure ne double rien.</summary>
    private static async Task EnvoiRegentAsync(BaseJetable commune, BaseJetable greffe, IReadOnlyList<Dictionary<string, object?>> tirees, Action<bool, string> exiger)
    {
        void Exiger(bool ok, string quoi) => exiger(ok, "liasses REGENT, passage du soir : " + quoi);
        var (edi, cn) = (commune.Connexion, greffe.Connexion);
        var serveur = new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs()) { InitialCatalog = "" };
        await using (var c = new SqlConnection(edi))
        {
            await c.OpenAsync();
            await using var cmd = new SqlCommand("""
                INSERT INTO soc.Greffe (CodeGreffe, Nom, Serveur, BaseV2, BaseV3, BaseV3CreeeLe, EstBeta, EstOutreMer, Fuseau, ModifiePar, ModifieLe)
                VALUES (@c, @c, @s, @c, @b, SYSDATETIME(), 0, 0, 'Romance Standard Time', 'banc', SYSDATETIME());
                """, c);
            cmd.Parameters.AddWithValue("@c", Greffe);
            cmd.Parameters.AddWithValue("@s", serveur.DataSource);
            cmd.Parameters.AddWithValue("@b", greffe.Nom);
            await cmd.ExecuteNonQueryAsync();
        }
        // Cinq formalités du dernier lot, sans leur liasse ; la première perd son numéro de liaison (refus), les autres se transmettent (jumeaux).
        var actions = tirees.Chunk(200).Last().Select(t => (int)t["action_"]!).Distinct().Take(5).ToList();
        await DossiersRegentAsync(cn, [.. tirees.Where(t => actions.Contains((int)t["action_"]!)).DistinctBy(t => (int)t["action_"]!)]);
        await Jouer(cn, $"""
            DROP TABLE v2.CFE_LIASSE_XML; DROP TABLE v2.CFE_LIASSE_XML_FILE;
            CREATE TABLE v2.CFE_LIASSE_XML_FILE (LIAFILE_ID_LIAFILE int IDENTITY NOT NULL, LIAFILE_DATE_CREATION datetime NOT NULL, LIAFILE_XML varchar(max) NOT NULL, LIAFILE_ID_ACTRC int NOT NULL, LIAFILE_LISTE_CODE_EVT varchar(100) NULL, LIAFILE_ETAT char(1) NULL, LIAFILE_DATE_ENVOI datetime NULL);
            CREATE TABLE v2.CFE_LIASSE_XML (LIAXML_ID_LIAXML int IDENTITY NOT NULL, LIAXML_ID_LIAFILE int NOT NULL, LIAXML_DATE_CREATION datetime NOT NULL, LIAXML_DESTINATAIRE varchar(20) NOT NULL, LIAXML_ETAT varchar(20) NOT NULL, LIAXML_DATE_ENVOI datetime NULL);
            ALTER TABLE rcs.InscriptionRegistre NOCHECK CONSTRAINT ALL;
            DELETE FROM rcs.InscriptionRegistre;
            SET IDENTITY_INSERT rcs.InscriptionRegistre ON;
            INSERT INTO rcs.InscriptionRegistre (Id, NumeroChrono, TypeInscription, DateFormalite) SELECT DISTINCT IdInscriptionRegistre, '1', 'M', '20260110' FROM rcs.Action WHERE Id IN ({string.Join(",", actions)}) AND IdInscriptionRegistre IS NOT NULL;
            SET IDENTITY_INSERT rcs.InscriptionRegistre OFF;
            UPDATE p SET NumeroLiaison = 'G', Signataire = NULL, Correspondant = NULL FROM rcs.PassageCfe p JOIN rcs.Action a ON a.IdPassageCfe = p.Id WHERE a.Id = {actions[0]};
            """);
        var dossier = Directory.CreateTempSubdirectory("EchangesRegent_").FullName;
        try
        {
            var bases = new BaseRig(edi);
            var horloge = new BancBanqueDeFrance.Horloge { Utc = new DateTime(2026, 1, 12, 21, 0, 0, DateTimeKind.Utc) };
            LiassesRegentEnvoi Service(params (string, string?)[] cles)
            {
                var c = new ConfigurationBuilder().AddInMemoryCollection(cles.Append((CatalogueGreffes.CleAuthentification, serveur.ConnectionString)).Append((EnvoiAvisRcsBanqueDeFrance.CleDossierSortie, dossier))
                    .Append(($"Echanges:LiassesRegent:{Greffe}:CodeClient", "0003")).Append(($"Echanges:LiassesRegent:{Greffe}:CodeAbonne", "9761")).ToDictionary(x => x.Item1, x => x.Item2)).Build();
                return new(new CatalogueGreffes(bases, c), bases, new JournalErreurs(bases, NullLogger<JournalErreurs>.Instance), new ReglagesSupervision(), c, horloge);
            }
            async Task<int> Dues(LiassesRegentEnvoi s) => (await s.ChargesDuesAsync((await new CatalogueGreffes(bases, new ConfigurationBuilder().AddInMemoryCollection([new(CatalogueGreffes.CleAuthentification, serveur.ConnectionString)]).Build()).ListerAsync()).Single(), horloge.Utc, default)).Count;
            Task Traiter(LiassesRegentEnvoi s) => s.TraiterAsync(new ElementFile(1, LiassesRegentEnvoi.NomTraitement, Greffe, LiassesRegentEnvoi.Charge, 0), default);
            async Task<int> Compter(string base_, string sql) => Convert.ToInt32((await Lignes(base_, $"SELECT ({sql}) n"))[0]["n"], CultureInfo.InvariantCulture);
            string[] Fichiers() => [.. Directory.GetFiles(dossier).Order()];

            var eteint = Service();
            Exiger(await Dues(eteint) == 0, "éteint par défaut, rien n'est dû");
            await Traiter(eteint);
            Exiger(Fichiers().Length == 0 && await Compter(cn, "SELECT COUNT(*) FROM v2.CFE_LIASSE_XML_FILE") == 0, "éteint, il n'écrit rien même si on le lui demande");

            (string, string?)[] allume = [(LiassesRegentEnvoi.CleGreffes, Greffe), (LiassesRegentEnvoi.CleDepuis, "2026-01-10")];
            Exiger(await Dues(Service((LiassesRegentEnvoi.CleGreffes, Greffe), (LiassesRegentEnvoi.CleDepuis, "2026-01-11"))) == 0, "les formalités d'avant le jour de mise en service restent à RIG v2");
            var service = Service(allume);
            horloge.Utc = new DateTime(2026, 1, 12, 14, 0, 0, DateTimeKind.Utc);
            Exiger(await Dues(service) == 0, "rien l'après-midi");
            horloge.Utc = new DateTime(2026, 1, 12, 21, 0, 0, DateTimeKind.Utc);
            Exiger(await Dues(service) == 1, "le soir, les formalités du jour de mise en service sont dues");
            await Traiter(service);
            var liasses = await Compter(cn, "SELECT COUNT(*) FROM v2.CFE_LIASSE_XML_FILE WHERE LIAFILE_ETAT = 'E' AND LIAFILE_DATE_ENVOI IS NOT NULL");
            var partis = await Compter(cn, "SELECT COUNT(*) FROM v2.CFE_LIASSE_XML WHERE LIAXML_ETAT = 'Envoye' AND LIAXML_DESTINATAIRE NOT LIKE '[MXC]%'");
            var organismes = await Compter(cn, "SELECT COUNT(DISTINCT LIAXML_DESTINATAIRE) FROM v2.CFE_LIASSE_XML WHERE LIAXML_DESTINATAIRE NOT LIKE '[MXC]%'");
            var refus = await Lignes(edi, "SELECT Message m FROM soc.ErreurTechnique");
            foreach (var r in refus) Console.WriteLine("  journal : " + r["m"]);
            Exiger(liasses == actions.Count - 1 && refus.Count == 1 && ((string)refus[0]["m"]!).Contains($"Formalité {actions[0]} "), $"{liasses} liasses rédigées et parties, la cinquième refusée et nommée au journal");
            var fichiers = Fichiers();
            Exiger(fichiers.Length == organismes && organismes > 0 && fichiers.Sum(x => XDocument.Load(x).Descendants("Liasse").Count()) == partis
                && await Compter(edi, $"SELECT COUNT(*) FROM edi.FluxSortant WHERE CodeEdi = 'LIASSE_CFE' AND Etat = 2 AND IdFichier IS NOT NULL") == partis, $"un fichier par organisme ({fichiers.Length}), {partis} liasses dedans, chaque flux rangé dans le sien");
            Exiger(fichiers.All(x => System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(x), @"^C0003A9761L\d{6}D20260112H220000TFORMAPFORM\.xml$")), "les fichiers portent le nom de RIG v2");
            Exiger(await Compter(cn, "SELECT COUNT(*) FROM v2.CFE_LIASSE_XML WHERE LIAXML_DESTINATAIRE LIKE '[MXC]%' AND LIAXML_ETAT <> 'AEnvoyer'") == 0, "les chambres (M, X, C) ne reçoivent rien, comme dans RIG v2");
            Exiger(await Dues(service) == 0, "tout est parti et la refusée attend demain : plus rien n'est dû");
            await Traiter(service);
            Exiger(Fichiers().SequenceEqual(fichiers) && refus.Count == (await Lignes(edi, "SELECT 1 x FROM soc.ErreurTechnique")).Count, "rejoué le même soir, rien ne part deux fois");
            horloge.Utc = horloge.Utc.AddDays(1);
            Exiger(await Dues(service) == 1, "le lendemain, la refusée est essayée à nouveau");

            // Coupure entre les deux bases : la liasse est restée « AEnvoyer » alors que son flux est déjà dans un fichier.
            await Jouer(cn, "UPDATE TOP (1) v2.CFE_LIASSE_XML SET LIAXML_ETAT = 'AEnvoyer', LIAXML_DATE_ENVOI = NULL WHERE LIAXML_ETAT = 'Envoye'");
            await Traiter(service);
            Exiger(Fichiers().SequenceEqual(fichiers) && await Compter(cn, "SELECT COUNT(*) FROM v2.CFE_LIASSE_XML WHERE LIAXML_ETAT = 'Envoye' AND LIAXML_DATE_ENVOI IS NOT NULL") == partis, "après une coupure entre les deux bases, la liasse est marquée sans repartir");
        }
        finally { Directory.Delete(dossier, true); }
    }

    /// <summary>
    /// Les établissements du dossier tels qu'ils étaient le jour de la liasse : RIG_DEV est lue des mois après, et une formalité POSTÉRIEURE a pu déplacer le siège ou fermer l'établissement.
    /// Postérieure : inscrite après (ACTION_RCS.ACTRC_ID_INSRC). Son établissement disparaît ; celui qu'elle a clos est rouvert (« ASM » redevient « SPM »). Joué dans la transaction du cas, annulée ensuite.
    /// </summary>
    private static async Task RemonterAsync(SqlConnection cn, SqlTransaction tx, int dossier, int action)
    {
        await using var cmd = new SqlCommand("""
            DECLARE @rang int = (SELECT ISNULL(IdInscriptionRegistre, 2147483647) FROM rcs.Action WHERE Id = @a);
            -- Un lieu corrigé sur place n'a pas gardé son état d'avant : rien à remonter.
            IF NOT EXISTS (SELECT 1 FROM rcs.Etablissement e LEFT JOIN rcs.Action a ON a.Id = e.IdActionOuverture WHERE e.IdDossier = @d AND (a.Id IS NULL OR a.Id = @a OR ISNULL(a.IdInscriptionRegistre, 2147483647) <= @rang)) RETURN;
            DECLARE @neufs TABLE (Id int PRIMARY KEY);
            -- Une action sans inscription (une migration, une correction) se range par son numéro.
            INSERT INTO @neufs SELECT e.Id FROM rcs.Etablissement e JOIN rcs.Action a ON a.Id = e.IdActionOuverture WHERE e.IdDossier = @d AND a.Id <> @a AND ISNULL(a.IdInscriptionRegistre, CASE WHEN a.Id < @a THEN 0 ELSE 2147483647 END) > @rang;
            DELETE FROM rcs.Entourage WHERE IdEtablissement IN (SELECT Id FROM @neufs);
            DELETE FROM rcs.OrigineFonds WHERE IdEtablissement IN (SELECT Id FROM @neufs);
            DELETE FROM rcs.NomDomaine WHERE IdEtablissement IN (SELECT Id FROM @neufs);
            UPDATE rcs.Activite SET IdEtablissement = NULL WHERE Niveau = 'Inscrit' AND IdEtablissement IN (SELECT Id FROM @neufs);
            DELETE FROM rcs.Activite WHERE IdEtablissement IN (SELECT Id FROM @neufs);
            DELETE FROM rcs.Etablissement WHERE Id IN (SELECT Id FROM @neufs);
            UPDATE e SET IdActionFermeture = NULL, EstSupprime = 0, DateFinEmploi = NULL, Etat = CASE WHEN e.IdActionOuverture IS NULL THEN NULL ELSE 'O' END,
                TypeAdresse = CASE WHEN e.TypeAdresse IN ('ASM', 'AEPM', 'AEPP', 'AEC', 'AESM', 'AHRM') THEN REPLACE(STUFF(e.TypeAdresse, 1, 1, ''), 'SM', CASE WHEN e.TypeAdresse = 'ASM' THEN 'SPM' ELSE 'SM' END) ELSE e.TypeAdresse END
            FROM rcs.Etablissement e JOIN rcs.Action a ON a.Id = e.IdActionFermeture WHERE e.IdDossier = @d AND a.Id <> @a AND ISNULL(a.IdInscriptionRegistre, 2147483647) > @rang;
            """, cn, tx);
        cmd.Parameters.AddWithValue("@d", dossier);
        cmd.Parameters.AddWithValue("@a", action);
        await cmd.ExecuteNonQueryAsync();
    }

    /// <summary>Les rubriques qui diffèrent, la valeur de RIG v2 puis celle de la V3.</summary>
    private static string EcartRegent(string attendu, string obtenu)
    {
        static List<string> Feuilles(string x) => [.. XDocument.Parse(x).Descendants().Where(e => !e.HasElements).Select(e => $"{e.Parent?.Name}/{e.Name} « {e.Value} »")];
        var (a, b) = (Feuilles(attendu), Feuilles(obtenu));
        var (moins, plus) = (a.Except(b).Take(4).ToList(), b.Except(a).Take(4).ToList());
        return moins.Count + plus.Count == 0 ? "ordre ou répétition" : string.Join(", ", moins.Select(m => "-" + m).Concat(plus.Select(p => "+" + p)));
    }

    // Les tables v2 lues, telles que RIG_DEV les définit, sans contrainte ; les listes par la carte de l'import (mêmes colonnes, mêmes noms).
    private static async Task StructureRegentAsync(string cn)
    {
        await StructureV2Async(cn, TablesRegent);
        await Jouer(cn, string.Concat(new[] { "rcs.Action", "rcs.Dossier", "rcs.EvenementRegistre", "rcs.TypeEvenementRegistre", "rcs.Adresse", "rcs.Identite", "rcs.DossierMorale", "rcs.DossierPhysique", "rcs.Etablissement", "rcs.Activite", "rcs.OrigineFonds", "rcs.Entourage", "ref.Greffe", "ref.Commune", "ref.InformationGreffe" }
            .Select(t => $"IF OBJECT_ID('{t}') IS NOT NULL ALTER TABLE {t} NOCHECK CONSTRAINT ALL;")));
        await CopierLignes(sourceRegent, cn, "dbo.JOURNAL_ANNONCES", "1=1", "v2.JOURNAL_ANNONCES");
        foreach (var (t, voulues) in new (string, string[])[]
        {
            ("CIVILITE", ["Code", "Libelle"]), ("TYPE_VOIE", ["Code", "Libelle"]), ("PAYS", ["Code", "Libelle", "CodeNfeaiEmission"]),
            ("FORME_JURIDIQUE_UTI", ["Code", "Libelle"]), ("CODE_GREFFE", ["Code", "Libelle"]), ("INFO_GREFFE", ["CodeGreffe", "CodeGreffePourAdresse"]),
            ("COMMUNE", ["Id", "Nom", "CodePostal", "CodeInsee", "CodeGreffe", "EstPerime"])
        })
            await VerserAsync(cn, "ref." + Referentiels.DeV2(t)!.V3, $"SELECT {string.Join(", ", voulues.Select(c => $"{Referentiels.DeV2(t)!.Colonnes.Single(x => x.V3 == c).V2} AS {c}"))} FROM dbo.{t}");
        var evenement = Registre.Tables.Single(x => x.V2 == "CODE_EVENEMENT_RCS");
        await VerserAsync(cn, "rcs.TypeEvenementRegistre", $"SELECT {string.Join(", ", new[] { "Code", "Libelle", "LibelleDeveloppe" }.Select(c => $"{evenement.Colonnes.Single(x => x.V3 == c).V2} AS {c}"))} FROM dbo.CODE_EVENEMENT_RCS");
        await VerserAsync(cn, "rcs.TypeOrigineFonds", "SELECT RTRIM(R_ORIGINEFON_VALEUR) Code, R_ORIGINEFON_DEVELOPPE_EDIT LibelleDeveloppe FROM dbo.ORIGINE_FONDS");
        // Les codes de la norme et les organismes des communes : par les règles de l'import elles-mêmes (IdCommune y est le numéro V2, celui que la base d'essai garde).
        foreach (var t in new ReglesEquivalences().Tables.Concat(new ReglesOrganismes().Tables)) await VerserAsync(cn, t.Cible, t.TableV2 is null ? t.Source : $"SELECT *, N'{t.TableV2}' AS TableV2 FROM ({t.Source}) AS s");
    }

    private static async Task StructureV2Async(string cn, IEnumerable<string> tables)
    {
        await Jouer(cn, "IF SCHEMA_ID('v2') IS NULL EXEC('CREATE SCHEMA v2')");
        await LiensDuJeu.DemandesDUnExtraitAsync(cn);
        foreach (var t in tables.Where(t => LiensDuJeu.CibleDe("v2." + t) == "v2." + t))
        {
            var colonnes = await Lignes(sourceRegent, $"SELECT COLUMN_NAME n, DATA_TYPE t, CHARACTER_MAXIMUM_LENGTH l, NUMERIC_PRECISION p, NUMERIC_SCALE s FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_NAME = '{t}' AND DATA_TYPE NOT IN ('image', 'timestamp') ORDER BY ORDINAL_POSITION");
            string Type(Dictionary<string, object?> c) => (string)c["t"]! switch
            {
                "varchar" or "char" or "nvarchar" => $"{c["t"]}({(c["l"] is -1 ? "max" : c["l"])})", "text" => "varchar(max)", "decimal" or "numeric" => $"decimal({c["p"]}, {c["s"]})", var autre => autre
            };
            await Jouer(cn, $"IF OBJECT_ID('v2.{t}') IS NULL CREATE TABLE v2.{t} ({string.Join(", ", colonnes.Select(c => $"[{c["n"]}] {Type(c)} NULL"))});");
        }
    }

    /// <summary>La source, avec la table des lignes déjà en place (vide : la base d'essai est neuve) quand la règle de l'import la nomme.</summary>
    private static async Task<SqlConnection> OuvrirSourceAsync(string sql)
    {
        var source = new SqlConnection(sourceRegent);
        await source.OpenAsync();
        if (!sql.Contains(EnPlace.Table, StringComparison.Ordinal)) return source;
        await using var cmd = new SqlCommand($"CREATE TABLE {EnPlace.Table} (TableV3 nvarchar(128) COLLATE DATABASE_DEFAULT, TableV2 nvarchar(128) COLLATE DATABASE_DEFAULT, IdV2 nvarchar(400) COLLATE DATABASE_DEFAULT)", source);
        await cmd.ExecuteNonQueryAsync();
        return source;
    }

    private static async Task VerserAsync(string cible, string table, string sql)
    {
        await using var source = await OuvrirSourceAsync(sql);
        await using var cmd = new SqlCommand(sql, source) { CommandTimeout = 300 };
        await using var r = await cmd.ExecuteReaderAsync();
        using var copie = new SqlBulkCopy(cible, SqlBulkCopyOptions.KeepIdentity) { DestinationTableName = table, BulkCopyTimeout = 300 };
        for (var i = 0; i < r.FieldCount; i++) copie.ColumnMappings.Add(r.GetName(i), r.GetName(i));
        await copie.WriteToServerAsync(r);
    }

    private static async Task DossiersRegentAsync(string cn, IReadOnlyList<Dictionary<string, object?>> lot)
    {
        string Ids(string c) => string.Join(",", lot.Select(l => l[c]).OfType<int>().Distinct());
        var (dossiers, actions, passages) = (Ids("dossier"), Ids("action_"), Ids("passage"));
        await Jouer(cn, "DELETE FROM rcs.Entourage; DELETE FROM rcs.OrigineFonds; DELETE FROM rcs.NomDomaine; DELETE FROM rcs.Activite; DELETE FROM rcs.Etablissement; DELETE FROM rcs.EvenementRegistre; DELETE FROM rcs.Action; DELETE FROM rcs.PassageCfe; DELETE FROM rcs.DossierMorale; DELETE FROM rcs.DossierPhysique; DELETE FROM rcs.Dossier; DELETE FROM rcs.Identite; DELETE FROM rcs.Adresse;"
            + string.Concat(new[] { "DEMANDE", "DEMAT_LIASSE_CFE", "CFE_LIASSE_XML" }.Select(t => $"DELETE FROM {LiensDuJeu.CibleDe("v2." + t)};")));
        Task Copier(string t, string filtre) => CopierLignes(sourceRegent, cn, "dbo." + t, filtre, "v2." + t);
        // Le passage et son signataire, par la regle meme de l'import.
        await VerserAsync(cn, "rcs.PassageCfe", $"SELECT * FROM ({new ReglesPassages().Tables.Single(t => t.Cible == "rcs.PassageCfe").Source}) s WHERE s.Id IN ({passages})");
        await Copier("DEMANDE", $"DMND_ID_ACTRC IN ({actions})");
        await Copier("DEMAT_LIASSE_CFE", $"DMTLCF_ID_DMND IN (SELECT DMND_ID_DMND FROM dbo.DEMANDE WHERE DMND_ID_ACTRC IN ({actions}))");
        await Copier("CFE_LIASSE_XML", $"LIAXML_ID_LIAFILE IN ({Ids("id")})");
        await VerserAsync(cn, "rcs.Dossier", $"""
            SELECT DSSRC_ID_DSRCS Id, DSSRC_ID_DSRCS IdIdentite, RTRIM(DSSRC_TYPE_RCS) TypeRcs, DSSRC_NUM_GESTION NumeroGestion, DSSRC_SIREN Siren, DSSRC_DATE_IMMAT DateImmatriculation, 'X' MotifImmatriculation, GETDATE() ModifieLe, '1' EtatDossier,
                DSSRC_AUTO_ENTREPRENEUR EstAutoEntrepreneur FROM dbo.DOSSIER_RCS WHERE DSSRC_ID_DSRCS IN ({dossiers})
            """);
        await VerserAsync(cn, "rcs.Action", $"SELECT ACTRC_ID_ACTRC Id, ACTRC_ID_DSRCS IdDossier, ACTRC_ID_PSSCF IdPassageCfe, ACTRC_ID_INSRC IdInscriptionRegistre, RTRIM(ACTRC_CODE_PROSS) CodeProcessus, '2' EtatAction FROM dbo.ACTION_RCS WHERE ACTRC_ID_DSRCS IN ({dossiers})");
        // Les établissements au modèle neuf, comme ReglesEtablissements.cs les importe.
        await VerserAsync(cn, "rcs.Etablissement", $"""
            SELECT ETBLS_ID_ETBLS Id, ETBLS_ID_DSRCS IdDossier, ISNULL(ETBLS_NUM_ORDRE, 0) Ordre, RTRIM(ETBLS_TYPE_ADRESSE) TypeAdresse, ETBLS_ID_ADRBS IdAdresse, ETBLS_ID_ACTRC IdActionOuverture, ETBLS_ID_ACTRC_FIN IdActionFermeture,
                ISNULL(ETBLS_SUPPRIME, 0) EstSupprime, NULLIF(RTRIM(ETBLS_ETAT_ETBLS_CFE), '') Etat, NULLIF(RTRIM(ETBLS_CATEGORIE_ETBLS_CFE), '') Categorie, NULLIF(RTRIM(ETBLS_DESTINATION_ETBLS_CFE), '') Destination,
                ETBLS_DESTINATION_AUTRE AutreDestination, NULLIF(RTRIM(ETBLS_ORIGINE_FONDS), '') OrigineFonds, NULLIF(RTRIM(ETBLS_STATUT_LOCAL), '') StatutLocal, ETBLS_ENSEIGNE Enseigne, ETBLS_NOM_COMMERCIAL NomCommercial,
                ETBLS_NIC Nic, NULLIF(RTRIM(ETBLS_CODE_GREFFE), '') CodeGreffe, ETBLS_AMBULANT EstAmbulant, ISNULL(ETBLS_COMMERCIAL, 0) EstCommercial, ETBLS_DEJA_CONNU_TRANSFERT EstDejaConnu, ETBLS_PRESENCE_SALARIE_OUI AvecSalarie, ETBLS_PRESENCE_SALARIE_NON SansSalarie,
                ETBLS_NB_SALARIES NombreSalaries, ETBLS_NB_SALARIES_ENTREPRISE NombreSalariesEntreprise, ETBLS_DATE_CES_EMPLOI_SALARIE DateFinEmploi, ETBLS_LIEU_ETRANGER LieuEtranger, ETBLS_NUM_ETRANGER NumeroEtranger
            FROM dbo.ETABLISSEMENT WHERE ETBLS_ID_DSRCS IN ({dossiers})
            """);
        const string activite = """
            ACTVT_ACTIVITE_DECLAREE ActiviteDeclaree, ACTVT_RESUME Resume, NULLIF(RTRIM(ACTVT_NATURE_ACTIVITES), '') NatureActivite, ACTVT_AUTRE_NATURE AutreNature, ISNULL(ACTVT_PERMANENTE, 0) EstPermanente, ACTVT_SAISONNIERE EstSaisonniere,
            ACTVT_ACTIVITE_AMBULANTE EstAmbulante, ACTVT_SURFACE Surface, NULLIF(RTRIM(ACTVT_ACTIVITE_ORIGINE_CFE), '') Modification, ACTVT_ACTIVITE_ORIGINE_AUTRE AutreModification
            """;
        var porteurs = $"SELECT ETBLS_ID_ACTVT Act, MIN(ETBLS_ID_ETBLS) Etb FROM dbo.ETABLISSEMENT WHERE ETBLS_ID_DSRCS IN ({dossiers}) AND ETBLS_ID_ACTVT IS NOT NULL GROUP BY ETBLS_ID_ACTVT";
        await VerserAsync(cn, "rcs.Activite", $"""
            SELECT ACTVT_ID_ACTVT Id, COALESCE(ACTVT_ID_DSRCS, e.ETBLS_ID_DSRCS) IdDossier, p.Etb IdEtablissement, CASE WHEN ACTVT_ID_DSRCS IS NOT NULL THEN 'Inscrit' ELSE 'Etablissement' END Niveau, {activite}
            FROM dbo.ACTIVITE LEFT JOIN ({porteurs}) p ON p.Act = ACTVT_ID_ACTVT LEFT JOIN dbo.ETABLISSEMENT e ON e.ETBLS_ID_ETBLS = p.Etb WHERE ACTVT_ID_DSRCS IN ({dossiers}) OR p.Etb IS NOT NULL
            """);
        await VerserAsync(cn, "rcs.Activite", $"""
            SELECT 1000000000 + e.ETBLS_ID_ETBLS Id, e.ETBLS_ID_DSRCS IdDossier, e.ETBLS_ID_ETBLS IdEtablissement, 'Etablissement' Niveau, {activite}
            FROM dbo.ETABLISSEMENT e JOIN ({porteurs}) p ON p.Act = e.ETBLS_ID_ACTVT AND p.Etb <> e.ETBLS_ID_ETBLS JOIN dbo.ACTIVITE ON ACTVT_ID_ACTVT = e.ETBLS_ID_ACTVT WHERE e.ETBLS_ID_DSRCS IN ({dossiers})
            """);
        await VerserAsync(cn, "rcs.OrigineFonds", $"""
            SELECT MTFND_ID_MTFND Id, MIN(ETBLS_ID_ETBLS) IdEtablissement, 'Mutation' Nature, MAX(RTRIM(MTFND_JOURNAL_ANNONCES)) JournalAnnonces, MAX(MTFND_DATE_JAL_1) DateAnnonce
            FROM dbo.MUTATION_FONDS JOIN dbo.ETABLISSEMENT ON ETBLS_ID_MTFND = MTFND_ID_MTFND WHERE ETBLS_ID_DSRCS IN ({dossiers}) GROUP BY MTFND_ID_MTFND
            """);
        await VerserAsync(cn, "rcs.NomDomaine", $"SELECT ETBLS_ID_DSRCS IdDossier, ETBLS_ID_ETBLS IdEtablissement, ETBLS_NOM_DOMAINE Nom, NULLIF(RTRIM(ETBLS_ETAT_NOM_DOMAINE), '') Etat FROM dbo.ETABLISSEMENT WHERE ETBLS_ID_DSRCS IN ({dossiers}) AND ETBLS_NOM_DOMAINE <> ''");
        await VerserAsync(cn, "rcs.EvenementRegistre", $"SELECT EVNRC_ID_EVNRC Id, EVNRC_ID_ACTRC IdAction, EVNRC_NUM_ORDRE Ordre, RTRIM(EVNRC_CODE_EVENEMENT_RCS) TypeEvenement, EVNRC_DATE_EFFET DateEffet FROM dbo.EVENEMENT_RCS WHERE EVNRC_ID_ACTRC IN ({actions})");
        await VerserAsync(cn, "rcs.Identite", $"""
            SELECT INSPM_ID_DSRCS Id, INSPM_ID_DSRCS IdPersonne, INSPM_DENOMINATION_USAGE Denomination, RTRIM(INSPM_FORME_JURIDIQUE_UTI) FormeJuridique FROM dbo.INSCRIT_PM WHERE INSPM_ID_DSRCS IN ({dossiers})
            """);
        await VerserAsync(cn, "rcs.Identite", $"""
            SELECT INSPP_ID_DSRCS Id, INSPP_ID_DSRCS IdPersonne, RTRIM(INSPP_CIVILITE) Civilite, INSPP_PATRONYME Patronyme, INSPP_PRENOM_USAGE Prenom, INSPP_PRENOMS_ETAT_CIVIL Prenoms, INSPP_NOM_USAGE NomUsage, INSPP_PSEUDONYME Pseudonyme, INSPP_PRENOM_PSEUDO PrenomPseudonyme,
                INSPP_DATE_NAISSANCE DateNaissance, INSPP_DATE_NAISSANCE_NC NaissanceNonControlee, INSPP_LIEU_NAISSANCE LieuNaissance, INSPP_DEPARTEMENT_NAISS DepartementNaissance, INSPP_ARROND_NAISSANCE ArrondissementNaissance, INSPP_PAYS PaysNaissance
            FROM dbo.INSCRIT_PP WHERE INSPP_ID_DSRCS IN ({dossiers})
            """);
        // Une personne de l'entourage a son identité à elle : son numéro, loin de ceux des inscrits (qui portent ici celui de leur dossier).
        await VerserAsync(cn, "rcs.Identite", $"""
            SELECT 1000000000 + ENTRG_ID_ENTRG Id, 1000000000 + ENTRG_ID_ENTRG IdPersonne, NULLIF(RTRIM(ENTRG_CIVILITE), '') Civilite, ENTRG_NUM_SIREN SirenDeclare, ENTRG_PATRONYME Patronyme, ENTRG_NOM_USAGE NomUsage, ENTRG_PRENOMS Prenoms, ENTRG_DENOMINATION Denomination
            FROM dbo.ENTOURAGE JOIN dbo.ETABLISSEMENT ON ETBLS_ID_ETBLS = ENTRG_ID_ETBLS WHERE ETBLS_ID_DSRCS IN ({dossiers})
            """);
        await VerserAsync(cn, "rcs.Entourage", $"""
            SELECT ENTRG_ID_ENTRG Id, ETBLS_ID_DSRCS IdDossier, ENTRG_ID_ETBLS IdEtablissement, ENTRG_ID_ANACT IdActivite, 1000000000 + ENTRG_ID_ENTRG IdIdentite, RTRIM(ENTRG_ROLE_ENTOURAGE) Role, ISNULL(ENTRG_NUM_ORDRE, 0) Ordre
            FROM dbo.ENTOURAGE JOIN dbo.ETABLISSEMENT ON ETBLS_ID_ETBLS = ENTRG_ID_ETBLS WHERE ETBLS_ID_DSRCS IN ({dossiers})
            """);
        await VerserAsync(cn, "rcs.DossierMorale", $"SELECT INSPM_ID_DSRCS IdDossier, INSPM_ID_DSRCS IdIdentite, INSPM_STATUT_LEGAL StatutLegal, INSPM_ECO_SOCI_SOLI EstEconomieSociale, INSPM_SOCI_A_MISSION EstMission FROM dbo.INSCRIT_PM WHERE INSPM_ID_DSRCS IN ({dossiers})");
        await VerserAsync(cn, "rcs.DossierPhysique", $"SELECT INSPP_ID_DSRCS IdDossier, INSPP_ID_DSRCS IdIdentite, INSPP_ID_ADRBS IdAdresseDomicile, INSPP_FORAIN EstForain, INSPP_CESS_DECES EstCessationDeces, INSPP_DATE_CES_EMPLOI_SALARIE DateFinEmploi FROM dbo.INSCRIT_PP WHERE INSPP_ID_DSRCS IN ({dossiers})");
        await VerserAsync(cn, "rcs.Adresse", $"""
            SELECT ADRBS_ID_ADRBS Id, ADRBS_NUM_VOIE NumeroVoie, ADRBS_COMPLEMENT_NO ComplementNumero, RTRIM(ADRBS_TYPE_VOIE) TypeVoie, ADRBS_NOM_VOIE NomVoie, ADRBS_CODE_POSTAL CodePostal, ADRBS_LOCALITE_POSTALE Localite, RTRIM(ADRBS_PAYS) Pays,
                ADRBS_PRE_ADRESSE PreAdresse, ADRBS_SUITE_ADRESSE SuiteAdresse, ADRBS_BOITE_POSTALE BoitePostale, ADRBS_CEDEX Cedex
            FROM dbo.ADRESSE_BASE WHERE ADRBS_ID_ADRBS IN (SELECT ETBLS_ID_ADRBS FROM dbo.ETABLISSEMENT WHERE ETBLS_ID_DSRCS IN ({dossiers}) UNION SELECT INSPP_ID_ADRBS FROM dbo.INSCRIT_PP WHERE INSPP_ID_DSRCS IN ({dossiers})
                UNION SELECT v.i FROM dbo.PASSAGE_CFE JOIN dbo.INFO_CFE ON INFCF_ID_INFCF = PSSGC_ID_INFCF CROSS APPLY (VALUES (INFCF_ID_ADRBS_CORRESPONDANCE), (INFCF_ID_ADRBS_SIGNATAIRE)) v(i) WHERE PSSGC_ID_PSSCF IN ({passages}))
            """);
    }
}
