using System.Data;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading.Channels;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Socle.Identite;
using RigV3.Serveur.Socle.Versions;

namespace RigV3.Serveur.Socle.Supervision;

/// <summary>
/// Un seul lecteur pour conserver l'ordre entre une erreur et le POST SOC-022 qui la suit, même
/// si le fichier de travail est occupé. Le journal est déjà validé et n'attend jamais ce lecteur.
/// </summary>
public sealed class DetectionJarvitel(PiloteJarvitel pilote, BaseRig commune, IServiceProvider services,
    ILogger<DetectionJarvitel> repli) : BackgroundService
{
    private sealed record Entree(long Id, DefautSignale? Defaut = null, TaskCompletionSource? Recu = null);
    private readonly Channel<Entree> file = Channel.CreateBounded<Entree>(new BoundedChannelOptions(10_000) { SingleReader = true });
    private long debordement;

    internal bool Concerne(ErreurAEcrire e, HttpContext? http)
    {
        if (http is null || !pilote.Autorise(http) || e.Niveau != NiveauxErreur.Grave ||
            e.Origine is not (OriginesErreur.Ecran or OriginesErreur.Serveur) ||
            e.CodeGreffe is not { Length: > 0 and <= 20 } || e.Compte != ServiceIdentite.CompteDe(http.User) ||
            string.IsNullOrWhiteSpace(e.Type) || string.IsNullOrWhiteSpace(e.Programme)) return false;
        // La remontée d'une 500 par le pont est l'écho de l'exception serveur du même parcours.
        return e.Type is not ("RigV3Desktop.Pont.ErreurServeur" or "System.OperationCanceledException" or
            "System.Threading.Tasks.TaskCanceledException") && !Mecanisme(e.Programme) && !Mecanisme(e.Type);
    }

    internal void Notifier(long id)
    {
        if (!file.Writer.TryWrite(new(id))) Interlocked.Increment(ref debordement);
    }

    private static bool Mecanisme(string nom) =>
        nom.Contains("Jarvitel", StringComparison.OrdinalIgnoreCase) ||
        nom.Contains("Signalement", StringComparison.OrdinalIgnoreCase) ||
        nom.Contains("JournalErreurs", StringComparison.OrdinalIgnoreCase) ||
        nom.Contains(RoutesSupervision.ErreursEcran, StringComparison.OrdinalIgnoreCase) ||
        nom.Contains(RoutesSupervision.Defauts, StringComparison.OrdinalIgnoreCase) ||
        nom.Contains("/socle/supervision", StringComparison.OrdinalIgnoreCase);

    internal async Task RattacherAsync(DefautSignale defaut, CancellationToken ct)
    {
        var recu = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await file.Writer.WriteAsync(new(0, defaut, recu), ct);
        await recu.Task.WaitAsync(ct);
    }

    protected override async Task ExecuteAsync(CancellationToken arret)
    {
        if (pilote.Suivis is not { } suivis) return;
        try { await TraiterAsync(suivis, arret); }
        catch (OperationCanceledException) when (arret.IsCancellationRequested) { /* Arrêt normal du lecteur. */ }
    }

    private async Task TraiterAsync(SuivisJarvitel suivis, CancellationToken arret)
    {
        await foreach (var entree in file.Reader.ReadAllAsync(arret))
        {
            const int delaiInitialMs = 100;
            var attenteMs = delaiInitialMs;
            while (!arret.IsCancellationRequested)
            {
                try
                {
                    if (entree.Defaut is { } defaut) suivis.Signaler(defaut);
                    else await ExaminerAsync(suivis, entree.Id, arret);
                    entree.Recu?.TrySetResult();
                    break;
                }
                catch (OperationCanceledException) when (arret.IsCancellationRequested) { throw; }
                catch (Exception panne) when (panne is IOException or UnauthorizedAccessException or SqlException or JsonException)
                {
                    // Cette catégorie ne repasse pas dans le journal technique. Aucun texte de l'exception.
                    if (attenteMs == delaiInitialMs)
                        repli.LogWarning("Détection Jarvitel suspendue ({Type}), nouvelle tentative.", panne.GetType().Name);
                    await Task.Delay(attenteMs, arret);
                    attenteMs = Math.Min(5000, attenteMs * 2);
                }
                catch (Exception erreur)
                {
                    // Une entrée invalide ne doit pas immobiliser les suivantes.
                    repli.LogError("Entrée Jarvitel refusée ({Type}), conservée dans RIG.", erreur.GetType().Name);
                    entree.Recu?.TrySetException(erreur);
                    break;
                }
            }
            if (Interlocked.Exchange(ref debordement, 0) is > 0 and var n)
                repli.LogWarning("{Nombre} détections non transmises, erreurs conservées dans RIG.", n);
        }
    }

    private async Task ExaminerAsync(SuivisJarvitel suivis, long id, CancellationToken ct)
    {
        // Ne pas sélectionner Message, Pile ou Serveur. La route et le type sont des données non
        // fiables : seule leur empreinte technique sort, jamais leur contenu ni un chemin exécuté.
        string compte, greffe, suivi, origine, signature;
        await using (var cn = await commune.OuvrirAsync(ct))
        await using (var cmd = new SqlCommand("""
            SELECT Compte, CodeGreffe, Suivi, Origine, Programme, Type
            FROM soc.ErreurTechnique WHERE Id = @id;
            """, cn))
        {
            cmd.Parameters.Add("@id", SqlDbType.BigInt).Value = id;
            await using var r = await cmd.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct)) return;
            compte = r.GetString(0);
            greffe = r.GetString(1);
            suivi = r.GetString(2);
            origine = r.GetString(3);
            signature = Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(
                new[] { origine, r.GetString(4), r.GetString(5) })));
        }
        if (!RoutesJarvitel.CompteDeTest(compte) || !await PiloteJarvitel.AdmisAsync(services, compte, greffe, ct)) return;
        var parcours = SuivisJarvitel.EmpreinteSession(compte, greffe, suivi);
        suivis.Detecter(signature, ModuleVersions.Version, new(id, parcours), origine);
    }
}
