using System.Globalization;
using Microsoft.Data.SqlClient;

namespace RigV3.Repetition;

/// <summary>
/// CE QUE LA COPIE DE RIG_DEV A PERDU OU CHANGE DEPUIS UNE OPPOSITION (OIPE), lot 32 du plan-30d57fd7, 02/01/2027. Chaque remise en etat et chaque ligne ecartee se prouve par la demande elle-meme
/// (ses articles, ses editions, son nom) ou par les numeros des lignes, et se dit dans le compte rendu : rien n'est assoupli.
/// </summary>
internal static partial class RejouerFormalite
{
    /// <summary>
    /// L'AVANT, en plus de celui de <see cref="OppositionAsync"/> :
    ///   - l'envoi des recommandes par Amitel (MODE_ENVOI_LRAR_ACTIF) : hors de la copie, mais actif ce jour-la quand une edition de la demande porte 64 ;
    ///   - l'affranchissement 801 de l'avis supplementaire (IPOPPREP) : sa composition l'avait (21-IPOPPREP le porte encore), la copie en a perdu la ligne avec les versions recentes du 801 ;
    ///   - l'avocat d'une partie : celui a qui la convocation du jour est partie, ou aucun s'il n'en est parti aucune.
    /// </summary>
    private static async Task AvantOppositionAsync(SqlConnection v2, SqlConnection v3, Dictionary<string, object?> d, int ip, TextWriter sortie)
    {
        var editions = await LireAsync(v2, "SELECT DMNED_MODE_ENVOI AS e, DMNED_CODE_ENTITE_DESTINATAIRE AS c, TRY_CONVERT(int, DMNED_VALEUR_ID_DESTINATAIRE) AS m FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMND = @d", ("@d", d["DMND_ID_DMND"]));
        var recommandes = editions.Any(e => T(e, "e") == "64");
        await ExecuterSqlAsync(v3, """
            IF OBJECT_ID(N'commun.RIG_PARAMETRE') IS NOT NULL
            BEGIN
                DELETE FROM commun.RIG_PARAMETRE WHERE PARAM_NOM = 'MODE_ENVOI_LRAR_ACTIF';
                INSERT INTO commun.RIG_PARAMETRE (PARAM_NOM, PARAM_CODE_GREFFE, PARAM_VALEUR_BOOL) VALUES ('MODE_ENVOI_LRAR_ACTIF', NULL, @actif);
            END
            """, ("@actif", recommandes));
        if (recommandes) sortie.WriteLine("  avant : l'envoi des recommandes est actif, comme ce jour-la (une edition de la demande porte 64)");

        var codes = (await LireAsync(v2, "SELECT ARTUT_CODE_ARTICLE AS c FROM dbo.ARTICLE_UTILISE WHERE ARTUT_NUM_DEMANDE = @n", ("@n", d["DMND_NUM_DEMANDE"]))).Select(a => T(a, "c")).ToList();
        if (codes.Any(c => c.EndsWith("-IPOPPREP", StringComparison.Ordinal)))
        {
            await ExecuterSqlAsync(v3, """
                DELETE FROM fac.ArticleComposant WHERE IdArticle IN (SELECT Id FROM fac.Article WHERE CodeArticle LIKE '__-IPOPPREP') AND IdArticleCompris IN (SELECT Id FROM fac.Article WHERE CodeArticle = '801');
                IF @avec = 1 INSERT INTO fac.ArticleComposant (IdArticle, IdArticleCompris, Quantite)
                    SELECT t.Id, x.Id, 1 FROM fac.Article AS t CROSS JOIN (SELECT TOP (1) Id FROM fac.Article WHERE CodeArticle = '801' AND Statut = 'A' ORDER BY DateApplication DESC, Id DESC) AS x WHERE t.CodeArticle LIKE '__-IPOPPREP';
                """, ("@avec", codes.Contains("801")));
            sortie.WriteLine($"  avant : IPOPPREP {(codes.Contains("801") ? "compose de nouveau du 801" : "sans le 801")}, comme la facture de ce jour-la");
        }

        foreach (var qualite in new[] { "D", "F" })
        {
            var convoque = editions.Where(e => T(e, "c") == "PART_PO" + qualite && e["m"] is int).Select(e => (int)e["m"]!).Distinct().ToList();
            // Une convocation au moins est partie a ce cote, partie ou avocat : sans elle, rien ne se prouve.
            if (convoque.Count > 1 || convoque.Count == 0 && !editions.Any(e => T(e, "c") == "PART_" + qualite)) continue;
            var actuels = (await LireAsync(v3, "SELECT IdPostulant AS m FROM pcol.PartieNommee WHERE IdInstance = @i AND QualitePartie LIKE @q + '%' AND IdPostulant IS NOT NULL", ("@i", ip), ("@q", qualite))).Select(x => Convert.ToInt32(x["m"], CultureInfo.InvariantCulture)).ToList();
            if (convoque.Count == 1 ? actuels.Contains(convoque[0]) : actuels.Count == 0) continue;
            await ExecuterSqlAsync(v3, """
                DECLARE @p int = (SELECT TOP (1) Id FROM pcol.Partie WHERE IdInstance = @i AND QualitePartie LIKE @q + '%' ORDER BY Ordre, Id);
                DELETE FROM pcol.Representation WHERE Qualite = 'Postulant' AND IdPartie IN (SELECT Id FROM pcol.Partie WHERE IdInstance = @i AND QualitePartie LIKE @q + '%');
                IF EXISTS (SELECT 1 FROM pcol.Mandataire WHERE Id = @m) INSERT INTO pcol.Representation (IdPartie, Qualite, IdMandataire) VALUES (@p, 'Postulant', @m);
                UPDATE pcol.Partie SET ModePresentation = CASE WHEN @m = 0 THEN 'A' ELSE 'R' END WHERE IdInstance = @i AND QualitePartie LIKE @q + '%';
                """, ("@i", ip), ("@q", qualite), ("@m", convoque.FirstOrDefault()));
            sortie.WriteLine($"  avant : la partie {qualite} de l'injonction {(convoque.Count == 1 ? $"a l'avocat {convoque[0]}, convoque ce jour-la" : "n'a pas d'avocat, aucun n'a ete convoque ce jour-la")}");
        }
    }

    /// <summary>Les tables de l'opposition, sans les lignes ajoutees a l'instance au fond un jour suivant : leur numero depasse celui d'une ligne d'une instance enrolee apres ce jour (les numeros se
    /// suivent dans RIG_DEV entiere).</summary>
    private static async Task<Table[]> TablesDuJourAsync(SqlConnection v2, Dictionary<string, object?> d, int instance, DateTime jour, TextWriter sortie)
    {
        await using var source = new SqlConnection(Source);
        await source.OpenAsync();
        var tables = new List<Table>();
        foreach (var t in TablesOpposition)
        {
            if (t.Nom is not ("PARTIE" or "CHEF_DEMANDE")) { tables.Add(t); continue; }
            var (cle, lien) = t.Nom == "PARTIE" ? ("PRT_ID_PRT", "PRT_ID_INSTN") : ("CHFDM_ID_CHFDM", "CHFDM_ID_INSTN");
            var borne = (await LireAsync(source, $"""
                SELECT MIN(p.{cle}) AS n FROM (SELECT TOP (200) INSTN_ID_INSTN AS i FROM dbo.INSTANCE WHERE INSTN_ID_INSTN > @j AND INSTN_DATE_ENROLEMENT > @le ORDER BY INSTN_ID_INSTN) AS x JOIN dbo.{t.Nom} AS p ON p.{lien} = x.i
                WHERE p.{cle} > (SELECT MIN(y.{cle}) FROM dbo.{t.Nom} AS y WHERE y.{lien} = @j)
                """, ("@j", instance), ("@le", jour))).Single()["n"];
            var apres = borne is null ? 0 : Convert.ToInt32((await LireAsync(v2, $"SELECT COUNT(*) AS n FROM dbo.{t.Nom} WHERE {lien} = @j AND {cle} >= @b", ("@j", instance), ("@b", borne))).Single()["n"], CultureInfo.InvariantCulture);
            if (apres == 0) { tables.Add(t); continue; }
            sortie.WriteLine($"  {apres} ligne(s) {t.Nom} ajoutee(s) a l'instance au fond un jour suivant, hors du geste (numero {borne} ou plus)");
            tables.Add(t with { V2 = t.V2.Replace($"{lien} IN ", $"{cle} < {borne} AND {lien} IN ", StringComparison.Ordinal) });
        }
        return [.. tables];
    }

    /// <summary>
    /// Ce que la suite de l'affaire a change dans l'instance au fond, null si rien ne le prouve :
    ///   - le mode de presentation RA, RD ou NC dit qui s'est presente : le retour d'audience le pose. RIG_DEV : aucun sur les 15 dernieres oppositions, dont l'affaire n'est pas encore passee ;
    ///   - R ou A : l'avocat convoque ce jour-la n'est plus celui de l'instance ;
    ///   - la designation : la demande, qui garde le nom de l'affaire ce jour-la, porte celle de la V3.
    /// </summary>
    private static async Task ExcuserAuFondAsync(Dictionary<string, object?> d, int instance)
    {
        await using var source = new SqlConnection(Source);
        await source.OpenAsync();
        var retour = (await LireAsync(source, """
            SELECT TOP (1) c.AUDNC_DATE AS le FROM dbo.APPEL_AFFAIRE JOIN dbo.AUDIENCE_CABINET AS c ON c.AUDNC_ID_ADNC = APPAF_ID_ADNC
            WHERE APPAF_ID_INSTN = @j AND APPAF_ETAT_RETOUR <> '0' ORDER BY c.AUDNC_DATE
            """, ("@j", instance))).FirstOrDefault()?["le"] as DateTime?;
        var convoques = (await LireAsync(source, "SELECT DISTINCT DMNED_CODE_ENTITE_DESTINATAIRE AS c FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMND = @d", ("@d", d["DMND_ID_DMND"]))).Select(x => T(x, "c")).ToHashSet(StringComparer.Ordinal);
        var ordinaires = _excuserAffaire;
        _excuserAffaire = (colonne, p, q, ligne) => colonne switch
        {
            "PRT_MODE_PRESENTATION" when p is "RA" or "RD" or "NC" => retour is { } le ? $"la presence notee au retour de l'audience du {le:dd/MM/yyyy}" : null,
            "PRT_MODE_PRESENTATION" when convoques.Contains("PART_PO" + T(ligne, "PRT_QUALIF_PARTIE")[..1]) == (q == "R") => $"l'avocat a change depuis : ce jour-la, {(q == "R" ? "il etait convoque" : "aucun n'etait convoque")}",
            "PRT_DESIGNATION" or "INSTN_NOM_COURANT" when q.Length > 0 && T(d, "DMND_NOM").Contains(q.Trim(), StringComparison.OrdinalIgnoreCase) => "la partie a change de nom depuis : la demande garde celui de ce jour-la",
            _ => ordinaires?.Invoke(colonne, p, q, ligne),
        };
    }
}
