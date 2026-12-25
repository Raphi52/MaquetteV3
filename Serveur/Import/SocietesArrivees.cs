using Microsoft.Data.SqlClient;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Import;

/// <summary>
/// UNE SOCIETE DEJA CONNUE, DONT LA FICHE ARRIVE ENSUITE (lot 28 du plan-ed72ac5b, 25/12/2026). Au premier import, une societe dirigeante prend la personne de sa fiche ENTREPRISE
/// (<see cref="OrigineV2.Reunions"/>). Dans une base qui vit, l'ordre s'inverse : la dirigeante y est deja, avec son SIREN, quand la copie V2 recoit la fiche. La personne en place devient
/// alors celle de la fiche -- la meme personne, le meme numero, ce qu'un import neuf aurait fait ; sous un autre nom, elle rend le SIREN a la fiche et reste une personne a part.
///
/// fix-ok: cause mesuree le 25/12/2026 : les modeles rares de main (lot 27 du plan-9ec7f16d) amenent la fiche 40160 dans la copie ; son SIREN etait celui du dirigeant 348989, deja importe :
/// « Cannot insert duplicate key row in object 'rcs.Personne' with unique index 'UX_Personne_Siren' », le domaine rcs annule, le serveur refuse de demarrer.
/// </summary>
public static class SocietesArrivees
{
    /// <summary>A jouer avant d'ecrire les lignes que <paramref name="r"/>, une source de rcs.Personne qui donne des SIREN, ajoute a une base deja importee. Rend ce qui a ete fait ; null : rien.</summary>
    internal static async Task<string?> ReprendreAsync(SqlConnection v2, SqlConnection cn, SqlTransaction tx, RegleImport r, IEnumerable<RegleImport> toutes, TableV3 t, CancellationToken ct)
    {
        // Les personnes en place qui portent un SIREN sous une autre source (ou nees dans la V3).
        var enPlace = new Dictionary<string, (int Id, string? Source, string? IdV2)>();
        await using (var cmd = new SqlCommand("SELECT Siren, Id, TableV2, CAST(IdV2 AS nvarchar(400)) FROM rcs.Personne WHERE Siren IS NOT NULL AND ISNULL(TableV2, N'') <> @source;", cn, tx) { CommandTimeout = 0 })
        {
            cmd.Parameters.AddWithValue("@source", r.Table.TableV2!);
            await using var l = await cmd.ExecuteReaderAsync(ct);
            while (await l.ReadAsync(ct)) enPlace[l.GetString(0)] = (l.GetInt32(1), l.IsDBNull(2) ? null : l.GetString(2), l.IsDBNull(3) ? null : l.GetString(3));
        }
        var arrivees = (await PairesAsync(v2, $"SELECT CAST(s.IdV2 AS nvarchar(400)), RTRIM(s.Siren) FROM ({r.Table.Source}) AS s WHERE s.Siren IS NOT NULL", ct)).Where(p => enPlace.ContainsKey(p.Value)).ToList();
        if (arrivees.Count == 0) return null;
        var connues = await LignesEnPlace.ConnuesAsync(cn, tx, r, t, ct);

        var reunies = new Dictionary<string, Dictionary<string, (string Gardee, string Raison)>>(StringComparer.OrdinalIgnoreCase);
        async Task<Dictionary<string, (string Gardee, string Raison)>> ReuniesAsync(string source)
        {
            if (reunies.TryGetValue(source, out var deja)) return deja;
            var paires = new Dictionary<string, (string, string)>(StringComparer.OrdinalIgnoreCase);
            foreach (var u in toutes.Where(x => x.Table.Cible == r.Table.Cible && x.Table.TableV2 == source).SelectMany(x => x.Table.Origine!.Reunions).Where(u => u.TableV2Gardee == r.Table.TableV2))
                foreach (var p in await PairesAsync(v2, $"SELECT CAST(u.IdReunie AS nvarchar(400)), CAST(u.IdGardee AS nvarchar(400)) FROM ({u.SourceV2}) AS u (IdReunie, IdGardee)", ct)) paires[p.Key] = (p.Value, u.Raison);
            return reunies[source] = paires;
        }

        int reprises = 0, rendus = 0;
        foreach (var (idV2, siren) in arrivees.Where(a => !connues.Contains(a.Key)))
        {
            var (id, source, sienne) = enPlace[siren];
            var estElle = source is not null && sienne is not null && (await ReuniesAsync(source)).TryGetValue(sienne, out var u) && string.Equals(u.Gardee, idV2, StringComparison.OrdinalIgnoreCase);
            // Son nom courant devient un nom passe : la fiche apporte le sien. Ses autres liens ne bougent pas, ils visent la meme personne.
            await using var cmd = new SqlCommand(!estElle ? "UPDATE rcs.Personne SET Siren = NULL WHERE Id = @id;" : $"""
                UPDATE rcs.Personne SET TableV2 = @source, IdV2 = @idV2{(r.Table.Origine!.Colonnes.Any(c => c.V3 == "EstEntreprise") ? "" : ", EstEntreprise = DEFAULT")} WHERE Id = @id;
                UPDATE rcs.Identite SET EstCourante = 0 WHERE IdPersonne = @id AND EstCourante = 1;
                DELETE FROM imp.Correspondance WHERE TableV3 = N'rcs.Personne' AND TableV2 = @ancienne AND IdV2 = @sienne;
                INSERT INTO imp.Correspondance (TableV3, TableV2, IdV2, IdV3, Sort, Raison) VALUES (N'rcs.Personne', @ancienne, @sienne, @id, N'Reunie', @raison);
                """, cn, tx) { CommandTimeout = 0 };
            cmd.Parameters.AddWithValue("@id", id);
            if (estElle)
            {
                cmd.Parameters.AddWithValue("@source", r.Table.TableV2!);
                cmd.Parameters.AddWithValue("@idV2", int.Parse(idV2, System.Globalization.CultureInfo.InvariantCulture));
                cmd.Parameters.AddWithValue("@ancienne", source!);
                cmd.Parameters.AddWithValue("@sienne", sienne!);
                cmd.Parameters.AddWithValue("@raison", (await ReuniesAsync(source!))[sienne!].Raison);
            }
            await cmd.ExecuteNonQueryAsync(ct);
            if (estElle) reprises++; else rendus++;
        }
        return reprises + rendus == 0 ? null : $"{r.Table.Nom} : {reprises} personne(s) deja la deviennent celles de leur fiche ; {rendus} rendent leur SIREN a une fiche d'un autre nom";
    }

    private static async Task<Dictionary<string, string>> PairesAsync(SqlConnection v2, string sql, CancellationToken ct)
    {
        LectureV2.ExigerLecture(sql);
        var paires = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        await using var cmd = new SqlCommand(sql, v2) { CommandTimeout = 0 };
        await using var l = await cmd.ExecuteReaderAsync(ct);
        while (await l.ReadAsync(ct)) if (!l.IsDBNull(0) && !l.IsDBNull(1)) paires[l.GetString(0)] = l.GetString(1);
        return paires;
    }
}
