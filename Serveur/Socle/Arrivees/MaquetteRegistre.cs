using System.IO.Compression;
using System.Security;
using System.Text;

namespace RigV3.Serveur.Socle.Arrivees;

/// <summary>
/// LA MAQUETTE WORD DU REGISTRE DES ARRIVÉES (TRA-005, lot 6 du plan-78e3a1ea). RIG v2 n'a aucun état « registre des arrivées » (le titre de
/// sa fenêtre de saisie seulement : FORM_ARRIVEE.Designer.cs:55 ; aucune maquette ARRIVEE hors LOT2_ARRIVEE_1_IMP, le bordereau de
/// numérisation) : la V3 en donne une, au format des maquettes .docx des greffes, que le moteur commun fusionne (MoteurEditions, lot 1).
/// Posée dans la base du greffe (v2.MAQUETTE + v2.GED_RIG) à la première production si elle n'y est pas : un greffe qui la remplace par
/// la sienne (même code) garde la sienne.
///
/// SES CHAMPS (le flux de RegistreArrivees.Flux) : en tête, le greffe (TypeEtNomGreffeMin, valeur du greffe du moteur) et l'opération
/// « Criteres » de l'étape « Registre » (Periode, Filtres, Nombre, EditeLe, Par) ; puis une ligne de tableau par étape « Arrivee » (région
/// TableStart:Arrivee, champs Arrivee-Arrivee-&lt;ULT&gt;) ; au pied, « page X / Y ». Paysage A4.
/// </summary>
// fix-ok: pas un correctif -- une contre-épreuve du banc (champ de la maquette renommé) restaurée à l'identique (cmp), 20/12/2026.
internal static class MaquetteRegistre
{
    /// <summary>Le code de la maquette (v2.MAQUETTE.MQTT_CODE_MAQUETTE, 40 caractères au plus) et son libellé (32 au plus).</summary>
    internal const string Code = "RIGV3_REGISTRE_ARRIVEES", Libelle = "Registre des arrivées";

    /// <summary>Les colonnes du registre : titre, ULT de l'opération « Arrivee », largeur (vingtièmes de point).</summary>
    internal static readonly (string Titre, string Ult, int Largeur)[] Colonnes =
    [
        ("N° arrivée", "Numero", 1700), ("Date et heure", "Date", 1900), ("Mode", "Mode", 1500), ("N° demande", "Demande", 1700),
        ("Type de demande", "Type", 2900), ("Nom", "Nom", 3600), ("Numérisation", "Numerisation", 1700),
    ];

    private const string NsW = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
    private const string NsR = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    /// <summary>La maquette .docx.</summary>
    internal static byte[] Docx()
    {
        var corps = new StringBuilder();
        corps.Append(P(R("Registre des arrivées", gras: true, taille: 32), "center"));
        corps.Append(P(Champ("TypeEtNomGreffeMin"), "center"));
        corps.Append(P(R("Période : ", gras: true) + Champ("Registre-Criteres-Periode")));
        corps.Append(P(R("Filtres : ", gras: true) + Champ("Registre-Criteres-Filtres")));
        corps.Append(P(Champ("Registre-Criteres-Nombre") + R(" — édité le ") + Champ("Registre-Criteres-EditeLe") + R(" par ") + Champ("Registre-Criteres-Par")));
        corps.Append("<w:tbl><w:tblPr><w:tblStyle w:val=\"Grille\"/><w:tblW w:w=\"0\" w:type=\"auto\"/></w:tblPr><w:tblGrid>");
        foreach (var c in Colonnes) corps.Append($"<w:gridCol w:w=\"{c.Largeur}\"/>");
        corps.Append("</w:tblGrid><w:tr>");
        foreach (var c in Colonnes) corps.Append(Cellule(c.Largeur, R(c.Titre, gras: true)));
        corps.Append("</w:tr><w:tr>");
        for (var i = 0; i < Colonnes.Length; i++)
        {
            var c = Colonnes[i];
            var contenu = (i == 0 ? Champ("TableStart:Arrivee") : "") + Champ($"Arrivee-Arrivee-{c.Ult}") + (i == Colonnes.Length - 1 ? Champ("TableEnd:Arrivee") : "");
            corps.Append(Cellule(c.Largeur, contenu));
        }
        corps.Append("</w:tr></w:tbl>");
        corps.Append(P(""));
        var pied = P(R("Registre des arrivées — page ") + Page("PAGE") + R(" / ") + Page("NUMPAGES"), "right");
        return Paquet(corps.ToString(), pied);
    }

    // Les aides qui suivent ecrivent aussi la maquette du registre chronologique (SED-018, lot 16 : Chronologique\MaquetteRegistreChronologique.cs).
    internal static string Cellule(int largeur, string contenu) => $"<w:tc><w:tcPr><w:tcW w:w=\"{largeur}\" w:type=\"dxa\"/></w:tcPr>{P(contenu)}</w:tc>";

    internal static string P(string contenu, string? alignement = null)
        => "<w:p>" + (alignement is null ? "" : $"<w:pPr><w:jc w:val=\"{alignement}\"/></w:pPr>") + contenu + "</w:p>";

    internal static string R(string texte, bool gras = false, int? taille = null)
    {
        var proprietes = (gras ? "<w:b/>" : "") + (taille is { } t ? $"<w:sz w:val=\"{t}\"/>" : "");
        return "<w:r>" + (proprietes.Length > 0 ? $"<w:rPr>{proprietes}</w:rPr>" : "") + $"<w:t xml:space=\"preserve\">{Xml(texte)}</w:t></w:r>";
    }

    /// <summary>Un champ de fusion complexe (« MERGEFIELD nom »), comme ceux des maquettes de RIG v2.</summary>
    internal static string Champ(string nom)
        => "<w:r><w:fldChar w:fldCharType=\"begin\"/></w:r>"
           + $"<w:r><w:instrText xml:space=\"preserve\"> MERGEFIELD {Xml(nom)} \\* MERGEFORMAT </w:instrText></w:r>"
           + "<w:r><w:fldChar w:fldCharType=\"separate\"/></w:r>"
           + $"<w:r><w:t>«{Xml(nom)}»</w:t></w:r><w:r><w:fldChar w:fldCharType=\"end\"/></w:r>";

    internal static string Page(string code)
        => "<w:r><w:fldChar w:fldCharType=\"begin\"/></w:r>" + $"<w:r><w:instrText xml:space=\"preserve\"> {code} </w:instrText></w:r>"
           + "<w:r><w:fldChar w:fldCharType=\"separate\"/></w:r><w:r><w:t>1</w:t></w:r><w:r><w:fldChar w:fldCharType=\"end\"/></w:r>";

    private static string Xml(string s) => SecurityElement.Escape(s) ?? "";

    internal static byte[] Paquet(string corps, string pied)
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
                <Default Extension="xml" ContentType="application/xml"/>
                <Override PartName="/word/document.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml"/>
                <Override PartName="/word/styles.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.styles+xml"/>
                <Override PartName="/word/footer1.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.footer+xml"/>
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
                <Relationship Id="rIdF1" Type="{NsR}/footer" Target="footer1.xml"/>
                </Relationships>
                """);
            Partie("word/styles.xml", $"""
                <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
                <w:styles xmlns:w="{NsW}"><w:docDefaults><w:rPrDefault><w:rPr><w:rFonts w:ascii="Arial" w:hAnsi="Arial"/>
                <w:sz w:val="18"/></w:rPr></w:rPrDefault></w:docDefaults>
                <w:style w:type="paragraph" w:default="1" w:styleId="Normal"><w:name w:val="Normal"/><w:pPr><w:spacing w:after="60"/></w:pPr></w:style>
                <w:style w:type="table" w:styleId="Grille"><w:name w:val="Table Grid"/><w:tblPr><w:tblBorders>
                <w:top w:val="single" w:sz="4"/><w:left w:val="single" w:sz="4"/><w:bottom w:val="single" w:sz="4"/><w:right w:val="single" w:sz="4"/>
                <w:insideH w:val="single" w:sz="4"/><w:insideV w:val="single" w:sz="4"/></w:tblBorders></w:tblPr></w:style>
                </w:styles>
                """);
            string Racine(string nom, string contenu) => $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><w:{nom} xmlns:w="{NsW}" xmlns:r="{NsR}">{contenu}</w:{nom}>""";
            Partie("word/footer1.xml", Racine("ftr", pied));
            Partie("word/document.xml", Racine("document", "<w:body>" + corps
                + """<w:sectPr><w:footerReference w:type="default" r:id="rIdF1"/>"""
                + """<w:pgSz w:w="16838" w:h="11906" w:orient="landscape"/><w:pgMar w:top="850" w:right="850" w:bottom="850" w:left="850" w:header="567" w:footer="567"/>"""
                + "</w:sectPr></w:body>"));
        }
        return memoire.ToArray();
    }
}
