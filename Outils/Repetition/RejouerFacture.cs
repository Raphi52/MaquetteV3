using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;

namespace RigV3.Repetition;

/// <summary>
/// REJOUER UNE VRAIE FACTURE DE L'EDITEUR DE FACTURE (FACT) DANS LA V3 et comparer (lot 24 du plan-30d57fd7, 01/01/2027).
/// UNE REFACTURATION (« Refact de la facture N° … ») : l'ancienne mise de cote, « Refacturer » de la gestion commerciale sur la facture d'origine ; le client et les articles ne sont saisis que si
/// l'agent de RIG v2 les a changes. UNE FACTURE D'UNE AFFAIRE NEUVE : l'ecran Factures ouvert depuis l'accueil, le client et les articles de RIG v2.
/// L'agent garde la facture sans l'imprimer quand RIG v2 l'a fait. COMPARES : la demande, l'affaire, la facture, ses articles et ses editions, les prix au tarif de leur jour.
/// </summary>
internal static partial class RejouerFormalite
{
    /// <summary>Rend 0 sans ecart, 4 avec, 1 si la V3 refuse, 2 pour une demande ou un jeu inutilisable.</summary>
    internal static async Task<int> FactureAsync(int idDemande, string adresse, string fichier, TextWriter sortie, string? source)
    {
        if (await OuvrirJeuAsync(fichier, sortie, source ?? CopieDuJeu(fichier)) is not { } jeu) return 2;
        await using var v2 = jeu.V2;
        await using var v3 = jeu.V3;
        var d = (await LireAsync(v2, "SELECT * FROM dbo.DEMANDE WHERE DMND_ID_DMND = @d AND DMND_CODE_PROSS = 'FACT' AND DMND_ETAT_DEMANDE = 'V'", ("@d", idDemande))).SingleOrDefault();
        var f = d is null ? null : (await LireAsync(v2, "SELECT * FROM dbo.FACTURE WHERE FACTU_NUM_DEMANDE = @n", ("@n", d["DMND_NUM_DEMANDE"]))).SingleOrDefault();
        if (d is null || f is null) { sortie.WriteLine($"FACT {idDemande} : pas une facture validee de la copie."); return 2; }
        var (jour, nom) = (Convert.ToDateTime(d["DMND_DATE_VALIDATION"], CultureInfo.InvariantCulture).Date, T(d, "DMND_NOM"));
        const string colonnes = "SELECT ARTUT_ID_ARTUT AS i, ARTUT_ID_TITRE_LIE AS l, ARTUT_CODE_ARTICLE AS c, ARTUT_QUANTITE AS q, ARTUT_MONTANT_AUTRE AS a, ARTUT_PRIX_UHT AS p, ARTUT_COMMENTAIRE AS t FROM dbo.ARTICLE_UTILISE WHERE";
        // L'ordre de la saisie est celui des identifiants a l'envers : l'editeur de RIG v2 ecrit sa liste en partant du bas.
        string Texte(List<Dictionary<string, object?>> l) => string.Join("\n", l.Select(x => $"{T(x, "c")} x {T(x, "q")}" + (Convert.ToDecimal(x["p"] ?? 0m, CultureInfo.InvariantCulture) == 0 && x["a"] is decimal a && a != 0
            ? FormattableString.Invariant($" · débours : {a / Math.Max(1, Convert.ToInt32(x["q"], CultureInfo.InvariantCulture)):0.00}") : "") + (T(x, "t").Length > 0 ? " · commentaire : " + T(x, "t").ReplaceLineEndings(" ") : "")));
        // Ce qu'un titre compose ne se saisit que s'il differe de sa composition d'aujourd'hui (« = code x quantité » sous le titre, 0 pour ce que l'agent a retire).
        async Task<string> ArticlesSaisisAsync(List<Dictionary<string, object?>> l)
        {
            var lignes = new List<string>();
            foreach (var titre in l.Where(x => x["l"] is null or 0 || l.All(y => !Equals(y["i"], x["l"]))))
            {
                lignes.Add(Texte([titre]));
                var composes = l.Where(x => Equals(x["l"], titre["i"])).Select(x => (Code: T(x, "c"), Quantite: T(x, "q"))).ToList();
                var actuels = (await LireAsync(v3, """
                    SELECT f.CodeArticle AS c, ISNULL(x.Quantite, 1) AS q FROM fac.ArticleComposant AS x JOIN fac.Article AS t ON t.Id = x.IdArticle
                    JOIN fac.Article AS f ON f.Id = x.IdArticleCompris WHERE t.CodeArticle = @c
                    """, ("@c", T(titre, "c")))).Select(x => (Code: T(x, "c"), Quantite: T(x, "q"))).ToList();
                lignes.AddRange(composes.Where(x => composes.Count(y => y.Code == x.Code) > 1 || !actuels.Contains(x)).Select(x => $"= {x.Code} x {x.Quantite}"));
                lignes.AddRange(actuels.Select(x => x.Code).Distinct().Where(x => composes.All(y => y.Code != x)).Select(x => $"= {x} x 0"));
            }
            return string.Join("\n", lignes);
        }
        var articles = await LireAsync(v2, $"{colonnes} ARTUT_NUM_DEMANDE = @n ORDER BY ARTUT_ID_ARTUT", ("@n", d["DMND_NUM_DEMANDE"]));
        var saisies = new Dictionary<string, string>();
        var nees = await LireAsync(v2, "SELECT DMNED_IMPRESSION AS i FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMND = @d AND DMNED_DATE_CREATION <= DATEADD(minute, 5, @v)", ("@d", idDemande), ("@v", d["DMND_DATE_VALIDATION"]));
        if (nees.Count > 0 && nees.All(e => !Vrai(e["i"]))) saisies[RoutesFactures.ChampSansImpression] = "oui";
        using var http = new HttpClient { BaseAddress = new Uri(adresse), Timeout = TimeSpan.FromMinutes(5) };
        var borne = (await LireAsync(v3, "SELECT ISNULL(MAX(DMND_ID_DMND), 0) AS d FROM {DEMANDE}")).Single()["d"];
        // « Refacturer » est a la gestion commerciale : un agent du greffe qui en a le droit.
        var compte = jeu.Compte;
        if (nom.StartsWith("Refact ", StringComparison.Ordinal))
        {
            var agents = await LireAsync(v3, "SELECT TOP (1) c.CompteWindows AS n FROM soc.Compte AS c WHERE c.Desactive = 0 AND c.IdService IS NOT NULL AND EXISTS (SELECT 1 FROM soc.Droit AS d WHERE d.IdCompte = c.Id AND d.Fonction = 'GCOM') ORDER BY c.Id");
            if (agents.Count == 0) { sortie.WriteLine($"FACT {idDemande} : aucun compte du jeu n'a la gestion commerciale."); return 2; }
            compte = T(agents[0], "n");
        }
        http.DefaultRequestHeaders.Add("X-RigV3-Compte", compte);
        string route;
        GesteEcran geste;
        if (Regex.Match(nom, @"^Refact de la facture N° (\S+)$") is { Success: true } m)
        {
            var origine = m.Groups[1].Value;
            var avant = (await LireAsync(v2, "SELECT FACTU_ID_CLIEN AS c FROM dbo.FACTURE WHERE FACTU_NUMERO_FACTURE = @f", ("@f", origine))).SingleOrDefault();
            if (avant is null) { sortie.WriteLine($"FACT {idDemande} : le jeu n'a pas la facture d'origine {origine}."); return 2; }
            // Celle de RIG v2 et les rejeux d'avant : une facture ne se refacture qu'une fois.
            await ExecuterSqlAsync(v3, "UPDATE rcs.Demande SET Nom = CONCAT('Rejoue : ', Nom) WHERE Nom = @nom", ("@nom", nom));
            if (!Equals(avant["c"], f["FACTU_ID_CLIEN"])) saisies[RoutesFactures.ChampClient] = await ClientDuJeuAsync(v3, f["FACTU_ID_CLIEN"], sortie);
            else await ClientDuJeuAsync(v3, avant["c"], sortie);
            string Cle(List<Dictionary<string, object?>> l) => string.Join(" ", l.Select(x => $"{T(x, "c")}x{T(x, "q")}").Order(StringComparer.Ordinal));
            var anciens = await LireAsync(v2, $"{colonnes} ARTUT_NUMERO_FACTURE = @f ORDER BY ARTUT_ID_ARTUT", ("@f", origine));
            if (Cle(anciens) != Cle(articles) || Texte(anciens) != Texte(articles)) saisies[RoutesFactures.ChampArticles] = await ArticlesSaisisAsync(articles);
            (route, geste) = (RoutesEcransGeneres.GestesPour(jeu.Greffe, "PROC_GCOM"), new GesteEcran(TypeGeste.Agir, ["FACT" + origine], saisies) { Nom = "Refacturer" });
        }
        else
        {
            saisies[RoutesFactures.ChampClient] = await ClientDuJeuAsync(v3, f["FACTU_ID_CLIEN"], sortie);
            saisies[RoutesFactures.ChampArticles] = await ArticlesSaisisAsync(articles);
            if (T(f, "FACTU_REFERENCES_CLIENT") is { Length: > 0 } references) saisies[RoutesFactures.ChampReferences] = references;
            if (T(f, "FACTU_ALATTENTION") is { Length: > 0 } attention) saisies[RoutesFactures.ChampAttention] = attention;
            (route, geste) = (RoutesFactures.Facturer.Replace("{greffe}", Uri.EscapeDataString(jeu.Greffe), StringComparison.Ordinal), new GesteEcran(TypeGeste.Creer, [], saisies));
        }
        var reponse = await http.PostAsJsonAsync(route, geste, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        var texte = Regex.Unescape(await reponse.Content.ReadAsStringAsync());
        sortie.WriteLine($"FACT {idDemande} (« {nom} », validee le {jour:dd/MM/yyyy}) : {(int)reponse.StatusCode} ; saisi : {string.Join(" ; ", saisies.Select(x => $"{x.Key} = {x.Value.ReplaceLineEndings(" + ")}"))}");
        sortie.WriteLine("  " + (texte.Length > 700 ? texte[..700] + "…" : texte));
        var neuve = (await LireAsync(v3, "SELECT * FROM {DEMANDE} WHERE DMND_ID_DMND > @n AND DMND_CODE_PROSS = 'FACT' ORDER BY DMND_ID_DMND", ("@n", borne))).SingleOrDefault();
        if (!reponse.IsSuccessStatusCode || neuve is null) { sortie.WriteLine($"  FACT {idDemande} : REFUSEE par la V3"); return 1; }

        _excuserAffaire = (colonne, p, q, _) => colonne switch
        {
            "DMNED_TYPE_DESTINATAIRE" when p.Length == 0 && q == "LIBRE" && jour < new DateTime(2025, 12, 26) => "RIG v2 l'ecrit depuis le 26/12/2025",
            "FACTU_EDITEE" when p == "1" => "posee par la premiere impression de la facture (Facture.cs:848-871), pas par la validation",
            "AFFRE_LIBELLE" when p == $"Affaire créée le {jour:dd-MM-yyyy}" && q == $"Affaire créée le {DateTime.Today:dd-MM-yyyy}" => "le jour de la facture",
            "FACTU_DESIGNATION_FACTURATION" when p == "PM " + q => "la civilite du client a ete videe depuis (RIG_DEV), la V3 lit celle d'aujourd'hui",
            "FACTU_CLIEN_SIREN" or "FACTU_CLIEN_TVA_INTRA" when p.Length == 0 && jour < new DateTime(2026, 11, 26) => "RIG v2 les reprend du client depuis le 26/11/2026",
            "FACTU_NUMERO_GED_DONNEES_XML" when p.Length == 0 && jour < new DateTime(2026, 3, 17) => "RIG v2 ne range le XML de ses factures que depuis mars 2026",
            _ => null,
        };
        _excuserEdition = async (colonne, nee, ecrite) =>
        {
            await using var rigDev = new Microsoft.Data.SqlClient.SqlConnection(Source);
            await rigDev.OpenAsync();
            return await ExcuserSignatureAsync(rigDev, colonne, nee, ecrite, "FACT");
        };
        int ecarts;
        try
        {
            ecarts = await ComparerTablesAsync(v2, v3, d, neuve,
            [
                Meme("DEMANDE", "DMND_ID_DMND = @d", "DMND_ID_DMND"), Meme("DOSSIER_DEMANDE", "DSSDM_ID_DMND = @d", "DSSDM_CODE_SEQUENCEUR"),
                Meme("AFFAIRE", "AFFRE_ID_AFFRE = (SELECT DMND_ID_AFFRE FROM {DEMANDE} WHERE DMND_ID_DMND = @d)", "AFFRE_ID_AFFRE"),
                Meme("FACTURE", "FACTU_NUM_DEMANDE = @n", "FACTU_NUMERO_FACTURE"), Meme("ARTICLE_UTILISE", "ARTUT_NUM_DEMANDE = @n", "ARTUT_CODE_ARTICLE"),
            ], jour, sortie);
            ecarts += await ComparerEditionsAsync(v2, v3, d, neuve, jour, sortie, ApresLaSignature);
        }
        finally { (_excuserAffaire, _excuserEdition) = (null, null); }
        sortie.WriteLine($"  FACT {idDemande} : {ecarts} ecart(s)");
        return ecarts == 0 ? 0 : 4;
    }
}
