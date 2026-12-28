using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using RigV3.Serveur.Socle.AnalyseDepots;

namespace RigV3.Serveur.Socle.Impression;

/// <summary>
/// LA VRAIE IMPRESSION, PAR LE SERVICE D'IMPRESSION DE WINDOWS (lot 8 du plan-9ec7f16d, 23/12/2026) : la seconde <see cref="IImprimantePhysique"/>.
/// ETEINTE PAR DEFAUT : le reglage du serveur <see cref="CleMode"/> (variable Impression__Mode) doit valoir « Windows » ; sinon l'imprimante reste
/// simulee (<see cref="ImprimanteFichier"/>). RIG v2 fait le meme geste (Outils\DLL\ServiceImpression\ImpressionVintasoft\PrintVintasoft.cs : chaque page
/// du PDF dessinee sur la file Windows) avec un composant payant ; la V3 dessine avec PDFium, deja livre avec le serveur.
///   - Le nom physique du greffe (IMPED_NOM_PHYSIQUE) est celui de la file Windows, telle que le compte du serveur la voit : « HP Accueil » ou
///     « \\serveur\file ». Une file inconnue leve : le groupe passe en erreur avec son motif, rien ne sort.
///   - Un envoi = UN travail, ses pages dans l'ordre du PDF assemble (les exemplaires y sont deja). Chaque page sort a sa taille, dans son sens ; elle
///     n'est reduite que si elle depasse la feuille.
///   - Une file sans imprimante derriere elle (« Microsoft Print to PDF », port PORTPROMPT: ou FILE:) demanderait un nom de fichier dans une fenetre,
///     qu'un service ne peut pas montrer : son fichier va dans le dossier des impressions, comme l'imprimante simulee, et l'envoi attend qu'il soit ecrit.
/// ECARTS NOMMES : le recto verso, l'agrafage et le bac de chaque edition (DMNED_RECTO_VERSO, DMNED_AGRAFAGE, TAG_POSTSCRIPT) ne sont pas transmis, le PDF
/// assemble ne les porte pas : l'imprimante applique ses reglages par defaut. « Envoyé » veut dire pris par la file Windows, pas sorti du bac.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class ImprimanteWindows(string dossier) : IImprimantePhysique
{
    /// <summary>Le reglage qui choisit l'imprimante, et sa seule valeur qui imprime pour de vrai.</summary>
    public const string CleMode = "Impression:Mode", ModeWindows = "Windows";

    private static readonly TimeSpan DelaiFichier = TimeSpan.FromSeconds(60);
    private readonly ImprimanteFichier _fichiers = new(dossier);

    public string Nature => "imprimante Windows";
    public bool Simulee => false;

    public async Task<string> ImprimerAsync(string physique, string titre, byte[] pdf, DateTime maintenant, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(physique)) throw new IOException("Aucune imprimante physique : rien n'est envoyé.");
        if (pdf.Length == 0) throw new IOException("Rien à imprimer : le document assemblé est vide.");
        ct.ThrowIfCancellationRequested();
        var sortie = Port(physique) is "PORTPROMPT:" or "FILE:" ? _fichiers.CheminLibre(physique, titre, maintenant) : null;
        var travail = await Task.Run(() => Envoyer(physique, titre, pdf, sortie), CancellationToken.None);
        if (sortie is null) return $"file Windows « {physique} », travail n° {travail}";
        await AttendreAsync(sortie, ct);
        return sortie;
    }

    /// <summary>Le port de la file <paramref name="imprimante"/> ; leve si Windows ne la connait pas.</summary>
    private static string Port(string imprimante)
    {
        if (!OpenPrinter(imprimante, out var h, IntPtr.Zero)) throw Echec($"Windows ne trouve pas la file « {imprimante} »");
        try
        {
            GetPrinter(h, 2, IntPtr.Zero, 0, out var taille);
            if (taille == 0) throw Echec($"La file « {imprimante} » ne se lit pas");
            var tampon = Marshal.AllocHGlobal(taille);
            try
            {
                if (!GetPrinter(h, 2, tampon, taille, out _)) throw Echec($"La file « {imprimante} » ne se lit pas");
                // PRINTER_INFO_2 : serveur, imprimante, partage, port.
                return Marshal.PtrToStringUni(Marshal.ReadIntPtr(tampon, 3 * IntPtr.Size))?.ToUpperInvariant() ?? "";
            }
            finally { Marshal.FreeHGlobal(tampon); }
        }
        finally { ClosePrinter(h); }
    }

    private static int Envoyer(string imprimante, string titre, byte[] pdf, string? sortie)
    {
        if (OcrPages.Pdfium.Initialisation.Value is { } absente) throw new IOException(absente);
        var (document, raison) = OcrPages.Pdfium.Ouvrir(pdf);
        if (document is null) throw new IOException(raison);
        using (document)
        {
            var pages = document.Pages;
            if (pages == 0) throw new IOException("Rien à imprimer : le document assemblé n'a aucune page.");
            var reglages = Reglages(imprimante);
            var dc = IntPtr.Zero;
            try
            {
                Orienter(reglages, document.Taille(0));
                dc = CreateDC("WINSPOOL", imprimante, null, reglages);
                if (dc == IntPtr.Zero) throw Echec($"La file « {imprimante} » ne s'ouvre pas");
                var info = new DocInfo { Taille = Marshal.SizeOf<DocInfo>(), Nom = titre, Sortie = sortie };
                var travail = StartDoc(dc, ref info);
                if (travail <= 0) throw Echec($"La file « {imprimante} » refuse le travail");
                try
                {
                    for (var i = 0; i < pages; i++)
                    {
                        var taille = document.Taille(i);
                        if (i > 0)
                        {
                            Orienter(reglages, taille);
                            if (ResetDC(dc, reglages) == IntPtr.Zero) throw Echec($"La page {i + 1} ne se prépare pas");
                        }
                        if (StartPage(dc) <= 0) throw Echec($"La page {i + 1} n'est pas prise");
                        Dessiner(document, i, taille, dc);
                        if (EndPage(dc) <= 0) throw Echec($"La page {i + 1} n'est pas envoyée");
                    }
                    if (EndDoc(dc) <= 0) throw Echec("Le travail ne se termine pas");
                }
                catch
                {
                    // Un travail interrompu est retire de la file : jamais une partie d'un envoi.
                    AbortDoc(dc);
                    throw;
                }
                return travail;
            }
            finally
            {
                if (dc != IntPtr.Zero) DeleteDC(dc);
                Marshal.FreeHGlobal(reglages);
            }
        }
    }

    /// <summary>La page a sa taille, son coin sur celui de la FEUILLE (l'origine du dessin est celle de la zone imprimable) ; reduite et centree si elle
    /// depasse la feuille.</summary>
    private static void Dessiner(OcrPages.Pdfium.Document document, int index, (double Largeur, double Hauteur) taille, IntPtr dc)
    {
        double ppx = GetDeviceCaps(dc, 88), ppy = GetDeviceCaps(dc, 90);              // LOGPIXELSX, LOGPIXELSY
        double feuilleL = GetDeviceCaps(dc, 110), feuilleH = GetDeviceCaps(dc, 111);  // PHYSICALWIDTH, PHYSICALHEIGHT
        double l = taille.Largeur * ppx / 72, h = taille.Hauteur * ppy / 72;
        // Un A4 vaut 595,28 points, souvent ecrit 595 ou 596 : cet arrondi ne reduit pas la page.
        var echelle = Math.Min(feuilleL / l, feuilleH / h);
        if (echelle > 0.99) echelle = 1;
        l *= echelle;
        h *= echelle;
        double x = echelle < 1 ? (feuilleL - l) / 2 : 0, y = echelle < 1 ? (feuilleH - h) / 2 : 0;
        document.Imprimer(index, dc, (int)Math.Round(x) - GetDeviceCaps(dc, 112), (int)Math.Round(y) - GetDeviceCaps(dc, 113), (int)Math.Round(l), (int)Math.Round(h));
    }

    /// <summary>Les reglages par defaut de la file (DEVMODE), dans une zone que l'appelant libere.</summary>
    private static IntPtr Reglages(string imprimante)
    {
        if (!OpenPrinter(imprimante, out var h, IntPtr.Zero)) throw Echec($"Windows ne trouve pas la file « {imprimante} »");
        try
        {
            var taille = DocumentProperties(IntPtr.Zero, h, imprimante, IntPtr.Zero, IntPtr.Zero, 0);
            if (taille <= 0) throw Echec($"Les réglages de la file « {imprimante} » ne se lisent pas");
            var zone = Marshal.AllocHGlobal(taille);
            if (DocumentProperties(IntPtr.Zero, h, imprimante, zone, IntPtr.Zero, 2) == 1) return zone;   // DM_OUT_BUFFER -> IDOK
            Marshal.FreeHGlobal(zone);
            throw Echec($"Les réglages de la file « {imprimante} » ne se lisent pas");
        }
        finally { ClosePrinter(h); }
    }

    /// <summary>Le sens de la page et, pour un A4 ou un A3, sa feuille ; tout autre format garde la feuille par defaut de la file.</summary>
    private static void Orienter(IntPtr reglages, (double Largeur, double Hauteur) page)
    {
        // DEVMODEW : dmFields a 72, dmOrientation a 76, dmPaperSize a 78 (apres dmDeviceName, 32 caracteres, et quatre mots).
        const int Champs = 72, Sens = 76, Papier = 78, DmOrientation = 1, DmPaperSize = 2;
        var (petit, grand) = (Math.Min(page.Largeur, page.Hauteur), Math.Max(page.Largeur, page.Hauteur));
        short? papier = Math.Abs(petit - 595) < 6 && Math.Abs(grand - 842) < 6 ? (short)9 : Math.Abs(petit - 842) < 6 && Math.Abs(grand - 1191) < 6 ? (short)8 : null;
        Marshal.WriteInt16(reglages, Sens, (short)(page.Largeur > page.Hauteur ? 2 : 1));
        if (papier is { } p) Marshal.WriteInt16(reglages, Papier, p);
        Marshal.WriteInt32(reglages, Champs, Marshal.ReadInt32(reglages, Champs) | DmOrientation | (papier is null ? 0 : DmPaperSize));
    }

    /// <summary>Attend que le service d'impression ait fini d'ecrire <paramref name="chemin"/> : le fichier se laisse ouvrir seul et n'est pas vide.</summary>
    private static async Task AttendreAsync(string chemin, CancellationToken ct)
    {
        var depuis = Stopwatch.StartNew();
        while (depuis.Elapsed < DelaiFichier)
        {
            try
            {
                await using var f = new FileStream(chemin, FileMode.Open, FileAccess.Read, FileShare.None);
                if (f.Length > 0) return;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* pas encore cree, ou encore tenu par le service */ }
            await Task.Delay(200, ct);
        }
        throw new IOException($"Le service d'impression n'a pas écrit « {chemin} » en {DelaiFichier.TotalSeconds:0} secondes.");
    }

    private static IOException Echec(string quoi)
    {
        var code = Marshal.GetLastWin32Error();
        return new IOException(code == 0 ? quoi + "." : $"{quoi} ({new Win32Exception(code).Message.TrimEnd('.')}).");
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DocInfo
    {
        public int Taille;
        [MarshalAs(UnmanagedType.LPWStr)] public string? Nom;
        [MarshalAs(UnmanagedType.LPWStr)] public string? Sortie;
        [MarshalAs(UnmanagedType.LPWStr)] public string? Type;
        public int Options;
    }

    [DllImport("winspool.drv", EntryPoint = "OpenPrinterW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool OpenPrinter(string nom, out IntPtr imprimante, IntPtr defauts);
    [DllImport("winspool.drv", SetLastError = true)] private static extern bool ClosePrinter(IntPtr imprimante);
    [DllImport("winspool.drv", EntryPoint = "GetPrinterW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool GetPrinter(IntPtr imprimante, int niveau, IntPtr tampon, int taille, out int necessaire);
    [DllImport("winspool.drv", EntryPoint = "DocumentPropertiesW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int DocumentProperties(IntPtr fenetre, IntPtr imprimante, string nom, IntPtr sortie, IntPtr entree, int mode);
    [DllImport("gdi32.dll", EntryPoint = "CreateDCW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateDC(string pilote, string imprimante, string? port, IntPtr reglages);
    [DllImport("gdi32.dll", EntryPoint = "ResetDCW", CharSet = CharSet.Unicode, SetLastError = true)] private static extern IntPtr ResetDC(IntPtr dc, IntPtr reglages);
    [DllImport("gdi32.dll", SetLastError = true)] private static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] private static extern int GetDeviceCaps(IntPtr dc, int index);
    [DllImport("gdi32.dll", EntryPoint = "StartDocW", CharSet = CharSet.Unicode, SetLastError = true)] private static extern int StartDoc(IntPtr dc, ref DocInfo info);
    [DllImport("gdi32.dll", SetLastError = true)] private static extern int EndDoc(IntPtr dc);
    [DllImport("gdi32.dll", SetLastError = true)] private static extern int AbortDoc(IntPtr dc);
    [DllImport("gdi32.dll", SetLastError = true)] private static extern int StartPage(IntPtr dc);
    [DllImport("gdi32.dll", SetLastError = true)] private static extern int EndPage(IntPtr dc);
}
