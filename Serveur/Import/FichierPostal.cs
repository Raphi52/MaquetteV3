using System.Diagnostics;
using Microsoft.Data.SqlClient;

namespace RigV3.Serveur.Import;

/// <summary>
/// LA REPRISE DU FICHIER POSTAL (lot 12 du plan-9ec7f16d, 23/12/2026) : la base MEDIA_POSTE de RIG v2 (FIC_HEXCOM, FIC_HEXAVIA), lue seulement, dans ref.CommunePostale et
/// ref.VoiePostale (REF-112). Tout le fichier est remplace dans une transaction : La Poste le livre entier, et une reprise interrompue laisse l'ancien.
/// </summary>
public static class FichierPostal
{
    public sealed record Bilan(int Communes, int Voies, TimeSpan Duree);

    private const string Communes = """
        SELECT DISTINCT RTRIM(HXCOM_CPSTL) AS CodePostal, RTRIM(HXCOM_NCMAJ) AS Nom, RTRIM(HXCOM_INSEE) AS CodeInsee FROM dbo.FIC_HEXCOM
        WHERE HXCOM_CPSTL IS NOT NULL AND HXCOM_NCMAJ IS NOT NULL AND HXCOM_INSEE IS NOT NULL
        """;

    private const string Voies = """
        SELECT RTRIM(HXVIA_CODE_INSEE) AS CodeInsee, NULLIF(RTRIM(HXVIA_CODE_TYPE_VOIE), '') AS TypeVoie, RTRIM(HXVIA_NOM_VOIE_MIN) AS Nom FROM dbo.FIC_HEXAVIA
        WHERE HXVIA_CODE_INSEE IS NOT NULL AND HXVIA_NOM_VOIE_MIN IS NOT NULL
        """;

    /// <param name="source">Une connexion ouverte a MEDIA_POSTE.</param>
    /// <param name="baseV3">Une connexion ouverte a la base V3 du greffe, a jour des migrations.</param>
    public static async Task<Bilan> ReprendreAsync(SqlConnection source, SqlConnection baseV3, CancellationToken ct)
    {
        var duree = Stopwatch.StartNew();
        await using var tx = (SqlTransaction)await baseV3.BeginTransactionAsync(ct);
        await using (var vider = new SqlCommand("TRUNCATE TABLE ref.VoiePostale; TRUNCATE TABLE ref.CommunePostale;", baseV3, tx)) await vider.ExecuteNonQueryAsync(ct);
        var communes = await CopierAsync(source, baseV3, tx, Communes, "ref.CommunePostale", ct);
        var voies = await CopierAsync(source, baseV3, tx, Voies, "ref.VoiePostale", ct);
        // Un fichier vide effacerait le bon : la reprise est annulee.
        if (communes == 0 || voies == 0) throw new InvalidOperationException($"Fichier postal vide ({communes} communes, {voies} voies) : rien n'est remplacé.");
        await tx.CommitAsync(ct);
        return new Bilan(communes, voies, duree.Elapsed);
    }

    private static async Task<int> CopierAsync(SqlConnection source, SqlConnection cible, SqlTransaction tx, string sql, string table, CancellationToken ct)
    {
        await using var cmd = new SqlCommand(sql, source) { CommandTimeout = 600 };
        await using var r = await cmd.ExecuteReaderAsync(ct);
        using var copie = new SqlBulkCopy(cible, SqlBulkCopyOptions.TableLock, tx) { DestinationTableName = table, BatchSize = 0, BulkCopyTimeout = 0, EnableStreaming = true };
        for (var i = 0; i < r.FieldCount; i++) copie.ColumnMappings.Add(r.GetName(i), r.GetName(i));
        await copie.WriteToServerAsync(r, ct);
        return copie.RowsCopied;
    }
}
