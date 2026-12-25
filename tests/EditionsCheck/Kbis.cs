using System.Globalization;
using System.IO.Compression;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;
using RigV3.Serveur.Socle.Editions;
using UglyToad.PdfPig;

// L'EXTRAIT KBIS KBISXML_1_PDF (lot 3 du plan-e9308773, 19/12/2026 ; Serveur\Socle\Editions\Kbis.cs ; docs\reconstruction\couverture-v2\editions.md).
// RIG v2 imprime son Kbis en deux moities : la composition (le Kbis XML, KBIS_XML) puis la mise en page (feuille nationale, XSL-FO, FOP). Le banc
// compare chacune a ce que RIG v2 a produit, MOT A MOT (le multi-ensemble des mots des deux PDF, en-tete et pied de chaque page compris) et par
// le nombre de pages :
//   A. LA MISE EN PAGE : RIG_DEV garde, pour certains Kbis, le XML ET le PDF que RIG v2 en a tire (KBIS_XML.KBIS_PDF). La V3 met en page ce
//      MEME XML (FeuilleNationaleKbis, puis Kbis.EnTeteDe et Kbis.Pdf), au greffe et a l'heure du PDF de RIG v2 (son greffe : celui du XML ;
//      son heure : la date de creation du PDF, que FOP ecrit) ;
//   B. LE KBIS DE BOUT EN BOUT : pour cinq dossiers (personne morale, personne physique, etablissement secondaire, dossier radie, dossier a
//      mentions), la V3 compose le Kbis depuis SA base (la copie de dev, lecture seule ; Outils\Repetition\DonneesDev.cs, KbisDeReference) et le
//      compare au Kbis que RIG v2 a imprime ;
//   C. « VISUALISER » une edition KBISXML_1_PDF de la base V3 que RIG v2 n'a pas produite rend le Kbis de la V3 (MaquettesV3).
//      Une copie neuve n'en a aucune (RIG_DEV : 0 sur 203 209, mesure du 20/12/2026) : le banc la pose alors par la V3, comme un geste
//      (EditionsV2.DemandeEditionAsync, reglage LOT1_KBISXML_1_PDF, sans impression, « Document interne »), et la retire a la fin.
// Les PDF sont ecrits dans %TEMP%\EditionsCheck (kbis-<cas>-v2.pdf, -v3.pdf).
internal static partial class Programme
{
    private static bool SeulementKbis => Environment.GetCommandLineArgs().Any(a => a.Equals("--kbis", StringComparison.OrdinalIgnoreCase));

    /// <summary>Un Kbis de RIG v2 de reference : une edition KBISXML_1_PDF rangee en GED (« edition »), ou le PDF que RIG v2 garde a cote de son
    /// Kbis XML (« kbis », KBIS_XML.KBIS_PDF, meme fabrication : FichierKBIS.GetFichier). <paramref name="Greffe"/> : celui sous lequel RIG_DEV
    /// editait alors (3801 jusqu'a fin mars 2026, 9995 ensuite ; GreffeEditions.CodeGreffeAsync).</summary>
    private sealed record CasKbis(string Quoi, string Numero, string Source, int Id, string Greffe);

    /// <summary>
    /// Les Kbis de bout en bout. Deux editions KBISXML_1_PDF en GED ; aucun Kbis de personne physique ni d'etablissement secondaire n'a son PDF en
    /// GED depuis 2024 (mesure sur RIG_DEV le 19/12/2026, lecture seule : les plus anciens sont passes dans VidiGED), ceux-la et les autres viennent
    /// de KBIS_XML.KBIS_PDF. Chaque dossier est immobile depuis l'impression (DSSRC_DATE_MAJ anterieure a la creation du PDF) et complet dans la
    /// copie de dev (Outils\Repetition\DonneesDev.cs, KbisDeReference).
    /// </summary>
    private static readonly CasKbis[] KbisDeReference =
    [
        new("personne morale a mentions (AATLANTIDE : fusion, 4 mentions, 2 pages)", "1994B01022", "edition", 4450386, "9995"),
        new("dossier radie (SC BREYTON, radiee le jour du Kbis)", "2015D00863", "edition", 4431923, "9995"),
        new("personne physique (LE GOUIC, transfert d'un autre greffe)", "2022A01620", "kbis", 1338382, "3801"),
        new("etablissement secondaire (BARRAULT, siege a Niort)", "2020B00686", "kbis", 1339016, "9995"),
        new("personne morale", "2024B00566", "kbis", 1338839, "3801"),
        new("dossier radie a mentions de procedure collective (LA PLACE AUX HERBES)", "2011B00953", "kbis", 1338842, "3801"),
    ];

    /// <summary>« --kbis-de=1977B00240;C:\...\KBIS-9995-1339214.pdf;3801 » : un Kbis que RIG v2 vient d'imprimer (bouton « Extrait Kbis » de VGED ; il ne garde pas son PDF), compare mot a mot a celui
    /// que la V3 compose de sa base, au meme instant, sous le greffe donne (docs\reconstruction\modele-v3\dossier-rcs-a-juger.md, 25/12/2026).</summary>
    private static async Task KbisDeAsync(SqlConnection v3, string numero, string fichier, string greffe, string sortie)
    {
        var pdfV2 = await File.ReadAllBytesAsync(fichier);
        var pdfV3 = await Kbis.PdfAsync(v3, numero, InstantPdf(pdfV2), CancellationToken.None, greffe, avecSceau: AvecImage(pdfV2));
        Exiger(pdfV3 is not null, $"kbis {numero} : le dossier est dans la base V3");
        if (pdfV3 is null) return;
        await File.WriteAllBytesAsync(Path.Combine(sortie, $"kbis-{numero}-v2.pdf"), pdfV2);
        await File.WriteAllBytesAsync(Path.Combine(sortie, $"kbis-{numero}-v3.pdf"), pdfV3);
        Exiger(Pages(pdfV2) == Pages(pdfV3), $"kbis {numero} : meme nombre de pages ({Pages(pdfV2)} V2, {Pages(pdfV3)} V3) ; {sortie}");
        ComparerMots($"kbis {numero}", MotsKbis(pdfV2), MotsKbis(pdfV3));
    }

    private static async Task KbisAsync(SqlConnection v3, SqlConnection v2, string sortie)
    {
        Console.WriteLine();
        Console.WriteLine($"=== Extrait Kbis ({Kbis.Maquette})");
        var ct = CancellationToken.None;
        var separateur = Kbis.SeparateurPied(await GreffeEditions.ReglageAsync(v3, "KBISXML_SCHEMA_XSL_HarmoniseToPreformat", ct));
        var sceau = (await BordereauNumerisation.SceauAsync(v3, ct))?.Octets;
        Exiger(sceau is { Length: > 0 }, "kbis : le sceau des editions du greffe est dans la base V3 (ELEMENT_FUSION, reglage KBIS_WEB_SIGNATURE)");

        // ---- A. La mise en page, sur le XML que RIG v2 a imprime.
        var paires = new List<(int Id, string Numero, string Xml, byte[] Pdf)>();
        await using (var cmd = new SqlCommand("""
            SELECT k.KBIS_ID_KBIS, d.DSSRC_NUM_GESTION, k.KBIS_XML, k.KBIS_PDF
            FROM dbo.KBIS_XML AS k JOIN dbo.DOSSIER_RCS AS d ON d.DSSRC_ID_DSRCS = k.KBIS_ID_DSRCS
            WHERE k.KBIS_PDF IS NOT NULL AND k.KBIS_XML IS NOT NULL ORDER BY k.KBIS_ID_KBIS
            """, v2) { CommandTimeout = 120 })
        await using (var r = await cmd.ExecuteReaderAsync())
            while (await r.ReadAsync()) paires.Add((r.GetInt32(0), r.GetString(1).Trim(), r.GetString(2), Decompresser((byte[])r[3])));
        var identiques = new List<string>();
        var ecarts = new List<string>();
        var autres = 0;
        foreach (var (id, numero, xml, pdfV2) in paires)
        {
            // KBIS_PDF garde aussi le registre des beneficiaires effectifs (KBisXML2PDF, travail PRINTBE) : seuls les extraits se comparent ici.
            if (!MotsPdf(pdfV2).Any(m => m.Texte == "D'IMMATRICULATION")) { autres++; continue; }
            var dossier = XDocument.Parse(xml).Root!;
            // Ce que RIG v2 pose avant d'imprimer (Outils\DLL\RigKBIS\KbisXml.cs:186) : la feuille tait le SIRET et le code NAF.
            dossier.Element("Extrait")?.SetElementValue("Diffusabilite", "false");
            var greffe = dossier.Element("Identifiant")?.Element("Greffe")?.Value.Trim() ?? "";
            var instant = InstantPdf(pdfV2);
            var enTete = Kbis.EnTeteDe(dossier, numero, await Kbis.AdresseGreffeAsync(v3, greffe, ct), instant.Date, separateur);
            // Avec ou sans sceau, comme RIG v2 l'a imprime (le travail PDF de KBisXML2PDF imprime sans signature).
            var pdfV3 = Kbis.Pdf(enTete, FeuilleNationaleKbis.Rubriques(dossier, instant.Date), instant, AvecImage(pdfV2) ? sceau : null);
            var (pagesV2, pagesV3) = (Pages(pdfV2), Pages(pdfV3));
            var (manquent, deTrop, _) = Ecarts(MotsKbis(pdfV2), MotsKbis(pdfV3));
            if (pagesV2 == pagesV3 && manquent.Count == 0 && deTrop.Count == 0) identiques.Add($"{numero} ({id})");
            else
            {
                ecarts.Add($"{numero} (Kbis {id}) : {pagesV2} page(s) V2, {pagesV3} V3"
                           + (manquent.Count > 0 ? " -- manquent a la V3 : " + string.Join(", ", manquent.Take(12)) : "")
                           + (deTrop.Count > 0 ? " -- en trop dans la V3 : " + string.Join(", ", deTrop.Take(12)) : ""));
                await File.WriteAllBytesAsync(Path.Combine(sortie, $"kbis-xml-{id}-v2.pdf"), pdfV2);
                await File.WriteAllBytesAsync(Path.Combine(sortie, $"kbis-xml-{id}-v3.pdf"), pdfV3);
            }
        }
        foreach (var e in ecarts) Console.WriteLine("       " + e);
        var extraits = paires.Count - autres;
        Console.WriteLine($"       identiques : {string.Join(", ", identiques)}");
        Exiger(extraits >= 10 && identiques.Count == extraits,
            $"kbis, mise en page : sur les {extraits} extraits Kbis dont RIG_DEV garde le XML et le PDF ({autres} autres PDF : registre des beneficiaires), "
            + $"la V3 met le meme XML en page avec les memes mots et le meme nombre de pages : {identiques.Count} identiques, {ecarts.Count} differents");

        // ---- B. Le Kbis de bout en bout, compose depuis la base V3.
        var compares = 0;
        foreach (var cas in KbisDeReference)
        {
            var prefixe = $"kbis {cas.Numero}, {cas.Quoi}";
            var pdfV2 = cas.Source == "edition" ? await EditionV2Async(v2, cas.Id) : await KbisPdfV2Async(v2, cas.Id);
            if (pdfV2 is null || !pdfV2.AsSpan().StartsWith("%PDF"u8)) { Exiger(false, $"{prefixe} : le Kbis de RIG v2 ({cas.Source} {cas.Id}) est introuvable dans RIG_DEV"); continue; }
            var instant = InstantPdf(pdfV2);
            var pdfV3 = await Kbis.PdfAsync(v3, cas.Numero, instant, ct, cas.Greffe, avecSceau: AvecImage(pdfV2));
            if (pdfV3 is null) { Exiger(false, $"{prefixe} : le dossier n'est pas dans la base V3 (completer la copie de dev : .\\donnees-dev.ps1 -Completer)"); continue; }
            await File.WriteAllBytesAsync(Path.Combine(sortie, $"kbis-{cas.Numero}-v2.pdf"), pdfV2);
            await File.WriteAllBytesAsync(Path.Combine(sortie, $"kbis-{cas.Numero}-v3.pdf"), pdfV3);
            Exiger(Pages(pdfV2) == Pages(pdfV3), $"{prefixe} : meme nombre de pages ({Pages(pdfV2)} V2, {Pages(pdfV3)} V3)");
            Exiger(AvecImage(pdfV2) == AvecImage(pdfV3), $"{prefixe} : le sceau, comme RIG v2 ({(AvecImage(pdfV2) ? "avec" : "sans")})");
            ComparerMots(prefixe, MotsKbis(pdfV2), MotsKbis(pdfV3));
            compares++;
        }
        Exiger(compares >= 5, $"kbis : au moins 5 Kbis V3 compares mot a mot a ceux de RIG v2 ({compares})");

        // ---- C. « Visualiser » une edition KBISXML_1_PDF non produite.
        var nonProduites = new List<int>();
        await using (var cmd = new SqlCommand($"""
            SELECT TOP (20) DMNED_ID_DMNED FROM v2.DEMANDE_EDITION
            WHERE DMNED_CODE_MAQUETTE = '{Kbis.Maquette}' AND DMNED_NUM_DOCUMENT_EDITION IS NULL ORDER BY DMNED_ID_DMNED DESC
            """, v3))
        await using (var r = await cmd.ExecuteReaderAsync())
            while (await r.ReadAsync()) nonProduites.Add(r.GetInt32(0));
        var fabricables = await MaquettesV3.FabricablesAsync(v3, nonProduites, ct);
        var edition = fabricables.FirstOrDefault(nonProduites.Contains);
        int? posee = null;
        if (edition == 0)
        {
            // Aucune dans la base (copie neuve) : la V3 en pose une sur le premier dossier de reference, present dans la base (cas B).
            var numero = KbisDeReference[0].Numero;
            string? refus = null;
            try { posee = edition = await DemandeKbisNonProduiteAsync(v3, numero, ct); }
            catch (Exception e) when (e is InvalidDataException or InvalidOperationException or SqlException) { refus = e.Message; }
            Exiger(refus is null && edition > 0 && (await MaquettesV3.FabricablesAsync(v3, [edition], ct)).Contains(edition),
                $"kbis : aucune edition {Kbis.Maquette} non produite dans la base V3 ({nonProduites.Count}) ; la V3 en pose une sans impression, "
                + $"« {EditionsRcsV2.DocumentInterne} », sur le dossier {numero} (edition {edition}), que « Visualiser » sait fabriquer"
                + (refus is null ? "" : $" -- refus : {refus}"));
        }
        try
        {
            if (edition > 0)
            {
                var document = await MaquettesV3.DocumentEditionAsync(v3, edition, DateTime.Now, ct);
                Exiger(document is { Type: "application/pdf", Contenu: { } c } && MotsPdf(c).Any(m => m.Texte == "Kbis"),
                    $"kbis : « Visualiser » l'edition {edition} non produite rend le Kbis de la V3 ({document?.Nom}, {document?.Contenu?.Length ?? 0} octets)");
            }
        }
        finally
        {
            // La demande posee par le banc ne reste pas : les autres cas et le passage suivant voient la base comme avant.
            if (posee is > 0)
            {
                await using var retrait = new SqlCommand("DELETE FROM v2.DEMANDE_EDITION WHERE DMNED_ID_DMNED = @e AND DMNED_NUM_DOCUMENT_EDITION IS NULL", v3);
                retrait.Parameters.AddWithValue("@e", posee.Value);
                Exiger(await retrait.ExecuteNonQueryAsync() == 1, $"kbis : la demande {posee} posee par le banc est retiree de la base V3");
            }
        }
    }

    /// <summary>
    /// La demande d'edition KBISXML_1_PDF qu'un geste de la V3 pose sans impression sur le dossier RCS <paramref name="numero"/> (comme le Kbis
    /// d'un depot induit, EcrivainOrdonnancesASigner) : les colonnes du reglage LOT1_KBISXML_1_PDF (EditionsV2.RepriseParametreAsync), source
    /// DOSSIER_RCS, impression coupee, destinataire « Document interne » (decision du lot 3 du plan-5c192605 : sans elle, la lettre RCS 4450383
    /// compte le Kbis en piece jointe). Hors de toute demande (DMNED_ID_DMND vide). Rend son id ; une exception si le geste echoue.
    /// </summary>
    private static async Task<int> DemandeKbisNonProduiteAsync(SqlConnection v3, string numero, CancellationToken ct)
    {
        await using var tx = (SqlTransaction)await v3.BeginTransactionAsync(ct);
        var geste = new GesteEnCours(v3, tx, new GesteEcran(TypeGeste.Creer, [], new Dictionary<string, string>()),
            new(1, "EditionsCheck", "EditionsCheck", false, false, false), DateTime.Now, new());
        string idDossier;
        await using (var r = await geste.LireAsync("SELECT CONVERT(varchar(12), Id) FROM rcs.Dossier WHERE NumeroGestion = @n", ct, new SqlParameter("@n", numero)))
            idDossier = await r.ReadAsync(ct) ? r.GetString(0) : throw new InvalidDataException($"le dossier {numero} n'est pas dans la base V3");
        var (libelle, valeurs) = await EditionsV2.RepriseParametreAsync(geste, "LOT1_KBISXML_1_PDF", ct)
            ?? throw new InvalidDataException("le reglage d'edition LOT1_KBISXML_1_PDF n'est pas dans la base V3");
        if ((valeurs.GetValueOrDefault("DMNED_CODE_MAQUETTE") as string)?.Trim() != Kbis.Maquette)
            throw new InvalidDataException($"le reglage LOT1_KBISXML_1_PDF ne vise pas la maquette {Kbis.Maquette}");
        valeurs["DMNED_IMPRESSION"] = false;
        valeurs["DMNED_AFF_AVANT_IMPRESSION"] = false;
        valeurs["DMNED_DESIGNATION_DESTINATAIRE"] = EditionsRcsV2.DocumentInterne;
        var id = await EditionsV2.DemandeEditionAsync(geste, null, new EditionsV2.ParametreEdition("LOT1_KBISXML_1_PDF", libelle, "RIG_LOT_UN", null, null),
            libelle, "DOSSIER_RCS", idDossier, null, null, ct, valeurs);
        await tx.CommitAsync(ct);
        return id;
    }

    /// <summary>
    /// L'heure de l'impression de RIG v2, une DONNEE du Kbis (la feuille la prend a l'horloge, current-dateTime) et pas un resultat : celle que son
    /// pied imprime (« 27/11/2026 - 10:17:57 »), a deux secondes au plus de la date de creation que FOP ecrit dans le PDF (« D:20261127101757 »),
    /// qui la suit parfois d'une seconde (Kbis 1339006 : 14:36:02 au pied, 14:36:03 a la creation).
    /// </summary>
    private static DateTime InstantPdf(byte[] pdf)
    {
        using var doc = PdfDocument.Open(pdf);
        var creation = DateTime.ParseExact((doc.Information.CreationDate ?? "").AsSpan(2, 14), "yyyyMMddHHmmss", CultureInfo.InvariantCulture);
        var mots = doc.GetPage(1).GetWords().Select(w => w.Text).ToList();
        for (var i = 2; i < mots.Count; i++)
            if (mots[i - 1] == "-" && DateTime.TryParseExact($"{mots[i - 2]} {mots[i]}", "dd/MM/yyyy HH:mm:ss", CultureInfo.InvariantCulture,
                    DateTimeStyles.None, out var pied) && Math.Abs((pied - creation).TotalSeconds) <= 2)
                return pied;
        throw new InvalidOperationException($"le pied du Kbis de RIG v2 ne porte pas l'heure de sa creation ({creation:dd/MM/yyyy HH:mm:ss})");
    }

    private static bool AvecImage(byte[] pdf)
    {
        using var doc = PdfDocument.Open(pdf);
        return doc.GetPages().Any(p => p.GetImages().Any());
    }

    /// <summary>
    /// Les mots d'un Kbis, ceux qu'un trait d'union coupe en fin de ligne recolles : FOP coupe ses lignes par l'algorithme de Knuth et Plass, la V3
    /// au plus tot ; « Jean-|Marie » (Kbis 1339062 : RIG v2 coupe la ligne apres « Jean- », la V3 garde « Jean-Marie » entier) est le meme mot
    /// des deux cotes. Un mot fini par « - » en bout de ligne est recolle au premier mot de la ligne suivante qui commence au meme bord (celui
    /// de la colonne des libelles, 233 points, ou celui de la ligne).
    /// </summary>
    private static List<string> MotsKbis(byte[] pdf)
    {
        var lignes = LignesDe(MotsPdf(pdf));
        var mots = new List<string>();
        for (var i = 0; i < lignes.Count; i++)
        {
            var l = lignes[i];
            foreach (var w in l.Mots) mots.Add(w.Texte);
            // Le dernier mot de chaque colonne de la ligne.
            foreach (var bout in new[] { l.Mots.LastOrDefault(w => w.X < 230), l.Mots.LastOrDefault(w => w.X >= 230) })
            {
                if (bout is not { Texte: [.., '-'] and { Length: > 1 } } || i + 1 >= lignes.Count || lignes[i + 1].Page != l.Page) continue;
                var bord = bout.X >= 230 ? 233.35 : l.Mots.Where(w => w.X < 230).Min(w => w.X);
                var suite = lignes[i + 1].Mots.FirstOrDefault(w => Math.Abs(w.X - bord) < 2);
                if (suite is null) continue;
                mots[mots.LastIndexOf(bout.Texte)] = bout.Texte + suite.Texte;
                lignes[i + 1].Mots.Remove(suite);
            }
        }
        return mots;
    }

    private static int Pages(byte[] pdf)
    {
        using var doc = PdfDocument.Open(pdf);
        return doc.NumberOfPages;
    }

    private static byte[] Decompresser(byte[] octets)
    {
        if (octets is not [(byte)'P', (byte)'K', ..]) return octets;
        using var zip = new ZipArchive(new MemoryStream(octets), ZipArchiveMode.Read);
        using var flux = zip.Entries.First(e => e.Length > 0).Open();
        using var copie = new MemoryStream();
        flux.CopyTo(copie);
        return copie.ToArray();
    }

    private static async Task<byte[]?> EditionV2Async(SqlConnection v2, int idEdition)
    {
        await using var cmd = new SqlCommand("SELECT CONVERT(varchar(64), DMNED_NUM_DOCUMENT_EDITION) FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMNED = @e", v2);
        cmd.Parameters.AddWithValue("@e", idEdition);
        return await cmd.ExecuteScalarAsync() is string numero ? await DocumentV2Async(v2, numero) : null;
    }

    private static async Task<byte[]?> KbisPdfV2Async(SqlConnection v2, int idKbis)
    {
        await using var cmd = new SqlCommand("SELECT KBIS_PDF FROM dbo.KBIS_XML WHERE KBIS_ID_KBIS = @k", v2);
        cmd.Parameters.AddWithValue("@k", idKbis);
        return await cmd.ExecuteScalarAsync() is byte[] octets ? Decompresser(octets) : null;
    }
}
