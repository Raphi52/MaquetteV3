using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using RigV3.Serveur.Socle.Editions;

// LES DOCUMENTS WORD DE RIG v2 FABRIQUES PAR LA V3 (lot 4 du plan-e9308773, 19/12/2026 ; docs/reconstruction/couverture-v2/editions.md, section 2).
// Le bordereau de numerisation CDCA_2_IMP : pour chaque edition de reference de RIG_DEV (Outils\Repetition\DonneesDev.cs, BordereauxDeReference),
// la V3 fusionne la maquette .docx de SA base avec les donnees de SA base (Serveur\Socle\Editions\BordereauNumerisation.cs) ; le document V2 est lu
// dans GED_RIG. Les deux sont lus par le Word du poste (texte visible du corps, lignes des en-tetes et pieds de page) puis compares CHAMP PAR CHAMP
// (la valeur qui suit chaque libelle du bordereau), MOT A MOT (corps) et LIGNE A LIGNE (en-tetes et pieds) ; le DataMatrix de chaque piece est
// compare MODULE PAR MODULE a l'image que RIG v2 a rangee dans son document (le .doc enregistre en .docx par Word, ses images lues).
internal static partial class Programme
{
    /// <summary>Les bordereaux de reference de RIG_DEV : six depots des comptes, chacun son bordereau des actes (DEPOT-ACTE) et du mandataire
    /// (DEPOT-MAND), produits depuis que RIG_DEV edite sous le greffe 9995 (28/04/2026 ; avant, 3801 dans le DataMatrix et le pied de page, et des
    /// documents passes hors de GED_RIG) et avant la copie de dev du 01/12/2026.</summary>
    private static readonly (int Edition, string Cas)[] BordereauxReference =
    [
        (4448513, "un acte, 23/11/2026"), (4448514, "mandataire, 23/11/2026"),
        (4448835, "un acte, régénéré le 23/11/2026"), (4436038, "mandataire, 21/09/2026"),
        (4435499, "un acte, 04/09/2026"), (4435500, "mandataire, 04/09/2026"),
        (4433408, "un acte, 09/07/2026"), (4433409, "mandataire, 09/07/2026"),
        (4432515, "deux actes, publicité restreinte"), (4432516, "mandataire, publicité restreinte"),
        (4431874, "dossier de type D1"), (4431875, "mandataire, dossier de type D1"),
    ];

    private static async Task DocumentsWordAsync(SqlConnection v3, SqlConnection v2, string sortie)
    {
        await BordereauxNumerisationAsync(v3, v2, sortie);
        await ListesAsposeAsync(v3, v2, sortie);
        await MinutesAsync(v3, v2, sortie);
    }

    /// <summary>Les six listes Word FUSION_ASPOSE prioritaires (P1) d'editions.md et leurs editions de reference de RIG_DEV : les plus recentes dont
    /// le flux XML et le document sont dans GED_RIG, nees avant la copie de dev du 01/12/2026 (celles du 23/11/2026 ont ete regenerees ce jour-la).
    /// LOT2_SURVBOD_LST_CQ n'en a aucune : ses 13 editions ont un flux vide dans GED_RIG (GDRG_FICHIER NULL, mesure le 19/12/2026), comme les
    /// editions 4394928 (JUG_CO, 20/02/2026) et 4414568 (SRBE, 10/03/2026), sans document non plus : seule sa maquette est verifiee.</summary>
    private static readonly (string Maquette, int[] Editions)[] ListesAsposeReference =
    [
        ("LOT2_CCREAN_LST_CONT", [4448590, 4423692, 4423690]),
        ("LOT2_CLOT_RECAP", [4448591, 4435292]),
        ("LOT2_JUG_CO_LST_DOSS", [4448593, 4427535]),
        ("LOT2_SDCA_1_LST_DOSS", [4448594, 4431862, 4427164]),
        ("LOT2_SRBE_1_LST_DOSS", [4448595, 4427498]),
        ("LOT2_SURVBOD_LST_CQ", []),
    ];

    // ------------------------------------------------------------------------------------------------------------- 7. LISTES WORD FUSION_ASPOSE

    private static async Task ListesAsposeAsync(SqlConnection v3, SqlConnection v2, string sortie)
    {
        Console.WriteLine();
        Console.WriteLine($"=== Listes Word FUSION_ASPOSE ({ListesAsposeReference.Length} maquettes) : la fusion de la V3 sur le flux de RIG v2");
        foreach (var (maquette, editions) in ListesAsposeReference)
        {
            var modele = await FusionAspose.MaquetteAsync(v3, maquette, CancellationToken.None);
            Exiger(modele is not null, $"{maquette} : la base V3 porte la maquette .docx (v2.MAQUETTE, v2.GED_RIG)");
            if (modele is null) continue;
            if (editions.Length == 0) Console.WriteLine($"       {maquette} : aucune édition de RIG_DEV n'a son flux XML lisible dans GED_RIG, rien à comparer (écart nommé dans editions.md)");
            foreach (var edition in editions)
            {
                string? flux = null, document = null;
                await using (var cmd = new SqlCommand("""
                    SELECT CONVERT(varchar(64), DMNED_NUM_DOCUMENT_FLUX), CONVERT(varchar(64), DMNED_NUM_DOCUMENT_EDITION), ISNULL(DMNED_TYPE_GENERATION, '')
                    FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMNED = @e AND DMNED_CODE_MAQUETTE = @m
                    """, v2))
                {
                    cmd.Parameters.AddWithValue("@e", edition);
                    cmd.Parameters.AddWithValue("@m", maquette);
                    await using var r = await cmd.ExecuteReaderAsync();
                    if (await r.ReadAsync() && r.GetString(2).Trim() == FusionAspose.TypeGeneration)
                        (flux, document) = (r.IsDBNull(0) ? null : r.GetString(0), r.IsDBNull(1) ? null : r.GetString(1));
                }
                var prefixe = $"{maquette}, édition {edition}";
                var fichierFlux = flux is null ? null : await FichierGedAsync(v2, flux);
                var docV2 = document is null ? null : await DocumentV2Async(v2, document);
                if (fichierFlux is null || docV2 is null || FusionAspose.Flux(fichierFlux) is not { } xml)
                {
                    Exiger(false, $"{prefixe} : RIG_DEV porte le flux XML et le document de cette édition FUSION_ASPOSE");
                    continue;
                }
                var fichierV2 = Path.Combine(sortie, $"aspose-{edition}-v2{(docV2 is [(byte)'P', (byte)'K', ..] ? ".docx" : ".doc")}");
                await File.WriteAllBytesAsync(fichierV2, docV2);
                var fichierV3 = Path.Combine(sortie, $"aspose-{edition}-v3.docx");
                await File.WriteAllBytesAsync(fichierV3, FusionAspose.Fusionner(modele, xml));
                var lu2 = LireWord(fichierV2, avecImages: false);
                var lu3 = LireWord(fichierV3, avecImages: false);
                if (lu2 is null || lu3 is null) { Exiger(false, $"{prefixe} : le Word du poste lit les deux documents"); continue; }
                var donnees = FusionAspose.Donnees(xml);
                var lignes = donnees.Zones.Values.Sum(z => z.Count);
                ComparerMots($"{prefixe} ({lignes} ligne(s) de liste), corps", lu2.Corps.SelectMany(Mots), lu3.Corps.SelectMany(Mots));
                var marges2 = lu2.Marges.ToHashSet();
                var marges3 = lu3.Marges.ToHashSet();
                Exiger(marges2.SetEquals(marges3), $"{prefixe} : en-têtes et pieds de page, mêmes lignes (V2 : {string.Join(" | ", marges2)} ; V3 : {string.Join(" | ", marges3)})");
            }
        }
    }

    /// <summary>Le fichier brut d'un document de GED_RIG (l'archive ZIP telle quelle).</summary>
    private static async Task<byte[]?> FichierGedAsync(SqlConnection v2, string numero)
    {
        await using var cmd = new SqlCommand("SELECT GDRG_FICHIER FROM dbo.GED_RIG WHERE GDRG_NUM_DOCUMENT = @n", v2);
        cmd.Parameters.AddWithValue("@n", numero);
        return await cmd.ExecuteScalarAsync() as byte[];
    }

    /// <summary>« --documents-word » : cette section seule ; avec « --minutes » : les minutes REDA seules.</summary>
    private static bool SeulementDocumentsWord => Environment.GetCommandLineArgs().Any(a => a.Equals("--documents-word", StringComparison.OrdinalIgnoreCase));

    private static bool SeulementMinutes => Environment.GetCommandLineArgs().Any(a => a.Equals("--minutes", StringComparison.OrdinalIgnoreCase));

    private static async Task<int> SeulementDocumentsWordAsync(SqlConnection v3, SqlConnection v2, string sortie)
    {
        if (SeulementMinutes) await MinutesAsync(v3, v2, sortie);
        else await DocumentsWordAsync(v3, v2, sortie);
        Console.WriteLine();
        Console.WriteLine(Echecs.Count == 0 ? $"VERT : {_controles} controles, 0 echec." : $"ROUGE : {Echecs.Count} echec(s) sur {_controles} controles.");
        return Echecs.Count == 0 ? 0 : 1;
    }

    // ------------------------------------------------------------------------------------------------------------- 6. BORDEREAU DE NUMERISATION

    private static async Task BordereauxNumerisationAsync(SqlConnection v3, SqlConnection v2, string sortie)
    {
        Console.WriteLine();
        Console.WriteLine($"=== Bordereau de numérisation ({BordereauNumerisation.Maquette}), {BordereauxReference.Length} éditions de RIG_DEV");
        foreach (var (edition, cas) in BordereauxReference)
        {
            string? document = null;
            var type = "";
            var idDemande = 0;
            await using (var cmd = new SqlCommand("""
                SELECT DMNED_ID_DMND, ISNULL(DMNED_TYPE_DOCUMENT, ''), CONVERT(varchar(64), DMNED_NUM_DOCUMENT_EDITION)
                FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMNED = @e AND DMNED_CODE_MAQUETTE = @m
                """, v2))
            {
                cmd.Parameters.AddWithValue("@e", edition);
                cmd.Parameters.AddWithValue("@m", BordereauNumerisation.Maquette);
                await using var r = await cmd.ExecuteReaderAsync();
                if (await r.ReadAsync()) (idDemande, type, document) = (r.GetInt32(0), r.GetString(1).Trim(), r.IsDBNull(2) ? null : r.GetString(2));
            }
            var prefixe = $"bordereau {edition} ({cas}, {type}, demande {idDemande})";
            if (document is null) { Exiger(false, $"{prefixe} : RIG_DEV porte l'édition et son document"); continue; }
            var bordereaux = await BordereauNumerisation.BordereauxAsync(v3, idDemande, type, CancellationToken.None);
            var docx = await BordereauNumerisation.DocxAsync(v3, idDemande, type, CancellationToken.None);
            if (bordereaux is null || docx is null)
            {
                Exiger(false, $"{prefixe} : la V3 fabrique le bordereau depuis sa base (compléter la copie de dev : .\\donnees-dev.ps1 -Completer)");
                continue;
            }
            var fichierV3 = Path.Combine(sortie, $"bordereau-{edition}-v3.docx");
            await File.WriteAllBytesAsync(fichierV3, docx);
            var docV2 = await DocumentV2Async(v2, document);
            if (docV2 is null) { Exiger(false, $"{prefixe} : le document V2 {document} est lisible dans GED_RIG"); continue; }
            var fichierV2 = Path.Combine(sortie, $"bordereau-{edition}-v2.doc");
            await File.WriteAllBytesAsync(fichierV2, docV2);

            var lu2 = LireWord(fichierV2, avecImages: true);
            var lu3 = LireWord(fichierV3, avecImages: false);
            if (lu2 is null || lu3 is null) { Exiger(false, $"{prefixe} : le Word du poste lit les deux documents"); continue; }
            ComparerChamps(prefixe, ChampsBordereau(lu2.Corps), ChampsBordereau(lu3.Corps));
            Exiger(ChampsBordereau(lu2.Corps).Count == ChampsBordereau(lu3.Corps).Count,
                $"{prefixe} : autant de champs dans les deux documents ({ChampsBordereau(lu2.Corps).Count} V2, {ChampsBordereau(lu3.Corps).Count} V3)");
            ComparerMots(prefixe + ", corps", lu2.Corps.SelectMany(Mots), lu3.Corps.SelectMany(Mots));
            var marges2 = lu2.Marges.ToHashSet();
            var marges3 = lu3.Marges.ToHashSet();
            Exiger(marges2.SetEquals(marges3), $"{prefixe} : en-têtes et pieds de page, mêmes lignes (V2 : {string.Join(" | ", marges2)} ; V3 : {string.Join(" | ", marges3)})");
            // Le DataMatrix de chaque piece : la grille de la V3 retrouvee, module par module, dans une image de RIG v2.
            foreach (var b in bordereaux)
            {
                var grille = DataMatrix.Grille(b.DataMatrix);
                var trouvee = lu2.Images.Any(img => MemeGrille(img, grille));
                Exiger(trouvee, $"{prefixe} : DataMatrix « {b.DataMatrix} » ({grille.GetLength(0)} x {grille.GetLength(0)} modules) identique module par module à une image du document V2 ({lu2.Images.Count} image(s))");
            }
        }
        await VisualiserBordereauV3Async(v3, sortie);
    }

    /// <summary>« Visualiser » d'un bordereau que la V3 a pose et que RIG v2 n'a pas produit (MaquettesV3, appele par EditionsV2) : les bordereaux
    /// non produits de la base V3 sont offerts (FabricablesAsync) et le plus recent rend un .docx que Word lit, au numero de depot de la base V3.</summary>
    private static async Task VisualiserBordereauV3Async(SqlConnection v3, string sortie)
    {
        // Un depot que la base V3 a : ceux saisis a la main dans la copie de dev avant l'import du registre (RCS-005) n'y sont pas, RIG v2 ne les connait pas.
        var candidats = new List<int>();
        await using (var cmd = new SqlCommand($"""
            SELECT TOP (10) DMNED_ID_DMNED FROM v2.DEMANDE_EDITION
            WHERE DMNED_CODE_MAQUETTE = '{BordereauNumerisation.Maquette}' AND DMNED_NUM_DOCUMENT_EDITION IS NULL AND DMNED_TYPE_DOCUMENT IN ('DEPOT-ACTE', 'DEPOT-MAND')
              AND EXISTS (SELECT 1 FROM v2.DEMANDE AS d JOIN rcs.Action AS a ON a.Id = d.DMND_ID_ACTRC WHERE d.DMND_ID_DMND = DMNED_ID_DMND AND a.IdDepot IS NOT NULL)
            ORDER BY DMNED_ID_DMNED DESC
            """, v3))
        await using (var r = await cmd.ExecuteReaderAsync())
            while (await r.ReadAsync()) candidats.Add(r.GetInt32(0));
        if (candidats.Count == 0)
        {
            Console.WriteLine("       (la base V3 n'a aucun bordereau CDCA_2_IMP posé et non produit : « Visualiser » n'est pas rejoué)");
            return;
        }
        var offerts = await MaquettesV3.FabricablesAsync(v3, candidats, CancellationToken.None);
        Exiger(offerts.Count > 0, $"« Visualiser » s'offre sur les bordereaux non produits de la base V3 ({offerts.Count} sur {candidats.Count} : {string.Join(", ", offerts)})");
        if (offerts.Count == 0) return;
        var id = offerts.Max();
        var vue = await MaquettesV3.DocumentEditionAsync(v3, id, DateTime.Now, CancellationToken.None);
        var depot = "";
        await using (var cmd = new SqlCommand("""
            SELECT r.NumeroDepot AS DPTRC_NUM_DEPOT FROM v2.DEMANDE_EDITION AS de JOIN v2.DEMANDE AS d ON d.DMND_ID_DMND = de.DMNED_ID_DMND
            JOIN rcs.Action AS a ON a.Id = d.DMND_ID_ACTRC JOIN rcs.Depot AS r ON r.Id = a.IdDepot WHERE de.DMNED_ID_DMNED = @e
            """, v3))
        {
            cmd.Parameters.AddWithValue("@e", id);
            depot = Convert.ToString(await cmd.ExecuteScalarAsync())?.Trim() ?? "";
        }
        if (vue?.Contenu is not { } contenu) { Exiger(false, $"« Visualiser » du bordereau {id} de la base V3 rend un document"); return; }
        var fichier = Path.Combine(sortie, $"bordereau-visualiser-{id}.docx");
        await File.WriteAllBytesAsync(fichier, contenu);
        var lu = LireWord(fichier, avecImages: false);
        Exiger(vue.Nom.EndsWith(".docx", StringComparison.OrdinalIgnoreCase) && lu is not null && lu.Corps.Contains($"n° de dépôt : {depot}"),
            $"« Visualiser » du bordereau {id} de la base V3 rend « {vue.Nom} », que Word lit, au dépôt {depot} de la base V3");
    }

    /// <summary>Les champs d'un bordereau, dans l'ordre du document : la valeur qui suit chaque libelle de la maquette, les deux lignes de la
    /// personne apres le certificat, l'evenement apres « Concernant les évènements RCS suivants : », la valeur du DataMatrix.</summary>
    private static List<(string Champ, string Valeur)> ChampsBordereau(IReadOnlyList<string> lignes)
    {
        var champs = new List<(string, string)>();
        string[] libelles = ["Date :", "n° de dépôt :", "n° de gestion :", "n° SIREN :", "date de clôture :", "Pièce :"];
        for (var i = 0; i < lignes.Count; i++)
        {
            var l = lignes[i];
            if (libelles.FirstOrDefault(x => l.StartsWith(x, StringComparison.Ordinal)) is { } lib) champs.Add((lib, l[lib.Length..].Trim()));
            else if (l.StartsWith("Le greffier du Tribunal de Commerce", StringComparison.Ordinal))
            {
                champs.Add(("Certificat", l));
                champs.Add(("Personne", i + 1 < lignes.Count ? lignes[i + 1] : "(absent)"));
                champs.Add(("Adresse", i + 2 < lignes.Count ? lignes[i + 2] : "(absent)"));
            }
            else if (l.StartsWith("Concernant les évènements RCS suivants", StringComparison.Ordinal))
                champs.Add(("Évènement RCS", i + 1 < lignes.Count ? lignes[i + 1] : "(absent)"));
            else if (Regex.IsMatch(l, @"^AB\|G-")) champs.Add(("DataMatrix", l));
            else if (l.StartsWith("{Ce dépôt annule", StringComparison.Ordinal) || l.StartsWith("Selon votre déclaration", StringComparison.Ordinal)
                     || l.StartsWith("Reçu par voie", StringComparison.Ordinal)) champs.Add(("Mention", l));
        }
        return champs;
    }

    /// <summary>L'image <paramref name="png"/> porte-t-elle la grille <paramref name="grille"/> : la boite des pixels sombres decoupee en autant de
    /// modules, chaque centre de module lu noir ou blanc.</summary>
    private static bool MemeGrille(ImageLue img, bool[,] grille)
    {
        var n = grille.GetLength(0);
        int x0 = int.MaxValue, y0 = int.MaxValue, x1 = -1, y1 = -1;
        for (var y = 0; y < img.Hauteur; y++)
            for (var x = 0; x < img.Largeur; x++)
                if (img.Sombre[y, x]) { x0 = Math.Min(x0, x); y0 = Math.Min(y0, y); x1 = Math.Max(x1, x); y1 = Math.Max(y1, y); }
        if (x1 < 0 || Math.Abs((x1 - x0) - (y1 - y0)) > 2) return false;
        var pas = (x1 - x0 + 1) / (double)n;
        if (pas < 2) return false;
        for (var r = 0; r < n; r++)
            for (var c = 0; c < n; c++)
            {
                var px = (int)(x0 + (c + 0.5) * pas);
                var py = (int)(y0 + (r + 0.5) * pas);
                if (img.Sombre[py, px] != grille[r, c]) return false;
            }
        return true;
    }

    // ------------------------------------------------------------------------------------------------------------- LECTURE PAR WORD

    private sealed record ImageLue(int Largeur, int Hauteur, bool[,] Sombre);

    /// <summary>Ce que Word lit d'un document : les paragraphes visibles du corps, les lignes des en-tetes et pieds de page (toutes sections), et
    /// les images (le document enregistre en .docx par Word, ses images PNG decodees en noir et blanc).</summary>
    private sealed record DocumentLu(IReadOnlyList<string> Corps, IReadOnlyList<string> Marges, IReadOnlyList<ImageLue> Images);

    /// <summary>Un Word charge refuse parfois un appel (RPC_E_CALL_REJECTED, 0x80010001, rendu en COMException ou en MissingMemberException) : la lecture entiere se refait une fois, dans un Word neuf.</summary>
    private static DocumentLu? LireWord(string fichier, bool avecImages) => LireWordUneFois(fichier, avecImages) ?? LireWordUneFois(fichier, avecImages);

    private static DocumentLu? LireWordUneFois(string fichier, bool avecImages)
    {
        DocumentLu? resultat = null;
        var fil = new Thread(() =>
        {
            dynamic? word = null;
            try
            {
                if (Type.GetTypeFromProgID("Word.Application") is not { } type) return;
                word = RigV3Desktop.Pont.WordProtege.Creer(type);
                dynamic d = RigV3Desktop.Pont.WordProtege.Ouvrir((object)word, fichier);
                var images = new List<ImageLue>();
                string? copie = null;
                if (avecImages)
                {
                    copie = Path.Combine(Path.GetTempPath(), "EditionsCheck", $"images-{Guid.NewGuid():N}.docx");
                    d.SaveAs2(copie, 16);
                }
                // Une image n'est pas un mot : Word lit une image DrawingML (celles de la V3) comme « / » et une image VML (celles que RIG v2 range)
                // comme un caractere de controle ; elles sont retirees du document ouvert (jamais enregistre) avant la lecture du texte.
                for (var i = (int)d.InlineShapes.Count; i >= 1; i--) d.InlineShapes[i].Delete();
                foreach (dynamic s in d.Sections)
                {
                    foreach (dynamic h in s.Headers) if ((bool)h.Exists) for (var i = (int)h.Range.InlineShapes.Count; i >= 1; i--) h.Range.InlineShapes[i].Delete();
                    foreach (dynamic f in s.Footers) if ((bool)f.Exists) for (var i = (int)f.Range.InlineShapes.Count; i >= 1; i--) f.Range.InlineShapes[i].Delete();
                }
                var corps = new List<string>();
                foreach (dynamic p in d.Paragraphs)
                {
                    dynamic r = p.Range;
                    if ((int)r.Font.Color == 16777215 || (int)r.Font.Hidden == -1) continue;
                    var t = Norme(Regex.Replace((string)r.Text, @"[\x00-\x1F]", " "));
                    if (t.Length > 0) corps.Add(t);
                }
                var marges = new List<string>();
                foreach (dynamic s in d.Sections)
                {
                    foreach (dynamic h in s.Headers) if ((bool)h.Exists) marges.AddRange(LignesMarge((string)h.Range.Text));
                    foreach (dynamic f in s.Footers) if ((bool)f.Exists) marges.AddRange(LignesMarge((string)f.Range.Text));
                }
                d.Close(0);
                // Le .docx enregistre est tenu par Word tant que le document est ouvert : ses images se lisent apres la fermeture.
                if (copie is not null)
                {
                    images.AddRange(ImagesDocx(copie));
                    File.Delete(copie);
                }
                resultat = new DocumentLu(corps, marges, images);
            }
            catch (Exception e) when (e is System.Runtime.InteropServices.COMException or MissingMemberException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException)
            {
                Console.WriteLine($"       (Word : {e.Message})");
            }
            finally
            {
                try { word?.Quit(0); } catch (System.Runtime.InteropServices.COMException) { }
            }
        });
        fil.SetApartmentState(ApartmentState.STA);
        fil.Start();
        fil.Join();
        return resultat;
    }

    private static IEnumerable<string> LignesMarge(string texte)
        => Regex.Split(texte, @"[\r\n\v\x07]+").Select(l => Norme(Regex.Replace(l, @"[\x00-\x1F]", " "))).Where(l => l.Length > 0);

    /// <summary>Les images PNG d'un .docx (word/media), en pixels sombres (luminance sous 128, transparence comptee blanche).</summary>
    private static IEnumerable<ImageLue> ImagesDocx(string docx)
    {
        using var zip = System.IO.Compression.ZipFile.OpenRead(docx);
        foreach (var e in zip.Entries.Where(x => x.FullName.StartsWith("word/media/", StringComparison.Ordinal) && x.Name.EndsWith(".png", StringComparison.OrdinalIgnoreCase)))
        {
            using var s = e.Open();
            using var m = new MemoryStream();
            s.CopyTo(m);
            if (PngEnSombre(m.ToArray()) is { } img) yield return img;
        }
    }

    /// <summary>Un PNG non entrelace 8 bits (gris, gris+alpha, RVB, RVBA, palette) decode en pixels sombres.</summary>
    private static ImageLue? PngEnSombre(byte[] png)
    {
        if (png.Length < 33 || png[0] != 0x89) return null;
        int Grand(int i) => (png[i] << 24) | (png[i + 1] << 16) | (png[i + 2] << 8) | png[i + 3];
        int w = 0, h = 0, profondeur = 0, couleur = 0;
        byte[] palette = [];
        var idat = new MemoryStream();
        for (var i = 8; i + 8 <= png.Length;)
        {
            var len = Grand(i);
            var t = System.Text.Encoding.ASCII.GetString(png, i + 4, 4);
            if (t == "IHDR") { w = Grand(i + 8); h = Grand(i + 12); profondeur = png[i + 16]; couleur = png[i + 17]; if (png[i + 20] != 0) return null; }
            else if (t == "PLTE") palette = png[(i + 8)..(i + 8 + len)];
            else if (t == "IDAT") idat.Write(png, i + 8, len);
            else if (t == "IEND") break;
            i += 12 + len;
        }
        if (profondeur != 8) return null;
        var canaux = couleur switch { 0 => 1, 2 => 3, 3 => 1, 4 => 2, 6 => 4, _ => 0 };
        if (canaux == 0) return null;
        idat.Position = 0;
        using var z = new System.IO.Compression.ZLibStream(idat, System.IO.Compression.CompressionMode.Decompress);
        using var brut = new MemoryStream();
        z.CopyTo(brut);
        var b = brut.ToArray();
        var ligne = w * canaux;
        var prec = new byte[ligne];
        var cour = new byte[ligne];
        var sombre = new bool[h, w];
        for (var y = 0; y < h; y++)
        {
            var filtre = b[y * (ligne + 1)];
            Array.Copy(b, y * (ligne + 1) + 1, cour, 0, ligne);
            for (var x = 0; x < ligne; x++)
            {
                int a = x >= canaux ? cour[x - canaux] : 0, up = prec[x], c = x >= canaux ? prec[x - canaux] : 0;
                cour[x] = (byte)(cour[x] + filtre switch
                {
                    1 => a,
                    2 => up,
                    3 => (a + up) / 2,
                    4 => Paeth(a, up, c),
                    _ => 0,
                });
            }
            for (var x = 0; x < w; x++)
            {
                double lum, alpha = 255;
                var o = x * canaux;
                switch (couleur)
                {
                    case 0: lum = cour[o]; break;
                    case 4: lum = cour[o]; alpha = cour[o + 1]; break;
                    case 3: var k = cour[o] * 3; lum = k + 2 < palette.Length ? 0.299 * palette[k] + 0.587 * palette[k + 1] + 0.114 * palette[k + 2] : 255; break;
                    case 2: lum = 0.299 * cour[o] + 0.587 * cour[o + 1] + 0.114 * cour[o + 2]; break;
                    default: lum = 0.299 * cour[o] + 0.587 * cour[o + 1] + 0.114 * cour[o + 2]; alpha = cour[o + 3]; break;
                }
                sombre[y, x] = alpha >= 128 && lum < 128;
            }
            (prec, cour) = (cour, prec);
        }
        return new ImageLue(w, h, sombre);
    }

    private static int Paeth(int a, int b, int c)
    {
        var p = a + b - c;
        int pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
        return pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
    }
}
