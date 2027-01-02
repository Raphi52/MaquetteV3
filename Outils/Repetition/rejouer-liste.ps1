# REJOUER UNE LISTE DE VRAIES DEMANDES DANS UN JEU A SOI, EN UNE COMMANDE (lot 27 du plan-30d57fd7, 01/01/2027) : le serveur de CETTE copie sur ce jeu,
# la liste rejouee quatre demandes a la fois (-Ensemble), le compte, et de chaque demande en ecart ce qui differe. Les lots 14, 16, 23 et 25 l'avaient chacun refait.
#
#   .\Outils\Repetition\rejouer-liste.ps1 -Fichier D:\Temp\lot27\jeu.json -Sortie D:\Temp\lot27\tirage6 -Demandes 6837916,6965352
#   ... -Rejeu rejouer-inscriptions          un autre rejeu de Rejeux.cs (par defaut rejouer-formalite)
#
# Le jeu se fait avant par « RigV3.Repetition demandes-a-soi », se supprime apres par « supprimer-demandes ». Dans -Sortie : un journal par demande,
# codes.txt, rapport.txt. Codes d'une demande : 0 sans ecart, 5 sans ecart une fois ressaisi le texte de l'agent, 4 ecarts, 1 refusee, 2 non rejouee.
# Code de sortie : 0 si 90 % au moins des demandes sont a 0 ou 5, 4 sinon, 1 si le serveur ne demarre pas.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Fichier,
    [Parameter(Mandatory)][string]$Sortie,
    [Parameter(Mandatory)][string[]]$Demandes,
    [string]$Rejeu = 'rejouer-formalite',
    [int]$Port = 5193,
    [ValidateRange(1, 8)][int]$Ensemble = 4
)
$ErrorActionPreference = 'Stop'
$racine = Split-Path (Split-Path $PSScriptRoot)
$liste = @($Demandes | ForEach-Object { "$_" -split '[,\s]+' } | Where-Object { $_ })
$jeu = Get-Content $Fichier -Raw | ConvertFrom-Json
if ($jeu.baseV3 -notlike 'rigv3_*_DonneesDev*') { throw "$Fichier ne decrit pas un jeu a soi (demandes-a-soi)." }
New-Item -ItemType Directory -Force $Sortie | Out-Null
if (Get-NetTCPConnection -LocalPort $Port -State Listen -ErrorAction SilentlyContinue) { throw "Le port $Port est pris : passer -Port." }

# Compiles hors de bin\ : le serveur et l'outil d'une autre seance gardent leurs fichiers.
$bin = Join-Path $racine 'Outils\Repetition\binverif'
foreach ($p in 'Serveur\RigV3.Serveur.csproj', 'Outils\Repetition\RigV3.Repetition.csproj') {
    $ou = Join-Path $bin ([IO.Path]::GetFileNameWithoutExtension($p))
    $dit = & dotnet build (Join-Path $racine $p) --nologo -v:q "-p:OutputPath=$ou\" 2>&1
    if ($LASTEXITCODE) { $dit | Select-String 'error' | Select-Object -Unique -First 20 | ForEach-Object { "$_" }; exit 1 }
}
$secret = if ($env:RIGV3_SQL) { $env:RIGV3_SQL } else { 'Server=127.0.0.1,14330;User ID=sa;Password=RigV3_dev_2026!;TrustServerCertificate=True' }
$env:ConnectionStrings__RigV3 = ($secret -replace '(Server|Data Source)=[^;]*', "Server=$($jeu.serveur)") + ";Database=$($jeu.commune)"
$env:Greffes__Authentification = ($secret -split ';' | Where-Object { $_ -and $_ -notmatch '^(Server|Data Source)=' }) -join ';'
$env:ASPNETCORE_ENVIRONMENT = 'Development'
$dossier = Join-Path $bin 'RigV3.Serveur'
$serveur = Start-Process dotnet -ArgumentList 'RigV3.Serveur.dll', '--urls', "http://127.0.0.1:$Port" -WorkingDirectory $dossier -WindowStyle Hidden -PassThru `
    -RedirectStandardOutput (Join-Path $Sortie 'serveur.log') -RedirectStandardError (Join-Path $Sortie 'serveur.err')
try {
    $pret = $false
    foreach ($i in 1..120) {
        if ($serveur.HasExited) { break }
        try { $null = Invoke-WebRequest "http://127.0.0.1:$Port/sante" -UseBasicParsing -TimeoutSec 5; $pret = $true; break }
        catch { if ($_.Exception.Response) { $pret = $true; break } }
        Start-Sleep -Seconds 1
    }
    if (-not $pret) { Get-Content (Join-Path $Sortie 'serveur.log') -Tail 20; Write-Host 'Le serveur ne demarre pas.'; exit 1 }
    $ErrorActionPreference = 'Continue'
    $outil = Join-Path $bin 'RigV3.Repetition\RigV3.Repetition.dll'
    # Un rejeu ne touche que son dossier : jamais deux demandes du meme dossier ensemble.
    $dossiers = @{}
    $v2 = New-Object System.Data.SqlClient.SqlConnection (($secret -replace '(Server|Data Source)=[^;]*', "Server=$($jeu.serveur)") + ";Database=$($jeu.copie)")
    $v2.Open()
    try {
        $requete = $v2.CreateCommand()
        $requete.CommandText = "SELECT DMND_ID_DMND, DMND_ID_DSRCS FROM dbo.DEMANDE WHERE DMND_ID_DMND IN ($((@($liste | ForEach-Object { [int]$_ })) -join ','))"
        $lecteur = $requete.ExecuteReader()
        while ($lecteur.Read()) { $dossiers["$($lecteur[0])"] = "$($lecteur[1])" }
    }
    finally { $v2.Dispose() }
    $codes = [ordered]@{}
    foreach ($id in $liste) { $codes[$id] = $null }
    $attente = [System.Collections.Generic.List[string]]@($codes.Keys)
    $encours = @{}
    # Une 500 peut venir des rejeux simultanes (compteur de numeros tenu plus de 10 s par un autre) : la demande est rejouee une fois, seule. Une vraie erreur revient.
    $repris = [System.Collections.Generic.List[string]]::new()
    $faites = 0
    while ($attente.Count -or $encours.Count) {
        foreach ($id in @($encours.Keys)) {
            if (-not $encours[$id].HasExited) { continue }
            $codes[$id] = $encours[$id].ExitCode; $encours.Remove($id); $faites++
            if ($id -notin $repris -and (Select-String -LiteralPath (Join-Path $Sortie "$id.txt") -Pattern ' : 500$' -Quiet)) { $repris.Add($id); $attente.Add($id) }
        }
        $pris = @($encours.Keys | ForEach-Object { $dossiers[$_] })
        # La premiere passe seule (le serveur demarre), une demande reprise aussi.
        $place = if (-not $faites -or @($encours.Keys | Where-Object { $_ -in $repris }).Count -or ($attente.Count -and $attente[0] -in $repris)) { 1 } else { $Ensemble }
        $suivante = if ($encours.Count -lt $place) { $attente | Where-Object { -not $dossiers[$_] -or $dossiers[$_] -notin $pris } | Select-Object -First 1 }
        if ($suivante) {
            [void]$attente.Remove($suivante)
            $encours[$suivante] = Start-Process dotnet -ArgumentList "`"$outil`"", $Rejeu, '--demandes', $suivante, '--serveur', "http://127.0.0.1:$Port", '--fichier', "`"$Fichier`"" -NoNewWindow -PassThru `
                -RedirectStandardOutput (Join-Path $Sortie "$suivante.txt") -RedirectStandardError (Join-Path $Sortie "$suivante.err")
            $null = $encours[$suivante].Handle  # sans lui, ExitCode reste vide une fois le processus fini
        }
        Start-Sleep -Milliseconds 300
    }
    $codes.GetEnumerator() | ForEach-Object { "$($_.Key) $($_.Value)" } | Set-Content (Join-Path $Sortie 'codes.txt')
    if ($repris.Count) { "Rejouees seules apres une erreur 500 : $($repris -join ', ')" }
    $sans = @($codes.Values | Where-Object { $_ -eq 0 }).Count
    $texte = @($codes.Values | Where-Object { $_ -eq 5 }).Count
    $part = [math]::Floor(100 * ($sans + $texte) / $liste.Count)
    $rapport = @("$($liste.Count) demandes : $sans sans ecart, $($sans + $texte) avec le texte ressaisi ($part %).")
    foreach ($id in $codes.Keys) {
        if ($codes[$id] -in 0, 5) { continue }
        $rapport += '', "--- $id (code $($codes[$id]))"
        $rapport += Get-Content (Join-Path $Sortie "$id.txt"), (Join-Path $Sortie "$id.err") -Encoding utf8 | Select-String -CaseSensitive 'PHRASE DE|ECART|Refuse|REFUSEE|TEXTE RETOUCHE|xception|erreurs' | ForEach-Object { $l = "$_".Trim(); $l.Substring(0, [math]::Min(600, $l.Length)) } | Select-Object -First 25
    }
    $rapport | Set-Content (Join-Path $Sortie 'rapport.txt') -Encoding utf8
    $rapport
    exit $(if ($part -ge 90) { 0 } else { 4 })
}
finally { if (-not $serveur.HasExited) { Stop-Process -Id $serveur.Id -Force } }
