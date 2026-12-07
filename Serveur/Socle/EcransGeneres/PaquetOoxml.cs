using System.IO.Compression;
using System.Text;
using System.Xml;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// Le paquet OOXML des documents que la V3 écrit sans bibliothèque : ClasseurExcel.cs (.xlsx) et DocumentWord.cs (.docx). Un .xlsx et un
/// .docx sont un zip dont chaque entrée est une partie XML (ECMA-376 Part 2, Open Packaging Conventions) ; une seule écriture de partie
/// pour les deux formats, au lieu d'une copie par format.
/// </summary>
internal static class PaquetOoxml
{
    /// <summary>Écrit la partie <paramref name="chemin"/> du zip : XML en UTF-8 sans marque d'ordre des octets, déclaration « standalone ».</summary>
    internal static void Partie(ZipArchive zip, string chemin, Action<XmlWriter> ecrire)
    {
        using var flux = zip.CreateEntry(chemin, CompressionLevel.Optimal).Open();
        using var x = XmlWriter.Create(flux, new XmlWriterSettings { Encoding = new UTF8Encoding(false), Indent = false });
        x.WriteStartDocument(standalone: true);
        ecrire(x);
        x.WriteEndDocument();
    }
}
