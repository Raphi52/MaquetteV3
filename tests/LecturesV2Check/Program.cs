using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using RigV3.Bancs;
using RigV3.Base;

// BANC « LECTURES V2 » (lot 1 du plan-ed72ac5b, 21/12/2026 : la base V3 ne garde plus rien de l'organisation des données de RIG v2 ;
// modèle neuf par domaine, import à sens unique). Tant qu'un domaine n'est pas passé au modèle neuf, le code lit encore ses tables dans
// le schéma v2 de la base V3. Ce banc empêche ce reste de grossir et le montre, domaine par domaine :
//   1. L'INVENTAIRE (docs/reconstruction/modele-v3/inventaire.md, section « Tables ») : chaque table a UN domaine de la liste Domaines
//      ci-dessous, une seule ligne, et une table « non reprise » dit pourquoi.
//   2. LA COPIE DE RIG_DEV (Docker du poste, base nommée par la clé « copie » de %LOCALAPPDATA%\RigV3\donnees-dev.json, lecture seule) :
//      chacune de ses tables est à l'inventaire. Une table apparue dans RIG v2 doit être rangée avant d'arriver dans le code.
//   3. LES LECTURES : une lecture est un couple (fichier, table) où le code -- commentaires retirés -- nomme v2.<TABLE> (ou [v2].[TABLE]),
//      dans tout le C# du dépôt hors tests/, Outils/ et Serveur/Recopie/ et la reprise des pièces (Serveur/Import/ImportPiecesNumerisees.cs) : la recopie et les
//      outils de reprise lisent la V2 par nature, le lot 10 retire la recopie. Leur nombre par domaine ne dépasse pas le plafond du domaine (Plafonds ci-dessous) : aucune nouvelle
//      lecture de l'ancienne organisation. Un domaine qui en retire baisse son plafond dans la même livraison (le banc dit à combien).
//      Une lecture arrivée APRÈS le relevé par le travail d'un autre plan est inscrite nommément avec son commit (inscrites.tsv) : elle ne
//      compte pas dans le plafond, qui ne bouge pas, et ne laisse de place à aucune autre. Retirée du code, elle se retire de la liste.
//   4. NON REPRISE : une table « non reprise » n'est lue nulle part (plafond 0 : son domaine dit qu'elle n'a ni lecture V3 ni usage).
//   5. LES LECTURES DYNAMIQUES : le schéma v2 nommé sans sa table (v2.{table}, v2.[{nom}], un préfixe "v2." passé à une requête,
//      SCHEMA_ID(N'v2')) ne se range dans aucun domaine ; leur nombre d'occurrences a son propre plafond.
//   6. LES TABLES HORS INVENTAIRE : v2.<NOM> en majuscules qui n'est pas une table de la copie (une table de la base commune recopiée dans
//      le schéma v2, comme RIG_PARAMETRE) n'a pas de domaine ; ces lectures ont leur propre plafond.
// Le reste s'affiche par domaine (tables lues, lectures, fichiers) ; la dernière ligne le résume.
//
// Mode relevé : « LecturesV2Check --lecteurs <fichier.tsv> » écrit, pour chaque table de la copie et de l'inventaire, les fichiers qui
// la lisent (ce que la colonne « Lue par » de l'inventaire reprend), puis les lectures dynamiques et les noms v2.X inconnus.
//
// Il lui faut le SQL Server du poste (docker compose up -d) et la copie de dev (.\donnees-dev.ps1) ; il ne lit ni RIG_DEV ni SQL-PROD.

Console.OutputEncoding = Encoding.UTF8;

var racine = new DirectoryInfo(AppContext.BaseDirectory);
while (racine is not null && !Directory.Exists(Path.Combine(racine.FullName, "Base", "migrations"))) racine = racine.Parent;
if (racine is null)
{
    Console.WriteLine("ECHEC : racine du dépôt introuvable au-dessus de " + AppContext.BaseDirectory);
    return 1;
}
var depot = racine.FullName;
var fichierInventaire = Path.Combine(depot, "docs", "reconstruction", "modele-v3", "inventaire.md");

var echecs = new List<string>();
void Exiger(bool ok, string quoi)
{
    Console.WriteLine((ok ? "OK   " : "ECHEC") + " : " + quoi);
    if (!ok) echecs.Add(quoi);
}

// ============================================================ LA COPIE DE RIG_DEV

var (copie, erreurCopie) = await TablesDeLaCopieAsync();

// ============================================================ MODE RELEVÉ

if (args.Length == 2 && args[0] == "--lecteurs")
{
    var connues = new HashSet<string>(copie ?? [], StringComparer.Ordinal);
    if (File.Exists(fichierInventaire)) connues.UnionWith(LireInventaire(fichierInventaire).Lignes.Select(l => l.Table));
    if (connues.Count == 0)
    {
        Console.WriteLine("ECHEC : aucune table connue (copie illisible : " + erreurCopie + " ; inventaire absent)");
        return 1;
    }
    var releve = Lectures.Relever(depot, connues);
    var sortie = new StringBuilder();
    foreach (var t in connues.Order(StringComparer.Ordinal))
        sortie.Append(t).Append('\t').AppendJoin(';', releve.Lecteurs.GetValueOrDefault(t, []).Order(StringComparer.Ordinal)).Append('\n');
    foreach (var (f, n) in releve.Dynamiques.OrderBy(p => p.Key, StringComparer.Ordinal))
        sortie.Append("#dynamique\t").Append(f).Append('\t').Append(n).Append('\n');
    foreach (var (nom, fs) in releve.Inconnus.OrderBy(p => p.Key, StringComparer.Ordinal))
        sortie.Append("#inconnu\t").Append(nom).Append('\t').AppendJoin(';', fs.Order(StringComparer.Ordinal)).Append('\n');
    await File.WriteAllTextAsync(args[1], sortie.ToString(), new UTF8Encoding(false));
    Console.WriteLine($"Relevé écrit : {args[1]} ({connues.Count} tables, {releve.Lecteurs.Count} lues, {releve.Fichiers.Count} fichiers lecteurs)");
    return 0;
}

// ============================================================ 1. L'INVENTAIRE

if (!File.Exists(fichierInventaire))
{
    Console.WriteLine("ECHEC : inventaire absent : " + fichierInventaire);
    return 1;
}
var inventaire = LireInventaire(fichierInventaire);
Exiger(inventaire.Lignes.Count > 0, $"inventaire.md : la section « Tables » a des lignes ({inventaire.Lignes.Count} tables)");
Exiger(inventaire.Illisibles.Count == 0,
    $"inventaire.md : chaque ligne de table a ses cinq colonnes ({inventaire.Illisibles.Count} illisibles : {string.Join(" ; ", inventaire.Illisibles.Take(5))})");
var horsListe = inventaire.Lignes.Where(l => !Domaines.Contains(l.Domaine)).Select(l => $"{l.Table} = « {l.Domaine} »").ToList();
Exiger(horsListe.Count == 0, $"inventaire.md : chaque table a un domaine de la liste ({string.Join(", ", horsListe.Take(10))})");
var doublons = inventaire.Lignes.GroupBy(l => l.Table, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
Exiger(doublons.Count == 0, $"inventaire.md : une seule ligne par table ({string.Join(", ", doublons)})");
var sansRaison = inventaire.Lignes.Where(l => l.Domaine == NonReprise && (l.Note.Length < 10)).Select(l => l.Table).ToList();
Exiger(sansRaison.Count == 0, $"inventaire.md : chaque table « non reprise » écrit sa raison ({string.Join(", ", sansRaison.Take(10))})");
var releveInventaire = inventaire.Lignes.SelectMany(l => l.Lecteurs.Select(f => (Fichier: f, l.Table))).ToHashSet();
var domaineDe = inventaire.Lignes.GroupBy(l => l.Table, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First().Domaine, StringComparer.Ordinal);

// ============================================================ 2. LA COPIE DE RIG_DEV

if (copie is null) Exiger(false, "copie de RIG_DEV lisible : " + erreurCopie);
else
{
    var aLInventaire = new HashSet<string>(domaineDe.Keys, StringComparer.OrdinalIgnoreCase);
    var manquantes = copie.Where(t => !aLInventaire.Contains(t)).Order(StringComparer.Ordinal).ToList();
    Exiger(copie.Count > 0 && manquantes.Count == 0,
        $"chacune des {copie.Count} tables de la copie de RIG_DEV est à l'inventaire ({manquantes.Count} manquantes : {string.Join(", ", manquantes.Take(20))})");
    var dansCopie = new HashSet<string>(copie, StringComparer.OrdinalIgnoreCase);
    var horsCopie = domaineDe.Keys.Where(t => !dansCopie.Contains(t)).Order(StringComparer.Ordinal).ToList();
    if (horsCopie.Count > 0)
        Console.WriteLine($"     (information) {horsCopie.Count} tables de l'inventaire absentes de la copie : {string.Join(", ", horsCopie)}");
}

// ============================================================ 3. À 6. LES LECTURES

var connuesCode = new HashSet<string>(domaineDe.Keys, StringComparer.Ordinal);
if (copie is not null) connuesCode.UnionWith(copie);
var lectures = Lectures.Relever(depot, connuesCode);
Console.WriteLine($"     code lu : {lectures.FichiersLus} fichiers C# (hors tests/, Outils/, Serveur/Recopie/), commentaires retirés");

var couples = lectures.Lecteurs.SelectMany(p => p.Value.Select(f => (Fichier: f, Table: p.Key))).ToList();

var horsReleve = couples.Where(c => !releveInventaire.Contains(c)).Select(c => $"{c.Table} dans {c.Fichier}").Order(StringComparer.Ordinal).ToList();
if (horsReleve.Count > 0)
    Console.WriteLine($"     (information) {horsReleve.Count} lectures absentes de la colonne « Lue par » de l'inventaire : {string.Join(", ", horsReleve.Take(15))}");

var (inscrites, dynamiquesInscrites) = LireInscrites(Path.Combine(depot, "tests", "LecturesV2Check", "inscrites.tsv"));
var perimees = inscrites.Keys.Where(i => !couples.Contains(i)).Select(i => $"{i.Table} dans {i.Fichier}")
    .Concat(dynamiquesInscrites.Where(i => lectures.Dynamiques.GetValueOrDefault(i.Key) < i.Value).Select(i => $"{i.Value} occurrences dynamiques dans {i.Key}")).Order(StringComparer.Ordinal).ToList();
Exiger(perimees.Count == 0, $"chaque lecture inscrite nommément existe encore dans le code (à retirer d'inscrites.tsv : {(perimees.Count == 0 ? "aucune" : string.Join(", ", perimees))})");
foreach (var domaine in inscrites.GroupBy(i => domaineDe.GetValueOrDefault(i.Key.Table, "?")).OrderBy(g => g.Key, StringComparer.Ordinal))
    Console.WriteLine($"     (inscrites) {domaine.Count()} lectures du domaine « {domaine.Key} », jusqu'à sa migration : commits {string.Join(", ", domaine.Select(i => i.Value).Distinct().Order(StringComparer.Ordinal))}");

Console.WriteLine();
Console.WriteLine("Reste à migrer, par domaine (une lecture = un fichier qui nomme v2.<TABLE>) :");
var resume = new List<string>();
foreach (var domaine in Domaines)
{
    var siens = couples.Where(c => domaineDe.GetValueOrDefault(c.Table) == domaine).ToList();
    var tables = inventaire.Lignes.Count(l => l.Domaine == domaine);
    var tablesLues = siens.Select(c => c.Table).Distinct().Count();
    var fichiers = siens.Select(c => c.Fichier).Distinct().Count();
    var plafond = Plafonds.GetValueOrDefault(domaine);
    var comptees = siens.Where(c => !inscrites.ContainsKey(c)).ToList();
    var enPlus = siens.Count - comptees.Count;
    Console.WriteLine($"  {domaine,-37} {tables,4} tables, {tablesLues,4} lues ; {siens.Count,5} lectures (plafond {plafond,5}{(enPlus == 0 ? "" : $" + {enPlus} inscrite(s)")}) dans {fichiers,4} fichiers");
    Exiger(comptees.Count <= plafond, domaine == NonReprise
        ? $"aucune table « non reprise » n'est lue ({string.Join(", ", siens.Select(c => $"{c.Table} dans {c.Fichier}").Take(10))})"
        : $"{domaine} : {comptees.Count} lectures{(enPlus == 0 ? "" : $" et {enPlus} inscrite(s)")}, plafond {plafond}{(comptees.Count > plafond ? " — nouvelles lectures de l'ancienne organisation : " + Nouvelles(comptees) : "")}");
    if (comptees.Count < plafond)
        Console.WriteLine($"     (à baisser) {domaine} : plafond {plafond} -> {comptees.Count} dans tests/LecturesV2Check/Program.cs");
    if (domaine != NonReprise) resume.Add($"{domaine} {fichiers} f./{siens.Count} l.");
}
var dynamiques = lectures.Dynamiques.Values.Sum() - dynamiquesInscrites.Values.Sum();
Console.WriteLine($"  {"lectures dynamiques (table non nommée)",-37} {dynamiques,5} occurrences (plafond {PlafondDynamiques,5} + {dynamiquesInscrites.Values.Sum()} inscrite(s)) dans {lectures.Dynamiques.Count,4} fichiers");
Exiger(dynamiques <= PlafondDynamiques,
    $"lectures dynamiques du schéma v2 : {dynamiques}, plafond {PlafondDynamiques} ({string.Join(", ", lectures.Dynamiques.OrderByDescending(p => p.Value).Select(p => $"{p.Key} {p.Value}").Take(8))})");
if (dynamiques < PlafondDynamiques)
    Console.WriteLine($"     (à baisser) lectures dynamiques : plafond {PlafondDynamiques} -> {dynamiques} dans tests/LecturesV2Check/Program.cs");
// Un nom en majuscules qui n'est pas à l'inventaire : une table du schéma v2 absente de la copie de RIG_DEV (une table de la base commune
// recopiée là, RIG_PARAMETRE de REC-016) ; elle n'a pas de domaine, son propre plafond la garde. Les autres noms sont des membres C#.
var horsInventaire = lectures.Inconnus.Where(p => Regex.IsMatch(p.Key, "^[A-Z][A-Z0-9_]+$"))
    .SelectMany(p => p.Value.Select(f => $"{p.Key} dans {f}")).Order(StringComparer.Ordinal).ToList();
Console.WriteLine($"  {"tables hors inventaire",-37} {horsInventaire.Count,5} lectures (plafond {PlafondHorsInventaire,5}) : {string.Join(", ", horsInventaire)}");
Exiger(horsInventaire.Count <= PlafondHorsInventaire,
    $"lectures v2.<TABLE> d'une table absente de l'inventaire : {horsInventaire.Count}, plafond {PlafondHorsInventaire} ({string.Join(", ", horsInventaire.Take(10))})");
if (horsInventaire.Count < PlafondHorsInventaire)
    Console.WriteLine($"     (à baisser) tables hors inventaire : plafond {PlafondHorsInventaire} -> {horsInventaire.Count} dans tests/LecturesV2Check/Program.cs");
var membres = lectures.Inconnus.Where(p => !Regex.IsMatch(p.Key, "^[A-Z][A-Z0-9_]+$")).OrderBy(p => p.Key, StringComparer.Ordinal).ToList();
if (membres.Count > 0)
    Console.WriteLine($"     (information) v2.X du code qui ne sont pas des tables (membres C# d'une variable v2) : " +
                      string.Join(", ", membres.Select(p => p.Key).Take(20)));
var total = lectures.Fichiers.Count;
Console.WriteLine($"  {"total",-37} {lectures.Lecteurs.Count,4} tables lues ; {couples.Count,5} lectures dans {total,4} fichiers");

Console.WriteLine();
Console.WriteLine(echecs.Count == 0
    ? $"VERT : reste {total} fichiers qui lisent le schéma v2 — {string.Join(", ", resume)}, dynamiques {lectures.Dynamiques.Count} f./{dynamiques} occ., " +
      $"hors inventaire {horsInventaire.Count} l."
    : $"ROUGE : {echecs.Count} échec(s) — reste {total} fichiers qui lisent le schéma v2");
return echecs.Count == 0 ? 0 : 1;

// Les lectures d'un domaine absentes du relevé de l'inventaire (colonne « Lue par ») : celles qui font dépasser le plafond.
string Nouvelles(List<(string Fichier, string Table)> siens)
{
    var hors = siens.Where(c => !releveInventaire.Contains(c)).Select(c => $"{c.Table} dans {c.Fichier}").Order(StringComparer.Ordinal).ToList();
    return hors.Count == 0 ? "aucune hors du relevé de l'inventaire" : string.Join(", ", hors.Take(15));
}

async Task<(List<string>? Tables, string Erreur)> TablesDeLaCopieAsync()
{
    var fichier = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RigV3", "donnees-dev.json");
    if (!File.Exists(fichier)) return (null, fichier + " introuvable (la préparer : .\\donnees-dev.ps1)");
    try
    {
        var dev = JsonSerializer.Deserialize<DonneesDev>(await File.ReadAllTextAsync(fichier), new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        if (dev is null || string.IsNullOrWhiteSpace(dev.Serveur) || string.IsNullOrWhiteSpace(dev.Copie))
            return (null, fichier + " : clés « serveur » et « copie » attendues");
        var chaine = new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs())
        {
            DataSource = dev.Serveur, InitialCatalog = dev.Copie, ApplicationIntent = ApplicationIntent.ReadOnly, ConnectTimeout = 15,
        }.ConnectionString;
        BaseJetable.ExigerServeurLocal(chaine);
        await using var cn = new SqlConnection(chaine);
        await cn.OpenAsync();
        await using var cmd = new SqlCommand("SELECT name FROM sys.tables WHERE is_ms_shipped = 0 ORDER BY name", cn);
        await using var r = await cmd.ExecuteReaderAsync();
        var tables = new List<string>();
        while (await r.ReadAsync()) tables.Add(r.GetString(0));
        Console.WriteLine($"     copie de RIG_DEV : {dev.Serveur} / {dev.Copie} ({tables.Count} tables, lecture seule)");
        return (tables, "");
    }
    catch (Exception e) when (e is SqlException or InvalidOperationException or JsonException or IOException)
    {
        return (null, e.Message);
    }
}

/// LES LECTURES INSCRITES NOMMÉMENT (inscrites.tsv : fichier, table, nombre, commit, note) : arrivées après le relevé du 21/12/2026 avec le travail d'un autre
/// plan (plan-e7d4ca9f, puis plan-78e3a1ea réuni par 82c57665), légitimes tant que leur domaine n'est pas au modèle neuf. Elles ne relèvent aucun plafond : la
/// lecture suivante, non inscrite, est refusée. Le lot qui migre leur table les retire du code ET du fichier (le banc refuse une inscription périmée). La table
/// « (dynamique) » : ce nombre d'occurrences du schéma v2 nommé sans sa table.
static (Dictionary<(string Fichier, string Table), string> Nommees, Dictionary<string, int> Dynamiques) LireInscrites(string chemin)
{
    var lignes = File.ReadAllLines(chemin).Skip(1).Where(l => l.Length > 0).Select(l => l.Split('\t')).ToList();
    return (lignes.Where(c => c[1] != "(dynamique)").ToDictionary(c => (c[0], c[1]), c => c[3]),
            lignes.Where(c => c[1] == "(dynamique)").ToDictionary(c => c[0], c => int.Parse(c[2]), StringComparer.Ordinal));
}

static Inventaire LireInventaire(string chemin)
{
    var lignes = new List<LigneInventaire>();
    var illisibles = new List<string>();
    var dansTables = false;
    foreach (var brute in File.ReadLines(chemin))
    {
        if (brute.StartsWith("## ", StringComparison.Ordinal)) { dansTables = brute.Trim() == "## Tables"; continue; }
        if (!dansTables || !brute.StartsWith('|')) continue;
        var cellules = Regex.Split(brute.Trim().Trim('|'), @"(?<!\\)\|").Select(c => c.Trim()).ToArray();
        var nom = cellules[0].Trim('`');
        if (nom is "Table" || cellules[0].StartsWith("---", StringComparison.Ordinal)) continue;
        if (cellules.Length != 5 || !Regex.IsMatch(nom, @"^[A-Za-z_][A-Za-z0-9_]*$")) { illisibles.Add(brute.Length > 80 ? brute[..80] : brute); continue; }
        var lecteurs = Regex.Matches(cellules[3], "`([^`]+)`").Select(m => m.Groups[1].Value).ToHashSet(StringComparer.Ordinal);
        lignes.Add(new LigneInventaire(nom, cellules[1], cellules[4] == "—" ? "" : cellules[4], lecteurs));
    }
    return new Inventaire(lignes, illisibles);
}

sealed record DonneesDev(string Serveur, string Copie);
sealed record LigneInventaire(string Table, string Domaine, string Note, HashSet<string> Lecteurs);
sealed record Inventaire(List<LigneInventaire> Lignes, List<string> Illisibles);

partial class Program
{
    const string NonReprise = "non reprise";

    /// <summary>Les domaines du modèle neuf (plan-ed72ac5b), dans l'ordre où ils passent : lot 4 les référentiels, lots 5 à 9 les autres.</summary>
    static readonly string[] Domaines =
    [
        "référentiels", "dossiers RCS", "procédures collectives et audiences", "facturation", "éditions et échanges", "documents", NonReprise,
    ];

    /// <summary>
    /// LES PLAFONDS : lectures (fichier, table) du code relevées le 21/12/2026 (lot 1), par domaine. Un domaine qui passe au modèle neuf
    /// retire ses lectures et baisse son plafond dans la même livraison, jusqu'à 0. Ne jamais en monter un : une lecture de plus du schéma
    /// v2 est une dépendance de plus à l'ancienne organisation. Référentiels : 0 depuis le lot 4 (schéma ref, REF-001 ; 206 au relevé).
    /// Dossiers RCS : 706 depuis le lot 5 (787 au relevé), 537 depuis le lot 18, 536 à la réunion du plan-78e3a1ea, 340, 326 puis 322 avec le lot 27 (24/12/2026 : les établissements, leurs activités, l'entourage et l'origine du fonds, RCS-010 ; les demandes de casier et les interdictions de gérer, RCS-011 ; les passages au centre de formalités, les notes et les registres scellés, RCS-012, qui font aussi passer « éditions et échanges » de 360 à 350), 386 depuis le lot 26 (23/12/2026 : les inscrits, les non-inscrits, les dirigeants, les bénéficiaires et leurs divergences, RCS-006 à RCS-009, DOC-001) : le dossier, les passages au registre, les dépôts, les exercices,
    /// les événements et les mentions sont dans rcs (RCS-005). 259 depuis le lot 28 (25/12/2026 : les sûretés, le contrat d'appui, les pièces par forme, RCS-013) : il n'y reste que le guichet
    /// (la demande, l'affaire, l'arrivée et leur suite : docs/reconstruction/modele-v3/guichet.md) ; 0 depuis le lot 29 (29/12/2026, RCS-014 à RCS-018). Ce lot a aussi rangé sept tables sous le domaine de leur table cible
    /// (modele-cible.tsv) : DEBITEUR_AUTRE, AUTRE_CHIFFRE et CODE_CHIFFRE aux procédures collectives (10 lectures : 737 -> 747), BRIS_NOTIF, DEBITEUR_TRANSCOD_NUMDEB, CODE_MOTIF_INPI et
    /// DIVERGENCE_DEMAT aux échanges (1 lecture : 347 -> 348) : les mêmes lectures, comptées ailleurs.
    /// Procédures collectives et audiences : 747 avec ces trois tables, 740 (trois lectures de moins avec le lot 18), 743 depuis le lot 6
    /// (831 au relevé) : les 7 tables des audiences et de leurs rôles sont dans pcol (PCOL-001, 88 lectures) ; 567 avec le lot 20 (PCOL-003), 398
    /// depuis le lot 30 (30/12/2026 : les juges, les mandataires, les dirigeants, l'entourage, les intervenants, les établissements et les dépôts d'une procédure,
    /// PCOL-004 à PCOL-007, RCS-219) ; 232 depuis le lot 21 (30/12/2026 : les instances, leurs compositions et leurs codes, PCOL-008, PCOL-009, RCS-019 ; docs/reconstruction/modele-v3/instances.md), 202 avec les codes des parties et des décisions, les notes et les réponses du défendeur (31/12/2026, lot 31, PCOL-010 et PCOL-011), 145 avec les demandes, les décisions et les recours (PCOL-012), 101 avec les parties, leurs avocats et les parties habituelles (PCOL-013, RCS-221) ; 0 depuis le lot 22 (31/12/2026 : les préventions, les créances, les mesures et les chiffres, PCOL-014 à PCOL-017, FAC-001, EDI-220).
    /// Facturation : 349 au relevé ; 163 depuis la première moitié du lot 23 (31/12/2026 : les tarifs et la TVA, les banques et les modes de paiement, les réglages, la comptabilité, les clients et les payeurs,
    /// FAC-002 à FAC-005 ; docs/reconstruction/modele-v3/facturation.md). 0 depuis le lot 7 (31/12/2026 : les factures, leurs lignes, les encaissements, les ventilations et la suite du Trésor, FAC-006 et FAC-007).
    /// Éditions et échanges : 307 avec le lot 24 (01/01/2027 : les lettres recommandées, leur suivi et les statuts de La Poste, les commandes web, EDI-024 et EDI-025), 297 avec les Kbis, les liasses, les avis de l'INSEE et le Tribunal digital (EDI-026), 249 avec les annonces légales et les envois à l'INPI (EDI-027 ; docs/reconstruction/modele-v3/echanges.md).
    /// </summary>
    static readonly Dictionary<string, int> Plafonds = new(StringComparer.Ordinal)
    {
        ["référentiels"] = 0,
        ["dossiers RCS"] = 0,
        ["procédures collectives et audiences"] = 0,
        ["facturation"] = 0,
        ["éditions et échanges"] = 8,
        ["documents"] = 69,
        [NonReprise] = 0,
    };

    /// <summary>Lectures (fichier, table) d'une table du schéma v2 absente de l'inventaire, relevées le 21/12/2026 : v2.RIG_PARAMETRE
    /// (Serveur/Socle/Editions/MoteurModelesHtml.cs), table de la base commune que REC-016 recopie dans le schéma v2.</summary>
    const int PlafondHorsInventaire = 1;

    /// <summary>Occurrences du schéma v2 nommé sans sa table (v2.{table}, préfixe "v2." passé à une requête), relevées le 21/12/2026 (37) ;
    /// 35 après le lot 4 (la fiche du dossier et LectureActeurs lisent les tables de codes du domaine des référentiels dans ref.*) ; 34 après le lot 21 ; 21 après le lot 34 (deux lignes inscrites, celles de ModelesLotUn, sont parties aussi) ; 19 après le lot 35.</summary>
    const int PlafondDynamiques = 19;
}

/// <summary>Le relevé des lectures du schéma v2 dans le code du dépôt.</summary>
sealed class Lectures
{
    /// <summary>La reprise des pieces numerisees, sortie de Serveur/Recopie/ pour lui survivre (lot 8 du plan-30d57fd7, 25/12/2026) : comme avant son deplacement, elle lit RIG v2 par nature
    /// et remplit la GED de la V3 la ou les ecrans la lisent, eux comptes ici. Elle changera de table avec eux (GED_RIG vers doc.Piece, lot 9 du plan-ed72ac5b).</summary>
    const string ReprisePieces = "Serveur/Import/ImportPiecesNumerisees.cs";

    public Dictionary<string, HashSet<string>> Lecteurs { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, int> Dynamiques { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, HashSet<string>> Inconnus { get; } = new(StringComparer.Ordinal);
    public HashSet<string> Fichiers { get; } = new(StringComparer.Ordinal);
    public int FichiersLus { get; private set; }

    // v2.TABLE, v2.[TABLE], [v2].[TABLE] ; pas x.v2.TABLE ni monv2.TABLE.
    private static readonly Regex Nommee = new(@"(?<![\w.$\]])(?:\[v2\]|v2)\.(?:\[(?<t>[A-Za-z_]\w*)\]|(?<t>[A-Za-z_]\w*))", RegexOptions.Compiled);
    // Le schéma sans sa table : v2.{table} et v2.[{nom}] dans une chaîne interpolée, le littéral "v2." (préfixe passé à une requête,
    // "v2." + table) et le littéral "v2" ou N'v2' (SCHEMA_ID(N'v2'), un paramètre schema = "v2"). Pas « comme dans RIG v2. » d'un message.
    private static readonly Regex Dynamique = new(@"(?<![\w.$\]])(?:\[v2\]|v2)\.(?=\[?\{)|(?<=['""])v2\.?(?=['""])", RegexOptions.Compiled);

    /// <summary>Hors champ : les bancs, les outils de reprise et la recopie (lot 10), et les sorties de compilation.</summary>
    private static bool HorsChamp(string relatif)
    {
        var parties = relatif.Split('/');
        if (parties[0] is "tests" or "Outils" or "web" or "docs" || relatif.StartsWith("Serveur/Recopie/", StringComparison.Ordinal) || relatif == ReprisePieces) return true;
        return parties.Any(p => p is "bin" or "obj" or "node_modules" || p.StartsWith("binverif", StringComparison.Ordinal));
    }

    public static Lectures Relever(string depot, IReadOnlySet<string> tables)
    {
        var l = new Lectures();
        foreach (var chemin in Directory.EnumerateFiles(depot, "*.cs", SearchOption.AllDirectories))
        {
            var relatif = Path.GetRelativePath(depot, chemin).Replace('\\', '/');
            if (HorsChamp(relatif)) continue;
            l.FichiersLus++;
            var code = CodeCSharp.SansCommentaires(File.ReadAllText(chemin));
            foreach (Match m in Nommee.Matches(code))
            {
                var t = m.Groups["t"].Value;
                if (tables.Contains(t))
                {
                    if (!l.Lecteurs.TryGetValue(t, out var fs)) l.Lecteurs[t] = fs = new(StringComparer.Ordinal);
                    fs.Add(relatif);
                    l.Fichiers.Add(relatif);
                }
                else
                {
                    if (!l.Inconnus.TryGetValue(t, out var fs)) l.Inconnus[t] = fs = new(StringComparer.Ordinal);
                    fs.Add(relatif);
                }
            }
            var n = Dynamique.Matches(code).Count;
            if (n > 0)
            {
                l.Dynamiques[relatif] = n;
                l.Fichiers.Add(relatif);
            }
        }
        return l;
    }
}
