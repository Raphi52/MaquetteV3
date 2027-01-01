using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;
using ParcoursCompletCheck;
using RigV3.Bancs;
using RigV3.Base;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;
using RigV3Desktop.Pont;
using RigV3Desktop.Pont.EcransGeneres;

// Banc du PARCOURS COMPLET du RIG v3 (28/11/2026, conv-2206) : LE thermometre de « RIG v3 complet, mesure, pas declare ».
//
// Il ouvre CHAQUE ecran des operations du menu (Pont/MenuAccueil.cs) et chaque ecran hors operation, un par un, par le
// PONT de l'application (le code que la fenetre appelle) contre le vrai serveur en memoire, et note pour chacune :
//   - FORME    : la forme du descripteur (Pont/EcransGeneres/, FormeEcran) d'un ecran genere ; « fait main » et son
//                composant (web/src/plan/Aiguillage.tsx) ; « a venir » (EcranNonMaquette) sinon ;
//   - DONNEES  : « base » quand le pont rend des lignes lues dans la base du greffe ; sinon l'exemple et sa cause, mesuree
//                (aucun lecteur au serveur, erreur du serveur et son motif, pont qui n'appelle pas le serveur) ;
//   - GESTE    : un geste JOUE par le pont (fait, et trace au journal des gestes) puis RELU par le pont : les lignes de
//                l'ecran ont change, ou la fiche / le controle SQL que son jeu declare se relit. Le CONTENU exact de chaque
//                geste est prouve par EcransGeneresBaseCheck, qui joue tous les blocs dans SON ordre (alphabetique) : ici,
//                dans l'ordre du menu, les lignes attendues d'un bloc (qui portent les gestes des fichiers joues avant lui)
//                ne se comparent pas mot pour mot. Une forme sans geste d'ecriture (Consultation, Etat, Document sans geste
//                nomme) prouve sa recherche (bloc 1 de son .recherches) ou la lecture d'une fiche.
// Une ligne n'est VERTE qu'avec « base + geste prouve » ; le banc est ROUGE tant qu'une ligne ne l'est pas.
//
// LES DONNEES DU BANC : celles des jeux de tests/EcransGeneresBaseCheck/Jeux (un .sql par procedure, ses .attendu,
// .gestes, .recherches). Le banc ne les recopie pas : il lance EcransGeneresBaseCheck en mode RIGV3_BANC_GARDER, qui cree
// ses bases jetables, y joue tous les jeux (sections 0 a 3c de son Program.cs), PAS encore les gestes, puis attend ; ce banc
// sert ces bases par son propre serveur en memoire, joue SON parcours, et rend les bases en effacant le fichier de garde.
// Chaque procedure a donc son etat « jeux charges, aucun geste joue » ; le PREMIER bloc « resultat: fait » de son .gestes
// y est rejoue par le pont (les refus qui le precedent n'ecrivent rien). Les gestes se jouent dans l'ordre du menu.
//
// LES ECRANS FAITS MAIN (web/src/ecrans/Ecran*.tsx) : leurs donnees se mesurent seules -- toute methode publique de leur
// pont qui lit (premier parametre ClientServeur, puis le code du greffe ; les autres parametres recoivent une valeur vide :
// criteres par defaut, aucune affaire) est appelee, la session de l'application ouverte sur le greffe des jeux
// (SessionAgent.PreparerAsync), et son « Mode » dit d'ou viennent les lignes (« serveur » = la base). Elles sont lues au nom
// d'un agent qui a TOUTES les fonctions du greffe (et Amitel) : les droits sont prouves par leurs bancs (SocleDroitsCheck),
// ici on mesure d'ou viennent les lignes. Une erreur du serveur est rendue avec l'exception qu'il a levee. Leur GESTE, lui, ne se devine pas : il se prouve par une
// SONDE, un fichier par ecran dans tests/ParcoursCompletCheck/Sondes/ (ISondeEcran, mode d'emploi dans Sondes/Sonde.cs),
// trouvee par reflexion -- aucune ligne d'ici a toucher. Sans sonde, la ligne est rouge « geste non prouve ».
//
// RENDRE UNE LIGNE VERTE (lots du plan) :
//   - ecran genere : un lecteur et un ecrivain au serveur (Serveur/Socle/EcransGeneres/, mode d'emploi en tete de
//     LecteurEcran.cs et EcrivainEcran.cs), ses jeux .sql / .attendu / .gestes (un bloc « fait » au moins, qui declare ce
//     qu'il relit) dans tests/EcransGeneresBaseCheck/Jeux ;
//   - ecran fait main : sa lecture au serveur (Serveur/Socle/EcransMain/, sur le modele du lot 17) et sa sonde.
//
// LES PARCOURS (lot 29 du plan-0b5d53ce) : une ligne de plus par enchainement de blocs d'un jeu, que le premier geste d'un ecran ne
// montre pas (une reclamation puis sa reponse, un transfert valide ou refuse en rouge, une societe a dirigeant personne morale). Une etape « fait »
// est jouee puis relue : tous ses controles SQL et sa fiche doivent passer. Une etape « refuse » doit etre refusee en rouge, champ par
// champ, sans rien ecrire. LIMITE : les valeurs chiffrees d'un bloc (numeros de dossier, d'arrivee, de facture, montants) viennent de la
// sequence ENTIERE du banc ; un parcours qui ne la rejoue pas les voit differer. Ces lignes restent ROUGES, l'ecart est ecrit dans la
// ligne, et le contenu exact reste prouve par EcransGeneresBaseCheck.
//
// LANCER : .\tests.ps1 Parcours (le tableau est ecrit a cote de l'exe, parcours-complet.md, et dans RIGV3_PARCOURS_TABLEAU
// si elle est posee). RIGV3_PARCOURS = « PROC_MJUD,PROC_MPC » ou « Surveiller.cs » : seules ces lignes (codes, ou fichier de
// pont) decident du code de sortie -- un lot prouve SES lignes ; toutes restent mesurees et affichees.
// Il lui faut le SQL Server de developpement : « docker compose up -d » a la racine du depot.

Console.OutputEncoding = Encoding.UTF8;
var racine = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../"));
var jour = DateTime.Today;
var dossierJeux = Path.Combine(racine, "tests", "EcransGeneresBaseCheck", "Jeux");
var filtre = (Environment.GetEnvironmentVariable("RIGV3_PARCOURS") ?? "")
    .Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
// LA PARTIE « IMMAT » (lot 29, 07/12/2026). Le banc lance CE programme une seconde fois pour PROC_IMMAT seul, sur une base dont le banc
// de jeux a joue TOUT ce qui precede PROC_IMMAT (RIGV3_BANC_GARDER_AVANT) : ses numeros de dossier, d'arrivee et de facture, et ses montants,
// viennent de cette sequence. Dans le menu, la base n'a joue que le premier bloc de chaque ecran : ces chiffres n'y sont pas ceux du banc.
// Le banc principal range les lignes de cette partie dans son tableau ; la partie ecrit les siennes dans RIGV3_PARCOURS_LIGNES.
var partieImmat = Environment.GetEnvironmentVariable("RIGV3_PARCOURS_PARTIE") == "immat";
var fichierLignesImmat = Environment.GetEnvironmentVariable("RIGV3_PARCOURS_LIGNES");
const string ProcedureImmat = "PROC_IMMAT";

// ============================================================ 1. LES BASES DES JEUX (EcransGeneresBaseCheck, mode garde)

var projetJeux = Path.Combine(racine, "tests", "EcransGeneresBaseCheck", "EcransGeneresBaseCheck.csproj");
// Le meme dossier que tests.ps1 (cinq niveaux sous la racine : le banc y relit ses jeux par « ../../../../../ »).
var sortieJeux = Path.Combine(racine, "tests", "EcransGeneresBaseCheck", "binverif", "Debug", "net10.0-windows") + Path.DirectorySeparatorChar;
Console.WriteLine("Construction de EcransGeneresBaseCheck (les jeux des ecrans generes)...");
var (codeConstruction, sortieConstruction) = await Executer("dotnet", ["build", projetJeux, "--nologo", "-v:q", $"-p:OutputPath={sortieJeux}"]);
if (codeConstruction != 0)
{
    Console.WriteLine(sortieConstruction);
    Console.WriteLine("ECHEC : EcransGeneresBaseCheck ne se construit pas : le parcours n'a pas de donnees.");
    return 2;
}

var garde = Path.Combine(Path.GetTempPath(), $"rigv3-parcours-{Guid.NewGuid():N}.txt");
var infoJeux = new ProcessStartInfo(Path.Combine(sortieJeux, "EcransGeneresBaseCheck.exe"))
{
    RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true,
};
infoJeux.Environment["RIGV3_BANC_GARDER"] = garde;
// La partie « immat » garde la base AVANT les gestes de PROC_IMMAT (voir plus haut) ; le banc principal garde la sienne apres ses jeux.
if (partieImmat) infoJeux.Environment["RIGV3_BANC_GARDER_AVANT"] = ProcedureImmat;
var journalJeux = new StringBuilder();
using var bancJeux = new Process { StartInfo = infoJeux };
bancJeux.OutputDataReceived += (_, e) => { if (e.Data is not null) lock (journalJeux) journalJeux.AppendLine(e.Data); };
bancJeux.ErrorDataReceived += (_, e) => { if (e.Data is not null) lock (journalJeux) journalJeux.AppendLine(e.Data); };
bancJeux.Start();
bancJeux.BeginOutputReadLine();
bancJeux.BeginErrorReadLine();
Dictionary<string, string>? cles = null;
var limite = DateTime.Now.AddMinutes(20);
while (cles is null && !bancJeux.HasExited && DateTime.Now < limite)
{
    await Task.Delay(500);
    if (!File.Exists(garde)) continue;
    try
    {
        var lu = File.ReadAllLines(garde).Select(l => l.Split('=', 2)).Where(p => p.Length == 2).ToDictionary(p => p[0], p => p[1]);
        if (lu.ContainsKey("agent")) cles = lu;
    }
    catch (IOException) { /* le fichier s'ecrit encore : relu au tour suivant */ }
}
if (cles is null)
{
    if (!bancJeux.HasExited) bancJeux.Kill();
    lock (journalJeux) Console.WriteLine(journalJeux.ToString());
    Console.WriteLine("ECHEC : EcransGeneresBaseCheck n'a pas garde ses bases (sortie ci-dessus) : le parcours n'a pas de donnees.");
    return 2;
}
int echecsAvantGestes;
lock (journalJeux) echecsAvantGestes = Regex.Matches(journalJeux.ToString(), "^ECHEC", RegexOptions.Multiline).Count;
Console.WriteLine($"Bases des jeux gardees : greffe {cles["greffe"]}, base {cles["base"]} ({echecsAvantGestes} echec(s) du banc des jeux avant ses gestes).");

var lignes = new List<LigneParcours>();
try
{
    // ============================================================ 2. LE SERVEUR EN MEMOIRE SUR CES BASES, LE PONT

    var serveurBancs = new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs());
    string Connexion(string nom) => new SqlConnectionStringBuilder(serveurBancs.ConnectionString) { InitialCatalog = nom }.ConnectionString;
    var connexionGreffe = Connexion(cles["base"]);
    var greffe = cles["greffe"];
    var authentification = new SqlConnectionStringBuilder(serveurBancs.ConnectionString);
    authentification.Remove("Data Source");   // le serveur et la base viennent du catalogue de la base commune
    var erreursServeur = new CaptureErreurs();
    await using var app = ServeurRig.Construire(["--environment", "Development"], s =>
    {
        s.WebHost.UseTestServer();
        CoffreMemoireBanc.Inscrire(s.Services);
        s.Logging.ClearProviders();
        s.Logging.AddProvider(erreursServeur);   // la cause d'un 500, rendue dans le tableau
        s.Logging.SetMinimumLevel(LogLevel.Error);
        s.Configuration["ConnectionStrings:RigV3"] = Connexion(cles["commune"]);
        ReglagesInfogreffe.Poser(s.Configuration, greffe);
        s.Configuration[CatalogueGreffes.CleAuthentification] = authentification.ConnectionString;
    });
    await app.StartAsync();

    // Le client du pont, au nom d'un agent (en-tete X-RigV3-Compte, pose par ClientServeur depuis RIGV3_COMPTE).
    var clients = new Dictionary<string, ClientServeur>(StringComparer.OrdinalIgnoreCase);
    ClientServeur ClientDe(string? agent)
    {
        agent ??= cles["agent"];
        if (clients.TryGetValue(agent, out var c)) return c;
        Environment.SetEnvironmentVariable(ClientServeur.VariableCompte, agent);
        try { c = new ClientServeur(new Uri("http://localhost/"), app.GetTestServer().CreateHandler()); }
        finally { Environment.SetEnvironmentVariable(ClientServeur.VariableCompte, null); }
        return clients[agent] = c;
    }
    var client = ClientDe(null);

    async Task<string> Valeur(string sql)
    {
        await using var cn = new SqlConnection(connexionGreffe);
        await cn.OpenAsync();
        await using var cmd = new SqlCommand(sql, cn);
        return Convert.ToString(await cmd.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture) ?? "";
    }
    async Task Sql(string sql)
    {
        await using var cn = new SqlConnection(connexionGreffe);
        await cn.OpenAsync();
        await using var cmd = new SqlCommand(sql, cn);
        cmd.Parameters.AddWithValue("@aujourdhui", jour);
        await cmd.ExecuteNonQueryAsync();
    }
    Task<string> Journal() => Valeur("SELECT COUNT(*) FROM soc.Journal");
    async Task<string> Commune(string sql)
    {
        await using var cn = new SqlConnection(Connexion(cles["commune"]));
        await cn.OpenAsync();
        await using var cmd = new SqlCommand(sql, cn);
        return Convert.ToString(await cmd.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture) ?? "";
    }

    // L'agent qui LIT les ecrans faits main : toutes les fonctions du greffe, Amitel et administrateur (en tete). Dans la base
    // du greffe et dans la base commune (les ecrans sans greffe, comme la supervision, jugent l'agent dans la commune).
    const string Lecteur = "parcours.lecteur";
    const string AgentLecteur = $"""
        IF NOT EXISTS (SELECT 1 FROM soc.Service) INSERT INTO soc.Service (CodeGreffe, Abrege, Nom) VALUES (@greffe, 'PARC', N'Parcours complet');
        IF NOT EXISTS (SELECT 1 FROM soc.Role WHERE Nom = 'PARCOURS') INSERT INTO soc.Role (Nom, Libelle) VALUES ('PARCOURS', 'Banc ParcoursComplet');
        INSERT INTO soc.RoleFonction (Role, Fonction) SELECT 'PARCOURS', Code FROM soc.Fonction
            WHERE Code NOT IN (SELECT Fonction FROM soc.RoleFonction WHERE Role = 'PARCOURS');
        INSERT INTO soc.Compte (CompteWindows, Nom, Prenom, Abrege, Civilite, CodeGreffe, IdService, Desactive, EstAmitel, EstAdministrateur)
        SELECT TOP 1 '{Lecteur}', 'PARCOURS', 'Lecteur', 'PARCLECT', 'M.', @greffe, Id, 0, 1, 1 FROM soc.Service ORDER BY Id;
        INSERT INTO soc.CompteRole (IdCompte, Role) SELECT Id, 'PARCOURS' FROM soc.Compte WHERE CompteWindows = '{Lecteur}';
        """;
    foreach (var baseLecteur in new[] { connexionGreffe, Connexion(cles["commune"]) })
    {
        await using var cn = new SqlConnection(baseLecteur);
        await cn.OpenAsync();
        await using var cmd = new SqlCommand(AgentLecteur, cn);
        cmd.Parameters.AddWithValue("@greffe", greffe);
        await cmd.ExecuteNonQueryAsync();
    }
    var lecteur = ClientDe(Lecteur);
    // La session de la fenetre, ouverte comme au lancement de RIG sur ce greffe : les ponts qui lisent SessionAgent.CodeGreffe
    // (EcranComptes...) voient le greffe des jeux.
    var session = await SessionAgent.PreparerAsync(() => lecteur, [$"greffe={greffe}"], greffe);
    Console.WriteLine($"Session de l'application : greffe {SessionAgent.CodeGreffe ?? "aucun"} ({session}).");

    // ============================================================ 3. CE QUE L'APPLICATION SAIT DE CHAQUE ECRAN

    // Les jeux des ecrans generes, lus une fois (BlocsDuJeu) : ceux d'Apres/, leurs donnees deja posees, et ce que chaque bloc joue a rendu.
    var blocsParJeu = new Dictionary<string, Bloc[]>(StringComparer.Ordinal);
    var blocsApres = new HashSet<Bloc>();
    var donneesApresPosees = new HashSet<string>(StringComparer.Ordinal);
    var rendusParBloc = new Dictionary<Bloc, (bool, string)>();
    var lecteurs = LecteursEcrans.Decouvrir(typeof(ServeurRig).Assembly);
    var ecrivains = EcrivainsEcrans.Decouvrir(typeof(ServeurRig).Assembly);
    var appli = typeof(MenuAccueil).Assembly;
    // Le ou les fichiers de Pont/ qui declarent une classe (une classe « partial » : tous) -- le fichier qu'un lot possede.
    var sources = Directory.GetFiles(Path.Combine(racine, "Pont"), "*.cs", SearchOption.AllDirectories)
        .Select(f => (Chemin: Path.GetRelativePath(racine, f).Replace('\\', '/'), Texte: File.ReadAllText(f))).ToArray();
    string FichiersDe(string classe)
        => sources.Where(x => Regex.IsMatch(x.Texte, $@"\bclass {classe}\b")).Select(x => x.Chemin).ToArray() is { Length: > 0 } f
            ? string.Join(" + ", f) : $"Pont/{classe}.cs (absent)";
    // Le fichier de Pont/EcransGeneres/ qui decrit chaque ecran genere (un domaine = un fichier, Descripteur.cs).
    var domaineDe = appli.GetTypes()
        .Where(t => t is { IsClass: true, IsAbstract: false } && typeof(IDomaineEcrans).IsAssignableFrom(t))
        .SelectMany(t => ((IDomaineEcrans)Activator.CreateInstance(t)!).Ecrans().Select(e => (e.Code, t.Name)))
        .ToDictionary(x => x.Code, x => FichiersDe(x.Name));
    // Le composant React de chaque ecran fait main : le seul aiguillage de l'application (web/src/plan/Aiguillage.tsx).
    var composants = new Dictionary<string, string>(StringComparer.Ordinal);
    var enAttente = new List<string>();
    foreach (var l in File.ReadLines(Path.Combine(racine, "web", "src", "plan", "Aiguillage.tsx")))
    {
        if (Regex.Match(l, @"^\s*case '([A-Z0-9_]+)':") is { Success: true } cas) { enAttente.Add(cas.Groups[1].Value); continue; }
        if (Regex.Match(l, @"return\s+(?:[\w.]+\s*\?\s*)?<(Ecran\w+)") is { Success: true } rendu && enAttente.Count > 0)
        {
            foreach (var code in enAttente) composants[code] = rendu.Groups[1].Value;
            enAttente.Clear();
        }
    }
    var sondes = typeof(ISondeEcran).Assembly.GetTypes()
        .Where(t => t is { IsClass: true, IsAbstract: false } && typeof(ISondeEcran).IsAssignableFrom(t))
        .Select(t => (ISondeEcran)Activator.CreateInstance(t)!)
        .ToDictionary(s => s.Code, StringComparer.Ordinal);
    var contexte = new ContexteSonde(client, greffe, jour, Valeur, Sql, Journal, ClientDe, Commune);
    foreach (var s in sondes.Values.Where(s => s.Jeu is not null)) await Sql(s.Jeu!);

    // ============================================================ 4. LE PARCOURS

    var nullabilite = new NullabilityInfoContext();   // les parametres « string? » d'une lecture d'ecran fait main (LecturesDuPont)
    var parCode = new Dictionary<string, LigneParcours>(StringComparer.Ordinal);
    // Les ecrans des operations du terrain, puis ceux hors operation (le catalogue par gestes est retire le 02/12/2026 : la
    // recherche les ouvre encore). Ceux qui ne font que LIRE passent avant ceux qui ecrivent : les jeux de la base sont ecrits
    // pour cet ordre (PROC_BEN.recherches se relit AVANT les gestes de PROC_BE, qui renomment un beneficiaire ; l'operation
    // « DBE » les range dans l'autre ordre). Un ecran range deux fois n'ajoute qu'un chemin (« Aussi »).
    var aMesurer = MenuAccueil.Moments
        .SelectMany(m => m.Sous.SelectMany(s => s.Entrees.Select(e => (Chemin: $"{m.Titre} › {e.Libelle}", e.Code))))
        .Concat(MenuAccueil.HorsOperations.Select(e => (Chemin: $"Hors opération › {e.Libelle}", e.Code)))
        .OrderBy(x => ecrivains.ParProcedure.ContainsKey(x.Code) ? 1 : 0)
        // La partie « immat » ne mesure que PROC_IMMAT ; le banc principal mesure le reste (PROC_IMMAT vient de la partie, voir plus haut).
        .Where(x => partieImmat ? x.Code == ProcedureImmat : x.Code != ProcedureImmat)
        .ToList();
    // fix-ok: cause mesurée (07/12/2026) -- le premier bloc « fait » de PROC_ARTTVA (« Ajouter L15N25 », taux applicable AUJOURD'HUI) est
    // rejoué par le pont et reste en base ; c'est alors le taux le plus récent des factures : les parcours PROC_IMMAT facturent à 25,5 % au
    // lieu de 20 % (« réclamation puis refus » : 12,44 € au lieu de 11,89 €). Le ménage de ce taux (son bloc « Supprimer ») n'est pas rejoué ici.
    // PROC_ARTTVA est donc mesuré APRÈS les parcours : son taux ne fuit dans aucun montant. Ses attendus ne changent pas.
    var tauxDuJour = aMesurer.Where(x => x.Code == "PROC_ARTTVA").ToList();
    foreach (var (chemin, code) in aMesurer.Where(x => x.Code != "PROC_ARTTVA")) await Mesurer(code, chemin);

    // fix-ok: cause mesurée (lot 29) -- le banc ne jouait qu'UN bloc « fait » par écran généré : PROC_IMMAT n'avait que sa ligne 1/1, aucun
    // enchaînement (réclamation puis réponse, refus d'un transfert) n'était prouvé. Les parcours ci-dessous les ajoutent ; quatre enchaînements
    // restent rouges (voir l'en-tête : la séquence du banc n'est pas rejouée).
    // LES PARCOURS D'UN ECRAN GENERE (lot 29 du plan-0b5d53ce, voir l'en-tete) : ce que son premier geste ne montre pas. Chaque etape
    // repere son bloc du jeu par un morceau de son message attendu (ou de « contient: ») et par son resultat (« fait » ou « refuse »).
    var parcoursGeneres = new (string Code, string Nom, EtapeParcours[] Etapes)[]
    {
        ("PROC_IMMAT", "réclamation puis réponse validée (dossier créé)",
            [new("Réclamation de l'immatriculation de IMMAT11 THETA LOGISTIQUE", false), new($"dossier {jour.Year} B 01103 de IMMAT11 THETA LOGISTIQUE", false)]),
        ("PROC_IMMAT", "réclamation puis refus",
            [new("Réclamation de l'immatriculation de IMMAT11 IOTA TRANSPORTS", false), new("Refus de l'immatriculation de IMMAT11 IOTA TRANSPORTS", false)]),
        ("PROC_IMMAT", "mise en attente",
            [new("Mise en attente de l'immatriculation de IMMAT11 KAPPA RESTAURATION", false)]),
        ("PROC_IMMAT", "refus direct, sans réclamation",
            [new("Refus de l'immatriculation de IMMAT11 LAMBDA REFUSEE", false)]),
        ("PROC_IMMAT", "société dont le seul dirigeant est une personne morale",
            [new("IMMAT12 HOLDING ALPHA", false)]),
        ("PROC_IMMAT", "transfert (B1_T) : greffe d'origine à deux chiffres refusé en rouge",
            [new("Le code greffe « 26 » doit compter quatre chiffres", true)]),
        ("PROC_IMMAT", "transfert (B1_T) : validé, dossier, établissements d'origine et facture",
            [new("demande D2611001014 validée", false)]),
        // Les décisions sur un transfert et l'écran du commerçant (lot 29, 09/12/2026) : la réclamation, le refus facturé (sans l'avis 26-9, comme
        // le refus B1_T D2605400965 de RIG_DEV) et la mise en attente d'une B1_T ; une A1_C saisie ici est envoyée à son écran.
        ("PROC_IMMAT", "transfert (B1_T) : réclamation puis refus facturé",
            [new("Réclamation de l'immatriculation de IMMAT11 TRANSFERT REFUSE", false), new("Refus de l'immatriculation de IMMAT11 TRANSFERT REFUSE", false)]),
        ("PROC_IMMAT", "transfert (B1_T) : mise en attente",
            [new("Mise en attente de l'immatriculation de IMMAT11 TRANSFERT EN ATTENTE", false)]),
        ("PROC_IMMAT", "commerçant (A1_C) saisi ici : envoyé à son écran",
            [new("La demande D2611001007 est l'immatriculation d'un commerçant", true)]),
        // « Immatriculation d'un commerçant » (PROC_IMMATPP, A1_C ; lot 29) : son premier geste, la validation au guichet facturée, est mesuré
        // par la ligne du menu ; ces parcours ne rejouent pas la séquence du banc (leurs contrôles ne lisent aucun numéro qui en dépend).
        ("PROC_IMMATPP", "commerçant (A1_C) : champs en rouge, rien d'écrit",
            [new("La civilité « PM » n'est pas celle d'un commerçant", true)]),
        ("PROC_IMMATPP", "commerçant (A1_C) : par lot, demande de l'INPI sur son seul numéro (micro-entrepreneur, sans facture)",
            [new("demande D2629001002 validée", false)]),
        ("PROC_IMMATPP", "commerçant (A1_C) : réclamation puis réponse validée (frais facturés)",
            [new("Réclamation de l'immatriculation de DURAND Paul", false), new("demande D2629001006 validée", false)]),
        ("PROC_IMMATPP", "commerçant (A1_C) : refus direct facturé",
            [new("Refus de l'immatriculation de MARTIN Lucie", false)]),
        ("PROC_IMMATPP", "commerçant (A1_C) : mise en attente",
            [new("Mise en attente de l'immatriculation de PETIT Jean", false)]),
    };
    // Apres tous les ecrans : leurs ecritures ne changent aucune ligne mesuree avant elles. Les parcours de PROC_IMMAT ne sont pas ici :
    // ils se jouent dans l'ordre de son jeu, sur la base de la partie « immat » (ParcoursImmatDansOrdre).
    foreach (var (parcoursCode, parcoursNom, etapes) in parcoursGeneres.Where(p => !partieImmat && p.Code != ProcedureImmat))
    {
        var generique = parCode.GetValueOrDefault(parcoursCode);
        var d = CatalogueGenere.Descripteur(parcoursCode);
        if (generique is null || d is null)
        {
            lignes.Add(new LigneParcours($"{parcoursCode} › parcours : {parcoursNom}", parcoursCode, "?", "?", false,
                "écran absent du menu : parcours non joué", false, "non mesuré"));
            continue;
        }
        lignes.Add(await ParcoursGenere(d, $"{generique.Chemin} › parcours : {parcoursNom}", etapes));
    }
    // LES MAINS DE JARVITEL, SANS AUTOWIN (lot 4 du plan « Jarvitel agit dans RIG », Sondes/JarvitelMains.cs) : la commande « agir » remise au coeur
    // des mains de l'application comme le serveur la remet, la carte refusee puis confirmee. Apres les ecrans : ses commandes du jour copient 3700001, que la sonde de PROC_COMMANDES_WEB
    // a posee et validee ; et rien de ce qu'elle ecrit ne change une ligne mesuree avant elle.
    if (!partieImmat)
    {
        PreuveSonde mains;
        try { mains = await JarvitelMains.JouerAsync(contexte, cles!["agent"], lecteur); }
        catch (Exception e) { mains = new PreuveSonde(false, false, $"le banc a levé {e.GetType().Name} : {e.Message}"); }
        lignes.Add(new LigneParcours(JarvitelMains.Chemin, JarvitelMains.Code, JarvitelMains.Fichiers, "porte de Jarvitel, sans Autowin",
            mains.Fait, mains.Fait ? "base (les commandes du jour du jeu)" : mains.Detail, mains.Fait && mains.Relu, mains.Detail));
    }
    // La partie « immat » joue les parcours de PROC_IMMAT dans l'ordre de son jeu, sur sa base (voir ParcoursImmatDansOrdre).
    if (partieImmat) lignes.AddRange(await ParcoursImmatDansOrdre(parcoursGeneres.Where(p => p.Code == ProcedureImmat).ToArray()));
    // Le taux du jour (PROC_ARTTVA) n'est mesuré qu'ici, après les parcours qui facturent (cause : voir plus haut).
    foreach (var (chemin, code) in tauxDuJour) await Mesurer(code, chemin);

    async Task Mesurer(string code, string chemin)
    {
        // Un ecran range dans deux groupes du menu (c'est voulu, MenuAccueil.cs) n'est mesure qu'une fois : son geste ecrit.
        if (parCode.TryGetValue(code, out var deja)) { deja.Aussi.Add(chemin); return; }
        LigneParcours ligne;
        try
        {
            var d = CatalogueGenere.Descripteur(code);
            if (d is not null) ligne = await Genere(code, chemin, d);
            else if (composants.TryGetValue(code, out var composant)) ligne = await FaitMain(code, chemin, composant);
            else ligne = new LigneParcours(chemin, code, "web/src/plan/Aiguillage.tsx", "à venir (EcranNonMaquette)",
                false, "aucun écran : ni descripteur (Pont/EcransGeneres/), ni composant dans Aiguillage.tsx", false, "aucun écran");
        }
        catch (Exception e)
        {
            ligne = new LigneParcours(chemin, code, "?", "?", false, $"le banc a levé {e.GetType().Name} : {e.Message}", false, "non mesuré");
        }
        parCode[code] = ligne;
        lignes.Add(ligne);
    }

    // ---- Un ecran genere : ouvert par Pont/EcranGenere.cs, comme EcranGenere.tsx.
    async Task<LigneParcours> Genere(string code, string chemin, DescripteurEcran d)
    {
        var fichier = domaineDe.GetValueOrDefault(code, "Pont/EcransGeneres/?");
        var forme = d.Forme.ToString();
        var (donneesOk, donnees) = await DonneesGenere(code, d);
        var (gesteOk, geste) = await GesteGenere(code, d);
        return new LigneParcours(chemin, code, fichier, forme, donneesOk, donnees, gesteOk, geste);
    }

    // Les donnees d'un ecran genere : ses lignes lues au serveur (« base »), ou l'exemple et sa cause.
    async Task<(bool, string)> DonneesGenere(string code, DescripteurEcran d)
    {
        var vue = await EcranGenere.LignesAsync(client, greffe, code);
        // La procedure est en exemple quand la vue n'est pas « base ». Branchee sans ligne : son titre est dans Vides
        // (Pont/EcranGenere.cs, LignesAsync).
        var enExemple = vue.Mode != "base";
        var lues = vue.Lignes.Length;
        return vue.Mode == "erreur" ? (false, $"erreur du serveur : {vue.Message}")
            : enExemple ? (false, $"exemple : aucun lecteur au serveur pour {code} (Serveur/Socle/EcransGeneres/)")
            : vue.Vides.Contains(d.Titre) ? (true, "base (0 ligne dans les jeux du banc)")
            : (true, $"base ({lues} ligne{(lues > 1 ? "s" : "")})");
    }

    // Le geste d'un ecran genere, joue par le pont (Pont/EcranGenere.cs, GesteAsync) puis relu.
    async Task<(bool, string)> GesteGenere(string ecran, DescripteurEcran d)
    {
        var ecritAttendu = d.Forme is FormeEcran.Fiche or FormeEcran.Saisie or FormeEcran.Referentiel or FormeEcran.Operation
                                   or FormeEcran.File or FormeEcran.Audience || d.Gestes.Length > 0;
        if (!ecrivains.ParProcedure.ContainsKey(d.Code))
        {
            if (ecritAttendu)
                return (false, $"aucun écrivain au serveur : les gestes de l'écran ({Gestes(d)}) répondent « Démonstration »");
            return await LectureSeule(d);
        }
        if (BlocsDuJeu(d.Code).Length == 0) return (false, $"un écrivain, mais aucun jeu {d.Code}.gestes : aucun geste prouvé");
        // Le premier geste fait qui déclare quelque chose à relire ; à défaut le premier geste fait (« Informations générales » de
        // PROC_CLIDIVSTATS n'écrit rien : son jeu relit les gestes suivants).
        var faits = BlocsDuJeu(d.Code).Where(b => b.Resultat == "fait" && b.Geste is not null).ToArray();
        var bloc = faits.FirstOrDefault(b => b.Lignes is not null || b.Fiche is not null || b.Controles.Count > 0 || b.Fichier is not null || b.Ouvre is not null)
                   ?? faits.FirstOrDefault();
        if (bloc is null) return (false, $"{d.Code}.gestes n'a aucun bloc « resultat: fait » : aucun geste écrit n'est prouvé");
        // Déjà joué comme préalable d'un autre écran : le même geste ne se rejoue pas (la facture n'est plus à redemander), sa preuve est celle d'alors.
        if (rendusParBloc.TryGetValue(bloc, out var rendu)) return rendu;
        return await JouerBloc(ecran, d, bloc, enParcours: false);
    }

    // Les blocs d'un ecran genere : Jeux/<code>.gestes, puis Jeux/Apres/<code>.gestes (decision du chef, plan-0b5d53ce, lot 16) : les blocs
    // qu'EcransGeneresBaseCheck joue APRES les autres jeux, parce qu'ils ecrivent une facture ou une demande de plus -- souvent les seuls
    // « fait » d'un ecrivain (lot 15 : chaque geste des articles, des modes de paiement et de « Facturation Expresso » ecrit la demande close
    // de RIG v2). Ils suivent ceux du premier niveau.
    // fix-ok: cause mesurée (lot 18 du plan-9ec7f16d, 26/12/2026) -- onze écrans n'ont de jeu QUE dans Apres/ (RSURV, ISURV, PARAPH...) : le parcours exigeait
    // celui du premier niveau et disait « aucun jeu ». Les deux dossiers se lisent ; un écran sans aucun des deux n'a aucun bloc.
    Bloc[] BlocsDuJeu(string code)
    {
        if (blocsParJeu.TryGetValue(code, out var lus)) return lus;
        var blocs = new List<Bloc>();
        foreach (var jeu in new[] { Path.Combine(dossierJeux, code + ".gestes"), Path.Combine(dossierJeux, "Apres", code + ".gestes") }.Where(File.Exists))
        {
            var duJeu = Blocs.Lire(Blocs.Fichier(jeu, jour));
            if (Path.GetFileName(Path.GetDirectoryName(jeu)) == "Apres") blocsApres.UnionWith(duJeu);
            blocs.AddRange(duJeu);
        }
        return blocsParJeu[code] = [.. blocs];
    }

    // Les données d'un jeu d'Apres/ (Jeux/Apres/<code>.sql), posées juste avant son premier geste, comme EcransGeneresBaseCheck les pose.
    async Task DonneesApres(string code)
    {
        var sql = Path.Combine(dossierJeux, "Apres", code + ".sql");
        if (!donneesApresPosees.Add(code) || !File.Exists(sql)) return;
        await LiensDuJeu.PoserAsync(connexionGreffe, () => Sql(File.ReadAllText(sql)));
    }

    // Les préalables d'un bloc (« prealable: » du jeu) : le bloc fait d'un autre écran dont il lit l'écriture, joué par le pont une seule fois. Rend la cause
    // si l'un ne se fait pas.
    async Task<string?> Prealables(Bloc bloc)
    {
        foreach (var (procedure, repere) in bloc.Prealables)
        {
            var avant = BlocDeEtape(procedure, new EtapeParcours(repere, false));
            if (avant is null) return $"préalable introuvable : aucun bloc fait de {procedure}.gestes ne porte « {repere} »";
            if (rendusParBloc.ContainsKey(avant)) continue;
            var d = CatalogueGenere.Descripteur(procedure)!;
            var rendu = await JouerBloc(procedure, d, avant, enParcours: false);
            if (!rendu.Item1) return $"préalable {procedure} « {repere} » : {rendu.Item2}";
        }
        return null;
    }

    // Un bloc « fait » d'un ecran genere, joue par le pont puis relu. Le premier geste de l'ecran (enParcours: false) se relit comme avant :
    // une de ses verifications suffit. Une etape de parcours (enParcours: true) n'a pas l'ordre du banc, donc ses lignes ne se comparent
    // pas ; mais TOUS ses controles SQL et sa fiche declares doivent passer, et une lecture doit confirmer le geste (lignes changees, ou un
    // controle relu).
    async Task<(bool, string)> JouerBloc(string ecran, DescripteurEcran d, Bloc bloc, bool enParcours)
        => rendusParBloc[bloc] = await JouerBlocNeuf(ecran, d, bloc, enParcours);

    async Task<(bool, string)> JouerBlocNeuf(string ecran, DescripteurEcran d, Bloc bloc, bool enParcours)
    {
        var quoi = $"{bloc.Geste!.Type}{(bloc.Geste.Nom is { } nom ? " « " + nom + " »" : "")}";
        if (await Prealables(bloc) is { } manque) return (false, $"{quoi} : {manque}");
        if (blocsApres.Contains(bloc)) await DonneesApres(d.Code);

        var avant = await Lignes(d.Code);
        var journalAvant = await Journal();
        // Les identifiants du geste portent les dates relatives au jour ({R+0:iso} des délibérés, Blocs.Dates) : le jeu est partagé avec
        // EcransGeneresBaseCheck, qui les lit de la même façon. Sans cela, le pont reçoit « {R+0:iso} » tel quel et refuse la ligne.
        var gesteJoue = Blocs.AuJour(bloc.Geste!, jour);
        // fix-ok: cause mesurée (lot 18 du plan-9ec7f16d, 26/12/2026) -- un écran État envoie avec son geste les lignes de la base qu'il MONTRE
        // (FormeEtat.tsx, viseesDe) ; les blocs d'un État n'en écrivent pas, parce qu'EcransGeneresBaseCheck parle au serveur sans l'écran. Le
        // parcours envoyait donc un geste sans ligne, que le pont prend pour une ligne d'exemple (« démonstration ») : il envoie ce que l'écran envoie.
        // Les lignes que les saisies du geste trouvent, quand l'écran cherche avec elles (« Créances intégrées d'une PC ») ; « {LIGNE n} » désigne la n-ième,
        // comme dans EcransGeneresBaseCheck : un identifiant connu seulement au banc.
        // Une File, elle, n'offre ses gestes que sur une ligne cochée (FormeFile.tsx, BarreSelection) : pour un geste qui porte sur toute la recherche
        // (« Passer les factures non soldées à » d'une PC), l'agent en coche une, la première.
        var surLigne = gesteJoue.Ids.Any(i => i.StartsWith("{LIGNE ", StringComparison.Ordinal));
        var ajout = d.GesteAjout is not null && d.GesteAjout == gesteJoue.Nom;
        if (surLigne || (d.Forme is FormeEcran.Etat or FormeEcran.File && gesteJoue.Ids.Length == 0 && !ajout))
        {
            var montrees = gesteJoue.Valeurs.Count > 0 && lecteurs.ParProcedure.GetValueOrDefault(d.Code) is IRechercheEcran
                ? (await EcranGenere.LignesAsync(client, greffe, d.Code, new RechercheEcran(null, gesteJoue.Valeurs))).Lignes.Select(l => l.Id).ToArray()
                : [.. avant.Select(l => l.Id)];
            string Designee(string id) => Regex.Match(id, @"^\{LIGNE (\d+)\}$") is { Success: true } m && int.Parse(m.Groups[1].Value) is var n && n >= 1 && n <= montrees.Length
                ? montrees[n - 1] ?? id : id;
            gesteJoue = gesteJoue with { Ids = surLigne ? [.. gesteJoue.Ids.Select(Designee)] : [.. montrees.OfType<string>().Take(d.Forme is FormeEcran.File ? 1 : int.MaxValue)] };
        }
        // Le geste qui ajoute à une File sans ligne cochée part en « Ajouter » (FormeFile.tsx, ajouter) ; son jeu l'écrit en « Agir », que l'écrivain prend aussi.
        if (ajout && gesteJoue.Ids.Length == 0) gesteJoue = gesteJoue with { Type = TypeGeste.Ajouter };
        erreursServeur.Derniere = null;
        var r = await EcranGenere.GesteAsync(ClientDe(bloc.Agent), greffe, ecran, d.Titre, gesteJoue);
        // Un 500 se rend avec l'exception du serveur, comme pour les écrans faits main (lot 26 du plan-78e3a1ea : sans elle, l'erreur
        // de PROC_SURVIP restait « non localisée »).
        if (!r.Fait) return (false, $"{quoi} joué par le pont : {(r.SansEcrivain ? "démonstration" : "refusé")} « {r.Message} »"
                                    + (erreursServeur.Derniere is { } ex ? $" [serveur : {ex}]" : ""));
        var journalApres = await Journal();
        if (journalApres == journalAvant) return (false, $"{quoi} rendu « fait » sans trace au journal des gestes : rien d'écrit");

        var relus = new List<string>();
        var ecarts = new List<string>();
        // Un geste qui REND quelque chose à l'agent au lieu d'écrire (un classeur, une pièce ouverte dans un autre écran) se prouve sur ce qu'il
        // rend, comme dans EcransGeneresBaseCheck ; le contenu du fichier est comparé là-bas, ici son nom et sa présence.
        if (bloc.Fichier is { } nomFichier)
        {
            if (r.Fichier is { Contenu.Length: > 0 } rendu && rendu.Nom == Blocs.Dates(nomFichier, jour)) relus.Add($"fichier « {rendu.Nom} » rendu");
            else ecarts.Add($"fichier « {r.Fichier?.Nom ?? "aucun"} » au lieu de « {Blocs.Dates(nomFichier, jour)} »");
        }
        if (bloc.Ouvre is { } ouvre)
        {
            var ouvert = r.Ouvrir is { } o ? $"{o.Code} = {o.Groupe} › {o.Id} › {o.Nom}" : "aucun";
            if (ouvert == $"{ouvre.Code} = {Blocs.Dates(ouvre.Fiche, jour)}") relus.Add($"écran {ouvre.Code} ouvert sur sa fiche");
            else ecarts.Add($"écran ouvert « {ouvert} » au lieu de « {ouvre.Code} = {ouvre.Fiche} »");
        }
        if (bloc.Lignes is { } attendues && !enParcours)
        {
            var apres = await Lignes(d.Code);
            var voulues = attendues.Select(a => Blocs.Dates(a, jour)).ToArray();
            var obtenues = apres.Select((l, k) => k < voulues.Length && voulues[k].Contains(" | valeurs: ")
                ? l.Texte + " | valeurs: " + string.Join(" ; ", l.Valeurs) : l.Texte).ToArray();
            if (obtenues.SequenceEqual(voulues)) relus.Add($"les {voulues.Length} lignes du jeu");
            else ecarts.Add($"lignes ≠ jeu ({obtenues.Length} contre {voulues.Length} ; 1re différence : « {Premiere(obtenues, voulues)} »)");
        }
        if (bloc.Fiche is { } id)
        {
            var fiche = await EcranGenere.FicheAsync(client, greffe, d.Code, d.Titre, id);
            var champs = fiche.Fiche?.Sections.SelectMany(s => s.Champs.SelectMany(c => c.Lignes
                    .Select((l, i) => (Cle: $"{GesteEcran.Cle(s.Titre, c.Libelle)} › {i + 1}", Valeur: string.Join(" | ", l)))
                    .Prepend((Cle: GesteEcran.Cle(s.Titre, c.Libelle), c.Valeur))))
                .ToArray() ?? [];
            var faux = bloc.ValeursFiche.Where(v => champs.FirstOrDefault(c => c.Cle == v.Cle).Valeur != v.Valeur).ToArray();
            if (fiche.Mode == "base" && faux.Length == 0) relus.Add($"fiche {id}");
            else ecarts.Add($"fiche {id} relue ({fiche.Mode}) : {string.Join(", ", faux.Select(f => $"« {f.Cle} » ≠ « {f.Valeur} »"))}");
        }
        foreach (var (sql, attendu) in bloc.Controles)
        {
            var lu = await Valeur(sql);
            if (lu == attendu) relus.Add("contrôle SQL");
            else ecarts.Add($"contrôle « {sql} » = {lu}, attendu {attendu}");
        }
        // Relu : les lignes de l'ecran ont change, ou la fiche / un controle declares se relisent (en tete : le contenu exact est
        // celui d'EcransGeneresBaseCheck, dont l'ordre de jeu differe).
        var relues = await Lignes(d.Code);
        if (!relues.Select(l => l.Texte).SequenceEqual(avant.Select(l => l.Texte))) relus.Insert(0, "les lignes de l'écran ont changé");
        if (enParcours)
            return ecarts.Count == 0 && relus.Count > 0
                ? (true, $"{quoi} fait, relu ({string.Join(", ", relus.Distinct())})")
                : (false, $"{quoi} fait, mais {(ecarts.Count > 0 ? string.Join(" ; ", ecarts) : "rien de relu")}");
        // fix-ok: cause mesurée (07/12/2026) -- le premier geste d'un écran est « relu » dès qu'UNE vérification passe, et les écarts des autres
        // étaient jetés sans être écrits (un numéro de facture ou d'arrivée qui dépend de la séquence). Le verdict ne change pas : l'écart s'affiche.
        if (relus.Count > 0) return (true, $"{quoi} fait, relu ({string.Join(", ", relus.Distinct())})" +
            (ecarts.Count > 0 ? $" ; écarts non bloquants (premier geste) : {string.Join(" ; ", ecarts)}" : ""));
        return ecarts.Count > 0
            ? (false, $"{quoi} fait, mais rien de relu : lignes inchangées à l'écran, et {string.Join(" ; ", ecarts)}")
            : (false, $"{quoi} fait, mais rien de relu : le bloc ne déclare ni « lignes: », ni « fiche: », ni « controle: », et les lignes n'ont pas changé");
    }

    // Une etape « refuse » d'un parcours : le pont refuse le geste comme son bloc le dit (son message, ses champs en rouge), et rien n'est
    // ecrit (journal des gestes et lignes inchanges). Le refus est la reponse attendue : le parcours le prouve.
    async Task<(bool, string)> JouerRefus(string ecran, DescripteurEcran d, Bloc bloc)
    {
        var quoi = $"{bloc.Geste!.Type}{(bloc.Geste.Nom is { } nom ? " « " + nom + " »" : "")}";
        string Rouge(string champ, string? id, string message) => id is null ? $"{champ} = {message}" : $"ligne {id} = {message}";

        var avant = await Lignes(d.Code);
        var journalAvant = await Journal();
        var gesteJoue = Blocs.AuJour(bloc.Geste!, jour);
        var r = await EcranGenere.GesteAsync(ClientDe(bloc.Agent), greffe, ecran, d.Titre, gesteJoue);
        var journalApres = await Journal();
        var apres = await Lignes(d.Code);

        var ecarts = new List<string>();
        if (r.Fait || r.ControlesPasses || r.SansEcrivain)
            ecarts.Add($"le geste n'est pas refusé ({(r.SansEcrivain ? "démonstration" : r.Fait ? "fait" : "vérifié")})");
        if (bloc.Message is { } message && r.Message != Blocs.Dates(message, jour))
            ecarts.Add($"message « {r.Message} » au lieu de « {Blocs.Dates(message, jour)} »");
        var rendues = r.Erreurs.Select(e => Rouge(e.Champ, e.Id, e.Message)).ToArray();
        var attendues = bloc.Erreurs.Select(e => Rouge(e.Champ, e.Id, e.Message)).ToArray();
        if (bloc.Erreurs.Count > 0 && !rendues.SequenceEqual(attendues))
            ecarts.Add($"champs en rouge « {string.Join(" / ", rendues)} » au lieu de « {string.Join(" / ", attendues)} »");
        if (journalApres != journalAvant) ecarts.Add($"trace au journal des gestes ({journalAvant} -> {journalApres})");
        if (!apres.Select(l => l.Texte).SequenceEqual(avant.Select(l => l.Texte))) ecarts.Add("des lignes de l'écran ont changé");
        return ecarts.Count == 0
            ? (true, $"{quoi} refusé, {attendues.Length} champ(s) en rouge, rien d'écrit")
            : (false, $"{quoi} : {string.Join(" ; ", ecarts)}");
    }

    // Le bloc d'une etape : le premier du jeu (Jeux, puis Jeux/Apres) dont le message attendu, ou un « contient: », porte le repere, et dont le
    // geste est « Valider » (pas « Vérifier ») et le resultat celui de l'etape.
    Bloc? BlocDeEtape(string code, EtapeParcours etape) => BlocsDuJeu(code).FirstOrDefault(b => b.Geste is { Verifier: false }
        && b.Resultat == (etape.Refus ? "refuse" : "fait")
        && ((b.Message?.Contains(etape.Repere, StringComparison.Ordinal) ?? false) || b.Contient.Any(c => c.Contains(etape.Repere, StringComparison.Ordinal))));

    // Un parcours d'un ecran genere : ses etapes dans l'ordre, chacune jouee par le pont (JouerBloc ou JouerRefus). La premiere etape qui
    // ne tient pas arrete le parcours : il est rouge, avec son motif.
    async Task<LigneParcours> ParcoursGenere(DescripteurEcran d, string chemin, EtapeParcours[] etapes)
    {
        var fichier = domaineDe.GetValueOrDefault(d.Code, "Pont/EcransGeneres/?");
        var (donneesOk, donnees) = await DonneesGenere(d.Code, d);
        var textes = new List<string>();
        var tient = true;
        foreach (var etape in etapes)
        {
            var bloc = BlocDeEtape(d.Code, etape);
            if (bloc is null)
            {
                textes.Add($"étape « {etape.Repere} » : aucun bloc {(etape.Refus ? "refusé" : "fait")} du jeu ne la porte");
                tient = false;
                break;
            }
            var (ok, texte) = etape.Refus ? await JouerRefus(d.Code, d, bloc) : await JouerBloc(d.Code, d, bloc, enParcours: true);
            textes.Add(texte);
            if (!ok) { tient = false; break; }
        }
        return new LigneParcours(chemin, d.Code, fichier, d.Forme.ToString(), donneesOk, donnees, tient, string.Join(" ; ", textes));
    }

    // LES PARCOURS DE PROC_IMMAT DANS L'ORDRE DE SON JEU (partie « immat », lot 29, 07/12/2026). Une etape se joue par JouerBloc / JouerRefus,
    // avec les memes attendus que dans un parcours du menu. Mais la base de cette partie a deja joue tout ce qui precede PROC_IMMAT dans
    // Jeux/ (RIGV3_BANC_GARDER_AVANT) : les numeros de dossier, d'arrivee et de facture, et les montants, sont ceux du banc. Entre deux
    // etapes, chaque bloc « fait » qui les separe est joue sans etre verifie (il ecrit ce que la suite attend) ; un refus ou une verification
    // n'ecrit rien et ne se joue pas. Un parcours s'arrete a sa premiere etape qui ne tient pas ; un rejeu qui echoue arrete les suivants.
    async Task<LigneParcours[]> ParcoursImmatDansOrdre((string Code, string Nom, EtapeParcours[] Etapes)[] parcours)
    {
        var generique = parCode.GetValueOrDefault(ProcedureImmat);
        var d = CatalogueGenere.Descripteur(ProcedureImmat);
        if (generique is null || d is null)
            return parcours.Select(p => new LigneParcours($"{ProcedureImmat} › parcours : {p.Nom}", ProcedureImmat, "?", "?", false,
                "écran absent du menu : parcours non joué", false, "non mesuré")).ToArray();

        var blocs = BlocsDuJeu(ProcedureImmat);
        var (donneesOk, donnees) = await DonneesGenere(ProcedureImmat, d);
        var textes = parcours.Select(_ => new List<string>()).ToArray();
        var faute = new string?[parcours.Length];
        var arrete = new bool[parcours.Length];
        var executees = new int[parcours.Length];
        // Le bloc de chaque etape, a sa place dans le jeu : le meme repere que BlocDeEtape, mais par indice (chaque appel relit le jeu).
        var aJouer = new Dictionary<int, (int Parcours, EtapeParcours Etape)>();
        for (var k = 0; k < parcours.Length; k++)
            foreach (var etape in parcours[k].Etapes)
            {
                var indice = Array.FindIndex(blocs, b => b.Geste is { Verifier: false }
                    && b.Resultat == (etape.Refus ? "refuse" : "fait")
                    && ((b.Message?.Contains(etape.Repere, StringComparison.Ordinal) ?? false) || b.Contient.Any(c => c.Contains(etape.Repere, StringComparison.Ordinal))));
                if (indice < 0 || aJouer.ContainsKey(indice))
                {
                    faute[k] = $"étape « {etape.Repere} » : " + (indice < 0 ? $"aucun bloc {(etape.Refus ? "refusé" : "fait")} du jeu ne la porte" : "même bloc qu'une autre étape");
                    break;
                }
                aJouer[indice] = (k, etape);
            }

        // Le premier bloc « fait » a deja ete joue par la mesure de l'ecran (Mesurer) : il ne se rejoue pas.
        var joues = new HashSet<int>();
        var premier = Array.FindIndex(blocs, b => b.Resultat == "fait" && b.Geste is not null);
        if (premier >= 0) joues.Add(premier);
        var derniere = aJouer.Count > 0 ? aJouer.Keys.Max() : -1;
        string? rejeuRate = null;
        try
        {
            for (var j = 0; j <= derniere; j++)
            {
                var bloc = blocs[j];
                if (aJouer.TryGetValue(j, out var pas))
                {
                    if (!arrete[pas.Parcours])
                    {
                        executees[pas.Parcours]++;
                        var (ok, texte) = pas.Etape.Refus
                            ? await JouerRefus(ProcedureImmat, d, bloc)
                            : await JouerBloc(ProcedureImmat, d, bloc, enParcours: true);
                        textes[pas.Parcours].Add(texte);
                        if (!ok) arrete[pas.Parcours] = true;
                    }
                }
                else if (!joues.Contains(j) && bloc is { Resultat: "fait", Geste: { Verifier: false } geste })
                {
                    var gesteJoue = Blocs.AuJour(geste, jour);
                    var r = await EcranGenere.GesteAsync(ClientDe(bloc.Agent), greffe, ProcedureImmat, d.Titre, gesteJoue);
                    if (!r.Fait) throw new InvalidOperationException($"le bloc {j + 1} du jeu, joué sans être vérifié, est refusé : « {r.Message} »");
                }
                joues.Add(j);
            }
        }
        catch (InvalidOperationException e)
        {
            rejeuRate = e.Message;
        }
        // Un rejeu qui echoue : les parcours qui n'ont pas joue toutes leurs etapes tombent avec sa cause.
        for (var k = 0; k < parcours.Length; k++)
            if (rejeuRate is not null && !arrete[k] && faute[k] is null && executees[k] < parcours[k].Etapes.Length)
            {
                textes[k].Add($"rejeu de {ProcedureImmat} interrompu : {rejeuRate}");
                arrete[k] = true;
            }

        var fichier = domaineDe.GetValueOrDefault(ProcedureImmat, "Pont/EcransGeneres/?");
        var rendues = new LigneParcours[parcours.Length];
        for (var k = 0; k < parcours.Length; k++)
        {
            var morceaux = new List<string>(textes[k]);
            if (faute[k] is not null) morceaux.Add(faute[k]!);
            var tient = !arrete[k] && faute[k] is null && executees[k] == parcours[k].Etapes.Length;
            rendues[k] = new LigneParcours($"{generique.Chemin} › parcours : {parcours[k].Nom}", ProcedureImmat, fichier, d.Forme.ToString(),
                donneesOk, donnees, tient, string.Join(" ; ", morceaux));
        }
        return rendues;
    }

    // Une forme sans geste d'ecriture : sa recherche (bloc 1 du .recherches) ou une fiche, lue par le pont.
    async Task<(bool, string)> LectureSeule(DescripteurEcran d)
    {
        var lecteur = lecteurs.ParProcedure.GetValueOrDefault(d.Code);
        var jeu = Path.Combine(dossierJeux, d.Code + ".recherches");
        if (lecteur is IRechercheEcran && File.Exists(jeu))
        {
            var bloc = Blocs.Lire(Blocs.Fichier(jeu, jour)).First();
            var vue = await EcranGenere.LignesAsync(client, greffe, d.Code, new RechercheEcran(bloc.Texte, bloc.Criteres));
            var voulues = (bloc.Lignes ?? []).Select(a => Blocs.Dates(a, jour))
                .Select(a => a.Contains(" | valeurs: ") ? a[..a.IndexOf(" | valeurs: ", StringComparison.Ordinal)] : a).ToArray();
            var obtenues = vue.Lignes.Select(l => Blocs.Texte(l.Nom, l.Precisions, l.Groupe, l.Etat, l.Faites)).ToArray();
            return vue.Mode == "base" && obtenues.SequenceEqual(voulues)
                ? (true, $"lecture seule : recherche « {bloc.Texte} » jouée, {voulues.Length} ligne(s) relue(s)")
                : (false, $"lecture seule : recherche « {bloc.Texte} » relue fausse ({vue.Mode}, {obtenues.Length} contre {voulues.Length})");
        }
        if (lecteur is IFicheEcran)
        {
            var premiere = (await Lignes(d.Code)).FirstOrDefault(l => l.Id is not null);
            if (premiere is null) return (false, "lecture seule : aucune ligne avec un identifiant pour ouvrir une fiche");
            var fiche = await EcranGenere.FicheAsync(client, greffe, d.Code, d.Titre, premiere.Id);
            return fiche is { Mode: "base", Fiche: not null }
                ? (true, $"lecture seule : fiche {premiere.Id} ouverte et lue")
                : (false, $"lecture seule : la fiche {premiere.Id} ne se lit pas ({fiche.Mode} : {fiche.Message})");
        }
        return lecteur is null
            ? (false, "lecture seule, sans lecteur au serveur : rien à chercher ni à ouvrir")
            : (false, $"lecture seule : ni recherche prouvée ({d.Code}.recherches), ni fiche à ouvrir");
    }

    async Task<LigneLueParPont[]> Lignes(string procedure)
        => [.. (await EcranGenere.LignesAsync(client, greffe, procedure)).Lignes
               .Select(l => new LigneLueParPont(Blocs.Texte(l.Nom, l.Precisions, l.Groupe, l.Etat, l.Faites), l.Valeurs, l.Id))];

    // ---- Un ecran fait main : les lectures de son pont, puis sa sonde.
    async Task<LigneParcours> FaitMain(string code, string chemin, string composant)
    {
        var fichier = FichiersDe(composant);
        var forme = $"fait main ({composant})";
        var pont = appli.GetType($"RigV3Desktop.Pont.{composant}");
        (bool, string) donnees;
        if (sondes.TryGetValue(code, out var sondeDonnees) && sondeDonnees.DonneesAsync(contexte) is { } parSonde)
            donnees = await parSonde is var pd && pd.Fait ? (true, pd.Detail) : (false, $"sonde : {pd.Detail}");
        else if (pont is null) donnees = (false, $"aucun pont RigV3Desktop.Pont.{composant} : l'écran ne parle pas au C#");
        else donnees = await LecturesDuPont(pont);
        // La cause d'un 500 pendant la sonde (l'exception que le serveur a journalisee), comme pour un ecran genere : sans elle, la ligne
        // ne dit que « Le serveur de RIG n'a pas rendu les lignes (500) » (PROC_CLOT, 19/12/2026, lot 2 du plan-72560f4a).
        erreursServeur.Derniere = null;
        (bool, string) geste = sondes.TryGetValue(code, out var sonde)
            ? await sonde.GesteAsync(contexte) is var p && p.Fait && p.Relu ? (true, p.Detail)
                : (false, $"sonde : {p.Detail}" + (erreursServeur.Derniere is { } ex ? $" [serveur : {ex}]" : ""))
            : (false, $"geste non prouvé : aucune sonde tests/ParcoursCompletCheck/Sondes/ pour {code}");
        return new LigneParcours(chemin, code, fichier, forme, donnees.Item1, donnees.Item2, geste.Item1, geste.Item2);
    }

    // Toute methode publique du pont qui LIT : (ClientServeur[, greffe]) puis seulement des parametres facultatifs ou qui
    // acceptent null (« sans affaire », « sans critere » : l'ecran ouvert depuis le menu), au nom qui ne dit pas une ecriture.
    // Son resultat porte un « Mode » : « serveur » (ou « base ») = les lignes viennent de la base.
    bool Facultatif(ParameterInfo p) => p.IsOptional || Nullable.GetUnderlyingType(p.ParameterType) is not null
        || (!p.ParameterType.IsValueType && nullabilite.Create(p).WriteState == NullabilityState.Nullable);
    async Task<(bool, string)> LecturesDuPont(Type pont)
    {
        var ecritures = new Regex("^(Modifier|Creer|Supprimer|Purger|Rendre|Traiter|Relancer|Enregistrer|Activer|Desactiver|Envoyer|Valider|Controler|Agir|Ouvrir$)");
        var lectures = pont.GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Where(m => !ecritures.IsMatch(m.Name))
            .Where(m => m.GetParameters() is { Length: > 0 } ps && ps[0].ParameterType == typeof(ClientServeur)
                        && ps.All(p => p.ParameterType != typeof(System.Text.Json.JsonElement)))
            .ToArray();
        if (lectures.Length == 0)
        {
            // Un pont qui ne parle au serveur QUE par ses gestes (EcranRequisitions.AgirAsync : la recherche est un geste de la
            // session) : ses donnees se prouvent par sa sonde (DonneesAsync), le banc ne les devine pas.
            var parGestes = pont.GetMethods(BindingFlags.Public | BindingFlags.Static)
                .Where(m => m.GetParameters() is { Length: > 0 } ps && ps[0].ParameterType == typeof(ClientServeur)).Select(m => m.Name).ToArray();
            return (false, parGestes.Length > 0
                ? $"non mesuré : {pont.Name} n'appelle le serveur que par ses gestes ({string.Join(", ", parGestes.Distinct())}) — à prouver par sa sonde"
                : $"exemple : {pont.Name} n'a aucune lecture qui appelle le serveur (rien de la base)");
        }
        var vus = new List<string>();
        foreach (var m in lectures)
        {
            var ps = m.GetParameters();
            object? resultat;
            erreursServeur.Derniere = null;
            try
            {
                var args = ps.Select((p, i) => i == 0 ? lecteur : i == 1 && p.ParameterType == typeof(string) ? greffe
                                               : p.IsOptional ? p.DefaultValue : Facultatif(p) ? null : Defaut(p.ParameterType, p.Name, 0)).ToArray();
                resultat = m.Invoke(null, args);
                if (resultat is Task t)
                {
                    if (await Task.WhenAny(t, Task.Delay(TimeSpan.FromSeconds(60))) != t) { vus.Add($"{m.Name} : pas de réponse en 60 s"); continue; }
                    await t;
                    resultat = t.GetType().GetProperty("Result")?.GetValue(t);
                }
            }
            catch (Exception e)
            {
                var cause = e is TargetInvocationException { InnerException: { } i } ? i : e;
                vus.Add($"{m.Name} lève {cause.GetType().Name} : {cause.Message}");
                continue;
            }
            var mode = resultat?.GetType().GetProperty("Mode")?.GetValue(resultat) as string;
            var message = resultat?.GetType().GetProperty("Message")?.GetValue(resultat) as string;
            if (mode is "serveur" or "base") return (true, $"base (pont {pont.Name}.{m.Name})");
            var dite = erreursServeur.Derniere is { } ex ? $" [serveur : {ex}]" : "";
            vus.Add(mode is null ? $"{m.Name} : sa vue n'a pas de « Mode », base ou exemple non mesurable"
                                 : $"{m.Name} : {mode}{(message is null ? "" : " — " + message)}{dite}");
        }
        return (false, $"exemple : {string.Join(" ; ", vus)}");
    }
}
finally
{
    // Rendre les bases : EcransGeneresBaseCheck s'arrete (code 3) et les supprime.
    try { File.Delete(garde); } catch (IOException) { }
    if (!bancJeux.WaitForExit(120_000)) bancJeux.Kill();
}

// ============================================================ 5. LE TABLEAU

// Une valeur « vide » pour un parametre obligatoire d'une lecture : l'ecran ouvert depuis le menu, sans critere ni affaire.
// Une date (« du », « debut ») : le 1er janvier ; une fin (« au », « fin ») : aujourd'hui.
static object? Defaut(Type t, string? nom, int profondeur)
{
    var n = (nom ?? "").ToLowerInvariant();
    if (t == typeof(string))
        return n is "du" or "debut" or "datedebut" ? $"{DateTime.Today.Year}-01-01"
             : n is "au" or "fin" or "datefin" ? DateTime.Today.ToString("yyyy-MM-dd") : "";
    if (t == typeof(DateTime)) return DateTime.Today;
    if (t == typeof(DateOnly)) return DateOnly.FromDateTime(DateTime.Today);
    if (t.IsArray) return Array.CreateInstance(t.GetElementType()!, 0);
    if (t.IsValueType) return Activator.CreateInstance(t);
    if (t.IsInterface || t.IsAbstract || profondeur > 3 || typeof(Delegate).IsAssignableFrom(t)) return null;
    var ctor = t.GetConstructors().OrderBy(c => c.GetParameters().Length).FirstOrDefault();
    if (ctor is null) return null;
    return ctor.Invoke([.. ctor.GetParameters().Select(p => p.IsOptional ? p.DefaultValue : Defaut(p.ParameterType, p.Name, profondeur + 1))]);
}

// Les gestes qu'un ecran genere montre : ceux que sa fiche nomme, sinon ceux de sa forme.
static string Gestes(DescripteurEcran d) => d.Gestes.Length > 0 ? string.Join(", ", d.Gestes) : $"ceux de la forme {d.Forme}";

static string Premiere(string[] obtenues, string[] voulues)
{
    for (var k = 0; k < Math.Max(obtenues.Length, voulues.Length); k++)
    {
        var o = k < obtenues.Length ? obtenues[k] : "(aucune)";
        var v = k < voulues.Length ? voulues[k] : "(aucune)";
        if (o != v) return $"{o} » au lieu de « {v}";
    }
    return "";
}

// LA PARTIE « IMMAT » (lot 29, 07/12/2026) : le banc principal la relance sur sa propre base (RIGV3_BANC_GARDER_AVANT=PROC_IMMAT), et range
// ses lignes dans son tableau. La partie elle-meme ecrit ses lignes dans RIGV3_PARCOURS_LIGNES, sans tableau ni autre sortie.
if (partieImmat)
{
    if (fichierLignesImmat is { Length: > 0 })
        File.WriteAllText(fichierLignesImmat, JsonSerializer.Serialize(lignes.Select(LigneJson.De).ToArray()));
    return lignes.All(l => l.Verte) ? 0 : 1;
}
var fichierImmat = Path.Combine(Path.GetTempPath(), $"rigv3-parcours-immat-{Guid.NewGuid():N}.json");
var exeParcours = Path.Combine(AppContext.BaseDirectory, "ParcoursCompletCheck.exe");
var infoImmat = File.Exists(exeParcours)
    ? new ProcessStartInfo(exeParcours)
    : new ProcessStartInfo("dotnet") { ArgumentList = { Path.Combine(AppContext.BaseDirectory, "ParcoursCompletCheck.dll") } };
infoImmat.RedirectStandardOutput = true;
infoImmat.RedirectStandardError = true;
infoImmat.UseShellExecute = false;
infoImmat.CreateNoWindow = true;
infoImmat.Environment["RIGV3_PARCOURS_PARTIE"] = "immat";
infoImmat.Environment["RIGV3_PARCOURS_LIGNES"] = fichierImmat;
Console.WriteLine($"Partie {ProcedureImmat} : ses parcours sont joués sur leur propre base, après tout ce qui le précède dans le banc des jeux…");
using var processusImmat = Process.Start(infoImmat)!;
var sortieImmat = processusImmat.StandardOutput.ReadToEndAsync();
var erreursImmat = processusImmat.StandardError.ReadToEndAsync();
await processusImmat.WaitForExitAsync();
Console.WriteLine(await sortieImmat + await erreursImmat);
var rendues = File.Exists(fichierImmat)
    ? JsonSerializer.Deserialize<LigneJson[]>(File.ReadAllText(fichierImmat)) ?? Array.Empty<LigneJson>()
    : Array.Empty<LigneJson>();
try { File.Delete(fichierImmat); } catch (IOException) { }
if (rendues.Length == 0)
    lignes.Add(new LigneParcours(ProcedureImmat, ProcedureImmat, "?", "?", false,
        $"la partie {ProcedureImmat} n'a rendu aucune ligne (code {processusImmat.ExitCode})", false, "non mesuré"));
lignes.AddRange(rendues.Select(j => j.Vers()));

bool Retenue(LigneParcours l) => filtre.Length == 0
    || filtre.Any(f => string.Equals(f, l.Code, StringComparison.Ordinal) || l.Fichier.Contains(f, StringComparison.OrdinalIgnoreCase));

foreach (var l in lignes)
    Console.WriteLine($"{(l.Verte ? "OK   " : "ECHEC")} : {l.Code} [{l.Fichier}] {l.Forme} — données : {l.Donnees} — geste : {l.Geste}");

var md = new StringBuilder();
md.AppendLine($"# Parcours complet du RIG v3 — {DateTime.Now:dd/MM/yyyy HH:mm}");
md.AppendLine();
md.AppendLine($"{lignes.Count(l => l.Verte)} lignes vertes sur {lignes.Count} (verte = données de la base + geste joué puis relu).");
md.AppendLine();
md.AppendLine("| Verdict | Entrée du menu | Code | Pont | Forme | Données | Geste |");
md.AppendLine("|---|---|---|---|---|---|---|");
string Cellule(string s) => s.Replace("|", "\\|").Replace("\n", " ");
foreach (var l in lignes)
    md.AppendLine($"| {(l.Verte ? "VERT" : "ROUGE")} | {Cellule(l.Chemin + (l.Aussi.Count > 0 ? " (aussi : " + string.Join(" ; ", l.Aussi) + ")" : ""))} | {l.Code} | {l.Fichier} " +
                  $"| {Cellule(l.Forme)} | {(l.DonneesOk ? "✔ " : "✘ ")}{Cellule(l.Donnees)} | {(l.GesteOk ? "✔ " : "✘ ")}{Cellule(l.Geste)} |");
md.AppendLine();
md.AppendLine("## Rouges par fichier de pont");
md.AppendLine();
foreach (var g in lignes.Where(l => !l.Verte).GroupBy(l => l.Fichier).OrderByDescending(g => g.Count()))
    md.AppendLine($"- {g.Key} : {g.Count()} — {string.Join(", ", g.Select(l => l.Code))}");
var tableau = Path.Combine(AppContext.BaseDirectory, "parcours-complet.md");
File.WriteAllText(tableau, md.ToString());
if (Environment.GetEnvironmentVariable("RIGV3_PARCOURS_TABLEAU") is { Length: > 0 } copie) File.WriteAllText(copie, md.ToString());

var retenues = lignes.Where(Retenue).ToArray();
Console.WriteLine();
Console.WriteLine($"Tableau : {tableau}");
foreach (var g in lignes.Where(l => !l.Verte).GroupBy(l => l.Fichier).OrderByDescending(g => g.Count()))
    Console.WriteLine($"  rouges {g.Key} : {g.Count()}");
Console.WriteLine($"Parcours : {retenues.Count(l => l.Verte)}/{retenues.Length} lignes vertes{(filtre.Length > 0 ? $" (RIGV3_PARCOURS = {string.Join(",", filtre)})" : "")}, " +
                  $"{lignes.Count(l => l.Verte)}/{lignes.Count} au total.");
return retenues.Length > 0 && retenues.All(l => l.Verte) ? 0 : 1;

static async Task<(int Code, string Sortie)> Executer(string programme, string[] arguments)
{
    var info = new ProcessStartInfo(programme) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
    foreach (var a in arguments) info.ArgumentList.Add(a);
    using var p = Process.Start(info)!;
    var sortie = p.StandardOutput.ReadToEndAsync();
    var erreurs = p.StandardError.ReadToEndAsync();
    await p.WaitForExitAsync();
    return (p.ExitCode, await sortie + await erreurs);
}

/// <summary>Une etape d'un parcours d'ecran genere (lot 29) : le bloc du jeu qu'elle joue, repere par un morceau de son message attendu (ou de
/// « contient: »), et « refuse » (le pont le refuse en rouge, sans rien ecrire) ou « fait » (le geste est joue, puis relu).</summary>
sealed record EtapeParcours(string Repere, bool Refus);

/// <summary>Une ligne du parcours : un ecran d'une operation ou hors operation, et ce que le banc en a mesure.</summary>
sealed record LigneParcours(string Chemin, string Code, string Fichier, string Forme, bool DonneesOk, string Donnees, bool GesteOk, string Geste)
{
    public bool Verte => DonneesOk && GesteOk;
    /// <summary>Les autres places de cet ecran dans le menu (un ecran range dans deux groupes, MenuAccueil.cs).</summary>
    public List<string> Aussi { get; } = [];
}

/// <summary>Une ligne de la partie « immat » (lot 29), rendue au banc principal en JSON (RIGV3_PARCOURS_LIGNES). Sans la liste « Aussi » :
/// PROC_IMMAT n'est qu'une fois dans le menu.</summary>
sealed record LigneJson(string Chemin, string Code, string Fichier, string Forme, bool DonneesOk, string Donnees, bool GesteOk, string Geste)
{
    public static LigneJson De(LigneParcours l) => new(l.Chemin, l.Code, l.Fichier, l.Forme, l.DonneesOk, l.Donnees, l.GesteOk, l.Geste);
    public LigneParcours Vers() => new(Chemin, Code, Fichier, Forme, DonneesOk, Donnees, GesteOk, Geste);
}

/// <summary>La derniere exception que le serveur en memoire a journalisee (un 500 et sa cause : « Nom d'objet non valide »).</summary>
sealed class CaptureErreurs : ILoggerProvider, ILogger
{
    public string? Derniere { get; set; }
    public ILogger CreateLogger(string categorie) => this;
    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
    public bool IsEnabled(LogLevel niveau) => niveau >= LogLevel.Error;
    public void Log<TState>(LogLevel niveau, EventId id, TState state, Exception? exception, Func<TState, Exception?, string> format)
    {
        if (exception is null || niveau < LogLevel.Error) return;
        var racine = exception;
        while (racine.InnerException is not null) racine = racine.InnerException;
        Derniere = $"{racine.GetType().Name} : {racine.Message.Split('\n')[0].Trim()}";
    }
    public void Dispose() { }
}

/// <summary>Une ligne lue par le pont, au format des jeux (Blocs.Texte), ses cellules et son identifiant.</summary>
sealed record LigneLueParPont(string Texte, string[] Valeurs, string? Id);
