using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using RigV3.Base;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Repetition;

/// <summary>
/// REJOUER DE VRAIES PUBLICITÉS EN ATTENTE (demande EPENATTENTE de RIG v2) DANS LA V3 et comparer (lot 21 du plan-9ec7f16d, 23/12/2026), comme RejouerAudience : la
/// référence est la copie de RIG v2 du jeu à soi ; la publicité redevient « non traitée » et sa décision « Révisé à rendre » dans la base V3, puis « Traiter les publicités »
/// part par la route du serveur. Comparés : la demande, ses dossiers, l'événement de l'instance et celui de la procédure, et toutes les éditions, légales comprises.
/// </summary>
internal static partial class RejouerFormalite
{
    internal static async Task<int> PublicitesAsync(int idDemande, string adresse, string fichier, TextWriter sortie)
    {
        var jeu = JsonDocument.Parse(File.ReadAllText(fichier)).RootElement;
        string J(string nom) => jeu.GetProperty(nom).GetString()!;
        var chaine = new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs());
        if (!BaseJetable.EstServeurLocal(chaine.ConnectionString) || chaine.DataSource != J("serveur")
            || Path.GetFullPath(fichier).Equals(Path.GetFullPath(PreparationDonneesDev.FichierParDefaut), StringComparison.OrdinalIgnoreCase))
        {
            sortie.WriteLine("Refuse : --fichier doit nommer un jeu de dev A SOI, sur le SQL Server que RIGV3_SQL vise.");
            return 2;
        }
        chaine.InitialCatalog = J("copie");
        await using var v2 = new SqlConnection(chaine.ConnectionString);
        await v2.OpenAsync();
        chaine.InitialCatalog = J("baseV3");
        await using var v3 = new SqlConnection(chaine.ConnectionString);
        await v3.OpenAsync();

        var d = (await LireAsync(v2, "SELECT * FROM dbo.DEMANDE WHERE DMND_ID_DMND = @d AND DMND_CODE_PROSS = 'EPENATTENTE' AND DMND_ETAT_DEMANDE = 'V'", ("@d", idDemande))).SingleOrDefault();
        if (d is null) { sortie.WriteLine($"Refuse : {idDemande} n'est pas une demande EPENATTENTE validee de la copie."); return 2; }
        var jour = Convert.ToDateTime(d["DMND_DATE_VALIDATION"], CultureInfo.InvariantCulture).Date;
        var publicites = await LireAsync(v2, """
            SELECT p.*, a.APPAF_ID_INSTN, i.INSTN_NUM_ROLE,
                   (SELECT TOP (1) dj.DCJDC_ID_DCJDC FROM dbo.DECISION_JUDICIAIRE AS dj WHERE dj.DCJDC_ID_INSTN = a.APPAF_ID_INSTN AND dj.DCJDC_ID_APPAF_PRONONCER = p.EVNPA_ID_APPAF_PRONONCER) AS Decision
            FROM dbo.EVENEMENT_PROCEDURE_EN_ATTENTE AS p JOIN dbo.APPEL_AFFAIRE AS a ON a.APPAF_ID_APPAF = p.EVNPA_ID_APPAF_DELIBERER JOIN dbo.INSTANCE AS i ON i.INSTN_ID_INSTN = a.APPAF_ID_INSTN
            WHERE i.INSTN_NUM_ROLE = @r AND p.EVNPA_DATE_TRAITEMENT BETWEEN DATEADD(minute, -30, @v) AND @v ORDER BY p.EVNPA_ID_EVNPA
            """, ("@r", T(d, "DMND_NUM_INDICATIF")), ("@v", d["DMND_DATE_VALIDATION"]));
        if (publicites.Count == 0) { sortie.WriteLine($"{idDemande} : aucune publicite traitee par elle dans la copie."); return 2; }
        var evenements = publicites.SelectMany(p => new[] { p["EVNPA_ID_EVNPR_INST"], p["EVNPA_ID_EVNPR_PC"] }).Where(e => e is int).Select(e => (int)e!).ToList();
        foreach (var p in publicites)
            await ExecuterSqlAsync(v3, """
                UPDATE v2.EVENEMENT_PROCEDURE_EN_ATTENTE SET EVNPA_DATE_TRAITEMENT = NULL, EVNPA_ID_UTLST_TRAITEMENT = NULL, EVNPA_ID_EVNPR_INST = NULL, EVNPA_ID_EVNPR_PC = NULL WHERE EVNPA_ID_EVNPA = @p;
                UPDATE v2.DECISION_JUDICIAIRE SET DCJDC_ETAT_REDACTION = '3' WHERE DCJDC_ID_DCJDC = @dj;
                """, ("@p", p["EVNPA_ID_EVNPA"]), ("@dj", p["Decision"]));
        var borne = (await LireAsync(v3, "SELECT (SELECT ISNULL(MAX(DMND_ID_DMND), 0) FROM v2.DEMANDE) AS d")).Single()["d"];

        using var http = new HttpClient { BaseAddress = new Uri(adresse), Timeout = TimeSpan.FromMinutes(3) };
        http.DefaultRequestHeaders.Add("X-RigV3-Compte", J("compte"));
        var ids = publicites.Select(p => T(p, "EVNPA_ID_EVNPA")).ToArray();
        var reponse = await http.PostAsJsonAsync(RoutesEcransGeneres.GestesPour(J("greffe"), "PROC_EPENATTENTE"),
            new GesteEcran(TypeGeste.Agir, ids, new Dictionary<string, string>()) { Nom = "Traiter les publicités" }, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        sortie.WriteLine($"EPENATTENTE {idDemande} (rôle {T(d, "DMND_NUM_INDICATIF")}, {string.Join(", ", publicites.Select(p => T(p, "EVNPA_CODE_EVE_PRO")))}) : {(int)reponse.StatusCode}");
        sortie.WriteLine("  " + await reponse.Content.ReadAsStringAsync());
        var neuve = (await LireAsync(v3, "SELECT TOP (1) * FROM v2.DEMANDE WHERE DMND_ID_DMND > @n AND DMND_CODE_PROSS = 'EPENATTENTE' ORDER BY DMND_ID_DMND", ("@n", borne))).SingleOrDefault();
        if (!reponse.IsSuccessStatusCode || neuve is null) { sortie.WriteLine("  REFUSEE par la V3 : rien a comparer."); return 1; }

        var ecarts = await ComparerLignesAsync(v2, v3, jour, "DEMANDE", [d], [neuve], sortie);
        // Evenements et editions portent la date de l'AUDIENCE, la meme des deux cotes : rien n'y est « du jour ».
        jour = DateTime.MinValue;
        ecarts += await ComparerLignesAsync(v2, v3, jour, "DOSSIER_DEMANDE", await LireAsync(v2, "SELECT DSSDM_CODE_SEQUENCEUR FROM dbo.DOSSIER_DEMANDE WHERE DSSDM_ID_DMND = @d ORDER BY 1", ("@d", idDemande)),
            await LireAsync(v3, "SELECT DSSDM_CODE_SEQUENCEUR FROM v2.DOSSIER_DEMANDE WHERE DSSDM_ID_DMND = @d ORDER BY 1", ("@d", neuve["DMND_ID_DMND"])), sortie);
        var faits = (await LireAsync(v3, $"SELECT EVNPA_ID_EVNPR_INST AS i, EVNPA_ID_EVNPR_PC AS p FROM v2.EVENEMENT_PROCEDURE_EN_ATTENTE WHERE EVNPA_ID_EVNPA IN ({string.Join(",", ids)}) ORDER BY EVNPA_ID_EVNPA"))
            .SelectMany(e => new[] { e["i"], e["p"] }).Where(e => e is int).Select(e => (int)e!).ToList();
        if (evenements.Count > 0 && faits.Count > 0)
            ecarts += await ComparerLignesAsync(v2, v3, jour, "EVENEMENT_PROCEDURE", await LireAsync(v2, $"SELECT * FROM dbo.EVENEMENT_PROCEDURE WHERE EVNPR_ID_EVNPR IN ({string.Join(",", evenements)}) ORDER BY EVNPR_ID_EVNPR", retirer: ApresIntegration),
                await LireAsync(v3, $"SELECT * FROM v2.EVENEMENT_PROCEDURE WHERE EVNPR_ID_EVNPR IN ({string.Join(",", faits)}) ORDER BY EVNPR_ID_EVNPR"), sortie);

        var nees = await LireAsync(v2, "SELECT * FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMND = @d AND DMNED_DATE_CREATION < DATEADD(day, 1, @j) ORDER BY DMNED_ID_DMNED", ("@d", idDemande), ("@j", d["DMND_DATE_VALIDATION"]));
        var produites = await LireAsync(v3, "SELECT * FROM v2.DEMANDE_EDITION WHERE DMNED_ID_DMND = @d ORDER BY DMNED_ID_DMNED", ("@d", neuve["DMND_ID_DMND"]));
        ecarts += await ComparerEditionsLegalesAsync(v2, v3, jour, nees, produites, sortie);
        sortie.WriteLine($"  EPENATTENTE {idDemande} : {ecarts} ecart(s), {produites.Count} edition(s) de plus en V3");
        return ecarts == 0 ? 0 : 4;
    }

    /// <summary>Les editions d'une impression legale (EPENATTENTE, IMPLEG), une a une ; retire de <paramref name="produites"/> celles qui ont leur paire, rend le nombre d'ecarts.</summary>
    private static async Task<int> ComparerEditionsLegalesAsync(SqlConnection v2, SqlConnection v3, DateTime jour, List<Dictionary<string, object?>> nees, List<Dictionary<string, object?>> produites, TextWriter sortie)
    {
        var ecarts = 0;
        // Les editions, une a une : la meme designation des deux cotes (type, libelle, destinataire).
        static string Cle(Dictionary<string, object?> e) => $"{T(e, "DMNED_LIBELLE_DOCUMENT")}|{T(e, "DMNED_CODE_ENTITE_DESTINATAIRE")}|{T(e, "DMNED_DESIGNATION_DESTINATAIRE")}";
        foreach (var nee in nees)
        {
            var paire = produites.FirstOrDefault(p => Cle(p).Equals(Cle(nee), StringComparison.OrdinalIgnoreCase));
            if (paire is null) { ecarts++; sortie.WriteLine($"  ECART DEMANDE_EDITION : « {Cle(nee)} » absente de la V3"); continue; }
            produites.Remove(paire);
            // Une edition que l'agent a decochee, ou que l'envoi au coffre a deja consommee, perd sa source, son mode et sa marque de coffre (DemandeEdition.cs:3931-3936).
            // Le lot d'impression est celui de l'agent (« LRAR_<agent> », LOT) : pas le meme agent ici.
            if (T(nee, "DMNED_LOT").StartsWith("LRAR_", StringComparison.Ordinal)) nee.Remove("DMNED_LOT");
            if (!Vrai(nee["DMNED_IMPRESSION"]))
            {
                nee.Remove("DMNED_TYPE_PAPIER");
                foreach (var c in new[] { "DMNED_ENVOI_AU_COFFRE", "DMNED_MODE_ENVOI" }) nee.Remove(c);
                if (T(nee, "DMNED_CODE_ENTITE_SOURCE").Length == 0) foreach (var c in new[] { "DMNED_CODE_ENTITE_SOURCE", "DMNED_PARAMETRE_GENERATION" }) nee.Remove(c);
                if (T(nee, "DMNED_NOM_COFFRE_FORT").Length == 0 && Vrai(paire["DMNED_IMPRESSION"]))
                {
                    sortie.WriteLine($"  DEMANDE_EDITION : « {Cle(nee)} », décochée par l'agent de RIG v2");
                    nee.Remove("DMNED_IMPRESSION");
                    nee.Remove("DMNED_NOMBRE_EXEMPLAIRE");
                }
            }
            // « CLE » : le rang de la liste des destinataires dans le cache du tableau des editions de RIG v2, sans objet ici.
            nee["DMNED_PARAMETRE_GENERATION"] = nee.TryGetValue("DMNED_PARAMETRE_GENERATION", out var pg) ? CleCache.Replace(pg as string ?? "", "") : paire["DMNED_PARAMETRE_GENERATION"];
            ecarts += await ComparerLignesAsync(v2, v3, jour, "DEMANDE_EDITION", [nee], [paire], TextWriter.Null) is var n && n > 0
                ? await ComparerLignesAsync(v2, v3, jour, $"DEMANDE_EDITION", [nee], [paire], new PrefixeSortie(sortie, Cle(nee))) : 0;
        }
        foreach (var p in produites) sortie.WriteLine($"  DEMANDE_EDITION : « {Cle(p)} » en V3 seulement (retirée par l'agent de RIG v2 ?)");
        sortie.WriteLine($"  DEMANDE_EDITION : {nees.Count} edition(s) d'origine comparee(s)");
        return ecarts;
    }

    /// <summary>Ce que l'integration des mentions pose APRES le geste (Edi\DLL\EdiMetier\EdiMofRofPc\MofRofIntegrationMetier.cs) : le numero de la mention d'office.</summary>
    private static readonly string[] ApresIntegration = ["EVNPR_MOF_ENREGISTRE", "EVNPR_NUM_CHRONO_MOF"];

    private static async Task<List<Dictionary<string, object?>>> LireAsync(SqlConnection cn, string sql, string[] retirer)
    {
        var lignes = await LireAsync(cn, sql);
        foreach (var l in lignes) foreach (var c in retirer) l.Remove(c);
        return lignes;
    }

    /// <summary>La sortie des ecarts d'une edition, precedee de sa designation.</summary>
    private sealed class PrefixeSortie(TextWriter sortie, string quoi) : StringWriter
    {
        public override void WriteLine(string? value) => sortie.WriteLine(value?.Contains("ECART", StringComparison.Ordinal) == true ? $"{value}  [{quoi}]" : value);
    }

    private static readonly System.Text.RegularExpressions.Regex CleCache = new(" CLE=\"[^\"]*\"");
}
