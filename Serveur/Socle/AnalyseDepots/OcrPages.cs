using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;

namespace RigV3.Serveur.Socle.AnalyseDepots;

/// <summary>
/// LES REGLAGES DE LA RECONNAISSANCE DE TEXTE des pages scannees (section « AnalyseDepots:Pieces:Reconnaissance », lot 7 du plan-d1e0a60a).
/// Absente, la reconnaissance tourne avec les valeurs par defaut : elle est LOCALE (aucun envoi), il n'y a rien a ouvrir.
/// </summary>
public sealed record OptionsReconnaissance
{
    public const string Section = OptionsPieces.Section + ":Reconnaissance";
    public const string CleActive = Section + ":Active", CleSecondes = Section + ":SecondesParPage", ClePages = Section + ":PagesMax",
                        CleConfiance = Section + ":ConfianceMin", CleDonnees = Section + ":Donnees";
    public const int SecondesParDefaut = 30, PagesParDefaut = 100, ConfianceParDefaut = 60;
    /// <summary>La langue des pieces : le modele francais de Tesseract (tessdata_fast « fra », Apache-2.0), livre avec le serveur.</summary>
    public const string Langue = "fra";

    /// <summary>Faux : les pages sans texte le restent, avec leur raison d'origine (le mode mesure du banc lit ainsi la seule couche texte).</summary>
    public bool Active { get; init; } = true;
    /// <summary>Au-dela, la reconnaissance d'une page est abandonnee et la page est nommee (« reconnaissance abandonnee apres 30 s »).</summary>
    public TimeSpan DelaiParPage { get; init; } = TimeSpan.FromSeconds(SecondesParDefaut);
    /// <summary>Le nombre de pages reconnues pour UN depot (une lecture des pieces d'un flux) ; les suivantes restent sans texte, la limite nommee.</summary>
    public int PagesMax { get; init; } = PagesParDefaut;
    /// <summary>Au-dessous de cette confiance moyenne des mots (0 a 100, celle de Tesseract), le texte reconnu n'est pas garde.</summary>
    public int ConfianceMin { get; init; } = ConfianceParDefaut;
    /// <summary>Le dossier qui contient fra.traineddata (par defaut « tesseract » a cote du serveur, ou RigV3.Serveur.csproj le copie).</summary>
    public string Donnees { get; init; } = DossierNatif;
    /// <summary>La resolution du rendu des pages (points par pouce) : 300, celle qu'attend Tesseract pour un texte de corps 10.</summary>
    public int Dpi { get; init; } = 300;

    /// <summary>Le dossier des bibliotheques natives de Tesseract et du modele francais, a cote du serveur (et de chaque banc qui le reference).</summary>
    public static string DossierNatif => Path.Combine(AppContext.BaseDirectory, "tesseract");

    /// <summary>Lit la section. Leve si une limite n'est pas un nombre positif : le serveur ne demarre pas sur un reglage qui ne reconnaitrait rien.</summary>
    public static OptionsReconnaissance Lire(IConfiguration configuration)
    {
        var s = configuration.GetSection(Section);
        var secondes = s.GetValue("SecondesParPage", SecondesParDefaut);
        var pages = s.GetValue("PagesMax", PagesParDefaut);
        var confiance = s.GetValue("ConfianceMin", ConfianceParDefaut);
        if (secondes <= 0) throw new InvalidOperationException($"{CleSecondes} vaut {secondes} : un nombre de secondes positif est attendu.");
        if (pages <= 0) throw new InvalidOperationException($"{ClePages} vaut {pages} : un nombre de pages positif est attendu (Active = false coupe la reconnaissance).");
        if (confiance is < 0 or > 100) throw new InvalidOperationException($"{CleConfiance} vaut {confiance} : une confiance de 0 à 100 est attendue.");
        return new OptionsReconnaissance
        {
            Active = s.GetValue("Active", true), DelaiParPage = TimeSpan.FromSeconds(secondes), PagesMax = pages, ConfianceMin = confiance,
            Donnees = s["Donnees"] is { } d && !string.IsNullOrWhiteSpace(d) ? d.Trim() : DossierNatif,
        };
    }
}

/// <summary>
/// LA RECONNAISSANCE DE TEXTE (OCR) DES PAGES SANS TEXTE d'une piece (lot 7 du plan-d1e0a60a) : une page scannee n'a pas de couche texte
/// (ou seulement le tampon « Docusign Envelope ID ») ; mesure du 2026-12-18 sur le partage du greffe 9995 : 7 763 pages sur 22 652, et 406
/// des 995 pieces de comptes entierement scannees. Sans elle, la presence du bilan, du compte de resultat et la lisibilite restent « Je ne
/// sais pas ».
///
/// TOUT EST LOCAL, rien ne quitte le serveur : la page est rendue en image par PDFium (le moteur PDF de Chromium, BSD-3 / Apache-2.0, paquet
/// bblanchon.PDFium.Win32), puis lue par Tesseract 5 (Apache-2.0, bibliotheques natives du paquet Tesseract 5.2.0) avec le modele francais.
/// Pourquoi pas les API Windows (Windows.Data.Pdf, Windows.Media.Ocr, langue fr-FR presente sur les postes) : elles exigent la cible
/// net10.0-windows10.0.19041.0, et un projet net10.0 ne peut plus referencer le serveur (NU1201, mesure le 2026-12-18) -- or 42 projets
/// le referencent (bancs, Outils). Pourquoi des appels natifs plutot que l'enveloppe .NET du paquet : elle n'expose pas la limite de temps
/// de Tesseract (ETEXT_DESC, TessMonitorSetDeadlineMSecs), sans laquelle une page trop longue ne peut pas etre abandonnee.
///
/// Une instance par lecture des pieces d'un flux (LecturePdf.LireAsync) : elle porte la limite de pages du depot et un moteur Tesseract
/// ouvert au premier besoin, ferme par Dispose. Une page lue par reconnaissance porte <see cref="PagePiece.Reconnaissance"/> (« lue par
/// reconnaissance de texte (confiance 91 %) »), que la preuve d'un controle recopie (Source.Lecture). Une reconnaissance de mauvaise qualite
/// (confiance basse, texte trop court), abandonnee (trop longue), au-dela de la limite de pages ou impossible (langue francaise absente,
/// bibliotheque introuvable, rendu en echec) laisse la page SANS TEXTE, avec la raison : jamais d'exception (sauf l'annulation demandee).
/// </summary>
public sealed class OcrPages(OptionsReconnaissance options) : IDisposable
{
    /// <summary>Le debut de la raison d'une page sans texte (LecturePdf.LirePage) : seules ces pages sont reconnues.</summary>
    public const string SansTexte = "sans texte";
    /// <summary>La marque d'une page lue par reconnaissance, reprise par la preuve des controles.</summary>
    public const string Marque = "lue par reconnaissance de texte";
    /// <summary>Moins de lettres que cela dans le texte reconnu (tampons retires) : texte trop court, la reconnaissance n'est pas gardee.</summary>
    public const int LettresMin = 20;
    /// <summary>Le plus grand cote d'une page rendue, en pixels : une page geante n'occupe pas des centaines de Mo.</summary>
    private const int PixelsMax = 7000;

    private IntPtr _tesseract;
    private string? _indisponible;

    /// <summary>Les pages soumises a la reconnaissance pendant cette lecture (lues ou non) : c'est elles que compte <see cref="OptionsReconnaissance.PagesMax"/>.</summary>
    private int _pages;

    /// <summary>
    /// Les pages de la piece <paramref name="octets"/>, celles « sans texte » remplacees par leur lecture : texte reconnu et marque, ou la meme
    /// page sans texte avec la raison completee. Les autres pages (texte, limite de pages, page illisible) sont rendues telles quelles.
    /// </summary>
    public List<PagePiece> Completer(byte[] octets, IReadOnlyList<PagePiece> pages, CancellationToken ct)
    {
        var aLire = pages.Where(p => p.Illisible?.StartsWith(SansTexte, StringComparison.Ordinal) == true).ToList();
        if (aLire.Count == 0 || !options.Active) return [.. pages];
        var lues = new Dictionary<int, PagePiece>();
        if (Indisponible() is { } raison)
        {
            foreach (var p in aLire) lues[p.Numero] = Completee(p, $"reconnaissance de texte indisponible : {raison}");
            return Remplacer(pages, lues);
        }
        Pdfium.Document? doc = null;
        string? docRaison = null;
        try
        {
            foreach (var p in aLire)
            {
                ct.ThrowIfCancellationRequested();
                if (_pages >= options.PagesMax)
                {
                    lues[p.Numero] = Completee(p, $"non reconnue : au-delà de la limite de {options.PagesMax} pages reconnues par dépôt ({OptionsReconnaissance.ClePages})");
                    continue;
                }
                _pages++;
                if (doc is null && docRaison is null)
                    (doc, docRaison) = Pdfium.Ouvrir(octets);
                lues[p.Numero] = docRaison is not null ? Completee(p, $"reconnaissance de texte impossible : {docRaison}") : Lire(doc!, p);
            }
        }
        finally { doc?.Dispose(); }
        return Remplacer(pages, lues);
    }

    /// <summary>UNE page : rendue, reconnue, jugee. Jamais d'exception.</summary>
    private PagePiece Lire(Pdfium.Document doc, PagePiece page)
    {
        var (image, rendu) = doc.Rendre(page.Numero - 1, options.Dpi, PixelsMax);
        if (image is null) return Completee(page, $"reconnaissance de texte impossible : {rendu}");

        var (brut, confiance, abandon) = Reconnaitre(image);
        if (abandon is not null) return Completee(page, abandon);
        // Les memes filtres que la couche texte (tampon DocuSign retire, signes sans lettres), puis la qualite propre a une lecture d'image.
        var (texte, lettres, vide) = LecturePdf.Exploitable(brut);
        if (lettres == 0)
            return Completee(page, "la reconnaissance de texte n'y lit aucun texte (page blanche ?)");
        if (lettres < LettresMin)
            return Completee(page, $"reconnaissance de texte de mauvaise qualité : texte trop court ({lettres} lettres, au moins {LettresMin}) « {Court(brut.Trim())} »");
        if (vide is not null)
            return Completee(page, $"reconnaissance de texte de mauvaise qualité : {vide} « {Court(brut.Trim())} »");
        if (confiance < options.ConfianceMin)
            return Completee(page, $"reconnaissance de texte de mauvaise qualité : confiance {confiance} %, au-dessous de {options.ConfianceMin} % ({OptionsReconnaissance.CleConfiance})");
        return new PagePiece(page.Numero, texte, null, $"{Marque} (confiance {confiance} %)");
    }

    /// <summary>Tesseract sur l'image grise : le texte, la confiance moyenne des mots, ou la raison d'un abandon (limite de temps depassee).</summary>
    private (string Texte, int Confiance, string? Abandon) Reconnaitre(Image image)
    {
        var limite = options.DelaiParPage;
        var abandon = $"reconnaissance de texte abandonnée : plus de {Secondes(limite)} sur la page ({OptionsReconnaissance.CleSecondes})";
        var moniteur = Tesseract.TessMonitorCreate();
        var chrono = Stopwatch.StartNew();
        try
        {
            Tesseract.TessBaseAPISetImage(_tesseract, image.Gris, image.Largeur, image.Hauteur, 1, image.Largeur);
            Tesseract.TessBaseAPISetSourceResolution(_tesseract, image.Dpi);
            Tesseract.TessMonitorSetDeadlineMSecs(moniteur, (int)Math.Clamp(limite.TotalMilliseconds, 1, int.MaxValue));
            var code = Tesseract.TessBaseAPIRecognize(_tesseract, moniteur);
            // La limite n'arrete que la lecture des mots : l'analyse de la mise en page, avant, n'est pas interrompue. Une page qui la depasse
            // est abandonnee quand meme, son texte n'est pas garde (elle a coute plus que le reglage ne le permet).
            if (chrono.Elapsed >= limite || code != 0)
                return ("", 0, chrono.Elapsed >= limite ? abandon : $"reconnaissance de texte en échec (Tesseract rend {code})");
            var ptr = Tesseract.TessBaseAPIGetUTF8Text(_tesseract);
            try { return (Marshal.PtrToStringUTF8(ptr) ?? "", Tesseract.TessBaseAPIMeanTextConf(_tesseract), null); }
            finally { if (ptr != IntPtr.Zero) Tesseract.TessDeleteText(ptr); }
        }
        finally
        {
            Tesseract.TessBaseAPIClear(_tesseract);
            Tesseract.TessMonitorDelete(moniteur);
        }
    }

    /// <summary>
    /// Pourquoi la reconnaissance ne peut pas tourner sur ce serveur (bibliotheques natives, modele francais), ou null : le moteur est ouvert.
    /// Verifie une fois par instance ; la langue francaise est exigee (fra.traineddata), sinon les pages restent sans texte avec cette raison.
    /// </summary>
    private string? Indisponible()
    {
        if (_tesseract != IntPtr.Zero || _indisponible is not null) return _indisponible;
        if (Pdfium.Initialisation.Value is { } pdfium) return _indisponible = pdfium;
        var modele = Path.Combine(options.Donnees, OptionsReconnaissance.Langue + ".traineddata");
        if (!File.Exists(modele)) return _indisponible = $"langue française absente ({OptionsReconnaissance.Langue}.traineddata introuvable dans {options.Donnees}, {OptionsReconnaissance.CleDonnees})";
        try
        {
            var api = Tesseract.TessBaseAPICreate();
            if (api == IntPtr.Zero) return _indisponible = "Tesseract n'a pas pu créer son moteur";
            // Init2 : le dossier qui contient les .traineddata, la langue, le moteur LSTM seul (OEM_LSTM_ONLY = 1, celui des modeles tessdata_fast).
            if (Tesseract.TessBaseAPIInit2(api, options.Donnees, OptionsReconnaissance.Langue, 1) != 0)
            {
                Tesseract.TessBaseAPIDelete(api);
                return _indisponible = $"langue française refusée par Tesseract ({modele} illisible ou incompatible)";
            }
            Tesseract.TessBaseAPISetPageSegMode(api, 3);   // PSM_AUTO : decoupage automatique de la page, sans detection d'orientation
            // Les messages de Tesseract (« Detected 167 diacritics »...) iraient sur la sortie d'erreur du serveur : « nul » sous Windows.
            Tesseract.TessBaseAPISetVariable(api, "debug_file", "/dev/null");
            _tesseract = api;
            return null;
        }
        catch (Exception ex) when (ex is DllNotFoundException or BadImageFormatException or EntryPointNotFoundException)
        {
            return _indisponible = $"bibliothèque Tesseract introuvable ou non chargeable dans {OptionsReconnaissance.DossierNatif} ({ex.GetType().Name} : {ex.Message})";
        }
    }

    public void Dispose()
    {
        if (_tesseract == IntPtr.Zero) return;
        Tesseract.TessBaseAPIEnd(_tesseract);
        Tesseract.TessBaseAPIDelete(_tesseract);
        _tesseract = IntPtr.Zero;
    }

    private static PagePiece Completee(PagePiece page, string raison) => page with { Illisible = $"{page.Illisible} ; {raison}" };

    private static List<PagePiece> Remplacer(IReadOnlyList<PagePiece> pages, Dictionary<int, PagePiece> lues)
        => [.. pages.Select(p => lues.TryGetValue(p.Numero, out var l) ? l : p)];

    private static string Court(string s)
    {
        var une = s.Replace('\n', ' ');
        return une.Length <= 40 ? une : une[..40] + "…";
    }

    private static string Secondes(TimeSpan t) => t.TotalSeconds >= 1
        ? $"{t.TotalSeconds.ToString("0.#", CultureInfo.GetCultureInfo("fr-FR"))} s" : $"{t.TotalMilliseconds:0} ms";

    /// <summary>Une page rendue : un octet de gris par pixel, ligne apres ligne.</summary>
    internal sealed record Image(byte[] Gris, int Largeur, int Hauteur, int Dpi);

    // --------------------------------------------------------------------------------------------------------------------------------
    // PDFIUM : le rendu d'une page en image. PDFium n'est pas sur entre fils d'execution : un verrou unique couvre chacun de ses appels.
    // Il sert aussi la detection des signatures (DetecteurSignature.cs, lot 15), qui rend la page aux dimensions de son modele.
    // --------------------------------------------------------------------------------------------------------------------------------

    internal static class Pdfium
    {
        private const string Lib = "pdfium";
        private static readonly Lock Verrou = new();

        /// <summary>FPDF_InitLibrary, une fois par processus ; la raison si la bibliotheque ne se charge pas.</summary>
        public static readonly Lazy<string?> Initialisation = new(() =>
        {
            try
            {
                lock (Verrou) FPDF_InitLibrary();
                return null;
            }
            catch (Exception ex) when (ex is DllNotFoundException or BadImageFormatException or EntryPointNotFoundException)
            {
                return $"bibliothèque PDFium (rendu des pages) introuvable ou non chargeable ({ex.GetType().Name} : {ex.Message})";
            }
        });

        /// <summary>Le document PDFium de la piece (ses octets restent epingles tant qu'il est ouvert), ou la raison de l'echec.</summary>
        public static (Document? Document, string? Raison) Ouvrir(byte[] octets)
        {
            var epingle = GCHandle.Alloc(octets, GCHandleType.Pinned);
            IntPtr doc;
            uint erreur;
            lock (Verrou)
            {
                doc = FPDF_LoadMemDocument64(epingle.AddrOfPinnedObject(), (nuint)octets.Length, null);
                erreur = doc == IntPtr.Zero ? FPDF_GetLastError() : 0;
            }
            if (doc != IntPtr.Zero) return (new Document(doc, epingle), null);
            epingle.Free();
            return (null, $"PDFium n'ouvre pas la pièce ({erreur switch { 2 => "fichier introuvable ou illisible", 3 => "format non reconnu ou corrompu", 4 => "protégée par mot de passe", 5 => "sécurité non prise en charge", _ => $"erreur {erreur}" }})");
        }

        public sealed class Document(IntPtr doc, GCHandle epingle) : IDisposable
        {
            /// <summary>La page <paramref name="index"/> (0 = la premiere) en gris a <paramref name="dpi"/>, son plus grand cote ramene a
            /// <paramref name="pixelsMax"/> ; ou la raison de l'echec.</summary>
            public (Image? Image, string? Raison) Rendre(int index, int dpi, int pixelsMax)
                => Rendre(index, (l, h) =>
                {
                    var echelle = Math.Min(dpi / 72d, pixelsMax / Math.Max(l, h));
                    return (Math.Max(1, (int)Math.Round(l * echelle)), Math.Max(1, (int)Math.Round(h * echelle)), (int)Math.Round(echelle * 72));
                });

            /// <summary>La page <paramref name="index"/> en gris, ETIREE a <paramref name="largeur"/> x <paramref name="hauteur"/> pixels (la
            /// page entiere, sans marge ni respect des proportions : l'entree d'un modele de detection) ; ou la raison de l'echec.</summary>
            public (Image? Image, string? Raison) RendreEtiree(int index, int largeur, int hauteur)
                => Rendre(index, (l, _) => (largeur, hauteur, (int)Math.Round(largeur * 72 / l)));

            /// <summary>Le rendu commun : <paramref name="taille"/> donne, d'apres les dimensions de la page en points, celles de l'image et sa
            /// resolution.</summary>
            private (Image? Image, string? Raison) Rendre(int index, Func<double, double, (int Largeur, int Hauteur, int Dpi)> taille)
            {
                lock (Verrou)
                {
                    var page = FPDF_LoadPage(doc, index);
                    if (page == IntPtr.Zero) return (null, $"PDFium ne charge pas la page {index + 1} (erreur {FPDF_GetLastError()})");
                    try
                    {
                        // Les dimensions tiennent compte de la rotation de la page (/Rotate) : l'image est la page telle qu'on la lit.
                        double l = FPDF_GetPageWidthF(page), h = FPDF_GetPageHeightF(page);
                        if (l <= 0 || h <= 0) return (null, $"page {index + 1} sans dimensions");
                        var (largeur, hauteur, dpiImage) = taille(l, h);
                        var bitmap = FPDFBitmap_Create(largeur, hauteur, 0);
                        if (bitmap == IntPtr.Zero) return (null, $"mémoire insuffisante pour rendre la page {index + 1} ({largeur} × {hauteur} pixels)");
                        try
                        {
                            FPDFBitmap_FillRect(bitmap, 0, 0, largeur, hauteur, 0xFFFFFFFF);
                            // FPDF_ANNOT (0x01) : les annotations (tampons, signatures) sont dessinees ; FPDF_GRAYSCALE (0x08) : rendu en gris.
                            FPDF_RenderPageBitmap(bitmap, page, 0, 0, largeur, hauteur, 0, 0x01 | 0x08);
                            var tampon = FPDFBitmap_GetBuffer(bitmap);
                            var pas = FPDFBitmap_GetStride(bitmap);
                            var ligne = new byte[pas];
                            var gris = new byte[largeur * hauteur];
                            for (var y = 0; y < hauteur; y++)
                            {
                                Marshal.Copy(tampon + y * pas, ligne, 0, pas);
                                // BGRx : rendu en gris, les trois composantes sont egales ; le bleu suffit.
                                for (var x = 0; x < largeur; x++) gris[y * largeur + x] = ligne[x * 4];
                            }
                            return (new Image(gris, largeur, hauteur, dpiImage), null);
                        }
                        finally { FPDFBitmap_Destroy(bitmap); }
                    }
                    finally { FPDF_ClosePage(page); }
                }
            }

            /// <summary>Le nombre de pages.</summary>
            public int Pages { get { lock (Verrou) return FPDF_GetPageCount(doc); } }

            /// <summary>Les dimensions de la page <paramref name="index"/>, en points, dans le sens ou elle se lit.</summary>
            public (double Largeur, double Hauteur) Taille(int index)
                => AvecPage(index, page => ((double)FPDF_GetPageWidthF(page), (double)FPDF_GetPageHeightF(page)));

            /// <summary>Dessine la page <paramref name="index"/> sur le contexte d'une imprimante Windows (Socle/Impression/ImprimanteWindows.cs), avec
            /// ses annotations (FPDF_ANNOT 0x01) et ce que le document montre a l'impression (FPDF_PRINTING 0x800).</summary>
            [System.Runtime.Versioning.SupportedOSPlatform("windows")]
            public void Imprimer(int index, IntPtr dc, int x, int y, int largeur, int hauteur)
                => AvecPage(index, page => { FPDF_RenderPage(dc, page, x, y, largeur, hauteur, 0, 0x01 | 0x800); return true; });

            private T AvecPage<T>(int index, Func<IntPtr, T> lire)
            {
                lock (Verrou)
                {
                    var page = FPDF_LoadPage(doc, index);
                    if (page == IntPtr.Zero) throw new IOException($"PDFium ne charge pas la page {index + 1} (erreur {FPDF_GetLastError()})");
                    try { return lire(page); }
                    finally { FPDF_ClosePage(page); }
                }
            }

            public void Dispose()
            {
                lock (Verrou) FPDF_CloseDocument(doc);
                epingle.Free();
            }
        }

        [DllImport(Lib)] private static extern void FPDF_InitLibrary();
        [DllImport(Lib, CharSet = CharSet.Ansi)] private static extern IntPtr FPDF_LoadMemDocument64(IntPtr data, nuint taille, string? motDePasse);
        [DllImport(Lib)] private static extern uint FPDF_GetLastError();
        [DllImport(Lib)] private static extern void FPDF_CloseDocument(IntPtr document);
        [DllImport(Lib)] private static extern IntPtr FPDF_LoadPage(IntPtr document, int index);
        [DllImport(Lib)] private static extern void FPDF_ClosePage(IntPtr page);
        [DllImport(Lib)] private static extern float FPDF_GetPageWidthF(IntPtr page);
        [DllImport(Lib)] private static extern float FPDF_GetPageHeightF(IntPtr page);
        [DllImport(Lib)] private static extern int FPDF_GetPageCount(IntPtr document);
        [DllImport(Lib)] private static extern void FPDF_RenderPage(IntPtr dc, IntPtr page, int x, int y, int largeur, int hauteur, int rotation, int options);
        [DllImport(Lib)] private static extern IntPtr FPDFBitmap_Create(int largeur, int hauteur, int alpha);
        [DllImport(Lib)] private static extern int FPDFBitmap_FillRect(IntPtr bitmap, int gauche, int haut, int largeur, int hauteur, uint couleur);
        [DllImport(Lib)] private static extern void FPDF_RenderPageBitmap(IntPtr bitmap, IntPtr page, int x, int y, int largeur, int hauteur, int rotation, int options);
        [DllImport(Lib)] private static extern IntPtr FPDFBitmap_GetBuffer(IntPtr bitmap);
        [DllImport(Lib)] private static extern int FPDFBitmap_GetStride(IntPtr bitmap);
        [DllImport(Lib)] private static extern void FPDFBitmap_Destroy(IntPtr bitmap);
    }

    // --------------------------------------------------------------------------------------------------------------------------------
    // TESSERACT : l'API C de Tesseract 5 (capi.h), chargee depuis le dossier « tesseract » a cote du serveur (tesseract50.dll et sa
    // dependance leptonica-1.82.0.dll, copiees par RigV3.Serveur.csproj). Une instance de TessBaseAPI ne sert qu'a un fil a la fois.
    // --------------------------------------------------------------------------------------------------------------------------------

    private static class Tesseract
    {
        private const string Lib = "tesseract50";

        static Tesseract() => NativeLibrary.SetDllImportResolver(typeof(Tesseract).Assembly, (nom, _, _) =>
            nom == Lib && NativeLibrary.TryLoad(Path.Combine(OptionsReconnaissance.DossierNatif, Lib + ".dll"), out var h) ? h : IntPtr.Zero);

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] public static extern IntPtr TessBaseAPICreate();
        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Ansi)]
        public static extern int TessBaseAPIInit2(IntPtr api, string donnees, string langue, int moteur);
        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] public static extern void TessBaseAPISetPageSegMode(IntPtr api, int mode);
        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Ansi)]
        public static extern int TessBaseAPISetVariable(IntPtr api, string nom, string valeur);
        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        public static extern void TessBaseAPISetImage(IntPtr api, byte[] image, int largeur, int hauteur, int octetsParPixel, int octetsParLigne);
        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] public static extern void TessBaseAPISetSourceResolution(IntPtr api, int ppp);
        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] public static extern int TessBaseAPIRecognize(IntPtr api, IntPtr moniteur);
        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] public static extern IntPtr TessBaseAPIGetUTF8Text(IntPtr api);
        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] public static extern int TessBaseAPIMeanTextConf(IntPtr api);
        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] public static extern void TessDeleteText(IntPtr texte);
        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] public static extern void TessBaseAPIClear(IntPtr api);
        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] public static extern void TessBaseAPIEnd(IntPtr api);
        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] public static extern void TessBaseAPIDelete(IntPtr api);
        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] public static extern IntPtr TessMonitorCreate();
        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] public static extern void TessMonitorDelete(IntPtr moniteur);
        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] public static extern void TessMonitorSetDeadlineMSecs(IntPtr moniteur, int millisecondes);
    }
}
