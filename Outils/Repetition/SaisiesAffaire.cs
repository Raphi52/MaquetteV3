using System.Globalization;
using Microsoft.Data.SqlClient;

namespace RigV3.Repetition;

/// <summary>
/// CE QUE L'AGENT AVAIT SAISI OU COCHE DANS UNE MODIFICATION D'AFFAIRE OU DE PROCEDURE (MJUD, MPC), relu sur ce que RIG v2 a enregistre et mis en forme pour les champs de l'ecran de la V3
/// (lot 38 du plan-9ec7f16d, 25/12/2026) ; et les ecarts que l'outil excuse lui-meme, chacun par un fait lu dans la base, jamais par un numero de demande.
/// </summary>
internal static partial class RejouerFormalite
{
    /// <summary>Le texte de l'evenement, sa date decalee comme l'evenement lui-meme.</summary>
    private static string TexteAuJour(Dictionary<string, object?> evenement, DateTime jour)
        => evenement["EVNPR_DATE"] is not DateTime date ? T(evenement, "EVNPR_TEXTE")
            : T(evenement, "EVNPR_TEXTE").Replace(date.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture), (DateTime.Today + (date.Date - jour)).ToString("dd/MM/yyyy", CultureInfo.InvariantCulture), StringComparison.Ordinal);

    /// <summary>Les destinataires des editions de la demande nees de <paramref name="source"/>, un par ligne « CODE/valeur », « DI » pour le document interne ; vide sans edition.</summary>
    private static async Task<string> DestinatairesAsync(SqlConnection v2, Dictionary<string, object?> d, string source, object? numero = null)
        => string.Join("\n", (await LireAsync(v2, "SELECT ISNULL(DMNED_CODE_ENTITE_DESTINATAIRE, '') AS c, ISNULL(DMNED_VALEUR_ID_DESTINATAIRE, '') AS v FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMND = @d AND DMNED_CODE_ENTITE_SOURCE = @s AND (@n = '' OR DMNED_VALEUR_ID_SOURCE = @n) ORDER BY DMNED_ID_DMNED",
            ("@d", d["DMND_ID_DMND"]), ("@s", source), ("@n", numero ?? ""))).Select(Destinataire).Distinct());

    private static string Destinataire(Dictionary<string, object?> x) => T(x, "c").Length == 0 ? "DI" : T(x, "v").Length == 0 ? T(x, "c") : $"{T(x, "c")}/{T(x, "v")}";

    /// <summary>Le depot de l'evenement, lu dans RIG_DEV : la copie du jeu n'a que les depots que les demandes nomment.</summary>
    private static async Task<Dictionary<string, object?>?> DepotDeAsync(object? evenement)
    {
        await using var rigDev = new SqlConnection(Source);
        await rigDev.OpenAsync();
        return (await LireAsync(rigDev, "SELECT * FROM dbo.DEPOT_PC WHERE DPTPC_ID_EVNPR = @e", ("@e", evenement))).FirstOrDefault();
    }

    /// <summary>La publicite de l'evenement au journal d'annonces legales (son journal, son texte), lue dans RIG_DEV.</summary>
    private static async Task<Dictionary<string, object?>?> PubliciteDeAsync(object? evenement)
    {
        await using var rigDev = new SqlConnection(Source);
        await rigDev.OpenAsync();
        return (await LireAsync(rigDev, "SELECT TOP (1) PBLCT_TEXTE_JAL AS t, PBLCT_DESTINATAIRE AS j FROM dbo.PUBLICITE WHERE PBLCT_ID_EVNPR = @e ORDER BY PBLCT_ID_PBLCT", ("@e", evenement))).FirstOrDefault();
    }

    /// <summary>Les destinataires gardes pour les courriers de l'evenement ; en recommande, la lettre ou l'imprime que l'agent a retire (« sans imprimé », « imprimé seul »).</summary>
    private static async Task<string> ChoisisAsync(SqlConnection v2, Dictionary<string, object?> d, object? numero)
        => string.Join("\n", (await LireAsync(v2, """
            SELECT ISNULL(DMNED_CODE_ENTITE_DESTINATAIRE, '') AS c, ISNULL(DMNED_VALEUR_ID_DESTINATAIRE, '') AS v, MAX(CASE WHEN DMNED_CODE_MAQUETTE LIKE '%[_]JLR%' THEN 1 ELSE 0 END) AS imprime,
                   MAX(CASE WHEN DMNED_CODE_MAQUETTE LIKE '%[_]JLR%' THEN 0 ELSE 1 END) AS lettre, MAX(CASE WHEN DMNED_CODE_MAQUETTE LIKE '%[_]CODE[_]BARRE' THEN 0 ELSE 1 END) AS autre, MAX(CASE WHEN DMNED_CODE_MAQUETTE LIKE '%[_]CODE[_]BARRE' THEN 1 ELSE 0 END) AS barre,
                   MAX(CASE WHEN DMNED_LIBELLE_DOCUMENT LIKE '%- LR%' AND DMNED_CODE_MAQUETTE NOT LIKE '%[_]JLR%' THEN 1 ELSE 0 END) AS recommande
            FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMND = @d AND DMNED_CODE_ENTITE_SOURCE = 'EVT_PROC' AND DMNED_VALEUR_ID_SOURCE = @n
            GROUP BY DMNED_CODE_ENTITE_DESTINATAIRE, DMNED_VALEUR_ID_DESTINATAIRE ORDER BY MIN(DMNED_ID_DMNED)
            """, ("@d", d["DMND_ID_DMND"]), ("@n", numero ?? ""))).SelectMany(x => Destinataire(x) != "DI" || Equals(x["barre"], 0) ? new[] { Avec(x) } : Equals(x["autre"], 0) ? ["Code barre"] : ["DI", "Code barre"]));

    private static string Avec(Dictionary<string, object?> x) => Destinataire(x) + (Equals(x["lettre"], 0) ? " imprimé seul" : Equals(x["recommande"], 1) && Equals(x["imprime"], 0) ? " sans imprimé" : "");

    /// <summary>Le certificat du depot : ses destinataires, ou « Aucun » quand la demande n'en a pas.</summary>
    private static async Task CertificatAsync(SqlConnection v2, Dictionary<string, object?> d, Dictionary<string, object?> depot, Action<string, string> saisir)
    {
        var destinataires = await DestinatairesAsync(v2, d, "DEPOT_PC", depot["DPTPC_NUMERO_SOURCE"]);
        saisir("Destinataires du certificat", destinataires.Length == 0 ? "Aucun" : destinataires);
    }

    /// <summary>Les destinataires que l'agent a gardes au tableau des editions pour l'evenement (« Aucun » quand il les a tous retires). RIGV3_REJEU_SANS_CHOIX=1 : ce choix n'est pas ressaisi, pour
    /// mesurer ce que la V3 propose d'elle-meme.</summary>
    private static async Task<string> GardesAsync(SqlConnection v2, Dictionary<string, object?> d, Dictionary<string, object?> evenement)
    {
        if (Environment.GetEnvironmentVariable("RIGV3_REJEU_SANS_CHOIX") == "1") return "";
        var gardes = (await ChoisisAsync(v2, d, evenement["EVNPR_NUMERO_SOURCE"])).Split('\n').ToList();
        gardes.AddRange(await SansSourceAsync(v2, d, T(evenement, "EVNPR_CODE_EVE_PRO")));
        if (evenement["EVNPR_ID_INSTN"] is null) foreach (var source in new[] { "BODACC", "PUBLICITE", "CASIER" }) gardes.AddRange((await DestinatairesAsync(v2, d, source)).Split('\n'));
        return gardes.Where(g => g.Length > 0).Distinct().ToList() is { Count: > 0 } tous ? string.Join("\n", tous) : "Aucun";
    }

    /// <summary>Les evenements que la demande a enregistres, dans l'ordre ou ils sont nes : ceux que nomment ses liens (2V, 2D, 2C, 2U) et ses editions ; et ceux dont l'edition ne nomme que la
    /// procedure (la demande de provision PROVPC, la restitution du solde SOLCREDIT : CEP_EDITION). Lus dans RIG_DEV : la copie du jeu n'a que ceux des liens.</summary>
    private static async Task<List<Dictionary<string, object?>>> EvenementsAsync(Dictionary<string, object?> d, int? pc)
    {
        await using var rigDev = new SqlConnection(Source);
        await rigDev.OpenAsync();
        return await LireAsync(rigDev, """
            SET NOCOUNT ON;
            SELECT DMNED_CODE_ENTITE_SOURCE AS s, DMNED_VALEUR_ID_SOURCE AS v, DMNED_CODE_MAQUETTE AS m INTO #e FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMND = @d;
            SELECT DSSDM_CODE_SEQUENCEUR AS q, TRY_CONVERT(int, DSSDM_VALEUR_SEQUENCEUR) AS v INTO #l FROM dbo.DOSSIER_DEMANDE WHERE DSSDM_ID_DMND = @d;
            SELECT EVNPR_ID_EVNPR AS i INTO #n FROM dbo.EVENEMENT_PROCEDURE WHERE EVNPR_NUMERO_SOURCE IN (SELECT v FROM #e WHERE s = 'EVT_PROC')
            UNION SELECT v FROM #l WHERE q = '2V'
            UNION SELECT DPTPC_ID_EVNPR FROM dbo.DEPOT_PC WHERE DPTPC_NUMERO_SOURCE IN (SELECT v FROM #e WHERE s = 'DEPOT_PC') OR DPTPC_ID_DPTPC IN (SELECT v FROM #l WHERE q = '2D')
            UNION SELECT BDCCR_ID_EVNPR FROM dbo.BODACC WHERE BDCCR_NUMERO_SOURCE IN (SELECT v FROM #e WHERE s = 'BODACC') OR BDCCR_ID_BDCRC IN (SELECT v FROM #l WHERE q = '2C')
            UNION SELECT PBLCT_ID_EVNPR FROM dbo.PUBLICITE WHERE PBLCT_NUMERO_SOURCE IN (SELECT v FROM #e WHERE s = 'PUBLICITE') OR PBLCT_ID_PBLCT IN (SELECT v FROM #l WHERE q = '2U')
            UNION SELECT MAX(EVNPR_ID_EVNPR) FROM dbo.EVENEMENT_PROCEDURE WHERE EVNPR_ID_PRCLL = @p AND EVNPR_SURVENU = 1 AND ABS(DATEDIFF(day, EVNPR_DATE, @j)) <= 3
                  AND EVNPR_CODE_EVE_PRO IN (SELECT CEPED_CODE_EVE_PRO FROM dbo.CEP_EDITION JOIN dbo.PARAMETRE_EDITION ON PRMED_CODE = CEPED_CODE_EDITION WHERE CEPED_TYPE_EP = 'P' AND PRMED_CODE_MAQUETTE IN (SELECT m FROM #e WHERE s = 'PROC_COLL' AND m NOT LIKE 'FACT%')) GROUP BY EVNPR_CODE_EVE_PRO;
            SELECT * FROM dbo.EVENEMENT_PROCEDURE WHERE EVNPR_ID_EVNPR IN (SELECT i FROM #n) ORDER BY EVNPR_ID_EVNPR;
            """, ("@d", d["DMND_ID_DMND"]), ("@p", pc ?? 0), ("@j", d["DMND_DATE_VALIDATION"]));
    }

    /// <summary>L'evenement principal du geste : celui que la demande nomme (2V, ou son depot 2D) s'il est de la fiche ouverte, sinon le premier de cette fiche.</summary>
    private static Dictionary<string, object?>? Principal(IReadOnlyList<Dictionary<string, object?>> evenements, int? nomme, bool deLInstance)
        => evenements.Where(e => (e["EVNPR_ID_INSTN"] is not null) == deLInstance).OrderBy(e => Equals(e["EVNPR_ID_EVNPR"], nomme) ? 0 : 1).FirstOrDefault();

    /// <summary>Une ligne « code date ; destinataires » par autre evenement de l'instance (<paramref name="deLInstance"/>) ou de la procedure ; chacun est d'abord mis de cote dans la V3.</summary>
    private static async Task<string> AutresEvenementsAsync(SqlConnection v3, Dictionary<string, object?> d, IEnumerable<Dictionary<string, object?>> evenements, bool deLInstance, DateTime jour)
    {
        await using var rigDev = new SqlConnection(Source);
        await rigDev.OpenAsync();
        var lignes = new List<string>();
        foreach (var e in evenements.Where(e => (e["EVNPR_ID_INSTN"] is not null) == deLInstance))
        {
            await MettreDeCoteAsync(v3, e);
            var gardes = (await ChoisisAsync(rigDev, d, e["EVNPR_NUMERO_SOURCE"])).Split('\n').ToList();
            if (!deLInstance)
                foreach (var (table, cle, numero, source) in new[] { ("BODACC", "BDCCR_ID_EVNPR", "BDCCR_NUMERO_SOURCE", "BODACC"), ("PUBLICITE", "PBLCT_ID_EVNPR", "PBLCT_NUMERO_SOURCE", "PUBLICITE") })
                    foreach (var a in await LireAsync(rigDev, $"SELECT {numero} AS n FROM dbo.{table} WHERE {cle} = @e", ("@e", e["EVNPR_ID_EVNPR"]))) gardes.AddRange((await DestinatairesAsync(rigDev, d, source, a["n"])).Split('\n'));
            gardes.AddRange(await SansSourceAsync(rigDev, d, T(e, "EVNPR_CODE_EVE_PRO")));
            gardes = [.. gardes.Where(g => g.Length > 0).Distinct()];
            var date = DateTime.Today + (Convert.ToDateTime(e["EVNPR_DATE"], CultureInfo.InvariantCulture).Date - jour);
            // La categorie, quand le code n'en impose pas.
            var categorie = await DepotDeAsync(e["EVNPR_ID_EVNPR"]) is { } depot && !(await LireAsync(rigDev, $"SELECT {(deLInstance ? "R_CODEEVEPRO_CATEGORIE_DEPOT_INS" : "R_CODEEVEPRO_CATEGORIE_DEPOT")} AS c FROM dbo.CODE_EVE_PRO WHERE R_CODEEVEPRO_VALEUR = @c", ("@c", e["EVNPR_CODE_EVE_PRO"]))).Any(c => T(c, "c").Length > 0)
                ? " " + T(depot, "DPTPC_CATEGORIE_DEPOT") : "";
            if (await DepotDeAsync(e["EVNPR_ID_EVNPR"]) is { } sien)
            {
                var recus = (await DestinatairesAsync(rigDev, d, "DEPOT_PC", sien["DPTPC_NUMERO_SOURCE"])).Split('\n', StringSplitOptions.RemoveEmptyEntries);
                if (gardes.Count == 0) gardes.Add("Aucun");
                gardes.AddRange(recus.Length == 0 ? ["certificat aucun"] : recus.Select(r => "certificat " + r));
            }
            lignes.Add($"{T(e, "EVNPR_CODE_EVE_PRO")} {date:dd/MM/yyyy}{categorie} ; {(gardes.Count == 0 ? "Aucun" : string.Join(" ; ", gardes))}");
        }
        return string.Join("\n", lignes);
    }

    /// <summary>Les destinataires des editions que le reglage de cet evenement (CEP_EDITION) fait partir de l'affaire elle-meme : source INSTANCE ou PROC_COLL (la demande de provision, le proces-verbal de
    /// conciliation).</summary>
    private static async Task<IEnumerable<string>> SansSourceAsync(SqlConnection v2, Dictionary<string, object?> d, string code)
        => (await LireAsync(v2, $"SELECT ISNULL(DMNED_CODE_ENTITE_DESTINATAIRE, '') AS c, ISNULL(DMNED_VALEUR_ID_DESTINATAIRE, '') AS v FROM dbo.DEMANDE_EDITION AS e WHERE e.DMNED_ID_DMND = @d AND {NeeDUnEvenement("@k")} ORDER BY e.DMNED_ID_DMNED",
            ("@d", d["DMND_ID_DMND"]), ("@k", code))).Select(Destinataire);

    private static string NeeDUnEvenement(string code) => "e.DMNED_CODE_ENTITE_SOURCE IN ('INSTANCE', 'PROC_COLL') AND EXISTS (SELECT 1 FROM dbo.CEP_EDITION JOIN dbo.PARAMETRE_EDITION ON PRMED_CODE = CEPED_CODE_EDITION WHERE "
        + $"PRMED_CODE_MAQUETTE = e.DMNED_CODE_MAQUETTE AND CEPED_CODE_EVE_PRO = {code})";

    /// <summary>L'evenement de RIG v2 quitte son affaire dans la V3 (rattache a une autre) : la V3 va l'ecrire a son tour.</summary>
    private static Task MettreDeCoteAsync(SqlConnection v3, Dictionary<string, object?> e)
    {
        var (source, colonne, table, cle) = e["EVNPR_ID_INSTN"] is not null ? ("EVNPR_ID_INSTN", "IdInstance", "pcol.Instance", "Id")
            : e["EVNPR_ID_PRCLL"] is not null ? ("EVNPR_ID_PRCLL", "IdProcedure", "pcol.ProcedureCollective", "Id") : ("EVNPR_ID_PREVE", "IdPrevention", "v2.PREVENTION", "PREVE_ID_PREVE");
        return ExecuterSqlAsync(v3, $"UPDATE pcol.Evenement SET {colonne} = (SELECT TOP (1) {cle} FROM {table} WHERE {cle} <> @i ORDER BY {cle}) WHERE Id = @e", ("@i", e[source]), ("@e", e["EVNPR_ID_EVNPR"]));
    }

    /// <summary>
    /// L'AVANT de deux reglages et des mandataires que RIG_DEV a perdus depuis, dit a chaque fois :
    ///   - OPNPAIDCA et OPRETDCA, types de decision de POP5 jusqu'au 13/01/2026 et au 22/05/2025 (derniere decision de RIG_DEV), sortis de CODE_AFFAIRE depuis ;
    ///   - un mandataire dont la mission a pris fin apres la demande ;
    ///   - le mandataire judiciaire (MDJ) devenu liquidateur quand la procedure a ete convertie : la demande ecrit encore au « MDJ ».
    /// </summary>
    private static async Task RemettreAvantAsync(SqlConnection v2, SqlConnection v3, Dictionary<string, object?> d, string typeDecision, object? pc, TextWriter sortie, int? instance = null)
    {
        if (typeDecision is "OPNPAIDCA" or "OPRETDCA")
        {
            await ExecuterSqlAsync(v3, "UPDATE pcol.TypeAffaire SET DecisionsAdmises = DecisionsAdmises + ';' + @t WHERE Code = 'POP5' AND ';' + DecisionsAdmises + ';' NOT LIKE '%;' + @t + ';%'", ("@t", typeDecision));
            sortie.WriteLine($"  avant : {typeDecision} remis parmi les types de decision de POP5");
        }
        // L'avocat d'une partie, change depuis : celui a qui la demande a ecrit.
        foreach (var m in await LireAsync(v2, "SELECT DISTINCT DMNED_CODE_ENTITE_DESTINATAIRE AS c, TRY_CONVERT(int, DMNED_VALEUR_ID_DESTINATAIRE) AS m FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMND = @d AND DMNED_CODE_ENTITE_DESTINATAIRE IN ('PART_POD', 'PART_POF', 'PART_POI', 'PART_PLD', 'PART_PLF', 'PART_PLI')", ("@d", d["DMND_ID_DMND"])))
        {
            var (avocat, qualite) = (T(m, "c")[5..7] == "PO" ? "Postulant" : "Plaidant", T(m, "c")[^1..]);
            if (m["m"] is null || instance is null || (await LireAsync(v3, $"SELECT 1 AS n FROM pcol.PartieNommee WHERE IdInstance = @i AND QualitePartie LIKE @q + '%' AND Id{avocat} = @m", ("@i", instance), ("@q", qualite), ("@m", m["m"]))).Count > 0) continue;
            await ExecuterSqlAsync(v3, """
                DECLARE @p int = (SELECT TOP (1) Id FROM pcol.Partie WHERE IdInstance = @i AND QualitePartie LIKE @q + '%' AND EXISTS (SELECT 1 FROM pcol.Mandataire WHERE Id = @m) ORDER BY Ordre);
                UPDATE pcol.Representation SET IdMandataire = @m WHERE IdPartie = @p AND Qualite = @a;
                IF @@ROWCOUNT = 0 AND @p IS NOT NULL INSERT INTO pcol.Representation (IdPartie, Qualite, IdMandataire) VALUES (@p, @a, @m);
                """, ("@i", instance), ("@q", qualite), ("@a", avocat), ("@m", m["m"]));
            sortie.WriteLine($"  avant : l'avocat {m["m"]} redevient {T(m, "c")}, la partie en a change depuis");
        }
        if (pc is null) return;
        foreach (var m in await LireAsync(v2, "SELECT DISTINCT TRY_CONVERT(int, DMNED_VALEUR_ID_DESTINATAIRE) AS m FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMND = @d AND DMNED_CODE_ENTITE_DESTINATAIRE = 'MDJ' AND TRY_CONVERT(int, DMNED_VALEUR_ID_DESTINATAIRE) IS NOT NULL", ("@d", d["DMND_ID_DMND"])))
            if ((await LireAsync(v3, """
                    SELECT 1 AS n FROM pcol.MandataireDesigne AS g WHERE g.IdProcedure = @p AND g.IdMandataireJudiciaire = @m AND g.FonctionOrgane = 'LIQ'
                      AND NOT EXISTS (SELECT 1 FROM pcol.MandataireDesigne AS x WHERE x.IdProcedure = @p AND x.IdMandataireJudiciaire = @m AND x.FonctionOrgane = 'MDJ')
                    """, ("@p", pc), ("@m", m["m"]))).Count > 0)
            {
                await ExecuterSqlAsync(v3, "UPDATE pcol.OrganeProcedure SET FonctionOrgane = 'MDJ' WHERE IdProcedure = @p AND IdMandataireJudiciaire = @m AND FonctionOrgane = 'LIQ'", ("@p", pc), ("@m", m["m"]));
                sortie.WriteLine($"  avant : le mandataire {m["m"]} redevient MDJ, la procedure a ete convertie depuis");
            }
        foreach (var m in await LireAsync(v2, "SELECT DISTINCT DMNED_CODE_ENTITE_DESTINATAIRE AS c, TRY_CONVERT(int, DMNED_VALEUR_ID_DESTINATAIRE) AS m FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMND = @d AND TRY_CONVERT(int, DMNED_VALEUR_ID_DESTINATAIRE) IS NOT NULL AND DMNED_CODE_ENTITE_DESTINATAIRE IS NOT NULL", ("@d", d["DMND_ID_DMND"])))
            if ((await LireAsync(v3, "SELECT 1 AS n FROM pcol.MandataireDesigne WHERE IdProcedure = @p AND IdMandataireJudiciaire = @m AND FonctionOrgane = @c AND EstMissionTerminee = 1 AND (DateFin IS NULL OR DateFin > @j)",
                    ("@p", pc), ("@m", m["m"]), ("@c", m["c"]), ("@j", Convert.ToDateTime(d["DMND_DATE_VALIDATION"], CultureInfo.InvariantCulture).Date))).Count > 0)
            {
                await ExecuterSqlAsync(v3, "UPDATE pcol.OrganeProcedure SET EstMissionTerminee = 0, DateFin = NULL WHERE IdProcedure = @p AND IdMandataireJudiciaire = @m AND FonctionOrgane = @c", ("@p", pc), ("@m", m["m"]), ("@c", m["c"]));
                sortie.WriteLine($"  avant : le mandataire {m["m"]} est encore {T(m, "c")}, sa mission a pris fin depuis");
            }
    }

    /// <summary>Les pieces de la GED que l'agent a jointes au tableau des editions : une ligne « n° ; destinataire ; destinataire » par piece.</summary>
    private static async Task<string> PiecesAsync(SqlConnection v2, Dictionary<string, object?> d)
        => string.Join("\n", (await LireAsync(v2, """
            SELECT DMNED_VALEUR_ID_SOURCE AS s, ISNULL(DMNED_CODE_ENTITE_DESTINATAIRE, '') AS c, ISNULL(DMNED_VALEUR_ID_DESTINATAIRE, '') AS v FROM dbo.DEMANDE_EDITION
            WHERE DMNED_ID_DMND = @d AND DMNED_CODE_ENTITE_SOURCE = 'VIDIGED_INDEX' ORDER BY DMNED_ID_DMNED
            """, ("@d", d["DMND_ID_DMND"]))).GroupBy(x => T(x, "s")).Select(g => $"{g.Key} ; {string.Join(" ; ", g.Select(Destinataire).Distinct())}"));

    /// <summary>Le code d'un article a la periode d'aujourd'hui (« 24-23 » devient « 26-23 »).</summary>
    private static string CodeDuJour(string code) => code is ['2', '4', '-', .. var suite] ? "26-" + suite : code;

    /// <summary>Le montant libre d'un debours : un article sans prix, dont RIG v2 a garde un montant « autre » (HUISCIT, PCJAL).</summary>
    private static string Debours(Dictionary<string, object?> a) => a["ARTUT_PRIX_UHT"] is null or 0m && a["ARTUT_MONTANT_AUTRE"] is decimal m && m != 0 && T(a, "ARTUT_CODE_ARTICLE").IndexOf('-') < 0 | T(a, "ARTUT_CODE_ARTICLE").Contains("PCJAL", StringComparison.Ordinal)
        ? $" · débours : {m.ToString("0.00", CultureInfo.InvariantCulture)}" : "";

    /// <summary>Les articles de RIG v2, un par ligne ; la composition d'un titre est ressaisie (« = code x quantité ») quand elle differe de celle d'aujourd'hui : l'agent y met le nombre de notifications, et
    /// les compositions ont change depuis (l'affranchissement 801 en est sorti). Ce qui est corrige est dit.</summary>
    private static async Task<string> ArticlesASaisirAsync(SqlConnection v3, List<Dictionary<string, object?>> articles, TextWriter sortie)
    {
        var lignes = new List<string>();
        foreach (var a in articles.Where(a => a["ARTUT_ID_TITRE_LIE"] is null or 0))
        {
            lignes.Add($"{CodeDuJour(T(a, "ARTUT_CODE_ARTICLE"))} x {T(a, "ARTUT_QUANTITE")}" + Debours(a) + (T(a, "ARTUT_COMMENTAIRE") is { Length: > 0 } c ? $" · commentaire : {c}" : ""));
            var composes = articles.Where(x => Equals(x["ARTUT_ID_TITRE_LIE"], a["ARTUT_ID_ARTUT"])).ToList();
            // Ce que le titre compose dans une autre version : la reference d'une vieille procedure est de sa periode (« 21-PCDEBCREDR24 » a « 21-106 », que RIG v2 n'a pas facture).
            string SansAnnee(string code) => code is [>= '0' and <= '9', >= '0' and <= '9', '-', ..] ? code[3..] : code;
            var autres = (await LireAsync(v3, """
                SELECT DISTINCT f.CodeArticle AS c FROM fac.ArticleComposant AS x JOIN fac.Article AS t ON t.Id = x.IdArticle
                JOIN fac.Article AS f ON f.Id = x.IdArticleCompris WHERE t.CodeArticle LIKE '__-' + @c
                """, ("@c", SansAnnee(T(a, "ARTUT_CODE_ARTICLE"))))).Select(x => T(x, "c"));
            // Le meme article deux fois sous un titre : tous se ressaisissent.
            bool Double(Dictionary<string, object?> x) => composes.Count(y => T(y, "ARTUT_CODE_ARTICLE") == T(x, "ARTUT_CODE_ARTICLE")) > 1;
            if (composes.Count == 0) continue;
            var actuelle = (await LireAsync(v3, """
                SELECT f.CodeArticle AS c, ISNULL(x.Quantite, 1) AS q FROM fac.ArticleComposant AS x JOIN fac.Article AS t ON t.Id = x.IdArticle
                JOIN fac.Article AS f ON f.Id = x.IdArticleCompris WHERE t.CodeArticle = @c
                """, ("@c", T(a, "ARTUT_CODE_ARTICLE")))).Select(x => (Code: T(x, "c"), Quantite: T(x, "q"))).ToList();
            var corrections = composes.Where(x => Double(x) || !actuelle.Contains((T(x, "ARTUT_CODE_ARTICLE"), T(x, "ARTUT_QUANTITE")))).Select(x => $"= {CodeDuJour(T(x, "ARTUT_CODE_ARTICLE"))} x {T(x, "ARTUT_QUANTITE")}")
                .Concat(actuelle.Select(x => x.Code).Concat(autres).DistinctBy(SansAnnee).Where(x => composes.All(y => SansAnnee(T(y, "ARTUT_CODE_ARTICLE")) != SansAnnee(x))).Select(x => SansAnnee(x) == x ? x : "26-" + SansAnnee(x)).Select(x => $"= {x} x 0")).ToList();
            if (corrections.Count > 0) sortie.WriteLine($"  saisi : la composition de {T(a, "ARTUT_CODE_ARTICLE")} corrigee ({string.Join(", ", corrections)})");
            lignes.AddRange(corrections);
        }
        return string.Join("\n", lignes);
    }

    /// <summary>L'impression de la facture que l'agent avait laissee au tableau des editions.</summary>
    private static async Task<string> ImpressionAsync(SqlConnection v2, Dictionary<string, object?> d)
        => (await LireAsync(v2, "SELECT DMNED_IMPRESSION AS i FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMND = @d AND DMNED_CODE_MAQUETTE LIKE 'FACT[_]%'", ("@d", d["DMND_ID_DMND"]))).FirstOrDefault() is { } f
            ? f["i"] is true ? "Imprimer" : "Ne pas imprimer" : "";

    /// <summary>Les courriers divers de la demande (editions de <paramref name="source"/> hors facture), une ligne « CODE ; destinataire » chacun, par leur maquette.</summary>
    private static async Task<string> CourriersAsync(SqlConnection v2, Dictionary<string, object?> d, string source, string autre = "", string evenement = "")
        => string.Join("\n", (await LireAsync(v2, $"""
            SELECT m.COUJU_CODE AS k, CASE WHEN m.COUJU_WITH_DEST = 0 THEN '' WHEN e.DMNED_CODE_ENTITE_DESTINATAIRE IS NULL THEN 'DI' ELSE CONCAT(e.DMNED_CODE_ENTITE_DESTINATAIRE, '/', e.DMNED_VALEUR_ID_DESTINATAIRE) END AS q
            FROM dbo.DEMANDE_EDITION AS e CROSS APPLY (SELECT TOP (1) c.COUJU_CODE, c.COUJU_WITH_DEST FROM dbo.COURRIER_JUDICIAIRE AS c JOIN dbo.PARAMETRE_EDITION AS p ON p.PRMED_CODE = c.COUJU_CODE_PRMED
                WHERE c.COUJU_ACTIF = 1 AND CONVERT(varchar(max), p.PRMED_LISTE) LIKE '%CODE_MAQUETTE="' + e.DMNED_CODE_MAQUETTE + '"%' ORDER BY c.COUJU_ID_COUJU) AS m
            WHERE e.DMNED_ID_DMND = @d AND e.DMNED_CODE_ENTITE_SOURCE IN (@s, @a) AND e.DMNED_CODE_MAQUETTE NOT LIKE 'FACT[_]%' AND NOT ({NeeDUnEvenement("@k")}) ORDER BY e.DMNED_ID_DMNED
            """, ("@d", d["DMND_ID_DMND"]), ("@s", source), ("@a", autre), ("@k", evenement))).Select(x => T(x, "q").Length == 0 ? T(x, "k") : $"{T(x, "k")} ; {T(x, "q")}").Distinct());

    /// <summary>La facture du geste. Celle que RIG v2 a faite un AUTRE jour, sans aucun article de la demande, regroupe des articles d'autres demandes de l'affaire et prend le numero de la derniere : hors
    /// du geste (RIG_DEV, MJUD : 6635810 validee le 07/04/2025, facturee le 15/04).</summary>
    private static Table FactureDuGeste() => Meme("FACTURE", "FACTU_NUM_DEMANDE = @n", "FACTU_NUMERO_FACTURE") with { V2 = $"* FROM dbo.FACTURE WHERE FACTU_NUM_DEMANDE = @n AND NOT ({FactureeApres})" };

    private const string FactureeApres = "FACTU_DATE_CREATION >= (SELECT DATEADD(day, 1, CONVERT(date, x.DMND_DATE_VALIDATION)) FROM dbo.DEMANDE AS x WHERE x.DMND_NUM_DEMANDE = @n) AND NOT EXISTS (SELECT 1 FROM dbo.ARTICLE_UTILISE WHERE ARTUT_NUM_DEMANDE = @n)";

    private static Func<string, string, string, Dictionary<string, object?>, string?>? _excuserAffaire;

    private sealed class FinDesExcuses : IDisposable { public void Dispose() => (_excuserAffaire, _excuserEdition) = (null, null); }

    /// <summary>
    /// LES EXCUSES CALCULEES, les memes pour toutes les demandes :
    ///   - le XML de la facture en GED : RIG v2 ne le range que depuis le 09/03/2026 (lot 35, D14) ;
    ///   - le libelle de la source d'un certificat, selon le cache de l'agent ;
    ///   - la facture faite un autre jour, sans article de la demande (FactureDuGeste) ;
    ///   - la date de la demande de taxe (TPG), posee apres la validation ; la facture d'un article tarife, faite par une AUTRE demande ;
    ///   - le nom de l'affaire : celui de la V3 est ecrit par une demande plus recente de RIG_DEV sur la meme instance (une partie changee depuis) ;
    ///   - le numero de la procedure, ouverte apres la demande ; le type de la decision, change depuis (le libelle du code barre en nomme un autre que la decision d'aujourd'hui) ;
    ///   - « PM » devant le nom du client facture : sa civilite a ete videe depuis dans la base, la V3 lit celle d'aujourd'hui.
    /// </summary>
    private static async Task<IDisposable> ExcuserAffaireAsync(SqlConnection v2, SqlConnection v3, Dictionary<string, object?> d, DateTime jour, int? instance = null, int? pc = null)
    {
        await using var source = new SqlConnection(Source);
        await source.OpenAsync();
        var nomsDepuis = instance is null ? [] : (await LireAsync(source, """
            SELECT DISTINCT x.DMND_NOM AS n FROM dbo.DOSSIER_DEMANDE AS l JOIN dbo.DEMANDE AS x ON x.DMND_ID_DMND = l.DSSDM_ID_DMND
            WHERE l.DSSDM_CODE_SEQUENCEUR = '2J' AND l.DSSDM_VALEUR_SEQUENCEUR = CONVERT(varchar(20), @i) AND x.DMND_ID_DMND > @d
            """, ("@i", instance), ("@d", d["DMND_ID_DMND"]))).Select(x => T(x, "n")).Where(n => !n.Equals(T(d, "DMND_NOM"), StringComparison.OrdinalIgnoreCase)).ToList();
        var pcDepuis = (await LireAsync(v2, "SELECT 1 AS n FROM dbo.PROCEDURE_COLLECTIVE WHERE (PRCLL_ID_PRCLL = @p OR PRCLL_ID_PRCLL IN (SELECT INSTN_ID_PRCLL FROM dbo.INSTANCE WHERE INSTN_ID_INSTN = @i)) AND PRCLL_DATE_OUVERTURE > @j", ("@i", instance ?? 0), ("@p", pc ?? 0), ("@j", jour))).Count > 0;
        bool SansPc(string p, string q) => pcDepuis && System.Text.RegularExpressions.Regex.Replace(q, @" ?9+(RJ|LJ|EX)9+", "").Trim() == p.Trim();
        var factureeApres = (await LireAsync(v2, $"SELECT 1 AS n FROM dbo.FACTURE WHERE FACTU_NUM_DEMANDE = @n AND {FactureeApres}", ("@n", d["DMND_NUM_DEMANDE"]))).Count > 0;
        // Le libelle que portait la version de l'article ce jour-la.
        var libelles = (await LireAsync(source, "SELECT DISTINCT a.ARTCL_LIBELLE AS l FROM dbo.ARTICLE_UTILISE JOIN dbo.ARTICLE AS a ON a.ARTCL_CODE_ARTICLE_RIG = ARTUT_CODE_ARTICLE WHERE ARTUT_NUM_DEMANDE = @n", ("@n", d["DMND_NUM_DEMANDE"]))).Select(x => T(x, "l")).Where(l => l.Length > 0).ToList();
        var factureeAilleurs = (await LireAsync(source, "SELECT 1 AS n FROM dbo.ARTICLE_UTILISE JOIN dbo.FACTURE ON FACTU_NUMERO_FACTURE = ARTUT_NUMERO_FACTURE WHERE ARTUT_NUM_DEMANDE = @n AND FACTU_NUM_DEMANDE <> @n", ("@n", d["DMND_NUM_DEMANDE"]))).Count > 0;
        _excuserEdition = async (colonne, nee, ecrite) =>
        {
            await using var rigDev = new SqlConnection(Source);
            await rigDev.OpenAsync();
            if (colonne == "DMNED_LIBELLE_SOURCE" && T(nee, "DMNED_CODE_ENTITE_SOURCE") == "DECI_JUDICIAIRE" && T(ecrite, colonne) == "Décision judiciaire")
                return "le libelle dependait du cache de l'agent (DemandeEdition.cs:3387-3390)";
            if (colonne == "DMNED_ENVOI_PAR_MAIL" && Vrai(ecrite[colonne]) && T(nee, "DMNED_EMAIL_TYPE").Length > 0) return "remis a 0 par l'envoi (RIG_DEV : 0 sur 273 demandes de provision par courriel)";
            if (colonne == "DMNED_TYPE_PAPIER" && T(nee, "DMNED_CODE_MAQUETTE").EndsWith("_JLRAR", StringComparison.Ordinal) && T(ecrite, colonne) == "LRAR") return "papier du poste de l'agent, le reglage est celui de la V3 (RIG_DEV : 1 571 imprimes sur 1 796)";
            // GetLibelleSource (DemandeEdition.cs:3370-3395) : le n° du depot s'il est deja dans le cache de l'agent, sinon le libelle de l'entite, « Dépôt PC » (RIG_DEV : 5 484 certificats sur 5 531).
            if (colonne == "DMNED_LIBELLE_SOURCE" && T(nee, "DMNED_CODE_ENTITE_SOURCE") == "DEPOT_PC" && T(nee, "DMNED_LIBELLE_DOCUMENT").EndsWith(" - " + T(nee, colonne), StringComparison.Ordinal) && T(ecrite, colonne) == "Dépôt PC")
                return "le libelle dependait du cache de l'agent (DemandeEdition.cs:3387-3390)";
            if (colonne == "DMNED_LES_NUMEROS" && SansPc(Chiffres.Replace(T(nee, colonne), "9"), Chiffres.Replace(T(ecrite, colonne), "9"))) return "procedure ouverte apres la demande";
            if (colonne == "DMNED_LIBELLE_DOCUMENT" && T(nee, "DMNED_CODE_ENTITE_SOURCE") == "DECI_JUDICIAIRE"
                && (await LireAsync(rigDev, "SELECT DCJDC_TYPE_DECISION AS t FROM dbo.DECISION_JUDICIAIRE WHERE DCJDC_NUMERO_SOURCE = @s", ("@s", nee["DMNED_VALEUR_ID_SOURCE"]))).FirstOrDefault() is { } actuelle
                && !T(nee, colonne).Contains(T(actuelle, "t") + " ", StringComparison.Ordinal) && T(ecrite, colonne).Contains(T(actuelle, "t") + " ", StringComparison.Ordinal)) return "type de la decision change depuis";
            if (colonne == "DMNED_ADRESSE_MAIL_DESTINATAIRE" && T(nee, "DMNED_CODE_MAQUETTE").StartsWith("FACT_", StringComparison.Ordinal) && T(nee, colonne).Length == 0
                && (await LireAsync(rigDev, "SELECT 1 AS n FROM dbo.FACTURE JOIN dbo.CLIENT ON CLIEN_ID_CLIEN = FACTU_ID_CLIEN WHERE FACTU_NUM_DEMANDE = @n AND CLIEN_EMAIL = @m AND CLIEN_DATE_DERNIERE_MODIF > @v",
                    ("@n", d["DMND_NUM_DEMANDE"]), ("@m", ecrite[colonne]), ("@v", d["DMND_DATE_VALIDATION"]))).Count > 0) return "courriel du client ajoute depuis (fiche modifiee apres la demande)";
            if (colonne == "DMNED_IMPRESSION" && T(nee, "DMNED_CODE_ENTITE_SOURCE") == "VIDIGED_INDEX" && T(nee, "DMNED_NOM_COFFRE_FORT").Length > 0)
                return "case « Imprimer » cochee par l'agent : au coffre, RIG v2 ne l'imprime pas (RIG_DEV, pieces de la GED au coffre)";
            // Le numero d'un recommande vient d'une plage de La Poste : celui d'une autre lettre n'est jamais le meme, et sans plage dans le jeu la V3 n'en a pas (lot 32 du plan-30d57fd7).
            if (colonne == "DMNED_NUM_LRAR" && T(d, "DMND_CODE_PROSS") == "OIPE") return "numero de recommande tire d'une plage de La Poste, ne se compare pas";
            return await ExcuserSignatureAsync(rigDev, colonne, nee, ecrite, T(d, "DMND_CODE_PROSS"));
        };
        var sansCivilite = (await LireAsync(v3, "SELECT c.Nom AS n FROM fac.Facture AS f JOIN fac.ClientNomme AS c ON c.Id = f.IdClient WHERE f.NumeroDemande = @n AND ISNULL(c.Civilite, '') = ''", ("@n", d["DMND_NUM_DEMANDE"]))).Count > 0;
        _excuserAffaire = (colonne, p, q, _) => colonne switch
        {
            "FACTU_NUMERO_GED_DONNEES_XML" when p.Length == 0 && jour < new DateTime(2026, 3, 9) => "RIG v2 range le XML des factures depuis le 09/03/2026",
            "FACTU_DESIGNATION_FACTURATION" when sansCivilite && p == "PM " + q => "la civilite du client a ete videe depuis",
            "FACTU_DATE_DEMANDE_TPG" when q.Length == 0 && DateTime.TryParse(p, CultureInfo.InvariantCulture, out var tpg) && tpg.Date > jour => "demande de taxe faite apres la validation",
            "ARTUT_LIBELLE" when libelles.Contains(p) => "libelle de l'article change avec sa version",
            "ARTUT_NUMERO_FACTURE" when q.Length == 0 && factureeAilleurs => "article tarife ici, facture par une autre demande",
            "DMND_FACTURE" when factureeApres => "facturee un autre jour, sans article de cette demande",
            "DMND_NOM" when nomsDepuis.Contains(q, StringComparer.OrdinalIgnoreCase) => "une partie de l'affaire a change de nom depuis",
            "DMND_LES_NUMEROS" or "DMND_NUM_INDICATIF" when SansPc(p, q) => "procedure ouverte apres la demande",
            _ => null,
        };
        return new FinDesExcuses();
    }
}
