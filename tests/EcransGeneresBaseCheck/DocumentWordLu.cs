using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Xml.Linq;

// Le DOCUMENT WORD (.docx) range en GED par « Editer le résultat » (EcrivainListeDeliberes.RangerAsync), relu en LIGNES par le banc SANS le code
// qui l'ecrit : l'archive ZIP de la GED (une seule entree : le .docx), puis les parties XML du .docx lues comme Word les trouve (WordprocessingML,
// ECMA-376 Part 1 ; relations, Part 2). Ce que les lignes disent, dans l'ordre du document :
//   - chaque paragraphe de l'en-tete de page (la partie que word/_rels/document.xml.rels designe comme en-tete) ;
//   - puis, dans le corps, chaque paragraphe et chaque ligne du tableau, ses cellules separees par « | » (une cellule vide reste vide).
// Les paragraphes sans texte ne comptent pas. « nom » : le nom de l'entree de l'archive (GDRG_NOM_FICHIER).
static class DocumentWordLu
{
    static readonly XNamespace W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
    static readonly XNamespace P = "http://schemas.openxmlformats.org/package/2006/relationships";

    public static string[] Lignes(byte[] archive, out string nom)
    {
        using var ged = new ZipArchive(new MemoryStream(archive), ZipArchiveMode.Read);
        if (ged.Entries.Count != 1) throw new InvalidDataException($"la GED porte {ged.Entries.Count} fichiers, un seul .docx est attendu");
        nom = ged.Entries[0].Name;
        byte[] docx;
        using (var flux = ged.Entries[0].Open())
        using (var copie = new MemoryStream())
        {
            flux.CopyTo(copie);
            docx = copie.ToArray();
        }
        using var paquet = new ZipArchive(new MemoryStream(docx), ZipArchiveMode.Read);
        XDocument Lire(string chemin)
        {
            using var f = (paquet.GetEntry(chemin) ?? throw new InvalidDataException($"partie absente du .docx : {chemin}")).Open();
            return XDocument.Load(f);
        }

        var relations = Lire("word/_rels/document.xml.rels").Root!;
        var entete = relations.Elements(P + "Relationship").Single(e => (e.Attribute("Type")?.Value ?? "").EndsWith("/header", StringComparison.Ordinal));
        var lignes = new List<string>();
        lignes.AddRange(Lire("word/" + entete.Attribute("Target")!.Value).Root!.Elements(W + "p").Select(Texte));
        foreach (var element in Lire("word/document.xml").Root!.Element(W + "body")!.Elements())
        {
            if (element.Name == W + "p") lignes.Add(Texte(element));
            else if (element.Name == W + "tbl")
                foreach (var ligne in element.Elements(W + "tr"))
                    lignes.Add(string.Join("|", ligne.Elements(W + "tc").Select(Texte)));
        }
        return lignes.Where(l => l.Length > 0).ToArray();
    }

    /// <summary>Le texte d'un paragraphe ou d'une cellule : ses morceaux (w:t), dans l'ordre.</summary>
    private static string Texte(XElement e) => string.Concat(e.Descendants(W + "t").Select(t => t.Value));
}
