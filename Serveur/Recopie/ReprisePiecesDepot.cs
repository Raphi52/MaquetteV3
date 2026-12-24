using System.Data;
using System.Security.Cryptography;
using Microsoft.Data.SqlClient;
using PdfSharp.Pdf.IO;
using RigV3.Serveur.Socle.EcransGeneres;

namespace RigV3.Serveur.Recopie;

/// <summary>La recopie conserve le GUID de la pièce de l'acte (rcs.ActeDepose.GuidDocument) et GED_RIG, y compris les références sans octets.
/// Complément hors ligne depuis l'export de test du greffe (GUID.pdf, comme OracleV2/SocleInpi.cs).
/// Aucun chemin de l'ancienne GED n'est consulté pendant la transmission.</summary>
public static class ReprisePiecesDepot
{
    public sealed record Bilan(int Ajoutees, int DejaPresentes, int Absentes);

    public static async Task<Bilan> ReprendreAsync(SqlConnection v3, string greffe, string racine, CancellationToken ct)
    {
        if (greffe.Length != 4 || !greffe.All(char.IsAsciiDigit))
            throw new ArgumentException("Code greffe attendu sur quatre chiffres.", nameof(greffe));
        var dossier = Path.Combine(Path.GetFullPath(racine), greffe, "DEPOT");
        if (!Directory.Exists(dossier)) throw new DirectoryNotFoundException($"Export DEPOT absent pour le greffe {greffe}.");

        var actes = new List<(int Id, Guid Guid)>();
        await using (var cmd = new SqlCommand("""
            SELECT Id, GuidDocument FROM rcs.ActeDepose
            WHERE EtatInpi = '1' AND EstCommandable = 1 AND GuidDocument IS NOT NULL
            ORDER BY Id
            """, v3))
        await using (var r = await cmd.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct)) actes.Add((r.GetInt32(0), r.GetGuid(1)));

        int ajoutes = 0, presents = 0, absents = 0;
        foreach (var groupe in actes.GroupBy(a => a.Guid))
        {
            var guid = groupe.Key;
            var chemin = Path.Combine(dossier, $"{guid:D}.pdf");
            byte[]? source = File.Exists(chemin) ? await File.ReadAllBytesAsync(chemin, ct) : null;
            await using var tx = (SqlTransaction)await v3.BeginTransactionAsync(IsolationLevel.Serializable, ct);
            var pdf = await LireGedAsync(v3, tx, guid, ct);
            if (source is not null && pdf is not null && !pdf.AsSpan().SequenceEqual(source))
                throw new InvalidDataException($"Acte {groupe.First().Id} : le PDF de l’export diffère de la pièce déjà reprise.");
            var contenu = pdf ?? source;
            if (contenu is null) { absents++; continue; }
            foreach (var acte in groupe)
                await VerifierAsync(v3, tx, acte.Id, guid, contenu, ct);
            if (pdf is null)
            {
                await using var cmd = new SqlCommand("""
                    INSERT v2.GED_RIG (GDRG_NUM_DOCUMENT, GDRG_GUID_VIDIGED, GDRG_BASE_VIDIGED, GDRG_EXTENSION,
                        GDRG_NOM_FICHIER, GDRG_FICHIER, GDRG_DATE_ARCHIVAGE, GDRG_LOGIN_NT_ARCHIVAGE, GDRG_VIDIGED_X, GDRG_REFERENCE)
                    VALUES (CONVERT(varchar(36),NEWID()), @guid, 'DEPOT', 'pdf', @nom, @pdf, GETDATE(), 'ReprisePiecesDepot', 0,
                        'ACTE_DEPOSE.ACTDP_GUID_VIDIGED')
                    """, v3, tx);
                cmd.Parameters.AddWithValue("@guid", guid);
                cmd.Parameters.AddWithValue("@nom", Path.GetFileName(chemin));
                cmd.Parameters.Add("@pdf", SqlDbType.VarBinary, -1).Value = contenu;
                await cmd.ExecuteNonQueryAsync(ct);
                ajoutes++;
            }
            else presents++;
            await tx.CommitAsync(ct);
        }
        return new(ajoutes, presents, absents);
    }

    /// <summary>Une seule pièce par GUID et greffe. Un nom de fichier n'est jamais une clé de recherche.</summary>
    internal static async Task<byte[]?> LireGedAsync(SqlConnection v3, SqlTransaction? tx, Guid guid, CancellationToken ct, string baseGed = "DEPOT")
    {
        await using var cmd = new SqlCommand("""
            SELECT GDRG_NOM_FICHIER, GDRG_FICHIER,
                   CASE WHEN GDRG_FICHIER IS NULL OR GDRG_DATE_FICHIER_PDF > GDRG_DATE_ARCHIVAGE
                        THEN CONVERT(varbinary(max), GDRG_FICHIER_PDF) END
            FROM v2.GED_RIG
            WHERE GDRG_GUID_VIDIGED = @guid AND GDRG_BASE_VIDIGED = @base
              AND (GDRG_FICHIER IS NOT NULL OR GDRG_FICHIER_PDF IS NOT NULL)
            """, v3, tx);
        cmd.Parameters.AddWithValue("@guid", guid);
        cmd.Parameters.AddWithValue("@base", baseGed);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        byte[]? pdf = null;
        while (await r.ReadAsync(ct))
        {
            var octets = r[2] as byte[];
            if (octets is null && r[1] is byte[] archive)
                octets = FichierGed.Extraire(archive, r[0] as string ?? "", out var motif) ?? throw new InvalidDataException(motif);
            if (octets is null || pdf is not null && !pdf.AsSpan().SequenceEqual(octets))
                throw new InvalidDataException($"Plusieurs contenus incompatibles pour la même pièce {baseGed}.");
            pdf = octets;
        }
        return pdf;
    }

    public static async Task<(byte[] Pdf, bool Garde)> LireAsync(SqlConnection v3, int acte, Guid guid, CancellationToken ct)
    {
        var pdf = await LireGedAsync(v3, null, guid, ct)
            ?? throw new InvalidDataException($"Acte {acte} : PDF absent de la GED du greffe. Reprenez la pièce DEPOT.");
        return (pdf, await VerifierAsync(v3, null, acte, guid, pdf, ct));
    }

    private static async Task<bool> VerifierAsync(SqlConnection v3, SqlTransaction? tx, int acte, Guid guid, byte[] pdf, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            SELECT TailleDocument, EmpreinteMd5, AvecPageGarde FROM rcs.ActeDepose
            WHERE Id = @acte AND GuidDocument = @guid
            """, v3, tx);
        cmd.Parameters.AddWithValue("@acte", acte);
        cmd.Parameters.AddWithValue("@guid", guid);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct) || guid == Guid.Empty)
            throw new InvalidDataException($"Acte {acte} : la référence de la pièce DEPOT ne correspond pas.");
        var garde = r[2] is true;
        // Edi/Exe/EdiBatch/ArchivageGed/ACTE_DEPOSE.cs:183-184,312 : empreinte V2 du PDF intégral avant retrait de la garde.
        var empreinte = (r[1] as string)?.Trim();
        var taille = r.IsDBNull(0) ? 0 : Convert.ToInt64(r[0]);
        if (taille > 0 && taille != pdf.LongLength
            || !string.IsNullOrEmpty(empreinte) && !empreinte.Equals(Convert.ToHexString(MD5.HashData(pdf)), StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"Acte {acte} : taille ou empreinte du PDF différente de l’original.");
        if (!pdf.AsSpan().StartsWith("%PDF-"u8) || pdf.AsSpan().LastIndexOf("%%EOF"u8) < 0)
            throw new InvalidDataException($"Acte {acte} : PDF corrompu ou tronqué.");
        using var document = PdfReader.Open(new MemoryStream(pdf), PdfDocumentOpenMode.Import);
        if (document.PageCount <= (garde ? 1 : 0))
            throw new InvalidDataException($"Acte {acte} : aucune page utile dans le PDF.");
        return garde;
    }
}
