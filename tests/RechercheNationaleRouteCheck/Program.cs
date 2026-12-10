using System.Diagnostics;
using System.Globalization;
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
// BANC DE LA RECHERCHE NATIONALE DU SERVEUR (plan-d1422f81, lot 2, 10/12/2026). Mode d'emploi : docs/recherche-nationale.md.
//
// Le VRAI serveur (ServeurRig.Construire, modules decouverts), ecoutant sur un vrai port de 127.0.0.1, appele en HTTP par
// des agents admis. Sa base commune jetable porte deux greffes au catalogue, chacun avec sa base V3 jetable ou l'agent
// est declare :
//   9001 : base V2 « RIG_DEV »          -> nomme DEV dans l'index (deduit du catalogue, sans reglage) ;
//   9002 : base V2 d'une copie          -> nomme ST_ETIENNE_QUALIF par RechercheNationale:NomDansIndex:9002.
// Deux serveurs, sur la meme base commune : A, avec le fichier du pilote (Serveur/appsettings.Development.json, les noms
// dans l'index), et D, le meme sur un port ferme du poste (le moteur arrete : plus rien n'ecoute). Qui voit quoi est dans la
// base commune depuis le lot 4 (soc.VisibiliteRecherche, relue a chaque recherche) ; le banc y pose tour a tour :
//   A : les trois greffes se voient en entier ;
//   B : aucune regle (chaque greffe ne voit que lui-meme) ;
//   C : DEV voit ST_ETIENNE_QUALIF pour ses dirigeants seulement ; RECETTE retire.
// La modification des regles par la route PUT, ses droits et son journal : tests/VisibiliteRechercheCheck.
// Controles : les 25 recherches de docs/recherche-nationale.md par la route (attendu dans les 3 premiers, dans l'ordre meme
// du moteur, la plus exacte d'abord) ; qui voit quoi (par greffe et par type, sans reglage = soi seul) ; un greffe retire
// ne sort plus ; un filtre a un greffe ne rend que lui ; le greffe qui cherche est celui ou l'agent est admis ; l'index
// muet rend 503 avec sa cause ; un texte de moins de deux caracteres rend une liste vide sans interroger l'index. Tout
// refus a son jumeau accepte.
// Lot 5 : la route rend des LIGNES, une par societe (greffe et SIREN) ou par fiche sans SIREN. Le banc les refait depuis
// les fiches brutes du moteur (ordre, champs, detail, comptes), recompte par _count les societes dont des fiches depassent
// ce que la route lit, et prouve que le filtre des droits passe avant le regroupement (regles A' : DEV voit le RCS de
// ST_ETIENNE_QUALIF, pas ses parties).
// Pages (10/12/2026) : les pages (n, depuis) mises bout a bout sont la recherche d'un coup ; le total est le nombre de
// lignes refait depuis toutes les fiches du moteur ; au-dela de ce que le moteur lit, une page vide sans suite.
//
// VERT (0) ; ROUGE (1) ; 3 : moteur injoignable ou index absent -- lancer .\recherche-nationale.ps1.
// Option --markdown : ecrit aussi le tableau des temps (celui de docs/recherche-nationale.md).
// ============================================================

Console.OutputEncoding = Encoding.UTF8;
var markdown = args.Contains("--markdown");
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

// --- Les bases jetables : la commune (catalogue) et les bases V3 des deux greffes, avec leurs agents ------------------
const string Dev = "9001", Ste = "9002";
const string Agent = @"AMITEL\banc.recherche";        // admis dans 9001 et 9002
const string AgentSte = @"AMITEL\banc.stetienne";     // admis dans 9002 seulement
var migrations = Path.Combine(racine, "Base", "migrations");
await using var commune = await BaseJetable.CreerAsync("RechercheNationaleRouteCheck");
await using var v3Dev = await BaseJetable.CreerAsync("RNRouteDev");
await using var v3Ste = await BaseJetable.CreerAsync("RNRouteSte");
foreach (var b in new[] { commune, v3Dev, v3Ste }) await Migrateur.AppliquerAsync(b.Connexion, migrations);
async Task Executer(string connexion, string sql, params (string Nom, object Valeur)[] p)
{
    await using var cn = new SqlConnection(connexion);
    await cn.OpenAsync();
    await using var cmd = new SqlCommand(sql, cn);
    foreach (var (nom, valeur) in p) cmd.Parameters.AddWithValue(nom, valeur);
    await cmd.ExecuteNonQueryAsync();
}
const string Comptes = """
    INSERT INTO soc.Service (CodeGreffe, Abrege, Nom) VALUES (@g, 'BANC', N'Banc');
    INSERT INTO soc.Role (Nom, Libelle) VALUES ('BANC_RN', 'Banc RechercheNationaleRoute');
    INSERT INTO soc.Compte (CompteWindows, Nom, Prenom, Abrege, Civilite, CodeGreffe, IdService, Desactive, EstAmitel, EstAdministrateur)
    SELECT v.Compte, 'RECHERCHE', 'Banc', v.Abrege, 'M.', @g, s.Id, 0, 0, 0
    FROM (VALUES ('banc.recherche', 'BRN'), ('banc.stetienne', 'BRS')) v (Compte, Abrege) CROSS JOIN soc.Service s
    WHERE v.Compte = 'banc.recherche' OR @g = '9002';
    INSERT INTO soc.CompteRole (IdCompte, Role) SELECT Id, 'BANC_RN' FROM soc.Compte;
    """;
await Executer(v3Dev.Connexion, Comptes, ("@g", Dev));
await Executer(v3Ste.Connexion, Comptes, ("@g", Ste));
var serveurBancs = new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs());
var authentification = new SqlConnectionStringBuilder(serveurBancs.ConnectionString);
authentification.Remove("Data Source");   // le serveur et la base viennent du catalogue
foreach (var (code, baseV2, baseV3) in new[] { (Dev, "RIG_DEV", v3Dev.Nom), (Ste, $"rigv3_copie_stetienne_{v3Ste.Nom}", v3Ste.Nom) })
    await Executer(commune.Connexion,
        "INSERT INTO soc.Greffe (CodeGreffe, Nom, Serveur, BaseV2, BaseV3, EstBeta, EstOutreMer, Fuseau, ModifiePar, ModifieLe) " +
        "VALUES (@c, @n, @s, @v2, @v3, 0, 0, 'Romance Standard Time', 'banc', SYSDATETIME());",
        ("@c", code), ("@n", $"Greffe {code} du banc"), ("@s", serveurBancs.DataSource), ("@v2", baseV2), ("@v3", baseV3));

// Un port du poste ou plus rien n'ecoute : ce que voit le serveur quand le conteneur rigv3-recherche est arrete (Docker ne
// publie plus 127.0.0.1:9200). Le vrai conteneur n'est pas arrete : les lots voisins s'en servent.
var ecoute = new TcpListener(IPAddress.Loopback, 0);
ecoute.Start();
var portFerme = ((IPEndPoint)ecoute.LocalEndpoint).Port;
ecoute.Stop();

var reglagePilote = Path.Combine(racine, "Serveur", "appsettings.Development.json");
const string NomSte = $"{VisibiliteNationale.CleNomDansIndex}:{Ste}";
var (appA, httpA) = await DemarrerAsync(c => { c.AddJsonFile(reglagePilote, optional: false); c[NomSte] = "ST_ETIENNE_QUALIF"; });
var (appD, httpD) = await DemarrerAsync(c =>
{
    c.AddJsonFile(reglagePilote, optional: false);
    c[NomSte] = "ST_ETIENNE_QUALIF";
    c[IndexNational.CleAdresse] = $"http://127.0.0.1:{portFerme}";
});
string[] pilote = ["DEV", "RECETTE", "ST_ETIENNE_QUALIF"];
// Les fiches brutes que le banc lit au moteur pour refaire les lignes : plus que la route n'en lit (5 par ligne).
const int FenetreBanc = 1_000;
var tousLesTypes = AnalyseurIndex.Types;

// Qui voit quoi, pose dans la base commune (soc.VisibiliteRecherche, SOC-023) a la place des regles d'avant ; types null = tous.
async Task Regler(params (string QuiCherche, string Vu, string[]? Types)[] regles)
{
    await Executer(commune.Connexion, "DELETE FROM soc.VisibiliteRecherche;");
    foreach (var (quiCherche, vu, types) in regles)
    {
        bool Voit(string type) => types is null || types.Contains(type);
        await Executer(commune.Connexion,
            "INSERT INTO soc.VisibiliteRecherche (QuiCherche, Vu, Entreprise, Etablissement, Dirigeant, DossierJudiciaire, Partie, ModifiePar, ModifieLe) " +
            "VALUES (@q, @v, @e, @et, @d, @dj, @p, 'banc', SYSDATETIME());",
            ("@q", quiCherche), ("@v", vu), ("@e", Voit(AnalyseurIndex.Entreprise)), ("@et", Voit(AnalyseurIndex.Etablissement)),
            ("@d", Voit(AnalyseurIndex.Dirigeant)), ("@dj", Voit(AnalyseurIndex.DossierJudiciaire)), ("@p", Voit(AnalyseurIndex.Partie)));
    }
}
// A : les trois greffes se voient en entier.
await Regler([.. from q in pilote from v in pilote where q != v select (q, v, (string[]?)null)]);

try
{
    // --- 1. Les routes : trouvees toutes seules, reservees a l'agent admis DANS le greffe de l'adresse -----------------
    const string Module = "RigV3.Serveur.Socle.RechercheNationale.ModuleRechercheNationale";   // interne au serveur
    // Les routes des regles (GET et PUT /recherche/visibilite, lot 4) sont prouvees par tests/VisibiliteRechercheCheck.
    var routes = ((IEndpointRouteBuilder)appA).DataSources.SelectMany(d => d.Endpoints).OfType<RouteEndpoint>()
        .Where(r => r.Metadata.GetMetadata<ModuleOrigine>()?.Nom == Module && r.RoutePattern.RawText != RoutesRechercheNationale.Visibilite).ToList();
    Exiger(routes.Select(r => r.RoutePattern.RawText).Order().SequenceEqual([RoutesRechercheNationale.Recherche, RoutesRechercheNationale.Greffes])
           && routes.All(r => r.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods.SequenceEqual(["GET"]) == true),
        $"GET {RoutesRechercheNationale.Recherche} et GET {RoutesRechercheNationale.Greffes} sont publiees par ModuleRechercheNationale, trouve sans liste");
    Exiger(routes.Count == 2 && routes.All(r => r.Metadata.GetOrderedMetadata<IAuthorizeData>().Any(a => a.Policy == PolitiquesSocle.AgentAdmis)),
        $"les deux exigent un agent admis (politique {PolitiquesSocle.AgentAdmis}), jugee dans le greffe de l'adresse");
    using (var anonyme = new HttpClient(new SocketsHttpHandler { UseProxy = false }) { BaseAddress = httpA.BaseAddress })
    using (var rep = await anonyme.GetAsync(RoutesRechercheNationale.Pour(Dev, "servissimmo").TrimStart('/')))
        Exiger(rep.StatusCode == HttpStatusCode.Unauthorized, $"sans session d'agent : 401 ({(int)rep.StatusCode})");
    var (codeInconnu, _, _) = await AppelerAsync(httpA, RoutesRechercheNationale.Pour("9999", "servissimmo"));
    Exiger(codeInconnu == HttpStatusCode.NotFound, $"greffe de session hors catalogue (9999) : 404 ({(int)codeInconnu})");
    var (codeAutre, _, _) = await AppelerAsync(httpA, RoutesRechercheNationale.Pour(Dev, "servissimmo"), AgentSte);
    var (codeSien, _, _) = await AppelerAsync(httpA, RoutesRechercheNationale.Pour(Ste, "servissimmo"), AgentSte);
    Exiger(codeAutre == HttpStatusCode.Forbidden,
        $"le greffe qui cherche n'est pas libre : {AgentSte}, admis a {Ste} seulement, ne cherche pas au nom de {Dev} (403 ; {(int)codeAutre})");
    Exiger(codeSien == HttpStatusCode.OK, $"jumeau : il cherche depuis son greffe {Ste} (200 ; {(int)codeSien})");

    // --- 2. Ce que chaque greffe voit (GET .../greffes) ---------------------------------------------------------------------
    var gDevA = await LireAsync<GreffesNationaux>(httpA, RoutesRechercheNationale.GreffesPour(Dev));
    var gSteA = await LireAsync<GreffesNationaux>(httpA, RoutesRechercheNationale.GreffesPour(Ste));
    Exiger(gDevA is { Greffe: "DEV" } && gDevA.Visibles.Select(v => v.Greffe).SequenceEqual(pilote)
           && gDevA.Visibles.All(v => v.Types.SequenceEqual(tousLesTypes)),
        $"regles A : {Dev} (base RIG_DEV, nomme DEV par le catalogue) voit DEV, RECETTE, ST_ETIENNE_QUALIF, tous types ({Visibles(gDevA)})");
    Exiger(gSteA is { Greffe: "ST_ETIENNE_QUALIF" } && gSteA.Visibles.Select(v => v.Greffe).SequenceEqual(["ST_ETIENNE_QUALIF", "DEV", "RECETTE"]),
        $"regles A : {Ste} (nomme par {NomSte}) se voit d'abord, puis DEV et RECETTE ({Visibles(gSteA)})");
    // Le greffe du serveur de dev (donnees-dev.ps1) : 3801, dont la base V2 est une copie (rigv3_rep_RIGDEV_...), nomme DEV par le
    // fichier du pilote. Sa fiche telle que le catalogue de dev la porte (GET /socle/greffes, lu le 10/12/2026).
    var pilote3801 = new VisibiliteNationale(new ConfigurationBuilder().AddJsonFile(reglagePilote, optional: false).Build());
    var nom3801 = pilote3801.NomDansIndex(new FicheGreffe("3801", "RIG_DEV", "127.0.0.1,14330", "rigv3_rep_RIGDEV_20261201_195429",
        "rigv3_rep_RIGDEV_v3_20261201_195429", null, false, false, "Romance Standard Time", 60, null, false, "banc", DateTime.Now));
    Exiger(nom3801 == "DEV",
        $"fichier du pilote : le greffe 3801 du serveur de dev (base copiee rigv3_rep_RIGDEV_...) s'appelle {nom3801} dans l'index");

    // --- 3. Les 25 recherches du lot 1, par la route, depuis le greffe DEV du pilote -----------------------------------
    // Depuis le lot 5, la route rend des LIGNES : une par societe (greffe et SIREN), une par fiche sans SIREN. Le banc les
    // refait a sa facon depuis les fiches brutes du moteur (une fenetre large, MEME requete) : memes lignes, dans l'ordre de
    // leur fiche la mieux placee, memes champs, memes comptes, et chaque fiche une seule fois.
    await AppelerAsync(httpA, RoutesRechercheNationale.Pour(Dev, "echauffement"));   // index froid : premiere recherche non notee
    var tousVisibles = pilote.Select(g => new AnalyseurIndex.Visibilite(g)).ToList();
    var temps = new List<double>();
    var tempsMoteur = new List<double>();
    var lignes = new List<string>();
    var horsTete = 0;
    var ordreDifferent = new List<string>();
    var desordre = new List<string>();
    var champsDifferents = new List<string>();
    var comptesDifferents = new List<string>();
    var doublons = new List<string>();
    foreach (var c in Recherches.Jeu)
    {
        var attendu = await FicheAsync(c.Attendu);
        var (code, r, ms) = await AppelerAsync(httpA, RoutesRechercheNationale.Pour(Dev, c.Texte));
        temps.Add(ms);
        var fiches = r?.Fiches ?? [];
        // Le meme texte, pose au moteur directement avec LA requete (AnalyseurIndex), le filtre des trois greffes, et n fiches :
        // le temps du moteur seul, a comparer a la route.
        var (_, msMoteur) = await MoteurAsync(c.Texte, RoutesRechercheNationale.FichesParDefaut, tousVisibles);
        tempsMoteur.Add(msMoteur);
        // Les fiches brutes, toutes (fenetre large) : la reference des lignes.
        var (bruts, _) = await MoteurAsync(c.Texte, FenetreBanc, tousVisibles);
        var attendues = LignesDuMoteur(bruts).Take(RoutesRechercheNationale.FichesParDefaut).ToList();

        var rang = 0;
        var identique = false;
        for (var i = 0; i < Math.Min(3, fiches.Count) && rang == 0 && attendu is not null; i++)
        {
            var lue = fiches[i].Detail.Prepend(fiches[i]).ToList();
            if (lue.Any(f => f.Id == c.Attendu)) rang = i + 1;
            else if (lue.Any(f => f.Greffe == attendu.Greffe && f.Type == attendu.Type && f.Libelle == attendu.Libelle)) { rang = i + 1; identique = true; }
        }
        var ok = code == HttpStatusCode.OK && rang is >= 1 and <= 3;
        if (!ok) horsTete++;
        if (!fiches.Select(Cle).SequenceEqual(attendues.Select(g => CleBrute(g[0])))) ordreDifferent.Add(c.Texte);
        if (!fiches.Zip(fiches.Skip(1)).All(p => Palier(p.First.Correspondance) <= Palier(p.Second.Correspondance))) desordre.Add(c.Texte);
        if (fiches.Select(Cle).Distinct().Count() != fiches.Count
            || fiches.SelectMany(f => f.Detail.Prepend(f)).Select(f => f.Id).Distinct().Count() != fiches.Sum(f => f.Detail.Count + 1))
            doublons.Add(c.Texte);
        foreach (var (ligne, groupe) in fiches.Zip(attendues))
        {
            if (!LigneConforme(ligne, groupe, bruts.Count < IndexNational.FichesParLigne * RoutesRechercheNationale.FichesParDefaut)) champsDifferents.Add($"{c.Texte} ({ligne.Id})");
            // Le moteur a tout rendu (moins que la fenetre) : les comptes de la ligne sont ceux de son groupe, tete exclue.
            if (bruts.Count < FenetreBanc && Regroupees(ligne) != ComptesDuGroupe(groupe, ligne.Id)) comptesDifferents.Add($"{c.Texte} ({ligne.Id})");
        }

        var premier = fiches.FirstOrDefault();
        var libelleAttendu = attendu is null ? "ABSENT DE L'INDEX" : $"{attendu.Libelle} [{attendu.Greffe}, {attendu.Type}]";
        var obtenu = premier is null ? "(aucun)" : $"{premier.Libelle} [{premier.Greffe}, {premier.Type}, {premier.Correspondance}]";
        var trouve = rang == 0 ? "absent des 3 premiers" : identique ? $"{rang} (fiche identique)" : rang.ToString(CultureInfo.InvariantCulture);
        var regroupees = fiches.Sum(f => f.Regroupe.Sum(x => x.Nombre) + 1);
        Console.WriteLine($"{(ok ? "OK   " : "ECHEC")} : {c.Nature,-32} « {c.Texte} » -> attendu {libelleAttendu} rang {trouve} ; 1er : {obtenu} {Regroupees(premier)} ; {fiches.Count} lignes ({regroupees} fiches) ; route {ms:N0} ms (moteur seul {msMoteur:N0} ms)");
        lignes.Add($"| {c.Nature} | `{c.Texte}` | {obtenu} | {trouve} | {fiches.Count} ({regroupees}) | {ms:N0} ms | {msMoteur:N0} ms |");
    }
    if (horsTete > 0) echecs.Add($"{horsTete} recherche(s) sans l'attendu dans les 3 premiers");
    Exiger(ordreDifferent.Count == 0,
        $"la route rend une ligne par societe (greffe et SIREN) ou par fiche sans SIREN, a la place de sa fiche la mieux placee dans l'ordre du moteur, pour les {Recherches.Jeu.Length} recherches" + Liste(ordreDifferent));
    Exiger(desordre.Count == 0, "la plus exacte d'abord : exact, puis debut, puis approchant, dans chaque reponse" + Liste(desordre));
    Exiger(doublons.Count == 0, "chaque couple greffe + SIREN ne sort qu'une fois, et chaque fiche dans une seule ligne" + Liste(doublons));
    Exiger(champsDifferents.Count == 0,
        "chaque ligne rend les champs de sa tete (l'entreprise, sinon la mieux placee) tels que l'index les porte, la correspondance de sa meilleure fiche, et un detail fait des autres fiches du groupe" + Liste(champsDifferents));
    Exiger(comptesDifferents.Count == 0, "chaque ligne compte ce qu'elle regroupe, type par type" + Liste(comptesDifferents));

    var aServ = await ChercherAsync(httpA, Dev, "servissimmo drome ardeche");
    var s1 = aServ?.Fiches.FirstOrDefault();
    Exiger(s1 is { Id: "ST_ETIENNE_QUALIF-ENTREPRISE-75329", Greffe: "ST_ETIENNE_QUALIF", Type: "entreprise", Libelle: "SERVISSIMMO Drôme Ardèche",
                   Siren: "809288293", Numero: "2015B01318", Ville: "SAINT-ETIENNE", Correspondance: "exact" },
        $"« servissimmo drome ardeche » : 1re ligne lue champ a champ ({s1})");
    // Le constat du chef du plan sur les captures du lot 3 : 11 lignes du meme SIREN. Une ligne par greffe, avec ses comptes.
    var s2 = aServ?.Fiches.ElementAtOrDefault(1);
    Exiger(aServ?.Fiches.Count == 2 && s2 is { Id: "RECETTE-ENTREPRISE-498648", Siren: "809288293", Numero: "2020B07437", Ville: "LYON" }
           && Regroupees(s1) == "etablissement 4, partie 11" && Regroupees(s2) == "etablissement 4",
        $"« servissimmo drome ardeche » (21 fiches du SIREN 809 288 293) : deux lignes, ST_ETIENNE_QUALIF (4 etablissements, 11 parties) puis RECETTE (4 etablissements) ({Lignes(aServ)})");
    Exiger(s1 is { Detail.Count: 15 } && s1.Detail.Take(4).All(f => f.Type == "etablissement") && s1.Detail.Skip(4).All(f => f is { Type: "partie", Numero.Length: > 0 })
           && s2 is { Detail.Count: 4 } && s2.Detail.All(f => f is { Type: "etablissement", Siren: "809288293" }),
        $"le detail a deplier : les etablissements puis les parties de la ligne, chacune avec son n° de role ({string.Join(", ", s1?.Detail.Select(f => $"{f.Type} {f.Numero}") ?? [])})");

    // --- 4. Le nombre de lignes : n compte des lignes (des societes ou des fiches seules), pas des fiches brutes ------------
    async Task<int> Nombre(int? n) => (await ChercherAsync(httpA, Dev, "saint", n))?.Fiches.Count ?? -1;
    var (parDefaut, cinq, trop, zero) = (await Nombre(null), await Nombre(5), await Nombre(500), await Nombre(0));
    Exiger(parDefaut == RoutesRechercheNationale.FichesParDefaut && cinq == 5,
        $"n absent : {RoutesRechercheNationale.FichesParDefaut} lignes ({parDefaut}) ; n=5 : 5 ({cinq})");
    Exiger(trop == RoutesRechercheNationale.FichesMax && zero == 1,
        $"n borne : n=500 rend {RoutesRechercheNationale.FichesMax} ({trop}), n=0 rend 1 ({zero})");
    // « societe generale » : les 100 premieres fiches ne sont que trois societes (une par greffe, SIREN 552 120 222) ; la
    // route elargit sa demande au moteur jusqu'a 20 lignes, toutes differentes.
    var sg = await ChercherAsync(httpA, Dev, "societe generale");
    Exiger(sg?.Fiches.Count == RoutesRechercheNationale.FichesParDefaut && sg.Fiches.Select(Cle).Distinct().Count() == sg.Fiches.Count
           && sg.Fiches.Count(f => f.Siren == "552120222") == 3,
        $"« societe generale » : {RoutesRechercheNationale.FichesParDefaut} lignes, {RoutesRechercheNationale.FichesParDefaut} societes ou personnes differentes, la Societe Generale une fois par greffe ({sg?.Fiches.Count} lignes, {sg?.Fiches.Select(Cle).Distinct().Count()} differentes)");
    // Les comptes d'une societe dont des fiches sont au-dela de ce que la route lit : comptes dans tout l'index, a refaire
    // par le banc avec _count (meme texte, meme filtre, ce greffe, ce SIREN, ce type). Il faut au moins une telle societe :
    // sinon le controle ne prouverait rien.
    var auDela = 0;
    var comptesFaux = new List<string>();
    foreach (var (texte, greffes) in new[] { ("societe generale", (string[]?)null), ("saint", ["ST_ETIENNE_QUALIF"]) })
    {
        var rep = await ChercherAsync(httpA, Dev, texte, greffes: greffes);
        var visibles = (greffes ?? pilote).Select(g => new AnalyseurIndex.Visibilite(g)).ToList();
        var (lus, _) = await MoteurAsync(texte, IndexNational.FichesParLigne * RoutesRechercheNationale.FichesParDefaut, visibles);
        foreach (var l in rep?.Fiches.Where(f => Siren9(f.Siren) is not null).Take(6) ?? [])
        {
            var vrais = new List<string>();
            foreach (var type in AnalyseurIndex.Types)
                if (await CompterAsync(texte, visibles, l.Greffe, l.Siren!, type) - (type == l.Type ? 1 : 0) is var nb and > 0) vrais.Add($"{type} {nb}");
            if (Regroupees(l) != string.Join(", ", vrais)) comptesFaux.Add($"« {texte} » {l.Greffe} {l.Siren} : {Regroupees(l)} au lieu de {string.Join(", ", vrais)}");
            if (l.Regroupe.Sum(x => x.Nombre) + 1 > lus.Count(x => CleBrute(x) == Cle(l))) auDela++;
        }
    }
    Exiger(comptesFaux.Count == 0 && auDela > 0,
        $"une societe dont des fiches sont au-dela de la premiere fenetre lue est comptee dans tout l'index ({auDela} societes ainsi, recomptees par _count)" + (comptesFaux.Count == 0 ? "" : " ; faux : " + string.Join(" ; ", comptesFaux)));

    // --- 4 bis. Toutes les lignes, page par page (10/12/2026) ---------------------------------------------------------
    // Les pages mises bout a bout sont la recherche d'un coup (ni trou ni doublon) ; le total est le nombre de lignes que le
    // banc refait depuis TOUTES les fiches brutes du moteur ; au-dela de ce que le moteur lit, une page vide sans suite.
    async Task<ResultatRechercheNationale?> PageAsync(string texte, int n, int depuis)
        => (await AppelerAsync(httpA, RoutesRechercheNationale.Pour(Dev, texte, n, depuis: depuis))).Resultat;
    var bouts = new List<FicheNationale>();
    var suites = new List<bool>();
    for (var k = 0; k < 3; k++)
    {
        var p = await PageAsync("saint", 20, 20 * k);
        bouts.AddRange(p?.Fiches ?? []);
        suites.Add(p?.Suite ?? false);
    }
    var dunCoup = (await ChercherAsync(httpA, Dev, "saint", 60))?.Fiches ?? [];
    Exiger(bouts.Count == 60 && bouts.Select(f => f.Id).SequenceEqual(dunCoup.Select(f => f.Id)) && suites.All(s => s),
        $"« saint » : trois pages de 20 (depuis 0, 20, 40) = les 60 premieres lignes d'un coup, dans le meme ordre, chacune avec une suite ({bouts.Count} lignes, {bouts.Select(f => f.Id).Zip(dunCoup.Select(f => f.Id)).Count(p => p.First != p.Second)} differences)");

    const int FenetreTotal = 5_000;
    var totauxFaux = new List<string>();
    foreach (var texte in new[] { "pizza to", "pizza lyon", "rognard" })
    {
        var (bruts, _) = await MoteurAsync(texte, FenetreTotal, tousVisibles);
        if (bruts.Count >= FenetreTotal) { totauxFaux.Add($"{texte} : plus de {FenetreTotal} fiches, le banc ne peut pas tout refaire"); continue; }
        var attendues = LignesDuMoteur(bruts);
        var toutes = new List<FicheNationale>();
        ResultatRechercheNationale? derniere;
        var pages = 0;
        do
        {
            derniere = await PageAsync(texte, RoutesRechercheNationale.FichesMax, toutes.Count);
            toutes.AddRange(derniere?.Fiches ?? []);
            pages++;
        } while (derniere is { Suite: true } && pages < 100);
        var juste = derniere is { TotalEstime: false } && derniere.Total == attendues.Count && toutes.Count == attendues.Count
                    && toutes.Select(Cle).SequenceEqual(attendues.Select(g => CleBrute(g[0])));
        Console.WriteLine($"{(juste ? "     " : "ECART")} : « {texte} » : {bruts.Count} fiches = {attendues.Count} lignes ; la route dit {derniere?.Total}, rend {toutes.Count} lignes en {pages} page(s)");
        if (!juste) totauxFaux.Add(texte);
    }
    Exiger(totauxFaux.Count == 0,
        "le total est le nombre de lignes (societes + fiches seules) refait depuis toutes les fiches du moteur, et les pages lues jusqu'au bout les rendent toutes, dans l'ordre" + Liste(totauxFaux));
    var large = await PageAsync("sa", 20, 0);
    var horsAtteinte = await PageAsync("sa", 20, IndexNational.FenetreMax);
    Exiger(large is { TotalEstime: true, Suite: true, Fiches.Count: 20 } && large.Total > IndexNational.FenetreMax
           && horsAtteinte is { Fiches.Count: 0, Suite: false } && horsAtteinte.Total == large.Total,
        $"« sa » : un total estime (environ {large?.Total:N0} lignes), et au-dela des {IndexNational.FenetreMax:N0} fiches que le moteur lit, une page vide sans suite ({horsAtteinte?.Fiches.Count} lignes, suite {horsAtteinte?.Suite})");

    // --- 5. Le filtre choisi a l'ecran : un greffe, quelques-uns, jamais au-dela des visibles (regles A) ---------------
    var unGreffe = await ChercherAsync(httpA, Dev, "saint", greffes: ["ST_ETIENNE_QUALIF"]);
    Exiger(unGreffe?.Greffes.SequenceEqual(["ST_ETIENNE_QUALIF"]) == true && unGreffe.Fiches.Count == RoutesRechercheNationale.FichesParDefaut
           && Toutes(unGreffe).All(f => f.Greffe == "ST_ETIENNE_QUALIF"),
        $"filtre a un greffe (greffes=ST_ETIENNE_QUALIF) : {RoutesRechercheNationale.FichesParDefaut} lignes, toutes de ce greffe, detail compris ({Greffes(unGreffe)})");
    var deux = await ChercherAsync(httpA, Dev, "servissimmo drome ardeche", greffes: ["ST_ETIENNE_QUALIF", "recette"]);
    Exiger(deux?.Greffes.SequenceEqual(["RECETTE", "ST_ETIENNE_QUALIF"]) == true && Toutes(deux).All(f => f.Greffe is "RECETTE" or "ST_ETIENNE_QUALIF")
           && deux.Fiches.Any(f => f.Greffe == "RECETTE") && deux.Fiches.Any(f => f.Greffe == "ST_ETIENNE_QUALIF"),
        $"filtre a deux greffes (casse ignoree) : interroges RECETTE, ST_ETIENNE_QUALIF ({Greffes(deux)})");
    var horsVisibles = await ChercherAsync(httpA, Dev, "saint", greffes: ["DEV", "PARIS"]);
    Exiger(horsVisibles?.Greffes.SequenceEqual(["DEV"]) == true && Toutes(horsVisibles).All(f => f.Greffe == "DEV"),
        $"un greffe demande hors des visibles (PARIS) n'est pas interroge : greffes=DEV,PARIS interroge DEV seul ({Joindre(horsVisibles?.Greffes)})");
    var aCedre = await ChercherAsync(httpA, Dev, "cabinet d'orthodontie du cedre");   // compare aux regles C (partie 7)
    var aSaintSte = await ChercherAsync(httpA, Dev, "saint", greffes: ["ST_ETIENNE_QUALIF"]);   // compare aux regles A' (partie 5 bis)

    // --- 5 bis. Le filtre des droits passe AVANT le regroupement (regles A' : DEV voit le RCS de ST_ETIENNE_QUALIF) -------
    // Une fiche que DEV ne voit pas (une partie de ST_ETIENNE_QUALIF) n'entre ni dans le detail ni dans les comptes d'une
    // societe -- y compris quand les comptes sont faits dans tout l'index (« saint », plus de fiches que la fenetre).
    string[] rcs = [AnalyseurIndex.Entreprise, AnalyseurIndex.Etablissement, AnalyseurIndex.Dirigeant];
    await Regler([.. from q in pilote from v in pilote where q != v select (q, v, q == "DEV" && v == "ST_ETIENNE_QUALIF" ? rcs : (string[]?)null)]);
    var rServ = await ChercherAsync(httpA, Dev, "servissimmo drome ardeche");
    var rServ1 = rServ?.Fiches.FirstOrDefault();
    Exiger(rServ1 is { Id: "ST_ETIENNE_QUALIF-ENTREPRISE-75329" } && Regroupees(rServ1) == "etablissement 4" && rServ1.Detail.All(f => f.Type == "etablissement")
           && Regroupees(rServ?.Fiches.ElementAtOrDefault(1)) == "etablissement 4",
        $"DEV ne voit que le RCS de ST_ETIENNE_QUALIF : SERVISSIMMO y regroupe ses 4 etablissements, aucune de ses 11 parties, ni en compte ni en detail ({Lignes(rServ)})");
    var rSaintSte = await ChercherAsync(httpA, Dev, "saint", greffes: ["ST_ETIENNE_QUALIF"]);
    var cachees = new[] { AnalyseurIndex.Partie, AnalyseurIndex.DossierJudiciaire };
    Exiger(aSaintSte is not null && aSaintSte.Fiches.Any(f => f.Regroupe.Any(x => x.Type == AnalyseurIndex.Partie))
           && rSaintSte is { Fiches.Count: > 0 } && Toutes(rSaintSte).All(f => !cachees.Contains(f.Type))
           && rSaintSte.Fiches.All(f => f.Regroupe.All(x => !cachees.Contains(x.Type))),
        $"« saint » a ST_ETIENNE_QUALIF : des parties comptees quand DEV les voit, aucune quand il ne voit que le RCS ({aSaintSte?.Fiches.Sum(f => f.Regroupe.Where(x => x.Type == AnalyseurIndex.Partie).Sum(x => x.Nombre))} parties -> {rSaintSte?.Fiches.Sum(f => f.Regroupe.Where(x => cachees.Contains(x.Type)).Sum(x => x.Nombre))})");

    // --- 6. Sans regle : son propre greffe en entier, rien des autres (regles B, aucune ligne) ---------------------------
    await Regler();
    var gDevB = await LireAsync<GreffesNationaux>(httpA, RoutesRechercheNationale.GreffesPour(Dev));
    Exiger(gDevB is { Greffe: "DEV" } && gDevB.Visibles.Count == 1 && gDevB.Visibles[0].Types.SequenceEqual(tousLesTypes),
        $"sans reglage, {Dev} ne voit que DEV, en entier ({Visibles(gDevB)})");
    var bServ = await ChercherAsync(httpA, Dev, "servissimmo drome ardeche");
    Exiger(aServ is not null && aServ.Fiches.Any(f => f.Greffe == "RECETTE") && bServ is { Fiches.Count: 0 } && bServ.Greffes.SequenceEqual(["DEV"]),
        $"sans reglage : « servissimmo drome ardeche » (societe de RECETTE et ST_ETIENNE_QUALIF) ne sort plus depuis DEV ({Greffes(aServ)} -> {Greffes(bServ)})");
    var bSaint = await ChercherAsync(httpA, Dev, "saint");
    Exiger(bSaint?.Fiches.Count == RoutesRechercheNationale.FichesParDefaut && Toutes(bSaint).All(f => f.Greffe == "DEV"),
        $"sans reglage : « saint » rend {RoutesRechercheNationale.FichesParDefaut} fiches, toutes de DEV ({Greffes(bSaint)})");
    var bServSte = await ChercherAsync(httpA, Ste, "servissimmo drome ardeche");
    Exiger(bServSte is not null && bServSte.Fiches.Count > 0 && Toutes(bServSte).All(f => f.Greffe == "ST_ETIENNE_QUALIF"),
        $"jumeau : sans reglage, {Ste} trouve la societe chez lui, ST_ETIENNE_QUALIF ({Greffes(bServSte)})");

    // --- 7. Un greffe retire, un greffe vu pour un type seulement (regles C) --------------------------------------------
    await Regler(("DEV", "ST_ETIENNE_QUALIF", [AnalyseurIndex.Dirigeant]));
    var gDevC = await LireAsync<GreffesNationaux>(httpA, RoutesRechercheNationale.GreffesPour(Dev));
    Exiger(gDevC is not null && gDevC.Visibles.Count == 2 && gDevC.Visibles[1] is { Greffe: "ST_ETIENNE_QUALIF" } vu && vu.Types.SequenceEqual(["dirigeant"]),
        $"DEV -> ST_ETIENNE_QUALIF = dirigeants : DEV voit ST_ETIENNE_QUALIF pour ses dirigeants seulement, plus RECETTE ({Visibles(gDevC)})");
    var cCedre = await ChercherAsync(httpA, Dev, "cabinet d'orthodontie du cedre");
    Exiger(aCedre?.Fiches.FirstOrDefault()?.Greffe == "RECETTE" && cCedre is not null && Toutes(cCedre).All(f => f.Greffe != "RECETTE"),
        $"greffe retire : « cabinet d'orthodontie du cedre » sort a RECETTE quand il est visible, plus du tout sans lui ({Greffes(aCedre)} -> {Greffes(cCedre)})");
    var cManu = await ChercherAsync(httpA, Dev, "manufacture de st etienne");
    Exiger(cManu is not null && Toutes(cManu).All(f => f.Greffe != "ST_ETIENNE_QUALIF" || f.Type == "dirigeant"),
        $"type retire : « manufacture de st etienne » ne rend plus l'entreprise de ST_ETIENNE_QUALIF ({Types(cManu)})");
    var cBoni = await ChercherAsync(httpA, Dev, "frederique bonifase");
    Exiger(cBoni?.Fiches.FirstOrDefault() is { Greffe: "ST_ETIENNE_QUALIF", Type: "dirigeant" },
        $"jumeau : le type ouvert sort, « frederique bonifase » rend la dirigeante de ST_ETIENNE_QUALIF ({cBoni?.Fiches.FirstOrDefault()?.Libelle})");
    var cSaint = await ChercherAsync(httpA, Dev, "saint", greffes: ["ST_ETIENNE_QUALIF"]);
    Exiger(cSaint?.Fiches.Count == RoutesRechercheNationale.FichesParDefaut && Toutes(cSaint).All(f => f is { Greffe: "ST_ETIENNE_QUALIF", Type: "dirigeant" }),
        $"« saint » a ST_ETIENNE_QUALIF : {RoutesRechercheNationale.FichesParDefaut} fiches pleines, toutes des dirigeants (filtre pose dans le moteur) ({Types(cSaint)})");
    var (codeRetire, _, _) = await AppelerAsync(httpA, RoutesRechercheNationale.Pour(Dev, "saint", greffes: ["RECETTE"]));
    var motifRetire = await MotifAsync(httpA, RoutesRechercheNationale.Pour(Dev, "saint", greffes: ["RECETTE"]));
    Exiger(codeRetire == HttpStatusCode.Forbidden && motifRetire.Contains("RECETTE") && motifRetire.Contains("DEV, ST_ETIENNE_QUALIF"),
        $"demander le seul greffe retire : 403 qui le nomme et dit les visibles ({(int)codeRetire} « {motifRetire} »)");
    var cDev = await ChercherAsync(httpA, Dev, "saint", greffes: ["DEV"]);
    Exiger(cDev?.Greffes.SequenceEqual(["DEV"]) == true && cDev.Fiches.Count > 0 && Toutes(cDev).All(f => f.Greffe == "DEV"),
        $"jumeau : demander un greffe visible sur le meme serveur est servi ({Greffes(cDev)})");

    // --- 8. Texte trop court : liste vide, sans appel (serveur D : un appel rendrait 503) -------------------------------
    var (codeVide, vide, _) = await AppelerAsync(httpD, RoutesRechercheNationale.Pour(Dev, ""));
    var (codeUn, un, _) = await AppelerAsync(httpD, RoutesRechercheNationale.Pour(Dev, " a "));
    Exiger(codeVide == HttpStatusCode.OK && vide is { Fiches.Count: 0 } && codeUn == HttpStatusCode.OK && un is { Fiches.Count: 0 },
        $"texte vide et texte d'un caractere : 200 et liste vide, l'index (muet ici) n'est pas interroge ({(int)codeVide}, {(int)codeUn})");
    var (codeDeux, _, _) = await AppelerAsync(httpD, RoutesRechercheNationale.Pour(Dev, "ab"));
    Exiger(codeDeux == HttpStatusCode.ServiceUnavailable, $"jumeau : deux caracteres interrogent l'index (503 ici, {(int)codeDeux})");

    // --- 9. L'index muet : 503 et sa cause, jamais une liste vide ------------------------------------------------------
    var chrono = Stopwatch.StartNew();
    using (var req = Requete(RoutesRechercheNationale.Pour(Dev, "servissimmo drome ardeche"), Agent))
    using (var rep = await httpD.SendAsync(req))
    {
        var corps = await rep.Content.ReadAsStringAsync();
        var refus = rep.StatusCode == HttpStatusCode.ServiceUnavailable ? JsonSerializer.Deserialize<RefusGreffe>(corps, json) : null;
        Exiger(refus is not null && refus.Motif.Contains("injoignable") && refus.Motif.Contains($"127.0.0.1:{portFerme}") && !corps.Contains("\"fiches\""),
            $"moteur arrete : 503 qui nomme le moteur et la cause, sans liste de fiches ({(int)rep.StatusCode} en {chrono.ElapsedMilliseconds} ms : {corps})");
    }
    var (codeMarche, _, _) = await AppelerAsync(httpA, RoutesRechercheNationale.Pour(Dev, "servissimmo drome ardeche"));
    Exiger(codeMarche == HttpStatusCode.OK, $"jumeau : la meme recherche sur le moteur qui tourne rend 200 ({(int)codeMarche})");

    // --- Les temps --------------------------------------------------------------------------------------------------------
    temps.Sort();
    tempsMoteur.Sort();
    Console.WriteLine();
    Console.WriteLine($"Temps de la route (HTTP, agent admis, n={RoutesRechercheNationale.FichesParDefaut}) : median {temps[temps.Count / 2]:N0} ms, " +
                      $"max {temps[^1]:N0} ms ; moteur seul, meme requete : median {tempsMoteur[tempsMoteur.Count / 2]:N0} ms, max {tempsMoteur[^1]:N0} ms.");
    if (markdown)
    {
        Console.WriteLine();
        Console.WriteLine("| Souplesse | Recherche tapee | Premier obtenu [greffe, type, palier] | Rang de l'attendu | Lignes (fiches) | Route | Moteur seul |");
        Console.WriteLine("|---|---|---|---:|---:|---:|---:|");
        foreach (var l in lignes) Console.WriteLine(l);
    }
}
finally
{
    foreach (var app in new[] { appA, appD }) { await app.StopAsync(); await app.DisposeAsync(); }
}

Console.WriteLine();
Console.WriteLine(echecs.Count == 0
    ? $"Recherche nationale du serveur : tout est vert ({Recherches.Jeu.Length} recherches, qui voit quoi, filtre des greffes, 503)."
    : $"Recherche nationale du serveur : {echecs.Count} controle(s) rouge(s) : {string.Join(" ; ", echecs)}");
return echecs.Count == 0 ? 0 : 1;

// Le vrai serveur, sur un port libre de 127.0.0.1, en developpement (l'agent est nomme par l'en-tete X-RigV3-Compte).
async Task<(WebApplication App, HttpClient Http)> DemarrerAsync(Action<ConfigurationManager> regler)
{
    var app = ServeurRig.Construire(["--environment", "Development", "--urls", "http://127.0.0.1:0"], s =>
    {
        s.Logging.SetMinimumLevel(LogLevel.Warning);
        s.Configuration[$"ConnectionStrings:{BaseRig.NomConnexion}"] = commune.Connexion;
        s.Configuration[CatalogueGreffes.CleAuthentification] = authentification.ConnectionString;
        regler(s.Configuration);
    });
    await app.StartAsync();
    return (app, new HttpClient(new SocketsHttpHandler { UseProxy = false }) { BaseAddress = new Uri(app.Urls.First()), Timeout = TimeSpan.FromSeconds(30) });
}

HttpRequestMessage Requete(string adresse, string compte)
{
    var req = new HttpRequestMessage(HttpMethod.Get, adresse.TrimStart('/'));
    req.Headers.Add(RoutesIdentite.EnTeteCompte, compte);
    return req;
}

async Task<(HttpStatusCode Code, ResultatRechercheNationale? Resultat, double Ms)> AppelerAsync(HttpClient http, string adresse, string compte = Agent)
{
    using var req = Requete(adresse, compte);
    var chrono = Stopwatch.StartNew();
    using var rep = await http.SendAsync(req);
    var corps = await rep.Content.ReadAsStringAsync();
    var ms = chrono.Elapsed.TotalMilliseconds;
    return (rep.StatusCode, rep.IsSuccessStatusCode ? JsonSerializer.Deserialize<ResultatRechercheNationale>(corps, json) : null, ms);
}

async Task<ResultatRechercheNationale?> ChercherAsync(HttpClient http, string greffe, string texte, int? n = null, string[]? greffes = null)
    => (await AppelerAsync(http, RoutesRechercheNationale.Pour(greffe, texte, n, greffes))).Resultat;

async Task<T?> LireAsync<T>(HttpClient http, string adresse)
{
    using var req = Requete(adresse, Agent);
    using var rep = await http.SendAsync(req);
    return rep.IsSuccessStatusCode ? await rep.Content.ReadFromJsonAsync<T>(json) : default;
}

async Task<string> MotifAsync(HttpClient http, string adresse)
{
    using var req = Requete(adresse, Agent);
    using var rep = await http.SendAsync(req);
    return (await rep.Content.ReadFromJsonAsync<RefusGreffe>(json))?.Motif ?? "";
}

async Task<(IReadOnlyList<AnalyseurIndex.Resultat> Resultats, double Ms)> MoteurAsync(string texte, int taille, IReadOnlyCollection<AnalyseurIndex.Visibilite> visibles)
{
    var chrono = Stopwatch.StartNew();
    using var rep = await direct.PostAsync($"{AnalyseurIndex.Index}/_search",
        new StringContent(AnalyseurIndex.Requete(texte, taille, visibles), Encoding.UTF8, "application/json"));
    var corps = await rep.Content.ReadAsStringAsync();
    var ms = chrono.Elapsed.TotalMilliseconds;
    rep.EnsureSuccessStatusCode();
    using var doc = JsonDocument.Parse(corps);
    return (AnalyseurIndex.Lire(doc.RootElement), ms);
}

// Combien de fiches du texte (LA requete de la recherche, ce filtre des droits) ont ce greffe, ce SIREN et ce type : le
// compte du moteur lui-meme (_count), sans la requete de comptes du serveur.
async Task<int> CompterAsync(string texte, IReadOnlyCollection<AnalyseurIndex.Visibilite> visibles, string greffe, string siren, string type)
{
    var recherche = System.Text.Json.Nodes.JsonNode.Parse(AnalyseurIndex.Requete(texte, 1, visibles))!["query"]!.DeepClone();
    var corps = new System.Text.Json.Nodes.JsonObject
    {
        ["query"] = new System.Text.Json.Nodes.JsonObject
        {
            ["bool"] = new System.Text.Json.Nodes.JsonObject
            {
                ["must"] = new System.Text.Json.Nodes.JsonArray(recherche),
                ["filter"] = new System.Text.Json.Nodes.JsonArray(
                    new System.Text.Json.Nodes.JsonObject { ["term"] = new System.Text.Json.Nodes.JsonObject { ["greffe"] = greffe } },
                    new System.Text.Json.Nodes.JsonObject { ["term"] = new System.Text.Json.Nodes.JsonObject { ["siren"] = siren } },
                    new System.Text.Json.Nodes.JsonObject { ["term"] = new System.Text.Json.Nodes.JsonObject { ["type"] = type } }),
            },
        },
    };
    using var rep = await direct.PostAsync($"{AnalyseurIndex.Index}/_count", new StringContent(corps.ToJsonString(), Encoding.UTF8, "application/json"));
    rep.EnsureSuccessStatusCode();
    using var doc = JsonDocument.Parse(await rep.Content.ReadAsStringAsync());
    return doc.RootElement.GetProperty("count").GetInt32();
}

// La fiche attendue telle que l'index la porte (greffe, type, libelle), ou null si elle n'y est pas.
async Task<Fiche?> FicheAsync(string id)
{
    using var rep = await direct.GetAsync($"{AnalyseurIndex.Index}/_doc/{Uri.EscapeDataString(id)}");
    if (rep.StatusCode == HttpStatusCode.NotFound) return null;
    rep.EnsureSuccessStatusCode();
    using var doc = JsonDocument.Parse(await rep.Content.ReadAsStringAsync());
    var s = doc.RootElement.GetProperty("_source");
    return new Fiche(s.GetProperty("greffe").GetString()!, s.GetProperty("type").GetString()!, s.GetProperty("libelle").GetString()!);
}

static int Palier(string correspondance) => correspondance switch
{
    AnalyseurIndex.Exact => 0, AnalyseurIndex.Debut => 1, AnalyseurIndex.Approchant => 2, _ => 9,
};

// --- Les lignes refaites par le banc (lot 5), sans le code du serveur ---------------------------------------------------
// Une societe = un greffe et un SIREN de neuf chiffres pas tous egaux (les SIREN de remplissage, « 000000000 », et les
// SIREN tronques ne regroupent rien) ; sinon la fiche est seule.
static string? Siren9(string? siren) => siren is { Length: 9 } s && s.All(char.IsAsciiDigit) && s.Distinct().Count() > 1 ? s : null;
static string Cle(FicheNationale f) => Siren9(f.Siren) is { } s ? $"{f.Greffe}|{s}" : f.Id;
static string CleBrute(AnalyseurIndex.Resultat r) => Siren9(r.Siren) is { } s ? $"{r.Greffe}|{s}" : r.Id;

// Les fiches brutes regroupees dans l'ordre du moteur : chaque groupe a la place de sa premiere fiche.
static List<List<AnalyseurIndex.Resultat>> LignesDuMoteur(IReadOnlyList<AnalyseurIndex.Resultat> bruts)
    => [.. bruts.GroupBy(CleBrute).Select(g => g.ToList())];   // GroupBy garde l'ordre de la premiere apparition

static AnalyseurIndex.Resultat Tete(List<AnalyseurIndex.Resultat> groupe) => groupe.FirstOrDefault(r => r.Type == AnalyseurIndex.Entreprise) ?? groupe[0];

static int RangType(string type)
{
    for (var i = 0; i < AnalyseurIndex.Types.Count; i++) if (AnalyseurIndex.Types[i] == type) return i;
    return int.MaxValue;
}

// Une ligne conforme a son groupe : les champs de sa tete, la correspondance de la mieux placee, et un detail fait des
// autres fiches du groupe (par type, puis dans l'ordre du moteur ; tout le groupe, dans la limite du detail, quand la
// fenetre de la route a tout lu -- sinon une partie du groupe, dans cet ordre).
static bool LigneConforme(FicheNationale ligne, List<AnalyseurIndex.Resultat> groupe, bool toutLu)
{
    var tete = Tete(groupe);
    var ville = tete.Ville ?? (Siren9(tete.Siren) is null ? null : groupe.Select(r => r.Ville).FirstOrDefault(v => v is not null));
    var autres = groupe.Where(r => r.Id != tete.Id).OrderBy(r => RangType(r.Type)).Take(RoutesRechercheNationale.DetailMax).ToList();
    return ligne.Id == tete.Id && ligne.Greffe == tete.Greffe && ligne.Type == tete.Type && ligne.Libelle == tete.Libelle
        && ligne.Siren == tete.Siren && ligne.Numero == tete.Numero && ligne.Ville == ville && ligne.Correspondance == groupe[0].Correspondance
        && (toutLu ? ligne.Detail.Count == autres.Count : ligne.Detail.Count <= RoutesRechercheNationale.DetailMax)
        && ligne.Detail.Zip(toutLu ? autres : [.. groupe.Where(r => ligne.Detail.Any(d => d.Id == r.Id)).OrderBy(r => RangType(r.Type))]).All(p => p.First.Id == p.Second.Id && p.First.Greffe == p.Second.Greffe && p.First.Type == p.Second.Type
            && p.First.Libelle == p.Second.Libelle && p.First.Siren == p.Second.Siren && p.First.Numero == p.Second.Numero
            && p.First.Ville == p.Second.Ville && p.First.Correspondance == p.Second.Correspondance && p.First.Detail.Count == 0);
}

// « etablissement 4, partie 11 » : ce qu'une ligne regroupe, et ce qu'un groupe de fiches brutes regroupe autour de sa tete.
static string Regroupees(FicheNationale? ligne) => ligne is null ? "" : string.Join(", ", ligne.Regroupe.Select(x => $"{x.Type} {x.Nombre}"));
static string ComptesDuGroupe(List<AnalyseurIndex.Resultat> groupe, string idTete) => string.Join(", ", groupe.Where(r => r.Id != idTete)
    .GroupBy(r => r.Type).OrderBy(g => RangType(g.Key)).Select(g => $"{g.Key} {g.Count()}"));

// Toutes les fiches d'une reponse : les lignes et leur detail (le filtre des droits vaut pour chacune).
static IEnumerable<FicheNationale> Toutes(ResultatRechercheNationale r) => r.Fiches.SelectMany(f => f.Detail.Prepend(f));

static string Lignes(ResultatRechercheNationale? r) => r is null ? "(aucune reponse)"
    : string.Join(" ; ", r.Fiches.Select(f => $"{f.Greffe} {f.Libelle} [{Regroupees(f)}]"));
static string Liste(List<string> textes) => textes.Count == 0 ? "" : " ; en defaut : " + string.Join(", ", textes.Select(t => $"« {t} »"));
static string Joindre(IEnumerable<string>? valeurs) => valeurs is null ? "(aucune reponse)" : string.Join(", ", valeurs);
static string Visibles(GreffesNationaux? g) => g is null ? "(aucune reponse)"
    : $"{g.Greffe} voit " + string.Join(" ; ", g.Visibles.Select(v => $"{v.Greffe} [{string.Join(",", v.Types)}]"));
static string Greffes(ResultatRechercheNationale? r) => r is null ? "(aucune reponse)"
    : r.Fiches.Count == 0 ? "aucune fiche"
    : string.Join(", ", r.Fiches.GroupBy(f => f.Greffe).Select(g => $"{g.Key} x{g.Count()}"));
static string Types(ResultatRechercheNationale? r) => r is null ? "(aucune reponse)"
    : r.Fiches.Count == 0 ? "aucune fiche"
    : string.Join(", ", r.Fiches.GroupBy(f => $"{f.Greffe} {f.Type}").Select(g => $"{g.Key} x{g.Count()}"));

static int Absent(string pourquoi)
{
    Console.WriteLine($"ECHEC recherche nationale du serveur : {pourquoi}. Lancer .\\recherche-nationale.ps1 (demarre le moteur et charge l'index).");
    return 3;
}

internal sealed record Fiche(string Greffe, string Type, string Libelle);
