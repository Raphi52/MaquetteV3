using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using RigV3.Base;
using RigV3.Contrats.Socle;
using RigV3.RechercheNationale;
using RigV3.Serveur;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Identite;
using RigV3.Serveur.Socle.RechercheNationale;

// ============================================================
// BANC DE « QUI VOIT QUOI » DANS LA RECHERCHE NATIONALE (plan-d1422f81, lot 4, 10/12/2026). Mode d'emploi :
// docs/recherche-nationale.md, « Qui voit quoi ».
//
// Le VRAI serveur (ServeurRig.Construire), sur un vrai port de 127.0.0.1, appele en HTTP. Sa base commune jetable porte les
// regles (soc.VisibiliteRecherche, migration SOC-023) et deux greffes au catalogue, chacun avec sa base V3 jetable :
//   9001 : base V2 « RIG_DEV »  -> DEV dans l'index ;
//   9002 : base V2 d'une copie  -> ST_ETIENNE_QUALIF (RechercheNationale:NomDansIndex:9002).
// Les agents de la base commune, ou les regles se modifient :
//   banc.visibilite : Amitel, non administrateur      -> modifie ;
//   banc.admin      : Amitel ET administrateur        -> modifie ;
//   banc.greffe     : agent d'un greffe (ni l'un ni l'autre)          -> lit, 403 en modification ;
//   banc.marque     : marque administrateur SANS etre d'Amitel (V2 : pas un administrateur) -> 403.
// La recherche se fait au nom de banc.visibilite, admis dans 9001 et 9002. L'index est celui du lot 1, CHARGE : la visibilite
// est prouvee par les fiches que rend la route, comparees a celles que le moteur porte pour le meme texte.
//
// VERT (0) ; ROUGE (1) ; 3 : moteur injoignable ou index absent -- lancer .\recherche-nationale.ps1.
// ============================================================

Console.OutputEncoding = Encoding.UTF8;
var racine = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../"));
var json = new JsonSerializerOptions(JsonSerializerDefaults.Web);
var echecs = new List<string>();
void Exiger(bool ok, string quoi)
{
    Console.WriteLine((ok ? "OK   " : "ECHEC") + " : " + quoi);
    if (!ok) echecs.Add(quoi);
}

// --- Le moteur et l'index (ceux du lot 1) ---------------------------------------------------------------------------
var moteur = new Uri(Environment.GetEnvironmentVariable("RIGV3_RECHERCHE_URL") ?? IndexNational.AdresseParDefaut);
using var direct = new HttpClient(new SocketsHttpHandler { UseProxy = false }) { BaseAddress = moteur, Timeout = TimeSpan.FromSeconds(30) };
try
{
    using var rep = await direct.GetAsync($"{AnalyseurIndex.Index}/_count");
    if (rep.StatusCode == HttpStatusCode.NotFound) return Absent($"l'index {AnalyseurIndex.Index} n'existe pas");
    rep.EnsureSuccessStatusCode();
}
catch (HttpRequestException e) { return Absent($"le moteur {moteur} ne repond pas ({e.Message})"); }

// --- Les bases jetables ----------------------------------------------------------------------------------------------
const string Dev = "9001", Ste = "9002";
const string Amitel = @"AMITEL\banc.visibilite", Admin = @"AMITEL\banc.admin", Greffe = @"AMITEL\banc.greffe", Marque = @"AMITEL\banc.marque";
const string NomAmitel = "Banc VISIBILITE", Ecran = "Qui voit quoi";
string[] pilote = ["DEV", "RECETTE", "ST_ETIENNE_QUALIF"];
string[] rcs = [AnalyseurIndex.Entreprise, AnalyseurIndex.Etablissement, AnalyseurIndex.Dirigeant];
string[] procedures = [AnalyseurIndex.DossierJudiciaire, AnalyseurIndex.Partie];
var migrations = Path.Combine(racine, "Base", "migrations");
await using var commune = await BaseJetable.CreerAsync("VisibiliteRechercheCheck");
await using var v3Dev = await BaseJetable.CreerAsync("VisRechDev");
await using var v3Ste = await BaseJetable.CreerAsync("VisRechSte");
foreach (var b in new[] { commune, v3Dev, v3Ste }) await Migrateur.AppliquerAsync(b.Connexion, migrations);

async Task Executer(string connexion, string sql, params (string Nom, object Valeur)[] p)
{
    await using var cn = new SqlConnection(connexion);
    await cn.OpenAsync();
    await using var cmd = new SqlCommand(sql, cn);
    foreach (var (nom, valeur) in p) cmd.Parameters.AddWithValue(nom, valeur);
    await cmd.ExecuteNonQueryAsync();
}
async Task<T> Scalaire<T>(string sql)
{
    await using var cn = new SqlConnection(commune.Connexion);
    await cn.OpenAsync();
    await using var cmd = new SqlCommand(sql, cn);
    return (T)(await cmd.ExecuteScalarAsync())!;
}
// Les agents : (compte sans domaine, abrege, Amitel, marque administrateur). Tous admis (un service, un role).
async Task Agents(string connexion, string greffe, params (string Compte, string Abrege, bool EstAmitel, bool EstAdmin)[] agents)
{
    await Executer(connexion, """
        INSERT INTO soc.Service (CodeGreffe, Abrege, Nom) VALUES (@g, 'BANC', N'Banc');
        INSERT INTO soc.Role (Nom, Libelle) VALUES ('BANC_VIS', 'Banc VisibiliteRecherche');
        """, ("@g", greffe));
    foreach (var (compte, abrege, estAmitel, estAdmin) in agents)
        await Executer(connexion, """
            INSERT INTO soc.Compte (CompteWindows, Nom, Prenom, Abrege, Civilite, CodeGreffe, IdService, Desactive, EstAmitel, EstAdministrateur)
            SELECT @c, 'VISIBILITE', 'Banc', @a, 'M.', @g, s.Id, 0, @am, @ad FROM soc.Service s;
            INSERT INTO soc.CompteRole (IdCompte, Role) SELECT Id, 'BANC_VIS' FROM soc.Compte WHERE CompteWindows = @c;
            """, ("@c", compte), ("@a", abrege), ("@g", greffe), ("@am", estAmitel), ("@ad", estAdmin));
}
await Agents(v3Dev.Connexion, Dev, ("banc.visibilite", "BVI", false, false));
await Agents(v3Ste.Connexion, Ste, ("banc.visibilite", "BVI", false, false));
await Agents(commune.Connexion, Dev, ("banc.visibilite", "BVI", true, false), ("banc.admin", "BVA", true, true),
    ("banc.greffe", "BVG", false, false), ("banc.marque", "BVM", false, true));

var serveurBancs = new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs());
var authentification = new SqlConnectionStringBuilder(serveurBancs.ConnectionString);
authentification.Remove("Data Source");   // le serveur et la base viennent du catalogue
foreach (var (code, baseV2, baseV3) in new[] { (Dev, "RIG_DEV", v3Dev.Nom), (Ste, $"rigv3_copie_stetienne_{v3Ste.Nom}", v3Ste.Nom) })
    await Executer(commune.Connexion,
        "INSERT INTO soc.Greffe (CodeGreffe, Nom, Serveur, BaseV2, BaseV3, EstBeta, EstOutreMer, Fuseau, ModifiePar, ModifieLe) " +
        "VALUES (@c, @n, @s, @v2, @v3, 0, 0, 'Romance Standard Time', 'banc', SYSDATETIME());",
        ("@c", code), ("@n", $"Greffe {code} du banc"), ("@s", serveurBancs.DataSource), ("@v2", baseV2), ("@v3", baseV3));

// Un port du poste ou plus rien n'ecoute : le moteur arrete, vu du serveur (le vrai conteneur n'est pas arrete).
var ecoute = new TcpListener(IPAddress.Loopback, 0);
ecoute.Start();
var portFerme = ((IPEndPoint)ecoute.LocalEndpoint).Port;
ecoute.Stop();

const string NomSte = $"{VisibiliteNationale.CleNomDansIndex}:{Ste}";
var (app, http) = await DemarrerAsync(c => c[NomSte] = "ST_ETIENNE_QUALIF");
var (appMuet, httpMuet) = await DemarrerAsync(c => { c[NomSte] = "ST_ETIENNE_QUALIF"; c[IndexNational.CleAdresse] = $"http://127.0.0.1:{portFerme}"; });

try
{
    // --- 1. Les routes des regles : trouvees toutes seules, reservees a l'agent admis ----------------------------------
    const string Module = "RigV3.Serveur.Socle.RechercheNationale.ModuleRechercheNationale";   // interne au serveur
    var routes = ((IEndpointRouteBuilder)app).DataSources.SelectMany(d => d.Endpoints).OfType<RouteEndpoint>()
        .Where(r => r.Metadata.GetMetadata<ModuleOrigine>()?.Nom == Module && r.RoutePattern.RawText == RoutesRechercheNationale.Visibilite).ToList();
    Exiger(routes.SelectMany(r => r.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods ?? []).Order().SequenceEqual(["GET", "PUT"])
           && routes.All(r => r.Metadata.GetOrderedMetadata<IAuthorizeData>().Any(a => a.Policy == PolitiquesSocle.AgentAdmis)),
        $"GET et PUT {RoutesRechercheNationale.Visibilite} sont publiees par ModuleRechercheNationale, pour un agent admis ({PolitiquesSocle.AgentAdmis})");
    using (var anonyme = new HttpClient(new SocketsHttpHandler { UseProxy = false }) { BaseAddress = http.BaseAddress })
    using (var rep = await anonyme.GetAsync(RoutesRechercheNationale.Visibilite.TrimStart('/')))
        Exiger(rep.StatusCode == HttpStatusCode.Unauthorized, $"sans session d'agent : 401 ({(int)rep.StatusCode})");

    // --- 2. Sans ligne : un greffe ne voit que lui -----------------------------------------------------------------------
    Exiger(await Scalaire<int>("SELECT COUNT(*) FROM soc.VisibiliteRecherche;") == 0, "au depart, aucune regle dans la base commune");
    var gDev0 = await LireAsync<GreffesNationaux>(RoutesRechercheNationale.GreffesPour(Dev), Amitel);
    Exiger(gDev0 is { Greffe: "DEV", Visibles: [{ Greffe: "DEV" } seul] } && seul.Types.SequenceEqual(AnalyseurIndex.Types),
        $"sans regle, {Dev} ne voit que DEV, en entier ({Visibles(gDev0)})");
    var serv0 = await ChercherAsync(Dev, "servissimmo drome ardeche");
    Exiger(serv0 is { Fiches.Count: 0 } && serv0.Greffes.SequenceEqual(["DEV"]),
        $"sans regle : « servissimmo drome ardeche » (societe de RECETTE et de ST_ETIENNE_QUALIF) ne sort pas depuis DEV ({Greffes(serv0)})");
    var saint0 = await ChercherAsync(Dev, "saint");
    Exiger(saint0?.Fiches.Count == RoutesRechercheNationale.FichesParDefaut && Toutes(saint0).All(f => f.Greffe == "DEV"),
        $"sans regle : « saint » rend {RoutesRechercheNationale.FichesParDefaut} fiches, toutes de DEV ({Greffes(saint0)})");
    var servSte0 = await ChercherAsync(Ste, "servissimmo drome ardeche");
    Exiger(servSte0 is not null && servSte0.Fiches.Count > 0 && Toutes(servSte0).All(f => f.Greffe == "ST_ETIENNE_QUALIF"),
        $"jumeau : sans regle, {Ste} trouve la societe chez lui ({Greffes(servSte0)})");

    // --- 3. La grille ----------------------------------------------------------------------------------------------------
    var (codeM, matrice) = await MatriceAsync(Amitel);
    Exiger(codeM == HttpStatusCode.OK && matrice is not null && matrice.Greffes.SequenceEqual(pilote) && matrice.Regles.Count == 0,
        $"GET : les greffes de l'index, sans regle ({(int)codeM} : {Joindre(matrice?.Greffes)})");
    Exiger(matrice is { Familles: [{ Nom: "RCS" } r, { Nom: "Procédures" } p] } && r.Types.SequenceEqual(rcs) && p.Types.SequenceEqual(procedures),
        $"GET : RCS = entreprise, etablissement, dirigeant ; Procédures = dossier judiciaire, partie ({string.Join(" ; ", matrice?.Familles.Select(f => $"{f.Nom} {Joindre(f.Types)}") ?? [])})");
    var (codeLecteur, lue) = await MatriceAsync(Greffe);
    Exiger(matrice?.PeutModifier == true && codeLecteur == HttpStatusCode.OK && lue is { PeutModifier: false } && lue.QuiPeutModifier.Contains("Amitel"),
        $"GET : l'agent d'Amitel peut modifier ; l'agent d'un greffe lit la grille (200) sans pouvoir la modifier ({(int)codeLecteur}, « {lue?.QuiPeutModifier} »)");

    // --- 4. Un compte qui n'est ni d'Amitel ni administrateur : 403, rien d'ecrit ---------------------------------------
    var matricePilote = (from q in pilote from v in pilote where q != v select new ReglageVisibilite(q, v, rcs)).ToList();
    var (code403, motif403) = await ModifierAsync(Greffe, matricePilote);
    var (codeMarque, _) = await ModifierAsync(Marque, matricePilote);
    Exiger(code403 == HttpStatusCode.Forbidden && motif403.Contains("banc.greffe") && motif403.Contains("Amitel"),
        $"PUT par un agent d'un greffe : 403 qui nomme le compte et dit qui peut ({(int)code403} « {motif403} »)");
    Exiger(codeMarque == HttpStatusCode.Forbidden,
        $"PUT par un compte marque administrateur sans etre d'Amitel (pas un administrateur, regle de la V2) : 403 ({(int)codeMarque})");
    Exiger(await Scalaire<int>("SELECT COUNT(*) FROM soc.VisibiliteRecherche;") == 0
           && await Scalaire<int>("SELECT COUNT(*) FROM soc.Journal WHERE Famille = 'visibilite';") == 0,
        "apres les deux refus : aucune regle ecrite, rien au journal");

    // --- 5. Le pilote, pose par la route : les trois greffes voient le RCS des autres, pas leurs procedures -------------
    var avantPut = DateTime.UtcNow.AddSeconds(-2);
    var (code200, _) = await ModifierAsync(Amitel, matricePilote);
    var (_, apresPut) = await MatriceAsync(Amitel);
    Exiger(code200 == HttpStatusCode.OK && apresPut is not null && apresPut.Regles.Count == 6
           && apresPut.Regles.All(x => x.Types.SequenceEqual(rcs) && x.ModifiePar == NomAmitel && x.ModifieLe.ToUniversalTime() >= avantPut && x.ModifieLe.ToUniversalTime() <= DateTime.UtcNow.AddSeconds(2)),
        $"PUT par un agent d'Amitel : 200, six paires « RCS », auteur {NomAmitel} et date du geste ({(int)code200} ; {Regles(apresPut)})");

    var gDev1 = await LireAsync<GreffesNationaux>(RoutesRechercheNationale.GreffesPour(Dev), Amitel);
    Exiger(gDev1 is not null && gDev1.Visibles.Select(v => v.Greffe).SequenceEqual(pilote) && gDev1.Visibles[0].Types.SequenceEqual(AnalyseurIndex.Types)
           && gDev1.Visibles.Skip(1).All(v => v.Types.SequenceEqual(rcs)),
        $"aussitot, sans redemarrer : DEV se voit en entier, RECETTE et ST_ETIENNE_QUALIF pour leur RCS ({Visibles(gDev1)})");
    var serv1 = await ChercherAsync(Dev, "servissimmo drome ardeche");
    Exiger(serv1?.Fiches.FirstOrDefault() is { Id: "ST_ETIENNE_QUALIF-ENTREPRISE-75329", Type: "entreprise" }
           && Toutes(serv1).All(f => f.Greffe == "DEV" || rcs.Contains(f.Type)) && serv1.Fiches.All(f => f.Regroupe.All(x => f.Greffe == "DEV" || rcs.Contains(x.Type))),
        $"par la route de recherche : DEV voit l'entreprise de ST_ETIENNE_QUALIF (RCS d'un autre greffe) en tete, rien que du RCS hors de DEV ({Types(serv1)})");

    // Les procedures : une partie de ST_ETIENNE_QUALIF que le moteur porte bien pour ce texte, que DEV ne voit pas.
    var procSte = await MoteurAsync("saint", 5, [new AnalyseurIndex.Visibilite("ST_ETIENNE_QUALIF", procedures)]);
    var partie = procSte.FirstOrDefault();
    Exiger(partie is not null, $"le moteur porte des procedures de ST_ETIENNE_QUALIF pour « saint » ({partie?.Libelle} [{partie?.Type}])");
    if (partie is not null)
    {
        var depuisDev = await ChercherAsync(Dev, partie.Libelle, n: 100, greffes: ["ST_ETIENNE_QUALIF"]);
        var depuisSte = await ChercherAsync(Ste, partie.Libelle, n: 100);
        Exiger(depuisDev is not null && Toutes(depuisDev).All(f => rcs.Contains(f.Type)) && Toutes(depuisDev).All(f => f.Id != partie.Id),
            $"par la route : depuis DEV, « {partie.Libelle} » ne rend aucune procedure de ST_ETIENNE_QUALIF ({Types(depuisDev)})");
        Exiger(depuisSte is not null && Toutes(depuisSte).Any(f => f.Id == partie.Id),
            $"jumeau : depuis ST_ETIENNE_QUALIF, son propre greffe, la meme recherche la rend ({partie.Id})");
        var saintSte = await ChercherAsync(Dev, "saint", greffes: ["ST_ETIENNE_QUALIF"]);
        Exiger(saintSte?.Fiches.Count == RoutesRechercheNationale.FichesParDefaut && Toutes(saintSte).All(f => f.Greffe == "ST_ETIENNE_QUALIF" && rcs.Contains(f.Type)),
            $"« saint » a ST_ETIENNE_QUALIF depuis DEV : {RoutesRechercheNationale.FichesParDefaut} fiches pleines, toutes du RCS (filtre pose dans le moteur) ({Types(saintSte)})");

        // --- 6. Le journal porte le geste -------------------------------------------------------------------------------
        var journal = await JournalAsync();
        var devSte = journal.FirstOrDefault(j => j.Objet == "ce que DEV voit de ST_ETIENNE_QUALIF");
        Exiger(journal.Count == 6 && journal.All(j => j is { Source: "v3", Verbe: "a cree", Agent: NomAmitel, Ecran: Ecran, Avant: null })
               && devSte is { IdObjet: "DEV>ST_ETIENNE_QUALIF" } && devSte.Apres == """{"types":["entreprise","etablissement","dirigeant"]}""",
            $"journal des gestes de la base commune : six lignes « a cree » de {NomAmitel}, ecran « {Ecran} », apres = les types ({journal.Count} ; {devSte})");

        // --- 7. Modifier : avant et apres au journal, effet immediat ; une paire deja reglee ainsi n'est pas reecrite ----
        var (codeTout, _) = await ModifierAsync(Amitel, [new("dev", "st_etienne_qualif", [.. AnalyseurIndex.Types.Select(t => t.ToUpperInvariant())])]);
        var toutDev = await ChercherAsync(Dev, partie.Libelle, n: 100, greffes: ["ST_ETIENNE_QUALIF"]);
        var modif = (await JournalAsync()).LastOrDefault();
        Exiger(codeTout == HttpStatusCode.OK && toutDev is not null && Toutes(toutDev).Any(f => f.Id == partie.Id),
            $"DEV -> ST_ETIENNE_QUALIF ouvert a tous les types (casse ignoree) : la partie sort aussitot depuis DEV ({(int)codeTout})");
        Exiger(modif is { Verbe: "a modifie", Avant: """{"types":["entreprise","etablissement","dirigeant"]}""" }
               && modif.Apres == """{"types":["entreprise","etablissement","dirigeant","partie","dossier_judiciaire"]}""",
            $"le journal porte la modification, avant et apres ({modif})");
        var datesAvant = await Scalaire<int>("SELECT COUNT(*) FROM soc.Journal WHERE Famille = 'visibilite';");
        var (codeMeme, _) = await ModifierAsync(Amitel, [new("DEV", "ST_ETIENNE_QUALIF", AnalyseurIndex.Types)]);
        Exiger(codeMeme == HttpStatusCode.OK && await Scalaire<int>("SELECT COUNT(*) FROM soc.Journal WHERE Famille = 'visibilite';") == datesAvant,
            $"la meme regle redonnee : 200, rien de plus au journal ({datesAvant} lignes)");
        await ModifierAsync(Amitel, [new("DEV", "ST_ETIENNE_QUALIF", rcs)]);
    }

    // --- 8. Retirer : la ligne reste, sans type ; le greffe n'est plus vu --------------------------------------------------
    var cedreAvant = await ChercherAsync(Dev, "cabinet d'orthodontie du cedre");
    var (codeRetire, _) = await ModifierAsync(Amitel, [new("DEV", "RECETTE", [])]);
    var cedreApres = await ChercherAsync(Dev, "cabinet d'orthodontie du cedre");
    var gDev2 = await LireAsync<GreffesNationaux>(RoutesRechercheNationale.GreffesPour(Dev), Amitel);
    var (_, retiree) = await MatriceAsync(Amitel);
    Exiger(codeRetire == HttpStatusCode.OK && cedreAvant?.Fiches.FirstOrDefault()?.Greffe == "RECETTE" && cedreApres is not null
           && Toutes(cedreApres).All(f => f.Greffe != "RECETTE") && gDev2?.Visibles.All(v => v.Greffe != "RECETTE") == true
           && retiree?.Regles.FirstOrDefault(x => x is { QuiCherche: "DEV", Vu: "RECETTE" }) is { Types.Count: 0, ModifiePar: NomAmitel },
        $"DEV -> RECETTE sans type : la ligne reste (auteur, date), RECETTE n'est plus vu ({Greffes(cedreAvant)} -> {Greffes(cedreApres)})");
    var (codeAdmin, _) = await ModifierAsync(Admin, [new("DEV", "RECETTE", rcs)]);
    Exiger(codeAdmin == HttpStatusCode.OK && (await ChercherAsync(Dev, "cabinet d'orthodontie du cedre"))?.Fiches.FirstOrDefault()?.Greffe == "RECETTE",
        $"un administrateur d'Amitel le rouvre : 200, RECETTE revient ({(int)codeAdmin})");

    // --- 9. Une saisie illisible : 400, rien d'ecrit, pas meme ses paires lisibles ----------------------------------------
    var regles9 = await Scalaire<int>("SELECT COUNT(*) FROM soc.Journal WHERE Famille = 'visibilite';");
    var refus = new (string Cas, ReglageVisibilite[] Regles, string Mot)[]
    {
        ("son propre greffe", [new("DEV", "DEV", rcs)], "le sien"),
        ("un type inconnu", [new("DEV", "RECETTE", ["societe"])], "societe"),
        ("un greffe inconnu de l'index", [new("DEV", "PARIS", rcs)], "PARIS"),
        ("une paire donnee deux fois", [new("DEV", "RECETTE", rcs), new("dev", "recette", [])], "deux fois"),
        ("une paire lisible et une illisible", [new("RECETTE", "DEV", []), new("RECETTE", "RECETTE", rcs)], "le sien"),
        ("aucune regle", [], "Aucune"),
    };
    foreach (var (cas, regles, mot) in refus)
    {
        var (code, motif) = await ModifierAsync(Amitel, regles);
        Exiger(code == HttpStatusCode.BadRequest && motif.Contains(mot), $"PUT avec {cas} : 400 qui le dit ({(int)code} « {motif} »)");
    }
    var (_, apresRefus) = await MatriceAsync(Amitel);
    Exiger(await Scalaire<int>("SELECT COUNT(*) FROM soc.Journal WHERE Famille = 'visibilite';") == regles9
           && apresRefus?.Regles.FirstOrDefault(x => x is { QuiCherche: "RECETTE", Vu: "DEV" })?.Types.SequenceEqual(rcs) == true,
        "apres les refus : rien au journal, RECETTE -> DEV garde son RCS (la paire lisible d'une saisie refusee n'est pas ecrite)");

    // --- 10. L'index muet : 503 et sa cause, rien d'ecrit ----------------------------------------------------------------
    var (codeMuet, _) = await MatriceAsync(Amitel, httpMuet);
    var (codeMuetPut, motifMuet) = await ModifierAsync(Amitel, [new("RECETTE", "DEV", [])], httpMuet);
    Exiger(codeMuet == HttpStatusCode.ServiceUnavailable && codeMuetPut == HttpStatusCode.ServiceUnavailable && motifMuet.Contains($"127.0.0.1:{portFerme}")
           && (await MatriceAsync(Amitel)).Matrice?.Regles.FirstOrDefault(x => x is { QuiCherche: "RECETTE", Vu: "DEV" })?.Types.Count == 3,
        $"moteur arrete : GET et PUT rendent 503 avec la cause, rien n'est ecrit ({(int)codeMuet}, {(int)codeMuetPut} « {motifMuet} »)");
}
finally
{
    foreach (var a in new[] { app, appMuet }) { await a.StopAsync(); await a.DisposeAsync(); }
}

Console.WriteLine();
Console.WriteLine(echecs.Count == 0
    ? "Qui voit quoi : tout est vert (sans regle soi seul, RCS sans les procedures, 403, journal, refus, 503)."
    : $"Qui voit quoi : {echecs.Count} controle(s) rouge(s) : {string.Join(" ; ", echecs)}");
return echecs.Count == 0 ? 0 : 1;

// Le vrai serveur, sur un port libre de 127.0.0.1, en developpement (l'agent est nomme par l'en-tete X-RigV3-Compte).
async Task<(WebApplication App, HttpClient Http)> DemarrerAsync(Action<ConfigurationManager> regler)
{
    var serveur = ServeurRig.Construire(["--environment", "Development", "--urls", "http://127.0.0.1:0"], s =>
    {
        s.Logging.SetMinimumLevel(LogLevel.Warning);
        s.Configuration[$"ConnectionStrings:{BaseRig.NomConnexion}"] = commune.Connexion;
        s.Configuration[CatalogueGreffes.CleAuthentification] = authentification.ConnectionString;
        regler(s.Configuration);
    });
    await serveur.StartAsync();
    return (serveur, new HttpClient(new SocketsHttpHandler { UseProxy = false }) { BaseAddress = new Uri(serveur.Urls.First()), Timeout = TimeSpan.FromSeconds(30) });
}

HttpRequestMessage Requete(HttpMethod methode, string adresse, string compte)
{
    var req = new HttpRequestMessage(methode, adresse.TrimStart('/'));
    req.Headers.Add(RoutesIdentite.EnTeteCompte, compte);
    return req;
}

async Task<T?> LireAsync<T>(string adresse, string compte)
{
    using var req = Requete(HttpMethod.Get, adresse, compte);
    using var rep = await http.SendAsync(req);
    return rep.IsSuccessStatusCode ? await rep.Content.ReadFromJsonAsync<T>(json) : default;
}

async Task<ResultatRechercheNationale?> ChercherAsync(string greffe, string texte, int? n = null, string[]? greffes = null)
    => await LireAsync<ResultatRechercheNationale>(RoutesRechercheNationale.Pour(greffe, texte, n, greffes), Amitel);

async Task<(HttpStatusCode Code, MatriceVisibilite? Matrice)> MatriceAsync(string compte, HttpClient? client = null)
{
    using var req = Requete(HttpMethod.Get, RoutesRechercheNationale.Visibilite, compte);
    using var rep = await (client ?? http).SendAsync(req);
    return (rep.StatusCode, rep.IsSuccessStatusCode ? await rep.Content.ReadFromJsonAsync<MatriceVisibilite>(json) : null);
}

// PUT : le code, et le motif d'un refus (vide sur un succes).
async Task<(HttpStatusCode Code, string Motif)> ModifierAsync(string compte, IReadOnlyList<ReglageVisibilite> regles, HttpClient? client = null)
{
    using var req = Requete(HttpMethod.Put, RoutesRechercheNationale.Visibilite, compte);
    req.Content = JsonContent.Create(new SaisieVisibilite(regles, Ecran), options: json);
    using var rep = await (client ?? http).SendAsync(req);
    if (rep.IsSuccessStatusCode) return (rep.StatusCode, "");
    var corps = await rep.Content.ReadAsStringAsync();
    try { return (rep.StatusCode, JsonSerializer.Deserialize<RefusGreffe>(corps, json)?.Motif ?? corps); }
    catch (JsonException) { return (rep.StatusCode, corps); }
}

// Le meme texte pose au moteur directement, avec LA requete de la route et le filtre donne.
async Task<IReadOnlyList<AnalyseurIndex.Resultat>> MoteurAsync(string texte, int taille, IReadOnlyCollection<AnalyseurIndex.Visibilite> visibles)
{
    using var rep = await direct.PostAsync($"{AnalyseurIndex.Index}/_search",
        new StringContent(AnalyseurIndex.Requete(texte, taille, visibles), Encoding.UTF8, "application/json"));
    rep.EnsureSuccessStatusCode();
    using var doc = JsonDocument.Parse(await rep.Content.ReadAsStringAsync());
    return AnalyseurIndex.Lire(doc.RootElement);
}

// Les lignes « visibilite » du journal des gestes de la base commune, dans l'ordre.
async Task<List<LigneJournal>> JournalAsync()
{
    await using var cn = new SqlConnection(commune.Connexion);
    await cn.OpenAsync();
    await using var cmd = new SqlCommand(
        "SELECT Source, Agent, Ecran, Objet, IdObjet, Verbe, Avant, Apres FROM soc.Journal WHERE Famille = 'visibilite' ORDER BY Id;", cn);
    await using var r = await cmd.ExecuteReaderAsync();
    var lignes = new List<LigneJournal>();
    string? Texte(int i) => r.IsDBNull(i) ? null : r.GetString(i);
    while (await r.ReadAsync())
        lignes.Add(new LigneJournal(r.GetString(0), Texte(1), Texte(2), r.GetString(3), Texte(4), r.GetString(5), Texte(6), Texte(7)));
    return lignes;
}

static string Joindre(IEnumerable<string>? valeurs) => valeurs is null ? "(aucune reponse)" : string.Join(", ", valeurs);
static string Visibles(GreffesNationaux? g) => g is null ? "(aucune reponse)"
    : $"{g.Greffe} voit " + string.Join(" ; ", g.Visibles.Select(v => $"{v.Greffe} [{string.Join(",", v.Types)}]"));
static string Regles(MatriceVisibilite? m) => m is null ? "(aucune reponse)"
    : string.Join(" ; ", m.Regles.Select(x => $"{x.QuiCherche}->{x.Vu} [{string.Join(",", x.Types)}] {x.ModifiePar} {x.ModifieLe:HH:mm:ss}"));
// Toutes les fiches d'une reponse : ses lignes et le detail de chaque societe (lot 5, une ligne par greffe et SIREN) ; ce que
// le filtre cache ne doit etre nulle part.
static IEnumerable<FicheNationale> Toutes(ResultatRechercheNationale r) => r.Fiches.SelectMany(f => f.Detail.Prepend(f));
static string Greffes(ResultatRechercheNationale? r) => r is null ? "(aucune reponse)"
    : r.Fiches.Count == 0 ? "aucune fiche"
    : string.Join(", ", r.Fiches.GroupBy(f => f.Greffe).Select(g => $"{g.Key} x{g.Count()}"));
static string Types(ResultatRechercheNationale? r) => r is null ? "(aucune reponse)"
    : r.Fiches.Count == 0 ? "aucune fiche"
    : string.Join(", ", r.Fiches.GroupBy(f => $"{f.Greffe} {f.Type}").Select(g => $"{g.Key} x{g.Count()}"));

static int Absent(string pourquoi)
{
    Console.WriteLine($"ECHEC qui voit quoi : {pourquoi}. Lancer .\\recherche-nationale.ps1 (demarre le moteur et charge l'index).");
    return 3;
}

internal sealed record LigneJournal(string Source, string? Agent, string? Ecran, string Objet, string? IdObjet, string Verbe, string? Avant, string? Apres);
