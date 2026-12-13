using System.Text;
using System.Text.Json;
using RigV3.Contrats.Socle;

namespace RigV3.Serveur.Socle.Supervision;

/// <summary>Un seul émetteur par pilote, lancé explicitement par l'outil local. Le journal de
/// réveil n'est pas une file. Une ligne perdue ne vaut jamais acquittement d'un dossier.</summary>
public sealed class ReveilJarvitel : IDisposable
{
    public const string Fichier = "reveils.log";
    public static readonly TimeSpan DureeReservation = TimeSpan.FromMinutes(12);
    // Autowin src/shared/watchdog-regex.ts refuse même les quantificateurs de taille fixe.
    public static readonly string Motif = "^JRV1 " + string.Concat(Enumerable.Repeat("[0-9a-f]", 32)) + "$";
    private readonly FileStream verrou;
    private readonly string etat;
    private readonly string journal;
    private readonly TimeProvider horloge;
    private record Rappel(DateTimeOffset Apres, int Secondes, Guid Signal);
    private Rappel? prochain;

    public SuivisJarvitel FileDeTravail { get; }

    public ReveilJarvitel(string dossier, TimeProvider? horloge = null)
    {
        this.horloge = horloge ?? TimeProvider.System;
        FileDeTravail = new(dossier, this.horloge);
        _ = FileDeTravail.Lister(); // valide aussi le répertoire et récupère les baux expirés
        journal = Path.Combine(dossier, Fichier);
        etat = Path.Combine(dossier, "rappel.json");
        verrou = File.Open(Path.Combine(dossier, "veille.lock"), FileMode.OpenOrCreate, FileAccess.Read, FileShare.None);
        try
        {
            if (File.Exists(etat)) prochain = JsonSerializer.Deserialize<Rappel>(File.ReadAllBytes(etat));
            using var log = Journal();
        }
        catch { verrou.Dispose(); throw; }
    }

    private FileStream Journal()
    {
        if (new FileInfo(journal).LinkTarget != null) throw new IOException("Journal redirigé.");
        return File.Open(journal, FileMode.Append, FileAccess.Write, FileShare.Read);
    }

    public void Dispose() => verrou.Dispose();

    public static DossierJarvitel? Suivant(DossierJarvitel[] dossiers)
        => dossiers.Any(d => d.Reservation != null) ? null :
           dossiers.Where(SuivisJarvitel.APrendre).MinBy(d => d.Carnet[^1].Instant);

    public bool Sonder()
    {
        ObjectDisposedException.ThrowIf(verrou.SafeFileHandle.IsClosed, this);
        var dossiers = FileDeTravail.Lister();
        if (Suivant(dossiers) is null)
        {
            if (prochain != null) Memoriser(null);
            return false;
        }
        var maintenant = horloge.GetUtcNow();
        if (prochain?.Apres > maintenant) return false;

        // Un seul signal pour toute la file. Le délai survit à la relance de l'outil et
        // plafonne à cinq minutes. Un travail pris réinitialise la temporisation.
        int secondes = Math.Min(300, (prochain?.Secondes ?? 30) * 2);
        // Autowin peut aussi conserver plusieurs lignes pendant un traitement. Le même
        // identifiant opaque permet à son filtre de ne lancer qu'une seule analyse au retour.
        var signal = prochain?.Signal ?? Guid.Empty;
        if (signal == Guid.Empty) signal = Guid.NewGuid();
        Memoriser(new(maintenant.AddSeconds(secondes), secondes, signal));
        using var log = Journal();
        log.Write(Encoding.ASCII.GetBytes($"JRV1 {signal:N}\n"));
        log.Flush(true);
        return true;
    }

    private void Memoriser(Rappel? rappel)
    {
        string provisoire = etat + "." + Guid.NewGuid().ToString("N");
        File.WriteAllBytes(provisoire, JsonSerializer.SerializeToUtf8Bytes(rappel));
        File.Move(provisoire, etat, overwrite: true);
        prochain = rappel;
    }
}
