using System.Data;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;
using RigV3.Bancs;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using RigV3.Base;
using RigV3.Contrats.Socle;
using RigV3.Serveur;
using RigV3.Serveur.Import;
using RigV3.Serveur.Socle.Echanges;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Supervision;

// Section « INFOGREFFE » du banc des echanges (lot 16 du plan-9ec7f16d, 23/12/2026).
//
// LE TEMOIN EST CE QUE RIG v2 A VRAIMENT ENVOYE. EDI_GREFFE_2025 (SQL-DEV\DEV, une copie de la base EDI de production prise le 18/02/2026) garde le contenu des fichiers
// et des flux des 16, 17 et 18 fevrier 2026 ; RIG_DEV est la base du meme greffe (3801), copiee le 24/03/2026. Le banc met a la V3 les MEMES lignes et compare octet
// pour octet, ou noeud par noeud, a ce qui est parti. Lecture seule des deux cotes ; tout s'ecrit dans des bases jetables ; aucune donnee reelle n'est affichee.
internal static partial class BancInfogreffe
{
    private const string Greffe = "3801";
    private static readonly GreffeInfogreffe Codes = new("0007", "0031", "3801");
    private static readonly CultureInfo C = CultureInfo.InvariantCulture;

    private static string Source(string baseSource) => $"Server=SQL-DEV\\DEV;Database={baseSource};Integrated Security=True;TrustServerCertificate=True;Application Name=RigV3.EchangesCheck;ApplicationIntent=ReadOnly";

    private static Action<bool, string> Exiger = (_, _) => { };

    public static async Task JouerAsync(string racine, Action<bool, string> exiger, string? partie = null)
    {
        Exiger = (ok, quoi) => exiger(ok, "Infogreffe : " + quoi);
        Console.WriteLine("\n--- INFOGREFFE (lot 16 du plan-9ec7f16d) : dossiers transmis et retours, face à ce que RIG v2 a envoyé");
        var schemas = EchangesInfogreffe.SchemasParDefaut;
        if (partie == "base") { await BaseV3Async(schemas); return; }
        await using var edi = new SqlConnection(Source("EDI_GREFFE_2025"));
        await using var rig = new SqlConnection(Source("RIG_DEV"));
        await edi.OpenAsync();
        await rig.OpenAsync();
        // Le Kbis ne lit que la base du greffe : il passe avant la base commune, longue a preparer.
        if (partie is null or "kbis") await KbisAsync(rig);
        if (partie is null or "euid") await EuidAsync(rig);
        if (partie is null or "kbis" or "envoi")
        {
            await ZipsKbisAsync(edi, schemas);
            await ComptesClientsAsync(edi, rig, schemas);
            await NonInscritsAsync(edi, rig, schemas);
        }
        if (partie == "kbis") return;
        await using var commune = await BaseJetable.CreerAsync("InfogreffeCommune");
        await using var greffe = await BaseJetable.CreerAsync("InfogreffeGreffe");
        await Migrateur.AppliquerAsync(commune.Connexion, Path.Combine(racine, "Base", "migrations"));
        await using var cn = new SqlConnection(commune.Connexion);
        await using var bg = new SqlConnection(greffe.Connexion);
        await cn.OpenAsync();
        await bg.OpenAsync();
        var sortie = Path.Combine(Path.GetTempPath(), "EchangesInfogreffe_" + Guid.NewGuid().ToString("N")[..8]);
        Task<SqlConnection> Ouvrir(CancellationToken ct) => new BaseRig(commune.Connexion).OuvrirAsync(ct);
        try
        {
            if (partie == "site") { await SiteWebAsync(edi, cn); return; }
            if (partie is null or "euid") await AlertesAsync(rig, cn, commune.Connexion, racine);
            if (partie == "euid") return;
            if (partie == "envoi") { await CircuitKbisAsync(edi, rig, cn, commune.Connexion, schemas, sortie); return; }
            await IndexAsync(edi, rig, cn, bg, schemas);
            await DecisionsAsync(edi, schemas);
            await FichiersAsync(edi, cn, Ouvrir, schemas, sortie);
            await AccusesAsync(edi, cn, Ouvrir, schemas, sortie);
            await RetoursAsync(edi, rig, cn, bg, schemas);
            await SiteWebAsync(edi, cn);
            await DoublureAsync(cn, commune.Connexion, bg, greffe.Nom, schemas, sortie);
            await CircuitKbisAsync(edi, rig, cn, commune.Connexion, schemas, sortie);
        }
        finally { if (Directory.Exists(sortie)) Directory.Delete(sortie, true); }
    }

    // ================================================================================================= 1. les index, piece par piece

    /// <summary>Les flux reels du greffe : leur ligne, leur reference et leur contenu.</summary>
    private static Task<List<object?[]>> FluxReelsAsync(SqlConnection edi, string code) => Lignes(edi, $"""
        SELECT x.FLUSOR_ID_FLUSOR, x.FLUSOR_RIG_ID, x.FLUSOR_REFERENCE, x.FLUSOR_FLUX, x.FLUSOR_DATE_CREATION FROM dbo.FICHIER_SORTANT AS s JOIN dbo.FLUX_SORTANT AS x ON x.FLUSOR_ID_FICSOR = s.FICSOR_ID_FICSOR
        WHERE s.FICSOR_CODE_EDI = '{code}' AND s.FICSOR_NOM_FICHIER LIKE 'C0007A0031%' AND s.FICSOR_ID_FICSOR > 13380000 AND x.FLUSOR_FLUX IS NOT NULL ORDER BY x.FLUSOR_ID_FLUSOR
        """);

    private static async Task IndexAsync(SqlConnection edi, SqlConnection rig, SqlConnection cn, SqlConnection bg, string schemas)
    {
        var actes = await FluxReelsAsync(edi, TransmissionsInfogreffe.CodeRcs);
        var pieces = await FluxReelsAsync(edi, TransmissionsInfogreffe.CodeJudiciaire);
        Exiger(actes.Count >= 100 && pieces.Count >= 200, $"témoin : {actes.Count} index d'actes et {pieces.Count} index de pièces judiciaires envoyés par RIG v2 les 16 et 17/02/2026");
        await RemplirAsync(rig, bg, Ids(actes), Ids(pieces));
        await Sql(bg, "CREATE VIEW pcol.Mandataire AS SELECT * FROM pcol.AvocatNomme");   // ici l'avocat et son nom sont une seule table

        // « Remis a envoyer » : l'etat d'avant l'envoi, que la copie du 24/03 n'a plus. Tout le reste est la ligne telle quelle.
        await Sql(bg, "UPDATE rcs.ActeDepose SET EtatInfogreffe = CASE WHEN Id IN (SELECT Id FROM dbo.Tires) THEN '1' ELSE EtatInfogreffe END;");
        // Les pieces du meme depot confidentiel sont parties ensemble : la regle « toutes pretes » les retrouve toutes.
        await Sql(bg, """
            UPDATE a SET EtatInfogreffe = '1' FROM rcs.ActeDepose AS a WHERE a.EstImageATransferer = 1 AND a.TypeActe IN ('BILA', 'CONFI', 'RESUL')
                AND EXISTS (SELECT 1 FROM rcs.ActeDepose AS t JOIN dbo.Tires AS i ON i.Id = t.Id WHERE t.IdDepot = a.IdDepot);
            UPDATE v2.VIDIGED_INDEX SET VGIDX_ETAT_DEMAT_GEID = '1';
            UPDATE pcol.Instance SET EstEnvoyeeExperian = 1, EnvoyeeExperianLe = '20260101';
            UPDATE pcol.ProcedureCollective SET EstEnvoyeeExperian = 1, EnvoyeeExperianLe = '20260101';
            UPDATE pcol.DepotProcedure SET EstEnvoyeExperian = 1, EnvoyeExperianLe = '20260101';
            """);
        await ComparerAsync(TransmissionsInfogreffe.CodeRcs, "actes et bilans déposés", actes, 0.9);
        await ComparerAsync(TransmissionsInfogreffe.CodeJudiciaire, "pièces judiciaires", pieces, 0.9);

        async Task ComparerAsync(string code, string quoi, List<object?[]> reels, double seuil)
        {
            var presents = (await Entiers(bg, code == TransmissionsInfogreffe.CodeRcs ? "SELECT Id FROM rcs.ActeDepose" : "SELECT VGIDX_ID_VGIDX FROM v2.VIDIGED_INDEX")).ToHashSet();
            var bilan = await TransmissionsInfogreffe.ExtraireAsync(bg, cn, Greffe, Codes, code, schemas, () => new DateTime(2026, 2, 18, 3, 0, 0), default);
            var produits = (await Lignes(cn, $"SELECT RigId, Reference, Flux, Etat, Erreur FROM edi.FluxSortant WHERE CodeEdi = '{code}'")).ToDictionary(l => (int)l[0]!);
            var (identiques, ecarts, absents, autrePartie) = (0, new List<string>(), 0, 0);
            // Une piece envoyee deux fois : le dernier envoi est celui de la ligne d'aujourd'hui.
            foreach (var reel in reels.GroupBy(r => (int)r[1]!).Select(g => g.Last()))
            {
                var id = (int)reel[1]!;
                if (!presents.Contains(id)) { absents++; continue; }
                if (!produits.TryGetValue(id, out var produit)) { ecarts.Add($"{id} : aucun index produit"); continue; }
                var (attendu, rendu) = (Feuilles((byte[])reel[3]!), Feuilles((byte[]?)produit[2]));
                var difference = Difference(attendu, rendu) ?? ((string?)reel[2] == (string?)produit[1] ? null : "référence");
                if (difference is null) identiques++;
                else
                {
                    var clients = attendu.FirstOrDefault(f => f.Chemin.EndsWith("/sirenPartie", StringComparison.Ordinal)).Valeur is { } siren ? await ClientsDeMemeQualiteAsync(id, siren) : 0;
                    if (clients > 1) autrePartie++;
                    ecarts.Add($"{id} : {difference}{(produit[4] is string e ? " ; " + e : "")}{(clients > 1 ? $" ; l'avocat y représente {clients} parties de même qualité, RIG v2 en nomme une autre" : "")}");
                }
            }
            foreach (var e in bilan.Erreurs.Distinct().Take(3)) Console.WriteLine($"INFO  : {code} : {e}");
            foreach (var e in ecarts.Take(12)) Console.WriteLine($"INFO  : écart {code} {e}");
            var compares = identiques + ecarts.Count;
            Exiger(compares > 0 && identiques >= compares * seuil, $"{quoi} : {identiques}/{compares} index identiques à ceux envoyés par RIG v2 (tous les nœuds sauf le numéro et l'heure, et la référence du flux)"
                + $" ; {absents} supprimés de RIG_DEV depuis ; extraits {bilan.Extraits}/{bilan.AExtraire}");
            if (code == TransmissionsInfogreffe.CodeJudiciaire)
                Exiger(autrePartie == ecarts.Count, $"{quoi} : les {ecarts.Count} écarts sont tous une autre partie du même avocat, dans la même affaire (RIG v2 : TOP 1 trié sur la seule qualité, donc au hasard entre elles ; la V3 : la première inscrite)");
            // L'ecriture elle-meme : les octets d'un index, au numero et a l'heure pres.
            var paire = reels.Select(r => ((byte[])r[3]!, produits.GetValueOrDefault((int)r[1]!)?[2] as byte[])).First(p => p.Item2 is not null && Difference(Feuilles(p.Item1), Feuilles(p.Item2)) is null);
            static string Neutre(byte[] o) => Regex.Replace(Encoding.UTF8.GetString(o), "(?<=<(identifiantCentralisation|dateHeureDemande)>)[^<]*", "");
            Exiger(Neutre(paire.Item1) == Neutre(paire.Item2!), $"{quoi} : le texte même de l'index (balises, retraits, accents) est celui de RIG v2");
            Exiger((await TransmissionsInfogreffe.AExtraireAsync(bg, code, new DateTime(2026, 2, 18, 3, 0, 0), default)).Count == 0, $"{quoi} : un second passage n'a plus rien à extraire");
        }

        // Combien de parties cet avocat represente dans l'affaire, de la qualite de celle que RIG v2 a nommee ; 0 si elle n'est pas des siennes.
        async Task<int> ClientsDeMemeQualiteAsync(int piece, string siren) => Convert.ToInt32(await Scalaire(bg, $"""
            SELECT COUNT(DISTINCT t.Id) FROM v2.VIDIGED_INDEX AS x JOIN pcol.PartieNommee AS n ON n.IdInstance = x.VGIDX_ID_ENTITE AND n.Siren = '{siren}' AND x.VGIDX_ID_DEPOSANT IN (n.IdPostulant, n.IdPlaidant)
            JOIN pcol.PartieNommee AS t ON t.IdInstance = n.IdInstance AND t.QualitePartie = n.QualitePartie AND x.VGIDX_ID_DEPOSANT IN (t.IdPostulant, t.IdPlaidant) WHERE x.VGIDX_ID_VGIDX = {piece}
            """), C);
    }

    /// <summary>Les lignes de RIG_DEV dont ces actes et ces pieces ont besoin, sous les noms de la V3 (cartes de l'import) ou de RIG v2.</summary>
    private static async Task RemplirAsync(SqlConnection rig, SqlConnection bg, string actes, string pieces)
    {
        foreach (var schema in new[] { "rcs", "v2" }) if (await Scalaire(bg, $"SELECT SCHEMA_ID('{schema}')") is null) await Sql(bg, $"CREATE SCHEMA {schema}");
        await Sql(bg, $"CREATE TABLE dbo.Tires (Id int PRIMARY KEY); INSERT INTO dbo.Tires SELECT CONVERT(int, value) FROM STRING_SPLIT('{actes}', ',');");
        var depots = $"SELECT ACTDP_ID_DPTRC FROM dbo.ACTE_DEPOSE WHERE ACTDP_ID_ACDPS IN ({actes})";
        foreach (var (table, filtre) in new[]
                 {
                     ("ACTE_DEPOSE", $"ACTDP_ID_DPTRC IN ({depots})"), ("DEPOT_RCS", $"DPTRC_ID_DPTRC IN ({depots})"), ("ACTION_RCS", $"ACTRC_ID_DPTRC IN ({depots})"),
                     ("DOSSIER_RCS", $"DSSRC_ID_DSRCS IN (SELECT ACTRC_ID_DSRCS FROM dbo.ACTION_RCS WHERE ACTRC_ID_DPTRC IN ({depots}))"),
                     ("EXERCICE", $"EXRCC_ID_EXRCC IN (SELECT DPTRC_ID_EXRCC FROM dbo.DEPOT_RCS WHERE DPTRC_ID_DPTRC IN ({depots}))"), ("ABREGE_PIECE", "1 = 1"), ("CATEGORIE_DEPOT", "1 = 1"),
                 })
        {
            var carte = ModeleNeuf.DeV2(table)!;
            await RecopierAsync(rig, $"{carte.SourceV2} WHERE {filtre}", bg, carte.Cible);
        }
        // rcs.NonInscrit est une vue du registre (RCS-007) : le dossier d'un non-inscrit y garde ici son numero de RIG v2, celui que porte rcs.Action.
        await RecopierAsync(rig, $"SELECT NINSC_ID_NINSC AS Id, NINSC_ID_NINSC AS IdDossier, NINSC_NUM_NON_INSCRIT AS Numero FROM dbo.NON_INSCRIT WHERE NINSC_ID_NINSC IN (SELECT ACTRC_ID_NINSC FROM dbo.ACTION_RCS WHERE ACTRC_ID_DPTRC IN ({depots}))", bg, "rcs.NonInscrit");
        var index = $"SELECT VGIDX_ID_{{0}} FROM dbo.VIDIGED_INDEX WHERE VGIDX_ID_VGIDX IN ({pieces})";
        string De(string colonne) => string.Format(C, index, colonne);
        foreach (var (table, filtre) in new[]
                 {
                     ("VIDIGED_INDEX", $"VGIDX_ID_VGIDX IN ({pieces})"), ("VIDIGED_PARAMETRAGE", "1 = 1"), ("DEMAT_GEIDE_PARAMETRAGE", "1 = 1"), ("INSTANCE", $"INSTN_ID_INSTN IN ({De("ENTITE")})"),
                     ("PROCEDURE_COLLECTIVE", $"PRCLL_ID_PRCLL IN ({De("ENTITE")})"), ("EVENEMENT_PROCEDURE", $"EVNPR_ID_EVNPR IN ({De("EVNPR")})"), ("DEPOT_PC", $"DPTPC_ID_EVNPR IN ({De("EVNPR")})"),
                     ("DECISION_JUDICIAIRE", $"DCJDC_ID_DCJDC IN ({De("DCJDC")}) OR DCJDC_ID_INSTN IN ({De("ENTITE")})"), ("PARTIE", $"PRT_ID_INSTN IN ({De("ENTITE")})"),
                     ("MANDATAIRE", $"MNDTR_ID_MNDTR IN ({De("DEPOSANT")})"), ("EXPERIAN_HISTO_CENTRALISATION", $"EXPHC_INSTN_ID_INSTN IN ({De("ENTITE")})"),
                     ("OODRIVE_DOCUMENT_SIGNE", $"OODDS_ID_INSTN IN ({De("ENTITE")}) OR OODDS_ID_DCJDC IN ({De("DCJDC")})"),
                 })
            await RecopierAsync(rig, $"SELECT * FROM dbo.{table} WHERE {filtre}", bg, Procedures.Tables.Concat<CarteTable>(Instances.Tables).Concat(PartiesInstance.Roles).FirstOrDefault(t => t.V2 == table)?.Cible ?? "v2." + table);
    }

    /// <summary>
    /// Les decisions redigees (JUDDE) : aucune n'est gardee pour le greffe 3801, et RIG_DEV n'a pas les affaires de Lyon. Le chemin inverse : les lignes que ces index
    /// decrivent sont ecrites dans une base jetable, et la V3 doit en refaire l'index et la reference.
    /// </summary>
    private static async Task DecisionsAsync(SqlConnection edi, string schemas)
    {
        var reels = await Lignes(edi, """
            SELECT x.FLUSOR_RIG_ID, x.FLUSOR_REFERENCE, x.FLUSOR_FLUX, RTRIM(x.FLUSOR_CODE_GREFFE), g.CodeClientExperian, g.CodeAbonneExperian, g.CodeGreffeExtelia
            FROM dbo.FICHIER_SORTANT AS s JOIN dbo.FLUX_SORTANT AS x ON x.FLUSOR_ID_FICSOR = s.FICSOR_ID_FICSOR JOIN dbo.CODE_GREFFE AS g ON g.CodeGreffeRIG = x.FLUSOR_CODE_GREFFE
            WHERE s.FICSOR_CODE_EDI = 'DEMAT_GEIDE_JUDDE' AND s.FICSOR_ID_FICSOR > 13380000 AND x.FLUSOR_FLUX IS NOT NULL ORDER BY x.FLUSOR_ID_FLUSOR
            """);
        await using var commune = await BaseJetable.CreerAsync("InfogreffeDecisionsCommune");
        await using var greffe = await BaseJetable.CreerAsync("InfogreffeDecisions");
        await using var cn = new SqlConnection(commune.Connexion);
        await using var bg = new SqlConnection(greffe.Connexion);
        await cn.OpenAsync();
        await bg.OpenAsync();
        await Sql(cn, "CREATE SCHEMA edi");
        await Sql(cn, """
            CREATE TABLE edi.FluxSortant (Id int IDENTITY PRIMARY KEY, CodeEdi nvarchar(20), CodeGreffe nvarchar(20), Etat int, Flux varbinary(max), Type nvarchar(3), RigId int, Reference nvarchar(1024), IdFichier int,
                CreeLe datetime2(3), FichierLe datetime2(3), Erreur nvarchar(max));
            """);
        await Sql(bg, "CREATE SCHEMA v2");
        await Sql(bg, "CREATE SCHEMA pcol");
        await Sql(bg, """
            CREATE TABLE pcol.Instance (Id int, NumeroRole varchar(20), EstEnvoyeeExperian bit, EnvoyeeExperianLe datetime);
            CREATE TABLE pcol.Decision (Id int, TypeDecision varchar(10), DateDecision date, EtatRedaction char(1));
            CREATE TABLE v2.DEMAT_GEIDE_DDE_EDITION (GEIDEDE_ID_GEIDEDE int, GEIDEDE_ID_ENTITE int, GEIDEDE_ID_DCJDC int, GEIDEDE_NATURE_DOC varchar(15), GEIDEDE_GUID_DOCUMENT uniqueidentifier, GEIDEDE_NB_PAGES int,
                GEIDEDE_DATE_RECEPTION datetime, GEIDEDE_ETAT_DEMAT_GEID varchar(2));
            CREATE TABLE v2.DOCUMENT_DOSSIER (DCMDS_VALEUR_ID_METIER int, DCMDS_PIECES_JOINTES bit);
            CREATE TABLE v2.EXPERIAN_HISTO_CENTRALISATION (EXPHC_ID_EXPHC int IDENTITY, EXPHC_INSTN_ID_INSTN int, EXPHC_DCJDC_ID_DCJDC int, EXPHC_NUM_HISTO int);
            CREATE TABLE v2.DEMAT_GEIDE_PARAMETRAGE (GEIDE_VALEUR varchar(15), GEIDE_LIBELLE varchar(100), GEIDE_DONNEES_DECISION bit, GEIDE_EST_DEPOT bit);
            CREATE TABLE v2.VIDIGED_INDEX (VGIDX_ID_DCJDC int, VGIDX_NATURE_DOC varchar(50)); CREATE TABLE v2.VIDIGED_DJ (VGDDJ_ID_DCJDC int);
            CREATE TABLE v2.VIDIGED_PARAMETRAGE (VGPRM_CODE varchar(20), VGPRM_TYPE varchar(20), VGPRM_EXPERIAN_GEIDE varchar(50));
            """);
        var refus = 0;
        foreach (var r in reels)
        {
            var x = XElement.Parse(Encoding.UTF8.GetString((byte[])r[2]!));
            string V(string nom) => x.Descendants(nom).FirstOrDefault()?.Value ?? "";
            var m = Regex.Match((string)r[1]!, @"^(.+) - (.+) - DJ (\d+) - (.*) - (.+)$");
            var (id, dj) = ((int)r[0]!, int.Parse(m.Groups[3].Value, C));
            await Sql(bg, """
                INSERT INTO v2.DEMAT_GEIDE_DDE_EDITION VALUES (@id, @id, @dj, @nature, @guid, @pages, @date, NULL);
                INSERT INTO pcol.Instance VALUES (@id, @role, 1, '20260101');
                INSERT INTO pcol.Decision VALUES (@dj, @type, @rendue, 5);
                INSERT INTO v2.DOCUMENT_DOSSIER VALUES (@dj, 0);
                IF @histo > 0 INSERT INTO v2.EXPERIAN_HISTO_CENTRALISATION (EXPHC_INSTN_ID_INSTN, EXPHC_DCJDC_ID_DCJDC, EXPHC_NUM_HISTO) VALUES (@id, @dj, @histo);
                IF NOT EXISTS (SELECT 1 FROM v2.DEMAT_GEIDE_PARAMETRAGE WHERE GEIDE_VALEUR = @nature) INSERT INTO v2.DEMAT_GEIDE_PARAMETRAGE VALUES (@nature, @libelle, 1, 0);
                """, ("@id", id), ("@dj", dj), ("@nature", V("natureDocument")), ("@guid", Regex.Match(V("identifiantGeideLocale"), "id=([^&]+)").Groups[1].Value), ("@pages", int.Parse(V("nbPages"), C)),
                ("@date", DateTime.Parse(V("dateDocument"), C)), ("@role", V("numeroAffaire")), ("@type", m.Groups[4].Value), ("@libelle", V("descriptionDocument")), ("@histo", int.TryParse(V("numeroHistorique"), out var h) ? h : 0),
                ("@rendue", DateTime.ParseExact(m.Groups[5].Value, "dd/MM/yyyy HH:mm:ss", C)));
        }
        // Le jumeau refuse : la meme decision sans historique de centralisation ne part pas, et l'affaire est retiree de l'envoi.
        await Sql(bg, """
            INSERT INTO v2.DEMAT_GEIDE_DDE_EDITION SELECT TOP (1) 999001, 999001, 999002, GEIDEDE_NATURE_DOC, GEIDEDE_GUID_DOCUMENT, GEIDEDE_NB_PAGES, GEIDEDE_DATE_RECEPTION, NULL FROM v2.DEMAT_GEIDE_DDE_EDITION;
            INSERT INTO pcol.Instance VALUES (999001, '2026F99999', 1, '20260101'); INSERT INTO pcol.Decision VALUES (999002, 'JGT', '20260201', 5); INSERT INTO v2.DOCUMENT_DOSSIER VALUES (999002, 0);
            """);
        foreach (var parGreffe in reels.GroupBy(r => (string)r[3]!))
        {
            var premier = parGreffe.First();
            var codes = new GreffeInfogreffe((string)premier[4]!, (string)premier[5]!, (string)premier[6]!);
            // Une base par greffe chez RIG v2 : ici, seules ses lignes sont « a envoyer ».
            await Sql(bg, $"UPDATE v2.DEMAT_GEIDE_DDE_EDITION SET GEIDEDE_ETAT_DEMAT_GEID = CASE WHEN GEIDEDE_ID_GEIDEDE IN ({string.Join(',', parGreffe.Select(r => (int)r[0]!))}, 999001) THEN NULL ELSE '3' END;");
            var bilan = await TransmissionsInfogreffe.ExtraireAsync(bg, cn, parGreffe.Key, codes, TransmissionsInfogreffe.CodeDecision, schemas, () => new DateTime(2026, 2, 18), default);
            refus += bilan.Erreurs.Count;
        }
        var produits = (await Lignes(cn, "SELECT RigId, CodeGreffe, Reference, Flux, Etat FROM edi.FluxSortant")).ToDictionary(l => ((int)l[0]!, (string)l[1]!));
        var ecarts = reels.Select(r => (Id: (int)r[0]!, D: produits.GetValueOrDefault(((int)r[0]!, (string)r[3]!)) is not { } p ? "aucun index" : (int)p[4]! != 1 ? "en erreur" : (string?)p[2] != (string?)r[1] ? "référence"
            : Difference(Feuilles((byte[])r[2]!), Feuilles((byte[])p[3]!)))).Where(e => e.D is not null).ToList();
        foreach (var e in ecarts.Take(8)) Console.WriteLine($"INFO  : écart JUDDE {e.Id} : {e.D}");
        Exiger(reels.Count > 0 && ecarts.Count == 0 && refus == 0, $"décisions rédigées : {reels.Count - ecarts.Count}/{reels.Count} index refaits à l'identique depuis les lignes qu'ils décrivent ({reels.Select(r => r[3]).Distinct().Count()} greffe(s))");
        Exiger(!produits.Keys.Any(k => k.Item1 == 999001) && await Scalaire(bg, "SELECT CONVERT(int, EstEnvoyeeExperian) FROM pcol.Instance WHERE Id = 999001") is 0,
            "décision sans historique de centralisation : aucun index, l'affaire est retirée de l'envoi (jumeau des acceptées)");
    }

    // ================================================================================================= 2. les fichiers, octet pour octet

    /// <summary>Un fichier reel et ses flux dans la base V3 : elle doit refaire le fichier, au numero de transmission pres.</summary>
    private static async Task FichiersAsync(SqlConnection edi, SqlConnection cn, Func<CancellationToken, Task<SqlConnection>> ouvrir, string schemas, string sortie)
    {
        var fichiers = await Lignes(edi, """
            SELECT FICSOR_ID_FICSOR, FICSOR_CODE_EDI, FICSOR_NOM_FICHIER, FICSOR_FICHIER FROM dbo.FICHIER_SORTANT WHERE FICSOR_CODE_EDI IN ('DEMAT_GEIDE_RCS', 'DEMAT_GEIDE_JUDVI') AND FICSOR_ID_FICSOR > 13380000
              AND FICSOR_FICHIER IS NOT NULL AND FICSOR_NOM_FICHIER LIKE 'C0007A0031%' ORDER BY FICSOR_ID_FICSOR
            """);
        var ecarts = new List<string>();
        foreach (var f in fichiers)
        {
            await Sql(cn, "DELETE FROM edi.FluxSortant; DELETE FROM edi.FichierSortant;");
            var (code, nom, octets) = ((string)f[1]!, (string)f[2]!, (byte[])f[3]!);
            foreach (var x in await Lignes(edi, $"SELECT FLUSOR_RIG_ID, FLUSOR_REFERENCE, FLUSOR_FLUX, FLUSOR_DATE_CREATION, FLUSOR_ID_FLUSOR FROM dbo.FLUX_SORTANT WHERE FLUSOR_ID_FICSOR = {f[0]}"))
                await Sql(cn, "SET IDENTITY_INSERT edi.FluxSortant ON; INSERT INTO edi.FluxSortant (Id, CodeEdi, CodeGreffe, Etat, Flux, Type, RigId, Reference, CreeLe) VALUES (@id, @e, @g, 1, @f, 'XML', @r, @ref, @le);",
                    ("@id", x[4]), ("@e", code), ("@g", Greffe), ("@f", x[2]), ("@r", x[0]), ("@ref", x[1]), ("@le", x[3]));
            var le = DateTime.Parse(Regex.Match(Encoding.UTF8.GetString(octets), "<dateHeureGenerationXml>([^<]+)").Groups[1].Value, C);
            // Le numero suivant est celui du vrai fichier : le nom entier se compare.
            await Sql(cn, "DELETE FROM edi.NumTransmission; INSERT INTO edi.NumTransmission (CodeNumTransmission, CodeGreffe, Numero) VALUES ('DECIXGEID', @g, @n);", ("@g", Greffe), ("@n", int.Parse(Regex.Match(nom, @"L(\d{6})").Groups[1].Value, C) - 1));
            var refait = (await TransmissionsInfogreffe.ConstruireAsync(cn, ouvrir, Greffe, Codes, code, schemas, sortie, () => le, default)).Single();
            var rendu = refait.Erreur is null ? await File.ReadAllBytesAsync(refait.Chemin) : [];
            if (refait.Erreur is not null) ecarts.Add($"{nom} : {refait.Erreur}");
            else if (refait.Nom != nom) ecarts.Add($"{nom} : nommé {refait.Nom}");
            else if (!rendu.AsSpan().SequenceEqual(octets)) ecarts.Add($"{nom} : {rendu.Length} octets pour {octets.Length} ; {Difference(Feuilles(octets), Feuilles(rendu)) ?? "écriture"}");
        }
        foreach (var e in ecarts) Console.WriteLine("INFO  : écart " + e);
        Exiger(fichiers.Count >= 10 && ecarts.Count == 0, $"fichiers d'index : {fichiers.Count - ecarts.Count}/{fichiers.Count} refaits octet pour octet, nom compris");
    }

    private static async Task AccusesAsync(SqlConnection edi, SqlConnection cn, Func<CancellationToken, Task<SqlConnection>> ouvrir, string schemas, string sortie)
    {
        var accuses = await Lignes(edi, """
            SELECT s.FICSOR_NOM_FICHIER, s.FICSOR_FICHIER, e.FICENT_NOM_FICHIER, e.FICENT_DATE_CREATION, e.FICENT_CODE_EDI, s.FICSOR_CODE_EDI FROM dbo.FICHIER_SORTANT AS s
            JOIN dbo.FICHIER_ENTRANT AS e ON e.FICENT_ID_FICENT = s.FICSOR_ID_FICENT_AR WHERE s.FICSOR_CODE_EDI IN ('CMD_WEB_AR', 'DEMAT_GEIDE_AR', 'KBISXML_CI_AR') AND s.FICSOR_ID_FICSOR > 13380000
              AND s.FICSOR_FICHIER IS NOT NULL AND s.FICSOR_NOM_FICHIER LIKE 'C0007A0031%' ORDER BY s.FICSOR_ID_FICSOR
            """);
        var ecarts = new List<string>();
        foreach (var a in accuses)
        {
            await Sql(cn, "UPDATE edi.FichierEntrant SET IdAccuseEnvoye = NULL; DELETE FROM edi.FluxSortant; DELETE FROM edi.FichierSortant; DELETE FROM edi.FichierEntrant; DELETE FROM edi.NumTransmission;");
            await Sql(cn, "INSERT INTO edi.FichierEntrant (CodeEdi, Etat, Nom, Type, Contenu, CreeLe) VALUES (@e, 2, @n, 'XML', 0x00, @le);", ("@e", a[4]), ("@n", a[2]), ("@le", a[3]));
            var octets = (byte[])a[1]!;
            var (nom, le) = ((string)a[0]!, DateTime.Parse(Regex.Match(Encoding.UTF8.GetString(octets), "<dateHeureGenerationXml>([^<]+)").Groups[1].Value, C));
            await Sql(cn, "INSERT INTO edi.NumTransmission (CodeNumTransmission, CodeGreffe, Numero) VALUES (@c, @g, @n);", ("@g", Greffe), ("@n", int.Parse(Regex.Match(nom, @"L(\d{6})").Groups[1].Value, C) - 1),
                ("@c", "ARFIC" + Regex.Match(nom, @"P([A-Z]+)\.").Groups[1].Value));
            var refait = (await TransmissionsInfogreffe.AccuserAsync(cn, ouvrir, Greffe, Codes, schemas, sortie, () => le, default)).Single();
            if (refait.Nom != nom || refait.Erreur is not null || !(await File.ReadAllBytesAsync(refait.Chemin)).AsSpan().SequenceEqual(octets)) ecarts.Add($"{nom} : {refait.Nom} {refait.Erreur}");
            if ((await TransmissionsInfogreffe.AccuserAsync(cn, ouvrir, Greffe, Codes, schemas, sortie, () => le, default)).Count > 0) ecarts.Add($"{nom} : accusé deux fois");
        }
        foreach (var e in ecarts.Take(8)) Console.WriteLine("INFO  : écart " + e);
        Exiger(accuses.Count >= 20 && ecarts.Count == 0, $"accusés renvoyés à Infogreffe : {accuses.Count - ecarts.Count}/{accuses.Count} refaits octet pour octet ({string.Join(", ", accuses.GroupBy(a => a[5]).Select(g => $"{g.Key} {g.Count()}"))}), aucun deux fois");
    }

    // ================================================================================================= 3. les retours

    /// <summary>Les vrais retours recus par le greffe, appliques aux vrais envois : meme etat des flux et des lignes que RIG v2.</summary>
    private static async Task RetoursAsync(SqlConnection edi, SqlConnection rig, SqlConnection cn, SqlConnection bg, string schemas)
    {
        await Sql(cn, "UPDATE edi.FluxSortant SET IdFluxReponse = NULL; UPDATE edi.FichierEntrant SET IdAccuseEnvoye = NULL; DELETE FROM edi.FluxEntrant; DELETE FROM edi.FluxSortant; DELETE FROM edi.FichierSortant; DELETE FROM edi.FichierEntrant;");
        var retours = await Lignes(edi, """
            SELECT FICENT_NOM_FICHIER, FICENT_FICHIER, FICENT_DATE_CREATION, FICENT_CODE_EDI, FICENT_ID_FICENT FROM dbo.FICHIER_ENTRANT
            WHERE FICENT_ID_FICENT > 18355000 AND FICENT_FICHIER IS NOT NULL AND FICENT_ETAT = 2 AND FICENT_NOM_FICHIER LIKE 'C0007A0031%'
              AND FICENT_CODE_EDI IN ('DEMAT_GEIDE_AR', 'DEMAT_GEIDE_CT', 'DEMAT_GEIDE_RC', 'KBISXML_AR', 'KBISXML_CT', 'KBISXML_CI', 'CMD_WEB_AR', 'CMD_WEB_CT') ORDER BY FICENT_ID_FICENT
            """);
        // Les reponses piece par piece : leurs fichiers n'ont pas ete gardes, leurs flux si. Chaque fichier est refait autour d'eux (en-tete du schema d'Infogreffe).
        var reponses = await Lignes(edi, """
            SELECT x.FLUENT_ID_FICENT, x.FLUENT_FLUX, f.FICENT_NOM_FICHIER, f.FICENT_DATE_CREATION, x.FLUENT_ID_FLUENT FROM dbo.FLUX_ENTRANT AS x JOIN dbo.FICHIER_ENTRANT AS f ON f.FICENT_ID_FICENT = x.FLUENT_ID_FICENT
            WHERE x.FLUENT_ID_FLUENT > 99470000 AND x.FLUENT_CODE_EDI IN ('DEMAT_GEIDE_RCS_RC', 'DEMAT_GEIDE_JUDVI_RC') AND x.FLUENT_CODE_GREFFE = '3801' AND x.FLUENT_FLUX IS NOT NULL ORDER BY x.FLUENT_ID_FLUENT
            """);
        foreach (var f in reponses.GroupBy(r => (int)r[0]!))
            retours.Add([f.First()[2], Encoding.UTF8.GetBytes("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<GEID_REPONSE_CENTRALISATION><version>V2011.01</version><emetteur>00200001</emetteur><destinataire>00070031</destinataire>"
                + $"<dateHeureGenerationXml>2026-02-17T00:00:00</dateHeureGenerationXml>{string.Concat(f.Select(r => Encoding.UTF8.GetString((byte[])r[1]!)))}</GEID_REPONSE_CENTRALISATION>"), f.First()[3], "DEMAT_GEIDE_RC", f.Key]);
        // Ce que ces retours visent : le fichier de meme nom ou les flux de meme numero, tels que RIG v2 les a envoyes.
        var textes = retours.Select(r => Encoding.UTF8.GetString((byte[])r[1]!)).ToList();
        var noms = textes.Select(t => Regex.Match(t, "<nomFichierRecu>([^<]+)").Groups[1].Value).Where(n => n.Length > 0).Distinct().ToList();
        var numeros = textes.SelectMany(t => Regex.Matches(t, "<identifiantCentralisation>([0-9]+)").Select(m => m.Groups[1].Value)).Distinct().ToList();
        var visesParFlux = await Entiers(edi, $"SELECT DISTINCT FLUSOR_ID_FICSOR FROM dbo.FLUX_SORTANT WHERE FLUSOR_ID_FLUSOR IN ({string.Join(',', numeros)})");
        foreach (var f in await Lignes(edi, $"""
                     SELECT FICSOR_ID_FICSOR, FICSOR_CODE_EDI, FICSOR_NOM_FICHIER, FICSOR_DATE_CREATION FROM dbo.FICHIER_SORTANT
                     WHERE FICSOR_ID_FICSOR IN ({string.Join(',', visesParFlux)}) OR (FICSOR_ID_FICSOR > 13300000 AND FICSOR_NOM_FICHIER IN ({string.Join(',', noms.Select(n => $"'{n}'"))}))
                     """))
        {
            await Sql(cn, "SET IDENTITY_INSERT edi.FichierSortant ON; INSERT INTO edi.FichierSortant (Id, CodeEdi, Etat, Nom, Type, CreeLe) VALUES (@id, @e, 3, @n, 'XML', @le);", ("@id", f[0]), ("@e", f[1]), ("@n", f[2]), ("@le", f[3]));
            var flux = new DataTable();
            foreach (var (c, t) in new[] { ("Id", typeof(int)), ("CodeEdi", typeof(string)), ("CodeGreffe", typeof(string)), ("Etat", typeof(int)), ("RigId", typeof(int)), ("IdFichier", typeof(int)), ("CreeLe", typeof(DateTime)), ("Type", typeof(string)) }) flux.Columns.Add(c, t);
            foreach (var x in await Lignes(edi, $"SELECT FLUSOR_ID_FLUSOR, FLUSOR_CODE_EDI, FLUSOR_RIG_ID, FLUSOR_DATE_CREATION FROM dbo.FLUX_SORTANT WHERE FLUSOR_ID_FICSOR = {f[0]}")) flux.Rows.Add(x[0], x[1], Greffe, 2, x[2] ?? DBNull.Value, f[0], x[3], "XML");
            using var copie = new SqlBulkCopy(cn, SqlBulkCopyOptions.KeepIdentity, null) { DestinationTableName = "edi.FluxSortant", BulkCopyTimeout = 300 };
            foreach (DataColumn c in flux.Columns) copie.ColumnMappings.Add(c.ColumnName, c.ColumnName);
            await copie.WriteToServerAsync(flux);
        }
        // Les lignes du greffe, avant le premier retour : « envoyees ».
        await RemplirRetoursAsync(rig, bg, cn);
        var refuses = new List<string>();
        foreach (var r in retours)
        {
            var bilan = await TransmissionsInfogreffe.RecevoirAsync(cn, bg, Greffe, Codes, (string)r[0]!, (byte[])r[1]!, null, schemas, (DateTime)r[2]!, default);
            if (bilan.EstRefuse) refuses.Add($"{r[0]} : {string.Join(" ", bilan.Erreurs)}");
        }
        foreach (var e in refuses.Take(8)) Console.WriteLine("INFO  : retour refusé " + e);
        Exiger(retours.Count >= 20 && refuses.Count == 0, $"retours d'Infogreffe : {retours.Count - refuses.Count}/{retours.Count} vrais fichiers reçus sans refus ({string.Join(", ", retours.GroupBy(r => r[3]).Select(g => $"{g.Key} {g.Count()}"))})");

        // Chaque reponse integree : meme code, meme ligne, meme reference, meme erreur.
        var fichiers = string.Join(',', retours.Select(r => r[4]));
        var v2 = (await Lignes(edi, $"SELECT FLUENT_CODE_EDI, FLUENT_RIG_ID, FLUENT_REFERENCE, FLUENT_ETAT, FLUENT_ERREUR, FLUENT_FLUX FROM dbo.FLUX_ENTRANT WHERE FLUENT_ID_FICENT IN ({fichiers}) AND FLUENT_FLUX IS NOT NULL")).Select(Reponse).Order(StringComparer.Ordinal).ToList();
        var v3 = (await Lignes(cn, "SELECT CodeEdi, RigId, Reference, Etat, Erreur, Flux FROM edi.FluxEntrant")).Select(Reponse).Order(StringComparer.Ordinal).ToList();
        foreach (var e in v2.Except(v3).Take(4)) Console.WriteLine("INFO  : V2 seule " + e[..Math.Min(300, e.Length)]);
        foreach (var e in v3.Except(v2).Take(4)) Console.WriteLine("INFO  : V3 seule " + e[..Math.Min(300, e.Length)]);
        Exiger(v2.Count >= 2000 && v2.SequenceEqual(v3), $"réponses pièce par pièce : {v3.Count} intégrées, {v2.Count} chez RIG v2, dont {v2.Count(l => l.Contains("| KO"))} refus, {v2.Except(v3).Count()} écart(s) (ligne, référence, état, erreur, contenu)");

        // L'accuse et le compte rendu de chaque fichier envoye.
        string Suivi(object?[] l) => string.Join(" | ", l.Select(c => c is DateTime d ? d.ToString("yyyy-MM-ddTHH:mm:ss", C) : Convert.ToString(c, C)));
        var ids = string.Join(',', await Entiers(cn, "SELECT Id FROM edi.FichierSortant WHERE IdFichierAccuse IS NOT NULL"));
        var (accuses2, accuses3) = ((await Lignes(edi, $"SELECT FICSOR_ID_FICSOR, FICSOR_DATE_RECEPTION_AR FROM dbo.FICHIER_SORTANT WHERE FICSOR_ID_FICSOR IN ({ids}) ORDER BY 1")).Select(Suivi).ToList(),
            (await Lignes(cn, $"SELECT Id, AccuseRecuLe FROM edi.FichierSortant WHERE Id IN ({ids}) ORDER BY 1")).Select(Suivi).ToList());
        ids = string.Join(',', await Entiers(cn, "SELECT Id FROM edi.FichierSortant WHERE IdFichierCompteRendu IS NOT NULL"));
        var (rendus2, rendus3) = ((await Lignes(edi, $"SELECT FICSOR_ID_FICSOR, FICSOR_DATE_RECEPTION_CT, FICSOR_ETAT_TRAITEMENT_CT FROM dbo.FICHIER_SORTANT WHERE FICSOR_ID_FICSOR IN ({ids}) ORDER BY 1")).Select(Suivi).ToList(),
            (await Lignes(cn, $"SELECT Id, CompteRenduLe, EtatCompteRendu FROM edi.FichierSortant WHERE Id IN ({ids}) ORDER BY 1")).Select(Suivi).ToList());
        Exiger(accuses3.Count > 0 && rendus3.Count > 0 && accuses2.SequenceEqual(accuses3) && rendus2.SequenceEqual(rendus3), $"fichiers envoyés : {accuses3.Count} accusés et {rendus3.Count} comptes rendus aux dates et aux états de RIG v2");

        // Les lignes du greffe repondues : RIG_DEV les garde telles que RIG v2 les a laissees.
        var repondues = string.Join(',', await Entiers(cn, "SELECT DISTINCT RigId FROM edi.FluxEntrant WHERE CodeEdi = 'DEMAT_GEIDE_JUDVI_RC'"));
        const string etatPieces = "SELECT VGIDX_ID_VGIDX, VGIDX_ETAT_DEMAT_GEID_RECEN, VGIDX_MOTIF_REJET_DEMAT_RECEN, VGIDX_DATE_RECEPTION_DEMAT_RECEN FROM {0}.VIDIGED_INDEX WHERE VGIDX_ID_VGIDX IN ({1}) ORDER BY 1";
        var (p2, p3) = ((await Lignes(rig, string.Format(C, etatPieces, "dbo", repondues))).Select(Suivi).ToList(), (await Lignes(bg, string.Format(C, etatPieces, "v2", repondues))).Select(Suivi).ToList());
        // Une piece refusee, corrigee puis remise « a envoyer » par le greffe a perdu sa reponse dans RIG_DEV : seules ces pieces-la peuvent differer.
        var differentes = p2.Zip(p3).Where(p => p.First != p.Second).ToList();
        var reenvoyees = differentes.Count(p => p.Second.Split(" | ")[1] == "9" && p.First.Split(" | ")[1] is "" or "4");
        foreach (var e in differentes.Where(p => p.Second.Split(" | ")[1] != "9").Take(4)) Console.WriteLine($"INFO  : pièce V2 {e.First} ; V3 {e.Second}");
        Exiger(p2.Count > 500 && differentes.Count == reenvoyees, $"pièces répondues : {p3.Count - differentes.Count}/{p3.Count} lignes de VIDIGED_INDEX comme dans RIG_DEV (état, motif, date de la réponse) ; {reenvoyees} refusées puis renvoyées depuis par le greffe");

        // Recus une seconde fois : rien ne bouge.
        var avant = await Scalaire(cn, "SELECT COUNT(*) FROM edi.FluxEntrant");
        var deja = 0;
        foreach (var r in retours) if ((await TransmissionsInfogreffe.RecevoirAsync(cn, bg, Greffe, Codes, (string)r[0]!, (byte[])r[1]!, null, schemas, DateTime.Now, default)).DejaRecu) deja++;
        Exiger(deja == retours.Count && Equals(avant, await Scalaire(cn, "SELECT COUNT(*) FROM edi.FluxEntrant")), $"les {deja} mêmes fichiers reçus une seconde fois : aucun doublon");

        // Une piece supprimee depuis : la meme phrase, sans le nom de la table de RIG v2.
        static string Reponse(object?[] l) => string.Join(" | ", l.Take(5).Select(c => Regex.Replace(Convert.ToString(c, C) ?? "", @"Impossible de trouver (le vidiged index|la pièce) (\d+).*", "introuvable $2"))) + " | " + string.Join(";", Feuilles((byte[]?)l[5]).Select(f => $"{f.Chemin}={f.Valeur}"));
    }

    private static async Task RemplirRetoursAsync(SqlConnection rig, SqlConnection bg, SqlConnection cn)
    {
        string Ids(IEnumerable<int> l) => string.Join(',', l.Prepend(-1));
        async Task<string> DeAsync(string edi) => Ids(await Entiers(cn, $"SELECT DISTINCT RigId FROM edi.FluxSortant WHERE CodeEdi = '{edi}' AND RigId IS NOT NULL"));
        foreach (var t in new[] { "rcs.ActeDepose", "v2.VIDIGED_INDEX" }) await Sql(bg, $"DROP TABLE {t}");
        await RecopierAsync(rig, $"{ModeleNeuf.DeV2("ACTE_DEPOSE")!.SourceV2} WHERE ACTDP_ID_ACDPS IN ({await DeAsync(TransmissionsInfogreffe.CodeRcs)})", bg, "rcs.ActeDepose");
        await RecopierAsync(rig, $"SELECT * FROM dbo.VIDIGED_INDEX WHERE VGIDX_ID_VGIDX IN ({await DeAsync(TransmissionsInfogreffe.CodeJudiciaire)})", bg, "v2.VIDIGED_INDEX");
        await RecopierAsync(rig, $"SELECT KBIS_ID_KBIS, KBIS_LIBELLE_ERREUR, KBIS_CATEGORIE_ERREUR, KBIS_DATE_RETOUR FROM dbo.KBIS_XML WHERE KBIS_ID_KBIS IN ({await DeAsync(TransmissionsInfogreffe.CodeKbis)})", bg, "v2.KBIS_XML");
        await Sql(bg, """
            UPDATE rcs.ActeDepose SET EtatInfogreffe = '3', CompteRenduInfogreffeLe = NULL, MotifRejetInfogreffe = NULL;
            UPDATE v2.VIDIGED_INDEX SET VGIDX_ETAT_DEMAT_GEID = '3', VGIDX_ETAT_DEMAT_GEID_RECEN = NULL, VGIDX_MOTIF_REJET_DEMAT_RECEN = NULL, VGIDX_DATE_RECEPTION_DEMAT_RECEN = NULL, VGIDX_DATE_RECEPTION_DEMAT_CT = NULL;
            UPDATE v2.KBIS_XML SET KBIS_LIBELLE_ERREUR = NULL, KBIS_CATEGORIE_ERREUR = NULL, KBIS_DATE_RETOUR = NULL;
            """);
    }

    // ================================================================================================= le site web du greffe

    /// <summary>
    /// Les commandes du site (CMD_WEB_LOCAL). La base du site (WWW_GTC) n'est pas sur le serveur de developpement : le chemin inverse. Chaque fichier que RIG v2 a compose
    /// est defait en lignes du site et du greffe, dans deux bases jetables ; la V3 doit en refaire le fichier, puis le recevoir comme une commande.
    /// </summary>
    private static async Task SiteWebAsync(SqlConnection edi, SqlConnection cn)
    {
        // Soixante fichiers tires au sort (tirage rejouable), et tous ceux qui commandent autre chose qu'un Kbis.
        var tous = await Lignes(edi, "SELECT FICSOR_NOM_FICHIER, FICSOR_FICHIER FROM dbo.FICHIER_SORTANT WHERE FICSOR_CODE_EDI = 'CMD_WEB_LOCAL' AND FICSOR_FICHIER IS NOT NULL ORDER BY HASHBYTES('SHA2_256', CONVERT(varchar(12), FICSOR_ID_FICSOR))");
        var fichiers = tous.Where((f, i) => i < 60 || Encoding.UTF8.GetString((byte[])f[1]!).Contains("identifiantPrivilegeNantissement")).ToList();
        await using var baseSite = await BaseJetable.CreerAsync("InfogreffeSite");
        await using var baseGreffe = await BaseJetable.CreerAsync("InfogreffeSiteGreffe");
        await using var site = new SqlConnection(baseSite.Connexion);
        await using var bg = new SqlConnection(baseGreffe.Connexion);
        await site.OpenAsync();
        await bg.OpenAsync();
        await Sql(site, """
            CREATE TABLE COMMANDE (ID numeric(18,0), IDUtilisateur numeric(18,0), Valide bit, DateCommande datetime, Reference varchar(100), GUID_Paiement_MercanetV2 varchar(100));
            CREATE TABLE UTILISATEUR (ID numeric(18,0), Civilite varchar(10), Nom varchar(100), Prenom varchar(100), Entreprise varchar(100), Mail varchar(100));
            CREATE TABLE UTILISATEURPROFESSIONNEL (IDUtilisateur numeric(18,0), Entreprise varchar(100), Adresse varchar(200), Adresse2 varchar(200), CodePostal varchar(20), Ville varchar(100), Pays varchar(10));
            CREATE TABLE UTILISATEURTRIBUNAL (IDUtilisateur numeric(18,0), Entreprise varchar(100), Adresse varchar(200), Adresse2 varchar(200), CodePostal varchar(20), Ville varchar(100), Pays varchar(10));
            CREATE TABLE COMMANDECOORDONNEEENVOI (IDCommande numeric(18,0), Nom varchar(200), Prenom varchar(100), Entreprise varchar(100), Adresse varchar(200), Adresse2 varchar(200), Codepostal varchar(20), Ville varchar(100), CodePays varchar(10));
            CREATE TABLE COMMANDEARTICLE (ID numeric(18,0), IDCommande numeric(18,0), IDArticle varchar(20), IdTYPEETATCOMMANDE numeric(18,0), Quantite int, IDRIG_Document int, IDRIG_GED varchar(50), IDDebiteurRIG numeric(18,0),
                IDAdresseBaseRIG numeric(18,0), IDInfoEntrepriseTMP numeric(18,0), Valide bit);
            CREATE TABLE COMMANDEARTICLETYPEENVOI (IDCommandeArticle numeric(18,0), IDTypeEnvoi int); CREATE TABLE ARTICLE (ID varchar(20));
            CREATE TABLE INFOENTREPRISETMP (ID numeric(18,0), IDCommande numeric(18,0), Siren varchar(20), NumGestion varchar(20), RaisonSociale varchar(300));
            """);
        foreach (var s in new[] { "v2", "rcs", "ref" }) await Sql(bg, $"CREATE SCHEMA {s}");
        await Sql(bg, """
            CREATE TABLE v2.DEBITEUR_TRANSCOD_NUMDEB (DEB_TRSCOD_ID_TRSCOD int, DEB_TRSCOD_ID_ENTRP int); CREATE TABLE rcs.Identite (Id int, IdPersonne int);
            CREATE TABLE rcs.PartieSureteNommee (Id int, IdIdentite int, Qualite nvarchar(16), Siren nvarchar(9), Denomination nvarchar(300), Designation nvarchar(300), CodeGreffe nvarchar(5));
            CREATE TABLE rcs.Adresse (Id int, PreAdresse nvarchar(200), NumeroVoie nvarchar(20), ComplementNumero nvarchar(20), TypeVoie nvarchar(20), NomVoie nvarchar(300), BoitePostale nvarchar(20), SuiteAdresse nvarchar(200), Localite nvarchar(100),
                Cedex nvarchar(20), CodePostal nvarchar(20));
            CREATE TABLE ref.TypeVoie (Code nvarchar(20), Libelle nvarchar(100)); CREATE TABLE ref.Pays (Code nvarchar(10), CodeInfogreffe nvarchar(10)); INSERT INTO ref.Pays VALUES ('FRA', 'FR');
            CREATE TABLE rcs.ActeDepose (Id int, IdDepot int, GuidDocument uniqueidentifier, EstCommandable bit, DateActe datetime, NumeroInfogreffe smallint); CREATE TABLE rcs.Depot (Id int, IdExercice int, NumeroDepot nvarchar(20));
            CREATE TABLE rcs.Exercice (Id int, DateCloture datetime);
            INSERT INTO rcs.ActeDepose VALUES (1, 1, NULL, 1, '20260102', 3), (2, 2, NEWID(), 1, '20260102', 3), (3, 2, NEWID(), 0, '20260102', 3); INSERT INTO rcs.Depot VALUES (1, NULL, 'A2026/000001'), (2, NULL, 'A2026/000002');
            """);
        string[] simples = ["", "ENDCOM", "ENDNAN", "ENDCBA", "ENDPRI"];
        async Task ViderAsync()
        {
            await Sql(site, "DELETE FROM COMMANDE; DELETE FROM UTILISATEUR; DELETE FROM COMMANDECOORDONNEEENVOI; DELETE FROM COMMANDEARTICLE; DELETE FROM COMMANDEARTICLETYPEENVOI; DELETE FROM INFOENTREPRISETMP; DELETE FROM ARTICLE;");
            await Sql(bg, "DELETE FROM v2.DEBITEUR_TRANSCOD_NUMDEB; DELETE FROM rcs.PartieSureteNommee; DELETE FROM rcs.Identite; DELETE FROM rcs.Adresse;");
        }
        async Task ArticleAsync(long commande, int article, string code, int quantite, string siren, string gestion, string nom, int debiteur, int adresse, int? piece = null)
            => await Sql(site, """
                INSERT INTO COMMANDEARTICLE VALUES (@a, @c, @code, 0, @q, @piece, NULL, @d, @adr, @a, 1); INSERT INTO COMMANDEARTICLETYPEENVOI VALUES (@a, 1); INSERT INTO INFOENTREPRISETMP VALUES (@a, @c, @siren, @gestion, @nom);
                IF NOT EXISTS (SELECT 1 FROM ARTICLE WHERE ID = @code) INSERT INTO ARTICLE VALUES (@code);
                """, ("@a", article), ("@c", commande), ("@code", code), ("@q", quantite), ("@piece", piece), ("@d", debiteur == 0 ? null : debiteur), ("@adr", adresse == 0 ? null : adresse), ("@siren", siren), ("@gestion", gestion), ("@nom", nom));
        var (ecarts, documents, commandes) = (new List<string>(), 0, 0);
        foreach (var f in fichiers)
        {
            await ViderAsync();
            using var ms = new MemoryStream((byte[])f[1]!);
            var x = XDocument.Load(ms, LoadOptions.PreserveWhitespace).Root!;
            string V(XElement e, string n) => e.Element(n)?.Value ?? "";
            var (greffe, nomRecu) = (V(x.Element("documentParGreffe")!, "codeGreffeEdiDestinataire")[1..], (string)f[0]!);
            var numero = 0;
            foreach (var c in x.Descendants("documentParIdentifiantCommande"))
            {
                var (ident, livraison) = (c.Element("identifiantCommande")!, c.Element("coordonneesLivraison")!);
                var id = long.Parse(V(ident, "referenceCommande").Split('-')[2], C);
                var noms = V(livraison, "adresseLigne1");
                // « entreprise nom prenom » : deux blancs de suite disent un nom vide.
                var (debut, fin) = noms.IndexOf("  ", StringComparison.Ordinal) is >= 0 and var vide ? (vide, vide + 1) : (noms.IndexOf(' '), noms.LastIndexOf(' '));
                await Sql(site, """
                    INSERT INTO COMMANDE VALUES (@id, @id, 1, @le, @ref, @guid); INSERT INTO UTILISATEUR VALUES (@id, '', '', '', '', @mail);
                    INSERT INTO COMMANDECOORDONNEEENVOI VALUES (@id, @nom, @prenom, @entreprise, @a1, @a2, @cp, @ville, @pays);
                    """, ("@id", id), ("@le", DateTime.Parse(V(ident, "dateHeureCommande"), C)), ("@ref", V(c, "referenceClient")), ("@guid", V(c, "identificationClient").ToUpperInvariant()), ("@mail", V(livraison, "adresseEmail")),
                    ("@entreprise", noms[..debut]), ("@nom", noms[(debut + 1)..Math.Max(debut + 1, fin)]), ("@prenom", noms[(fin + 1)..]), ("@a1", V(livraison, "adresseLigne2")), ("@a2", V(livraison, "adresseLigne3")), ("@cp", V(livraison, "codePostal")),
                    ("@ville", V(livraison, "bureauDistributeur")), ("@pays", V(livraison, "codePays") == "FR" ? "FRA" : V(livraison, "codePays")));
                commandes++;
                foreach (var d in c.Elements("document"))
                {
                    documents++;
                    var (produit, quantite, suite) = (d.Element("identifiantDocument")!.Elements().Last(), int.Parse(V(d, "nbExemplaires"), C), V(d, "identifiantSuiviCommande").Split('-'));
                    if (produit.Name.LocalName == "identifiantProduitSimple") { await ArticleAsync(id, ++numero, "EXKBIS", quantite, V(produit, "siren"), V(produit, "numeroGestion"), "", 0, 0); continue; }
                    var (adresse, debiteur) = (produit.Element("adresseRequisition")!, int.TryParse(V(produit, "numeroDebiteur"), NumberStyles.None, C, out var n) ? n : 0);
                    var (lignes, idAdresse) = (V(adresse, "adresse").Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries), V(adresse, "codePostal").Length > 0 ? ++numero : 0);
                    if (idAdresse > 0)
                        await Sql(bg, "INSERT INTO rcs.Adresse (Id, PreAdresse, NomVoie, SuiteAdresse, Localite, CodePostal) VALUES (@id, @pre, @voie, @suite, @ville, @cp);", ("@id", idAdresse), ("@pre", lignes.Length > 2 ? lignes[0] : null),
                            ("@voie", lignes.Length > 2 ? lignes[1] : lignes.FirstOrDefault()), ("@suite", lignes.Length > 1 ? lignes[^1] : null), ("@ville", V(adresse, "bureauDistributeur")), ("@cp", V(adresse, "codePostal")));
                    if (debiteur > 0)
                        await Sql(bg, "INSERT INTO v2.DEBITEUR_TRANSCOD_NUMDEB VALUES (@d, @d); INSERT INTO rcs.Identite VALUES (@d, @d); INSERT INTO rcs.PartieSureteNommee VALUES (1, @d, 'Debiteur', '1', 'une fiche plus ancienne', NULL, @g), (2, @d, 'Debiteur', @siren, @nom, NULL, @g);", ("@d", debiteur), ("@g", greffe),
                            ("@siren", V(produit, "siren")), ("@nom", V(produit, "nomDenoRequisition")));
                    var codes = suite[1] != "4" ? [simples[int.Parse(suite[1], C) + 1]]
                        : produit.Elements("typePrivilege").Where(p => p.Value != "G" || !produit.Elements("categorieBienGage").Any()).Select(p => "ENDF_" + p.Value).Concat(produit.Elements("categorieBienGage").Select(g => "ENDG" + g.Value)).ToArray();
                    foreach (var code in codes) await ArticleAsync(id, ++numero, code, quantite, V(produit, "siren"), "", V(produit, "nomDenoRequisition"), debiteur, idAdresse);
                }
            }
            var le = DateTime.Parse(V(x, "dateHeureGenerationXml"), C);
            var codesGreffe = new GreffeInfogreffe(nomRecu.Substring(1, 4), nomRecu.Substring(6, 4), greffe);
            var bilan = await CommandesSiteWeb.PrendreAsync(site, bg, cn, greffe, codesGreffe, () => le, default);
            var refait = await Lignes(cn, $"SELECT TOP (1) s.Contenu, (SELECT COUNT(*) FROM edi.FluxEntrant WHERE IdFichier = e.Id AND Etat = 1), e.IdAccuseEnvoye FROM edi.FichierSortant AS s JOIN edi.FichierEntrant AS e ON e.IdAccuseEnvoye = s.Id WHERE s.Nom = '{bilan.Fichier}' ORDER BY s.Id DESC");
            var difference = bilan.Erreurs.Count > 0 ? "erreur " + bilan.Erreurs[0] : refait.Count == 0 ? "aucun fichier" : Difference(Feuilles((byte[])f[1]!), Feuilles((byte[])refait[0][0]!));
            if (difference is null && (int)refait[0][1]! != x.Descendants("document").Count()) difference = "pas reçu comme une commande";
            if (difference is null && (await CommandesSiteWeb.AServirAsync(site, default)).Count > 0) difference = "encore à servir";
            if (difference is not null) ecarts.Add($"{nomRecu} : {Regex.Replace(difference, "« .* »", m => $"({m.Length} caractères)")}");
        }
        foreach (var e in ecarts.Take(8)) Console.WriteLine("INFO  : écart site " + e);
        Exiger(fichiers.Count >= 60 && ecarts.Count == 0, $"site web : {fichiers.Count - ecarts.Count}/{fichiers.Count} fichiers de RIG v2 (sur {tous.Count}) refaits à l'identique ({commandes} commandes, {documents} documents) et reçus comme commandes, sans accusé");

        // Ce qui ne part pas, a cote de ce qui part.
        await ViderAsync();
        foreach (var (id, valide) in new[] { (900001, 1), (900002, 0), (900003, 1), (900004, 1), (900005, 1) })
            await Sql(site, $"INSERT INTO COMMANDE VALUES ({id}, {id}, {valide}, '20260201', 'R', NULL); INSERT INTO UTILISATEUR VALUES ({id}, 'M ', 'BANC', 'Essai', '', 'essai@exemple.fr'); INSERT INTO UTILISATEURPROFESSIONNEL VALUES ({id}, 'Cabinet', '1 rue', '', '38000', 'GRENOBLE', 'FRA');");
        await ArticleAsync(900001, 1, "EXKBIS", 1, "900000017", "2021B00101", "", 0, 0);
        await ArticleAsync(900001, 2, "ACTESS", 1, "900000017", "2021B00101", "", 0, 0, 1);
        await ArticleAsync(900001, 3, "ACTESS", 1, "900000017", "2021B00101", "", 0, 0, 2);
        await ArticleAsync(900002, 4, "EXKBIS", 1, "900000017", "2021B00101", "", 0, 0);
        await ArticleAsync(900003, 5, "INCONNU", 1, "900000017", "2021B00101", "", 0, 0);
        await ArticleAsync(900004, 6, "ACTESS", 1, "900000017", "2021B00101", "", 0, 0, 3);
        await ArticleAsync(900005, 7, "EXKBIS", 1, "900000017", "2021B00101", "", 0, 0);
        await Sql(site, "UPDATE COMMANDEARTICLETYPEENVOI SET IDTypeEnvoi = 2 WHERE IDCommandeArticle = 7;");
        var essai = await CommandesSiteWeb.PrendreAsync(site, bg, cn, Greffe, Codes, () => new DateTime(2026, 12, 22), default);
        var etats = string.Join(" ", (await Lignes(site, "SELECT CONVERT(int, ID), CONVERT(int, IdTYPEETATCOMMANDE) FROM COMMANDEARTICLE ORDER BY ID")).Select(l => $"{l[0]}:{l[1]}"));
        Exiger(essai.Recues == 1 && essai.Erreurs.Count == 2 && etats == "1:99 2:5 3:99 4:0 5:2 6:2 7:0",
            $"site web : Kbis et acte numérisé partent ; acte sans image mis en attente (5), article inconnu ou non commandable en erreur (2), commande non payée ou en ligne laissée ({etats})");
    }

    // ================================================================================================= 4. contre une doublure d'Infogreffe

    private static async Task DoublureAsync(SqlConnection cn, string connexionCommune, SqlConnection bg, string nomBase, string schemas, string sortie)
    {
        // Quarante actes et dix pieces remis « a envoyer », dans la base du greffe du banc.
        await Sql(cn, "UPDATE edi.FluxSortant SET IdFluxReponse = NULL; DELETE FROM edi.FluxEntrant; DELETE FROM edi.FluxSortant; UPDATE edi.FichierEntrant SET IdAccuseEnvoye = NULL; UPDATE edi.FichierSortant SET IdFichierAccuse = NULL, IdFichierCompteRendu = NULL; DELETE FROM edi.FichierEntrant; DELETE FROM edi.FichierSortant;");
        await Sql(bg, """
            UPDATE rcs.ActeDepose SET EtatInfogreffe = '4';
            UPDATE rcs.ActeDepose SET EtatInfogreffe = '1' WHERE Id IN (SELECT TOP (40) a.Id FROM rcs.ActeDepose AS a JOIN rcs.Depot AS d ON d.Id = a.IdDepot JOIN rcs.CategorieDepot AS c ON c.Code = d.CategorieDepot
                WHERE c.EstComptesAnnuels = 0 AND a.EstImageATransferer = 1 ORDER BY a.Id);
            UPDATE v2.VIDIGED_INDEX SET VGIDX_ETAT_DEMAT_GEID = '4';
            UPDATE v2.VIDIGED_INDEX SET VGIDX_ETAT_DEMAT_GEID = '1' WHERE VGIDX_ID_VGIDX IN (SELECT TOP (10) x.VGIDX_ID_VGIDX FROM v2.VIDIGED_INDEX AS x JOIN pcol.Instance AS i ON i.Id = x.VGIDX_ID_ENTITE
                WHERE x.VGIDX_TYPE_ENTITE = 'INSTANCE' AND x.VGIDX_NATURE_DOC IN ('ASS', 'CONCL') ORDER BY 1);
            CREATE TABLE v2.DEMAT_GEIDE_DDE_EDITION (GEIDEDE_ID_GEIDEDE int, GEIDEDE_ID_ENTITE int, GEIDEDE_ID_DCJDC int, GEIDEDE_ETAT_DEMAT_GEID varchar(2));
            CREATE TABLE v2.DOCUMENT_DOSSIER (DCMDS_VALEUR_ID_METIER int, DCMDS_PIECES_JOINTES bit); CREATE TABLE v2.VIDIGED_DJ (VGDDJ_ID_DCJDC int);
            """);
        await InscrireGreffeAsync(cn, connexionCommune, nomBase);
        var (depose, retours) = (Path.Combine(sortie, "doublure-sortie"), Path.Combine(sortie, "doublure-retours"));
        Directory.CreateDirectory(retours);
        var commune = new BaseRig(connexionCommune);
        EchangesInfogreffe Service(string? greffes, string dossier) => ServiceInfogreffe(connexionCommune, schemas, retours, greffes, dossier);
        var fiche = (await new CatalogueGreffes(commune, new ConfigurationBuilder().Build()).ListerAsync()).Single(f => f.Code == Greffe);
        var paris = TimeZoneInfo.FindSystemTimeZoneById("Romance Standard Time");
        DateTime Utc(int h) => TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(new DateTime(2026, 12, 22, h, 10, 0), DateTimeKind.Unspecified), paris);
        await ClientsAsync(bg);
        async Task<string> Dues(EchangesInfogreffe s, int h) => string.Join(", ", await s.ChargesDuesAsync(fiche, Utc(h), default));
        async Task Jouer(EchangesInfogreffe s, params string[] charges) { foreach (var c in charges) await s.TraiterAsync(new ElementFile(1, EchangesInfogreffe.NomTraitement, Greffe, c, 0), default); }
        Task<object?> Erreurs() => Scalaire(cn, $"SELECT COUNT(*) FROM soc.ErreurTechnique WHERE Programme = 'traitement {EchangesInfogreffe.NomTraitement}'");
        const string actes = EchangesInfogreffe.PrefixeEnvoyer + TransmissionsInfogreffe.CodeRcs, pieces = EchangesInfogreffe.PrefixeEnvoyer + TransmissionsInfogreffe.CodeJudiciaire;

        var eteint = Service(null, depose);
        await Jouer(eteint, actes, pieces, EchangesInfogreffe.ChargeRecevoir, EchangesInfogreffe.ChargeAccuser);
        Exiger(await Dues(eteint, 3) == "" && await Scalaire(cn, "SELECT COUNT(*) FROM edi.FluxSortant") is 0 && !Directory.Exists(depose), $"éteint par défaut ({EchangesInfogreffe.CleGreffes} vide) : rien n'est dû, rien n'est écrit");

        // La panne : le dossier de sortie est pris par un fichier. Rien n'est perdu ni double quand il revient.
        await File.WriteAllTextAsync(depose, "");
        var service = Service(Greffe, depose);
        Exiger(await Dues(service, 3) == $"{actes}, {pieces}" && await Dues(service, 12) == pieces, "planification : à 3 h les actes et les pièces, à midi les pièces seules");
        await Jouer(service, actes);
        Exiger(await Erreurs() is 1 && await Scalaire(cn, "SELECT COUNT(*) FROM edi.FichierSortant") is 0 && await Scalaire(cn, "SELECT COUNT(*) FROM edi.FluxSortant WHERE Etat = 1") is 40,
            "panne du dossier de sortie : dite au journal, 40 index gardés, aucun fichier inscrit");
        File.Delete(depose);
        await Jouer(service, actes, pieces, actes, pieces);
        var deposes = Directory.GetFiles(depose);
        Exiger(deposes.Length == 2 && await Scalaire(cn, "SELECT COUNT(*) FROM edi.FluxSortant") is 50 && await Scalaire(cn, "SELECT COUNT(DISTINCT RigId) FROM edi.FluxSortant WHERE Etat = 2") is 50 && await Dues(service, 3) == "",
            $"reprise : {deposes.Length} fichiers déposés, 50 index pour 50 lignes, aucun doublon après deux passages, plus rien n'est dû");

        // La doublure : elle lit les fichiers deposes comme le centre, accuse chacun, rend compte et repond piece par piece ; un index refuse a la lecture, une piece refusee.
        string Retour(string recu, string type) => Path.Combine(retours, Regex.Replace(recu, "TDECIX", "T" + type));
        const string entete = "<version>{0}</version><emetteur>00200001</emetteur><destinataire>00070031</destinataire><dateHeureGenerationXml>2026-12-22T04:00:00</dateHeureGenerationXml>";
        var refuse = 0;
        foreach (var chemin in deposes)
        {
            var (recu, x) = (Path.GetFileName(chemin), XDocument.Load(chemin).Root!);
            var demandes = x.Elements("demandeCentralisation").ToList();
            var estActes = demandes[0].Descendants("identifiantActe").Any();
            var suite = $"<nomFichierRecu>{recu}</nomFichierRecu><dateHeureFichierRecu>2026-12-22T04:00:00</dateHeureFichierRecu>";
            string Numero(XElement d) => d.Descendants("identifiantCentralisation").Single().Value;
            await File.WriteAllTextAsync(Retour(recu, "ARFIC"), $"<FW_ARFIC>{string.Format(C, entete, "V2008.01")}{suite}</FW_ARFIC>");
            if (estActes) refuse = int.Parse(Numero(demandes[0]), C);
            await File.WriteAllTextAsync(Retour(recu, "CTFIC"), $"<FW_CTFIC>{string.Format(C, entete, "V2008.01")}{suite}" + (!estActes ? "<etatTraitementFichier>TC</etatTraitementFichier>"
                : $"<etatTraitementFichier>RP</etatTraitementFichier><fichierEnErreur><nomFichier>{recu}</nomFichier><indexEnErreur><index>1</index><valeurIndex>00070031-{Numero(demandes[0])}</valeurIndex><erreur><rubriqueEnErreur>nbPages</rubriqueEnErreur><valeurEnErreur>0</valeurEnErreur><codeErreur>Xml illisible</codeErreur><libelleErreur>Valeur interdite</libelleErreur></erreur></indexEnErreur></fichierEnErreur>") + "</FW_CTFIC>");
            await File.WriteAllTextAsync(Retour(recu, "RECEN"), $"<GEID_REPONSE_CENTRALISATION>{string.Format(C, entete, "V2011.01")}" + string.Concat(demandes.Skip(estActes ? 1 : 0).Select((d, i) => new XElement("reponseCentralisation",
                d.Element("referenceCentralisation"), d.Element("identifiantDocumentGeide"), new XElement("etatCentralisation", new XElement("codeEtatCentralisation", i == 0 ? "KO" : "OK"),
                    i == 0 ? new XElement("libelleComplementaireEtatCentralisation", "Donnees fonctionnelles absentes") : null)).ToString())) + "</GEID_REPONSE_CENTRALISATION>");
        }
        // Un accuse d'un fichier jamais envoye : refuse et range a part, sans gener les autres.
        await File.WriteAllTextAsync(Path.Combine(retours, "C0007A0031L999999D20261222H040000TARFICPGEID.xml"), $"<FW_ARFIC>{string.Format(C, entete, "V2008.01")}<nomFichierRecu>C0007A0031L999999D20261222H030000TDECIXPGEID.xml</nomFichierRecu><dateHeureFichierRecu>2026-12-22T04:00:00</dateHeureFichierRecu></FW_ARFIC>");
        Exiger((await Dues(service, 12)).StartsWith(EchangesInfogreffe.ChargeRecevoir, StringComparison.Ordinal), "les retours de la doublure sont dus dès leur arrivée");
        var recus = Directory.GetFiles(retours).ToDictionary(Path.GetFileName, File.ReadAllBytes);
        await Jouer(service, EchangesInfogreffe.ChargeRecevoir);
        var etats = await Lignes(bg, "SELECT EtatInfogreffe, COUNT(*) FROM rcs.ActeDepose WHERE Id IN (SELECT TOP (1000) Id FROM rcs.ActeDepose WHERE EnvoyeInfogreffeLe >= '20261201') GROUP BY EtatInfogreffe ORDER BY EtatInfogreffe");
        var etatPieces = await Lignes(bg, "SELECT VGIDX_ETAT_DEMAT_GEID_RECEN, COUNT(*) FROM v2.VIDIGED_INDEX WHERE VGIDX_ETAT_DEMAT_GEID_RECEN IS NOT NULL AND VGIDX_DATE_RECEPTION_DEMAT_RECEN >= '20261201' GROUP BY VGIDX_ETAT_DEMAT_GEID_RECEN ORDER BY 1");
        string Dit(List<object?[]> l) => string.Join(", ", l.Select(x => $"{x[0]} : {x[1]}"));
        var refuseActe = await Scalaire(cn, $"SELECT RigId FROM edi.FluxSortant WHERE Id = {refuse}");
        foreach (var e in await Lignes(cn, "SELECT Nom, Erreur FROM edi.FichierEntrant WHERE Etat = 7")) Console.WriteLine($"INFO  : refusé {e[0]} : {e[1]}");
        Exiger(Dit(etats) == "11 : 1, 4 : 38, 9 : 1" && Dit(etatPieces) == "4 : 9, 9 : 1" && (string?)await Scalaire(bg, $"SELECT MotifRejetInfogreffe FROM rcs.ActeDepose WHERE Id = {refuseActe}") == "Erreur CT n°1 : nbPages (0) - Xml illisible (Valeur interdite)",
            $"après les retours : actes {Dit(etats)} ; pièces {Dit(etatPieces)} (4 validé, 9 refusé par le centre, 11 refusé à la lecture, avec son motif)");
        Exiger(Directory.GetFiles(retours).Length == 0 && Directory.GetFiles(Path.Combine(retours, "Traités")).Length == 6 && Directory.GetFiles(Path.Combine(retours, "Rejetés")).Length == 1, "retours rangés : 6 traités, 1 rejeté (il nomme un fichier jamais envoyé)");
        await Jouer(service, EchangesInfogreffe.ChargeAccuser);
        await Jouer(service, EchangesInfogreffe.ChargeAccuser);
        Exiger(Directory.GetFiles(depose, "*TARFIC*").Length == 2 && await Dues(service, 3) == "", "les deux fichiers de réponses sont accusés, une seule fois chacun ; plus rien n'est dû");
        foreach (var (nom, octets) in recus.Where(r => !r.Key!.Contains("L999999"))) await File.WriteAllBytesAsync(Path.Combine(retours, nom!), octets);
        var avant = await Scalaire(cn, "SELECT COUNT(*) FROM edi.FluxEntrant");
        await Jouer(service, EchangesInfogreffe.ChargeRecevoir, EchangesInfogreffe.ChargeAccuser);
        Exiger(Equals(avant, await Scalaire(cn, "SELECT COUNT(*) FROM edi.FluxEntrant")) && Directory.GetFiles(depose).Length == 4, "la doublure renvoie les mêmes retours : aucun doublon, aucun nouvel accusé");
    }

    // ================================================================================================= outils

    private static string Ids(IEnumerable<object?[]> flux) => string.Join(',', flux.Select(f => (int)f[1]!).Distinct().Order());

    /// <summary>Les feuilles d'un XML, dans l'ordre, sans le numero du flux ni l'heure de la demande.</summary>
    private static List<(string Chemin, string Valeur)> Feuilles(byte[]? octets)
    {
        if (octets is null) return [];
        using var ms = new MemoryStream(octets);
        return [.. XDocument.Load(ms).Descendants().Where(e => !e.HasElements && e.Name.LocalName is not ("identifiantCentralisation" or "dateHeureDemande"))
            .Select(e => (string.Join('/', e.AncestorsAndSelf().Reverse().Select(a => a.Name.LocalName)), e.Value))];
    }

    private static string? Difference(List<(string Chemin, string Valeur)> attendu, List<(string Chemin, string Valeur)> rendu)
    {
        for (var i = 0; i < Math.Max(attendu.Count, rendu.Count); i++)
        {
            var (a, r) = (attendu.ElementAtOrDefault(i), rendu.ElementAtOrDefault(i));
            if (a != r) return a.Chemin == r.Chemin ? $"{a.Chemin.Split('/')[^1]} V2 « {Masque(a)} » V3 « {Masque(r)} »" : $"V2 {a.Chemin?.Split('/')[^1] ?? "(fin)"}, V3 {r.Chemin?.Split('/')[^1] ?? "(fin)"}";
        }
        return null;
        // Un nom de partie ne s'affiche pas : la longueur suffit a chercher.
        static string Masque((string Chemin, string Valeur) f) => Regex.IsMatch(f.Chemin, "(denoOuNomPrenomPartie|sirenPartie)$") ? $"{f.Valeur.Length} caractères" : f.Valeur;
    }

    private static async Task Sql(SqlConnection cn, string sql, params (string Nom, object? Valeur)[] p)
    {
        await using var cmd = new SqlCommand(sql, cn) { CommandTimeout = 120 };
        foreach (var (n, v) in p) cmd.Parameters.AddWithValue(n, v ?? DBNull.Value);
        await cmd.ExecuteNonQueryAsync();
    }

    private static async Task<object?> Scalaire(SqlConnection cn, string sql)
    {
        await using var cmd = new SqlCommand(sql, cn) { CommandTimeout = 120 };
        return await cmd.ExecuteScalarAsync() is { } v and not DBNull ? v : null;
    }

    private static async Task<List<object?[]>> Lignes(SqlConnection cn, string sql)
    {
        await using var cmd = new SqlCommand(sql, cn) { CommandTimeout = 300 };
        await using var r = await cmd.ExecuteReaderAsync();
        var lues = new List<object?[]>();
        while (await r.ReadAsync()) lues.Add([.. Enumerable.Range(0, r.FieldCount).Select(i => r.IsDBNull(i) ? null : r.GetValue(i))]);
        return lues;
    }

    private static async Task<List<int>> Entiers(SqlConnection cn, string sql) => [.. (await Lignes(cn, sql)).Select(l => l[0]).OfType<int>()];

    /// <summary>Le resultat de <paramref name="sql"/> dans une table neuve de la base jetable, aux memes types.</summary>
    private static async Task RecopierAsync(SqlConnection source, string sql, SqlConnection cible, string table)
    {
        (sql, table) = await LiensDuJeu.EnTableNeuveAsync(sql, cible, table);
        var lignes = new DataTable();
        await using (var cmd = new SqlCommand(sql, source) { CommandTimeout = 300 })
        await using (var r = await cmd.ExecuteReaderAsync()) lignes.Load(r);
        static string Type(Type t) => t == typeof(int) ? "int" : t == typeof(short) ? "smallint" : t == typeof(bool) ? "bit" : t == typeof(DateTime) ? "datetime" : t == typeof(byte[]) ? "varbinary(max)" : t == typeof(Guid) ? "uniqueidentifier"
            : t == typeof(byte) ? "tinyint" : t == typeof(long) ? "bigint" : t == typeof(decimal) ? "decimal(18, 4)" : t == typeof(double) ? "float" : "nvarchar(max)";
        await Sql(cible, $"CREATE TABLE {table} ({string.Join(", ", lignes.Columns.Cast<DataColumn>().Select(c => $"[{c.ColumnName}] {Type(c.DataType)} NULL"))})");
        using var copie = new SqlBulkCopy(cible) { DestinationTableName = table, BulkCopyTimeout = 300 };
        await copie.WriteToServerAsync(lignes);
    }
}
