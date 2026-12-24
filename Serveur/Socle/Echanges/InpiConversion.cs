using System.Globalization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Serialization;

namespace RigV3.Serveur.Socle.Echanges;

/// <summary>
/// La réponse JSON de l'INPI devient le XML que RIG v2 en tirait (lot 15 du plan-9ec7f16d) : AmiJson.DeserializeJson (DataContractJsonSerializer,
/// apostrophes typographiques redressées) puis AmiSerialisation.SerializeObjetToString. Ce XML est celui des zips reçus et des colonnes
/// DMTLCF_XMLT, DMTDAS_XML_TECHNIQUE et DMTDCA_XMLT : comparé sur de vraies réponses gardées par RIG v2 (tests/EchangesCheck/InpiConnecteur.cs).
/// </summary>
public static partial class InpiConversion
{
    /// <summary>AmiString.CleanQuote (Bug 17438).</summary>
    public static string Redresser(string json) => json.Replace('\u2018', '\'').Replace('\u2019', '\'');

    public static T Objet<T>(string json) where T : class
    {
        using var flux = new MemoryStream(Encoding.UTF8.GetBytes(Redresser(json)));
        return new DataContractJsonSerializer(typeof(T)).ReadObject(flux) as T ?? throw new InvalidDataException("Réponse de l'INPI vide.");
    }

    /// <summary>Le XML relu puis réécrit, comme la V2 (Inpi.SaveToXml, puis InpiForma.GetFormality et SerializeObjetToString) : à la relecture, une
    /// liste absente devient une liste vide, et s'écrit (« &lt;anciensPrenoms /&gt; »).</summary>
    public static byte[] Xml(object objet)
    {
        using var lecteur = XmlReader.Create(new MemoryStream(Serialiser(objet)), new XmlReaderSettings { CheckCharacters = false });
        return Serialiser(new XmlSerializer(objet.GetType()).Deserialize(lecteur)!);
    }

    private static byte[] Serialiser(object objet)
    {
        var sansEspaces = new XmlSerializerNamespaces();
        sansEspaces.Add("", "");
        using var flux = new MemoryStream();
        using (var xml = XmlWriter.Create(flux, new XmlWriterSettings { Indent = true, NewLineChars = "\r\n", Encoding = new UTF8Encoding(false), CheckCharacters = false }))
            new XmlSerializer(objet.GetType()).Serialize(xml, objet, sansEspaces);
        return flux.ToArray();
    }

    /// <summary>Le nom d'une pièce dans le zip : sans accent, sans caractère interdit, coupé à 80, toujours « .pdf » (EdiInpiFormalite.CreateZipFile,
    /// « Controle du nom des pièces jointes » ; Inpi.TruncNomPieceJointe).</summary>
    public static string NomDePiece(string nom)
    {
        var lettres = string.Concat(nom.Normalize(NormalizationForm.FormD).Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)).Normalize(NormalizationForm.FormC);
        var propre = Path.GetFileNameWithoutExtension(Interdits().Replace(lettres, "_"));
        return (propre.Length > 80 ? propre[..80] : propre).TrimEnd('.', ' ') + ".pdf";
    }

    [GeneratedRegex(@"[^\u0020-\u00FF]|[\\/:*?""<>|]")]
    private static partial Regex Interdits();
}
