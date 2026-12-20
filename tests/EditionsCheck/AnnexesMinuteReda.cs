using System.Text.Json;
using Microsoft.Data.SqlClient;
using PdfSharp.Drawing;
using RigV3.Base;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.Editions;
using RigV3Desktop.Pont;
using UglyToad.PdfPig;

internal static partial class Programme
{
    // Deux témoins REDA distincts des cinq Word d'EPENATTENTE. Les scans originaux ne sont pas dans RIG_DEV.
    // Comparer la numérotation sur les PDF archivés, jamais réutiliser leurs dernières pages comme entrées V3.
    private static async Task AnnexesRedaAsync(SqlConnection v2)
    {
        await using var b = await BaseJetable.CreerAsync("AnnexesMinuteReda");
        await using var cn = new SqlConnection(b.Connexion);
        await cn.OpenAsync();
        var reglages = new Dictionary<string, string>();
        await using (var lire = new SqlCommand("""
            SELECT PARAM_CODE, PARAM_VALEUR FROM dbo.PARAMETRAGE
            WHERE PARAM_CODE LIKE 'REDA_ANNEXE_NUMEROTATION%' OR PARAM_CODE = 'REDA_PRINT_PIECES_NUM'
            """, v2))
        await using (var r = await lire.ExecuteReaderAsync())
            while (await r.ReadAsync()) reglages[r.GetString(0).Trim()] = r.GetString(1).Trim();

        Task<(AnnexesMinuteReda? Annexes, string? Motif)> Lire(int decision = 7) =>
            PiecesMinuteReda.LireAsync(cn, decision, 4, "ROLE", "MIN", code => Task.FromResult(reglages.GetValueOrDefault(code)), default);
        var actif = reglages["REDA_PRINT_PIECES_NUM"];
        reglages.Remove("REDA_PRINT_PIECES_NUM");
        Exiger(await Lire() == (null, null), "REDA sans réglage : Word seul, sans lecture des pièces");
        reglages["REDA_PRINT_PIECES_NUM"] = "0";
        Exiger(await Lire() == (null, null), "REDA désactivé : Word seul même sans tables de pièces");
        reglages["REDA_PRINT_PIECES_NUM"] = actif;
        await using var cmd = new SqlCommand("""
            EXEC('CREATE SCHEMA v2');
            CREATE TABLE v2.VIDIGED_DJ (VGDDJ_ID_VGDDJ int IDENTITY, VGDDJ_ID_DCJDC int, VGDDJ_ID_INSTN int,
                VGDDJ_NUM_ORDRE int, VGDDJ_GUID_DOCUMENT uniqueidentifier);
            CREATE TABLE v2.VIDIGED_INDEX (VGIDX_ID_VGIDX int IDENTITY, VGIDX_GUID_DOCUMENT uniqueidentifier, VGIDX_NB_PAGES int);
            CREATE TABLE v2.GED_RIG (GDRG_ID_GED_RIG int IDENTITY, GDRG_GUID_VIDIGED uniqueidentifier, GDRG_BASE_VIDIGED varchar(20),
                GDRG_NOM_FICHIER varchar(50), GDRG_FICHIER image, GDRG_FICHIER_PDF image, GDRG_DATE_ARCHIVAGE datetime, GDRG_DATE_FICHIER_PDF datetime);
            DECLARE @a uniqueidentifier=NEWID(), @b uniqueidentifier=NEWID();
            INSERT v2.VIDIGED_DJ VALUES (7,4,2,@b),(7,5,1,NEWID()),(7,4,1,@a),(8,4,1,NEWID());
            INSERT v2.VIDIGED_INDEX VALUES (@a,2),(@b,NULL);
            INSERT v2.GED_RIG VALUES (@a,'JUDICIAIRE','a.pdf',@pdf,NULL,NULL,NULL), (@b,'DEPOT','b.pdf',@pdf,NULL,NULL,NULL);
            """, cn);
        cmd.Parameters.AddWithValue("@pdf", PdfEssaiReda("PIECE-A1", "PIECE-A2"));
        await cmd.ExecuteNonQueryAsync();
        reglages["REDA_PRINT_PIECES_NUM"] = "0";
        Exiger(await Lire() == (null, null), "REDA désactivé avec pièces liées : aucun PDF demandé");
        reglages["REDA_PRINT_PIECES_NUM"] = actif;
        Exiger(await Lire(6) == (null, null), "REDA activé sans lien : Word seul");
        Exiger((await Lire(8)).Motif?.Contains("index") == true, "REDA pièce liée sans index : refus");
        Exiger((await Lire()).Motif?.Contains("PDF") == true, "REDA seconde pièce hors GED judiciaire : refus de la minute incomplète");
        cmd.CommandText = """
            INSERT v2.GED_RIG SELECT VGDDJ_GUID_DOCUMENT,'JUDICIAIRE','b.pdf',NULL,@pdf,NULL,NULL
            FROM v2.VIDIGED_DJ WHERE VGDDJ_NUM_ORDRE=2;
            """;
        cmd.Parameters["@pdf"].Value = PdfEssaiReda("PIECE-B");
        await cmd.ExecuteNonQueryAsync();
        var (annexes, motif) = await Lire();
        Exiger(annexes?.Pieces.Count == 2 && motif is null, "REDA deux pièces de la décision et de l'instance, même si le nombre de pages manque");
        if (annexes is null) return;
        reglages["REDA_ANNEXE_NUMEROTATION_TAILLE_POLICE"] = "0";
        Exiger((await Lire()).Motif?.Contains("numérotation") == true, "REDA taille nulle : refus de la pagination invisible");
        var paquet = JsonSerializer.Deserialize<AnnexesMinuteReda>(JsonSerializer.SerializeToUtf8Bytes(annexes))!;
        var minute = PdfEssaiReda("MINUTE-1", "MINUTE-2");
        using var pdf = PdfDocument.Open(PdfMinuteReda.Assembler(minute, paquet));
        var pages = pdf.GetPages().ToArray();
        Exiger(pages.Length == 5 && pages.All(p => Math.Abs(p.Width - 595) < 1 && Math.Abs(p.Height - 842) < 1
            && Math.Abs(p.Letters[0].StartBaseLine.X - 147.5) < 0.1 && Math.Abs(p.Letters[0].StartBaseLine.Y - 621) < 0.1),
            "REDA minute et pièces centrées sur cinq pages A4");
        Exiger(pages.Select(p => p.Text.Replace(" ", "")).SequenceEqual(
            ["MINUTE-1", "MINUTE-2", "PIECE-A1ROLE-MIN/3", "PIECE-A2ROLE-MIN/4", "PIECE-BROLE-MIN/5"]),
            "REDA ordre VGDDJ_NUM_ORDRE et pagination continue sur les seules annexes");
        foreach (var id in new[] { 4427784, 4428022 })
            await ComparerPaginationRedaAsync(v2, id, paquet);
        var refuse = false;
        try { PdfMinuteReda.Assembler(minute, paquet with { Pieces = [paquet.Pieces[0], "%PDF-illisible"u8.ToArray()] }); }
        catch (InvalidDataException e) { refuse = e.Message.Contains("2"); }
        Exiger(refuse, "REDA refus explicite de la deuxième pièce corrompue, aucun PDF tronqué");
    }

    private static async Task ComparerPaginationRedaAsync(SqlConnection v2, int id, AnnexesMinuteReda reglages)
    {
        await using var lire = new SqlCommand("""
            SELECT e.DMNED_NUM_DOCUMENT_EDITION, RTRIM(i.INSTN_NUM_ROLE)+' - '+RTRIM(d.DCJDC_NUM_REPERTOIRE)+'/', x.VGIDX_NB_PAGES
            FROM dbo.DEMANDE_EDITION e JOIN dbo.DECISION_JUDICIAIRE d ON d.DCJDC_ID_DCJDC=TRY_CONVERT(int,e.DMNED_VALEUR_ID_SOURCE)
            JOIN dbo.INSTANCE i ON i.INSTN_ID_INSTN=d.DCJDC_ID_INSTN
            JOIN dbo.VIDIGED_DJ l ON l.VGDDJ_ID_DCJDC=d.DCJDC_ID_DCJDC AND l.VGDDJ_ID_INSTN=i.INSTN_ID_INSTN
            JOIN dbo.VIDIGED_INDEX x ON x.VGIDX_GUID_DOCUMENT=l.VGDDJ_GUID_DOCUMENT
            WHERE e.DMNED_ID_DMNED=@id AND e.DMNED_TYPE_DOCUMENT='JGTM'
            """, v2);
        lire.Parameters.AddWithValue("@id", id);
        string numero, prefixe;
        int n;
        await using (var r = await lire.ExecuteReaderAsync())
        {
            if (!await r.ReadAsync()) { Exiger(false, $"REDA {id} : référence absente"); return; }
            (numero, prefixe, n) = (r.GetString(0), r.GetString(1), Convert.ToInt32(r[2]));
        }
        using var temoin = PdfDocument.Open(await DocumentV2Async(v2, numero) ?? throw new InvalidDataException($"REDA {id} absent"));
        var debut = temoin.NumberOfPages - n + 1;
        Exiger(n == 26 && debut == 7, $"REDA {id} : six pages de jugement suivies de 26 pages de pièces");
        if (n != 26 || debut != 7) return;
        var minute = PdfEssaiReda(Enumerable.Repeat("M", debut - 1).ToArray());
        var piece = PdfEssaiReda(Enumerable.Repeat("P", n).ToArray());
        using var v3 = PdfDocument.Open(PdfMinuteReda.Assembler(minute, reglages with { Prefixe = prefixe, Pieces = [piece] }));
        var identiques = 0;
        for (var i = debut; i <= temoin.NumberOfPages; i++)
        {
            var p = temoin.GetPage(i);
            var produit = v3.GetPage(i);
            if (p.Text != prefixe + i || produit.Text != "P" + p.Text) continue;
            // fix-ok: en ancrant sur la ligne de base, les 52 numéros tombaient à 794 pt au lieu de
            // 796,592 pt dans les deux PDF V2 (descente de Times New Roman 12). Mesurer chaque page.
            var a = p.Letters[0];
            var b = produit.Letters[1];
            if (Math.Abs(a.StartBaseLine.X - b.StartBaseLine.X) < 0.1 &&
                Math.Abs(a.StartBaseLine.Y - b.StartBaseLine.Y) < 0.1 &&
                Math.Abs(a.PointSize - b.PointSize) < 0.1 &&
                a.FontName is { Length: > 0 } policeV2 && b.FontName is { Length: > 0 } policeV3 &&
                policeV2.Split('+')[^1] == policeV3.Split('+')[^1].Replace(" ", "")) identiques++;
        }
        Exiger(v3.NumberOfPages == temoin.NumberOfPages && identiques == n,
            $"REDA {id} : {identiques}/{n} numéros à partir de la page {debut}, position, police et taille face à la V2 (scans non comparés)");
    }

    private static byte[] PdfEssaiReda(params string[] libelles)
    {
        using var doc = new PdfSharp.Pdf.PdfDocument();
        foreach (var libelle in libelles)
        {
            var page = doc.AddPage();
            page.Width = XUnit.FromPoint(400);
            page.Height = XUnit.FromPoint(600);
            using var g = XGraphics.FromPdfPage(page);
            g.DrawString(libelle, DocumentPdf.Police(10), XBrushes.Black, 50, 100);
        }
        using var sortie = new MemoryStream();
        doc.Save(sortie, false);
        return sortie.ToArray();
    }
}
