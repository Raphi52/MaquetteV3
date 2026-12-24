using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using RigV3.Base;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Repetition;

/// <summary>
/// REJOUER DE VRAIES IMPRESSIONS LEGALES (demande IMPLEG de RIG v2, celle du processus : une audience) DANS LA V3 et comparer (lot 25 du plan-9ec7f16d, 24/12/2026),
/// comme RejouerPublicites : la reference est la copie de RIG v2 du jeu a soi (demandes-a-soi --judiciaires). Les decisions que la demande a imprimees redeviennent
/// « Révisé à rendre » dans la base V3, puis « Imprimer la sélection » part par la route du serveur, toutes ensemble. Compares : la demande du processus, celles des
/// instances et leur sequenceur, l'etat des decisions, et toutes les editions (lettres, grosses, copies, expeditions, minutes).
/// </summary>
internal static partial class RejouerFormalite
{
    internal static async Task<int> ImpressionLegaleAsync(int idDemande, string adresse, string fichier, TextWriter sortie)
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

        var d = (await LireAsync(v2, "SELECT * FROM dbo.DEMANDE WHERE DMND_ID_DMND = @d AND DMND_CODE_PROSS = 'IMPLEG' AND DMND_ETAT_DEMANDE = 'V' AND DMND_NUM_INDICATIF IS NULL", ("@d", idDemande))).SingleOrDefault();
        if (d is null) { sortie.WriteLine($"Refuse : {idDemande} n'est pas la demande validee d'une impression legale (IMPLEG sans numero de role) de la copie."); return 2; }
        var jour = Convert.ToDateTime(d["DMND_DATE_VALIDATION"], CultureInfo.InvariantCulture).Date;
        var nees = await LireAsync(v2, "SELECT * FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMND = @d AND DMNED_DATE_CREATION < DATEADD(day, 1, @j) ORDER BY DMNED_ID_DMNED", ("@d", idDemande), ("@j", d["DMND_DATE_VALIDATION"]));
        var decisions = nees.Where(e => T(e, "DMNED_CODE_ENTITE_SOURCE") == "DECISION_JUD").Select(e => T(e, "DMNED_VALEUR_ID_SOURCE")).Distinct().Select(i => int.Parse(i, CultureInfo.InvariantCulture)).ToArray();
        if (decisions.Length == 0) { sortie.WriteLine($"{idDemande} : aucune edition d'une decision dans la copie."); return 2; }
        var liste = string.Join(",", decisions);
        var instances = await LireAsync(v2, $"""
            SELECT x.* FROM dbo.DEMANDE AS x WHERE x.DMND_CODE_PROSS = 'IMPLEG' AND x.DMND_ID_UTLST = @u AND x.DMND_DATE_CREATION BETWEEN @c AND DATEADD(second, 5, @v)
              AND x.DMND_NUM_INDICATIF IN (SELECT i.INSTN_NUM_ROLE FROM dbo.INSTANCE AS i JOIN dbo.DECISION_JUDICIAIRE AS j ON j.DCJDC_ID_INSTN = i.INSTN_ID_INSTN WHERE j.DCJDC_ID_DCJDC IN ({liste}))
            ORDER BY x.DMND_NUM_INDICATIF
            """, ("@u", d["DMND_ID_UTLST"]), ("@c", d["DMND_DATE_CREATION"]), ("@v", d["DMND_DATE_VALIDATION"]));

        await ExecuterSqlAsync(v3, $"UPDATE v2.DECISION_JUDICIAIRE SET DCJDC_ETAT_REDACTION = '3', DCJDC_ETAT_DIFFUSION = '3', DCJDC_ETAT_STABILITE = '1' WHERE DCJDC_ID_DCJDC IN ({liste})");
        // Le numero d'expertise que la demande a attribue (cite a la suite du role de l'instance) se retire : la V3 l'attribue a son tour.
        foreach (var i in instances.Where(i => T(i, "DMND_LES_NUMEROS").Contains(' ')))
            await ExecuterSqlAsync(v3, $"UPDATE v2.MESURE SET MSINS_NUM_MESURE = NULL WHERE MSINS_ID_DCJDC IN (SELECT j.DCJDC_ID_DCJDC FROM v2.DECISION_JUDICIAIRE AS j JOIN v2.INSTANCE AS n ON n.INSTN_ID_INSTN = j.DCJDC_ID_INSTN WHERE n.INSTN_NUM_ROLE = @r AND j.DCJDC_ID_DCJDC IN ({liste}))",
                ("@r", i["DMND_NUM_INDICATIF"]));
        var borne = (await LireAsync(v3, "SELECT (SELECT ISNULL(MAX(DMND_ID_DMND), 0) FROM v2.DEMANDE) AS d")).Single()["d"];

        using var http = new HttpClient { BaseAddress = new Uri(adresse), Timeout = TimeSpan.FromMinutes(5) };
        http.DefaultRequestHeaders.Add("X-RigV3-Compte", J("compte"));
        var reponse = await http.PostAsJsonAsync(RoutesEcransGeneres.GestesPour(J("greffe"), "PROC_IMPLEG"),
            new GesteEcran(TypeGeste.Decider, [.. decisions.Select(i => i.ToString(CultureInfo.InvariantCulture))], new Dictionary<string, string>()) { Nom = "Imprimer la sélection" }, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        sortie.WriteLine($"IMPLEG {idDemande} ({T(d, "DMND_NOM")}, {decisions.Length} décision(s)) : {(int)reponse.StatusCode}");
        var texte = await reponse.Content.ReadAsStringAsync();
        sortie.WriteLine("  " + (texte.Length > 600 ? texte[..600] + "…" : texte));
        var neuves = await LireAsync(v3, "SELECT * FROM v2.DEMANDE WHERE DMND_ID_DMND > @n AND DMND_CODE_PROSS = 'IMPLEG' ORDER BY DMND_NUM_INDICATIF, DMND_ID_DMND", ("@n", borne));
        var processus = neuves.Where(n => n["DMND_NUM_INDICATIF"] is null).ToList();
        if (!reponse.IsSuccessStatusCode || processus.Count == 0) { sortie.WriteLine("  REFUSEE par la V3 : rien a comparer."); return 1; }

        // Une demande de RIG v2 est une audience ; les decisions imprimees ensemble y sont donc toutes : une seule demande du processus en V3.
        var ecarts = await ComparerLignesAsync(v2, v3, jour, "DEMANDE", [d], processus, sortie);
        var filles = neuves.Where(n => n["DMND_NUM_INDICATIF"] is not null).ToList();
        ecarts += await ComparerLignesAsync(v2, v3, jour, "DEMANDE (instance)", instances, filles, sortie);
        static string Ids(List<Dictionary<string, object?>> l) => l.Count == 0 ? "0" : string.Join(",", l.Select(x => x["DMND_ID_DMND"]));
        ecarts += await ComparerLignesAsync(v2, v3, jour, "DOSSIER_DEMANDE",
            await LireAsync(v2, $"SELECT DSSDM_CODE_SEQUENCEUR, DSSDM_VALEUR_SEQUENCEUR FROM dbo.DOSSIER_DEMANDE WHERE DSSDM_ID_DMND IN ({idDemande},{Ids(instances)}) ORDER BY 1, 2"),
            await LireAsync(v3, $"SELECT DSSDM_CODE_SEQUENCEUR, DSSDM_VALEUR_SEQUENCEUR FROM v2.DOSSIER_DEMANDE WHERE DSSDM_ID_DMND IN ({Ids(neuves)}) ORDER BY 1, 2"), sortie);
        // RIG v2 rend chaque decision « avant signature » (UpdateEtats, DocumentREDA.cs:428-470) ; son etat d'aujourd'hui dans la copie est celui d'apres la signature.
        var restees = await LireAsync(v3, $"SELECT DCJDC_ID_DCJDC FROM v2.DECISION_JUDICIAIRE WHERE DCJDC_ID_DCJDC IN ({liste}) AND NOT (DCJDC_ETAT_REDACTION = '4' AND DCJDC_ETAT_DIFFUSION = '2' AND DCJDC_ETAT_STABILITE = '2')");
        if (restees.Count > 0) { ecarts++; sortie.WriteLine($"  ECART DECISION_JUDICIAIRE : {restees.Count} decision(s) non rendue(s) avant signature"); }

        // Les editions, decision par decision : deux decisions d'une audience ecrivent parfois au meme avocat.
        var produites = await LireAsync(v3, $"SELECT * FROM v2.DEMANDE_EDITION WHERE DMNED_ID_DMND IN ({Ids(processus)}) ORDER BY DMNED_ID_DMNED");
        var enPlus = 0;
        foreach (var dj in decisions)
        {
            string De(Dictionary<string, object?> e) => T(e, "DMNED_VALEUR_ID_SOURCE");
            var cote = produites.Where(e => De(e) == dj.ToString(CultureInfo.InvariantCulture)).ToList();
            ecarts += await ComparerEditionsLegalesAsync(v2, v3, DateTime.MinValue, [.. nees.Where(e => De(e) == dj.ToString(CultureInfo.InvariantCulture))], cote, sortie);
            enPlus += cote.Count;
        }
        sortie.WriteLine($"  IMPLEG {idDemande} : {ecarts} ecart(s) sur {nees.Count} edition(s), {enPlus} edition(s) de plus en V3");
        return ecarts == 0 && enPlus == 0 ? 0 : 4;
    }
}
