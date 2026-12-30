using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using RigV3.Contrats.Socle;

namespace RigV3.Repetition;

/// <summary>
/// UN DOCUMENT LIE A UNE DECISION JUDICIAIRE (GED_LIER_DJ) REJOUE (lot 11 du plan-30d57fd7, 30/12/2026). La demande de RIG v2 est vide (71 validees depuis 2025 : ni nom, ni lien, ni edition) ;
/// tout l'effet du geste est la ligne de VIDIGED_DJ (OPE_DJ_LINK_DOC.cs, DoSauve :236-271). Le rejeu prend donc un lien (<c>--demandes</c> : des VGDDJ_ID_VGDDJ), le retire de la V3 -- et ceux que
/// la decision a recus apres lui --, le refait par « Lier à une décision » de la GED judiciaire, puis compare la ligne : document, instance, decision, rang. Il delie et relie enfin : rien d'autre ne bouge.
/// </summary>
internal static partial class RejouerFormalite
{
    internal static async Task<int> LienDecisionAsync(int idLien, string adresse, string fichier, TextWriter sortie, string? source)
    {
        if (await OuvrirJeuAsync(fichier, sortie, source ?? CopieDuJeu(fichier)) is not { } jeu) return 2;
        await using var v2 = jeu.V2;
        await using var v3 = jeu.V3;
        const string ligne = "SELECT VGDDJ_GUID_DOCUMENT AS g, VGDDJ_ID_INSTN AS i, VGDDJ_ID_DCJDC AS d, VGDDJ_NUM_ORDRE AS o FROM {0}.VIDIGED_DJ WHERE ";
        var l = (await LireAsync(v2, string.Format(CultureInfo.InvariantCulture, ligne, "dbo") + "VGDDJ_ID_VGDDJ = @l", ("@l", idLien))).SingleOrDefault();
        if (l is null || (await LireAsync(v3, "SELECT 1 AS n FROM v2.VIDIGED_INDEX WHERE VGIDX_GUID_DOCUMENT = @g", ("@g", l["g"]))).Count == 0
            || (await LireAsync(v3, "SELECT 1 AS n FROM v2.DECISION_JUDICIAIRE WHERE DCJDC_ID_DCJDC = @d", ("@d", l["d"]))).Count == 0)
        { sortie.WriteLine($"Refuse : le lien {idLien}, son document ou sa decision n'est pas dans le jeu (demandes-a-soi --judiciaires, avec une demande GED_LIER_DJ)."); return 2; }

        // L'AVANT : la decision sans ce lien ni les suivants, le document range dans la GED de la V3.
        await ExecuterSqlAsync(v3, """
            DELETE FROM v2.VIDIGED_DJ WHERE VGDDJ_ID_DCJDC = @d AND (VGDDJ_GUID_DOCUMENT = @g OR VGDDJ_NUM_ORDRE >= @o);
            INSERT INTO sed.DocumentGed (Numero, Libelle, Extension, Origine, Reference, IdSource, TypeEntite, IdEntite, DateDocument, RangeLe, RangePar, GuidVidiged)
            SELECT TOP (1) CONVERT(varchar(50), VGIDX_GUID_DOCUMENT), LEFT(ISNULL(VGIDX_LIBELLE, 'document'), 255), LEFT(REPLACE(ISNULL(VGIDX_EXTENSION, 'pdf'), '.', ''), 10), 'REPRIS', 'VIDIGED_INDEX', VGIDX_ID_VGIDX, 'INSTANCE', @i,
                   ISNULL(VGIDX_DATE_RECEPTION, GETDATE()), GETDATE(), 'rejeu', VGIDX_GUID_DOCUMENT
            FROM v2.VIDIGED_INDEX WHERE VGIDX_GUID_DOCUMENT = @g AND NOT EXISTS (SELECT 1 FROM sed.DocumentGed WHERE GuidVidiged = @g OR Numero = CONVERT(varchar(50), @g)) ORDER BY VGIDX_ID_VGIDX;
            """, ("@d", l["d"]), ("@g", l["g"]), ("@i", l["i"]), ("@o", l["o"] ?? (short)1));
        var numero = T((await LireAsync(v3, "SELECT TOP (1) Numero AS n FROM sed.DocumentGed WHERE GuidVidiged = @g OR Numero = CONVERT(varchar(50), @g)", ("@g", l["g"]))).Single(), "n");
        var decision = Convert.ToInt32(l["d"], CultureInfo.InvariantCulture);
        using var http = new HttpClient { BaseAddress = new Uri(adresse), Timeout = TimeSpan.FromMinutes(5) };
        http.DefaultRequestHeaders.Add("X-RigV3-Compte", jeu.Compte);
        async Task<bool> LierAsync(string quoi, params int[] decisions)
        {
            var deja = (await LireAsync(v3, "SELECT VGDDJ_ID_DCJDC AS d FROM v2.VIDIGED_DJ WHERE VGDDJ_GUID_DOCUMENT = @g AND VGDDJ_ID_DCJDC <> @d", ("@g", l["g"]), ("@d", decision))).Select(x => Convert.ToInt32(x["d"], CultureInfo.InvariantCulture));
            var reponse = await http.PostAsJsonAsync(RoutesGed.Lier.Replace("{greffe}", jeu.Greffe, StringComparison.Ordinal), new LiensDocumentGed(numero, [.. deja, .. decisions]), new JsonSerializerOptions(JsonSerializerDefaults.Web));
            sortie.WriteLine($"GED_LIER_DJ {idLien} (decision {decision}, {quoi}) : {(int)reponse.StatusCode} {System.Text.RegularExpressions.Regex.Unescape(await reponse.Content.ReadAsStringAsync())}");
            return reponse.IsSuccessStatusCode;
        }
        async Task<string> EtatAsync() => string.Join(" | ", (await LireAsync(v3, string.Format(CultureInfo.InvariantCulture, ligne, "v2") + "VGDDJ_ID_DCJDC = @d ORDER BY VGDDJ_NUM_ORDRE", ("@d", decision))).Select(x => $"{x["g"]} {x["i"]} {x["d"]} {x["o"]}"));
        var avant = await EtatAsync();
        if (!await LierAsync("lier", decision)) return 1;
        var ecarts = 0;
        var attendu = (avant.Length > 0 ? avant + " | " : "") + $"{l["g"]} {l["i"]} {l["d"]} {l["o"]}";
        if (await EtatAsync() is var apres && apres != attendu) { ecarts++; sortie.WriteLine($"  ECART VIDIGED_DJ : V2 « {attendu} », V3 « {apres} »"); }
        if (!await LierAsync("delier")) return 1;
        if (await EtatAsync() is var delie && delie != avant) { ecarts++; sortie.WriteLine($"  ECART VIDIGED_DJ delie : attendu « {avant} », V3 « {delie} »"); }
        if (!await LierAsync("relier", decision)) return 1;
        sortie.WriteLine($"  GED_LIER_DJ {idLien} : {ecarts} ecart(s)");
        return ecarts == 0 ? 0 : 4;
    }
}
