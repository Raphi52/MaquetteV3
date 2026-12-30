using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Repetition;

/// <summary>
/// CE QU'UNE DEMANDE TIREE AU SORT A DE PLUS QU'UN TEMOIN CHOISI (lot 23 du plan-9ec7f16d, 24/12/2026) : le lot 3 rejouait des immatriculations recentes, sans
/// reclamation, que rien n'avait touchees depuis. Au sort, la moitie a ete reclamee, un tiers a un dossier modifie ensuite, et presque toutes un tarif ferme depuis.
///   - LA VIE DU DOSSIER ENSUITE (<see cref="SuitesAsync"/>) : la ligne creee par la formalite est lue et comparee, pas celle qui l'a remplacee ; une
///     colonne que la suite a changee est dite VECU avec cette suite, jamais tue : a verifier contre un dossier intact, ou la meme colonne doit etre egale.
///   - LES RECLAMATIONS (<see cref="ReclamerAsync"/>) : jouees d'abord, autant que dans RIG v2, avec les frais que l'agent a gardes.
///   - LE PRIX (<see cref="AuTarifAsync"/>) : chaque cote est compare au tarif de SON jour ; un prix hors tarif reste un ecart, des deux cotes.
/// </summary>
internal static partial class RejouerFormalite
{
    /// <summary>Les tables qui disent l'etat du dossier, pas ce que la formalite a ecrit : une suite les change.</summary>
    private static readonly HashSet<string> TablesVivantes =
        ["DOSSIER_RCS", "INSCRIT_PP", "INSCRIT_PM", "CAPITAL", "ETABLISSEMENT", "ACTIVITE", "DIRIGEANT", "DIRIGEANT_PP", "BENEFICIAIRE_EFFECTIF", "BEN_EFFEC_MODAL_CTRL", "EXERCICE"];

    /// <summary>Une demande validee sur le dossier apres celle qu'on rejoue ; <paramref name="MemeAction"/> : elle corrige l'action elle-meme (XACTION).</summary>
    private sealed record FormaliteSuivante(int Id, string Code, bool MemeAction);

    /// <summary>Ce qui est passe sur le dossier ensuite, sauf ce qui n'y ecrit rien (une requisition, une commande, un extrait).</summary>
    private static async Task<List<FormaliteSuivante>> SuitesAsync(SqlConnection v2, Dictionary<string, object?> d) =>
        [.. (await LireAsync(v2, """
            SELECT DMND_ID_DMND, DMND_CODE_PROSS, CASE WHEN DMND_ID_ACTRC = @a THEN 1 ELSE 0 END AS meme FROM dbo.DEMANDE
            WHERE DMND_ID_DSRCS = @s AND DMND_ID_DMND > @d AND DMND_ETAT_DEMANDE = 'V' AND DMND_CODE_PROSS NOT IN ('REQUI', 'LPLURI', 'CMD_WEB') ORDER BY DMND_ID_DMND
            """, ("@a", d["DMND_ID_ACTRC"]), ("@s", d["DMND_ID_DSRCS"]), ("@d", d["DMND_ID_DMND"])))
            .Select(x => new FormaliteSuivante(Convert.ToInt32(x["DMND_ID_DMND"], CultureInfo.InvariantCulture), T(x, "DMND_CODE_PROSS"), T(x, "meme") == "1"))];

    /// <summary>Les suites qui peuvent avoir change cette colonne : une reprise (REPRI*) n'ecrit que les dates de mise a jour ; une correction de l'action (XACTION, MDEMANDE) touche aussi ses mentions, ses actes et son annonce.</summary>
    private static string? Vecu(string table, string colonne, List<FormaliteSuivante> suites)
    {
        var reprises = suites.Where(s => s.Code.StartsWith("REPRI", StringComparison.Ordinal)).ToList();
        var cause = colonne.StartsWith("DSSRC_DATE_MAJ", StringComparison.Ordinal) ? suites
            : TablesVivantes.Contains(table) || colonne == "MNTOB_DIFFUSABLE" /* RIG v2 la retire de l'extrait quand l'activite reprend : les 4 CES40 « 0 » du tirage ont toutes un etablissement ne depuis */ ? suites.Except(reprises).ToList()
            : table is "EVENEMENT_RCS" or "MENTION_OBSERVATION" or "OBSERVATION_RCS" or "ACTE_DEPOSE" or "BODACC" or "BODACC_RCS_XML" or "CASIER_JUDICIAIRE" ? suites.Except(reprises).Where(s => s.MemeAction).ToList() : [];
        return cause.Count == 0 ? null : string.Join(", ", cause.Select(s => $"{s.Code} {s.Id}"));
    }

    /// <summary>Les lignes que la formalite a creees (leur action est la sienne), rendues a leur etat du jour : un etablissement ferme ou transfere depuis s'appelle
    /// AEPM, au rang 100001. Aucune ligne a son nom (un vieux dossier) : toutes.</summary>
    private static List<Dictionary<string, object?>> DOrigine(List<Dictionary<string, object?>> lignes, Dictionary<string, object?> d, string prefixe)
    {
        var (action, action2) = (T(d, "DMND_ID_ACTRC"), T(d, "DMND_ID_ACTION_2"));
        bool Sienne(Dictionary<string, object?> l, string colonne) => T(l, colonne) is { Length: > 0 } a && (a == action || a == action2);
        if (!lignes.Any(l => Sienne(l, prefixe + "_ID_ACTRC"))) return lignes;
        // Le siege tenu par un autre greffe, et l'ancien principal d'un siege parti, n'ont pas d'action (D2, C2 : 20 sur 20).
        var siennes = lignes.Where(l => Sienne(l, prefixe + "_ID_ACTRC") || Sienne(l, prefixe + "_ID_ACTRC_FIN") || prefixe == "ETBLS" && T(l, "ETBLS_ID_ACTRC").Length == 0 && T(l, "ETBLS_TYPE_ADRESSE") is "HRM" or "HRP" or "AESM").ToList();
        foreach (var l in siennes.Where(l => prefixe == "ETBLS" && T(l, "ETBLS_ID_ACTRC_FIN").Length > 0 && !Sienne(l, "ETBLS_ID_ACTRC_FIN")))
        {
            if (T(l, "ETBLS_TYPE_ADRESSE") is ['A', .. var type] && Convert.ToInt32(l["ETBLS_NUM_ORDRE"], CultureInfo.InvariantCulture) >= 100000)
                (l["ETBLS_TYPE_ADRESSE"], l["ETBLS_NUM_ORDRE"]) = (type == "SM" ? "SPM" : type, 1);
            (l["ETBLS_SUPPRIME"], l["ETBLS_SUPPRIM_DATE_FIN"], l["ETBLS_DESTINATION_ETBLS_CFE"], l["ETBLS_ETAT_ETBLS_CFE"], l["ETBLS_DATE_CES_EMPLOI_SALARIE"]) = (false, null, null, "O", null);
        }
        return prefixe == "ETBLS" ? [.. siennes.OrderBy(l => T(l, "ETBLS_TYPE_ADRESSE"), StringComparer.Ordinal)] : siennes;
    }

    /// <summary>Un prix au tarif de son jour vaut « AU TARIF » ; un montant, son multiple du prix ; un total egal a ses lignes, « SOMME DES LIGNES ». Le tarif : ARTICLE au
    /// jour de la demande, ou le prix que le greffe facturait alors (cinq autres lignes voisines) : les prix 801 a 809 de 2025 ne sont plus dans ARTICLE.</summary>
    private static async Task AuTarifAsync(SqlConnection v2, List<Dictionary<string, object?>> articles, List<Dictionary<string, object?>> factures, DateTime jour, bool vraie)
    {
        decimal N(Dictionary<string, object?> l, string c) => l.GetValueOrDefault(c) is { } v ? Convert.ToDecimal(v, CultureInfo.InvariantCulture) : 0;
        var total = articles.Sum(a => N(a, "ARTUT_MONTANT_TTC"));
        foreach (var f in factures)
        {
            var ttc = N(f, "FACTU_MONTANT_TTC");
            if (ttc != 0) f["FACTU_MONTANT_TVA"] = "TAUX " + Math.Round(N(f, "FACTU_MONTANT_TVA") / ttc, 1).ToString(CultureInfo.InvariantCulture);
            if (Math.Abs(ttc - total) <= Math.Max(0.03m, articles.Count * 0.005m)) // un demi-centime d'arrondi par ligne (6722119 : 0,04 sur 31 lignes)
                f["FACTU_MONTANT_TTC"] = "SOMME DES LIGNES";
        }
        foreach (var a in articles)
        {
            var (code, prix, quantite, ttc) = (T(a, "ARTUT_CODE_ARTICLE"), N(a, "ARTUT_PRIX_UHT"), N(a, "ARTUT_QUANTITE"), N(a, "ARTUT_MONTANT_TTC"));
            if (prix == 0) continue;
            var tarif = (await LireAsync(v2, "SELECT TOP (1) ARTCL_PRIX_UHT AS p FROM dbo.ARTICLE WHERE ARTCL_CODE_ARTICLE_RIG = @c AND ARTCL_STATUT = 'A' AND ARTCL_DATE_APPLICATION <= @j ORDER BY ARTCL_DATE_APPLICATION DESC",
                ("@c", code), ("@j", jour))).FirstOrDefault();
            var auTarif = tarif is not null && Math.Abs(N(tarif, "p") - prix) < 0.005m
                || vraie && Convert.ToInt32((await LireAsync(v2, "SELECT COUNT(*) AS n FROM dbo.ARTICLE_UTILISE WHERE ARTUT_ID_ARTUT BETWEEN @i - 10000 AND @i + 10000 AND ARTUT_CODE_ARTICLE = @c AND ABS(ARTUT_PRIX_UHT - @p) < 0.005",
                    ("@i", a["ARTUT_ID_ARTUT"]), ("@c", code), ("@p", prix))).Single()["n"], CultureInfo.InvariantCulture) > 5;
            if (!auTarif) continue;
            a["ARTUT_PRIX_UHT"] = "AU TARIF";
            if (quantite != 0) a["ARTUT_MONTANT_TTC"] = "PRIX x " + Math.Round(ttc / (prix * quantite), 1).ToString(CultureInfo.InvariantCulture);
        }
    }

    /// <summary>L'affranchissement 801 d'une reclamation : RIG v2 le facturait jusqu'au cahier de juillet 2025 (1 792 des 1 795 reclamations
    /// d'immatriculation de D2500 a D2515, 240 des 295 de D2516 a D2518, une seule des 2 638 depuis D2519). La V3 suit la regle d'aujourd'hui : la ligne est retiree de la comparaison, et dite.</summary>
    private static bool AncienAffranchissement(Dictionary<string, object?> article, List<Dictionary<string, object?>> articles) =>
        T(article, "ARTUT_CODE_ARTICLE") == "801" && string.CompareOrdinal(T(article, "ARTUT_NUM_DEMANDE"), "D2519") < 0 && articles.Any(a => T(a, "ARTUT_CODE_ARTICLE").EndsWith("-RCREJ", StringComparison.Ordinal));

    private static bool RetirerAffranchissement(List<Dictionary<string, object?>> articles)
    {
        var anciens = articles.Where(a => AncienAffranchissement(a, articles)).ToList();
        foreach (var a in anciens) articles.Remove(a);
        return anciens.Count > 0;
    }

    /// <summary>Les reclamations de la demande, jouees avant sa validation ; rend leur nombre. Les frais que l'agent a changes (une reclamation offerte : « 24-RCREJ » x 2 et « 24-1 » x 1 pour 6529160)
    /// se resaisissent dans « Facturation › Articles », comme il l'a fait.</summary>
    private static async Task<int> ReclamerAsync(HttpClient http, string route, JsonSerializerOptions json, SqlConnection v2, Dictionary<string, object?> d, Dictionary<string, string> valeurs, TextWriter sortie)
    {
        var n = Convert.ToInt32((await LireAsync(v2, "SELECT COUNT(*) AS n FROM dbo.EVENEMENT_ATTENDU JOIN dbo.EVENEMENT_ATTENDU_DETAIL ON EVATDT_ID_EVNAT = EVNAT_ID_EVNAT WHERE EVNAT_ID_DMND = @d AND EVATDT_ETAT_DEMANDE = 'N'",
            ("@d", d["DMND_ID_DMND"]))).Single()["n"], CultureInfo.InvariantCulture);
        for (var i = 0; i < n; i++)
        {
            var decision = valeurs.Where(v => v.Key.StartsWith("Demande reçue ›", StringComparison.Ordinal) || v.Key is "Entreprise › Dénomination" or "Facturation › Client à facturer").ToDictionary(v => v.Key, v => v.Value);
            (decision["Réclamation ou refus › Décision"], decision["Réclamation ou refus › Code du motif"], decision["Réclamation ou refus › Motif"]) = ("Réclamer", "9LIB", "Pièce à compléter.");
            if (i > 0) decision["Réclamation ou refus › Date de réception"] = Jour(DateTime.Today);
            using var r = await http.PostAsJsonAsync(route, new GesteEcran(TypeGeste.Creer, [], decision), json);
            sortie.WriteLine($"  reclamation d'abord : {(int)r.StatusCode} {(r.IsSuccessStatusCode ? "" : await r.Content.ReadAsStringAsync())}");
        }
        if (n > 0) valeurs["Réclamation ou refus › Date de réception"] = Jour(DateTime.Today);
        var articles = await LireAsync(v2, "SELECT ARTUT_NUM_DEMANDE, ARTUT_CODE_ARTICLE, ARTUT_QUANTITE, ARTUT_COMMENTAIRE FROM dbo.ARTICLE_UTILISE WHERE ARTUT_NUM_DEMANDE = @n ORDER BY ARTUT_ID_ARTUT", ("@n", d["DMND_NUM_DEMANDE"]));
        int Quantite(params string[] codes) => articles.Where(a => codes.Contains(T(a, "ARTUT_CODE_ARTICLE"))).Sum(a => Convert.ToInt32(a["ARTUT_QUANTITE"], CultureInfo.InvariantCulture));
        // Un titre apporte sa composition (« BEIMM » le 84-1) : ses composants ne se saisissent pas, l'ecran les affiche sous lui.
        var composants = (await LireAsync(v2, """
            SELECT DISTINCT RTRIM(p.ARTCL_CODE_ARTICLE_RIG) + '>' + RTRIM(f.ARTCL_CODE_ARTICLE_RIG) AS lien FROM dbo.ARTICLE_COMPOSITION AS c JOIN dbo.ARTICLE AS p ON p.ARTCL_ID_ARTCL = c.X_ARTCP_ID_ARTCL_PERE
            JOIN dbo.ARTICLE AS f ON f.ARTCL_ID_ARTCL = c.X_ARTCP_ID_ARTCL_FILS
            """)).Select(x => T(x, "lien")).ToHashSet();
        bool Compose(int i) => Enumerable.Range(0, i).Any(k => composants.Contains($"{T(articles[k], "ARTUT_CODE_ARTICLE")}>{T(articles[i], "ARTUT_CODE_ARTICLE")}"));
        if (articles.Count > 0 && (Quantite("24-RCREJ", "26-RCREJ") != n || Quantite("24-1", "26-1") != n))
        {
            valeurs["Facturation › Articles"] = string.Join("\n", articles.Where((a, i) => !Compose(i) && !AncienAffranchissement(a, articles)).Select(a =>
                (T(a, "ARTUT_CODE_ARTICLE") is ['2', '4', .. var suite] ? "26" + suite : T(a, "ARTUT_CODE_ARTICLE")) + $" x {T(a, "ARTUT_QUANTITE")}"
                + (T(a, "ARTUT_COMMENTAIRE") is { Length: > 0 } c ? $" · commentaire : {c}" : "")));
            sortie.WriteLine($"  frais de reclamation changes par l'agent ({n} reclamation(s)) : ses articles sont resaisis.");
        }
        return n;
    }
}
