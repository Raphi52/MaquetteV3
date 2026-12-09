using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Socle.EcransMain;
using RigV3Desktop;
using RigV3Desktop.Pont;

// Banc de l'ecran « Parametres » (PROC_PARAMETRES, demande du 09/12/2026 : « ajoute une vue settings » pour y choisir son scanner,
// ceux qui ne marcheront pas en rouge avec la raison), joue a la fin de Program.cs sur la meme base jetable et le meme serveur :
//   A. la lecture (LectureScanners) : la table SCANNER de RIG v2, activees ET desactivees, par libelle ; sans la table, aucun scanner ;
//   B. la route, par le vrai serveur ; greffe absent -> 404 ;
//   C. le pont (EcranParametres.ScannersAsync) : les regles du rouge sur la base, la demonstration, la panne ;
//   D. les regles seules (Assembler, Correspond, AdresseDe), chacune avec son jumeau.
// Le poste et le ping sont SIMULES (fonctions passees au pont) : le banc ne depend ni des scanners de la machine ni du reseau.

/// <summary>Ce que Program.cs prete au banc des scanners.</summary>
internal sealed record BancScanners(Func<string, (string Nom, object? Valeur)[], Task> ExecuterSql, Action<bool, string> Verifier, string Connexion,
                                    ClientServeur Client, HttpClient Http, JsonSerializerOptions Json, string Greffe, string GreffeAbsent)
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

        await Sql("""
            IF OBJECT_ID(N'v2.SCANNER') IS NULL
                CREATE TABLE v2.SCANNER (SCANR_ID_SCANR int NOT NULL PRIMARY KEY, SCANR_LIBELLE varchar(100) NULL, SCANR_NOM varchar(100) NULL,
                                         SCANR_ENABLED bit NULL);
            INSERT INTO v2.SCANNER (SCANR_ID_SCANR, SCANR_LIBELLE, SCANR_NOM, SCANR_ENABLED) VALUES
                (2600501, 'Accueil', 'DR-S150 BANC01:10.99.0.1', 1),
                (2600502, 'Service RCS', 'DR-S350NW BANC02:10.99.0.2', 1),
                (2600503, 'Copieur', 'WIA-Xerox Banc C8130', 0),
                (2600504, NULL, 'Banc sans libelle', NULL),
                (2600505, 'Vide', '   ', 1);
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
               && ScannersDuPoste.AdresseDe("Pilote 1.2.3.4.5") is null && ScannersDuPoste.AdresseDe("Scanner 999.1.1.1") is null,
            "adresse : l'IPv4 du nom (« :172.20.5.27 ») ; aucune sans IP, ni dans une version a cinq nombres, ni hors plage");
        Exiger(EcranParametres.Correspond("WIA-HP LJ M125126 Scan Drv", "HP LJ M125126 Scan Drv") && EcranParametres.Correspond("hp lj", "HP LJ M125126")
               && !EcranParametres.Correspond("Canon DR-S150", "HP LJ M125126") && !EcranParametres.Correspond("", "HP"),
            "correspondance : sans « WIA- » ni la casse, l'un contient l'autre (regle de RIG v2) ; jumeaux refuses");
        var seul = EcranParametres.Assembler([new("DR-S150 X:10.0.0.9", "X", true)], [new("DR-S150 X:10.0.0.9", "Windows le signale en panne (problème 28) : son pilote est à réinstaller.")],
                                             new Dictionary<string, bool> { ["10.0.0.9"] = false });
        Exiger(seul.Single().Motif == EcranParametres.MotifMuet("10.0.0.9") + " Windows le signale en panne (problème 28) : son pilote est à réinstaller.",
            "regles : plusieurs raisons se disent toutes, dans l'ordre (reseau, puis Windows)");
        Exiger(EcranParametres.Assembler([new("Sans adresse", "S", true)], PosteVide, new Dictionary<string, bool>()).Single().Motif is null,
            "regles : un scanner active sans adresse ni panne connue reste utilisable (rien ne dit qu'il ne marchera pas)");
    }
}
