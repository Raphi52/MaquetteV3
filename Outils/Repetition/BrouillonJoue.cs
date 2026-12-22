using Microsoft.Data.SqlClient;
using RigV3.Base;

namespace RigV3.Repetition;

/// <summary>
/// UN BROUILLON JOUE SUR LE JEU PARTAGE (conv-3057, 22/12/2026) : une copie de travail y a joue sa migration, puis en a change le texte avant que
/// son code n'entre dans main. Le journal garde l'empreinte du brouillon, et le migrateur refuse toute migration suivante. Mesure : PCOL-002 et
/// RCS-002, 2 128 colonnes, contraintes et index compares, aucun ecart ; seul le texte differait.
/// Le dossier principal fait foi : quand il a une migration a jouer, il compare la structure en place a celle que ses propres migrations donnent
/// a une base neuve. La meme : l'empreinte est mise d'accord. Une autre : rien n'est ecrit, l'ecart est dit, la suite reste refusee.
/// </summary>
public static class BrouillonJoue
{
    public static async Task RaccorderAsync(string connexion, string dossierMigrations, Action<string> noter, CancellationToken ct)
    {
        BaseJetable.ExigerServeurLocal(connexion);
        var migrations = Migrateur.Lire(dossierMigrations);
        var journal = await Migrateur.EmpreintesAsync(connexion, ct);
        var recrites = migrations.Where(m => journal.TryGetValue(m.Id, out var e) && !string.Equals(e, m.Empreinte, StringComparison.OrdinalIgnoreCase)).ToList();
        // Rien a jouer : rien ne presse, et une copie de travail sans garde-fou n'est pas invitee a jouer la sienne.
        if (recrites.Count == 0 || migrations.All(m => journal.ContainsKey(m.Id))) return;

        var (nom, noms) = (new SqlConnectionStringBuilder(connexion).InitialCatalog, string.Join(", ", recrites.Select(m => m.Id)));
        var schemas = recrites.Select(m => m.Schema).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var dossier = Directory.CreateTempSubdirectory("rigv3-raccord-").FullName;
        HashSet<string> attendue;
        try
        {
            foreach (var m in migrations.Where(m => journal.ContainsKey(m.Id))) File.Copy(m.Chemin, Path.Combine(dossier, Path.GetFileName(m.Chemin)));
            await using var neuve = await BaseJetable.CreerAsync("Raccord", ct);
            await Migrateur.AppliquerAsync(neuve.Connexion, dossier, ct: ct);
            attendue = await StructureAsync(neuve.Connexion, schemas, ct);
        }
        finally { Directory.Delete(dossier, recursive: true); }
        var enPlace = await StructureAsync(connexion, schemas, ct);
        var ecarts = attendue.Except(enPlace).Select(e => "manque " + e).Concat(enPlace.Except(attendue).Select(e => "en trop " + e)).ToList();
        if (ecarts.Count > 0)
        {
            noter($"ATTENTION : {nom} a recu un brouillon de {noms}, et sa structure n'est pas celle du texte d'aujourd'hui ({ecarts.Count} ecart(s) : {string.Join(" ; ", ecarts.Take(5))}). Rien n'est ecrit : refaire le jeu (-Refaire), ou corriger ces ecarts a la main");
            return;
        }
        await using var cn = new SqlConnection(connexion);
        await cn.OpenAsync(ct);
        foreach (var m in recrites)
        {
            await using var cmd = new SqlCommand($"UPDATE {Migrateur.TableJournal} SET Empreinte = @neuve WHERE Id = @id AND Empreinte = @avant;", cn);
            cmd.Parameters.AddWithValue("@neuve", m.Empreinte);
            cmd.Parameters.AddWithValue("@id", m.Id);
            cmd.Parameters.AddWithValue("@avant", journal[m.Id]);
            await cmd.ExecuteNonQueryAsync(ct);
        }
        noter($"{nom} avait recu un brouillon de {noms} : structure identique au texte d'aujourd'hui ({enPlace.Count} elements compares), empreinte mise d'accord");
    }

    /// <summary>Les colonnes, defauts, contraintes, cles et index des tables de ces schemas, une ligne chacun.</summary>
    private static async Task<HashSet<string>> StructureAsync(string connexion, HashSet<string> schemas, CancellationToken ct)
    {
        await using var cn = new SqlConnection(connexion);
        await cn.OpenAsync(ct);
        await using var cmd = new SqlCommand("""
            WITH T AS (SELECT t.object_id, s.name AS Sch, s.name + '.' + t.name AS Nom FROM sys.tables t JOIN sys.schemas s ON s.schema_id = t.schema_id)
            SELECT Sch, CONCAT(Nom, '.', c.name, ' ', TYPE_NAME(c.user_type_id), '(', c.max_length, ',', c.precision, ',', c.scale, ') nul=', c.is_nullable, ' identite=', c.is_identity, ' defaut=', d.definition)
            FROM T JOIN sys.columns c ON c.object_id = T.object_id LEFT JOIN sys.default_constraints d ON d.object_id = c.default_object_id
            UNION ALL SELECT Sch, CONCAT(Nom, ' controle ', k.name, ' ', k.definition) FROM T JOIN sys.check_constraints k ON k.parent_object_id = T.object_id
            UNION ALL SELECT Sch, CONCAT(Nom, ' cle ', k.name, ' (', COL_NAME(fc.parent_object_id, fc.parent_column_id), ') vers ', OBJECT_SCHEMA_NAME(k.referenced_object_id), '.', OBJECT_NAME(k.referenced_object_id))
                FROM T JOIN sys.foreign_keys k ON k.parent_object_id = T.object_id JOIN sys.foreign_key_columns fc ON fc.constraint_object_id = k.object_id
            UNION ALL SELECT Sch, CONCAT(Nom, ' index ', i.name, ' unique=', i.is_unique, ' filtre=', i.filter_definition, ' (',
                       (SELECT STRING_AGG(COL_NAME(ic.object_id, ic.column_id), ',') WITHIN GROUP (ORDER BY ic.is_included_column, ic.key_ordinal, ic.index_column_id)
                        FROM sys.index_columns ic WHERE ic.object_id = i.object_id AND ic.index_id = i.index_id), ')')
                FROM T JOIN sys.indexes i ON i.object_id = T.object_id WHERE i.name IS NOT NULL;
            """, cn) { CommandTimeout = 300 };
        await using var r = await cmd.ExecuteReaderAsync(ct);
        var lues = new HashSet<string>(StringComparer.Ordinal);
        while (await r.ReadAsync(ct)) if (schemas.Contains(r.GetString(0))) lues.Add(r.GetString(1));
        return lues;
    }
}
