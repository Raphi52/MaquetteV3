using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using RigV3.Base;
using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Socle.EcransMain;
using RigV3Desktop;
using RigV3Desktop.Pont;

// Banc de l'ecran « Parametres » (PROC_PARAMETRES, demande du 09/12/2026 : « ajoute une vue settings » pour y choisir son scanner,
// ceux qui ne marcheront pas en rouge avec la raison), joue a la fin de Program.cs sur la meme base jetable et le meme serveur :
//   A. la lecture (LectureScanners) : la table SCANNER de RIG v2, activees ET desactivees, par libelle ; sans la table, aucun scanner ;
//   B. la route, par le vrai serveur ; greffe absent -> 404 ;
//   C. le pont (EcranParametres.ScannersAsync) : les regles du rouge sur la base, la demonstration, la panne ;
//   D. les regles seules (Assembler, Correspond, AdresseDe), chacune avec son jumeau ;
//   E. (10/12/2026) le choix ECRIT DANS LA FICHE RIG v2 de l'agent (EcritureScannerDefaut, route ScannerDefaut, pont ChoisirAsync) : sur
//      une base V2 jetable que le catalogue designe, UTLST_SCANNER_DEFAUT et UTLST_ID_SCANNER_DEFAUT de l'agent, et rien d'autre ;
//      base V2 absente, compte absent, nom trop long : rien d'ecrit, le motif ; sans serveur, rien d'ecrit.
//   F. (10/12/2026) le scanner que la fiche RIG v2 tient DEJA (LectureScanners.ScannerFicheV2Async, route Scanners, pont ScannersAsync) :
//      montre choisi tant que l'agent n'a rien choisi dans la V3 ; son choix V3 passe devant ; base absente, compte absent, aucune valeur -> rien.
//   G. (10/12/2026) ACTIVER un scanner (EcritureActivationScanner, route Activer, pont ActiverAsync) : refuse (403) a un agent du
//      greffe, rendu possible a un agent d'Amitel (PeutActiver) ; nom inconnu -> rien d'active ; sinon SCANR_ENABLED = 1 dans la base
//      V3 SEULE, base RIG v2 absente comprise, et la vue le montre utilisable, l'etape « Activé » franchie. La route rend aussi les
//      imprimantes du greffe (aucune sur ce banc : la base n'a pas leurs tables).
//   H. (10/12/2026) DECLARER une imprimante (EcritureDeclarationImprimante, route DeclarerImprimante, pont DemanderDeclarationAsync) :
//      refuse (403) a un agent du greffe ; table V3 absente, nom vide ou trop long -> rien d'ecrit ; sinon une ligne
//      IMPRIMANTE_EDITION (nom logique = physique = la file, non reservee a Amitel) dans la base V3 SEULE, une seule meme declaree
//      deux fois (la casse ignoree), la voisine intacte ; la route des scanners la rend alors proposee.
//   I. (10/12/2026) DECLARER un scanner (EcritureDeclarationScanner, route DeclarerScanner, pont DemanderDeclarationScannerAsync) :
//      refuse (403) a un agent du greffe ; table V3 absente, nom vide ou trop long -> rien d'ecrit ; sinon une ligne SCANNER (libelle
//      = nom, desactivee) dans la base V3 SEULE, base RIG v2 absente comprise, une seule meme declaree deux fois ; un nom de plus de
//      100 caracteres garde son nom entier et un libelle tronque ; la route des scanners le rend desactive.
//   Depuis le lot 6 du plan-72560f4a (19/12/2026), G, H et I n'ecrivent plus la base RIG v2 : la recopie l'y porte tant qu'elle
//   existe (regles de Serveur/Recopie/ReglesParametresGreffe.cs, prouvees par tests/SansV2Check). Le banc garde une base V2 jetable
//   a cote, et verifie qu'elle n'est pas touchee.
// Le poste et le ping sont SIMULES (fonctions passees au pont) : le banc ne depend ni des scanners de la machine ni du reseau.

/// <summary>Ce que Program.cs prete au banc des scanners (<paramref name="ExecuterCommune"/> : la base commune, son catalogue ;
/// <paramref name="Agent"/> : le nom de session de l'agent du client et de <paramref name="Http"/>).</summary>
internal sealed record BancScanners(Func<string, (string Nom, object? Valeur)[], Task> ExecuterSql, Action<bool, string> Verifier, string Connexion,
                                    ClientServeur Client, HttpClient Http, JsonSerializerOptions Json, string Greffe, string GreffeAbsent,
                                    Func<string, (string Nom, object? Valeur)[], Task> ExecuterCommune, string Agent)
{
    private Task Sql(string sql) => ExecuterSql(sql, []);

    private void Exiger(bool ok, string quoi) => Verifier(ok, quoi);

    private async Task<ScannersGreffeLus> LireAsync()
    {
        await using var cn = new SqlConnection(Connexion);
        await cn.OpenAsync();
        return await LectureScanners.LireAsync(cn, CancellationToken.None);
    }

    private static readonly ScannerPoste[] PosteVide = [];

    private static Func<CancellationToken, Task<LectureScannersPoste>> Poste(params ScannerPoste[] scanners)
        => _ => Task.FromResult(new LectureScannersPoste(scanners, null));

    /// <summary>Un faux ping : les adresses de <paramref name="muettes"/> ne repondent pas ; note les adresses demandees.</summary>
    private static Func<IEnumerable<string>, CancellationToken, Task<IReadOnlyDictionary<string, bool>>> Ping(List<string> demandees, params string[] muettes)
        => (adresses, _) =>
        {
            var a = adresses.ToArray();
            demandees.AddRange(a);
            return Task.FromResult<IReadOnlyDictionary<string, bool>>(a.ToDictionary(x => x, x => !muettes.Contains(x)));
        };

    public async Task JouerAsync()
    {
        // ---- A. La lecture
        var tableAvant = (await LireAsync()).Scanners;
        Exiger(tableAvant.Length == 0, $"scanners : une base sans la table SCANNER (ou vide) ne rend aucun scanner (lu : {tableAvant.Length})");

        // SCANR_ID_SCANR est une identite, dans RIG_DEV comme dans sa copie V3 (sys.columns, lu le 10/12/2026) : la declaration d'un
        // scanner (I) y compte. SCANR_ENABLED reste NULLable ici, pour jouer la lecture d'un NULL.
        await Sql("""
            IF OBJECT_ID(N'v2.SCANNER') IS NULL
                CREATE TABLE v2.SCANNER (SCANR_ID_SCANR int IDENTITY(1,1) NOT NULL PRIMARY KEY, SCANR_LIBELLE varchar(100) NULL, SCANR_NOM varchar(200) NULL,
                                         SCANR_ENABLED bit NULL);
            """);
        await Sql("""
            SET IDENTITY_INSERT v2.SCANNER ON;
            INSERT INTO v2.SCANNER (SCANR_ID_SCANR, SCANR_LIBELLE, SCANR_NOM, SCANR_ENABLED) VALUES
                (2600501, 'Accueil', 'DR-S150 BANC01:10.99.0.1', 1),
                (2600502, 'Service RCS', 'DR-S350NW BANC02:10.99.0.2', 1),
                (2600503, 'Copieur', 'WIA-Xerox Banc C8130', 0),
                (2600504, NULL, 'Banc sans libelle', NULL),
                (2600505, 'Vide', '   ', 1);
            SET IDENTITY_INSERT v2.SCANNER OFF;
            """);
        var lus = (await LireAsync()).Scanners;
        Exiger(lus.Select(s => s.Libelle).SequenceEqual(["Accueil", "Banc sans libelle", "Copieur", "Service RCS"]),
            $"scanners : par libelle, un nom vide ecarte, sans libelle -> le nom ({string.Join(", ", lus.Select(s => s.Libelle))})");
        Exiger(lus.Single(s => s.Libelle == "Copieur") is { Actif: false, Nom: "WIA-Xerox Banc C8130" }
               && lus.Single(s => s.Libelle == "Accueil").Actif && !lus.Single(s => s.Nom == "Banc sans libelle").Actif,
            "scanners : DESACTIVES rendus aussi (SCANR_ENABLED 0 ou NULL), pour etre montres en rouge");

        // ---- B. La route
        var route = await Http.GetFromJsonAsync<ScannersGreffeLus>(RoutesEcransMain.Pour(RoutesScanners.Scanners, Greffe), Json);
        Exiger(route is { Scanners.Length: 4 } && route.Scanners[0].Nom == "DR-S150 BANC01:10.99.0.1", "route des scanners : les lignes de la lecture");
        Exiger((await Http.GetAsync(RoutesEcransMain.Pour(RoutesScanners.Scanners, GreffeAbsent))).StatusCode == HttpStatusCode.NotFound,
            "route des scanners : greffe absent -> 404, sans repli");

        // ---- C. Le pont, branche
        var pings = new List<string>();
        var vue = await EcranParametres.ScannersAsync(Client, Greffe,
            Poste(new ScannerPoste("Xerox Banc C8130", null), new ScannerPoste("HP Banc Scan", "Windows ne le voit pas en ce moment : scanner éteint, débranché ou hors du réseau.")),
            Ping(pings, "10.99.0.2"), "DR-S150 BANC01:10.99.0.1", CancellationToken.None);
        Exiger(vue.Mode == "serveur" && vue.Choisi == "DR-S150 BANC01:10.99.0.1" && pings.Order().SequenceEqual(["10.99.0.1", "10.99.0.2"]),
            $"pont Parametres branche : la base, le choix de l'agent, un ping par adresse lue dans un nom ({string.Join(",", pings)})");
        Exiger(vue.Scanners.Select(s => (s.Groupe, s.Libelle)).SequenceEqual(
                   [(EcranParametres.GroupeGreffe, "Accueil"), (EcranParametres.GroupeGreffe, "Banc sans libelle"),
                    (EcranParametres.GroupeGreffe, "Copieur"), (EcranParametres.GroupeGreffe, "Service RCS"),
                    (EcranParametres.GroupePoste, "HP Banc Scan")]),
            $"pont Parametres : le greffe puis le poste ; utilisables d'abord ; le Xerox du poste fondu dans « Copieur » ({string.Join(", ", vue.Scanners.Select(s => s.Libelle))})");
        Exiger(vue.Scanners[0].Motif is null, "pont Parametres : un scanner active qui repond -> utilisable (jumeau)");
        Exiger(vue.Scanners.Single(s => s.Libelle == "Service RCS").Motif == EcranParametres.MotifMuet("10.99.0.2"),
            "pont Parametres : un scanner active dont l'adresse ne repond pas -> en rouge, « Ne répond pas sur le réseau (10.99.0.2) »");
        Exiger(vue.Scanners.Single(s => s.Libelle == "Copieur").Motif == EcranParametres.MotifDesactive
               && vue.Scanners.Single(s => s.Libelle == "Banc sans libelle").Motif == EcranParametres.MotifDesactive,
            "pont Parametres : un scanner desactive -> en rouge, « Désactivé dans les scanners du greffe »");
        Exiger(vue.Scanners.Single(s => s.Libelle == "HP Banc Scan").Motif
               == EcranParametres.MotifInconnu + " Windows ne le voit pas en ce moment : scanner éteint, débranché ou hors du réseau.",
            "pont Parametres : un scanner du poste que le greffe ne declare pas -> « Inconnu de RIG », puis la panne que Windows lui voit");

        var demo = await EcranParametres.ScannersAsync(null, null, Poste(), Ping(pings = []), "", CancellationToken.None);
        Exiger(demo is { Mode: "demo", Choisi: "" } && pings.Count == 0
               && demo.Scanners.Count(s => s.Motif is null) == 2 && demo.Scanners.Count(s => s.Motif is not null) == 2,
            "pont Parametres sans serveur : la demonstration (deux utilisables, un muet, un desactive), sans aucun ping");

        var panne = await EcranParametres.ScannersAsync(Client, GreffeAbsent, Poste(new ScannerPoste("HP Banc Scan", null)), Ping(pings = []), "", CancellationToken.None);
        Exiger(panne is { Mode: "erreur", Message: not null } && panne.Scanners.Single() is { Groupe: EcranParametres.GroupePoste, Motif: null },
            "pont Parametres, greffe absent : le motif ; le scanner du poste reste, sans « Inconnu de RIG » (la liste du greffe n'a pas ete lue)");

        // ---- D. Les regles seules
        Exiger(ScannersDuPoste.AdresseDe("DR-S150 JU410922:172.20.5.27") == "172.20.5.27" && ScannersDuPoste.AdresseDe("Xerox TWAIN") is null
               && ScannersDuPoste.AdresseDe("Pilote 1.2.3.4.5") is null && ScannersDuPoste.AdresseDe("Scanner 999.1.1.1") is null
               && ScannersDuPoste.AdresseDe("DRS300.172.20.64.28.ds") == "172.20.64.28",
            "adresse : l'IPv4 du nom (« :172.20.5.27 », « DRS300.172.20.64.28.ds » de Canon) ; aucune sans IP, ni dans une version a cinq nombres, ni hors plage");
        Exiger(EcranParametres.Correspond("WIA-HP LJ M125126 Scan Drv", "HP LJ M125126 Scan Drv") && EcranParametres.Correspond("hp lj", "HP LJ M125126")
               && !EcranParametres.Correspond("Canon DR-S150", "HP LJ M125126") && !EcranParametres.Correspond("", "HP"),
            "correspondance : sans « WIA- » ni la casse, l'un contient l'autre (regle de RIG v2) ; jumeaux refuses");
        var seul = EcranParametres.Assembler([new("DR-S150 X:10.0.0.9", "X", true)], [new("DR-S150 X:10.0.0.9", "Windows le signale en panne (problème 28) : son pilote est à réinstaller.")],
                                             new Dictionary<string, bool> { ["10.0.0.9"] = false });
        Exiger(seul.Single().Motif == EcranParametres.MotifMuet("10.0.0.9") + " Windows le signale en panne (problème 28) : son pilote est à réinstaller.",
            "regles : plusieurs raisons se disent toutes, dans l'ordre (reseau, puis Windows)");
        Exiger(EcranParametres.Assembler([new("Sans adresse", "S", true)], PosteVide, new Dictionary<string, bool>()).Single().Motif is null,
            "regles : un scanner active sans adresse ni panne connue reste utilisable (rien ne dit qu'il ne marchera pas)");

        await JouerActivationSansV2Async();
        await JouerFicheRigV2Async();
    }

    // ---- G. Activer un scanner

    private const string Copieur = "WIA-Xerox Banc C8130";

    private async Task<(HttpStatusCode Code, ScannerActive? Reponse)> ActiverAsync(string nom)
    {
        using var reponse = await Http.PostAsJsonAsync(RoutesEcransMain.Pour(RoutesScanners.Activer, Greffe), new ActivationScanner(nom), Json);
        return (reponse.StatusCode, await reponse.Content.ReadFromJsonAsync<ScannerActive>(Json));
    }

    /// <summary>SCANR_ENABLED de <paramref name="nom"/> dans la copie V3 (v2.SCANNER) : 1, 0, ou -1 pour NULL.</summary>
    private async Task<int> ActifV3Async(string nom)
    {
        await using var cn = new SqlConnection(Connexion);
        await cn.OpenAsync();
        await using var cmd = new SqlCommand("SELECT ISNULL(CAST(SCANR_ENABLED AS int), -1) FROM v2.SCANNER WHERE SCANR_NOM = @n", cn);
        cmd.Parameters.AddWithValue("@n", nom);
        return Convert.ToInt32(await cmd.ExecuteScalarAsync());
    }

    private Task AmitelAsync(bool oui)
        => ExecuterSql("UPDATE soc.Compte SET EstAmitel = @o WHERE CompteWindows = @a;", [("@o", oui), ("@a", Agent)]);

    private async Task<ScannersGreffeLus> RouteAsync()
        => (await Http.GetFromJsonAsync<ScannersGreffeLus>(RoutesEcransMain.Pour(RoutesScanners.Scanners, Greffe), Json))!;

    private async Task JouerActivationSansV2Async()
    {
        var lue = await RouteAsync();
        Exiger(lue is { PeutActiver: false, Imprimantes: [], ImprimantesEcartees: [] },
            $"activer : un agent du greffe ne peut pas (PeutActiver faux) ; la route rend les imprimantes du greffe (aucune ici) ({lue.PeutActiver})");
        var refuse = await ActiverAsync(Copieur);
        Exiger(refuse.Code == HttpStatusCode.Forbidden && refuse.Reponse?.Motif == EcritureActivationScanner.MotifReserveAmitel && await ActifV3Async(Copieur) == 0,
            $"activer : agent du greffe -> 403, « {refuse.Reponse?.Motif} », rien d'active (comme Gestion des scanners de RIG v2)");

        await AmitelAsync(true);
        Exiger((await RouteAsync()).PeutActiver, "activer : un agent d'Amitel peut (PeutActiver vrai)");
        // La base RIG v2 du catalogue (« RIG_BANC_<greffe> ») n'existe pas : la V3 active quand meme, dans sa base (lot 6 du plan-72560f4a).
        var sansV2 = await ActiverAsync(Copieur);
        Exiger(sansV2.Code == HttpStatusCode.OK && sansV2.Reponse == new ScannerActive(true, null) && await ActifV3Async(Copieur) == 1
               && await ActifV3Async("Banc sans libelle") == -1,
            $"activer sans base RIG v2 : SCANR_ENABLED = 1 dans la base V3 du greffe ; un autre scanner ne bouge pas (jumeau) (« {sansV2.Reponse?.Motif} »)");
        await Sql($"UPDATE v2.SCANNER SET SCANR_ENABLED = 0 WHERE SCANR_NOM = '{Copieur}';");
        var declarerSansV2 = await DeclarerScannerAsync("DR-S150 BANC09:10.99.0.9");
        Exiger(declarerSansV2.Reponse == new ScannerDeclare(true, null)
               && (await LignesScannersAsync(Connexion, "v2.SCANNER")).SequenceEqual(["DR-S150 BANC09:10.99.0.9|DR-S150 BANC09:10.99.0.9|0"]),
            $"declarer un scanner sans base RIG v2 : la ligne, desactivee, dans la base V3 du greffe (« {declarerSansV2.Reponse?.Motif} »)");
        await Sql("DELETE FROM v2.SCANNER WHERE SCANR_NOM LIKE '%BANC09%';");
    }

    /// <summary>Avec la base V2 jetable : l'ecriture dans la base V3 seule (RIG v2 intact), les refus, le pont, la vue.</summary>
    private async Task JouerActivationAsync(string connexionV2)
    {
        async Task<int> ActifV2Async(string nom)
        {
            await using var cn = new SqlConnection(connexionV2);
            await cn.OpenAsync();
            await using var cmd = new SqlCommand("SELECT CAST(SCANR_ENABLED AS int) FROM dbo.SCANNER WHERE SCANR_NOM = @n", cn);
            cmd.Parameters.AddWithValue("@n", nom);
            return await cmd.ExecuteScalarAsync() is int v ? v : -9;
        }

        var active = await ActiverAsync(Copieur);
        Exiger(active.Reponse == new ScannerActive(true, null) && await ActifV3Async(Copieur) == 1 && await ActifV2Async(Copieur) == 0
               && await ActifV3Async("Banc sans libelle") == -1,
            "activer : SCANR_ENABLED = 1 dans la base V3 ; RIG v2 n'est pas ecrit directement (la recopie l'y porte) ; un autre scanner ne bouge pas (jumeau)");
        var absentV2 = await ActiverAsync("Banc sans libelle");
        Exiger(absentV2.Reponse == new ScannerActive(true, null) && await ActifV3Async("Banc sans libelle") == 1,
            "activer : un scanner que RIG v2 n'a pas s'active quand meme dans la V3 (elle fait foi)");
        await Sql("UPDATE v2.SCANNER SET SCANR_ENABLED = NULL WHERE SCANR_NOM = 'Banc sans libelle';");
        var inconnu = await ActiverAsync("Scanner inexistant");
        Exiger(inconnu.Reponse == new ScannerActive(false, EcritureActivationScanner.MotifInconnu), "activer : un nom inconnu du greffe -> le motif");

        var pont = await EcranParametres.ActiverAsync(Client, Greffe, Copieur, CancellationToken.None);
        var demo = await EcranParametres.ActiverAsync(null, null, Copieur, CancellationToken.None);
        var horsCatalogue = await EcranParametres.ActiverAsync(Client, GreffeAbsent, Copieur, CancellationToken.None);
        Exiger(pont.Active && !demo.Active && demo.Motif is not null && horsCatalogue is { Active: false, Motif: not null },
            $"pont Parametres : activer par le serveur ; sans serveur ou greffe absent -> rien, le motif ({horsCatalogue.Motif})");

        var vue = await EcranParametres.ScannersAsync(Client, Greffe, Poste(), Ping([]), "", CancellationToken.None);
        var copieur = vue.Scanners.Single(s => s.Nom == Copieur);
        Exiger(vue.PeutActiver && copieur.Motif is null && copieur.Etapes![3] is { Nom: EcranParametres.Active, Etat: EcranParametres.Ok }
               && copieur.Gestes!.Length == 0,
            $"pont Parametres : le scanner active est utilisable, son etape « Activé » franchie, plus de geste ({copieur.Motif ?? "aucun motif"})");
        var service = vue.Scanners.Single(s => s.Libelle == "Banc sans libelle");
        Exiger(service.Gestes!.SequenceEqual([EcranParametres.GesteActiver]) && service.Suite == EcranParametres.ConseilActiver,
            $"pont Parametres : un scanner desactive, agent d'Amitel -> « Activer » et son conseil ({service.Suite})");

        // Rendus a leur etat : l'agent n'est plus d'Amitel, le copieur redevient desactive dans la copie V3.
        await AmitelAsync(false);
        await Sql($"UPDATE v2.SCANNER SET SCANR_ENABLED = 0 WHERE SCANR_NOM = '{Copieur}';");
    }

    // ---- H. Declarer une imprimante

    private async Task<(HttpStatusCode Code, ImprimanteDeclaree? Reponse)> DeclarerAsync(string nom)
    {
        using var reponse = await Http.PostAsJsonAsync(RoutesEcransMain.Pour(RoutesScanners.DeclarerImprimante, Greffe), new DeclarationImprimante(nom), Json);
        return (reponse.StatusCode, await reponse.Content.ReadFromJsonAsync<ImprimanteDeclaree>(Json));
    }

    /// <summary>Les lignes IMPRIMANTE_EDITION d'une base, « logique|physique|amitel », par nom ; table absente : aucune.</summary>
    private static async Task<string[]> LignesImprimantesAsync(string connexion, string table)
    {
        await using var cn = new SqlConnection(connexion);
        await cn.OpenAsync();
        await using var cmd = new SqlCommand($"""
            IF OBJECT_ID(N'{table}') IS NOT NULL
                SELECT CONCAT(IMPED_NOM_LOGIQUE, '|', IMPED_NOM_PHYSIQUE, '|', CAST(IMPED_ONLY_AMITEL AS int)) FROM {table} ORDER BY IMPED_NOM_LOGIQUE
            """, cn);
        await using var r = await cmd.ExecuteReaderAsync();
        var lignes = new List<string>();
        while (await r.ReadAsync()) lignes.Add(r.GetString(0));
        return [.. lignes];
    }

    private async Task JouerDeclarationAsync(string connexionV2)
    {
        Task<string[]> V3() => LignesImprimantesAsync(Connexion, "v2.IMPRIMANTE_EDITION");
        Task<string[]> V2() => LignesImprimantesAsync(connexionV2, "dbo.IMPRIMANTE_EDITION");
        // La table aux types de RIG_DEV (sys.columns de SQL-DEV\DEV, lu le 10/12/2026), la plieuse voisine telle qu'elle y est. RIG v2
        // donne 0 par defaut a IMPED_ONLY_AMITEL ; sa COPIE dans la base V3 n'a pas ce defaut (le transfert ne copie pas les DEFAULT) :
        // une insertion qui ne la nomme pas y echoue (« Cannot insert the value NULL into column 'IMPED_ONLY_AMITEL' », serveur de dev
        // du 10/12/2026, premier clic reel sur « Déclarer à RIG »). Le banc garde cette difference.
        const string TableV2 = """
            (IMPED_NOM_LOGIQUE varchar(255) NOT NULL, IMPED_NOM_PHYSIQUE varchar(255) NULL, IMPED_ONLY_AMITEL bit NOT NULL DEFAULT 0);
            """;
        const string TableV3 = """
            (IMPED_NOM_LOGIQUE varchar(255) NOT NULL, IMPED_NOM_PHYSIQUE varchar(255) NULL, IMPED_ONLY_AMITEL bit NOT NULL);
            """;

        var refuse = await DeclarerAsync("amitelplieuse11");
        Exiger(refuse.Code == HttpStatusCode.Forbidden && refuse.Reponse?.Motif == EcritureDeclarationImprimante.MotifReserveAmitel,
            $"declarer : agent du greffe -> 403, « {refuse.Reponse?.Motif} » (comme Gestion des imprimantes de RIG v2)");

        await AmitelAsync(true);
        var sansTable = await DeclarerAsync("amitelplieuse11");
        Exiger(sansTable.Reponse == new ImprimanteDeclaree(false, EcritureDeclarationImprimante.MotifSansTable),
            $"declarer : la copie V3 sans IMPRIMANTE_EDITION -> rien, le motif ({sansTable.Reponse?.Motif})");

        await Sql($"CREATE TABLE v2.IMPRIMANTE_EDITION {TableV3} INSERT INTO v2.IMPRIMANTE_EDITION VALUES ('Amitel Plieuse12', 'Amitel Plieuse12', 0);");
        await using (var cn = new SqlConnection(connexionV2))
        {
            await cn.OpenAsync();
            await using var cmd = new SqlCommand($"CREATE TABLE dbo.IMPRIMANTE_EDITION {TableV2} INSERT INTO dbo.IMPRIMANTE_EDITION VALUES ('Amitel Plieuse12', 'Amitel Plieuse12', 0);", cn);
            await cmd.ExecuteNonQueryAsync();
        }
        var vide = await DeclarerAsync("   ");
        var longue = await DeclarerAsync(new string('x', EcritureDeclarationImprimante.LongueurMax + 1));
        Exiger(vide.Reponse == new ImprimanteDeclaree(false, EcritureDeclarationImprimante.MotifNomVide)
               && longue.Reponse == new ImprimanteDeclaree(false, EcritureDeclarationImprimante.MotifNomLong) && (await V2()).Length == 1,
            "declarer : nom vide ou de plus de 255 caracteres -> rien d'ecrit");

        var declaree = await DeclarerAsync("  amitelplieuse11 ");
        var encore = await DeclarerAsync("AMITELPLIEUSE11");
        string[] attendu = ["Amitel Plieuse12|Amitel Plieuse12|0", "amitelplieuse11|amitelplieuse11|0"];
        var (v3, v2) = (await V3(), await V2());
        Exiger(declaree.Reponse == new ImprimanteDeclaree(true, null) && encore.Reponse == new ImprimanteDeclaree(true, null)
               && v3.SequenceEqual(attendu) && v2.SequenceEqual(["Amitel Plieuse12|Amitel Plieuse12|0"]),
            $"declarer : une ligne logique = physique = la file, non reservee, dans la base V3 ; RIG v2 n'est pas ecrit directement (la recopie l'y porte) ; redeclaree (autre casse) -> pas de doublon ; la voisine intacte (V3 : {string.Join(" ; ", v3)} / V2 : {string.Join(" ; ", v2)})");
        Exiger((await RouteAsync()).Imprimantes!.Contains("amitelplieuse11"),
            "declarer : la route des scanners la rend proposee (l'etape « Déclaré » de l'ecran passe au vert)");

        var pont = await EcranParametres.DemanderDeclarationAsync(Client, Greffe, "amitelplieuse11", CancellationToken.None);
        var horsCatalogue = await EcranParametres.DemanderDeclarationAsync(Client, GreffeAbsent, "amitelplieuse11", CancellationToken.None);
        Exiger(pont.Declaree && horsCatalogue is { Declaree: false, Motif: not null } && (await V3()).Length == 2,
            $"pont Parametres : declarer par le serveur ; greffe absent -> rien, le motif ({horsCatalogue.Motif})");

        // Rendus a leur etat : l'agent n'est plus d'Amitel, la copie V3 n'a plus la table (les bancs suivants n'ont pas d'imprimante).
        await AmitelAsync(false);
        await Sql("DROP TABLE v2.IMPRIMANTE_EDITION;");
    }

    // ---- I. Declarer un scanner

    private async Task<(HttpStatusCode Code, ScannerDeclare? Reponse)> DeclarerScannerAsync(string nom)
    {
        using var reponse = await Http.PostAsJsonAsync(RoutesEcransMain.Pour(RoutesScanners.DeclarerScanner, Greffe), new DeclarationScanner(nom), Json);
        return (reponse.StatusCode, await reponse.Content.ReadFromJsonAsync<ScannerDeclare>(Json));
    }

    /// <summary>Les lignes SCANNER des scanners de ce banc (« BANC09 » dans le nom), « libelle|nom|actif », par nom ; table absente : aucune.</summary>
    private static async Task<string[]> LignesScannersAsync(string connexion, string table)
    {
        await using var cn = new SqlConnection(connexion);
        await cn.OpenAsync();
        await using var cmd = new SqlCommand($"""
            IF OBJECT_ID(N'{table}') IS NOT NULL
                SELECT CONCAT(SCANR_LIBELLE, '|', SCANR_NOM, '|', CAST(SCANR_ENABLED AS int)) FROM {table} WHERE SCANR_NOM LIKE '%BANC09%' ORDER BY SCANR_NOM
            """, cn);
        await using var r = await cmd.ExecuteReaderAsync();
        var lignes = new List<string>();
        while (await r.ReadAsync()) lignes.Add(r.GetString(0));
        return [.. lignes];
    }

    private async Task JouerDeclarationScannerAsync(string connexionV2)
    {
        const string Nom = "DR-S150 BANC09:10.99.0.9";
        Task<string[]> V3() => LignesScannersAsync(Connexion, "v2.SCANNER");
        Task<string[]> V2() => LignesScannersAsync(connexionV2, "dbo.SCANNER");

        var refuse = await DeclarerScannerAsync(Nom);
        Exiger(refuse.Code == HttpStatusCode.Forbidden && refuse.Reponse?.Motif == EcritureDeclarationScanner.MotifReserveAmitel && (await V3()).Length == 0,
            $"declarer un scanner : agent du greffe -> 403, « {refuse.Reponse?.Motif} », rien d'ecrit");

        await AmitelAsync(true);
        await Sql("EXEC sp_rename N'v2.SCANNER', N'SCANNER_BANC_CACHE';");
        var sansTable = await DeclarerScannerAsync(Nom);
        await Sql("EXEC sp_rename N'v2.SCANNER_BANC_CACHE', N'SCANNER';");
        Exiger(sansTable.Reponse == new ScannerDeclare(false, EcritureDeclarationScanner.MotifSansTable) && (await V2()).Length == 0,
            $"declarer un scanner : la copie V3 sans SCANNER -> rien, pas meme RIG v2 ({sansTable.Reponse?.Motif})");

        var vide = await DeclarerScannerAsync("   ");
        var longue = await DeclarerScannerAsync("BANC09" + new string('x', EcritureDeclarationScanner.LongueurMax));
        Exiger(vide.Reponse == new ScannerDeclare(false, EcritureDeclarationScanner.MotifNomVide)
               && longue.Reponse == new ScannerDeclare(false, EcritureDeclarationScanner.MotifNomLong) && (await V3()).Length == 0 && (await V2()).Length == 0,
            "declarer un scanner : nom vide ou de plus de 200 caracteres -> rien d'ecrit");

        // Comme CreateScanner de RIG v2 : libelle = nom (sans les espaces), desactive ; dans la base V3, une seule fois.
        var declare = await DeclarerScannerAsync($"  {Nom} ");
        var encore = await DeclarerScannerAsync(Nom);
        var (v3, v2) = (await V3(), await V2());
        Exiger(declare.Reponse == new ScannerDeclare(true, null) && encore.Reponse == new ScannerDeclare(true, null)
               && v3.SequenceEqual([$"{Nom}|{Nom}|0"]) && v2.Length == 0,
            $"declarer un scanner : une ligne libelle = nom, desactivee, dans la base V3 ; RIG v2 n'est pas ecrit directement (la recopie l'y porte) ; redeclare -> pas de doublon (V3 : {string.Join(" ; ", v3)} / V2 : {string.Join(" ; ", v2)})");
        // Un nom de plus de 100 caracteres (SCANR_LIBELLE varchar(100)) : le libelle en garde les 100 premiers, le nom entier.
        var grand = "DR-S150 BANC09 " + new string('y', 120);
        var tronque = await DeclarerScannerAsync(grand);
        Exiger(tronque.Reponse == new ScannerDeclare(true, null) && (await V3()).Contains($"{grand[..100]}|{grand}|0"),
            "declarer un scanner : un nom de plus de 100 caracteres -> libelle tronque a 100, nom entier (sinon RIG v2 refuserait la ligne recopiee)");
        var lue = (await RouteAsync()).Scanners.SingleOrDefault(s => s.Nom == Nom);
        Exiger(lue is { Actif: false },
            "declarer un scanner : la route des scanners le rend, desactive (l'etape « Déclaré » passe au vert, « Activer » ensuite)");

        var pont = await EcranParametres.DemanderDeclarationScannerAsync(Client, Greffe, Nom, CancellationToken.None);
        var demo = await EcranParametres.DemanderDeclarationScannerAsync(null, null, Nom, CancellationToken.None);
        var horsCatalogue = await EcranParametres.DemanderDeclarationScannerAsync(Client, GreffeAbsent, Nom, CancellationToken.None);
        Exiger(pont.Declare && demo is { Declare: false, Motif: not null } && horsCatalogue is { Declare: false, Motif: not null }
               && (await V3()).Length == 2 && (await V2()).Length == 0,
            $"pont Parametres : declarer un scanner par le serveur ; sans serveur ou greffe absent -> rien, le motif ({horsCatalogue.Motif})");

        // Rendus a leur etat : l'agent n'est plus d'Amitel, les scanners du banc retires de la base V3.
        await AmitelAsync(false);
        await Sql("DELETE FROM v2.SCANNER WHERE SCANR_NOM LIKE '%BANC09%';");
    }

    // ---- E. Le choix ecrit dans la fiche RIG v2 de l'agent

    /// <summary>Le scanner de la fiche RIG v2 que la route des scanners rend pour l'agent du client HTTP.</summary>
    private async Task<string?> FicheParLaRouteAsync()
        => (await Http.GetFromJsonAsync<ScannersGreffeLus>(RoutesEcransMain.Pour(RoutesScanners.Scanners, Greffe), Json))!.ScannerFicheV2;

    /// <summary>Ce que l'ecran montre choisi quand l'agent a choisi <paramref name="choisiV3"/> dans la V3 (vide : rien).</summary>
    private async Task<string> AfficheAsync(string choisiV3)
        => (await EcranParametres.ScannersAsync(Client, Greffe, Poste(), Ping([]), choisiV3, CancellationToken.None)).Choisi;

    private async Task<ScannerDefautV2> PosterAsync(string nom)
    {
        using var reponse = await Http.PostAsJsonAsync(RoutesEcransMain.Pour(RoutesScanners.ScannerDefaut, Greffe), new ChoixScanner(nom), Json);
        Exiger(reponse.StatusCode == HttpStatusCode.OK, $"fiche RIG v2 : la route repond 200 ({(int)reponse.StatusCode})");
        return (await reponse.Content.ReadFromJsonAsync<ScannerDefautV2>(Json))!;
    }

    /// <summary>La ligne de <paramref name="login"/> dans la base V2 : scanner, numero, profil, imprimante.</summary>
    private static async Task<(string? Scanner, int? Id, string? Profil, string? Imprimante)?> LigneV2Async(string connexion, string login)
    {
        await using var cn = new SqlConnection(connexion);
        await cn.OpenAsync();
        await using var cmd = new SqlCommand("""
            SELECT UTLST_SCANNER_DEFAUT, UTLST_ID_SCANNER_DEFAUT, UTLST_PROFIL_SCANNER_DEFAUT, UTLST_IMPRIMANTE_DEFAUT
            FROM dbo.UTILISATEUR WHERE UTLST_LOGIN = @l
            """, cn);
        cmd.Parameters.AddWithValue("@l", login);
        await using var r = await cmd.ExecuteReaderAsync();
        if (!await r.ReadAsync()) return null;
        return (r.IsDBNull(0) ? null : r.GetString(0), r.IsDBNull(1) ? null : r.GetInt32(1), r.IsDBNull(2) ? null : r.GetString(2),
                r.IsDBNull(3) ? null : r.GetString(3));
    }

    private async Task JouerFicheRigV2Async()
    {
        // Base V2 du catalogue absente (Program.cs l'inscrit « RIG_BANC_<greffe> », qui n'existe pas) : rien d'ecrit, le motif.
        var absente = await PosterAsync("DR-S150 BANC01:10.99.0.1");
        Exiger(absente is { Ecrit: false, IdScanner: null } && absente.Motif == EcritureScannerDefaut.MotifBaseAbsente("RIG_BANC_" + Greffe),
            $"fiche RIG v2 : base V2 du catalogue introuvable -> rien d'ecrit, « {absente.Motif} »");
        var sansBase = await FicheParLaRouteAsync();
        Exiger(sansBase is null && await AfficheAsync("") == "",
            $"fiche RIG v2 lue : base V2 introuvable -> aucun scanner repris, rien de montre choisi ({sansBase ?? "null"})");

        // Une base V2 jetable : UTILISATEUR et SCANNER aux types de RIG_DEV (INFORMATION_SCHEMA.COLUMNS de SQL-DEV\DEV, lu le 10/12/2026).
        await using var v2 = await BaseJetable.CreerAsync("EcrMainV2");
        await using (var cn = new SqlConnection(v2.Connexion))
        {
            await cn.OpenAsync();
            await using var cmd = new SqlCommand("""
                CREATE TABLE dbo.UTILISATEUR (UTLST_ID_UTLST_UTILISATEUR int NOT NULL PRIMARY KEY, UTLST_LOGIN varchar(35) NOT NULL,
                    UTLST_SCANNER_DEFAUT varchar(100) NULL, UTLST_ID_SCANNER_DEFAUT int NULL, UTLST_PROFIL_SCANNER_DEFAUT varchar(1000) NULL,
                    UTLST_IMPRIMANTE_DEFAUT varchar(100) NULL);
                CREATE TABLE dbo.SCANNER (SCANR_ID_SCANR int IDENTITY(1,1) NOT NULL PRIMARY KEY, SCANR_LIBELLE varchar(100) NULL, SCANR_NOM varchar(200) NULL,
                    SCANR_ENABLED bit NOT NULL DEFAULT 0);
                SET IDENTITY_INSERT dbo.SCANNER ON;
                INSERT INTO dbo.SCANNER (SCANR_ID_SCANR, SCANR_LIBELLE, SCANR_NOM, SCANR_ENABLED)
                    VALUES (25, 'Accueil', 'DR-S150 BANC01:10.99.0.1', 1), (26, 'Service RCS', 'DR-S350NW BANC02:10.99.0.2', 1),
                           (27, 'Copieur', 'WIA-Xerox Banc C8130', 0);
                SET IDENTITY_INSERT dbo.SCANNER OFF;
                INSERT INTO dbo.UTILISATEUR VALUES (1, @agent, 'Ancien BANC:10.99.0.9  ', 7, 'ProfilDefaut', '\\srv-banc\GREFFE-01'),
                                                   (2, 'banc.dupont', 'DR-S350NW BANC02:10.99.0.2', 26, NULL, NULL);
                """, cn);
            cmd.Parameters.AddWithValue("@agent", Agent);
            await cmd.ExecuteNonQueryAsync();
        }
        await ExecuterCommune("UPDATE soc.Greffe SET BaseV2 = @b, ModifiePar = 'banc', ModifieLe = SYSDATETIME() WHERE CodeGreffe = @g;", [("@b", v2.Nom), ("@g", Greffe)]);

        // G. Activer, maintenant que la base V2 existe.
        await JouerActivationAsync(v2.Connexion);
        // H. Declarer une imprimante.
        await JouerDeclarationAsync(v2.Connexion);
        // I. Declarer un scanner.
        await JouerDeclarationScannerAsync(v2.Connexion);

        // F. Le scanner que la fiche tient deja : la route le rend (sans les espaces de fin), le pont le montre choisi quand l'agent
        // n'a rien choisi dans la V3, et son choix V3 passe devant. Celui de banc.dupont n'est jamais rendu a l'agent (jumeau).
        var dejaLu = await FicheParLaRouteAsync();
        Exiger(dejaLu == "Ancien BANC:10.99.0.9",
            $"fiche RIG v2 lue : la route des scanners rend UTLST_SCANNER_DEFAUT de l'agent qui demande, sans les espaces de fin ({dejaLu ?? "null"})");
        var affiche = await AfficheAsync("");
        Exiger(affiche == "Ancien BANC:10.99.0.9",
            $"pont Parametres : rien de choisi dans la V3 -> le scanner de la fiche RIG v2 montre choisi ({affiche})");
        var prefereV3 = await AfficheAsync("DR-S150 BANC01:10.99.0.1");
        Exiger(prefereV3 == "DR-S150 BANC01:10.99.0.1",
            $"pont Parametres : un choix fait dans la V3 passe devant la fiche RIG v2 (jumeau, {prefereV3})");

        // La route : le nom et son numero dans SCANNER, sur la ligne de l'agent seule ; le profil et l'imprimante ne bougent pas.
        var ecrit = await PosterAsync("DR-S150 BANC01:10.99.0.1");
        var agent = await LigneV2Async(v2.Connexion, Agent);
        Exiger(ecrit is { Ecrit: true, IdScanner: 25, Motif: null }
               && agent is { Scanner: "DR-S150 BANC01:10.99.0.1", Id: 25, Profil: "ProfilDefaut", Imprimante: @"\\srv-banc\GREFFE-01" },
            $"fiche RIG v2 : UTLST_SCANNER_DEFAUT = le nom choisi, UTLST_ID_SCANNER_DEFAUT = son SCANR_ID_SCANR (25), profil et imprimante gardes ({agent})");
        Exiger(await LigneV2Async(v2.Connexion, "banc.dupont") is { Scanner: "DR-S350NW BANC02:10.99.0.2", Id: 26 },
            "fiche RIG v2 : la fiche d'un autre agent ne bouge pas (jumeau)");

        // Le pont : retenu d'abord, puis ecrit ; un scanner que SCANNER ne connait pas -> son nom, numero NULL (GetScannerIdByNom rend 0).
        var memorise = new List<string>();
        var pont = await EcranParametres.ChoisirAsync(Client, Greffe, "HP Banc Scan", memorise.Add, () => memorise.Last(), CancellationToken.None);
        Exiger(pont is { Choisi: "HP Banc Scan", RigV2: null } && memorise.SequenceEqual(["HP Banc Scan"])
               && await LigneV2Async(v2.Connexion, Agent) is { Scanner: "HP Banc Scan", Id: null },
            "pont Parametres : le choix retenu pour l'agent ET ecrit dans sa fiche RIG v2 ; hors SCANNER -> UTLST_ID_SCANNER_DEFAUT NULL");
        Exiger(await FicheParLaRouteAsync() == "HP Banc Scan", "fiche RIG v2 lue : la route relit le scanner que la V3 vient d'y ecrire");

        // Le pont sans serveur (demonstration) : retenu, rien d'ecrit, aucun avertissement.
        var demo = await EcranParametres.ChoisirAsync(null, null, "DR-S150 BANC01:10.99.0.1", memorise.Add, () => memorise.Last(), CancellationToken.None);
        Exiger(demo is { Choisi: "DR-S150 BANC01:10.99.0.1", RigV2: null } && await LigneV2Async(v2.Connexion, Agent) is { Scanner: "HP Banc Scan" },
            "pont Parametres sans serveur : le choix retenu, la fiche RIG v2 intacte");

        // Le pont, greffe absent du catalogue : retenu quand meme, l'avertissement dit pourquoi RIG v2 ne l'a pas.
        var horsCatalogue = await EcranParametres.ChoisirAsync(Client, GreffeAbsent, "DR-S150 BANC01:10.99.0.1", memorise.Add, () => memorise.Last(),
                                                               CancellationToken.None);
        Exiger(horsCatalogue.Choisi == "DR-S150 BANC01:10.99.0.1" && horsCatalogue.RigV2?.StartsWith(EcranParametres.MotifRigV2NonEcrit) == true
               && await LigneV2Async(v2.Connexion, Agent) is { Scanner: "HP Banc Scan" },
            $"pont Parametres, greffe absent : le choix retenu, « {horsCatalogue.RigV2} »");

        // Nom plus long que la colonne (100) : rien d'ecrit (ni tronque), le motif.
        var long101 = new string('S', 101);
        var tropLong = await PosterAsync(long101);
        Exiger(tropLong is { Ecrit: false } && tropLong.Motif == EcritureScannerDefaut.MotifTropLong(101)
               && await LigneV2Async(v2.Connexion, Agent) is { Scanner: "HP Banc Scan" },
            "fiche RIG v2 : un nom de 101 caracteres -> rien d'ecrit, ni tronque, le motif");

        // « Aucun scanner » : UTLST_SCANNER_DEFAUT a NULL ; la fiche ne rend plus rien, rien n'est montre choisi.
        var aucun = await PosterAsync("");
        var relu = await FicheParLaRouteAsync();
        Exiger(aucun is { Ecrit: true, IdScanner: null } && await LigneV2Async(v2.Connexion, Agent) is { Scanner: null, Id: null }
               && relu is null && await AfficheAsync("") == "",
            $"fiche RIG v2 : « aucun scanner » -> NULL ecrit, rien de repris ni de montre choisi ({relu ?? "null"})");

        // Le compte absent de RIG v2 : rien d'ecrit ailleurs, le motif.
        await using (var cn = new SqlConnection(v2.Connexion))
        {
            await cn.OpenAsync();
            await using var cmd = new SqlCommand("UPDATE dbo.UTILISATEUR SET UTLST_LOGIN = 'banc.parti' WHERE UTLST_LOGIN = @a;", cn);
            cmd.Parameters.AddWithValue("@a", Agent);
            await cmd.ExecuteNonQueryAsync();
        }
        var sansCompte = await PosterAsync("DR-S150 BANC01:10.99.0.1");
        Exiger(sansCompte is { Ecrit: false } && sansCompte.Motif == EcritureScannerDefaut.MotifCompteAbsent(Agent)
               && await LigneV2Async(v2.Connexion, "banc.dupont") is { Scanner: "DR-S350NW BANC02:10.99.0.2", Id: 26 },
            $"fiche RIG v2 : compte absent de RIG v2 -> rien d'ecrit, « {sansCompte.Motif} »");
        Exiger(await FicheParLaRouteAsync() is null,
            "fiche RIG v2 lue : compte absent de RIG v2 -> aucun scanner repris (pas celui d'un autre agent)");

        // La base commune rendue a son etat (la base V2 jetable disparait a la fin de ce bloc).
        await ExecuterCommune("UPDATE soc.Greffe SET BaseV2 = @b, ModifiePar = 'banc', ModifieLe = SYSDATETIME() WHERE CodeGreffe = @g;", [("@b", "RIG_BANC_" + Greffe), ("@g", Greffe)]);
    }
}
