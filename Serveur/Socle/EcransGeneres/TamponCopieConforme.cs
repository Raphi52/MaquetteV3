using System.Globalization;
using Microsoft.Data.SqlClient;
using PdfSharp.Drawing;
using PdfSharp.Fonts;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;
using RigV3.Serveur.Socle.AnalyseDepots;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// LE TAMPON « COPIE CONFORME » d'une edition (DMNED_PARAMETRAGE_COPIE_CONFORME) : l'entete, le texte de pied de page et le sceau que le greffe
/// declare pour ce type de copie (v2.VIDIGED_PARAMETRAGE_COPIE_CONFORME). La GED garde le document sans tampon : comme le service de fichiers de
/// RIG v2 (TranformationFormat.GetFileCopieConforme, ServiceFichiers\METIER\TranformationFormat.cs:361-419), la V3 le pose a chaque LECTURE du
/// PDF de l'edition -- « Visualiser », l'impression, le courriel.
///
/// SOURCE : VidigedIndex.GenererCopieConforme (RigMetier\JUDICIAIRE\VidigedIndex.cs:594-672) et AmiAsposePdf.TagPdfAllPage(TagParametre)
/// (AmiAspose\AmiAsposePdf.Tag.cs:52-333), la fin du texte de la page lue dans son image a 72 points par pouce (DetecterPositionFinTexte,
/// AmiAsposePdf.Image.cs:136-215). Une edition n'a pas de piece VidiGED (son document est une copie en GED) : la page de l'ordonnance et la
/// position du datamatrix sont inconnues, OrdoFirst vaut la premiere page et OrdoLast la derniere (_calcOrdo).
/// </summary>
internal static class TamponCopieConforme
{
    static TamponCopieConforme() => GlobalFontSettings.UseWindowsFontsUnderWindows = true;

    /// <summary>eTypePosition (AmiAsposePdf.Enum) : 3 = au-dessus du sceau, toujours a droite (VidigedIndex.cs:661-663).</summary>
    private enum Position { Gauche = 0, Centre = 1, Droite = 2, AuDessusImage = 3 }

    /// <summary>Une ligne du parametrage : ses textes, positions, polices et tailles ; <paramref name="Emplacement"/> : la page du pied et du sceau
    /// (eNumeroPage : -2 premiere, -3 derniere, -4 toutes, -5 premiere et -6 derniere de l'ordonnance).</summary>
    internal sealed record Reglage(string Entete, int EntetePosition, bool EntetePremierePage, string EntetePolice, double EnteteTaille,
                                   string Pied, int PiedPosition, string PiedPolice, double PiedTaille, int Emplacement);

    /// <summary>Les types de copie conforme du greffe (ULT_COMBO_COPIE_CONFORME : toute la table), et celui que RIG v2 propose d'emblee pour un
    /// envoi par courriel (VIDIGED_PARAMETRAGE PARAM_DEFAUT, MAIL_TYPE_COPIE : OPE_GED_EDITION.cs:172-177) ; null sans ce reglage.</summary>
    internal static async Task<(List<(string Valeur, string Libelle)> Types, string? Defaut)> TypesAsync(SqlConnection cn, SqlTransaction? tx, CancellationToken ct)
    {
        var types = new List<(string, string)>();
        if (await ExisteAsync(cn, tx, "v2.VIDIGED_PARAMETRAGE_COPIE_CONFORME", ct))
        {
            await using var cmd = new SqlCommand("""
                SELECT VGPRMCC_VALEUR, ISNULL(VGPRMCC_LIBELLE, '') FROM v2.VIDIGED_PARAMETRAGE_COPIE_CONFORME WHERE VGPRMCC_VALEUR <> '' ORDER BY VGPRMCC_ID_VGPRMCC
                """, cn, tx);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct)) types.Add((r.GetString(0).Trim(), r.GetString(1).Trim()));
        }
        if (types.Count == 0 || !await ExisteAsync(cn, tx, "v2.VIDIGED_PARAMETRAGE", ct)) return (types, null);
        await using var defaut = new SqlCommand("""
            SELECT TOP (1) VGPRM_CODE FROM v2.VIDIGED_PARAMETRAGE WHERE VGPRM_TYPE = 'PARAM_DEFAUT' AND VGPRM_LIBELLE = 'MAIL_TYPE_COPIE'
            """, cn, tx);
        var code = (await defaut.ExecuteScalarAsync(ct) as string)?.Trim();
        return (types, types.Exists(t => string.Equals(t.Item1, code, StringComparison.OrdinalIgnoreCase)) ? code : null);
    }

    /// <summary>Le type de copie conforme de l'edition ; vide sans tampon.</summary>
    internal static async Task<string> TypeAsync(SqlConnection cn, SqlTransaction? tx, int idEdition, CancellationToken ct)
    {
        // Les jeux reduits des bancs n'ont pas la colonne.
        await using (var col = new SqlCommand("SELECT COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_PARAMETRAGE_COPIE_CONFORME')", cn, tx))
            if (await col.ExecuteScalarAsync(ct) is null or DBNull) return "";
        await using var cmd = new SqlCommand("SELECT DMNED_PARAMETRAGE_COPIE_CONFORME FROM v2.DEMANDE_EDITION WHERE DMNED_ID_DMNED = @id", cn, tx);
        cmd.Parameters.AddWithValue("@id", idEdition);
        return (await cmd.ExecuteScalarAsync(ct) as string)?.Trim() ?? "";
    }

    /// <summary>
    /// Le PDF <paramref name="pdf"/> revetu du tampon <paramref name="type"/>. Sans type, avec un type que le greffe n'a pas (RIG v2 l'ecrit a son
    /// journal et rend le fichier tel quel) ou pour un document qui n'est pas un PDF : le document inchange. Null et le motif quand le tampon ne
    /// peut pas se poser : une copie qui se dirait conforme sans l'etre ne part pas.
    /// </summary>
    internal static async Task<(byte[]? Pdf, string? Motif)> AppliquerAsync(SqlConnection cn, SqlTransaction? tx, string type, byte[] pdf, CancellationToken ct)
    {
        if (type.Length == 0 || !pdf.AsSpan().StartsWith("%PDF"u8) || !await ExisteAsync(cn, tx, "v2.VIDIGED_PARAMETRAGE_COPIE_CONFORME", ct)) return (pdf, null);
        Reglage reglage;
        string image;
        await using (var cmd = new SqlCommand("""
            SELECT TOP (1) VGPRMCC_ENTETE_TEXTE, VGPRMCC_ENTETE_POSITION, VGPRMCC_ENTETE_PREMIERE_PAGE, VGPRMCC_ENTETE_POLICE, VGPRMCC_ENTETE_TAILLE,
                   VGPRMCC_PDP_TEXTE, VGPRMCC_PDP_POSITION, VGPRMCC_PDP_POLICE, VGPRMCC_PDP_TAILLE, VGPRMCC_PDP_EMPLACEMENT, VGPRMCC_PDP_IMAGE
            FROM v2.VIDIGED_PARAMETRAGE_COPIE_CONFORME WHERE VGPRMCC_VALEUR = @t
            """, cn, tx))
        {
            cmd.Parameters.AddWithValue("@t", type);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct)) return (pdf, null);
            string T(int i) => r.IsDBNull(i) ? "" : Convert.ToString(r[i], CultureInfo.InvariantCulture) ?? "";
            double D(int i) => r.IsDBNull(i) ? 0 : Convert.ToDouble(r[i], CultureInfo.InvariantCulture);
            if (!Enum.TryParse<Position>(T(1).Trim(), true, out var entete) || !Enum.TryParse<Position>(T(6).Trim(), true, out var pied)
                || !int.TryParse(T(9).Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var emplacement))
                return (null, $"le type de copie conforme « {type} » a une position ou un emplacement illisible (VIDIGED_PARAMETRAGE_COPIE_CONFORME).");
            reglage = new Reglage(T(0), (int)entete, r[2] is true, T(3), D(4), T(5), (int)(pied == Position.AuDessusImage ? Position.Droite : pied), T(7), D(8), emplacement);
            image = T(10).Trim();
        }
        TitreExecutoireV2.Sceau? sceau = null;
        if (image.Length > 0)
        {
            (sceau, var refus) = await TitreExecutoireV2.SceauDeReferenceAsync(cn, tx, image, ct);
            if (sceau is null) return (null, refus ?? $"le sceau « {image} » du type de copie conforme « {type} » n'existe pas au greffe (ELEMENT_FUSION).");
        }
        double tolerance = 0;
        await using (var cmd = new SqlCommand("SELECT CONVERT(nvarchar(50), Valeur) FROM soc.Reglage WHERE Code = 'TOLERANCE_PIXELS_SCANNER_%'", cn, tx))
            if (await cmd.ExecuteScalarAsync(ct) is string v) _ = double.TryParse(v.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out tolerance);
        try { return Poser(pdf, reglage, sceau, tolerance); }
        catch (Exception e) when (e is PdfReaderException or InvalidOperationException or NotSupportedException)
        {
            return (null, $"le tampon « {type} » ne se pose pas sur ce PDF : {e.Message}");
        }
    }

    /// <summary>TagPdfAllPage : page par page, l'entete, la place du pied (la page reduite s'il en manque), le texte et le sceau.</summary>
    internal static (byte[]? Pdf, string? Motif) Poser(byte[] pdf, Reglage g, TitreExecutoireV2.Sceau? sceau, double tolerance)
    {
        const double DepuisBordTexte = 15, DepuisBordSceau = 10, MargeDroite = 20, HauteurA4 = TitreExecutoireV2.HauteurA4;
        var pages = new List<(double Largeur, double Hauteur, int Rotation)>();
        using (var lu = PdfReader.Open(new MemoryStream(pdf), PdfDocumentOpenMode.Import))
            foreach (var p in lu.Pages) pages.Add((p.Width.Point, p.Height.Point, p.Rotate));
        var pagePied = g.Emplacement switch { -2 or -5 => 1, -4 => -1, _ => pages.Count };           // _calcOrdo, sans page d'ordonnance connue
        var hauteurDocument = pages[0].Hauteur;                                                       // Tag.cs:86-87 : la premiere page, gardee
        for (var numero = 1; numero <= pages.Count; numero++)
        {
            var (largeur, hauteur, rotation) = pages[numero - 1];
            var coef = hauteur / hauteurDocument;
            var (grand, petit) = (Math.Max(hauteur, largeur), Math.Min(hauteur, largeur));
            var rapport = HauteurA4 / grand;
            var sousA4 = (int)grand <= 844 && (int)petit <= 597;                                       // :97-106 : les marges de l'imprimante
            var yEntete = sousA4 ? 12 / coef : 0;
            var avecEntete = g.Entete.Length > 0 && (!g.EntetePremierePage || numero == 1);
            var surCettePage = pagePied == -1 || pagePied == numero;
            var avecPied = surCettePage && g.Pied.Length > 0;
            if (!avecEntete && !surCettePage) continue;

            var fontePied = Fonte(g.PiedPolice, g.PiedTaille / rapport);
            var lignes = g.Pied.Replace("\r", "", StringComparison.Ordinal).Split('\n').ToList();
            if (g.PiedPosition == (int)Position.Gauche)                                               // :110-119 : coupe avant le sceau
                lignes = TitreExecutoireV2.Decouper(g.Pied, largeur - (TitreExecutoireV2.Mm(sceau?.LargeurMaxMm ?? 0) + DepuisBordSceau + DepuisBordTexte + MargeDroite), fontePied);
            var ligne = TitreExecutoireV2.PixelDePoint((int)Math.Ceiling(g.PiedTaille / rapport));
            var hauteurTexte = avecPied ? (double)((int)(ligne * 1.3) * lignes.Count) : 0;             // :121-136

            double bas = 0;
            if (surCettePage)
            {
                if (FinDuTexte(pdf, numero, tolerance) is not { } fin) return (null, $"la page {numero} ne se dessine pas : la fin de son texte est inconnue.");
                var reserve = TitreExecutoireV2.Mm(sceau?.HauteurMaxMm ?? 0) - TitreExecutoireV2.Mm(sceau?.RognerMm ?? 0);
                if (g.PiedPosition == (int)Position.Droite) reserve += hauteurTexte;                    // le texte est au-dessus du sceau
                var necessaire = Math.Max(reserve, hauteurTexte);
                var restante = hauteur - fin - TitreExecutoireV2.Mm(10);
                if (necessaire > restante)                                                            // :163-205 : la page reduite pour faire la place
                {
                    if (rotation % 360 != 0) return (null, $"la page {numero} est tournée ({rotation}°) et n'a pas la place du tampon : RIG v3 ne réduit pas une page tournée.");
                    pdf = TitreExecutoireV2.Reduire(pdf, numero, hauteur / (hauteur + (necessaire - restante) / rapport));
                    if (FinDuTexte(pdf, numero, tolerance) is not { } apres) return (null, $"la page {numero} réduite ne se dessine pas.");
                    fin = apres;
                }
                bas = hauteur - fin;
            }

            using var doc = PdfReader.Open(new MemoryStream(pdf), PdfDocumentOpenMode.Modify);
            using (var gfx = XGraphics.FromPdfPage(doc.Pages[numero - 1], XGraphicsPdfPageOptions.Append))
            {
                if (avecEntete)                                                                       // :215-247 : la derniere ligne la plus basse
                {
                    var fonte = Fonte(g.EntetePolice, g.EnteteTaille / rapport);
                    var pas = TitreExecutoireV2.PixelDePoint((int)Math.Ceiling(g.EnteteTaille / rapport));
                    var textes = g.Entete.Replace("\r", "", StringComparison.Ordinal).Split('\n');
                    var x = g.EntetePosition switch { 1 => DepuisBordTexte + largeur / 2, 2 => largeur - DepuisBordTexte, _ => DepuisBordTexte };
                    for (var i = 0; i < textes.Length; i++)
                        gfx.DrawString(textes[i], fonte, XBrushes.Black, x, yEntete * coef + pas * (i + 1), Alignement(g.EntetePosition));
                }
                if (avecPied)                                                                         // :257-291
                {
                    var x = DepuisBordTexte / rapport;
                    x = g.PiedPosition switch { 1 => x + largeur / 2, 2 => largeur - x - (sousA4 ? 5 / coef : 0), _ => x };
                    for (var i = 0; i < lignes.Count; i++)
                        gfx.DrawString(lignes[i], fontePied, XBrushes.Black, x, hauteur - bas + ligne * (i + 1), Alignement(g.PiedPosition));
                }
                if (surCettePage && sceau is not null)                                                 // :293-331
                {
                    using var image = XImage.FromStream(new MemoryStream(sceau.Image));
                    var reserve = TitreExecutoireV2.Mm(Math.Max(0, sceau.HauteurMaxMm));
                    var zoom = (sceau.HauteurMaxMm > 0 ? reserve / image.PixelHeight : 1.0) / rapport;
                    var (l, h) = (image.PixelWidth * zoom, image.PixelHeight * zoom);
                    var dessous = bas - reserve / rapport - (g.PiedPosition == (int)Position.Droite ? hauteurTexte : 0);
                    gfx.DrawImage(image, largeur - l - DepuisBordSceau - MargeDroite, hauteur - (dessous + h), l, h);
                }
            }
            using var sortie = new MemoryStream();
            doc.Save(sortie, false);
            pdf = sortie.ToArray();
        }
        return (pdf, null);
    }

    private static XStringFormat Alignement(int position)
        => position switch { 1 => XStringFormats.BaseLineCenter, 2 => XStringFormats.BaseLineRight, _ => XStringFormats.BaseLineLeft };

    /// <summary>La police du parametrage ; les noms PostScript d'iTextSharp (« Times-Roman », « Helvetica ») par leur police Windows, et une police
    /// inconnue par Times, comme FontFactory.GetFont sans police (Tag.cs:221-223).</summary>
    private static XFont Fonte(string police, double taille)
    {
        var famille = police.Trim() switch { "Helvetica" => "Arial", "Courier" => "Courier New", "Times-Roman" or "" => "Times New Roman", var p => p };
        try { return new XFont(famille, taille); }
        catch (InvalidOperationException) { return new XFont("Times New Roman", taille); }
    }

    /// <summary>DetecterPositionFinTexte : la derniere ligne de l'image de la page (72 points par pouce) qui porte plus de points d'encre que la
    /// tolerance du scanner (en % de la largeur) ; 0 pour une page blanche ; null si la page ne se dessine pas.</summary>
    private static double? FinDuTexte(byte[] pdf, int numero, double tolerance)
    {
        const int SeuilBlanc = 252;                                                                   // distance au blanc de 5 sur les trois couleurs
        if (OcrPages.Pdfium.Initialisation.Value is not null) return null;
        var (document, _) = OcrPages.Pdfium.Ouvrir(pdf);
        if (document is null) return null;
        using (document)
        {
            var (image, _) = document.Rendre(numero - 1, 72, int.MaxValue);
            if (image is null) return null;
            var toleres = image.Largeur * tolerance / 100;
            for (var y = image.Hauteur - 1; y >= 0; y--)
                if (image.Gris.AsSpan(y * image.Largeur, image.Largeur).Encre(SeuilBlanc) is var encre && encre > toleres) return y;
            return 0;
        }
    }

    /// <summary>Les points plus sombres que <paramref name="seuil"/> ou egaux a lui.</summary>
    private static int Encre(this Span<byte> ligne, int seuil)
    {
        var n = 0;
        foreach (var gris in ligne) if (gris <= seuil) n++;
        return n;
    }

    private static async Task<bool> ExisteAsync(SqlConnection cn, SqlTransaction? tx, string table, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("SELECT OBJECT_ID(@t)", cn, tx);
        cmd.Parameters.AddWithValue("@t", table);
        return await cmd.ExecuteScalarAsync(ct) is not (null or DBNull);
    }
}
