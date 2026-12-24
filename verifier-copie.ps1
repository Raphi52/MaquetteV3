# VOIR UNE COPIE DE TRAVAIL dans la vraie application, sur les donnees de developpement, en UNE commande (conv-2689,
# 17/12/2026) : le serveur de CETTE copie (sa route neuve y est, le serveur partage du port 5080 ne l'a pas encore),
# l'application de cette copie, et le bureau cache d'Autowin.
#
#   .\verifier-copie.ps1 -Compte arthur.lepley                  compile, demarre le serveur et l'application
#   .\verifier-copie.ps1 -Compte arthur.lepley -Capture a.png   ... et photographie la fenetre
#   .\verifier-copie.ps1 -Rouvrir -Capture b.png                ferme l'application comme l'agent, puis la rouvre : meme serveur, meme
#                                                               agent, reglages locaux neufs (conv-3074, 22/12/2026) ; ce qui revient
#                                                               vient donc de la base, comme sur un autre serveur RDS
#   .\verifier-copie.ps1 -Rouvrir -Plantage -Capture b.png      ... la tue d'un coup au lieu de la fermer
#   .\verifier-copie.ps1 -Fermer                                referme l'application, le serveur, le dossier temporaire
#   .\verifier-copie.ps1 -Compte arthur.lepley -Theme abysses -Panneaux verre -Capture a.png
#                                                               ... l'agent ouvre deja dans ce theme et ces panneaux (conv-2845) :
#                                                               un ecran se photographie dans chaque mode sans cliquer les reglages
#
# Rejoue apres une retouche, il referme ce qu'il avait ouvert avant de rouvrir : jamais l'ancien code a l'ecran. Il ne le referme qu'une fois le
# serveur neuf pret : un import refuse (donnees-dev.ps1) laisse la verification d'avant ouverte, son serveur compris.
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
    [switch]$Rouvrir,
    [switch]$Plantage,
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
$note = Join-Path $temp 'port.txt'   # un port par ligne : le serveur de la seance, et celui qui demarre a cote
$seance = Join-Path $temp 'seance.json'
$fiche = Join-Path $env:LOCALAPPDATA "autowin-hdesk\$Id.json"
$sortie = Join-Path $PSScriptRoot 'tests\NouvelAccueilCheck\binverif\Debug\net10.0-windows\'
$noteServeur = Join-Path $temp 'serveur.txt'   # le processus qui ecoutait le port de la seance apres NOTRE demarrage

# LES PORTS RESERVES PAR LES COPIES DU POSTE (lot 43, 22/12/2026) : un fichier par port, lu et ecrit sous un verrou
# exclusif ; vide = libre. « Personne n'ecoute » ne suffit pas : donnees-dev.ps1 met jusqu'a 25 min a ecouter, et deux
# copies lancees ensemble prenaient le meme port, le second serveur remplacant le premier.
# Un seul dossier pour le POSTE, jamais $env:TEMP : des lots le deplacent sur D:, et deux copies aux reserves separees ont pris le 5101 (24/12/2026).
$reservations = Join-Path $env:LOCALAPPDATA 'Temp\rigv3-ports'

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

# Le premier port que personne n'ecoute NI n'a reserve, hors <Sauf> (ceux de la seance en cours) ; la reservation d'un processus
# mort se reprend.
function Reserve-Port([string[]]$Sauf = @()) {
    $ecoutes = [Net.NetworkInformation.IPGlobalProperties]::GetIPGlobalProperties().GetActiveTcpListeners().Port
    foreach ($port in $PremierPort..($PremierPort + 98)) {
        if ($port -in $ecoutes -or "$port" -in $Sauf) { continue }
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

# L'application de la copie, au nom de l'agent de la seance, sur une copie NEUVE des reglages de l'utilisateur, puis sa photo.
function Open-Application {
    $s = Get-Content $seance -Raw | ConvertFrom-Json
    $env:RIGV3_SERVEUR = $s.serveur; $env:RIGV3_GREFFES = $s.greffe; $env:RIGV3_COMPTE = $s.compte
    $reglages = Join-Path $env:APPDATA 'RigV3\accueil.json'
    $env:RIGV3_ETAT = Join-Path $temp 'accueil.json'
    Remove-Item $env:RIGV3_ETAT -Force -ErrorAction SilentlyContinue
    if (Test-Path $reglages) { Copy-Item $reglages $env:RIGV3_ETAT }
    Remove-Item Env:RIGV3_VITE -ErrorAction SilentlyContinue   # la page construite avec cette copie, pas celle d'un dev.ps1 ouvert
    & powershell -NoProfile -File (Join-Path $scripts 'hdesk-lancer.ps1') -Id $Id -Executable (Join-Path $sortie 'RigV3Desktop.exe') `
        -Conversation $Fil -AttenteSecondes 60 -Travail "RIG V3 : verifier une copie de travail (agent $($s.compte))"
    if ($LASTEXITCODE -ne 0) { throw "L'application ne s'est pas ouverte dans $Id (code $LASTEXITCODE : 3 aucune fenetre, 4 arretee)." }
    if ($Capture) {
        Start-Sleep -Seconds 8   # la page, puis ses lectures au serveur
        & powershell -NoProfile -File (Join-Path $scripts 'hdesk-observe.ps1') -InstanceId $Id -Output ([IO.Path]::GetFullPath([IO.Path]::Combine((Get-Location).Path, $Capture)))
        if ($LASTEXITCODE -ne 0) { throw "La capture a echoue (code $LASTEXITCODE)." }
    }
    Write-Host "Serveur $($s.serveur), agent $($s.compte), bureau $Id. Refermer : .\verifier-copie.ps1 -Fermer"
}

# Ferme l'application SEULE, le serveur reste. Doucement : le temps de deposer ce qu'elle garde ; -Plantage : tuee d'un coup, d'abord.
# Une application qui ne s'est pas fermee d'elle-meme est dite : la preuve « fermee normalement » n'est alors pas faite.
function Close-Application {
    if (-not (Test-Path $fiche)) { throw "Aucune application ouverte dans $Id : lancer d'abord .\verifier-copie.ps1 -Compte <compte>." }
    $app = [int](Get-Content $fiche -Raw | ConvertFrom-Json).pid
    $processus = Get-Process -Id $app -ErrorAction SilentlyContinue
    if ($Plantage -and $processus) {
        if ($processus.Path -ne (Join-Path $sortie 'RigV3Desktop.exe')) { throw "Le processus $app n'est pas l'application de cette copie : rien n'est arrete." }
        $processus.Kill(); $null = $processus.WaitForExit(90000)
    }
    $rendu = Close-Bureau -DelaiDoux 20
    if ($Plantage) { Write-Host "Application $app tuee d'un coup." }
    elseif ($rendu.forces -contains $app) { throw "L'application $app ne s'est pas fermee d'elle-meme en 20 s : arretee de force." }
    else { Write-Host "Application $app fermee normalement." }
}

# Referme le bureau cache et rend ce qu'a fait le PREMIER passage (ce qui s'est ferme de soi-meme). Windows met jusqu'a 74 s a liberer un
# Chrome ou un WebView2 deja arrete quand le poste manque de memoire (mesure le 22/12/2026, conv-3074 ; code 6 de hdesk-fermer) : on repasse.
function Close-Bureau([int]$DelaiDoux = 5) {
    $limite = (Get-Date).AddSeconds(120)
    do {
        $rendu = & powershell -NoProfile -File (Join-Path $scripts 'hdesk-fermer.ps1') -Id $Id -Conversation $Fil -DelaiDouxSecondes $DelaiDoux | ConvertFrom-Json
        if (-not $premier) { $premier = $rendu }
    } until ($rendu.ferme -or -not $rendu.survivants -or (Get-Date) -gt $limite)
    if (-not $rendu.ferme) { throw "Le bureau cache $Id ne s'est pas referme : $($rendu.erreur)" }
    return $premier
}

# Arrete le serveur de CETTE copie sur <Port>, et lui seul, puis libere le port. Pas arrete : le port reserve par une autre copie, ou
# ecoute par un autre processus que <Lance> (celui note apres notre demarrage ; 0 : inconnu, la reservation et port.txt en tiennent lieu).
# Pas a la base commune : toutes les copies sur le jeu partage ont la meme.
function Stop-ServeurCopie([int]$Port, [int]$Lance) {
    $flux = Open-Reservation $Port
    if (-not $flux) { Write-Host "Port $Port : une autre copie le reserve en ce moment, son serveur n'est pas arrete." -ForegroundColor Yellow; return }
    try {
        $r = Read-Reservation $flux
        $ecoute = Get-PidEcoute $Port
        $refus = if ($r -and -not (Test-ReservationSienne $r)) { "le port est reserve par la copie $($r.copie) ($($r.id))" }
            elseif ($Lance -and $ecoute -and $ecoute -ne $Lance) { "le processus $ecoute l'ecoute, pas celui lance ici ($Lance)" }
        if ($refus) { Write-Host "Le serveur du port $Port n'est pas arrete : $refus." -ForegroundColor Yellow }
        else { & (Join-Path $PSScriptRoot 'donnees-dev.ps1') -Arreter -Port $Port }
        if (Test-ReservationSienne $r) { $flux.SetLength(0) }
    }
    finally { $flux.Dispose() }
}

# Les serveurs de la seance (port.txt), compares au processus note a leur demarrage.
function Stop-Serveurs([string[]]$Ports) {
    $lance = if (Test-Path $noteServeur) { [int](Get-Content $noteServeur) } else { 0 }
    foreach ($p in $Ports) { Stop-ServeurCopie ([int]$p) $lance }
}

function Close-Verification {
    if (Test-Path $fiche) { $null = Close-Bureau }
    if (Test-Path $note) { Stop-Serveurs (Get-Content $note) }
    if (Test-Path $temp) { Remove-Item $temp -Recurse -Force }
}

if ($Fermer) { Close-Verification; Write-Host "Verification $Id refermee."; return }
if ($Plantage -and -not $Rouvrir) { throw '-Plantage se passe avec -Rouvrir.' }
if ($Rouvrir) {
    if (-not (Test-Path $seance)) { throw "Rien a rouvrir dans $Id : lancer d'abord .\verifier-copie.ps1 -Compte <compte>." }
    Close-Application
    Open-Application
    return
}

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

New-Item -ItemType Directory -Force $temp | Out-Null

# Le serveur de la copie, EN PREMIER et a cote de celui d'avant : refuse, rien de ce qui est ouvert n'a bouge. La note d'abord : un arret en
# plein demarrage se referme quand meme par -Fermer.
$anciens = @(if (Test-Path $note) { Get-Content $note })
$port = Reserve-Port -Sauf $anciens
Set-Content $note ($anciens + $port)
Remove-Item Env:RIGV3_COMMUNE -ErrorAction SilentlyContinue
try { & (Join-Path $PSScriptRoot 'donnees-dev.ps1') -Port $port }
catch {
    Stop-ServeurCopie $port 0   # le serveur qu'on vient de lancer : la reservation suffit
    if ($anciens) { Set-Content $note $anciens } else { Remove-Item $note }
    throw
}

# La verification d'avant, refermee : son application tient les fichiers que la compilation remplace.
if (Test-Path $fiche) { $null = Close-Bureau }
Stop-Serveurs $anciens
Set-Content $note $port

# L'application : le banc la reference, OutputPath l'envoie hors de bin\ (meme geste que tests.ps1).
& dotnet build (Join-Path $PSScriptRoot 'tests\NouvelAccueilCheck\NouvelAccueilCheck.csproj') --nologo -v:q "-p:OutputPath=$sortie" | Out-Host
if ($LASTEXITCODE -ne 0) { throw "L'application ne compile pas (lignes au-dessus)." }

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

# Ce que -Rouvrir relit : le serveur de la copie et son greffe, poses par donnees-dev.ps1, et l'agent.
@{ serveur = $env:RIGV3_SERVEUR; greffe = $env:RIGV3_GREFFES; compte = $Compte } | ConvertTo-Json | Set-Content $seance
Open-Application
