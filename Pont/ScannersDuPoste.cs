using System.ComponentModel;
using System.Net;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace RigV3Desktop.Pont;

/// <summary>
/// Un scanner que Windows connait sur ce poste (classe de peripheriques « Image », celle des scanners WIA et des scanners reseau
/// WSD) : son nom et, quand Windows ne peut pas s'en servir, pourquoi (<paramref name="Panne"/>, null s'il est pret).
/// </summary>
public sealed record ScannerPoste(string Nom, string? Panne);

/// <summary>Les scanners du poste, ou pourquoi Windows ne les a pas rendus (<paramref name="Echec"/>).</summary>
public sealed record LectureScannersPoste(ScannerPoste[] Scanners, string? Echec);

/// <summary>
/// Ce que le POSTE dit des scanners, pour l'ecran « Parametres » (Pont/EcranParametres.cs, demande du 09/12/2026 : le scanner de
/// l'agent se choisit dans une vue « Parametres », ceux qui ne marcheront pas en rouge avec la raison).
///
/// Deux lectures, bornees chacune :
///   - les peripheriques « Image » de Windows (SetupAPI, sans le filtre « presents ») : un scanner installe mais eteint ou debranche
///     y reste, marque absent ; un pilote en panne y porte son code de probleme ;
///   - l'ADRESSE RESEAU d'un scanner, quand son nom la porte (les Canon DR-S150 / DR-S350NW des greffes : « DR-S150 JU410922:172.20.5.27 »,
///     table SCANNER de RIG_DEV) : un ping dit s'il repond.
/// Les scanners TWAIN ne sont pas listes par Windows : leur pilote ne se charge que dans un processus 32 bits (ExeAmiScan de RIG v2,
/// note du Brain « Greffes : tous les scanners sont en reseau »). Ceux du greffe restent connus par la table SCANNER, et leur adresse
/// par leur nom.
/// </summary>
public static partial class ScannersDuPoste
{
    /// <summary>Le temps laisse a Windows pour rendre ses peripheriques.</summary>
    public static readonly TimeSpan Delai = TimeSpan.FromSeconds(5);

    /// <summary>Le temps laisse a un scanner pour repondre au ping.</summary>
    public static readonly TimeSpan DelaiPing = TimeSpan.FromMilliseconds(1500);

    [GeneratedRegex(@"(?<![\d.])(\d{1,3}(?:\.\d{1,3}){3})(?![\d.])", RegexOptions.CultureInvariant)]
    private static partial Regex AdresseIp();

    /// <summary>L'adresse IPv4 que porte le nom d'un scanner (« DR-S150 JU410922:172.20.5.27 » -> 172.20.5.27), ou null.</summary>
    public static string? AdresseDe(string nom)
    {
        var m = AdresseIp().Match(nom ?? "");
        return m.Success && IPAddress.TryParse(m.Groups[1].Value, out _) ? m.Groups[1].Value : null;
    }

    /// <summary>Pinge chaque adresse, toutes ensemble, au plus <see cref="DelaiPing"/> chacune : vrai = elle a repondu.</summary>
    public static async Task<IReadOnlyDictionary<string, bool>> JoignablesAsync(IEnumerable<string> adresses, CancellationToken ct)
    {
        var distinctes = adresses.Distinct(StringComparer.Ordinal).ToArray();
        var reponses = await Task.WhenAll(distinctes.Select(async a =>
        {
            try
            {
                using var ping = new Ping();
                var r = await ping.SendPingAsync(IPAddress.Parse(a), DelaiPing, null, null, ct);
                return (a, r.Status == IPStatus.Success);
            }
            catch (Exception e) when (e is PingException or InvalidOperationException or FormatException)
            {
                return (a, false);
            }
        }));
        return reponses.ToDictionary(r => r.a, r => r.Item2, StringComparer.Ordinal);
    }

    /// <summary>Lit les scanners que Windows connait sur ce poste, au plus <see cref="Delai"/>.</summary>
    public static async Task<LectureScannersPoste> LireAsync(CancellationToken ct)
    {
        var lecture = Task.Run(Lire, ct);
        if (await Task.WhenAny(lecture, Task.Delay(Delai, ct)) != lecture)
            return new([], $"Windows n'a pas rendu les scanners de ce poste en {Delai.TotalSeconds:0} secondes.");
        try { return new(await lecture, null); }
        catch (Win32Exception e) { return new([], $"Windows n'a pas rendu les scanners de ce poste : {e.Message}"); }
    }

    /// <summary>Ce que Windows dit d'un peripherique, en mots d'agent ; null s'il est pret.</summary>
    public static string? Panne(bool present, int probleme)
        => !present ? "Windows ne le voit pas en ce moment : scanner éteint, débranché ou hors du réseau."
         : probleme != 0 ? $"Windows le signale en panne (problème {probleme}) : son pilote est à réinstaller."
         : null;

    // ---------------------------------------------------------------- SetupAPI : les peripheriques de la classe « Image »

    /// <summary>La classe de peripheriques des scanners et appareils photo (GUID_DEVCLASS_IMAGE).</summary>
    private static readonly Guid ClasseImage = new("6bdd1fc6-810f-11d0-bec7-08002be2092f");

    private const int SpdrpDescription = 0x00, SpdrpNomConvivial = 0x0C;
    private const int CrSucces = 0, DnAProbleme = 0x400;

    [StructLayout(LayoutKind.Sequential)]
    private struct InfoPeripherique
    {
        public int Taille;
        public Guid Classe;
        public int Instance;
        public IntPtr Reserve;
    }

    [DllImport("setupapi.dll", SetLastError = true)]
    private static extern IntPtr SetupDiGetClassDevsW(ref Guid classe, IntPtr enumerateur, IntPtr parent, int drapeaux);

    [DllImport("setupapi.dll", SetLastError = true)]
    private static extern bool SetupDiEnumDeviceInfo(IntPtr liste, int index, ref InfoPeripherique info);

    [DllImport("setupapi.dll", SetLastError = true)]
    private static extern bool SetupDiGetDeviceRegistryPropertyW(IntPtr liste, ref InfoPeripherique info, int propriete, out int type,
                                                                 byte[]? tampon, int taille, out int requis);

    [DllImport("setupapi.dll", SetLastError = true)]
    private static extern bool SetupDiDestroyDeviceInfoList(IntPtr liste);

    [DllImport("cfgmgr32.dll")]
    private static extern int CM_Get_DevNode_Status(out int statut, out int probleme, int instance, int drapeaux);

    private static ScannerPoste[] Lire()
    {
        var classe = ClasseImage;
        // Drapeaux 0 : TOUS les peripheriques de la classe, presents ou non -- un scanner eteint reste dans la liste, marque absent.
        var liste = SetupDiGetClassDevsW(ref classe, IntPtr.Zero, IntPtr.Zero, 0);
        if (liste == new IntPtr(-1)) throw new Win32Exception(Marshal.GetLastWin32Error());
        try
        {
            var lus = new List<ScannerPoste>();
            var info = new InfoPeripherique { Taille = Marshal.SizeOf<InfoPeripherique>() };
            for (var i = 0; SetupDiEnumDeviceInfo(liste, i, ref info); i++)
            {
                var nom = Propriete(liste, ref info, SpdrpNomConvivial) ?? Propriete(liste, ref info, SpdrpDescription);
                if (string.IsNullOrWhiteSpace(nom)) continue;
                var present = CM_Get_DevNode_Status(out var statut, out var probleme, info.Instance, 0) == CrSucces;
                lus.Add(new(nom.Trim(), Panne(present, present && (statut & DnAProbleme) != 0 ? probleme : 0)));
            }
            return [.. lus.DistinctBy(s => s.Nom, StringComparer.OrdinalIgnoreCase).OrderBy(s => s.Nom, StringComparer.OrdinalIgnoreCase)];
        }
        finally { SetupDiDestroyDeviceInfoList(liste); }
    }

    private static string? Propriete(IntPtr liste, ref InfoPeripherique info, int propriete)
    {
        SetupDiGetDeviceRegistryPropertyW(liste, ref info, propriete, out _, null, 0, out var requis);
        if (requis <= 0) return null;
        var tampon = new byte[requis];
        return SetupDiGetDeviceRegistryPropertyW(liste, ref info, propriete, out _, tampon, tampon.Length, out _)
            ? Encoding.Unicode.GetString(tampon).TrimEnd('\0')
            : null;
    }
}
