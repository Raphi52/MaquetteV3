using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;
using RigV3.Base;
using RigV3.Contrats.EcransMain;
using RigV3.Contrats.Socle;
using RigV3.Serveur;
using RigV3.Serveur.Import;
using RigV3.Serveur.Socle.EcransMain;
using RigV3.Serveur.Socle.Greffes;
using RigV3Desktop;
using RigV3Desktop.Pont;

/// <summary>Une alerte de RIG v2 telle que COMMUN_RIG.dbo.DESCRIPTION_ALERTE la decrit (Jeux/alertes-rigv2.json, lu le 17/12/2026).</summary>
/// <param name="Greffes">DESCALRT_GREFFE : les codes separes par « ; », vide = tous.</param>
/// <param name="Requete">DESCALRT_REQUETE_SQL_COMPTEUR, au caractere pres : ce qui suit « SELECT COUNT(*) ».</param>
internal sealed record AlerteRigV2(int Code, string Greffes, string Requete);

/// <summary>
/// Le banc des COMPTES DE L'ACCUEIL (Serveur/Socle/EcransMain/LectureAlertes.cs, plan-000b8029, 17/12/2026).
///
/// <see cref="JouerAsync"/> : une base a lui (Jeux/alertes.sql), ou chaque alerte a ses lignes comptees et leurs jumelles ecartees (la meme
/// ligne, un seul champ de l'autre cote). La requete d'origine de RIG v2 y est jouee TELLE QUELLE, sur les memes lignes : elle rend le meme
/// nombre que la notre. Puis une alerte en panne, une alerte qui traine, la route et le pont.
///
/// <see cref="ComparerCopieAsync"/> : « EcransMainBaseCheck.exe alertes-copie [agent] », sur les donnees de developpement de ce poste. En face
/// de chaque nombre que rend la route, la requete d'origine jouee deux fois : sur la copie de RIG_DEV, aux tables de RIG v2, et sur les
/// lignes memes de la base V3, que les gestes des agents ont fait bouger depuis la copie. Sort 1 si la seconde differe de la route.
/// </summary>
internal sealed class BancAlertes(Action<bool, string> exiger, string racine, string connexionCommune, ClientServeur client, HttpClient http, JsonSerializerOptions json, string agent)
{
    private const string Greffe = "9216", GreffeAbsent = "9299";

    /// <summary>Les alertes du catalogue que la V3 ne compte pas, et pourquoi (LectureAlertes.cs, « PAS COMPTÉES ICI »).</summary>
    private static readonly Dictionary<int, string> NonComptees = new()
    {
        [30] = "éteinte, aucun greffe « XXXX »", [35] = "éteinte, aucun greffe « 1234 »", [216] = "éteinte, aucun greffe « 1234 »"
    };

    /// <summary>Ce que chaque alerte doit compter dans Jeux/alertes.sql.</summary>
    private static readonly Dictionary<int, int> Attendus = new()
    {
        [243] = 1, [236] = 1, [245] = 2, [235] = 2,
        [270] = 1, [282] = 1, [217] = 1, [251] = 3, [33] = 4, [231] = 1, [165] = 3,
        [37] = 2, [63] = 3, [191] = 1,
        [261] = 2, [181] = 1, [190] = 1, [213] = 1,
        [36] = 1, [59] = 1, [55] = 2, [212] = 6,
        [185] = 1, [31] = 1, [32] = 1, [127] = 1, [223] = 1,
        [279] = 1, [210] = 1, [38] = 1, [252] = 5
    };

    private static string Jeu(string racine, string nom) => File.ReadAllText(Path.Combine(racine, "tests", "EcransMainBaseCheck", "Jeux", nom));

    private static Dictionary<int, AlerteRigV2> LireOrigine(string racine)
        => JsonSerializer.Deserialize<AlerteRigV2[]>(Jeu(racine, "alertes-rigv2.json"), new JsonSerializerOptions(JsonSerializerDefaults.Web))!.ToDictionary(a => a.Code);

    private static async Task<SqlConnection> OuvrirAsync(string connexion)
    {
        var cn = new SqlConnection(connexion);
        await cn.OpenAsync();
        return cn;
    }

    private static async Task ExecuterAsync(SqlConnection cn, string sql, params (string Nom, object Valeur)[] p)
    {
        await using var cmd = new SqlCommand(sql, cn);
        foreach (var (nom, valeur) in p) cmd.Parameters.AddWithValue(nom, valeur);
        await cmd.ExecuteNonQueryAsync();
    }

    private static async Task<int> CompterOrigineAsync(SqlConnection cn, string requete)
    {
        await using var cmd = new SqlCommand("SELECT COUNT(*) AS NB " + requete, cn) { CommandTimeout = 120 };
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(), CultureInfo.InvariantCulture);
    }

    /// <summary>Pose dans la base de <paramref name="cn"/> les noms de RIG v2, sur les lignes d'une base V3 : les tables telles quelles par
    /// un synonyme, les fiches reprises par une vue qui leur rend leurs colonnes (Serveur/Recopie/FichesV3.cs), et la vue des bilans. La
    /// requete d'origine s'y joue sans y changer un mot.</summary>
    /// <param name="source">« » : les lignes de cette base ; « [base]. » : celles d'une autre, qui n'est que lue.</param>
    private static async Task PoserNomsDeRigV2Async(SqlConnection cn, string racine, string source)
    {
        // Les tables du domaine des referentiels sont au modele neuf (ref.*, REF-001) : une vue a leur nom V2, colonnes V2 (ReglesReferentiels.cs),
        // a la place de leur copie v2.* (qu'une base de dev porte encore, jusqu'au lot 10).
        var referentiels = string.Join(", ", Referentiels.Tables.Select(t => $"'{t.V2}'"));
        await ExecuterAsync(cn, $"DECLARE @s nvarchar(max) = N''; SELECT @s += N'CREATE SYNONYM dbo.' + QUOTENAME(t.name) + N' FOR {source}v2.' + QUOTENAME(t.name) + N';' "
            + $"FROM {source}sys.tables AS t INNER JOIN {source}sys.schemas AS c ON c.schema_id = t.schema_id WHERE c.name = 'v2' AND t.name NOT IN ({referentiels}); EXEC sp_executesql @s;");
        foreach (var t in Referentiels.Tables)
            await ExecuterAsync(cn, $"CREATE VIEW dbo.{t.V2} AS SELECT {t.ColonnesSousNomsV2("x")} FROM {source}{t.Cible} AS x");
        await ExecuterAsync(cn, $"CREATE VIEW dbo.DOSSIER_RCS AS SELECT Id AS DSSRC_ID_DSRCS, NumeroGestion AS DSSRC_NUM_GESTION, Siren AS DSSRC_SIREN, TypeRcs AS DSSRC_TYPE_RCS, DateImmatriculation AS DSSRC_DATE_IMMAT, DateRadiation AS DSSRC_DATE_RADIATION FROM {source}rec.DossierRcs");
        await ExecuterAsync(cn, $"CREATE VIEW dbo.ACTION_RCS AS SELECT Id AS ACTRC_ID_ACTRC, IdDossier AS ACTRC_ID_DSRCS, IdDepot AS ACTRC_ID_DPTRC, IdPassageCfe AS ACTRC_ID_PSSCF FROM {source}rec.ActionRegistre");
        await ExecuterAsync(cn, $"CREATE VIEW dbo.PARAMETRAGE AS SELECT Code AS PARAM_CODE, Valeur AS PARAM_VALEUR FROM {source}soc.Reglage");
        await ExecuterAsync(cn, $"CREATE VIEW dbo.PROCESSUS_ET_FONCTIONALITE AS SELECT Code AS PROCF_CODE_PROC, Domaine AS PROCF_DOMAINE FROM {source}soc.Fonction");
        await ExecuterAsync(cn, $"""
            CREATE VIEW dbo.CATEGORIE AS SELECT TRY_CONVERT(int, c.IdV2) AS CTGR_ID_CTGR, t.Reference AS CTGR_REFERENCE, TRY_CONVERT(int, a.IdV2) AS CTGR_ID_CTGR_ACTIVITE
            FROM {source}rec.Correspondance AS c INNER JOIN {source}rec.TypeDemande AS t ON t.Id = TRY_CONVERT(int, c.IdV3)
            LEFT JOIN {source}rec.Correspondance AS a ON a.TableV2 = N'CATEGORIE' AND a.TableV3 = N'rec.TypeDemande' AND a.IdV3 = CONVERT(nvarchar(200), t.IdActivite)
            WHERE c.TableV2 = N'CATEGORIE' AND c.TableV3 = N'rec.TypeDemande'
            """);
        await ExecuterAsync(cn, Jeu(racine, "ViewDcaEnAnomalie.sql"));
    }

    // ============================================================ SUR UNE BASE A LUI

    public async Task JouerAsync()
    {
        var origine = LireOrigine(racine);
        int[] codes = [.. CatalogueAlertes.Types.Where(t => t.Code is not null).Select(t => t.Code!.Value)];
        exiger(codes.Order().SequenceEqual(LectureAlertes.Requetes.Select(r => r.Code).Concat(NonComptees.Keys).Order()),
            $"alertes : chaque alerte du catalogue est comptee, ou ecartee pour une raison dite ({LectureAlertes.Requetes.Length} + {NonComptees.Count} = {codes.Length})");
        exiger(LectureAlertes.Requetes.All(r => origine[r.Code].Greffes == string.Join(';', r.Greffes)), "alertes : les greffes d'une alerte sont ceux de RIG v2 (DESCALRT_GREFFE)");

        await using var b = await BaseJetable.CreerAsync("EcrMainAlertes");
        await Migrateur.AppliquerAsync(b.Connexion, Path.Combine(racine, "Base", "migrations"));
        await using var cn = await OuvrirAsync(b.Connexion);
        await ExecuterAsync(cn, Jeu(racine, "alertes.sql"));
        await PoserNomsDeRigV2Async(cn, racine, "");

        // 9999 est un des greffes ou RIG v2 montre toutes ses alertes.
        async Task<Dictionary<int, int?>> Partout(Action<int, Exception>? rate = null)
            => (await LectureAlertes.LireAsync(cn, "9999", CancellationToken.None, rate)).Comptes.ToDictionary(c => c.Code, c => c.Nombre);
        var comptes = await Partout((code, e) => Console.WriteLine($"        alerte {code} : {e.Message}"));
        foreach (var r in LectureAlertes.Requetes)
        {
            var v2 = await CompterOrigineAsync(cn, origine[r.Code].Requete);
            exiger(comptes[r.Code] == Attendus[r.Code] && v2 == Attendus[r.Code],
                $"alerte {r.Code} : {Attendus[r.Code]} attendu, {comptes[r.Code]?.ToString() ?? "aucun compte"} lu, {v2} par la requete de RIG v2");
        }

        // ---- La route, dans un greffe ordinaire
        await using (var commune = await OuvrirAsync(connexionCommune))
            await ExecuterAsync(commune, """
                INSERT INTO soc.Greffe (CodeGreffe, Nom, Serveur, BaseV2, BaseV3, EstBeta, EstOutreMer, Fuseau, ModifiePar, ModifieLe)
                VALUES (@c, 'Greffe des alertes', @s, 'RIG_BANC_ALERTES', @v3, 0, 0, 'Romance Standard Time', 'banc', SYSDATETIME());
                """, ("@c", Greffe), ("@s", new SqlConnectionStringBuilder(b.Connexion).DataSource), ("@v3", b.Nom));
        await ExecuterAsync(cn, """
            INSERT INTO soc.Service (CodeGreffe, Abrege, Nom) VALUES (@g, 'ALERTES', N'Alertes');
            INSERT INTO soc.Role (Nom, Libelle) VALUES ('BANC', 'Banc des alertes');
            INSERT INTO soc.Compte (IdV2, CompteWindows, Nom, Prenom, Abrege, Civilite, CodeGreffe, IdService, Desactive)
            SELECT 1, @a, 'BANC', 'Alertes', 'BANCALER', 'M.', @g, Id, 0 FROM soc.Service;
            INSERT INTO soc.CompteRole (IdCompte, Role) SELECT Id, 'BANC' FROM soc.Compte;
            """, ("@g", Greffe), ("@a", agent));
        var parRoute = (await http.GetFromJsonAsync<AlertesLues>(RoutesEcransMain.Pour(RoutesAlertes.Alertes, Greffe), json))!;
        int[] ailleurs = [.. LectureAlertes.Requetes.Where(r => r.Greffes.Length > 0).Select(r => r.Code)];
        exiger(ailleurs.Order().SequenceEqual([210, 235, 236, 243, 245]) && parRoute.Comptes.Length == LectureAlertes.Requetes.Length - ailleurs.Length
               && parRoute.Comptes.All(c => !ailleurs.Contains(c.Code) && c.Nombre == Attendus[c.Code]),
            $"route des alertes : les memes comptes, sans les alertes reservees a d'autres greffes ({parRoute.Comptes.Length})");
        exiger((await http.GetAsync(RoutesEcransMain.Pour(RoutesAlertes.Alertes, GreffeAbsent))).StatusCode == HttpStatusCode.NotFound, "route des alertes : greffe absent -> 404, sans repli");

        // ---- Le pont de l'accueil
        var lu = await ComptesAlertes.LireAsync(client, Greffe);
        exiger(lu is { Mode: "serveur", Message: null } && lu.Valeur!.Comptes.SequenceEqual(parRoute.Comptes), "pont des alertes branche : les comptes de la route");
        exiger(await ComptesAlertes.LireAsync(null, null) is { Mode: LectureEcransMain.Demo, Valeur: null } && await ComptesAlertes.LireAsync(client, null) is { Mode: "sans-greffe", Valeur: null }
               && await ComptesAlertes.LireAsync(client, GreffeAbsent) is { Mode: "erreur", Valeur: null, Message.Length: > 0 },
            "pont des alertes : sans serveur la demonstration, sans greffe ou greffe absent le motif et aucun compte");

        // ---- Une lecture pour tous les accueils du greffe
        var (partages, lectures) = (new ComptesPartages(), 0);
        Task<IResult> Demander(string g, AlertesLues? lues) => partages.RepondreAsync(g, async () =>
        {
            Interlocked.Increment(ref lectures);
            await Task.Delay(50);
            return (lues is null ? Results.StatusCode(503) : Results.Ok(lues), lues);
        }, CancellationToken.None);
        await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => Demander("A", parRoute)));
        exiger(lectures == 1 && await Demander("A", null) is Ok<AlertesLues> { Value: var gardes } && ReferenceEquals(gardes, parRoute) && lectures == 1, $"alertes : cinq accueils ensemble, puis un sixieme, font une lecture ({lectures})");
        await Demander("B", null);
        exiger(await Demander("B", parRoute) is Ok<AlertesLues> && lectures == 3, "alertes : un autre greffe a la sienne, et une base muette ne se garde pas : la demande suivante relit");

        // ---- Une alerte en panne, une alerte qui traine : les autres gardent leur compte
        async Task SansKbis(string quoi)
        {
            var rates = new List<int>();
            var chrono = Stopwatch.StartNew();
            var reste = await Partout((code, _) => rates.Add(code));
            exiger(reste[32] is null && rates.SequenceEqual([32]) && reste.Where(c => c.Key != 32).All(c => c.Value == Attendus[c.Key]),
                $"alertes : {quoi} n'a pas de compte, les {reste.Count - 1} autres si ({chrono.Elapsed.TotalSeconds:0.0} s)");
        }
        await ExecuterAsync(cn, "EXEC sp_rename 'v2.KBIS_XML', 'KBIS_AILLEURS';");
        await SansKbis("celle dont la table manque");
        await ExecuterAsync(cn, "EXEC sp_rename 'v2.KBIS_AILLEURS', 'KBIS_XML';");
        await using var occupe = await OuvrirAsync(b.Connexion);
        await ExecuterAsync(occupe, "BEGIN TRANSACTION; ALTER TABLE v2.KBIS_XML ADD Occupee int NULL;");
        await SansKbis("celle que la base fait attendre");
        await ExecuterAsync(occupe, "ROLLBACK;");
    }

    // ============================================================ SUR LA COPIE DE RIG_DEV

    /// <summary>Les bases de developpement de ce poste (donnees-dev.ps1).</summary>
    private sealed record DonneesDev(string Serveur, string Copie, string BaseV3, string Commune, string Greffe);

    /// <param name="agent">L'agent de la copie au nom de qui la route est lue : jamais celui de l'utilisateur.</param>
    public static async Task<int> ComparerCopieAsync(string racine, string agent)
    {
        var d = JsonSerializer.Deserialize<DonneesDev>(
            await File.ReadAllTextAsync(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RigV3", "donnees-dev.json")), new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        string Connexion(string nomBase) => new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs()) { DataSource = d.Serveur, InitialCatalog = nomBase }.ConnectionString;
        var authentification = new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs());
        authentification.Remove("Data Source");   // le serveur et la base viennent du catalogue
        await using var app = ServeurRig.Construire(["--environment", "Development"], s =>
        {
            s.WebHost.UseTestServer();
            s.Logging.SetMinimumLevel(LogLevel.Warning);
            s.Configuration["ConnectionStrings:RigV3"] = Connexion(d.Commune);
            s.Configuration[CatalogueGreffes.CleAuthentification] = authentification.ConnectionString;
        });
        await app.StartAsync();
        var http = app.GetTestClient();
        http.DefaultRequestHeaders.Add(RoutesIdentite.EnTeteCompte, agent);

        var route = RoutesEcransMain.Pour(RoutesAlertes.Alertes, d.Greffe);
        var chrono = Stopwatch.StartNew();
        var parRoute = (await http.GetFromJsonAsync<AlertesLues>(route))!.Comptes.ToDictionary(c => c.Code, c => c.Nombre);
        var premiere = chrono.ElapsedMilliseconds;
        chrono.Restart();
        await http.GetFromJsonAsync<AlertesLues>(route);
        var suivante = chrono.ElapsedMilliseconds;

        await app.StopAsync();

        await using var copie = await OuvrirAsync(Connexion(d.Copie));
        await using var v3 = await OuvrirAsync(Connexion(d.BaseV3));
        await using var noms = await BaseJetable.CreerAsync("AlertesCopie");
        await using var memesLignes = await OuvrirAsync(noms.Connexion);
        await PoserNomsDeRigV2Async(memesLignes, racine, $"[{d.BaseV3}].");
        var origine = LireOrigine(racine);
        int ecarts = 0, total = 0;
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        Console.WriteLine($"Greffe {d.Greffe}, agent {agent}. La copie : {d.Copie}. La base V3 : {d.BaseV3}. La route : {route}.\n");
        Console.WriteLine("| Alerte | Nom | Requête RIG v2, copie | Requête RIG v2, base V3 | Route V3 | ms | |\n|---:|---|---:|---:|---:|---:|---|");
        foreach (var t in CatalogueAlertes.Types.Where(t => t.Code is not null))
        {
            var code = t.Code!.Value;
            var surLaCopie = await CompterOrigineAsync(copie, origine[code].Requete);
            if (NonComptees.TryGetValue(code, out var raison))
            {
                Console.WriteLine($"| {code} | {NouvelAccueil.NomCourt(t)} | {surLaCopie} | | | | pas montrée : {raison} |");
                continue;
            }
            var v2 = await CompterOrigineAsync(memesLignes, origine[code].Requete);
            var r = LectureAlertes.Requetes.Single(x => x.Code == code);
            chrono.Restart();
            int? v3Lu = await LectureAlertes.CompterAsync(v3, r.Depuis, CancellationToken.None);
            var ms = chrono.ElapsedMilliseconds;
            var montree = r.Greffes.Length == 0 || r.Greffes.Contains(d.Greffe);
            if (montree != parRoute.ContainsKey(code)) v3Lu = null;
            else if (montree) v3Lu = parRoute[code];
            if (montree) total += v3Lu ?? 0;
            if (v3Lu != v2) ecarts++;
            Console.WriteLine($"| {code} | {NouvelAccueil.NomCourt(t)} | {surLaCopie} | {v2} | {v3Lu?.ToString() ?? "aucun"} | {ms} | {(v3Lu == v2 ? "égal" : "ÉCART")}{(surLaCopie == v2 ? "" : ", la base V3 a bougé depuis la copie")}{(montree ? "" : $", montrée aux seuls greffes {string.Join(", ", r.Greffes)}")} |");
        }
        Console.WriteLine($"\nTotal de l'accueil : {total} dossiers. La route : {premiere} ms, puis {suivante} ms tant que ces comptes sont partagés. {(ecarts == 0 ? "Aucun écart." : $"{ecarts} ÉCART(S).")}");
        return ecarts == 0 ? 0 : 1;
    }
}
