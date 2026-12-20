using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.EcransGeneres;

namespace RigV3.Serveur.Socle.Editions;

/// <summary>Les pièces de la minute, après la fusion des champs. RIG v2, TemplateDocumentREDA.cs:165-186,571-590
/// et GenerationReda.cs (batch):1024-1045,1519-1549. Le drapeau de numérisation commande les DataMatrix
/// indépendamment des annexes. Une pièce liée introuvable est une erreur, pas une minute sans pièces.</summary>
public static class PiecesMinuteReda
{
    public static async Task<(AnnexesMinuteReda? Annexes, string? Motif)> LireAsync(
        SqlConnection cn, int decision, int instance, string role, string repertoire,
        Func<string, Task<string?>> reglage, CancellationToken ct)
    {
        if (await reglage("REDA_PRINT_PIECES_NUM") != "1") return (null, null);

        // VidigedDJ.cs:99-100. Un lien par pièce, même si plusieurs éditions référencent son GUID.
        // Seuls les octets repris dans la base du greffe sont utilisables, jamais un chemin ou un service VidiGED.
        var pieces = new List<byte[]>();
        await using var cmd = new SqlCommand("""
            SELECT l.VGDDJ_NUM_ORDRE, l.VGDDJ_GUID_DOCUMENT,
                   CASE WHEN EXISTS (SELECT 1 FROM v2.VIDIGED_INDEX x WHERE x.VGIDX_GUID_DOCUMENT=l.VGDDJ_GUID_DOCUMENT)
                        THEN 1 ELSE 0 END, g.GDRG_NOM_FICHIER, g.GDRG_FICHIER, g.GDRG_FICHIER_PDF
            FROM v2.VIDIGED_DJ l
            OUTER APPLY (
                SELECT TOP (1) GDRG_NOM_FICHIER, GDRG_FICHIER,
                       CASE WHEN GDRG_FICHIER IS NULL OR GDRG_DATE_FICHIER_PDF > GDRG_DATE_ARCHIVAGE
                            THEN CONVERT(varbinary(max), GDRG_FICHIER_PDF) END AS GDRG_FICHIER_PDF
                FROM v2.GED_RIG
                WHERE GDRG_GUID_VIDIGED=l.VGDDJ_GUID_DOCUMENT AND GDRG_BASE_VIDIGED='JUDICIAIRE'
                  AND (GDRG_FICHIER IS NOT NULL OR GDRG_FICHIER_PDF IS NOT NULL)
                ORDER BY GDRG_DATE_ARCHIVAGE DESC, GDRG_ID_GED_RIG DESC
            ) g
            WHERE l.VGDDJ_ID_DCJDC=@decision AND l.VGDDJ_ID_INSTN=@instance
            ORDER BY l.VGDDJ_NUM_ORDRE, l.VGDDJ_ID_VGDDJ
            """, cn);
        cmd.Parameters.AddWithValue("@decision", decision);
        cmd.Parameters.AddWithValue("@instance", instance);
        await using (var r = await cmd.ExecuteReaderAsync(ct))
        {
            while (await r.ReadAsync(ct))
            {
                var piece = $"La pièce numérisée n° {r[0]} de la minute";
                if (r.IsDBNull(1) || r.GetGuid(1) == Guid.Empty || r.GetInt32(2) == 0)
                    return (null, $"{piece} est absente de l’index judiciaire. Vérifiez son lien avec la décision.");
                var pdf = r[5] as byte[];
                if (pdf is null && r[4] is byte[] archive)
                {
                    pdf = FichierGed.Extraire(archive, r[3] as string ?? "", out var motif);
                    if (pdf is null) return (null, $"{piece} ne s’ouvre pas. {motif}");
                }
                if (pdf is null || !pdf.AsSpan().StartsWith("%PDF-"u8))
                    return (null, $"{piece} n’a pas de PDF dans la base du greffe. Reprenez la pièce judiciaire avant de visualiser la minute.");
                pieces.Add(pdf);
            }
        }
        if (pieces.Count == 0) return (null, null);

        const string cle = "REDA_ANNEXE_NUMEROTATION_";
        var police = await reglage(cle + "POLICE");
        if (string.IsNullOrWhiteSpace(police) ||
            !int.TryParse(await reglage(cle + "TAILLE_POLICE"), CultureInfo.InvariantCulture, out var taille) || taille <= 0 ||
            !int.TryParse(await reglage(cle + "X") ?? "0", CultureInfo.InvariantCulture, out var x) ||
            !int.TryParse(await reglage(cle + "Y") ?? "0", CultureInfo.InvariantCulture, out var y))
            return (null, "Les réglages de numérotation des annexes REDA sont incomplets ou incorrects.");
        return (new AnnexesMinuteReda(pieces, $"{role} - {repertoire}/", x, y, police, taille), null);
    }
}
