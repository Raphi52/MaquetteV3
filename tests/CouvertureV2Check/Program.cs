using System.Text;
using System.Text.RegularExpressions;
using RigV3.Bancs;
using RigV3.Serveur.Recopie;

// BANC DE L'INVENTAIRE DE COUVERTURE V2 -> V3 (lot 1 du plan-72560f4a « Finir la V3 pour couper la base V2 », 19/12/2026).
//
// L'inventaire (docs/reconstruction/couverture-v2/) dit, element par element, ce que la V3 fait de RIG v2. Ce banc le rend
// REJOUABLE : il refait le releve des sources de RIG v2 avec les memes regles que l'inventaire (ecrites en tete de chaque
// fichier de famille) et rougit (code 1) quand :
//   1. un element des sources manque a l'inventaire :
//        - ecrans.md         : un code PROC_ des sources (RCS, Judiciaire, RIG, VB6, Outils ; .cs .vb .cls .frm .bas .ctl .csproj .vbproj
//                              .vbp .sln .sql .config hors bin et obj ; casse ignoree, majuscules, suffixe _EXE retire) ;
//        - traitements.md    : un projet (.csproj .vbproj .vbp) de Edi\Exe, Edi\DLL, Exploit\Exe, Exploit\DLL, VB6\Exe\batch,
//                              VB6\Exe\Services, VB6\Web, et de Outils\Exe : Batch, BatchOneShot, OutilExploit, Plieuse, RIG, SERVICES ;
//        - editions.md       : une maquette .rpt de « Maquette Crystal » (chemin relatif) ;
//        - reprise.md        : une table qui a une regle de transfert declaree dans le code (ReglesTransfert.Decouvrir) ;
//        - dependances-v2.md : un fichier *V2.cs, un fichier .cs dont une ligne de code nomme BaseV2 / OuvrirBaseV2Async /
//                              COMMUN_RIG / GENERER_NUMERO / CHERCHER_NUMERO / RESTITUER_NUMERO, ou VidiGED (la GED de RIG v2 : le mot
//                              entier, ou son catalogue VIDIGED_BASE ; pas une colonne v2 comme ACTDP_GUID_VIDIGED) (hors Serveur/Recopie),
//                              un Base/v2/*.sql ;
//   2. une ligne « couvert » ne cite aucun fichier V3 entre accents graves, ou en cite un qui n'existe pas ;
//   3. un statut n'est pas couvert / partiel / absent / sans objet, ou un element est en double dans une table ;
//   4. reprise.md dit « couvert » une table sans regle declaree, ou ne dit pas « couvert » une table qui en a une ;
//   5. un fichier de famille ou les sources V2 manquent (tests/Communs/SourcesV2.cs dit quelle version est lue, RIGV2_SOURCES en choisit une autre).
// Il demande au serveur de RIG v2 sa derniere version livree (etiquette Release/) et DIT DANS SA DERNIERE LIGNE, la seule que tests.ps1 montre d'un
// banc vert, si la V3 est en retard sur elle. Ce n'est pas un rouge : une livraison de RIG v2 n'est pas un defaut du travail en cours de controle.
// Il imprime enfin la MESURE de chaque famille (elements, statuts, % couvert hors « sans objet ») : c'est la re-mesure du lot 7 ;
// puis le RESTE PAR PRIORITE (partiel + absent, par la colonne « Priorité ») : celui du README depuis la passe 2.
// Il ne lit aucune base : RIG_DEV n'est lu que par le releve date en tete des fichiers.
//
// Contre-epreuve (19/12/2026) : une ligne retiree de ecrans.md -> ECHEC « ecrans.md : 1 code(s) PROC_ des sources absent(s) »,
// code 1 ; remise -> vert. VidiGED (20/12/2026, lot 12 du plan-e9308773) : la ligne Serveur/Socle/Echanges/InpiImr.cs retiree de
// dependances-v2.md -> ECHEC « dependances-v2.md : 1 endroit(s) de la V3 qui touchent la V2 absent(s) de l'inventaire », code 1 ;
// remise -> vert.

var echecs = new List<string>();
void Exiger(bool ok, string quoi)
{
    Console.WriteLine((ok ? "OK   " : "ECHEC") + " : " + quoi);
    if (!ok) echecs.Add(quoi);
}

var racine = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../.."));
var dossier = Path.Combine(racine, "docs", "reconstruction", "couverture-v2");
var sources = SourcesV2.Dossier;
Console.WriteLine("Sources lues : " + SourcesV2.DuDossier);
var livree = SourcesV2.DerniereLivree();
var retard = livree is not { } l0 ? "La dernière version livrée de RIG v2 est inconnue sur ce poste."
    : l0.Version > Version.Parse(SourcesV2.VersionLivree) ? $"RETARD : RIG v2 {l0.Version} est livré, l'inventaire suit la {SourcesV2.VersionLivree} (mode d'emploi : changements-v2.md)." : "";
Console.WriteLine(livree is { } l1 ? $"Dernière version livrée : {l1.Version} (lue sur {l1.Lue})" : retard);
string[] familles = ["ecrans.md", "traitements.md", "editions.md", "reprise.md", "dependances-v2.md"];

foreach (var f in familles.Append("README.md"))
    Exiger(File.Exists(Path.Combine(dossier, f)), $"{f} existe dans docs/reconstruction/couverture-v2");
Exiger(Directory.Exists(sources), $"sources de RIG v2 lisibles ({sources})");
if (echecs.Count > 0) return Fin();

string[] statutsPermis = ["couvert", "partiel", "absent", "sans objet"];
var inventaire = familles.ToDictionary(f => f, f => Lire(Path.Combine(dossier, f)));

// --- 3. statuts et doublons ; 2. fichiers cites par les lignes « couvert ».
var rxChemin = new Regex(@"`((?:[A-Za-z0-9_.\-]+/)+[A-Za-z0-9_.\-]+\.(?:cs|tsx|ts|sql|md|ps1|json|csproj))`", RegexOptions.CultureInvariant);
foreach (var (nom, tables) in inventaire)
{
    var lignes = tables.SelectMany(t => t.Lignes).ToList();
    var mauvais = lignes.Where(l => !statutsPermis.Contains(l.Statut)).ToList();
    Exiger(mauvais.Count == 0, $"{nom} : tout statut est couvert, partiel, absent ou sans objet ({lignes.Count} lignes)"
        + Exemples(mauvais.Select(l => $"{l.Cle} = « {l.Statut} »")));
    var doublons = tables.SelectMany(t => t.Lignes.GroupBy(l => l.Cle).Where(g => g.Count() > 1).Select(g => g.Key)).ToList();
    Exiger(doublons.Count == 0, $"{nom} : aucun élément en double dans une même table" + Exemples(doublons));

    var sansPreuve = new List<string>();
    foreach (var l in lignes.Where(l => l.Statut == "couvert"))
    {
        var cites = rxChemin.Matches(l.Texte).Select(m => m.Groups[1].Value).ToList();
        if (cites.Count == 0) sansPreuve.Add($"{l.Cle} (aucun fichier V3 cité)");
        sansPreuve.AddRange(cites.Where(c => !File.Exists(Path.Combine(racine, c))).Select(c => $"{l.Cle} cite {c}, introuvable"));
    }
    Exiger(sansPreuve.Count == 0, $"{nom} : chaque ligne « couvert » cite un fichier V3 qui existe" + Exemples(sansPreuve));
    // Lot 9 de la passe 3 : une ligne repassée « partiel » sans priorité (PROC_EPENATTENTE, « — » gardé du temps où elle était
    // « couvert ») sortait du reste par priorité sans que le banc rougisse.
    var sansPriorite = lignes.Where(l => l.Statut is "partiel" or "absent" && l.Priorite == "sans").Select(l => l.Cle).ToList();
    Exiger(sansPriorite.Count == 0, $"{nom} : chaque ligne « partiel » ou « absent » porte sa priorité « (Pn) »" + Exemples(sansPriorite));
}

// --- 1. completude contre les sources V2.
var cles = inventaire.ToDictionary(p => p.Key, p => p.Value.SelectMany(t => t.Lignes).Select(l => l.Cle).ToHashSet(StringComparer.Ordinal));

var codes = CodesProc(sources);
Manquants("ecrans.md", codes, $"code(s) PROC_ des sources", cles["ecrans.md"]);

string[] dossiersTraitements = [@"Edi\Exe", @"Edi\DLL", @"Exploit\Exe", @"Exploit\DLL", @"VB6\Exe\batch", @"VB6\Exe\Services", @"VB6\Web",
    @"Outils\Exe\Batch", @"Outils\Exe\BatchOneShot", @"Outils\Exe\OutilExploit", @"Outils\Exe\Plieuse", @"Outils\Exe\RIG", @"Outils\Exe\SERVICES"];
var projets = dossiersTraitements.SelectMany(d => Fichiers(Path.Combine(sources, d), [".csproj", ".vbproj", ".vbp"]))
                                 .Select(p => Path.GetFileNameWithoutExtension(p)).ToHashSet(StringComparer.Ordinal);
Manquants("traitements.md", projets, "projet(s) de traitement des sources", cles["traitements.md"]);

var crystal = Path.Combine(sources, "Maquette Crystal");
var rpts = Directory.Exists(crystal)
    ? Directory.EnumerateFiles(crystal, "*", SearchOption.AllDirectories).Where(p => p.EndsWith(".rpt", StringComparison.OrdinalIgnoreCase))
               .Select(p => Path.GetRelativePath(crystal, p).Replace('\\', '/')).ToHashSet(StringComparer.Ordinal)
    : [];
Exiger(rpts.Count > 0, $"maquettes Crystal lues dans {crystal} ({rpts.Count})");
Manquants("editions.md", rpts, "maquette(s) Crystal des sources", cles["editions.md"]);

var dependances = Dependances(racine);
Manquants("dependances-v2.md", dependances, "endroit(s) de la V3 qui touchent la V2", cles["dependances-v2.md"]);

// --- 4. reprise.md contre les regles declarees dans le code du transfert.
var (regles, _) = ReglesTransfert.Decouvrir();
var declarees = regles.Select(r => r.Table).ToHashSet(StringComparer.OrdinalIgnoreCase);
var reprise = inventaire["reprise.md"].SelectMany(t => t.Lignes).ToDictionary(l => l.Cle, StringComparer.OrdinalIgnoreCase);
var texteReprise = File.ReadAllText(Path.Combine(dossier, "reprise.md"));
var regleSansLigne = declarees.Where(t => !reprise.ContainsKey(t) && !Regex.IsMatch(texteReprise, $@"\b{Regex.Escape(t)} \(")).ToList();
Exiger(regleSansLigne.Count == 0, $"reprise.md : les {declarees.Count} tables à règle déclarée y sont (ligne, ou liste des tables absentes de RIG_DEV)"
    + Exemples(regleSansLigne));
var nonCouvertes = reprise.Values.Where(l => declarees.Contains(l.Cle) && l.Statut != "couvert").Select(l => $"{l.Cle} = {l.Statut}").ToList();
Exiger(nonCouvertes.Count == 0, "reprise.md : une table à règle déclarée est « couvert » (règle définitive)" + Exemples(nonCouvertes));
var couvertesSansRegle = reprise.Values.Where(l => l.Statut == "couvert" && !declarees.Contains(l.Cle)).Select(l => l.Cle).ToList();
Exiger(couvertesSansRegle.Count == 0, "reprise.md : aucune table « couvert » sans règle déclarée dans le code" + Exemples(couvertesSansRegle));

// --- La mesure (re-mesure du lot 7) : par table de chaque famille.
Console.WriteLine();
Console.WriteLine("MESURE (éléments ; couvert / partiel / absent / sans objet ; % couvert hors sans objet) :");
foreach (var (nom, tables) in inventaire)
    foreach (var t in tables.Where(t => t.Lignes.Count > 0))
    {
        int N(string st) => t.Lignes.Count(l => l.Statut == st);
        var utiles = t.Lignes.Count - N("sans objet");
        var pc = utiles == 0 ? 0 : 100.0 * N("couvert") / utiles;
        Console.WriteLine($"  {nom,-18} {t.Titre,-62} {t.Lignes.Count,5} ; {N("couvert")} / {N("partiel")} / {N("absent")} / {N("sans objet")} ; {pc:0.0} %");
    }

// --- Le reste par priorite (lot 9 de la passe 2) : partiel + absent, rangé par la colonne « Priorité » de chaque ligne
// (« 6 (P1) » -> P1 ; une ligne sans « (Pn) » est comptée « sans »). C'est la liste « Ce qui reste pour 100 % » du README.
Console.WriteLine();
Console.WriteLine("RESTE PAR PRIORITÉ (partiel + absent ; P1 / P2 / P3 / P4 / sans priorité) :");
foreach (var (nom, tables) in inventaire)
    foreach (var t in tables.Where(t => t.Lignes.Count > 0))
    {
        var reste = t.Lignes.Where(l => l.Statut is "partiel" or "absent").ToList();
        int P(string p) => reste.Count(l => l.Priorite == p);
        Console.WriteLine($"  {nom,-18} {t.Titre,-62} {reste.Count,5} ; {P("P1")} / {P("P2")} / {P("P3")} / {P("P4")} / {P("sans")}");
    }
return Fin();

int Fin()
{
    Console.WriteLine();
    Console.WriteLine(echecs.Count == 0
        ? $"CouvertureV2Check : VERT — l'inventaire couvre RIG v2 {SourcesV2.VersionDuDossier} et chaque « couvert » cite un fichier V3 existant."
            + (retard == "" ? "" : " " + retard)
        : $"CouvertureV2Check : ROUGE — {echecs.Count} échec(s).");
    return echecs.Count == 0 ? 0 : 1;
}

void Manquants(string nom, IReadOnlySet<string> attendus, string quoi, IReadOnlySet<string> presents)
{
    var manque = attendus.Where(a => !presents.Contains(a)).OrderBy(a => a, StringComparer.Ordinal).ToList();
    Exiger(attendus.Count > 0, $"{nom} : relevé des sources non vide ({attendus.Count} {quoi})");
    Exiger(manque.Count == 0, manque.Count == 0
        ? $"{nom} : les {attendus.Count} {quoi} sont tous à l'inventaire"
        : $"{nom} : {manque.Count} {quoi} absent(s) de l'inventaire" + Exemples(manque));
}

static string Exemples(IEnumerable<string> xs)
{
    var l = xs.ToList();
    return l.Count == 0 ? "" : " — " + string.Join(", ", l.Take(20)) + (l.Count > 20 ? $" … (+{l.Count - 20})" : "");
}

// Les fichiers d'un dossier, sous-dossiers compris, sauf bin et obj ; extensions en minuscules.
static IEnumerable<string> Fichiers(string dossier, string[] extensions)
{
    if (!Directory.Exists(dossier)) yield break;
    var pile = new Stack<string>([dossier]);
    while (pile.Count > 0)
    {
        var d = pile.Pop();
        foreach (var f in Directory.EnumerateFiles(d))
            if (extensions.Contains(Path.GetExtension(f).ToLowerInvariant())) yield return f;
        foreach (var sd in Directory.EnumerateDirectories(d))
        {
            var n = Path.GetFileName(sd).ToLowerInvariant();
            if (n is not ("bin" or "obj")) pile.Push(sd);
        }
    }
}

// Les codes PROC_ des sources : la regle ecrite en tete de ecrans.md.
static IReadOnlySet<string> CodesProc(string sources)
{
    string[] ext = [".cs", ".vb", ".cls", ".frm", ".bas", ".ctl", ".csproj", ".vbproj", ".vbp", ".sln", ".sql", ".config"];
    var rx = new Regex(@"(?<![A-Za-z0-9_])PROC_[A-Za-z0-9_]+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    var codes = new HashSet<string>(StringComparer.Ordinal);
    foreach (var module in new[] { "RCS", "Judiciaire", "RIG", "VB6", "Outils" })
        foreach (var f in Fichiers(Path.Combine(sources, module), ext))
        {
            string texte;
            try { texte = Encoding.Latin1.GetString(File.ReadAllBytes(f)); }
            catch (IOException) { continue; }
            foreach (Match m in rx.Matches(texte))
            {
                var c = m.Value.ToUpperInvariant();
                codes.Add(c.EndsWith("_EXE", StringComparison.Ordinal) ? c[..^4] : c);
            }
        }
    return codes;
}

// Les endroits de la V3 qui touchent la V2 : la regle ecrite en tete de dependances-v2.md.
static IReadOnlySet<string> Dependances(string racine)
{
    // VidiGED (lot 12 du plan-e9308773) : le mot entier -- « _ » est une lettre pour \b, une colonne v2 recopiee dans la base V3
    // (ACTDP_GUID_VIDIGED, v2.VIDIGED_INDEX) n'est donc pas relevee -- ou commun.VIDIGED_BASE, le catalogue par lequel on ouvre une base VidiGED.
    var rx = new Regex(@"\bbaseV2\b|OuvrirBaseV2Async|COMMUN_RIG|\b(GENERER|CHERCHER|RESTITUER)_NUMERO\b|\bVidiGED\b|\bVIDIGED_BASE\b",
                       RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    var commentaire = new Regex(@"^\s*(//|\*)");
    var trouves = new HashSet<string>(StringComparer.Ordinal);
    foreach (var r in new[] { "Serveur", "Pont", "Metier", "Contrats", "Lanceur" })
    {
        var dossier = Path.Combine(racine, r);
        if (!Directory.Exists(dossier)) continue;
        foreach (var f in Directory.EnumerateFiles(dossier, "*.cs", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(racine, f).Replace('\\', '/');
            if (rel.Split('/').Any(p => p is "bin" or "obj" or "binverif" or "node_modules") || rel.StartsWith("Serveur/Recopie/", StringComparison.Ordinal))
                continue;
            if (rel.EndsWith("V2.cs", StringComparison.Ordinal)
                || File.ReadLines(f).Any(l => !commentaire.IsMatch(l) && rx.IsMatch(l)))
                trouves.Add(rel);
        }
    }
    var v2 = Path.Combine(racine, "Base", "v2");
    if (Directory.Exists(v2))
        foreach (var f in Directory.EnumerateFiles(v2, "*.sql"))
            trouves.Add("Base/v2/" + Path.GetFileName(f));
    return trouves;
}

// Les tables Markdown d'un fichier de famille : une table = une ligne d'en-tete avec une colonne « Statut », sa ligne
// de separation, puis ses lignes ; son titre est le dernier intertitre « ## » qui la precede.
static List<Table> Lire(string chemin)
{
    var tables = new List<Table>();
    var lignes = File.ReadAllLines(chemin, Encoding.UTF8);
    var titre = "";
    for (var i = 0; i < lignes.Length; i++)
    {
        if (lignes[i].StartsWith("## ", StringComparison.Ordinal)) { titre = lignes[i][3..].Trim(); continue; }
        if (!lignes[i].StartsWith("| ", StringComparison.Ordinal) || i + 1 >= lignes.Length || !lignes[i + 1].StartsWith("|---", StringComparison.Ordinal))
            continue;
        var entete = Cellules(lignes[i]);
        var iStatut = Array.FindIndex(entete, c => c.StartsWith("Statut", StringComparison.Ordinal));
        if (iStatut < 0) continue;
        var iPriorite = Array.FindIndex(entete, c => c.StartsWith("Priorité", StringComparison.Ordinal));
        var table = new Table(titre, []);
        for (i += 2; i < lignes.Length && lignes[i].StartsWith("| ", StringComparison.Ordinal); i++)
        {
            var c = Cellules(lignes[i]);
            // La priorite est la premiere cellule « (Pn) » a partir de sa colonne : un « \| » dans un texte plus a gauche
            // decale les cellules vers la droite, jamais vers la gauche.
            var priorite = iPriorite < 0 ? "sans"
                : c.Skip(iPriorite).Select(x => Regex.Match(x, @"\((P[1-4])\)")).FirstOrDefault(m => m.Success)?.Groups[1].Value ?? "sans";
            table.Lignes.Add(new Ligne(c[0], iStatut < c.Length ? c[iStatut] : "", lignes[i], priorite));
        }
        i--;
        tables.Add(table);
    }
    return tables;
}

static string[] Cellules(string ligne) => ligne.Trim().Trim('|').Split('|').Select(c => c.Trim()).ToArray();

internal sealed record Ligne(string Cle, string Statut, string Texte, string Priorite);
internal sealed record Table(string Titre, List<Ligne> Lignes);
