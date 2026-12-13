# Windows PowerShell. Le Task Manager est active separement, jamais implicitement.
[CmdletBinding()]
param(
    [Parameter(Mandatory,Position=0)]
    [ValidateSet('demarrer','reprendre','etat','rig','amitel','veiller','pause','arreter','export','seconde','verifier')]
    [string]$Action,
    [ValidatePattern('^[a-z0-9-]{1,28}$')][string]$Nom = 'local',
    [switch]$Tests,
    [switch]$Deuxieme
)
$ErrorActionPreference = 'Stop'
$racine = (Resolve-Path "$PSScriptRoot\..\..").Path
$rep = Join-Path ([IO.Path]::GetTempPath()) "jarvitel-pilote-$Nom"
$a = 'Outils/Jarvitel/Autowin/bin/Debug/net10.0/RigV3.Jarvitel.Autowin.dll'
$b = 'tests/JarvitelLivraisonCheck/bin/Debug/net10.0/JarvitelLivraisonCheck.dll'
$banc = 'tests\JarvitelParcoursCheck\bin\Debug\net10.0'
$sortie = Join-Path $rep $banc
$s = 'JarvitelSuiviCheck.dll'
$v = 'Outils/Jarvitel/Verification/bin/Debug/net10.0/RigV3.Verification.dll'

function Lire-JsonLocal($chemin) {
    Get-Content -Raw -Encoding UTF8 -LiteralPath $chemin | ConvertFrom-Json
}
function Preparer-RegleLocale($cible,$suffixe) {
    # Git indique aussi ses succes sur stderr. Garder les deux flux distincts,
    # y compris lorsqu'un appelant journalise l'ensemble du demarrage avec *>.
    $sortie = "$rep\regle$suffixe.json"
    $p = Start-Process dotnet -ArgumentList "$a regle $cible" -WorkingDirectory $racine -Wait -WindowStyle Hidden -PassThru -RedirectStandardOutput $sortie -RedirectStandardError "$rep\regle$suffixe.log"
    if ($p.ExitCode -ne 0) { throw "Regle refusee, voir $rep\regle$suffixe.log" }
    $r = Lire-JsonLocal $sortie
    if ($r.enabled -ne $false -or $r.watchdog.source.kind -ne 'file-match' -or
        $r.watchdog.source.path -ne (Join-Path $env:RIGV3_JARVITEL 'reveils.log') -or
        $r.watchdog.action -ne 'orchestration') { throw 'Regle inattendue' }
}
function Lancer-ServiceLocal($nomService,$arguments) {
    $log = "$rep\$nomService-$(Get-Date -Format yyyyMMddHHmmssfff)"
    $p = Start-Process dotnet -ArgumentList $arguments -WorkingDirectory $racine -WindowStyle Hidden -PassThru -RedirectStandardOutput "$log.log" -RedirectStandardError "$log.err"
    $p.Id | Set-Content "$rep\$nomService.pid"
    $p
}
function Processus-Local($nomService,$dll) {
    if (!(Test-Path "$rep\$nomService.pid")) { return }
    $numero = [int](Get-Content "$rep\$nomService.pid")
    $p = Get-CimInstance Win32_Process -Filter "ProcessId=$numero"
    if (!$p -or $p.Name -ne 'dotnet.exe') { return }
    if ($nomService -eq 'serveur' -and $p.CommandLine.Contains("$sortie\JarvitelParcoursCheck.dll") -and
        $p.CommandLine.TrimEnd().EndsWith("--reprendre $Nom")) { return Get-Process -Id $numero }
    if (!$p.CommandLine.Contains($dll)) { return }
    if ($nomService -eq 'serveur' -and !$p.CommandLine.Contains("--servir " + '"' + $rep + '"') -and
        !$p.CommandLine.TrimEnd().EndsWith("--servir $rep")) { throw 'Serveur etranger' }
    Get-Process -Id $numero
}
function Arreter-ServiceLocal($nomService,$dll,$fin) {
    $p = Processus-Local $nomService $dll
    if ($p) {
        if (!(Test-Path $fin)) { New-Item -ItemType File -Path $fin | Out-Null }
        if (!$p.WaitForExit(30000)) { throw "Arret non confirme pour $nomService" }
    }
}
function Exiger-DockerLocal {
    $endpoint = if ($env:DOCKER_HOST) { $env:DOCKER_HOST } else { docker context inspect --format '{{.Endpoints.docker.Host}}' }
    if ($endpoint -notmatch '^npipe:////\./pipe/') { throw 'Docker local Windows requis' }
}
function Id-SqlLocal {
    Exiger-DockerLocal
    $id = Get-Content "$rep\sql.id"
    if ($id -cnotmatch '^[a-f0-9]{64}$' -or
        (docker inspect --format '{{.Name}} {{.Config.Image}}' $id) -cne "/jarvitel-$Nom mcr.microsoft.com/mssql/server:2022-latest") { throw 'Conteneur etranger' }
    $id
}
function Arreter-SqlLocal {
    $id = Id-SqlLocal
    docker stop $id
    if ($LASTEXITCODE) { throw 'Arret SQL en echec' }
}
function Connexion-SqlLocale($id,$motDePasse) {
    $port = docker port $id 1433/tcp
    if ($port -isnot [string] -or $port -notmatch '^127\.0\.0\.1:(\d+)$') { throw 'Port non local' }
    if ($motDePasse -isnot [string] -or $motDePasse -cnotmatch '^[0-9a-f]{32}Zx!4$') { throw 'Instance de test inconnue' }
    $env:RIGV3_SQL = "Server=127.0.0.1,$($port.Split(':')[1]);User ID=sa;Password=$motDePasse;Encrypt=True;TrustServerCertificate=True"
}
function Reprendre-Pilote {
    if ((Test-Path "$rep\fin") -or (Test-Path "$rep\arrete") -or (Processus-Local serveur $s) -or
        (Processus-Local adaptateur $a)) { throw 'Reprise reservee a une interruption de serveur, adaptateur en pause.' }
    $id = Id-SqlLocal
    # Seul le serveur de cette seance recoit le secret jetable, jamais le journal ni les arguments.
    Connexion-SqlLocale $id (docker exec $id printenv MSSQL_SA_PASSWORD)
    $p = Lancer-ServiceLocal serveur ('"{0}\JarvitelParcoursCheck.dll" --reprendre {1}' -f $sortie,$Nom)
    $env:RIGV3_SQL = $null
    $limite = (Get-Date).AddSeconds(30)
    $journal = Get-ChildItem "$rep\serveur-*.log" | Sort-Object Name -Descending | Select-Object -First 1
    while (!(Select-String -LiteralPath $journal.FullName -SimpleMatch $info.adresse -Quiet)) {
        if ($p.HasExited -or (Get-Date) -gt $limite) { throw "Reprise impossible, voir $rep\serveur-*.err" }
        Start-Sleep -Milliseconds 250
    }
}
function Copier-Client {
    # Le lanceur WPF et son runtime sont invariables. Le code vient de compiler.ps1.
    $depot = Split-Path (git rev-parse --path-format=absolute --git-common-dir)
    $bin = "$depot\bin\Debug\net10.0-windows"
    $client = (New-Item -ItemType Directory -Path "$rep\client").FullName
    foreach ($item in 'RigV3Desktop.exe','RigV3Desktop.runtimeconfig.json','RigV3Desktop.deps.json','Microsoft.Web.WebView2.*.dll','runtimes') {
        Copy-Item "$bin\$item" $client -Recurse
    }
    Copy-Item 'obj\Debug\net10.0-windows\RigV3Desktop.dll','Contrats\bin\Debug\net10.0\RigV3.Contrats.dll' $client
    $web = (New-Item -ItemType Directory "$client\wwwroot").FullName
    Get-ChildItem wwwroot | Where-Object Name -ne app | Copy-Item -Destination $web -Recurse
    npm.cmd --prefix web run build -- --outDir "$web\app"
    if ($LASTEXITCODE) { throw 'Interface non construite' }
}
function Demarrer-Pilote {
    & powershell.exe -NoProfile -File .\compiler.ps1
    if ($LASTEXITCODE) { throw 'Compilation refusee' }
    # Chaque serveur conserve ses DLL et ses migrations, hors du dossier de compilation.
    # Le banc remonte cinq niveaux depuis sa DLL pour trouver Base/migrations.
    # Ce projet compile aussi l'adaptateur. La copie du serveur reste independante du banc de relecture.
    dotnet msbuild tests/JarvitelParcoursCheck/JarvitelParcoursCheck.csproj -restore -t:Build -v:q
    if ($LASTEXITCODE) { throw 'Echec JarvitelParcoursCheck' }
    New-Item -ItemType Directory $sortie | Out-Null
    Get-ChildItem -LiteralPath $banc | Copy-Item -Destination $sortie -Recurse
    New-Item -ItemType Directory "$rep\Base" | Out-Null
    Copy-Item Base\migrations "$rep\Base" -Recurse
    dotnet msbuild tests/JarvitelLivraisonCheck/JarvitelLivraisonCheck.csproj -restore -t:Build -v:q
    if ($LASTEXITCODE) { throw 'Echec JarvitelLivraisonCheck' }
    Copier-Client
    $base = dotnet $b initialiser
    if ($LASTEXITCODE -or ($base | ConvertFrom-Json).pilote -cnotmatch '^[a-f0-9]{64}$') { throw 'Cible invalide' }
    $base | Set-Content "$rep\base.json" -Encoding UTF8
    $env:MSSQL_SA_PASSWORD = [guid]::NewGuid().ToString('N') + 'Zx!4'
    Exiger-DockerLocal
    $id = docker run --pull never --rm -d --name "jarvitel-$Nom" -p 127.0.0.1::1433 -e ACCEPT_EULA=Y -e MSSQL_PID=Developer -e MSSQL_SA_PASSWORD mcr.microsoft.com/mssql/server:2022-latest
    if ($LASTEXITCODE -or $id -cnotmatch '^[a-f0-9]{64}$') { throw 'SQL jetable indisponible' }
    $id | Set-Content "$rep\sql.id"
    Connexion-SqlLocale $id $env:MSSQL_SA_PASSWORD
    $env:MSSQL_SA_PASSWORD = $null
    $limite = (Get-Date).AddSeconds(90)
    while (!(docker logs $id | Select-String 'SQL Server is now ready for client connections')) {
        if ((Get-Date) -gt $limite) { throw 'SQL indisponible' }
        Start-Sleep -Seconds 1
    }
    if ($Tests) {
        & powershell.exe -NoProfile -File .\tests.ps1 Jarvitel -Detail
        if ($LASTEXITCODE) { throw 'Tests Jarvitel en echec' }
    }
    $p = Lancer-ServiceLocal serveur ('"{0}\{1}" --servir "{2}"' -f $sortie,$s,$rep)
    $env:RIGV3_SQL = $null
    $limite = (Get-Date).AddMinutes(2)
    while (!(Test-Path "$rep\instance.json")) {
        if ($p.HasExited -or (Get-Date) -gt $limite) { throw "Voir $rep\serveur-*.err" }
        Start-Sleep -Milliseconds 500
    }
}

Push-Location $racine
$initialisation = $false
$ancienne = [Console]::OutputEncoding
$memoire = @{}
$variables = @('DOTNET_ENVIRONMENT','MSSQL_SA_PASSWORD','WEBVIEW2_USER_DATA_FOLDER','RIGV3_SQL','RIGV3_JARVITEL','RIGV3_ETAT','RIGV3_SERVEUR','RIGV3_COMPTE','RIGV3_GREFFES','RIGV3_VITE')
foreach ($cle in $variables) {
    $memoire[$cle] = [Environment]::GetEnvironmentVariable($cle)
    [Environment]::SetEnvironmentVariable($cle,$null)
}
try {
    [Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
    $env:DOTNET_ENVIRONMENT = 'Development'
    if ($Deuxieme -and $Action -notin 'veiller','export','etat') { throw '-Deuxieme : veiller, export ou etat seulement' }
    if ($Action -eq 'demarrer') {
        if (Test-Path $rep) { throw "$rep deja utilise, choisir un autre -Nom" }
        New-Item -ItemType Directory $rep | Out-Null
        $initialisation = $true
        Demarrer-Pilote
    }
    if ((Get-Item $rep).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Dossier redirige' }
    $info = Lire-JsonLocal "$rep\instance.json"
    $suffixe = if ($Deuxieme -or $Action -eq 'seconde') { '-2' } else { '' }
    if ($Action -eq 'seconde') {
        if ((Test-Path "$rep\base-2.json") -or (Processus-Local adaptateur $a) -or !(Processus-Local serveur $s)) {
            throw 'Nouvelle cible impossible : serveur actif, adaptateur en pause et nom libre requis.'
        }
        $base = dotnet $b initialiser
        if ($LASTEXITCODE) { throw 'Echec de la seconde initialisation' }
        $base | Set-Content "$rep\base-2.json" -Encoding UTF8
    }
    $pilote = (Lire-JsonLocal "$rep\base$suffixe.json").pilote
    $d = $info.dossier
    if ($pilote -cnotmatch '^[a-f0-9]{64}$' -or $info.adresse -notmatch '^http://127\.0\.0\.1:\d+$' -or
        (Split-Path $d) -ne (Split-Path $rep) -or (Split-Path $d -Leaf) -notmatch '^jarvitel-[a-z0-9]{8}\.[a-z0-9]{3}$' -or
        (Get-Item $d).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Instance refusee' }
    $env:RIGV3_JARVITEL = $d
    $fin = "$d\fin-autowin"
    if ($Action -eq 'reprendre') { Reprendre-Pilote }
    if ($Action -in 'pause','arreter') {
        Arreter-ServiceLocal adaptateur $a $fin
        if ($Action -eq 'arreter' -and !(Test-Path "$rep\arrete")) {
            Arreter-ServiceLocal serveur $s "$rep\fin"
            Arreter-SqlLocal
            New-Item -ItemType File "$rep\arrete" | Out-Null
        }
    }
    $serveur = Processus-Local serveur $s
    if (!$serveur -and $Action -notin 'etat','arreter','pause','export') { throw 'Serveur arrete' }
    switch ($Action) {
        { $_ -in 'demarrer','seconde' } { Preparer-RegleLocale $pilote $suffixe }
        'verifier' {
            # Toujours depuis la racine Git de ce script. Le serveur peut encore utiliser
            # une ancienne DLL dans $sortie et doit rester disponible pendant le controle.
            if (Processus-Local adaptateur $a) { throw 'Mettre en pause avant de verifier' }
            if (!(Test-Path "$banc\JarvitelParcoursCheck.dll") -or !(Test-Path $v)) {
                throw 'Banc ou verificateur absent de cette copie. Utiliser la racine compilee du pilote.'
            }
            dotnet "$banc\JarvitelParcoursCheck.dll" --verifier $Nom
            exit $LASTEXITCODE
        }
        'veiller' {
            if (Processus-Local adaptateur $a) { throw 'Adaptateur deja actif' }
            if (Test-Path $fin) { Move-Item -LiteralPath $fin -Destination "$rep\pause-$([guid]::NewGuid())" }
            $p = Lancer-ServiceLocal adaptateur "$a veiller $pilote --autoriser-csv"
            if ($p.WaitForExit(2000)) { throw "Voir $rep\adaptateur-*.err" }
        }
        'export' { dotnet $v ouvrir $pilote; if ($LASTEXITCODE) { throw 'Export indisponible' }; return }
        { $_ -in 'rig','amitel' } {
            $env:RIGV3_SERVEUR = $info.adresse
            $env:RIGV3_ETAT = "$rep\$Action.json"
            $env:WEBVIEW2_USER_DATA_FOLDER = "$rep\web-$Action"
            $exe = "$rep\client\RigV3Desktop.exe"
            if ($Action -eq 'rig') {
                $env:RIGV3_COMPTE = 'banc.un'
                $env:RIGV3_GREFFES = '9901'
                & $exe
            } else {
                $env:RIGV3_COMPTE = 'banc.exploitation'
                & $exe --jarvitel
            }
            return
        }
    }
    [pscustomobject]@{ dossier=$rep; adresse=$info.adresse; serveur=$serveur.Id
        adaptateur=(Processus-Local adaptateur $a).Id; file=$d; regle="$rep\regle$suffixe.json"; pilote=$pilote }
} catch {
    if ($initialisation -and (Test-Path "$rep\sql.id")) {
        Arreter-ServiceLocal serveur $s "$rep\fin"
        Arreter-SqlLocal
    }
    throw
} finally {
    foreach ($cle in $variables) { [Environment]::SetEnvironmentVariable($cle,$memoire[$cle]) }
    [Console]::OutputEncoding = $ancienne
    Pop-Location
}
