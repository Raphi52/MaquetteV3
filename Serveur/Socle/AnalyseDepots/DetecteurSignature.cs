using System.Collections.Concurrent;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Microsoft.ML.OnnxRuntime;

namespace RigV3.Serveur.Socle.AnalyseDepots;

/// <summary>
/// LES REGLAGES DE LA DETECTION DES SIGNATURES (section « AnalyseDepots:Signature », lot 15 du plan-d1e0a60a). Section ABSENTE (ou
/// Active = false) : le detecteur est eteint, rien ne change -- presence_signature et signature_declaration_confidentialite restent a la
/// lecture IA (porte fermee par defaut : « Je ne sais pas »). Presente : le detecteur est SEUL juge de ces deux controles (MoteurAnalyse),
/// la lecture IA n'est plus interrogee pour eux. Reglages : « Modele » (le fichier .onnx ; par defaut celui livre a cote du
/// serveur) et « Seuil » (la confiance au-dessus de laquelle une signature est retenue ; par defaut le seuil calibre, jamais au-dessous).
/// Exemple : "AnalyseDepots": { "Signature": { "Active": true } }.
/// </summary>
public sealed record OptionsSignature
{
    public const string Section = "AnalyseDepots:Signature";
    public const string CleActive = Section + ":Active", CleModele = Section + ":Modele", CleSeuil = Section + ":Seuil";

    /// <summary>Le modele livre (Socle\AnalyseDepots\signature\, copie dans le dossier « signature » de la sortie) : Conditional-DETR
    /// ResNet-50 de tech4humans, poids sous licence Apache-2.0, exporte en ONNX et quantifie en int8 -- provenance et licence : NOTICE.md.
    /// Sa taille et son empreinte sont verifiees avant tout usage : le seuil n'est calibre que pour CE fichier.</summary>
    public const string FichierModele = "signature-detr-int8.onnx";
    public const long TailleModele = 51_297_153;
    public const string EmpreinteModele = "ed7359d0eae5cdfa9d14ac5aa9af29b2ca86762dc6d4d0a6310459dc3af94583";

    /// <summary>
    /// LE SEUIL CALIBRE (tests/AnalyseDcaSignatureCheck, mode --calibrer, mesure du 2026-12-18 sur les depots du banc de fiabilite, RIG_DEV
    /// et le partage du greffe 9995) : le plus petit seuil, au centieme, qui ne retient AUCUNE detection sur les pages de bilan et de compte
    /// de resultat. Mesure : 831 pages de 126 depots (830 a une premiere mesure du meme jour), plus haute confiance 0,895 -> 0,90. Au seuil 0,90, la signature est trouvee sur la page
    /// de cloture du proces-verbal de 3 des 122 depots valides (2,5 %), trois vraies signatures. Le seuil est PRUDENT : les plus hautes
    /// confiances sur ces pages sont de VRAIES signatures (copies « certifiées conformes » signées, vues une a une), pas des fausses
    /// detections. Compte rendu : docs/analyse-dca/signature-calibrage.md.
    /// </summary>
    public const double SeuilCalibre = 0.90;

    public string Modele { get; init; } = Path.Combine(DossierNatif, FichierModele);
    public double Seuil { get; init; } = SeuilCalibre;

    /// <summary>Le dossier du modele livre, a cote du serveur (et de chaque banc qui le reference).</summary>
    public static string DossierNatif => Path.Combine(AppContext.BaseDirectory, "signature");

    /// <summary>Lit la section ; null = detecteur eteint. Leve sur un seuil hors de [seuil calibre ; 1[ : au-dessous, une fausse detection
    /// mesuree sur une page de bilan rendrait « Conforme » -- le serveur ne demarre pas ainsi.</summary>
    public static OptionsSignature? Lire(IConfiguration configuration)
    {
        var s = configuration.GetSection(Section);
        if (!s.Exists() || !s.GetValue("Active", true)) return null;
        var seuil = s.GetValue("Seuil", SeuilCalibre);
        if (double.IsNaN(seuil) || seuil < SeuilCalibre || seuil >= 1)
            throw new InvalidOperationException($"{CleSeuil} vaut {seuil.ToString(CultureInfo.InvariantCulture)} : une confiance d'au moins "
                + $"{SeuilCalibre.ToString(CultureInfo.InvariantCulture)} (le seuil calibré sans fausse détection) et de moins de 1 est attendue.");
        return new OptionsSignature
        {
            Modele = s["Modele"] is { } m && !string.IsNullOrWhiteSpace(m) ? m.Trim() : Path.Combine(DossierNatif, FichierModele),
            Seuil = seuil,
        };
    }
}

/// <summary>Une signature detectee : sa page, son cadre en FRACTIONS de la page (0 a 1, depuis le coin haut gauche) et la confiance du modele.</summary>
public sealed record CadreSignature(int Page, double Gauche, double Haut, double Largeur, double Hauteur, double Confiance)
{
    /// <summary>« cadre de 62 à 77 % de la largeur, de 53 à 57 % de la hauteur » : ou regarder sur la page.</summary>
    public string Cadre => $"cadre de {Pc(Gauche)} à {Pc(Gauche + Largeur)} % de la largeur, de {Pc(Haut)} à {Pc(Haut + Hauteur)} % de la hauteur";

    private static string Pc(double f) => Math.Round(Math.Clamp(f, 0, 1) * 100).ToString(CultureInfo.InvariantCulture);
}

/// <summary>Une page examinee : la meilleure confiance rendue par le modele, ses cadres les plus probables ; <see cref="Raison"/> non nulle =
/// la page n'a pas pu etre examinee (modele indisponible, rendu impossible), ses cadres sont alors vides.</summary>
public sealed record PageExaminee(int Page, double Meilleure, IReadOnlyList<CadreSignature> Cadres, string? Raison = null);

/// <summary>
/// LA DETECTION DES SIGNATURES MANUSCRITES sur les pages d'une piece (lot 15 du plan-d1e0a60a) : une signature est une IMAGE, absente du
/// texte d'un PDF -- ni le classement, ni la lecture IA par questions ne peuvent la voir. TOUT EST LOCAL : la page est rendue par PDFium
/// (OcrPages.Pdfium, celui de la reconnaissance de texte), etiree a 640 x 640, et lue par le modele de detection sur le processeur (ONNX
/// Runtime, MIT). Aucune piece ne quitte le serveur.
///
/// Le modele est ouvert une fois par processus (une session ONNX Runtime par fichier, partagee : son Run est sur entre fils d'execution), apres
/// verification de sa taille et de son empreinte SHA-256. Jamais d'exception hors annulation : un modele absent, altere ou non chargeable, une
/// page qui ne se rend pas laissent la page « non examinee » avec la raison -- le controle reste « Je ne sais pas ».
/// </summary>
public sealed class DetecteurSignature(OptionsSignature options)
{
    /// <summary>Le cote de l'image d'entree du modele (ConditionalDetrImageProcessor : 640 x 640, la page entiere etiree).</summary>
    public const int Cote = 640;
    /// <summary>Au-dessous de cette confiance, un cadre n'est pas rendu (il reste compte dans <see cref="PageExaminee.Meilleure"/>).</summary>
    public const double ConfianceMinCadre = 0.05;
    private const int CadresMax = 5;

    private static readonly float[] Moyenne = [0.485f, 0.456f, 0.406f], EcartType = [0.229f, 0.224f, 0.225f];
    private static readonly ConcurrentDictionary<string, Lazy<(InferenceSession? Session, string? Raison)>> Sessions = new(StringComparer.OrdinalIgnoreCase);

    public OptionsSignature Options => options;

    /// <summary>Pourquoi le detecteur ne peut pas tourner (modele absent, altere, ONNX Runtime ou PDFium non chargeable), ou null.</summary>
    public string? Indisponible() => Session().Raison;

    private (InferenceSession? Session, string? Raison) Session()
    {
        string chemin;
        try { chemin = Path.GetFullPath(options.Modele); }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return (null, $"chemin du modèle invalide « {options.Modele} » ({OptionsSignature.CleModele}) : {ex.Message}");
        }
        return Sessions.GetOrAdd(chemin, c => new Lazy<(InferenceSession?, string?)>(() => Ouvrir(c))).Value;
    }

    private static (InferenceSession? Session, string? Raison) Ouvrir(string chemin)
    {
        if (OcrPages.Pdfium.Initialisation.Value is { } pdfium) return (null, pdfium);
        try
        {
            if (!File.Exists(chemin)) return (null, $"modèle de détection introuvable ({chemin}, {OptionsSignature.CleModele})");
            var octets = File.ReadAllBytes(chemin);
            if (octets.Length != OptionsSignature.TailleModele)
                return (null, $"modèle de détection altéré ({chemin}) : {octets.Length} octets, {OptionsSignature.TailleModele} attendus");
            var empreinte = Convert.ToHexStringLower(SHA256.HashData(octets));
            if (empreinte != OptionsSignature.EmpreinteModele)
                return (null, $"modèle de détection altéré ({chemin}) : empreinte SHA-256 {empreinte}, {OptionsSignature.EmpreinteModele} attendue");
            var reglages = new Microsoft.ML.OnnxRuntime.SessionOptions { GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL, LogSeverityLevel = OrtLoggingLevel.ORT_LOGGING_LEVEL_ERROR };
            return (new InferenceSession(octets, reglages), null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or OnnxRuntimeException or DllNotFoundException
                                       or BadImageFormatException or EntryPointNotFoundException or TypeInitializationException)
        {
            return (null, $"modèle de détection non chargeable ({ex.GetType().Name} : {ex.Message})");
        }
    }

    /// <summary>Les pages <paramref name="pages"/> (1 = la premiere) de la piece <paramref name="pdf"/>, examinees une a une.</summary>
    public IReadOnlyList<PageExaminee> Examiner(byte[] pdf, IReadOnlyList<int> pages, CancellationToken ct)
    {
        var (session, raison) = Session();
        if (session is null) return [.. pages.Select(p => new PageExaminee(p, 0, [], $"détection de signature indisponible : {raison}"))];
        var (doc, docRaison) = OcrPages.Pdfium.Ouvrir(pdf);
        if (doc is null) return [.. pages.Select(p => new PageExaminee(p, 0, [], $"page non rendue : {docRaison}"))];
        using (doc)
        {
            var examinees = new List<PageExaminee>(pages.Count);
            foreach (var p in pages)
            {
                ct.ThrowIfCancellationRequested();
                var (image, rendu) = doc.RendreEtiree(p - 1, Cote, Cote);
                examinees.Add(image is null ? new PageExaminee(p, 0, [], $"page non rendue : {rendu}") : Inferer(session, image, p));
            }
            return examinees;
        }
    }

    /// <summary>Le modele sur UNE image 640 x 640 en gris : chaque canal recoit le gris, normalise comme a l'entrainement.</summary>
    private static PageExaminee Inferer(InferenceSession session, OcrPages.Image image, int page)
    {
        const int plan = Cote * Cote;
        var donnees = new float[3 * plan];
        for (var i = 0; i < plan; i++)
        {
            var g = image.Gris[i] / 255f;
            for (var c = 0; c < 3; c++) donnees[c * plan + i] = (g - Moyenne[c]) / EcartType[c];
        }
        try
        {
            using var entree = OrtValue.CreateTensorValueFromMemory(donnees, [1, 3, Cote, Cote]);
            using var execution = new RunOptions();
            using var sorties = session.Run(execution, ["pixel_values"], [entree], ["scores", "boxes"]);
            var scores = sorties[0].GetTensorDataAsSpan<float>();
            var cadres = sorties[1].GetTensorDataAsSpan<float>();
            var meilleure = 0d;
            var retenus = new List<CadreSignature>();
            for (var k = 0; k < scores.Length; k++)
            {
                meilleure = Math.Max(meilleure, scores[k]);
                if (scores[k] < ConfianceMinCadre) continue;
                // Le cadre rendu : centre x, centre y, largeur, hauteur, en fraction de l'image -- donc de la page, etiree.
                double cx = cadres[4 * k], cy = cadres[4 * k + 1], l = cadres[4 * k + 2], h = cadres[4 * k + 3];
                retenus.Add(new CadreSignature(page, Math.Max(0, cx - l / 2), Math.Max(0, cy - h / 2), l, h, scores[k]));
            }
            return new PageExaminee(page, meilleure, [.. retenus.OrderByDescending(c => c.Confiance).Take(CadresMax)]);
        }
        catch (OnnxRuntimeException ex)
        {
            JournalAnalyse.Journal?.LogWarning(ex, "Analyse DCA : détection de signature en échec, page {Page}", page);
            return new PageExaminee(page, 0, [], $"détection de signature en échec ({ex.Message})");
        }
    }
}

/// <summary>
/// LA SIGNATURE D'UNE PIECE TRANCHEE PAR LE DETECTEUR (lot 15 du plan-d1e0a60a), pour presence_signature (le proces-verbal) et
/// signature_declaration_confidentialite. Regle du COTE SUR : « Conforme » SEULEMENT si une signature est detectee au-dessus du seuil SUR UNE
/// PAGE QUI PORTE LA FORMULE DE CLOTURE de la piece -- une ligne « Fait à … le … », une ligne qui n'est que la qualite du signataire (« Le
/// Président », « La Gérante », « par le PRÉSIDENT »), ou une ligne courte qui porte le nom d'un dirigeant inscrit. Preuve : piece, page,
/// cadre de la signature, confiance, et la ligne de cloture (la phrase voisine). Tout le reste -- piece absente ou illisible, aucune page de
/// cloture, page sans texte, rien detecte, confiance sous le seuil, modele indisponible -- rend la RAISON d'un « Je ne sais pas » : jamais
/// « Non conforme » sur une absence de detection (une signature peut etre trop petite, pale, ou hors du cadre appris).
///
/// Les pages examinees sont celles de la piece reconnue pour la nature du controle, a partir de son premier reperage et jusqu'a la premiere
/// page reconnue SUREMENT comme une autre nature (un fichier assemble « 1-Bilan Complet.pdf » porte aussi le bilan et son attestation signee) ;
/// une piece retiree par une regularisation (REMOVED-) ne compte pas.
/// </summary>
public static partial class SignatureDca
{
    /// <summary>Vrai pour les controles que le detecteur peut trancher.</summary>
    public static bool Tranche(string idControle) => idControle is QuestionsDca.PresenceSignature or QuestionsDca.SignatureDeclaration;

    /// <summary>Le jugement : une preuve (Conforme) et sa raison, ou la seule raison d'un « je ne sais pas ».</summary>
    public sealed record Decision(Preuve? Preuve, string Raison)
    {
        public bool Conforme => Preuve is not null;
    }

    public static Decision Trancher(DetecteurSignature detecteur, ControleIa controle, DossierDca dossier, PiecesDuFlux? lues, string raisonPieces,
                                    CancellationToken ct)
    {
        if (lues is null) return new(null, raisonPieces);
        var quoi = controle.Id == QuestionsDca.PresenceSignature ? "le procès-verbal" : "la déclaration de confidentialité";
        var candidates = lues.Pieces
            .Where(p => p.Illisible is null && p.Reperages.Any(r => r.Nature == controle.Piece) && ClassementPieces.AnnonceDuNom(p.Fichier, [])?.Retiree != true)
            .OrderBy(p => p.Reperages.Any(r => r.Nature == controle.Piece && r.Sur) ? 0 : 1)
            .ToList();
        if (candidates.Count == 0)
        {
            var illisibles = lues.Pieces.SelectMany(p => p.PagesIllisibles()).ToList();
            return new(null, illisibles.Count > 0 && lues.Pieces.All(p => p.Illisible is not null || !p.Reperages.Any(r => r.Nature == controle.Piece))
                ? $"aucune pièce lisible reconnue comme {quoi} ({string.Join(" ; ", illisibles.Take(3))})"
                : $"aucune pièce du flux n'est reconnue comme {quoi}");
        }

        var raisons = new List<string>();
        foreach (var piece in candidates)
        {
            var section = PagesDeLaNature(piece, controle.Piece);
            var clotures = section.Where(p => !p.SansTexte).Select(p => (Page: p, Ligne: LigneDeCloture(p.Texte, dossier))).Where(x => x.Ligne is not null).ToList();
            if (clotures.Count == 0)
            {
                var sansTexte = section.Where(p => p.SansTexte).Select(p => p.Numero).ToList();
                raisons.Add($"« {piece.Fichier} » : aucune page ne porte de formule de clôture (« Fait à … le … », « Le Président », « Le Gérant », nom d'un dirigeant inscrit)"
                            + (sansTexte.Count > 0 ? $" ; page(s) sans texte, non lues : {string.Join(", ", sansTexte)}" : ""));
                continue;
            }
            byte[] octets;
            try { octets = File.ReadAllBytes(Path.Combine(lues.Emplacement, piece.Fichier)); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or System.Security.SecurityException)
            {
                raisons.Add($"« {piece.Fichier} » : pièce non relue pour la détection ({ex.Message})");
                continue;
            }
            var examinees = detecteur.Examiner(octets, [.. clotures.Select(c => c.Page.Numero)], ct);
            var seuil = detecteur.Options.Seuil;
            if (examinees.SelectMany(e => e.Cadres).Where(c => c.Confiance >= seuil).MaxBy(c => c.Confiance) is { } signature)
            {
                var (page, ligne) = clotures.First(c => c.Page.Numero == signature.Page);
                var confiance = Pourcent(signature.Confiance);
                var lecture = $"signature détectée sur l'image de la page par le modèle local ({confiance} %, seuil {Pourcent(seuil)} %, {signature.Cadre})";
                var source = new Source(Piece: piece.Fichier, Page: page.Numero, Phrase: ligne!,
                                        Lecture: page.Reconnaissance is { } r ? $"{r} ; {lecture}" : lecture);
                var attendu = controle.Id == QuestionsDca.PresenceSignature ? QuestionsDca.LoiProcesVerbal : ReglesDca.AttenduDeclaration(dossier).Source;
                return new(new Preuve($"signature manuscrite détectée (confiance {confiance} %), page {page.Numero}, {signature.Cadre}", source,
                                      $"{quoi} signé(e) sur sa page de clôture", attendu),
                           $"{quoi} : signature détectée (confiance {confiance} %, seuil {Pourcent(seuil)} %) page {page.Numero}, qui porte « {ligne} »");
            }
            foreach (var e in examinees)
                raisons.Add(e.Raison is { } r
                    ? $"« {piece.Fichier} », page {e.Page} : {r}"
                    : $"« {piece.Fichier} », page {e.Page} (formule de clôture) : aucune signature au-dessus du seuil de {Pourcent(seuil)} % (meilleure confiance {Pourcent(e.Meilleure)} %)");
        }
        return new(null, $"signature non détectée : {string.Join(" ; ", raisons)}");
    }

    /// <summary>Les pages de <paramref name="piece"/> qui relevent de <paramref name="nature"/> : de son premier reperage jusqu'a la premiere page
    /// suivante reconnue SUREMENT comme une autre nature (et pas comme celle-ci).</summary>
    public static IReadOnlyList<PagePiece> PagesDeLaNature(PieceFlux piece, NaturePiece nature)
    {
        var siennes = piece.Reperages.Where(r => r.Nature == nature).Select(r => r.Page).ToHashSet();
        if (siennes.Count == 0) return [];
        var debut = siennes.Min();
        var fin = piece.Reperages.Where(r => r.Sur && r.Nature != nature && r.Nature != NaturePiece.Autre && r.Page > debut && !siennes.Contains(r.Page))
                                 .Select(r => r.Page).DefaultIfEmpty(int.MaxValue).Min();
        return [.. piece.Pages.Where(p => p.Numero >= debut && p.Numero < fin)];
    }

    /// <summary>
    /// La ligne de cloture de la page (telle quelle, coupee a 200 caracteres), ou null : « Fait à … » suivi de « le » ou « en date du » sur la
    /// meme ligne ou la suivante ; une ligne qui n'est que la qualite du signataire (« Le Président », « La Gérante de la société », « par le
    /// PRÉSIDENT ») ; une ligne qui porte tous les mots du nom d'un dirigeant inscrit (deux mots au moins) et au plus trois autres mots
    /// (civilite, qualite) -- une phrase du corps du proces-verbal (« Monsieur Jean DUPONT préside la séance ») n'est pas une cloture.
    /// </summary>
    public static string? LigneDeCloture(string texte, DossierDca dossier)
    {
        var lignes = texte.Split('\n');
        var noms = dossier.Dirigeants.Select(d => ReglesDca.NomCompare(d.Nom).Split(' ', StringSplitOptions.RemoveEmptyEntries).Distinct().ToList())
                                     .Where(n => n.Count >= 2).ToList();
        for (var i = 0; i < lignes.Length; i++)
        {
            var ligne = lignes[i].Trim();
            if (ligne.Length == 0) continue;
            var n = ClassementPieces.Normaliser(ligne);
            var suite = i + 1 < lignes.Length ? ClassementPieces.Normaliser(lignes[i + 1]) : "";
            if (FaitA().IsMatch(n) && (DateDeCloture().IsMatch(n) || DateEnTete().IsMatch(suite))) return Phrase(ligne);
            if (Qualite().IsMatch(n)) return Phrase(ligne);
            if (noms.Count > 0 && ligne.Length <= 120)
            {
                var mots = ReglesDca.NomCompare(ligne).Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (noms.Any(nom => nom.All(mots.Contains) && mots.Count(m => !nom.Contains(m)) <= 3)) return Phrase(ligne);
            }
        }
        return null;
    }

    private static string Phrase(string ligne) => ligne.Length <= 200 ? ligne : ligne[..200];

    private static string Pourcent(double confiance) => Math.Floor(confiance * 100).ToString(CultureInfo.InvariantCulture);

    /// <summary>« fait a paris, le … », « fait a lyon » (la date sur la ligne suivante) : la ligne COMMENCE par « fait a ».</summary>
    [GeneratedRegex(@"^fait a\b")]
    private static partial Regex FaitA();

    [GeneratedRegex(@"\b(?:le|en date du)\b")]
    private static partial Regex DateDeCloture();

    [GeneratedRegex(@"^(?:le|en date du)\b")]
    private static partial Regex DateEnTete();

    /// <summary>La ligne entiere est la qualite du signataire (texte normalise : minuscules, sans accents).</summary>
    [GeneratedRegex(@"^(?:(?:pour|par) )?(?:le|la|les) (?:co-?)?(?:president|presidente|gerant|gerante|gerants|gerantes)(?: (?:de (?:la )?seance|de la societe))?\s*[.,:]?$")]
    private static partial Regex Qualite();
}
