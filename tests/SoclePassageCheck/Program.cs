using System.Collections.Concurrent;
using System.Data;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using RecopieTransfertCheck;
using RigV3.Base;
using RigV3.Contrats.Socle;
using RigV3.Passage;
using RigV3.Serveur;
using RigV3.Serveur.Import;
using RigV3.Serveur.Socle.Chaines;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;
using SoclePassageCheck;

// Banc du lot 13 du plan de reconstruction, phase 2 (2026-11-21) : SOC-019, SOC-022, SOC-024, SOC-025, SOC-026 du carnet
// socle.json. Un controle par critere, qui cite son id ; tout refus a son jumeau accepte.
//
//  0. Bases jetables : une base RIG v2 modele tiree de RIG_DEV (un extrait de chaque table que les regles d'import, les comptes et les
//     compteurs lisent), une base V3 modele a jour des migrations, un catalogue commun repris de la copie de COMMUN_RIG (40 greffes), et
//     les entrees que ce poste n'a pas, fabriquees (EntreesFabriquees.cs). Chaque scenario en restaure des copies neuves.
//  A. LE FEU : rouge sans les entrees, chaque manque nomme ; rouge tant que des tables de RIG v2 n'ont pas de regle d'import ; vert (code 0) ;
//     refus d'un autre poste sans s'y connecter ; il n'ecrit rien.
//  B. TROIS GREFFES SUR UNE MEME INSTANCE (Bourges, Chartres, Le Puy). Bourges passe. Chartres est coupe en plein import, un agent retravaille
//     dans RIG v2, la meme commande finit sans doublon. Le Puy reste dans RIG v2 a travers les echecs (simule, un agent qui ecrit au dernier
//     moment, un support de pieces perdu, un poste eteint pendant l'archive) : sa base et son catalogue n'ont pas bouge. Deux archives sur la
//     meme instance : l'erreur 2627 de l'ancienne coupure est rejouee, puis absente.
//  G. Rien de l'ancien passage dans Outils/Passage : ni l'ancien transfert, ni les scripts de bascule et de retour de Base/v2.
//  C. Jour de passage et repetitions generales : plan des greffes a leur heure locale, trois repetitions (Lyon, Papeete) par
//     l'outil, un echec simule sur un greffe sans effet sur l'autre, regles de SOC-025 et contre-epreuves.
//  D. Criteres de la beta (SOC-022, SOC-019 CA01, CA05) sur le carnet reel, puis sur un dossier complet ; chaque critere
//     retire un a un refuse le demarrage ; criteres de fin ; regle de classement des defauts.
//  E. Certification (SOC-019) : dossier a remettre confronte au code des chaines ; suivi d'une version qui touche une
//     fonction certifiee.
//  F. Formation (SOC-026) : comptage des agents par metier sur RIG_DEV et sur la copie, sans donnee personnelle ;
//     supports tires des ecrans de la V3, vocabulaire des textes garde.
// Il lui faut « docker compose up -d » et la lecture de RIG_DEV (autre serveur : RIGV3_RIG_DEV).
// Doc : docs/reconstruction/socle-exploitation.md (« Passage d'un greffe » et suivantes).

var racine = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../"));
var migrations = Path.Combine(racine, "Base", "migrations");
var carnetReel = Environment.GetEnvironmentVariable("RIGV3_CARNET") is { Length: > 0 } cr ? cr
    : @"C:\Users\raphael.vilain\Documents\Autowin\refonte-rig\carnet";
var chaineRigDev = Environment.GetEnvironmentVariable("RIGV3_RIG_DEV") is { Length: > 0 } c0 ? c0 :
    @"Server=SQL-DEV\DEV;Database=RIG_DEV;Integrated Security=True;Encrypt=True;TrustServerCertificate=True;ApplicationIntent=ReadOnly;Connect Timeout=20";

var echecs = new List<string>();
void Exiger(bool ok, string quoi)
{
    Console.WriteLine((ok ? "OK   " : "ECHEC") + " : " + quoi);
    if (!ok) echecs.Add(quoi);
}
void Reste(string quoi) => Console.WriteLine("RESTE : " + quoi);
void Info(string quoi) => Console.WriteLine("        " + quoi);

string SansPool(string c, string poste = "POSTE-BANC") => new SqlConnectionStringBuilder(c) { Pooling = false, WorkstationID = poste }.ConnectionString;
async Task Executer(string chaine, string sql)
{
    await using var cn = new SqlConnection(SansPool(chaine));
    await cn.OpenAsync();
    await using var cmd = new SqlCommand(sql, cn) { CommandTimeout = 600 };
    await cmd.ExecuteNonQueryAsync();
}
async Task<object?> Valeur(string chaine, string sql)
{
    await using var cn = new SqlConnection(SansPool(chaine));
    await cn.OpenAsync();
    await using var cmd = new SqlCommand(sql, cn) { CommandTimeout = 600 };
    var v = await cmd.ExecuteScalarAsync();
    return v is DBNull ? null : v;
}
async Task<long> Nombre(string chaine, string sql) => Convert.ToInt64(await Valeur(chaine, sql) ?? 0L);
async Task<List<string>> Lignes(string chaine, string sql)
{
    var l = new List<string>();
    await using var cn = new SqlConnection(SansPool(chaine));
    await cn.OpenAsync();
    await using var cmd = new SqlCommand(sql, cn) { CommandTimeout = 600 };
    await using var r = await cmd.ExecuteReaderAsync();
    while (await r.ReadAsync())
        l.Add(string.Join("|", Enumerable.Range(0, r.FieldCount).Select(i => r.IsDBNull(i) ? "NULL" : Convert.ToString(r.GetValue(i), System.Globalization.CultureInfo.InvariantCulture))));
    return l;
}

// Le serveur des bancs, et la facon de s'y authentifier telle que la recoit le catalogue (Greffes:Authentification).
var serveurBancs = BaseJetable.ServeurDesBancs();
var sb = new SqlConnectionStringBuilder(serveurBancs);
var instance = sb.DataSource;
sb.Remove("Data Source");
var authentification = sb.ConnectionString;
var master = SansPool(new SqlConnectionStringBuilder(serveurBancs) { InitialCatalog = "master" }.ConnectionString);
var temp = Path.Combine(Path.GetTempPath(), "SoclePassageCheck_" + Guid.NewGuid().ToString("N")[..8]);
Directory.CreateDirectory(temp);
var coffre = new CoffreMemoire();
var bases = new List<BaseJetable>();
var sauvegardes = new List<string>();

// ====================================================================================================
// 0. RIG_DEV lisible ; les bases modeles
// ====================================================================================================
try
{
    LectureV2.ExigerLecture("SELECT @@SERVERNAME");
    Info($"RIG_DEV : {await Valeur(chaineRigDev, "SELECT @@SERVERNAME + ' / ' + DB_NAME()")}");
}
catch (SqlException e)
{
    Exiger(false, $"RIG_DEV lisible ({new SqlConnectionStringBuilder(chaineRigDev).DataSource}) : {e.Message} -- il faut l'acces en lecture a SQL-DEV\\DEV (ou RIGV3_RIG_DEV)");
    return 1;
}

async Task<BaseJetable> NouvelleBase(string nom)
{
    var b = await BaseJetable.CreerAsync(nom);
    bases.Add(b);
    return b;
}
var dossierSauvegarde = Convert.ToString(await Valeur(master, "SELECT CAST(SERVERPROPERTY('InstanceDefaultBackupPath') AS nvarchar(260));"))!;
string Fichier(string dossier, string nom) => dossier.TrimEnd('/', '\\') + (dossier.Contains('/') ? "/" : "\\") + nom;
async Task<string> Sauvegarder(BaseJetable b)
{
    var f = Fichier(dossierSauvegarde, b.Nom + ".bak");
    await Executer(master, $"BACKUP DATABASE [{b.Nom}] TO DISK = N'{f}' WITH INIT, COPY_ONLY;");
    sauvegardes.Add(f);
    return f;
}
// Une copie d'une base modele : une base jetable restauree de sa sauvegarde (meme contenu, autre nom, autres fichiers).
async Task<BaseJetable> Copie(string nom, string sauvegarde, BaseJetable modele)
{
    var b = await NouvelleBase(nom);
    var fichiers = await Lignes(master, $"SELECT name, type_desc, physical_name FROM sys.master_files WHERE database_id = DB_ID(N'{modele.Nom}')");
    var deplacements = fichiers.Select(l => l.Split('|')).Select(f =>
    {
        var dossier = f[2][..Math.Max(f[2].LastIndexOf('/'), f[2].LastIndexOf('\\'))];
        return $"MOVE N'{f[0]}' TO N'{Fichier(dossier, b.Nom + (f[1] == "ROWS" ? ".mdf" : "_log.ldf"))}'";
    });
    await Executer(master, $"ALTER DATABASE [{b.Nom}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; " +
                           $"RESTORE DATABASE [{b.Nom}] FROM DISK = N'{sauvegarde}' WITH REPLACE, RECOVERY, {string.Join(", ", deplacements)}; " +
                           $"ALTER DATABASE [{b.Nom}] SET MULTI_USER;");
    return b;
}

var chrono0 = Stopwatch.StartNew();
// Ce que le passage lit de RIG v2 : les tables que nomment les regles d'import (leur carte et leurs requetes), celles des comptes et des compteurs, et les pieces.
var reglesImport = DomainesImport.Lire(DomainesImport.Decouvrir()).Regles;
var nommees = reglesImport.SelectMany(r => new[] { r.Table.Source, r.Table.Origine!.De }.SelectMany(q => Regex.Matches(q, @"\bdbo\.\[?(\w+)").Select(m => m.Groups[1].Value))
                                  .Concat(r.Table.Origine.Jointes.Select(j => j.Table)).Append(r.Table.Origine.Table)
                                  .Concat(r.Table.Origine.HorsListe?.Portes.Select(p => p.Table) ?? [])).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
var existantes = (await Lignes(chaineRigDev, "SELECT name FROM sys.tables WHERE schema_id = SCHEMA_ID('dbo')")).ToHashSet(StringComparer.OrdinalIgnoreCase);
// Entieres : les comptes, les compteurs, CATEGORIE (les droits du guichet) et toute petite table -- une liste coupee perdrait des liens que RIG v2 ne declare pas.
var petites = (await Lignes(chaineRigDev, "SELECT t.name FROM sys.tables t JOIN sys.partitions p ON p.object_id = t.object_id AND p.index_id IN (0, 1) WHERE t.schema_id = SCHEMA_ID('dbo') GROUP BY t.name HAVING SUM(p.rows) <= 400")).ToHashSet(StringComparer.OrdinalIgnoreCase);
var entieres = Feu.RepriseSocle.Append("CATEGORIE").Where(existantes.Contains).Concat(nommees.Where(petites.Contains)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
var extraits = ExtraitRigDev.Completer(new Dictionary<string, string>
{
    ["DOSSIER_RCS"] = "SELECT TOP (150) * FROM dbo.DOSSIER_RCS ORDER BY DSSRC_ID_DSRCS DESC",
    ["VIDIGED_INDEX"] = "SELECT TOP (1) * FROM dbo.VIDIGED_INDEX WHERE VGIDX_GUID_DOCUMENT IS NOT NULL",
    ["GED_RIG"] = "SELECT TOP (2) * FROM dbo.GED_RIG WHERE GDRG_GUID_VIDIGED IS NOT NULL AND GDRG_FICHIER IS NULL AND GDRG_FICHIER_PDF IS NULL",
}, entieres, nommees.Where(existantes.Contains), 15);
// La base V3 modele, a jour des migrations : ses cles etrangeres disent quels liens l'import suivra, la ou RIG v2 n'en declare pas.
var modeleV3 = await NouvelleBase("PassageModeleV3");
await Migrateur.AppliquerAsync(modeleV3.Connexion, migrations);
var clesV3 = (await Lignes(modeleV3.Connexion, "SELECT OBJECT_SCHEMA_NAME(f.parent_object_id) + '.' + OBJECT_NAME(f.parent_object_id), COL_NAME(c.parent_object_id, c.parent_column_id), OBJECT_SCHEMA_NAME(f.referenced_object_id) + '.' + OBJECT_NAME(f.referenced_object_id) FROM sys.foreign_keys f JOIN sys.foreign_key_columns c ON c.constraint_object_id = f.object_id"))
    .Select(l => l.Split('|')).ToList();
var liensDesCartes = (from r in reglesImport
                      from col in r.Table.Origine!.Colonnes
                      from k in clesV3
                      where string.Equals(k[0], r.Table.Cible, StringComparison.OrdinalIgnoreCase) && string.Equals(k[1], col.V3, StringComparison.OrdinalIgnoreCase) && col.V2.Length > 0
                      from vise in reglesImport
                      where string.Equals(vise.Table.Cible, k[2], StringComparison.OrdinalIgnoreCase) && vise.Table.Origine!.Cles.Count == 1
                      // Une table neuve qui reunit plusieurs tables V2 : le lien dit laquelle il vise, sinon un numero serait cherche dans la mauvaise.
                      where vise.Table.TableV2 == r.Table.Liens.FirstOrDefault(l => string.Equals(l.Colonne, col.V3, StringComparison.OrdinalIgnoreCase))?.TableV2Visee
                      select (Enfant: r.Table.Origine.Table, Colonne: col.V2, Parent: vise.Table.Origine!.Table, Visee: vise.Table.Origine.Cles[0]))
    .Append((Enfant: "ETABLISSEMENT", Colonne: "ETBLS_ID_DSRCS", Parent: "DOSSIER_RCS", Visee: "DSSRC_ID_DSRCS")).Append((Enfant: "ETABLISSEMENT", Colonne: "ETBLS_ID_NINSC", Parent: "NON_INSCRIT", Visee: "NINSC_ID_NINSC")).Distinct().ToList();
var modeleV2 = await NouvelleBase("PassageModeleV2");
var extrait = await ExtraitRigDev.ConstruireAsync(chaineRigDev, modeleV2.Connexion, entieres, extraits, Info, liensDesCartes);
// Les pieces numerisees de l'extrait pointent les documents fabriques.
await Executer(modeleV2.Connexion, $"""
    UPDATE dbo.VIDIGED_INDEX SET VGIDX_GUID_DOCUMENT = '{EntreesFabriquees.Ordonnance}';
    WITH g AS (SELECT GDRG_GUID_VIDIGED, GDRG_BASE_VIDIGED, ROW_NUMBER() OVER (ORDER BY GDRG_NUM_DOCUMENT) AS n FROM dbo.GED_RIG)
    UPDATE g SET GDRG_BASE_VIDIGED = 'JUDICIAIRE', GDRG_GUID_VIDIGED = CASE n WHEN 1 THEN '{EntreesFabriquees.Requete}' ELSE '{EntreesFabriquees.Perdue}' END;
    """);
var sauvegardeV2 = await Sauvegarder(modeleV2);
var sauvegardeV3 = await Sauvegarder(modeleV3);
Info($"bases modeles en {chrono0.Elapsed.TotalSeconds:0} s : RIG v2 {extrait.Lignes.Values.Sum()} lignes dans {extrait.Lignes.Count} tables tirees de RIG_DEV ; " +
     $"V3 a jour des {Migrateur.Lire(migrations).Count} migrations");
Exiger(extrait.Lignes.GetValueOrDefault("NUMERO_METIER") > 0 && nommees.All(t => extrait.Lignes.ContainsKey(t)),
    $"base RIG v2 modele : NUMERO_METIER entiere ({extrait.Lignes.GetValueOrDefault("NUMERO_METIER")} lignes) et les {nommees.Count} tables que lisent les {reglesImport.Count} regles d'import" +
    string.Concat(nommees.Where(t => !extrait.Lignes.ContainsKey(t)).Select(t => $" -- absente : {t}")));
var entrees = new EntreesFabriquees(Path.Combine(temp, "entrees"));
var communV2 = await NouvelleBase("PassageCommunV2");
var vidiged = await NouvelleBase("Vg");   // VIDB_NOMBASE_BD fait 40 caracteres
await entrees.PoserAsync(communV2, vidiged, modeleV3, ["1801", "2801", "4302", "6901", "9871"]);

// Le catalogue commun : la copie de COMMUN_RIG.dbo.GREFFE (40 greffes exploites) reprise par la V3 (SOC-007).
var communRig = await NouvelleBase("PassageCommunRig");
await Executer(communRig.Connexion, await File.ReadAllTextAsync(Path.Combine(racine, "tests", "SocleGreffesCheck", "commun_rig_greffe.sql")));
async Task<BaseJetable> NouvelleCommune(string nom)
{
    var c = await Copie(nom, sauvegardeV3, modeleV3);
    await using var v2 = new SqlConnection(SansPool(communRig.Connexion));
    await using var v3 = new SqlConnection(SansPool(c.Connexion));
    await v2.OpenAsync();
    await v3.OpenAsync();
    await RepriseCatalogue.ReprendreAsync(v2, v3, "banc.passage");
    return c;
}
async Task Pointer(BaseJetable commune, string code, BaseJetable v2, BaseJetable v3) => await Executer(commune.Connexion,
    $"UPDATE soc.Greffe SET Serveur = '{instance}', BaseV2 = '{v2.Nom}', BaseV3 = '{v3.Nom}', ModifiePar = 'banc.passage', ModifieLe = SYSDATETIME() " +
    $"WHERE CodeGreffe = '{code}';");
// Ce qu'est une base RIG v2 : le nombre et le contenu des lignes de chaque table, et ses objets. Deux empreintes egales : rien n'y a ete ecrit.
async Task<string> EmpreinteV2(BaseJetable v2)
{
    using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
    foreach (var t in await Lignes(v2.Connexion, "SELECT name FROM sys.tables WHERE schema_id = SCHEMA_ID('dbo') ORDER BY name"))
    {
        var cols = await Valeur(v2.Connexion, $"SELECT STRING_AGG(CAST(QUOTENAME(c.name) AS nvarchar(max)), ', ') FROM sys.columns c JOIN sys.types y ON y.user_type_id = c.user_type_id WHERE c.object_id = OBJECT_ID('dbo.[{t}]') AND y.name NOT IN ('text', 'ntext', 'image', 'xml')");
        sha.AppendData(System.Text.Encoding.UTF8.GetBytes(t + await Valeur(v2.Connexion, $"SELECT CONCAT(COUNT_BIG(*), '/', CHECKSUM_AGG(BINARY_CHECKSUM({cols}))) FROM dbo.[{t}]")));
    }
    foreach (var l in await Lignes(v2.Connexion, "SELECT name, type, CONVERT(varchar(30), modify_date, 126) FROM sys.objects WHERE is_ms_shipped = 0 ORDER BY name"))
        sha.AppendData(System.Text.Encoding.UTF8.GetBytes(l));
    return Convert.ToHexString(sha.GetHashAndReset());
}
async Task<bool> EnLectureSeule(BaseJetable b) => await Nombre(master, $"SELECT CAST(is_read_only AS int) FROM sys.databases WHERE name = N'{b.Nom}'") == 1;
async Task<string> Fiche(BaseJetable c, string code) => (await Lignes(c.Connexion, $"SELECT BaseV2, ISNULL(CONVERT(varchar(16), PassageLocal, 126), '-'), CASE WHEN ArchiveLe IS NULL THEN 'RIG v2' ELSE 'archive' END FROM soc.Greffe WHERE CodeGreffe = '{code}'")).Single();
// Le nombre de lignes de chaque table que le passage remplit : une ligne venue deux fois se verrait la.
async Task<Dictionary<string, long>> LignesV3(BaseJetable v3)
{
    var d = new Dictionary<string, long>();
    foreach (var t in reglesImport.Select(r => r.Table.Cible).Distinct(StringComparer.OrdinalIgnoreCase)) d[t] = await Nombre(v3.Connexion, $"SELECT COUNT_BIG(*) FROM {t}");
    foreach (var t in new[] { "soc.Compte", "soc.CompteRole", "soc.Fonction", "soc.Reglage", "num.Compteur", "num.NumeroRendu", "v2.GED_RIG", "commun.RIG_PARAMETRE", "soc.GabaritReda", "edi.ModeleLotUn" })
        d[t] = await Nombre(v3.Connexion, $"SELECT COUNT_BIG(*) FROM {t}");
    return d;
}

// Demain 07:00 : un passage dont l'heure n'est pas atteinte.
var demain = DateOnly.FromDateTime(DateTime.Now.AddDays(1));
var passageDemain = demain.ToDateTime(new TimeOnly(7, 0));
string Iso(DateTime d) => d.ToString("yyyy-MM-ddTHH:mm:ss", System.Globalization.CultureInfo.InvariantCulture);

try
{
var commune = await NouvelleCommune("PassageCommune");
var fiches = (await Lignes(commune.Connexion, "SELECT CodeGreffe, Nom, Serveur, EstBeta, EstOutreMer, ISNULL(Fuseau, '') FROM soc.Greffe ORDER BY CodeGreffe"))
             .Select(l => l.Split('|')).ToDictionary(x => x[0]);
Exiger(fiches.Count == 40 && fiches.Values.Count(f => f[3] == "True") == 3 && fiches.Values.Count(f => f[4] == "True") == 6,
    $"catalogue commun repris de COMMUN_RIG : {fiches.Count} greffes, {fiches.Values.Count(f => f[3] == "True")} beta, {fiches.Values.Count(f => f[4] == "True")} outre-mer");

OptionsPassage Options(BaseJetable c, string code) => new(SansPool(c.Connexion), code)
{
    Coffre = coffre, Authentification = authentification, Auteur = "banc.passage", Suivre = Info, Essai = true, PassageLocal = passageDemain,
    Sources = new(communV2.Connexion, communV2.Connexion, null), GabaritsReda = entrees.Reda, ModelesLotUn = entrees.LotUn, ModelesCommuns = entrees.LotUn,
    Supports = new(EntreesFabriquees.SupportEcrit, Path.GetDirectoryName(entrees.Support)!),
};
string[] OptionsCli = ["--authentification", authentification, "--gabarits-reda", entrees.Reda, "--modeles-lot-un", entrees.LotUn, "--modeles-communs", entrees.LotUn,
                       "--supports-vidiged", entrees.OptionSupports];
async Task<(int Code, string Texte)> Outil(params string[] args)
{
    var sortie = new StringWriter();
    var code = await RigV3.Passage.LigneDeCommande.ExecuterAsync(args, sortie, coffre);
    return (code, sortie.ToString());
}
Task<(int Code, string Texte)> Cli(string commande, BaseJetable c, string code, params string[] plus)
    => Outil([commande, "--commune", SansPool(c.Connexion), "--greffe", code, .. OptionsCli, .. plus]);
void Regler(string? commun) { Environment.SetEnvironmentVariable("RepriseCommune__CommunV2", commun); Environment.SetEnvironmentVariable("RepriseCommune__ImpressionV2", commun); }
void Montrer(string texte) => Info(string.Join("\n        ", texte.Split('\n').Where(l => !l.StartsWith("           ", StringComparison.Ordinal))
    .Select(l => l.TrimEnd().Length > 400 ? l[..400] + "..." : l.TrimEnd())).Trim());

// ====================================================================================================
// A. Le feu
// ====================================================================================================
BaseJetable v2B = await Copie("PassageBourgesV2", sauvegardeV2, modeleV2), v3B = await Copie("PassageBourgesV3", sauvegardeV3, modeleV3);
BaseJetable v2C = await Copie("PassageChartresV2", sauvegardeV2, modeleV2), v3C = await Copie("PassageChartresV3", sauvegardeV3, modeleV3);
BaseJetable v2P = await Copie("PassageLePuyV2", sauvegardeV2, modeleV2), v3P = await Copie("PassageLePuyV3", sauvegardeV3, modeleV3);

var loin = await Cli("feu", commune, "1801", "--essai");
Exiger(loin.Code == 1 && loin.Texte.Contains("n'est pas sur ce poste"), $"SOC-024 T02 : un greffe dont l'instance n'est pas sur ce poste ({fiches["1801"][2]}) : feu rouge, sans s'y connecter (code {loin.Code})");
var chronoDistant = Stopwatch.StartNew();
const string CommuneDistante = @"Server=SQL-PROD\PROD;Database=RIGV3_COMMUN;Integrated Security=True;TrustServerCertificate=True;Connect Timeout=30";
var distant = await Outil("passer", "--commune", CommuneDistante, "--greffe", "8002");
Exiger(distant.Code == 2 && distant.Texte.Contains("le catalogue (SQL-PROD") && chronoDistant.Elapsed < TimeSpan.FromSeconds(10),
    $"SOC-024 T02 : un catalogue d'un autre poste est refuse sans s'y connecter (code {distant.Code}, {chronoDistant.ElapsedMilliseconds} ms)");

await Pointer(commune, "1801", v2B, v3B);
await Pointer(commune, "2801", v2C, v3C);
await Pointer(commune, "4302", v2P, v3P);
var v2Avant = await EmpreinteV2(v2B);
Regler(null);
var rouge = await Outil("feu", "--commune", SansPool(commune.Connexion), "--greffe", "1801", "--authentification", authentification,
                        "--gabarits-reda", Path.Combine(temp, "absent"), "--modeles-lot-un", Path.Combine(temp, "absent"));
Montrer(rouge.Texte);
Exiger(rouge.Code == 1 && new[] { "tables importees", "base commune de RIG v2", "pieces numerisees", "gabarits REDA", "modeles d'edition en lot" }.All(m => rouge.Texte.Contains($"MANQUE  {m}"))
       && rouge.Texte.Contains("RepriseCommune:CommunV2") && rouge.Texte.Contains("--gabarits-reda") && rouge.Texte.Contains("ROUGE : 5 manque(s)"),
    $"feu : sans les entrees, rouge (code {rouge.Code}) ; les 5 manques sont nommes d'un coup, avec le reglage qui les branche");
Regler(communV2.Connexion);
var strict = await Cli("feu", commune, "1801");
Exiger(strict.Code == 1 && strict.Texte.Contains("ROUGE : 1 manque(s)") && strict.Texte.Contains("GED_RIG") && strict.Texte.Contains("du plan-ed72ac5b"),
    $"feu : tout branche, il reste rouge tant que des tables remplies de RIG v2 n'ont pas de regle d'import, nommees par lot (code {strict.Code})");
var exploite = await Cli("feu", commune, "1801", "--essai", "--exploitation");
var vert = await Cli("feu", commune, "1801", "--essai");
Montrer(vert.Texte);
Exiger(vert.Code == 0 && vert.Texte.Contains("VERT") && vert.Texte.Contains("RESERVE ESSAI") && exploite.Code == 1,
    $"feu : en essai, vert (code {vert.Code}), les tables sans regle en reserve ; un essai est refuse avec --exploitation (code {exploite.Code})");
Exiger(await EmpreinteV2(v2B) == v2Avant && await Nombre(v3B.Connexion, "SELECT (SELECT COUNT(*) FROM soc.PassageEtape) + (SELECT COUNT(*) FROM soc.Certification) + (SELECT COUNT(*) FROM imp.Import)") == 0
       && await Fiche(commune, "1801") == $"{v2B.Nom}|-|RIG v2", "feu : lecture seule, ni RIG v2, ni la base V3, ni le catalogue n'ont bouge");
var refuse = await Cli("passer", commune, "1801");
Exiger(refuse.Code == 2 && await EmpreinteV2(v2B) == v2Avant && !await EnLectureSeule(v2B), $"passer sur un feu rouge : refuse, rien touche (code {refuse.Code})");

// ====================================================================================================
// B. Trois greffes sur une meme instance
// ====================================================================================================
// B0. Les pieces d'avance, puis Bourges passe, par l'outil.
var avance = await Cli("pieces", commune, "1801");
Exiger(avance.Code == 0 && avance.Texte.Contains("2 piece(s) copiee(s)") && !await EnLectureSeule(v2B) && await Fiche(commune, "1801") == $"{v2B.Nom}|-|RIG v2",
    $"pieces : copiees d'avance, RIG v2 ouvert, sans attendre le reste du feu (code {avance.Code}){(avance.Code == 0 ? "" : " " + avance.Texte)}");
var rapportB = Path.Combine(temp, "passages", "passage-1801.json");
var b = await Cli("passer", commune, "1801", "--essai", "--passage", Iso(passageDemain), "--rapport", rapportB);
Montrer(b.Texte[Math.Max(0, b.Texte.LastIndexOf("Passage du greffe", StringComparison.Ordinal))..]);
var rB = RapportPassage.Lire(rapportB);
Exiger(b.Code == 0 && rB.Etapes.Select(e => e.Nom).SequenceEqual(EtapesPassage.Ordre) && rB.Etapes.All(e => e.Etat == EtatsEtape.Faite) && rB.Ecarts.Count == 0,
    $"SOC-024 CA02 : Bourges passe (code {b.Code}) en {rB.DureeMs / 1000.0:0} s, les {EtapesPassage.Ordre.Count} etapes faites dans l'ordre : {string.Join(" > ", rB.Etapes.Select(e => $"{e.Nom} {e.DureeMs} ms"))}");
Exiger(Convert.ToInt32(await Valeur(v3B.Connexion, "SELECT TOP (1) Code FROM soc.EvenementTechnique WHERE Chaine = 'JNP' ORDER BY Seq")) == 260
       && await Nombre(v3B.Connexion, "SELECT COUNT(*) FROM soc.Certification WHERE CodeGreffe = '1801'") == 1,
    "SOC-018 CA01 : les chaines signees sont ouvertes au passage, l'evenement 260 en premier maillon");
if (b.Code != 0) throw new InvalidOperationException("le premier passage n'a pas abouti : la suite du banc n'a pas de sens");
var temoin = await LignesV3(v3B);
Exiger(rB.LignesImportees > 0 && temoin["rcs.Dossier"] > 0 && temoin["soc.Compte"] == await Nombre(modeleV2.Connexion, "SELECT COUNT(*) FROM dbo.UTILISATEUR")
       && await Nombre(v3B.Connexion, "SELECT COUNT(*) FROM imp.Import WHERE Etat <> 'Fini'") == 0,
    $"import : {rB.LignesImportees} lignes, {temoin.Values.Sum()} dans {temoin.Count} tables ; les comptes, que l'import ne porte pas, sont la ({temoin["soc.Compte"]})");
// Un compteur en double dans RIG v2 garde le plus grand (NUM-005 CA03) ; « Q » : une serie par jour.
var compteursFaux = await Nombre(v3B.Connexion, $"""
    SELECT COUNT(*) FROM (SELECT NMMTR_TYPE_METIER AS t, NMMTR_ANNEE AS a, CASE WHEN NMMTR_STRUCTURE_NUMERO LIKE '%Q%' THEN ISNULL(NMMTR_QUANTIEME, 0) ELSE 0 END AS j, MAX(NMMTR_CHRONO) AS c
        FROM [{v2B.Nom}].dbo.NUMERO_METIER WHERE NMMTR_ATTRIBUTION_ERRONEE = 0 GROUP BY NMMTR_TYPE_METIER, NMMTR_ANNEE, CASE WHEN NMMTR_STRUCTURE_NUMERO LIKE '%Q%' THEN ISNULL(NMMTR_QUANTIEME, 0) ELSE 0 END) v
    LEFT JOIN num.Compteur k ON k.Type = v.t AND k.Annee = v.a AND k.Jour = v.j WHERE k.Type IS NULL OR ISNULL(k.Chrono, 0) <> v.c
    """);
Exiger(compteursFaux == 0 && temoin["num.Compteur"] > 0, $"compteurs legaux : chacun des compteurs de RIG v2 a sa derniere valeur dans la V3 ({temoin["num.Compteur"]} compteurs, {compteursFaux} different(s))");
await using (var cn = new SqlConnection(v3B.Connexion))
{
    await cn.OpenAsync();
    var pareilles = 0;
    foreach (var (guid, octets) in EntreesFabriquees.Documents)
        if ((await PiecesNumerisees.LireAsync(cn, null, guid, CancellationToken.None)).Fichier is { } lu && lu.AsSpan().SequenceEqual(octets)) pareilles++;
    Exiger(pareilles == 2 && rB.Reserves.Any(x => x.Contains(EntreesFabriquees.Perdue.ToString("D"))),
        "pieces numerisees : les deux documents se lisent dans la V3 comme les ecrans les lisent, a l'octet ; celle que VidiGED n'a plus est nommee en reserve");
}
Exiger(temoin["commun.RIG_PARAMETRE"] == 3 && temoin["soc.GabaritReda"] == 10 && temoin["edi.ModeleLotUn"] == 3, "parametres d'echange (3), gabarits REDA (10) et modeles d'edition en lot (3) repris");
var ecritureRefusee = 0;
try { await Executer(v2B.Connexion, "UPDATE dbo.NUMERO_METIER SET NMMTR_CHRONO = NMMTR_CHRONO + 1"); } catch (SqlException e) { ecritureRefusee = e.Number; }
Exiger(await EnLectureSeule(v2B) && ecritureRefusee == 3906 && await EmpreinteV2(v2B) == v2Avant && await Fiche(commune, "1801") == $"{v2B.Nom}|{passageDemain:yyyy-MM-ddTHH:mm}|archive",
    $"archive : la base RIG v2 de Bourges est en lecture seule (une ecriture : erreur {ecritureRefusee}), intacte a la ligne pres ; le catalogue garde son nom et dit « archive »");
var catalogueB = Options(commune, "1801").Catalogue();
var ficheB = (await catalogueB.LireAsync("1801"))!;
Exiger(RegleAiguillage.Aiguiller("ancienne", ficheB.PassageLocal, passageDemain.AddYears(-3), passageDemain, null, ficheB.ArchiveLe).Logiciel == Logiciels.V3 && ficheB.BaseV3CreeeLe is not null,
    "aiguillage : une affaire d'avant le passage se traite dans la V3 ; RIG v2 ne peut plus l'ecrire");

// B1. Chartres : coupe en plein import. Un domaine au moins est fini, la suite ne l'est pas.
var v2CAvant = await EmpreinteV2(v2C);
using var coupure = new CancellationTokenSource();
var coupe = await MoteurPassage.PasserAsync(Options(commune, "2801") with { Suivre = m => { if (m.Contains("rcs.Depot", StringComparison.Ordinal)) coupure.Cancel(); } }, coupure.Token);
Montrer(RigV3.Passage.LigneDeCommande.Texte(coupe));
var finis = await Lignes(v3C.Connexion, "SELECT DISTINCT Domaine FROM imp.ImportDomaine WHERE Etat = 'Fini'");
Exiger(coupe.Issue == IssuesPassage.ResteV2 && coupe.Etapes.Single(e => e.Nom == EtapesPassage.Import).Etat == EtatsEtape.Echec && finis.Count > 0 && !finis.Contains("rcs")
       && !await EnLectureSeule(v2C) && await EmpreinteV2(v2C) == v2CAvant && await Fiche(commune, "2801") == $"{v2C.Nom}|-|RIG v2",
    $"SOC-024 CA03 : Chartres coupe en plein import (domaine(s) deja importe(s) : {string.Join(", ", finis)}) ; il reste dans RIG v2, sa base intacte et ouverte, le catalogue sans passage");
// Le lendemain, un agent a travaille dans RIG v2 : un libelle corrige dans une table deja importee, un numero donne.
const string UnNumero = "UPDATE dbo.NUMERO_METIER SET NMMTR_CHRONO = NMMTR_CHRONO + 1 WHERE NMMTR_ID_NMMTR = (SELECT MAX(NMMTR_ID_NMMTR) FROM dbo.NUMERO_METIER WHERE NMMTR_ATTRIBUTION_ERRONEE = 0 AND NMMTR_CHRONO > 0);";
var libelle = reglesImport.Single(r => r.Table.Cible == "ref.Civilite").Table.Origine!;
var (colV2, colV3) = (libelle.Colonnes.First(x => x.V3 == "Libelle").V2, "Libelle");
string UnLibelle(string texte) => $"UPDATE TOP (1) dbo.[{libelle.Table}] SET [{colV2}] = '{texte}';";
await Executer(v2C.Connexion, UnLibelle("Corrige") + UnNumero);
// Coupe une seconde fois plus loin, apres les compteurs ; un numero est encore donne.
var coupe2 = await MoteurPassage.PasserAsync(Options(commune, "2801") with { EchecSimule = EtapesPassage.Gabarits, Suivre = null });
await Executer(v2C.Connexion, UnNumero);
var c = await MoteurPassage.PasserAsync(Options(commune, "2801") with { Suivre = null });
Montrer(RigV3.Passage.LigneDeCommande.Texte(c));
var lignesC = await LignesV3(v3C);
var differentes = temoin.Where(t => lignesC[t.Key] != t.Value).Select(t => $"{t.Key} {lignesC[t.Key]} au lieu de {t.Value}").ToList();
string Detail(RapportPassage r, string etape) => r.Etapes.Single(e => e.Nom == etape).Detail;
Exiger(coupe2.Issue == IssuesPassage.ResteV2 && Detail(coupe2, EtapesPassage.Import).Contains("import refait") && Detail(c, EtapesPassage.Chaines).Contains("deja ouvertes")
       && Detail(c, EtapesPassage.Import).Contains("deja importe") && Detail(c, EtapesPassage.Compteurs).Contains("repris de nouveau"),
    $"relance : ce qui est fait reste (chaines, import) ; ce que RIG v2 a change entre-temps est vu et refait (libelle corrige, numero donne) [{Detail(coupe2, EtapesPassage.Import)} / {Detail(c, EtapesPassage.Import)} / {Detail(c, EtapesPassage.Compteurs)}]");
Exiger(c.Issue == IssuesPassage.Passe && differentes.Count == 0 && await Nombre(v3C.Connexion, "SELECT COUNT(*) FROM soc.EvenementTechnique WHERE Code = 260") == 1,
    $"SOC-024 CA03 : relance, Chartres passe sans doublon : ses {lignesC.Count} tables ont autant de lignes que Bourges, passe d'une traite{(differentes.Count == 0 ? "" : " -- " + string.Join(", ", differentes))}");
Exiger(await Nombre(v3C.Connexion, $"SELECT COUNT(*) FROM ref.Civilite WHERE {colV3} = 'Corrige'") == 1, "relance : la correction faite dans RIG v2 entre les deux passages est dans la V3");
Exiger(await EnLectureSeule(v2C) && (await Fiche(commune, "2801")).EndsWith("|archive", StringComparison.Ordinal) && await EnLectureSeule(v2B),
    "deux greffes passes l'un apres l'autre sur la meme instance, chacun sa base en archive");

// L'ancienne coupure vidait le nom de la base : la deuxieme fiche videe d'une instance etait refusee.
var ancienne = 0;
try
{
    await Executer(commune.Connexion, "SET XACT_ABORT ON; BEGIN TRAN; UPDATE soc.Greffe SET BaseV2 = '', ModifiePar = 'banc', ModifieLe = SYSDATETIME() WHERE CodeGreffe = '1801'; " +
                                      "UPDATE soc.Greffe SET BaseV2 = '', ModifiePar = 'banc', ModifieLe = SYSDATETIME() WHERE CodeGreffe = '2801'; ROLLBACK;");
}
catch (SqlException e) { ancienne = e.Number; }
var retirer = 0;
try { await Executer(commune.Connexion, "UPDATE soc.Greffe SET ArchiveLe = NULL, ModifiePar = 'banc', ModifieLe = SYSDATETIME() WHERE CodeGreffe = '1801'"); } catch (SqlException e) { retirer = e.Number; }
Exiger(ancienne == 2627 && retirer == 51705, $"contre-epreuve : vider le nom de deux bases d'une instance leve {ancienne} ; l'etat « archive » ne se retire pas ({retirer})");
var encore = await Cli("passer", commune, "1801", "--essai");
var rouvrirPasse = await Cli("rouvrir", commune, "1801");
Exiger(encore.Code == 2 && encore.Texte.Contains("deja passe") && rouvrirPasse.Code == 2 && await EnLectureSeule(v2B), $"un greffe passe ne repasse pas (code {encore.Code}) et son archive ne se rouvre pas (code {rouvrirPasse.Code})");

// B2. Le Puy : quatre echecs, il reste dans RIG v2.
var v2PAvant = await EmpreinteV2(v2P);
async Task<bool> LePuyIntact(string attendue) => !await EnLectureSeule(v2P) && await EmpreinteV2(v2P) == attendue && await Fiche(commune, "4302") == $"{v2P.Nom}|-|RIG v2"
                                                 && await Nombre(master, $"SELECT COUNT(*) FROM sys.databases WHERE source_database_id = DB_ID(N'{v2P.Nom}')") == 0;
var p1 = await MoteurPassage.PasserAsync(Options(commune, "4302") with { EchecSimule = EtapesPassage.ControleEcarts, Suivre = null });
Exiger(p1.Issue == IssuesPassage.ResteV2 && IssuesPassage.Code(p1.Issue) == 1 && p1.Etapes.Where(e => e.Nom is EtapesPassage.Archive or EtapesPassage.Ouverture).All(e => e.Etat == EtatsEtape.NonJouee) && await LePuyIntact(v2PAvant),
    "SOC-024 CA03 : Le Puy, echec au controle des ecarts : rien de la suite n'est joue, sa base RIG v2 est identique a la ligne pres, ouverte, sans instantane laisse, le catalogue inchange");
// Un agent ecrit entre le controle et la mise en lecture seule : c'est le controle rejoue sur l'archive qui le voit.
var p2 = await MoteurPassage.PasserAsync(Options(commune, "4302") with
{
    Suivre = null,
    ApresEtape = async (etape, _) => { if (etape == EtapesPassage.ControleEcarts) await Executer(v2P.Connexion, UnLibelle("Derniere")); },
});
Montrer(RigV3.Passage.LigneDeCommande.Texte(p2));
var v2PSaisie = await EmpreinteV2(v2P);
Exiger(p2.Issue == IssuesPassage.ResteV2 && p2.Etapes.Single(e => e.Nom == EtapesPassage.Archive).Etat == EtatsEtape.Echec && p2.Etapes.Last() is { Nom: EtapesPassage.Reouverture, Etat: EtatsEtape.Faite }
       && p2.Ecarts.Any(e => e.Comparateur == "donnees" && e.Detail.Contains("Derniere")) && v2PSaisie != v2PAvant && await LePuyIntact(v2PSaisie),
    "SOC-024 CA04 : un agent ecrit apres le controle -> le controle rejoue sur l'archive nomme sa saisie, RIG v2 est rouverte, la saisie y est toujours");
// Le support VidiGED disparait : jamais une piece « absente » de plus sans le dire.
var v3P2 = await Copie("PassageLePuyV3b", sauvegardeV3, modeleV3);
await Pointer(commune, "4302", v2P, v3P2);
var ailleurs = entrees.Support + ".absent";
File.Move(entrees.Support, ailleurs);
var feuPiece = await Cli("feu", commune, "4302", "--essai");
var feuAcceptee = await Cli("feu", commune, "4302", "--essai", "--pieces-illisibles", "2");
File.Move(ailleurs, entrees.Support);
Exiger(feuPiece.Code == 1 && feuPiece.Texte.Contains("support JUDICIAIRE introuvable") && feuAcceptee.Code == 0 && await LePuyIntact(v2PSaisie),
    $"pieces : un support VidiGED introuvable fait le feu rouge (code {feuPiece.Code}) ; l'exploitant peut en accepter un nombre dit (code {feuAcceptee.Code})");
// Un poste eteint pendant l'archive : la base RIG v2 reste fermee, et l'outil sait que c'est lui.
async Task PosteEteint()
{
    await Executer(v3P2.Connexion, "INSERT INTO soc.PassageEtape (Etape) VALUES ('archive')");
    await Executer(master, $"ALTER DATABASE [{v2P.Nom}] SET READ_ONLY WITH ROLLBACK IMMEDIATE");
}
await PosteEteint();
Regler(null);
var fermeRouge = await Cli("passer", commune, "4302", "--essai");
var rouverteParLeRefus = !await EnLectureSeule(v2P);
Regler(communV2.Connexion);
await PosteEteint();
var rouvrir = await Cli("rouvrir", commune, "4302");
var rienARouvrir = await Cli("rouvrir", commune, "4302");
Exiger(fermeRouge.Code == 2 && rouverteParLeRefus && rouvrir.Code == 0 && rienARouvrir.Code == 2 && await LePuyIntact(v2PSaisie),
    $"poste eteint pendant l'archive : une relance refusee (code {fermeRouge.Code}) ou « rouvrir » (code {rouvrir.Code}) rend RIG v2 aux agents ; rien a rouvrir ensuite (code {rienARouvrir.Code})");
await Executer(master, $"ALTER DATABASE [{v2P.Nom}] SET READ_ONLY WITH ROLLBACK IMMEDIATE");
var fermeeAilleurs = await Cli("passer", commune, "4302", "--essai");
var resteeFermee = await EnLectureSeule(v2P);
await Executer(master, $"ALTER DATABASE [{v2P.Nom}] SET READ_WRITE WITH ROLLBACK IMMEDIATE");
Exiger(fermeeAilleurs.Code == 2 && fermeeAilleurs.Texte.Contains("ce n'est pas un passage") && resteeFermee, $"une base RIG v2 fermee par quelqu'un d'autre : refus (code {fermeeAilleurs.Code}), l'outil n'y touche pas");
// Deux passages du meme greffe a la fois.
await using (var tenu = new SqlConnection(SansPool(v3P2.Connexion)))
{
    await tenu.OpenAsync();
    await new SqlCommand("EXEC sp_getapplock @Resource = 'rigv3-passage', @LockMode = 'Exclusive', @LockOwner = 'Session'", tenu).ExecuteNonQueryAsync();
    var second = await Cli("passer", commune, "4302", "--essai");
    Exiger(second.Code == 2 && second.Texte.Contains("tourne deja"), $"un second passage du meme greffe en meme temps est refuse (code {second.Code}){(second.Texte.Contains("tourne deja") ? "" : second.Texte)}");
}
Exiger(await LePuyIntact(v2PSaisie) && await EnLectureSeule(v2B) && await EnLectureSeule(v2C),
    "TROIS GREFFES, UNE INSTANCE : Bourges et Chartres sont passes, Le Puy est intact dans RIG v2");
var tableau = await Outil("tableau", "--dossier", Path.Combine(temp, "passages"));
Exiger(tableau.Texte.Contains("1801") && tableau.Texte.Contains(EtapesPassage.Ouverture), "SOC-024 CA06 : « tableau » montre l'issue et l'etape atteinte, lues dans les rapports de passage");

// ====================================================================================================
// G. Rien de l'ancien passage
// ====================================================================================================
var interdits = new Regex(@"MoteurTransfert|RetourBeta|bascule\.sql|retour\.sql|fin-de-beta|FinBeta|ScriptSqlcmd|rec\.(Correspondance|FileRecopie|EtatRetour)", RegexOptions.CultureInvariant);
var restes = Directory.GetFiles(Path.Combine(racine, "Outils", "Passage")).Where(f => f.EndsWith(".cs", StringComparison.Ordinal) || f.EndsWith(".csproj", StringComparison.Ordinal))
    .SelectMany(f => File.ReadLines(f).Select((l, i) => (F: $"{Path.GetFileName(f)}:{i + 1}", L: l))).Where(l => interdits.IsMatch(l.L)).Select(l => l.F).ToList();
Exiger(restes.Count == 0, $"Outils/Passage n'appelle ni l'ancien transfert, ni la bascule et le retour de la beta a deux sens{(restes.Count == 0 ? "" : " -- " + string.Join(", ", restes))}");

// ====================================================================================================
// C. Jour de passage et repetitions generales
// ====================================================================================================
var codePlan = await Outil("jour-j", "--commune", SansPool(commune.Connexion), "--jour", demain.ToString("yyyy-MM-dd"), "--plan", Path.Combine(temp, "plan.json"));
var plan = PlanJourJ.Calculer(await catalogueB.ListerAsync(), demain, PlanJourJ.OuvertureParDefaut);
var papeete = plan.Passages.Single(p => p.Code == "9871");
var ecartPapeete = (papeete.HeureParis - papeete.PassageLocal).TotalHours;
Exiger(codePlan.Code == 0 && plan.Passages.Count == 38 && plan.Passages.Count(p => p.Vague == PlanJourJ.OutreMer) == 6 && plan.DejaPasses.Select(p => p.Code).SequenceEqual(["1801", "2801"])
       && plan.Passages.All(p => p.PassageLocal == demain.ToDateTime(new TimeOnly(7, 0))) && plan.Passages[^1].Code == "9871" && ecartPapeete is 11 or 12
       && plan.Passages.Zip(plan.Passages.Skip(1)).All(x => x.First.PassageUtc <= x.Second.PassageUtc),
    $"SOC-024 CA01 : plan du {demain:yyyy-MM-dd} : les 38 greffes encore dans RIG v2 (6 d'outre-mer), chacun a 07:00 a SON heure locale, ranges par heure reelle " +
    $"({plan.Passages[0].Code} en premier a {plan.Passages[0].HeureParis:HH:mm} heure de Paris, Papeete en dernier a {papeete.HeureParis:HH:mm}) ; les 2 passes a part");
var planDeux = await Outil("jour-j", "--commune", SansPool(commune.Connexion), "--jour", demain.ToString("yyyy-MM-dd"), "--greffes", "4302,9871");
var planFaux = await Outil("jour-j", "--commune", SansPool(commune.Connexion), "--jour", demain.ToString("yyyy-MM-dd"), "--greffes", "1801");
Exiger(planDeux.Code == 0 && planDeux.Texte.Contains(": 2 greffe(s)") && planFaux.Code == 2, $"greffe par greffe : le plan se limite aux greffes nommes ; un greffe deja passe y est refuse (code {planFaux.Code})");
using (var sites = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(racine, "Outils", "Livraison", "sites.json"))))
    Exiger(TimeOnly.Parse(sites.RootElement.GetProperty("ouverture").GetProperty("debut").GetString()!) == PlanJourJ.OuvertureParDefaut,
        $"SOC-024 CA01 : l'heure d'ouverture du plan ({PlanJourJ.OuvertureParDefaut:HH\\:mm}) est celle des fenetres de livraison (Outils\\Livraison\\sites.json)");

// Une repetition ne s'ecrit jamais sur la production (SOC-025 CA06) : un greffe du catalogue sur SQL-PROD -> refus avant tout passage.
var prod = await Outil("repeter", "--commune", SansPool(commune.Connexion), "--jour", demain.ToString("yyyy-MM-dd"), "--numero", "1", "--rapport", Path.Combine(temp, "prod.json"), "--greffes", "0101");
Exiger(prod.Code == 2 && prod.Texte.Contains("SOC-025 CA06") && !File.Exists(Path.Combine(temp, "prod.json")),
    $"SOC-025 CA06 : une repetition dont un greffe vise une instance de production ({fiches["0101"][2]}) est refusee avant tout passage (code {prod.Code})");

// Trois repetitions (Lyon, metropole ; Papeete, outre-mer), chacune sur ses copies neuves et son catalogue d'essai.
var repetitions = Path.Combine(temp, "repetitions");
var codesRep = new List<int>();
for (var n = 1; n <= 3; n++)
{
    var communeR = await NouvelleCommune($"PassageRep{n}Commune");
    foreach (var code in new[] { "6901", "9871" })
        await Pointer(communeR, code, await Copie($"PassageRep{n}V2{code}", sauvegardeV2, modeleV2), await Copie($"PassageRep{n}V3{code}", sauvegardeV3, modeleV3));
    var rep = await Outil([
        "repeter", "--commune", SansPool(communeR.Connexion), "--jour", demain.ToString("yyyy-MM-dd"), "--numero", n.ToString(),
        "--rapport", Path.Combine(repetitions, $"repetition-{n}.json"), "--greffes", "6901,9871", .. OptionsCli, "--dossier-passages", Path.Combine(temp, $"passages-rep{n}"),
        .. (n == 1 ? new[] { "--simuler-echec", $"6901:{EtapesPassage.ControleEcarts}" } : [])]);
    codesRep.Add(rep.Code);
    Info(string.Join("\n        ", rep.Texte.Split('\n').Where(l => l.StartsWith("Repetition") || l.StartsWith("  ") && !l.StartsWith("     ")).Select(l => l.TrimEnd())));
}
// La regle « durees stables » (SOC-025 CA04) se juge ici sur des durees posees : celles d'un serveur de poste, charge par d'autres bancs, varient du simple au double.
for (var n = 1; n <= 3; n++)
{
    var fichierR = Path.Combine(repetitions, $"repetition-{n}.json");
    var lue = RapportRepetition.Lire(fichierR);
    Info($"repetition {n} : {string.Join(", ", lue.Bases.Select(x => $"{x.Greffe} {x.DureeMs / 1000.0:0} s"))} (mesure)");
    foreach (var x in lue.Bases) x.DureeMs = 60_000 + 1_000 * n;
    await File.WriteAllTextAsync(fichierR, lue.EnJson());
}
var r1 = RapportRepetition.Lire(Path.Combine(repetitions, "repetition-1.json"));
var r2 = RapportRepetition.Lire(Path.Combine(repetitions, "repetition-2.json"));
var r3 = RapportRepetition.Lire(Path.Combine(repetitions, "repetition-3.json"));
Exiger(codesRep.All(x => x == 0) && r1.Bases.Single(x => x.Greffe == "6901").Issue == IssuesPassage.ResteV2 && r1.Bases[0].Greffe == "6901" && r1.Bases.Single(x => x.Greffe == "9871").Issue == IssuesPassage.Passe,
    "SOC-024 CA03 / T06 : repetition 1, echec simule sur Lyon : il reste dans RIG v2 ; Papeete, qui passe apres lui, passe quand meme");
Exiger(new[] { r2, r3 }.All(r => r.Bases.Count == 2 && r.Bases.All(b => b.Issue == IssuesPassage.Passe)),
    $"SOC-025 T02 : repetitions 2 et 3 : Lyon et Papeete passes ({string.Join(", ", new[] { r1, r2, r3 }.Select(r => $"r{r.Numero} {MoteurRepetition.TexteDuree(r.DureeMs)}"))})");

var sortieComp1 = new StringWriter();
var codeComp1 = await RigV3.Passage.LigneDeCommande.ExecuterAsync(["comparer", "--repetitions", repetitions], sortieComp1);
Exiger(codeComp1 == 1 && sortieComp1.ToString().Contains("MANQUE   SOC-025 CA02") && sortieComp1.ToString().Contains("6901"),
    $"SOC-025 CA02 : l'ecart de la repetition 1 (Lyon reste dans RIG v2) sans explication arrete la comparaison (code {codeComp1})");
var explications = Path.Combine(temp, "explications.json");
await File.WriteAllTextAsync(explications, JsonSerializer.Serialize(new[] { new Explication(1, "6901", "echec simule au controle des ecarts (SOC-024 T06)") }));
var defautsRep = Path.Combine(temp, "defauts-repetitions.json");
await File.WriteAllTextAsync(defautsRep, JsonSerializer.Serialize(new[] { new DefautRepetition("REP-001", 1, "6901", EtapesPassage.ControleEcarts, true, "#banc") }));
var sortieComp2 = new StringWriter();
var codeComp2 = await RigV3.Passage.LigneDeCommande.ExecuterAsync(["comparer", "--repetitions", repetitions, "--explications", explications,
                                                                  "--defauts", defautsRep, "--bases", "6901,9871"], sortieComp2);
Info(sortieComp2.ToString().Trim().Replace("\n", "\n        "));
Exiger(codeComp2 == 0 && Regex.Matches(sortieComp2.ToString(), @"^OK ", RegexOptions.Multiline).Count >= 10,
    "SOC-025 CA01-CA06 : avec l'ecart explique et le defaut rejoue, les 3 repetitions sont conformes : toutes les bases, rapport par etape, nuit tenue, " +
    "derniere sans ecart, durees stables, defaut rejoue, aucune ecriture en production");

// Contre-epreuves sur les memes rapports : chaque regle refuse son cas.
var regles = new ComparaisonRepetitions.Regles
{
    BasesAttendues = ["6901", "9871"],
    Explications = ComparaisonRepetitions.LireExplications(explications),
    Defauts = ComparaisonRepetitions.LireDefauts(defautsRep),
};
RapportRepetition Variante(Action<RapportRepetition> changer)
{
    var v = RapportRepetition.Lire(Path.Combine(repetitions, "repetition-3.json"));
    changer(v);
    return v;
}
bool Refuse(IReadOnlyList<RapportRepetition> reps, string critere) => ComparaisonRepetitions.Comparer(reps, regles).Any(c => !c.Ok && c.Critere == critere);
var refusDeux = Refuse([r1, r2], "SOC-025 CA04");
var refusBase = Refuse([r1, r2, Variante(v => v.Bases.RemoveAll(b => b.Greffe == "9871"))], "SOC-025 CA01");
var refusRejoue = Refuse([r1, r2, Variante(v => v.Bases.RemoveAll(b => b.Greffe == "6901"))], "SOC-025 CA05");
var refusNuit = Refuse([r1, r2, Variante(v => v.DureeMs = (long)TimeSpan.FromHours(11).TotalMilliseconds)], "SOC-025 CA03");
var refusRetard = Refuse([r1, r2, Variante(v => v.Bases[0].FinUtc = v.Bases[0].PassageUtc!.Value.AddMinutes(5))], "SOC-025 CA03");
var refusStable = Refuse([r1, r2, Variante(v => v.Bases[1].DureeMs = v.Bases[1].DureeMs * 10 + 120_000)], "SOC-025 CA04");
var refusEcart = Refuse([r1, r2, Variante(v => v.Bases[1].Ecarts.Add(new EcartPassage("comptes", "1 compte de plus dans la V3")))], "SOC-025 CA04");
var refusProd = Refuse([r1, r2, Variante(v => v.Bases[1].Serveur = @"SQL-PROD\PROD")], "SOC-025 CA06");
var refusExplication = ComparaisonRepetitions.Comparer([r1, r2, r3], regles with { Explications = [] }).Any(c => !c.Ok && c.Critere == "SOC-025 CA02");
Exiger(refusDeux && refusBase && refusRejoue && refusNuit && refusRetard && refusStable && refusEcart && refusProd && refusExplication,
    $"SOC-025 contre-epreuves : 2 repetitions seulement ({refusDeux}), une base manquante ({refusBase}), defaut non rejoue ({refusRejoue}), nuit depassee ({refusNuit}), " +
    $"base finie apres son heure ({refusRetard}), duree instable ({refusStable}), ecart dans la derniere ({refusEcart}), base en production ({refusProd}), " +
    $"ecart non explique ({refusExplication}) : chacune refusee");

// ====================================================================================================
// D. Criteres de la beta (SOC-022 ; SOC-019 CA01, CA05)
// ====================================================================================================
// Le carnet reel n'est que sur le poste qui le tient (RIGV3_CARNET) : absent, ce controle est un ECHEC qui le dit -- jamais
// un vert -- et le reste du banc se joue quand meme (avant le 18/12/2026, l'absence arretait le banc ici sur
// DirectoryNotFoundException, sans jouer la suite). Lot 19 du plan-78e3a1ea.
if (Directory.Exists(carnetReel))
{
    var dossierVide = Path.Combine(temp, "beta-vide");
    Directory.CreateDirectory(dossierVide);
    var sortieReel = new StringWriter();
    var codeReel = await RigV3.Passage.LigneDeCommande.ExecuterAsync(["beta", "demarrer", "--carnet", carnetReel, "--dossier", dossierVide,
        "--commune", SansPool(commune.Connexion), "--bancs", Path.Combine(racine, "tests")], sortieReel);
    Info(sortieReel.ToString().Trim().Replace("\n", "\n        "));
    var storiesReelles = DossierBeta.LireCarnet(carnetReel);
    Exiger(codeReel == 1 && sortieReel.ToString().Contains("MANQUE   SOC-022 CA01 : V3 complete") && sortieReel.ToString().Contains("encore « à valider »")
           && sortieReel.ToString().Contains("MANQUE   SOC-019 CA01") && sortieReel.ToString().Contains("OK       SOC-022 CA02"),
        $"SOC-022 CA01 : sur le carnet reel ({storiesReelles.Count} stories) et sans dossier, la beta ne demarre pas (code {codeReel}) : stories non validees, " +
        "pas de certificat, ni repetition, ni formation ; les greffes beta du catalogue sont bien Le Puy, Chartres et Vienne");
}
else
    Exiger(false, $"SOC-022 CA01 : sur le carnet reel -- {carnetReel} est absent de ce poste : non verifie, a rejouer la ou est le carnet (RIGV3_CARNET)");

// Un dossier complet : trois stories (l'une change le geste de l'agent), citees par un banc, validees ; certificats ; repetitions ;
// formation des 3 greffes beta ; validations ; defauts.
var carnetEssai = Path.Combine(temp, "carnet");
var bancsEssai = Path.Combine(temp, "bancs");
var dossier = Path.Combine(temp, "beta");
Directory.CreateDirectory(carnetEssai);
Directory.CreateDirectory(bancsEssai);
Directory.CreateDirectory(Path.Combine(dossier, "repetitions"));
var betas = new[] { "2801", "3802", "4302" };
var version = RigV3.Passage.LigneDeCommande.VersionV3();
var aujourdhui = DateOnly.FromDateTime(DateTime.Today);
var majeure = string.Join('.', version.Split('.').Take(2));
async Task Ecrire(string chemin, object valeur) => await File.WriteAllTextAsync(chemin, JsonSerializer.Serialize(valeur, RapportPassage.Json));
async Task PoserDossier()
{
    await File.WriteAllTextAsync(Path.Combine(carnetEssai, "essai.json"), """
        [ { "id": "TST-001", "titre": "geste change", "valide_par": "Referent RCS", "validation_greffe_beta": true },
          { "id": "TST-002", "titre": "socle", "valide_par": "Referent Socle", "validation_greffe_beta": false },
          { "id": "TST-003", "titre": "recopie", "valide_par": "Referent Recopie", "validation_greffe_beta": false } ]
        """);
    await File.WriteAllTextAsync(Path.Combine(carnetEssai, "non-repris-essai.json"), """[ { "id": "TST-999", "valide_par": "à valider" } ]""");
    await File.WriteAllTextAsync(Path.Combine(bancsEssai, "Banc.cs"), "// TST-001 CA01, TST-002 CA01, TST-003 CA02\n");
    await Ecrire(Path.Combine(dossier, "certificat-v3.json"), new Certificat("V3", "Organisme d'essai", "COFRAC 5-0000", "NF525-V3-0001", "NF525",
        majeure, aujourdhui.AddDays(-10), aujourdhui.AddYears(3)));
    await Ecrire(Path.Combine(dossier, "certificat-v2.json"), new Certificat("V2", "Organisme d'essai", "COFRAC 5-0000", "NF525-V2-0007", "NF525",
        "2026.5", aujourdhui.AddYears(-1), aujourdhui.AddYears(1)));
    // fix-ok: DirectoryNotFoundException mesuree au 2e lancement : le cas « sans repetition » supprime le dossier, la remise doit le recreer.
    Directory.CreateDirectory(Path.Combine(dossier, "repetitions"));
    foreach (var f in Directory.GetFiles(repetitions)) File.Copy(f, Path.Combine(dossier, "repetitions", Path.GetFileName(f)), true);
    File.Copy(explications, Path.Combine(dossier, "explications.json"), true);
    File.Copy(defautsRep, Path.Combine(dossier, "defauts-repetitions.json"), true);
    await Ecrire(Path.Combine(dossier, "formation.json"), new PlanFormation([.. betas.Select(g => new FormationGreffe(g,
        [new FormationMetier("RCS", 12, 12), new FormationMetier("judiciaire", 4, 4)]))]));
    await Ecrire(Path.Combine(dossier, "validations-beta.json"), betas.Select(g => new ValidationBeta("TST-001", g, "chef de greffe", aujourdhui)).ToList());
    await Ecrire(Path.Combine(dossier, "defauts-beta.json"), new List<DefautBeta>
    {
        new("BETA-001", "#4101", "2801", "libelle tronque dans les demandes", RegleDefauts.Ouvert),
        new("BETA-002", "#4102", "3802", "numero de gestion en double", RegleDefauts.Clos, ActeOuRegistreFaux: true),
    });
}
async Task<(int Code, string Texte)> Beta(string quoi)
{
    var s = new StringWriter();
    var c = await RigV3.Passage.LigneDeCommande.ExecuterAsync(["beta", quoi, "--carnet", carnetEssai, "--dossier", dossier,
        "--commune", SansPool(commune.Connexion), "--bancs", bancsEssai], s);
    return (c, s.ToString());
}
await PoserDossier();
var demarre = await Beta("demarrer");
var termine = await Beta("terminer");
Info(demarre.Texte.Trim().Replace("\n", "\n        "));
Exiger(demarre.Code == 0 && Regex.Matches(demarre.Texte, "^OK ", RegexOptions.Multiline).Count == 7,
    $"SOC-022 CA01 / SOC-019 CA01 : dossier complet -> la beta peut demarrer (code {demarre.Code}) : V3 complete, stories validees, certificat de la V3 " +
    $"(version {majeure}), certificat de la V2 a jour, repetitions sans ecart, formation des 3 greffes beta, greffes beta du catalogue");
Exiger(termine.Code == 0,
    $"SOC-022 CA04 : criteres de fin remplis (un defaut ouvert non bloquant, le bloquant clos ; validations des 3 greffes beta) -> la beta se termine (code {termine.Code})");

// Chaque critere de demarrage retire un a un : la beta ne demarre pas, et la sortie nomme le critere.
async Task<bool> RefusDemarrage(string critere, Func<Task> casser)
{
    await PoserDossier();
    await casser();
    var r = await Beta("demarrer");
    await PoserDossier();
    return r.Code == 1 && r.Texte.Contains("MANQUE   " + critere);
}
var refusBeta = new Dictionary<string, bool>
{
    ["story sans banc"] = await RefusDemarrage("SOC-022 CA01 : V3 complete", () => File.WriteAllTextAsync(Path.Combine(bancsEssai, "Banc.cs"), "// TST-001, TST-002\n")),
    ["story a valider"] = await RefusDemarrage("SOC-022 CA01 : toutes les stories", async () =>
        await File.WriteAllTextAsync(Path.Combine(carnetEssai, "essai.json"), (await File.ReadAllTextAsync(Path.Combine(carnetEssai, "essai.json"))).Replace("Referent Socle", "à valider"))),
    ["sans certificat V3"] = await RefusDemarrage("SOC-019 CA01", () => { File.Delete(Path.Combine(dossier, "certificat-v3.json")); return Task.CompletedTask; }),
    ["certificat V3 echu"] = await RefusDemarrage("SOC-019 CA01", () => Ecrire(Path.Combine(dossier, "certificat-v3.json"),
        new Certificat("V3", "Organisme d'essai", "COFRAC 5-0000", "NF525-V3-0001", "NF525", majeure, aujourdhui.AddYears(-4), aujourdhui.AddDays(-1)))),
    ["certificat d'une autre version"] = await RefusDemarrage("SOC-019 CA01", () => Ecrire(Path.Combine(dossier, "certificat-v3.json"),
        new Certificat("V3", "Organisme d'essai", "COFRAC 5-0000", "NF525-V3-0001", "NF525", "2025.9", aujourdhui.AddDays(-10), aujourdhui.AddYears(3)))),
    ["attestation sans organisme accredite"] = await RefusDemarrage("SOC-019 CA01", () => Ecrire(Path.Combine(dossier, "certificat-v3.json"),
        new Certificat("V3", "Amitel", "", "ATT-EDITEUR", "attestation individuelle", majeure, aujourdhui.AddDays(-10), aujourdhui.AddYears(3)))),
    ["certificat V2 echu"] = await RefusDemarrage("SOC-019 CA05", () => Ecrire(Path.Combine(dossier, "certificat-v2.json"),
        new Certificat("V2", "Organisme d'essai", "COFRAC 5-0000", "NF525-V2-0007", "NF525", "2026.5", aujourdhui.AddYears(-4), aujourdhui.AddDays(-1)))),
    ["sans repetition"] = await RefusDemarrage("SOC-022 CA01 : repetitions", () => { Directory.Delete(Path.Combine(dossier, "repetitions"), true); return Task.CompletedTask; }),
    ["repetition avec ecart non explique"] = await RefusDemarrage("SOC-022 CA01 : repetitions", () => { File.Delete(Path.Combine(dossier, "explications.json")); return Task.CompletedTask; }),
    ["formation incomplete"] = await RefusDemarrage("SOC-022 CA01 / SOC-026 CA03", () => Ecrire(Path.Combine(dossier, "formation.json"), new PlanFormation(
        [.. betas.Select(g => new FormationGreffe(g, [new FormationMetier("RCS", 12, g == "2801" ? 11 : 12)]))]))),
};
await Executer(commune.Connexion, "UPDATE soc.Greffe SET EstBeta = 1, ModifiePar = 'banc.passage', ModifieLe = SYSDATETIME() WHERE CodeGreffe = '6901'");
refusBeta["un 4e greffe beta"] = (await Beta("demarrer")) is var q && q.Code == 1 && q.Texte.Contains("MANQUE   SOC-022 CA02");
await Executer(commune.Connexion, "UPDATE soc.Greffe SET EstBeta = 0, ModifiePar = 'banc.passage', ModifieLe = SYSDATETIME() WHERE CodeGreffe = '6901'");
Exiger(refusBeta.Values.All(v => v) && (await Beta("demarrer")).Code == 0,
    $"SOC-022 CA01 / CA02 : chaque critere qui manque bloque le demarrage, nomme : {string.Join(", ", refusBeta.Select(x => $"{x.Key} {(x.Value ? "refuse" : "ACCEPTE")}"))} ; " +
    "remis, le demarrage repasse");

// Criteres de fin, un a un ; une date seule ne termine jamais la beta.
async Task<bool> RefusFin(string critere, Func<Task> casser)
{
    await PoserDossier();
    await casser();
    var r = await Beta("terminer");
    await PoserDossier();
    return r.Code == 1 && r.Texte.Contains("MANQUE   " + critere);
}
var refusFin = new Dictionary<string, bool>
{
    ["defaut bloquant ouvert"] = await RefusFin("SOC-022 CA04 : aucun defaut bloquant", () => Ecrire(Path.Combine(dossier, "defauts-beta.json"),
        new List<DefautBeta> { new("BETA-003", "#4103", "4302", "Kbis sans la derniere mention", RegleDefauts.Ouvert, ActeOuRegistreFaux: true) })),
    ["defaut sans identifiant de suivi"] = await RefusFin("SOC-022 CA04 : aucun defaut bloquant", () => Ecrire(Path.Combine(dossier, "defauts-beta.json"),
        new List<DefautBeta> { new("BETA-004", "", "4302", "couleur", RegleDefauts.Ouvert) })),
    ["validation d'un greffe beta absente"] = await RefusFin("SOC-022 CA05", () => Ecrire(Path.Combine(dossier, "validations-beta.json"),
        betas.Take(2).Select(g => new ValidationBeta("TST-001", g, "chef de greffe", aujourdhui)).ToList())),
    ["transferts repetes avec ecart"] = await RefusFin("SOC-022 CA04 : transferts repetes", () => { File.Delete(Path.Combine(dossier, "explications.json")); return Task.CompletedTask; }),
};
var dossierDate = Path.Combine(temp, "beta-date");
Directory.CreateDirectory(dossierDate);
await File.WriteAllTextAsync(Path.Combine(dossierDate, "fin-prevue.json"), $"{{ \"FinPrevue\": \"{aujourdhui.AddDays(-30):yyyy-MM-dd}\" }}");
var sortieDate = new StringWriter();
var codeDate = await RigV3.Passage.LigneDeCommande.ExecuterAsync(["beta", "terminer", "--carnet", carnetEssai, "--dossier", dossierDate,
    "--commune", SansPool(commune.Connexion), "--bancs", bancsEssai], sortieDate);
Exiger(refusFin.Values.All(v => v) && codeDate == 1,
    $"SOC-022 CA04 : chaque critere de fin qui manque garde la beta ouverte ({string.Join(", ", refusFin.Select(x => $"{x.Key} {(x.Value ? "refuse" : "ACCEPTE")}"))}) ; " +
    $"une date de fin passee, seule, ne la termine pas (code {codeDate})");

// La regle de classement (CA03), cas par cas, et la liste des defauts ouverts lisible a tout moment.
var casDefauts = new (DefautBeta D, bool Bloquant)[]
{
    (new("D1", "#1", "2801", "perte", "ouvert", DonneesPerduesOuFaussees: true), true),
    (new("D2", "#2", "2801", "Kbis", "ouvert", ActeOuRegistreFaux: true), true),
    (new("D3", "#3", "2801", "facture", "ouvert", ChainesOuFacturation: true), true),
    (new("D4", "#4", "2801", "droit", "ouvert", DroitsOuConfidentialite: true), true),
    (new("D5", "#5", "2801", "geste", "ouvert", GesteImpossible: true), true),
    (new("D6", "#6", "2801", "geste contourne", "ouvert", GesteImpossible: true, Contournement: true), false),
    (new("D7", "#7", "2801", "libelle", "ouvert"), false),
};
await Ecrire(Path.Combine(dossier, "defauts-beta.json"), casDefauts.Select(x => x.D).ToList());
var liste = await Beta("defauts");
await PoserDossier();
Exiger(casDefauts.All(x => RegleDefauts.Classer(x.D).Bloquant == x.Bloquant) && liste.Code == 0
       && Regex.Matches(liste.Texte, "BLOQUANT").Count == 5 && liste.Texte.IndexOf("BLOQUANT", StringComparison.Ordinal) < liste.Texte.IndexOf("non bloquant", StringComparison.Ordinal),
    "SOC-022 CA03 : la regle ecrite classe chaque defaut (perte, registre, chaine signee, droit, geste sans contournement : bloquant ; geste contourne, gene : non) " +
    "et « beta defauts » liste les defauts ouverts, bloquants d'abord, avec leur identifiant de suivi");

// ====================================================================================================
// E. Certification (SOC-019)
// ====================================================================================================
var dossierCertif = Path.Combine(racine, "docs", "certification", "dossier-certification-v3.md");
var texteCertif = File.Exists(dossierCertif) ? await File.ReadAllTextAsync(dossierCertif) : "";
var sourceChaines = await File.ReadAllTextAsync(Path.Combine(racine, "Serveur", "Socle", "Chaines", "ServiceChaines.cs"));
var chainesCode = Regex.Match(sourceChaines, @"INSERT INTO soc\.EtatChaine \(Chaine\) VALUES (?<v>[^;]+);").Groups["v"].Value;
var sept = Regex.Matches(chainesCode, @"'(?<c>[A-Z]{2,3})'").Select(m => m.Groups["c"].Value).Append("JP").ToList();
var codesEcrits = typeof(ServiceChaines).GetFields().Where(f => f.IsLiteral && f.FieldType == typeof(short) && f.Name.StartsWith("Code", StringComparison.Ordinal))
                                        .Select(f => (short)f.GetRawConstantValue()!).Concat([(short)210, (short)250, (short)255]).Distinct().Order().ToList();
var codesAbsents = codesEcrits.Where(c => !Regex.IsMatch(texteCertif, $@"\|\s*{c}\s*\|")).ToList();
var sections = new[] { "chaînes", "signature", "journal", "clôture", "archiv", "purge", "certificat", "version" };
var sectionsAbsentes = sections.Where(s => !Regex.IsMatch(texteCertif, $@"^#+ .*{s}", RegexOptions.Multiline | RegexOptions.IgnoreCase)).ToList();
Exiger(sept.Count == 7 && sept.All(c => texteCertif.Contains($"`{c}`")) && codesAbsents.Count == 0 && sectionsAbsentes.Count == 0,
    $"SOC-019 CA02 : le dossier a remettre (docs\\certification\\dossier-certification-v3.md) decrit les 7 chaines du code ({string.Join(", ", sept)}), " +
    $"la signature, le journal, les clotures, l'archivage et la purge, et chaque evenement que la V3 ecrit ({string.Join(", ", codesEcrits)})" +
    (codesAbsents.Count + sectionsAbsentes.Count > 0 ? $" -- absents : {string.Join(", ", codesAbsents)} {string.Join(", ", sectionsAbsentes)}" : ""));
Exiger(Regex.IsMatch(texteCertif, @"31/12[^\n]*archive|archive[^\n]*31/12", RegexOptions.IgnoreCase) && texteCertif.Contains("CloturerAsync"),
    "SOC-019 (decision du lot 14) : le dossier soumet a l'organisme l'archive fiscale scellee le 31/12 avec le total annuel, et dit ce qui change s'il la refuse (CloturerAsync)");
var perimetreReel = SuiviCertification.Perimetre.Where(p => !p.StartsWith("Serveur/Facturation", StringComparison.Ordinal) && !p.StartsWith("Base/migrations/FAC-", StringComparison.Ordinal))
    .Where(p => !Directory.EnumerateFiles(racine, "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(racine, f).Replace('\\', '/'))
                         .Any(f => f.StartsWith(p, StringComparison.OrdinalIgnoreCase) && !f.Contains("/node_modules/") && !f.Contains("/bin")))
    .ToList();
var registre = Path.Combine(temp, "suivi-certification.json");
await Ecrire(registre, new List<SuiviVersion> { new("2026.2.0", true, "Organisme d'essai", aujourdhui, "avis 2026-17") });
async Task<int> Suivi(string v, string fichiers, string? reg) => await RigV3.Passage.LigneDeCommande.ExecuterAsync(
    ["certification", "suivi", "--version", v, "--fichiers", fichiers, .. (reg is null ? Array.Empty<string>() : ["--registre", reg])], TextWriter.Null);
var suiviSans = await Suivi("2026.2.0", @"Serveur\Socle\Chaines\ServiceChaines.cs,web/src/ecrans/EcranFactures.tsx", null);
var suiviAvec = await Suivi("2026.2.0", @"Serveur\Socle\Chaines\ServiceChaines.cs,web/src/ecrans/EcranFactures.tsx", registre);
var suiviAutre = await Suivi("2026.3.0", "Base/migrations/SOC-018_chaines.sql", registre);
var suiviHors = await Suivi("2026.3.0", "web/src/ecrans/EcranFactures.tsx,Pont/EcranComptes.cs", null);
Exiger(perimetreReel.Count == 0 && suiviSans == 1 && suiviAvec == 0 && suiviAutre == 1 && suiviHors == 0,
    $"SOC-019 CA03 : une version qui touche une fonction certifiee ne se livre qu'avec l'accord du suivi ({suiviSans} sans accord, {suiviAvec} avec, {suiviAutre} accord " +
    $"d'une autre version) ; hors du perimetre, pas de suivi ({suiviHors}) ; le perimetre vise des fichiers du depot" +
    (perimetreReel.Count > 0 ? $" -- introuvables : {string.Join(", ", perimetreReel)}" : ""));

// ====================================================================================================
// F. Formation (SOC-026)
// ====================================================================================================
var sortieCompteDev = new StringWriter();
var planDev = Path.Combine(temp, "formation-rigdev.json");
var codeCompteDev = await RigV3.Passage.LigneDeCommande.ExecuterAsync(["formation", "--v2", chaineRigDev, "--greffe", "9999", "--plan", planDev], sortieCompteDev);
var sortieCompteCopie = new StringWriter();
var codeCompteCopie = await RigV3.Passage.LigneDeCommande.ExecuterAsync(["formation", "--v2", SansPool(modeleV2.Connexion), "--greffe", "9999"], sortieCompteCopie);
Info(sortieCompteDev.ToString().Trim().Replace("\n", "\n        "));
var rcsDirect = await Nombre(modeleV2.Connexion, "SELECT COUNT(*) FROM dbo.UTILISATEUR u JOIN dbo.SERVICE s ON s.SRVC_ID_SRVC = u.UTLST_ID_SRVC " +
                                                  "WHERE s.SRVC_ABREGE = 'RCS' AND u.UTLST_DESACTIVE = 0 AND ISNULL(u.UTLST_ISAMITEL, 0) = 0");
var planCompte = JsonSerializer.Deserialize<PlanFormation>(await File.ReadAllTextAsync(planDev), RapportPassage.Json)!;
var rcsOutil = planCompte.Greffes.Single().Metiers.SingleOrDefault(m => m.Metier == "RCS")?.AFormer ?? -1;
string Sans(string s) => string.Join("\n", s.Split('\n').Skip(0).Select(l => Regex.Replace(l, @"\(rigv3_banc_\w+\)|\(RIG_DEV\)", "")));
Exiger(codeCompteDev == 0 && codeCompteCopie == 0 && rcsOutil == rcsDirect && rcsOutil > 0 && Sans(sortieCompteDev.ToString()) == Sans(sortieCompteCopie.ToString()),
    $"SOC-026 CA01 : le nombre d'agents a former par greffe et par metier vient d'un comptage : RIG_DEV et sa copie donnent les memes nombres " +
    $"(RCS {rcsOutil}, recompte a part : {rcsDirect}), comptes Amitel et desactives exclus");
var personnels = (await Lignes(modeleV2.Connexion, "SELECT UTLST_LOGIN FROM dbo.UTILISATEUR WHERE LEN(UTLST_LOGIN) >= 4 " +
                                                     "UNION SELECT UTLST_NOM FROM dbo.UTILISATEUR WHERE LEN(UTLST_NOM) >= 4"))
                  .Where(v => v != "NULL").ToList();
// fix-ok: la recherche de chaque nom dans la sortie trouvait des noms de famille egaux a des mots de l'outil (« Amitel », « service »...),
// mesure au 3e lancement du banc : le controle porte desormais sur les MOTS sortis, tous du vocabulaire de l'outil et des services.
var vocabulaire = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
{
    "Greffe", "agent", "s", "a", "former", "exclus", "compte", "Amitel", "actif", "desactive", "service", "sans", "classer", "tous", "metiers",
    "Greffes", "Code", "Metiers", "Metier", "AFormer", "Formes", "RIG_DEV",
};
foreach (var (abrege, metier) in ComptageAgents.MetierDuService)
    foreach (var mot in Regex.Matches(abrege + " " + metier, @"\p{L}+").Select(m => m.Value)) vocabulaire.Add(mot);
var motsSortis = Regex.Matches(sortieCompteDev.ToString() + await File.ReadAllTextAsync(planDev), @"\p{L}[\p{L}_]*").Select(m => m.Value).Distinct().ToList();
var inconnus = motsSortis.Where(m => !vocabulaire.Contains(m)).ToList();
var fuites = personnels.Where(p => motsSortis.Contains(p, StringComparer.OrdinalIgnoreCase) && !vocabulaire.Contains(p)).Count();
Exiger(inconnus.Count == 0 && fuites == 0 && personnels.Count > 50,
    $"SOC-026 T01 : le comptage ne sort aucune donnee personnelle : ses {motsSortis.Count} mots sont ceux de l'outil, des services et des metiers " +
    $"(aucun des {personnels.Count} logins et noms de la base{(inconnus.Count > 0 ? $" ; {inconnus.Count} mot(s) hors vocabulaire, non imprimes" : "")})");

var dossierFormation = Path.Combine(racine, "docs", "formation");
var attendus = new Dictionary<string, string> { [SupportsFormation.FichierEcrans] = SupportsFormation.EcransParMetier(), [SupportsFormation.FichierLibelles] = SupportsFormation.LibellesQuiChangent() };
if (Environment.GetEnvironmentVariable("RIGV3_ECRIRE_FORMATION") == "1")
    foreach (var (f, texte) in attendus)
    {
        Directory.CreateDirectory(dossierFormation);
        await File.WriteAllTextAsync(Path.Combine(dossierFormation, f), texte.Replace("\r\n", "\n"));
        Info($"ecrit : docs\\formation\\{f}");
    }
foreach (var (f, texte) in attendus)
{
    var chemin = Path.Combine(dossierFormation, f);
    var ecrit = File.Exists(chemin) ? SupportsFormation.LignesDeTableau(await File.ReadAllTextAsync(chemin)) : [];
    var calcule = SupportsFormation.LignesDeTableau(texte);
    var mensonges = ecrit.Except(calcule).ToList();
    var nouveaux = calcule.Except(ecrit).ToList();
    Exiger(ecrit.Count > 0 && mensonges.Count == 0,
        $"SOC-026 T03 : docs\\formation\\{f} ({ecrit.Count} lignes) est tire des ecrans de la V3 : aucune ligne ne decrit un ecran ou un libelle qui n'existe plus" +
        (mensonges.Count > 0 ? $" -- a regenerer : {string.Join(" / ", mensonges.Take(3))}" : ""));
    if (nouveaux.Count > 0) Reste($"docs\\formation\\{f} : {nouveaux.Count} ligne(s) d'ecran ajoutee(s) depuis sa generation ; regenerer (RIGV3_ECRIRE_FORMATION=1 .\\tests.ps1 SoclePassage)");
}
var perdus = SupportsFormation.VocabulairePerdu();
Exiger(perdus.Count == 0 && SupportsFormation.Changements().Count > 0,
    $"SOC-026 CA05 : sur les {SupportsFormation.Changements().Count} ecrans renommes de la V2 a la V3, aucun ne perd un mot impose par les textes " +
    $"({string.Join(", ", SupportsFormation.VocabulaireDesTextes)})" + (perdus.Count > 0 ? $" -- {string.Join(" ; ", perdus)}" : ""));
var readme = Path.Combine(dossierFormation, "README.md");
var texteReadme = File.Exists(readme) ? await File.ReadAllTextAsync(readme) : "";
Exiger(new[] { "vague", "bêta", "copie de sa base", "assistance", "outre-mer", "RigV3.Passage formation", "ecrans-par-metier.md", "libelles-qui-changent.md" }
           .All(m => texteReadme.Contains(m, StringComparison.OrdinalIgnoreCase)),
    "SOC-026 CA02-CA04 : docs\\formation\\README.md donne le plan par vague (beta avant la beta, 37 avant le jour J), l'environnement d'essai sur la copie de la base du greffe, " +
    "le comptage, l'assistance du jour J et ses horaires d'outre-mer, et renvoie aux supports tires des ecrans");

// Le mode d'emploi decrit chaque commande de l'outil.
var exploitation = await File.ReadAllTextAsync(Path.Combine(racine, "docs", "reconstruction", "socle-exploitation.md"));
var commandes = new[] { "feu", "pieces", "passer", "rouvrir", "jour-j", "repeter", "tableau", "comparer", "beta demarrer", "beta terminer", "beta defauts", "certification suivi", "formation" };
var nonDecrites = commandes.Where(c => !exploitation.Contains($"RigV3.Passage {c}")).ToList();
Exiger(nonDecrites.Count == 0, $"docs\\reconstruction\\socle-exploitation.md decrit chaque commande de RigV3.Passage" + (nonDecrites.Count > 0 ? $" -- manquent : {string.Join(", ", nonDecrites)}" : ""));

Reste("SOC-024 CA01, CA05, CA06 et SOC-025 CA01, CA03 sur les 40 vraies bases : pas d'acces aux instances de production ni aux copies des bases des greffes " +
      "depuis ce poste ; l'outil est celui qu'on lancera");
Reste("SOC-019 CA01, CA04, CA05 : le certificat lui-meme (organisme accredite, audit) et celui de la V2 -- hors de ce poste ; son ecran dans la V3 : lot 17, tests\\SocleBetaCheck");
Reste("SOC-022 CA06 et SOC-026 CA06 : le signalement d'un defaut depuis la V3 et l'aide a la premiere ouverture sont des ecrans « a maquetter » hors des fichiers de ce lot");
}
finally
{
    foreach (var b in bases.AsEnumerable().Reverse())
        try { await b.DisposeAsync(); } catch (SqlException e) { Console.WriteLine($"        base {b.Nom} non supprimee : {e.Message}"); }
    try
    {
        foreach (var f in sauvegardes) await Executer(master, $"EXEC master.sys.xp_delete_files N'{f}';");
    }
    catch (SqlException e) { Console.WriteLine($"        nettoyage du serveur : {e.Message}"); }
    try { Directory.Delete(temp, true); } catch (IOException) { }
}

Console.WriteLine();
Console.WriteLine(echecs.Count == 0 ? "VERT : SOC-019, SOC-022, SOC-024, SOC-025, SOC-026 tiennent leurs criteres joues ici." : $"ROUGE : {echecs.Count} controle(s) en echec.");
foreach (var e in echecs) Console.WriteLine("  - " + e);
return echecs.Count == 0 ? 0 : 1;

/// <summary>La cle de signature du banc : en memoire, une par greffe, jamais dans le magasin de cles de la personne qui lance le banc.</summary>
internal sealed class CoffreMemoire : ICoffreCles
{
    private readonly ConcurrentDictionary<string, ECDsa> cles = new();
    public ECDsa CleDuGreffe(string codeGreffe) => cles.GetOrAdd(codeGreffe, _ => ECDsa.Create(ECCurve.NamedCurves.nistP256));
    public string Conteneur(string codeGreffe) => $"memoire du banc SoclePassageCheck ({codeGreffe})";
}
