using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;
using RigV3.Serveur.Socle.Editions;

// LES MODELES QUE RIG v2 IMPRIME AVEC LEUR VERSION WORD (MQTT_USE_DOCX ; Serveur/Socle/Editions/ModelesWord.cs, lot 5 du plan-30d57fd7, 24/12/2026). Le document de RIG v2
// fait avec le .docx se reconnait a son nom de fichier (« maquetteOri<CODE>.v2.doc »). Pour celui-la, la V3 fabrique aussi sa version Word et le banc compare, lus par le meme Word :
//   - le texte mot a mot et les images (comme les autres modeles) ;
//   - la mise en page : nombre de pages, tableaux (lignes et colonnes), taille de chaque image, et chaque paragraphe du corps, meme vide, avec sa page et sa hauteur sur la page ;
//   - la position horizontale du debut et de la fin de chaque paragraphe qui porte du texte ou une image (PositionHorizontale.cs, lot 36 du plan-30d57fd7).
internal static partial class Programme
{
    /// <summary>Le document de RIG v2 vient-il de la version Word du modele ?</summary>
    private static async Task<bool> EstVersionWordAsync(SqlConnection v2, string numero)
    {
        var (nom, le) = ("", DateTime.MinValue);
        await using (var cmd = new SqlCommand("SELECT ISNULL(GDRG_NOM_FICHIER, ''), GDRG_DATE_ARCHIVAGE FROM dbo.GED_RIG WHERE GDRG_NUM_DOCUMENT = @n", v2))
        {
            cmd.Parameters.AddWithValue("@n", numero);
            await using var r = await cmd.ExecuteReaderAsync();
            if (await r.ReadAsync()) (nom, le) = (r.GetString(0), r.IsDBNull(1) ? DateTime.MinValue : r.GetDateTime(1));
        }
        return EstVersionWord(nom, le, await VersionsWordAsync(v2));
    }

    private static Dictionary<string, DateTime>? _versionsWord;

    /// <summary>Le nom de chaque version Word en service dans RIG v2, et le jour ou la premiere de ce nom y est entree.</summary>
    private static async Task<IReadOnlyDictionary<string, DateTime>> VersionsWordAsync(SqlConnection v2)
    {
        if (_versionsWord is not null) return _versionsWord;
        var versions = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        await using var cmd = new SqlCommand("""
            SELECT g.GDRG_NOM_FICHIER, CASE WHEN g.GDRG_NOM_FICHIER LIKE '%.v[0-9]%.docx' THEN g.GDRG_DATE_ARCHIVAGE ELSE (SELECT MIN(p.GDRG_DATE_ARCHIVAGE) FROM dbo.GED_RIG AS p
                WHERE p.GDRG_NOM_FICHIER = g.GDRG_NOM_FICHIER AND p.GDRG_APPLICATION_ARCHIVAGE IN ('testMaquette', 'MajMaquette', g.GDRG_APPLICATION_ARCHIVAGE)) END FROM dbo.MAQUETTE AS m INNER LOOP JOIN dbo.GED_RIG AS g ON g.GDRG_NUM_DOCUMENT = m.MQTT_NUM_DOCUMENT_DOCX
            WHERE m.MQTT_USE_DOCX = 1 AND g.GDRG_NOM_FICHIER IS NOT NULL AND g.GDRG_DATE_ARCHIVAGE IS NOT NULL
            """, v2) { CommandTimeout = 600 };
        await using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync()) versions[r.GetString(0).Trim()] = r.GetDateTime(1);
        return _versionsWord = versions;
    }

    /// <summary>Le document porte le nom de sa maquette Word : « maquetteOri(CODE).v2.doc », ou, d'une maquette reprise a la main, « LOT2_CERT_OPP.doc » pour « LOT2_CERT_OPP.docx » ; de celle-ci,
    /// seuls comptent les documents faits depuis la premiere version que RIG_DEV a gardee ; chacun se rejoue avec celle de son jour (<see cref="MaquetteDuJourAsync"/>).</summary>
    private static bool EstVersionWord(string nom, DateTime le, IReadOnlyDictionary<string, DateTime> versions)
        => Regex.IsMatch(nom, @"\.v\d+\.docx?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)
           || versions.TryGetValue(Path.ChangeExtension(nom.Trim(), ".docx"), out var depuis) && le >= depuis;

    /// <summary>Les zones repetees d'une maquette Word, sans base ni Word : deux regles mesurees sur les documents de RIG v2, dont une seule ligne blanche de trop ou de moins ne se verrait
    /// que sur un dossier a deux sommes, deux dirigeants ou une partie intervenante.</summary>
    private static void ZonesRepetees()
    {
        static string Champ(string code) => $"<w:r><w:fldChar w:fldCharType=\"begin\"/></w:r><w:r><w:instrText>MERGEFIELD {code}</w:instrText></w:r><w:r><w:fldChar w:fldCharType=\"separate\"/></w:r><w:r><w:t>x</w:t></w:r><w:r><w:fldChar w:fldCharType=\"end\"/></w:r>";
        static string Fusion(string corps, params string[][] etapes) => string.Join("|", Fusionnee(corps, etapes).Select(p => p.Texte));
        static List<(string Texte, string Retrait)> Fusionnee(string corps, string[][] etapes)
        {
            var flux = new XElement("DOCUMENT", etapes.Select(e => new XElement("ETAPE", new XAttribute("LIBELLE", "Chefs"), e.Select(s => new XElement("OPERATION", new XAttribute("LIBELLE", "Chef"),
                new XElement("ULT", new XAttribute("LIBELLE", "texte"), new XAttribute("VALEUR", s)))))));
            var partie = $"<w:document xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\"><w:body>{corps}</w:body></w:document>";
            var fusionnee = XDocument.Parse(Encoding.UTF8.GetString(FusionMaquette.FusionnerPartie(Encoding.UTF8.GetBytes(partie), new DonneesFusion(new Dictionary<string, string>(), flux) { CommeAspose = true })).TrimStart('\uFEFF'));
            return [.. fusionnee.Descendants(FusionMaquette.W + "p").Select(p => (string.Concat(p.Descendants(FusionMaquette.W + "t").Select(t => t.Value)),
                (string?)p.Element(FusionMaquette.W + "pPr")?.Element(FusionMaquette.W + "ind")?.Attribute(FusionMaquette.W + "left") ?? "0"))];
        }
        var zone = $"<w:p>{Champ("TableStart:Chefs")}{Champ("TableStart:Chef")}{Champ("Chefs-Chef-texte")}</w:p><w:p>{Champ("TableEnd:Chef")}{Champ("TableEnd:Chefs")}</w:p>";
        var deux = Fusion(zone, ["100 euros"], ["20 euros"]);
        Exiger(deux == "100 euros||20 euros|", $"fusion Word : une zone qui remplit ses paragraphes se répète par paragraphes entiers, une ligne blanche entre deux sommes ({deux})");
        var interieure = Fusion(zone, ["100 euros", "20 euros"]);
        Exiger(interieure == "100 euros|20 euros|", $"fusion Word : la zone qu'elle contient se joint, aucune ligne blanche entre deux établissements ({interieure})");
        var pleine = Fusion($"<w:p>{Champ("TableStart:Chefs")}{Champ("TableStart:Chef")}<w:r><w:t>Nom</w:t></w:r></w:p><w:p>{Champ("Chefs-Chef-texte")}{Champ("TableEnd:Chef")}{Champ("TableEnd:Chefs")}</w:p>", ["100 euros", "20 euros"]);
        Exiger(pleine == "Nom|100 euros|Nom|20 euros", $"fusion Word : la zone contenue qui finit par du texte garde ses paragraphes, chaque dirigeant à sa ligne ({pleine})");
        var une = Fusion(zone, ["100 euros"]);
        Exiger(une == "100 euros|", $"fusion Word : la même zone, une seule somme ({une})");
        // Le morceau de paragraphe qui precede la zone n'est pas a elle : les occurrences se joignent (recepisse 4448284).
        var jointe = Fusion($"<w:p><w:r><w:t>Soit </w:t></w:r>{Champ("TableStart:Chefs")}{Champ("TableStart:Chef")}{Champ("Chefs-Chef-texte")}</w:p><w:p>{Champ("TableEnd:Chef")}{Champ("TableEnd:Chefs")}</w:p>", ["100 euros"]);
        Exiger(jointe == "Soit 100 euros|", $"fusion Word : une zone précédée de texte garde ce texte ({jointe})");
        // Le retrait du paragraphe ou se rejoignent deux morceaux : la partie (retrait 0), puis son avocat (retrait 567).
        static string Retraits(string premier, string dernier, params string[][] etapes)
            => string.Join("|", Fusionnee($"<w:p>{premier}</w:p><w:p><w:pPr><w:ind w:left=\"567\"/></w:pPr>{dernier}</w:p>", etapes).Select(p => $"{p.Texte}@{p.Retrait}"));
        const string Partie = "<w:r><w:t>Partie</w:t></w:r>", Suite = "<w:r><w:t>suite</w:t></w:r>", Avocat = "<w:r><w:t>Avocat</w:t></w:r>";
        var absent = Champ("TableStart:Absente") + Avocat + Champ("TableEnd:Absente");
        var sansAvocat = Retraits(Partie + Champ("TableStart:Absente"), Avocat + Champ("TableEnd:Absente"));
        Exiger(sansAvocat == "Partie@0", $"fusion Word : une partie sans avocat garde son retrait (3801_CONVOC_CX, 4448139 ; {sansAvocat})");
        var sansAvocatImbrique = Retraits(Partie + Champ("TableStart:Chefs"), absent + Champ("TableEnd:Chefs"), ["100 euros"]);
        Exiger(sansAvocatImbrique == "Partie@0", $"fusion Word : de même quand la zone vide finit celle de la partie (LOT2_RECU, 4448367 ; {sansAvocatImbrique})");
        var rienAvant = Retraits(Champ("TableStart:Absente") + Avocat, Champ("TableEnd:Absente") + Suite);
        Exiger(rienAvant == "suite@567", $"fusion Word : sans rien avant elle, la zone vide laisse la mise en forme de ce qui la suit (récépissé 4448284 ; {rienAvant})");
        var avecAvocat = Retraits(Partie + Champ("TableStart:Chefs"), Avocat + Champ("TableEnd:Chefs"), ["100 euros"]);
        Exiger(avecAvocat == "Partie@0|Avocat@567", $"fusion Word : l'avocat, lui, a son retrait ({avecAvocat})");
        var jointes = Retraits(Champ("TableStart:Chefs") + Partie, Champ("TableEnd:Chefs") + Suite, ["100 euros"]);
        Exiger(jointes == "Partie@0|suite@567", $"fusion Word : après une zone remplie, la suite a la mise en forme du dernier morceau (récépissé 4448419 ; {jointes})");
        // Un tiret, la region, puis son contenu dans le paragraphe suivant : rien ne se joint d'une occurrence a la suivante (fix-ok: le tiret avant la region suffisait a les joindre).
        var tiret = Retraits("<w:r><w:t>- </w:t></w:r>" + Champ("TableStart:Chefs"), Partie + Champ("TableEnd:Chefs"), ["100 euros"], ["20 euros"]);
        Exiger(tiret == "- @0|Partie@567|@0|Partie@567", $"fusion Word : chaque créancier sous un tiret garde son paragraphe et son retrait (3801_ORDO_JCRPGELSOM, 4447787 ; {tiret})");
        // « Chefs-Chef(tabulation)-texte » : RIG v2 lit le champ « Chefs-Chef », qui n'a pas de valeur ; sans tabulation, la valeur.
        var coupe = Fusion($"<w:p>{Champ("TableStart:Chefs")}{Champ("TableStart:Chef")}<w:r><w:t>[</w:t></w:r>{Champ("Chefs-Chef</w:instrText></w:r><w:r><w:tab/></w:r><w:r><w:instrText>-texte")}<w:r><w:t>]</w:t></w:r>{Champ("TableEnd:Chef")}{Champ("TableEnd:Chefs")}</w:p>", ["100 euros"]);
        Exiger(coupe == "[]", $"fusion Word : le nom d'un champ s'arrête à la première tabulation ({coupe})");
        // La zone contenue se ferme avant ses donnees (3801_HEVEPC) : RIG v2 la referme apres, et chaque occurrence sort.
        var refermee = Fusion($"<w:p>{Champ("TableStart:Chefs")}{Champ("TableStart:Chef")}{Champ("TableEnd:Chef")}{Champ("Chefs-Chef-texte")}{Champ("TableEnd:Chefs")}</w:p>", ["100 euros", "20 euros"]);
        Exiger(refermee == "100 euros20 euros", $"fusion Word : une zone fermée avant ses données sort toutes ses occurrences ({refermee})");
        // Un champ « IF » dont les champs de fusion ont recu leur valeur (LOT2_CERT_FAILLITE) ; le guillemet d'une valeur n'en ferme pas le texte.
        static string Si(string comparateur) => "<w:r><w:fldChar w:fldCharType=\"begin\"/></w:r><w:r><w:instrText xml:space=\"preserve\"> IF \"</w:instrText></w:r>" + Champ("Chefs-Chef-texte")
            + $"<w:r><w:instrText xml:space=\"preserve\">\" {comparateur} \"\" \"Soit </w:instrText></w:r>" + Champ("Chefs-Chef-texte")
            + "<w:r><w:instrText xml:space=\"preserve\">\" Néant. </w:instrText></w:r><w:r><w:fldChar w:fldCharType=\"separate\"/></w:r><w:r><w:fldChar w:fldCharType=\"end\"/></w:r>";
        string Condition(string comparateur, string valeur) => Fusion($"<w:p>{Champ("TableStart:Chefs")}{Champ("TableStart:Chef")}{Si(comparateur)}{Champ("TableEnd:Chef")}{Champ("TableEnd:Chefs")}</w:p>", [valeur]);
        var conditions = string.Join(" / ", Condition("&lt;&gt;", "20 \"euros\""), Condition("&lt;&gt;", ""), Condition("=", ""));
        Exiger(conditions == "Soit 20 \"euros\" / Néant. / Soit ", $"fusion Word : un champ IF rend la branche que ses valeurs choisissent ({conditions})");
    }

    /// <summary>La maquette Word qu'avait RIG v2 quand il a fait ce document, si le modele a change depuis (LOT2_CERT_FAILLITE, remplace le 17/12/2026) ; null : celle d'aujourd'hui convient. Un document
    /// « CODE.doc » vient d'une maquette « CODE.docx », rangee dans la GED a chaque version.</summary>
    private static async Task<byte[]?> MaquetteDuJourAsync(SqlConnection v2, string modele, string numero)
    {
        await using var cmd = new SqlCommand("""
            SELECT TOP (1) m.GDRG_NUM_DOCUMENT FROM dbo.GED_RIG AS d INNER JOIN dbo.GED_RIG AS m ON m.GDRG_NOM_FICHIER = @modele + '.docx' AND m.GDRG_DATE_ARCHIVAGE <= d.GDRG_DATE_ARCHIVAGE
            WHERE d.GDRG_NUM_DOCUMENT = @n AND d.GDRG_NOM_FICHIER = @modele + '.doc' AND m.GDRG_APPLICATION_ARCHIVAGE IN ('testMaquette', 'MajMaquette') ORDER BY m.GDRG_DATE_ARCHIVAGE DESC
            """, v2) { CommandTimeout = 600 };
        cmd.Parameters.AddWithValue("@modele", modele.Trim());
        cmd.Parameters.AddWithValue("@n", numero);
        return await cmd.ExecuteScalarAsync() is string maquette ? await DocumentV2Async(v2, maquette) : null;
    }

    /// <summary>La mise en page d'un document, lue par Word. Une ligne : page, hauteur du paragraphe sur la page (points), texte, et sa place en largeur.</summary>
    private sealed record MiseEnPage(int Pages, string[] Tableaux, string[] Images, (int Page, double Hauteur, string Texte, Largeur Largeur)[] Lignes)
    {
        /// <summary>Un paragraphe a moins de deux points de sa place : l'arrondi du .doc (Word 97) face au .docx.</summary>
        private const double Tolerance = 2;

        /// <summary>Ce que <paramref name="v3"/> a de different ; vide : la meme mise en page.</summary>
        public List<string> Ecarts(MiseEnPage v3)
        {
            var ecarts = new List<string>();
            if (Pages != v3.Pages) ecarts.Add($"pages : {Pages} dans RIG v2, {v3.Pages} dans la V3");
            if (!Tableaux.SequenceEqual(v3.Tableaux)) ecarts.Add($"tableaux : {string.Join(", ", Tableaux)} dans RIG v2, {string.Join(", ", v3.Tableaux)} dans la V3");
            if (!Images.SequenceEqual(v3.Images)) ecarts.Add($"images : {string.Join(", ", Images)} dans RIG v2, {string.Join(", ", v3.Images)} dans la V3");
            for (var i = 0; i < Math.Max(Lignes.Length, v3.Lignes.Length); i++)
            {
                if (i >= Lignes.Length || i >= v3.Lignes.Length) { ecarts.Add($"paragraphes : {Lignes.Length} dans RIG v2, {v3.Lignes.Length} dans la V3"); break; }
                var (a, b) = (Lignes[i], v3.Lignes[i]);
                // Les blancs de fin de ligne ne se voient pas ; les mots sont compares avant.
                if (a.Texte.TrimEnd() == b.Texte.TrimEnd() && a.Page == b.Page && Math.Abs(a.Hauteur - b.Hauteur) <= Tolerance)
                {
                    // Un paragraphe decale en largeur se nomme lui-meme, avant la ligne plus bas que son texte coupe plus tot a fait descendre.
                    if (a.Largeur.Ecart(b.Largeur) is not { } decale) continue;
                    ecarts.Add($"paragraphe {i + 1} : « {Court(a.Texte)} » page {a.Page}, {decale}");
                    break;
                }
                ecarts.Add($"paragraphe {i + 1} : « {Court(a.Texte)} » page {a.Page} à {a.Hauteur:0.#} pt dans RIG v2, « {Court(b.Texte)} » page {b.Page} à {b.Hauteur:0.#} pt dans la V3");
                break;
            }
            return ecarts;
        }
    }

    private sealed partial class LecteurWord
    {
        /// <summary>La mise en page de <paramref name="contenu"/> ; <paramref name="pdf"/> : le chemin ou l'ecrire aussi en PDF, pour la regarder.</summary>
        public MiseEnPage? Lire(byte[] contenu, string extension, string? pdf)
        {
            MiseEnPage? resultat = null;
            using var fin = new ManualResetEventSlim();
            _travaux.Add(() =>
            {
                var fichier = Path.Combine(_dossier, $"{Guid.NewGuid():N}{extension}");
                try
                {
                    File.WriteAllBytes(fichier, contenu);
                    _word ??= RigV3Desktop.Pont.WordProtege.Creer(Type.GetTypeFromProgID("Word.Application") ?? throw new IOException("Word n'est pas installé sur ce poste"));
                    dynamic d = RigV3Desktop.Pont.WordProtege.Ouvrir((object)_word, fichier, affiche: true);
                    try { resultat = Lire(d, pdf); }
                    finally { d.Close(0); }
                }
                catch (Exception e) when (e is System.Runtime.InteropServices.COMException or MissingMemberException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException or IOException)
                {
                    Console.WriteLine($"       (Word : {e.Message})");
                    try { _word?.Quit(0); } catch (System.Runtime.InteropServices.COMException) { }
                    _word = null;
                }
                finally
                {
                    try { File.Delete(fichier); } catch (IOException) { }
                    fin.Set();
                }
            });
            fin.Wait();
            return resultat;
        }

        private static MiseEnPage Lire(dynamic d, string? pdf)
        {
            // L'export d'abord : il finit la mise en page. Mesuree avant lui, la hauteur d'un paragraphe voisin d'un cadre change d'une lecture a l'autre (3801_01FRAISETAT, 4448317).
            if (pdf is not null) d.ExportAsFixedFormat(pdf, 17);
            d.Repaginate();
            var tableaux = new List<string>();
            foreach (dynamic t in d.Tables) tableaux.Add($"{(int)t.Rows.Count}×{(int)t.Columns.Count}");
            // Les images du corps, des en-tetes et des pieds que la page montre ; celles qui flottent (codes carres).
            var images = new List<string>();
            foreach (dynamic recit in d.StoryRanges)
                foreach (dynamic i in recit.InlineShapes)
                    images.Add($"{Math.Round((double)i.Width)}×{Math.Round((double)i.Height)} pt");
            foreach (dynamic forme in d.Shapes) images.Add($"flottante {Math.Round((double)forme.Width)}×{Math.Round((double)forme.Height)} pt");
            // Une hauteur lue pendant que Word finit sa mise en page est fausse (3801_01FRAISETAT, 4448317 : trois lectures, trois valeurs) : deux lectures de suite identiques, quand un ecart est a confirmer (avec le PDF).
            List<(int, double, string, Largeur)> lignes = Paragraphes(d);
            for (var essai = 0; pdf is not null && essai < 5; essai++)
            {
                d.Repaginate();
                List<(int, double, string, Largeur)> encore = Paragraphes(d);
                if (encore.SequenceEqual(lignes)) break;
                lignes = encore;
            }
            return new((int)d.ComputeStatistics(2), [.. tableaux], [.. images.Order(StringComparer.Ordinal)], [.. lignes]);
        }

        private static List<(int, double, string, Largeur)> Paragraphes(dynamic d)
        {
            var lignes = new List<(int, double, string, Largeur)>();
            foreach (dynamic p in d.Paragraphs)
            {
                dynamic r = p.Range;
                var texte = Regex.Replace(((string)r.Text).Replace('\v', '¶'), @"[\x00-\x1F]", "");
                // Une image dans le texte : « / » dans un .docx, un caractere de controle dans un .doc ; ses dimensions sont comparees a part.
                var image = (int)r.InlineShapes.Count > 0;
                var largeur = image || !string.IsNullOrWhiteSpace(texte) ? Largeur.Lire(r) : Largeur.Invisible;
                if (image) texte = texte.Replace("/", "", StringComparison.Ordinal);
                r.Collapse(1);
                lignes.Add(((int)r.Information(3), Math.Round(Convert.ToDouble((object)r.Information(6), CultureInfo.InvariantCulture), 1), texte, largeur));
            }
            return lignes;
        }
    }

    /// <summary>La fusion Word seule : la maquette de la base V3 et le XML que RIG v2 a range pour la meme edition, contre son document. Les donnees d'un modele « couvert » sont deja prouvees : il
    /// ne lui faut que ceci pour passer a sa version Word, et aucun dossier a recopier.</summary>
    private static async Task<ResultatProcessus> FusionWordSeuleAsync(SqlConnection v3, SqlConnection v2, LecteurWord word, string modele, int id, string sortie)
    {
        if (await MoteurModelesHtml.EditionAsync(v2, id, CancellationToken.None, "dbo") is not { NumeroDocument: { } numero } e || await FluxV2Async(v2, id) is not { } flux || await DocumentV2Async(v2, numero) is not { } docV2)
            return new(false, false, 0, 0, "XML ou document de RIG v2 illisible dans RIG_DEV");
        if (await ModelesWord.DocumentAsync(v3, e, flux, await DateDocumentV2Async(v2, numero), CancellationToken.None, await MaquetteDuJourAsync(v2, modele, numero)) is not { } docx) return new(true, false, 0, 0, "pas de version Word dans la base V3");
        var texteV2 = word.Lire(docV2, ".doc");
        var images = word.Images;
        var texteV3 = word.Lire(docx, ".docx");
        if (texteV2 is null || texteV3 is null) return new(true, false, 0, 0, "Word ne lit pas l'un des deux documents");
        var (manquent, deTrop, mots) = Ecarts(texteV2.Select(SansTypographie).SelectMany(Mots), texteV3.Select(SansTypographie).SelectMany(Mots));
        var ecarts = new List<string>();
        if (manquent.Count + deTrop.Count > 0) ecarts.Add($"manquent à la V3 {string.Join(", ", manquent.Take(8))} ; en trop {string.Join(", ", deTrop.Take(8))}");
        if (images != word.Images) ecarts.Add($"images {images} V2, {word.Images} V3");
        var dossier = Path.Combine(sortie, "word");
        ecarts.AddRange(EcartsDeMiseEnPage(word, docV2, docx, dossier, $"{NomSur(modele)}-{id}"));
        // « --garder » : les documents egaux aussi, pour lire leur page a cote de celle de RIG v2.
        if (ecarts.Count > 0 || Argument("--garder") is not null)
        {
            Directory.CreateDirectory(dossier);
            await File.WriteAllBytesAsync(Path.Combine(dossier, $"{NomSur(modele)}-{id}-v2.doc"), docV2);
            await File.WriteAllBytesAsync(Path.Combine(dossier, $"{NomSur(modele)}-{id}-v3.docx"), docx);
        }
        return new(true, ecarts.Count == 0, 0, mots, string.Join(" ; ", ecarts));
    }

    /// <summary>Les ecarts de mise en page entre le document Word de RIG v2 et celui de la V3 ; les deux PDF dans <paramref name="dossier"/>, pour les regarder cote a cote.</summary>
    private static List<string> EcartsDeMiseEnPage(LecteurWord word, byte[] docV2, byte[] docV3, string dossier, string nom)
    {
        // Word place un cadre (framePr) a des hauteurs differentes d'une ouverture a l'autre, document de RIG v2 compris (3801_01FRAISETAT, 4448317) : egal si, en trois ouvertures, une mise en
        // page de l'un est aussi une mise en page de l'autre. Un vrai ecart (texte, page, tableau, paragraphe deplace) n'est jamais d'accord.
        var (vusV2, vusV3) = (new List<MiseEnPage>(), new List<MiseEnPage>());
        for (var essai = 0; essai < 3; essai++)
        {
            if (word.Lire(docV2, ".doc", null) is { } a) vusV2.Add(a);
            if (word.Lire(docV3, ".docx", null) is { } b) vusV3.Add(b);
            if (vusV2.Any(x => vusV3.Any(y => x.Ecarts(y).Count == 0))) return [];
        }
        Directory.CreateDirectory(dossier);
        var (v2, v3) = (word.Lire(docV2, ".doc", Path.Combine(dossier, $"{nom}-v2.pdf")), word.Lire(docV3, ".docx", Path.Combine(dossier, $"{nom}-v3.pdf")));
        return v2 is null || v3 is null ? ["Word ne lit pas l'un des deux documents"] : v2.Ecarts(v3);
    }
}
