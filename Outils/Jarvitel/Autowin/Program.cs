using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using RigV3.Contrats.Socle;
using RigV3.Jarvitel.Autowin;
using RigV3.Serveur.Socle.Supervision;

// Depuis la racine RIG, DOTNET_ENVIRONMENT=Development, RIGV3_JARVITEL du lot 1.
// regle PILOTE prépare la copie de travail et rend l'objet task pour task_create.
// veiller PILOTE [--autoriser-csv] reste au premier plan jusqu'à fin-autowin ou fin.
Console.OutputEncoding = new UTF8Encoding(false);
try
{
    if (Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT") != "Development" ||
        Environment.GetEnvironmentVariable(RoutesJarvitel.Variable) is not { Length: > 0 } dossier ||
        !File.Exists("RigV3Desktop.csproj") ||
        args is not (["regle" or "veiller", _] or ["veiller", _, "--autoriser-csv"]))
        throw new ArgumentException("Activation locale et commande explicites requises.");
    var regle = new Regle(dossier, args[1]);
    regle.InstallerAtelier();
    using var reveil = new ReveilJarvitel(regle.Dossier);
    if (args[0] == "regle")
    {
        Console.WriteLine(JsonSerializer.Serialize(regle.Definition()));
        return 0;
    }
    using var fin = new CancellationTokenSource();
    Console.CancelKeyPress += (_, e) => { e.Cancel = true; fin.Cancel(); };
    var traitement = new Traitement(reveil.FileDeTravail, regle.Pilote, args.Length == 3);
    await PontLocal.Servir(regle, reveil, traitement, fin.Token);
    return 0;
}
catch (Exception e)
{
    Console.Error.WriteLine($"Adaptateur arrêté ({e.GetType().Name}) : {e.Message}");
    return 2;
}

namespace RigV3.Jarvitel.Autowin
{
    internal sealed record Requete(string Action, string? Ticket = null, string? Retour = null, string? Copie = null);

    // Un canal Windows privé au compte courant, une requête à la fois, aucun port HTTP.
    internal static class PontLocal
    {
        internal static readonly JsonSerializerOptions Json = new()
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase, AllowDuplicateProperties = false,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
            RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true,
            MaxDepth = 5, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
        };

        internal static async Task Servir(Regle regle, ReveilJarvitel reveil, Traitement traitement, CancellationToken ct)
        {
            using var arret = CancellationTokenSource.CreateLinkedTokenSource(ct);
            try
            {
                while (!arret.IsCancellationRequested)
                {
                    using var canal = new NamedPipeServerStream(regle.Canal, PipeDirection.InOut, 1,
                        PipeTransmissionMode.Byte, PipeOptions.CurrentUserOnly | PipeOptions.Asynchronous);
                    var attente = canal.WaitForConnectionAsync(arret.Token);
                    while (!attente.IsCompleted)
                    {
                        if (File.Exists(Path.Combine(regle.Dossier, "fin-autowin")) ||
                            File.Exists(Path.Combine(regle.Dossier, "fin")))
                        {
                            arret.Cancel();
                            break;
                        }
                        if (reveil.Sonder()) Console.WriteLine($"{DateTimeOffset.UtcNow:O} Réveil");
                        await Task.WhenAny(attente, Task.Delay(1500, arret.Token));
                    }
                    await attente;
                    try
                    {
                        using var lecture = CancellationTokenSource.CreateLinkedTokenSource(arret.Token);
                        lecture.CancelAfter(TimeSpan.FromSeconds(5));
                        var demande = await Lire(canal, lecture.Token);
                        var resultat = await traitement.Traiter(demande);
                        Console.WriteLine($"{DateTimeOffset.UtcNow:O} {demande.Action} {resultat.Etat}");
                        await canal.WriteAsync(JsonSerializer.SerializeToUtf8Bytes(resultat, Json), arret.Token);
                    }
                    catch (Exception e) when (e is IOException or JsonException or OperationCanceledException)
                    {
                        Console.Error.WriteLine($"Échange interrompu ({e.GetType().Name}).");
                    }
                }
            }
            catch (OperationCanceledException) when (arret.IsCancellationRequested) { Console.WriteLine("Arrêt demandé."); }
        }

        private static async Task<Requete> Lire(Stream canal, CancellationToken ct)
        {
            var bloc = new byte[16384];
            int lus = 0;
            while (lus < bloc.Length)
            {
                int n = await canal.ReadAsync(bloc.AsMemory(lus), ct);
                if (n == 0) break;
                lus += n;
                if (bloc[lus - 1] == (byte)'\n')
                    return JsonSerializer.Deserialize<Requete>(bloc.AsSpan(0, lus), Json) ?? throw new JsonException();
            }
            throw new JsonException("Requête incomplète ou trop grande.");
        }
    }
}
