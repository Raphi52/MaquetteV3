using System.IO.Compression;
using System.Net;
using System.Text;
using System.Xml;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.Editions;

/// <summary>
/// LES EDITIONS « FUSION_ASPOSE » DE RIG v2 (listes Word de la section 2 d'editions.md : LOT2_CCREAN_LST_CONT, LOT2_CLOT_RECAP, LOT2_JUG_CO_LST_DOSS,
/// LOT2_SDCA_1_LST_DOSS, LOT2_SRBE_1_LST_DOSS, LOT2_SURVBOD_LST_CQ...), fabriquees par la V3 (lot 4 du plan-e9308773, 19/12/2026). Le processus qui
/// pose l'edition ecrit ses donnees dans un flux XML « DemandeEditionAspose » (DemandeEdition.CreateDemandeEditionForDocWord, RigMetier\Edition\
/// DemandeEdition.cs:729-760 ; AsposeHelper.ToXML) range en GED (DMNED_NUM_DOCUMENT_FLUX) ; le service d'edition de RIG v2 le fusionne ensuite
/// avec la maquette .docx de la GED (MAQUETTE.MQTT_NUM_DOCUMENT) : RigEditionLot2\Generation\PlugIn_G_FUSION_ASPOSE.cs, qui lit le flux en ANSI
/// (Encoding.Default), en tire les champs simples (ChampsSimples/item : cle, valeur decodee) et UNE source de tableau (le premier
/// ChampsTableaux/items : une zone du nom de son attribut « name », un enregistrement par element de ce nom, ses attributs decodes ;
/// GeneriqueXmlMergeDataSource), puis fusionne (AmiAsposeWord.FusionnerChampsSimples puis FusionnerChampsTableaux) et range le .docx.
/// La V3 fait cette generation depuis sa base (maquette et flux de v2.GED_RIG) avec <see cref="FusionDocx"/>. Les ecrans de la V3 qui posent
/// ces listes ecrivent deja leur flux (EditionsV2.DemandeEditionWordAsync, xmlFlux) ; une edition posee par RIG v2 porte le sien.
/// Fidelite voulue : GeneriqueXmlMergeDataSource.GetChildDataSource cherche « ./items[name='X'] » (un ELEMENT name, jamais ecrit) : une zone
/// imbriquee ne recoit jamais de donnees et le nettoyage la retire ; la V3 fait de meme (aucune sous-zone).
/// Banc : tests\EditionsCheck\DocumentsWord.cs (la fusion de la V3 sur le flux de RIG v2, mot a mot contre le document de RIG v2).
/// </summary>
public static class FusionAspose
{
    public const string TypeGeneration = "FUSION_ASPOSE";

    private static Encoding Ansi => MoteurModelesHtml.Ansi;

    /// <summary>Les donnees d'un flux « DemandeEditionAspose » (AsposeHelper.FromXML).</summary>
    public static FusionDocx.Donnees Donnees(string xml)
    {
        var doc = new XmlDocument();
        doc.LoadXml(xml);
        var donnees = new FusionDocx.Donnees();
        if (doc.SelectSingleNode("//DemandeEditionAspose/ChampsSimples") is { } simples)
            foreach (XmlElement item in simples.SelectNodes("./item")!)
                donnees.Avec(item.GetAttribute("key"), WebUtility.HtmlDecode(item.GetAttribute("value")));
        if (doc.SelectSingleNode("//DemandeEditionAspose/ChampsTableaux/items") is XmlElement items && items.GetAttribute("name") is { Length: > 0 } nom)
        {
            var enregistrements = new List<FusionDocx.Donnees>();
            foreach (XmlElement e in items.SelectNodes("./" + nom)!)
            {
                var enr = new FusionDocx.Donnees();
                foreach (XmlAttribute a in e.Attributes) enr.Avec(a.Name, WebUtility.HtmlDecode(a.Value));
                enregistrements.Add(enr);
            }
            donnees.Zone(nom, enregistrements);
        }
        return donnees;
    }

    /// <summary>La maquette <paramref name="maquette"/> (.docx) fusionnee avec le flux <paramref name="xml"/>.</summary>
    public static byte[] Fusionner(byte[] maquette, string xml) => FusionDocx.Fusionner(maquette, Donnees(xml));

    /// <summary>Le flux d'une archive de la GED : son entree (ou le fichier) lue en ANSI, comme PlugIn_G_FUSION_ASPOSE (File.ReadAllText, Encoding.Default).</summary>
    public static string? Flux(byte[] fichier)
    {
        if (fichier is not [(byte)'P', (byte)'K', ..]) return Ansi.GetString(fichier);
        using var zip = new ZipArchive(new MemoryStream(fichier), ZipArchiveMode.Read);
        var e = zip.Entries.FirstOrDefault(x => x.Length > 0);
        if (e is null) return null;
        using var s = e.Open();
        using var m = new MemoryStream();
        s.CopyTo(m);
        return Ansi.GetString(m.ToArray());
    }

    /// <summary>La maquette .docx de <paramref name="code"/> dans la base V3 (v2.MAQUETTE.MQTT_NUM_DOCUMENT, v2.GED_RIG) ; null sans elle.</summary>
    public static async Task<byte[]?> MaquetteAsync(SqlConnection cn, string code, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            SELECT g.GDRG_FICHIER FROM v2.MAQUETTE AS m JOIN v2.GED_RIG AS g ON g.GDRG_NUM_DOCUMENT = m.MQTT_NUM_DOCUMENT WHERE m.MQTT_CODE_MAQUETTE = @m
            """, cn);
        cmd.Parameters.AddWithValue("@m", code);
        return await cmd.ExecuteScalarAsync(ct) is byte[] fichier ? BordereauNumerisation.Docx(fichier) : null;
    }

    /// <summary>Le document d'une edition FUSION_ASPOSE que RIG v2 n'a pas produite, fabrique depuis la base V3 (sa maquette, son flux) ; null si ce
    /// n'en est pas une, ou si sa maquette ou son flux manquent.</summary>
    public static async Task<DocumentEdition?> DocumentAsync(SqlConnection cn, int idEdition, CancellationToken ct)
    {
        var e = await FluxModelesHtml.LigneAsync(cn, """
            SELECT ISNULL(de.DMNED_CODE_MAQUETTE, '') AS Maquette, ISNULL(de.DMNED_LIBELLE_DOCUMENT, '') AS Libelle, g.GDRG_FICHIER AS Flux
            FROM v2.DEMANDE_EDITION AS de JOIN v2.GED_RIG AS g ON g.GDRG_NUM_DOCUMENT = de.DMNED_NUM_DOCUMENT_FLUX
            WHERE de.DMNED_ID_DMNED = @id AND de.DMNED_TYPE_GENERATION = @t AND de.DMNED_NUM_DOCUMENT_EDITION IS NULL
            """, ct, ("@id", idEdition), ("@t", TypeGeneration));
        if (e?["Flux"] is not byte[] fichier || Flux(fichier) is not { } xml) return null;
        var code = ((string)e["Maquette"]!).Trim();
        if (await MaquetteAsync(cn, code, ct) is not { } maquette) return null;
        byte[] docx;
        try { docx = Fusionner(maquette, xml); }
        catch (XmlException) { return null; }
        var libelle = ((string)e["Libelle"]!).Trim();
        return new DocumentEdition(Path.ChangeExtension(MoteurModelesHtml.NomFichier(libelle.Length > 0 ? libelle : code), ".docx"), null, docx);
    }

    /// <summary>Parmi <paramref name="ids"/>, les editions FUSION_ASPOSE non produites dont la base V3 porte le flux et la maquette .docx.</summary>
    public static async Task<IReadOnlyCollection<int>> FabricablesAsync(SqlConnection cn, IReadOnlyCollection<int> ids, CancellationToken ct)
    {
        var fabricables = new List<int>();
        if (ids.Count == 0) return fabricables;
        var marques = ids.Select((_, i) => $"@e{i}").ToArray();
        await using var cmd = new SqlCommand($"""
            SELECT de.DMNED_ID_DMNED FROM v2.DEMANDE_EDITION AS de
            JOIN v2.GED_RIG AS f ON f.GDRG_NUM_DOCUMENT = de.DMNED_NUM_DOCUMENT_FLUX
            JOIN v2.MAQUETTE AS m ON m.MQTT_CODE_MAQUETTE = de.DMNED_CODE_MAQUETTE
            JOIN v2.GED_RIG AS g ON g.GDRG_NUM_DOCUMENT = m.MQTT_NUM_DOCUMENT
            WHERE de.DMNED_ID_DMNED IN ({string.Join(", ", marques)}) AND de.DMNED_NUM_DOCUMENT_EDITION IS NULL AND de.DMNED_TYPE_GENERATION = @t
            """, cn);
        var n = 0;
        foreach (var id in ids) cmd.Parameters.AddWithValue(marques[n++], id);
        cmd.Parameters.AddWithValue("@t", TypeGeneration);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) fabricables.Add(r.GetInt32(0));
        return fabricables;
    }
}
