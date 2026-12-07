using System.Globalization;
using System.IO.Compression;
using System.Xml;
using static RigV3.Serveur.Socle.EcransGeneres.PaquetOoxml;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// Un DOCUMENT WORD (.docx) en PAYSAGE, écrit par la V3 comme le classeur (ClasseurExcel.cs) : des parties WordprocessingML dans le paquet
/// commun (PaquetOoxml.cs ; ECMA-376 Part 1, 17 : document, section, paragraphes, tableaux).
///
/// CE QUE RIG v2 ÉCRIT SUR LE POSTE (RigWord, PROC_LISTE_DELIBERES/frmListeDelibere.cs:263-322, « Editer le résultat ») : une page en
/// paysage ; dans l'EN-TÊTE de page, le titre (centré, gras souligné) et, quand ils sont cochés, « Juge de l'affaire : … » puis
/// « (Affaires enrôlées après le … ) » ; dans le corps, « Total : n », puis un tableau : la ligne des titres (gras, centrée) et une ligne
/// par résultat (centrée). Le tableau se cale sur son contenu (AutoFitContent, :318). Ce document reprend cette structure ; sa police et sa
/// taille ne sont pas celles de RIG v2 (RigWord ne les pose pas, le modèle par défaut de Word s'applique).
/// </summary>
internal static class DocumentWord
{
    private const string NsW = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
    private const string NsR = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string NsRel = "http://schemas.openxmlformats.org/package/2006/relationships";
    private const string NsTypes = "http://schemas.openxmlformats.org/package/2006/content-types";
    private const string TypeWord = "application/vnd.openxmlformats-officedocument.wordprocessingml.";

    /// <summary>La largeur utile d'une page A4 en paysage (16 838 twips), moins des marges de 850 twips de chaque côté.</summary>
    private const int LargeurUtile = 16838 - 2 * 850;

    /// <summary>
    /// Le document : <paramref name="enTete"/> (un paragraphe par ligne, dans l'en-tête de page), <paramref name="corps"/> (un paragraphe),
    /// puis le tableau : <paramref name="entetes"/> (la ligne des titres, en gras) et <paramref name="lignes"/> (ses cellules, centrées).
    /// Rend les octets du .docx. Chaque ligne doit porter autant de cellules que <paramref name="entetes"/>.
    /// </summary>
    internal static byte[] Paysage(IReadOnlyList<string> enTete, string corps, IReadOnlyList<string> entetes,
                                   IReadOnlyList<IReadOnlyList<string>> lignes)
    {
        using var memoire = new MemoryStream();
        using (var zip = new ZipArchive(memoire, ZipArchiveMode.Create, leaveOpen: true))
        {
            Partie(zip, "[Content_Types].xml", Types);
            Partie(zip, "_rels/.rels", x => Relations(x, ("rId1", "officeDocument", "word/document.xml")));
            Partie(zip, "word/_rels/document.xml.rels", x => Relations(x, ("rId1", "styles", "styles.xml"), ("rId2", "header", "header1.xml")));
            Partie(zip, "word/document.xml", x => Document(x, corps, entetes, lignes));
            Partie(zip, "word/header1.xml", x => EnTete(x, enTete));
            Partie(zip, "word/styles.xml", Styles);
        }
        return memoire.ToArray();
    }

    private static void Document(XmlWriter x, string corps, IReadOnlyList<string> entetes, IReadOnlyList<IReadOnlyList<string>> lignes)
    {
        x.WriteStartElement("w", "document", NsW);
        x.WriteAttributeString("xmlns", "r", null, NsR);
        x.WriteStartElement("body", NsW);
        Paragraphe(x, corps, centre: false);
        Tableau(x, entetes, lignes);
        Paragraphe(x, "", centre: false);   // Word veut un paragraphe après un tableau en fin de corps.
        Section(x);
        x.WriteEndElement();                // body
        x.WriteEndElement();                // document
    }

    /// <summary>Une page A4 en paysage (pgSz 16 838 x 11 906, orient landscape), avec son en-tête (relation rId2 vers header1.xml).</summary>
    private static void Section(XmlWriter x)
    {
        x.WriteStartElement("sectPr", NsW);
        x.WriteStartElement("headerReference", NsW);
        x.WriteAttributeString("type", NsW, "default");
        x.WriteAttributeString("r", "id", NsR, "rId2");
        x.WriteEndElement();
        Vide(x, "pgSz", ("w", "16838"), ("h", "11906"), ("orient", "landscape"));
        Vide(x, "pgMar", ("top", "1418"), ("right", "850"), ("bottom", "1134"), ("left", "850"), ("header", "567"), ("footer", "567"),
             ("gutter", "0"));
        x.WriteEndElement();
    }

    private static void Tableau(XmlWriter x, IReadOnlyList<string> entetes, IReadOnlyList<IReadOnlyList<string>> lignes)
    {
        var largeur = LargeurUtile / Math.Max(1, entetes.Count);
        x.WriteStartElement("tbl", NsW);
        x.WriteStartElement("tblPr", NsW);
        Vide(x, "tblW", ("w", "0"), ("type", "auto"));
        x.WriteStartElement("tblBorders", NsW);
        foreach (var cote in new[] { "top", "left", "bottom", "right", "insideH", "insideV" })
            Vide(x, cote, ("val", "single"), ("sz", "4"), ("space", "0"), ("color", "auto"));
        x.WriteEndElement();
        Vide(x, "tblLayout", ("type", "autofit"));
        x.WriteEndElement();
        x.WriteStartElement("tblGrid", NsW);
        for (var k = 0; k < entetes.Count; k++) Vide(x, "gridCol", ("w", largeur.ToString(CultureInfo.InvariantCulture)));
        x.WriteEndElement();
        Ligne(x, entetes, largeur, entete: true);
        foreach (var ligne in lignes) Ligne(x, ligne, largeur, entete: false);
        x.WriteEndElement();
    }

    private static void Ligne(XmlWriter x, IReadOnlyList<string> cellules, int largeur, bool entete)
    {
        x.WriteStartElement("tr", NsW);
        if (entete)
        {
            // La ligne des titres se répète en tête de chaque page (tblHeader), comme la grille de RIG v2 à l'impression.
            x.WriteStartElement("trPr", NsW);
            Vide(x, "tblHeader");
            x.WriteEndElement();
        }
        foreach (var cellule in cellules)
        {
            x.WriteStartElement("tc", NsW);
            x.WriteStartElement("tcPr", NsW);
            Vide(x, "tcW", ("w", largeur.ToString(CultureInfo.InvariantCulture)), ("type", "dxa"));
            x.WriteEndElement();
            Paragraphe(x, cellule, centre: true, gras: entete);
            x.WriteEndElement();
        }
        x.WriteEndElement();
    }

    private static void EnTete(XmlWriter x, IReadOnlyList<string> enTete)
    {
        x.WriteStartElement("w", "hdr", NsW);
        if (enTete.Count == 0) Paragraphe(x, "", centre: true);
        foreach (var ligne in enTete) Paragraphe(x, ligne, centre: true, gras: true, souligne: true);
        x.WriteEndElement();
    }

    /// <summary>Un paragraphe : une seule série de texte (sans texte, un paragraphe vide), centré ou non, gras et souligné au besoin.</summary>
    private static void Paragraphe(XmlWriter x, string texte, bool centre, bool gras = false, bool souligne = false)
    {
        x.WriteStartElement("p", NsW);
        if (centre)
        {
            x.WriteStartElement("pPr", NsW);
            Vide(x, "jc", ("val", "center"));
            x.WriteEndElement();
        }
        if (texte.Length > 0)
        {
            x.WriteStartElement("r", NsW);
            if (gras || souligne)
            {
                x.WriteStartElement("rPr", NsW);
                if (gras) Vide(x, "b");
                if (souligne) Vide(x, "u", ("val", "single"));
                x.WriteEndElement();
            }
            x.WriteStartElement("t", NsW);
            x.WriteAttributeString("xml", "space", null, "preserve");
            x.WriteString(texte);
            x.WriteEndElement();
            x.WriteEndElement();
        }
        x.WriteEndElement();
    }

    /// <summary>Un élément sans contenu de l'espace WordprocessingML, avec ses attributs.</summary>
    private static void Vide(XmlWriter x, string nom, params (string Attribut, string Valeur)[] attributs)
    {
        x.WriteStartElement(nom, NsW);
        foreach (var (attribut, valeur) in attributs) x.WriteAttributeString(attribut, NsW, valeur);
        x.WriteEndElement();
    }

    private static void Styles(XmlWriter x)
    {
        x.WriteStartElement("w", "styles", NsW);
        x.WriteStartElement("docDefaults", NsW);
        x.WriteStartElement("rPrDefault", NsW);
        x.WriteStartElement("rPr", NsW);
        Vide(x, "sz", ("val", "18"));
        Vide(x, "szCs", ("val", "18"));
        Vide(x, "lang", ("val", "fr-FR"));
        x.WriteEndElement();
        x.WriteEndElement();
        x.WriteStartElement("pPrDefault", NsW);
        x.WriteStartElement("pPr", NsW);
        Vide(x, "spacing", ("after", "0"), ("line", "240"), ("lineRule", "auto"));
        x.WriteEndElement();
        x.WriteEndElement();
        x.WriteEndElement();
        x.WriteStartElement("style", NsW);
        x.WriteAttributeString("type", NsW, "paragraph");
        x.WriteAttributeString("default", NsW, "1");
        x.WriteAttributeString("styleId", NsW, "Normal");
        Vide(x, "name", ("val", "Normal"));
        x.WriteEndElement();
        x.WriteEndElement();
    }

    private static void Types(XmlWriter x)
    {
        x.WriteStartElement("Types", NsTypes);
        Defaut(x, "rels", "application/vnd.openxmlformats-package.relationships+xml");
        Defaut(x, "xml", "application/xml");
        Surcharge(x, "/word/document.xml", TypeWord + "document.main+xml");
        Surcharge(x, "/word/styles.xml", TypeWord + "styles+xml");
        Surcharge(x, "/word/header1.xml", TypeWord + "header+xml");
        x.WriteEndElement();
    }

    private static void Defaut(XmlWriter x, string extension, string type)
    {
        x.WriteStartElement("Default", NsTypes);
        x.WriteAttributeString("Extension", extension);
        x.WriteAttributeString("ContentType", type);
        x.WriteEndElement();
    }

    private static void Surcharge(XmlWriter x, string partie, string type)
    {
        x.WriteStartElement("Override", NsTypes);
        x.WriteAttributeString("PartName", partie);
        x.WriteAttributeString("ContentType", type);
        x.WriteEndElement();
    }

    private static void Relations(XmlWriter x, params (string Id, string Type, string Cible)[] relations)
    {
        x.WriteStartElement("Relationships", NsRel);
        foreach (var (id, type, cible) in relations)
        {
            x.WriteStartElement("Relationship", NsRel);
            x.WriteAttributeString("Id", id);
            x.WriteAttributeString("Type", NsR + "/" + type);
            x.WriteAttributeString("Target", cible);
            x.WriteEndElement();
        }
        x.WriteEndElement();
    }
}
