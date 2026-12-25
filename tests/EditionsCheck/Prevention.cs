using System.Globalization;
using Microsoft.Data.SqlClient;

// LES LIGNES QUE LA COPIE DE DEV N'A PAS PU PRENDRE (lot 5 du plan-30d57fd7, 24/12/2026). La V3 numerote ses propres lignes dans la copie de dev : quand un numero de RIG_DEV y est deja pris,
// « -Completer » ne peut plus y mettre la ligne d'origine, et l'edition qui l'imprime se compare a un autre dossier. Le banc met alors la ligne de RIG_DEV a la place, dans une transaction
// toujours annulee : la V3 est jugee sur la meme donnee que RIG v2, et la copie ne change pas.
internal static partial class Programme
{
    /// <summary>Par edition, la table et le numero de la ligne a reprendre de RIG_DEV. GERER_PC 51533 : le conciliateur (SCP BTSG²) de la prevention 2384, dont le numero est, dans la copie, celui
    /// d'un organe ecrit par la V3.</summary>
    private static readonly Dictionary<int, (string Table, string Cle, int Id)> LignesDeRigDev = new()
    {
        [4448074] = ("GERER_PC", "GRRPC_ID_GRRPC", 51533),
        [4428888] = ("GERER_PC", "GRRPC_ID_GRRPC", 51533),
        [4428886] = ("GERER_PC", "GRRPC_ID_GRRPC", 51533),
    };

    /// <summary>Joue <paramref name="essai"/> avec la ligne de RIG_DEV que l'edition <paramref name="id"/> imprime, si la copie ne l'a pas.</summary>
    private static async Task<T> AvecLignesDeRigDevAsync<T>(SqlConnection v3, SqlConnection v2, int id, Func<Task<T>> essai)
    {
        if (!LignesDeRigDev.TryGetValue(id, out var ligne)) return await essai();
        var valeurs = new List<(string Colonne, object Valeur)>();
        await using (var cmd = new SqlCommand($"SELECT * FROM dbo.{ligne.Table} WHERE {ligne.Cle} = {ligne.Id.ToString(CultureInfo.InvariantCulture)}", v2))
        await using (var r = await cmd.ExecuteReaderAsync())
            if (await r.ReadAsync())
                for (var i = 0; i < r.FieldCount; i++)
                    if (!r.GetName(i).Equals(ligne.Cle, StringComparison.OrdinalIgnoreCase)) valeurs.Add((r.GetName(i), r.GetValue(i)));
        if (valeurs.Count == 0) return await essai();
        // Le tirage est deja dans une transaction (GreffeDuJourAsync) : elle s'imbrique, et l'annulation defait les deux.
        await SqlAsync(v3, "BEGIN TRANSACTION");
        try
        {
            await using var cmd = new SqlCommand($"UPDATE v2.{ligne.Table} SET {string.Join(", ", valeurs.Select((v, i) => $"[{v.Colonne}] = @v{i}"))} WHERE {ligne.Cle} = {ligne.Id.ToString(CultureInfo.InvariantCulture)}", v3);
            for (var i = 0; i < valeurs.Count; i++) cmd.Parameters.AddWithValue($"@v{i}", valeurs[i].Valeur);
            if (await cmd.ExecuteNonQueryAsync() != 1) Console.WriteLine($"       ({ligne.Table} {ligne.Id} n'est pas dans la base V3 : compléter la copie de dev)");
            return await essai();
        }
        finally { await SqlAsync(v3, "IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION"); }
    }
}
