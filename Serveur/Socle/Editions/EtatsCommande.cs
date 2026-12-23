using System.Text.RegularExpressions;
using System.Xml;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.Editions;

/// <summary>
/// LES ÉTATS POSÉS SANS PROCESSUS PAR LES COMMANDES (lot 5 du plan-9ec7f16d, 22/12/2026) : l'état d'endettement (RPT_ETAT_ENDETTEMENT), de faillite
/// (RPT_ETAT_FAILLITE) et de non-opposition (RPT_ETAT_NON_OPPOSIT), de type de génération REPORT_SQL. RIG v2 :
///   - l'extraction (RigEditionLot2\Extraction\PlugIn_E_REPORT_SQL.cs) ne lit la base que si la demande porte une requête (REQUETE_SQL ou SQL) ; ces trois états
///     n'en portent jamais : leur XML est « &lt;DOCUMENT&gt;&lt;/DOCUMENT&gt; », et tout ce qu'ils impriment est dans les paramètres de la demande d'édition ;
///   - la fusion (Fusion\FusionXML2HTML.cs) met chaque paramètre à la place de sa marque « &lt;!--REPORT_SQL.PARAMETRE:NOM--&gt; » dans le modèle, puis pose les balises du
///     greffe et les images comme pour les autres modèles (<see cref="MoteurModelesHtml"/>). La valeur est du HTML (ETAT_INSCRIPTION porte ses « &lt;br/&gt; ») :
///     elle n'est pas échappée.
/// Une demande qui porte une requête, ou un modèle à nœuds (« REPORT_SQL.NOEUD », « REPORT_SQL.VALEUR »), n'est pas reprise : le document n'est pas fabriqué.
/// </summary>
public static class EtatsCommande
{
    /// <summary>Le type de génération de ces états (DemandeEdition.eTypeGeneration.REPORT_SQL).</summary>
    public const string TypeGeneration = "REPORT_SQL";

    /// <summary>Les modèles repris : le banc tests/EditionsCheck/Inscriptions.cs les a comparés à RIG v2, XML et document.</summary>
    public static readonly IReadOnlyList<string> Modeles = ["RPT_ETAT_ENDETTEMENT", "RPT_ETAT_FAILLITE", "RPT_ETAT_NON_OPPOSIT", "RPT_JUGEMENT", "RPT_ORDONNANCE"];

    private static readonly Regex Parametre = new("<!--REPORT_SQL\\.PARAMETRE:([^>]+)-->", RegexOptions.CultureInvariant);

    private static bool Repris(string modele) => Modeles.Contains(modele.Trim(), StringComparer.OrdinalIgnoreCase);

    /// <summary>Le XML de l'état : un DOCUMENT vide ; null si la demande porte une requête.</summary>
    public static XmlDocument? Flux(MoteurModelesHtml.Edition e)
    {
        if (e.Parametres.ContainsKey("REQUETE_SQL") || e.Parametres.ContainsKey("SQL")) return null;
        var doc = new XmlDocument();
        doc.AppendChild(doc.CreateXmlDeclaration("1.0", "ISO-8859-1", null));
        doc.AppendChild(doc.CreateElement("DOCUMENT"));
        return doc;
    }

    /// <summary>Le modèle <paramref name="m"/>, ses marques remplacées par les paramètres de la demande ; une marque sans paramètre reste, un commentaire que Word ne montre pas.
    /// Null : un modèle à nœuds.</summary>
    public static MoteurModelesHtml.Modele? Remplir(MoteurModelesHtml.Modele m, IReadOnlyDictionary<string, string> parametres)
    {
        if ((m.Corps + m.Entete).Contains("<!--REPORT_SQL.NOEUD:", StringComparison.Ordinal) || (m.Corps + m.Entete).Contains("<!--REPORT_SQL.VALEUR:", StringComparison.Ordinal)) return null;
        return Poser(m, parametres);
    }

    /// <summary>FusionXML2HTML.fusionParametresEdition : chaque marque de parametre du modele, remplacee par sa valeur.</summary>
    internal static MoteurModelesHtml.Modele Poser(MoteurModelesHtml.Modele m, IReadOnlyDictionary<string, string> parametres)
    {
        var valeurs = new Dictionary<string, string>(parametres, StringComparer.OrdinalIgnoreCase);
        string Remplacer(string texte) => Parametre.Replace(texte, x => valeurs.TryGetValue(x.Groups[1].Value, out var v) ? Valeur(v) : x.Value);
        return m with { Corps = Remplacer(m.Corps), Entete = m.Entete is null ? null : Remplacer(m.Entete) };
    }

    /// <summary>FusionXML2HTML.formaterValeur.</summary>
    internal static string Valeur(string v)
    {
        foreach (var saut in new[] { ";cr;;lf;", ";lf;;cr;", ";lf;", ";cr;" }) v = v.Replace(saut, "<br/>", StringComparison.Ordinal);
        return v.Replace(new string(' ', 10), string.Concat(Enumerable.Repeat("&nbsp;", 10)), StringComparison.Ordinal);
    }

    /// <summary>Le document de l'édition <paramref name="id"/> si c'est un de ces états, daté de <paramref name="maintenant"/> (l'heure du greffe) ; null sinon.</summary>
    public static async Task<DocumentEdition?> DocumentAsync(SqlConnection cn, int id, DateTime maintenant, CancellationToken ct)
    {
        if (await MoteurModelesHtml.EditionAsync(cn, id, ct, type: TypeGeneration) is not { } e || !Repris(e.Maquette) || Flux(e) is not { } flux) return null;
        if (await MoteurModelesHtml.ModeleAsync(cn, e.Maquette, ct) is not { } modele || Remplir(modele, e.Parametres) is not { } m) return null;
        var d = MoteurModelesHtml.Fabriquer(m, flux, await MoteurModelesHtml.ContexteAsync(cn, e, maintenant, ct));
        return new DocumentEdition(MoteurModelesHtml.NomFichier(e.Libelle.Length > 0 ? e.Libelle : e.Maquette), null, d.Octets);
    }

    /// <summary>Parmi <paramref name="ids"/>, les états non produits que la V3 fabrique.</summary>
    public static async Task<IReadOnlyCollection<int>> FabricablesAsync(SqlConnection cn, IReadOnlyCollection<int> ids, CancellationToken ct)
    {
        var fabricables = new List<int>();
        if (ids.Count == 0) return fabricables;
        var marques = ids.Select((_, i) => $"@e{i}").ToArray();
        await using var cmd = new SqlCommand($"""
            SELECT DMNED_ID_DMNED, ISNULL(DMNED_CODE_MAQUETTE, '') FROM v2.DEMANDE_EDITION
            WHERE DMNED_ID_DMNED IN ({string.Join(", ", marques)}) AND DMNED_NUM_DOCUMENT_EDITION IS NULL AND DMNED_TYPE_GENERATION = '{TypeGeneration}'
            """, cn);
        var n = 0;
        foreach (var id in ids) cmd.Parameters.AddWithValue(marques[n++], id);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
            if (Repris(r.GetString(1))) fabricables.Add(r.GetInt32(0));
        return fabricables;
    }
}
