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
//      dans tout le C# du dépôt hors tests/, Outils/ et Serveur/Recopie/ (la recopie et les outils de reprise lisent la V2 par nature ;
//      le lot 10 les retire). Leur nombre par domaine ne dépasse pas le plafond du domaine (Plafonds ci-dessous) : aucune nouvelle
//      lecture de l'ancienne organisation. Un domaine qui en retire baisse son plafond dans la même livraison (le banc dit à combien).
//      Une lecture arrivée APRÈS le relevé par le travail d'un autre plan est inscrite nommément avec son commit (Inscrites ci-dessous) : elle ne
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

var perimees = Inscrites.Keys.Where(i => !couples.Contains(i)).Select(i => $"{i.Table} dans {i.Fichier}").Order(StringComparer.Ordinal).ToList();
Exiger(perimees.Count == 0, $"chaque lecture inscrite nommément existe encore dans le code (à retirer d'Inscrites : {(perimees.Count == 0 ? "aucune" : string.Join(", ", perimees))})");
foreach (var ((fichier, table), commit) in Inscrites)
    Console.WriteLine($"     (inscrite) {table} dans {fichier} : commit {commit}, jusqu'à la migration du domaine « {domaineDe.GetValueOrDefault(table, "?")} »");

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
    var comptees = siens.Where(c => !Inscrites.ContainsKey(c)).ToList();
    var enPlus = siens.Count - comptees.Count;
    Console.WriteLine($"  {domaine,-37} {tables,4} tables, {tablesLues,4} lues ; {siens.Count,5} lectures (plafond {plafond,5}{(enPlus == 0 ? "" : $" + {enPlus} inscrite(s)")}) dans {fichiers,4} fichiers");
    Exiger(comptees.Count <= plafond, domaine == NonReprise
        ? $"aucune table « non reprise » n'est lue ({string.Join(", ", siens.Select(c => $"{c.Table} dans {c.Fichier}").Take(10))})"
        : $"{domaine} : {comptees.Count} lectures{(enPlus == 0 ? "" : $" et {enPlus} inscrite(s)")}, plafond {plafond}{(comptees.Count > plafond ? " — nouvelles lectures de l'ancienne organisation : " + Nouvelles(comptees) : "")}");
    if (comptees.Count < plafond)
        Console.WriteLine($"     (à baisser) {domaine} : plafond {plafond} -> {comptees.Count} dans tests/LecturesV2Check/Program.cs");
    if (domaine != NonReprise) resume.Add($"{domaine} {fichiers} f./{siens.Count} l.");
}
var dynamiques = lectures.Dynamiques.Values.Sum();
Console.WriteLine($"  {"lectures dynamiques (table non nommée)",-37} {dynamiques,5} occurrences (plafond {PlafondDynamiques,5}) dans {lectures.Dynamiques.Count,4} fichiers");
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
    /// Dossiers RCS : 706 depuis le lot 5 (787 au relevé) : les 15 tables des diligences et relances sont dans rcs (RCS-001) ; le reste du
    /// domaine est à migrer (docs/reconstruction/modele-v3/dossiers-rcs.md § 5). Procédures collectives et audiences : 743 depuis le lot 6
    /// (831 au relevé) : les 7 tables des audiences et de leurs rôles sont dans pcol (PCOL-001, 88 lectures) ; le reste du domaine est à
    /// migrer (docs/reconstruction/modele-v3/audiences.md § 5). Lot 41 du plan-78e3a1ea : 704 et 741, deux lectures de moins chacun -- le lot 6
    /// de ce plan a sorti ARRIVEE et MODE_ARRIVEE de EcritureArrivee.cs, son lot 23 COURRIER_JUDICIAIRE de CourrierJudiciairePcV2.cs et
    /// EtapesMjudV2.cs (vers PlisArrivee.cs et CourriersDuDossier.cs, inscrites ci-dessous).
    /// </summary>
    static readonly Dictionary<string, int> Plafonds = new(StringComparer.Ordinal)
    {
        ["référentiels"] = 0,
        ["dossiers RCS"] = 704,
        ["procédures collectives et audiences"] = 741,
        ["facturation"] = 349,
        ["éditions et échanges"] = 364,
        ["documents"] = 81,
        [NonReprise] = 0,
    };

    /// <summary>
    /// LES LECTURES INSCRITES NOMMÉMENT : arrivées après le relevé du 21/12/2026 avec le travail d'un autre plan, légitimes tant que leur domaine n'est
    /// pas au modèle neuf. (fichier, table) -> le commit qui les a posées. Elles ne relèvent aucun plafond : la lecture suivante, non inscrite, est
    /// refusée. Le lot qui migre leur table les retire du code ET d'ici (le banc refuse une inscription périmée). Plan-e7d4ca9f : lot 1 (d00eac77),
    /// les pièces numérisées de RIG v2 lues dans la GED de la base V3 ; lot 5 (58059fb3), la V3 y range ses documents, liés à leur demande.
    /// Plan-78e3a1ea, lot 4 (ffdb7776) : « Tables de référence » tient les états de PC (et leurs collections) et les types de dépôt AJMJ, qui n'ont
    /// pas de table neuve ; le lot 40 a porté les listes communes dans ref et nommé ces tables, lues jusque-là par « v2.{table} » (des lectures
    /// dynamiques : 48 -> 41). Plan-78e3a1ea, lot 41 (22/12/2026) : les routes du socle commun écrites par les lots 1 à 24 de ce plan (Accueil,
    /// Affaires, Arrivées, Chronologique, Comptes, Courriers, Demandes, Éditions, EnvoiDocuments, Entreprises, Exploitation, Ged, Impression,
    /// Recommandes, Reglages) quand la règle était de lire RIG v2 : 161 lectures, aucune portable (leurs tables V3 du modèle cible -- rcs.Demande,
    /// pcol.Instance, edi.Edition, doc.Document, fac.Facture... -- ne sont pas encore créées ou pas remplies par l'import ; SED-008 et SED-009 gardent
    /// même le fichier dans v2.GED_RIG). Et 21 lectures du plan-2e5c5f29 (MJUD par métier, ordonnances par lot), arrivées sur main après le relevé.
    /// Chaque commit est le plus ancien qui pose v2.<TABLE> dans le fichier (git log -S), contrôlé : son diff l'ajoute, son parent ne l'a pas.
    /// Lot 41, suite : PurgeDemandes, LectureEntreprises et GestesEntreprises lisaient 29 tables par « v2.{table} », « v2.[{table}] », "v2." + table
    /// et SCHEMA_ID(N'v2') (6 lectures dynamiques : 41 -> 35) ; elles les nomment avec leur schéma, et chaque table s'inscrit avec le commit qui a
    /// posé sa lecture dynamique (e67579a7, 0188c0fe : son diff ajoute le nom de la table, son parent n'a pas le fichier).
    /// docs/reconstruction/phase-3-bancs.md (lot 41) en donne le tableau par domaine et par commit.
    /// </summary>
    static readonly Dictionary<(string Fichier, string Table), string> Inscrites = new()
    {
        [("Serveur/Socle/Editions/ProductionV3.cs", "DEMANDE_EDITION")] = "58059fb3",
        [("Serveur/Socle/Editions/ProductionV3.cs", "GED_RIG")] = "58059fb3",
        [("Serveur/Socle/EcransGeneres/PiecesNumerisees.cs", "GED_RIG")] = "d00eac77",
        [("Serveur/Socle/References/CatalogueReferences.cs", "PC_ETAT")] = "ffdb7776",
        [("Serveur/Socle/References/CatalogueReferences.cs", "DEMAT_CFEC_AJMJ_TYPE_DEPOT")] = "ffdb7776",
        [("Serveur/Socle/References/TenueReferences.cs", "PC_ETAT_HISTO")] = "ffdb7776",
        [("Serveur/Socle/References/TenueReferences.cs", "PC_ETAT_SUIVANT")] = "ffdb7776",
        [("Serveur/Socle/References/TenueReferences.cs", "PC_ETAT_DJ_EP")] = "ffdb7776",
        [("Serveur/Socle/References/TenueReferences.cs", "PC_ETAT_SAISIE")] = "ffdb7776",
        // plan-78e3a1ea, lot 1 (SED-001, moteur commun des documents) : 10
        [("Serveur/Socle/Editions/DonneesEdition.cs", "GED_RIG")] = "5e62f6ae",
        [("Serveur/Socle/Editions/DonneesEdition.cs", "MAQUETTE")] = "5e62f6ae",
        [("Serveur/Socle/Editions/DonneesEdition.cs", "PARAM_EDITIONS")] = "5e62f6ae",
        [("Serveur/Socle/Editions/ExtracteursEdition.cs", "CODE_CLOTURE")] = "5e62f6ae",
        [("Serveur/Socle/Editions/ExtracteursEdition.cs", "CODE_SOLUTION")] = "5e62f6ae",
        [("Serveur/Socle/Editions/ExtracteursEdition.cs", "PROCEDURE_COLLECTIVE")] = "5e62f6ae",
        [("Serveur/Socle/Editions/ExtracteursEdition.cs", "TYPE_PC")] = "5e62f6ae",
        [("Serveur/Socle/Editions/MoteurEditions.cs", "DEMANDE")] = "5e62f6ae",
        [("Serveur/Socle/Editions/MoteurEditions.cs", "DEMANDE_EDITION")] = "5e62f6ae",
        [("Serveur/Socle/Editions/MoteurEditions.cs", "GED_RIG")] = "5e62f6ae",
        // plan-78e3a1ea, lot 2 (TRA-001, TRA-002, TRA-021, demandes) : 13
        [("Serveur/Socle/Demandes/GestesDemande.cs", "AFFAIRE")] = "cfbaa5d3",
        [("Serveur/Socle/Demandes/GestesDemande.cs", "DEMANDE")] = "cfbaa5d3",
        [("Serveur/Socle/Demandes/GestesDemande.cs", "LIGNE_RAPP_GENE")] = "cfbaa5d3",
        [("Serveur/Socle/Demandes/LectureDemande.cs", "DEMANDE")] = "cfbaa5d3",
        [("Serveur/Socle/Demandes/LectureDemande.cs", "DEMAT_CFEC_AJMJ")] = "cfbaa5d3",
        [("Serveur/Socle/Demandes/LectureDemande.cs", "DEMAT_DAS")] = "cfbaa5d3",
        [("Serveur/Socle/Demandes/LectureDemande.cs", "DEMAT_DCA")] = "cfbaa5d3",
        [("Serveur/Socle/Demandes/LectureDemande.cs", "DEMAT_LIASSE_CFE")] = "cfbaa5d3",
        [("Serveur/Socle/Demandes/LectureDemande.cs", "DEMAT_TRIBUNAL_DIGITAL_CREFO")] = "cfbaa5d3",
        [("Serveur/Socle/Demandes/LectureDemande.cs", "ENCAISSEMENT")] = "cfbaa5d3",
        [("Serveur/Socle/Demandes/LectureDemande.cs", "ETAT_DEMANDE")] = "cfbaa5d3",
        [("Serveur/Socle/Demandes/LectureDemande.cs", "LIGNE_RAPP_GENE")] = "cfbaa5d3",
        [("Serveur/Socle/Demandes/LectureDemande.cs", "VENTILATION")] = "cfbaa5d3",
        // plan-78e3a1ea, lot 3 (TRA-003, chiffres de l'accueil) : 4
        [("Serveur/Socle/Accueil/ChiffresDuGreffe.cs", "DEMANDE")] = "95605c6b",
        [("Serveur/Socle/Accueil/ChiffresDuGreffe.cs", "DEPOT_RCS")] = "95605c6b",
        [("Serveur/Socle/Accueil/ChiffresDuGreffe.cs", "INSCRIPTION_RCS")] = "95605c6b",
        [("Serveur/Socle/Accueil/ChiffresDuGreffe.cs", "LIGNE_RAPP_GENE")] = "95605c6b",
        // plan-78e3a1ea, lot 4 (TRA-022, listes de référence) : 1
        [("Serveur/Socle/References/TenueReferences.cs", "PC_ETAT")] = "ffdb7776",
        // plan-78e3a1ea, lot 5 (TRA-017, dates de travail) : 3
        [("Serveur/Socle/Reglages/DescriptionGreffe.cs", "NATURE_AFFAIRE")] = "24255910",
        [("Serveur/Socle/Reglages/DescriptionGreffe.cs", "PARAM_EDITIONS")] = "24255910",
        [("Serveur/Socle/Reglages/DescriptionGreffe.cs", "WEB_PARAMETRAGE")] = "24255910",
        // plan-78e3a1ea, lot 6 (TRA-004, arrivées) : 8
        [("Serveur/Socle/Arrivees/PlisArrivee.cs", "AFFAIRE")] = "2c9928e2",
        [("Serveur/Socle/Arrivees/PlisArrivee.cs", "ARRIVEE")] = "2c9928e2",
        [("Serveur/Socle/Arrivees/PlisArrivee.cs", "DEMANDE")] = "2c9928e2",
        [("Serveur/Socle/Arrivees/PlisArrivee.cs", "DEMAT_DAS")] = "2c9928e2",
        [("Serveur/Socle/Arrivees/PlisArrivee.cs", "DEMAT_LIASSE_CFE")] = "2c9928e2",
        [("Serveur/Socle/Arrivees/PlisArrivee.cs", "MODE_ARRIVEE")] = "2c9928e2",
        [("Serveur/Socle/Arrivees/RegistreArrivees.cs", "GED_RIG")] = "2c9928e2",
        [("Serveur/Socle/Arrivees/RegistreArrivees.cs", "MAQUETTE")] = "2c9928e2",
        // plan-78e3a1ea, lot 7 (TRA-006, affaires) : 15
        [("Serveur/Socle/Affaires/LectureAffaires.cs", "AFFAIRE")] = "fe9825c5",
        [("Serveur/Socle/Affaires/LectureAffaires.cs", "ARTICLE_UTILISE")] = "fe9825c5",
        [("Serveur/Socle/Affaires/LectureAffaires.cs", "DEMANDE")] = "fe9825c5",
        [("Serveur/Socle/Affaires/LectureAffaires.cs", "ENCAISSEMENT")] = "fe9825c5",
        [("Serveur/Socle/Affaires/LectureAffaires.cs", "EXPRIMER")] = "fe9825c5",
        [("Serveur/Socle/Affaires/LectureAffaires.cs", "FACTURE")] = "fe9825c5",
        [("Serveur/Socle/Affaires/LectureAffaires.cs", "INSTANCE")] = "fe9825c5",
        [("Serveur/Socle/Affaires/LectureAffaires.cs", "PROCEDURE_COLLECTIVE")] = "fe9825c5",
        [("Serveur/Socle/Affaires/LectureAffaires.cs", "VENTILATION")] = "fe9825c5",
        [("Serveur/Socle/Affaires/RattachementAffaire.cs", "AFFAIRE")] = "fe9825c5",
        [("Serveur/Socle/Affaires/RattachementAffaire.cs", "ARTICLE_UTILISE")] = "fe9825c5",
        [("Serveur/Socle/Affaires/RattachementAffaire.cs", "DEMANDE")] = "fe9825c5",
        [("Serveur/Socle/Affaires/RattachementAffaire.cs", "VENTILATION")] = "fe9825c5",
        [("Serveur/Socle/Demandes/DemandesDuGreffe.cs", "AFFAIRE")] = "fe9825c5",
        [("Serveur/Socle/Demandes/DemandesDuGreffe.cs", "DEMANDE")] = "fe9825c5",
        // plan-78e3a1ea, lot 8 (TRA-009, lettres recommandées) : 9
        [("Serveur/Socle/Recommandes/BordereauxRecommandes.cs", "DEMANDE_EDITION")] = "f1f92e18",
        [("Serveur/Socle/Recommandes/BordereauxRecommandes.cs", "LRAR_INFOS")] = "f1f92e18",
        [("Serveur/Socle/Recommandes/CourriersRevenus.cs", "DEMANDE")] = "f1f92e18",
        [("Serveur/Socle/Recommandes/CourriersRevenus.cs", "DEMANDE_EDITION")] = "f1f92e18",
        [("Serveur/Socle/Recommandes/CourriersRevenus.cs", "MODELE_PROCESSUS")] = "f1f92e18",
        [("Serveur/Socle/Recommandes/LettresRecommandees.cs", "DEMANDE")] = "f1f92e18",
        [("Serveur/Socle/Recommandes/LettresRecommandees.cs", "DEMANDE_EDITION")] = "f1f92e18",
        [("Serveur/Socle/Recommandes/LettresRecommandees.cs", "LRAR_INFOS")] = "f1f92e18",
        [("Serveur/Socle/Recommandes/LettresRecommandees.cs", "PARAM_LRAR_INFOS")] = "f1f92e18",
        // plan-78e3a1ea, lot 9 (TRA-013, courriers) : 13
        [("Serveur/Socle/Courriers/CourriersDuDossier.cs", "COURRIER_JUDICIAIRE")] = "a89bb706",
        [("Serveur/Socle/Courriers/CourriersDuDossier.cs", "GED_RIG")] = "a89bb706",
        [("Serveur/Socle/Courriers/CourriersDuDossier.cs", "INSTANCE")] = "a89bb706",
        [("Serveur/Socle/Courriers/CourriersDuDossier.cs", "MAQUETTE")] = "a89bb706",
        [("Serveur/Socle/Courriers/CourriersDuDossier.cs", "PARAMETRE_EDITION")] = "a89bb706",
        [("Serveur/Socle/Courriers/CourriersDuDossier.cs", "PROCEDURE_COLLECTIVE")] = "a89bb706",
        [("Serveur/Socle/Courriers/EtiquettesDuGreffe.cs", "INSCRIPTION_RCS")] = "a89bb706",
        [("Serveur/Socle/Courriers/EtiquettesDuGreffe.cs", "INSTANCE")] = "a89bb706",
        [("Serveur/Socle/Courriers/EtiquettesDuGreffe.cs", "MANDATAIRE")] = "a89bb706",
        [("Serveur/Socle/Courriers/EtiquettesDuGreffe.cs", "MODE_PRESENTATION")] = "a89bb706",
        [("Serveur/Socle/Courriers/EtiquettesDuGreffe.cs", "PARTIE")] = "a89bb706",
        [("Serveur/Socle/Courriers/EtiquettesDuGreffe.cs", "TYPE_INS_RCS")] = "a89bb706",
        [("Serveur/Socle/Courriers/ExtracteursCourriers.cs", "INSTANCE")] = "a89bb706",
        // plan-78e3a1ea, lot 10 (TRA-015, entreprises et postes) : 15, dont 10 lues jusqu'au lot 41 par v2.[{table}] et "v2." + table
        [("Serveur/Socle/Comptes/PostesAgents.cs", "DEMANDE")] = "0188c0fe",
        [("Serveur/Socle/Comptes/PostesAgents.cs", "SCANNER")] = "0188c0fe",
        [("Serveur/Socle/Comptes/ScannersGreffe.cs", "SCANNER")] = "0188c0fe",
        [("Serveur/Socle/Entreprises/GestesEntreprises.cs", "AVOIR_INSCRIPTION")] = "0188c0fe",
        [("Serveur/Socle/Entreprises/GestesEntreprises.cs", "DEBITEUR_END")] = "0188c0fe",
        [("Serveur/Socle/Entreprises/GestesEntreprises.cs", "EDI_IM_DEBITEUR")] = "0188c0fe",
        [("Serveur/Socle/Entreprises/GestesEntreprises.cs", "EDI_IS_DEBITEUR")] = "0188c0fe",
        [("Serveur/Socle/Entreprises/GestesEntreprises.cs", "PARTIE")] = "0188c0fe",
        [("Serveur/Socle/Entreprises/GestesEntreprises.cs", "PREVENTION")] = "0188c0fe",
        [("Serveur/Socle/Entreprises/GestesEntreprises.cs", "PROCEDURE_COLLECTIVE")] = "0188c0fe",
        [("Serveur/Socle/Entreprises/LectureEntreprises.cs", "DEBITEUR_END")] = "0188c0fe",
        [("Serveur/Socle/Entreprises/LectureEntreprises.cs", "NON_INSCRIT")] = "0188c0fe",
        [("Serveur/Socle/Entreprises/LectureEntreprises.cs", "PARTIE")] = "0188c0fe",
        [("Serveur/Socle/Entreprises/LectureEntreprises.cs", "PREVENTION")] = "0188c0fe",
        [("Serveur/Socle/Entreprises/LectureEntreprises.cs", "PROCEDURE_COLLECTIVE")] = "0188c0fe",
        // plan-78e3a1ea, lot 12 (SED-003, documents produits) : 9
        [("Serveur/Socle/Editions/Suivi/GestesDocumentsProduits.cs", "DEMANDE_EDITION")] = "d6989d61",
        [("Serveur/Socle/Editions/Suivi/GestesDocumentsProduits.cs", "DEMANDE_EDITION_EMAIL")] = "d6989d61",
        [("Serveur/Socle/Editions/Suivi/GestesDocumentsProduits.cs", "DEMANDE_EDITION_SUPPRIMEE")] = "d6989d61",
        [("Serveur/Socle/Editions/Suivi/GestesDocumentsProduits.cs", "GED_RIG")] = "d6989d61",
        [("Serveur/Socle/Editions/Suivi/LectureDocumentsProduits.cs", "DEMANDE")] = "d6989d61",
        [("Serveur/Socle/Editions/Suivi/LectureDocumentsProduits.cs", "DEMANDE_EDITION")] = "d6989d61",
        [("Serveur/Socle/Editions/Suivi/LectureDocumentsProduits.cs", "DEMANDE_EDITION_EMAIL")] = "d6989d61",
        [("Serveur/Socle/Editions/Suivi/LectureDocumentsProduits.cs", "DEMANDE_EDITION_SUPPRIMEE")] = "d6989d61",
        [("Serveur/Socle/Editions/Suivi/LectureDocumentsProduits.cs", "GED_RIG")] = "d6989d61",
        // plan-78e3a1ea, lot 13 (SED-004, impression) : 18
        [("Serveur/Socle/Impression/DeclarationsImprimantes.cs", "DEMANDE_EDITION")] = "3fb8b385",
        [("Serveur/Socle/Impression/DeclarationsImprimantes.cs", "GROUPE_IMPRESSION")] = "3fb8b385",
        [("Serveur/Socle/Impression/DeclarationsImprimantes.cs", "IMPRIMANTE_EDITION")] = "3fb8b385",
        [("Serveur/Socle/Impression/DeclarationsImprimantes.cs", "IMPRIMANTE_PS")] = "3fb8b385",
        [("Serveur/Socle/Impression/DeclarationsImprimantes.cs", "LOT")] = "3fb8b385",
        [("Serveur/Socle/Impression/DeclarationsImprimantes.cs", "TAG_POSTSCRIPT")] = "3fb8b385",
        [("Serveur/Socle/Impression/FilesDifferees.cs", "DEMANDE_EDITION")] = "3fb8b385",
        [("Serveur/Socle/Impression/FilesDifferees.cs", "GROUPE_IMPRESSION")] = "3fb8b385",
        [("Serveur/Socle/Impression/FilesDifferees.cs", "IMPRIMANTE_EDITION")] = "3fb8b385",
        [("Serveur/Socle/Impression/FilesDifferees.cs", "LOT")] = "3fb8b385",
        [("Serveur/Socle/Impression/ImprimeurGroupes.cs", "DEMANDE_EDITION")] = "3fb8b385",
        [("Serveur/Socle/Impression/ImprimeurGroupes.cs", "GED_RIG")] = "3fb8b385",
        [("Serveur/Socle/Impression/ImprimeurGroupes.cs", "GROUPE_IMPRESSION")] = "3fb8b385",
        [("Serveur/Socle/Impression/ImprimeurGroupes.cs", "IMPRIMANTE_EDITION")] = "3fb8b385",
        [("Serveur/Socle/Impression/LotsEtGroupes.cs", "DEMANDE_EDITION")] = "3fb8b385",
        [("Serveur/Socle/Impression/LotsEtGroupes.cs", "GROUPE_IMPRESSION")] = "3fb8b385",
        [("Serveur/Socle/Impression/LotsEtGroupes.cs", "LOT")] = "3fb8b385",
        [("Serveur/Socle/Impression/RetenuesPaperCut.cs", "IMPRIMANTE_EDITION")] = "3fb8b385",
        // plan-78e3a1ea, lot 14 (SED-008, envoi par courriel) : 5
        [("Contrats/Socle/EnvoiDocuments.cs", "DEMANDE_EDITION_EMAIL")] = "97ef877f",
        [("Serveur/Socle/EnvoiDocuments/EnvoiDesDocuments.cs", "DEMANDE_EDITION")] = "97ef877f",
        [("Serveur/Socle/EnvoiDocuments/EnvoiDesDocuments.cs", "GED_RIG")] = "97ef877f",
        [("Serveur/Socle/EnvoiDocuments/FileCourriels.cs", "DEMANDE_EDITION")] = "97ef877f",
        [("Serveur/Socle/EnvoiDocuments/FileCourriels.cs", "DEMANDE_EDITION_EMAIL")] = "97ef877f",
        // plan-78e3a1ea, lot 15 (SED-009, GED du greffe) : 20
        [("Serveur/Socle/Ged/ClasseurJudiciaire.cs", "DECISION_JUDICIAIRE")] = "ec428ec6",
        [("Serveur/Socle/Ged/ClasseurJudiciaire.cs", "DEMANDE_EDITION_EMAIL")] = "ec428ec6",
        [("Serveur/Socle/Ged/ClasseurJudiciaire.cs", "GED_RIG")] = "ec428ec6",
        [("Serveur/Socle/Ged/ClasseurJudiciaire.cs", "INSTANCE")] = "ec428ec6",
        [("Serveur/Socle/Ged/ClasseurJudiciaire.cs", "MESURE")] = "ec428ec6",
        [("Serveur/Socle/Ged/ClasseurJudiciaire.cs", "PREVENTION")] = "ec428ec6",
        [("Serveur/Socle/Ged/ClasseurJudiciaire.cs", "PROCEDURE_COLLECTIVE")] = "ec428ec6",
        [("Serveur/Socle/Ged/ClasseurJudiciaire.cs", "TYPE_DECISION")] = "ec428ec6",
        [("Serveur/Socle/Ged/ClasseurJudiciaire.cs", "VIDIGED_DJ")] = "ec428ec6",
        [("Serveur/Socle/Ged/ClasseurJudiciaire.cs", "VIDIGED_INDEX")] = "ec428ec6",
        [("Serveur/Socle/Ged/ControleStockage.cs", "GED_RIG")] = "ec428ec6",
        [("Serveur/Socle/Ged/GedGreffe.cs", "DEMANDE_EDITION")] = "ec428ec6",
        [("Serveur/Socle/Ged/GedGreffe.cs", "GED_RIG")] = "ec428ec6",
        [("Serveur/Socle/Ged/GedGreffe.cs", "INSTANCE")] = "ec428ec6",
        [("Serveur/Socle/Ged/GedGreffe.cs", "MESURE")] = "ec428ec6",
        [("Serveur/Socle/Ged/GedGreffe.cs", "PREVENTION")] = "ec428ec6",
        [("Serveur/Socle/Ged/GedGreffe.cs", "PROCEDURE_COLLECTIVE")] = "ec428ec6",
        [("Serveur/Socle/Ged/GedGreffe.cs", "VIDIGED_HISTO")] = "ec428ec6",
        [("Serveur/Socle/Ged/GedGreffe.cs", "VIDIGED_INDEX")] = "ec428ec6",
        [("Serveur/Socle/Ged/GedGreffe.cs", "VIDIGED_PARAMETRAGE")] = "ec428ec6",
        // plan-78e3a1ea, lot 16 (SED-017, lettres à facturer) : 7
        [("Serveur/Socle/Chronologique/LettresAFacturer.cs", "DEMANDE")] = "c6eb09d9",
        [("Serveur/Socle/Chronologique/LettresAFacturer.cs", "RECLAMATION_REFUS_A_FACTURER")] = "c6eb09d9",
        [("Serveur/Socle/Chronologique/RegistreChronologique.cs", "GED_RIG")] = "c6eb09d9",
        [("Serveur/Socle/Chronologique/RegistreChronologique.cs", "INSCRIPTION_RCS")] = "c6eb09d9",
        [("Serveur/Socle/Chronologique/RegistreChronologique.cs", "MAQUETTE")] = "c6eb09d9",
        [("Serveur/Socle/Chronologique/RegistreChronologique.cs", "REGISTRE_AUTHENTIQUE")] = "c6eb09d9",
        [("Serveur/Socle/Chronologique/RegistreChronologique.cs", "TYPE_INS_RCS")] = "c6eb09d9",
        // plan-78e3a1ea, lot 17 (SED-015, SED-016, outre-mer et purge) : 38, dont 19 lues jusqu'au lot 41 par v2.{table} et SCHEMA_ID(N'v2')
        [("Serveur/Socle/Exploitation/PurgeDemandes.cs", "ARTICLE_UTILISE")] = "e67579a7",
        [("Serveur/Socle/Exploitation/PurgeDemandes.cs", "BORDEREAU")] = "e67579a7",
        [("Serveur/Socle/Exploitation/PurgeDemandes.cs", "DEMANDE")] = "e67579a7",
        [("Serveur/Socle/Exploitation/PurgeDemandes.cs", "DEMANDE_EDITION")] = "e67579a7",
        [("Serveur/Socle/Exploitation/PurgeDemandes.cs", "DEMANDE_EDITION_EMAIL")] = "e67579a7",
        [("Serveur/Socle/Exploitation/PurgeDemandes.cs", "DEMANDE_EDITION_EMAIL_HISTO")] = "e67579a7",
        [("Serveur/Socle/Exploitation/PurgeDemandes.cs", "DEMANDE_EDITION_HISTO")] = "e67579a7",
        [("Serveur/Socle/Exploitation/PurgeDemandes.cs", "DEMANDE_EDITION_SUPPRIMEE")] = "e67579a7",
        [("Serveur/Socle/Exploitation/PurgeDemandes.cs", "DEMANDE_EDITION_TRIBUNAL_DIGITAL")] = "e67579a7",
        [("Serveur/Socle/Exploitation/PurgeDemandes.cs", "DEMANDE_EMAIL")] = "e67579a7",
        [("Serveur/Socle/Exploitation/PurgeDemandes.cs", "DEMAT_CFEC_AJMJ")] = "e67579a7",
        [("Serveur/Socle/Exploitation/PurgeDemandes.cs", "DEMAT_CFEC_AJMJ_VIDIGED")] = "e67579a7",
        [("Serveur/Socle/Exploitation/PurgeDemandes.cs", "DEMAT_CFEC_DMNED")] = "e67579a7",
        [("Serveur/Socle/Exploitation/PurgeDemandes.cs", "DEMAT_DAS")] = "e67579a7",
        [("Serveur/Socle/Exploitation/PurgeDemandes.cs", "DEMAT_DCA")] = "e67579a7",
        [("Serveur/Socle/Exploitation/PurgeDemandes.cs", "DEMAT_LIASSE_CFE")] = "e67579a7",
        [("Serveur/Socle/Exploitation/PurgeDemandes.cs", "DEMAT_NOTIF")] = "e67579a7",
        [("Serveur/Socle/Exploitation/PurgeDemandes.cs", "DEMAT_RSM")] = "e67579a7",
        [("Serveur/Socle/Exploitation/PurgeDemandes.cs", "DOCUMENT_DOSSIER")] = "e67579a7",
        [("Serveur/Socle/Exploitation/PurgeDemandes.cs", "ELEMENT_FUSION")] = "e67579a7",
        [("Serveur/Socle/Exploitation/PurgeDemandes.cs", "EVENEMENT_ATTENDU")] = "e67579a7",
        [("Serveur/Socle/Exploitation/PurgeDemandes.cs", "EVENEMENT_ATTENDU_DETAIL")] = "e67579a7",
        [("Serveur/Socle/Exploitation/PurgeDemandes.cs", "EXPRIMER")] = "e67579a7",
        [("Serveur/Socle/Exploitation/PurgeDemandes.cs", "FACTURE")] = "e67579a7",
        [("Serveur/Socle/Exploitation/PurgeDemandes.cs", "GED_RIG")] = "e67579a7",
        [("Serveur/Socle/Exploitation/PurgeDemandes.cs", "INDUIRE")] = "e67579a7",
        [("Serveur/Socle/Exploitation/PurgeDemandes.cs", "INFO_DESTINATAIRE")] = "e67579a7",
        [("Serveur/Socle/Exploitation/PurgeDemandes.cs", "LETTRE_RECOMMANDEE")] = "e67579a7",
        [("Serveur/Socle/Exploitation/PurgeDemandes.cs", "LIGNE_EDITION")] = "e67579a7",
        [("Serveur/Socle/Exploitation/PurgeDemandes.cs", "LIGNE_RAPP_GENE")] = "e67579a7",
        [("Serveur/Socle/Exploitation/PurgeDemandes.cs", "MAQUETTE")] = "e67579a7",
        [("Serveur/Socle/Exploitation/PurgeDemandes.cs", "PARAPHE")] = "e67579a7",
        [("Serveur/Socle/Exploitation/PurgeDemandes.cs", "PRECISER_SELECTION")] = "e67579a7",
        [("Serveur/Socle/Exploitation/PurgeDemandes.cs", "RECLAMATION_REFUS_A_FACTURER")] = "e67579a7",
        [("Serveur/Socle/Exploitation/PurgeDemandes.cs", "REGISTRE_AUTHENTIQUE")] = "e67579a7",
        [("Serveur/Socle/Exploitation/PurgeDemandes.cs", "SIREN_EN_LIGNE")] = "e67579a7",
        [("Serveur/Socle/Exploitation/PurgeDemandes.cs", "VENTILATION")] = "e67579a7",
        [("Serveur/Socle/Exploitation/PurgeDemandes.cs", "VIDIGED_INDEX_TMP_OCR")] = "e67579a7",
        // plan-78e3a1ea, lot 24 (TRA-013, courrier de la barre) : 2
        [("Serveur/Socle/Courriers/CourriersDuDossier.cs", "DEMANDE")] = "f1da50b8",
        [("Serveur/Socle/Courriers/CourriersDuDossier.cs", "DEMANDE_EDITION")] = "f1da50b8",
        // plan-2e5c5f29, lot 3 (ordonnances du juge-commissaire) : 13
        [("Serveur/Socle/EcransGeneres/CreationV2.cs", "CHEF_DEMANDE")] = "e67b938f",
        [("Serveur/Socle/EcransGeneres/EcrivainOrdonnancesJugeCommissaire.cs", "DECISION_JUDICIAIRE")] = "e67b938f",
        [("Serveur/Socle/EcransGeneres/EcrivainOrdonnancesJugeCommissaire.cs", "INSTANCE")] = "e67b938f",
        [("Serveur/Socle/EcransGeneres/EtapesInstanceV2.cs", "DOSSIER_DEMANDE")] = "e67b938f",
        [("Serveur/Socle/EcransGeneres/LecteurOrdonnancesJugeCommissaire.cs", "CODE_AFFAIRE")] = "e67b938f",
        [("Serveur/Socle/EcransGeneres/LecteurOrdonnancesJugeCommissaire.cs", "CREANCE_TRANSITOIRE")] = "e67b938f",
        [("Serveur/Socle/EcransGeneres/LecteurOrdonnancesJugeCommissaire.cs", "DECISION_JUDICIAIRE")] = "e67b938f",
        [("Serveur/Socle/EcransGeneres/LecteurOrdonnancesJugeCommissaire.cs", "DEMANDE")] = "e67b938f",
        [("Serveur/Socle/EcransGeneres/LecteurOrdonnancesJugeCommissaire.cs", "DOSSIER_DEMANDE")] = "e67b938f",
        [("Serveur/Socle/EcransGeneres/LecteurOrdonnancesJugeCommissaire.cs", "INSTANCE")] = "e67b938f",
        [("Serveur/Socle/EcransGeneres/LecteurOrdonnancesJugeCommissaire.cs", "JUGE")] = "e67b938f",
        [("Serveur/Socle/EcransGeneres/LecteurOrdonnancesJugeCommissaire.cs", "PARTIE")] = "e67b938f",
        [("Serveur/Socle/EcransGeneres/LecteurOrdonnancesJugeCommissaire.cs", "PROCEDURE_COLLECTIVE")] = "e67b938f",
        // plan-2e5c5f29, lot 4 (ordonnances présidentielles) : 6
        [("Serveur/Socle/EcransGeneres/LecteurInjonctionsBeneficiaires.cs", "TYPE_DECISION")] = "95359899",
        [("Serveur/Socle/EcransGeneres/LecteurInjonctionsComptesAnnuels.cs", "TYPE_DECISION")] = "95359899",
        [("Serveur/Socle/EcransGeneres/OrdonnancesPresidentV2.cs", "DECISION_JUDICIAIRE")] = "95359899",
        [("Serveur/Socle/EcransGeneres/OrdonnancesPresidentV2.cs", "DEMANDE")] = "95359899",
        [("Serveur/Socle/EcransGeneres/OrdonnancesPresidentV2.cs", "DOSSIER_DEMANDE")] = "95359899",
        [("Serveur/Socle/EcransGeneres/OrdonnancesPresidentV2.cs", "INSTANCE")] = "95359899",
        // plan-2e5c5f29, lot 5 : 1
        [("Serveur/Socle/EcransGeneres/LecteurOrdonnancesJugeCommissaire.cs", "NATURE_AFFAIRE")] = "2762c94e",
        // plan-2e5c5f29, lot 7 : 1
        [("Serveur/Socle/EcransGeneres/OrdonnancesPresidentV2.cs", "FACTURE")] = "025c4238",
    };

    /// <summary>Lectures (fichier, table) d'une table du schéma v2 absente de l'inventaire, relevées le 21/12/2026 : v2.RIG_PARAMETRE
    /// (Serveur/Socle/Editions/MoteurModelesHtml.cs), table de la base commune que REC-016 recopie dans le schéma v2.</summary>
    const int PlafondHorsInventaire = 1;

    /// <summary>Occurrences du schéma v2 nommé sans sa table (v2.{table}, préfixe "v2." passé à une requête), relevées le 21/12/2026 (37) ;
    /// 35 après le lot 4 (la fiche du dossier et LectureActeurs lisent les tables de codes du domaine des référentiels dans ref.*). Les routes du
    /// plan-78e3a1ea en avaient ajouté 13 (48 au 22/12/2026) : le lot 40 du plan en a nommé 7, son lot 41 les 6 dernières (PurgeDemandes,
    /// LectureEntreprises, GestesEntreprises) ; le compte est revenu à 35, les 35 du relevé.</summary>
    const int PlafondDynamiques = 35;
}

/// <summary>Le relevé des lectures du schéma v2 dans le code du dépôt.</summary>
sealed class Lectures
{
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
        if (parties[0] is "tests" or "Outils" or "web" or "docs" || relatif.StartsWith("Serveur/Recopie/", StringComparison.Ordinal)) return true;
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
