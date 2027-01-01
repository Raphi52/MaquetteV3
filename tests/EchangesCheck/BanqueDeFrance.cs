using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using RigV3.Bancs;
using RigV3.Base;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.Socle;
using RigV3.Serveur;
using RigV3.Serveur.Import;
using RigV3.Serveur.Numerotation.Compteur;
using RigV3.Serveur.Socle.Comptes;
using RigV3.Serveur.Socle.Echanges;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Supervision;
using B = BancBodacc;

// Section « BANQUE DE FRANCE, HORS AVIS RCS » du banc des echanges (lot 14 du plan-9ec7f16d, 23/12/2026) : les avis judiciaires, les mentions et radiations d'office
// du tribunal et les deux correctifs, refaits par la V3 et compares au code de RIG v2 (OracleV2\OracleBdf.proj) joue sur les MEMES lignes reelles.
//
//   1. LES LIGNES : TIREES AU SORT dans la copie de dev (donnees-dev.json ; tirage rejouable : ordre de HASHBYTES('MD5', id)), avec leurs procedures, dossiers,
//      inscrits, adresses et listes. Copiees dans deux mondes jetables : la V2 (dbo) et la V3 (v2.*, rcs.*, ref.*), remises « a envoyer » des deux cotes ;
//   2. le temoin V2 et la V3 passent ; comparaison, 0 ecart attendu : fichiers octet a octet, flux, etats des greffes ;
//   3. avec RIGV3_BDF_REELS=<fichier.json> ({"lignes":{"TABLE":[{"COLONNE":valeur}]},"flux":{"BDF_JUD":{"<id>":{"flux":"<SHA-256>","reference":"<SHA-256>"}}},"mentions":[{"nom":..., "contenu":...}]}), de VRAIS
//      envois de RIG v2 encore en base (FLUX_SORTANT de EDI_GREFFE_2025) sont joues avec les autres : la V3 redonne leurs octets. Le fichier porte des noms : hors Git.
// Aucune donnee du greffe n'est affichee : un ecart dit la ligne et le caractere, pas le texte.
internal static class BancBanqueDeFrance
{
    private const string G1 = "3801", G2 = "6901";
    private const int Tirage = 300, DernierFichierV2 = 13405718;

    private sealed class Mondes : IAsyncDisposable
    {
        public required BaseJetable V2Edi, V2G1, V2G2, Commune, V3G1, V3G2;
        public required BaseRig Base;
        public required CatalogueGreffes Catalogue;
        public required JournalErreurs Journal;
        public required string Authentification;
        public async ValueTask DisposeAsync() { foreach (var b in new[] { V2Edi, V2G1, V2G2, Commune, V3G1, V3G2 }) await b.DisposeAsync(); }
        public IConfiguration Config(params (string Cle, string? Valeur)[] cles)
            => new ConfigurationBuilder().AddInMemoryCollection(cles.Append((CatalogueGreffes.CleAuthentification, Authentification)).ToDictionary(c => c.Item1, c => c.Item2)).Build();
    }

    /// <summary>Les vrais envois a refaire (RIGV3_BDF_REELS), ou null.</summary>
    private static readonly JsonNode? Reels = Environment.GetEnvironmentVariable("RIGV3_BDF_REELS") is { Length: > 0 } f ? JsonNode.Parse(File.ReadAllText(f)) : null;

    private static Dictionary<int, (string Flux, string? Reference)> VraisFlux(string edi)
        => Reels is null ? [] : Reels["flux"]![edi]!.AsObject().ToDictionary(p => int.Parse(p.Key, CultureInfo.InvariantCulture), p => ((string)p.Value!["flux"]!, (string?)p.Value["reference"]));

    private static string Sha(byte[] octets) => Convert.ToHexString(SHA256.HashData(octets));

    /// <summary>La base des lignes : la copie de dev du poste.</summary>
    internal static string Source()
    {
        var fichier = Environment.GetEnvironmentVariable("RIGV3_DONNEES_DEV") is { Length: > 0 } f ? f
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RigV3", "donnees-dev.json");
        var d = JsonNode.Parse(File.ReadAllText(fichier))!;
        return new SqlConnectionStringBuilder(BaseJetable.ServeurDeveloppement) { DataSource = (string)d["serveur"]!, InitialCatalog = (string)d["copie"]! }.ConnectionString;
    }

    internal static string AuSort(string id) => $"HASHBYTES('MD5', CONVERT(varchar(12), {id}))";

    internal static async Task<string> TemoinAsync(string racine, string sourcesV2, string projet, Action<bool, string> exiger)
    {
        var dossier = Path.Combine(racine, "tests", "EchangesCheck", "OracleV2");
        var sortie = Path.Combine(racine, "tests", "EchangesCheck", "binverif", projet.ToLowerInvariant()) + Path.DirectorySeparatorChar;
        var (code, journal) = await B.Lancer("dotnet", ["build", Path.Combine(dossier, projet + ".proj"), "--nologo", "-v:q", $"-p:OutputPath={sortie}", $"-p:SourcesV2={sourcesV2}"]);
        var exe = Path.Combine(sortie, projet + ".exe");
        exiger(code == 0 && File.Exists(exe), $"le temoin V2 {projet} se construit depuis les sources V2 non modifiees{(code == 0 ? "" : " : " + B.Dernieres(journal))}");
        return code == 0 ? exe : "";
    }

    internal const string TablesEdiV2 = """
        CREATE TABLE dbo.FLUX_SORTANT (FLUSOR_ID_FLUSOR int IDENTITY(1, 1) NOT NULL PRIMARY KEY, FLUSOR_CODE_EDI varchar(20) NOT NULL, FLUSOR_CODE_GREFFE char(4) NOT NULL,
            FLUSOR_ETAT int NOT NULL, FLUSOR_FLUX varbinary(max) NULL, FLUSOR_FLUX_TYPE varchar(3) NULL, FLUSOR_RIG_ID int NULL, FLUSOR_REFERENCE varchar(1024) NULL,
            FLUSOR_ID_FICSOR int NULL, FLUSOR_DATE_CREATION datetime NOT NULL, FLUSOR_DATE_FICHIER datetime NULL, FLUSOR_ERREUR varchar(max) NULL);
        CREATE TABLE dbo.FICHIER_SORTANT (FICSOR_ID_FICSOR int IDENTITY({0}, 1) NOT NULL PRIMARY KEY, FICSOR_CODE_EDI varchar(20) NOT NULL, FICSOR_ETAT int NOT NULL,
            FICSOR_FICHIER varbinary(max) NULL, FICSOR_NOM_FICHIER varchar(128) NULL, FICSOR_FICHIER_TYPE varchar(3) NULL, FICSOR_DATE_CREATION datetime NOT NULL,
            FICSOR_ERREUR varchar(max) NULL, FICSOR_IDF_CFT varchar(128) NULL);
        """;

    private static async Task<Mondes> MondesAsync(string racine)
    {
        var serveur = new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs());
        var instance = serveur.DataSource;
        serveur.Remove("Data Source");
        var commune = await BaseJetable.CreerAsync("BdfV3Commune");
        var m = new Mondes
        {
            V2Edi = await BaseJetable.CreerAsync("BdfV2Edi"), V2G1 = await BaseJetable.CreerAsync("BdfV2G" + G1), V2G2 = await BaseJetable.CreerAsync("BdfV2G" + G2), Commune = commune,
            V3G1 = await BaseJetable.CreerAsync("BdfV3G" + G1), V3G2 = await BaseJetable.CreerAsync("BdfV3G" + G2), Base = new BaseRig(commune.Connexion), Authentification = serveur.ConnectionString,
            Catalogue = new CatalogueGreffes(new BaseRig(commune.Connexion), new ConfigurationBuilder().AddInMemoryCollection([new(CatalogueGreffes.CleAuthentification, serveur.ConnectionString)]).Build()),
            Journal = new JournalErreurs(new BaseRig(commune.Connexion), NullLogger<JournalErreurs>.Instance),
        };
        foreach (var b in new[] { m.Commune, m.V3G1, m.V3G2 }) await Migrateur.AppliquerAsync(b.Connexion, Path.Combine(racine, "Base", "migrations"));
        await B.Sql(m.V2Edi.Connexion, string.Format(CultureInfo.InvariantCulture, TablesEdiV2, DernierFichierV2 + 1));
        foreach (var (code, nom) in new[] { (G1, m.V3G1.Nom), (G2, m.V3G2.Nom) })
            await B.Sql(m.Commune.Connexion, """
                INSERT INTO soc.Greffe (CodeGreffe, Nom, Serveur, BaseV2, BaseV3, BaseV3CreeeLe, EstBeta, EstOutreMer, Fuseau, ModifiePar, ModifieLe)
                VALUES (@c, @c, @s, @c, @b, SYSDATETIME(), 0, 0, 'Romance Standard Time', 'banc', SYSDATETIME());
                """, ("@c", code), ("@s", instance), ("@b", nom));
        await using var cn = await m.Base.OuvrirAsync();
        await FluxSortants.ReprendreNumerotationAsync(cn, DernierFichierV2, default);
        return m;
    }

    /// <summary>Les lignes d'une table V2, dans le monde V2 (dbo) et le monde V3 : sa table neuve par la carte de l'import, sinon v2.*.</summary>
    /// <summary><paramref name="v2"/> null : le monde V3 seul.</summary>
    internal static async Task CopierAsync(string source, string? v2, string v3, string table, string filtre)
    {
        if (v2 is not null)
        {
            await B.CopierStructure(source, "dbo." + table, v2, "dbo." + table);
            await B.CopierLignes(source, "dbo." + table, v2, "dbo." + table, filtre);
        }
        if (LiensDuJeu.CibleDe("v2." + table) is var vue && vue != "v2." + table)
        {
            // Une procedure collective et ses codes : leur vue sous les noms de RIG v2 pose la ligne et resout ses liens.
            await LiensDuJeu.SuspendreAsync(v3);
            await B.CopierLignes(source, "dbo." + table, v3, vue, filtre);
            return;
        }
        var neuve = ModeleNeuf.DeV2(table);
        if (neuve is null)
        {
            await B.CopierStructure(source, "dbo." + table, v3, "v2." + table);
            await B.CopierLignes(source, "dbo." + table, v3, "v2." + table, filtre);
            return;
        }
        // Les listes et le registre par la requete de l'import ; un identifiant garde son numero (IdV2 -> Id), les liens ne sont pas verifies (copie en masse).
        var colonnes = (await B.Lignes(v3, $"SELECT name FROM sys.columns WHERE object_id = OBJECT_ID('{neuve.Cible}')")).Select(l => (string)l[0]!).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var select = neuve.SourceV2 + " WHERE " + filtre;
        var noms = Regex.Matches(select[..select.LastIndexOf(" FROM dbo." + table, StringComparison.Ordinal)], @" AS (\w+)(?=, |$)").Select(m => m.Groups[1].Value).Where(colonnes.Contains).Distinct().ToList();
        if (!neuve.EstListe && colonnes.Contains("Id") && !noms.Contains("Id")) select = $"SELECT s.IdV2 AS Id, {string.Join(", ", noms.Select(n => "s." + n))} FROM ({select}) AS s";
        if (table == "ETABLISSEMENT")
        {
            // Un etablissement dit son dossier, et celui d'un non-inscrit a ici un numero neuf : jeu.Etablissement le trouve par le numero de RIG v2.
            await LiensDuJeu.SuspendreAsync(v3);
            await B.CopierSelection(source, v3, "jeu.Etablissement", $"SELECT s.*, e.ETBLS_ID_NINSC AS IdNonInscrit FROM (SELECT {string.Join(", ", noms.Select(n => "s." + n))} FROM ({select}) AS s) AS s JOIN dbo.ETABLISSEMENT AS e ON e.ETBLS_ID_ETBLS = s.Id");
        }
        else if (await B.Scalaire(v3, $"SELECT OBJECT_ID('{neuve.Cible}', 'V')") is null) await B.CopierSelection(source, v3, neuve.Cible, select);
        else
        {
            // Une vue (rcs.InscritMoral, rcs.NonInscrit...) ne s'ecrit pas : jeu.* du meme nom repartit la ligne (Communs/LiensDuJeu.cs). L'entreprise d'un dossier copie sans elle est posee vide.
            var jeu = table == "DEMANDE" ? "jeu.Demande" : "jeu." + neuve.V3;
            await B.Sql(v3, """
                DECLARE @n TABLE (Id int);
                INSERT INTO @n SELECT DISTINCT d.IdIdentite FROM rcs.Dossier AS d WHERE d.IdIdentite IS NOT NULL AND NOT EXISTS (SELECT 1 FROM rcs.Identite AS i WHERE i.Id = d.IdIdentite);
                SET IDENTITY_INSERT rcs.Personne ON; INSERT INTO rcs.Personne (Id, Nature) SELECT Id, N'Morale' FROM @n; SET IDENTITY_INSERT rcs.Personne OFF;
                SET IDENTITY_INSERT rcs.Identite ON; INSERT INTO rcs.Identite (Id, IdPersonne, EstCourante) SELECT Id, Id, 1 FROM @n; SET IDENTITY_INSERT rcs.Identite OFF;
                """);
            await LiensDuJeu.SuspendreAsync(v3);
            var dites = (await B.Lignes(v3, $"SELECT name FROM sys.columns WHERE object_id = OBJECT_ID('{jeu}') AND NOT ('{neuve.V3}' = 'NonInscrit' AND name = 'IdIdentite')")).Select(l => (string)l[0]!).ToHashSet(StringComparer.OrdinalIgnoreCase);
            await B.CopierSelection(source, v3, jeu, $"SELECT {string.Join(", ", noms.Where(n => dites.Contains(n) && !n.Contains("Capital", StringComparison.Ordinal)).Select(n => "s." + n))} FROM ({select}) AS s");
        }
        // Une action vise le dossier du non-inscrit, plus son numero de RIG v2.
        if (neuve.Cible is "rcs.NonInscrit" or "rcs.Action")
            await B.Sql(v3, "UPDATE a SET IdNonInscrit = n.IdDossier FROM rcs.Action AS a JOIN rcs.NonInscrit AS n ON n.Id = a.IdNonInscrit;");
    }

    internal static Task AdressesAsync(string source, string v3, string filtre) => B.CopierSelection(source, v3, "rcs.Adresse", $"""
        SELECT ADRBS_ID_ADRBS AS Id, ADRBS_NUM_VOIE AS NumeroVoie, ADRBS_COMPLEMENT_NO AS ComplementNumero, ADRBS_TYPE_VOIE AS TypeVoie, ADRBS_NOM_VOIE AS NomVoie, ADRBS_CODE_POSTAL AS CodePostal,
               ADRBS_LOCALITE_POSTALE AS Localite, ADRBS_PAYS AS Pays, ADRBS_CODE_INSEE AS CodeInsee, CAST(0 AS bit) AS EstInconnue FROM dbo.ADRESSE_BASE WHERE {filtre}
        """);

    public static async Task JouerAsync(string racine, string sourcesV2, Action<bool, string> exiger)
    {
        Console.WriteLine();
        Console.WriteLine($"--- Banque de France : avis judiciaires, mentions d'office du tribunal, correctifs (lot 14 du plan-9ec7f16d) ; lignes de la copie de dev, tirees au sort");
        void Exiger(bool ok, string quoi) => exiger(ok, "BDF : " + quoi);
        var exe = await TemoinAsync(racine, sourcesV2, "OracleBdf", Exiger);
        if (exe == "") return;
        var tmp = Directory.CreateTempSubdirectory("EchangesBdf_").FullName;
        try
        {
            await using var m = await MondesAsync(racine);
            var source = Source();
            string[] Arguments(string faire) => ["--edi", B.PourV2(m.V2Edi.Connexion), "--greffe", $"{G1}={B.PourV2(m.V2G1.Connexion)}", "--greffe", $"{G2}={B.PourV2(m.V2G2.Connexion)}",
                "--actifs", $"{G1},{G2}", "--idf", AvisRcsBanqueDeFrance.IdfCftParDefaut, "--tmp", tmp, "--faire", faire];
            var aCorriger = await PoserAsync(m, source);
            await AvisRcsAsync(m, racine, sourcesV2, Arguments("rcs"), tmp, Exiger);
            await JudiciairesAsync(m, exe, Arguments("jud"), tmp, source, Exiger);
            await HorsFormatAsync(m, tmp, aCorriger, Exiger);
            await MentionsAsync(m, exe, Arguments("mof"), Exiger);
            await CorrectifsAsync(m, exe, Arguments("correctifs"), Exiger);
        }
        finally { try { Directory.Delete(tmp, true); } catch (IOException) { } }
    }

    /// <summary>Pose les lignes ; rend les avis RCS qui servent aux correctifs (les autres ne servent qu'a <see cref="AvisRcsAsync"/>).</summary>
    private static async Task<string> PoserAsync(Mondes m, string source)
    {
        // Les avis judiciaires et les mentions a jouer, puis tout ce qu'ils designent.
        static async Task<string> IdsDe(string cn, string sql) => string.Join(",", (await B.Lignes(cn, sql)).Select(l => l[0]).Append(0));
        Task<string> Ids(string sql) => IdsDe(source, sql);
        var bdf = await Ids($"SELECT TOP ({Tirage}) EDIBDF_ID_EDIBDF FROM EDI_BDF WHERE EDIBDF_DATE_EFFET_JGT <= GETDATE() AND EXISTS (SELECT 1 FROM PROCEDURE_COLLECTIVE WHERE PRCLL_NUM_PC = EDIBDF_NUM_PC) ORDER BY {AuSort("EDIBDF_ID_EDIBDF")}");
        var mof = await Ids($"SELECT TOP (120) EDIMOF_ID_EDIMOF FROM EDI_MOF ORDER BY {AuSort("EDIMOF_ID_EDIMOF")}");
        var rcs = await Ids($"SELECT TOP (60) DBDRC_ID_DBDRC FROM EDI_BDF_RCS WHERE DBDRC_ID_DBDRC NOT IN ({bdf}) AND DBDRC_AVIS LIKE '10%' AND CHARINDEX(CHAR(13) + CHAR(10) + '27', DBDRC_AVIS) > 127 AND EXISTS (SELECT 1 FROM DOSSIER_RCS WHERE DSSRC_NUM_GESTION = DBDRC_NUM_GESTION) ORDER BY {AuSort("DBDRC_ID_DBDRC")}");
        var aEnvoyer = rcs + "," + await Ids($"SELECT TOP ({Tirage}) DBDRC_ID_DBDRC FROM EDI_BDF_RCS WHERE DBDRC_ID_DBDRC NOT IN ({bdf}) AND DBDRC_AVIS IS NOT NULL AND EXISTS (SELECT 1 FROM DOSSIER_RCS WHERE DSSRC_NUM_GESTION = DBDRC_NUM_GESTION) ORDER BY {AuSort("DBDRC_ID_DBDRC")}");
        var pcs = await Ids($"SELECT PRCLL_ID_PRCLL FROM PROCEDURE_COLLECTIVE WHERE PRCLL_NUM_PC IN (SELECT EDIBDF_NUM_PC FROM EDI_BDF WHERE EDIBDF_ID_EDIBDF IN ({bdf}))");
        var dossiers = await Ids($"""
            SELECT DSSRC_ID_DSRCS FROM DOSSIER_RCS WHERE DSSRC_ID_DSRCS IN (SELECT PRCLL_ID_DSRCS FROM PROCEDURE_COLLECTIVE WHERE PRCLL_ID_PRCLL IN ({pcs}))
              OR DSSRC_NUM_GESTION IN (SELECT EDIMOF_NUM_GESTION FROM EDI_MOF WHERE EDIMOF_ID_EDIMOF IN ({mof}))
              OR DSSRC_NUM_GESTION IN (SELECT DBDRC_NUM_GESTION FROM EDI_BDF_RCS WHERE DBDRC_ID_DBDRC IN ({aEnvoyer}))
            """);
        var nonInscrits = await Ids($"SELECT DISTINCT PRCLL_ID_NINSC FROM PROCEDURE_COLLECTIVE WHERE PRCLL_ID_PRCLL IN ({pcs}) AND PRCLL_ID_NINSC IS NOT NULL");
        var inscrits = $"INSPP_ID_DSRCS IN ({dossiers})";
        var etablissements = $"ETBLS_ID_NINSC IN ({nonInscrits})";
        var adresses = await Ids($"SELECT DISTINCT INSPP_ID_ADRBS FROM INSCRIT_PP WHERE {inscrits} AND INSPP_ID_ADRBS IS NOT NULL UNION SELECT ETBLS_ID_ADRBS FROM ETABLISSEMENT WHERE {etablissements} AND ETBLS_ID_ADRBS IS NOT NULL");
        var gestions = $"DSSRC_ID_DSRCS IN (SELECT DSSRC_ID_DSRCS FROM DOSSIER_RCS WHERE DSSRC_NUM_GESTION IN (SELECT DBDRC_NUM_GESTION FROM EDI_BDF_RCS WHERE DBDRC_ID_DBDRC IN ({rcs})))";
        var desAvisRcs = await Ids($"SELECT DSSRC_ID_DSRCS FROM DOSSIER_RCS WHERE {gestions}");
        var actions = await Ids($"SELECT ACTRC_ID_ACTRC FROM ACTION_RCS WHERE ACTRC_ID_DSRCS IN ({desAvisRcs})");
        var inscriptions = await Ids($"SELECT ACTRC_ID_INSRC FROM ACTION_RCS WHERE ACTRC_ID_ACTRC IN ({actions}) AND ACTRC_ID_INSRC IS NOT NULL");
        var (v2, v3) = (m.V2G1.Connexion, m.V3G1.Connexion);
        foreach (var (table, filtre) in new[]
        {
            // Les listes d'abord : poser une personne (jeu.InscritPhysique) ajoute a sa liste le code qui y manque, et la recopie de la liste entiere le doublait.
            ("PAYS", "1 = 1"), ("TYPE_VOIE", "1 = 1"), ("COMMUNE", "1 = 1"), ("CIVILITE", "1 = 1"), ("CODE_EVE_PRO", "1 = 1"), ("CODE_EVENEMENT_RCS", "1 = 1"),
            ("EDI_BDF", $"EDIBDF_ID_EDIBDF IN ({bdf})"), ("EDI_MOF", $"EDIMOF_ID_EDIMOF IN ({mof})"), ("EDI_BDF_RCS", $"DBDRC_ID_DBDRC IN ({aEnvoyer})"),
            ("DOSSIER_RCS", $"DSSRC_ID_DSRCS IN ({dossiers})"), ("INSCRIT_PM", $"INSPM_ID_DSRCS IN ({dossiers})"), ("INSCRIT_PP", inscrits),
            ("NON_INSCRIT", $"NINSC_ID_NINSC IN ({nonInscrits})"), ("PROCEDURE_COLLECTIVE", $"PRCLL_ID_PRCLL IN ({pcs})"), ("ETABLISSEMENT", etablissements),
            ("ACTION_RCS", $"ACTRC_ID_ACTRC IN ({actions})"), ("INSCRIPTION_RCS", $"INSRC_ID_INSRC IN ({inscriptions})"),
        })
            await CopierAsync(source, v2, v3, table, filtre);
        await B.CopierStructure(source, "dbo.ADRESSE_BASE", v2, "dbo.ADRESSE_BASE");
        await B.CopierLignes(source, "dbo.ADRESSE_BASE", v2, "dbo.ADRESSE_BASE", $"ADRBS_ID_ADRBS IN ({adresses})");
        await AdressesAsync(source, v3, $"ADRBS_ID_ADRBS IN ({adresses})");
        // La mention et son texte : deux tables en V2, une ligne en V3.
        foreach (var (t, f) in new[] { ("MENTION_OBSERVATION", $"MNTOB_ID_DSRCS IN ({desAvisRcs})"), ("OBSERVATION_RCS", $"OBSRC_ID_OBSRC IN (SELECT MNTOB_ID_OBSRC FROM MENTION_OBSERVATION WHERE MNTOB_ID_DSRCS IN ({desAvisRcs}))") })
        {
            await B.CopierStructure(source, "dbo." + t, v2, "dbo." + t);
            await B.CopierLignes(source, "dbo." + t, v2, "dbo." + t, f);
        }
        await B.CopierSelection(source, v3, "rcs.Mention", $"""
            SELECT MNTOB_ID_MNOBS AS Id, MNTOB_ID_DSRCS AS IdDossier, MNTOB_ID_ACTRC AS IdAction, CAST(ISNULL(MNTOB_NUM_ORDRE, 0) AS smallint) AS Ordre, CAST(0 AS bit) AS EstDiffusable,
                   CAST(0 AS bit) AS EstDiffusableHistorique, CAST(0 AS bit) AS EstArticle60AEnvoyer, CONVERT(varchar(max), OBSRC_TEXTE_MENTION) AS Texte
            FROM MENTION_OBSERVATION LEFT JOIN OBSERVATION_RCS ON OBSRC_ID_OBSRC = MNTOB_ID_OBSRC WHERE MNTOB_ID_DSRCS IN ({desAvisRcs})
            """);
        if (Reels is not null) await PoserReelsAsync(source, v2, v3);
        // Le second greffe est actif, sans une ligne : son bloc vide dans le fichier judiciaire.
        foreach (var t in new[] { "EDI_BDF", "PROCEDURE_COLLECTIVE", "EDI_MOF", "DOSSIER_RCS", "EDI_BDF_RCS" })
        {
            await B.CopierStructure(source, "dbo." + t, m.V2G2.Connexion, "dbo." + t);
            if (ModeleNeuf.DeV2(t) is null) throw new InvalidOperationException($"{t} n'a pas de table neuve");
        }
        Console.WriteLine($"    lignes : {bdf.Count(c => c == ',')} avis judiciaires, {mof.Count(c => c == ',')} mentions d'office, {aEnvoyer.Split(',').Distinct().Count() - 1} avis RCS, dont {rcs.Count(c => c == ',')} a corriger");
        return rcs;
    }

    /// <summary>Les lignes des vrais envois : dans une base source a elles, puis copiees comme les autres. Une colonne obligatoire non donnee recoit la valeur neutre de son type.</summary>
    private static async Task PoserReelsAsync(string source, string v2, string v3)
    {
        await using var reels = await BaseJetable.CreerAsync("BdfReels");
        foreach (var (table, lignes) in Reels!["lignes"]!.AsObject())
        {
            await B.CopierStructure(source, "dbo." + table, reels.Connexion, "dbo." + table);
            var obligatoires = (await B.Lignes(reels.Connexion, $"SELECT c.name, t.name FROM sys.columns AS c JOIN sys.types AS t ON t.user_type_id = c.user_type_id WHERE c.object_id = OBJECT_ID('dbo.{table}') AND c.is_nullable = 0")).ToDictionary(c => (string)c[0]!, c => (string)c[1]!);
            var identite = await B.Scalaire(reels.Connexion, $"SELECT CASE WHEN OBJECTPROPERTY(OBJECT_ID('dbo.{table}'), 'TableHasIdentity') = 1 THEN 1 ELSE 0 END") is 1;
            foreach (var l in lignes!.AsArray())
            {
                var valeurs = l!.AsObject().ToDictionary(c => c.Key, c => (object?)c.Value?.ToString());
                foreach (var (c, type) in obligatoires) if (!valeurs.ContainsKey(c)) valeurs[c] = type.Contains("char") ? "" : type.Contains("date") ? "19000101" : "0";
                if (table == "DOSSIER_RCS") valeurs.TryAdd("DSSRC_ID_RPRTR", 1_000_000_000 + int.Parse((string)valeurs["DSSRC_ID_DSRCS"]!, CultureInfo.InvariantCulture));   // son entreprise, que rcs.Dossier exige : posee vide par CopierAsync
                var noms = valeurs.Keys.ToList();
                await B.Sql(reels.Connexion, (identite ? $"SET IDENTITY_INSERT dbo.{table} ON; " : "") + $"INSERT INTO dbo.{table} ({string.Join(", ", noms)}) VALUES ({string.Join(", ", noms.Select((_, i) => "@p" + i))});",
                    [.. noms.Select((n, i) => ("@p" + i, valeurs[n]))]);
            }
            // Ce que la requete de l'import joint (le capital d'une societe) : vide, si les vraies lignes ne le donnent pas.
            foreach (var jointe in Regex.Matches(ModeleNeuf.DeV2(table)?.SourceV2 ?? "", @"\bdbo\.(\w+)").Select(x => x.Groups[1].Value).Distinct()) await B.CopierStructure(source, "dbo." + jointe, reels.Connexion, "dbo." + jointe);
            if (table != "ADRESSE_BASE") { await CopierAsync(reels.Connexion, v2, v3, table, "1 = 1"); continue; }
            await B.CopierLignes(reels.Connexion, "dbo." + table, v2, "dbo." + table, "1 = 1");
            await AdressesAsync(reels.Connexion, v3, "1 = 1");
        }
    }

    // ------------------------------------------------------------------------------------------------------------------ les avis RCS

    /// <summary>De vrais avis RCS tires au sort : Program.cs compare des avis ecrits pour le banc, ici ce sont ceux du greffe. <see cref="HorsFormatAsync"/> s'en sert encore.</summary>
    private static async Task AvisRcsAsync(Mondes m, string racine, string sourcesV2, string[] arguments, string tmp, Action<bool, string> exiger)
    {
        var exe = await TemoinAsync(racine, sourcesV2, "OracleV2", exiger);
        if (exe == "") return;
        (string, string)[] mondes = [(m.V2G1.Connexion, "dbo"), (m.V3G1.Connexion, "v2")];
        // La copie de dev n'a que quelques avis RCS : avec RIGV3_BODACC_REFERENCE=RIG_DEV (lecture seule), trois cents de plus, tires au sort dans la base entiere, et leurs dossiers.
        if (Environment.GetEnvironmentVariable("RIGV3_BODACC_REFERENCE") == "RIG_DEV")
        {
            const string dev = @"Server=SQL-DEV\DEV;Database=RIG_DEV;Integrated Security=True;TrustServerCertificate=True;ApplicationIntent=ReadOnly";
            async Task<string> Ids(string cn, string sql) => string.Join(",", (await B.Lignes(cn, sql)).Select(l => l[0]).Append(0));
            var tires = await Ids(dev, $"SELECT TOP ({Tirage}) DBDRC_ID_DBDRC FROM EDI_BDF_RCS WHERE DBDRC_ID_DBDRC NOT IN ({await Ids(m.V2G1.Connexion, "SELECT DBDRC_ID_DBDRC FROM EDI_BDF_RCS")}) ORDER BY {AuSort("DBDRC_ID_DBDRC")}");
            await CopierAsync(dev, m.V2G1.Connexion, m.V3G1.Connexion, "EDI_BDF_RCS", $"DBDRC_ID_DBDRC IN ({tires})");
            await CopierAsync(dev, m.V2G1.Connexion, m.V3G1.Connexion, "DOSSIER_RCS", $"DSSRC_NUM_GESTION IN (SELECT DBDRC_NUM_GESTION FROM EDI_BDF_RCS WHERE DBDRC_ID_DBDRC IN ({tires})) AND DSSRC_ID_DSRCS NOT IN ({await Ids(m.V2G1.Connexion, "SELECT DSSRC_ID_DSRCS FROM DOSSIER_RCS")})");
        }
        foreach (var (cn, s) in mondes) await B.Sql(cn, LiensDuJeu.SurLesVues($"UPDATE {s}.EDI_BDF_RCS SET DBDRC_ETAT = '2', DBDRC_ID_TRANSMISSION = NULL, DBDRC_DATE_ENVOI = NULL"));
        var total = Convert.ToInt32(await B.Scalaire(m.V2G1.Connexion, "SELECT COUNT(*) FROM EDI_BDF_RCS"), CultureInfo.InvariantCulture);
        var (code, sortie) = await B.Lancer(exe, arguments.TakeWhile(a => a != "--faire"));
        exiger(code == 0, $"avis RCS : le code V2 extrait et construit ({B.Resume(sortie)})");
        var envoi = new EnvoiAvisRcsBanqueDeFrance(m.Catalogue, m.Base, m.Journal, new ReglagesSupervision(), m.Config((EnvoiAvisRcsBanqueDeFrance.CleGreffes, $"{G1},{G2}"), (EnvoiAvisRcsBanqueDeFrance.CleDossierSortie, Path.Combine(tmp, "sortie-rcs"))),
            NullLogger<EnvoiAvisRcsBanqueDeFrance>.Instance);
        foreach (var charge in new[] { EnvoiAvisRcsBanqueDeFrance.ChargeExtraire, EnvoiAvisRcsBanqueDeFrance.ChargeConstruire })
            await envoi.TraiterAsync(new ElementFile(1, EnvoiAvisRcsBanqueDeFrance.NomTraitement, G1, charge, 0), default);
        // La V2 ne demande aucun ordre a sa requete : dans les vrais fichiers du greffe, 15 602 avis sur 26 932 seulement suivent leur numero (EDI_GREFFE_2025). La V3 les range par numero.
        await ComparerAsync(m, "BDF_RCS", $"avis RCS : {total} VRAIS avis tires au sort, a l'ordre des avis pres", "", exiger, sansOrdre: true);
        const string Etats = "SELECT DBDRC_ID_DBDRC, DBDRC_ETAT, DBDRC_ID_TRANSMISSION, CASE WHEN DBDRC_DATE_ENVOI IS NULL THEN 0 ELSE 1 END FROM {0}.EDI_BDF_RCS ORDER BY 1";
        var (a, b) = (await B.Lignes(m.V2G1.Connexion, string.Format(CultureInfo.InvariantCulture, Etats, "dbo")), await B.Lignes(m.V3G1.Connexion, LiensDuJeu.SurLesVues(string.Format(CultureInfo.InvariantCulture, Etats, "v2"))));
        var differents = a.Zip(b).Count(p => !p.First.SequenceEqual(p.Second));
        exiger(a.Count == b.Count && differents == 0 && a.Count(l => (string)l[1]! == "3") >= 20, $"avis RCS : {a.Count} avis dans le meme etat des deux cotes ({a.Count(l => (string)l[1]! == "3")} envoyes, {a.Count(l => (string)l[1]! != "3")} retenus faute de SIREN definitif), {differents} differents{Premier(a, b)}");
    }

    /// <summary>Un retour seul saisi dans un nom devient une espace et l'avis part (jumeau) ; une ligne qui n'a pas 350 caracteres ecarte son avis en erreur, sans arreter l'autre (#2062, 2026.6.6).
    /// fix-ok: joue apres les avis judiciaires (ce fichier que la V2 ne fait pas prend un numero, et decalait le leur) et avant les correctifs, qui ne laissent qu'un avis envoye, illisible. Seuls restent ensuite les avis
    /// des correctifs (<paramref name="aGarder"/>).</summary>
    private static async Task HorsFormatAsync(Mondes m, string tmp, string aGarder, Action<bool, string> exiger)
    {
        var envoi = new EnvoiAvisRcsBanqueDeFrance(m.Catalogue, m.Base, m.Journal, new ReglagesSupervision(), m.Config((EnvoiAvisRcsBanqueDeFrance.CleGreffes, $"{G1},{G2}"), (EnvoiAvisRcsBanqueDeFrance.CleDossierSortie, Path.Combine(tmp, "sortie-hors-format"))),
            NullLogger<EnvoiAvisRcsBanqueDeFrance>.Instance);
        var deux = (await B.Lignes(m.V3G1.Connexion, "SELECT TOP (2) DBDRC_ID_DBDRC FROM v2.EDI_BDF_RCS WHERE DBDRC_ETAT = '3' ORDER BY DBDRC_ID_DBDRC")).Select(l => Convert.ToInt32(l[0], CultureInfo.InvariantCulture)).ToList();
        await B.Sql(m.V3G1.Connexion, LiensDuJeu.SurLesVues($"UPDATE v2.EDI_BDF_RCS SET DBDRC_ETAT = '2', DBDRC_AVIS = CASE WHEN DBDRC_ID_DBDRC = {deux[0]} THEN STUFF(DBDRC_AVIS, 30, 1, CHAR(10)) ELSE STUFF(DBDRC_AVIS, 30, 1, '') END WHERE DBDRC_ID_DBDRC IN ({deux[0]}, {deux[1]})"));
        foreach (var charge in new[] { EnvoiAvisRcsBanqueDeFrance.ChargeExtraire, EnvoiAvisRcsBanqueDeFrance.ChargeConstruire })
            await envoi.TraiterAsync(new ElementFile(1, EnvoiAvisRcsBanqueDeFrance.NomTraitement, G1, charge, 0), default);
        var dernier = (await B.Lignes(m.Commune.Connexion, "SELECT TOP (1) Contenu FROM edi.FichierSortant WHERE CodeEdi = 'BDF_RCS' ORDER BY Id DESC"))[0][0] as byte[] ?? [];
        var lignes = System.Text.Encoding.Latin1.GetString(dernier).TrimEnd('\r', '\n').Split("\r\n");
        var ecarte = await B.Lignes(m.Commune.Connexion, $"SELECT TOP (1) Etat, Erreur FROM edi.FluxSortant WHERE CodeEdi = 'BDF_RCS' AND RigId = {deux[1]} ORDER BY Id DESC");
        exiger(lignes.All(l => l.Length == 350 && !l.Any(char.IsControl)) && lignes[^1].StartsWith("9900010001", StringComparison.Ordinal) && Convert.ToInt32(ecarte[0][0], CultureInfo.InvariantCulture) == EtatsFluxSortant.ErreurIntegration
               && ((string)ecarte[0][1]!).Contains("349 caractères au lieu de 350", StringComparison.Ordinal), $"avis RCS : un retour seul dans un nom est nettoye et l'avis part ; une ligne de 349 caracteres est ecartee ({ecarte[0][1]}), fin de fichier « {lignes[^1].TrimEnd()} »");
        foreach (var (cn, s) in new[] { (m.V2G1.Connexion, "dbo"), (m.V3G1.Connexion, "v2") }) await B.Sql(cn, LiensDuJeu.SurLesVues($"DELETE FROM {s}.EDI_BDF_RCS WHERE DBDRC_ID_DBDRC NOT IN ({aGarder})"));
    }

    // ------------------------------------------------------------------------------------------------------------------ les avis judiciaires

    private static async Task JudiciairesAsync(Mondes m, string exe, string[] arguments, string tmp, string source, Action<bool, string> exiger)
    {
        // Toutes « a envoyer » ; la moitie des non-inscrits sans numero « F » (a donner), l'autre avec le leur (a reprendre pour leur SIREN). Jumeaux refuses des deux
        // cotes : un effet a venir, une procedure inconnue.
        foreach (var (cn, s) in new[] { (m.V2G1.Connexion, "dbo"), (m.V3G1.Connexion, "v2") })
            await B.Sql(cn, LiensDuJeu.SurLesVues($"""
                UPDATE {s}.EDI_BDF SET EDIBDF_NUMFICHIER = NULL, EDIBDF_DATE_INSERTION_DANS_FICHIER = NULL,
                       EDIBDF_NUM_GESTION = CASE WHEN EDIBDF_NUM_GESTION LIKE '____F%' AND EDIBDF_ID_EDIBDF % 2 = 0 AND EDIBDF_ID_EDIBDF NOT IN ({string.Join(", ", VraisFlux("BDF_JUD").Keys.Append(0))}) THEN NULL ELSE EDIBDF_NUM_GESTION END;
                UPDATE {s}.EDI_BDF SET EDIBDF_DATE_EFFET_JGT = DATEADD(day, 2, GETDATE()) WHERE EDIBDF_ID_EDIBDF = (SELECT MIN(EDIBDF_ID_EDIBDF) FROM {s}.EDI_BDF);
                UPDATE {s}.EDI_BDF SET EDIBDF_NUM_PC = '1900RJ0000' WHERE EDIBDF_ID_EDIBDF = (SELECT MIN(EDIBDF_ID_EDIBDF) FROM {s}.EDI_BDF WHERE EDIBDF_DATE_EFFET_JGT < GETDATE());
                """));
        var (code, sortie) = await B.Lancer(exe, arguments);
        exiger(code == 0 && Regex.IsMatch(sortie, @"extraits=\d+ fichiers=1"), $"avis judiciaires : le code V2 extrait et construit ({B.Resume(sortie)})");
        var levees = Regex.Matches(sortie, "LOG eLog3Erreur exception").Count;

        var dossierSortie = Path.Combine(tmp, "sortie");
        var horloge = new Horloge();
        var paris = TimeZoneInfo.FindSystemTimeZoneById("Romance Standard Time");
        DateTime Utc(int h, int mn) => TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(DateTime.Today.AddHours(h).AddMinutes(mn), DateTimeKind.Unspecified), paris);
        EnvoiAvisJudiciairesBanqueDeFrance Service(IConfiguration c) => new(m.Catalogue, m.Base, m.Journal, new ReglagesSupervision(), c, horloge);
        var envoi = Service(m.Config((EnvoiAvisRcsBanqueDeFrance.CleGreffes, $"{G1},{G2}"), (EnvoiAvisRcsBanqueDeFrance.CleDossierSortie, dossierSortie)));
        var fiches = (await m.Catalogue.ListerAsync()).ToDictionary(f => f.Code);
        async Task<string> Dues(string g, int h, int mn, EnvoiAvisJudiciairesBanqueDeFrance? e = null) { horloge.Utc = Utc(h, mn); return string.Join(",", await (e ?? envoi).ChargesDuesAsync(fiches[g], Utc(h, mn), default)); }
        exiger(await Dues(G1, 17, 59) == "" && await Dues(G1, 18, 0) == "extraire" && await Dues(G2, 18, 0) == "" && await Dues(G1, 18, 0, Service(m.Config())) == "",
            "avis judiciaires : dus a 18:00 (heure de la V2), pas a 17:59 ; rien pour un greffe sans avis ; reglages vides : rien n'est du");
        async Task Traiter(string g, string charge) => await envoi.TraiterAsync(new ElementFile(1, EnvoiAvisJudiciairesBanqueDeFrance.NomTraitement, g, charge, 0), default);
        horloge.Utc = Utc(18, 1);
        await Traiter(G1, "extraire");
        exiger(await Dues(G1, 18, 4) == "" && await Dues(G1, 18, 5) == "construire", "avis judiciaires : une fois extraits, le fichier est du a 18:05");
        await Traiter(G1, "construire");
        await Traiter(G2, "construire");
        await ComparerAsync(m, "BDF_JUD", "avis judiciaires", $"une donnee illisible fait lever la V2 {levees} fois", exiger);
        var (a, b) = (await B.Lignes(m.V2G1.Connexion, "SELECT EDIBDF_ID_EDIBDF, EDIBDF_NUMFICHIER, EDIBDF_NUM_GESTION, CASE WHEN EDIBDF_DATE_INSERTION_DANS_FICHIER IS NULL THEN 0 ELSE 1 END FROM dbo.EDI_BDF ORDER BY 1"),
                      await B.Lignes(m.V3G1.Connexion, "SELECT EDIBDF_ID_EDIBDF, EDIBDF_NUMFICHIER, EDIBDF_NUM_GESTION, CASE WHEN EDIBDF_DATE_INSERTION_DANS_FICHIER IS NULL THEN 0 ELSE 1 END FROM jeu.AvisJugementV2 ORDER BY 1"));
        var differents = a.Zip(b).Count(p => !p.First.SequenceEqual(p.Second));
        exiger(a.Count == b.Count && a.Count > 30 && differents == 0 && a.Count(l => l[1] is null) == 2,
            $"avis judiciaires : {a.Count} lignes du greffe dans le meme etat des deux cotes (fichier, date, numero « F » donne ou repris), {differents} differentes ; les deux jumeaux (effet a venir, procedure inconnue) restent a envoyer");
        var contenu = (byte[])(await B.Scalaire(m.Commune.Connexion, "SELECT Contenu FROM edi.FichierSortant WHERE CodeEdi = 'BDF_JUD';"))!;
        var lignes = FluxSortants.Ansi.GetString(contenu).Split("\r\n");
        exiger(lignes.SkipLast(1).All(l => l.Length == 350 || l == "21     ") && lignes[^4].StartsWith("05690104", StringComparison.Ordinal) && lignes[^3].StartsWith("950000", StringComparison.Ordinal) && lignes[^2].StartsWith("990002", StringComparison.Ordinal),
            $"avis judiciaires, sans la V2 : {lignes.Length - 1} lignes de 350 caracteres (sauf la rubrique 21 sans adresse, de 7, comme la V2), le greffe sans avis a son bloc vide, 2 greffes en pied");
        exiger(Directory.GetFiles(dossierSortie).Length == 1 && await Dues(G1, 18, 30) == "", "avis judiciaires : un seul fichier depose en local ; second passage : plus rien n'est du");

        if (Reels is null) { Console.WriteLine("    BDF : comparaison aux vrais envois non jouee (RIGV3_BDF_REELS)."); return; }
        var (vrais, identiques) = (VraisFlux("BDF_JUD"), 0);
        foreach (var (id, v) in vrais)
        {
            var refait = await B.Lignes(m.Commune.Connexion, $"SELECT Flux, Reference FROM edi.FluxSortant WHERE CodeEdi = 'BDF_JUD' AND RigId = {id}");
            if (refait.Count == 1 && Sha((byte[])refait[0][0]!) == v.Flux && Sha(FluxSortants.Ansi.GetBytes((string)refait[0][1]!)) == v.Reference) identiques++;
        }
        exiger(vrais.Count > 0 && identiques == vrais.Count, $"avis judiciaires : {identiques} sur {vrais.Count} VRAIS avis envoyes par RIG v2 (greffe {G1}) refaits a l'octet et a la reference pres");
    }

    /// <summary>Fichiers et flux d'un EDI, des deux mondes : octets, noms, etats, references. Un ecart dit ou, jamais quoi.</summary>
    private static async Task ComparerAsync(Mondes m, string edi, string quoi, string note, Action<bool, string> exiger, bool sansOrdre = false)
    {
        var v2 = await B.Lignes(m.V2Edi.Connexion, $"SELECT 'fichier', FICSOR_ID_FICSOR, FICSOR_ETAT, FICSOR_NOM_FICHIER, FICSOR_FICHIER_TYPE, FICSOR_IDF_CFT, FICSOR_ERREUR, FICSOR_FICHIER FROM FICHIER_SORTANT WHERE FICSOR_CODE_EDI = '{edi}' ORDER BY 2");
        var v3 = await B.Lignes(m.Commune.Connexion, $"SELECT 'fichier', Id, Etat, Nom, Type, IdfCft, Erreur, Contenu FROM edi.FichierSortant WHERE CodeEdi = '{edi}' ORDER BY 2");
        var f2 = await B.Lignes(m.V2Edi.Connexion, $"SELECT RTRIM(FLUSOR_CODE_GREFFE), FLUSOR_RIG_ID, FLUSOR_ETAT, FLUSOR_FLUX_TYPE, FLUSOR_ID_FICSOR, FLUSOR_ERREUR, FLUSOR_REFERENCE, FLUSOR_FLUX FROM FLUX_SORTANT WHERE FLUSOR_CODE_EDI = '{edi}' ORDER BY 1, 2");
        var f3 = await B.Lignes(m.Commune.Connexion, $"SELECT CodeGreffe, RigId, Etat, Type, IdFichier, Erreur, Reference, Flux FROM edi.FluxSortant WHERE CodeEdi = '{edi}' ORDER BY 1, 2");
        var ecarts = new List<string>();
        foreach (var (a, b) in new[] { (v2, v3), (f2, f3) })
        {
            if (a.Count != b.Count) ecarts.Add($"{a.Count} lignes en V2, {b.Count} en V3");
            foreach (var (x, y) in a.Zip(b))
                for (var i = 0; i < x.Length; i++)
                {
                    static string T(object? v) => v switch { null => "", byte[] o => FluxSortants.Ansi.GetString(o), _ => Convert.ToString(v, CultureInfo.InvariantCulture)! };
                    if (sansOrdre && x[i] is byte[] && y[i] is byte[] && (string)x[0]! == "fichier")
                    {
                        // Chaque avis est entier dans les deux fichiers ; ce qui reste, une fois tous les avis otes, est l'entete et le pied.
                        var (cadre2, cadre3, entiers) = (T(x[i]), T(y[i]), true);
                        foreach (var avis in f2.Where(f => f[4] is not null).Select(f => T(f[7])).OrderByDescending(a => a.Length))
                        {
                            var (k2, k3) = (cadre2.IndexOf(avis, StringComparison.Ordinal), cadre3.IndexOf(avis, StringComparison.Ordinal));
                            if (k2 < 0 || k3 < 0) { entiers = false; break; }
                            (cadre2, cadre3) = (cadre2.Remove(k2, avis.Length), cadre3.Remove(k3, avis.Length));
                        }
                        static string SansVides(string t) => Regex.Replace(t, "(\r\n)+", "\r\n");
                        if (!entiers || SansVides(cadre2) != SansVides(cadre3) || cadre2.Length > 3000) ecarts.Add($"{x[0]} {x[1]} : un avis manque, ou l'entete ou le pied differe");
                    }
                    else if (T(x[i]) != T(y[i])) ecarts.Add($"{x[0]} {x[1]}, colonne {i}, caractere {T(x[i]).Zip(T(y[i])).TakeWhile(p => p.First == p.Second).Count() + 1} sur {T(x[i]).Length} / {T(y[i]).Length}");
                }
        }
        exiger(v2.Count > 0 && f2.Count > 0 && ecarts.Count == 0,
            $"{quoi} : V3 = V2, {v2.Count} fichier(s) et {f2.Count} flux, octets, noms, etats et references{(ecarts.Count == 0 ? ", aucun ecart" : $" : {ecarts.Count} ecarts : {string.Join(" ; ", ecarts.Take(12))} ({note})")}");
    }

    // ------------------------------------------------------------------------------------------------------------------ les mentions et radiations d'office

    private static async Task MentionsAsync(Mondes m, string exe, string[] arguments, Action<bool, string> exiger)
    {
        // Toutes « a passer » ; jumeaux refuses des deux cotes : un evenement supprime, un effet a venir. Une sur sept devient « CR » (mention puis radiation), rare dans la base.
        foreach (var (cn, s) in new[] { (m.V2G1.Connexion, "dbo"), (m.V3G1.Connexion, "v2") })
            await B.Sql(cn, LiensDuJeu.SurLesVues($"""
                UPDATE {s}.EDI_MOF SET EDIMOF_XML_GENERE = 0, EDIMOF_DATE_EXTRACTION = NULL, EDIMOF_EP_SUPPRIME = CASE WHEN EDIMOF_ID_EDIMOF % 23 = 0 THEN 1 ELSE 0 END,
                    EDIMOF_TYPE_MOF = CASE WHEN EDIMOF_ID_EDIMOF % 7 = 0 THEN 'CR' ELSE EDIMOF_TYPE_MOF END,
                    EDIMOF_DATE_EFFET = CASE WHEN EDIMOF_ID_EDIMOF % 29 = 0 THEN DATEADD(day, 3, GETDATE()) ELSE EDIMOF_DATE_EFFET END;
                """));
        // L'évènement d'une mention n'est pas copié dans ce monde-ci : son numéro se garde quand même, c'est lui que la V2 écrit dans son fichier.
        foreach (var l in await B.Lignes(m.V2G1.Connexion, "SELECT EDIMOF_ID_EDIMOF, EDIMOF_ID_EVEPRO FROM EDI_MOF WHERE EDIMOF_ID_EVEPRO IS NOT NULL"))
            await B.Sql(m.V3G1.Connexion, "ALTER TABLE edi.MentionTransmise NOCHECK CONSTRAINT ALL; UPDATE edi.MentionTransmise SET IdEvenement = @e WHERE Id = @id AND IdEvenement IS NULL", ("@e", l[1]), ("@id", l[0]));
        var attendues = Convert.ToInt32(await B.Scalaire(m.V2G1.Connexion, "SELECT COUNT(*) FROM EDI_MOF WHERE EDIMOF_EP_SUPPRIME = 0 AND EDIMOF_DATE_EFFET <= GETDATE()"), CultureInfo.InvariantCulture);
        var (code, sortie) = await B.Lancer(exe, arguments);
        exiger(code == 0 && sortie.Contains($"extraits={attendues} "), $"mentions d'office : le code V2 extrait {attendues} lignes et ecrit ses fichiers ({B.Resume(sortie)})");

        // Ce que RIG v2 fait saisir a son robot : un fichier XML par formalite. Ce que la V3 inscrit : la liste de l'ecran, que le passage automatique joue.
        var v2 = new List<string>();
        foreach (var l in await B.Lignes(m.V2Edi.Connexion, "SELECT FICSOR_NOM_FICHIER, FICSOR_FICHIER FROM FICHIER_SORTANT WHERE FICSOR_CODE_EDI = 'MOF_ROF_PC'"))
            v2.Add(DuFichier((string)l[0]!, (byte[])l[1]!));
        var v3 = await DeLaV3Async(m, exiger);
        v2.Sort(StringComparer.Ordinal);
        v3.Sort(StringComparer.Ordinal);
        var differents = v2.Except(v3).Concat(v3.Except(v2)).ToList();
        exiger(v2.Count >= attendues && v2.Count == v3.Count && differents.Count == 0,
            $"mentions d'office : {v2.Count} formalites ({v2.Count(x => x.Contains("|EDI_ROF|"))} radiations), chacune champ par champ comme le fichier XML de la V2 (dossier, evenement de procedure et du registre, effet, mention, texte, jugement, duree)" +
            (differents.Count == 0 ? ", 0 ecart" : $" : {differents.Count} differentes : {string.Join(" ; ", differents.Take(6).Select(d => string.Join("|", d.Split('|').Take(6))))}{Premier([.. v2.Select(x => x.Split('|'))], [.. v3.Select(x => x.Split('|'))])}"));

        // Le passage automatique : l'heure, l'activation, et une ligne refusee qui n'arrete rien et ne revient pas avant le lendemain.
        var horloge = new Horloge();
        MentionsOfficeAutomatiques Service(params (string, string?)[] cles) => new(m.Catalogue, m.Base, new DistributeurNumeros(), m.Journal, new ReglagesSupervision(), m.Config(cles), horloge);
        var fiche = (await m.Catalogue.ListerAsync()).Single(f => f.Code == G1);
        async Task<int> Dues(MentionsOfficeAutomatiques s, int h, int mn, int jours = 0)
        {
            horloge.Utc = TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(DateTime.Today.AddDays(jours).AddHours(h).AddMinutes(mn), DateTimeKind.Unspecified), TimeZoneInfo.FindSystemTimeZoneById("Romance Standard Time"));
            return (await s.ChargesDuesAsync(fiche, horloge.Utc, default)).Count;
        }
        var service = Service((MentionsOfficeAutomatiques.CleGreffes, G1));
        exiger(await Dues(service, 15, 59) == 0 && await Dues(service, 16, 0) == 1 && await Dues(Service(), 16, 0) == 0
               && await Dues(Service((MentionsOfficeAutomatiques.CleGreffes, G1), (MentionsOfficeAutomatiques.CleHeure + ":" + G1, "18:00")), 16, 30) == 0,
            "mentions d'office : dues a 16:00 (heure de la V2), pas a 15:59 ; une autre heure pour un greffe ; reglages vides : rien n'est du");
        await Dues(service, 16, 1);
        await service.TraiterAsync(new ElementFile(1, MentionsOfficeAutomatiques.NomTraitement, G1, MentionsOfficeAutomatiques.Charge, 0), default);
        var notees = Convert.ToInt32(await B.Scalaire(m.Commune.Connexion, $"SELECT COUNT(*) FROM soc.ErreurTechnique WHERE Programme = 'traitement {MentionsOfficeAutomatiques.NomTraitement}'"), CultureInfo.InvariantCulture);
        exiger(notees == attendues && await Dues(service, 16, 40) == 0 && await Dues(service, 16, 0, 1) == 1,
            $"mentions d'office : sur ce greffe de banc sans procedures completes, les {notees} lignes sont refusees une a une, chacune au journal avec son motif ; aucune ne revient le meme jour, toutes le lendemain (l'ecriture elle-meme est comparee a 16 vraies formalites par rejouer-formalite, lot 9)");

        if (Reels is null) return;
        var vrais = Reels["mentions"]!.AsArray().Select(f => DuFichier((string)f!["nom"]!, FluxSortants.Ansi.GetBytes((string)f["contenu"]!))).ToList();
        exiger(vrais.Count > 0 && vrais.All(v3.Contains), $"mentions d'office : {vrais.Count(v3.Contains)} sur {vrais.Count} VRAIS fichiers passes par RIG v2 (greffe {G1}) redonnes champ par champ par la V3");
    }

    /// <summary>La première ligne qui diffère, case par case, avec le type de chaque valeur : sans elle, un rouge ne dit pas quoi chercher.</summary>
    private static string Premier(IReadOnlyList<object?[]> v2, IReadOnlyList<object?[]> v3)
        => v2.Zip(v3).FirstOrDefault(p => !p.First.SequenceEqual(p.Second)) is { First: { } a, Second: { } b }
            ? " ; d'abord " + string.Join(", ", a.Zip(b).Select((c, i) => (c, i)).Where(x => !Equals(x.c.First, x.c.Second)).Select(x => $"case {x.i} : V2 « {Dit(x.c.First)} », V3 « {Dit(x.c.Second)} »")) : "";

    private static string Dit(object? v) => v is null ? "NULL" : $"{v.GetType().Name} {(v.ToString() is { Length: > 300 } s ? s[..300] + "…" : v)}";

    private static string DuFichier(string nom, byte[] contenu)
    {
        var x = XElement.Parse(FluxSortants.Ansi.GetString(contenu)).Element("PROCESSUS")!.Elements().Single();
        string V(string n) => x.Element(n)!.Value;
        // « @_@ » : la V2 remplace les fins de ligne pour son robot, qui les remet.
        return string.Join("|", Regex.Match(nom, @"_(\d+)\.xml$").Groups[1].Value, V("NUM_GESTION"), x.Name.LocalName, V("CODEEVERCS"), V("CODEMENTION"), V("DATEEVERCS"), V("ID_CODEEVEPRO"),
            V("DATEJUGEMENT"), V("DUREEJUGEMENT").TrimStart('0'), V("TEXTEOFFICE").Replace("@_@", "\n").Trim());
    }

    private static async Task<List<string>> DeLaV3Async(Mondes m, Action<bool, string> exiger)
    {
        await using var cn = new SqlConnection(m.V3G1.Connexion);
        await cn.OpenAsync();
        await using var tx = (SqlTransaction)await cn.BeginTransactionAsync();
        var geste = new GesteEnCours(cn, tx, new GesteEcran(TypeGeste.Agir, [], new Dictionary<string, string>()), new Appelant(0, "banc", "banc", false, false, false), DateTime.Now, new DistributeurNumeros());
        var ids = (await B.Lignes(m.V3G1.Connexion, "SELECT EDIMOF_ID_EDIMOF FROM jeu.MentionOfficeV2")).Select(l => (int)l[0]!).ToArray();
        var formalites = new List<string>();
        foreach (var l in await EcrivainMentionsOfficeTribunal.AttentesAsync(geste, ids, default))
        {
            var radie = await B.Scalaire(m.V3G1.Connexion, $"SELECT TOP (1) DateRadiation FROM rcs.Dossier WHERE NumeroGestion = '{l.Gestion}' ORDER BY Id") is not null;
            foreach (var f in await EcrivainMentionsOfficeTribunal.FormalitesAsync(geste, l, radie, default))
                formalites.Add(string.Join("|", l.Id, l.Gestion, f.Processus, f.Evenement, f.Mention, l.Effet.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture), l.IdEvenement,
                    l.Jugement?.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture), l.Mois, f.Texte.Replace("\r\n", "\n").Trim()));
        }
        return formalites;
    }

    // ------------------------------------------------------------------------------------------------------------------ les correctifs

    private static async Task CorrectifsAsync(Mondes m, string exe, string[] arguments, Action<bool, string> exiger)
    {
        // Des avis reels remis dans l'etat du defaut de fevrier 2014 : la premiere ligne 27 et ce qui suit remplaces par « 279990000 » et « libellé inconnu ». Un tiers
        // sert au correctif des SIREN. Un avis d'un code inconnu du greffe arrete la passe de la V2 : il est essaye a part, sur la V3 seule.
        var connus = (await B.Lignes(m.V2G1.Connexion, "SELECT R_CODEEVENEM_VALEUR FROM CODE_EVENEMENT_RCS")).Select(l => (string)l[0]!).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var (corriges, sirens) = (0, 0);
        foreach (var l in await B.Lignes(m.V2G1.Connexion, "SELECT DBDRC_ID_DBDRC, DBDRC_AVIS FROM EDI_BDF_RCS ORDER BY 1"))
        {
            var (id, avis) = ((int)l[0]!, (string)l[1]!);
            var codes = avis.Substring(27, 100).Trim().Split(' ');
            string sql;
            string? texte = null;
            if (id % 3 == 0) { sql = "UPDATE {0}.EDI_BDF_RCS SET DBDRC_ETAT = '2', DBDRC_NUM_SIREN = NULL, DBDRC_DATE_ENVOI = NULL WHERE DBDRC_ID_DBDRC = @id"; sirens++; }
            else if (codes.All(connus.Contains) && avis.IndexOf("\r\n27", StringComparison.Ordinal) is > 127 and var debut)
            {
                texte = avis[..(debut + 2)] + "279990000".PadRight(350) + "\r\n" + "2801AVIS:libellé inconnu:".PadRight(350) + "\r\n900003".PadRight(352) + "\r\n";
                sql = "UPDATE {0}.EDI_BDF_RCS SET DBDRC_ETAT = '3', DBDRC_AVIS = @a, DBDRC_DATE_ENVOI = '20140301' WHERE DBDRC_ID_DBDRC = @id";
                corriges++;
            }
            else sql = "DELETE FROM {0}.EDI_BDF_RCS WHERE DBDRC_ID_DBDRC = @id";
            await B.Sql(m.V2G1.Connexion, string.Format(CultureInfo.InvariantCulture, sql, "dbo"), ("@id", id), ("@a", texte));
            await B.Sql(m.V3G1.Connexion, LiensDuJeu.SurLesVues(string.Format(CultureInfo.InvariantCulture, sql, "v2")), ("@id", id), ("@a", texte));
        }
        var (code, sortie) = await B.Lancer(exe, arguments);
        exiger(code == 0, $"correctifs : le code V2 corrige ({B.Resume(sortie)})");
        var horloge = new Horloge { Utc = DateTime.UtcNow };
        var service = new CorrectionsAvisBanqueDeFrance(m.Catalogue, m.Base, m.Journal, new ReglagesSupervision(), m.Config((CorrectionsAvisBanqueDeFrance.CleGreffes, G1)), horloge);
        var eteint = new CorrectionsAvisBanqueDeFrance(m.Catalogue, m.Base, m.Journal, new ReglagesSupervision(), m.Config(), horloge);
        var fiche = (await m.Catalogue.ListerAsync()).Single(f => f.Code == G1);
        exiger((await service.ChargesDuesAsync(fiche, DateTime.UtcNow, default)).Count == 1 && (await eteint.ChargesDuesAsync(fiche, DateTime.UtcNow, default)).Count == 0,
            "correctifs : dus la ou un greffe les demande ; reglages vides : rien n'est du");
        Task Passer() => service.TraiterAsync(new ElementFile(1, CorrectionsAvisBanqueDeFrance.NomTraitement, G1, CorrectionsAvisBanqueDeFrance.Charge, 0), default);
        await Passer();
        const string Etats = "SELECT DBDRC_ID_DBDRC, DBDRC_ETAT, RTRIM(DBDRC_NUM_SIREN), DBDRC_AVIS FROM {0}.EDI_BDF_RCS ORDER BY 1";
        var (a, b) = (await B.Lignes(m.V2G1.Connexion, string.Format(CultureInfo.InvariantCulture, Etats, "dbo")), await B.Lignes(m.V3G1.Connexion, LiensDuJeu.SurLesVues(string.Format(CultureInfo.InvariantCulture, Etats, "v2"))));
        var differents = a.Zip(b).Where(p => !p.First.SequenceEqual(p.Second)).Select(p => p.First[0]).ToList();
        exiger(a.Count == b.Count && corriges >= 10 && sirens >= 5 && differents.Count == 0,
            $"correctifs : {corriges} avis « libellé inconnu » reecrits et {sirens} avis sans SIREN, etats et textes identiques a la V2 ({differents.Count} differents{(differents.Count == 0 ? "" : " : " + string.Join(", ", differents.Take(8)) + Premier(a, b))})");
        var (r2, r3) = (await B.Lignes(m.V2Edi.Connexion, "SELECT FLUSOR_CODE_EDI, FLUSOR_RIG_ID, FLUSOR_ETAT, FLUSOR_REFERENCE FROM FLUX_SORTANT WHERE FLUSOR_CODE_EDI LIKE 'CORR%' ORDER BY 1, 2"),
                        await B.Lignes(m.Commune.Connexion, "SELECT CodeEdi, RigId, Etat, Reference FROM edi.FluxSortant WHERE CodeEdi LIKE 'CORR%' ORDER BY 1, 2"));
        exiger(r2.Count == r3.Count && r2.Count > 0 && r2.Zip(r3).All(p => p.First.SequenceEqual(p.Second)), $"correctifs : {r2.Count} flux, memes etats et references que la V2");
        exiger(b.Where(l => ((string)l[3]!).StartsWith("10", StringComparison.Ordinal) && (int)l[0]! % 3 != 0).All(l => !((string)l[3]!).Contains("libellé inconnu") && (string)l[1]! == "2")
               && (await service.ChargesDuesAsync(fiche, DateTime.UtcNow, default)).Count == 0, "correctifs : l'avis corrige est a renvoyer ; second passage, plus rien n'est du");
        // L'avis que la V2 ne sait pas lire : signale, et le suivant est corrige.
        var (premier, second) = ((int)b.First(l => (int)l[0]! % 3 != 0)[0]!, (int)b.Last(l => (int)l[0]! % 3 != 0)[0]!);
        await B.Sql(m.V3G1.Connexion, "UPDATE jeu.AvisRegistreV2 SET DBDRC_ETAT = '3', DBDRC_AVIS = CASE WHEN DBDRC_ID_DBDRC = @p THEN 'libellé inconnu, sans repère' ELSE STUFF(DBDRC_AVIS, CHARINDEX(CHAR(13) + CHAR(10) + '27', DBDRC_AVIS) + 2, 9, '279990000') + 'libellé inconnu' END WHERE DBDRC_ID_DBDRC IN (@p, @s)", ("@p", premier), ("@s", second));
        await Passer();
        exiger((string)(await B.Scalaire(m.V3G1.Connexion, $"SELECT DBDRC_ETAT FROM jeu.AvisRegistreV2 WHERE DBDRC_ID_DBDRC = {premier}"))! == "3"
               && (string)(await B.Scalaire(m.V3G1.Connexion, $"SELECT DBDRC_ETAT FROM jeu.AvisRegistreV2 WHERE DBDRC_ID_DBDRC = {second}"))! == "2"
               && Convert.ToInt32(await B.Scalaire(m.Commune.Connexion, $"SELECT COUNT(*) FROM soc.ErreurTechnique WHERE Message LIKE '%avis {premier} non corrigé%'"), CultureInfo.InvariantCulture) == 1,
            "correctifs : un avis illisible reste intact et va au journal ; le suivant est corrige");
    }

    internal sealed class Horloge : TimeProvider
    {
        public DateTime Utc { get; set; } = DateTime.UtcNow;
        public override DateTimeOffset GetUtcNow() => new(DateTime.SpecifyKind(Utc, DateTimeKind.Utc));
    }
}
