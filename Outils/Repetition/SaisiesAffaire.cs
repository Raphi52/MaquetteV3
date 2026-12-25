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
        var gardes = (await DestinatairesAsync(v2, d, "EVT_PROC", evenement["EVNPR_NUMERO_SOURCE"])).Split('\n').ToList();
        if (T(evenement, "EVNPR_CODE_EVE_PRO") == "PROVPC") gardes.AddRange(await ProvisionAsync(v2, d));
        if (evenement["EVNPR_ID_INSTN"] is null) foreach (var source in new[] { "BODACC", "PUBLICITE", "CASIER" }) gardes.AddRange((await DestinatairesAsync(v2, d, source)).Split('\n'));
        return gardes.Where(g => g.Length > 0).Distinct().ToList() is { Count: > 0 } tous ? string.Join("\n", tous) : "Aucun";
    }

    /// <summary>Les evenements que la demande a enregistres, dans l'ordre ou ils sont nes : ceux que nomment ses liens (2V, 2D, 2C, 2U) et ses editions ; et la demande de provision (PROVPC), dont l'edition ne
    /// nomme que la procedure. Lus dans RIG_DEV : la copie du jeu n'a que ceux des liens.</summary>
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
            UNION SELECT MAX(EVNPR_ID_EVNPR) FROM dbo.EVENEMENT_PROCEDURE WHERE EVNPR_ID_PRCLL = @p AND EVNPR_CODE_EVE_PRO = 'PROVPC' AND EVNPR_SURVENU = 1 AND ABS(DATEDIFF(day, EVNPR_DATE, @j)) <= 3
                  AND EXISTS (SELECT 1 FROM #e WHERE m = '3801_DEM_PROVISIONPC');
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
            var gardes = (await DestinatairesAsync(rigDev, d, "EVT_PROC", e["EVNPR_NUMERO_SOURCE"])).Split('\n').ToList();
            if (!deLInstance)
                foreach (var (table, cle, numero, source) in new[] { ("BODACC", "BDCCR_ID_EVNPR", "BDCCR_NUMERO_SOURCE", "BODACC"), ("PUBLICITE", "PBLCT_ID_EVNPR", "PBLCT_NUMERO_SOURCE", "PUBLICITE") })
                    foreach (var a in await LireAsync(rigDev, $"SELECT {numero} AS n FROM dbo.{table} WHERE {cle} = @e", ("@e", e["EVNPR_ID_EVNPR"]))) gardes.AddRange((await DestinatairesAsync(rigDev, d, source, a["n"])).Split('\n'));
            if (T(e, "EVNPR_CODE_EVE_PRO") == "PROVPC") gardes.AddRange(await ProvisionAsync(rigDev, d));
            gardes = [.. gardes.Where(g => g.Length > 0).Distinct()];
            var date = DateTime.Today + (Convert.ToDateTime(e["EVNPR_DATE"], CultureInfo.InvariantCulture).Date - jour);
            // La categorie, quand le code n'en impose pas.
            var categorie = await DepotDeAsync(e["EVNPR_ID_EVNPR"]) is { } depot && !(await LireAsync(rigDev, $"SELECT {(deLInstance ? "R_CODEEVEPRO_CATEGORIE_DEPOT_INS" : "R_CODEEVEPRO_CATEGORIE_DEPOT")} AS c FROM dbo.CODE_EVE_PRO WHERE R_CODEEVEPRO_VALEUR = @c", ("@c", e["EVNPR_CODE_EVE_PRO"]))).Any(c => T(c, "c").Length > 0)
                ? " " + T(depot, "DPTPC_CATEGORIE_DEPOT") : "";
            lignes.Add($"{T(e, "EVNPR_CODE_EVE_PRO")} {date:dd/MM/yyyy}{categorie} ; {(gardes.Count == 0 ? "Aucun" : string.Join(" ; ", gardes))}");
        }
        return string.Join("\n", lignes);
    }

    private static async Task<IEnumerable<string>> ProvisionAsync(SqlConnection v2, Dictionary<string, object?> d)
        => (await LireAsync(v2, "SELECT ISNULL(DMNED_CODE_ENTITE_DESTINATAIRE, '') AS c, ISNULL(DMNED_VALEUR_ID_DESTINATAIRE, '') AS v FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMND = @d AND DMNED_CODE_MAQUETTE = '3801_DEM_PROVISIONPC' ORDER BY DMNED_ID_DMNED",
            ("@d", d["DMND_ID_DMND"]))).Select(Destinataire);

    /// <summary>L'evenement de RIG v2 quitte son affaire dans la V3 (rattache a une autre) : la V3 va l'ecrire a son tour.</summary>
    private static Task MettreDeCoteAsync(SqlConnection v3, Dictionary<string, object?> e)
    {
        var (colonne, table, cle) = e["EVNPR_ID_INSTN"] is not null ? ("EVNPR_ID_INSTN", "INSTANCE", "INSTN_ID_INSTN") : e["EVNPR_ID_PRCLL"] is not null ? ("EVNPR_ID_PRCLL", "PROCEDURE_COLLECTIVE", "PRCLL_ID_PRCLL")
            : ("EVNPR_ID_PREVE", "PREVENTION", "PREVE_ID_PREVE");
        return ExecuterSqlAsync(v3, $"UPDATE v2.EVENEMENT_PROCEDURE SET {colonne} = (SELECT TOP (1) {cle} FROM v2.{table} WHERE {cle} <> @i ORDER BY {cle}) WHERE EVNPR_ID_EVNPR = @e", ("@i", e[colonne]), ("@e", e["EVNPR_ID_EVNPR"]));
    }

    /// <summary>
    /// L'AVANT de deux reglages et des mandataires que RIG_DEV a perdus depuis, dit a chaque fois :
    ///   - OPNPAIDCA et OPRETDCA, types de decision de POP5 jusqu'au 13/01/2026 et au 22/05/2025 (derniere decision de RIG_DEV), sortis de CODE_AFFAIRE depuis ;
    ///   - un mandataire dont la mission a pris fin apres la demande ;
    ///   - le mandataire judiciaire (MDJ) devenu liquidateur quand la procedure a ete convertie : la demande ecrit encore au « MDJ ».
    /// </summary>
    private static async Task RemettreAvantAsync(SqlConnection v2, SqlConnection v3, Dictionary<string, object?> d, string typeDecision, object? pc, TextWriter sortie)
    {
        if (typeDecision is "OPNPAIDCA" or "OPRETDCA")
        {
            await ExecuterSqlAsync(v3, "UPDATE v2.CODE_AFFAIRE SET R_CODEAFFAIR_TYPE_DECISION_OUI = R_CODEAFFAIR_TYPE_DECISION_OUI + ';' + @t WHERE R_CODEAFFAIR_VALEUR = 'POP5' AND ';' + R_CODEAFFAIR_TYPE_DECISION_OUI + ';' NOT LIKE '%;' + @t + ';%'", ("@t", typeDecision));
            sortie.WriteLine($"  avant : {typeDecision} remis parmi les types de decision de POP5");
        }
        if (pc is null) return;
        foreach (var m in await LireAsync(v2, "SELECT DISTINCT DMNED_CODE_ENTITE_DESTINATAIRE AS c, TRY_CONVERT(int, DMNED_VALEUR_ID_DESTINATAIRE) AS m FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMND = @d AND TRY_CONVERT(int, DMNED_VALEUR_ID_DESTINATAIRE) IS NOT NULL AND DMNED_CODE_ENTITE_DESTINATAIRE IS NOT NULL", ("@d", d["DMND_ID_DMND"])))
            if ((await LireAsync(v3, "SELECT 1 AS n FROM v2.GERER_PC WHERE GRRPC_ID_PRCLL = @p AND GRRPC_ID_MNDPC = @m AND GRRPC_FONCTION_PC = @c AND GRRPC_FIN_MISSION = 1 AND (GRRPC_DATE_FIN IS NULL OR GRRPC_DATE_FIN > @j)",
                    ("@p", pc), ("@m", m["m"]), ("@c", m["c"]), ("@j", Convert.ToDateTime(d["DMND_DATE_VALIDATION"], CultureInfo.InvariantCulture).Date))).Count > 0)
            {
                await ExecuterSqlAsync(v3, "UPDATE v2.GERER_PC SET GRRPC_FIN_MISSION = 0, GRRPC_DATE_FIN = NULL WHERE GRRPC_ID_PRCLL = @p AND GRRPC_ID_MNDPC = @m AND GRRPC_FONCTION_PC = @c", ("@p", pc), ("@m", m["m"]), ("@c", m["c"]));
                sortie.WriteLine($"  avant : le mandataire {m["m"]} est encore {T(m, "c")}, sa mission a pris fin depuis");
            }
        foreach (var m in await LireAsync(v2, "SELECT DISTINCT TRY_CONVERT(int, DMNED_VALEUR_ID_DESTINATAIRE) AS m FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMND = @d AND DMNED_CODE_ENTITE_DESTINATAIRE = 'MDJ' AND TRY_CONVERT(int, DMNED_VALEUR_ID_DESTINATAIRE) IS NOT NULL", ("@d", d["DMND_ID_DMND"])))
            if ((await LireAsync(v3, """
                    SELECT 1 AS n FROM v2.GERER_PC AS g WHERE g.GRRPC_ID_PRCLL = @p AND g.GRRPC_ID_MNDPC = @m AND g.GRRPC_FONCTION_PC = 'LIQ'
                      AND NOT EXISTS (SELECT 1 FROM v2.GERER_PC AS x WHERE x.GRRPC_ID_PRCLL = @p AND x.GRRPC_ID_MNDPC = @m AND x.GRRPC_FONCTION_PC = 'MDJ')
                    """, ("@p", pc), ("@m", m["m"]))).Count > 0)
            {
                await ExecuterSqlAsync(v3, "UPDATE v2.GERER_PC SET GRRPC_FONCTION_PC = 'MDJ' WHERE GRRPC_ID_PRCLL = @p AND GRRPC_ID_MNDPC = @m AND GRRPC_FONCTION_PC = 'LIQ'", ("@p", pc), ("@m", m["m"]));
                sortie.WriteLine($"  avant : le mandataire {m["m"]} redevient MDJ, la procedure a ete convertie depuis");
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
            if (composes.Count == 0) continue;
            var actuelle = (await LireAsync(v3, """
                SELECT f.ARTCL_CODE_ARTICLE_RIG AS c, ISNULL(x.X_ARTCP_QUANTITE, 1) AS q FROM v2.ARTICLE_COMPOSITION AS x JOIN v2.ARTICLE AS t ON t.ARTCL_ID_ARTCL = x.X_ARTCP_ID_ARTCL_PERE
                JOIN v2.ARTICLE AS f ON f.ARTCL_ID_ARTCL = x.X_ARTCP_ID_ARTCL_FILS WHERE t.ARTCL_CODE_ARTICLE_RIG = @c
                """, ("@c", T(a, "ARTUT_CODE_ARTICLE")))).Select(x => (Code: T(x, "c"), Quantite: T(x, "q"))).ToList();
            var corrections = composes.Where(x => !actuelle.Contains((T(x, "ARTUT_CODE_ARTICLE"), T(x, "ARTUT_QUANTITE")))).Select(x => $"= {CodeDuJour(T(x, "ARTUT_CODE_ARTICLE"))} x {T(x, "ARTUT_QUANTITE")}")
                .Concat(actuelle.Where(x => composes.All(y => T(y, "ARTUT_CODE_ARTICLE") != x.Code)).Select(x => $"= {CodeDuJour(x.Code)} x 0")).ToList();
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
    private static async Task<string> CourriersAsync(SqlConnection v2, Dictionary<string, object?> d, string source, string autre = "")
        => string.Join("\n", (await LireAsync(v2, """
            SELECT m.COUJU_CODE AS k, CASE WHEN m.COUJU_WITH_DEST = 0 THEN '' WHEN e.DMNED_CODE_ENTITE_DESTINATAIRE IS NULL THEN 'DI' ELSE CONCAT(e.DMNED_CODE_ENTITE_DESTINATAIRE, '/', e.DMNED_VALEUR_ID_DESTINATAIRE) END AS q
            FROM dbo.DEMANDE_EDITION AS e CROSS APPLY (SELECT TOP (1) c.COUJU_CODE, c.COUJU_WITH_DEST FROM dbo.COURRIER_JUDICIAIRE AS c JOIN dbo.PARAMETRE_EDITION AS p ON p.PRMED_CODE = c.COUJU_CODE_PRMED
                WHERE c.COUJU_ACTIF = 1 AND CONVERT(varchar(max), p.PRMED_LISTE) LIKE '%CODE_MAQUETTE="' + e.DMNED_CODE_MAQUETTE + '"%' ORDER BY c.COUJU_ID_COUJU) AS m
            WHERE e.DMNED_ID_DMND = @d AND e.DMNED_CODE_ENTITE_SOURCE IN (@s, @a) AND e.DMNED_CODE_MAQUETTE NOT LIKE 'FACT[_]%' AND e.DMNED_CODE_MAQUETTE <> '3801_DEM_PROVISIONPC' ORDER BY e.DMNED_ID_DMNED
            """, ("@d", d["DMND_ID_DMND"]), ("@s", source), ("@a", autre))).Select(x => T(x, "q").Length == 0 ? T(x, "k") : $"{T(x, "k")} ; {T(x, "q")}").Distinct());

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
    private static async Task<IDisposable> ExcuserAffaireAsync(SqlConnection v2, SqlConnection v3, Dictionary<string, object?> d, DateTime jour, int? instance = null)
    {
        await using var source = new SqlConnection(Source);
        await source.OpenAsync();
        var nomsDepuis = instance is null ? [] : (await LireAsync(source, """
            SELECT DISTINCT x.DMND_NOM AS n FROM dbo.DOSSIER_DEMANDE AS l JOIN dbo.DEMANDE AS x ON x.DMND_ID_DMND = l.DSSDM_ID_DMND
            WHERE l.DSSDM_CODE_SEQUENCEUR = '2J' AND l.DSSDM_VALEUR_SEQUENCEUR = CONVERT(varchar(20), @i) AND x.DMND_ID_DMND > @d
            """, ("@i", instance), ("@d", d["DMND_ID_DMND"]))).Select(x => T(x, "n")).Where(n => !n.Equals(T(d, "DMND_NOM"), StringComparison.OrdinalIgnoreCase)).ToList();
        var pcDepuis = instance is not null && (await LireAsync(v2, "SELECT 1 AS n FROM dbo.INSTANCE JOIN dbo.PROCEDURE_COLLECTIVE ON PRCLL_ID_PRCLL = INSTN_ID_PRCLL WHERE INSTN_ID_INSTN = @i AND PRCLL_DATE_OUVERTURE > @j", ("@i", instance), ("@j", jour))).Count > 0;
        bool SansPc(string p, string q) => pcDepuis && System.Text.RegularExpressions.Regex.Replace(q, @" 9+RJ9+", "") == p.Trim();
        var factureeApres = (await LireAsync(v2, $"SELECT 1 AS n FROM dbo.FACTURE WHERE FACTU_NUM_DEMANDE = @n AND {FactureeApres}", ("@n", d["DMND_NUM_DEMANDE"]))).Count > 0;
        var factureeAilleurs = (await LireAsync(source, "SELECT 1 AS n FROM dbo.ARTICLE_UTILISE JOIN dbo.FACTURE ON FACTU_NUMERO_FACTURE = ARTUT_NUMERO_FACTURE WHERE ARTUT_NUM_DEMANDE = @n AND FACTU_NUM_DEMANDE <> @n", ("@n", d["DMND_NUM_DEMANDE"]))).Count > 0;
        _excuserEdition = async (colonne, nee, ecrite) =>
        {
            await using var rigDev = new SqlConnection(Source);
            await rigDev.OpenAsync();
            // GetLibelleSource (DemandeEdition.cs:3370-3395) : le n° du depot s'il est deja dans le cache de l'agent, sinon le libelle de l'entite, « Dépôt PC » (RIG_DEV : 5 484 certificats sur 5 531).
            if (colonne == "DMNED_LIBELLE_SOURCE" && T(nee, "DMNED_CODE_ENTITE_SOURCE") == "DEPOT_PC" && T(nee, "DMNED_LIBELLE_DOCUMENT").EndsWith(" - " + T(nee, colonne), StringComparison.Ordinal) && T(ecrite, colonne) == "Dépôt PC")
                return "le libelle dependait du cache de l'agent (DemandeEdition.cs:3387-3390)";
            if (colonne == "DMNED_LES_NUMEROS" && SansPc(Chiffres.Replace(T(nee, colonne), "9"), Chiffres.Replace(T(ecrite, colonne), "9"))) return "procedure ouverte apres la demande";
            if (colonne == "DMNED_LIBELLE_DOCUMENT" && T(nee, "DMNED_CODE_ENTITE_SOURCE") == "DECI_JUDICIAIRE"
                && (await LireAsync(rigDev, "SELECT DCJDC_TYPE_DECISION AS t FROM dbo.DECISION_JUDICIAIRE WHERE DCJDC_NUMERO_SOURCE = @s", ("@s", nee["DMNED_VALEUR_ID_SOURCE"]))).FirstOrDefault() is { } actuelle
                && !T(nee, colonne).Contains(T(actuelle, "t") + " ", StringComparison.Ordinal) && T(ecrite, colonne).Contains(T(actuelle, "t") + " ", StringComparison.Ordinal)) return "type de la decision change depuis";
            return await ExcuserSignatureAsync(rigDev, colonne, nee, ecrite, T(d, "DMND_CODE_PROSS"));
        };
        var sansCivilite = (await LireAsync(v3, "SELECT c.Nom AS n FROM v2.FACTURE AS f JOIN rec.Client AS c ON c.Id = f.FACTU_ID_CLIEN WHERE f.FACTU_NUM_DEMANDE = @n AND ISNULL(c.Civilite, '') = ''", ("@n", d["DMND_NUM_DEMANDE"]))).Count > 0;
        _excuserAffaire = (colonne, p, q, _) => colonne switch
        {
            "FACTU_NUMERO_GED_DONNEES_XML" when p.Length == 0 && jour < new DateTime(2026, 3, 9) => "RIG v2 range le XML des factures depuis le 09/03/2026",
            "FACTU_DESIGNATION_FACTURATION" when sansCivilite && p == "PM " + q => "la civilite du client a ete videe depuis",
            "FACTU_DATE_DEMANDE_TPG" when q.Length == 0 && DateTime.TryParse(p, CultureInfo.InvariantCulture, out var tpg) && tpg.Date > jour => "demande de taxe faite apres la validation",
            "ARTUT_NUMERO_FACTURE" when q.Length == 0 && factureeAilleurs => "article tarife ici, facture par une autre demande",
            "DMND_FACTURE" when factureeApres => "facturee un autre jour, sans article de cette demande",
            "DMND_NOM" when nomsDepuis.Contains(q, StringComparer.OrdinalIgnoreCase) => "une partie de l'affaire a change de nom depuis",
            "DMND_LES_NUMEROS" when SansPc(p, q) => "procedure ouverte apres la demande",
            _ => null,
        };
        return new FinDesExcuses();
    }
}
