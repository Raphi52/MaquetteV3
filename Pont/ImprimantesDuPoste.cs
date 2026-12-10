using System.Printing;

namespace RigV3Desktop.Pont;

/// <summary>
/// Une imprimante que Windows connait sur ce poste : son nom complet (« \\srv-print\HP 5e étage » pour une imprimante du serveur
/// d'impression, le nom seul pour une locale), son nom court (le partage, sans le serveur) et, quand Windows la dit hors d'usage,
/// pourquoi (<paramref name="Panne"/>, null si elle est prete). <paramref name="Port"/> : le nom de son port, qui porte souvent l'adresse
/// de l'imprimante (« 172.20.4.89 » pour \\rigedition2\Amitel Exploitation, mesure le 10/12/2026) : la recherche sur le reseau de
/// l'ecran « Parametres » relie ainsi une imprimante trouvee a sa file Windows (Pont/EcranParametres.cs).
/// </summary>
public sealed record ImprimantePoste(string Nom, string NomCourt, string? Panne, string? Port = null);

/// <summary>
/// Les imprimantes installees sur le poste de l'agent (demande du 09/12/2026 : « que les utilisateurs puissent ajouter toutes les
/// imprimantes de leur reseau + les imprimantes qu'on a en local chez Amitel », puis « faut que l'utilisateur voie son imprimante dans
/// la liste mais en rouge avec un message qui dit pourquoi c'est pas joignable »). Le menu « Ajouter une imprimante » du panneau des
/// editions les montre a cote de celles du greffe : en rouge quand RIG ne les connait pas (c'est le serveur d'impression de RIG qui
/// imprime, pas le poste), avec la panne que Windows leur voit.
/// Lues par System.Printing (fourni avec WPF), files locales et connexions a un serveur d'impression, sans les files virtuelles
/// (PDF, XPS, fax : leur port n'est pas une imprimante). Une connexion a un serveur d'impression muet peut faire attendre Windows :
/// la lecture est bornee a <see cref="Delai"/>, et un echec ou un depassement se dit (<see cref="LecturePoste.Echec"/>) au lieu
/// d'une liste vide muette.
/// </summary>
public static class ImprimantesDuPoste
{
    /// <summary>Le temps laisse a Windows pour rendre ses imprimantes.</summary>
    public static readonly TimeSpan Delai = TimeSpan.FromSeconds(5);

    /// <summary>Les ports des files virtuelles (« Microsoft Print to PDF », « Microsoft XPS Document Writer », « Fax »,
    /// impression dans un fichier) : rien a y poser.</summary>
    private static readonly string[] PortsVirtuels = ["PORTPROMPT:", "NUL:", "SHRFAX:", "FILE:"];

    /// <summary>Le debut du nom des files virtuelles que Windows installe d'office. Une session a distance les recopie du poste client
    /// sous un port « TSnnn » (« Microsoft Print to PDF (redirection de 2) », mesure le 09/12/2026 sur un poste d'Amitel) : leur port
    /// ne les trahit plus, leur nom si. Une imprimante REELLE du poste client, recopiee de meme, reste dans la liste.</summary>
    private static readonly string[] NomsVirtuels = ["Microsoft Print to PDF", "Microsoft XPS Document Writer", "OneNote", "Send To OneNote", "Fax"];

    /// <summary>Vrai pour une file virtuelle (PDF, XPS, OneNote, fax, fichier), par son port ou son nom.</summary>
    public static bool Virtuelle(string nom, string port)
        => PortsVirtuels.Contains(port, StringComparer.OrdinalIgnoreCase)
           || NomsVirtuels.Any(v => nom.StartsWith(v, StringComparison.OrdinalIgnoreCase));

    /// <summary>Lit les imprimantes du poste, au plus <see cref="Delai"/>.</summary>
    public static async Task<LecturePoste> LireAsync(CancellationToken ct)
    {
        var lecture = Task.Run(Lire, ct);
        if (await Task.WhenAny(lecture, Task.Delay(Delai, ct)) != lecture)
            return new([], $"Windows n'a pas rendu les imprimantes de ce poste en {Delai.TotalSeconds:0} secondes "
                           + "(un serveur d'impression ne répond pas).");
        try { return new(await lecture, null); }
        catch (PrintSystemException e) { return new([], $"Le service d'impression de Windows ne répond pas : {e.Message}"); }
    }

    private static ImprimantePoste[] Lire()
    {
        using var serveur = new LocalPrintServer();
        using var files = serveur.GetPrintQueues([EnumeratedPrintQueueTypes.Local, EnumeratedPrintQueueTypes.Connections]);
        var lues = new List<ImprimantePoste>();
        foreach (var f in files)
            using (f)
            {
                if (Virtuelle(f.Name, f.QueuePort?.Name ?? "")) continue;
                lues.Add(new(f.FullName, f.Name, Panne(f.QueueStatus), f.QueuePort?.Name));
            }
        return [.. lues.OrderBy(i => i.Nom, StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>Ce que Windows dit d'une file qui n'imprimera pas, en mots d'agent ; null si elle est prete (une file en pause,
    /// en impression ou a court d'encre imprime encore ou reprendra seule).</summary>
    public static string? Panne(PrintQueueStatus etat)
    {
        (PrintQueueStatus Etat, string Texte)[] pannes =
        [
            (PrintQueueStatus.ServerUnknown, "le serveur d'impression ne répond pas"),
            (PrintQueueStatus.Offline, "hors ligne"),
            (PrintQueueStatus.NotAvailable, "indisponible"),
            (PrintQueueStatus.PaperJam, "bourrage papier"),
            (PrintQueueStatus.PaperOut, "plus de papier"),
            (PrintQueueStatus.PaperProblem, "problème de papier"),
            (PrintQueueStatus.NoToner, "plus d'encre"),
            (PrintQueueStatus.DoorOpen, "capot ouvert"),
            (PrintQueueStatus.OutputBinFull, "bac de sortie plein"),
            (PrintQueueStatus.UserIntervention, "attend une intervention sur l'imprimante"),
            (PrintQueueStatus.Error, "en erreur"),
        ];
        var vues = pannes.Where(p => etat.HasFlag(p.Etat)).Select(p => p.Texte).ToArray();
        return vues.Length == 0 ? null : string.Join(", ", vues);
    }
}

/// <summary>Les imprimantes du poste, ou pourquoi Windows ne les a pas rendues (<paramref name="Echec"/>).</summary>
public sealed record LecturePoste(ImprimantePoste[] Imprimantes, string? Echec);
