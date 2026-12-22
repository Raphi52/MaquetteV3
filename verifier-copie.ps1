# VOIR UNE COPIE DE TRAVAIL dans la vraie application, sur les donnees de developpement, en UNE commande (conv-2689,
# 17/12/2026) : le serveur de CETTE copie (sa route neuve y est, le serveur partage du port 5080 ne l'a pas encore),
# l'application de cette copie, et le bureau cache d'Autowin.
#
#   .\verifier-copie.ps1 -Compte arthur.lepley                  compile, demarre le serveur et l'application
#   .\verifier-copie.ps1 -Compte arthur.lepley -Capture a.png   ... et photographie la fenetre
#   .\verifier-copie.ps1 -Fermer                                referme l'application, le serveur, le dossier temporaire
#   .\verifier-copie.ps1 -Compte arthur.lepley -Theme abysses -Panneaux verre -Capture a.png
#                                                               ... l'agent ouvre deja dans ce theme et ces panneaux (conv-2845) :
#                                                               un ecran se photographie dans chaque mode sans cliquer les reglages
#
# Rejoue apres une retouche, il referme d'abord ce qu'il avait ouvert : jamais l'ancien code a l'ecran.
# Cliquer ensuite : <Autowin>\scripts\hdesk-act.ps1 -InstanceId <id> -X .. -Y .. ; photographier : hdesk-observe.ps1.
#
# Rien de l'utilisateur n'est touche : ni sa fenetre ni bin\Debug (l'application se compile dans tests\...\binverif), ni
# ses reglages (RIGV3_ETAT = une copie), ni le serveur du port 5080 (un port reserve a partir de 5101), ni ses preferences :
# elles suivent l'AGENT sur le serveur (Pont/PreferencesServeur.cs), donc -Compte refuse le sien. Les comptes :
# GET /socle/3801/comptes, en-tete X-RigV3-Compte.

[CmdletBinding()]
param(
    [string]$Compte = '',
    [string]$Capture = '',
    [switch]$Fermer,
    # Le theme et les panneaux de l'agent de test, poses sur le serveur de la copie AVANT l'ouverture (vides : ceux qu'il a deja).
    # Theme : un code de wwwroot/rig-charte.css ([data-rig-theme="..."]) ; Panneaux : AccueilEtat.MatieresPanneaux.
    [string]$Theme = '',
    [ValidateSet('', 'theme', 'clair', 'sombre', 'verre')]
    [string]$Panneaux = '',
    # Le bureau cache : « chat-<fil> », le nom que les consignes d'Autowin donnent a ce fil.
    [string]$Fil = $(if ($env:AUTOWIN_FIL_DU_CHAT) { $env:AUTOWIN_FIL_DU_CHAT } else { $env:AUTOWIN_CONVERSATION_ID }),
    [string]$Id = $(if ($Fil) { "chat-$Fil" } else { '' }),
    [string]$Autowin = $(if ($env:AUTOWIN_OS_WORKSPACE) { $env:AUTOWIN_OS_WORKSPACE } else { 'D:\AutoWinOS' }),
    # Le premier des 99 ports ou chercher : le banc LanceursCheck en prend d'autres, pour ne pas croiser une vraie verification.
    [int]$PremierPort = 5101
)

$ErrorActionPreference = 'Stop'
if ($Id -notmatch '^[a-zA-Z0-9_-]+$' -or -not $Fil) { throw 'Passer -Fil <conv-NNN> : aucun fil Autowin dans l''environnement.' }
$scripts = Join-Path $Autowin 'scripts'
if (-not (Test-Path (Join-Path $scripts 'hdesk-lancer.ps1'))) { throw "Autowin introuvable dans $Autowin : passer -Autowin <dossier>." }
$temp = Join-Path $env:TEMP "rigv3-verif-$Id"
$note = Join-Path $temp 'port.txt'
$noteServeur = Join-Path $temp 'serveur.txt'   # le processus qui ecoutait ce port apres NOTRE demarrage

# LES PORTS RESERVES PAR LES COPIES DU POSTE (lot 43, 22/12/2026) : un fichier par port, lu et ecrit sous un verrou
# exclusif ; vide = libre. « Personne n'ecoute » ne suffit pas : donnees-dev.ps1 met jusqu'a 25 min a ecouter, et deux
# copies lancees ensemble prenaient le meme port, le second serveur remplacant le premier.
$reservations = Join-Path $env:TEMP 'rigv3-ports'

# Le fichier d'un port, tenu en exclusivite ($null : une autre copie le tient en ce moment).
function Open-Reservation([int]$Port) {
    $null = New-Item -ItemType Directory -Force $reservations
    try { return [IO.File]::Open((Join-Path $reservations "$Port"), 'OpenOrCreate', 'ReadWrite', 'None') }
    catch [IO.IOException] { return $null }
}

function Read-Reservation([IO.FileStream]$Flux) {
    $Flux.Position = 0
    $texte = (New-Object IO.StreamReader($Flux)).ReadToEnd()   # sans Dispose : il fermerait le fichier
    if ($texte) { return $texte | ConvertFrom-Json }
    return $null
}

function Test-ReservationSienne($r) { return $r -and $r.copie -eq $PSScriptRoot -and $r.id -eq $Id }

# Le processus qui a reserve vit-il encore ? Son heure de depart ecarte un numero repris par un autre.
function Test-ReservationVivante($r) {
    $p = Get-Process -Id $r.pid -ErrorAction SilentlyContinue
    return [bool]($p -and (-not $p.StartTime -or $p.StartTime.ToFileTimeUtc() -eq $r.debut))
}

# Le premier port que personne n'ecoute NI n'a reserve ; la reservation d'un processus mort se reprend.
function Reserve-Port {
    $ecoutes = [Net.NetworkInformation.IPGlobalProperties]::GetIPGlobalProperties().GetActiveTcpListeners().Port
    foreach ($port in $PremierPort..($PremierPort + 98)) {
        if ($port -in $ecoutes) { continue }
        $flux = Open-Reservation $port
        if (-not $flux) { continue }
        try {
            $r = Read-Reservation $flux
            if ($r -and (Test-ReservationVivante $r)) { continue }
            $octets = [Text.Encoding]::UTF8.GetBytes((@{ pid = $PID; debut = (Get-Process -Id $PID).StartTime.ToFileTimeUtc(); copie = $PSScriptRoot; id = $Id } | ConvertTo-Json -Compress))
            $flux.SetLength(0)
            $flux.Write($octets, 0, $octets.Length)
            return $port
        }
        finally { $flux.Dispose() }
    }
    throw "Aucun port libre de $PremierPort a $($PremierPort + 98) : voir $reservations."
}

function Get-PidEcoute([int]$Port) {
    return (Get-NetTCPConnection -LocalPort $Port -State Listen -ErrorAction SilentlyContinue | Select-Object -First 1).OwningProcess
}

# Arrete le serveur de CETTE copie, et lui seul, puis libere son port. Reconnu a la reservation et au processus note au
# demarrage, pas a la base commune : toutes les copies sur le jeu partage ont la meme.
function Stop-ServeurCopie([int]$Port) {
    $flux = Open-Reservation $Port
    if (-not $flux) { Write-Host "Port $Port : une autre copie le reserve en ce moment, son serveur n'est pas arrete." -ForegroundColor Yellow; return }
    try {
        $r = Read-Reservation $flux
        $ecoute = Get-PidEcoute $Port
        $lance = if (Test-Path $noteServeur) { [int](Get-Content $noteServeur) } else { 0 }
        $refus = if ($r -and -not (Test-ReservationSienne $r)) { "le port est reserve par la copie $($r.copie) ($($r.id))" }
            elseif ($lance -and $ecoute -and $ecoute -ne $lance) { "le processus $ecoute l'ecoute, pas celui lance ici ($lance)" }
            elseif (-not $lance -and -not (Test-ReservationSienne $r)) { "rien ne dit que cette copie l'a lance" }
        if ($refus) { Write-Host "Le serveur du port $Port n'est pas arrete : $refus." -ForegroundColor Yellow }
        else { & (Join-Path $PSScriptRoot 'donnees-dev.ps1') -Arreter -Port $Port }
        if (Test-ReservationSienne $r) { $flux.SetLength(0) }
    }
    finally { $flux.Dispose() }
}

function Close-Verification {
    if (Test-Path (Join-Path $env:LOCALAPPDATA "autowin-hdesk\$Id.json")) {
        # Deux passages : un processus WebView2 met parfois quelques secondes a mourir apres son arret (code 6, mesure le 17/12/2026).
        foreach ($essai in 1, 2) {
            & powershell -NoProfile -File (Join-Path $scripts 'hdesk-fermer.ps1') -Id $Id -Conversation $Fil | Out-Null
            if ($LASTEXITCODE -eq 0) { break }
        }
        if ($LASTEXITCODE -ne 0) { throw "Le bureau cache $Id ne s'est pas referme (code $LASTEXITCODE)." }
    }
    if (Test-Path $note) { Stop-ServeurCopie ([int](Get-Content $note)) }
    if (Test-Path $temp) { Remove-Item $temp -Recurse -Force }
}

if ($Fermer) { Close-Verification; Write-Host "Verification $Id refermee."; return }

# L'agent d'abord : rien n'est compile ni lance pour un compte refuse.
# Le meme fichier que donnees-dev.ps1 : RIGV3_DONNEES_DEV (et RIGV3_SQL) pour un jeu prepare sur un SQL Server a soi.
$donnees = if ($env:RIGV3_DONNEES_DEV) { $env:RIGV3_DONNEES_DEV } else { Join-Path $env:LOCALAPPDATA 'RigV3\donnees-dev.json' }
$sien = if (Test-Path $donnees) { (Get-Content $donnees -Raw | ConvertFrom-Json).compte } else { '' }
if (-not $Compte) { throw "Passer -Compte <compte Windows de la copie> (pas $sien : c'est l'agent de l'utilisateur)." }
if ($Compte -eq $sien) { throw "$Compte est l'agent de l'utilisateur : ses onglets et sa grille suivraient. Passer un autre -Compte." }
# Un code inconnu deviendrait le theme clair en silence (ThemesRig.De) : la capture montrerait un autre theme que celui demande.
if ($Theme) {
    $themes = [regex]::Matches((Get-Content (Join-Path $PSScriptRoot 'wwwroot\rig-charte.css') -Raw), '\[data-rig-theme="([a-z-]+)"\]') |
        ForEach-Object { $_.Groups[1].Value } | Sort-Object -Unique
    if ($Theme -notin $themes) { throw "Theme inconnu : $Theme. Codes : $($themes -join ', ')." }
}

Close-Verification
New-Item -ItemType Directory -Force $temp | Out-Null

# L'application : le banc la reference, OutputPath l'envoie hors de bin\ (meme geste que tests.ps1).
$sortie = Join-Path $PSScriptRoot 'tests\NouvelAccueilCheck\binverif\Debug\net10.0-windows\'
& dotnet build (Join-Path $PSScriptRoot 'tests\NouvelAccueilCheck\NouvelAccueilCheck.csproj') --nologo -v:q "-p:OutputPath=$sortie" | Out-Host
if ($LASTEXITCODE -ne 0) { throw "L'application ne compile pas (lignes au-dessus)." }

# Le serveur de la copie. La note d'abord : un demarrage rate se referme quand meme par -Fermer.
$port = Reserve-Port
Set-Content $note $port
Remove-Item Env:RIGV3_COMMUNE -ErrorAction SilentlyContinue
& (Join-Path $PSScriptRoot 'donnees-dev.ps1') -Port $port

# Le serveur du port est-il bien le notre ? AVANT d'y ecrire quoi que ce soit (preferences, application) : le 22/12
# (lot 40), une application a parle trois minutes au serveur d'une autre copie.
$sante = Invoke-RestMethod -Uri "http://127.0.0.1:$port/sante" -TimeoutSec 30
if (-not $env:RIGV3_COMMUNE -or $sante.base -ne $env:RIGV3_COMMUNE) {
    throw "Le serveur du port $port n'est pas celui de cette copie : sa base commune est « $($sante.base) », la notre « $env:RIGV3_COMMUNE ». Rien n'est lance."
}
Set-Content $noteServeur (Get-PidEcoute $port)

# Le theme et les panneaux voulus, au nom de l'agent de test : l'application les relit sur le serveur a l'ouverture
# (Pont/PreferencesServeur.cs). Valeurs JSON, comme l'ecran les ecrit ; les autres preferences ne bougent pas.
$voulues = [ordered]@{}
if ($Theme) { $voulues.Theme = ConvertTo-Json $Theme }
if ($Panneaux) { $voulues.Panneaux = ConvertTo-Json $Panneaux }
if ($voulues.Count) {
    $greffe = (Get-Content $donnees -Raw | ConvertFrom-Json).greffe
    $corps = @{ Valeurs = $voulues; Serveur = "verifier-copie" } | ConvertTo-Json -Compress
    $lues = (Invoke-RestMethod -Method Put -Uri "http://127.0.0.1:$port/socle/$greffe/preferences" -Headers @{ 'X-RigV3-Compte' = $Compte } `
        -ContentType 'application/json; charset=utf-8' -Body ([Text.Encoding]::UTF8.GetBytes($corps))).valeurs
    foreach ($nom in $voulues.Keys) {
        if ($lues.$nom -ne $voulues[$nom]) { throw "Preference $nom de $Compte non posee : le serveur rend « $($lues.$nom) »." }
    }
    Write-Host "Agent $Compte : $(($voulues.GetEnumerator() | ForEach-Object { "$($_.Key) = $($_.Value)" }) -join ', ')."
}

$reglages = Join-Path $env:APPDATA 'RigV3\accueil.json'
$env:RIGV3_ETAT = Join-Path $temp 'accueil.json'
if (Test-Path $reglages) { Copy-Item $reglages $env:RIGV3_ETAT }
$env:RIGV3_COMPTE = $Compte
Remove-Item Env:RIGV3_VITE -ErrorAction SilentlyContinue   # la page construite avec cette copie, pas celle d'un dev.ps1 ouvert
& powershell -NoProfile -File (Join-Path $scripts 'hdesk-lancer.ps1') -Id $Id -Executable (Join-Path $sortie 'RigV3Desktop.exe') `
    -Conversation $Fil -AttenteSecondes 60 -Travail "RIG V3 : verifier une copie de travail (agent $Compte)"
if ($LASTEXITCODE -ne 0) { throw "L'application ne s'est pas ouverte dans $Id (code $LASTEXITCODE : 3 aucune fenetre, 4 arretee)." }
if ($Capture) {
    Start-Sleep -Seconds 8   # la page, puis ses lectures au serveur
    & powershell -NoProfile -File (Join-Path $scripts 'hdesk-observe.ps1') -InstanceId $Id -Output ([IO.Path]::GetFullPath([IO.Path]::Combine((Get-Location).Path, $Capture)))
    if ($LASTEXITCODE -ne 0) { throw "La capture a echoue (code $LASTEXITCODE)." }
}
Write-Host "Serveur http://127.0.0.1:$port, agent $Compte, bureau $Id. Refermer : .\verifier-copie.ps1 -Fermer"
