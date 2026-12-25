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

    /// <summary>Le certificat du depot : ses destinataires, ou la case « Sans certificat de dépôt » quand l'agent l'avait decoche.</summary>
    private static async Task CertificatAsync(SqlConnection v2, Dictionary<string, object?> d, Dictionary<string, object?> depot, Action<string, string> saisir)
    {
        var destinataires = await DestinatairesAsync(v2, d, "DEPOT_PC", depot["DPTPC_NUMERO_SOURCE"]);
        saisir("Destinataires du certificat", destinataires);
        if (destinataires.Length == 0) saisir("Sans certificat de dépôt", "true");
    }

    /// <summary>Les destinataires que l'agent a gardes au tableau des editions pour l'evenement (« Aucun » quand il les a tous retires). RIGV3_REJEU_SANS_CHOIX=1 : ce choix n'est pas ressaisi, pour
    /// mesurer ce que la V3 propose d'elle-meme.</summary>
    private static async Task<string> GardesAsync(SqlConnection v2, Dictionary<string, object?> d, Dictionary<string, object?> evenement)
    {
        if (Environment.GetEnvironmentVariable("RIGV3_REJEU_SANS_CHOIX") == "1") return "";
        var gardes = (await DestinatairesAsync(v2, d, "EVT_PROC", evenement["EVNPR_NUMERO_SOURCE"])).Split('\n').ToList();
        foreach (var source in new[] { "BODACC", "PUBLICITE", "CASIER" }) gardes.AddRange((await DestinatairesAsync(v2, d, source)).Split('\n'));
        return gardes.Where(g => g.Length > 0).Distinct().ToList() is { Count: > 0 } tous ? string.Join("\n", tous) : "Aucun";
    }

    /// <summary>Les autres evenements de la MEME instance que la demande a enregistres (ses editions les nomment ; DOSSIER_DEMANDE n'en garde qu'un), une ligne « code date ; destinataires » chacun. Lus
    /// dans RIG_DEV : la copie du jeu n'a que l'evenement lie.</summary>
    private static async Task<string> AutresEvenementsAsync(SqlConnection v3, Dictionary<string, object?> d, Dictionary<string, object?> evenement, int instance, DateTime jour)
    {
        await using var rigDev = new SqlConnection(Source);
        await rigDev.OpenAsync();
        var lignes = new List<string>();
        foreach (var e in await LireAsync(rigDev, """
            SELECT v.EVNPR_ID_EVNPR, v.EVNPR_CODE_EVE_PRO, v.EVNPR_DATE, v.EVNPR_NUMERO_SOURCE FROM dbo.EVENEMENT_PROCEDURE AS v WHERE v.EVNPR_ID_INSTN = @i AND v.EVNPR_ID_EVNPR <> @e AND v.EVNPR_SURVENU = 1
              AND EXISTS (SELECT 1 FROM dbo.DEMANDE_EDITION AS x LEFT JOIN dbo.DEPOT_PC AS p ON x.DMNED_CODE_ENTITE_SOURCE = 'DEPOT_PC' AND p.DPTPC_NUMERO_SOURCE = x.DMNED_VALEUR_ID_SOURCE
                          WHERE x.DMNED_ID_DMND = @d AND (x.DMNED_CODE_ENTITE_SOURCE = 'EVT_PROC' AND x.DMNED_VALEUR_ID_SOURCE = v.EVNPR_NUMERO_SOURCE OR p.DPTPC_ID_EVNPR = v.EVNPR_ID_EVNPR))
            ORDER BY v.EVNPR_ID_EVNPR
            """, ("@i", instance), ("@e", evenement["EVNPR_ID_EVNPR"]), ("@d", d["DMND_ID_DMND"])))
        {
            await ExecuterSqlAsync(v3, "UPDATE v2.EVENEMENT_PROCEDURE SET EVNPR_ID_INSTN = (SELECT TOP (1) INSTN_ID_INSTN FROM v2.INSTANCE WHERE INSTN_ID_INSTN <> @i ORDER BY INSTN_ID_INSTN) WHERE EVNPR_ID_EVNPR = @e", ("@i", instance), ("@e", e["EVNPR_ID_EVNPR"]));
            var gardes = await DestinatairesAsync(rigDev, d, "EVT_PROC", e["EVNPR_NUMERO_SOURCE"]);
            var date = DateTime.Today + (Convert.ToDateTime(e["EVNPR_DATE"], CultureInfo.InvariantCulture).Date - jour);
            lignes.Add($"{T(e, "EVNPR_CODE_EVE_PRO")} {date:dd/MM/yyyy} ; {(gardes.Length == 0 ? "Aucun" : gardes.Replace("\n", " ; ", StringComparison.Ordinal))}");
        }
        return string.Join("\n", lignes);
    }

    /// <summary>
    /// L'AVANT de deux reglages et d'une fonction que RIG_DEV a perdus depuis, dit a chaque fois :
    ///   - OPNPAIDCA et OPRETDCA, types de decision de POP5 jusqu'au 13/01/2026 et au 22/05/2025 (derniere decision de RIG_DEV), sortis de CODE_AFFAIRE depuis ;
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
    private static async Task<string> CourriersAsync(SqlConnection v2, Dictionary<string, object?> d, string source)
        => string.Join("\n", (await LireAsync(v2, """
            SELECT m.COUJU_CODE AS k, CASE WHEN m.COUJU_WITH_DEST = 0 THEN '' WHEN e.DMNED_CODE_ENTITE_DESTINATAIRE IS NULL THEN 'DI' ELSE CONCAT(e.DMNED_CODE_ENTITE_DESTINATAIRE, '/', e.DMNED_VALEUR_ID_DESTINATAIRE) END AS q
            FROM dbo.DEMANDE_EDITION AS e CROSS APPLY (SELECT TOP (1) c.COUJU_CODE, c.COUJU_WITH_DEST FROM dbo.COURRIER_JUDICIAIRE AS c JOIN dbo.PARAMETRE_EDITION AS p ON p.PRMED_CODE = c.COUJU_CODE_PRMED
                WHERE c.COUJU_ACTIF = 1 AND CONVERT(varchar(max), p.PRMED_LISTE) LIKE '%CODE_MAQUETTE="' + e.DMNED_CODE_MAQUETTE + '"%' ORDER BY c.COUJU_ID_COUJU) AS m
            WHERE e.DMNED_ID_DMND = @d AND e.DMNED_CODE_ENTITE_SOURCE = @s AND e.DMNED_CODE_MAQUETTE NOT LIKE 'FACT[_]%' ORDER BY e.DMNED_ID_DMNED
            """, ("@d", d["DMND_ID_DMND"]), ("@s", source))).Select(x => T(x, "q").Length == 0 ? T(x, "k") : $"{T(x, "k")} ; {T(x, "q")}").Distinct());

    /// <summary>La facture du geste. Celle que RIG v2 a faite un AUTRE jour, sans aucun article de la demande, regroupe des articles d'autres demandes de l'affaire et prend le numero de la derniere : hors
    /// du geste (RIG_DEV, MJUD : 6635810 validee le 07/04/2025, facturee le 15/04).</summary>
    private static Table FactureDuGeste() => Meme("FACTURE", "FACTU_NUM_DEMANDE = @n", "FACTU_NUMERO_FACTURE") with { V2 = $"* FROM dbo.FACTURE WHERE FACTU_NUM_DEMANDE = @n AND NOT ({FactureeApres})" };

    private const string FactureeApres = "FACTU_DATE_CREATION >= (SELECT DATEADD(day, 1, CONVERT(date, x.DMND_DATE_VALIDATION)) FROM dbo.DEMANDE AS x WHERE x.DMND_NUM_DEMANDE = @n) AND NOT EXISTS (SELECT 1 FROM dbo.ARTICLE_UTILISE WHERE ARTUT_NUM_DEMANDE = @n)";

    private static Func<string, string, string, Dictionary<string, object?>, string?>? _excuserAffaire;

    private sealed class FinDesExcuses : IDisposable { public void Dispose() => (_excuserAffaire, _excuserEdition) = (null, null); }

    /// <summary>
    /// LES EXCUSES CALCULEES, les memes pour toutes les demandes :
    ///   - le XML de la facture en GED : RIG v2 ne le range que depuis le 09/03/2026 (lot 35, D14) ;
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
