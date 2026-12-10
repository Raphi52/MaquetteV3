using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;

namespace RigV3Desktop.Pont;

/// <summary>
/// Ce que « Installer le pilote » d'un scanner a donne : l'installateur de Canon ouvert en administrateur (<paramref name="Lance"/>),
/// ou pourquoi il ne l'est pas (<paramref name="Motif"/>, en mots d'agent).
/// </summary>
public sealed record ScannerInstalle(bool Lance, string? Motif);

/// <summary>
/// Ouvre, sur ce poste, l'installateur du pilote Canon d'un scanner du greffe (demande du 10/12/2026 : « pareil pour les scanners »
/// -- le bouton « Installer le pilote » des imprimantes, pour l'etape PILOTE d'un scanner ; choix de l'utilisateur : « je télécharge
/// l'installateur Canon et je le range sur \\ged2\rig\Composants\Pilotes\Canon DR-S. Le bouton le lance en administrateur et tu tapes
/// l'adresse dans la fenetre Canon »).
///
/// Les scanners des greffes sont des Canon DR-S150 / DR-S350NW (note du Brain « Greffes : tous les scanners sont en reseau »), que seul
/// le pilote Canon fait marcher : Windows n'en livre aucun. L'assistant de ce pilote demande l'adresse du scanner et cree sa source
/// (twain_32\Canon Electronics\DRS100.&lt;adresse&gt;.ds, constate sur rigappdevmoteur le 10/12/2026). Canon ne documente ni installation
/// sans fenetre ni adresse donnee d'avance (pages de support DR-S150 et DR-S350NW, 10/12/2026) : le bouton OUVRE l'installateur
/// (« Executer en tant qu'administrateur », que Windows fait accepter a un compte administrateur), l'ecran copie l'adresse dans le
/// presse-papiers et la dit ; l'agent la colle dans la fenetre de Canon. L'ecran ne peut pas la taper lui-meme : un programme lance
/// sans droits n'a pas acces au clavier d'une fenetre d'administrateur (isolation des privileges de Windows, UIPI).
///
/// Les installateurs (<see cref="Dossier"/>, LISEZMOI.txt) : ceux de Canon, telecharges le 10/12/2026 et signes « CANON ELECTRONICS
/// INC » -- DR-S100Series_Driver_* pour les DR-S130 / DR-S150, DR-S300Series_Driver_* pour les DR-S250N / DR-S350NW
/// (<see cref="Famille"/>). Le plus recent d'une famille est pris (<see cref="Installateur"/>).
/// </summary>
public static partial class InstallationScanner
{
    /// <summary>Ou sont rangees les installations des pilotes Canon DR-S.</summary>
    public const string Dossier = @"\\ged2\rig\Composants\Pilotes\Canon DR-S";

    /// <summary>Les familles de pilotes Canon : le debut du nom de leur installateur.</summary>
    public const string FamilleDrS100 = "DR-S100Series", FamilleDrS300 = "DR-S300Series";

    /// <summary>Le code rendu quand l'agent n'a pas donne l'accord administrateur (ERROR_CANCELLED).</summary>
    public const int Annulee = 1223;

    /// <summary>Un Canon DR-S et le premier chiffre de son modele : « DR-S150 », « DR-S350NW », « imageFORMULA DR S150 ».</summary>
    [GeneratedRegex(@"(?<![0-9A-Za-z])DR[-\s]?S\s?([123])\d{2}(?!\d)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ModeleDrS();

    /// <summary>
    /// La famille de pilote du premier Canon DR-S que nomment <paramref name="textes"/> (son nom dans les scanners du greffe, son
    /// modele lu sur le reseau) : DR-S1xx -> <see cref="FamilleDrS100"/>, DR-S2xx et DR-S3xx -> <see cref="FamilleDrS300"/> ; null pour
    /// tout autre scanner (Xerox, HP...), dont l'ecran n'a pas l'installateur.
    /// </summary>
    public static string? Famille(params string?[] textes)
    {
        foreach (var t in textes)
            if (ModeleDrS().Match(t ?? "") is { Success: true } m)
                return m.Groups[1].Value == "1" ? FamilleDrS100 : FamilleDrS300;
        return null;
    }

    /// <summary>L'installateur de <paramref name="famille"/> parmi <paramref name="fichiers"/> (chemin, date) : le plus recent dont le nom
    /// commence par « famille_Driver_ » et finit par .exe ; null s'il n'y en a aucun.</summary>
    public static string? Installateur(string famille, IEnumerable<(string Chemin, DateTime Date)> fichiers)
        => fichiers.Where(f => Path.GetFileName(f.Chemin).StartsWith(famille + "_Driver_", StringComparison.OrdinalIgnoreCase)
                               && Path.GetExtension(f.Chemin).Equals(".exe", StringComparison.OrdinalIgnoreCase))
                   .OrderByDescending(f => f.Date).ThenByDescending(f => f.Chemin, StringComparer.OrdinalIgnoreCase)
                   .Select(f => f.Chemin).FirstOrDefault();

    /// <summary>Ce que l'agent doit faire de l'adresse, l'installateur ouvert.</summary>
    public static string Consigne(string adresse)
        => $"Installation Canon ouverte. Quand elle demande l'adresse du scanner, collez {adresse} (déjà copiée), puis relisez la liste.";

    /// <summary>Ouvre l'installateur <paramref name="chemin"/> et rend 0, <see cref="Annulee"/> ou le code d'erreur de Windows.</summary>
    public delegate Task<int> Lanceur(string chemin);

    /// <summary>
    /// Ouvre l'installateur du pilote du scanner <paramref name="nom"/> (son nom dans les scanners du greffe, ou son modele lu sur le
    /// reseau), d'adresse <paramref name="adresse"/>, pris dans <paramref name="dossier"/>, par <paramref name="lancer"/> (en
    /// administrateur par defaut), et dit ce que l'agent fait ensuite.
    /// </summary>
    public static async Task<ScannerInstalle> InstallerAsync(string? nom, string adresse, string dossier = Dossier, Lanceur? lancer = null)
    {
        if (Famille(nom) is not { } famille)
            return new(false, "L'écran n'a l'installateur que des Canon DR-S150 et DR-S350NW : installez le pilote de ce scanner à la main.");
        (string, DateTime)[] fichiers;
        try
        {
            fichiers = await Task.Run(() => new DirectoryInfo(dossier).EnumerateFiles("*.exe").Select(f => (f.FullName, f.LastWriteTimeUtc)).ToArray());
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return new(false, $"Les installations des pilotes Canon ({dossier}) ne s'ouvrent pas depuis ce poste : {e.Message}");
        }
        if (Installateur(famille, fichiers) is not { } chemin)
            return new(false, $"Aucune installation {famille} dans {dossier}.");
        var code = await (lancer ?? EnAdministrateurAsync)(chemin);
        return code switch
        {
            0 => new(true, Consigne(adresse)),
            Annulee => new(false, "Installation annulée : Windows installe un pilote avec un compte administrateur, et il n'a pas eu son accord."),
            _ => new(false, $"Windows n'a pas ouvert l'installation Canon ({Path.GetFileName(chemin)}) : code {code}."),
        };
    }

    /// <summary>
    /// Ouvre <paramref name="chemin"/> par « Executer en tant qu'administrateur », sans attendre sa fin (l'assistant de Canon dure le
    /// temps que l'agent y passe). Hors du fil de l'ecran : Windows attend l'accord de l'agent avant de rendre la main.
    /// </summary>
    private static Task<int> EnAdministrateurAsync(string chemin) => Task.Run(() =>
    {
        try
        {
            using var processus = Process.Start(new ProcessStartInfo(chemin)
            {
                UseShellExecute = true, Verb = "runas", WorkingDirectory = Path.GetDirectoryName(chemin) ?? "",
            });
            return 0;
        }
        catch (Win32Exception e) { return e.NativeErrorCode; }
    });
}
