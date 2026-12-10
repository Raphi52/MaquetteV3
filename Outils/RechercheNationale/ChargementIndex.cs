using System.Diagnostics;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Channels;
using Microsoft.Data.SqlClient;

namespace RigV3.RechercheNationale;

/// <summary>Une base lue : son greffe (le nom de la base sans « RIG_ ») et sa chaine de connexion.</summary>
public sealed record SourceGreffe(string Greffe, string Chaine);

/// <summary>Ce que le chargement fait (commande « charger »).</summary>
public sealed record OptionsChargement
{
    public required Uri Url { get; init; }
    public IReadOnlyList<SourceGreffe> Sources { get; init; } = ChargementIndex.SourcesDuPilote;
    /// <summary>Lignes lues par paquet SQL, envoyees en une requete _bulk.</summary>
    public int TailleLot { get; init; } = 5_000;
    /// <summary>Requetes _bulk en vol en meme temps (le moteur n'a qu'1 Go de memoire Java).</summary>
    public int Envois { get; init; } = 3;
    /// <summary>Recharger meme si l'index est complet (l'ancien est supprime d'abord).</summary>
    public bool Refaire { get; init; }
    public string? Rapport { get; init; }
    public TextWriter Sortie { get; init; } = Console.Out;
}

/// <summary>Le compte d'une table d'un greffe : lignes de la table, fiches attendues (hors prevention), fiches envoyees, puis
/// fiches trouvees dans l'index.</summary>
public sealed record CompteTable(string Greffe, string Table, string Type, long Lignes, long Exclues, long Attendues, long Envoyees, long Indexees)
{
    public bool Juste => Attendues == Envoyees && Envoyees == Indexees;
}

/// <summary>Le rapport d'un chargement : comptes, taille de l'index, durees.</summary>
public sealed record RapportChargement(
    DateTime Debut, double DureeChargementSecondes, double DureeFusionSecondes, long FichesIndexees, long TailleOctets,
    IReadOnlyList<CompteTable> Comptes, string Version, bool DejaCharge)
{
    public bool Juste => Comptes.Count > 0 && Comptes.All(c => c.Juste) && FichesIndexees == Comptes.Sum(c => c.Attendues);
}

/// <summary>
/// LE CHARGEMENT DE L'INDEX NATIONAL (plan-d1422f81, lot 1, 10/12/2026). Mode d'emploi : docs/recherche-nationale.md.
///  1. Cree l'index <see cref="AnalyseurIndex.Index"/> (<see cref="AnalyseurIndex.Creation"/>), rafraichissement coupe.
///  2. Lit en SELECT SEUL, par paquets de cle (id > dernier lu, jusqu'au plus grand id du depart), les cinq tables de chaque
///     base : ENTREPRISE, ETABLISSEMENT, PARTIE, DIRIGEANT, DOSSIER_JUDICIAIRE ; une fiche par ligne. Les trois bases sont
///     lues en meme temps, chacune table apres table ; chaque paquet part en une requete _bulk.
///  3. Remet le rafraichissement, fusionne les segments (recherche plus rapide, index plus petit) et compte : les fiches de
///     l'index par greffe et par type doivent egaler les COUNT SQL (hors prevention) pris au depart.
/// LA PREVENTION (confidentielle) n'entre pas. Sont exclus, avant l'envoi (cles lues une fois par table, <see cref="TableSource.Exclues"/>) :
///  - les dossiers judiciaires dont une instance est une prevention, et les parties de ces instances. Une instance est une
///    prevention si elle est rattachee a une prevention (INSTN_ID_PREVE) ou si sa nature en est une (<see cref="NaturesPrevention"/>) ;
///  - les fiches qui n'existent qu'a cause d'une prevention, car leur seule presence la revelerait : l'entreprise visee par
///    une prevention sans dossier RCS ni procedure collective, l'etablissement ou le dirigeant sans dossier RCS dont le
///    non-inscrit n'est vise que par des preventions (mesure du 10/12/2026 : 52, 293 et 13 entreprises, 443 etablissements
///    sur RIG_RECETTE). Les colonnes de la table PREVENTION ne sont jamais lues, seulement ses liens.
/// Ecrit dans l'index seulement, jamais dans les bases ; refuse SQL-PROD et tout moteur qui n'est pas sur ce poste.
/// </summary>
public static class ChargementIndex
{
    /// <summary>Les trois copies de dev du pilote, vues comme trois greffes. Authentification Windows, lecture seule.</summary>
    public static readonly IReadOnlyList<SourceGreffe> SourcesDuPilote =
    [
        new("DEV", Chaine("SQL-DEV\\DEV", "RIG_DEV")),
        new("RECETTE", Chaine("SQL-DEV\\DEV", "RIG_RECETTE")),
        new("ST_ETIENNE_QUALIF", Chaine("DEVBD5", "RIG_ST_ETIENNE_QUALIF")),
    ];

    private static string Chaine(string serveur, string baseDeDonnees) => new SqlConnectionStringBuilder
    {
        DataSource = serveur, InitialCatalog = baseDeDonnees, IntegratedSecurity = true, TrustServerCertificate = true,
        ApplicationIntent = ApplicationIntent.ReadOnly, ApplicationName = "RigV3.RechercheNationale", CommandTimeout = 600,
    }.ConnectionString;

    /// <summary>Les natures d'affaire de la prevention (libelles de NATURE_AFFAIRE, lus sur RIG_RECETTE le 10/12/2026) :
    /// PRO « Demande en matiere de prevention », PRC « ... de conciliation », PRM « ... de mandataire ad'hoc »,
    /// PRH « demande d'homologation d'1 accord », PRACCORD « constat accord », 4AA « Demande de designation d'un mandataire
    /// ad hoc », 4AB « Demande d'ouverture de la procedure de conciliation ». Elles couvrent les instances de prevention qui
    /// n'ont pas INSTN_ID_PREVE (27 sur RIG_RECETTE ce jour-la).</summary>
    public const string NaturesPrevention = "'PRO','PRC','PRM','PRH','PRACCORD','4AA','4AB'";

    private static string InstanceDePrevention(string colonneInstance, string colonneLien) =>
        $"EXISTS (SELECT 1 FROM dbo.INSTANCE AS x WHERE x.{colonneInstance} = {colonneLien} AND (x.INSTN_ID_PREVE IS NOT NULL OR x.INSTN_NATURE_AFFAIRE IN ({NaturesPrevention})))";

    // Un non-inscrit connu seulement par une prevention : une prevention le vise, aucune procedure collective.
    private static string NonInscritDePreventionSeule(string colonne) =>
        $"({colonne} IS NOT NULL AND EXISTS (SELECT 1 FROM dbo.PREVENTION AS v WHERE v.PREVE_ID_NINSC = {colonne})" +
        $" AND NOT EXISTS (SELECT 1 FROM dbo.PROCEDURE_COLLECTIVE AS c WHERE c.PRCLL_ID_NINSC = {colonne}))";

    // Les entreprises du repertoire connues seulement par une prevention (directement ou par un de ses non-inscrits) : ni
    // dossier RCS ni procedure collective. Partie de PREVENTION (quelques milliers de lignes) : une condition posee sur chaque
    // entreprise (EXISTS ... OR ... IN) tournait plus de 5 minutes sur RIG_RECETTE le 10/12/2026.
    private const string EntreprisesDePreventionSeule = """
        SELECT DISTINCT e.ENTRP_ID_RPRTR
        FROM (SELECT v.PREVE_ID_RPRTR AS Id FROM dbo.PREVENTION AS v WHERE v.PREVE_ID_RPRTR IS NOT NULL
              UNION
              SELECT n.NINSC_ID_RPRTR FROM dbo.PREVENTION AS v JOIN dbo.NON_INSCRIT AS n ON n.NINSC_ID_NINSC = v.PREVE_ID_NINSC
              WHERE n.NINSC_ID_RPRTR IS NOT NULL) AS p
        JOIN dbo.ENTREPRISE AS e ON e.ENTRP_ID_RPRTR = p.Id
        WHERE e.ENTRP_ID_RPRTR <= @max
          AND NOT EXISTS (SELECT 1 FROM dbo.DOSSIER_RCS AS d WHERE d.DSSRC_ID_RPRTR = e.ENTRP_ID_RPRTR)
          AND NOT EXISTS (SELECT 1 FROM dbo.PROCEDURE_COLLECTIVE AS c WHERE c.PRCLL_ID_RPRTR = e.ENTRP_ID_RPRTR)
          AND NOT EXISTS (SELECT 1 FROM dbo.PROCEDURE_COLLECTIVE AS c JOIN dbo.NON_INSCRIT AS n ON n.NINSC_ID_NINSC = c.PRCLL_ID_NINSC
                          WHERE n.NINSC_ID_RPRTR = e.ENTRP_ID_RPRTR)
        """;

    // L'adresse d'une ligne d'ADRESSE_BASE « a » : colonnes Voie, CodePostal, Ville.
    private const string Adresse = """
        LTRIM(RTRIM(CONCAT(a.ADRBS_NUM_VOIE, ' ', a.ADRBS_COMPLEMENT_NO, ' ', a.ADRBS_TYPE_VOIE, ' ', a.ADRBS_NOM_VOIE))) AS Voie,
        a.ADRBS_CODE_POSTAL AS CodePostal, a.ADRBS_LOCALITE_POSTALE AS Ville
        """;

    /// <summary>Une table lue : sa cle, les cles exclues (prevention ; requete rendant ces cles jusqu'a @max), et la requete
    /// d'un paquet. Chaque paquet rend les memes colonnes : Id, Libelle, Autre1..Autre3 (autres noms cherches), Siren,
    /// Numero (affiche), Cherche1..Cherche2 (numeros cherches), Voie, CodePostal, Ville. Parametres : @n (taille du paquet),
    /// @apres (dernier id lu), @max (plus grand id du depart).</summary>
    private sealed record TableSource(string Table, string Type, string Cle, string? Exclues, string Paquet);

    private static readonly TableSource[] Tables =
    [
        new("ENTREPRISE", AnalyseurIndex.Entreprise, "ENTRP_ID_RPRTR", EntreprisesDePreventionSeule, $"""
            SELECT TOP (@n) e.ENTRP_ID_RPRTR AS Id,
                   COALESCE(NULLIF(LTRIM(e.ENTRP_DESIGNATION), ''), LTRIM(CONCAT(e.ENTRP_PATRONYME, ' ', e.ENTRP_PRENOM))) AS Libelle,
                   e.ENTRP_SIGLE AS Autre1, e.ENTRP_NOM_USAGE AS Autre2, NULL AS Autre3,
                   e.ENTRP_SIREN AS Siren, g.DSSRC_NUM_GESTION AS Numero, e.ENTRP_SIREN AS Cherche1, g.DSSRC_NUM_GESTION AS Cherche2,
                   {Adresse}
            FROM dbo.ENTREPRISE AS e
            OUTER APPLY (SELECT TOP (1) d.DSSRC_NUM_GESTION FROM dbo.DOSSIER_RCS AS d
                         WHERE d.DSSRC_ID_RPRTR = e.ENTRP_ID_RPRTR ORDER BY d.DSSRC_ID_DSRCS DESC) AS g
            LEFT JOIN dbo.ADRESSE_BASE AS a ON a.ADRBS_ID_ADRBS = e.ENTRP_ID_ADRBS
            WHERE e.ENTRP_ID_RPRTR > @apres AND e.ENTRP_ID_RPRTR <= @max
            ORDER BY e.ENTRP_ID_RPRTR
            """),
        // L'etablissement : son enseigne, sinon son nom commercial, sinon le nom de son entreprise (dossier RCS ou non-inscrit).
        // Cherche par son SIRET (SIREN de l'entreprise + NIC) ; son n de gestion, celui de l'entreprise, est affiche seulement.
        // Exclu s'il n'a pas de dossier RCS et que son non-inscrit n'est connu que par une prevention.
        new("ETABLISSEMENT", AnalyseurIndex.Etablissement, "ETBLS_ID_ETBLS",
            $"SELECT t.ETBLS_ID_ETBLS FROM dbo.ETABLISSEMENT AS t WHERE t.ETBLS_ID_ETBLS <= @max AND t.ETBLS_ID_DSRCS IS NULL AND {NonInscritDePreventionSeule("t.ETBLS_ID_NINSC")}", $"""
            SELECT TOP (@n) t.ETBLS_ID_ETBLS AS Id,
                   COALESCE(NULLIF(LTRIM(t.ETBLS_ENSEIGNE), ''), NULLIF(LTRIM(t.ETBLS_NOM_COMMERCIAL), ''),
                            NULLIF(LTRIM(e.ENTRP_DESIGNATION), ''), n.NINSC_DENOMINATION) AS Libelle,
                   t.ETBLS_NOM_COMMERCIAL AS Autre1, e.ENTRP_DESIGNATION AS Autre2, n.NINSC_DENOMINATION AS Autre3,
                   COALESCE(NULLIF(e.ENTRP_SIREN, ''), n.NINSC_NUM_SIREN) AS Siren, t.ETBLS_NUM_GESTION AS Numero,
                   CASE WHEN COALESCE(NULLIF(e.ENTRP_SIREN, ''), n.NINSC_NUM_SIREN) IS NOT NULL AND NULLIF(t.ETBLS_NIC, '') IS NOT NULL
                        THEN CONCAT(COALESCE(NULLIF(e.ENTRP_SIREN, ''), n.NINSC_NUM_SIREN), t.ETBLS_NIC) END AS Cherche1,
                   NULL AS Cherche2,
                   {Adresse}
            FROM dbo.ETABLISSEMENT AS t
            LEFT JOIN dbo.DOSSIER_RCS AS d ON d.DSSRC_ID_DSRCS = t.ETBLS_ID_DSRCS
            LEFT JOIN dbo.NON_INSCRIT AS n ON n.NINSC_ID_NINSC = t.ETBLS_ID_NINSC
            LEFT JOIN dbo.ENTREPRISE AS e ON e.ENTRP_ID_RPRTR = COALESCE(d.DSSRC_ID_RPRTR, n.NINSC_ID_RPRTR)
            LEFT JOIN dbo.ADRESSE_BASE AS a ON a.ADRBS_ID_ADRBS = t.ETBLS_ID_ADRBS
            WHERE t.ETBLS_ID_ETBLS > @apres AND t.ETBLS_ID_ETBLS <= @max
            ORDER BY t.ETBLS_ID_ETBLS
            """),
        // La partie d'une instance : son n de role est affiche (Numero). Exclue si l'instance est une prevention.
        new("PARTIE", AnalyseurIndex.Partie, "PRT_ID_PRT",
            $"SELECT p.PRT_ID_PRT FROM dbo.PARTIE AS p WHERE p.PRT_ID_PRT <= @max AND {InstanceDePrevention("INSTN_ID_INSTN", "p.PRT_ID_INSTN")}", $"""
            SELECT TOP (@n) p.PRT_ID_PRT AS Id,
                   COALESCE(NULLIF(LTRIM(p.PRT_DESIGNATION), ''), p.PRT_NOM) AS Libelle,
                   p.PRT_NOM AS Autre1, NULL AS Autre2, NULL AS Autre3,
                   p.PRT_SIREN AS Siren, i.INSTN_NUM_ROLE AS Numero, p.PRT_SIREN AS Cherche1, NULL AS Cherche2,
                   {Adresse}
            FROM dbo.PARTIE AS p
            LEFT JOIN dbo.INSTANCE AS i ON i.INSTN_ID_INSTN = p.PRT_ID_INSTN
            LEFT JOIN dbo.ADRESSE_BASE AS a ON a.ADRBS_ID_ADRBS = p.PRT_ID_ADRBS
            WHERE p.PRT_ID_PRT > @apres AND p.PRT_ID_PRT <= @max
            ORDER BY p.PRT_ID_PRT
            """),
        // Le dirigeant : personne physique « NOM Prenoms » (DIRIGEANT_PP) ou personne morale (DIRIGEANT_PM, son SIREN).
        // Numero : le n de gestion du dossier RCS qu'il dirige. Exclu comme l'etablissement (non-inscrit de prevention seule).
        new("DIRIGEANT", AnalyseurIndex.Dirigeant, "DRGNT_ID_DRGNT",
            $"SELECT d.DRGNT_ID_DRGNT FROM dbo.DIRIGEANT AS d WHERE d.DRGNT_ID_DRGNT <= @max AND d.DRGNT_ID_DSRCS IS NULL AND {NonInscritDePreventionSeule("d.DRGNT_ID_NINSC")}", $"""
            SELECT TOP (@n) d.DRGNT_ID_DRGNT AS Id,
                   COALESCE(NULLIF(LTRIM(CONCAT(pp.DRGPP_PATRONYME, ' ', COALESCE(NULLIF(pp.DRGPP_PRENOM_USAGE, ''), pp.DRGPP_PRENOMS_ETAT_CIVIL))), ''),
                            NULLIF(LTRIM(pm.DRGPM_DENOMINATION_STATUT), ''), pm.DRGPM_DENOMINATION_USAGE) AS Libelle,
                   pp.DRGPP_NOM_USAGE AS Autre1, pm.DRGPM_DENOMINATION_USAGE AS Autre2, pm.DRGPM_SIGLE AS Autre3,
                   pm.DRGPM_NUM_SIREN AS Siren, COALESCE(NULLIF(d.DRGNT_NUM_GESTION, ''), r.DSSRC_NUM_GESTION) AS Numero,
                   pm.DRGPM_NUM_SIREN AS Cherche1, NULL AS Cherche2,
                   {Adresse}
            FROM dbo.DIRIGEANT AS d
            OUTER APPLY (SELECT TOP (1) x.DRGPP_PATRONYME, x.DRGPP_PRENOM_USAGE, x.DRGPP_PRENOMS_ETAT_CIVIL, x.DRGPP_NOM_USAGE
                         FROM dbo.DIRIGEANT_PP AS x WHERE x.DRGPP_ID_DRGNT = d.DRGNT_ID_DRGNT ORDER BY x.DRGPP_ID_DRGPP DESC) AS pp
            OUTER APPLY (SELECT TOP (1) y.DRGPM_DENOMINATION_STATUT, y.DRGPM_DENOMINATION_USAGE, y.DRGPM_SIGLE, y.DRGPM_NUM_SIREN
                         FROM dbo.DIRIGEANT_PM AS y WHERE y.DRGPM_ID_DRGNT = d.DRGNT_ID_DRGNT ORDER BY y.DRGPM_ID_DRGPM DESC) AS pm
            LEFT JOIN dbo.DOSSIER_RCS AS r ON r.DSSRC_ID_DSRCS = d.DRGNT_ID_DSRCS
            LEFT JOIN dbo.ADRESSE_BASE AS a ON a.ADRBS_ID_ADRBS = d.DRGNT_ID_ADRBS
            WHERE d.DRGNT_ID_DRGNT > @apres AND d.DRGNT_ID_DRGNT <= @max
            ORDER BY d.DRGNT_ID_DRGNT
            """),
        // Le dossier judiciaire : son nom et son numero. Exclu si une de ses instances est une prevention.
        new("DOSSIER_JUDICIAIRE", AnalyseurIndex.DossierJudiciaire, "DSJUD_ID_DSJUD",
            $"SELECT j.DSJUD_ID_DSJUD FROM dbo.DOSSIER_JUDICIAIRE AS j WHERE j.DSJUD_ID_DSJUD <= @max AND {InstanceDePrevention("INSTN_ID_DSJUD", "j.DSJUD_ID_DSJUD")}", $"""
            SELECT TOP (@n) j.DSJUD_ID_DSJUD AS Id, j.DSJUD_NOM_DOSSIER AS Libelle, NULL AS Autre1, NULL AS Autre2, NULL AS Autre3,
                   NULL AS Siren, j.DSJUD_NUM_DOSSIER AS Numero, j.DSJUD_NUM_DOSSIER AS Cherche1, NULL AS Cherche2,
                   NULL AS Voie, NULL AS CodePostal, NULL AS Ville
            FROM dbo.DOSSIER_JUDICIAIRE AS j
            WHERE j.DSJUD_ID_DSJUD > @apres AND j.DSJUD_ID_DSJUD <= @max
            ORDER BY j.DSJUD_ID_DSJUD
            """),
    ];

    public static HttpClient Client(Uri url, TimeSpan delai)
    {
        // Le moteur est sur ce poste : aucun proxy (celui du poste ne sait pas joindre 127.0.0.1).
        var client = new HttpClient(new SocketsHttpHandler { UseProxy = false, AutomaticDecompression = DecompressionMethods.All })
        { BaseAddress = url, Timeout = delai };
        return client;
    }

    /// <summary>Refuse un moteur qui n'est pas sur ce poste et toute source de production.</summary>
    public static void Verifier(OptionsChargement o)
    {
        if (!o.Url.IsLoopback) throw new RefusChargement($"Refuse : le moteur {o.Url} n'est pas sur ce poste (127.0.0.1 seulement).");
        foreach (var s in o.Sources)
        {
            var serveur = new SqlConnectionStringBuilder(s.Chaine).DataSource;
            if (serveur.Contains("PROD", StringComparison.OrdinalIgnoreCase))
                throw new RefusChargement($"Refuse : {serveur} est un serveur de production ; le pilote ne lit que les copies de dev.");
        }
    }

    public static async Task<RapportChargement> ChargerAsync(OptionsChargement o, CancellationToken ct = default)
    {
        Verifier(o);
        void Noter(string ligne) { lock (o.Sortie) o.Sortie.WriteLine($"{DateTime.Now:HH:mm:ss} {ligne}"); }
        using var http = Client(o.Url, TimeSpan.FromHours(2));
        var debut = DateTime.Now;

        // Deja charge (meme version, chargement termine) : rien n'est refait.
        var meta = await MetaAsync(http, ct);
        if (meta is not null && !o.Refaire && meta["charge"]?.GetValue<bool>() == true && meta["version"]?.GetValue<int>() == AnalyseurIndex.Version)
        {
            Noter($"{AnalyseurIndex.Index} deja charge le {meta["chargeLe"]} : rien n'est refait (--refaire pour recharger).");
            var deja = JsonSerializer.Deserialize<RapportChargement>(meta["rapport"]!.ToJsonString(), Json)!;
            var recompte = await CompterAsync(http, deja.Comptes, ct);
            var (fiches, taille) = await TailleAsync(http, ct);
            return deja with { Comptes = recompte, FichesIndexees = fiches, TailleOctets = taille, DejaCharge = true };
        }
        if (meta is not null)
        {
            Noter(o.Refaire ? $"{AnalyseurIndex.Index} supprime pour etre recharge (--refaire)."
                            : $"{AnalyseurIndex.Index} incomplet ou d'une autre version : supprime et recharge.");
            (await http.DeleteAsync(AnalyseurIndex.Index, ct)).EnsureSuccessStatusCode();
        }
        await EnvoyerAsync(http, HttpMethod.Put, AnalyseurIndex.Index, AnalyseurIndex.Creation(), ct);
        // Pendant le chargement : ni rafraichissement ni ecriture synchrone du journal (remis a la fin).
        await EnvoyerAsync(http, HttpMethod.Put, $"{AnalyseurIndex.Index}/_settings",
            """{"index":{"refresh_interval":"-1","translog.durability":"async"}}""", ct);
        Noter($"{AnalyseurIndex.Index} cree (version {AnalyseurIndex.Version}). Lecture de {o.Sources.Count} bases, paquets de {o.TailleLot}.");

        var chrono = Stopwatch.StartNew();
        var canal = Channel.CreateBounded<Paquet>(new BoundedChannelOptions(o.Envois * 2) { SingleWriter = false });
        var envoyees = new System.Collections.Concurrent.ConcurrentDictionary<(string, string), long>();
        // Un envoi ou une lecture en echec arrete tout le reste : sinon les lectures attendraient sans fin un canal plein.
        using var arret = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var envois = Enumerable.Range(0, o.Envois).Select(_ => Task.Run(async () =>
        {
            try
            {
                await foreach (var p in canal.Reader.ReadAllAsync(arret.Token))
                {
                    await BulkAsync(http, p.Corps, arret.Token);
                    envoyees.AddOrUpdate((p.Greffe, p.Table), p.Nombre, (_, n) => n + p.Nombre);
                }
            }
            catch { arret.Cancel(); throw; }
        }, arret.Token)).ToList();

        var comptes = new System.Collections.Concurrent.ConcurrentBag<CompteTable>();
        var lectures = Task.WhenAll(o.Sources.Select(s => Task.Run(async () =>
        {
            try { await LireBaseAsync(s, o, canal.Writer, comptes, Noter, arret.Token); }
            catch { arret.Cancel(); throw; }
        }, arret.Token)));
        try { await lectures; }
        finally { canal.Writer.TryComplete(); }
        await Task.WhenAll(envois);
        var dureeChargement = chrono.Elapsed.TotalSeconds;
        Noter($"Envoi termine en {dureeChargement:N0} s ({envoyees.Values.Sum():N0} fiches). Rafraichissement et fusion des segments...");

        await EnvoyerAsync(http, HttpMethod.Put, $"{AnalyseurIndex.Index}/_settings",
            """{"index":{"refresh_interval":null,"translog.durability":"request"}}""", ct);
        await EnvoyerAsync(http, HttpMethod.Post, $"{AnalyseurIndex.Index}/_refresh", null, ct);
        var fusion = Stopwatch.StartNew();
        await EnvoyerAsync(http, HttpMethod.Post, $"{AnalyseurIndex.Index}/_forcemerge?max_num_segments=1", null, ct);
        // Le _flush enregistre l'index fusionne (un redemarrage n'a rien a rejouer).
        await EnvoyerAsync(http, HttpMethod.Post, $"{AnalyseurIndex.Index}/_flush", null, ct);
        await EnvoyerAsync(http, HttpMethod.Post, $"{AnalyseurIndex.Index}/_refresh", null, ct);
        await AttendreSegmentsLiberesAsync(http, ct);
        var dureeFusion = fusion.Elapsed.TotalSeconds;

        var lus = comptes.Select(c => c with { Envoyees = envoyees.GetValueOrDefault((c.Greffe, c.Table)) })
                         .OrderBy(c => c.Greffe, StringComparer.Ordinal).ThenBy(c => Array.FindIndex(Tables, t => t.Table == c.Table)).ToList();
        var finals = await CompterAsync(http, lus, ct);
        var (total, octets) = await TailleAsync(http, ct);
        var rapport = new RapportChargement(debut, dureeChargement, dureeFusion, total, octets, finals,
            $"{AnalyseurIndex.Version}", DejaCharge: false);

        // Le chargement n'est « termine » dans l'index que s'il est juste : un index faux sera recharge au prochain lancement.
        if (rapport.Juste)
        {
            var nouveauMeta = new JsonObject
            {
                ["_meta"] = new JsonObject
                {
                    ["version"] = AnalyseurIndex.Version, ["charge"] = true, ["chargeLe"] = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                    ["rapport"] = JsonSerializer.SerializeToNode(rapport, Json),
                },
            };
            await EnvoyerAsync(http, HttpMethod.Put, $"{AnalyseurIndex.Index}/_mapping", nouveauMeta.ToJsonString(), ct);
        }
        return rapport;
    }

    private sealed record Paquet(string Greffe, string Table, int Nombre, byte[] Corps);

    private static async Task LireBaseAsync(SourceGreffe s, OptionsChargement o, ChannelWriter<Paquet> canal,
        System.Collections.Concurrent.ConcurrentBag<CompteTable> comptes, Action<string> noter, CancellationToken ct)
    {
        await using var cnx = new SqlConnection(s.Chaine);
        await cnx.OpenAsync(ct);
        foreach (var t in Tables)
        {
            var chrono = Stopwatch.StartNew();
            // Le perimetre est fige au depart : les lignes jusqu'au plus grand id de ce moment. Les comptes portent sur lui.
            var max = await ScalaireAsync(cnx, $"SELECT ISNULL(MAX({t.Cle}), 0) FROM dbo.{t.Table}", null, ct);
            var lignes = await ScalaireAsync(cnx, $"SELECT COUNT_BIG(*) FROM dbo.{t.Table} WHERE {t.Cle} <= @max", max, ct);
            // Les cles de prevention, lues une fois : la lecture les saute (aucune de leurs colonnes n'est lue).
            var exclues = new HashSet<long>();
            if (t.Exclues is not null)
            {
                await using var cmd = new SqlCommand(t.Exclues, cnx);
                cmd.Parameters.AddWithValue("@max", max);
                await using var r = await cmd.ExecuteReaderAsync(ct);
                while (await r.ReadAsync(ct)) exclues.Add(Convert.ToInt64(r[0]));
            }
            long apres = 0, lues = 0;
            while (true)
            {
                await using var cmd = new SqlCommand(t.Paquet, cnx);
                cmd.Parameters.AddWithValue("@n", o.TailleLot);
                cmd.Parameters.AddWithValue("@apres", apres);
                cmd.Parameters.AddWithValue("@max", max);
                using var corps = new MemoryStream(o.TailleLot * 400);
                int vues = 0, nombre = 0;
                await using (var r = await cmd.ExecuteReaderAsync(ct))
                {
                    while (await r.ReadAsync(ct))
                    {
                        vues++;
                        apres = Convert.ToInt64(r["Id"]);
                        if (exclues.Contains(apres)) continue;
                        EcrireFiche(corps, s.Greffe, t, r, apres);
                        nombre++;
                    }
                }
                lues += nombre;
                if (nombre > 0) await canal.WriteAsync(new Paquet(s.Greffe, t.Table, nombre, corps.ToArray()), ct);
                if (vues < o.TailleLot) break;
            }
            comptes.Add(new CompteTable(s.Greffe, t.Table, t.Type, lignes, exclues.Count, lignes - exclues.Count, 0, 0));
            noter($"{s.Greffe,-18} {t.Table,-19} {lues,10:N0} fiches lues ({lignes:N0} lignes, {exclues.Count:N0} de prevention exclues) en {chrono.Elapsed.TotalSeconds:N0} s");
            if (lues != lignes - exclues.Count)
                noter($"{s.Greffe,-18} {t.Table,-19} ECART : {lues:N0} lues pour {lignes - exclues.Count:N0} attendues (base modifiee pendant la lecture ?)");
        }
    }

    private static async Task<long> ScalaireAsync(SqlConnection cnx, string sql, long? max, CancellationToken ct)
    {
        await using var cmd = new SqlCommand(sql, cnx);
        if (max is not null) cmd.Parameters.AddWithValue("@max", max.Value);
        return Convert.ToInt64(await cmd.ExecuteScalarAsync(ct));
    }

    private static readonly byte[] FinDeLigne = "\n"u8.ToArray();

    // Une fiche : la ligne d'action _bulk puis le document, chacun sur sa ligne.
    private static void EcrireFiche(MemoryStream corps, string greffe, TableSource t, SqlDataReader r, long id)
    {
        // Une colonne en texte d'une ligne, espaces resserres ; null si vide. (Un numero de role peut etre numerique.)
        string? S(string col) => r[col] is DBNull ? null : Convert.ToString(r[col], System.Globalization.CultureInfo.InvariantCulture) is { } v && !string.IsNullOrWhiteSpace(v)
            ? string.Join(' ', v.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)) : null;
        var libelle = S("Libelle") ?? "";
        var autres = new[] { S("Autre1"), S("Autre2"), S("Autre3") }.Where(a => a is not null && !a.Equals(libelle, StringComparison.OrdinalIgnoreCase)).Distinct(StringComparer.OrdinalIgnoreCase);
        var numeros = new[] { S("Cherche1"), S("Cherche2") }.Where(n => n is not null).Distinct().ToList();

        using (var w = new Utf8JsonWriter(corps))
        {
            w.WriteStartObject();
            w.WriteStartObject("index");
            w.WriteString("_index", AnalyseurIndex.Index);
            w.WriteString("_id", AnalyseurIndex.IdFiche(greffe, t.Table, id));
            w.WriteEndObject();
            w.WriteEndObject();
        }
        corps.Write(FinDeLigne);
        using (var w = new Utf8JsonWriter(corps))
        {
            w.WriteStartObject();
            w.WriteString("greffe", greffe);
            w.WriteString("type", t.Type);
            w.WriteString("table", t.Table);
            w.WriteNumber("id", id);
            w.WriteString("libelle", libelle);
            Champ(w, "siren", S("Siren"));
            Champ(w, "numero", S("Numero"));
            Champ(w, "adresse", S("Voie"));
            Champ(w, "codePostal", S("CodePostal"));
            Champ(w, "ville", S("Ville"));
            w.WriteString("texte", string.Join(' ', new[] { libelle }.Concat(autres!).Concat(numeros!)));
            w.WriteStartArray("numeros");
            foreach (var n in numeros) w.WriteStringValue(n);
            w.WriteEndArray();
            w.WriteEndObject();
        }
        corps.Write(FinDeLigne);

        static void Champ(Utf8JsonWriter w, string nom, string? valeur) { if (valeur is not null) w.WriteString(nom, valeur); }
    }

    // Un paquet _bulk ; le moteur sature (429) : on attend et on renvoie le paquet entier (memes _id : rien n'est double).
    private static async Task BulkAsync(HttpClient http, byte[] corps, CancellationToken ct)
    {
        for (var essai = 1; ; essai++)
        {
            using var contenu = new ByteArrayContent(corps);
            contenu.Headers.ContentType = new("application/x-ndjson");
            using var rep = await http.PostAsync("_bulk?filter_path=errors,items.*.status,items.*.error", contenu, ct);
            var texte = await rep.Content.ReadAsStringAsync(ct);
            var sature = rep.StatusCode == HttpStatusCode.TooManyRequests;
            if (rep.IsSuccessStatusCode)
            {
                using var doc = JsonDocument.Parse(texte);
                if (!doc.RootElement.GetProperty("errors").GetBoolean()) return;
                var refus = doc.RootElement.GetProperty("items").EnumerateArray()
                    .Select(i => i.EnumerateObject().First().Value)
                    .Where(v => v.TryGetProperty("error", out _)).ToList();
                sature = refus.All(v => v.GetProperty("status").GetInt32() == 429);
                if (!sature) throw new InvalidOperationException($"_bulk : {refus.Count} fiche(s) refusee(s), la premiere : {refus[0].GetProperty("error")}");
            }
            if (!sature || essai >= 10) throw new InvalidOperationException($"_bulk : HTTP {(int)rep.StatusCode} apres {essai} essai(s) : {texte[..Math.Min(texte.Length, 500)]}");
            await Task.Delay(TimeSpan.FromSeconds(Math.Min(30, 2 * essai)), ct);
        }
    }

    private static async Task<JsonNode?> EnvoyerAsync(HttpClient http, HttpMethod methode, string chemin, string? corps, CancellationToken ct)
    {
        using var req = new HttpRequestMessage(methode, chemin);
        if (corps is not null) req.Content = new StringContent(corps, Encoding.UTF8, "application/json");
        using var rep = await http.SendAsync(req, ct);
        var texte = await rep.Content.ReadAsStringAsync(ct);
        if (!rep.IsSuccessStatusCode) throw new InvalidOperationException($"{methode} {chemin} : HTTP {(int)rep.StatusCode} {texte[..Math.Min(texte.Length, 800)]}");
        return texte.Length > 0 ? JsonNode.Parse(texte) : null;
    }

    // Le _meta de l'index, ou null s'il n'existe pas.
    private static async Task<JsonNode?> MetaAsync(HttpClient http, CancellationToken ct)
    {
        using var rep = await http.GetAsync($"{AnalyseurIndex.Index}/_mapping", ct);
        if (rep.StatusCode == HttpStatusCode.NotFound) return null;
        rep.EnsureSuccessStatusCode();
        var m = JsonNode.Parse(await rep.Content.ReadAsStringAsync(ct))!;
        return m[AnalyseurIndex.Index]?["mappings"]?["_meta"] ?? new JsonObject();
    }

    /// <summary>Les fiches de l'index par greffe et par table, reportees sur les comptes SQL.</summary>
    public static async Task<IReadOnlyList<CompteTable>> CompterAsync(HttpClient http, IReadOnlyList<CompteTable> comptes, CancellationToken ct)
    {
        var corps = """{"size":0,"track_total_hits":true,"aggs":{"g":{"terms":{"field":"greffe","size":100},"aggs":{"t":{"terms":{"field":"table","size":20}}}}}}""";
        var r = await EnvoyerAsync(http, HttpMethod.Post, $"{AnalyseurIndex.Index}/_search", corps, ct);
        var vus = new Dictionary<(string, string), long>();
        foreach (var g in r!["aggregations"]!["g"]!["buckets"]!.AsArray())
            foreach (var t in g!["t"]!["buckets"]!.AsArray())
                vus[(g["key"]!.GetValue<string>(), t!["key"]!.GetValue<string>())] = t["doc_count"]!.GetValue<long>();
        return comptes.Select(c => c with { Indexees = vus.GetValueOrDefault((c.Greffe, c.Table)) }).ToList();
    }

    /// <summary>Les fichiers des segments d'avant la fusion sont effaces quelques secondes APRES elle, quand le dernier lecteur
    /// les lache : mesure le 10/12/2026 juste apres la fusion, _cat/indices donnait 4,55 Go pour 2,27 Go de segments vivants,
    /// puis 2,27 Go peu apres. On attend (60 s au plus) que la taille sur disque rejoigne celle des segments vivants.</summary>
    private static async Task AttendreSegmentsLiberesAsync(HttpClient http, CancellationToken ct)
    {
        for (var i = 0; i < 30; i++)
        {
            var stats = await EnvoyerAsync(http, HttpMethod.Get, $"{AnalyseurIndex.Index}/_stats/store", null, ct);
            var disque = stats!["indices"]![AnalyseurIndex.Index]!["primaries"]!["store"]!["size_in_bytes"]!.GetValue<long>();
            var segments = await EnvoyerAsync(http, HttpMethod.Get, $"_cat/segments/{AnalyseurIndex.Index}?format=json&bytes=b", null, ct);
            var vivants = segments!.AsArray().Sum(s => long.Parse(s!["size"]!.GetValue<string>()));
            if (disque <= vivants * 1.01) return;
            await Task.Delay(TimeSpan.FromSeconds(2), ct);
        }
    }

    /// <summary>Le nombre de fiches et la taille de l'index sur disque (_cat/indices).</summary>
    public static async Task<(long Fiches, long Octets)> TailleAsync(HttpClient http, CancellationToken ct)
    {
        var r = await EnvoyerAsync(http, HttpMethod.Get, $"_cat/indices/{AnalyseurIndex.Index}?format=json&bytes=b", null, ct);
        var i = r!.AsArray()[0]!;
        return (long.Parse(i["docs.count"]!.GetValue<string>()), long.Parse(i["store.size"]!.GetValue<string>()));
    }

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    /// <summary>Le rapport en texte : une ligne par greffe et par table, puis les totaux.</summary>
    public static string EnTexte(RapportChargement r)
    {
        var sb = new StringBuilder();
        sb.AppendLine("| Greffe | Table | Lignes (COUNT SQL) | Prevention exclue | Fiches attendues | Fiches dans l'index | Juste |");
        sb.AppendLine("|---|---|---:|---:|---:|---:|---|");
        foreach (var c in r.Comptes)
            sb.AppendLine($"| {c.Greffe} | {c.Table} | {c.Lignes:N0} | {c.Exclues:N0} | {c.Attendues:N0} | {c.Indexees:N0} | {(c.Juste ? "oui" : "NON")} |");
        foreach (var g in r.Comptes.GroupBy(c => c.Greffe))
            sb.AppendLine($"| **{g.Key}** | 5 tables | {g.Sum(c => c.Lignes):N0} | {g.Sum(c => c.Exclues):N0} | {g.Sum(c => c.Attendues):N0} | {g.Sum(c => c.Indexees):N0} | {(g.All(c => c.Juste) ? "oui" : "NON")} |");
        sb.AppendLine($"| **Total** | | {r.Comptes.Sum(c => c.Lignes):N0} | {r.Comptes.Sum(c => c.Exclues):N0} | {r.Comptes.Sum(c => c.Attendues):N0} | {r.FichesIndexees:N0} | {(r.Juste ? "oui" : "NON")} |");
        sb.AppendLine();
        sb.AppendLine($"Taille de l'index sur disque : {r.TailleOctets / 1024d / 1024 / 1024:N2} Go ({r.TailleOctets:N0} octets).");
        sb.AppendLine($"Duree du chargement (lecture SQL + envoi) : {TimeSpan.FromSeconds(r.DureeChargementSecondes):hh\\:mm\\:ss} ; fusion des segments : {TimeSpan.FromSeconds(r.DureeFusionSecondes):hh\\:mm\\:ss}.");
        return sb.ToString();
    }
}

/// <summary>Un chargement refuse avant toute lecture (moteur hors du poste, source de production).</summary>
public sealed class RefusChargement(string message) : Exception(message);
