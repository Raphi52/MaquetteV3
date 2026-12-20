using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using RigV3.Base;
using RigV3.Contrats.Jarvitel;
using RigV3.Contrats.Socle;
using RigV3.Serveur;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Identite;
using RigV3.Serveur.Socle.Jarvitel;

// ============================================================
// BANC DE LA BOITE JARVITEL DU SERVEUR (plan-9741df71 « Jarvitel chez les greffiers », lot 1, 19/12/2026).
// Mode d'emploi : docs/jarvitel-mains.md, « Le serveur, point de rencontre ».
//
// Le VRAI serveur (ServeurRig.Construire, modules decouverts), sur un vrai port de 127.0.0.1, avec une base commune jetable
// (le catalogue et la boite, migration SOC-027) et les bases V3 jetables de deux greffes :
//   9001 : agents A (banc.jarvitela) et B (banc.jarvitelb) ; 9002 : agent A seulement.
// Trois serveurs sur la meme base commune : S1 (cle de relais), S2 (le meme, demarre apres l'arret de S1 : un serveur neuf),
// S0 (sans cle : routes du relais fermees). L'horloge du serveur est celle du banc (decalable) pour « joignable » ; le delai
// de reprise (15 min) se juge en base, le banc y recule l'heure de prise.
// Controles : dépôt -> prise par le relais -> fil -> réponse -> lecture par l'agent (attente longue reveillee) ; un autre agent,
// un autre greffe, une autre session refusés ; sans clé / mauvaise clé 401, sans clé au serveur 503, avant tout corps lu ;
// un message pris sans réponse redevient à prendre après 15 min (pas à 14) ; un seul message en cours par échange ; un serveur
// neuf relit l'échange et reprend le message en attente. Tout refus a son jumeau accepte.
// VERT (0) ; ROUGE (1).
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

// --- Les bases jetables ------------------------------------------------------------------------------------------------
const string G1 = "9001", G2 = "9002";
const string A = @"AMITEL\banc.jarvitela", B = @"AMITEL\banc.jarvitelb";
var migrations = Path.Combine(racine, "Base", "migrations");
// Noms sans « Jarvitel » en tete : le pilote de Supervision (PiloteJarvitel) reconnait « rigv3_banc_Jarvitel... ».
await using var commune = await BaseJetable.CreerAsync("BoiteJarvitelCommune");
await using var v3Un = await BaseJetable.CreerAsync("BoiteJarvitelG1");
await using var v3Deux = await BaseJetable.CreerAsync("BoiteJarvitelG2");
foreach (var b in new[] { commune, v3Un, v3Deux }) await Migrateur.AppliquerAsync(b.Connexion, migrations);

async Task Executer(string connexion, string sql, params (string Nom, object Valeur)[] p)
{
    await using var cn = new SqlConnection(connexion);
    await cn.OpenAsync();
    await using var cmd = new SqlCommand(sql, cn);
    foreach (var (nom, valeur) in p) cmd.Parameters.AddWithValue(nom, valeur);
    await cmd.ExecuteNonQueryAsync();
}
async Task<object?> Valeur(string sql, params (string Nom, object Valeur)[] p)
{
    await using var cn = new SqlConnection(commune.Connexion);
    await cn.OpenAsync();
    await using var cmd = new SqlCommand(sql, cn);
    foreach (var (nom, valeur) in p) cmd.Parameters.AddWithValue(nom, valeur);
    return await cmd.ExecuteScalarAsync();
}

const string Comptes = """
    INSERT INTO soc.Service (CodeGreffe, Abrege, Nom) VALUES (@g, 'BANC', N'Banc');
    INSERT INTO soc.Role (Nom, Libelle) VALUES ('BANC_JV', 'Banc JarvitelServeur');
    INSERT INTO soc.Compte (CompteWindows, Nom, Prenom, Abrege, Civilite, CodeGreffe, IdService, Desactive, EstAmitel, EstAdministrateur)
    SELECT v.Compte, 'JARVITEL', 'Banc', v.Abrege, 'M.', @g, s.Id, 0, 0, 0
    FROM (VALUES ('banc.jarvitela', 'BJA'), ('banc.jarvitelb', 'BJB')) v (Compte, Abrege) CROSS JOIN soc.Service s
    WHERE v.Compte = 'banc.jarvitela' OR @g = '9001';
    INSERT INTO soc.CompteRole (IdCompte, Role) SELECT Id, 'BANC_JV' FROM soc.Compte;
    """;
await Executer(v3Un.Connexion, Comptes, ("@g", G1));
await Executer(v3Deux.Connexion, Comptes, ("@g", G2));
var serveurBancs = new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs());
var authentification = new SqlConnectionStringBuilder(serveurBancs.ConnectionString);
authentification.Remove("Data Source");   // le serveur et la base viennent du catalogue
foreach (var (code, v3) in new[] { (G1, v3Un), (G2, v3Deux) })
    await Executer(commune.Connexion,
        "INSERT INTO soc.Greffe (CodeGreffe, Nom, Serveur, BaseV2, BaseV3, EstBeta, EstOutreMer, Fuseau, ModifiePar, ModifieLe) " +
        "VALUES (@c, @n, @s, @v2, @v3, 0, 0, 'Romance Standard Time', 'banc', SYSDATETIME());",
        ("@c", code), ("@n", $"Greffe {code} du banc"), ("@s", serveurBancs.DataSource), ("@v2", $"RIG_BANC_{code}"), ("@v3", v3.Nom));

// La cle de service : 32 octets au hasard, en base 64 (44 signes), comme l'exploitation la tire. Jamais ecrite a l'ecran.
var cle = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
var autreCle = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));   // meme longueur, autre valeur
var horloge = new HorlogeDuBanc();

var serveurs = new List<WebApplication>();
// Un serveur du banc s'arrete avant d'etre detruit (tests/SocleSupervisionCheck) : detruit sans StopAsync, l'hote annule ses
// services de fond sans s'etre arrete (OperationCanceledException du Surveillant).
var arretes = new HashSet<WebApplication>();
async Task Arreter(WebApplication app) { if (arretes.Add(app)) await app.StopAsync(); }
var (s1, http1) = await DemarrerAsync(cle);
var (s0, http0) = await DemarrerAsync(null);

try
{
    // --- 0. La migration et les routes ----------------------------------------------------------------------------------
    var jouees = await Migrateur.JoueesAsync(commune.Connexion);
    var tables = (int)(await Valeur("SELECT COUNT(*) FROM sys.tables WHERE SCHEMA_NAME(schema_id) = 'soc' AND name IN ('EchangeJarvitel', 'MessageJarvitel');"))!;
    Exiger(jouees.Contains("SOC-027_boite-jarvitel") && tables == 2,
        $"migration SOC-027_boite-jarvitel jouée sur la base commune jetable {commune.Nom} : soc.EchangeJarvitel et soc.MessageJarvitel ({tables} table(s))");

    const string Module = "RigV3.Serveur.Socle.Jarvitel.ModuleJarvitel";
    var routes = ((IEndpointRouteBuilder)s1).DataSources.SelectMany(d => d.Endpoints).OfType<RouteEndpoint>()
        .Where(r => r.Metadata.GetMetadata<ModuleOrigine>()?.Nom == Module).ToList();
    string[] routesAgent = [RoutesBoiteJarvitel.Messages, RoutesBoiteJarvitel.Reponse, RoutesBoiteJarvitel.Joignable];
    string[] routesRelais = [RoutesBoiteJarvitel.RelaisMessages, RoutesBoiteJarvitel.RelaisFil, RoutesBoiteJarvitel.RelaisReponse, RoutesBoiteJarvitel.RelaisVie];
    bool Admis(RouteEndpoint r) => r.Metadata.GetOrderedMetadata<IAuthorizeData>().Any(a => a.Policy == PolitiquesSocle.AgentAdmis);
    Exiger(routes.Count == 7 && routes.Where(r => routesAgent.Contains(r.RoutePattern.RawText)).Count(Admis) == 3,
        $"ModuleJarvitel, trouvé sans liste, publie 7 routes ; les 3 de l'agent exigent {PolitiquesSocle.AgentAdmis} ({routes.Count} routes)");
    Exiger(routes.Where(r => routesRelais.Contains(r.RoutePattern.RawText)).Count(r => !Admis(r)) == 4,
        "les 4 routes du relais ne demandent pas de session d'agent (la clé de service seule)");

    // --- 1. La clé, sans serveur : fermée sous 32 signes, comparée par empreinte ------------------------------------------
    CleRelaisJarvitel Cle(string? valeur) => new(new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?> { [CleRelaisJarvitel.Reglage] = valeur }).Build());
    int? Statut(CleRelaisJarvitel c, string? presentee)
    {
        var h = new DefaultHttpContext();
        if (presentee is not null) h.Request.Headers[RoutesBoiteJarvitel.EnTeteCle] = presentee;
        return c.Refus(h) is IStatusCodeHttpResult r ? r.StatusCode : null;
    }
    var courte = new string('k', CleRelaisJarvitel.LongueurMinimale - 1);
    var juste = new string('k', CleRelaisJarvitel.LongueurMinimale);
    Exiger(!Cle(null).Ouverte && !Cle("   ").Ouverte && !Cle(courte).Ouverte && Statut(Cle(courte), courte) == 503,
        $"clé absente, blanche ou de {courte.Length} signes : routes fermées (503), même à qui la présente");
    Exiger(Cle(juste).Ouverte && Statut(Cle(juste), juste) is null && Statut(Cle(juste), juste + "x") == 401 && Statut(Cle(juste), null) == 401,
        $"jumeau : une clé de {juste.Length} signes ouvre les routes à qui la présente ; une autre (même préfixe) ou aucune : 401");

    // --- 2. Le relais sans clé ou avec une autre : 401 ; serveur sans clé : 503 -------------------------------------------
    var pngPetit = Png(64);
    var (codeDepot1, depot1) = await Agent<DepotJarvitelRecu>(http1, HttpMethod.Post, RoutesBoiteJarvitel.MessagesPour(G1), A,
        new DepotJarvitel(null, "app-A-1", "Bonjour Jarvitel, où trouver les commandes web ?", pngPetit));
    Exiger(codeDepot1 == HttpStatusCode.OK && depot1 is { Echange: > 0, Message: > 0, Joignable: false },
        $"A dépose sans échange : un échange s'ouvre, son identifiant revient ; relais jamais vu : pas joignable (échange {depot1?.Echange}, message {depot1?.Message})");
    var e1 = depot1!.Echange; var m1 = depot1.Message;

    foreach (var (verbe, adresse, corps) in RoutesDuRelais(e1, m1))
    {
        var sans = await Relais(http1, verbe, adresse, null, corps);
        var autre = await Relais(http1, verbe, adresse, autreCle, corps);
        var agentSeul = await Relais(http1, verbe, adresse, null, corps, compte: A);
        var ferme = await Relais(http0, verbe, adresse, cle, corps);
        Exiger(sans.Code == HttpStatusCode.Unauthorized && autre.Code == HttpStatusCode.Unauthorized && agentSeul.Code == HttpStatusCode.Unauthorized,
            $"{verbe} {adresse} : sans clé, avec une autre clé, avec la seule session d'un agent admis : 401 ({(int)sans.Code}, {(int)autre.Code}, {(int)agentSeul.Code})");
        Exiger(ferme.Code == HttpStatusCode.ServiceUnavailable, $"{verbe} {adresse} sur un serveur sans clé configurée : 503, même avec la clé ({(int)ferme.Code})");
    }
    var corpsIllisible = await Relais(http1, HttpMethod.Post, RoutesBoiteJarvitel.RelaisReponsePour(m1), null, null, brut: "{pas du json");
    var aucunPris = (int)(await Valeur("SELECT COUNT(*) FROM soc.MessageJarvitel WHERE Etat <> 'attente' OR Prises > 0;"))!;
    Exiger(aucunPris == 0, $"aucun appel refusé n'a pris ni répondu un message ({aucunPris} ligne(s) touchée(s))");
    var (codeEtat0, etat0) = await Agent<EtatRelaisJarvitel>(http1, HttpMethod.Get, RoutesBoiteJarvitel.JoignablePour(G1), A);
    Exiger(codeEtat0 == HttpStatusCode.OK && etat0 is { Joignable: false, VuLe: null },
        $"les appels refusés ne comptent pas comme signe de vie : pas joignable ({etat0})");
    // Avec la clé, l'appel est admis (il vaut signe de vie) : seul son corps est refusé.
    var corpsIllisibleAvecCle = await Relais(http1, HttpMethod.Post, RoutesBoiteJarvitel.RelaisReponsePour(m1), cle, null, brut: "{pas du json");
    Exiger(corpsIllisible.Code == HttpStatusCode.Unauthorized && corpsIllisibleAvecCle.Code == HttpStatusCode.BadRequest,
        $"la clé est jugée avant le corps : un corps illisible sans clé = 401, avec la clé = 400 ({(int)corpsIllisible.Code}, {(int)corpsIllisibleAvecCle.Code})");

    // --- 3. Le parcours : prise, fil, réponse, lecture (attente longue réveillée) --------------------------------------
    var (codeAvant, avant) = await Agent<ReponseBoiteJarvitel>(http1, HttpMethod.Get, RoutesBoiteJarvitel.ReponsePour(G1, m1, 0), A);
    Exiger(codeAvant == HttpStatusCode.OK && avant is { PasEncore: true, Etat: EtatBoiteJarvitel.Attente, Texte: null },
        $"A lit sa réponse tout de suite (attente=0) : « pas encore », message en attente ({avant?.Etat})");

    var (codePrise, prise) = await Prendre(http1, 5);
    var p1 = prise?.SingleOrDefault();
    Exiger(codePrise == HttpStatusCode.OK && p1 is { Fil: null, Agent: "banc.jarvitela", Greffe: G1, Session: "app-A-1", Prises: 1 }
           && p1.Message == m1 && p1.Echange == e1 && p1.Texte.StartsWith("Bonjour Jarvitel") && p1.Capture is { } c && c.SequenceEqual(pngPetit),
        $"le relais prend le message, capture comprise ({p1?.Capture?.Length} octets), avec l'agent, le greffe et la session de l'échange, sans fil encore");
    var (_, etat1) = await Agent<EtatRelaisJarvitel>(http1, HttpMethod.Get, RoutesBoiteJarvitel.JoignablePour(G1), A);
    Exiger(etat1 is { Joignable: true, VuLe: not null }, $"jumeau : après un appel admis du relais, Jarvitel est joignable ({etat1})");
    var (_, encore) = await Prendre(http1, 0);
    Exiger(encore is { Count: 0 }, $"un message pris ne se reprend pas aussitôt ({encore?.Count} message(s))");

    var filMauvais = await Relais(http1, HttpMethod.Put, RoutesBoiteJarvitel.RelaisFilPour(e1), cle, new FilDuRelais("conversation-12"));
    var filPose = await Relais(http1, HttpMethod.Put, RoutesBoiteJarvitel.RelaisFilPour(e1), cle, new FilDuRelais("conv-101"));
    var filMeme = await Relais(http1, HttpMethod.Put, RoutesBoiteJarvitel.RelaisFilPour(e1), cle, new FilDuRelais("conv-101"));
    var filAutre = await Relais(http1, HttpMethod.Put, RoutesBoiteJarvitel.RelaisFilPour(e1), cle, new FilDuRelais("conv-102"));
    var filInconnu = await Relais(http1, HttpMethod.Put, RoutesBoiteJarvitel.RelaisFilPour(e1 + 1000), cle, new FilDuRelais("conv-103"));
    Exiger(filMauvais.Code == HttpStatusCode.BadRequest && filPose.Code == HttpStatusCode.NoContent && filMeme.Code == HttpStatusCode.NoContent
           && filAutre.Code == HttpStatusCode.Conflict && filInconnu.Code == HttpStatusCode.NotFound,
        $"le fil : illisible 400, posé 204, le même encore 204, un autre 409, échange inconnu 404 ({(int)filMauvais.Code}, {(int)filPose.Code}, {(int)filMeme.Code}, {(int)filAutre.Code}, {(int)filInconnu.Code})");

    // L'agent attend (10 s au plus) ; le relais répond une demi-seconde après : l'attente se termine aussitôt.
    var chrono = Stopwatch.StartNew();
    var lecture = Agent<ReponseBoiteJarvitel>(http1, HttpMethod.Get, RoutesBoiteJarvitel.ReponsePour(G1, m1, 10), A);
    await Task.Delay(500);
    var reponseTexte = "[RIG]\nMenu Commandes web, tuile « À traiter ».\n[/RIG]\nJARVITEL_NATURE: question\nJARVITEL_POURQUOI: il cherche un écran.";
    var poste = await Relais(http1, HttpMethod.Post, RoutesBoiteJarvitel.RelaisReponsePour(m1), cle, new ReponseDuRelais(reponseTexte));
    var postee = chrono.Elapsed;
    var (codeLu, lu) = await lecture;
    var delaiLecture = chrono.Elapsed - postee;
    Exiger(poste.Code == HttpStatusCode.NoContent, $"le relais poste la réponse : 204 ({(int)poste.Code})");
    Exiger(codeLu == HttpStatusCode.OK && lu is { PasEncore: false, Etat: EtatBoiteJarvitel.Repondu, Fil: "conv-101" } && lu.Texte == reponseTexte
           && lu.Echange == e1 && lu.RepondueLe is not null,
        $"A lit la réponse, mot pour mot, avec le fil Autowin de l'échange ({lu?.Fil}, {lu?.Texte?.Length} signes)");
    Exiger(delaiLecture < TimeSpan.FromSeconds(1.5) && postee < TimeSpan.FromSeconds(5),
        $"l'attente longue de A se termine dès la réponse postée ({delaiLecture.TotalMilliseconds:0} ms après), sans attendre ses 10 s");
    var double_ = await Relais(http1, HttpMethod.Post, RoutesBoiteJarvitel.RelaisReponsePour(m1), cle, new ReponseDuRelais("encore"));
    var inconnu = await Relais(http1, HttpMethod.Post, RoutesBoiteJarvitel.RelaisReponsePour(m1 + 1000), cle, new ReponseDuRelais("perdu"));
    var vide = await Relais(http1, HttpMethod.Post, RoutesBoiteJarvitel.RelaisReponsePour(m1), cle, new ReponseDuRelais("  "));
    Exiger(double_.Code == HttpStatusCode.Conflict && inconnu.Code == HttpStatusCode.NotFound && vide.Code == HttpStatusCode.BadRequest,
        $"une seconde réponse au même message 409, un message inconnu 404, une réponse vide 400 ({(int)double_.Code}, {(int)inconnu.Code}, {(int)vide.Code})");
    var idReponse = (long)(await Valeur("SELECT Id FROM soc.MessageJarvitel WHERE RepondA = @m AND Sens = 'jarvitel' AND Etat = 'lu' AND FiniLe IS NOT NULL;", ("@m", m1)))!;
    var aLaReponse = await Relais(http1, HttpMethod.Post, RoutesBoiteJarvitel.RelaisReponsePour(idReponse), cle, new ReponseDuRelais("réponse à une réponse"));
    Exiger(aLaReponse.Code == HttpStatusCode.NotFound, $"la réponse est en base, lue par A ; on ne répond pas à une réponse de Jarvitel (404 ; {(int)aLaReponse.Code})");

    // L'attente longue sans réponse : elle dure, puis « pas encore ». Bornée à 25 s.
    var (codeD2, d2) = await Agent<DepotJarvitelRecu>(http1, HttpMethod.Post, RoutesBoiteJarvitel.MessagesPour(G1), A,
        new DepotJarvitel(e1, "app-A-1", "Et les commandes en attente ?"));
    chrono.Restart();
    var (_, pasEncore) = await Agent<ReponseBoiteJarvitel>(http1, HttpMethod.Get, RoutesBoiteJarvitel.ReponsePour(G1, d2!.Message, 2), A);
    var dureeLecture = chrono.Elapsed;
    Exiger(codeD2 == HttpStatusCode.OK && d2.Echange == e1 && d2.Joignable && pasEncore is { PasEncore: true } && dureeLecture >= TimeSpan.FromSeconds(1.8) && dureeLecture < TimeSpan.FromSeconds(6),
        $"A dépose un 2e message dans son échange (joignable) ; sans réponse, sa lecture attend 2 s puis dit « pas encore » ({dureeLecture.TotalSeconds:0.0} s)");
    var (code26, _) = await Agent<ReponseBoiteJarvitel>(http1, HttpMethod.Get, RoutesBoiteJarvitel.ReponsePour(G1, m1, 26), A);
    chrono.Restart();
    var (code25, deja) = await Agent<ReponseBoiteJarvitel>(http1, HttpMethod.Get, RoutesBoiteJarvitel.ReponsePour(G1, m1, 25), A);
    Exiger(code26 == HttpStatusCode.BadRequest && code25 == HttpStatusCode.OK && deja is { PasEncore: false } && chrono.Elapsed < TimeSpan.FromSeconds(3),
        $"attente de 26 s refusée (400) ; jumeau 25 s acceptée, et une réponse déjà là revient sans attendre ({(int)code26}, {(int)code25})");

    // --- 4. Un autre agent, un autre greffe, une autre session ----------------------------------------------------------
    var (bLit, _) = await Agent<ReponseBoiteJarvitel>(http1, HttpMethod.Get, RoutesBoiteJarvitel.ReponsePour(G1, m1, 0), B);
    var (bDepose, _) = await Agent<DepotJarvitelRecu>(http1, HttpMethod.Post, RoutesBoiteJarvitel.MessagesPour(G1), B, new DepotJarvitel(e1, "app-A-1", "je lis l'échange de A"));
    var (bSien, depotB) = await Agent<DepotJarvitelRecu>(http1, HttpMethod.Post, RoutesBoiteJarvitel.MessagesPour(G1), B, new DepotJarvitel(null, "app-B-1", "Bonjour, ici B."));
    var (bLitSien, lectureB) = await Agent<ReponseBoiteJarvitel>(http1, HttpMethod.Get, RoutesBoiteJarvitel.ReponsePour(G1, depotB?.Message ?? 0, 0), B);
    Exiger(bLit == HttpStatusCode.NotFound && bDepose == HttpStatusCode.NotFound,
        $"B, admis dans le même greffe, ne lit pas la réponse de A ni ne dépose dans son échange : 404, comme un numéro inconnu ({(int)bLit}, {(int)bDepose})");
    Exiger(bSien == HttpStatusCode.OK && depotB!.Echange != e1 && bLitSien == HttpStatusCode.OK && lectureB is { PasEncore: true },
        $"jumeau : B ouvre son propre échange et y lit ({(int)bSien}, échange {depotB?.Echange}, {(int)bLitSien})");
    var (aAilleurs, _) = await Agent<ReponseBoiteJarvitel>(http1, HttpMethod.Get, RoutesBoiteJarvitel.ReponsePour(G2, m1, 0), A);
    var (aDeposeAilleurs, _) = await Agent<DepotJarvitelRecu>(http1, HttpMethod.Post, RoutesBoiteJarvitel.MessagesPour(G2), A, new DepotJarvitel(e1, "app-A-1", "depuis 9002"));
    var (bHors, _) = await Agent<DepotJarvitelRecu>(http1, HttpMethod.Post, RoutesBoiteJarvitel.MessagesPour(G2), B, new DepotJarvitel(null, "app-B-1", "B à 9002"));
    Exiger(aAilleurs == HttpStatusCode.NotFound && aDeposeAilleurs == HttpStatusCode.NotFound,
        $"A depuis le greffe {G2} ne voit pas son échange du greffe {G1} : 404 ({(int)aAilleurs}, {(int)aDeposeAilleurs})");
    Exiger(bHors == HttpStatusCode.Forbidden, $"B, non déclaré à {G2}, ne dépose pas au nom de ce greffe : 403 ({(int)bHors})");
    using (var anonyme = new HttpClient(new SocketsHttpHandler { UseProxy = false }) { BaseAddress = http1.BaseAddress })
    {
        using var rep = await anonyme.PostAsJsonAsync(RoutesBoiteJarvitel.MessagesPour(G1).TrimStart('/'), new DepotJarvitel(null, "app-X", "anonyme"), json);
        using var reqCle = new HttpRequestMessage(HttpMethod.Get, RoutesBoiteJarvitel.ReponsePour(G1, m1, 0).TrimStart('/'));
        reqCle.Headers.Add(RoutesBoiteJarvitel.EnTeteCle, cle);
        using var repCle = await anonyme.SendAsync(reqCle);
        Exiger(rep.StatusCode == HttpStatusCode.Unauthorized && repCle.StatusCode == HttpStatusCode.Unauthorized,
            $"sans session d'agent : 401, et la clé du relais n'ouvre pas les routes de l'agent ({(int)rep.StatusCode}, {(int)repCle.StatusCode})");
    }
    var (autreSession, _) = await Agent<DepotJarvitelRecu>(http1, HttpMethod.Post, RoutesBoiteJarvitel.MessagesPour(G1), A, new DepotJarvitel(e1, "app-A-2", "autre fenêtre"));
    Exiger(autreSession == HttpStatusCode.Conflict, $"A depuis une autre session de l'application ne dépose pas dans un échange qu'elle n'a pas ouvert : 409 ({(int)autreSession})");

    // --- 5. Ce que le dépôt refuse, et ses jumeaux ----------------------------------------------------------------------
    var textePlein = new string('x', RoutesBoiteJarvitel.TexteAuPlus);
    var refus = new (string Quoi, DepotJarvitel Depot, HttpStatusCode Attendu)[]
    {
        ("texte vide", new DepotJarvitel(null, "app-A-3", "   "), HttpStatusCode.BadRequest),
        ($"texte de {RoutesBoiteJarvitel.TexteAuPlus + 1} signes", new DepotJarvitel(null, "app-A-3", textePlein + "x"), HttpStatusCode.BadRequest),
        ("session vide", new DepotJarvitel(null, "", "bonjour"), HttpStatusCode.BadRequest),
        ("session avec un espace", new DepotJarvitel(null, "app A", "bonjour"), HttpStatusCode.BadRequest),
        ($"session de {RoutesBoiteJarvitel.SessionAuPlus + 1} signes", new DepotJarvitel(null, new string('s', RoutesBoiteJarvitel.SessionAuPlus + 1), "bonjour"), HttpStatusCode.BadRequest),
        ("capture qui n'est pas un PNG", new DepotJarvitel(null, "app-A-3", "bonjour", Encoding.ASCII.GetBytes("GIF89a, pas un png")), HttpStatusCode.BadRequest),
        ($"capture PNG de {RoutesBoiteJarvitel.CaptureAuPlus + 1} octets", new DepotJarvitel(null, "app-A-3", "bonjour", Png(RoutesBoiteJarvitel.CaptureAuPlus + 1)), HttpStatusCode.RequestEntityTooLarge),
    };
    var messagesAvant = (int)(await Valeur("SELECT COUNT(*) FROM soc.MessageJarvitel;"))!;
    foreach (var (quoi, depot, attendu) in refus)
    {
        var (code, _) = await Agent<DepotJarvitelRecu>(http1, HttpMethod.Post, RoutesBoiteJarvitel.MessagesPour(G1), A, depot);
        Exiger(code == attendu, $"dépôt refusé, {quoi} : {(int)attendu} ({(int)code})");
    }
    var messagesApres = (int)(await Valeur("SELECT COUNT(*) FROM soc.MessageJarvitel;"))!;
    Exiger(messagesApres == messagesAvant, $"aucun dépôt refusé n'entre en base ({messagesApres - messagesAvant} ligne(s))");
    var sessionPleine = new string('s', RoutesBoiteJarvitel.SessionAuPlus - 6) + "._:-A9";
    var (codeGros, gros) = await Agent<DepotJarvitelRecu>(http1, HttpMethod.Post, RoutesBoiteJarvitel.MessagesPour(G1), A,
        new DepotJarvitel(null, sessionPleine, "capture au plus juste", Png(RoutesBoiteJarvitel.CaptureAuPlus)));
    var (codePlein, plein) = await Agent<DepotJarvitelRecu>(http1, HttpMethod.Post, RoutesBoiteJarvitel.MessagesPour(G1), A,
        new DepotJarvitel(gros?.Echange, sessionPleine, textePlein));
    Exiger(codeGros == HttpStatusCode.OK && codePlein == HttpStatusCode.OK && plein?.Echange == gros?.Echange,
        $"jumeaux : capture PNG de {RoutesBoiteJarvitel.CaptureAuPlus} octets, texte de {RoutesBoiteJarvitel.TexteAuPlus} signes, session de {sessionPleine.Length} signes « ._:- » : acceptés ({(int)codeGros}, {(int)codePlein})");

    // --- 6. Un seul message en cours par échange ; le relais mort ----------------------------------------------------
    // En attente : d2 (échange de A, 2e message), le message de B, puis « gros » et « plein » (même échange, dans cet ordre).
    var (_, lot) = await Prendre(http1, 0);
    var ids = lot?.Select(x => x.Message).ToList() ?? [];
    Exiger(ids.SequenceEqual([d2.Message, depotB!.Message, gros!.Message]) && lot![2].Capture?.Length == RoutesBoiteJarvitel.CaptureAuPlus,
        $"le relais prend le plus ancien en attente de chaque échange : 3 messages, pas le 2e de l'échange de « gros » ({string.Join(", ", ids)})");
    foreach (var id in ids) await Relais(http1, HttpMethod.Post, RoutesBoiteJarvitel.RelaisReponsePour(id), cle, new ReponseDuRelais($"réponse à {id}"));
    var (_, suite) = await Prendre(http1, 0);
    Exiger(suite is [{ Prises: 1 } suivant] && suivant.Message == plein!.Message,
        $"jumeau : « gros » répondu, son échange donne le message suivant ({string.Join(", ", suite?.Select(x => x.Message) ?? [])})");
    // Le relais qui l'a pris s'est tu. 14 min après la prise : il le garde ; 15 min passées : il redevient à prendre.
    async Task Reculer(int minutes) => await Executer(commune.Connexion,
        "UPDATE soc.MessageJarvitel SET PrisLe = DATEADD(minute, -@n, SYSUTCDATETIME()) WHERE Id = @m;", ("@n", minutes), ("@m", plein!.Message));
    await Reculer(14);
    var (_, a14) = await Prendre(http1, 0);
    await Reculer(16);
    var (_, a16) = await Prendre(http1, 0);
    Exiger(a14 is { Count: 0 }, $"pris il y a 14 min sans réponse : le relais le garde encore ({a14?.Count} message(s) rendu(s))");
    Exiger(a16 is [{ Prises: 2 } repris] && repris.Message == plein!.Message && repris.Texte == textePlein,
        $"pris il y a 16 min sans réponse : il redevient à prendre, entier (prise n° {a16?.FirstOrDefault()?.Prises})");
    await Relais(http1, HttpMethod.Post, RoutesBoiteJarvitel.RelaisReponsePour(plein!.Message), cle, new ReponseDuRelais("réponse au long message"));

    // Le relais en attente longue est réveillé par un dépôt.
    chrono.Restart();
    var attentePrise = Prendre(http1, 10);
    await Task.Delay(500);
    var (_, d3) = await Agent<DepotJarvitelRecu>(http1, HttpMethod.Post, RoutesBoiteJarvitel.MessagesPour(G1), B, new DepotJarvitel(depotB.Echange, "app-B-1", "Encore moi."));
    var (_, reveille) = await attentePrise;
    Exiger(reveille is [var r3] && r3.Message == d3!.Message && chrono.Elapsed < TimeSpan.FromSeconds(3),
        $"le relais qui attend (10 s au plus) reçoit le dépôt dès qu'il arrive ({chrono.Elapsed.TotalMilliseconds:0} ms)");

    // --- 7. Joignable : relais vu il y a moins de 60 s ------------------------------------------------------------------
    var vie = await Relais(http1, HttpMethod.Post, RoutesBoiteJarvitel.RelaisVie, cle, null);
    horloge.Decalage = TimeSpan.FromSeconds(59);
    var (_, a59) = await Agent<EtatRelaisJarvitel>(http1, HttpMethod.Get, RoutesBoiteJarvitel.JoignablePour(G1), B);
    horloge.Decalage = TimeSpan.FromSeconds(61);
    var (_, a61) = await Agent<EtatRelaisJarvitel>(http1, HttpMethod.Get, RoutesBoiteJarvitel.JoignablePour(G1), B);
    horloge.Decalage = TimeSpan.Zero;
    Exiger(vie.Code == HttpStatusCode.NoContent && a59 is { Joignable: true } && a61 is { Joignable: false, VuLe: not null },
        $"signe de vie (204) : joignable 59 s après, plus 61 s après ({a59?.Joignable}, {a61?.Joignable})");

    // --- 8. Un serveur neuf sur la même base ---------------------------------------------------------------------------
    // d3 (B) attend une réponse, pris par le relais de S1 ; A a un message déposé non pris : le dernier, d4.
    var (_, d4) = await Agent<DepotJarvitelRecu>(http1, HttpMethod.Post, RoutesBoiteJarvitel.MessagesPour(G1), A, new DepotJarvitel(e1, "app-A-1", "Message laissé avant l'arrêt."));
    await Arreter(s1);
    var (s2, http2) = await DemarrerAsync(cle);
    var (_, etatNeuf) = await Agent<EtatRelaisJarvitel>(http2, HttpMethod.Get, RoutesBoiteJarvitel.JoignablePour(G1), A);
    var (codeRelu, relu) = await Agent<ReponseBoiteJarvitel>(http2, HttpMethod.Get, RoutesBoiteJarvitel.ReponsePour(G1, m1, 0), A);
    Exiger(codeRelu == HttpStatusCode.OK && relu is { Fil: "conv-101", Etat: EtatBoiteJarvitel.Repondu } && relu.Texte == reponseTexte && relu.Echange == e1,
        $"le serveur neuf relit l'échange de A : la réponse, son fil, mot pour mot ({relu?.Fil})");
    Exiger(etatNeuf is { Joignable: false, VuLe: null }, $"le serveur neuf ne sait rien du relais avant son premier appel : pas joignable ({etatNeuf})");
    var (_, repriseNeuf) = await Prendre(http2, 0);
    Exiger(repriseNeuf is [var r4] && r4.Message == d4!.Message && r4.Fil == "conv-101" && r4.Session == "app-A-1",
        $"le relais, sur le serveur neuf, prend le message laissé avant l'arrêt, avec le fil de son échange ({string.Join(", ", repriseNeuf?.Select(x => x.Message) ?? [])})");
    var (codeD4, depotNeuf) = await Agent<DepotJarvitelRecu>(http2, HttpMethod.Post, RoutesBoiteJarvitel.MessagesPour(G1), A, new DepotJarvitel(e1, "app-A-1", "Toujours là ?"));
    Exiger(codeD4 == HttpStatusCode.OK && depotNeuf is { Echange: var e, Joignable: true } && e == e1,
        $"A continue son échange sur le serveur neuf, relais de nouveau joignable ({(int)codeD4})");
    var (_, lectureD3) = await Agent<ReponseBoiteJarvitel>(http2, HttpMethod.Get, RoutesBoiteJarvitel.ReponsePour(G1, d3!.Message, 0), B);
    Exiger(lectureD3 is { Etat: EtatBoiteJarvitel.Pris, PasEncore: true }, $"le message de B pris avant l'arrêt reste pris, sans réponse ({lectureD3?.Etat})");
}
finally
{
    foreach (var s in serveurs) { await Arreter(s); await s.DisposeAsync(); }
}

Console.WriteLine();
Console.WriteLine(echecs.Count == 0 ? "VERT : boîte Jarvitel du serveur conforme." : $"ROUGE : {echecs.Count} contrôle(s) en échec.");
return echecs.Count == 0 ? 0 : 1;

// --- Outils ----------------------------------------------------------------------------------------------------------
async Task<(WebApplication App, HttpClient Http)> DemarrerAsync(string? cleDuServeur)
{
    var app = ServeurRig.Construire(["--environment", "Development", "--urls", "http://127.0.0.1:0"], s =>
    {
        s.Logging.SetMinimumLevel(LogLevel.Warning);
        s.Configuration[$"ConnectionStrings:{BaseRig.NomConnexion}"] = commune.Connexion;
        s.Configuration[CatalogueGreffes.CleAuthentification] = authentification.ConnectionString;
        // La cle du poste (variable Jarvitel__CleRelais) ne compte pas : le serveur sans cle n'en a vraiment pas.
        s.Configuration[CleRelaisJarvitel.Reglage] = cleDuServeur ?? "";
        s.Services.AddSingleton<TimeProvider>(horloge);
    });
    await app.StartAsync();
    serveurs.Add(app);
    return (app, new HttpClient(new SocketsHttpHandler { UseProxy = false }) { BaseAddress = new Uri(app.Urls.First()), Timeout = TimeSpan.FromSeconds(60) });
}

async Task<(HttpStatusCode Code, T? Corps)> Agent<T>(HttpClient http, HttpMethod verbe, string adresse, string compte, object? corps = null)
{
    using var req = new HttpRequestMessage(verbe, adresse.TrimStart('/'));
    req.Headers.Add(RoutesIdentite.EnTeteCompte, compte);
    if (corps is not null) req.Content = JsonContent.Create(corps, corps.GetType(), options: json);
    using var rep = await http.SendAsync(req);
    var texte = await rep.Content.ReadAsStringAsync();
    return (rep.StatusCode, rep.IsSuccessStatusCode && texte.Length > 0 ? JsonSerializer.Deserialize<T>(texte, json) : default);
}

async Task<(HttpStatusCode Code, string Texte)> Relais(HttpClient http, HttpMethod verbe, string adresse, string? cleDuRelais, object? corps,
                                                     string? brut = null, string? compte = null)
{
    using var req = new HttpRequestMessage(verbe, adresse.TrimStart('/'));
    if (cleDuRelais is not null) req.Headers.Add(RoutesBoiteJarvitel.EnTeteCle, cleDuRelais);
    if (compte is not null) req.Headers.Add(RoutesIdentite.EnTeteCompte, compte);
    if (brut is not null) req.Content = new StringContent(brut, Encoding.UTF8, "application/json");
    else if (corps is not null) req.Content = JsonContent.Create(corps, corps.GetType(), options: json);
    using var rep = await http.SendAsync(req);
    return (rep.StatusCode, await rep.Content.ReadAsStringAsync());
}

async Task<(HttpStatusCode Code, List<MessagePourRelais>? Pris)> Prendre(HttpClient http, int attente)
{
    var (code, texte) = await Relais(http, HttpMethod.Get, RoutesBoiteJarvitel.RelaisMessagesPour(attente), cle, null);
    return (code, code == HttpStatusCode.OK ? JsonSerializer.Deserialize<List<MessagePourRelais>>(texte, json) : null);
}

// Les quatre routes du relais, avec un corps recevable : seule la cle decide.
static (HttpMethod, string, object?)[] RoutesDuRelais(long echange, long message) =>
[
    (HttpMethod.Get, RoutesBoiteJarvitel.RelaisMessagesPour(0), null),
    (HttpMethod.Put, RoutesBoiteJarvitel.RelaisFilPour(echange), new FilDuRelais("conv-999")),
    (HttpMethod.Post, RoutesBoiteJarvitel.RelaisReponsePour(message), new ReponseDuRelais("réponse sans clé")),
    (HttpMethod.Post, RoutesBoiteJarvitel.RelaisVie, null),
];

// Un « PNG » de la taille voulue : la signature, puis des octets au hasard (le serveur ne juge que la signature et la taille).
static byte[] Png(int taille)
{
    var octets = RandomNumberGenerator.GetBytes(taille);
    RoutesBoiteJarvitel.SignaturePng.CopyTo(octets);
    return octets;
}

/// <summary>L'heure du serveur, decalable par le banc (« joignable » : 59 s, 61 s) ; le reste du temps, l'heure vraie.</summary>
internal sealed class HorlogeDuBanc : TimeProvider
{
    public TimeSpan Decalage { get; set; }
    public override DateTimeOffset GetUtcNow() => base.GetUtcNow() + Decalage;
}
