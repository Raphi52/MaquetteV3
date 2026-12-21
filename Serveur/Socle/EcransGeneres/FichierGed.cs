using System.IO.Compression;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// LE FICHIER D'UN DOCUMENT DE LA GED, tel que les visionneuses de RIG v2 l'ouvrent. Plan « RIG v3 complet », lot 17, 28/11/2026 (Voir un
/// PDF, Voir une image) ; ces ecrans retires de main (4beff5fb, conv-2336), il est repris de l'historique tel quel, sans leur Document,
/// pour le document produit d'une edition (EditionsV2.DocumentAsync ; lot 5 du plan-0b5d53ce, 03/12/2026 : « Ouvrir » du tableau des
/// editions, decision du chef).
///
/// SOURCE (ancien RIG) :
///   - GDRG_FICHIER est l'archive du document : GedRig.GetFile (RigMetier\Divers\GedRig.cs:620-629) l'ecrit sur le disque, la
///     decompresse si c'est un ZIP ou un 7Z, et sinon la prend telle quelle (UncompressZip, :528-552 : « il se peut que ce ne soit pas un
///     zip, mais directement le fichier ») ; puis FindFile (:855-891) y choisit le fichier : celui de GDRG_NOM_FICHIER, sinon le premier
///     qui repond, dans l'ordre, a maquette.html, facture.xml, *.html, *.doc, *.rtf, *.xml, *.rpt, *.* (Directory.GetFiles du seul
///     repertoire racine, :846-853) ;
///   - pour un PDF, le service de fichiers sert d'abord la version PDF en cache, GDRG_FICHIER_PDF, si elle est plus recente que
///     l'archivage (Outils\Exe\SERVICES\ServiceFichiers\METIER\GedRig.cs:60-74 : GDRG_DATE_FICHIER_PDF > GDRG_DATE_ARCHIVAGE), et sinon
///     l'archive.
/// La V3 ne lit rien hors de la base : un document sans archive mais avec sa version PDF montre celle-ci (la V2 irait chercher dans
/// VidiGED, ServiceFichiers\METIER\GedRig.cs:86-96, une base externe). Le format se reconnait aux premiers octets du fichier (Type,
/// plus bas).
/// </summary>
internal static class FichierGed
{
    /// <summary>Les motifs de FindFile, dans son ordre (GedRig.cs:879-887), apres GDRG_NOM_FICHIER.</summary>
    private static readonly string[] Motifs = ["maquette.html", "facture.xml", "*.html", "*.doc", "*.rtf", "*.xml", "*.rpt", "*.*"];

    /// <summary>Le fichier de l'archive <paramref name="archive"/> (GDRG_FICHIER) : decompresse et choisi comme GedRig.GetFile, ou tel
    /// quel s'il n'est pas une archive. Null : <paramref name="motif"/> dit pourquoi (un 7Z, que la V3 ne decompresse pas ; une archive
    /// illisible ou vide -- « Aucun fichier trouvé dans le .zip », GedRig.cs:572).</summary>
    internal static byte[]? Extraire(byte[] archive, string nomFichier, out string? motif)
    {
        motif = null;
        if (Commence(archive, [0x37, 0x7A, 0xBC, 0xAF, 0x27, 0x1C]))
        {
            motif = "Le fichier de la GED est une archive 7-Zip, que RIG v3 ne décompresse pas.";
            return null;
        }
        if (!Commence(archive, "PK\x03\x04"u8) && !Commence(archive, "PK\x05\x06"u8)) return archive;
        try
        {
            using var zip = new ZipArchive(new MemoryStream(archive), ZipArchiveMode.Read);
            var choisi = Choisi(zip, nomFichier);
            if (choisi is null)
            {
                motif = "Aucun fichier trouvé dans le .zip";
                return null;
            }
            using var flux = choisi.Open();
            using var copie = new MemoryStream();
            flux.CopyTo(copie);
            return copie.ToArray();
        }
        catch (InvalidDataException e)
        {
            motif = $"L'archive du document est illisible ({e.Message}).";
            return null;
        }
    }

    /// <summary>
    /// L'archive <paramref name="archive"/> dont le fichier que <see cref="Extraire"/> choisit est remplace par <paramref name="fichier"/>, les autres
    /// gardes tels quels ; un fichier qui n'est pas une archive est remplace entier. Null : <paramref name="motif"/> dit pourquoi (memes cas
    /// qu'Extraire). Le suivi des documents produits y ecrit une page pivotee (SED-013, Serveur/Socle/Editions/Suivi).
    /// </summary>
    internal static byte[]? Remplacer(byte[] archive, string nomFichier, byte[] fichier, out string? motif)
    {
        if (Extraire(archive, nomFichier, out motif) is null) return null;
        if (!Commence(archive, "PK\x03\x04"u8) && !Commence(archive, "PK\x05\x06"u8)) return fichier;
        var copie = new MemoryStream();
        copie.Write(archive);
        using (var zip = new ZipArchive(copie, ZipArchiveMode.Update, leaveOpen: true))
        {
            var choisi = Choisi(zip, nomFichier)!;
            var nom = choisi.FullName;
            choisi.Delete();
            using var flux = zip.CreateEntry(nom, CompressionLevel.Optimal).Open();
            flux.Write(fichier);
        }
        return copie.ToArray();
    }

    /// <summary>Le fichier que GedRig.FindFile choisit dans le repertoire racine de l'archive (ordre de Directory.GetFiles : alphabetique, sans
    /// casse) : celui de GDRG_NOM_FICHIER, sinon le premier qui repond aux <see cref="Motifs"/> ; null s'il n'y en a aucun.</summary>
    private static ZipArchiveEntry? Choisi(ZipArchive zip, string nomFichier)
    {
        var racine = zip.Entries.Where(e => e.Name.Length > 0 && e.FullName == e.Name)
                                .OrderBy(e => e.Name, StringComparer.OrdinalIgnoreCase).ToList();
        return (nomFichier.Trim().Length > 0 ? racine.FirstOrDefault(e => e.Name.Equals(nomFichier.Trim(), StringComparison.OrdinalIgnoreCase)) : null)
               ?? Motifs.Select(m => racine.FirstOrDefault(e => Repond(e.Name, m))).FirstOrDefault(e => e is not null);
    }

    /// <summary>Le type MIME d'un fichier, reconnu a ses premiers octets ; null pour un format qu'aucune visionneuse n'ouvre.</summary>
    internal static string? Type(byte[] octets) =>
        Commence(octets, "%PDF"u8) ? "application/pdf"
        : Commence(octets, [0x49, 0x49, 0x2A, 0x00]) || Commence(octets, [0x4D, 0x4D, 0x00, 0x2A]) ? "image/tiff"
        : Commence(octets, [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]) ? "image/png"
        : Commence(octets, [0xFF, 0xD8, 0xFF]) ? "image/jpeg"
        : Commence(octets, "GIF87a"u8) || Commence(octets, "GIF89a"u8) ? "image/gif"
        : Commence(octets, "BM"u8) ? "image/bmp"
        : null;

    private static bool Repond(string nom, string motif) => motif switch
    {
        "*.*" => true,
        _ when motif.StartsWith("*.", StringComparison.Ordinal) => nom.EndsWith(motif[1..], StringComparison.OrdinalIgnoreCase),
        _ => nom.Equals(motif, StringComparison.OrdinalIgnoreCase),
    };

    private static bool Commence(byte[] octets, ReadOnlySpan<byte> signature) => octets.AsSpan().StartsWith(signature);
}
