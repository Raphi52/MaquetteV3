using System.Buffers.Binary;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;

namespace RigV3.Outils.Anonymisation;

/// <summary>Le format d'un document, reconnu a ses premiers octets PAR LE SERVEUR SOURCE (<see cref="DocumentsFictifs.ExpressionSignature"/>).</summary>
public enum FormatDocument { Pdf, PostScript, Tiff, Png, Jpeg, Gif, Bmp, Zip, Ole2, Rtf, Gzip, Utf16, Xml, Json, Texte, Autre }

/// <summary>
/// Ce que la source dit d'un document, et rien d'autre : son format, une marque d'octets UTF-8 en tete (<paramref name="Bom"/>),
/// sa taille en octets. Etiquette ecrite par le serveur : « Pdf:105131 », « Json+bom:5897 ».
/// </summary>
public readonly partial record struct SignatureDocument(FormatDocument Format, bool Bom, long Taille)
{
    public string Etiquette => $"{Format}{(Bom ? "+bom" : "")}:{Taille.ToString(CultureInfo.InvariantCulture)}";

    /// <summary>Lit une etiquette rendue par <see cref="DocumentsFictifs.ExpressionSignature"/> ; faux pour tout autre texte
    /// (le controle compte alors « AUTRE » : rien d'autre qu'une etiquette ne doit sortir de la source).</summary>
    public static bool TryLire(string? etiquette, out SignatureDocument s)
    {
        s = default;
        if (etiquette is null || Forme().Match(etiquette) is not { Success: true } m) return false;
        if (!Enum.TryParse<FormatDocument>(m.Groups[1].Value, out var f) || !long.TryParse(m.Groups[3].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var n))
            return false;
        s = new SignatureDocument(f, m.Groups[2].Success, n);
        return true;
    }

    /// <summary>
    /// La signature d'un document lu en entier : celle que <see cref="DocumentsFictifs.ExpressionSignature"/> calcule sur le
    /// serveur, dans le meme ordre des formats. Comme SQL Server, une tete plus courte que la signature cherchee est completee
    /// de zeros (0x01 = 0x0100). Le banc compare les deux sur chaque document de son extrait.
    /// </summary>
    public static SignatureDocument De(ReadOnlySpan<byte> d)
    {
        ReadOnlySpan<byte> bom = [0xEF, 0xBB, 0xBF];
        var premier = d.Length > 0 ? d[0] : 0;
        var format = d.Length == 0 ? FormatDocument.Autre
            : S(d, "%PDF"u8) ? FormatDocument.Pdf
            : S(d, "%!"u8) || S(d, [0xC5, 0xD0, 0xD3, 0xC6]) ? FormatDocument.PostScript
            : S(d, "II*\0"u8) || S(d, "MM\0*"u8) ? FormatDocument.Tiff
            : S(d, [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]) ? FormatDocument.Png
            : S(d, [0xFF, 0xD8, 0xFF]) ? FormatDocument.Jpeg
            : S(d, "GIF87a"u8) || S(d, "GIF89a"u8) ? FormatDocument.Gif
            : S(d, "BM"u8) ? FormatDocument.Bmp
            : S(d, "PK\u0003\u0004"u8) || S(d, "PK\u0005\u0006"u8) ? FormatDocument.Zip
            : S(d, [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1]) ? FormatDocument.Ole2
            : S(d, @"{\rtf"u8) ? FormatDocument.Rtf
            : S(d, [0x1F, 0x8B]) ? FormatDocument.Gzip
            : S(d, [0xFF, 0xFE]) || S(d, [0xFE, 0xFF]) ? FormatDocument.Utf16
            : premier == '<' || S(d, [0xEF, 0xBB, 0xBF, (byte)'<']) ? FormatDocument.Xml
            : premier is (byte)'{' or (byte)'[' || S(d, [0xEF, 0xBB, 0xBF, (byte)'{']) || S(d, [0xEF, 0xBB, 0xBF, (byte)'[']) ? FormatDocument.Json
            : premier is >= 0x20 and <= 0x7E or 0x09 or 0x0A or 0x0D || S(d, bom) ? FormatDocument.Texte
            : FormatDocument.Autre;
        return new SignatureDocument(format, S(d, bom), d.Length);
    }

    /// <summary>La tete de <paramref name="d"/> est-elle <paramref name="tete"/> (une tete plus courte completee de zeros) ?</summary>
    private static bool S(ReadOnlySpan<byte> d, ReadOnlySpan<byte> tete)
    {
        for (var i = 0; i < tete.Length; i++)
            if ((i < d.Length ? d[i] : 0) != tete[i]) return false;
        return true;
    }

    [GeneratedRegex(@"^([A-Za-z0-9]+)(\+bom)?:([0-9]{1,12})$")]
    private static partial Regex Forme();
}

/// <summary>
/// LES DOCUMENTS FICTIFS (SOC-021, lot 18 : regle des binaires decidee par le chef ; forme gardee depuis le 2026-11-29).
///
/// Une colonne binaire qui porte un document (GED, Kbis, flux EDI, pieces numerisees) ne passe jamais dans la copie : elle
/// recoit a sa place un document FICTIF du meme format, a la MEME taille, qui garde la FORME de la source sans rien de son
/// contenu (<see cref="Remplacer"/>) :
///  - un PDF a le meme nombre de pages, chacune avec sa rotation, et n'ecrit que « Document anonymisé — copie de travail »
///    et son numero de page ;
///  - un TIFF a le meme nombre de pages (blanches) ;
///  - une archive ZIP a autant de fichiers, chacun du format de celui de la source et remplace selon ces memes regles
///    (un PDF de 3 pages y reste un PDF de 3 pages), sous un nom neutre qui garde l'extension ;
///  - un XML garde ses octets de structure (declaration, elements, attributs, espaces) ; chaque valeur est traitee par la
///    regle de son element ou attribut (<see cref="CatalogueRegles.PourXmlDocument"/>) : codes, types et dates gardes,
///    noms, adresses et numeros remplaces mot a mot ;
///  - tout autre format (ou un document que son lecteur ne lit pas) : le document fictif de sa seule signature
///    (<see cref="Fabriquer"/>) -- PDF d'une page, PostScript qui imprime le texte, image blanche (PNG, JPEG, GIF, BMP),
///    JSON ou texte qui le disent, octets neutres derriere la signature (OLE2, GZIP), zeros (format inconnu).
/// NULL reste NULL, un document vide reste vide.
///
/// Pour garder la forme, l'outil LIT le document de la source, en memoire seulement : rien n'en est ecrit, ni la copie ni
/// le rapport n'en recoivent un octet ; le controle, lui, ne sort toujours de la source que la signature et une empreinte
/// (ControleCopie). Le document fictif ne contient rien de la source : sa taille, son format et sa forme seulement.
/// fix-ok: lot 18 (2026-11-22) -- GED_RIG.GDRG_FICHIER passait en clair dans la copie (CatalogueRegles.Pour ne traitait que
/// textes et XML) ; mesure RIG_DEV : 131 673 documents (ZIP 119 645, XML 11 156, PDF 869), 12 colonnes binaires.
/// fix-ok: 2026-11-29 -- chaque archive de la GED devenait un ZIP d'un seul document-anonyme.txt et chaque flux XML
/// (CMDWB_FLUX) un XML d'une phrase : « Voir un PDF », « Pivoter des pages » et l'etat d'endettement (types d'inscription du
/// flux) n'avaient rien a montrer sur la copie de dev ; sonde RIG_DEV (40 derniers documents de la GED de 200 Ko au plus) :
/// 38 archives d'UN fichier comprime (XML, PDF, DOC ou DOCX), 2 XML.
/// </summary>
public static partial class DocumentsFictifs
{
    public const string TexteFictif = "Document anonymisé — copie de travail";
    /// <summary>Le meme en ASCII seul, pour les formats qui n'ont pas l'accent ou le tiret long (PostScript, PNG).</summary>
    public const string TexteFictifAscii = "Document anonymise - copie de travail";

    /// <summary>
    /// L'expression SQL de la signature d'une colonne (deja entre crochets) : NULL si elle est NULL, sinon
    /// « Format[+bom]:taille ». La MEME expression sert a la copie (lecture de la source), au controle (des deux cotes) et
    /// au banc : un format se reconnait partout de la meme facon. Chaque format a sa signature d'au moins un octet ; une
    /// valeur vide (0 octet) est « Autre:0 ».
    /// </summary>
    public static string ExpressionSignature(string colonne)
    {
        string S(int n) => $"SUBSTRING({colonne}, 1, {n})";
        return $"CASE WHEN {colonne} IS NULL THEN NULL ELSE CONCAT(CASE " +
               $"WHEN {S(4)} = 0x25504446 THEN 'Pdf' " +
               $"WHEN {S(2)} = 0x2521 OR {S(4)} = 0xC5D0D3C6 THEN 'PostScript' " +
               $"WHEN {S(4)} IN (0x49492A00, 0x4D4D002A) THEN 'Tiff' " +
               $"WHEN {S(8)} = 0x89504E470D0A1A0A THEN 'Png' " +
               $"WHEN {S(3)} = 0xFFD8FF THEN 'Jpeg' " +
               $"WHEN {S(6)} IN (0x474946383761, 0x474946383961) THEN 'Gif' " +
               $"WHEN {S(2)} = 0x424D THEN 'Bmp' " +
               $"WHEN {S(4)} IN (0x504B0304, 0x504B0506) THEN 'Zip' " +
               $"WHEN {S(8)} = 0xD0CF11E0A1B11AE1 THEN 'Ole2' " +
               $"WHEN {S(5)} = 0x7B5C727466 THEN 'Rtf' " +
               $"WHEN {S(2)} = 0x1F8B THEN 'Gzip' " +
               $"WHEN {S(2)} IN (0xFFFE, 0xFEFF) THEN 'Utf16' " +
               $"WHEN {S(1)} = 0x3C OR {S(4)} = 0xEFBBBF3C THEN 'Xml' " +
               $"WHEN {S(1)} IN (0x7B, 0x5B) OR {S(4)} IN (0xEFBBBF7B, 0xEFBBBF5B) THEN 'Json' " +
               $"WHEN {S(1)} BETWEEN 0x20 AND 0x7E OR {S(1)} IN (0x09, 0x0A, 0x0D) OR {S(3)} = 0xEFBBBF THEN 'Texte' " +
               "ELSE 'Autre' END, " +
               $"CASE WHEN {S(3)} = 0xEFBBBF THEN '+bom' ELSE '' END, ':', DATALENGTH({colonne})) END";
    }

    /// <summary>Les formats dont la signature fait au moins trois octets : une valeur courte qui la porte est un document,
    /// pas une empreinte ou une cle tiree au hasard (ControleCopie, binaires gardes).</summary>
    public static readonly IReadOnlySet<FormatDocument> SignaturesFortes = new HashSet<FormatDocument>
    {
        FormatDocument.Pdf, FormatDocument.Tiff, FormatDocument.Png, FormatDocument.Jpeg, FormatDocument.Gif,
        FormatDocument.Zip, FormatDocument.Ole2, FormatDocument.Rtf,
    };

    /// <summary>Le document fictif d'une signature : meme format (meme signature de tete), meme taille, aucun octet de la source.</summary>
    public static byte[] Fabriquer(SignatureDocument s)
    {
        if (s.Taille <= 0) return [];
        if (s.Taille > Array.MaxLength) throw new InvalidOperationException($"Document de {s.Taille} octets : au-dela de ce qu'un tableau .NET contient.");
        var t = (int)s.Taille;
        return s.Format switch
        {
            FormatDocument.Pdf => Pdf(t),
            FormatDocument.PostScript => PostScript(t),
            FormatDocument.Tiff => Rempli(Tiff(1), t, "II*\0"u8),
            FormatDocument.Png => Png(t),
            FormatDocument.Jpeg => Rempli(Jpeg(), t, [0xFF, 0xD8, 0xFF]),
            FormatDocument.Gif => Rempli(Gif(), t, "GIF89a"u8),
            FormatDocument.Bmp => Bmp(t),
            FormatDocument.Zip => Zip(t),
            FormatDocument.Ole2 => Rempli([], t, [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1]),
            FormatDocument.Gzip => Rempli([], t, [0x1F, 0x8B]),
            FormatDocument.Rtf => Texte(t, s.Bom, @"{\rtf1\ansi\deff0{\fonttbl{\f0 Helvetica;}}\f0 Document anonymis\'e9 \emdash  copie de travail\par}"u8, "{\\rtf"u8),
            FormatDocument.Utf16 => Utf16(t),
            FormatDocument.Xml => Texte(t, s.Bom, Encoding.UTF8.GetBytes($"<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<document-anonymise>{TexteFictif}</document-anonymise>\n"), "<"u8),
            FormatDocument.Json => Texte(t, s.Bom, Encoding.UTF8.GetBytes($"{{\"document\":\"{TexteFictif}\"}}\n"), "{"u8),
            FormatDocument.Texte => Texte(t, s.Bom, Encoding.UTF8.GetBytes(TexteFictif + "\r\n"), "D"u8),
            _ => new byte[t],
        };
    }

    // ------------------------------------------------------------------ la forme gardee

    /// <summary>
    /// Le document fictif qui prend la place de <paramref name="source"/> : meme format, meme taille, meme forme (pages, fichiers
    /// d'une archive, structure d'un XML), aucun contenu de la source. <paramref name="valeurXml"/> rend la valeur fictive d'une
    /// valeur d'un XML (nom local de son element ou attribut, valeur ecrite ; null = la vider) : Anonymiseur.ValeurDocument.
    /// Une forme qui ne tient pas dans la taille, ou un document que son lecteur ne lit pas : le document fictif de sa signature.
    /// </summary>
    public static byte[] Remplacer(byte[] source, Func<string, string, string?> valeurXml)
    {
        if (source.Length == 0) return [];
        return Lire(source, valeurXml, 0).A(source.Length) ?? Fabriquer(SignatureDocument.De(source));
    }

    /// <summary>Une archive dans une archive (DOCX dans un ZIP de la GED) est lue ; au-dela de cette profondeur, sa signature seule.</summary>
    private const int ProfondeurMax = 3;
    /// <summary>Un fichier d'archive plus gros n'est pas decomprime : sa tete suffit a son format, il recoit le fictif de sa signature.</summary>
    private const long EntreeMax = 64L * 1024 * 1024;

    /// <summary>Ce qu'un document fictif garde de sa source : de quoi le refaire a la taille voulue.</summary>
    private abstract class Gabarit
    {
        /// <summary>Sa taille naturelle, sans remplissage : celle d'un fichier d'archive qui ne prend pas la place restante.</summary>
        public abstract int Naturelle { get; }
        /// <summary>Peut-il grandir au-dela de <see cref="Naturelle"/> (une entree de dossier d'archive, non) ?</summary>
        public virtual bool Extensible => true;
        /// <summary>La meme forme, plus facile a comprimer, pour une archive ou il ne tient pas comprime (un XML aux valeurs
        /// masquees, voir <see cref="XmlAnonyme"/>) ; lui-meme s'il n'en a pas.</summary>
        public virtual Gabarit Compacte => this;
        /// <summary>Le document a exactement <paramref name="taille"/> octets ; null s'il n'y tient pas.</summary>
        public abstract byte[]? A(int taille);
    }

    /// <summary>La signature seule : le document fictif de <see cref="Fabriquer"/>. Sa taille naturelle (1 024 octets, rien pour un
    /// format inconnu) contient le contenu entier de chacun (le plus long : le PDF d'une page, 750 octets environ).</summary>
    private sealed class GabaritSignature(FormatDocument format, bool bom) : Gabarit
    {
        public override int Naturelle => format == FormatDocument.Autre ? 0 : 1024;
        public override byte[] A(int taille) => Fabriquer(new SignatureDocument(format, bom, taille));
    }

    private sealed class GabaritPdf(int[] rotations) : Gabarit
    {
        public override int Naturelle => PdfMinimum(rotations);
        public override byte[]? A(int taille) => taille < Naturelle ? null : Pdf(taille, rotations);
    }

    private sealed class GabaritTiff(int pages) : Gabarit
    {
        public override int Naturelle => 8 + pages * TiffParPage;
        public override byte[]? A(int taille) => taille < Naturelle ? null : Rempli(Tiff(pages), taille, "II*\0"u8);
    }

    /// <summary>Un XML deja anonymise ; il grandit par des espaces apres sa racine (permis par XML : « Misc »).</summary>
    private sealed class GabaritXml(byte[] anonyme, Func<byte[]?> masque) : Gabarit
    {
        public override int Naturelle => anonyme.Length;
        public override Gabarit Compacte => masque() is { } m ? new GabaritXml(m, () => m) : this;
        public override byte[]? A(int taille)
        {
            if (taille < anonyme.Length) return null;
            var b = new byte[taille];
            b.AsSpan(anonyme.Length).Fill((byte)' ');
            anonyme.CopyTo(b, 0);
            return b;
        }
    }

    /// <summary>Une entree de dossier d'une archive (« sous-dossier/ ») : vide.</summary>
    private sealed class GabaritVide : Gabarit
    {
        public override int Naturelle => 0;
        public override bool Extensible => false;
        public override byte[]? A(int taille) => taille == 0 ? [] : null;
    }

    /// <summary>Le gabarit d'un document : sa forme si son format en a une et que son lecteur la lit, sinon sa signature.</summary>
    private static Gabarit Lire(byte[] d, Func<string, string, string?> valeurXml, int profondeur)
    {
        var s = SignatureDocument.De(d);
        Gabarit? forme = s.Format switch
        {
            FormatDocument.Pdf => RotationsPdf(d) is { } rotations ? new GabaritPdf(rotations) : null,
            FormatDocument.Tiff => PagesTiff(d) is { } pages ? new GabaritTiff(pages) : null,
            FormatDocument.Xml => XmlAnonyme(d, valeurXml, masquer: false) is { } xml
                ? new GabaritXml(xml, () => XmlAnonyme(d, valeurXml, masquer: true)) : null,
            FormatDocument.Zip when profondeur < ProfondeurMax => Archive(d, valeurXml, profondeur),
            _ => null,
        };
        return forme ?? new GabaritSignature(s.Format, s.Bom);
    }

    /// <summary>La rotation de chaque page, lue par le lecteur PDF de la V3 (Serveur/Socle/EcransGeneres/PagesPdf.cs, celui de
    /// « Voir un PDF » et « Pivoter des pages ») ; null s'il ne lit pas le fichier (chiffre, abime, filtre inconnu).</summary>
    private static int[]? RotationsPdf(byte[] d)
    {
        // Un document abime fait lever ce lecteur de bien des facons (renvoi hors du fichier, flux mal comprime…) : toutes
        // disent la meme chose ici -- pas de forme a garder, le document recoit le fictif de sa signature.
        try { return RigV3.Serveur.Socle.EcransGeneres.PagesPdf.Rotations(d); }
        catch (Exception e) when (e is not OutOfMemoryException) { return null; }
    }

    // ------------------------------------------------------------------ archives

    /// <summary>
    /// Une archive : chacun de ses fichiers, lu selon ces memes regles, sous un nom neutre (« document-1.pdf ») qui ne garde que
    /// l'extension -- le nom d'origine peut porter un nom de personne. Elle s'ecrit d'abord fichiers STOCKES, le plus grand
    /// prenant la place restante ; si la source etait trop bien comprimee pour cela, fichiers COMPRIMES (Deflate) et le
    /// commentaire de l'archive prend la place restante (65 535 octets au plus) ; sinon elle ne tient pas (null).
    /// </summary>
    private sealed class GabaritZip(List<(string Nom, Gabarit Gabarit)> fichiers) : Gabarit
    {
        private int Cadre => fichiers.Sum(f => 30 + 46 + 2 * f.Nom.Length) + 22;
        public override int Naturelle => Cadre + fichiers.Sum(f => f.Gabarit.Naturelle);

        public override byte[]? A(int taille)
        {
            if (fichiers.Count > ushort.MaxValue) return null;
            var reste = taille - Naturelle;
            if (reste >= 0)
            {
                var tailles = fichiers.Select(f => f.Gabarit.Naturelle).ToArray();
                var grand = Enumerable.Range(0, fichiers.Count).Where(i => fichiers[i].Gabarit.Extensible)
                    .OrderByDescending(i => tailles[i]).FirstOrDefault(-1);
                if (grand >= 0) tailles[grand] += reste;
                var contenus = fichiers.Select((f, i) => f.Gabarit.A(tailles[i])).ToList();
                if ((grand >= 0 || reste <= ushort.MaxValue) && contenus.All(c => c is not null))
                    return EcrireZip([.. fichiers.Select((f, i) => Stocke(f.Nom, contenus[i]!))], grand >= 0 ? 0 : reste);
            }
            // Des valeurs fictives se compriment moins bien que les vraies (chaque mot permute a part : « FACTURE1 » et
            // « FACTURE2 » ne partagent plus rien) ; a defaut, la forme compacte (valeurs masquees).
            foreach (var variante in new List<(string Nom, Gabarit Gabarit)>[] { fichiers, [.. fichiers.Select(f => (f.Nom, f.Gabarit.Compacte))] })
            {
                var comprimes = variante.Select(f => f.Gabarit.A(f.Gabarit.Naturelle) is { } c ? Comprime(f.Nom, c) : (FichierZip?)null).ToList();
                if (comprimes.Any(c => c is null)) return null;
                reste = taille - Cadre - comprimes.Sum(c => c!.Value.Donnees.Length);
                if (reste is >= 0 and <= ushort.MaxValue) return EcrireZip([.. comprimes.Select(c => c!.Value)], reste);
            }
            return null;
        }

        public override Gabarit Compacte => new GabaritZip([.. fichiers.Select(f => (f.Nom, f.Gabarit.Compacte))]);
    }

    /// <summary>Le gabarit d'une archive ZIP ; null si elle ne s'ouvre pas (abimee, chiffree, methode inconnue).</summary>
    private static GabaritZip? Archive(byte[] d, Func<string, string, string?> valeurXml, int profondeur)
    {
        try
        {
            using var zip = new ZipArchive(new MemoryStream(d, writable: false), ZipArchiveMode.Read);
            var fichiers = new List<(string Nom, Gabarit Gabarit)>();
            foreach (var e in zip.Entries)
            {
                var rang = fichiers.Count + 1;
                if (e.FullName.EndsWith('/') || e.FullName.EndsWith('\\'))
                {
                    fichiers.Add(($"dossier-{rang}/", new GabaritVide()));
                    continue;
                }
                var nom = $"document-{rang}{(ExtensionGardee().Match(e.FullName) is { Success: true } x ? x.Value : "")}";
                using var flux = e.Open();
                if (e.Length > EntreeMax)
                {
                    var tete = new byte[16];
                    var s = SignatureDocument.De(tete.AsSpan(0, flux.ReadAtLeast(tete, tete.Length, throwOnEndOfStream: false)));
                    fichiers.Add((nom, new GabaritSignature(s.Format, s.Bom)));
                    continue;
                }
                var contenu = new byte[e.Length];
                flux.ReadExactly(contenu);
                fichiers.Add((nom, Lire(contenu, valeurXml, profondeur + 1)));
            }
            return new GabaritZip(fichiers);
        }
        catch (Exception e) when (e is InvalidDataException or IOException or NotSupportedException) { return null; }
    }

    [GeneratedRegex(@"\.[A-Za-z0-9]{1,5}$")]
    private static partial Regex ExtensionGardee();

    /// <summary>Un fichier d'une archive a ecrire : nom (ASCII), octets tels qu'ecrits, methode (0 stocke, 8 Deflate), taille et
    /// CRC du contenu decomprime.</summary>
    private readonly record struct FichierZip(byte[] Nom, byte[] Donnees, ushort Methode, int Taille, uint Crc);

    private static FichierZip Stocke(string nom, byte[] contenu) => new(Encoding.ASCII.GetBytes(nom), contenu, 0, contenu.Length, Crc32(contenu));

    /// <summary>Le fichier comprime (Deflate), ou stocke si la compression ne le raccourcit pas.</summary>
    private static FichierZip Comprime(string nom, byte[] contenu)
    {
        using var ms = new MemoryStream();
        using (var z = new DeflateStream(ms, CompressionLevel.SmallestSize, leaveOpen: true)) z.Write(contenu);
        var stocke = Stocke(nom, contenu);
        return ms.Length < contenu.Length ? stocke with { Donnees = ms.ToArray(), Methode = 8 } : stocke;
    }

    /// <summary>
    /// Une archive ZIP (APPNOTE 4.3) : en-tete local et donnees de chaque fichier, repertoire central, fin de repertoire suivie
    /// d'un commentaire de <paramref name="commentaire"/> espaces. Date 1980-01-01, ni descripteur de donnees ni champ extra.
    /// </summary>
    private static byte[] EcrireZip(IReadOnlyList<FichierZip> fichiers, int commentaire)
    {
        var b = new byte[fichiers.Sum(f => 30 + 46 + 2 * f.Nom.Length + f.Donnees.Length) + 22 + commentaire];
        // Commun a l'en-tete local (apres sa signature) et a l'entree centrale (apres « version de l'auteur ») : version
        // requise @0, drapeaux @2, methode @4, heure @6, date @8 (1980-01-01), crc @10, tailles @14 et @18, nom @22.
        static void Commun(Span<byte> e, FichierZip f)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(e, 20);
            BinaryPrimitives.WriteUInt16LittleEndian(e[4..], f.Methode);
            BinaryPrimitives.WriteUInt16LittleEndian(e[8..], 0x21);
            BinaryPrimitives.WriteUInt32LittleEndian(e[10..], f.Crc);
            BinaryPrimitives.WriteUInt32LittleEndian(e[14..], (uint)f.Donnees.Length);
            BinaryPrimitives.WriteUInt32LittleEndian(e[18..], (uint)f.Taille);
            BinaryPrimitives.WriteUInt16LittleEndian(e[22..], (ushort)f.Nom.Length);
        }
        var pos = 0;
        var locaux = new int[fichiers.Count];
        for (var i = 0; i < fichiers.Count; i++)
        {
            var f = fichiers[i];
            locaux[i] = pos;
            BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(pos), 0x04034B50);
            Commun(b.AsSpan(pos + 4), f);
            f.Nom.CopyTo(b, pos + 30);
            f.Donnees.CopyTo(b, pos + 30 + f.Nom.Length);
            pos += 30 + f.Nom.Length + f.Donnees.Length;
        }
        var central = pos;
        for (var i = 0; i < fichiers.Count; i++)
        {
            var f = fichiers[i];
            BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(pos), 0x02014B50);
            BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(pos + 4), 20);
            Commun(b.AsSpan(pos + 6), f);
            BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(pos + 42), (uint)locaux[i]);
            f.Nom.CopyTo(b, pos + 46);
            pos += 46 + f.Nom.Length;
        }
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(pos), 0x06054B50);
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(pos + 8), (ushort)fichiers.Count);
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(pos + 10), (ushort)fichiers.Count);
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(pos + 12), (uint)(pos - central));
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(pos + 16), (uint)central);
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(pos + 20), (ushort)commentaire);
        b.AsSpan(pos + 22).Fill((byte)' ');
        return b;
    }

    // ------------------------------------------------------------------ XML

    /// <summary>
    /// Un XML anonymise A SA PLACE : chaque caractere de structure (declaration, balises, noms, guillemets, espaces, references
    /// d'entite) garde ; chaque valeur -- texte d'un element, CDATA, valeur d'attribut, commentaire -- remplacee par
    /// <paramref name="valeur"/> (nom local de son element ou attribut) ; les declarations d'espaces de noms (xmlns, xml:, xsi:)
    /// gardees. Les valeurs fictives ont la longueur des vraies : le XML garde sa taille, sauf une valeur videe.
    /// <paramref name="masquer"/> : la forme COMPACTE, chaque valeur remplacee masquee (lettres « x », chiffres « 0 ») -- pour
    /// une archive ou les valeurs fictives, moins faciles a comprimer que les vraies, ne tiennent pas.
    /// Null : le document n'est pas un XML bien forme dans son encodage, il porte une DTD (ses entites diraient ce qu'elles
    /// veulent), ou une valeur fictive ne s'ecrit pas dans cet encodage.
    /// </summary>
    private static byte[]? XmlAnonyme(byte[] d, Func<string, string, string?> valeur, bool masquer)
    {
        ReadOnlySpan<byte> marque = [0xEF, 0xBB, 0xBF];
        var bom = d.AsSpan().StartsWith(marque);
        var corps = bom ? d[3..] : d;
        Func<string, string, string?> fictive = !masquer ? valeur
            : (nom, v) => valeur(nom, v) is { } f && f != v ? Masque(f) : valeur(nom, v);
        foreach (var encodage in Encodages(corps))
        {
            try
            {
                var texte = encodage.GetString(corps);
                if (!BienForme(texte)) return null;
                var anonyme = ValeursXml(texte, fictive);
                if (!BienForme(anonyme)) return null;
                // Les lettres accentuees fictives sont celles de CP1252 (Pseudonymes) : Œ, Š, Ž et Ÿ n'existent pas en ISO-8859-1.
                if (encodage.CodePage == 28591) anonyme = HorsLatin1().Replace(anonyme, m => EnLatin1[m.Value[0]]);
                var sortie = encodage.GetBytes(anonyme);
                return bom ? [.. marque, .. sortie] : sortie;
            }
            catch (DecoderFallbackException) { }   // pas cet encodage : le suivant
            catch (Exception e) when (e is EncoderFallbackException or FormatException) { return null; }
        }
        return null;
    }

    private static readonly Dictionary<char, string> EnLatin1 = new()
    {
        ['Œ'] = "Ö", ['œ'] = "ö", ['Š'] = "Ü", ['š'] = "ü", ['Ž'] = "Ë", ['ž'] = "ë", ['Ÿ'] = "Ý",
    };

    [GeneratedRegex("[ŒœŠšŽžŸ]")]
    private static partial Regex HorsLatin1();

    /// <summary>Une valeur masquee : chaque lettre « x » (« X » en majuscule), chaque chiffre « 0 », le reste garde.</summary>
    private static string Masque(string v)
        => string.Create(v.Length, v, (s, x) =>
        {
            for (var i = 0; i < x.Length; i++)
                s[i] = char.IsDigit(x[i]) ? '0' : char.IsUpper(x[i]) ? 'X' : char.IsLetter(x[i]) ? 'x' : x[i];
        });

    /// <summary>
    /// Les encodages a essayer, STRICTS (un octet ou un caractere inconnu leve au lieu d'etre remplace) : celui que declare le
    /// XML (« encoding= » de sa declaration) ; sans declaration, UTF-8 puis Windows-1252 -- des XML de la GED ecrits par RIG v2
    /// n'ont pas de declaration et sont en Windows-1252 (sonde RIG_DEV du 2026-11-29 : FACTUREXML). Aucun : encodage inconnu.
    /// </summary>
    private static IEnumerable<Encoding> Encodages(byte[] corps)
    {
        var tete = Encoding.ASCII.GetString(corps, 0, Math.Min(corps.Length, 200));
        string[] noms = DeclarationEncodage().Match(tete) is { Success: true } m ? [m.Groups[1].Value] : ["utf-8", "windows-1252"];
        foreach (var nom in noms)
        {
            Encoding e;
            try { e = (Encoding)(CodePagesEncodingProvider.Instance.GetEncoding(nom) ?? Encoding.GetEncoding(nom)).Clone(); }
            catch (ArgumentException) { yield break; }
            e.EncoderFallback = EncoderFallback.ExceptionFallback;
            e.DecoderFallback = DecoderFallback.ExceptionFallback;
            yield return e;
        }
    }

    [GeneratedRegex(@"^<\?xml[^>]*?\bencoding\s*=\s*[""']([A-Za-z0-9._\-]+)[""']")]
    private static partial Regex DeclarationEncodage();

    private static bool BienForme(string xml)
    {
        try
        {
            using var r = XmlReader.Create(new StringReader(xml), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit });
            while (r.Read()) { }
            return true;
        }
        catch (XmlException) { return false; }
    }

    /// <summary>Le texte d'un XML bien forme, ses valeurs remplacees ; FormatException sur une balise que cette lecture ne suit pas.</summary>
    private static string ValeursXml(string x, Func<string, string, string?> valeur)
    {
        var sb = new StringBuilder(x.Length);
        var pile = new Stack<string>();
        int Fin(string marque, int depuis) => x.IndexOf(marque, depuis, StringComparison.Ordinal) is var k and >= 0 ? k : throw new FormatException($"« {marque} » manquant");
        bool A(int i, string marque) => string.CompareOrdinal(x, i, marque, 0, marque.Length) == 0;
        for (var i = 0; i < x.Length;)
        {
            if (x[i] != '<')
            {
                var j = x.IndexOf('<', i);
                if (j < 0) j = x.Length;
                // Hors de la racine, BienForme ne laisse que des espaces.
                sb.Append(pile.Count == 0 ? x[i..j] : Valeur(pile.Peek(), x[i..j], valeur));
                i = j;
            }
            else if (A(i, "<!--"))
            {
                var fin = Fin("-->", i + 4);
                sb.Append("<!--").Append(Valeur("", x[(i + 4)..fin], valeur)).Append("-->");
                i = fin + 3;
            }
            else if (A(i, "<![CDATA["))
            {
                var fin = Fin("]]>", i + 9);
                sb.Append("<![CDATA[").Append(ValeurSansEntite(pile.Count == 0 ? "" : pile.Peek(), x[(i + 9)..fin], valeur)).Append("]]>");
                i = fin + 3;
            }
            else if (A(i, "<?"))
            {
                var fin = Fin("?>", i + 2) + 2;
                sb.Append(x, i, fin - i);
                i = fin;
            }
            else if (A(i, "</"))
            {
                var fin = Fin(">", i) + 1;
                sb.Append(x, i, fin - i);
                if (pile.Count > 0) pile.Pop();
                i = fin;
            }
            else if (A(i, "<!")) throw new FormatException("DTD");   // BienForme l'a deja refusee
            else i = Balise(x, i, sb, pile, valeur);
        }
        return sb.ToString();
    }

    /// <summary>La balise ouvrante qui commence en <paramref name="i"/>, ecrite avec ses valeurs d'attribut remplacees ; rend la
    /// position qui la suit. Une balise qui n'est pas vide entre dans la pile des elements ouverts. Un CHAMP (un attribut le
    /// nomme, un autre porte sa valeur : CatalogueRegles.NommeUnChamp) garde son nom, et sa valeur prend la regle de ce nom.</summary>
    private static int Balise(string x, int i, StringBuilder sb, Stack<string> pile, Func<string, string, string?> valeur)
    {
        var j = i + 1;
        while (j < x.Length && !char.IsWhiteSpace(x[j]) && x[j] is not ('/' or '>')) j++;
        var element = NomLocal(x[(i + 1)..j]);
        var finNom = j;
        // Les attributs, lus avant d'etre ecrits : le nom d'un champ decide de la regle de sa valeur. Chacun : ce qui precede sa
        // valeur (espaces, nom, « = », guillemet ouvrant), son nom local, sa valeur ecrite, son guillemet fermant.
        var attributs = new List<(string Avant, string Nom, string Ecrite, char Guillemet)>();
        string fermeture;
        while (true)
        {
            var k = j;
            while (k < x.Length && char.IsWhiteSpace(x[k])) k++;
            if (k >= x.Length) throw new FormatException("balise non fermee");
            if (x[k] == '>' || x[k] == '/')
            {
                fermeture = x[j..(x[k] == '>' ? k + 1 : k + 2)];
                j = x[k] == '>' ? k + 1 : k + 2;
                break;
            }
            // Un attribut : nom, espaces, « = », espaces, valeur entre guillemets simples ou doubles.
            var debutNom = k;
            while (k < x.Length && !char.IsWhiteSpace(x[k]) && x[k] is not ('=' or '/' or '>')) k++;
            var attribut = x[debutNom..k];
            while (k < x.Length && x[k] != '\'' && x[k] != '"') k++;
            var fin = k < x.Length ? x.IndexOf(x[k], k + 1) : -1;
            if (fin < 0) throw new FormatException($"attribut « {attribut} » sans valeur");
            attributs.Add((x[j..(k + 1)], attribut, x[(k + 1)..fin], x[fin]));
            j = fin + 1;
        }
        var champ = attributs.Any(a => CatalogueRegles.ValeurDUnChamp(NomLocal(a.Nom)))
            ? attributs.Where(a => CatalogueRegles.NommeUnChamp(NomLocal(a.Nom))).Select(a => a.Ecrite).FirstOrDefault() : null;
        sb.Append(x, i, finNom - i);
        foreach (var (avant, nom, ecrite, guillemet) in attributs)
        {
            var local = NomLocal(nom);
            var garde = nom == "xmlns" || nom.StartsWith("xmlns:", StringComparison.Ordinal) || nom.StartsWith("xml:", StringComparison.Ordinal)
                        || nom.StartsWith("xsi:", StringComparison.Ordinal) || (champ is not null && CatalogueRegles.NommeUnChamp(local));
            var regle = champ is not null && CatalogueRegles.ValeurDUnChamp(local) ? champ : local;
            sb.Append(avant).Append(garde ? ecrite : Valeur(regle, ecrite, valeur)).Append(guillemet);
        }
        sb.Append(fermeture);
        if (fermeture.EndsWith('>') && !fermeture.EndsWith("/>", StringComparison.Ordinal)) pile.Push(element);
        return j;
    }

    private static string NomLocal(string nom) => nom[(nom.IndexOf(':') + 1)..];

    /// <summary>Une valeur ecrite (texte ou attribut) : chaque morceau entre deux references d'entite (« &amp;amp; », « &amp;#233; »)
    /// remplace, les references gardees.</summary>
    private static string Valeur(string nom, string ecrite, Func<string, string, string?> valeur)
    {
        if (!ecrite.Contains('&')) return ValeurSansEntite(nom, ecrite, valeur);
        var sb = new StringBuilder(ecrite.Length);
        var debut = 0;
        foreach (Match m in Entite().Matches(ecrite))
        {
            sb.Append(ValeurSansEntite(nom, ecrite[debut..m.Index], valeur)).Append(m.Value);
            debut = m.Index + m.Length;
        }
        return sb.Append(ValeurSansEntite(nom, ecrite[debut..], valeur)).ToString();
    }

    private static string ValeurSansEntite(string nom, string v, Func<string, string, string?> valeur)
        => string.IsNullOrWhiteSpace(v) ? v : valeur(nom, v) ?? "";

    [GeneratedRegex(@"&(?:#[0-9]+|#x[0-9A-Fa-f]+|[A-Za-z_][A-Za-z0-9._\-]*);")]
    private static partial Regex Entite();

    // ------------------------------------------------------------------ remplissage

    /// <summary>Le coeur suivi de zeros s'il tient ; sinon la seule signature du format suivie de zeros.</summary>
    private static byte[] Rempli(ReadOnlySpan<byte> coeur, int taille, ReadOnlySpan<byte> signature)
    {
        var b = new byte[taille];
        (coeur.Length > 0 && coeur.Length <= taille ? coeur : signature[..Math.Min(signature.Length, taille)]).CopyTo(b);
        return b;
    }

    /// <summary>Un texte (XML, JSON, RTF, texte) : marque UTF-8 si la source en avait une, le contenu, puis des espaces.
    /// Trop court pour le contenu : son debut (<paramref name="minimal"/>), qui garde la signature, puis des espaces.</summary>
    private static byte[] Texte(int taille, bool bom, ReadOnlySpan<byte> contenu, ReadOnlySpan<byte> minimal)
    {
        var b = new byte[taille];
        b.AsSpan().Fill((byte)' ');
        var i = 0;
        if (bom) { "﻿"u8[..Math.Min(3, taille)].CopyTo(b); i = Math.Min(3, taille); }
        var reste = taille - i;
        (contenu.Length > 0 && contenu.Length <= reste ? contenu : minimal[..Math.Min(minimal.Length, reste)]).CopyTo(b.AsSpan(i));
        return b;
    }

    private static byte[] Utf16(int taille)
    {
        var b = new byte[taille];
        for (var i = 0; i + 1 < taille; i += 2) { b[i] = (byte)' '; b[i + 1] = 0; }
        if (taille % 2 == 1) b[^1] = (byte)' ';
        var contenu = Encoding.Unicode.GetBytes("﻿" + TexteFictif + "\r\n");
        contenu.AsSpan(0, Math.Min(contenu.Length, taille & ~1)).CopyTo(b);
        if (taille >= 2) { b[0] = 0xFF; b[1] = 0xFE; }
        return b;
    }

    /// <summary>Des lignes de commentaire (« % » puis des espaces) : n'importe quelle longueur, 0 comprise.</summary>
    private static void Commentaires(Span<byte> zone)
    {
        zone.Fill((byte)' ');
        for (var debut = 0; debut < zone.Length; debut += 72)
        {
            var fin = Math.Min(debut + 72, zone.Length) - 1;
            zone[fin] = (byte)'\n';
            if (fin > debut) zone[debut] = (byte)'%';
        }
    }

    // ------------------------------------------------------------------ PDF et PostScript

    private static readonly byte[] TetePdf = Latin1("%PDF-1.4\n%âãÏÓ\n");

    /// <summary>
    /// Un PDF de pages A4 (une par rotation de <paramref name="rotations"/>, une seule par defaut) qui ecrivent chacune
    /// <see cref="TexteFictif"/> et « Page n sur N » (Helvetica, WinAnsi : « é » = \351, « — » = \227). Objets : 1 catalogue,
    /// 2 arbre des pages, 3 police, puis pour la page n (a partir de 0) l'objet 4 + 2n et son contenu 5 + 2n. Le remplissage
    /// est fait de lignes de commentaire entre l'en-tete et les objets ; les positions de la table xref en tiennent compte, et
    /// « startxref » s'ecrit sur dix chiffres : la longueur ne depend pas du remplissage.
    /// </summary>
    private static byte[] Pdf(int taille, int[]? rotations = null)
    {
        var corps = CorpsPdf(rotations ?? [0]);
        var longueur = TetePdf.Length + corps(0).Length;
        if (taille < longueur) return Texte(taille, false, [], "%PDF-1.4\n%"u8);
        var b = new byte[taille];
        TetePdf.CopyTo(b, 0);
        Commentaires(b.AsSpan(TetePdf.Length, taille - longueur));
        corps(taille - longueur).CopyTo(b, TetePdf.Length + taille - longueur);
        return b;
    }

    /// <summary>La taille d'un PDF fictif sans remplissage.</summary>
    private static int PdfMinimum(int[] rotations) => TetePdf.Length + CorpsPdf(rotations)(0).Length;

    /// <summary>Les objets, la table xref et la remorque d'un PDF fictif, pour un remplissage donne apres l'en-tete.</summary>
    private static Func<int, byte[]> CorpsPdf(int[] rotations)
    {
        var n = rotations.Length;
        var objets = new List<string>
        {
            "1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n",
            $"2 0 obj\n<< /Type /Pages /Kids [{string.Join(' ', Enumerable.Range(0, n).Select(p => $"{4 + 2 * p} 0 R"))}] /Count {n} >>\nendobj\n",
            "3 0 obj\n<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>\nendobj\n",
        };
        for (var p = 0; p < n; p++)
        {
            var flux = $"BT /F1 18 Tf 72 760 Td (Document anonymis\\351 \\227 copie de travail) Tj 0 -28 Td (Page {p + 1} sur {n}) Tj ET\n";
            var rotation = rotations[p] == 0 ? "" : $" /Rotate {rotations[p]}";
            objets.Add($"{4 + 2 * p} 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842]{rotation} /Resources << /Font << /F1 3 0 R >> >> /Contents {5 + 2 * p} 0 R >>\nendobj\n");
            objets.Add($"{5 + 2 * p} 0 obj\n<< /Length {flux.Length - 1} >>\nstream\n{flux}endstream\nendobj\n");
        }
        return remplissage =>
        {
            var sb = new StringBuilder();
            var positions = new List<int>();
            var pos = TetePdf.Length + remplissage;
            foreach (var o in objets) { positions.Add(pos); sb.Append(o); pos += Encoding.Latin1.GetByteCount(o); }
            var xref = pos;
            sb.Append(CultureInfo.InvariantCulture, $"xref\n0 {objets.Count + 1}\n0000000000 65535 f \n");
            foreach (var p in positions) sb.Append(p.ToString("D10", CultureInfo.InvariantCulture)).Append(" 00000 n \n");
            sb.Append(CultureInfo.InvariantCulture, $"trailer\n<< /Size {objets.Count + 1} /Root 1 0 R >>\nstartxref\n")
              .Append(xref.ToString("D10", CultureInfo.InvariantCulture)).Append("\n%%EOF\n");
            return Latin1(sb.ToString());
        };
    }

    /// <summary>Un PostScript d'une page qui imprime le texte (Helvetica recodee ISO Latin 1 : « é » ; pas de tiret long),
    /// complete par des lignes de commentaire avant « %%EOF ».</summary>
    private static byte[] PostScript(int taille)
    {
        var tete = Latin1(
            "%!PS-Adobe-3.0\n%%Title: Document anonymise\n%%Pages: 1\n%%EndComments\n" +
            "/Helvetica findfont dup length dict begin {1 index /FID ne {def} {pop pop} ifelse} forall " +
            "/Encoding ISOLatin1Encoding def currentdict end /Helvetica-Latin1 exch definefont pop\n" +
            "/Helvetica-Latin1 findfont 18 scalefont setfont 72 760 moveto (Document anonymis\\351 - copie de travail) show\nshowpage\n");
        var fin = "%%EOF\n"u8;
        if (taille < tete.Length + fin.Length) return Texte(taille, false, [], "%!PS"u8);
        var b = new byte[taille];
        tete.CopyTo(b, 0);
        Commentaires(b.AsSpan(tete.Length, taille - tete.Length - fin.Length));
        fin.CopyTo(b.AsSpan(taille - fin.Length));
        return b;
    }

    private static byte[] Latin1(string s) => Encoding.Latin1.GetBytes(s);

    // ------------------------------------------------------------------ images blanches d'un point

    /// <summary>Une page d'un TIFF fictif : son IFD (9 champs), le renvoi a la suivante, son point blanc et un octet qui garde
    /// l'IFD suivante sur un mot (TIFF 6.0, section 2).</summary>
    private const int TiffParPage = 2 + 9 * 12 + 4 + 2;

    /// <summary>TIFF petit-boutiste de <paramref name="pages"/> pages (une IFD par page, chainees), chacune 1 x 1, niveaux de
    /// gris 8 bits, point blanc ; 8 + 116 octets par page.</summary>
    private static byte[] Tiff(int pages = 1)
    {
        var b = new byte[8 + pages * TiffParPage];
        "II*\0"u8.CopyTo(b);
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(4), 8);
        for (var p = 0; p < pages; p++)
        {
            var ifd = 8 + p * TiffParPage;
            var point = ifd + 2 + 9 * 12 + 4;
            BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(ifd), 9);
            (ushort Tag, ushort Type, uint Valeur)[] champs =
                [(256, 3, 1), (257, 3, 1), (258, 3, 8), (259, 3, 1), (262, 3, 1), (273, 4, (uint)point), (277, 3, 1), (278, 3, 1), (279, 4, 1)];
            for (var i = 0; i < champs.Length; i++)
            {
                var e = b.AsSpan(ifd + 2 + i * 12);
                BinaryPrimitives.WriteUInt16LittleEndian(e, champs[i].Tag);
                BinaryPrimitives.WriteUInt16LittleEndian(e[2..], champs[i].Type);
                BinaryPrimitives.WriteUInt32LittleEndian(e[4..], 1);
                if (champs[i].Type == 3) BinaryPrimitives.WriteUInt16LittleEndian(e[8..], (ushort)champs[i].Valeur);
                else BinaryPrimitives.WriteUInt32LittleEndian(e[8..], champs[i].Valeur);
            }
            BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(ifd + 2 + 9 * 12), p + 1 < pages ? (uint)(ifd + TiffParPage) : 0);
            b[point] = 0xFF;
        }
        return b;
    }

    /// <summary>Le nombre de pages d'un TIFF : ses IFD, chainees depuis l'en-tete (petit- ou gros-boutiste). Une chaine qui sort du
    /// fichier ou boucle s'arrete aux pages deja lues ; null s'il n'y en a aucune.</summary>
    private static int? PagesTiff(byte[] d)
    {
        if (d.Length < 8) return null;
        var petit = d[0] == (byte)'I';
        uint U32(long o) => petit ? BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan((int)o)) : BinaryPrimitives.ReadUInt32BigEndian(d.AsSpan((int)o));
        int U16(long o) => petit ? BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan((int)o)) : BinaryPrimitives.ReadUInt16BigEndian(d.AsSpan((int)o));
        var pages = 0;
        var vues = new HashSet<long>();
        for (long ifd = U32(4); ifd != 0 && ifd + 2 <= d.Length && vues.Add(ifd);)
        {
            var suivante = ifd + 2 + 12L * U16(ifd);
            if (suivante + 4 > d.Length) break;
            pages++;
            ifd = U32(suivante);
        }
        return pages == 0 ? null : pages;
    }

    /// <summary>PNG 1 x 1 gris blanc ; le remplissage est le texte d'un morceau « tEXt » (Comment), avant IEND.</summary>
    private static byte[] Png(int taille)
    {
        using var zlib = new MemoryStream();
        using (var z = new ZLibStream(zlib, CompressionLevel.Optimal, leaveOpen: true)) z.Write([0x00, 0xFF]);
        var ihdr = new byte[13];
        BinaryPrimitives.WriteUInt32BigEndian(ihdr, 1);
        BinaryPrimitives.WriteUInt32BigEndian(ihdr.AsSpan(4), 1);
        ihdr[8] = 8;
        var debut = new List<byte>([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        debut.AddRange(Morceau("IHDR", ihdr));
        debut.AddRange(Morceau("IDAT", zlib.ToArray()));
        var iend = Morceau("IEND", []);
        var cle = Latin1("Comment\0" + TexteFictifAscii);
        var sansTexte = debut.Count + iend.Length;
        if (taille < sansTexte + 12 + cle.Length) return Rempli([.. debut, .. iend], taille, [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        var texte = new byte[taille - sansTexte - 12];
        texte.AsSpan().Fill((byte)' ');
        cle.CopyTo(texte, 0);
        return [.. debut, .. Morceau("tEXt", texte), .. iend];
    }

    private static byte[] Morceau(string type, byte[] donnees)
    {
        var b = new byte[12 + donnees.Length];
        BinaryPrimitives.WriteUInt32BigEndian(b, (uint)donnees.Length);
        Encoding.ASCII.GetBytes(type).CopyTo(b, 4);
        donnees.CopyTo(b, 8);
        BinaryPrimitives.WriteUInt32BigEndian(b.AsSpan(8 + donnees.Length), Crc32(b.AsSpan(4, 4 + donnees.Length)));
        return b;
    }

    /// <summary>
    /// JPEG de base 8 x 8 gris blanc, ecrit a la main : quantification a 1, un seul code de Huffman par table -- DC de
    /// categorie 10 (coefficient 1016 = 8 x 127, le blanc decale de -128), AC fin de bloc. Donnees : 0 1111111000 0, puis
    /// des 1 jusqu'a l'octet (0x7F 0x0F).
    /// </summary>
    private static byte[] Jpeg()
    {
        var b = new List<byte> { 0xFF, 0xD8 };
        b.AddRange([0xFF, 0xDB, 0x00, 0x43, 0x00]);
        b.AddRange(Enumerable.Repeat((byte)1, 64));
        b.AddRange([0xFF, 0xC0, 0x00, 0x0B, 0x08, 0x00, 0x08, 0x00, 0x08, 0x01, 0x01, 0x11, 0x00]);
        b.AddRange([0xFF, 0xC4, 0x00, 0x14, 0x00, 0x01, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0x0A]);
        b.AddRange([0xFF, 0xC4, 0x00, 0x14, 0x10, 0x01, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0x00]);
        b.AddRange([0xFF, 0xDA, 0x00, 0x08, 0x01, 0x01, 0x00, 0x00, 0x3F, 0x00]);
        b.AddRange([0x7F, 0x0F]);
        b.AddRange([0xFF, 0xD9]);
        return [.. b];
    }

    /// <summary>GIF89a 1 x 1, palette blanc et noir, point blanc ; 35 octets.</summary>
    private static byte[] Gif() =>
    [
        0x47, 0x49, 0x46, 0x38, 0x39, 0x61, 0x01, 0x00, 0x01, 0x00, 0x80, 0x00, 0x00, 0xFF, 0xFF, 0xFF, 0x00, 0x00, 0x00,
        0x2C, 0x00, 0x00, 0x00, 0x00, 0x01, 0x00, 0x01, 0x00, 0x00, 0x02, 0x02, 0x44, 0x01, 0x00, 0x3B,
    ];

    /// <summary>BMP 1 x 1, 24 bits, point blanc ; la taille du fichier (en tete) est la taille demandee.</summary>
    private static byte[] Bmp(int taille)
    {
        if (taille < 58) return Rempli([], taille, "BM"u8);
        var b = new byte[taille];
        "BM"u8.CopyTo(b);
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(2), (uint)taille);
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(10), 54);
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(14), 40);
        BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(18), 1);
        BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(22), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(26), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(28), 24);
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(34), 4);
        BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(38), 2835);
        BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(42), 2835);
        b[54] = b[55] = b[56] = 0xFF;
        return b;
    }

    // ------------------------------------------------------------------ ZIP

    private const string NomDansZip = "document-anonyme.txt";

    /// <summary>
    /// Une archive ZIP d'un fichier texte non compresse (« document-anonyme.txt » : le texte, puis des espaces jusqu'a la
    /// taille). Trop petite pour un fichier : une archive vide dont le commentaire remplit ; plus petite encore : la
    /// signature puis des zeros.
    /// </summary>
    private static byte[] Zip(int taille)
    {
        var nom = Encoding.ASCII.GetBytes(NomDansZip);
        var cadre = 30 + nom.Length + 46 + nom.Length + 22;
        if (taille < cadre)
        {
            if (taille < 22 || taille - 22 > ushort.MaxValue) return Rempli([], taille, [0x50, 0x4B, 0x03, 0x04]);
            var vide = new byte[taille];
            vide.AsSpan(22).Fill((byte)' ');
            BinaryPrimitives.WriteUInt32LittleEndian(vide, 0x06054B50);
            BinaryPrimitives.WriteUInt16LittleEndian(vide.AsSpan(20), (ushort)(taille - 22));
            return vide;
        }
        var contenu = new byte[taille - cadre];
        contenu.AsSpan().Fill((byte)' ');
        var texte = Encoding.UTF8.GetBytes(TexteFictif + "\r\n");
        texte.AsSpan(0, Math.Min(texte.Length, contenu.Length)).CopyTo(contenu);
        return EcrireZip([Stocke(NomDansZip, contenu)], 0);
    }

    // ------------------------------------------------------------------ CRC-32 (ZIP, PNG)

    private static readonly uint[] TableCrc = [.. Enumerable.Range(0, 256).Select(n =>
    {
        var c = (uint)n;
        for (var k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1;
        return c;
    })];

    public static uint Crc32(ReadOnlySpan<byte> donnees)
    {
        var c = 0xFFFFFFFFu;
        foreach (var o in donnees) c = TableCrc[(c ^ o) & 0xFF] ^ (c >> 8);
        return c ^ 0xFFFFFFFFu;
    }
}
