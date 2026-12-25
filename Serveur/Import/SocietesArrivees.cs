using Microsoft.Data.SqlClient;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Import;

/// <summary>
/// UNE SOCIETE DEJA CONNUE, DONT LA FICHE ARRIVE ENSUITE (lot 28 du plan-ed72ac5b, 25/12/2026). Au premier import, une societe dirigeante prend la personne de sa fiche ENTREPRISE
/// (<see cref="OrigineV2.Reunions"/>). Dans une base qui vit, la dirigeante y est deja, avec son SIREN, quand la copie V2 recoit la fiche : sa personne devient celle de la fiche
/// (<see cref="LignesEnPlace.AdopterAsync"/>), et son nom, un nom passe ; sous un autre nom, elle rend le SIREN a la fiche et reste une personne a part. Deux personnes n'ont jamais le meme
/// SIREN (UX_Personne_Siren), ni une personne deux noms courants (UX_Identite_Courante).
///
/// fix-ok: cause mesuree le 25/12/2026 : les modeles rares de main (lot 27 du plan-9ec7f16d) amenent la fiche 40160 dans la copie ; son SIREN etait celui du dirigeant 348989, deja importe :
/// « Cannot insert duplicate key row in object 'rcs.Personne' with unique index 'UX_Personne_Siren' », le domaine rcs annule, le serveur refuse de demarrer.
/// </summary>
internal static class SocietesArrivees
{
    public const string Personnes = "rcs.Personne";

    /// <summary>A jouer avant d'ecrire les personnes que <paramref name="r"/> ajoute a une base deja importee, une fois ses lignes <paramref name="adoptees"/>. Rend le nombre de SIREN rendus.</summary>
    public static async Task<int> CederAsync(SqlConnection v2, SqlConnection cn, SqlTransaction tx, RegleImport r, TableV3 t, IReadOnlyCollection<string> adoptees, CancellationToken ct)
    {
        foreach (var idV2 in adoptees)
        {
            await using var cmd = new SqlCommand("UPDATE i SET EstCourante = 0 FROM rcs.Identite AS i JOIN rcs.Personne AS p ON p.Id = i.IdPersonne WHERE p.TableV2 = @source AND CAST(p.IdV2 AS nvarchar(400)) = @idV2 AND i.EstCourante = 1;", cn, tx);
            cmd.Parameters.AddWithValue("@source", r.Table.TableV2!);
            cmd.Parameters.AddWithValue("@idV2", idV2);
            await cmd.ExecuteNonQueryAsync(ct);
        }
        if (!r.Table.Origine!.Colonnes.Any(c => c.V3 == "Siren")) return 0;
        var portes = new Dictionary<string, int>();
        await using (var cmd = new SqlCommand("SELECT Siren, Id FROM rcs.Personne WHERE Siren IS NOT NULL AND ISNULL(TableV2, N'') <> @source;", cn, tx) { CommandTimeout = 0 })
        {
            cmd.Parameters.AddWithValue("@source", r.Table.TableV2!);
            await using var l = await cmd.ExecuteReaderAsync(ct);
            while (await l.ReadAsync(ct)) portes[l.GetString(0)] = l.GetInt32(1);
        }
        var connues = await LignesEnPlace.ConnuesAsync(cn, tx, r, t, ct);
        var sql = $"SELECT CAST(s.IdV2 AS nvarchar(400)), RTRIM(s.Siren) FROM ({r.Table.Source}) AS s WHERE s.Siren IS NOT NULL";
        LectureV2.ExigerLecture(sql);
        var rendus = new List<int>();
        await using (var cmd = new SqlCommand(sql, v2) { CommandTimeout = 0 })
        await using (var l = await cmd.ExecuteReaderAsync(ct))
            while (await l.ReadAsync(ct)) if (!connues.Contains(l.GetString(0)) && portes.TryGetValue(l.GetString(1), out var id)) rendus.Add(id);
        foreach (var id in rendus)
        {
            await using var cmd = new SqlCommand("UPDATE rcs.Personne SET Siren = NULL WHERE Id = @id;", cn, tx);
            cmd.Parameters.AddWithValue("@id", id);
            await cmd.ExecuteNonQueryAsync(ct);
        }
        return rendus.Count;
    }
}
