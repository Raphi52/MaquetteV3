# LANCER LE RELAIS JARVITEL sur la machine d'Autowin (plan-9741df71, lot 2 ; docs/jarvitel-mains.md, « Le relais » et
# « Déplacer Autowin »). Le relais (relais.mjs, à côté) se connecte au serveur RIG V3 et porte les messages des agents
# à l'Autowin de CETTE machine, dans la session Windows de l'utilisateur qui fait tourner Autowin.
#
#   .\lancer-relais.ps1                 lance le relais dans cette fenêtre (Ctrl+C l'arrête proprement)
#   .\lancer-relais.ps1 -Installer      le lance à chaque ouverture de session (tâche planifiée « RigV3 Relais Jarvitel »),
#                                       et tout de suite ; journal : %LOCALAPPDATA%\RigV3\jarvitel-relais\relais-*.log
#   .\lancer-relais.ps1 -Arreter        arrête le relais de ce dossier (celui de la tâche comme celui d'une fenêtre)
#   .\lancer-relais.ps1 -Desinstaller   l'arrête et retire la tâche
#
# Réglages : variables d'environnement de l'utilisateur Windows, posées une fois (relues à chaque lancement) :
#   [Environment]::SetEnvironmentVariable('RIGV3_SERVEUR', 'http://<serveur RIG V3>:<port>', 'User')
#   [Environment]::SetEnvironmentVariable('RIGV3_JARVITEL_CLE', '<la clé Jarvitel:CleRelais du serveur>', 'User')
#   [Environment]::SetEnvironmentVariable('AUTOWIN_DEPOT', 'D:\AutoWinOS', 'User')      # facultatif : c'est le défaut
# La clé n'est jamais un paramètre de ce script : elle finirait dans la ligne de commande de la tâche et dans l'historique.
#
# Pourquoi une tâche à l'ouverture de session, et pas un service : Autowin est une application de bureau, son point
# d'entrée local (point-entree-local.json, lu par scripts/autowin-client.mjs) est dans le dossier de l'utilisateur qui la
# lance ; le relais tourne donc sous le même compte. Lancé avant Autowin, il attend : un message pris pendant
# qu'Autowin est absent est gardé et réessayé, et le relais cesse de se dire joignable.

[CmdletBinding()]
param(
    [switch]$Installer,
    [switch]$Arreter,
    [switch]$Desinstaller,
    # La tâche lance le relais ainsi : sans fenêtre, journal dans un fichier.
    [switch]$EnFond
)

$ErrorActionPreference = 'Stop'
$relais = Join-Path $PSScriptRoot 'relais.mjs'
$tache = 'RigV3 Relais Jarvitel'
$dossierJournal = Join-Path $env:LOCALAPPDATA 'RigV3\jarvitel-relais'

# Les relais de CE dossier, reconnus au chemin exact de relais.mjs dans leur ligne de commande (jamais un autre node).
function Get-Relais {
    @(Get-CimInstance Win32_Process -Filter "Name='node.exe'" -ErrorAction SilentlyContinue |
        Where-Object { $_.CommandLine -and $_.CommandLine.IndexOf($relais, [StringComparison]::OrdinalIgnoreCase) -ge 0 })
}

function Stop-Relais {
    if (Get-ScheduledTask -TaskName $tache -ErrorAction SilentlyContinue) { Stop-ScheduledTask -TaskName $tache }
    $arretes = 0
    foreach ($p in Get-Relais) { Stop-Process -Id $p.ProcessId -Force -ErrorAction SilentlyContinue; $arretes++ }
    Write-Host "Relais arrêté(s) : $arretes. Un message en cours reprend au prochain lancement (carnet du relais), ou 15 min après sa prise par un autre relais."
}

# Une variable de cette session, sinon celle de l'utilisateur (posée après l'ouverture de la session).
function Read-Reglage([string]$Nom) {
    $v = [Environment]::GetEnvironmentVariable($Nom, 'Process')
    if (-not $v) { $v = [Environment]::GetEnvironmentVariable($Nom, 'User') }
    if ($v) { [Environment]::SetEnvironmentVariable($Nom, $v, 'Process') }
    return $v
}

if ($Arreter -or $Desinstaller) {
    Stop-Relais
    if ($Desinstaller -and (Get-ScheduledTask -TaskName $tache -ErrorAction SilentlyContinue)) {
        Unregister-ScheduledTask -TaskName $tache -Confirm:$false
        Write-Host "Tâche « $tache » retirée."
    }
    return
}

if (-not (Get-Command node -ErrorAction SilentlyContinue)) { throw 'Node.js est introuvable (node) : installe-le (20.3 au moins).' }
foreach ($nom in 'RIGV3_SERVEUR', 'RIGV3_JARVITEL_CLE') {
    if (-not (Read-Reglage $nom)) { throw "$nom manque : [Environment]::SetEnvironmentVariable('$nom', '...', 'User'), puis relance ce script." }
}
$null = Read-Reglage 'AUTOWIN_DEPOT'

if ($Installer) {
    $action = New-ScheduledTaskAction -Execute 'powershell.exe' `
        -Argument "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File `"$PSCommandPath`" -EnFond"
    $declencheur = New-ScheduledTaskTrigger -AtLogOn -User "$env:USERDOMAIN\$env:USERNAME"
    $reglages = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -MultipleInstances IgnoreNew `
        -ExecutionTimeLimit ([TimeSpan]::Zero) -RestartCount 3 -RestartInterval (New-TimeSpan -Minutes 1)
    Register-ScheduledTask -TaskName $tache -Action $action -Trigger $declencheur -Settings $reglages -Force `
        -Description "Relais Jarvitel : porte les messages des agents du serveur RIG V3 à l'Autowin de cette machine ($relais)." | Out-Null
    if (Get-Relais) { Write-Host "Tâche « $tache » posée ; un relais tourne déjà, elle servira à la prochaine ouverture de session."; return }
    Start-ScheduledTask -TaskName $tache
    Write-Host "Tâche « $tache » posée et lancée. Journal : $dossierJournal\relais-*.log"
    return
}

$deja = Get-Relais
if ($deja) {
    throw "Un relais tourne déjà ici (pid $($deja.ProcessId -join ', ')) : un seul par Autowin. .\lancer-relais.ps1 -Arreter pour l'arrêter."
}

if ($EnFond) {
    New-Item -ItemType Directory -Force $dossierJournal | Out-Null
    # Les 10 derniers journaux suffisent.
    Get-ChildItem $dossierJournal -Filter 'relais-*.log' | Sort-Object LastWriteTime -Descending | Select-Object -Skip 10 |
        ForEach-Object { Remove-Item $_.FullName, "$($_.FullName).err" -Force -ErrorAction SilentlyContinue }
    $journal = Join-Path $dossierJournal ('relais-{0:yyyyMMdd-HHmmss}.log' -f (Get-Date))
    $p = Start-Process node -ArgumentList "`"$relais`"" -RedirectStandardOutput $journal -RedirectStandardError "$journal.err" `
        -NoNewWindow -PassThru -Wait
    exit $p.ExitCode
}

& node $relais
exit $LASTEXITCODE
