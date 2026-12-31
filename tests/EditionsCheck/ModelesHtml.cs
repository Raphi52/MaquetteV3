using System.Collections.Concurrent;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using Microsoft.Data.SqlClient;
using RigV3.Serveur.Socle.Editions;

// LES MODELES « RIG .html » DE RIG v2 FABRIQUES PAR LA V3 (lot 1 du plan-e9308773, 19/12/2026 ; Serveur/Socle/Editions/MoteurModelesHtml.cs).
//   1. Les quatre modeles HTML les plus demandes (ReferencesHtml), chacun sur une demande d'edition de RIG_DEV dont RIG v2 a produit le document :
//      la V3 extrait les donnees de SA base (FluxModelesHtml, copie de dev completee des affaires : Outils\Repetition\DonneesDev.cs,
//      EditionsDeReference), fusionne le modele de SA base (v2.MAQUETTE) et rend l'archive web ; le banc compare CHAMP PAR CHAMP (chaque ULT que le
//      modele lit, dans chaque etape et operation : la valeur de la V3 contre celle du XML que RIG v2 a pose en GED) puis MOT A MOT (le texte visible
//      des deux documents, en-tetes et pieds compris, lus par le meme Word du poste).
//   2. « --serie » : chaque modele RIG .html prioritaire (P1 de editions.md) qui a un document V2 lisible dans RIG_DEV (le plus recent, produit
//      depuis le modele HTML), fusionne par la V3 avec le XML de cette demande ; resultat dans %TEMP%\EditionsCheck\serie-modeles-html.tsv.
internal static partial class Programme
{
    /// <summary>Les demandes d'edition de reference : une par modele, document V2 produit par la fusion HTML (nom « maquette.doc »).</summary>
    private static readonly (string Modele, int Edition)[] ReferencesHtml =
    [
        ("LOT2_ENVOI_FORMA_RCS", 4450383),   // lettre d'envoi RCS, demande 7062753 (DCA dematerialise d'AATLANTIDE, 27/11/2026)
        ("LOT2_CDCA_CERTIF_DEP", 4450385),   // certificat de depot des comptes, meme demande
        ("3801_CODE_BARRE", 4435248),     // feuille code-barre d'une piece deposee (evenement de procedure, 25/08/2026, dernier document de la fusion HTML)
        ("3801_DEPOT_PC", 4433365),       // certificat de depot PC (depot SAI, 06/07/2026, dernier document de la fusion HTML)
    ];

    /// <summary>« --serie » : la serie entiere ; « --serie=A,B » : ces modeles seulement.</summary>
    private static string? ArgumentSerie => Environment.GetCommandLineArgs().FirstOrDefault(a => a.StartsWith("--serie", StringComparison.OrdinalIgnoreCase));

    private static bool SerieModelesHtml => ArgumentSerie is not null;

    // ------------------------------------------------------------------------------------------------------------- 1. LES QUATRE REFERENCES

    private static async Task ModelesHtmlAsync(SqlConnection v3, SqlConnection v2, string sortie)
    {
        using var word = new LecteurWord();
        foreach (var (modele, id) in ReferencesHtml)
        {
            Console.WriteLine();
            Console.WriteLine($"=== Modèle RIG .html {modele}, demande d'édition {id}");
            var e = await MoteurModelesHtml.EditionAsync(v2, id, CancellationToken.None, "dbo");
            if (e is null || e.Maquette != modele) { Exiger(false, $"{modele} : RIG_DEV porte la demande d'édition {id} de ce modèle ({e?.Maquette ?? "absente"})"); continue; }
            Exiger(FluxModelesHtml.SaitExtraire(e.Processus, e.Maquette), $"{modele} : la V3 extrait les données de son processus {e.Processus}");
            var fluxV2 = await FluxV2Async(v2, id);
            var docV2 = e.NumeroDocument is null ? null : await DocumentV2Async(v2, e.NumeroDocument);
            if (fluxV2 is null || docV2 is null) { Exiger(false, $"{modele} : RIG_DEV porte le XML et le document de la demande {id}"); continue; }
            var fluxV3 = await FluxModelesHtml.FluxAsync(v3, e, CancellationToken.None, DateTime.Now);
            if (fluxV3 is null) { Exiger(false, $"{modele} : la V3 extrait les données de la demande {id} de SA base (compléter la copie de dev : .\\donnees-dev.ps1 -Completer)"); continue; }
            var m = await MoteurModelesHtml.ModeleAsync(v3, modele, CancellationToken.None, MoteurModelesHtml.Origine);
            if (m is null) { Exiger(false, $"{modele} : la base V3 porte le modèle (v2.MAQUETTE et son archive .ht2)"); continue; }
            Exiger(MoteurModelesHtml.NonRepris(m) is null, $"{modele} : le modèle n'a rien que la V3 ne refait pas ({MoteurModelesHtml.NonRepris(m) ?? "rien"})");

            // Champ par champ : chaque ULT que le modele lit, dans chaque occurrence de son etape et de son operation.
            var champsV2 = Champs(m, fluxV2);
            var champsV3 = Champs(m, fluxV3);
            var ecarts = EcartsDeChamps(champsV2, champsV3);
            Exiger(champsV2.Count > 0 && ecarts.Count == 0,
                $"{modele} : les champs lus par le modèle sont ceux de RIG v2 ({champsV2.Count} dans son XML){(ecarts.Count == 0 ? "" : $" -- {ecarts.Count} écart(s) : {string.Join(" ; ", ecarts)}")}");

            // Mot a mot : le document de la V3 (depuis SA base) et celui de RIG v2, lus par le meme Word.
            var c = await MoteurModelesHtml.ContexteAsync(v3, e, await DateDocumentV2Async(v2, e.NumeroDocument!), CancellationToken.None);
            var docV3 = MoteurModelesHtml.Fabriquer(m, fluxV3, c);
            await File.WriteAllBytesAsync(Path.Combine(sortie, $"{modele}-{id}-v3.doc"), docV3.Octets);
            await File.WriteAllBytesAsync(Path.Combine(sortie, $"{modele}-{id}-v2.doc"), docV2);
            var texteV2 = word.Lire(docV2, ".doc");
            var imagesV2 = word.Images;
            var texteV3 = word.Lire(docV3.Octets, ".doc");
            if (texteV2 is null || texteV3 is null) { Exiger(false, $"{modele} : Word lit les deux documents"); continue; }
            Exiger(imagesV2 == word.Images, $"{modele} : les mêmes images dans le texte (logo, sceau : {imagesV2} dans le document de RIG v2, {word.Images} dans celui de la V3)");
            await File.WriteAllLinesAsync(Path.Combine(sortie, $"{modele}-{id}-v2.txt"), texteV2);
            await File.WriteAllLinesAsync(Path.Combine(sortie, $"{modele}-{id}-v3.txt"), texteV3);
            ComparerMots($"{modele} (demande d'édition {id})", texteV2.SelectMany(Mots), texteV3.SelectMany(Mots));

            // « Visualiser » dans la V3 : une edition de ce modele que RIG v2 n'a pas produite (posee par la V3 dans SA base, phase C) s'offre a
            // l'apercu (EditionsV2.VisualisablesAsync) et rend le document de la V3 (EditionsV2.DocumentAsync -> MaquettesV3.DocumentEditionAsync),
            // que le Word du poste lit (Pont/ApercuEditionPlan.cs, ConversionWord) -- son numero de demande y est imprime.
            var nonProduites = new List<(int Id, string Demande)>();
            await using (var cmd = new SqlCommand("""
                SELECT TOP (5) de.DMNED_ID_DMNED, ISNULL(d.NumeroDemande, '') FROM v2.DEMANDE_EDITION AS de LEFT JOIN rcs.Demande AS d ON d.Id = de.DMNED_ID_DMND
                WHERE de.DMNED_CODE_MAQUETTE = @m AND de.DMNED_NUM_DOCUMENT_EDITION IS NULL ORDER BY de.DMNED_ID_DMNED DESC
                """, v3))
            {
                cmd.Parameters.AddWithValue("@m", modele);
                await using var r = await cmd.ExecuteReaderAsync();
                while (await r.ReadAsync()) nonProduites.Add((r.GetInt32(0), r.GetString(1).Trim()));
            }
            if (await VisualisableAsync(v3, nonProduites) is { } vue) { await VisualiserAsync(vue); continue; }
            // Les essais du 03/12/2026 ont perdu leur demande dans la copie de dev, partagee : l'edition de reference, remise « non produite » dans une transaction annulee.
            await AnnuleAsync(v3, async () =>
            {
                await SqlAsync(v3, $"UPDATE v2.DEMANDE_EDITION SET DMNED_NUM_DOCUMENT_EDITION = NULL WHERE DMNED_ID_DMNED = {id}");
                var demande = await ScalaireAsync(v3, $"SELECT ISNULL(d.NumeroDemande, '') FROM v2.DEMANDE_EDITION AS de LEFT JOIN rcs.Demande AS d ON d.Id = de.DMNED_ID_DMND WHERE de.DMNED_ID_DMNED = {id}") as string;
                if (demande is null && nonProduites.Count == 0) Console.WriteLine($"       ({modele} : aucune édition non produite dans la base V3, « Visualiser » non rejoué)");
                else await VisualiserAsync(demande is null ? null : await VisualisableAsync(v3, [(id, demande.Trim())]));
            });

            async Task VisualiserAsync((int Id, string Demande, RigV3.Contrats.EcransGeneres.DocumentEdition Document)? rendu)
            {
                var imprimeDemande = MoteurModelesHtml.References(m).Any(rf => rf.Ult is "NumDemande" or "Numero Demande");
                var extension = Path.GetExtension(rendu?.Document.Nom);
                var texte = rendu?.Document.Contenu is { } octets ? word.Lire(octets, extension!) : null;
                if (rendu?.Document.Contenu is { } o) await File.WriteAllBytesAsync(Path.Combine(sortie, $"{modele}-{rendu.Value.Id}-visualiser-v3{extension}"), o);
                Exiger(rendu is { Document.Type: null } && extension == (ModelesWord.Repris.Contains(modele) && m.Souple ? ".docx" : ".doc") && texte is { Length: > 0 }
                       && (!imprimeDemande || rendu.Value.Demande.Length > 0 && texte.Any(t => t.Contains(rendu.Value.Demande, StringComparison.Ordinal))),
                    $"{modele} : « Visualiser » de l'édition non produite {rendu?.Id} de la base V3 rend le document de la V3 ({rendu?.Document.Nom ?? "rien"}, "
                    + $"{texte?.Length ?? 0} paragraphes lus par Word{(imprimeDemande ? $", la demande {rendu?.Demande} y est imprimée" : "")})");
            }
        }
    }

    /// <summary>La premiere de ces editions non produites dont la base V3 porte les entites (la copie de dev n'a pas tous les dossiers : 200 lignes par table), et son document.</summary>
    private static async Task<(int Id, string Demande, RigV3.Contrats.EcransGeneres.DocumentEdition Document)?> VisualisableAsync(SqlConnection v3, List<(int Id, string Demande)> nonProduites)
    {
        var fabricables = await MaquettesV3.FabricablesAsync(v3, [.. nonProduites.Select(x => x.Id)], CancellationToken.None);
        foreach (var (id, demande) in nonProduites.Where(x => fabricables.Contains(x.Id)))
            if (await MaquettesV3.DocumentEditionAsync(v3, id, DateTime.Now, CancellationToken.None) is { } d) return (id, demande, d);
        return null;
    }

    /// <summary>Les champs qu'un modele lit dans un XML : « etape #j › operation #i › [ult] » et la VALEUR brute, dans l'ordre du modele puis du XML.</summary>
    private static List<(string Champ, string Valeur)> Champs(MoteurModelesHtml.Modele m, XmlDocument flux)
    {
        var champs = new List<(string, string)>();
        var vus = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (etape, operation, ult) in MoteurModelesHtml.References(m))
        {
            if (!vus.Add($"{etape}|{operation}|{ult}")) continue;
            var etapes = flux.DocumentElement!.ChildNodes.Cast<XmlNode>().Where(n => (n.Attributes?["LIBELLE"]?.Value ?? "").Trim() == etape).ToList();
            for (var j = 0; j < etapes.Count; j++)
            {
                var ops = etapes[j].ChildNodes.Cast<XmlNode>().Where(n => (n.Attributes?["LIBELLE"]?.Value ?? "") == operation).ToList();
                for (var i = 0; i < ops.Count; i++)
                    foreach (var u in Lus(ops[i], ult))
                        champs.Add(($"{etape} #{j + 1} › {operation} #{i + 1} › [{ult}]", u.Attributes!["VALEUR"]?.Value ?? ""));
            }
        }
        return champs;

        // Comme la fusion (MoteurModelesHtml.Remplacer) : a la lettre pres, sinon, pour un modele Word, sans regarder les majuscules, les blancs ni les « _ ». Sans cela, LOT2_CERT_OPP
        // etait dit « donnees egales » alors que son dossier du registre manquait a la V3 (lot 13 du plan-9ec7f16d).
        List<XmlNode> Lus(XmlNode operation, string ult)
        {
            var exacts = operation.ChildNodes.Cast<XmlNode>().Where(n => n.Attributes?["LIBELLE"]?.Value == ult).ToList();
            if (exacts.Count > 0 || !m.Souple) return exacts;
            static string Serrer(string s) => string.Concat(s.Where(c => !char.IsWhiteSpace(c) && c != '_'));
            return [.. operation.ChildNodes.Cast<XmlNode>().Where(n => Serrer(n.Attributes?["LIBELLE"]?.Value ?? "").Equals(Serrer(ult), StringComparison.OrdinalIgnoreCase)).Take(1)];
        }
    }

    /// <summary>Le XML de donnees que RIG v2 a pose en GED pour l'edition (DMNED_NUM_DOCUMENT_FLUX).</summary>
    private static async Task<XmlDocument?> FluxV2Async(SqlConnection v2, int id)
    {
        string? numero;
        await using (var cmd = new SqlCommand("SELECT CONVERT(varchar(64), DMNED_NUM_DOCUMENT_FLUX) FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMNED = @id", v2))
        {
            cmd.Parameters.AddWithValue("@id", id);
            numero = await cmd.ExecuteScalarAsync() as string;
        }
        if (numero is null || await DocumentV2Async(v2, numero) is not { } octets) return null;
        var doc = new XmlDocument();
        try { doc.Load(new MemoryStream(octets)); }
        catch (XmlException) { return null; }
        return doc;
    }

    /// <summary>Le moment ou RIG v2 a produit le document (GDRG_DATE_ARCHIVAGE) : la date que sa fusion a imprimee pour (Date).</summary>
    private static async Task<DateTime> DateDocumentV2Async(SqlConnection v2, string numero)
    {
        await using var cmd = new SqlCommand("SELECT GDRG_DATE_ARCHIVAGE FROM dbo.GED_RIG WHERE GDRG_NUM_DOCUMENT = @n", v2);
        cmd.Parameters.AddWithValue("@n", numero);
        return await cmd.ExecuteScalarAsync() is DateTime d ? d : DateTime.Now;
    }

    // ------------------------------------------------------------------------------------------------------------- 2. LA SERIE

    private sealed record ResultatSerie(string Modele, int Edition, string Statut, string Ecart);

    /// <summary>La serie : chaque modele RIG .html P1 de editions.md, sur la derniere demande de RIG_DEV dont le document (fusion HTML) et le XML sont
    /// lisibles ; la V3 fusionne son modele (base V3) avec ce XML et le banc compare mot a mot. Rend 0 quand la serie a tourne.</summary>
    private static async Task<int> SerieAsync(SqlConnection v3, SqlConnection v2, string sortie)
    {
        var editions = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../docs/reconstruction/couverture-v2/editions.md"));
        var p1 = File.ReadLines(editions).Select(l => Regex.Match(l, @"^\| ([^|]+) \| [^|]*\(RIG \.html\) \|.*\(P1\) \|$"))
                     .Where(x => x.Success).Select(x => x.Groups[1].Value.Trim()).Distinct().ToList();
        if (ArgumentSerie!.Split('=', 2) is [_, var filtre]) p1 = [.. p1.Where(x => filtre.Split(',').Contains(x, StringComparer.Ordinal))];
        Console.WriteLine($"Série : {p1.Count} modèles RIG .html P1 dans {editions}");
        var candidats = await CandidatsAsync(v2, p1);
        Console.WriteLine($"  {candidats.Count} ont un document V2 lisible produit par la fusion HTML, avec son XML, dans RIG_DEV");
        var resultats = new List<ResultatSerie>();
        foreach (var modele in p1.Where(x => !candidats.ContainsKey(x))) resultats.Add(new(modele, 0, "sans document", "aucun document V2 lisible produit par la fusion HTML"));
        using var word = new LecteurWord();
        var n = 0;
        foreach (var (modele, id) in candidats.OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            n++;
            ResultatSerie r;
            try { r = await UnModeleAsync(v3, v2, word, modele, id, sortie); }
            catch (Exception ex) when (ex is SqlException or IOException or XmlException or InvalidOperationException)
            { r = new(modele, id, "erreur", ex.Message.Replace('\t', ' ').Replace('\n', ' ')); }
            resultats.Add(r);
            Console.WriteLine($"  [{n}/{candidats.Count}] {r.Statut,-10} {modele} ({id}) {r.Ecart}");
        }
        var tsv = Path.Combine(sortie, "serie-modeles-html.tsv");
        await File.WriteAllLinesAsync(tsv, resultats.OrderBy(r => r.Modele, StringComparer.Ordinal)
            .Select(r => $"{r.Modele}\t{r.Edition}\t{r.Statut}\t{r.Ecart}"));
        Console.WriteLine();
        foreach (var g in resultats.GroupBy(r => r.Statut).OrderBy(g => g.Key)) Console.WriteLine($"  {g.Key} : {g.Count()}");
        Console.WriteLine($"SERIE : {resultats.Count} modèles, {resultats.Count(r => r.Statut == "identique")} identiques ; détail : {tsv}");
        return 0;
    }

    private static async Task<ResultatSerie> UnModeleAsync(SqlConnection v3, SqlConnection v2, LecteurWord word, string modele, int id, string sortie)
    {
        var e = await MoteurModelesHtml.EditionAsync(v2, id, CancellationToken.None, "dbo");
        if (e?.NumeroDocument is null)
        {
            await using var cmd = new SqlCommand("SELECT ISNULL(DMNED_TYPE_GENERATION, '') FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMNED = @id", v2);
            cmd.Parameters.AddWithValue("@id", id);
            return new(modele, id, "autre génération", $"type de génération {await cmd.ExecuteScalarAsync()} : pas une fusion HTML (FUSION_RIG)");
        }
        var m = await MoteurModelesHtml.ModeleAsync(v3, modele, CancellationToken.None, MoteurModelesHtml.Origine);
        if (m is null) return new(modele, id, "sans modèle", "modèle absent de la base V3 (v2.MAQUETTE ou son archive .ht2)");
        if (MoteurModelesHtml.NonRepris(m) is { } non) return new(modele, id, "non repris", non);
        var flux = await FluxV2Async(v2, id);
        var docV2 = await DocumentV2Async(v2, e.NumeroDocument);
        if (flux is null || docV2 is null) return new(modele, id, "sans document", "XML ou document V2 illisible");
        var c = await MoteurModelesHtml.ContexteAsync(v3, e, await DateDocumentV2Async(v2, e.NumeroDocument), CancellationToken.None);
        // Le XML DMND_INTERROMPU de la demande (balises speciales « (=chemin) ») : celui de RIG_DEV, comme le XML de donnees ; la demande n'est pas
        // forcement dans la copie de dev.
        if (e.IdDemande is { } dmnd)
        {
            await using var cmd = new SqlCommand("SELECT CONVERT(nvarchar(max), DMND_INTERROMPU) FROM dbo.DEMANDE WHERE DMND_ID_DMND = @d", v2);
            cmd.Parameters.AddWithValue("@d", dmnd);
            await using var r = await cmd.ExecuteReaderAsync();
            if (await r.ReadAsync()) c = c with { AvecDemande = true, Interrompu = r.IsDBNull(0) ? null : r.GetString(0) };
        }
        var docV3 = MoteurModelesHtml.Fabriquer(m, flux, c);
        var texteV2 = word.Lire(docV2, ".doc");
        var imagesV2 = word.Images;
        var texteV3 = word.Lire(docV3.Octets, ".doc");
        if (texteV2 is null || texteV3 is null) return new(modele, id, "erreur", "Word ne lit pas l'un des documents");
        var (manquent, deTrop, total) = Ecarts(texteV2.SelectMany(Mots), texteV3.SelectMany(Mots));
        var images = imagesV2 == word.Images ? "" : $" ; images : {imagesV2} V2, {word.Images} V3";
        if (manquent.Count == 0 && deTrop.Count == 0 && images.Length == 0) return new(modele, id, "identique", $"{total} mots, {imagesV2} image(s)");
        var dossier = Path.Combine(sortie, "serie");
        Directory.CreateDirectory(dossier);
        var fichier = string.Concat(modele.Select(ch => Path.GetInvalidFileNameChars().Contains(ch) ? '_' : ch)) + "-" + id;
        await File.WriteAllBytesAsync(Path.Combine(dossier, $"{fichier}-v3.doc"), docV3.Octets);
        await File.WriteAllLinesAsync(Path.Combine(dossier, $"{fichier}-v2.txt"), texteV2);
        await File.WriteAllLinesAsync(Path.Combine(dossier, $"{fichier}-v3.txt"), texteV3);
        return new(modele, id, "écart", $"{total} mots V2 ; manquent à la V3 : {string.Join(", ", manquent.Take(8))} ; en trop : {string.Join(", ", deTrop.Take(8))}{images}");
    }

    private static (List<string> Manquent, List<string> DeTrop, int Total) Ecarts(IEnumerable<string> v2, IEnumerable<string> v3)
    {
        var a = v2.Select(Norme).Where(m => m.Length > 0).GroupBy(m => m).ToDictionary(g => g.Key, g => g.Count());
        var b = v3.Select(Norme).Where(m => m.Length > 0).GroupBy(m => m).ToDictionary(g => g.Key, g => g.Count());
        return (a.Where(p => p.Value > b.GetValueOrDefault(p.Key)).Select(p => $"{p.Key}×{p.Value - b.GetValueOrDefault(p.Key)}").ToList(),
                b.Where(p => p.Value > a.GetValueOrDefault(p.Key)).Select(p => $"{p.Key}×{p.Value - a.GetValueOrDefault(p.Key)}").ToList(),
                a.Values.Sum());
    }

    /// <summary>Pour chaque modele, la derniere demande d'edition de RIG_DEV dont le document (Word 97 « maquette.doc », produit par la fusion HTML,
    /// pas par la maquette .docx d'Aspose) et le XML sont lisibles dans GED_RIG.</summary>
    private static async Task<Dictionary<string, int>> CandidatsAsync(SqlConnection v2, List<string> modeles)
    {
        // Modele par modele (index IDX_DMNED_CODE_MAQUETTE) : ses 6 000 dernieres demandes (celles d'un modele passe a la maquette .docx le
        // 31/08/2026 sont produites par Aspose : 3801_CODE_BARRE en a ~5 000 depuis), puis leurs documents par cle de GED_RIG. Une seule
        // requete sur tous les modeles (ROW_NUMBER sur DEMANDE_EDITION jointe deux fois a GED_RIG) depassait 5 minutes (mesure du 19/12/2026).
        var resultat = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var modele in modeles)
        {
            await using var cmd = new SqlCommand("""
                SELECT TOP (1) d.DMNED_ID_DMNED
                FROM (SELECT TOP (6000) DMNED_ID_DMNED, DMNED_NUM_DOCUMENT_EDITION, DMNED_NUM_DOCUMENT_FLUX FROM dbo.DEMANDE_EDITION
                      WHERE DMNED_CODE_MAQUETTE = @m AND DMNED_DATE_CREATION >= '2025-01-01' AND DMNED_NUM_DOCUMENT_EDITION IS NOT NULL
                      ORDER BY DMNED_ID_DMNED DESC) AS d
                JOIN dbo.GED_RIG AS g ON g.GDRG_NUM_DOCUMENT = d.DMNED_NUM_DOCUMENT_EDITION
                JOIN dbo.GED_RIG AS f ON f.GDRG_NUM_DOCUMENT = d.DMNED_NUM_DOCUMENT_FLUX
                WHERE g.GDRG_EXTENSION = 'doc' AND g.GDRG_NOM_FICHIER = 'maquette.doc' AND g.GDRG_FICHIER IS NOT NULL AND f.GDRG_FICHIER IS NOT NULL
                ORDER BY d.DMNED_ID_DMNED DESC
                """, v2) { CommandTimeout = 120 };
            cmd.Parameters.AddWithValue("@m", modele);
            if (await cmd.ExecuteScalarAsync() is int id) resultat[modele] = id;
        }
        return resultat;
    }

    // ------------------------------------------------------------------------------------------------------------- LECTURE PAR WORD

    /// <summary>
    /// Le TEXTE VISIBLE d'un document Word, lu par le Word du poste (une instance invisible, sur un fil STA a elle, gardee pour toute la serie) :
    /// le corps, les en-tetes et pieds qui s'impriment (premiere page et pages paires seulement si le document les distingue) et les zones de texte,
    /// paragraphe par paragraphe, sans texte masque ni paragraphe ecrit en blanc. RIG v2 rend ses modeles HTML par Word (ServiceWord) ; la V3 rend le
    /// sien par le Word du poste (ConversionWord) : le banc lit les deux documents de la meme facon.
    /// </summary>
    private sealed partial class LecteurWord : IDisposable
    {
        private readonly BlockingCollection<Action> _travaux = [];
        private readonly Thread _fil;
        private dynamic? _word;
        private readonly string _dossier = Path.Combine(Path.GetTempPath(), "EditionsCheck", "word");

        /// <summary>Les images (dans le texte) du dernier document lu.</summary>
        public int Images { get; private set; }

        public LecteurWord()
        {
            Directory.CreateDirectory(_dossier);
            _fil = new Thread(() => { foreach (var t in _travaux.GetConsumingEnumerable()) t(); }) { IsBackground = true };
            _fil.SetApartmentState(ApartmentState.STA);
            _fil.Start();
        }

        public string[]? Lire(byte[] contenu, string extension)
        {
            string[]? resultat = null;
            using var fin = new ManualResetEventSlim();
            _travaux.Add(() =>
            {
                var fichier = Path.Combine(_dossier, $"{Guid.NewGuid():N}{extension}");
                try
                {
                    File.WriteAllBytes(fichier, contenu);
                    try { resultat = LireDansWord(fichier); }
                    // Le serveur Word de la serie a disparu (RPC_S_SERVER_UNAVAILABLE 0x800706BA, RPC_S_CALL_FAILED 0x800706BE : vu le 19/12/2026
                    // au 150e document d'une serie, le document suivant s'ouvrait) : un Word neuf relit CE document, une fois. Un document qui fait
                    // tomber Word a chaque ouverture echoue encore, et c'est dit.
                    catch (System.Runtime.InteropServices.COMException e) when ((uint)e.HResult is 0x800706BA or 0x800706BE)
                    {
                        Console.WriteLine($"       (Word : {e.Message} -- Word relance pour ce document)");
                        _word = null;
                        resultat = LireDansWord(fichier);
                    }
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

        private string[] LireDansWord(string fichier)
        {
            if (_word is null)
            {
                var type = Type.GetTypeFromProgID("Word.Application") ?? throw new IOException("Word n'est pas installé sur ce poste");
                _word = RigV3Desktop.Pont.WordProtege.Creer(type);
            }
            dynamic d = RigV3Desktop.Pont.WordProtege.Ouvrir((object)_word, fichier, affiche: true);
            Images = 0;
            try
            {
                bool impaires = (int)d.PageSetup.OddAndEvenPagesHeaderFooter != 0;
                bool premiere = (int)d.PageSetup.DifferentFirstPageHeaderFooter != 0;
                // Le numéro et le nombre de pages (PAGE, type 33 ; NUMPAGES, type 26) sont des champs dont RIG v2 a rangé la valeur ; ceux de la V3 se calculent à l'ouverture : tous sont
                // recalculés par le même Word, avant que les images ne soient retirées.
                d.Repaginate();
                var pages = Convert.ToString((object)d.ComputeStatistics(2), System.Globalization.CultureInfo.InvariantCulture);
                foreach (dynamic story in d.StoryRanges)
                    for (dynamic? s = story; s is not null; s = s.NextStoryRange)
                        foreach (dynamic champ in s.Fields)
                        {
                            if ((int)champ.Type == 26) champ.Result.Text = pages;
                            else if ((int)champ.Type == 33 && (int)s.StoryType == 1) champ.Result.Text = Convert.ToString((object)champ.Result.Information(3), System.Globalization.CultureInfo.InvariantCulture);
                        }
                // Une forme flottante (image, zone de texte) compte aussi : le .doc de RIG v2, repasse par le service Word, y met les codes carres que la V3 garde en ligne. Leur
                // genre ne se lit pas (Word rend « Erreur non spécifiée » sur les documents de la V3) : les zones de texte sont des deux cotes, elles s'annulent.
                Images += (int)d.Shapes.Count;
                // Les en-tetes et les pieds de page : chaque ligne et chaque image une fois. Le meme service les recopie en « premiere page », et Word les rend une fois par
                // section ; imprimes une fois par page, leur nombre dans le fichier ne dit rien du document.
                var (corps, entetes, imagesDesEntetes) = (new List<string>(), new List<string>(), 0);
                foreach (dynamic story in d.StoryRanges)
                {
                    int type = story.StoryType;
                    var garder = type switch
                    {
                        1 or 5 or 7 or 9 => true,           // corps, zones de texte, en-tete et pied principaux
                        6 or 8 => impaires,                  // en-tete et pied des pages paires
                        10 or 11 => premiere,                // en-tete et pied de la premiere page
                        _ => false,                          // notes, commentaires, separateurs
                    };
                    if (!garder) continue;
                    var liste = type is 1 or 5 ? corps : entetes;
                    dynamic? r = story;
                    while (r is not null)
                    {
                        // Une image dans le texte : Word l'ecrit « / » si elle est incorporee (la V3) et en champ INCLUDEPICTURE si elle est
                        // liee (le .doc de RIG v2, ou le service Word l'a liee a son dossier temporaire) -- elle est comptee a part, puis retiree.
                        int images = RetirerImages(r);
                        LireParagraphes(r, liste);
                        // Les zones de texte d'un en-tete (le bloc d'adresse des lettres « lot 1 ») ne sont dans aucun recit : elles se lisent par leur forme.
                        if (type is not (1 or 5))
                            foreach (dynamic forme in r.ShapeRange)
                                if ((int)forme.Type == 17 && (int)forme.TextFrame.HasText != 0)
                                {
                                    // Ses images se comptent sans etre retirees : Word perd la zone avec elles (« L'objet a été supprimé »).
                                    images += (int)forme.TextFrame.TextRange.InlineShapes.Count;
                                    LireParagraphes(forme.TextFrame.TextRange, liste, avecImages: true);
                                }
                        if (type is 1 or 5) Images += images;
                        else imagesDesEntetes = Math.Max(imagesDesEntetes, images);
                        r = r.NextStoryRange;
                    }
                }
                Images += imagesDesEntetes;
                return [.. corps, .. entetes.Distinct(StringComparer.Ordinal)];
            }
            finally { d.Close(0); }
        }

        private static int RetirerImages(dynamic recit)
        {
            var images = 0;
            for (; (int)recit.InlineShapes.Count > 0; images++) recit.InlineShapes[1].Delete();
            return images;
        }

        private static void LireParagraphes(dynamic recit, List<string> liste, bool avecImages = false)
        {
            foreach (dynamic p in recit.Paragraphs)
            {
                dynamic pr = p.Range;
                if ((int)pr.Font.Color == 16777215) continue;
                pr.TextRetrievalMode.IncludeHiddenText = false;
                // Un saut de ligne de la V3 est un paragraphe chez RIG v2 : deux lignes des deux cotes, sinon une ligne repetee des en-tetes ne se reconnait que d'un cote.
                var texte = (string)pr.Text;
                if (avecImages && (int)pr.InlineShapes.Count > 0) texte = texte.Replace("/", "", StringComparison.Ordinal);
                var lignes = texte.Split('\v').Select(l => Regex.Replace(l, @"[\x00-\x1F]", " ").Trim()).Where(l => l.Length > 0).ToList();
                // La puce ou le numero d'une liste : Word les calcule dans la V3 ; le service Word de RIG v2 les a ecrits dans le texte.
                if (lignes.Count > 0 && (int)pr.ListFormat.ListType != 0) lignes[0] = (string)pr.ListFormat.ListString + " " + lignes[0];
                liste.AddRange(lignes.Select(Norme));
            }
        }

        public void Dispose()
        {
            _travaux.Add(() =>
            {
                try { _word?.Quit(0); } catch (System.Runtime.InteropServices.COMException) { }
                _word = null;
            });
            _travaux.CompleteAdding();
            _fil.Join(TimeSpan.FromSeconds(60));
        }
    }
}
