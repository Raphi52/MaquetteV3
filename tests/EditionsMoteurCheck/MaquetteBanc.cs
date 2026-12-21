using System.IO;
using System.IO.Compression;
using System.Security;
using System.Text;

namespace EditionsMoteurCheck;

/// <summary>
/// Une MAQUETTE WORD ecrite par le banc, au format des maquettes .docx de RIG v2 (champs MERGEFIELD complexes, leur code parfois coupe en
/// plusieurs courses comme « MERGEFIELD AffichagePC » « - » « InfosPC »..., regions TableStart / TableEnd, en-tetes et pieds) : chaque
/// regle de fusion et de mise en page a son morceau, et son texte attendu dans le PDF.
/// </summary>
internal static class MaquetteBanc
{
    private const string NsW = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
    private const string NsR = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    /// <summary>Un champ de fusion complexe ; <paramref name="morceaux"/> : son nom coupe en courses de code, comme les maquettes de RIG v2.</summary>
    internal static string Champ(string nom, params string[] morceaux)
    {
        var codes = morceaux.Length == 0 ? [$" MERGEFIELD {nom} \\* MERGEFORMAT "] : morceaux.Prepend("MERGEFIELD ").ToArray();
        return "<w:r><w:fldChar w:fldCharType=\"begin\"/></w:r>"
               + string.Concat(codes.Select(c => $"<w:r><w:instrText xml:space=\"preserve\">{Xml(c)}</w:instrText></w:r>"))
               + "<w:r><w:fldChar w:fldCharType=\"separate\"/></w:r>"
               + $"<w:r><w:rPr><w:b/></w:rPr><w:t>[-{Xml(nom)}-]</w:t></w:r><w:r><w:fldChar w:fldCharType=\"end\"/></w:r>";
    }

    /// <summary>Un champ simple (w:fldSimple).</summary>
    internal static string Simple(string nom) => $"<w:fldSimple w:instr=\" MERGEFIELD {Xml(nom)} \"><w:r><w:t>«{Xml(nom)}»</w:t></w:r></w:fldSimple>";

    /// <summary>Un champ PAGE ou NUMPAGES.</summary>
    internal static string Page(string code)
        => "<w:r><w:fldChar w:fldCharType=\"begin\"/></w:r>" + $"<w:r><w:instrText xml:space=\"preserve\"> {code} </w:instrText></w:r>"
           + "<w:r><w:fldChar w:fldCharType=\"separate\"/></w:r><w:r><w:t>9</w:t></w:r><w:r><w:fldChar w:fldCharType=\"end\"/></w:r>";

    internal static string T(string texte) => $"<w:r><w:t xml:space=\"preserve\">{Xml(texte)}</w:t></w:r>";

    internal static string P(string contenu, string? alignement = null)
        => "<w:p>" + (alignement is null ? "" : $"<w:pPr><w:jc w:val=\"{alignement}\"/></w:pPr>") + contenu + "</w:p>";

    internal static string Image(string rid, int largeurEmu, int hauteurEmu)
        => "<w:r><w:drawing><wp:inline xmlns:wp=\"http://schemas.openxmlformats.org/drawingml/2006/wordprocessingDrawing\">"
           + $"<wp:extent cx=\"{largeurEmu}\" cy=\"{hauteurEmu}\"/><wp:docPr id=\"1\" name=\"Logo\"/>"
           + "<a:graphic xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\"><a:graphicData uri=\"http://schemas.openxmlformats.org/drawingml/2006/picture\">"
           + "<pic:pic xmlns:pic=\"http://schemas.openxmlformats.org/drawingml/2006/picture\"><pic:blipFill>"
           + $"<a:blip r:embed=\"{rid}\"/></pic:blipFill></pic:pic></a:graphicData></a:graphic></wp:inline></w:drawing></w:r>";

    private static string Xml(string s) => SecurityElement.Escape(s) ?? "";

    /// <summary>
    /// La maquette .docx : <paramref name="corps"/> (des w:p et w:tbl), un en-tete de premiere page et un en-tete des suivantes (w:titlePg), un
    /// pied commun ; <paramref name="image"/> : une image en ligne (relation rIdImage).
    /// </summary>
    internal static byte[] Docx(string corps, string enTetePremiere, string enTeteSuivantes, string pied, byte[]? image = null)
    {
        using var memoire = new MemoryStream();
        using (var zip = new ZipArchive(memoire, ZipArchiveMode.Create, leaveOpen: true))
        {
            void Partie(string nom, string contenu)
            {
                using var e = zip.CreateEntry(nom).Open();
                e.Write(Encoding.UTF8.GetBytes(contenu));
            }
            Partie("[Content_Types].xml", """
                <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
                <Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">
                <Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>
                <Default Extension="xml" ContentType="application/xml"/><Default Extension="png" ContentType="image/png"/>
                <Override PartName="/word/document.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml"/>
                </Types>
                """);
            Partie("_rels/.rels", """
                <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
                <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
                <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="word/document.xml"/>
                </Relationships>
                """);
            Partie("word/_rels/document.xml.rels", $"""
                <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
                <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
                <Relationship Id="rIdStyles" Type="{NsR}/styles" Target="styles.xml"/>
                <Relationship Id="rIdH1" Type="{NsR}/header" Target="header1.xml"/>
                <Relationship Id="rIdH2" Type="{NsR}/header" Target="header2.xml"/>
                <Relationship Id="rIdF1" Type="{NsR}/footer" Target="footer1.xml"/>
                <Relationship Id="rIdImage" Type="{NsR}/image" Target="media/image1.png"/>
                </Relationships>
                """);
            Partie("word/styles.xml", $"""
                <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
                <w:styles xmlns:w="{NsW}"><w:docDefaults><w:rPrDefault><w:rPr><w:rFonts w:ascii="Times New Roman" w:hAnsi="Times New Roman"/>
                <w:sz w:val="22"/></w:rPr></w:rPrDefault></w:docDefaults>
                <w:style w:type="paragraph" w:default="1" w:styleId="Normal"><w:name w:val="Normal"/><w:pPr><w:spacing w:after="60"/></w:pPr></w:style>
                <w:style w:type="table" w:styleId="Grille"><w:name w:val="Table Grid"/><w:tblPr><w:tblBorders>
                <w:top w:val="single" w:sz="4"/><w:left w:val="single" w:sz="4"/><w:bottom w:val="single" w:sz="4"/><w:right w:val="single" w:sz="4"/>
                <w:insideH w:val="single" w:sz="4"/><w:insideV w:val="single" w:sz="4"/></w:tblBorders></w:tblPr></w:style>
                </w:styles>
                """);
            string Racine(string nom, string contenu) => $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><w:{nom} xmlns:w="{NsW}" xmlns:r="{NsR}">{contenu}</w:{nom}>""";
            Partie("word/header1.xml", Racine("hdr", enTetePremiere));
            Partie("word/header2.xml", Racine("hdr", enTeteSuivantes));
            Partie("word/footer1.xml", Racine("ftr", pied));
            Partie("word/document.xml", Racine("document", "<w:body>" + corps
                + """<w:sectPr><w:headerReference w:type="first" r:id="rIdH1"/><w:headerReference w:type="default" r:id="rIdH2"/>"""
                + """<w:footerReference w:type="default" r:id="rIdF1"/><w:footerReference w:type="first" r:id="rIdF1"/>"""
                + """<w:pgSz w:w="11906" w:h="16838"/><w:pgMar w:top="1417" w:right="1417" w:bottom="1417" w:left="1417" w:header="708" w:footer="708"/>"""
                + "<w:titlePg/></w:sectPr></w:body>"));
            if (image is not null)
            {
                using var e = zip.CreateEntry("word/media/image1.png").Open();
                e.Write(image);
            }
        }
        return memoire.ToArray();
    }

    /// <summary>Une image PNG de 8 x 8 pixels rouges, ecrite octet par octet (signature, IHDR, IDAT zlib non compresse, IEND).</summary>
    internal static byte[] PngRouge()
    {
        const int cote = 8;
        var brut = new List<byte>();
        for (var y = 0; y < cote; y++)
        {
            brut.Add(0);
            for (var x = 0; x < cote; x++) brut.AddRange([0xDC, 0x14, 0x3C]);
        }
        var donnees = brut.ToArray();
        var zlib = new List<byte> { 0x78, 0x01, 0x01, (byte)(donnees.Length & 0xFF), (byte)(donnees.Length >> 8),
                                    (byte)(~donnees.Length & 0xFF), (byte)((~donnees.Length >> 8) & 0xFF) };
        zlib.AddRange(donnees);
        uint a = 1, b = 0;
        foreach (var o in donnees) { a = (a + o) % 65521; b = (b + a) % 65521; }
        zlib.AddRange(GrosBout((b << 16) | a));
        var png = new List<byte> { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };
        png.AddRange(Bloc("IHDR", [.. GrosBout(cote), .. GrosBout(cote), 8, 2, 0, 0, 0]));
        png.AddRange(Bloc("IDAT", [.. zlib]));
        png.AddRange(Bloc("IEND", []));
        return [.. png];
    }

    private static byte[] GrosBout(uint v) => [(byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v];

    private static byte[] Bloc(string type, byte[] donnees)
    {
        var tete = Encoding.ASCII.GetBytes(type);
        var crc = Crc([.. tete, .. donnees]);
        return [.. GrosBout((uint)donnees.Length), .. tete, .. donnees, .. GrosBout(crc)];
    }

    private static uint Crc(byte[] octets)
    {
        var c = 0xFFFFFFFFu;
        foreach (var o in octets)
        {
            c ^= o;
            for (var k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
        }
        return c ^ 0xFFFFFFFFu;
    }
}
