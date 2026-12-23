using System.Globalization;
using System.IO.Compression;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.Editions;

/// <summary>
/// LE CIRCUIT DU DOCUMENT DE LA V3 (lot 5 du plan-e7d4ca9f, 21/12/2026) : une edition que la V3 fabrique depuis sa base (<see cref="MaquettesV3"/>)
/// est RANGEE dans la GED de la base du greffe (v2.GED_RIG) et LIEE a sa demande d'edition (DMNED_NUM_DOCUMENT_EDITION = GDRG_NUM_DOCUMENT), comme
/// le service d'edition de RIG v2 le fait a la generation ; « Visualiser » la relit ensuite dans la GED (EditionsV2.DocumentAsync), sans la refaire.
///
/// SOURCE (ancien RIG) : la generation du service d'edition, PlugIn_G (RigEditionLot2\Generation\PlugIn_G.cs:96-108) :
///   - le plug-in fabrique le fichier puis DemandeEdition.SetFichierEdition (RigMetier\Edition\DemandeEdition.cs:865-876) le range par
///     GedRig.CreateGedRig (RigMetier\Divers\GedRig.cs:164-229) : une ligne neuve de GED_RIG, GDRG_NUM_DOCUMENT un GUID neuf (:51), le fichier
///     ZIPPE seul dans GDRG_FICHIER sous son nom (ZipFile, :188-229), GDRG_NOM_FICHIER et GDRG_EXTENSION tires du nom (:858-859), l'application,
///     le login et l'instant d'archivage (:50-54) ; puis DMNED_NUM_DOCUMENT_EDITION recoit ce GUID (:872) ;
///   - la minute REDA (PlugIn_G_REDA_EDITION.cs:31-40) : TemplateDocumentREDA.GenererEditionREDA range le .doc « $doc_&lt;instance&gt;_&lt;decision&gt;.doc »
///     par FichierREDA.FileAddNew (RigReda\Internal\FichierREDA.cs:47-57, meme CreateGedRig) ; ses lignes de RIG_DEV portent en plus
///     GDRG_REFERENCE = « DEMANDE_EDITION.DMNED_NUM_DOCUMENT_EDITION » (lu le 21/12/2026 : editions 4431442, 4431329, 4431259) ;
///   - la phase : OutilsGeneral.SetPhaseGenere (RigEditionLot2\OutilsGeneral\OutilsGeneral.cs:74-84) -- G si l'edition s'affiche avant impression
///     (DMNED_AFF_AVANT_IMPRESSION), sinon P si elle s'imprime (DMNED_IMPRESSION), sinon E.
/// Forme lue dans RIG_DEV le 21/12/2026 (factures 4438938, 4445880, 4446124 ; Kbis 4450991, 4450986, 4450386) : GDRG_FICHIER une archive ZIP d'UNE
/// entree nommee GDRG_NOM_FICHIER (« &lt;n&gt;_FACT_3_IMP.pdf », « &lt;n&gt;_KBISXML_1_PDF.pdf »), GDRG_EXTENSION « pdf », GDRG_REFERENCE nulle,
/// GDRG_VIDIGED_X 0.
///
/// L'IMPRESSION ET L'ENVOI RESTENT SIMULES : la V3 pose la phase que RIG v2 pose a la generation, et n'imprime ni n'envoie rien (une edition en P
/// attend l'impression, que la V3 ne fait pas).
///
/// ECARTS NOMMES (valeurs, pas forme) : GDRG_APPLICATION_ARCHIVAGE vaut <see cref="Application"/> (RIG v2 : « EditionLot2ExtractionXML », le nom
/// de son service) et GDRG_LOGIN_NT_ARCHIVAGE le compte Windows du serveur V3 (RIG v2 : « amiservice », celui de son service) ; GDRG_NB_PAGE reste
/// nul (RIG v2 ne le pose que sur une partie de ses factures : 4446124 oui, 4438938 et 4445880 non).
/// </summary>
public static class ProductionV3
{
    /// <summary>GDRG_APPLICATION_ARCHIVAGE des documents que la V3 range (35 caracteres au plus).</summary>
    public const string Application = "RigV3.Serveur";

    /// <summary>GDRG_REFERENCE d'une minute REDA rangee (les minutes de RIG_DEV la portent).</summary>
    public const string ReferenceEdition = "DEMANDE_EDITION.DMNED_NUM_DOCUMENT_EDITION";

    /// <summary>
    /// « Visualiser » une edition que RIG v2 n'a pas produite : la V3 la fabrique depuis sa base (<see cref="MaquettesV3.DocumentEditionAsync"/>)
    /// et la RANGE dans la GED de la base, liee a sa demande ; le prochain « Visualiser » la relit dans la GED. Une minute REDA arrive en paquet que le
    /// Word du poste assemble : elle n'est pas rangee ici, le poste renvoie le document assemble (<see cref="RangerMinuteAsync"/>). Un document sans
    /// contenu (le motif d'un refus) n'est pas range. Null : la V3 ne fabrique pas cette edition. <paramref name="maintenant"/> : l'heure du greffe
    /// recue de la route (SED-015 CA05) ; elle date le document et son rangement, jamais l'horloge du serveur.
    /// </summary>
    public static async Task<DocumentEdition?> ProduireAsync(SqlConnection baseGreffe, int idEdition, DateTime maintenant, CancellationToken ct)
    {
        var document = await MaquettesV3.DocumentEditionAsync(baseGreffe, idEdition, maintenant, ct);
        return document is null ? null : await RangerFabriqueAsync(baseGreffe, idEdition, document, maintenant, ct);
    }

    /// <summary>
    /// Range <paramref name="document"/>, que la V3 vient de fabriquer pour l'edition <paramref name="idEdition"/>, et le rend : le meme chemin pour
    /// <see cref="ProduireAsync"/> et pour l'avis d'admission de creance qu'ApercuEtatV2 fabrique (<see cref="MaquettesV3.DocumentAsync"/>, un etat
    /// FUSION_CRYSTAL que le service d'edition de RIG v2 genere et range comme les autres, PlugIn_G_FUSION_CRYSTAL.cs:45). Un document sans contenu
    /// (le motif d'un refus) ou un paquet de minute a assembler est rendu tel quel, sans rien ranger.
    /// </summary>
    public static async Task<DocumentEdition> RangerFabriqueAsync(SqlConnection baseGreffe, int idEdition, DocumentEdition document, DateTime maintenant,
                                                                  CancellationToken ct)
    {
        if (document is not { Contenu.Length: > 0 } || document.Type == PaquetMinuteReda.Type) return document;
        var rangee = await RangerAsync(baseGreffe, idEdition, document.Nom, document.Contenu, null, maintenant, ct);
        // Ce que RIG v2 ecrit en extrayant une inscription ou un etat d'endettement (mentions editees, date de l'etat), une fois le document range.
        if (!rangee.DejaProduite) await FluxInscriptions.ApresProductionAsync(baseGreffe, idEdition, maintenant, ct);
        // Deux « Visualiser » au meme instant : le second trouve l'edition deja liee et relit le document du premier.
        return rangee.DejaProduite ? await RelireAsync(baseGreffe, idEdition, document, ct) : document;
    }

    /// <summary>
    /// Range la minute REDA de l'edition <paramref name="idEdition"/>, que le Word du poste vient d'assembler depuis le paquet du serveur
    /// (Pont\AssemblageMinuteReda.cs) : seulement une minute (type JGTM, source DECISION_JUD) pas encore produite, et un document Word ou PDF dont
    /// le nom est celui que le serveur a donne (« $doc_&lt;instance&gt;_&lt;decision&gt;.doc », ou son .pdf quand des pieces y sont annexees). Rend le
    /// refus, ou null quand la minute est rangee (ou l'etait deja).
    /// </summary>
    public static async Task<string?> RangerMinuteAsync(SqlConnection baseGreffe, int idEdition, DocumentEdition minute, DateTime maintenant,
                                                        CancellationToken ct)
    {
        if (minute.Contenu is not { Length: > 0 } contenu) return "La minute assemblée est vide.";
        if (!EstWordOuPdf(contenu)) return "La minute assemblée n'est ni un document Word ni un PDF.";
        var attendue = await MinutesAudience.DocumentAsync(baseGreffe, idEdition, ct);
        if (attendue is null) return $"L'édition {idEdition} n'est pas une minute REDA à produire.";
        if (attendue.Type != PaquetMinuteReda.Type) return attendue.Motif ?? "La minute ne se prépare pas depuis la base du greffe.";
        var nom = Path.GetFileName(minute.Nom ?? "");
        if (!string.Equals(Path.GetFileNameWithoutExtension(nom), Path.GetFileNameWithoutExtension(attendue.Nom), StringComparison.Ordinal)
            || Path.GetExtension(nom).ToLowerInvariant() is not (".doc" or ".pdf"))
            return $"Le document « {nom} » n'est pas la minute « {attendue.Nom} » de l'édition {idEdition}.";
        await RangerAsync(baseGreffe, idEdition, nom, contenu, ReferenceEdition, maintenant, ct);
        return null;
    }

    /// <summary>Ce que <see cref="RangerAsync"/> a fait : le numero de GED lie a l'edition ; <paramref name="DejaProduite"/> quand une autre
    /// production l'avait liee avant (rien n'est alors ecrit).</summary>
    public sealed record Rangement(string NumeroDocument, bool DejaProduite);

    /// <summary>
    /// Range <paramref name="contenu"/> (le fichier <paramref name="nomFichier"/>) dans v2.GED_RIG et le lie a l'edition <paramref name="idEdition"/>,
    /// dans une transaction : la ligne de GED comme GedRig.CreateGedRig, DMNED_NUM_DOCUMENT_EDITION et la phase comme SetPhaseGenere. Une edition deja
    /// liee n'est pas touchee (son numero est rendu, <see cref="Rangement.DejaProduite"/>). GDRG_DATE_ARCHIVAGE = <paramref name="maintenant"/>,
    /// l'heure du greffe (SED-015 CA05).
    /// </summary>
    public static async Task<Rangement> RangerAsync(SqlConnection baseGreffe, int idEdition, string nomFichier, byte[] contenu, string? reference,
                                                    DateTime maintenant, CancellationToken ct)
    {
        var nom = Path.GetFileName(nomFichier);
        if (nom.Length == 0) throw new ArgumentException("Un document rangé en GED a un nom de fichier.", nameof(nomFichier));
        var extension = Path.GetExtension(nom).TrimStart('.').ToLowerInvariant();
        var numero = Guid.NewGuid().ToString("D").ToUpperInvariant();
        var login = Environment.UserName;
        await using var tx = (SqlTransaction)await baseGreffe.BeginTransactionAsync(ct);
        // L'edition, verrouillee : deux productions de la meme edition passent l'une apres l'autre.
        string? dejaLie;
        bool afficherAvant, imprimer;
        await using (var cmd = new SqlCommand("""
            SELECT CONVERT(varchar(64), DMNED_NUM_DOCUMENT_EDITION), ISNULL(DMNED_AFF_AVANT_IMPRESSION, 0), ISNULL(DMNED_IMPRESSION, 0)
            FROM v2.DEMANDE_EDITION WITH (UPDLOCK, HOLDLOCK) WHERE DMNED_ID_DMNED = @e
            """, baseGreffe, tx))
        {
            cmd.Parameters.AddWithValue("@e", idEdition);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct)) throw new InvalidOperationException($"Aucune édition ne porte l'identifiant {idEdition} dans la base du greffe.");
            dejaLie = r.IsDBNull(0) ? null : r.GetString(0).Trim();
            afficherAvant = Convert.ToBoolean(r.GetValue(1), CultureInfo.InvariantCulture);
            imprimer = Convert.ToBoolean(r.GetValue(2), CultureInfo.InvariantCulture);
        }
        if (dejaLie is { Length: > 0 })
        {
            await tx.RollbackAsync(ct);
            return new Rangement(dejaLie, true);
        }
        await using (var cmd = new SqlCommand("""
            INSERT INTO v2.GED_RIG (GDRG_NUM_DOCUMENT, GDRG_EXTENSION, GDRG_FICHIER, GDRG_APPLICATION_ARCHIVAGE, GDRG_LOGIN_NT_ARCHIVAGE,
                                    GDRG_DATE_ARCHIVAGE, GDRG_REFERENCE, GDRG_VIDIGED_X, GDRG_NOM_FICHIER)
            VALUES (@n, @x, @f, @a, @l, @d, @r, 0, @nom)
            """, baseGreffe, tx))
        {
            cmd.Parameters.AddWithValue("@n", numero);
            cmd.Parameters.AddWithValue("@x", Couper(extension, 10));
            cmd.Parameters.Add("@f", System.Data.SqlDbType.Image).Value = Zipper(nom, contenu);
            cmd.Parameters.AddWithValue("@a", Application);
            cmd.Parameters.AddWithValue("@l", Couper(login, 35));
            cmd.Parameters.AddWithValue("@d", maintenant);
            cmd.Parameters.AddWithValue("@r", (object?)reference ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@nom", Couper(nom, 160));
            await cmd.ExecuteNonQueryAsync(ct);
        }
        await using (var cmd = new SqlCommand(
            "UPDATE v2.DEMANDE_EDITION SET DMNED_NUM_DOCUMENT_EDITION = @n, DMNED_PHASE_TRAITEMENT = @p WHERE DMNED_ID_DMNED = @e", baseGreffe, tx))
        {
            cmd.Parameters.AddWithValue("@n", numero);
            cmd.Parameters.AddWithValue("@p", PhaseGeneree(afficherAvant, imprimer));
            cmd.Parameters.AddWithValue("@e", idEdition);
            await cmd.ExecuteNonQueryAsync(ct);
        }
        await tx.CommitAsync(ct);
        return new Rangement(numero, false);
    }

    /// <summary>La phase d'une edition generee (OutilsGeneral.SetPhaseGenere) : G si elle s'affiche avant impression, P si elle s'imprime, sinon E.</summary>
    public static string PhaseGeneree(bool afficherAvantImpression, bool imprimer) => afficherAvantImpression ? "G" : imprimer ? "P" : "E";

    /// <summary>Le fichier seul dans une archive ZIP, sous son nom (GedRig.ZipFile).</summary>
    public static byte[] Zipper(string nom, byte[] contenu)
    {
        using var memoire = new MemoryStream();
        using (var zip = new ZipArchive(memoire, ZipArchiveMode.Create, leaveOpen: true))
        using (var entree = zip.CreateEntry(nom, CompressionLevel.Optimal).Open())
            entree.Write(contenu);
        return memoire.ToArray();
    }

    private static async Task<DocumentEdition> RelireAsync(SqlConnection baseGreffe, int idEdition, DocumentEdition fabrique, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            SELECT g.GDRG_FICHIER, g.GDRG_NOM_FICHIER FROM v2.DEMANDE_EDITION AS de JOIN v2.GED_RIG AS g ON g.GDRG_NUM_DOCUMENT = de.DMNED_NUM_DOCUMENT_EDITION
            WHERE de.DMNED_ID_DMNED = @e
            """, baseGreffe);
        cmd.Parameters.AddWithValue("@e", idEdition);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct) || r.IsDBNull(0)) return fabrique;
        using var zip = new ZipArchive(new MemoryStream((byte[])r[0]));
        if (zip.Entries.Count != 1) return fabrique;
        using var flux = new MemoryStream();
        await using (var e = zip.Entries[0].Open()) await e.CopyToAsync(flux, ct);
        return new DocumentEdition(r.IsDBNull(1) ? fabrique.Nom : r.GetString(1).Trim(), fabrique.Type, flux.ToArray());
    }

    /// <summary>Un Word 97 (en-tete OLE D0 CF 11 E0), un Word .docx (ZIP) ou un PDF.</summary>
    private static bool EstWordOuPdf(byte[] o)
        => o.Length >= 4 && ((o[0] == 0xD0 && o[1] == 0xCF && o[2] == 0x11 && o[3] == 0xE0) || (o[0] == (byte)'P' && o[1] == (byte)'K')
                             || (o[0] == (byte)'%' && o[1] == (byte)'P' && o[2] == (byte)'D' && o[3] == (byte)'F'));

    private static string Couper(string s, int n) => s.Length > n ? s[..n] : s;
}
