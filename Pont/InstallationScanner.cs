using System.IO;
using System.Net.Http;
using System.Text.RegularExpressions;

namespace RigV3Desktop.Pont;

/// <summary>
/// Ce que « Installer le pilote » d'un scanner a donne : le pilote Canon installe et le scanner enregistre sur ce poste
/// (<paramref name="Installe"/>, <paramref name="Motif"/> le dit), ou pourquoi il ne l'est pas (<paramref name="Motif"/>, en mots d'agent).
/// </summary>
public sealed record ScannerInstalle(bool Installe, string? Motif);

/// <summary>
/// Installe sur ce poste, SANS l'assistant de Canon, le pilote d'un scanner Canon DR-S du greffe et y enregistre le scanner par son
/// adresse (demande du 10/12/2026 : « pareil pour les scanners » -- le bouton « Installer le pilote » des imprimantes ; puis, l'assistant
/// essaye : « ça m'ouvre un wizard et tout c galere c mieu de passer par CLI sans faire chier le user »).
///
/// Les scanners des greffes sont des Canon DR-S150 / DR-S350NW (note du Brain « Greffes : tous les scanners sont en reseau »), que seul
/// le pilote Canon fait marcher : Windows n'en livre aucun. Trois gestes, joues par un seul script PowerShell en administrateur (un
/// seul accord de Windows, fenetre cachee) :
///   1. le pilote, s'il manque : l'installateur InstallShield de Canon en mode silencieux, « /S /v"/qn /norestart" » (l'aide de
///      x64\setup.exe le dit : « For silent mode use: /S /v/qn ») ; son paquet n'a aucune condition qui l'arrete sans fenetre (seule
///      LaunchCondition : VersionNT >= 600 ; l'avertissement « ancien pilote » n'est qu'un dialogue). Il installe aussi le service
///      Windows « DriverNetworkMonitor » de Canon (<see cref="Service"/>) ;
///   2. le scanner : le fichier &lt;adresse&gt;.ini que ce service lit dans ProgramData\Canon Electronics\Scanner drivers\NetworkDriver
///      (<see cref="Ini"/>, au format de celui qu'il a ecrit sur rigappdevmoteur pour 172.20.6.218) ;
///   3. la source TWAIN : le service la cree de lui-meme, twain_32\Canon Electronics\&lt;DRS100|DRS300&gt;.&lt;adresse&gt;.ds, d'apres ce
///      fichier (mesure le 10/12/2026 sur rigappdevmoteur : 172.20.64.28.ini ecrit a la main -> DRS300.172.20.64.28.ds cree 10 s
///      apres) ; le script l'attend.
/// Le modele et le numero de serie viennent du scanner lui-meme, par eSCL (<see cref="LireEscl"/>) : le pilote nomme sa source
/// « &lt;modele&gt; &lt;serie&gt;:&lt;adresse&gt; » (« DR-S150 JU410922:172.20.6.218 »), le nom que RIG v2 enregistre.
///
/// Les installateurs (<see cref="Dossier"/>, LISEZMOI.txt) : ceux de Canon, telecharges le 10/12/2026 et signes « CANON ELECTRONICS
/// INC », chacun DECOMPRESSE a cote de son .exe (l'.exe est une archive auto-extractible de Canon, sans mode silencieux connu) --
/// DR-S100Series_Driver_* pour les DR-S130 / DR-S150, DR-S300Series_Driver_* pour les DR-S250N / DR-S350NW (<see cref="Famille"/>).
/// </summary>
public static partial class InstallationScanner
{
    /// <summary>Ou sont rangees les installations des pilotes Canon DR-S.</summary>
    public const string Dossier = @"\\ged2\rig\Composants\Pilotes\Canon DR-S";

    /// <summary>Les familles de pilotes Canon : le debut du nom de leur installateur.</summary>
    public const string FamilleDrS100 = "DR-S100Series", FamilleDrS300 = "DR-S300Series";

    /// <summary>Le service Windows du pilote Canon qui cree la source TWAIN d'un scanner reseau d'apres son fichier .ini.</summary>
    public const string Service = "DriverNetworkMonitor";

    /// <summary>Le temps laisse a l'installation : le paquet de Canon fait 130 Mo, lus sur le partage, consentement compris.</summary>
    public static readonly TimeSpan Delai = TimeSpan.FromMinutes(10);

    /// <summary>Un Canon DR-S et le premier chiffre de son modele : « DR-S150 », « DR-S350NW », « imageFORMULA DR S150 ».</summary>
    [GeneratedRegex(@"(?<![0-9A-Za-z])DR[-\s]?S\s?([123])\d{2}(?!\d)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ModeleDrS();

    /// <summary>Un modele Canon DR-S complet, ses lettres comprises : « DR-S350NW », « DR S150 », « DR-S150 » d'un nom de source.</summary>
    [GeneratedRegex(@"(?<![0-9A-Za-z])DR[-\s]?S\s?(\d{3})([A-Za-z]{0,3})(?![0-9A-Za-z])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ModeleComplet();

    /// <summary>Le numero de serie dans le nom que le pilote donne a sa source : « DR-S150 JU410922:172.20.6.218 » -> JU410922.</summary>
    [GeneratedRegex(@"DR-S\d{3}[A-Za-z]*\s+([0-9A-Za-z]+):", RegexOptions.CultureInvariant)]
    private static partial Regex SerieDansNom();

    [GeneratedRegex(@"<pwg:MakeAndModel>\s*([^<]*?)\s*</pwg:MakeAndModel>", RegexOptions.CultureInvariant)]
    private static partial Regex EsclModele();

    [GeneratedRegex(@"<pwg:SerialNumber>\s*([0-9A-Za-z]+)\s*</pwg:SerialNumber>", RegexOptions.CultureInvariant)]
    private static partial Regex EsclSerie();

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

    /// <summary>La source principale du pilote de <paramref name="famille"/> dans twain_32\Canon Electronics, sans « .ds » : sa presence
    /// dit que le pilote est installe, et le service nomme la source d'un scanner « &lt;elle&gt;.&lt;adresse&gt;.ds ».</summary>
    public static string SourcePrincipale(string famille) => famille == FamilleDrS100 ? "DRS100" : "DRS300";

    /// <summary>Le premier modele Canon DR-S complet que nomment <paramref name="textes"/>, ecrit comme Canon : « DR-S350NW ».</summary>
    public static string? Modele(params string?[] textes)
    {
        foreach (var t in textes)
            if (ModeleComplet().Match(t ?? "") is { Success: true } m)
                return $"DR-S{m.Groups[1].Value}{m.Groups[2].Value.ToUpperInvariant()}";
        return null;
    }

    /// <summary>Le numero de serie que porte le nom d'une source du pilote (le nom au greffe d'un scanner deja declare) ; null sans.</summary>
    public static string? SerieDuNom(string? nom) => SerieDansNom().Match(nom ?? "") is { Success: true } m ? m.Groups[1].Value : null;

    /// <summary>Le modele (<see cref="Modele"/>) et le numero de serie qu'un scanner donne dans ses capacites eSCL
    /// (« &lt;pwg:MakeAndModel&gt;CANON DR-S350NW », « &lt;pwg:SerialNumber&gt;KK0401298 », lus sur 172.20.64.28 le 10/12/2026).</summary>
    public static (string? Modele, string? Serie) LireEscl(string? xml)
        => (Modele(EsclModele().Match(xml ?? "") is { Success: true } m ? m.Groups[1].Value : null),
            EsclSerie().Match(xml ?? "") is { Success: true } s ? s.Groups[1].Value : null);

    private static readonly HttpClient Web = new() { Timeout = TimeSpan.FromSeconds(4) };

    /// <summary>Lit le modele et le numero de serie du scanner <paramref name="adresse"/> par eSCL ; (null, null) s'il ne repond pas.</summary>
    public static async Task<(string? Modele, string? Serie)> IdentiteAsync(string adresse, CancellationToken ct)
    {
        try
        {
            return LireEscl(await Web.GetStringAsync($"http://{adresse}/eSCL/ScannerCapabilities", ct));
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or InvalidOperationException)
        {
            return (null, null);
        }
    }

    /// <summary>
    /// Le fichier &lt;adresse&gt;.ini que le service du pilote lit pour creer la source du scanner, ligne pour ligne comme celui qu'il a
    /// ecrit lui-meme sur rigappdevmoteur (« ProductName=CANON DR-S150 », « ConnectionType=3 »...). Le nom reseau et l'adresse materielle
    /// restent vides (le service s'en passe : mesure sur rigappdevmoteur) ; AutoDelete=0 : le service ne l'efface pas quand le scanner
    /// est eteint, comme il le fait des scanners qu'il a trouves seul.
    /// </summary>
    public static string Ini(string modele, string? serie, string adresse) => string.Join("\r\n",
        "[NetworkDriver]", $"ProductName=CANON {modele}", $"IPAddress={adresse}", $"SerialNumber={serie}", "DeviceName=", "MacAddress=",
        "ConnectionType=3", $"ProductNameNoCanon={modele}", $"ProductNameNoHyphen={modele.Replace("-", "", StringComparison.Ordinal)}",
        "IPVersion=IPv4", "AutoDelete=0", "");

    /// <summary>
    /// L'installateur silencieux de <paramref name="famille"/> parmi les dossiers <paramref name="paquets"/> (chemin, date) : dans le
    /// plus recent dont le nom commence par « famille_Driver_ », le setup.exe d'InstallShield de Canon -- x64\bin\setup.exe pour le
    /// DR-S100 (son x64\setup.exe choisit la langue puis le lance), x64\setup.exe pour le DR-S300 ; null s'il n'y en a aucun.
    /// <paramref name="existe"/> : un fichier est-il la.
    /// </summary>
    public static string? Installateur(string famille, IEnumerable<(string Chemin, DateTime Date)> paquets, Func<string, bool> existe)
        => paquets.Where(p => Path.GetFileName(p.Chemin).StartsWith(famille + "_Driver_", StringComparison.OrdinalIgnoreCase))
                  .OrderByDescending(p => p.Date).ThenByDescending(p => p.Chemin, StringComparer.OrdinalIgnoreCase)
                  .SelectMany(p => new[] { Path.Combine(p.Chemin, "x64", "bin", "setup.exe"), Path.Combine(p.Chemin, "x64", "setup.exe") })
                  .FirstOrDefault(existe);

    /// <summary>
    /// Le script PowerShell, joue en administrateur : le pilote s'il manque (<paramref name="setup"/> en silencieux), le fichier
    /// <paramref name="ini"/> du scanner, le service demarre, puis la source du scanner attendue <paramref name="attente"/> secondes.
    /// Le service met de cote le fichier d'un scanner qu'il ne joint pas en le renommant « &lt;adresse&gt;.ini.offline » (mesure le
    /// 11/12/2026, DR-S150 eteint, juste apres l'installation de son pilote ; recliquer l'a fait passer) : le script retire un tel
    /// fichier reste d'un essai precedent avant d'ecrire le sien, et le dit des qu'il reparait au lieu d'attendre la fin du delai.
    /// Une erreur est ecrite dans <paramref name="sortie"/> (la fenetre d'administrateur ne rend pas sa sortie) et rend 1.
    /// <paramref name="twain"/>, <paramref name="reseau"/> : les dossiers de Windows par defaut, des dossiers jetables au banc ;
    /// <paramref name="service"/> vide : aucun service a voir (le banc).
    /// </summary>
    public static string Script(string setup, string principale, string adresse, string ini, string sortie,
                                string? twain = null, string? reseau = null, string service = Service, int attente = 60)
    {
        static string L(string t) => InstallationImprimante.Litteral(t);
        var dossierTwain = twain is null ? "(Join-Path $env:windir 'twain_32\\Canon Electronics')" : L(twain);
        var dossierReseau = reseau is null ? "(Join-Path $env:ProgramData 'Canon Electronics\\Scanner drivers\\NetworkDriver')" : L(reseau);
        return $$"""
            $ErrorActionPreference = 'Stop'
            $sortie = {{L(sortie)}}
            try {
              $twain = {{dossierTwain}}
              $service = {{L(service)}}
              $pilote = (Test-Path -LiteralPath (Join-Path $twain {{L(principale + ".ds")}})) -and ($service -eq '' -or (Get-Service -Name $service -ErrorAction SilentlyContinue))
              if (-not $pilote) {
                $p = Start-Process -FilePath {{L(setup)}} -ArgumentList '/S /v"/qn /norestart"' -Wait -PassThru -WindowStyle Hidden
                if ($p.ExitCode -ne 0 -and $p.ExitCode -ne 3010) { throw "l'installateur de Canon a rendu le code $($p.ExitCode)." }
              }
              $reseau = {{dossierReseau}}
              [void][IO.Directory]::CreateDirectory($reseau)
              $miseDeCote = Join-Path $reseau {{L(adresse + ".ini.offline")}}
              if (Test-Path -LiteralPath $miseDeCote) { Remove-Item -LiteralPath $miseDeCote -Force }
              [IO.File]::WriteAllText((Join-Path $reseau {{L(adresse + ".ini")}}), {{L(ini)}}, [Text.Encoding]::ASCII)
              if ($service -ne '' -and (Get-Service -Name $service).Status -ne 'Running') { Start-Service -Name $service }
              $source = Join-Path $twain {{L($"{principale}.{adresse}.ds")}}
              $fin = [DateTime]::Now.AddSeconds({{attente}})
              while (-not (Test-Path -LiteralPath $source)) {
                if (Test-Path -LiteralPath $miseDeCote) { throw "le service du pilote Canon n'a pas joint le scanner {{adresse}} et l'a mis de côté : vérifiez qu'il est allumé, puis recliquez « Installer le pilote »." }
                if ([DateTime]::Now -gt $fin) { throw "le pilote est installé, mais son service n'a pas créé la source de {{adresse}} en {{attente}} s." }
                Start-Sleep -Milliseconds 500
              }
              exit 0
            } catch {
              [IO.File]::WriteAllText($sortie, $_.Exception.Message, [Text.Encoding]::UTF8)
              exit 1
            }
            """;
    }

    /// <summary>Lit le modele et le numero de serie d'un scanner (<see cref="IdentiteAsync"/> par defaut).</summary>
    public delegate Task<(string? Modele, string? Serie)> Identite(string adresse, CancellationToken ct);

    /// <summary>
    /// Installe le pilote du scanner <paramref name="nom"/> (son nom dans les scanners du greffe, ou son modele lu sur le reseau)
    /// d'adresse <paramref name="adresse"/>, pris dans <paramref name="dossier"/>, et l'y enregistre, par <paramref name="lancer"/> (en
    /// administrateur par defaut), et dit ce que Windows a fait.
    /// </summary>
    public static async Task<ScannerInstalle> InstallerAsync(string? nom, string adresse, string dossier = Dossier,
                                                             InstallationImprimante.Lanceur? lancer = null, Identite? identite = null,
                                                             CancellationToken ct = default)
    {
        if (Famille(nom) is not { } famille)
            return new(false, "L'écran n'a l'installateur que des Canon DR-S150 et DR-S350NW : installez le pilote de ce scanner à la main.");
        // L'adresse entre dans un script joue en administrateur : une IPv4 ecrite telle quelle, rien d'autre.
        if (!System.Net.IPAddress.TryParse(adresse, out var ip) || ip.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork || ip.ToString() != adresse)
            return new(false, $"« {adresse} » n'est pas une adresse IPv4 : le pilote Canon enregistre un scanner par son adresse.");
        (string, DateTime)[] paquets;
        try
        {
            paquets = await Task.Run(() => new DirectoryInfo(dossier).EnumerateDirectories().Select(d => (d.FullName, d.LastWriteTimeUtc)).ToArray(), ct);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return new(false, $"Les installations des pilotes Canon ({dossier}) ne s'ouvrent pas depuis ce poste : {e.Message}");
        }
        if (Installateur(famille, paquets, File.Exists) is not { } setup)
            return new(false, $"Aucune installation {famille} décompressée dans {dossier}.");
        var (modeleLu, serieLue) = await (identite ?? IdentiteAsync)(adresse, ct);
        var modele = modeleLu ?? Modele(nom)!;
        var sortie = Path.Combine(Path.GetTempPath(), $"rigv3-scanner-{Guid.NewGuid():N}.txt");
        try
        {
            var script = Script(setup, SourcePrincipale(famille), adresse, Ini(modele, serieLue ?? SerieDuNom(nom), adresse), sortie);
            var code = await (lancer ?? ((s, c) => InstallationImprimante.EnAdministrateurAsync(s, Delai, c)))(script, ct);
            var erreur = File.Exists(sortie) ? File.ReadAllText(sortie).Trim() : "";
            return code switch
            {
                0 => new(true, $"Pilote Canon installé, sans assistant : le scanner {adresse} est enregistré sur ce poste."),
                InstallationImprimante.Annulee => new(false, "Installation annulée : Windows installe un pilote avec un compte administrateur, et il n'a pas eu son accord."),
                InstallationImprimante.Depassee => new(false, $"L'installation Canon n'a pas fini en {Delai.TotalMinutes:0} minutes : relisez la liste dans un moment."),
                _ => new(false, $"L'installation Canon n'a pas abouti : {(erreur.Length > 0 ? erreur : $"échec (code {code}).")}"),
            };
        }
        finally
        {
            try { File.Delete(sortie); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }
}
