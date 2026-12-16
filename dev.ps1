# Lance RIG V3 en mode developpement, avec reprise a chaud.
#
#   .\dev.ps1          sur les DONNEES DE DEVELOPPEMENT (copie de RIG_DEV telle quelle,
#                      serveur V3 local : donnees-dev.ps1), le mode par defaut depuis le
#                      2026-11-24 -- NeoRIG est le vrai projet, plus une maquette
#   .\dev.ps1 -Demo    sur les donnees de demonstration (Metier/JeuDemo.cs), sans serveur
#
# Rien a faire a la main :
#  - ecrans React (web/src, .tsx/.ts) : le serveur Vite, lance ici, les reprend
#    A CHAUD dans la fenetre ouverte -- l'ecran se redessine en gardant son
#    etat, sans recharger la page ni relancer l'application. La fenetre charge
#    sa page depuis ce serveur (variable RIGV3_VITE, Pont/PageWeb.cs) ;
#  - code C# : dotnet watch applique la modification dans l'application qui
#    tourne ;
#  - CSS / images de wwwroot : la fenetre surveille elle-meme les sources et
#    recharge sa page toute seule. L'application ne redemarre pas.
#
# Si une modification C# est trop profonde pour etre appliquee a chaud
# (« rude edit »), l'application est relancee automatiquement.

param([switch]$Demo)

# --- DONNEES DE DEVELOPPEMENT (par defaut ; -Demo pour la demonstration). EN PREMIER :
# un echec s'arrete ici et le dit, AVANT de fermer l'instance ouverte et sans rien
# laisser tourner -- jamais de retour discret a la demonstration, et jamais une
# fenetre fermee pour rien (Docker arrete : l'utilisateur garde son application).
# donnees-dev.ps1 pose RIGV3_SERVEUR, RIGV3_COMPTE et RIGV3_GREFFES dans ce
# processus : dotnet watch, puis l'application, en heritent.
if (-not $Demo) {
    try { & (Join-Path $PSScriptRoot 'donnees-dev.ps1') }
    catch {
        Write-Host "Donnees de developpement indisponibles : $($_.Exception.Message)" -ForegroundColor Red
        Write-Host 'Pour ouvrir quand meme sur la demonstration : .\dev.ps1 -Demo' -ForegroundColor DarkGray
        exit 1
    }
} else {
    # Une console qui a deja lance donnees-dev.ps1 garde ces variables : -Demo les retire.
    Remove-Item Env:RIGV3_SERVEUR, Env:RIGV3_COMPTE, Env:RIGV3_GREFFES -ErrorAction SilentlyContinue
}

# Une instance deja ouverte VERROUILLE RigV3Desktop.exe : la premiere
# compilation de watch echouerait (MSB3027). On ferme donc l'instance
# lancee depuis CE dossier -- et elle seule, jamais tous les processus
# portant ce nom.
$exe = Join-Path $PSScriptRoot 'bin\Debug\net10.0-windows\RigV3Desktop.exe'
Get-Process -Name 'RigV3Desktop' -ErrorAction SilentlyContinue |
    Where-Object { $_.Path -eq $exe } |
    ForEach-Object {
        $null = $_.CloseMainWindow()
        if (-not $_.WaitForExit(5000)) { $_.Kill(); $_.WaitForExit(5000) }
    }

$env:DOTNET_WATCH_RESTART_ON_RUDE_EDIT = '1'
$env:DOTNET_USE_POLLING_FILE_WATCHER = '0'
$env:DOTNET_ENVIRONMENT = 'Development'

# --- SERVEUR VITE (ecrans React a chaud, 19/11/2026, retrait de Blazor).
# Un port LIBRE, choisi ici : deux copies du depot peuvent tourner en meme
# temps sans se disputer le 5173 de Vite. strictPort (vite.config.ts) : si le
# port est pris entre-temps, Vite s'arrete au lieu d'en prendre un autre que la
# fenetre ne connaitrait pas.
$web = Join-Path $PSScriptRoot 'web'
# PAQUETS A JOUR AVANT VITE (19/11/2026). La regle est la cible InstallerWeb
# du .csproj (marqueur plus ancien que package.json / package-lock.json =>
# npm ci). Elle DOIT passer ici, avant Vite : sinon c'est le premier build de
# dotnet watch qui lance npm ci, alors que Vite tient deja node_modules --
# Windows refuse d'effacer les fichiers charges, l'installation s'arrete a
# moitie (14 paquets sur 77) et aucune fenetre ne s'ouvre. Faite ici, la cible
# est a jour quand watch la rejoue : elle ne tourne plus.
& dotnet msbuild "$PSScriptRoot\RigV3Desktop.csproj" -t:InstallerWeb -v:m -nologo
if ($LASTEXITCODE -ne 0) { Write-Host 'Paquets npm non installes : le serveur Vite ne peut pas demarrer.' -ForegroundColor Red; exit 1 }
$ecoute = [System.Net.Sockets.TcpListener]::new([System.Net.IPAddress]::Loopback, 0)
$ecoute.Start(); $port = $ecoute.LocalEndpoint.Port; $ecoute.Stop()
$adresseVite = "http://127.0.0.1:$port/"
$vite = Start-Process -FilePath 'cmd.exe' -ArgumentList '/c', "npm run dev -- --port $port" `
    -WorkingDirectory $web -NoNewWindow -PassThru

# La fenetre ne doit pas s'ouvrir avant que la page soit servie : elle
# afficherait « page introuvable ». On attend la premiere reponse de Vite.
$pret = $false
for ($i = 0; $i -lt 60 -and -not $vite.HasExited; $i++) {
    try {
        $null = Invoke-WebRequest -Uri $adresseVite -UseBasicParsing -TimeoutSec 2
        $pret = $true; break
    } catch { Start-Sleep -Milliseconds 500 }
}
if (-not $pret) {
    Write-Host "Le serveur Vite n'a pas repondu sur $adresseVite : arret." -ForegroundColor Red
    if (-not $vite.HasExited) { & taskkill /PID $vite.Id /T /F | Out-Null }
    exit 1
}
# Herite par dotnet watch, donc par l'application qu'il lance.
$env:RIGV3_VITE = $adresseVite

Write-Host 'RIG V3 - mode developpement (reprise a chaud).' -ForegroundColor Cyan
Write-Host "Ecrans React (.tsx) : Vite sur $adresseVite. C#, CSS : repris automatiquement, sans redemarrage." -ForegroundColor DarkGray

# dotnet watch ne relance JAMAIS une application qui s'est fermee : il
# affiche « Exited / Waiting for a file to change » et Ctrl+R est inactif
# dans cet etat (dotnet/sdk#34029). La reprise a chaud est alors morte.
# On surveille donc l'application, et la FACON dont elle est partie decide.
# Son parent est le « dotnet run » de watch ; l'ordre des deux sorties dit
# qui a ferme (mesure du 19/11/2026, dotnet watch 10.0.402) :
#  - redemarrage par watch (« rude edit ») : watch tue « dotnet run » D'ABORD
#    (code -1), l'application suit ~40 ms apres avec le code 0. Watch la
#    relance lui-meme une fois recompilee : on attend, sans rien tuer ;
#  - fermeture par l'utilisateur : l'application part d'abord, code 0, et
#    « dotnet run » la suit. On arrete CE watch et le script. La relancer la
#    faisait revenir a chaque fermeture, sans fin (le bouton « Lancer »
#    d'Autowin, qui joue ce script, semblait lancer en boucle). Le code 0 seul
#    ne suffit pas : un redemarrage par watch rend 0 aussi ;
#  - autre code, application partie d'abord : plantage ou arret force. On
#    relance CE watch (pid lance ici, et lui seul) pour garder la reprise a
#    chaud ;
#  - trois arrets de suite moins de 30 s apres le demarrage : elle plante au
#    lancement, la relancer ne la reparera pas. On s'arrete.
# Ctrl+C dans cette console arrete tout. Dans TOUS les cas, le serveur Vite
# lance plus haut (pid lance ici, et lui seul) est arrete en sortant.
#
# L'APPLICATION, C'EST LA FENETRE LANCEE PAR CE WATCH (16/12/2026, conv-2628) :
# watch -> dotnet-watch -> « dotnet run » -> RigV3Desktop.exe. Le carnet Jarvitel
# (RigV3Desktop.exe --jarvitel, lance par l'application) et l'instance d'un agent
# sur un bureau cache ont le MEME exe : reconnus a leur chemin, ils etaient pris
# pour elle. Rejoue : fenetre principale fermee, carnet ouvert -> ce script ne
# voyait rien, la compilation suivante echouait (MSB3027, dll tenue par le
# carnet) et la fenetre ne revenait jamais.
function Get-AppRig([int]$idWatch) {
    $tous = @{}
    Get-CimInstance Win32_Process -Filter "Name='dotnet.exe' or Name='RigV3Desktop.exe'" -ErrorAction SilentlyContinue |
        ForEach-Object { $tous[[int]$_.ProcessId] = $_ }
    foreach ($p in @($tous.Values | Where-Object { $_.ExecutablePath -eq $exe })) {
        $parent = $tous[[int]$p.ParentProcessId]
        while ($parent -and $parent.Name -eq 'dotnet.exe') {
            if ([int]$parent.ProcessId -eq $idWatch) { return Get-Process -Id $p.ProcessId -ErrorAction SilentlyContinue }
            $parent = $tous[[int]$parent.ParentProcessId]
        }
    }
}
# Vrai tant que watch compile ou lance (« dotnet build » / « dotnet run », enfants de dotnet-watch).
function Test-WatchTravaille([int]$idWatch) {
    $tous = @(Get-CimInstance Win32_Process -Filter "Name='dotnet.exe'" -ErrorAction SilentlyContinue)
    $outil = @($tous | Where-Object { $_.ParentProcessId -eq $idWatch } | ForEach-Object { $_.ProcessId })
    [bool]($tous | Where-Object { $outil -contains $_.ParentProcessId })
}
# Arrete watch SANS emporter le carnet. « dotnet watch » tient dotnet-watch et tout ce qui en descend
# dans un Job Windows qui tue a sa fermeture : tue en premier, il fermait le carnet de l'utilisateur
# (rejoue le 16/12/2026). dotnet-watch arrete d'abord, « dotnet watch » finit seul et libere ce Job.
function Stop-Watch($watch) {
    Get-CimInstance Win32_Process -Filter "ParentProcessId=$($watch.Id) and Name='dotnet.exe'" -ErrorAction SilentlyContinue |
        ForEach-Object { & taskkill /PID $_.ProcessId /T /F | Out-Null }
    if (-not $watch.WaitForExit(5000)) {
        & taskkill /PID $watch.Id /T /F | Out-Null
        $watch.WaitForExit(10000) | Out-Null
    }
}
function Get-ParentRig($app) {
    $idParent = (Get-CimInstance Win32_Process -Filter "ProcessId=$($app.Id)" -ErrorAction SilentlyContinue).ParentProcessId
    if (-not $idParent) { return $null }
    $parent = Get-Process -Id $idParent -ErrorAction SilentlyContinue
    if ($parent) { $null = $parent.Handle }
    $parent
}

$codeSortie = 0
try {
    $plantagesAuDemarrage = 0
    # UNE FENETRE ATTENDUE QUI NE REVIENT PAS (16/12/2026, conv-2628). Apres un redemarrage, si
    # la compilation de watch echoue parce qu'un fichier est tenu un instant (compiler.ps1 ou un
    # banc lance en meme temps : CS2012 ; instance d'un agent sur le meme exe : MSB3027), watch
    # affiche « Fix the error to continue » et n'essaie plus jamais seul. Sans compilation ni
    # fenetre pendant ~16 s, on le relance, 5 fois au plus ; ensuite (vraie erreur de code) on le
    # laisse attendre la correction, comme avant.
    $attendue = $false; $relances = 0
    while ($true) {
        $watch = Start-Process dotnet -NoNewWindow -PassThru -ArgumentList @(
            'watch', 'run', '--project', "`"$PSScriptRoot\RigV3Desktop.csproj`"", '--non-interactive')
        $app = $null; $parent = $null; $vue = $false; $absente = 0; $repos = 0
        while (-not $watch.HasExited) {
            Start-Sleep -Seconds 2
            if ($app -and -not $app.HasExited) { continue }
            $vivante = Get-AppRig $watch.Id
            if ($vivante) {
                # Les handles ouverts pendant que les processus vivent gardent leur
                # code et leur heure de sortie lisibles : sans eux, ils restent vides.
                $app = $vivante; $null = $app.Handle
                $parent = Get-ParentRig $app
                $vue = $true; $absente = 0; $attendue = $false; $relances = 0
                continue
            }
            if (-not $app) {
                if (-not $attendue -or $relances -ge 5) { continue }
                if (Test-WatchTravaille $watch.Id) { $repos = 0 } else { $repos++ }
                if ($repos -lt 8) { continue }
                break
            }
            $absente++
            # « dotnet run » suit l'application de quelques ms : on l'attend ~6 s au plus.
            if ($parent -and -not $parent.HasExited -and $absente -lt 3) { continue }
            if ($parent -and $parent.HasExited -and $parent.ExitTime -le $app.ExitTime) {
                Write-Host 'Redemarrage par dotnet watch : la fenetre revient apres la compilation.' -ForegroundColor DarkGray
                $app = $null; $parent = $null; $absente = 0; $attendue = $true; $repos = 0
                continue
            }
            break
        }
        if (-not $vue -and -not $attendue) { break }  # watch mort sans jamais lancer l'app : erreur de build, on s'arrete
        if (-not $watch.HasExited) { Stop-Watch $watch }
        if ($attendue) {
            # Ici avec 5 relances, watch s'est arrete de lui-meme : recommencer tournerait en rond.
            if ($relances -ge 5) { $codeSortie = 1; break }
            $relances++
            Write-Host "La fenetre n'est pas revenue (fichier tenu par une autre compilation ou une autre instance) : relance de dotnet watch ($relances/5)..." -ForegroundColor Yellow
            continue
        }
        if (-not $app -or -not $app.HasExited) { continue }  # watch tombe seul : on le relance, comme avant
        if ($app.ExitCode -eq 0) {
            Write-Host 'Application fermee : fin du mode developpement.' -ForegroundColor Yellow
            # Un carnet encore ouvert charge sa page depuis CE Vite : on le sert jusqu'a sa fermeture.
            $carnets = @(Get-CimInstance Win32_Process -Filter "Name='RigV3Desktop.exe'" -ErrorAction SilentlyContinue |
                Where-Object { $_.ExecutablePath -eq $exe -and $_.CommandLine -like '*--jarvitel*' })
            if ($carnets) {
                Write-Host 'Le carnet est encore ouvert : le serveur Vite s''arretera avec lui.' -ForegroundColor DarkGray
                Wait-Process -Id $carnets.ProcessId -ErrorAction SilentlyContinue
            }
            break
        }
        if (($app.ExitTime - $app.StartTime).TotalSeconds -lt 30) { $plantagesAuDemarrage++ } else { $plantagesAuDemarrage = 0 }
        if ($plantagesAuDemarrage -ge 3) {
            Write-Host "L'application retombe des son demarrage (code $($app.ExitCode)) : arret. Corrige l'erreur puis relance." -ForegroundColor Red
            $codeSortie = 1
            break
        }
        Write-Host "Application arretee (code $($app.ExitCode)) : relance de dotnet watch..." -ForegroundColor Yellow
    }
}
finally {
    if (-not $vite.HasExited) { & taskkill /PID $vite.Id /T /F | Out-Null }
}
exit $codeSortie
