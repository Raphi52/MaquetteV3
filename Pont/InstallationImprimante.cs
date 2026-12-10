using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace RigV3Desktop.Pont;

/// <summary>
/// Ce que « Installer le pilote » a donne : la file creee dans Windows (<paramref name="Nom"/>, avec son <paramref name="Pilote"/>),
/// ou pourquoi elle ne l'est pas (<paramref name="Motif"/>, en mots d'agent).
/// </summary>
public sealed record ImprimanteInstallee(bool Installee, string? Nom, string? Pilote, string? Motif);

/// <summary>
/// Installe dans Windows, sur ce poste, la file d'une imprimante trouvee sur le reseau (demande du 10/12/2026 : « faut un bouton pour
/// installer le pilote » -- l'etape PILOTE de l'ecran « Parametres » disait « installez-la dans Windows » sans geste). Trois gestes de
/// Windows, joues par PowerShell (module PrintManagement) : un port TCP/IP standard vers son adresse (impression directe, 9100), son
/// pilote, puis la file. Installer une imprimante demande les droits d'administrateur de Windows : le script part donc par
/// « Executer en tant qu'administrateur » (UAC), qui demande a l'agent un compte administrateur ; un refus se dit.
/// Le pilote (<see cref="ChoisirPilote"/>) : un pilote deja installe sur ce poste pour ce modele, sinon le pilote PCL6 generique de
/// Microsoft (<see cref="PiloteGenerique"/>, livre avec Windows 10 et 11 et Windows Server 2016 et suivants : prnms005.inf), que les
/// imprimantes laser des greffes (HP, Kyocera, Ricoh, Canon) comprennent.
/// </summary>
public static partial class InstallationImprimante
{
    /// <summary>Le pilote generique de Windows, quand aucun pilote du modele n'est deja sur le poste.</summary>
    public const string PiloteGenerique = "Microsoft PCL6 Class Driver";

    /// <summary>Le temps laisse a Windows pour installer (le pilote peut prendre une minute), consentement compris.</summary>
    public static readonly TimeSpan Delai = TimeSpan.FromMinutes(3);

    /// <summary>Codes rendus par le lanceur hors du script : l'agent a refuse le consentement, ou Windows n'a pas fini a temps.</summary>
    public const int Annulee = -1223, Depassee = -2;

    /// <summary>Le numero d'un modele : au plus deux lettres et au moins trois chiffres (« M477fdn » -> « M477 », « 179fnw » -> « 179 »).</summary>
    [GeneratedRegex(@"(?<![0-9A-Za-z])([A-Za-z]{0,2}\d{3,})")]
    private static partial Regex NumeroModele();

    /// <summary>
    /// Le pilote pour <paramref name="modele"/> : un pilote <paramref name="installes"/> de la meme marque (premier mot) qui porte un
    /// numero du modele (« HP LaserJet MFP M227fdw » -> « HP LaserJet MFP M227-M231 PCL 6 ») ; sinon <see cref="PiloteGenerique"/>.
    /// Une carte reseau seule (« HP ETHERNET MULTI-ENVIRONMENT ») ne porte aucun numero : le generique.
    /// </summary>
    public static string ChoisirPilote(string? modele, IEnumerable<string> installes)
    {
        var mots = (modele ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var numeros = NumeroModele().Matches(modele ?? "").Select(m => m.Groups[1].Value).ToArray();
        if (mots.Length == 0 || numeros.Length == 0) return PiloteGenerique;
        return installes.FirstOrDefault(p => p.StartsWith(mots[0] + " ", StringComparison.OrdinalIgnoreCase)
                                             && numeros.Any(n => Regex.IsMatch(p, $@"(?<![0-9A-Za-z]){Regex.Escape(n)}(?!\d)", RegexOptions.IgnoreCase)))
               ?? PiloteGenerique;
    }

    /// <summary>
    /// Le nom de la file : ce que l'ecran affiche (<paramref name="libelle"/> : son nom DNS court ou son modele), sans les caracteres que
    /// Windows refuse dans un nom d'imprimante (\ et ,) ; s'il est deja pris par une autre file de ce poste (<paramref name="existantes"/>),
    /// suivi de son adresse.
    /// </summary>
    public static string NomDeFile(string? libelle, string adresse, IEnumerable<string> existantes)
    {
        var nom = Regex.Replace((libelle ?? "").Trim(), @"\s*[\\,]+\s*", " ").Trim();
        if (nom.Length == 0) nom = adresse;
        return nom != adresse && existantes.Contains(nom, StringComparer.OrdinalIgnoreCase) ? $"{nom} ({adresse})" : nom;
    }

    /// <summary>Un texte en chaine PowerShell litterale : entre apostrophes, chacune doublee -- les apostrophes typographiques aussi,
    /// que PowerShell prend pour des apostrophes.</summary>
    public static string Litteral(string texte) => "'" + Regex.Replace(texte, "['‘’‚‛]", m => m.Value + m.Value) + "'";

    /// <summary>
    /// Le script PowerShell : le port <paramref name="adresse"/> s'il manque, le pilote s'il manque, puis la file <paramref name="nom"/>.
    /// Une erreur est ecrite dans <paramref name="sortie"/> (la fenetre d'administrateur ne rend pas sa sortie) et rend 1.
    /// <paramref name="essai"/> : chaque ajout en -WhatIf, rien n'est change (le banc).
    /// </summary>
    public static string Script(string adresse, string nom, string pilote, string sortie, bool essai = false)
    {
        var w = essai ? " -WhatIf" : "";
        var (a, n, p) = (Litteral(adresse), Litteral(nom), Litteral(pilote));
        return $$"""
            $ErrorActionPreference = 'Stop'
            $sortie = {{Litteral(sortie)}}
            try {
              if (-not (Get-PrinterPort -Name {{a}} -ErrorAction SilentlyContinue)) { Add-PrinterPort -Name {{a}} -PrinterHostAddress {{a}}{{w}} }
              if (-not (Get-PrinterDriver -Name {{p}} -ErrorAction SilentlyContinue)) { Add-PrinterDriver -Name {{p}}{{w}} }
              Add-Printer -Name {{n}} -DriverName {{p}} -PortName {{a}}{{w}}
              exit 0
            } catch {
              [IO.File]::WriteAllText($sortie, $_.Exception.Message, [Text.Encoding]::UTF8)
              exit 1
            }
            """;
    }

    /// <summary>Lance un script PowerShell et rend son code de sortie (ou <see cref="Annulee"/>, <see cref="Depassee"/>).</summary>
    public delegate Task<int> Lanceur(string script, CancellationToken ct);

    /// <summary>
    /// Installe la file <paramref name="nom"/> vers <paramref name="adresse"/> avec <paramref name="pilote"/>, par
    /// <paramref name="lancer"/> (en administrateur par defaut), et dit ce que Windows a fait.
    /// </summary>
    public static async Task<ImprimanteInstallee> InstallerAsync(string adresse, string nom, string pilote, Lanceur? lancer = null,
                                                                 bool essai = false, CancellationToken ct = default)
    {
        var sortie = Path.Combine(Path.GetTempPath(), $"rigv3-imprimante-{Guid.NewGuid():N}.txt");
        try
        {
            var code = await (lancer ?? ((s, c) => EnAdministrateurAsync(s, Delai, c)))(Script(adresse, nom, pilote, sortie, essai), ct);
            var erreur = File.Exists(sortie) ? File.ReadAllText(sortie).Trim() : "";
            return code switch
            {
                0 => new(true, nom, pilote, null),
                Annulee => new(false, null, null, "Installation annulée : Windows installe une imprimante avec un compte administrateur, et il n'a pas eu son accord."),
                Depassee => new(false, null, null, $"Windows n'a pas fini l'installation en {Delai.TotalMinutes:0} minutes : relisez la liste dans un moment."),
                _ => new(false, null, null, $"Windows n'a pas installé l'imprimante : {(erreur.Length > 0 ? erreur : $"échec (code {code}).")}"),
            };
        }
        finally
        {
            try { File.Delete(sortie); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    /// <summary>
    /// Lance le script par « Executer en tant qu'administrateur » (fenetre cachee) et attend sa fin, au plus <paramref name="delai"/>
    /// (<see cref="Delai"/> ici, <see cref="InstallationScanner.Delai"/> pour le pilote d'un scanner). Hors du fil de l'ecran : Windows
    /// attend le consentement de l'agent avant de rendre la main.
    /// </summary>
    internal static Task<int> EnAdministrateurAsync(string script, TimeSpan delai, CancellationToken ct) => Task.Run(async () =>
    {
        var info = new ProcessStartInfo("powershell.exe",
            "-NoProfile -NonInteractive -ExecutionPolicy Bypass -WindowStyle Hidden -EncodedCommand "
            + Convert.ToBase64String(Encoding.Unicode.GetBytes(script)))
        {
            UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden,
        };
        try
        {
            using var processus = Process.Start(info);
            if (processus is null) return 1;
            using var borne = CancellationTokenSource.CreateLinkedTokenSource(ct);
            borne.CancelAfter(delai);
            await processus.WaitForExitAsync(borne.Token);
            return processus.ExitCode;
        }
        catch (Win32Exception e) when (e.NativeErrorCode == 1223) { return Annulee; } // ERROR_CANCELLED : consentement refuse
        catch (OperationCanceledException) { return Depassee; }
    }, ct);

    /// <summary>Les pilotes d'imprimante installes sur ce poste (registre du spouleur, architecture de Windows), sans droits.</summary>
    public static string[] PilotesInstalles()
    {
        var environnement = RuntimeInformation.OSArchitecture switch
        {
            Architecture.Arm64 => "Windows ARM64",
            Architecture.X64 => "Windows x64",
            _ => "Windows NT x86",
        };
        using var cle = Registry.LocalMachine.OpenSubKey($@"SYSTEM\CurrentControlSet\Control\Print\Environments\{environnement}\Drivers");
        if (cle is null) return [];
        return [.. cle.GetSubKeyNames().SelectMany(version =>
        {
            using var sous = cle.OpenSubKey(version);
            return sous?.GetSubKeyNames() ?? [];
        })];
    }
}
