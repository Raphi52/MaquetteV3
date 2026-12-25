using System.Globalization;
using Microsoft.Data.SqlClient;

namespace RigV3.Repetition;

/// <summary>
/// CE QUE L'AGENT AVAIT SAISI OU COCHE DANS UNE MODIFICATION D'AFFAIRE OU DE PROCEDURE (MJUD, MPC), relu sur ce que RIG v2 a enregistre et mis en forme pour les champs de l'ecran de la V3
/// (lot 38 du plan-9ec7f16d, 25/12/2026) ; et les ecarts que l'outil excuse lui-meme, chacun par un fait lu dans la base, jamais par un numero de demande.
/// </summary>
internal static partial class RejouerFormalite
{
    /// <summary>L'evenement que la piece envoyee par la demande documente (VGIDX_ID_EVNPR) : RIG v2 ne lie la demande a l'evenement que s'il a sa propre edition.</summary>
    private static async Task<int?> EvenementDeLaPieceAsync(SqlConnection v2, Dictionary<string, object?> d)
        => (await LireAsync(v2, """
            SELECT TOP (1) x.VGIDX_ID_EVNPR AS e FROM dbo.DEMANDE_EDITION JOIN dbo.VIDIGED_INDEX AS x ON x.VGIDX_ID_VGIDX = TRY_CONVERT(int, DMNED_VALEUR_ID_SOURCE)
            WHERE DMNED_ID_DMND = @d AND DMNED_CODE_ENTITE_SOURCE = 'VIDIGED_INDEX' AND x.VGIDX_ID_EVNPR IS NOT NULL
            """, ("@d", d["DMND_ID_DMND"]))).FirstOrDefault()?["e"] as int?;

    /// <summary>Le texte de l'evenement, sa date decalee comme l'evenement lui-meme.</summary>
    private static string TexteAuJour(Dictionary<string, object?> evenement, DateTime jour)
        => evenement["EVNPR_DATE"] is not DateTime date ? T(evenement, "EVNPR_TEXTE")
            : T(evenement, "EVNPR_TEXTE").Replace(date.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture), (DateTime.Today + (date.Date - jour)).ToString("dd/MM/yyyy", CultureInfo.InvariantCulture), StringComparison.Ordinal);

    /// <summary>Les destinataires des editions de la demande nees de <paramref name="source"/>, un par ligne « CODE/valeur » ; le document interne seul : vide (c'est celui que l'ecran propose).</summary>
    private static async Task<string> DestinatairesAsync(SqlConnection v2, Dictionary<string, object?> d, string source)
    {
        var lignes = (await LireAsync(v2, "SELECT ISNULL(DMNED_CODE_ENTITE_DESTINATAIRE, '') AS c, ISNULL(DMNED_VALEUR_ID_DESTINATAIRE, '') AS v FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMND = @d AND DMNED_CODE_ENTITE_SOURCE = @s ORDER BY DMNED_ID_DMNED",
            ("@d", d["DMND_ID_DMND"]), ("@s", source))).Select(x => T(x, "c").Length == 0 ? "DI" : T(x, "v").Length == 0 ? T(x, "c") : $"{T(x, "c")}/{T(x, "v")}").Distinct().ToList();
        return lignes is ["DI"] ? "" : string.Join("\n", lignes);
    }

    /// <summary>La piece que l'agent avait numerisee : remise dans la file des documents scannes de la V3 (un PDF vide, meme nom, meme date), avec les destinataires qu'elle a eus.</summary>
    private static async Task<(string Numero, string Destinataires)> PieceASaisirAsync(SqlConnection v2, SqlConnection v3, Dictionary<string, object?> d)
    {
        if ((await LireAsync(v2, "SELECT TOP (1) DMNED_LIBELLE_DOCUMENT AS l FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMND = @d AND DMNED_CODE_ENTITE_SOURCE = 'VIDIGED_INDEX' ORDER BY DMNED_ID_DMNED", ("@d", d["DMND_ID_DMND"]))).FirstOrDefault() is not { } piece) return ("", "");
        var libelle = T(piece, "l");
        var (nom, creation) = libelle.Length > 20 && DateTime.TryParseExact(libelle[^19..], "dd/MM/yyyy HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var lue) ? (libelle[..^20], lue) : (libelle, DateTime.Today);
        await ExecuterSqlAsync(v3, """
            INSERT INTO v2.DOCUMENT_OCERISE (DOCOC_FICHIER, DOCOC_NOM_FICHIER, DOCOC_DATE_CREATION, DOCOC_IS_LIE_OCR_DIFFERE)
            VALUES (CONVERT(varbinary(max), '%PDF-1.4 rejeu'), @n, @c, 0)
            """, ("@n", nom), ("@c", creation));
        var numero = (await LireAsync(v3, "SELECT MAX(DOCOC_ID_DOCOC) AS i FROM v2.DOCUMENT_OCERISE")).Single()["i"];
        return (Convert.ToString(numero, CultureInfo.InvariantCulture)!, await DestinatairesAsync(v2, d, "VIDIGED_INDEX"));
    }

    /// <summary>Le code d'un article a la periode d'aujourd'hui (« 24-23 » devient « 26-23 »).</summary>
    private static string CodeDuJour(string code) => code is ['2', '4', '-', .. var suite] ? "26-" + suite : code;

    /// <summary>Les articles de RIG v2, un par ligne ; la composition d'un titre est ressaisie (« = code x quantité ») quand elle differe de celle d'aujourd'hui : l'agent y met le nombre de notifications, et
    /// les compositions ont change depuis (l'affranchissement 801 en est sorti). Ce qui est corrige est dit.</summary>
    private static async Task<string> ArticlesASaisirAsync(SqlConnection v3, List<Dictionary<string, object?>> articles, TextWriter sortie)
    {
        var lignes = new List<string>();
        foreach (var a in articles.Where(a => a["ARTUT_ID_TITRE_LIE"] is null or 0))
        {
            lignes.Add($"{CodeDuJour(T(a, "ARTUT_CODE_ARTICLE"))} x {T(a, "ARTUT_QUANTITE")}" + (T(a, "ARTUT_COMMENTAIRE") is { Length: > 0 } c ? $" · commentaire : {c}" : ""));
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

    private static Func<string, string, string, Dictionary<string, object?>, string?>? _excuserAffaire;

    private sealed class FinDesExcuses : IDisposable { public void Dispose() => _excuserAffaire = null; }

    /// <summary>
    /// LES EXCUSES CALCULEES, les memes pour toutes les demandes :
    ///   - le XML de la facture en GED : RIG v2 ne le range que depuis le 09/03/2026 (lot 35, D14) ;
    ///   - « PM » devant le nom du client facture : sa civilite a ete videe depuis dans la base, la V3 lit celle d'aujourd'hui.
    /// </summary>
    private static async Task<IDisposable> ExcuserAffaireAsync(SqlConnection v3, Dictionary<string, object?> d, DateTime jour)
    {
        var sansCivilite = (await LireAsync(v3, "SELECT c.Nom AS n FROM v2.FACTURE AS f JOIN rec.Client AS c ON c.Id = f.FACTU_ID_CLIEN WHERE f.FACTU_NUM_DEMANDE = @n AND ISNULL(c.Civilite, '') = ''", ("@n", d["DMND_NUM_DEMANDE"]))).Count > 0;
        _excuserAffaire = (colonne, p, q, _) => colonne switch
        {
            "FACTU_NUMERO_GED_DONNEES_XML" when p.Length == 0 && jour < new DateTime(2026, 3, 9) => "RIG v2 range le XML des factures depuis le 09/03/2026",
            "FACTU_DESIGNATION_FACTURATION" when sansCivilite && p == "PM " + q => "la civilite du client a ete videe depuis",
            _ => null,
        };
        return new FinDesExcuses();
    }
}
