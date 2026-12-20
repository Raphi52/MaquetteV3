using System.Diagnostics;
using Microsoft.Data.SqlClient;
using RigV3.Passage;
using RigV3.Serveur.Recopie;

namespace RigV3.Repetition;

/// <summary>Instants relatifs au même chronomètre par base, au retour du COMMIT et à la première lecture de la valeur en face.</summary>
public sealed record EcritureRecopie(string Sens, TimeSpan Validation, TimeSpan Visibilite)
{
    public long RetardMs => (long)Math.Ceiling((Visibilite - Validation).TotalMilliseconds);
}

/// <summary>REC-008 T04. Trois échanges successifs sur les fiches CLIENT de la copie jetable, sans toucher aux bases gardées.</summary>
internal sealed class MesureRecopie(bool garder)
{
    private const int Echanges = 3;
    private static string Sens(int i) => i % 2 == 0 ? "V2 -> V3" : "V3 -> V2";
    private readonly List<EcritureRecopie> ecritures = [];
    public IReadOnlyList<EcritureRecopie> Ecritures => ecritures;
    public long? RetardMaxMs { get; private set; }
    public string Detail { get; private set; } = garder ? "non mesure : bases gardees, sans simulation" : "non mesure : transfert non termine";
    private bool preparee;

    // Même contrôle au moment de publier le maximum et à la relecture du JSON par Feu.
    public static long? Maximum(IReadOnlyList<EcritureRecopie>? trace)
    {
        if (trace is null || trace.Count != 2 * Echanges) return null;
        var precedent = TimeSpan.Zero;
        for (int i = 0; i < trace.Count; i++)
        {
            var e = trace[i];
            if (e is null || e.Sens != Sens(i) || e.Validation <= precedent || e.Visibilite <= e.Validation) return null;
            precedent = e.Visibilite;
        }
        return trace.Max(e => e.RetardMs);
    }

    // Comme RepetitionRetour : l'instantané du transfert doit déjà contenir la version du suivi.
    public async Task PreparerAsync(string copie, string migrations, CancellationToken ct)
    {
        try
        {
            var script = Path.GetFullPath(Path.Combine(migrations, "..", "v2", "recopie-v2.sql"));
            await ScriptSqlcmd.JouerAsync(copie, script, new Dictionary<string, string>
            {
                ["BaseV2"] = new SqlConnectionStringBuilder(copie).InitialCatalog,
                ["RetentionJours"] = "7",
                ["Tables"] = string.Join(",", ReglesRecopie.Decouvrir().Select(r => r.TableV2)),
            }, ct);
            preparee = true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or SqlException or InvalidOperationException)
        {
            Detail = $"non mesure : activation du suivi sur la copie impossible — {e.Message}";
        }
    }

    public async Task JouerAsync(string copie, string v3, CancellationToken ct)
    {
        if (!preparee) return;
        var etape = "mise en service";
        try
        {
            var baseV2 = new SqlConnectionStringBuilder(copie).InitialCatalog;
            var fiches = await FichesRecopiees.ChargerAsync(v3, baseV2, null, ct);
            var service = await PontRecopie.MettreEnServiceAsync(v3, baseV2, fiches, ct);
            if (!service.Faite) throw new InvalidOperationException(string.Join(" ; ", service.Refus));

            etape = "choix des clients transférés";
            await using var ancien = new SqlConnection(copie);
            await using var nouveau = new SqlConnection(v3);
            await ancien.OpenAsync(ct);
            await nouveau.OpenAsync(ct);
            var clients = new List<(int V2, int V3)>();
            await using (var choix = new SqlCommand("""
                SELECT TOP (@n) CONVERT(int, IdV2), CONVERT(int, IdV3)
                FROM rec.Correspondance WHERE BaseV2 = @base AND TableV2 = 'CLIENT'
                ORDER BY IdV2;
                """, nouveau))
            {
                choix.Parameters.AddWithValue("@base", baseV2);
                choix.Parameters.AddWithValue("@n", Echanges);
                await using var lignes = await choix.ExecuteReaderAsync(ct);
                while (await lignes.ReadAsync(ct)) clients.Add((lignes.GetInt32(0), lignes.GetInt32(1)));
            }
            if (clients.Count == 0) throw new InvalidOperationException("aucun client transféré");

            var chrono = Stopwatch.StartNew();
            for (int i = 0; i < 2 * Echanges; i++)
            {
                var (id2, id3) = clients[i / 2 % clients.Count];
                var versV3 = i % 2 == 0;
                etape = $"CLIENT {Sens(i)}, écriture {i + 1}";
                var marque = $"REC008-{(versV3 ? 2 : 3)}-{Guid.NewGuid():N}"[..32];
                await using var ecrire = new SqlCommand(versV3
                    ? "UPDATE dbo.CLIENT SET CLIEN_NOM = @nom WHERE CLIEN_ID_CLIEN = @id; SELECT @@ROWCOUNT;"
                    : "UPDATE rec.Client SET Nom = @nom WHERE Id = @id; SELECT @@ROWCOUNT;", versV3 ? ancien : nouveau);
                ecrire.Parameters.AddWithValue("@nom", marque);
                ecrire.Parameters.AddWithValue("@id", versV3 ? id2 : id3);
                await using var lire = new SqlCommand(versV3
                    ? "SELECT Nom FROM rec.Client WHERE Id = @id;"
                    : "SELECT CLIEN_NOM FROM dbo.CLIENT WHERE CLIEN_ID_CLIEN = @id;", versV3 ? nouveau : ancien);
                lire.Parameters.AddWithValue("@id", versV3 ? id3 : id2);

                await using var tx = (SqlTransaction)await ecrire.Connection!.BeginTransactionAsync(ct);
                ecrire.Transaction = tx;
                if (await ecrire.ExecuteScalarAsync(ct) is not 1) throw new InvalidOperationException("écriture sans ligne unique");
                await tx.CommitAsync(ct);
                var validation = chrono.Elapsed;

                var passage = ServiceRecopie.PasserAsync(v3, baseV2, fiches, ct: ct);
                var observation = ObserverAsync(lire, marque, passage, chrono, ct);
                await Task.WhenAll(passage, observation);
                var bilan = await passage;
                if (!bilan.EnService || bilan.Erreur is not null || bilan.Refusees + bilan.MisesDeCote + bilan.Ecarts + bilan.Laissees != 0
                    || (versV3 ? bilan.Remontees : bilan.Appliquees) == 0)
                    throw new InvalidOperationException($"passage en échec ({bilan.Refusees} refus, {bilan.Ecarts} écarts)" +
                                                        (bilan.Erreur is null ? "" : $" — {bilan.Erreur}"));
                if (await observation is not { } visible) throw new InvalidOperationException("valeur non visible dans la cible");
                ecritures.Add(new EcritureRecopie(Sens(i), validation, visible));
            }
            RetardMaxMs = Maximum(ecritures);
            Detail = RetardMaxMs is { } max ? $"{ecritures.Count} écritures visibles, maximum {max} ms" : "non mesure : trace incomplète";
        }
        catch (Exception e) when (e is SqlException or InvalidOperationException or IOException)
        {
            Detail = $"non mesure : {etape} — {e.Message}";
        }
    }

    // Lecture indépendante pendant le passage puis une dernière lecture après sa fin.
    // Le temps observé inclut l'attente de la première lecture qui voit la valeur validée.
    private static async Task<TimeSpan?> ObserverAsync(SqlCommand lire, string marque, Task passage, Stopwatch chrono, CancellationToken ct)
    {
        while (true)
        {
            var dernier = passage.IsCompleted;
            if (await lire.ExecuteScalarAsync(ct) as string == marque) return chrono.Elapsed;
            if (dernier) return null;
            await Task.WhenAny(passage, Task.Delay(10, ct));
        }
    }
}
