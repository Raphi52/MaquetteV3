using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using RigV3.Serveur.Socle.EcransMain;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;
using UglyToad.PdfPig.Exceptions;

namespace RigV3.Serveur.Socle.AnalyseDepots;

/// <summary>
/// OU SONT LES PIECES d'un flux DEMAT_DCA, et jusqu'ou on les lit : la section « AnalyseDepots:Pieces » de la configuration du serveur
/// (appsettings), ou ses variables d'environnement pour le dev (« AnalyseDepots__Pieces__Racine », « AnalyseDepots__Pieces__Greffes__3801 »).
///
/// Le chemin est celui de RIG v2 (RigTools\TOOLS\RigGreffe.cs) : GetDematDCAPath(id) = _GetRegistry("DCAPath", defaut) + id sur 10 chiffres,
/// ou _GetRegistry (:1685-1700) ajoute le CODE DU GREFFE a la racine, et le defaut (:1712-1735) est le serveur de fichiers du registre
/// (AmiDefaultFromNetWork.ServeurFichier = HKLM\SOFTWARE\WOW6432Node\RIG\COMMON\General\PartageEditionServiceFichier, « \\ged2.intranet.com\ »
/// sur ce poste) suivi de « INTEGRATION_BILANS_DEMAT$\ ». Soit \\ged2.intranet.com\INTEGRATION_BILANS_DEMAT$\9995\0000089220 pour le flux 89220
/// de RIG_DEV (constate le 2026-12-18 : le dossier y est, avec ses 9 pieces). RIG v2 lit d'abord un parametre DCAPath par greffe dans
/// COMMUN_RIG.dbo.RIG_PARAMETRE (type INFRA) : la V3 ne le lit pas, il se reporte dans <see cref="Racine"/> ou <see cref="DossiersGreffes"/>.
/// </summary>
public sealed record OptionsPieces
{
    public const string Section = "AnalyseDepots:Pieces";
    public const string CleRacine = Section + ":Racine", CleGreffes = Section + ":Greffes", ClePages = Section + ":PagesMax", CleTaille = Section + ":TailleMaxMo";
    public const string Partage = "INTEGRATION_BILANS_DEMAT$";
    /// <summary>La cle de registre du serveur de fichiers de RIG v2 (AmiDefaultFromNetWork.cs:59, :67).</summary>
    public const string CleRegistre = @"HKLM\SOFTWARE\WOW6432Node\RIG\COMMON\General\PartageEditionServiceFichier";
    public const int PagesParDefaut = 200, TailleParDefautMo = 50;

    /// <summary>Le dossier qui contient un dossier par greffe (« \\ged2.intranet.com\INTEGRATION_BILANS_DEMAT$ ») ; null : non reglee.</summary>
    public string? Racine { get; init; }
    /// <summary>D'ou vient <see cref="Racine"/>, pour la preuve et la raison d'un « introuvable ».</summary>
    public string OrigineRacine { get; init; } = $"non réglée : ni {CleRacine}, ni la clé de registre {CleRegistre}";
    /// <summary>
    /// Le dossier d'un greffe sous la racine quand il n'est pas son code V3 : « AnalyseDepots:Pieces:Greffes:3801 = 9995 » pour la copie de dev,
    /// dont le greffe 3801 est une copie de RIG_DEV (greffe 9995 sur le partage).
    /// </summary>
    public IReadOnlyDictionary<string, string> DossiersGreffes { get; init; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    /// <summary>Au-dela, les pages d'une piece ne sont pas lues ; la limite est nommee sur la page qui suit la derniere lue.</summary>
    public int PagesMax { get; init; } = PagesParDefaut;
    /// <summary>Au-dela, une piece n'est pas ouverte ; la limite est nommee dans sa raison.</summary>
    public long TailleMaxOctets { get; init; } = TailleParDefautMo * 1024L * 1024L;
    /// <summary>La reconnaissance de texte des pages sans texte (sous-section « Reconnaissance », OcrPages.cs) : active par defaut, locale.</summary>
    public OptionsReconnaissance Reconnaissance { get; init; } = new();

    /// <summary>
    /// Lit la section. Sans <see cref="CleRacine"/>, la racine de RIG v2 : la cle de registre du serveur de fichiers (lue par
    /// <paramref name="registre"/>, celle du poste par defaut) + INTEGRATION_BILANS_DEMAT$. Leve si une limite n'est pas un nombre positif :
    /// le serveur ne demarre pas sur une configuration qui ne lirait rien.
    /// </summary>
    public static OptionsPieces Lire(IConfiguration configuration, Func<string?>? registre = null)
    {
        var s = configuration.GetSection(Section);
        var greffes = s.GetSection("Greffes").GetChildren().Where(c => !string.IsNullOrWhiteSpace(c.Value))
                       .ToDictionary(c => c.Key, c => c.Value!.Trim(), StringComparer.OrdinalIgnoreCase);
        var pages = s.GetValue("PagesMax", PagesParDefaut);
        var mo = s.GetValue("TailleMaxMo", TailleParDefautMo);
        if (pages <= 0) throw new InvalidOperationException($"{ClePages} vaut {pages} : un nombre de pages positif est attendu.");
        if (mo <= 0) throw new InvalidOperationException($"{CleTaille} vaut {mo} : une taille en Mo positive est attendue.");
        var options = new OptionsPieces { DossiersGreffes = greffes, PagesMax = pages, TailleMaxOctets = mo * 1024L * 1024L,
                                          Reconnaissance = OptionsReconnaissance.Lire(configuration) };
        if (s["Racine"] is { } racine && !string.IsNullOrWhiteSpace(racine))
            return options with { Racine = racine.Trim(), OrigineRacine = $"réglage {CleRacine}" };
        var serveur = (registre ?? ServeurDeFichiersRigV2)()?.Trim();
        return string.IsNullOrEmpty(serveur) ? options
             : options with { Racine = Path.Combine(serveur, Partage), OrigineRacine = $"défaut de RIG v2 : {CleRegistre} (« {serveur} ») + {Partage}" };
    }

    /// <summary>Le serveur de fichiers de RIG v2 sur ce poste (« \\ged2.intranet.com\ »), null hors Windows ou sans la cle.</summary>
    public static string? ServeurDeFichiersRigV2()
    {
        if (!OperatingSystem.IsWindows()) return null;
        try
        {
            using var cle = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\RIG\COMMON\General");
            return cle?.GetValue("PartageEditionServiceFichier") as string;
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException) { return null; }
    }

    /// <summary>Le dossier du greffe <paramref name="codeGreffe"/> sous la racine ; null si la racine n'est pas reglee.</summary>
    public string? DossierDuGreffe(string codeGreffe)
        => Racine is null ? null : Path.Combine(Racine, DossiersGreffes.TryGetValue(codeGreffe, out var d) ? d : codeGreffe);

    /// <summary>Le dossier des pieces d'un flux : son identifiant sur 10 chiffres (RigGreffe._GetDematPath, id.ToString("D10")).</summary>
    public static string DossierDuFlux(string dossierGreffe, int idFlux) => Path.Combine(dossierGreffe, idFlux.ToString("D10", CultureInfo.InvariantCulture));

    internal string Limite(long octets) => $"{Taille(octets)}, au-delà de la limite de {Taille(TailleMaxOctets)} ({CleTaille})";

    internal static string Taille(long octets) => octets >= 1024 * 1024 ? $"{(octets / 1048576d).ToString("0.#", CultureInfo.GetCultureInfo("fr-FR"))} Mo"
                                                : octets >= 1024 ? $"{(octets / 1024d).ToString("0.#", CultureInfo.GetCultureInfo("fr-FR"))} Ko" : $"{octets} octets";
}

/// <summary>
/// LA LECTURE DES PIECES d'un flux DEMAT_DCA (ILecteurPieces, lot 2 du plan-d1e0a60a), pour UN greffe : son dossier sur le partage
/// (<see cref="OptionsPieces.DossierDuGreffe"/>) et, s'il est fourni, la lecture des noms de fichiers que v2.DEMAT_DCA declare
/// (<see cref="FichiersDeclaresAsync"/>) pour le classement.
///
///   - TOUTES les pieces du dossier du flux, sous-dossiers compris (RIG v2 cherchait en profondeur mais ne gardait que « PJ*.pdf »,
///     CommunicationIA.cs:234 : il perdait les « NEW-PJ_... », les « 1-Bilan Complet.pdf » et les « PieceJointe1.pdf »). Seuls les fichiers
///     systeme (Thumbs.db, desktop.ini, ~$...) ne sont pas des pieces.
///   - Le texte PAGE PAR PAGE (PdfPig, ContentOrderTextExtractor : l'ordre de lecture, une ligne par ligne du document). Une page sans texte
///     (scan, ou seulement le tampon « Docusign Envelope ID » des pieces scannees puis signees) est « sans texte (scan ?) » ; une page dont le
///     texte n'est que des signes sans lettres (police sans table de correspondance) est « sans texte exploitable ».
///   - Les pages SANS TEXTE sont lues par RECONNAISSANCE DE TEXTE (OcrPages.cs, Tesseract en local, sous-section « Reconnaissance » des
///     reglages) : une page reconnue porte son texte et la marque « lue par reconnaissance de texte (confiance N %) » ; une reconnaissance
///     de mauvaise qualite, trop longue ou impossible laisse la page sans texte, la raison completee. Le classement, les regles et la garde
///     des citations lisent ce texte comme celui d'une couche texte.
///   - Une piece qui ne s'ouvre pas est « illisible » avec la raison (PDF corrompu, protege par mot de passe, pas un PDF) ; au-dela de
///     <see cref="OptionsPieces.TailleMaxOctets"/>, elle n'est pas ouverte ; au-dela de <see cref="OptionsPieces.PagesMax"/> pages, la lecture
///     s'arrete et la page qui suit la derniere lue nomme la limite et les pages non lues. Jamais d'exception (sauf l'annulation demandee).
///   - Le classement de chaque piece (ClassementPieces.Classer).
///   - Rien ne quitte le serveur : les pieces sont lues sur le partage, en local.
/// </summary>
public sealed partial class LecturePdf(string? dossierGreffe, OptionsPieces options,
                               Func<int, CancellationToken, Task<IReadOnlyList<FichierDeclare>>>? declares = null) : ILecteurPieces
{
    /// <summary>Le lecteur du greffe <paramref name="codeGreffe"/>, avec les noms declares lus dans sa base.</summary>
    public static LecturePdf PourGreffe(OptionsPieces options, string codeGreffe, Func<CancellationToken, Task<SqlConnection>>? baseGreffe = null)
        => new(options.DossierDuGreffe(codeGreffe), options, baseGreffe is null ? null : async (id, ct) =>
        {
            await using var cn = await baseGreffe(ct);
            return await FichiersDeclaresAsync(cn, id, ct);
        });

    private static readonly HashSet<string> FichiersSysteme = new(StringComparer.OrdinalIgnoreCase) { "Thumbs.db", "desktop.ini", ".DS_Store" };

    /// <summary>Les pieces du dossier d'un flux, sous-dossiers compris, sans les fichiers systeme, dans l'ordre de leur nom. La meme liste
    /// sert l'empreinte des pieces d'une analyse (StockageAnalyses.EtatDesPieces) : un Thumbs.db pose par l'explorateur ne la perime pas.
    /// Leve les erreurs d'entree-sortie du dossier.</summary>
    internal static List<string> PiecesDuDossier(string dossier)
        => [.. Directory.EnumerateFiles(dossier, "*", SearchOption.AllDirectories)
                        .Where(f => !FichiersSysteme.Contains(Path.GetFileName(f)) && !Path.GetFileName(f).StartsWith("~$", StringComparison.Ordinal))
                        .Order(StringComparer.OrdinalIgnoreCase)];

    public async Task<PiecesDuFlux> LireAsync(int idFlux, CancellationToken ct)
    {
        if (dossierGreffe is null) return PiecesDuFlux.Introuvable("", $"racine des pièces {options.OrigineRacine}");
        string dossier;
        List<string> fichiers;
        try
        {
            dossier = OptionsPieces.DossierDuFlux(dossierGreffe, idFlux);
            if (!Directory.Exists(dossier))
                return PiecesDuFlux.Introuvable(dossier, Directory.Exists(dossierGreffe)
                    ? "dossier absent"
                    : $"dossier du greffe absent ou partage injoignable ({dossierGreffe}, racine : {options.OrigineRacine})");
            fichiers = PiecesDuDossier(dossier);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or System.Security.SecurityException)
        {
            return PiecesDuFlux.Introuvable(dossierGreffe, $"dossier illisible : {ex.Message}");
        }
        if (fichiers.Count == 0) return PiecesDuFlux.Introuvable(dossier, "dossier vide : aucune pièce");

        IReadOnlyList<FichierDeclare> noms = [];
        if (declares is not null)
        {
            try { noms = await declares(idFlux, ct); }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                JournalAnalyse.Journal?.LogError(ex, "Analyse DCA, flux {Flux} : noms des fichiers déclarés illisibles", idFlux);
                return PiecesDuFlux.Introuvable(dossier, $"noms des fichiers déclarés illisibles (v2.DEMAT_DCA.DMTDCA_NOM_FICHIER*) : {ex.Message}");
            }
        }

        // Une reconnaissance par depot : sa limite de pages vaut pour toutes les pieces du flux ; son moteur s'ouvre a la premiere page scannee.
        using var ocr = options.Reconnaissance.Active ? new OcrPages(options.Reconnaissance) : null;
        var pieces = new List<PieceFlux>(fichiers.Count);
        foreach (var f in fichiers)
        {
            ct.ThrowIfCancellationRequested();
            var relatif = Path.GetRelativePath(dossier, f);
            pieces.Add(await Task.Run(() => LirePiece(f, relatif, options, noms, ct, ocr), ct));
        }
        return new PiecesDuFlux(dossier, pieces);
    }

    /// <summary>
    /// UNE piece : ouverte, lue page par page dans les limites, ses pages sans texte reconnues par <paramref name="ocr"/> s'il est fourni, puis
    /// classee. Jamais d'exception hors annulation : tout echec est la raison <see cref="PieceFlux.Illisible"/>. <paramref name="nom"/> : son nom
    /// dans le dossier du flux (chemin relatif s'il est dans un sous-dossier).
    /// </summary>
    public static PieceFlux LirePiece(string chemin, string nom, OptionsPieces options, IReadOnlyList<FichierDeclare> declares, CancellationToken ct,
                                      OcrPages? ocr = null)
    {
        byte[] octets;
        try
        {
            var taille = new FileInfo(chemin).Length;
            if (taille > options.TailleMaxOctets) return Illisible(nom, $"non lue : {options.Limite(taille)}");
            if (taille == 0) return Illisible(nom, "illisible : fichier vide (0 octet)");
            octets = File.ReadAllBytes(chemin);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return Illisible(nom, $"illisible : fichier inaccessible ({ex.Message})");
        }

        if (!EnTetePdf(octets))
        {
            var ext = Path.GetExtension(nom);
            return Illisible(nom, ext.Equals(".pdf", StringComparison.OrdinalIgnoreCase)
                ? $"illisible : PDF corrompu (en-tête %PDF absent, début « {Debut(octets)} »)"
                : $"illisible : pas un PDF (extension « {(ext.Length == 0 ? "aucune" : ext)} », début « {Debut(octets)} »)");
        }

        var pages = new List<PagePiece>();
        try
        {
            using var doc = PdfDocument.Open(octets);
            var total = doc.NumberOfPages;
            if (total <= 0) return Illisible(nom, "illisible : PDF sans aucune page");
            var lues = Math.Min(total, options.PagesMax);
            for (var i = 1; i <= lues; i++)
            {
                ct.ThrowIfCancellationRequested();
                pages.Add(LirePage(doc, i));
            }
            if (total > lues)
                pages.Add(new PagePiece(lues + 1, "", $"pages {lues + 1} à {total} non lues : au-delà de la limite de {options.PagesMax} pages ({OptionsPieces.ClePages})"));
        }
        catch (OperationCanceledException) { throw; }
        catch (PdfDocumentEncryptedException ex) { return Illisible(nom, $"illisible : PDF protégé par mot de passe ({ex.Message})"); }
        catch (Exception ex)
        {
            JournalAnalyse.Journal?.LogWarning(ex, "Analyse DCA : PDF « {Fichier} » illisible (corrompu)", nom);
            return Illisible(nom, $"illisible : PDF corrompu ({ex.GetType().Name} : {ex.Message})");
        }

        if (ocr is not null) pages = ocr.Completer(octets, pages, ct);
        return new PieceFlux(nom, pages, ClassementPieces.Classer(nom, pages, declares));
    }

    /// <summary>Le texte d'une page, une ligne par ligne du document ; « sans texte » si elle n'en a pas d'exploitable.</summary>
    private static PagePiece LirePage(PdfDocument doc, int numero)
    {
        string brut;
        try { brut = ContentOrderTextExtractor.GetText(doc.GetPage(numero)); }
        catch (Exception ex)
        {
            JournalAnalyse.Journal?.LogWarning(ex, "Analyse DCA : page {Page} illisible", numero);
            return new PagePiece(numero, "", $"page illisible ({ex.GetType().Name} : {ex.Message})");
        }
        var (texte, _, sansTexte) = Exploitable(brut);
        return new PagePiece(numero, texte, sansTexte);
    }

    /// <summary>
    /// Ce que l'analyse garde du texte d'une page (couche texte, ou texte reconnu par OcrPages) : ses lignes non vides, les lettres qui disent
    /// quelque chose (tampons retires), et la raison si rien n'est exploitable -- « sans texte (scan ?) » (moins de <see cref="LettresMin"/>
    /// lettres, avec le tampon s'il est seul), « sans texte exploitable » (des signes sans lettres). Texte vide quand la raison est posee.
    /// </summary>
    internal static (string Texte, int Lettres, string? SansTexte) Exploitable(string brut)
    {
        var lignes = brut.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n').Select(l => l.TrimEnd()).Where(l => l.Trim().Length > 0).ToList();
        var texte = string.Join("\n", lignes);

        // Les lignes qui ne disent rien du document : le tampon d'enveloppe des pieces signees par DocuSign, pose sur chaque page meme scannee.
        var utiles = lignes.Where(l => !Tampon(l)).ToList();
        var lettres = utiles.Sum(l => l.Count(char.IsLetter));
        if (lettres < LettresMin)
        {
            var tampon = lignes.FirstOrDefault(Tampon);
            return ("", lettres, tampon is null ? "sans texte (scan ?)" : $"sans texte (scan ?) : seul le tampon « {tampon.Trim()} »");
        }
        // Une police sans table de correspondance donne des signes sans lettres (« !"#$#%##& ») : le texte est la, il ne dit rien.
        var visibles = utiles.Sum(l => l.Count(c => !char.IsWhiteSpace(c) && c is not ('.' or '_' or '-')));
        if (visibles >= 20 && utiles.Sum(l => l.Count(char.IsLetterOrDigit)) < visibles / 2)
            return ("", lettres, "sans texte exploitable : des signes sans lettres (police sans table de correspondance, scan ?)");
        return (texte, lettres, null);
    }

    /// <summary>Moins de lettres que cela (tampons retires) : la page n'a pas de texte, c'est une image.</summary>
    private const int LettresMin = 10;

    /// <summary>Le tampon DocuSign, tel que la couche texte le porte ou que la reconnaissance le lit (« DocuSign Envelope 1D: ... »).</summary>
    private static bool Tampon(string ligne) => TamponDocusign().IsMatch(ligne);

    [GeneratedRegex(@"^\W*docu\s*sign\s+envelope\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex TamponDocusign();

    /// <summary>« %PDF- » dans les 1 024 premiers octets (ISO 32000-1, 7.5.2 et la tolerance des lecteurs).</summary>
    private static bool EnTetePdf(byte[] octets)
    {
        var n = Math.Min(octets.Length, 1024) - 5;
        for (var i = 0; i <= n; i++)
            if (octets[i] == '%' && octets[i + 1] == 'P' && octets[i + 2] == 'D' && octets[i + 3] == 'F' && octets[i + 4] == '-') return true;
        return false;
    }

    private static string Debut(byte[] octets)
    {
        var s = Encoding.Latin1.GetString(octets, 0, Math.Min(octets.Length, 16));
        return new string([.. s.Select(c => char.IsControl(c) ? '·' : c)]);
    }

    private static PieceFlux Illisible(string nom, string raison) => new(nom, [], [], raison);

    // --------------------------------------------------------------------------------------------------------------------------------
    // LES NOMS DECLARES (v2.DEMAT_DCA), EN LECTURE SEULE
    // --------------------------------------------------------------------------------------------------------------------------------

    /// <summary>La seule requete de la lecture des pieces : les noms de fichiers que la ligne du flux declare (LectureV2 l'exige en lecture).</summary>
    public static string RequeteFichiersDeclares { get; } =
        $"SELECT {string.Join(", ", FluxDca.ColonnesFichiers.Select(c => "m." + c))} FROM v2.DEMAT_DCA AS m WHERE m.DMTDCA_ID_DMTDCA = @flux";

    /// <summary>Les fichiers que la ligne v2.DEMAT_DCA du flux declare, colonne par colonne (comme FluxDca.Fichiers) ; vide si le flux est absent.</summary>
    public static async Task<IReadOnlyList<FichierDeclare>> FichiersDeclaresAsync(SqlConnection baseGreffe, int idFlux, CancellationToken ct)
    {
        var f = (await Rangee.ToutesAsync(baseGreffe, RequeteFichiersDeclares, ct, new SqlParameter("@flux", idFlux))).FirstOrDefault();
        return f is null ? [] : [.. FluxDca.ColonnesFichiers.Where(c => f.T(c).Length > 0).Select(c => new FichierDeclare(c, f.T(c)))];
    }
}
