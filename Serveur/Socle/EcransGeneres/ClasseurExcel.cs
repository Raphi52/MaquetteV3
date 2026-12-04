using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// Le CLASSEUR EXCEL de l'« Export Excel » (PROC_LISTEEXCEL : EcrivainListesExcel.cs), tel que RIG v2 l'ouvre sur le poste ; plan « RIG v3
/// complet, mesure par le banc du parcours complet », lot 21, 28/11/2026.
///
/// CE QUE FAIT RIG v2 : EXECUTE_EXCEL (D:\RigApplication\Source\Outils\Exe\RIG\EXECUTE_EXCEL\Program.cs:43-68) lit la requete, prend les
/// NOMS de ses colonnes (GetName) et ses valeurs telles quelles, puis RigExcel.CreerEtRemplirFichierExcel
/// (D:\RigApplication\Source\Outils\AmiDLL\AmiOffice2010\Excel.cs:551-603) remplit un classeur neuf d'une feuille (CreateDocument, :522-537) :
///   - la feuille « Resultat » : les noms des colonnes en ligne 3, une ligne par enregistrement a partir de la ligne 4 ; une chaine au
///     format texte « @ », un decimal (decimal, float) a droite au format « 0.00 » (:577-582), le reste tel quel (une date en date) ;
///     une valeur qu'Excel refuse laisse sa cellule vide, fond rouge (:585-587) ;
///   - MacroPresentation (:100-209) : toutes les colonnes larges de 17 et alignees a gauche ; la ligne 3 en gras, centree, fond gris
///     (ColorIndex 15) ; volets figes en B4 ; le TITRE en A1, Arial 12 gras souligne double, A1:F1 fusionnees a gauche ; une bordure fine
///     sur les lignes 3 a la derniere ; un tableau croise dynamique vide, « Tableau croisé dynamique1 », sur Resultat!R3C1:R<fin>C<n>,
///     dans une feuille « Total » placee apres « Resultat » (:182-200) ; la feuille « Resultat » active en A4, en paysage (:202-208) ;
///   - CreateTable (:95-98) : la plage des lignes 3 a la derniere en TABLEAU (ListObject, « Tableau1 » dans l'Excel francais), avec sa
///     ligne de total (ShowTotals : Excel y met « Total » en premiere colonne et, dans la derniere, la somme d'une colonne de nombres ou
///     le nombre de valeurs, SOUS.TOTAL 109 ou 103).
/// RIG v2 rend le classeur visible sans l'enregistrer (Brain : « l'export Excel n'enregistre aucun fichier ») ; RIG v3 rend le meme
/// classeur en fichier .xlsx, que l'ecran enregistre sur le poste.
/// LE FORMAT, sans bibliotheque au serveur (comme PagesPdf.cs pour le PDF) : un .xlsx est un paquet zip de parties XML, SpreadsheetML
/// d'ECMA-376 Part 1 (5e ed., 2016) -- classeur 18.2, feuilles 18.3, chaines partagees 18.4, tableaux 18.5, styles 18.8, tableaux
/// croises 18.10 -- et ses relations et types de contenu, Open Packaging Conventions (ECMA-376 Part 2). Le cache du tableau croise est
/// vide et marque « a actualiser a l'ouverture » (refreshOnLoad) : Excel le remplit depuis la feuille, comme le PivotCaches().Add de la V2.
/// </summary>
internal static class ClasseurExcel
{
    /// <summary>Les noms de RIG v2 (Excel.cs:557, :189, :196) et celui qu'Excel francais donne au premier tableau et au premier tableau croise.</summary>
    internal const string Feuille = "Resultat", FeuilleTotal = "Total", Tableau = "Tableau1", TableauCroise = "Tableau croisé dynamique1";

    /// <summary>La limite d'Excel pour le texte d'une cellule : au-dela, la V2 echoue sur la cellule (fond rouge, Excel.cs:585-587).</summary>
    private const int TexteMax = 32767;

    // Les styles (cellXfs de styles.xml, dans cet ordre).
    private const int SColonne = 1, STitre = 2, SEntete = 3, STexte = 4, SStandard = 5, SDecimal = 6, SDate = 7, SDateHeure = 8, SRefus = 9;

    private const string Ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private const string NsR = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string NsRel = "http://schemas.openxmlformats.org/package/2006/relationships";
    private const string TypeRel = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/";
    private const string TypeContenu = "application/vnd.openxmlformats-officedocument.spreadsheetml.";

    /// <summary>Le classeur de RIG v2 : <paramref name="titre"/> en A1, <paramref name="entetes"/> en ligne 3 (les noms des colonnes
    /// de la requete), <paramref name="lignes"/> ensuite (les valeurs lues, DBNull pour NULL).</summary>
    internal static byte[] Ecrire(string titre, IReadOnlyList<string> entetes, IReadOnlyList<object?[]> lignes)
    {
        if (entetes.Count == 0) throw new ArgumentException("Un classeur sans colonne.", nameof(entetes));
        var noms = NomsDeColonnes(entetes);
        var n = noms.Count;
        var derniere = Colonne(n - 1);
        var finDonnees = 3 + lignes.Count;       // la derniere ligne de donnees (V2 : datas.Count + 3)
        var ligneTotal = finDonnees + 1;          // la ligne de total du tableau (ShowTotals)
        var chaines = new Dictionary<string, int>(StringComparer.Ordinal);
        var ordreChaines = new List<string>();
        int Chaine(string s)
        {
            if (chaines.TryGetValue(s, out var i)) return i;
            chaines[s] = ordreChaines.Count;
            ordreChaines.Add(s);
            return ordreChaines.Count - 1;
        }

        using var memoire = new MemoryStream();
        using (var zip = new ZipArchive(memoire, ZipArchiveMode.Create, leaveOpen: true))
        {
            Partie(zip, "[Content_Types].xml", x =>
            {
                x.WriteStartElement("Types", "http://schemas.openxmlformats.org/package/2006/content-types");
                Defaut(x, "rels", "application/vnd.openxmlformats-package.relationships+xml");
                Defaut(x, "xml", "application/xml");
                Remplace(x, "/xl/workbook.xml", "sheet.main+xml");
                Remplace(x, "/xl/worksheets/sheet1.xml", "worksheet+xml");
                Remplace(x, "/xl/worksheets/sheet2.xml", "worksheet+xml");
                Remplace(x, "/xl/styles.xml", "styles+xml");
                Remplace(x, "/xl/sharedStrings.xml", "sharedStrings+xml");
                Remplace(x, "/xl/tables/table1.xml", "table+xml");
                Remplace(x, "/xl/pivotTables/pivotTable1.xml", "pivotTable+xml");
                Remplace(x, "/xl/pivotCache/pivotCacheDefinition1.xml", "pivotCacheDefinition+xml");
                Remplace(x, "/xl/pivotCache/pivotCacheRecords1.xml", "pivotCacheRecords+xml");
                x.WriteEndElement();
            });
            Relations(zip, "_rels/.rels", ("rId1", "officeDocument", "xl/workbook.xml"));
            Partie(zip, "xl/workbook.xml", x =>
            {
                x.WriteStartElement("workbook", Ns);
                x.WriteAttributeString("xmlns", "r", null, NsR);
                x.WriteStartElement("bookViews");
                x.WriteStartElement("workbookView");
                x.WriteAttributeString("activeTab", "0");
                x.WriteEndElement();
                x.WriteEndElement();
                x.WriteStartElement("sheets");
                foreach (var (nom, id) in new[] { (Feuille, 1), (FeuilleTotal, 2) })
                {
                    x.WriteStartElement("sheet");
                    x.WriteAttributeString("name", nom);
                    x.WriteAttributeString("sheetId", Entier(id));
                    x.WriteAttributeString("id", NsR, "rId" + Entier(id));
                    x.WriteEndElement();
                }
                x.WriteEndElement();
                // La ligne de total est une formule (SOUS.TOTAL) : Excel la recalcule a l'ouverture.
                x.WriteStartElement("calcPr");
                x.WriteAttributeString("fullCalcOnLoad", "1");
                x.WriteEndElement();
                x.WriteStartElement("pivotCaches");
                x.WriteStartElement("pivotCache");
                x.WriteAttributeString("cacheId", "1");
                x.WriteAttributeString("id", NsR, "rId3");
                x.WriteEndElement();
                x.WriteEndElement();
                x.WriteEndElement();
            });
            Relations(zip, "xl/_rels/workbook.xml.rels",
                ("rId1", "worksheet", "worksheets/sheet1.xml"), ("rId2", "worksheet", "worksheets/sheet2.xml"),
                ("rId3", "pivotCacheDefinition", "pivotCache/pivotCacheDefinition1.xml"), ("rId4", "styles", "styles.xml"),
                ("rId5", "sharedStrings", "sharedStrings.xml"));

            // La feuille « Resultat ».
            var total = TotalDeLaDerniereColonne(lignes, n);
            Partie(zip, "xl/worksheets/sheet1.xml", x =>
            {
                x.WriteStartElement("worksheet", Ns);
                x.WriteAttributeString("xmlns", "r", null, NsR);
                Vide(x, "dimension", ("ref", $"A1:{Max(derniere, "F")}{ligneTotal}"));
                x.WriteStartElement("sheetViews");
                x.WriteStartElement("sheetView");
                x.WriteAttributeString("tabSelected", "1");
                x.WriteAttributeString("workbookViewId", "0");
                // Volets figes en B4 (Excel.cs:126-128), la cellule A4 choisie (:202-203).
                Vide(x, "pane", ("xSplit", "1"), ("ySplit", "3"), ("topLeftCell", "B4"), ("activePane", "bottomLeft"), ("state", "frozen"));
                Vide(x, "selection", ("pane", "bottomLeft"), ("activeCell", "A4"), ("sqref", "A4"));
                x.WriteEndElement();
                x.WriteEndElement();
                Vide(x, "sheetFormatPr", ("defaultRowHeight", "15"));
                x.WriteStartElement("cols");
                // Toutes les colonnes : largeur 17, alignees a gauche (Excel.cs:101-107).
                Vide(x, "col", ("min", "1"), ("max", "16384"), ("width", "17"), ("style", Entier(SColonne)), ("customWidth", "1"));
                x.WriteEndElement();

                x.WriteStartElement("sheetData");
                Ligne(x, 1, () =>
                {
                    Cellule(x, "A1", STitre, "s", Entier(Chaine(titre)));
                    for (var k = 1; k < 6; k++) Cellule(x, Colonne(k) + "1", STitre, null, null);   // A1:F1 fusionnees (:153-157)
                });
                Ligne(x, 3, () =>
                {
                    for (var k = 0; k < n; k++) Cellule(x, Colonne(k) + "3", SEntete, "s", Entier(Chaine(noms[k])));
                });
                for (var l = 0; l < lignes.Count; l++)
                {
                    var rang = 4 + l;
                    var valeurs = lignes[l];
                    Ligne(x, rang, () =>
                    {
                        for (var k = 0; k < n; k++)
                        {
                            var adresse = Colonne(k) + Entier(rang);
                            var v = k < valeurs.Length ? valeurs[k] : null;
                            switch (v)
                            {
                                case null or DBNull: Cellule(x, adresse, SStandard, null, null); break;
                                case string s when s.Length > TexteMax: Cellule(x, adresse, SRefus, null, null); break;
                                case string s: Cellule(x, adresse, STexte, "s", Entier(Chaine(s))); break;
                                case bool b: Cellule(x, adresse, SStandard, "b", b ? "1" : "0"); break;
                                case DateTime d:
                                    Cellule(x, adresse, d.TimeOfDay == TimeSpan.Zero ? SDate : SDateHeure, null, Nombre(d.ToOADate())); break;
                                case decimal m: Cellule(x, adresse, SDecimal, null, m.ToString(CultureInfo.InvariantCulture)); break;
                                case float f: Cellule(x, adresse, SDecimal, null, f.ToString("R", CultureInfo.InvariantCulture)); break;
                                case double d: Cellule(x, adresse, SStandard, null, Nombre(d)); break;
                                case byte or short or int or long or sbyte or ushort or uint or ulong:
                                    Cellule(x, adresse, SStandard, null, Convert.ToString(v, CultureInfo.InvariantCulture)); break;
                                default:
                                    var t = Convert.ToString(v, CultureInfo.InvariantCulture) ?? "";
                                    if (t.Length > TexteMax) Cellule(x, adresse, SRefus, null, null);
                                    else Cellule(x, adresse, STexte, "s", Entier(Chaine(t)));
                                    break;
                            }
                        }
                    });
                }
                // La ligne de total du tableau (ShowTotals, Excel.cs:97) : « Total » puis SOUS.TOTAL sur la derniere colonne.
                Ligne(x, ligneTotal, () =>
                {
                    if (n > 1) Cellule(x, "A" + Entier(ligneTotal), SColonne, "s", Entier(Chaine("Total")));
                    x.WriteStartElement("c");
                    x.WriteAttributeString("r", derniere + Entier(ligneTotal));
                    x.WriteAttributeString("s", Entier(SColonne));
                    x.WriteElementString("f", $"SUBTOTAL({(total.Somme ? 109 : 103)},{Tableau}[{Reference(noms[n - 1])}])");
                    x.WriteElementString("v", total.Valeur);
                    x.WriteEndElement();
                });
                x.WriteEndElement();

                x.WriteStartElement("mergeCells");
                x.WriteAttributeString("count", "1");
                Vide(x, "mergeCell", ("ref", "A1:F1"));
                x.WriteEndElement();
                Vide(x, "pageMargins", ("left", "0.7"), ("right", "0.7"), ("top", "0.75"), ("bottom", "0.75"), ("header", "0.3"), ("footer", "0.3"));
                Vide(x, "pageSetup", ("orientation", "landscape"));   // Excel.cs:208
                x.WriteStartElement("tableParts");
                x.WriteAttributeString("count", "1");
                x.WriteStartElement("tablePart");
                x.WriteAttributeString("id", NsR, "rId1");
                x.WriteEndElement();
                x.WriteEndElement();
                x.WriteEndElement();
            });
            Relations(zip, "xl/worksheets/_rels/sheet1.xml.rels", ("rId1", "table", "../tables/table1.xml"));

            Partie(zip, "xl/tables/table1.xml", x =>
            {
                x.WriteStartElement("table", Ns);
                x.WriteAttributeString("id", "1");
                x.WriteAttributeString("name", Tableau);
                x.WriteAttributeString("displayName", Tableau);
                x.WriteAttributeString("ref", $"A3:{derniere}{ligneTotal}");
                x.WriteAttributeString("totalsRowCount", "1");
                Vide(x, "autoFilter", ("ref", $"A3:{derniere}{finDonnees}"));
                x.WriteStartElement("tableColumns");
                x.WriteAttributeString("count", Entier(n));
                for (var k = 0; k < n; k++)
                {
                    x.WriteStartElement("tableColumn");
                    x.WriteAttributeString("id", Entier(k + 1));
                    x.WriteAttributeString("name", noms[k]);
                    if (k == n - 1) x.WriteAttributeString("totalsRowFunction", total.Somme ? "sum" : "count");
                    else if (k == 0) x.WriteAttributeString("totalsRowLabel", "Total");
                    x.WriteEndElement();
                }
                x.WriteEndElement();
                Vide(x, "tableStyleInfo", ("name", "TableStyleMedium2"), ("showFirstColumn", "0"), ("showLastColumn", "0"),
                     ("showRowStripes", "1"), ("showColumnStripes", "0"));
                x.WriteEndElement();
            });

            // La feuille « Total » : le tableau croise dynamique vide de la V2 (Excel.cs:182-196), en A3.
            Partie(zip, "xl/worksheets/sheet2.xml", x =>
            {
                x.WriteStartElement("worksheet", Ns);
                x.WriteAttributeString("xmlns", "r", null, NsR);
                Vide(x, "dimension", ("ref", "A3:C20"));
                x.WriteStartElement("sheetViews");
                Vide(x, "sheetView", ("workbookViewId", "0"));
                x.WriteEndElement();
                Vide(x, "sheetFormatPr", ("defaultRowHeight", "15"));
                Vide(x, "sheetData");
                Vide(x, "pageMargins", ("left", "0.7"), ("right", "0.7"), ("top", "0.75"), ("bottom", "0.75"), ("header", "0.3"), ("footer", "0.3"));
                x.WriteEndElement();
            });
            Relations(zip, "xl/worksheets/_rels/sheet2.xml.rels", ("rId1", "pivotTable", "../pivotTables/pivotTable1.xml"));
            Partie(zip, "xl/pivotTables/pivotTable1.xml", x =>
            {
                x.WriteStartElement("pivotTableDefinition", Ns);
                foreach (var (a, v) in new[]
                         {
                             ("name", TableauCroise), ("cacheId", "1"), ("applyNumberFormats", "0"), ("applyBorderFormats", "0"),
                             ("applyFontFormats", "0"), ("applyPatternFormats", "0"), ("applyAlignmentFormats", "0"),
                             ("applyWidthHeightFormats", "1"), ("dataCaption", "Valeurs"), ("updatedVersion", "6"),
                             ("minRefreshableVersion", "3"), ("useAutoFormatting", "1"), ("itemPrintTitles", "1"), ("createdVersion", "6"),
                             ("indent", "0"), ("outline", "1"), ("outlineData", "1"), ("multipleFieldFilters", "0"),
                         })
                    x.WriteAttributeString(a, v);
                Vide(x, "location", ("ref", "A3:C20"), ("firstHeaderRow", "1"), ("firstDataRow", "1"), ("firstDataCol", "1"));
                x.WriteStartElement("pivotFields");
                x.WriteAttributeString("count", Entier(n));
                for (var k = 0; k < n; k++) Vide(x, "pivotField", ("showAll", "0"));
                x.WriteEndElement();
                Vide(x, "pivotTableStyleInfo", ("name", "PivotStyleLight16"), ("showRowHeaders", "1"), ("showColHeaders", "1"),
                     ("showRowStripes", "0"), ("showColStripes", "0"), ("showLastColumn", "1"));
                x.WriteEndElement();
            });
            Relations(zip, "xl/pivotTables/_rels/pivotTable1.xml.rels", ("rId1", "pivotCacheDefinition", "../pivotCache/pivotCacheDefinition1.xml"));
            Partie(zip, "xl/pivotCache/pivotCacheDefinition1.xml", x =>
            {
                x.WriteStartElement("pivotCacheDefinition", Ns);
                x.WriteAttributeString("xmlns", "r", null, NsR);
                x.WriteAttributeString("id", NsR, "rId1");
                x.WriteAttributeString("refreshOnLoad", "1");
                x.WriteAttributeString("createdVersion", "6");
                x.WriteAttributeString("refreshedVersion", "6");
                x.WriteAttributeString("minRefreshableVersion", "3");
                x.WriteAttributeString("recordCount", "0");
                x.WriteStartElement("cacheSource");
                x.WriteAttributeString("type", "worksheet");
                // Resultat!R3C1:R<fin>C<n> (Excel.cs:184) : les noms des colonnes et les donnees, sans la ligne de total.
                Vide(x, "worksheetSource", ("ref", $"A3:{derniere}{finDonnees}"), ("sheet", Feuille));
                x.WriteEndElement();
                x.WriteStartElement("cacheFields");
                x.WriteAttributeString("count", Entier(n));
                foreach (var nom in noms)
                {
                    x.WriteStartElement("cacheField");
                    x.WriteAttributeString("name", nom);
                    x.WriteAttributeString("numFmtId", "0");
                    Vide(x, "sharedItems");
                    x.WriteEndElement();
                }
                x.WriteEndElement();
                x.WriteEndElement();
            });
            Relations(zip, "xl/pivotCache/_rels/pivotCacheDefinition1.xml.rels", ("rId1", "pivotCacheRecords", "pivotCacheRecords1.xml"));
            Partie(zip, "xl/pivotCache/pivotCacheRecords1.xml", x =>
            {
                x.WriteStartElement("pivotCacheRecords", Ns);
                x.WriteAttributeString("xmlns", "r", null, NsR);
                x.WriteAttributeString("count", "0");
                x.WriteEndElement();
            });

            Partie(zip, "xl/styles.xml", Styles);
            Partie(zip, "xl/sharedStrings.xml", x =>
            {
                x.WriteStartElement("sst", Ns);
                x.WriteAttributeString("count", Entier(ordreChaines.Count));
                x.WriteAttributeString("uniqueCount", Entier(ordreChaines.Count));
                foreach (var s in ordreChaines)
                {
                    x.WriteStartElement("si");
                    x.WriteStartElement("t");
                    if (s.Length > 0 && (char.IsWhiteSpace(s[0]) || char.IsWhiteSpace(s[^1]))) x.WriteAttributeString("xml", "space", null, "preserve");
                    x.WriteString(Xml(s));
                    x.WriteEndElement();
                    x.WriteEndElement();
                }
                x.WriteEndElement();
            });
        }
        return memoire.ToArray();
    }

    /// <summary>
    /// Les noms des colonnes du tableau, comme Excel les pose en creant un tableau sur la plage (ListObjects.Add) : une en-tete vide
    /// devient « Colonne&lt;n&gt; », une en-tete deja prise recoit un numero (« Nom2 ») ; la cellule de la ligne 3 porte le meme nom.
    /// </summary>
    private static List<string> NomsDeColonnes(IReadOnlyList<string> entetes)
    {
        var pris = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var noms = new List<string>();
        for (var k = 0; k < entetes.Count; k++)
        {
            var nom = string.IsNullOrWhiteSpace(entetes[k]) ? $"Colonne{Entier(k + 1)}" : entetes[k];
            var essai = nom;
            for (var i = 2; !pris.Add(essai); i++) essai = nom + Entier(i);
            noms.Add(essai);
        }
        return noms;
    }

    /// <summary>La fonction de la ligne de total (Excel, ShowTotals) : la somme si la derniere colonne ne porte que des nombres, sinon
    /// le nombre de ses valeurs ; et la valeur calculee.</summary>
    private static (bool Somme, string Valeur) TotalDeLaDerniereColonne(IReadOnlyList<object?[]> lignes, int n)
    {
        var valeurs = lignes.Select(l => n - 1 < l.Length ? l[n - 1] : null).Where(v => v is not (null or DBNull)).ToList();
        var nombres = valeurs.Count > 0 && valeurs.All(v => v is byte or short or int or long or sbyte or ushort or uint or ulong or decimal or float or double);
        return nombres
            ? (true, Nombre(valeurs.Sum(v => Convert.ToDouble(v, CultureInfo.InvariantCulture))))
            : (false, Entier(valeurs.Count(v => v is not string { Length: > TexteMax })));
    }

    private static void Styles(XmlWriter x)
    {
        x.WriteStartElement("styleSheet", Ns);
        x.WriteStartElement("fonts");
        x.WriteAttributeString("count", "3");
        Police(x, gras: false, souligneDouble: false, 11, "Calibri");
        Police(x, gras: true, souligneDouble: false, 11, "Calibri");
        Police(x, gras: true, souligneDouble: true, 12, "Arial");          // le titre (Excel.cs:138-150)
        x.WriteEndElement();
        x.WriteStartElement("fills");
        x.WriteAttributeString("count", "4");
        Remplissage(x, "none", null);
        Remplissage(x, "gray125", null);
        Remplissage(x, "solid", "FFC0C0C0");                                // ColorIndex 15 de la palette d'Excel (Excel.cs:172)
        Remplissage(x, "solid", "FFFF0000");                                // la cellule refusee (Excel.cs:586)
        x.WriteEndElement();
        x.WriteStartElement("borders");
        x.WriteAttributeString("count", "2");
        x.WriteStartElement("border");
        foreach (var cote in new[] { "left", "right", "top", "bottom", "diagonal" }) Vide(x, cote);
        x.WriteEndElement();
        x.WriteStartElement("border");                                      // fine, couleur automatique (Excel.cs:164-169)
        foreach (var cote in new[] { "left", "right", "top", "bottom" })
        {
            x.WriteStartElement(cote);
            x.WriteAttributeString("style", "thin");
            Vide(x, "color", ("auto", "1"));
            x.WriteEndElement();
        }
        Vide(x, "diagonal");
        x.WriteEndElement();
        x.WriteEndElement();
        x.WriteStartElement("cellStyleXfs");
        x.WriteAttributeString("count", "1");
        Vide(x, "xf", ("numFmtId", "0"), ("fontId", "0"), ("fillId", "0"), ("borderId", "0"));
        x.WriteEndElement();
        x.WriteStartElement("cellXfs");
        x.WriteAttributeString("count", "10");
        Format(x, 0, 0, 0, 0, null, null);                 // 0 : Normal
        Format(x, 0, 0, 0, 0, "left", null);               // 1 SColonne
        Format(x, 0, 2, 0, 0, "left", null);               // 2 STitre
        Format(x, 0, 1, 2, 1, "center", "bottom");         // 3 SEntete (Excel.cs:111-120, :170-174)
        Format(x, 49, 0, 0, 1, "left", null);              // 4 STexte : « @ »
        Format(x, 0, 0, 0, 1, "left", null);               // 5 SStandard
        Format(x, 2, 0, 0, 1, "right", null);              // 6 SDecimal : « 0.00 », a droite
        Format(x, 14, 0, 0, 1, "left", null);              // 7 SDate : date courte
        Format(x, 22, 0, 0, 1, "left", null);              // 8 SDateHeure : date et heure
        Format(x, 0, 0, 3, 1, "left", null);               // 9 SRefus
        x.WriteEndElement();
        x.WriteStartElement("cellStyles");
        x.WriteAttributeString("count", "1");
        Vide(x, "cellStyle", ("name", "Normal"), ("xfId", "0"), ("builtinId", "0"));
        x.WriteEndElement();
        x.WriteEndElement();
    }

    private static void Police(XmlWriter x, bool gras, bool souligneDouble, int taille, string nom)
    {
        x.WriteStartElement("font");
        if (gras) Vide(x, "b");
        if (souligneDouble) Vide(x, "u", ("val", "double"));
        Vide(x, "sz", ("val", Entier(taille)));
        Vide(x, "name", ("val", nom));
        Vide(x, "family", ("val", "2"));
        x.WriteEndElement();
    }

    private static void Remplissage(XmlWriter x, string motif, string? couleur)
    {
        x.WriteStartElement("fill");
        x.WriteStartElement("patternFill");
        x.WriteAttributeString("patternType", motif);
        if (couleur is not null)
        {
            Vide(x, "fgColor", ("rgb", couleur));
            Vide(x, "bgColor", ("indexed", "64"));
        }
        x.WriteEndElement();
        x.WriteEndElement();
    }

    private static void Format(XmlWriter x, int numFmt, int police, int fond, int bordure, string? horizontal, string? vertical)
    {
        x.WriteStartElement("xf");
        x.WriteAttributeString("numFmtId", Entier(numFmt));
        x.WriteAttributeString("fontId", Entier(police));
        x.WriteAttributeString("fillId", Entier(fond));
        x.WriteAttributeString("borderId", Entier(bordure));
        x.WriteAttributeString("xfId", "0");
        if (numFmt != 0) x.WriteAttributeString("applyNumberFormat", "1");
        if (police != 0) x.WriteAttributeString("applyFont", "1");
        if (fond != 0) x.WriteAttributeString("applyFill", "1");
        if (bordure != 0) x.WriteAttributeString("applyBorder", "1");
        if (horizontal is not null || vertical is not null)
        {
            x.WriteAttributeString("applyAlignment", "1");
            x.WriteStartElement("alignment");
            if (horizontal is not null) x.WriteAttributeString("horizontal", horizontal);
            if (vertical is not null) x.WriteAttributeString("vertical", vertical);
            x.WriteEndElement();
        }
        x.WriteEndElement();
    }

    private static void Ligne(XmlWriter x, int rang, Action cellules)
    {
        x.WriteStartElement("row");
        x.WriteAttributeString("r", Entier(rang));
        cellules();
        x.WriteEndElement();
    }

    private static void Cellule(XmlWriter x, string adresse, int style, string? type, string? valeur)
    {
        x.WriteStartElement("c");
        x.WriteAttributeString("r", adresse);
        x.WriteAttributeString("s", Entier(style));
        if (type is not null) x.WriteAttributeString("t", type);
        if (valeur is not null) x.WriteElementString("v", valeur);
        x.WriteEndElement();
    }

    private static void Vide(XmlWriter x, string element, params (string Nom, string Valeur)[] attributs)
    {
        x.WriteStartElement(element);
        foreach (var (nom, valeur) in attributs) x.WriteAttributeString(nom, valeur);
        x.WriteEndElement();
    }

    private static void Defaut(XmlWriter x, string extension, string type) => Vide(x, "Default", ("Extension", extension), ("ContentType", type));

    private static void Remplace(XmlWriter x, string partie, string type) => Vide(x, "Override", ("PartName", partie), ("ContentType", TypeContenu + type));

    private static void Relations(ZipArchive zip, string chemin, params (string Id, string Type, string Cible)[] relations)
        => Partie(zip, chemin, x =>
        {
            x.WriteStartElement("Relationships", NsRel);
            foreach (var (id, type, cible) in relations) Vide(x, "Relationship", ("Id", id), ("Type", TypeRel + type), ("Target", cible));
            x.WriteEndElement();
        });

    private static void Partie(ZipArchive zip, string chemin, Action<XmlWriter> ecrire)
    {
        using var flux = zip.CreateEntry(chemin, CompressionLevel.Optimal).Open();
        using var x = XmlWriter.Create(flux, new XmlWriterSettings { Encoding = new UTF8Encoding(false), Indent = false });
        x.WriteStartDocument(standalone: true);
        ecrire(x);
        x.WriteEndDocument();
    }

    /// <summary>Un caractere que XML n'admet pas (un caractere de controle lu en base) s'ecrit « _xHHHH_ », comme Excel l'enregistre
    /// (ECMA-376 Part 1, 22.9.2.19, ST_Xstring).</summary>
    private static string Xml(string s)
    {
        if (s.All(XmlConvert.IsXmlChar)) return s;
        var sb = new StringBuilder(s.Length + 16);
        foreach (var c in s) sb.Append(XmlConvert.IsXmlChar(c) || char.IsSurrogate(c) ? c.ToString() : $"_x{(int)c:X4}_");
        return sb.ToString();
    }

    /// <summary>Le nom d'une colonne dans une reference structuree (Tableau1[Nom]) : « ' » devant [, ], # et ' (aide d'Excel,
    /// « Utilisation de references structurees avec les tableaux Excel », caracteres speciaux).</summary>
    private static string Reference(string nom)
    {
        var sb = new StringBuilder(nom.Length + 4);
        foreach (var c in nom) sb.Append(c is '[' or ']' or '#' or '\'' ? "'" + c : c.ToString());
        return sb.ToString();
    }

    /// <summary>La lettre de la colonne <paramref name="k"/> (0 = A).</summary>
    internal static string Colonne(int k)
    {
        var s = "";
        for (k++; k > 0; k = (k - 1) / 26) s = (char)('A' + (k - 1) % 26) + s;
        return s;
    }

    private static string Max(string a, string b) => a.Length != b.Length ? (a.Length > b.Length ? a : b) : string.CompareOrdinal(a, b) >= 0 ? a : b;

    private static string Entier(int n) => n.ToString(CultureInfo.InvariantCulture);

    private static string Nombre(double d) => d.ToString("R", CultureInfo.InvariantCulture);
}
