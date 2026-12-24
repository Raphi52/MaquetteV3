using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Repetition;

/// <summary>
/// REJOUER UNE VRAIE INTEGRATION DE CREANCE (INTCREA) DANS LA V3 et comparer (lot 33 du plan-9ec7f16d, 24/12/2026).
/// L'AVANT : la creance recue du mandataire (CREANCE_TRANSITOIRE) redevient a integrer ; celle de la demande est celle du meme creancier integree au meme instant.
/// LE GESTE : « Integrer les creances selectionnees » par la route de l'ecran ; un lot de contestations se rejoue avec toutes les creances du lot.
/// COMPARES : la demande et ses dossiers ; pour une admission, la creance, son creancier et la transitoire ; pour une contestation, l'instance, ses parties, ses evenements et ses editions.
/// </summary>
internal static partial class RejouerFormalite
{
    /// <summary>Rend 0 sans ecart, 4 avec, 1 si la V3 refuse, 2 pour une demande ou un jeu inutilisable.</summary>
    internal static async Task<int> CreanceAsync(int idDemande, string adresse, string fichier, TextWriter sortie, string? source)
    {
        if (await OuvrirJeuAsync(fichier, sortie, source ?? CopieDuJeu(fichier)) is not { } jeu) return 2;
        await using var v2 = jeu.V2;
        await using var v3 = jeu.V3;
        var d = (await LireAsync(v2, "SELECT * FROM dbo.DEMANDE WHERE DMND_ID_DMND = @d AND DMND_CODE_PROSS = 'INTCREA' AND DMND_ETAT_DEMANDE = 'V'", ("@d", idDemande))).SingleOrDefault();
        if (d is null) { sortie.WriteLine($"Refuse : {idDemande} n'est pas une integration validee de la copie."); return 2; }
        var jour = Convert.ToDateTime(d["DMND_DATE_VALIDATION"], CultureInfo.InvariantCulture).Date;
        var (nom, lot) = (T(d, "DMND_NOM"), T(d, "DMND_NOM").StartsWith("Contestations de", StringComparison.Ordinal));
        var creancier = nom[(nom.IndexOf("créance", StringComparison.Ordinal) + 7)..].Trim();
        var transitoires = await LireAsync(v2, $"""
            SELECT * FROM dbo.CREANCE_TRANSITOIRE WHERE CRTRA_NUM_PC = LEFT(@p, 10) AND CRTRA_DATE_INSERTION_RIG IS NOT NULL
              AND {(lot ? "CRTRA_DATE_INSERTION_RIG BETWEEN DATEADD(minute, -10, @v) AND @v AND CRTRA_CREANCE_IS_CONTESTE = 1" : "@n LIKE LEFT(LTRIM(CRTRA_NOM_CR), 200) + '%' AND ABS(DATEDIFF(second, CRTRA_DATE_INSERTION_RIG, @c)) < 60")}
            ORDER BY ABS(DATEDIFF(millisecond, CRTRA_DATE_INSERTION_RIG, @c))
            """, ("@p", d["DMND_LES_NUMEROS"]), ("@c", d["DMND_DATE_CREATION"]), ("@v", d["DMND_DATE_VALIDATION"]), ("@n", creancier));
        if (transitoires.Count == 0) { sortie.WriteLine($"INTCREA {idDemande} ({nom}) : sa creance recue n'est plus dans RIG_DEV."); return 2; }
        if (!lot) transitoires = [transitoires[0]];
        var t = transitoires[0];
        var contestee = Vrai(t["CRTRA_CREANCE_IS_CONTESTE"]);
        var ids = transitoires.Select(x => T(x, "CRTRA_ID_CRTRA")).ToArray();

        // L'AVANT. Une creance dont la contestation a cree l'instance l'avait encore a creer.
        await ExecuterSqlAsync(v3, $"UPDATE v2.CREANCE_TRANSITOIRE SET CRTRA_DATE_INSERTION_RIG = NULL, CRTRA_NATURE_ERREUR = NULL WHERE CRTRA_ID_CRTRA IN ({string.Join(",", ids)}); UPDATE v2.INSTANCE SET INSTN_ID_CRTRA = NULL WHERE INSTN_ID_CRTRA IN ({string.Join(",", ids)})");
        var borne = (await LireAsync(v3, "SELECT (SELECT ISNULL(MAX(DMND_ID_DMND), 0) FROM v2.DEMANDE) AS d, (SELECT ISNULL(MAX(CRNPC_ID_CRNPC), 0) FROM v2.CREANCE_PC) AS c, (SELECT ISNULL(MAX(INSTN_ID_INSTN), 0) FROM v2.INSTANCE) AS i")).Single();

        using var http = new HttpClient { BaseAddress = new Uri(adresse), Timeout = TimeSpan.FromMinutes(5) };
        http.DefaultRequestHeaders.Add("X-RigV3-Compte", jeu.Compte);
        var ecarts = 0;
        sortie.WriteLine($"INTCREA {idDemande} ({(lot ? "lot de contestations" : contestee ? "contestation" : "admission")}, validee le {jour:dd/MM/yyyy}, {ids.Length} creance(s))");
        Task<HttpResponseMessage> Integrer() => http.PostAsJsonAsync(RoutesEcransGeneres.GestesPour(jeu.Greffe, "PROC_INTEGCREANCE"), new GesteEcran(TypeGeste.Agir, ids, new Dictionary<string, string>()) { Nom = "Intégrer les créances sélectionnées" },
            new JsonSerializerOptions(JsonSerializerDefaults.Web));
        var reponse = await Integrer();
        if ((await reponse.Content.ReadAsStringAsync()).Contains("acte introductif", StringComparison.Ordinal))
        {
            // Le fichier du mandataire ne porte pas la date : RIG v2 la fait saisir sur cet ecran (OPE_INFOS_PC_CREANCES.cs:163), celui de la V3 n'a pas le champ. L'ecart est compte, puis la date de
            // l'instance de RIG v2 est posee sur la creance recue pour comparer le reste.
            ecarts++;
            sortie.WriteLine($"  ECART SAISIE.DateActeIntroductif : V2 « saisie sur l'écran », V3 « refus, aucun champ pour la saisir »");
            await ExecuterSqlAsync(v3, $"UPDATE v2.CREANCE_TRANSITOIRE SET CRTRA_DATE_ACTE = CONVERT(date, GETDATE()) WHERE CRTRA_DATE_ACTE IS NULL AND CRTRA_ID_CRTRA IN ({string.Join(",", ids)})");
            reponse = await Integrer();
        }
        var texte = System.Text.RegularExpressions.Regex.Unescape(await reponse.Content.ReadAsStringAsync());
        sortie.WriteLine($"  reponse {(int)reponse.StatusCode}");
        sortie.WriteLine("  " + (texte.Length > 900 ? texte[..900] + "…" : texte));
        var neuves = await LireAsync(v3, "SELECT * FROM v2.DEMANDE WHERE DMND_ID_DMND > @n ORDER BY DMND_ID_DMND", ("@n", borne["d"]));
        if (!reponse.IsSuccessStatusCode || neuves.Count == 0) { sortie.WriteLine($"  INTCREA {idDemande} : REFUSEE par la V3"); return 1; }
        foreach (var n in neuves) sortie.WriteLine($"  demande de la V3 : {T(n, "DMND_CODE_PROSS")} « {T(n, "DMND_NOM")} » ({T(n, "DMND_NUM_INDICATIF")})");
        var debut = lot ? "Contestations de" : nom[..nom.IndexOf(" créance", StringComparison.Ordinal)];
        var neuve = neuves.FirstOrDefault(n => T(n, "DMND_CODE_PROSS") == "INTCREA" && T(n, "DMND_NOM").Equals(nom, StringComparison.OrdinalIgnoreCase))
                    ?? neuves.FirstOrDefault(n => T(n, "DMND_CODE_PROSS") == "INTCREA" && T(n, "DMND_NOM").StartsWith(debut + (lot ? "" : " "), StringComparison.Ordinal));
        if (neuve is null) { sortie.WriteLine($"  ECART DEMANDE : aucune demande INTCREA « {debut}… » en V3"); sortie.WriteLine($"  INTCREA {idDemande} : {ecarts + 1} ecart(s)"); return 4; }

        string[] rangs = ["CRNPC_NUM_ORDRE"]; // Le rang d'une creance est le nombre de creances de la procedure : celles arrivees depuis comptent.
        ecarts += await ComparerTablesAsync(v2, v3, d, neuve,
        [
            Meme("DEMANDE", "DMND_ID_DMND = @d", "DMND_ID_DMND"),
            Meme("DOSSIER_DEMANDE", "", "DSSDM_CODE_SEQUENCEUR") with { V2 = "DSSDM_CODE_SEQUENCEUR FROM dbo.DOSSIER_DEMANDE WHERE DSSDM_ID_DMND = @d", V3 = "DSSDM_CODE_SEQUENCEUR FROM v2.DOSSIER_DEMANDE WHERE DSSDM_ID_DMND = @d" },
            Meme("FACTURE", "FACTU_NUM_DEMANDE = @n", "FACTU_NUMERO_FACTURE"), Meme("ARTICLE_UTILISE", "ARTUT_NUM_DEMANDE = @n", "ARTUT_CODE_ARTICLE"),
        ], jour, sortie);
        if (!contestee)
        {
            static string Montants(string p) => string.Join(" AND ", new[] { "ADMIS_PRIVI_ECHU", "ADMIS_PRIVI_NONECHU", "ADMIS_CHIRO_ECHU", "ADMIS_CHIRO_NONECHU" }.Select(m => $"ISNULL({p}{m}, 0) = ISNULL(t.CRTRA_{m}, 0)"));
            var avant = (await LireAsync(v2, $"""
                SELECT TOP (1) c.*, x.* FROM dbo.CREANCE_TRANSITOIRE AS t JOIN dbo.PROCEDURE_COLLECTIVE AS p ON p.PRCLL_NUM_PC = t.CRTRA_NUM_PC JOIN dbo.CREANCE_PC AS c ON c.CRNPC_ID_PRCLL = p.PRCLL_ID_PRCLL
                JOIN dbo.CREANCIER_PC AS x ON x.CREPC_ID_CREPC = c.CRNPC_ID_CREPC WHERE t.CRTRA_ID_CRTRA = @t AND LTRIM(RTRIM(x.CREPC_NOM)) = LTRIM(RTRIM(t.CRTRA_NOM_CR)) AND {Montants("c.CRNPC_")} ORDER BY c.CRNPC_ID_CRNPC
                """, ("@t", ids[0]))).SingleOrDefault();
            var apres = (await LireAsync(v3, "SELECT TOP (1) c.*, x.* FROM v2.CREANCE_PC AS c JOIN v2.CREANCIER_PC AS x ON x.CREPC_ID_CREPC = c.CRNPC_ID_CREPC WHERE c.CRNPC_ID_CRNPC > @c ORDER BY c.CRNPC_ID_CRNPC", ("@c", borne["c"]))).SingleOrDefault();
            if (avant is null) sortie.WriteLine("  CREANCE_PC : la creance de RIG v2 a change depuis (montants ou creancier) : non comparee");
            else if (apres is null) { ecarts++; sortie.WriteLine("  ECART CREANCE_PC : 1 ligne(s) en V2, 0 en V3"); }
            else
            {
                foreach (var r in rangs) avant.Remove(r);
                ecarts += await ComparerLignesAsync(v2, v3, jour, "CREANCE_PC", [avant], [apres], sortie);
            }
            var apresT = (await LireAsync(v3, "SELECT * FROM v2.CREANCE_TRANSITOIRE WHERE CRTRA_ID_CRTRA = @t", ("@t", ids[0]))).Single();
            ecarts += await ComparerLignesAsync(v2, v3, jour, "CREANCE_TRANSITOIRE", [t], [apresT], sortie);
        }
        else if (!lot)
        {
            var i2 = (await LireAsync(v2, "SELECT * FROM dbo.INSTANCE WHERE INSTN_NUM_ROLE = @r", ("@r", d["DMND_NUM_INDICATIF"]))).FirstOrDefault();
            var i3 = (await LireAsync(v3, "SELECT * FROM v2.INSTANCE WHERE INSTN_ID_INSTN > @i ORDER BY INSTN_ID_INSTN", ("@i", borne["i"]))).FirstOrDefault();
            if (i2 is null) sortie.WriteLine("  INSTANCE : supprimee depuis de RIG_DEV, non comparee");
            else if (i3 is null) { ecarts++; sortie.WriteLine("  ECART INSTANCE : 1 ligne(s) en V2, 0 en V3"); }
            else
            {
                // L'etat, la date de mise a jour et le repertoire suivent la vie de l'instance ; la jonction, la note aussi.
                foreach (var c in i2.Keys.Where(c => c.Contains("ETAT", StringComparison.Ordinal) || c.Contains("DATE_MAJ", StringComparison.Ordinal) || c.Contains("EXPERIAN", StringComparison.Ordinal) || c.Contains("JONCTION", StringComparison.Ordinal) || c is "INSTN_NUM_REP_GENERAL" or "INSTN_NUM_ROLE").ToList()) i2.Remove(c);
                ecarts += await ComparerLignesAsync(v2, v3, jour, "INSTANCE", [i2], [i3], sortie);
                ecarts += await ComparerLignesAsync(v2, v3, jour, "PARTIE", await LireAsync(v2, "SELECT * FROM dbo.PARTIE WHERE PRT_ID_INSTN = @i ORDER BY PRT_QUALIF_PARTIE, PRT_NUM_ORDRE", ("@i", i2["INSTN_ID_INSTN"])),
                    await LireAsync(v3, "SELECT * FROM v2.PARTIE WHERE PRT_ID_INSTN = @i ORDER BY PRT_QUALIF_PARTIE, PRT_NUM_ORDRE", ("@i", i3["INSTN_ID_INSTN"])), sortie);
                ecarts += await ComparerLignesAsync(v2, v3, jour, "EVENEMENT_PROCEDURE", await LireAsync(v2, "SELECT * FROM dbo.EVENEMENT_PROCEDURE WHERE EVNPR_ID_INSTN = @i AND EVNPR_SURVENU = 1 AND CONVERT(date, EVNPR_DATE) = @j ORDER BY EVNPR_CODE_EVE_PRO", ("@i", i2["INSTN_ID_INSTN"]), ("@j", jour)),
                    await LireAsync(v3, "SELECT * FROM v2.EVENEMENT_PROCEDURE WHERE EVNPR_ID_INSTN = @i AND EVNPR_SURVENU = 1 ORDER BY EVNPR_CODE_EVE_PRO", ("@i", i3["INSTN_ID_INSTN"])), sortie);
            }
        }
        ecarts += await ComparerEditionsAsync(v2, v3, d, neuve, jour, sortie, ApresLaSignature);
        sortie.WriteLine($"  INTCREA {idDemande} : {ecarts} ecart(s)");
        return ecarts == 0 ? 0 : 4;
    }
}
