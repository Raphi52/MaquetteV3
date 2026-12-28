using System.Data;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using RigV3.Base;
using RigV3.Serveur.Recopie;
using RigV3.Serveur.Socle.Echanges;

// Banc des BASES COMMUNES de l'ancien RIG dans la V3 (lot 3 du plan « Copie de dev de RIG v3 enrichie », plan-a07e514f, 29/11/2026).
//   1. LE SCHEMA : chaque table du schema commun (Base\migrations\REC-001_base-commune.sql) a les colonnes de sa classe generee de
//      RIG v2 (« Champs X de type T NULL/NOT NULL dans la BD »), une par une -- sources lues dans D:\RigApplication (ou RIGV2_SOURCES) ;
//   2. LA REPRISE (Serveur\Recopie\RepriseCommune.cs) depuis des bases V2 d'ESSAI du poste, designees par REGLAGE (configuration en
//      memoire, puis variables d'environnement) : chaque table copiee, ses lignes relues et COMPAREES UNE A UNE a la source par le
//      banc lui-meme (valeurs, NULL, textes de plus de 8 000 caracteres, binaires, identifiants gardes), le journal commun.Reprise ;
//      puis les refus et leurs jumeaux : famille non reglee / reglee, table absente / presente, colonne manquante / complete, valeur
//      trop longue / a la taille, colonne en trop nommee / aucune ; une V3 modifiee apres coup : ecart vu / aucun ecart avant ;
//      enfin le programme qui lit ces reglages et la lance (« RigV3.Transfert commun »), ses refus et leur jumeau ;
//   3. LES LECTURES (Serveur\Recopie\LectureCommune.cs) sur les jeux du banc des ecrans (tests\EcransGeneresBaseCheck\Jeux\Communs) :
//      chaque filtre de la V2 et son jumeau, l'ordre de la V2, le greffe de la base.
// Il ne lit AUCUN serveur de la V2 : les tables reprises n'existent qu'en production (COMMUN_RIG de SQL-PROD), que ce lot n'a pas le
// droit de lire ; ses bases V2 sont des BaseJetable du SQL Server du poste. Il lui faut « docker compose up -d ».

Console.OutputEncoding = Encoding.UTF8;
var racine = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../"));
var echecs = new List<string>();
void Exiger(bool ok, string quoi)
{
    Console.WriteLine((ok ? "OK   " : "ECHEC") + " : " + quoi);
    if (!ok) echecs.Add(quoi);
}
var jour = DateTime.Today;
const string Greffe = "9201";
var migrations = Path.Combine(racine, "Base", "migrations");
// Les tables du schema commun : REC-001_base-commune.sql, puis celles des migrations qui en ajoutent (une migration jouee ne se modifie
// plus : REC-013_vidiged-base.sql, le catalogue VidiGED du lot 20 du plan-0b5d53ce).
var texteMigration = string.Join(Environment.NewLine, Directory.GetFiles(migrations, "REC-*.sql").Order(StringComparer.Ordinal)
    .Select(f => File.ReadAllText(f)).Where(t => t.Contains("CREATE TABLE commun.", StringComparison.Ordinal)));

async Task Executer(string connexion, string sql, params (string Nom, object? Valeur)[] p)
{
    await using var cn = new SqlConnection(connexion);
    await cn.OpenAsync();
    await using var cmd = new SqlCommand(sql, cn) { CommandTimeout = 120 };
    // Un binaire NULL doit partir en varbinary : AddWithValue(DBNull) l'enverrait en nvarchar, que SQL Server refuse (erreur 257).
    foreach (var (nom, valeur) in p)
        cmd.Parameters.Add(valeur is byte[] or BinaireNul
            ? new SqlParameter(nom, SqlDbType.VarBinary, -1) { Value = valeur as byte[] ?? (object)DBNull.Value }
            : new SqlParameter(nom, valeur ?? DBNull.Value));
    await cmd.ExecuteNonQueryAsync();
}
async Task<object?> Valeur(string connexion, string sql)
{
    await using var cn = new SqlConnection(connexion);
    await cn.OpenAsync();
    await using var cmd = new SqlCommand(sql, cn);
    var v = await cmd.ExecuteScalarAsync();
    return v is DBNull ? null : v;
}
async Task<List<object?[]>> Lignes(string connexion, string sql)
{
    await using var cn = new SqlConnection(connexion);
    await cn.OpenAsync();
    await using var cmd = new SqlCommand(sql, cn) { CommandTimeout = 120 };
    await using var r = await cmd.ExecuteReaderAsync();
    var l = new List<object?[]>();
    while (await r.ReadAsync())
    {
        var v = new object?[r.FieldCount];
        for (var i = 0; i < r.FieldCount; i++) v[i] = r.IsDBNull(i) ? null : r.GetValue(i);
        l.Add(v);
    }
    return l;
}

// Les colonnes d'une table : nom, type ecrit comme la V2 l'ecrit (« varchar(400) », « varchar(max) », « int »), NULL ou non.
async Task<List<(string Nom, string Type, bool Null)>> Colonnes(string connexion, string schema, string table)
    => (await Lignes(connexion, $"""
        SELECT c.name, t.name, c.max_length, c.is_nullable FROM sys.columns AS c JOIN sys.types AS t ON t.user_type_id = c.user_type_id
        WHERE c.object_id = OBJECT_ID(N'{schema}.{table}') ORDER BY c.column_id
        """)).Select(r =>
    {
        var type = (string)r[1]!;
        var longueur = Convert.ToInt32(r[2]);
        if (type is "varchar" or "varbinary" or "char" or "binary") type += longueur == -1 ? "(max)" : $"({longueur})";
        else if (type is "nvarchar" or "nchar") type += longueur == -1 ? "(max)" : $"({longueur / 2})";
        return ((string)r[0]!, type, (bool)r[3]!);
    }).ToList();

// ============================================================ 1. LE SCHEMA, CONTRE LES CLASSES DE RIG v2

await using var schemaV3 = await BaseJetable.CreerAsync("RepComSchema");
await Migrateur.AppliquerAsync(schemaV3.Connexion, migrations);
Exiger(RepriseCommune.Tables.Select(t => t.Nom).Order().SequenceEqual(
        (await Lignes(schemaV3.Connexion, "SELECT t.name FROM sys.tables AS t WHERE t.schema_id = SCHEMA_ID(N'commun') AND t.name <> N'Reprise'"))
        .Select(r => (string)r[0]!).Order()),
    $"schema : les {RepriseCommune.Tables.Count} tables de RepriseCommune.Tables sont celles du schema commun (hors journal), ni plus ni moins");
Exiger(await Valeur(schemaV3.Connexion, "SELECT COUNT(*) FROM sys.tables WHERE schema_id = SCHEMA_ID('v2')") is 0,
    "schema : la migration ne cree aucune table v2 (v2 = ce que le transfert de la base du greffe ecrit, RecopieTransfertCheck)");

var sourcesV2 = Environment.GetEnvironmentVariable("RIGV2_SOURCES") is { Length: > 0 } s ? s : @"D:\RigApplication";
string Classe(TableCommune t) => Path.Combine(sourcesV2, "Source", "Outils", "DLL", t.Nom switch
{
    var n when n.StartsWith("WIKI_", StringComparison.Ordinal) => Path.Combine("RigBaseWiki", "WIKI", n + ".cs"),
    var n when n.StartsWith("CONTROLE_VIDIGED", StringComparison.Ordinal) => Path.Combine("RigBaseGreffe", "GREFFE", n + ".cs"),
    var n => Path.Combine("RigTools", "SQL", "COMMON", n + ".cs"),
});
// La seule difference voulue : les deux mots de passe du catalogue VidiGED restent dans RIG v2 (migration SOC-118, SOC-001 CA08).
string[] motsDePasseV2 = ["VIDB_PWD_BD", "VIDB_PWD_DIRECT"];
if (!Directory.Exists(sourcesV2))
    Console.WriteLine($"NON VERIFIE : sources de RIG v2 absentes ({sourcesV2}, RIGV2_SOURCES) -- le schema n'est pas compare aux classes de la V2");
else
    foreach (var t in RepriseCommune.Tables)
    {
        var fichier = Classe(t);
        if (!File.Exists(fichier)) { Exiger(false, $"schema {t.Nom} : classe V2 introuvable ({fichier})"); continue; }
        var v2 = Regex.Matches(File.ReadAllText(fichier, Encoding.Latin1), @"Champs (\w+) de type (.+?) (NOT NULL|NULL) dans la BD")
            .Select(m => (Nom: m.Groups[1].Value, Type: AuxRegles(m.Groups[2].Value.Trim()), Null: m.Groups[3].Value == "NULL"))
            .OrderBy(c => c.Nom, StringComparer.Ordinal).ToList();
        var enV3 = (await Colonnes(schemaV3.Connexion, "commun", t.Nom)).OrderBy(c => c.Nom, StringComparer.Ordinal).ToList();
        if (t.Nom == "VIDIGED_BASE")
            Exiger(motsDePasseV2.All(m => v2.Any(c => c.Nom == m) && enV3.All(c => c.Nom != m)), "schema VIDIGED_BASE : la V3 ne garde aucun des deux mots de passe de RIG v2");
        var ecarts = v2.Where(c => !motsDePasseV2.Contains(c.Nom)).Except(enV3).Select(c => $"V2 {c.Nom} {c.Type} {(c.Null ? "NULL" : "NOT NULL")}")
            .Concat(enV3.Except(v2).Select(c => $"V3 {c.Nom} {c.Type} {(c.Null ? "NULL" : "NOT NULL")}")).ToList();
        Exiger(v2.Count > 0 && ecarts.Count == 0,
            $"schema {t.Nom} : {enV3.Count} colonnes, chacune du nom, du NULL et du type de sa classe V2 mis aux regles du modele neuf ({Path.GetFileName(fichier)}) {string.Join(" ; ", ecarts)}");
    }

// Le type V2 tel que SOC-901_regles-modele-commun l'a mis aux regles (docs/reconstruction/modele-v3/regles.md), ecrit comme Colonnes l'ecrit.
static string AuxRegles(string typeV2)
{
    var m = Regex.Match(typeV2, @"^(?<t>\w+)(?:\((?<n>max|\d+)\))?$");
    var (t, n) = (m.Groups["t"].Value, m.Groups["n"].Value);
    return t switch
    {
        "varchar" => n == "max" || (int.TryParse(n, out var l) && l > 4000) ? "nvarchar(max)" : $"nvarchar({n})",
        "char" => $"nchar({n})",
        "text" or "ntext" => "nvarchar(max)",
        "datetime" or "smalldatetime" => "datetime2",
        "float" or "real" or "money" or "smallmoney" => "decimal",
        _ => typeV2,
    };
}

// ============================================================ 2. LA REPRISE, DEPUIS DES BASES V2 D'ESSAI DESIGNEES PAR REGLAGE

// Les tables V2 d'essai : le texte de la migration, au schema dbo (une base V2 n'a que dbo), sans le journal de la V3.
var tablesSql = Regex.Split(texteMigration, @"(?=CREATE TABLE commun\.)")
    .Where(b => b.StartsWith("CREATE TABLE commun.", StringComparison.Ordinal))
    .Select(b => (Nom: Regex.Match(b, @"^CREATE TABLE commun\.(\w+)").Groups[1].Value, Sql: b.Replace("commun.", "dbo.")))
    .Where(b => b.Nom != "Reprise")
    .ToDictionary(b => b.Nom, b => b.Sql);
async Task CreerTablesV2(string connexion, Func<TableCommune, bool> quelles)
{
    foreach (var t in RepriseCommune.Tables.Where(quelles)) await Executer(connexion, tablesSql[t.Nom]);
}

// Des lignes de chaque sorte de valeur, a partir de chaque colonne de la table : cles a trous (les identifiants V2 doivent etre
// gardes), NULL une ligne sur trois, un texte (max) de plus de 8 000 caracteres, un texte a la taille exacte de sa colonne, des
// caracteres accentues, des binaires (dont 70 000 octets), des dates aux millisecondes de datetime, des GUID.
int[] cles = [1001, 1003, 1010, 1011, 1500, 2000, 2001];
async Task Remplir(string connexion, TableCommune t, int decalage = 0)
{
    var colonnes = await Colonnes(connexion, "dbo", t.Nom);
    var liste = string.Join(", ", colonnes.Select(c => $"[{c.Nom}]"));
    var valeurs = string.Join(", ", colonnes.Select((_, i) => $"@p{i}"));
    for (var n = 0; n < cles.Length; n++)
    {
        var p = new List<(string, object?)>();
        for (var i = 0; i < colonnes.Count; i++)
        {
            var (nom, type, nullable) = colonnes[i];
            object? v;
            if (nom == t.Cle) v = cles[n];
            else if (nullable && n % 3 == 2) v = type == "varbinary(max)" ? BinaireNul.Valeur : null;
            else v = type switch
            {
                "int" => n * 13 + 1 + decalage,
                "bit" => n % 2 == 0,
                // float (RIG_PARAMETRE.PARAM_VALEUR_FLOAT, REC-016 ; lot 39) : une valeur non entiere, relue a l'identique (double).
                "float" => n * 1.25 + decalage + 0.5,
                "datetime" => new DateTime(2026, 1, 1).AddHours(n * 5 + decalage).AddMilliseconds(n * 10 + 3),
                "uniqueidentifier" => new Guid(n + 1, (short)decalage, 7, 1, 2, 3, 4, 5, 6, 7, 8),
                "varbinary(max)" => Enumerable.Range(0, n == 3 ? 70_000 : n * 100 + 1).Select(k => (byte)((k + n + decalage) % 256)).ToArray(),
                "varchar(max)" => n == 0 ? new string('x', 9_000) + "é" : $"Café n°{n + decalage} : texte long",
                _ when type.StartsWith("varchar(", StringComparison.Ordinal) => Texte(int.Parse(type[8..^1]), n, decalage),
                _ => throw new InvalidOperationException($"type non prevu par le banc : {t.Nom}.{nom} {type}"),
            };
            p.Add(($"@p{i}", v));
        }
        await Executer(connexion, $"SET IDENTITY_INSERT dbo.[{t.Nom}] ON; INSERT INTO dbo.[{t.Nom}] ({liste}) VALUES ({valeurs}); " +
                                  $"SET IDENTITY_INSERT dbo.[{t.Nom}] OFF;", p.ToArray());
    }
}
static string Texte(int taille, int n, int decalage)
{
    var t = n == 1 ? new string('é', taille) : $"Été {n + decalage}";   // la ligne 1 remplit sa colonne au caractere pres
    return t.Length > taille ? t[..taille] : t;
}

// Le banc compare LUI-MEME chaque ligne (sans passer par RepriseCommune.ComparerAsync) : memes cles, memes valeurs, une par une.
async Task<List<string>> Comparer(string source, string v3, TableCommune t)
{
    var colonnes = string.Join(", ", (await Colonnes(v3, "commun", t.Nom)).Select(c => $"[{c.Nom}]"));
    var a = await Lignes(source, $"SELECT {colonnes} FROM dbo.[{t.Nom}] ORDER BY [{t.Cle}]");
    var b = await Lignes(v3, $"SELECT {colonnes} FROM commun.[{t.Nom}] ORDER BY [{t.Cle}]");
    var ecarts = new List<string>();
    if (a.Count != b.Count) ecarts.Add($"{a.Count} lignes source, {b.Count} V3");
    for (var i = 0; i < Math.Min(a.Count, b.Count); i++)
        for (var j = 0; j < a[i].Length; j++)
        {
            var egal = (a[i][j], b[i][j]) switch
            {
                (byte[] x, byte[] y) => x.AsSpan().SequenceEqual(y),
                // float de la source, decimal(38,12) dans commun (SOC-901_regles-modele-commun) : a l'echelle de la colonne V3.
                (double x, decimal y) => decimal.Round((decimal)x, y.Scale) == y,
                var (x, y) => Equals(x, y),
            };
            if (!egal) ecarts.Add($"ligne {i}, colonne {j}");
        }
    return ecarts;
}

await using var communV2 = await BaseJetable.CreerAsync("RepComV2");
await using var wikiV2 = await BaseJetable.CreerAsync("RepComWiki");
await using var v3 = await BaseJetable.CreerAsync("RepComV3");
await Migrateur.AppliquerAsync(v3.Connexion, migrations);
static bool EstWiki(TableCommune t) => t.Famille == FamilleCommune.Wiki;
await CreerTablesV2(communV2.Connexion, t => !EstWiki(t));
await CreerTablesV2(wikiV2.Connexion, EstWiki);
foreach (var t in RepriseCommune.Tables) await Remplir(EstWiki(t) ? wikiV2.Connexion : communV2.Connexion, t);
// Une V2 qui a derive : une colonne de plus dans dbo.REQUETE de la source (nommee au bilan, pas reprise).
await Executer(communV2.Connexion, "ALTER TABLE dbo.REQUETE ADD REQ_EN_TROP int NULL;");

// 2a. Le reglage, par la configuration : la base commune et la base WIKI, la base d'impression non reglee (= la base commune).
var reglages = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
{
    [SourcesCommunes.ReglageCommun] = communV2.Connexion,
    [SourcesCommunes.ReglageWiki] = wikiV2.Connexion,
}).Build();
var sources = SourcesCommunes.DepuisReglages(reglages);
Exiger(sources.Commun == communV2.Connexion && sources.Impression == communV2.Connexion && sources.Wiki == wikiV2.Connexion,
    "reglage : RepriseCommune:CommunV2 et :WikiV2 lus ; :ImpressionV2 absent = la base commune (TravailImpressionBD.cs:256)");
BilanRepriseCommune bilan;
await using (var cn = new SqlConnection(v3.Connexion))
{
    await cn.OpenAsync();
    bilan = await RepriseCommune.ReprendreAsync(sources, cn, Greffe, "banc RepriseCommuneCheck");
}
Exiger(bilan.SansEcart && bilan.Tables.Count == RepriseCommune.Tables.Count
       && bilan.Tables.All(t => t.Issue == RepriseCommune.Reprise && t.Lues == cles.Length && t.Ecrites == cles.Length),
    $"reprise : les {RepriseCommune.Tables.Count} tables reprises, {cles.Length} lignes lues et ecrites chacune " +
    $"({string.Join(", ", bilan.Tables.Where(t => t.Issue != RepriseCommune.Reprise || t.Ecrites != cles.Length).Select(t => $"{t.Table} {t.Issue} {t.Ecrites} {t.Detail}"))})");
foreach (var t in RepriseCommune.Tables)
{
    var ecarts = await Comparer(EstWiki(t) ? wikiV2.Connexion : communV2.Connexion, v3.Connexion, t);
    Exiger(ecarts.Count == 0, $"reprise {t.Nom} : lignes comparees une a une a la source, cles et valeurs identiques {string.Join(" ; ", ecarts.Take(5))}");
}
Exiger(Convert.ToInt64(await Valeur(v3.Connexion, "SELECT MAX(LEN(REQ_SQL)) FROM commun.REQUETE")) == 9_001
       && Convert.ToInt64(await Valeur(v3.Connexion, "SELECT MAX(DATALENGTH(PPC_FICHIER)) FROM commun.PAPERCUT")) == 70_000
       && await Valeur(v3.Connexion, "SELECT COUNT(*) FROM commun.NEWS_RIG WHERE NEWSR_TITRE = REPLICATE(N'é', 150)") is 1,
    "reprise : un texte de 9 001 caracteres, un binaire de 70 000 octets et un texte accentue a la taille de sa colonne relus entiers");
var noteEnTrop = bilan.Tables.Single(t => t.Table == "REQUETE").Detail;
Exiger(noteEnTrop?.Contains("REQ_EN_TROP") == true && bilan.Tables.Where(t => t.Table is not ("REQUETE" or "VIDIGED_BASE")).All(t => t.Detail is null)
       && motsDePasseV2.All(m => bilan.Tables.Single(t => t.Table == "VIDIGED_BASE").Detail?.Contains(m) == true),
    $"reprise : la colonne de la source absente de la V3 est nommee (« {noteEnTrop} »), aucune note pour les tables sans derive");
var journal = await Lignes(v3.Connexion, "SELECT TableV2, Source, CodeGreffe, Lues, Ecrites, Issue FROM commun.Reprise ORDER BY Id");
var mdp = new SqlConnectionStringBuilder(communV2.Connexion).Password;
Exiger(journal.Count == RepriseCommune.Tables.Count && journal.All(j => (string)j[2]! == Greffe && (string)j[5]! == RepriseCommune.Reprise)
       && journal.All(j => j[1] is string src && src.EndsWith("/" + (src.Contains("RepComWiki") ? wikiV2.Nom : communV2.Nom), StringComparison.Ordinal)
                           && (mdp.Length == 0 || !src.Contains(mdp, StringComparison.Ordinal))),
    $"journal : une ligne par table, greffe {Greffe}, source « serveur/base » sans identifiant ni mot de passe ({journal.FirstOrDefault()?[1]})");
await using (var cn = new SqlConnection(v3.Connexion))
{
    await cn.OpenAsync();
    Exiger(await LectureCommune.GreffeAsync(cn) == Greffe, "lecture : le greffe de la base est celui de la reprise (commun.Reprise)");
}

// 2b. Une V3 modifiee apres coup : RepriseCommune.ComparerAsync voit l'ecart ; avant, il n'en voit aucun (jumeau).
var tableNews = RepriseCommune.Tables.Single(t => t.Nom == "NEWS_RIG");
List<string> ecartAvant, ecartApres;
await using (var src = new SqlConnection(communV2.Connexion))
await using (var cn = new SqlConnection(v3.Connexion))
{
    await src.OpenAsync();
    await cn.OpenAsync();
    ecartAvant = await RepriseCommune.ComparerAsync(src, cn, null, tableNews);
    await Executer(v3.Connexion, "UPDATE commun.NEWS_RIG SET NEWSR_TITRE = N'modifie dans la V3' WHERE NEWSR_ID_NEWS_RIG = 1010;");
    ecartApres = await RepriseCommune.ComparerAsync(src, cn, null, tableNews);
}
Exiger(ecartAvant.Count == 0 && ecartApres.Count == 1 && ecartApres[0].Contains("1010") && ecartApres[0].Contains("NEWSR_TITRE"),
    $"comparaison : identique juste apres la reprise, une valeur changee dans la V3 nommee ({string.Join(" ; ", ecartApres)})");

// 2c. Un second passage remplace ce que la V3 tient (chaque passage repart de la V2) : la valeur changee de la V3 est remise, une
// ligne changee dans la source arrive, rien n'est double.
await Executer(communV2.Connexion, "UPDATE dbo.PAPERCUT SET PPC_TITRE = 'Titre change dans la V2' WHERE PPC_ID_PPC = 1500;");
await using (var cn = new SqlConnection(v3.Connexion))
{
    await cn.OpenAsync();
    bilan = await RepriseCommune.ReprendreAsync(sources, cn, Greffe, "banc RepriseCommuneCheck");
}
Exiger(bilan.SansEcart && (await Comparer(communV2.Connexion, v3.Connexion, tableNews)).Count == 0
       && await Valeur(v3.Connexion, "SELECT PPC_TITRE FROM commun.PAPERCUT WHERE PPC_ID_PPC = 1500") as string == "Titre change dans la V2"
       && await Valeur(v3.Connexion, "SELECT COUNT(*) FROM commun.PAPERCUT") is 7
       && await Valeur(v3.Connexion, "SELECT COUNT(*) FROM commun.Reprise") is int nJournal && nJournal == 2 * RepriseCommune.Tables.Count,
    "second passage : la V3 repart de la V2 (valeur changee dans la V3 remise, ligne changee dans la V2 reprise), aucun doublon, journal de deux passages");

// 2d. Les refus et leurs jumeaux, depuis une V2 « derivee » : WIKI non reglee (jumeau : reglee en 2a) ; une base d'impression a
// part (jumeau : la base commune en 2a) ; PAPERCUT absente de la source (jumeau : presente en 2a) ; BORNE_LOG sans BRNLG_FONCTION
// (jumeau : complete en 2a). La valeur trop longue se joue avec WIKI reglee : 2e.
await using var derivee = await BaseJetable.CreerAsync("RepComDerivee");
await using var impression = await BaseJetable.CreerAsync("RepComImpr");
await CreerTablesV2(derivee.Connexion, t => !EstWiki(t) && t.Nom is not "PAPERCUT" and not "TRAVAIL_IMPRESSION");
await CreerTablesV2(impression.Connexion, t => t.Nom == "TRAVAIL_IMPRESSION");
foreach (var t in RepriseCommune.Tables.Where(t => !EstWiki(t) && t.Nom is not "PAPERCUT" and not "TRAVAIL_IMPRESSION"))
    await Remplir(derivee.Connexion, t, decalage: 1);
await Remplir(impression.Connexion, RepriseCommune.Tables.Single(t => t.Nom == "TRAVAIL_IMPRESSION"), decalage: 2);
await Executer(derivee.Connexion, "ALTER TABLE dbo.BORNE_LOG DROP COLUMN BRNLG_FONCTION;");
var bornesAvant = await Lignes(v3.Connexion, "SELECT * FROM commun.BORNE_LOG ORDER BY BRNLG_ID");
var wikiAvant = await Valeur(v3.Connexion, "SELECT COUNT(*) FROM commun.WIKI_ARTICLE");
var papercutAvant = await Valeur(v3.Connexion, "SELECT COUNT(*) FROM commun.PAPERCUT");
var configDerivee = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
{
    [SourcesCommunes.ReglageCommun] = derivee.Connexion,
    [SourcesCommunes.ReglageImpression] = impression.Connexion,
}).Build();
await using (var cn = new SqlConnection(v3.Connexion))
{
    await cn.OpenAsync();
    bilan = await RepriseCommune.ReprendreAsync(SourcesCommunes.DepuisReglages(configDerivee), cn, Greffe, "banc RepriseCommuneCheck");
}
TableReprise Issue(string table) => bilan.Tables.Single(t => t.Table == table);
Exiger(bilan.Tables.Where(EstWikiReprise).All(t => t.Issue == RepriseCommune.NonDesignee && t.Detail!.Contains(SourcesCommunes.ReglageWiki))
       && Equals(await Valeur(v3.Connexion, "SELECT COUNT(*) FROM commun.WIKI_ARTICLE"), wikiAvant),
    $"refus : WIKI non reglee -- ses tables nommees « non designee » ({Issue("WIKI_ARTICLE").Detail}), laissees telles quelles (jumeau : reglee en 2a)");
static bool EstWikiReprise(TableReprise t) => t.Table.StartsWith("WIKI_", StringComparison.Ordinal);
Exiger(Issue("TRAVAIL_IMPRESSION").Issue == RepriseCommune.Reprise && (await Comparer(impression.Connexion, v3.Connexion,
           RepriseCommune.Tables.Single(t => t.Nom == "TRAVAIL_IMPRESSION"))).Count == 0,
    "reglage : RepriseCommune:ImpressionV2 regle -- TRAVAIL_IMPRESSION reprise de cette base, ligne a ligne (jumeau : la base commune en 2a)");
Exiger(Issue("PAPERCUT").Issue == RepriseCommune.Absente && Equals(await Valeur(v3.Connexion, "SELECT COUNT(*) FROM commun.PAPERCUT"), papercutAvant),
    $"refus : PAPERCUT absente de la source -- nommee « absente » ({Issue("PAPERCUT").Detail}), table V3 laissee telle quelle (jumeau : presente en 2a)");
var bornesApres = await Lignes(v3.Connexion, "SELECT * FROM commun.BORNE_LOG ORDER BY BRNLG_ID");
Exiger(Issue("BORNE_LOG").Issue == RepriseCommune.Ecart && Issue("BORNE_LOG").Detail!.Contains("BRNLG_FONCTION")
       && bornesApres.Count == bornesAvant.Count && bornesApres.Zip(bornesAvant).All(p => p.First.SequenceEqual(p.Second))
       && !bilan.SansEcart,
    $"refus : BORNE_LOG sans BRNLG_FONCTION dans la source -- ecart nomme ({Issue("BORNE_LOG").Detail}), rien ecrit, la V3 garde ses lignes");
Exiger(Issue("BORNE_LOG_PARAMETRE").Issue == RepriseCommune.Reprise
       && (await Comparer(derivee.Connexion, v3.Connexion, RepriseCommune.Tables.Single(t => t.Nom == "BORNE_LOG_PARAMETRE"))).Count == 0,
    "jumeau : BORNE_LOG_PARAMETRE, complete dans la meme source, reprise ligne a ligne (l'ecart d'une table n'arrete pas les autres)");

// 2e. Une valeur que la V3 ne tient pas : WCAT_LIBELLE de 60 caracteres dans une source WIKI ou la colonne est plus large (refus,
// la table garde son etat d'avant) ; jumeau : 50 caracteres, la taille de la colonne V3, repris.
await using var wikiLarge = await BaseJetable.CreerAsync("RepComWikiLarge");
await CreerTablesV2(wikiLarge.Connexion, EstWiki);
await Executer(wikiLarge.Connexion, "ALTER TABLE dbo.WIKI_CATEGORIE ALTER COLUMN WCAT_LIBELLE varchar(80) NOT NULL;");
await Executer(wikiLarge.Connexion, "SET IDENTITY_INSERT dbo.WIKI_CATEGORIE ON; INSERT INTO dbo.WIKI_CATEGORIE (WCAT_ID_CATEGORIE, WCAT_LIBELLE) " +
                                    "VALUES (1, REPLICATE('c', 60)); SET IDENTITY_INSERT dbo.WIKI_CATEGORIE OFF;");
var categoriesAvant = await Lignes(v3.Connexion, "SELECT * FROM commun.WIKI_CATEGORIE ORDER BY WCAT_ID_CATEGORIE");
var configLarge = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
{
    [SourcesCommunes.ReglageCommun] = communV2.Connexion, [SourcesCommunes.ReglageWiki] = wikiLarge.Connexion,
}).Build();
await using (var cn = new SqlConnection(v3.Connexion))
{
    await cn.OpenAsync();
    bilan = await RepriseCommune.ReprendreAsync(SourcesCommunes.DepuisReglages(configLarge), cn, Greffe, "banc RepriseCommuneCheck");
}
var categoriesApres = await Lignes(v3.Connexion, "SELECT * FROM commun.WIKI_CATEGORIE ORDER BY WCAT_ID_CATEGORIE");
Exiger(Issue("WIKI_CATEGORIE").Issue == RepriseCommune.Ecart && categoriesApres.Count == categoriesAvant.Count
       && categoriesApres.Zip(categoriesAvant).All(p => p.First.SequenceEqual(p.Second)),
    $"refus : un libelle de 60 caracteres pour une colonne de 50 -- ecart nomme ({Issue("WIKI_CATEGORIE").Detail}), la table garde son etat d'avant");
await Executer(wikiLarge.Connexion, "UPDATE dbo.WIKI_CATEGORIE SET WCAT_LIBELLE = REPLICATE('c', 50);");
await using (var cn = new SqlConnection(v3.Connexion))
{
    await cn.OpenAsync();
    bilan = await RepriseCommune.ReprendreAsync(SourcesCommunes.DepuisReglages(configLarge), cn, Greffe, "banc RepriseCommuneCheck");
}
Exiger(Issue("WIKI_CATEGORIE").Issue == RepriseCommune.Reprise && Issue("WIKI_ARTICLE").Issue == RepriseCommune.Reprise
       && Issue("WIKI_ARTICLE").Ecrites == 0 && await Valeur(v3.Connexion, "SELECT WCAT_LIBELLE FROM commun.WIKI_CATEGORIE") as string == new string('c', 50),
    "jumeau : 50 caracteres, la taille de la colonne V3 -- repris (et une table vide de la source donne une table V3 vide)");

// 2f. Le reglage par les variables d'environnement (RepriseCommune__CommunV2), comme l'outil (2g) le lit.
Environment.SetEnvironmentVariable("RepriseCommune__CommunV2", communV2.Connexion);
Environment.SetEnvironmentVariable("RepriseCommune__ImpressionV2", null);
Environment.SetEnvironmentVariable("RepriseCommune__WikiV2", null);
var parEnvironnement = SourcesCommunes.DepuisReglages(new ConfigurationBuilder().AddEnvironmentVariables().Build());
Environment.SetEnvironmentVariable("RepriseCommune__CommunV2", null);
var sansReglage = SourcesCommunes.DepuisReglages(new ConfigurationBuilder().AddEnvironmentVariables().Build());
Exiger(parEnvironnement.Commun == communV2.Connexion && parEnvironnement.Impression == communV2.Connexion && parEnvironnement.Wiki is null
       && sansReglage is { Commun: null, Impression: null, Wiki: null },
    "reglage : RepriseCommune__CommunV2 (environnement) designe la base commune ; sans elle, aucune base designee (jumeau)");

// 2g. Le programme qui LIT ces reglages et lance la reprise : « RigV3.Transfert commun » (Outils\Transfert\LigneDeCommande.cs),
// appele sans processus a part. Refus et jumeaux : aucune base commune reglee / reglee ; une source hors de ce poste (nom en
// .invalid, que rien ne resout : aucun serveur n'est contacte) / sur ce poste ; une base V3 sans la migration / migree ; sans
// --greffe / avec. Le jumeau accepte : chaque table relue et comparee une a une a sa source, le journal a son nom et son greffe.
async Task<(int Code, string Sortie)> Outil(params string[] args)
{
    var s = new StringWriter();
    return (await RigV3.Transfert.LigneDeCommande.ExecuterAsync(args, s), s.ToString());
}
await using var v3Outil = await BaseJetable.CreerAsync("RepComOutil");
await Migrateur.AppliquerAsync(v3Outil.Connexion, migrations);
await using var v3Nue = await BaseJetable.CreerAsync("RepComOutilNue");
const string Distante = "Server=serveur-du-greffe.invalid;Database=COMMUN_RIG;Integrated Security=true;Connect Timeout=2";
Environment.SetEnvironmentVariable("RepriseCommune__CommunV2", null);
var outilSansReglage = await Outil("commun", "--v3", v3Outil.Connexion, "--greffe", Greffe);
Environment.SetEnvironmentVariable("RepriseCommune__CommunV2", communV2.Connexion);
Environment.SetEnvironmentVariable("RepriseCommune__WikiV2", Distante);
var outilDistant = await Outil("commun", "--v3", v3Outil.Connexion, "--greffe", Greffe);
Environment.SetEnvironmentVariable("RepriseCommune__WikiV2", wikiV2.Connexion);
var outilSansMigration = await Outil("commun", "--v3", v3Nue.Connexion, "--greffe", Greffe);
var outilSansGreffe = await Outil("commun", "--v3", v3Outil.Connexion);
var journalAvant = Convert.ToInt32(await Valeur(v3Outil.Connexion, "SELECT COUNT(*) FROM commun.Reprise"));
var outil = await Outil("commun", "--v3", v3Outil.Connexion, "--greffe", Greffe);
Environment.SetEnvironmentVariable("RepriseCommune__CommunV2", null);
Environment.SetEnvironmentVariable("RepriseCommune__WikiV2", null);
Exiger(outilSansReglage.Code == 2 && outilSansReglage.Sortie.Contains(SourcesCommunes.ReglageCommun)
       && outilDistant.Code == 3 && outilDistant.Sortie.Contains("serveur-du-greffe.invalid")
       && outilSansMigration.Code == 2 && outilSansMigration.Sortie.Contains("REC-001_base-commune")
       && outilSansGreffe.Code == 3 && journalAvant == 0,
    $"outil : refus sans base commune reglee (code {outilSansReglage.Code}), avec une source hors de ce poste (code {outilDistant.Code}), " +
    $"sur une base V3 sans la migration (code {outilSansMigration.Code}), sans --greffe (code {outilSansGreffe.Code}) ; rien d'ecrit ({journalAvant} au journal)");
Exiger(outil.Code == 0 && outil.Sortie.Contains("SANS ECART"),
    $"jumeau : base commune reglee, sources et base V3 sur ce poste, base migree, --greffe donne -- code {outil.Code}{Environment.NewLine}{outil.Sortie}");
foreach (var t in RepriseCommune.Tables)
{
    var ecarts = await Comparer(EstWiki(t) ? wikiV2.Connexion : communV2.Connexion, v3Outil.Connexion, t);
    var lignes = Convert.ToInt32(await Valeur(v3Outil.Connexion, $"SELECT COUNT(*) FROM commun.[{t.Nom}]"));
    Exiger(ecarts.Count == 0 && lignes > 0,
        $"outil {t.Nom} : {lignes} lignes reprises par la commande, comparees une a une a la source {string.Join(" ; ", ecarts.Take(5))}");
}
var journalOutil = await Lignes(v3Outil.Connexion, "SELECT CodeGreffe, Issue, Auteur FROM commun.Reprise");
Exiger(journalOutil.Count == RepriseCommune.Tables.Count
       && journalOutil.All(j => (string)j[0]! == Greffe && (string)j[1]! == RepriseCommune.Reprise && (string)j[2]! == "RigV3.Transfert commun"),
    $"outil : une ligne de journal par table, greffe {Greffe}, auteur « RigV3.Transfert commun » ({journalOutil.Count} lignes)");

// REC-016 : le mode des echanges n'emporte ni les autres tables, ni une ligne d'un autre greffe,
// ni meme les champs libres d'une ligne retenue. La source est le seul endroit ou le banc pose les valeurs.
await using var sourceEdi = await BaseJetable.CreerAsync("RepComEdiSource");
await CreerTablesV2(sourceEdi.Connexion, t => t.Nom is "RIG_PARAMETRE" or "VIDIGED_BASE");
await Remplir(sourceEdi.Connexion, RepriseCommune.Tables.Single(t => t.Nom == "VIDIGED_BASE"));
await Executer(sourceEdi.Connexion, """
    INSERT dbo.RIG_PARAMETRE (PARAM_NOM, PARAM_CODE_GREFFE, PARAM_VALEUR_INT, PARAM_VALEUR_BOOL, PARAM_VALEUR_STRING, PARAM_VALEUR_JSON) VALUES
        ('DELAI_VALIDATION_48_H_LRAR_PREMIUM', NULL,   61, NULL, NULL, NULL),
        ('DELAI_VALIDATION_48_H_LRAR_PREMIUM', '9201',  0, 1, 'champ exclu', 'hors liste'),
        ('IGNORER_STATUT_LRAR_PREMIUM', '9201', 98, 0, NULL, NULL),
        ('IGNORER_STATUT_LRAR_PREMIUM', '7501', NULL, 1, NULL, NULL),
        ('INPI_SUPDOUBLE_ID_VERSEMENT_ACTES_DEPOSES', NULL, 27, NULL, NULL, NULL),
        ('INPI_SUPDOUBLE_ID_VERSEMENT_ACTES_DEPOSES', '7501', 34, NULL, NULL, NULL),
        ('CODE_STATUT_CONSERVE_LA_POSTE_RIG', NULL, NULL, NULL, 'LIVCFM,PODDSP', NULL),
        ('CODE_STATUT_CONSERVE_LA_POSTE_RIG', '7501', NULL, NULL, '*', NULL),
        ('INPI_HORS_LISTE', NULL, NULL, NULL, 'champ exclu', NULL),
        ('INPI_SUPDOUBLE_ID_VERSEMENT_LIASSES', NULL, 52, NULL, NULL, NULL);
    """);
await using var ediA = await BaseJetable.CreerAsync("RepComEdiA");
await using var ediB = await BaseJetable.CreerAsync("RepComEdiB");
foreach (var b in new[] { ediA, ediB }) await Migrateur.AppliquerAsync(b.Connexion, migrations);
Task<(int Code, string Sortie)> Echanges(BaseJetable cible, string greffe)
    => Outil("commun", "--echanges", "--v3", cible.Connexion, "--greffe", greffe);
var sansSource = await Echanges(ediA, Greffe);
Environment.SetEnvironmentVariable("RepriseCommune__CommunV2", Distante);
var horsPoste = await Echanges(ediA, Greffe);
Environment.SetEnvironmentVariable("RepriseCommune__CommunV2", v3Nue.Connexion);
var sansTable = await Echanges(ediA, Greffe);
Exiger(sansSource.Code == 2 && sansSource.Sortie.Contains("RepriseCommune__CommunV2") && horsPoste.Code == 2
       && sansTable.Code == 2 && sansTable.Sortie.Contains("dbo.RIG_PARAMETRE") && sansTable.Sortie.Contains("208")
       && await Valeur(ediA.Connexion, "SELECT COUNT(*) FROM commun.Reprise") is 0,
    "REC-016 : source non reglee, distante, ou sans table refusee explicitement avant ecriture");
Environment.SetEnvironmentVariable("RepriseCommune__CommunV2", sourceEdi.Connexion);
foreach (var passage in new[] { 1, 2 })
{
    var a = await Echanges(ediA, Greffe);
    var b = await Echanges(ediB, "7501");
    var idsA = await Valeur(ediA.Connexion, "SELECT STRING_AGG(PARAM_ID, ',') WITHIN GROUP (ORDER BY PARAM_ID) FROM commun.RIG_PARAMETRE");
    var idsB = await Valeur(ediB.Connexion, "SELECT STRING_AGG(PARAM_ID, ',') WITHIN GROUP (ORDER BY PARAM_ID) FROM commun.RIG_PARAMETRE");
    Exiger(a.Code == 0 && b.Code == 0 && idsA is "2,3,5,7,10" && idsB is "1,4,6,7,10",
        $"REC-016 passage {passage} : greffe prioritaire, repli commun, filtre La Poste commun seul, cles V2 {idsA} / {idsB}");
    Exiger(await Valeur(ediA.Connexion, """
        SELECT COUNT(*) FROM commun.RIG_PARAMETRE WHERE PARAM_VALEUR_JSON IS NOT NULL
            OR (PARAM_ID<>7 AND PARAM_VALEUR_STRING IS NOT NULL) OR (PARAM_ID<>3 AND PARAM_VALEUR_BOOL IS NOT NULL)
            OR (PARAM_ID NOT IN (2,5,10) AND PARAM_VALEUR_INT IS NOT NULL)
        """) is 0 && await Valeur(ediA.Connexion, "SELECT COUNT(*) FROM commun.VIDIGED_BASE") is 0
        && !a.Sortie.Contains("champ exclu") && !a.Sortie.Contains("hors liste"),
        $"REC-016 passage {passage} : liste fermee, seules les colonnes utiles, aucun catalogue ni valeur parasite");
    var traces = await Lignes(ediA.Connexion, "SELECT Source, CodeGreffe, Lues, Ecrites, Issue, Detail FROM commun.Reprise");
    Exiger(traces.Count == passage && traces.All(t => Equals(t[0], RepriseCommune.NomSource(sourceEdi.Connexion))
        && t[1] is Greffe && t[2] is 5 && t[3] is 5 && t[4] is "reprise" && t[5] is string note
        && note.Contains("IGNORER_STATUT_LRAR_PREMIUM") && !note.Contains("champ exclu")),
        $"REC-016 passage {passage} : une trace par reprise, source sans chaine, greffe, noms, cinq lignes lues et ecrites");
}
var autreGreffe = await Echanges(ediA, "7501");
Exiger(autreGreffe.Code == 1 && autreGreffe.Sortie.Contains("autre greffe")
       && await Valeur(ediA.Connexion, "SELECT COUNT(*) FROM commun.Reprise") is 2,
    "REC-016 : une V3 deja attribuee ne change pas de greffe");
await Executer(sourceEdi.Connexion, "UPDATE dbo.RIG_PARAMETRE SET PARAM_VALEUR_INT=-1 WHERE PARAM_ID=2;");
var negatif = await Echanges(ediA, Greffe);
Exiger(negatif.Code == 2 && negatif.Sortie.Contains("DELAI_VALIDATION_48_H_LRAR_PREMIUM"),
    "REC-016 : delai negatif refuse, zero accepte, aucun repli sur la ligne commune");
await Executer(sourceEdi.Connexion, """
    UPDATE dbo.RIG_PARAMETRE SET PARAM_VALEUR_INT=0 WHERE PARAM_ID=2;
    UPDATE dbo.RIG_PARAMETRE SET PARAM_VALEUR_INT=79 WHERE PARAM_ID=5;
    DELETE dbo.RIG_PARAMETRE WHERE PARAM_ID=3;
    """);
var absent = await Echanges(ediA, Greffe);
Exiger(absent.Code != 0 && absent.Sortie.Contains("IGNORER_STATUT_LRAR_PREMIUM") && absent.Sortie.Contains(Greffe)
       && await Valeur(ediA.Connexion, "SELECT PARAM_VALEUR_INT FROM commun.RIG_PARAMETRE WHERE PARAM_ID=5") is 27,
    "REC-016 : parametre absent du greffe, present ailleurs, refus nomme et ancienne reprise intacte");
await Executer(sourceEdi.Connexion, """
    INSERT dbo.RIG_PARAMETRE (PARAM_NOM, PARAM_CODE_GREFFE, PARAM_VALEUR_BOOL) VALUES ('IGNORER_STATUT_LRAR_PREMIUM','',1);
    UPDATE dbo.RIG_PARAMETRE SET PARAM_VALEUR_STRING='Server=exclu' WHERE PARAM_ID=7;
    """);
var invalide = await Echanges(ediA, Greffe);
Exiger(invalide.Code != 0 && invalide.Sortie.Contains("CODE_STATUT_CONSERVE_LA_POSTE_RIG") && !invalide.Sortie.Contains("Server=exclu"),
    "REC-016 : une chaine d'acces a la place des codes est refusee sans etre affichee");
await Executer(sourceEdi.Connexion, "DELETE dbo.RIG_PARAMETRE WHERE PARAM_ID=7;");
Exiger((await Echanges(ediA, Greffe)).Code == 0 && await Valeur(ediA.Connexion, "SELECT COUNT(*) FROM commun.RIG_PARAMETRE") is 4
       && await Valeur(ediA.Connexion, "SELECT PARAM_VALEUR_INT FROM commun.RIG_PARAMETRE WHERE PARAM_ID=5") is 79,
    "REC-016 : repli LRAR sur greffe vide, filtre facultatif disparu et valeur INPI actualisee");
Environment.SetEnvironmentVariable("RepriseCommune__CommunV2", null);
await sourceEdi.DisposeAsync();
await using (var cibleEdi = new SqlConnection(ediB.Connexion))
{
    await cibleEdi.OpenAsync();
    // Appeler les lecteurs des traitements sans lancer un echange ni exposer une API de test dans le serveur.
    const System.Reflection.BindingFlags prive = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static;
    var lrar = typeof(RetoursLrar).GetMethod("ParametreAsync", prive)!
        .CreateDelegate<Func<SqlConnection, string, string, CancellationToken, Task<(int? Entier, bool? Booleen)>>>();
    var lireCodes = typeof(RetoursLrar).GetMethod("CodesConservesAsync", prive)!
        .CreateDelegate<Func<SqlConnection, CancellationToken, Task<string?>>>();
    var versement = typeof(DepotsInpi).GetMethod("IdentifiantVersementAsync", prive)!
        .CreateDelegate<Func<SqlConnection, string, string, int, CancellationToken, Task<string>>>();
    Exiger(!await BaseJetable.ExisteAsync(sourceEdi.Nom)
           && (await lrar(cibleEdi, RetoursLrar.ParametreDelai, "7501", default)).Entier == 61
           && (await lrar(cibleEdi, RetoursLrar.ParametreIgnorer, "7501", default)).Booleen == true
           && await lireCodes(cibleEdi, default) == "LIVCFM,PODDSP" && await versement(cibleEdi, "7501", DepotsInpi.ParametreVersement, 123, default) == "34123"
           && await versement(cibleEdi, "7501", DepotsInpi.ParametreVersementLiasses, 123, default) == "52123",
        "REC-016 : source supprimee, les lecteurs RetoursLrar et DepotsInpi relisent delai, indicateur, codes et versement en V3");
}

// ============================================================ 3. LES LECTURES, SUR LES JEUX DU BANC DES ECRANS

await using var lecture = await BaseJetable.CreerAsync("RepComLecture");
await Migrateur.AppliquerAsync(lecture.Connexion, migrations);
await using (var vide = new SqlConnection(lecture.Connexion))
{
    await vide.OpenAsync();
    Exiger(await LectureCommune.GreffeAsync(vide) is null, "lecture : une base sans reprise commune n'a pas de greffe (null, aucune valeur inventee)");
}
var dossierCommuns = Path.Combine(racine, "tests", "EcransGeneresBaseCheck", "Jeux", "Communs");
var jeux = Directory.GetFiles(dossierCommuns, "*.sql").Order(StringComparer.Ordinal).ToArray();
string[] codes = ["PROC_REQUETES", "PROC_ACTUALITES", "PROC_CONTROLE_VIDIGED"];
Exiger(codes.Order().SequenceEqual(jeux.Select(j => Path.GetFileNameWithoutExtension(j)).Order()),
    $"jeux : un fichier par procedure dans Jeux\\Communs ({string.Join(", ", jeux.Select(Path.GetFileName))})");
foreach (var jeu in jeux)
{
    try { await Executer(lecture.Connexion, File.ReadAllText(jeu), ("@aujourdhui", jour)); Exiger(true, $"jeu {Path.GetFileName(jeu)} joue"); }
    catch (SqlException e) { Exiger(false, $"jeu {Path.GetFileName(jeu)} : {e.Message}"); }
}

await using var cnL = new SqlConnection(lecture.Connexion);
await cnL.OpenAsync();
static string Ids(IEnumerable<LigneCommune> l, string cle) => string.Join(", ", l.Select(x => x.Entier(cle)));
void Attendre(IReadOnlyList<LigneCommune> lues, string cle, string attendu, string quoi)
    => Exiger(Ids(lues, cle) == attendu, $"{quoi} : {attendu} (lu : {Ids(lues, cle)})");

Exiger(await LectureCommune.GreffeAsync(cnL) == Greffe, $"lecture : le greffe des jeux est {Greffe} (commun.Reprise du jeu)");

// Requetes metier
Attendre(await LectureCommune.RequetesAsync(cnL, Greffe, activesSeules: true, domaine: null), "REQ_ID_REQ", "300001, 300002",
    "PROC_REQUETES, agent du greffe 9201 (sans greffe ou greffe dans la liste, actives) -- refus 300003 (7501) et 300004 (desactivee)");
Attendre(await LectureCommune.RequetesAsync(cnL, Greffe, activesSeules: false, domaine: null), "REQ_ID_REQ", "300001, 300004, 300002",
    "PROC_REQUETES, greffe 9201 desactivees comprises (jumeau de 300004), par nom");
Attendre(await LectureCommune.RequetesAsync(cnL, null, activesSeules: false, domaine: null), "REQ_ID_REQ", "300001, 300004, 300002, 300003",
    "PROC_REQUETES, agent d'Amitel (tous greffes, toutes) -- jumeau de 300003");
Attendre(await LectureCommune.RequetesAsync(cnL, Greffe, activesSeules: false, domaine: "bilan"), "REQ_ID_REQ", "300002",
    "PROC_REQUETES, domaine « bilan » (sans casse, parmi « RCS;BILAN ») -- refus 300001 (RCS seul)");
Attendre(await LectureCommune.CriteresRequeteAsync(cnL, 300002), "REQCRIT_ID_REQCRIT", "300012, 300011",
    "PROC_REQUETES, criteres de 300002 par numero d'ordre");

// Actualites
Attendre(await LectureCommune.ActualitesAsync(cnL, Greffe, jour), "NEWSR_ID_NEWS_RIG", "300006, 300008, 300012, 300001, 300010",
    "PROC_ACTUALITES, greffe 9201 a la date du jour -- refus 300002 (7501), 300003 (obsolete), 300004 (inactive), 300005 (finie hier), " +
    "300007 (demain), 300009 (aujourd'hui 8 h), 300011 (ancien champ 7501)");
Attendre(await LectureCommune.ActualitesAsync(cnL, "7501", jour), "NEWSR_ID_NEWS_RIG", "300012, 300002, 300011",
    "PROC_ACTUALITES, greffe 7501 -- jumeaux de 300002 et 300011");
Attendre(await LectureCommune.ActualitesAsync(cnL, Greffe, jour.AddDays(1)), "NEWSR_ID_NEWS_RIG", "300007, 300009, 300008, 300012, 300001, 300010",
    "PROC_ACTUALITES, greffe 9201 le lendemain -- 300007 et 300009 commencent, 300006 est finie (jumeaux des bornes de date)");
Exiger(string.Join(", ", (await LectureCommune.GreffesActualiteAsync(cnL, 300012)).Select(g => g.Texte("NEWSR_CODE_GREFFE"))) == "7501, 9201",
    "PROC_ACTUALITES : les greffes d'une actualite (NEWS_RIG_GREFFE)");

// Controle des scans
Attendre(await LectureCommune.ControlesVidigedAsync(cnL, [Greffe], ["DEPOT"]), "CTRVD_KEY_CTRVD", "300004, 300001",
    "PROC_CONTROLE_VIDIGED, 9201 / DEPOT, cle decroissante -- refus 300002 (JUDICIAIRE), 300003 (7501)");
Attendre(await LectureCommune.ControlesVidigedAsync(cnL, [Greffe], ["DEPOT", "JUDICIAIRE"]), "CTRVD_KEY_CTRVD", "300004, 300002, 300001",
    "PROC_CONTROLE_VIDIGED, 9201 / DEPOT + JUDICIAIRE (jumeau de 300002)");
Attendre(await LectureCommune.ControlesVidigedAsync(cnL, [Greffe, "7501"], ["DEPOT"]), "CTRVD_KEY_CTRVD", "300004, 300003, 300001",
    "PROC_CONTROLE_VIDIGED, 9201 + 7501 / DEPOT (jumeau de 300003)");
Attendre(await LectureCommune.ControlesVidigedAsync(cnL, [], ["DEPOT"]), "CTRVD_KEY_CTRVD", "", "PROC_CONTROLE_VIDIGED, aucun greffe choisi : rien (comme la V2)");
Attendre(await LectureCommune.ControlesEnCoursAsync(cnL, [Greffe]), "CTRVE_ID_CTRVE", "300001", "PROC_CONTROLE_VIDIGED, en cours du greffe 9201 -- refus 300002 (7501)");

Console.WriteLine();
Console.WriteLine(echecs.Count == 0 ? "RepriseCommuneCheck : VERT" : $"RepriseCommuneCheck : ROUGE ({echecs.Count} echec(s))");
return echecs.Count == 0 ? 0 : 1;

/// <summary>Un NULL a envoyer comme binaire (voir Executer).</summary>
internal sealed class BinaireNul { public static readonly BinaireNul Valeur = new(); }
