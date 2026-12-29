# Allume le SQL Server du poste (rigv3-sql) le temps d'une commande, puis l'ETEINT toujours, meme si elle echoue.
#
#   .\fenetre-sql.ps1 '.\tests.ps1 LecturesV2,ModeleV3,Import'
#   .\fenetre-sql.ps1 '.\donnees-dev.ps1' '.\tests.ps1 Temoins,Editions'   # plusieurs, dans l'ordre, dans la meme fenetre
#
# Pourquoi (29/12/2026) : SQL Server et Docker prennent la memoire et le disque du poste ; son utilisateur les veut allumes le
# moins longtemps possible. On ecrit et on compile base eteinte, puis tous les tests passent dans UNE fenetre.
#
#   - Toutes les commandes sont jouees, meme apres un rouge : la liste entiere des echecs en une seule fenetre. Code 1 si l'une echoue.
#   - Une seule fenetre a la fois sur le poste : la suivante attend la fin de la precedente.
#   - Base deja allumee par quelqu'un d'autre : elle est laissee allumee a la fin. Allumee par une fenetre tuee avant la fin
#     (repere sql-fenetre.txt = la date de demarrage du conteneur) : elle est reprise, et eteinte.
[CmdletBinding()]
param([Parameter(Mandatory, Position = 0, ValueFromRemainingArguments)][string[]]$Commandes)

$ErrorActionPreference = 'Continue'
$nom = 'rigv3-sql'
$dossier = Join-Path $env:LOCALAPPDATA 'RigV3'
New-Item -ItemType Directory -Force $dossier | Out-Null
$repere = Join-Path $dossier 'sql-fenetre.txt'
function Lire([string]$champ) { (& docker inspect $nom --format $champ 2>$null | Out-String).Trim() }

$verrou = $null
while (-not $verrou) {
    try { $verrou = [IO.File]::Open((Join-Path $dossier 'sql-fenetre.verrou'), 'OpenOrCreate', 'ReadWrite', 'None') }
    catch [IO.IOException] { Write-Host 'Une autre fenetre SQL est ouverte : attente.'; Start-Sleep -Seconds 5 }
}

$rouges = 0
$aEteindre = $false
$debut = Get-Date
try {
    if ((Lire '{{.State.Running}}') -eq 'true') {
        $aEteindre = (Test-Path $repere) -and ((Get-Content $repere -Raw).Trim() -eq (Lire '{{.State.StartedAt}}'))
        if (-not $aEteindre) { Write-Host "$nom etait deja allume : il le restera." }
    }
    else {
        $aEteindre = $true
        & docker start $nom | Out-Null
        if ($LASTEXITCODE -ne 0) { throw "docker start $nom a echoue (code $LASTEXITCODE)." }
        Set-Content $repere (Lire '{{.State.StartedAt}}')
    }
    $limite = (Get-Date).AddMinutes(5)
    while ((Lire '{{.State.Health.Status}}') -ne 'healthy') {
        if ((Get-Date) -gt $limite) { throw "$nom ne repond pas au bout de 5 minutes." }
        Start-Sleep -Seconds 2
    }
    foreach ($commande in $Commandes) {
        Write-Host "=== $commande"
        & powershell -NoProfile -ExecutionPolicy Bypass -Command "$commande; exit `$LASTEXITCODE"
        $code = $LASTEXITCODE
        Write-Host "=== code $code : $commande"
        if ($code -ne 0) { $rouges++ }
    }
}
catch { Write-Host "ECHEC : $_" -ForegroundColor Red; $rouges++ }
finally {
    if ($aEteindre) {
        & docker stop $nom | Out-Null
        if ($LASTEXITCODE -eq 0) { Remove-Item $repere -ErrorAction SilentlyContinue; Write-Host "$nom eteint, apres $([math]::Round(((Get-Date) - $debut).TotalMinutes, 1)) min." }
        else { Write-Host "ECHEC : $nom est reste allume (docker stop, code $LASTEXITCODE)." -ForegroundColor Red; $rouges++ }
    }
    $verrou.Dispose()
}
if ($rouges -gt 0) { exit 1 }
exit 0
