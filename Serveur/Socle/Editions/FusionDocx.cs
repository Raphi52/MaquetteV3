using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace RigV3.Serveur.Socle.Editions;

/// <summary>
/// LA FUSION DES MAQUETTES WORD .docx DE RIG v2, refaite par la V3 (lot 4 du plan-e9308773, 19/12/2026). RIG v2 la confie a Aspose.Words
/// (AmiDLL\AmiAspose\AmiAsposeWord.cs) : FusionnerChampsSimples (:654-662, MailMerge.Execute : un dictionnaire nom -> valeur) puis
/// FusionnerChampsTableaux (:758-796, MailMerge.ExecuteWithRegions : les zones « TableStart:Nom » ... « TableEnd:Nom » repetees pour chaque
/// enregistrement de la source de donnees, imbriquees), avec le nettoyage RemoveUnusedFields | RemoveContainingFields | RemoveUnusedRegions :
/// un champ sans valeur est retire, une zone sans enregistrement aussi. Les champs « Image(l;h):Nom » recoivent une image (AmiImageParametrableCallback :
/// -1 = taille reelle, une seule dimension donnee = l'autre a l'echelle ; l'unite est le pixel a 96 points par pouce, mesure sur le bordereau
/// 4448513 de RIG_DEV : 142 pixels rendus 106,5 pt).
/// La V3 fusionne le XML de la maquette (document, en-tetes, pieds) sans Aspose ni Word :
///   - un champ (MERGEFIELD complexe w:fldChar debut / separation / fin, ou w:fldSimple) est remplace par un texte a la mise en forme de son
///     resultat (« \n » devient un saut de ligne, « \t » une tabulation) ; un champ qui n'est pas un MERGEFIELD (PAGE, DATE...) reste tel quel ;
///   - une zone dont le debut et la fin sont dans le meme paragraphe repete ce morceau de paragraphe ; dans deux lignes d'un tableau (ou deux
///     cellules d'une ligne), ces lignes ; ailleurs, les paragraphes et tableaux de l'une a l'autre ;
///   - <see cref="FusionnerCopies"/> met plusieurs fusions de la meme maquette bout a bout, une section chacune (AmiAsposeWord.MergeFiles).
/// Le resultat est un .docx que le Word du poste ouvre (RIG v2 le rangeait en .doc, SaveDoc : meme texte, autre format de fichier).
/// </summary>
public static class FusionDocx
{
    private static readonly XNamespace W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
    private static readonly XNamespace R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private static readonly XNamespace Wp = "http://schemas.openxmlformats.org/drawingml/2006/wordprocessingDrawing";
    private static readonly XNamespace A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private static readonly XNamespace Pic = "http://schemas.openxmlformats.org/drawingml/2006/picture";
    private static readonly XNamespace Rel = "http://schemas.openxmlformats.org/package/2006/relationships";
    private static readonly XNamespace Ct = "http://schemas.openxmlformats.org/package/2006/content-types";
    /// <summary>L'element provisoire qui tient la place d'un champ pendant la fusion (jamais ecrit dans le document).</summary>
    private static readonly XName Champ = XName.Get("champ", "urn:rigv3:fusion-docx");

    /// <summary>Une image a poser dans un champ « Image(l;h):Nom » : le fichier (PNG, GIF, JPEG ou BMP), son extension et sa taille en pixels.</summary>
    public sealed record Image(byte[] Octets, string Extension, int LargeurPx, int HauteurPx)
    {
        /// <summary>L'image d'un fichier : son type lu dans ses premiers octets, sa taille (<see cref="MoteurModelesHtml.Dimensions"/>) ; null si
        /// ce n'est pas une image connue.</summary>
        public static Image? De(byte[] octets)
        {
            var extension = octets switch
            {
                [0x89, (byte)'P', (byte)'N', (byte)'G', ..] => "png",
                [(byte)'G', (byte)'I', (byte)'F', ..] => "gif",
                [0xFF, 0xD8, ..] => "jpeg",
                [(byte)'B', (byte)'M', ..] => "bmp",
                _ => null,
            };
            if (extension is null) return null;
            var (l, h) = MoteurModelesHtml.Dimensions(octets);
            return l > 0 && h > 0 ? new Image(octets, extension, l, h) : null;
        }
    }

    /// <summary>Les donnees d'une fusion : les champs (texte, ou <see cref="Image"/>) et les zones (leurs enregistrements, par nom).</summary>
    public sealed class Donnees
    {
        public Dictionary<string, object?> Champs { get; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, List<Donnees>> Zones { get; } = new(StringComparer.OrdinalIgnoreCase);

        public Donnees Avec(string nom, object? valeur)
        {
            Champs[nom] = valeur;
            return this;
        }

        public Donnees Zone(string nom, IEnumerable<Donnees> enregistrements)
        {
            Zones[nom] = [.. enregistrements];
            return this;
        }
    }

    /// <summary>La maquette fusionnee avec <paramref name="donnees"/>.</summary>
    public static byte[] Fusionner(byte[] maquette, Donnees donnees) => FusionnerCopies(maquette, [donnees]);

    /// <summary>La maquette fusionnee une fois par element de <paramref name="copies"/>, les copies bout a bout, une section chacune ; les en-tetes
    /// et pieds de page avec la premiere.</summary>
    public static byte[] FusionnerCopies(byte[] maquette, IReadOnlyList<Donnees> copies)
    {
        if (copies.Count == 0) throw new ArgumentException("Au moins une copie.", nameof(copies));
        var parties = Lire(maquette);
        var paquet = new Paquet(parties);
        foreach (var nom in parties.Keys.Where(EstPartieTexte).ToList())
        {
            var xml = XDocument.Parse(Encoding.UTF8.GetString(parties[nom]), LoadOptions.PreserveWhitespace);
            Normaliser(xml.Root!);
            if (nom == "word/document.xml")
            {
                var corps = xml.Root!.Element(W + "body")!;
                var section = corps.Elements(W + "sectPr").LastOrDefault();
                section?.Remove();
                var modele = corps.Nodes().ToList();
                corps.RemoveNodes();
                for (var i = 0; i < copies.Count; i++)
                {
                    var copie = new XElement(W + "body", modele.Select(n => n is XElement e ? new XElement(e) : (object)n));
                    FusionnerConteneur(copie, [copies[i]], paquet, nom);
                    corps.Add(copie.Nodes());
                    if (i < copies.Count - 1 && section is not null)
                        corps.Add(new XElement(W + "p", new XElement(W + "pPr", new XElement(section))));
                }
                if (section is not null) corps.Add(section);
            }
            else FusionnerConteneur(xml.Root!, [copies[0]], paquet, nom);
            parties[nom] = Ecrire(xml);
        }
        return paquet.Ecrire();
    }

    /// <summary>Les noms des champs MERGEFIELD d'une maquette (document, en-tetes, pieds), zones comprises, dans l'ordre.</summary>
    public static IReadOnlyList<string> Champs(byte[] maquette)
    {
        var noms = new List<string>();
        foreach (var (nom, octets) in Lire(maquette))
        {
            if (!EstPartieTexte(nom)) continue;
            var xml = XDocument.Parse(Encoding.UTF8.GetString(octets), LoadOptions.PreserveWhitespace);
            Normaliser(xml.Root!);
            noms.AddRange(xml.Root!.Descendants(Champ).Select(c => NomChamp((string)c.Attribute("instr")!)).OfType<string>());
        }
        return noms;
    }

    internal static bool EstPartieTexte(string nom)
        => nom == "word/document.xml" || Regex.IsMatch(nom, @"^word/(header|footer)\d*\.xml$", RegexOptions.CultureInvariant);

    // ------------------------------------------------------------------------------------------------------------- LES CHAMPS

    /// <summary>Remplace chaque champ (w:fldChar debut ... fin dans un meme paragraphe, ou w:fldSimple) par un element provisoire qui garde son
    /// instruction, la mise en forme de son resultat et ses noeuds d'origine (remis tels quels si ce n'est pas un MERGEFIELD).</summary>
    private static void Normaliser(XElement racine)
    {
        foreach (var simple in racine.Descendants(W + "fldSimple").ToList())
        {
            var rpr = simple.Descendants(W + "rPr").FirstOrDefault();
            simple.ReplaceWith(new XElement(Champ, new XAttribute("instr", (string?)simple.Attribute(W + "instr") ?? ""),
                new XElement("format", rpr is null ? null : new XElement(rpr)), new XElement("origine", new XElement(simple))));
        }
        foreach (var p in racine.Descendants(W + "p").ToList())
        {
            var enfants = p.Elements().ToList();
            for (var i = 0; i < enfants.Count; i++)
            {
                if (TypeFldChar(enfants[i]) != "begin") continue;
                var profondeur = 0;
                var fin = -1;
                for (var j = i; j < enfants.Count; j++)
                {
                    var t = TypeFldChar(enfants[j]);
                    if (t == "begin") profondeur++;
                    else if (t == "end" && --profondeur == 0) { fin = j; break; }
                }
                if (fin < 0) break;
                var noeuds = enfants.GetRange(i, fin - i + 1);
                var instr = new StringBuilder();
                XElement? format = null;
                var niveau = 0;
                var separe = false;
                foreach (var n in noeuds)
                {
                    var t = TypeFldChar(n);
                    if (t == "begin") { niveau++; continue; }
                    if (t == "end") { niveau--; continue; }
                    if (t == "separate" && niveau == 1) { separe = true; continue; }
                    if (niveau != 1) continue;
                    if (!separe) foreach (var it in n.Descendants(W + "instrText")) instr.Append(it.Value);
                    else if (format is null && n.Name == W + "r" && n.Element(W + "t") is not null) format = n.Element(W + "rPr");
                }
                format ??= noeuds[0].Element(W + "rPr");
                var champ = new XElement(Champ, new XAttribute("instr", instr.ToString()),
                    new XElement("format", format is null ? null : new XElement(format)), new XElement("origine", noeuds.Select(n => new XElement(n))));
                noeuds[0].AddBeforeSelf(champ);
                foreach (var n in noeuds) n.Remove();
                enfants = p.Elements().ToList();
                i = enfants.IndexOf(champ);
            }
        }
    }

    private static string? TypeFldChar(XElement e)
        => e.Name == W + "r" ? (string?)e.Element(W + "fldChar")?.Attribute(W + "fldCharType") : null;

    /// <summary>Le nom d'un MERGEFIELD (« MERGEFIELD  "N° du dépôt"  \* MERGEFORMAT » -> « N° du dépôt ») ; null pour un autre champ.</summary>
    private static string? NomChamp(string instr)
    {
        var m = Regex.Match(instr.Trim(), @"^MERGEFIELD\s+(?:""(?<n>[^""]*)""|(?<n>\S+))", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
        return m.Success ? m.Groups["n"].Value.Trim() : null;
    }

    // ------------------------------------------------------------------------------------------------------------- LES ZONES PUIS LES CHAMPS

    /// <summary>Fusionne les zones puis les champs de <paramref name="conteneur"/> ; <paramref name="portees"/> : l'enregistrement courant en
    /// dernier, ses parents avant (un champ absent de l'enregistrement est cherche chez ses parents).
    /// Un champ dont aucune donnee ne porte le nom est retire dans une zone (nettoyage RemoveUnusedFields d'ExecuteWithRegions) et GARDE hors
    /// zone (<paramref name="dansZone"/> faux) : mesure le 19/12/2026 sur les deux recapitulatifs de cloture LOT2_CLOT_RECAP de RIG_DEV (4448591,
    /// 4435292), dont l'en-tete de tableau garde « Défendeur«s» » (le champ « s », absent du flux, n'est pas retire par la fusion de RIG v2) ;
    /// aucune autre maquette mesuree n'a de champ sans donnee hors zone.</summary>
    private static void FusionnerConteneur(XElement conteneur, IReadOnlyList<Donnees> portees, Paquet paquet, string partie, bool dansZone = false)
    {
        while (conteneur.Descendants(Champ).FirstOrDefault(c => Zone(c) is { Marque: "TableStart" }) is { } debut)
        {
            var nom = Zone(debut)!.Value.Nom;
            var fin = FinDeZone(conteneur, debut, nom);
            if (fin is null) { debut.Remove(); continue; }
            var bloc = Bloc(debut, fin);
            var enregistrements = portees.Reverse().Select(p => p.Zones.GetValueOrDefault(nom)).FirstOrDefault(z => z is not null) ?? [];
            var ancre = bloc[0];
            foreach (var enr in enregistrements)
            {
                var copie = new XElement("bloc", bloc.Select(n => new XElement(n)));
                // Les marques de debut et de fin de CETTE zone (premiere et derniere de la copie) sont retirees ; les zones imbriquees restent.
                copie.Descendants(Champ).First(c => Zone(c) is { Marque: "TableStart" } z && Egal(z.Nom, nom)).Remove();
                copie.Descendants(Champ).Last(c => Zone(c) is { Marque: "TableEnd" } z && Egal(z.Nom, nom)).Remove();
                FusionnerConteneur(copie, [.. portees, enr], paquet, partie, dansZone: true);
                ancre.AddBeforeSelf(copie.Nodes());
            }
            foreach (var n in bloc) n.Remove();
        }
        foreach (var champ in conteneur.Descendants(Champ).ToList())
        {
            var instr = (string)champ.Attribute("instr")!;
            var nom = NomChamp(instr);
            if (nom is null) { champ.ReplaceWith(champ.Element("origine")!.Elements()); continue; }
            var format = champ.Element("format")!.Element(W + "rPr");
            var image = Regex.Match(nom, @"^Image(?:\((?<l>-?\d+);(?<h>-?\d+)\))?:(?<n>.+)$", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
            var cle = image.Success ? image.Groups["n"].Value : nom;
            var (connu, valeur) = portees.Reverse().Select(p => p.Champs.TryGetValue(cle, out var v) ? (true, v) : (false, null)).FirstOrDefault(x => x.Item1);
            if (valeur is Image img)
            {
                var l = image.Success && image.Groups["l"].Success ? int.Parse(image.Groups["l"].Value, CultureInfo.InvariantCulture) : -1;
                var h = image.Success && image.Groups["h"].Success ? int.Parse(image.Groups["h"].Value, CultureInfo.InvariantCulture) : -1;
                champ.ReplaceWith(paquet.RunImage(partie, img, l, h, format));
            }
            else if (!connu && !dansZone && Zone(champ) is null) champ.ReplaceWith(champ.Element("origine")!.Elements());
            else if (valeur is null || image.Success) champ.Remove();
            else EcrireTexte(champ, Casse(Convert.ToString(valeur, CultureInfo.GetCultureInfo("fr-FR")) ?? "", instr), format);
        }
    }

    /// <summary>Dans une valeur, un paragraphe de plus (« \n » n'est qu'un saut de ligne) : Aspose coupe le paragraphe du champ, chaque morceau garde sa mise en forme.
    /// Mesure sur la lettre d'envoi 4429833 de RIG_DEV : ses deux defendeurs font deux paragraphes, suivis d'un vide.</summary>
    public const char Paragraphe = '\u2029';

    private static void EcrireTexte(XElement champ, string texte, XElement? format)
    {
        var morceaux = texte.Split(Paragraphe);
        if (morceaux.Length == 1 || champ.Parent is not { } p || p.Name != W + "p") { champ.ReplaceWith(RunsTexte(texte.Replace(Paragraphe, '\n'), format)); return; }
        var suite = champ.NodesAfterSelf().ToList();
        foreach (var n in suite) n.Remove();
        champ.ReplaceWith(RunsTexte(morceaux[0], format));
        var courant = p;
        foreach (var morceau in morceaux.Skip(1))
        {
            var suivant = new XElement(W + "p", p.Element(W + "pPr") is { } forme ? new XElement(forme) : null, RunsTexte(morceau, format));
            courant.AddAfterSelf(suivant);
            courant = suivant;
        }
        courant.Add(suite);
    }

    /// <summary>Le format de texte d'un champ (« \* Caps » : chaque mot en majuscule initiale, le reste en minuscules ; « \* FirstCap » : la
    /// premiere lettre en majuscule ; « \* Upper », « \* Lower »), comme Word et Aspose l'appliquent au resultat ; MERGEFORMAT n'y change rien.
    /// Mesure sur LOT2_CLOT_RECAP : « SELARL BERTHELOT prise en la personne de MASSELON » (\* Caps) imprime « Selarl Berthelot Prise En La
    /// Personne De Masselon ».</summary>
    private static string Casse(string texte, string instr)
    {
        var fr = CultureInfo.GetCultureInfo("fr-FR");
        foreach (Match m in Regex.Matches(instr, @"\\\*\s*(\w+)", RegexOptions.CultureInvariant))
            texte = m.Groups[1].Value.ToUpperInvariant() switch
            {
                "CAPS" => Regex.Replace(texte.ToLower(fr), @"(?<=^|\s)\p{Ll}", x => x.Value.ToUpper(fr)),
                "FIRSTCAP" => texte.Length > 0 ? char.ToUpper(texte[0], fr) + texte[1..] : texte,
                "UPPER" => texte.ToUpper(fr),
                "LOWER" => texte.ToLower(fr),
                _ => texte,
            };
        return texte;
    }

    private static (string Marque, string Nom)? Zone(XElement champ)
        => NomChamp((string)champ.Attribute("instr")!) is { } n && Regex.Match(n, @"^(TableStart|TableEnd):(.+)$", RegexOptions.IgnoreCase) is { Success: true } m
            ? (m.Groups[1].Value.Equals("TableStart", StringComparison.OrdinalIgnoreCase) ? "TableStart" : "TableEnd", m.Groups[2].Value.Trim())
            : null;

    private static bool Egal(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    /// <summary>La fin de la zone ouverte par <paramref name="debut"/> : le « TableEnd » du meme nom qui la ferme (zones du meme nom imbriquees comptees).</summary>
    private static XElement? FinDeZone(XElement conteneur, XElement debut, string nom)
    {
        var profondeur = 0;
        var vu = false;
        foreach (var c in conteneur.Descendants(Champ))
        {
            if (c == debut) { vu = true; profondeur = 1; continue; }
            if (!vu || Zone(c) is not { } z || !Egal(z.Nom, nom)) continue;
            profondeur += z.Marque == "TableStart" ? 1 : -1;
            if (profondeur == 0) return c;
        }
        return null;
    }

    /// <summary>Les noeuds freres que la zone repete : le morceau de paragraphe, les lignes du tableau, ou les paragraphes et tableaux.</summary>
    private static List<XElement> Bloc(XElement debut, XElement fin)
    {
        var commun = debut.Ancestors().First(a => fin.Ancestors().Contains(a));
        if (commun.Name == W + "p" && debut.Parent == fin.Parent)
            return [.. debut.ElementsAfterSelf().TakeWhile(e => e != fin).Prepend(debut).Append(fin)];
        if (commun.Name == W + "tr") return [commun];
        var premier = debut.AncestorsAndSelf().First(a => a.Parent == commun);
        var dernier = fin.AncestorsAndSelf().First(a => a.Parent == commun);
        return [.. premier.ElementsAfterSelf().TakeWhile(e => e != dernier).Prepend(premier).Append(dernier)];
    }

    private static IEnumerable<XElement> RunsTexte(string texte, XElement? format)
    {
        texte = new string([.. texte.Where(c => c >= ' ' || c is '\t' or '\n' or '\r')]);
        var lignes = texte.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n');
        var run = new XElement(W + "r", format is null ? null : new XElement(format));
        for (var i = 0; i < lignes.Length; i++)
        {
            if (i > 0) run.Add(new XElement(W + "br"));
            var morceaux = lignes[i].Split('\t');
            for (var j = 0; j < morceaux.Length; j++)
            {
                if (j > 0) run.Add(new XElement(W + "tab"));
                if (morceaux[j].Length > 0) run.Add(new XElement(W + "t", new XAttribute(XNamespace.Xml + "space", "preserve"), morceaux[j]));
            }
        }
        yield return run;
    }

    // ------------------------------------------------------------------------------------------------------------- LE PAQUET (ZIP)

    internal static Dictionary<string, byte[]> Lire(byte[] docx)
    {
        using var zip = new ZipArchive(new MemoryStream(docx), ZipArchiveMode.Read);
        var parties = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var e in zip.Entries)
        {
            using var s = e.Open();
            using var m = new MemoryStream();
            s.CopyTo(m);
            parties[e.FullName] = m.ToArray();
        }
        return parties;
    }

    internal static byte[] Ecrire(XDocument xml)
    {
        using var m = new MemoryStream();
        using (var w = XmlWriter.Create(m, new XmlWriterSettings { Encoding = new UTF8Encoding(false), Indent = false }))
            xml.Save(w);
        return m.ToArray();
    }

    /// <summary>Les parties du .docx et ce que les images y ajoutent (fichiers de word/media, relations, type PNG).</summary>
    internal sealed class Paquet(Dictionary<string, byte[]> parties)
    {
        private int _image;
        private int _dessin = 1000;
        private readonly HashSet<string> _extensions = new(StringComparer.OrdinalIgnoreCase);

        public XElement RunImage(string partie, Image img, int largeur, int hauteur, XElement? format)
        {
            double l = largeur, h = hauteur;
            if (l <= 0 && h <= 0) (l, h) = (img.LargeurPx, img.HauteurPx);
            else if (h <= 0) h = img.HauteurPx * l / img.LargeurPx;
            else if (l <= 0) l = img.LargeurPx * h / img.HauteurPx;
            var cx = (long)Math.Round(l * 9525);
            var cy = (long)Math.Round(h * 9525);
            var media = $"media/rigv3_image{++_image}.{img.Extension}";
            parties["word/" + media] = img.Octets;
            _extensions.Add(img.Extension);
            var id = AjouterRelation(partie, media);
            var n = ++_dessin;
            return new XElement(W + "r", format is null ? null : new XElement(format),
                new XElement(W + "drawing",
                    new XElement(Wp + "inline", new XAttribute("distT", 0), new XAttribute("distB", 0), new XAttribute("distL", 0), new XAttribute("distR", 0),
                        new XElement(Wp + "extent", new XAttribute("cx", cx), new XAttribute("cy", cy)),
                        new XElement(Wp + "docPr", new XAttribute("id", n), new XAttribute("name", $"Image {n}")),
                        new XElement(A + "graphic",
                            new XElement(A + "graphicData", new XAttribute("uri", Pic.NamespaceName),
                                new XElement(Pic + "pic",
                                    new XElement(Pic + "nvPicPr", new XElement(Pic + "cNvPr", new XAttribute("id", n), new XAttribute("name", $"image{n}.{img.Extension}")),
                                        new XElement(Pic + "cNvPicPr")),
                                    new XElement(Pic + "blipFill", new XElement(A + "blip", new XAttribute(R + "embed", id)),
                                        new XElement(A + "stretch", new XElement(A + "fillRect"))),
                                    new XElement(Pic + "spPr",
                                        new XElement(A + "xfrm", new XElement(A + "off", new XAttribute("x", 0), new XAttribute("y", 0)),
                                            new XElement(A + "ext", new XAttribute("cx", cx), new XAttribute("cy", cy))),
                                        new XElement(A + "prstGeom", new XAttribute("prst", "rect"), new XElement(A + "avLst")))))))));
        }

        private string AjouterRelation(string partie, string cible)
        {
            var nomRels = "word/_rels/" + Path.GetFileName(partie) + ".rels";
            var rels = parties.TryGetValue(nomRels, out var o)
                ? XDocument.Parse(Encoding.UTF8.GetString(o))
                : new XDocument(new XElement(Rel + "Relationships"));
            var id = "rIdRigV3Img" + _image;
            rels.Root!.Add(new XElement(Rel + "Relationship", new XAttribute("Id", id),
                new XAttribute("Type", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/image"), new XAttribute("Target", cible)));
            parties[nomRels] = FusionDocx.Ecrire(rels);
            return id;
        }

        public byte[] Ecrire()
        {
            if (_extensions.Count > 0)
            {
                var types = XDocument.Parse(Encoding.UTF8.GetString(parties["[Content_Types].xml"]));
                foreach (var ext in _extensions)
                    if (!types.Root!.Elements(Ct + "Default").Any(d => string.Equals((string?)d.Attribute("Extension"), ext, StringComparison.OrdinalIgnoreCase)))
                        types.Root.AddFirst(new XElement(Ct + "Default", new XAttribute("Extension", ext), new XAttribute("ContentType", "image/" + ext)));
                parties["[Content_Types].xml"] = FusionDocx.Ecrire(types);
            }
            using var m = new MemoryStream();
            using (var zip = new ZipArchive(m, ZipArchiveMode.Create, leaveOpen: true))
            {
                // [Content_Types].xml en premier, comme Word l'ecrit.
                foreach (var (nom, octets) in parties.OrderBy(p => p.Key == "[Content_Types].xml" ? 0 : 1))
                {
                    var e = zip.CreateEntry(nom, CompressionLevel.Optimal);
                    using var s = e.Open();
                    s.Write(octets);
                }
            }
            return m.ToArray();
        }
    }
}
