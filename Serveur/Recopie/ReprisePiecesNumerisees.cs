using System.Data;
using System.Globalization;
using System.Text;
using Microsoft.Data.SqlClient;
using RigV3.Serveur.Socle.EcransGeneres;

namespace RigV3.Serveur.Recopie;

/// <summary>
/// LA REPRISE DES PIECES NUMERISEES DE RIG v2 DANS LA GED DE LA V3. Lot 1 du plan-e7d4ca9f (passe 4, 21/12/2026 : « affranchir la V3 de la
/// V2 »). La V3 lit une piece numerisee dans v2.GED_RIG de sa base par son GUID (Serveur/Socle/EcransGeneres/PiecesNumerisees.cs) ; cette
/// reprise y copie le fichier depuis VidiGED, la GED de RIG v2. C'est le SEUL endroit de la V3 qui ouvre une base VidiGED : la recopie et
/// la reprise au passage restent (decision du plan), l'execution ne la lit plus.
///
/// QUELLES PIECES : (1) les pieces de v2.VIDIGED_INDEX de la base V3 (ordonnances, requetes : la base JUDICIAIRE, comme
/// FichierVidiged.GetFichier, RigMetier\JUDICIAIRE\VidigedIndex.cs:336) ; (2) les lignes de v2.GED_RIG qui POINTENT un document VidiGED
/// sans le porter (GDRG_GUID_VIDIGED et GDRG_BASE_VIDIGED, GDRG_FICHIER vide : GedRig.CreateGedRigFromVidiged, GedRig.cs:231-234), dans
/// leur base. Une piece deja en GED avec son fichier n'est pas relue. Les actes DEPOT transmis a l'INPI ont leur reprise a part, depuis
/// l'export du greffe (ReprisePiecesDepot).
///
/// LE LECTEUR (repris de RIG v2 tel que l'executait TitreExecutoireV2 avant ce lot) : la base au catalogue commun.VIDIGED_BASE de la base
/// V3 (Base\migrations\REC-013_vidiged-base.sql, repris de COMMUN_RIG ; RigVidigedbase.GetRigVidigedbase), compte direct, mot de passe
/// dechiffre par RigStringTools.RigDecrypter (RigTools\TOOLS\RigStringTools.cs:79-96, cle CLE_CRYPTAGE_VIDIGED, RigVidiged.cs:18) ; la
/// requete CD / FORMAT_DOCUMENT / DOCUMENT / CODE_FORMAT_DOCUMENT du GUID (les non detruits d'abord ; la ligne dont l'extension est celle du
/// fichier source arrete la lecture), le fichier du support CD.CHEMIN lu a OFFSET + 71 sur LONGUEUR - 1 octets
/// (RigMetierService\Vidiged\VidiGedReadOnly.cs:57-111). Une ligne compressee ou un support illisible : la piece est ABSENTE (la V2 rend
/// null), nommee au bilan.
///
/// L'ECRITURE : une ligne v2.GED_RIG par piece (GDRG_GUID_VIDIGED, GDRG_BASE_VIDIGED, GDRG_FICHIER = le fichier tel quel), relue par
/// PiecesNumerisees et comparee octet par octet a ce que VidiGED a rendu, dans la meme transaction : un ecart annule la piece.
/// </summary>
public static class ReprisePiecesNumerisees
{
    /// <summary>CLE_CRYPTAGE_VIDIGED de RIG v2 (RigTools\TOOLS\RigVidiged.cs:18 ; RigMetierService\Vidiged\VidiGedReadOnly.cs:14).</summary>
    private const string CleCryptage = "Az5y2b9u3j4q4z1d54f5";

    /// <summary>La base des pieces de VIDIGED_INDEX (RIGVIDIGED.eBaseVidiged.JUDICIAIRE).</summary>
    public const string BaseJudiciaire = "JUDICIAIRE";

    /// <summary>L'auteur des lignes posees (GDRG_LOGIN_NT_ARCHIVAGE).</summary>
    public const string Auteur = "ReprisePiecesNumerisees";

    public sealed record Bilan(int Ajoutees, int DejaPresentes, IReadOnlyList<string> Absentes, IReadOnlyList<string> Refus)
    {
        public bool SansEcart => Refus.Count == 0;
    }

    /// <summary>Copie dans la GED de <paramref name="v3"/> les pieces numerisees du greffe <paramref name="greffe"/> qu'elle n'a pas.</summary>
    public static async Task<Bilan> ReprendreAsync(SqlConnection v3, string greffe, CancellationToken ct)
    {
        var aLire = new List<(Guid Guid, string Base)>();
        if (await ExisteAsync(v3, "v2.VIDIGED_INDEX", ct))
            await using (var cmd = new SqlCommand("SELECT DISTINCT TRY_CONVERT(uniqueidentifier, VGIDX_GUID_DOCUMENT) FROM v2.VIDIGED_INDEX WHERE VGIDX_GUID_DOCUMENT IS NOT NULL", v3))
            await using (var r = await cmd.ExecuteReaderAsync(ct))
                while (await r.ReadAsync(ct))
                    if (!r.IsDBNull(0)) aLire.Add((r.GetGuid(0), BaseJudiciaire));
        await using (var cmd = new SqlCommand("""
            SELECT DISTINCT TRY_CONVERT(uniqueidentifier, GDRG_GUID_VIDIGED), LTRIM(RTRIM(GDRG_BASE_VIDIGED)) FROM v2.GED_RIG
            WHERE GDRG_GUID_VIDIGED IS NOT NULL AND ISNULL(GDRG_BASE_VIDIGED, '') <> '' AND GDRG_FICHIER IS NULL AND GDRG_FICHIER_PDF IS NULL
            """, v3))
        await using (var r = await cmd.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct)) if (!r.IsDBNull(0)) aLire.Add((r.GetGuid(0), r.GetString(1)));

        var demandes = aLire.DistinctBy(p => p.Guid).ToList();
        var presentes = await PiecesNumerisees.EnGedAsync(v3, demandes.Select(p => p.Guid), ct);
        int ajoutees = 0;
        var absentes = new List<string>();
        var refus = new List<string>();
        foreach (var parBase in demandes.Where(p => !presentes.Contains(p.Guid)).GroupBy(p => p.Base, StringComparer.OrdinalIgnoreCase))
        {
            var (chaine, motif) = await CatalogueAsync(v3, greffe, parBase.Key, ct);
            if (chaine is null)
            {
                refus.Add(motif!);
                continue;
            }
            await using var vidiged = new SqlConnection(chaine);
            try { await vidiged.OpenAsync(ct); }
            catch (SqlException e)
            {
                refus.Add($"La base {parBase.Key} de la GED de RIG v2 du greffe {greffe} n'a pas pu être ouverte : {e.Message}");
                continue;
            }
            foreach (var (guid, nomBase) in parBase)
            {
                var (fichier, extension) = await LireAsync(vidiged, guid, ct);
                if (fichier is null)
                {
                    absentes.Add($"{nomBase} {guid:D}");
                    continue;
                }
                if (await EcrireAsync(v3, guid, nomBase, fichier, extension, ct) is { } ecart) refus.Add(ecart);
                else ajoutees++;
            }
        }
        return new Bilan(ajoutees, presentes.Count, absentes, refus);
    }

    /// <summary>Le fichier du document <paramref name="guid"/> d'une base VidiGED ouverte, comme RIG v2 le lit (VidiGedReadOnly.cs:57-111) :
    /// (octets, extension), ou (null, -) s'il n'y est pas, compresse ou illisible.</summary>
    public static async Task<(byte[]? Fichier, string Extension)> LireAsync(SqlConnection vidiged, Guid guid, CancellationToken ct)
    {
        string? chemin = null, extension = "";
        int offset = 0, longueur = 0;
        var compression = false;
        await using (var cmd = new SqlCommand("""
            SELECT CODE_FORMAT_DOCUMENT.EXTENSION, CD.CHEMIN, FORMAT_DOCUMENT.COMPRESSION, FORMAT_DOCUMENT.OFFSET, FORMAT_DOCUMENT.LONGUEUR,
                   DOCUMENT.NOM_DOC_SOURCE
            FROM CD
            INNER JOIN FORMAT_DOCUMENT ON CD.ID_CD = FORMAT_DOCUMENT.ID_CD
            INNER JOIN [DOCUMENT] ON FORMAT_DOCUMENT.ID_DOC = [DOCUMENT].ID_DOC
            INNER JOIN CODE_FORMAT_DOCUMENT ON FORMAT_DOCUMENT.CODE_FORMAT_DOCUMENT = CODE_FORMAT_DOCUMENT.CODE_FORMAT_DOCUMENT
            WHERE [DOCUMENT].GUID = @guid
            ORDER BY ISNULL(DATE_SUPPRESSION, GETDATE() + 1) DESC
            """, vidiged))
        {
            // Un texte simple, comme le litteral de RIG v2 (DBString.ToSQL) : un nvarchar convertirait la colonne de DOCUMENT, ligne par ligne.
            cmd.Parameters.Add(new SqlParameter("@guid", SqlDbType.VarChar, 40) { Value = guid.ToString("D") });
            await using var r = await cmd.ExecuteReaderAsync(ct);
            // VidiGedReadOnly.cs:80-96 : la derniere ligne lue, sauf celle dont l'extension est celle du fichier source, qui arrete la lecture.
            while (await r.ReadAsync(ct))
            {
                chemin = Convert.ToString(r["CHEMIN"], CultureInfo.InvariantCulture)?.Trim();
                offset = Convert.ToInt32(r["OFFSET"], CultureInfo.InvariantCulture) + 71;
                longueur = Convert.ToInt32(r["LONGUEUR"], CultureInfo.InvariantCulture) - 1;
                compression = r["COMPRESSION"] is bool c ? c : Convert.ToInt32(r["COMPRESSION"], CultureInfo.InvariantCulture) != 0;
                extension = (Convert.ToString(r["EXTENSION"], CultureInfo.InvariantCulture) ?? "").Trim().TrimStart('.');
                var source = Convert.ToString(r["NOM_DOC_SOURCE"], CultureInfo.InvariantCulture) ?? "";
                if (string.Equals("." + extension, Path.GetExtension(source), StringComparison.OrdinalIgnoreCase)) break;
            }
        }
        if (chemin is null || compression || longueur <= 0) return (null, "");
        try
        {
            await using var f = new FileStream(chemin, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            f.Seek(offset, SeekOrigin.Begin);
            var octets = new byte[longueur];
            await f.ReadExactlyAsync(octets, ct);
            return (octets, extension.ToLowerInvariant());
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or EndOfStreamException)
        {
            return (null, "");                                                                    // « Erreur de lecture » : null (:103-106)
        }
    }

    /// <summary>RigStringTools.RigDecrypter (RigTools\TOOLS\RigStringTools.cs:79-96) : chaque paire hexadecimale, XOR la cle.</summary>
    public static string? Dechiffrer(string chiffre)
    {
        if (string.IsNullOrEmpty(chiffre)) return null;
        var clair = new StringBuilder(chiffre.Length / 2);
        for (int i = 0, k = 0; i + 1 < chiffre.Length; i += 2, k++)
        {
            if (k == CleCryptage.Length) k = 0;
            clair.Append((char)(Convert.ToInt32(chiffre.Substring(i, 2), 16) ^ CleCryptage[k]));
        }
        return clair.ToString();
    }

    /// <summary>La chaine de la base <paramref name="nomBase"/> du greffe, lue au catalogue commun.VIDIGED_BASE de la base V3 ; ou le motif.</summary>
    private static async Task<(string? Chaine, string? Motif)> CatalogueAsync(SqlConnection v3, string greffe, string nomBase, CancellationToken ct)
    {
        if (!await ExisteAsync(v3, "commun.VIDIGED_BASE", ct))
            return (null, "Le catalogue des bases de la GED de RIG v2 (commun.VIDIGED_BASE, Base\\migrations\\REC-013_vidiged-base.sql) est absent de la base V3 : jouez ses migrations et la reprise commune.");
        await using var cmd = new SqlCommand("""
            SELECT TOP (1) VIDB_SERVEUR_BD, VIDB_NOMBASE_BD, VIDB_USER_DIRECT, VIDB_PWD_DIRECT FROM commun.VIDIGED_BASE
            WHERE VIDB_CODE_GREFFE = @g AND VIDB_NOM = @n ORDER BY VIDB_ID_VIDB
            """, v3);
        cmd.Parameters.AddWithValue("@g", greffe);
        cmd.Parameters.AddWithValue("@n", nomBase);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct))
            return (null, $"La base {nomBase} de la GED de RIG v2 du greffe {greffe} n'est pas au catalogue commun.VIDIGED_BASE (repris de COMMUN_RIG).");
        string T(int i) => r.IsDBNull(i) ? "" : Convert.ToString(r[i], CultureInfo.InvariantCulture)!.Trim();
        return (new SqlConnectionStringBuilder
        {
            DataSource = T(0), InitialCatalog = T(1), UserID = T(2), Password = Dechiffrer(T(3)) ?? "", ApplicationName = "RigV3.ReprisePiecesNumerisees",
            ApplicationIntent = ApplicationIntent.ReadOnly, TrustServerCertificate = true, ConnectTimeout = 15,
        }.ConnectionString, null);
    }

    /// <summary>Pose le fichier en GED, le relit par <see cref="PiecesNumerisees"/> et le compare ; null, ou l'ecart (rien n'est garde).</summary>
    private static async Task<string?> EcrireAsync(SqlConnection v3, Guid guid, string nomBase, byte[] fichier, string extension, CancellationToken ct)
    {
        await using var tx = (SqlTransaction)await v3.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        await using (var cmd = new SqlCommand("""
            INSERT v2.GED_RIG (GDRG_NUM_DOCUMENT, GDRG_GUID_VIDIGED, GDRG_BASE_VIDIGED, GDRG_EXTENSION, GDRG_NOM_FICHIER, GDRG_FICHIER,
                               GDRG_DATE_ARCHIVAGE, GDRG_LOGIN_NT_ARCHIVAGE, GDRG_VIDIGED_X, GDRG_REFERENCE)
            VALUES (CONVERT(varchar(36), NEWID()), @guid, @base, @ext, @nom, @fichier, GETDATE(), @auteur, 0, 'VIDIGED')
            """, v3, tx))
        {
            cmd.Parameters.AddWithValue("@guid", guid);
            cmd.Parameters.AddWithValue("@base", nomBase);
            cmd.Parameters.AddWithValue("@ext", extension.Length > 0 ? extension : "pdf");
            cmd.Parameters.AddWithValue("@nom", $"{guid:D}.{(extension.Length > 0 ? extension : "pdf")}");
            cmd.Parameters.Add("@fichier", SqlDbType.VarBinary, -1).Value = fichier;
            cmd.Parameters.AddWithValue("@auteur", Auteur);
            await cmd.ExecuteNonQueryAsync(ct);
        }
        var relu = await PiecesNumerisees.LireAsync(v3, tx, guid, ct);
        if (relu.Fichier is null || !relu.Fichier.AsSpan().SequenceEqual(fichier))
        {
            await tx.RollbackAsync(ct);
            return $"{nomBase} {guid:D} : la copie relue dans la GED de RIG V3 diffère du fichier de RIG v2 ({relu.Motif ?? $"{relu.Fichier?.Length ?? 0} octets contre {fichier.Length}"}).";
        }
        await tx.CommitAsync(ct);
        return null;
    }

    private static async Task<bool> ExisteAsync(SqlConnection cn, string table, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("SELECT OBJECT_ID(@t)", cn);
        cmd.Parameters.AddWithValue("@t", table);
        return await cmd.ExecuteScalarAsync(ct) is not (null or DBNull);
    }
}
