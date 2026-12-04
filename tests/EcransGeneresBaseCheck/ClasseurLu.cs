using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Xml.Linq;

// Le CLASSEUR qu'un geste rend en base64 (« fichier: » d'un .gestes : l'« Export Excel », EcrivainListesExcel.cs, lot 21 du
// plan-f4fb097f) relu en LIGNES par le banc, SANS le code qui l'ecrit : le zip ouvert, ses parties XML lues comme Excel les trouve
// (SpreadsheetML, ECMA-376 Part 1 ; relations : Part 2). Ce que les lignes disent, dans cet ordre :
//   « feuilles : Resultat, Total »                                   les onglets, dans l'ordre du classeur ;
//   puis, par feuille :
//   « Resultat!3 : Num Rôle | Nom »                                  chaque ligne non vide, de la colonne A a sa derniere cellule
//                                                                    remplie ; une formule s'ecrit « =<formule> », une date (format
//                                                                    14 ou 22) jj/mm/aaaa [hh:mm], un nombre « 0.00 » avec ce format ;
//   « Resultat : volets figés en B4 »
//   « Resultat : tableau Tableau1 A3:B6, ligne de total »
//   « Total : tableau croisé <nom> en A3:C20, source Resultat!A3:B5 »
static class ClasseurLu
{
    static readonly XNamespace S = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    static readonly XNamespace R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    static readonly XNamespace P = "http://schemas.openxmlformats.org/package/2006/relationships";

    public static string[] Lignes(byte[] octets)
    {
        using var zip = new ZipArchive(new MemoryStream(octets), ZipArchiveMode.Read);
        XDocument Lire(string chemin)
        {
            using var f = (zip.GetEntry(chemin) ?? throw new InvalidDataException($"partie absente du classeur : {chemin}")).Open();
            return XDocument.Load(f);
        }
        // Les relations d'une partie : Id -> (type, partie visee), la cible relative au dossier de la partie.
        Dictionary<string, (string Type, string Cible)> Relations(string partie)
        {
            var dossier = partie.Contains('/') ? partie[..partie.LastIndexOf('/')] : "";
            var nom = partie[(partie.LastIndexOf('/') + 1)..];
            var chemin = (dossier.Length > 0 ? dossier + "/" : "") + "_rels/" + nom + ".rels";
            if (zip.GetEntry(chemin) is null) return [];
            return Lire(chemin).Root!.Elements(P + "Relationship").ToDictionary(
                r => (string)r.Attribute("Id")!,
                r => ((string)r.Attribute("Type")!, Normaliser(dossier, (string)r.Attribute("Target")!)));
        }

        var chaines = zip.GetEntry("xl/sharedStrings.xml") is null ? [] :
            Lire("xl/sharedStrings.xml").Root!.Elements(S + "si").Select(si => string.Concat(si.Descendants(S + "t").Select(t => t.Value))).ToList();
        var formats = Lire("xl/styles.xml").Root!.Element(S + "cellXfs")?.Elements(S + "xf").Select(x => (int?)x.Attribute("numFmtId") ?? 0).ToList() ?? [];
        var relationsClasseur = Relations("xl/workbook.xml");
        var feuilles = Lire("xl/workbook.xml").Root!.Element(S + "sheets")!.Elements(S + "sheet")
            .Select(f => (Nom: (string)f.Attribute("name")!, Partie: relationsClasseur[(string)f.Attribute(R + "id")!].Cible)).ToList();

        var lignes = new List<string> { "feuilles : " + string.Join(", ", feuilles.Select(f => f.Nom)) };
        foreach (var (nom, partie) in feuilles)
        {
            var feuille = Lire(partie).Root!;
            foreach (var rang in feuille.Element(S + "sheetData")?.Elements(S + "row") ?? [])
            {
                var cellules = new SortedDictionary<int, string>();
                foreach (var c in rang.Elements(S + "c"))
                    if (Valeur(c) is { Length: > 0 } texte) cellules[Colonne((string)c.Attribute("r")!)] = texte;
                if (cellules.Count == 0) continue;
                lignes.Add($"{nom}!{(string)rang.Attribute("r")!} : "
                           + string.Join(" | ", Enumerable.Range(0, cellules.Keys.Max() + 1).Select(k => cellules.GetValueOrDefault(k, ""))));
            }
            var volet = feuille.Element(S + "sheetViews")?.Element(S + "sheetView")?.Element(S + "pane");
            if ((string?)volet?.Attribute("state") == "frozen") lignes.Add($"{nom} : volets figés en {(string?)volet.Attribute("topLeftCell")}");
            foreach (var (type, cible) in Relations(partie).Values)
            {
                if (type.EndsWith("/table", StringComparison.Ordinal))
                {
                    var t = Lire(cible).Root!;
                    lignes.Add($"{nom} : tableau {(string)t.Attribute("displayName")!} {(string)t.Attribute("ref")!}"
                               + ((int?)t.Attribute("totalsRowCount") > 0 ? ", ligne de total" : ""));
                }
                else if (type.EndsWith("/pivotTable", StringComparison.Ordinal))
                {
                    var croise = Lire(cible).Root!;
                    var cache = Lire(Relations(cible).Values.First(v => v.Type.EndsWith("/pivotCacheDefinition", StringComparison.Ordinal)).Cible).Root!;
                    var source = cache.Element(S + "cacheSource")!.Element(S + "worksheetSource")!;
                    lignes.Add($"{nom} : tableau croisé {(string)croise.Attribute("name")!} en {(string)croise.Element(S + "location")!.Attribute("ref")!}, "
                               + $"source {(string)source.Attribute("sheet")!}!{(string)source.Attribute("ref")!}");
                }
            }
        }
        return [.. lignes];

        string Valeur(XElement c)
        {
            if (c.Element(S + "f") is { } formule) return "=" + formule.Value;
            var v = (string?)c.Element(S + "v");
            switch ((string?)c.Attribute("t"))
            {
                case "s": return v is null ? "" : chaines[int.Parse(v, CultureInfo.InvariantCulture)];
                case "inlineStr": return string.Concat(c.Descendants(S + "t").Select(t => t.Value));
                case "b": return v == "1" ? "VRAI" : "FAUX";
                case "str": return v ?? "";
            }
            if (v is null) return "";
            var style = (int?)c.Attribute("s") ?? 0;
            var format = style < formats.Count ? formats[style] : 0;
            var nombre = double.Parse(v, CultureInfo.InvariantCulture);
            return format switch
            {
                14 => DateTime.FromOADate(nombre).ToString("dd/MM/yyyy", CultureInfo.InvariantCulture),
                22 => DateTime.FromOADate(nombre).ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture),
                2 => nombre.ToString("0.00", CultureInfo.InvariantCulture),
                _ => v,
            };
        }
    }

    /// <summary>L'indice (0 = A) de la colonne d'une adresse « B12 ».</summary>
    static int Colonne(string adresse)
    {
        var k = 0;
        foreach (var ch in adresse.TakeWhile(char.IsLetter)) k = k * 26 + (char.ToUpperInvariant(ch) - 'A' + 1);
        return k - 1;
    }

    /// <summary>La partie visee par une relation : « ../tables/table1.xml » depuis xl/worksheets -> xl/tables/table1.xml.</summary>
    static string Normaliser(string dossier, string cible)
    {
        var morceaux = new List<string>(cible.StartsWith('/') ? [] : dossier.Split('/', StringSplitOptions.RemoveEmptyEntries));
        foreach (var m in cible.TrimStart('/').Split('/'))
            if (m == "..") morceaux.RemoveAt(morceaux.Count - 1);
            else if (m != ".") morceaux.Add(m);
        return string.Join('/', morceaux);
    }
}
