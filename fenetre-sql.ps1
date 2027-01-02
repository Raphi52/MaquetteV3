# Allume le SQL Server du poste (rigv3-sql) le temps d'une commande, puis l'ETEINT toujours, meme si elle echoue.
#
#   .\fenetre-sql.ps1 '.\tests.ps1 LecturesV2,ModeleV3,Import'
#   .\fenetre-sql.ps1 '.\donnees-dev.ps1' '.\tests.ps1 Temoins,Editions'   # plusieurs, dans l'ordre, dans la meme fenetre
#
# Pourquoi (29/12/2026) : SQL Server et Docker prennent la memoire et le disque du poste ; son utilisateur les veut allumes le
# moins longtemps possible. On ecrit et on compile base eteinte, puis tous les tests passent dans UNE fenetre.
#
#   - Toutes les commandes sont jouees, meme apres un rouge : la liste entiere des echecs en une seule fenetre. Code 1 si l'une echoue.
#   - Deux fenetres par coeur de Docker (.wslconfig ; RIGV3_SQL_PLACES pour changer) ; les suivantes passent dans l'ORDRE D'ARRIVEE. Deux de plus que de
#     coeurs, jusqu'au 01/01/2027 a 16 h : huit fenetres ouvertes, une charge de 1,7 a 3,2 sur 6 coeurs, et cinq qui attendaient (conv-3033) : une fenetre passe
#     une bonne part de son temps hors du serveur (compilation, Word, calcul). Chaque
#     banc a sa base jetable et verifier-copie.ps1 son port reserve : rien ne les oblige a s'attendre. Une seule place, jusqu'au
#     30/12/2026 : cinq lots ont attendu plus de deux heures des essais de quatre minutes (conv-3309). La derniere fermee eteint.
#   - Une fenetre attend aussi que le poste ait de quoi la porter : 2 Go de memoire, une minute depuis la derniere ouverte (le temps que sa charge se
#     voie), et de la place pour un jeu de donnees d'une dizaine de Go. Outils\reserver-disque-docker.py --poser pose, cette place se compte DANS Docker
#     (20 Go, 10 pour une fenetre seule) et C: ne garde que de quoi laisser grandir la memoire d'echange de Windows (8 Go, 5 seule). Sans cette
#     reserve, le fichier de Docker grossit a chaque jeu : les 20 et 10 Go se comptent sur C:. Le 02/01/2027, C: est tombe a 0 trois fois, Docker
#     avec lui, et tous les essais en cours ont ete perdus (conv-3115).
#   - Chaque commande laisse sa duree dans sql-durees.jsonl, avec les places et le nombre de fenetres ouvertes a son depart et a sa
#     fin (la plus grande) : de quoi comparer deux reglages.
#   - Une fenetre qui attend tient un ticket dans sql-attente\ : Windows l'efface avec elle, un ticket que personne ne tient est
#     celui d'un poste arrete d'un coup. Sans cet ordre, le 29/12/2026, une fenetre a attendu 1 h 17 et une autre, arrivee 50 min
#     apres, est passee. Une place restee libre 10 s est prise meme sans etre en tete : celles de devant comptent moins de places (copie de
#     travail en retard) et ne la voient pas. Le 01/01/2027, l'une d'elles a bloque ainsi toute la file (conv-3115).
#   - Base deja allumee par quelqu'un d'autre : elle est laissee allumee a la fin. Allumee par une fenetre tuee avant la fin
#     (repere sql-allumee.txt = la date de demarrage du conteneur) : elle est reprise, et eteinte.
#   - Donnees partagees aux collegues pendant la fenetre (donnees-dev.ps1 -Partager retire le repere) : elle reste allumee.
#   - Docker ne la rallume plus tout seul au redemarrage du poste (docker update --restart no). S'il vient de le faire apres une
#     fenetre coupee (repere present, conteneur encore en rallumage automatique), elle est reprise de meme, et eteinte.
[CmdletBinding()]
param([Parameter(Mandatory, Position = 0, ValueFromRemainingArguments)][string[]]$Commandes)

$ErrorActionPreference = 'Continue'
$nom = 'rigv3-sql'
$dossier = Join-Path $env:LOCALAPPDATA 'RigV3'
New-Item -ItemType Directory -Force $dossier | Out-Null
$repere = Join-Path $dossier 'sql-allumee.txt'
# Le repere des versions d'avant le 30/12/2026, encore dans des copies de travail : elles eteignent la base s'il est la a leur fin.
$ancienRepere = Join-Path $dossier 'sql-fenetre.txt'
function Lire([string]$champ) { (& docker inspect $nom --format $champ 2>$null | Out-String).Trim() }
function Ouvrir([string]$chemin) { try { [IO.File]::Open($chemin, 'OpenOrCreate', 'ReadWrite', 'None') } catch [IO.IOException] { } }
# Allumer et eteindre se decident une fenetre apres l'autre : jamais une fenetre qui arrive pendant que la derniere eteint.
function Tenir-Bascule { while (-not ($b = Ouvrir (Join-Path $dossier 'sql-bascule.verrou'))) { Start-Sleep -Milliseconds 300 }; $b }

# Docker qui ne repond pas : 4, et l'allumage dira l'echec.
$nombre = 4
if ($env:RIGV3_SQL_PLACES) { $nombre = [math]::Max(1, [int]$env:RIGV3_SQL_PLACES) }
elseif ((& docker info --format '{{.NCPU}}' 2>$null | Out-String) -match '^\s*([1-9]\d*)\s*$') { $nombre = 2 * [int]$Matches[1] }
$places = Join-Path $dossier 'sql-places'
$file = Join-Path $dossier 'sql-attente'
New-Item -ItemType Directory -Force $file, $places | Out-Null
# Les places tenues : chacune est une fenetre qui joue, ou qui va jouer.
function Compter-Places { @(Get-ChildItem $places -File | Where-Object { $f = Ouvrir $_.FullName; if ($f) { $f.Dispose() }; -not $f }).Count }
# Ce qui manque au poste pour ouvrir cette fenetre ; rien si tout y est.
$derniere = Join-Path $dossier 'sql-derniere.txt'
# Vu de dedans : les Go que la base peut ecrire, et si la reserve est posee ; rien si Docker ne repond pas.
function Lire-DisqueDocker {
    $lu = & wsl -d docker-desktop -e sh -c 'df -Pk /mnt/docker-desktop-disk; du -sk /mnt/docker-desktop-disk/lest-disque-c' 2>$null | Out-String
    if ($lu -match '\s(\d+)\s+\d+%\s+/mnt/docker-desktop-disk\s') { [pscustomobject]@{ Libre = [long]$Matches[1] / 1MB; Reserve = $lu -match '(?m)^[1-9]\d+\s+/mnt/docker-desktop-disk/lest-disque-c' } }
}
function Lire-Manque([bool]$seule) {
    $plancher = if ($seule) { 10 } else { 20 }
    $libre = (Get-PSDrive $env:LOCALAPPDATA.Substring(0, 1)).Free / 1GB
    $docker = Lire-DisqueDocker
    if (-not $docker.Reserve) { if ($libre -lt $plancher) { return "moins de $plancher Go libres sur le disque de Docker" } }
    else {
        if ($docker.Libre -lt $plancher) { return "moins de $plancher Go libres dans Docker" }
        $windows = if ($seule) { 5 } else { 8 }
        if ($libre -lt $windows) { return "moins de $windows Go libres pour Windows" }
    }
    if ($seule) { return }
    if ((Get-CimInstance Win32_OperatingSystem).FreePhysicalMemory / 1MB -lt 2) { return 'moins de 2 Go de memoire libre' }
    if ((Test-Path $derniere) -and ((Get-Date) - (Get-Item $derniere).LastWriteTime).TotalSeconds -lt 60) { return 'une autre vient d''ouvrir' }
}
$rang = '{0:d19}-{1}' -f [DateTime]::UtcNow.Ticks, $PID
$ticket = New-Object IO.FileStream((Join-Path $file $rang), 'CreateNew', 'ReadWrite', 'None', 4096, 'DeleteOnClose')
$place = $null
$annonce = ''
$libreDepuis = $null
while (-not $place) {
    $devant = 0
    foreach ($autre in Get-ChildItem $file -File | Where-Object Name -lt $rang) {
        try { [IO.File]::Delete($autre.FullName) } catch { $devant++ }
    }
    $ouverte = $null
    foreach ($n in 1..$nombre) { if ($ouverte = Ouvrir (Join-Path $places "$n")) { break } }
    $attend = "les $nombre places sont prises"
    if (-not $ouverte) { $libreDepuis = $null }
    elseif ($devant -eq 0 -or ($libreDepuis -and ((Get-Date) - $libreDepuis).TotalSeconds -ge 10)) {
        # La sienne comprise : une seule place tenue, personne d'autre ne joue.
        if (-not ($attend = Lire-Manque ((Compter-Places) -le 1))) { $place = $ouverte } else { $ouverte.Dispose() }
    }
    else { $ouverte.Dispose(); if (-not $libreDepuis) { $libreDepuis = Get-Date } }
    if (-not $place) {
        if ("$devant $attend" -ne $annonce) { Write-Host "Fenetre SQL en attente, $devant avant celle-ci : $attend."; $annonce = "$devant $attend" }
        Start-Sleep -Seconds 2
    }
}
Set-Content $derniere $PID
$ticket.Dispose()

$rouges = 0
$debut = Get-Date
try {
    $bascule = Tenir-Bascule
    try {
        $seRallume = (Lire '{{.HostConfig.RestartPolicy.Name}}') -ne 'no'
        & docker update --restart no $nom | Out-Null
        if ((Lire '{{.State.Running}}') -eq 'true') {
            $depart = Lire '{{.State.StartedAt}}'
            $aNous = @($repere, $ancienRepere | Where-Object { (Test-Path $_) -and ($seRallume -or (Get-Content $_ -Raw).Trim() -eq $depart) }).Count
            if ($aNous) { Set-Content $repere $depart } else { Write-Host "$nom etait deja allume : il le restera." }
        }
        else {
            & docker start $nom | Out-Null
            if ($LASTEXITCODE -ne 0) { throw "docker start $nom a echoue (code $LASTEXITCODE)." }
            Set-Content $repere (Lire '{{.State.StartedAt}}')
        }
        Remove-Item $ancienRepere -ErrorAction SilentlyContinue
    }
    finally { $bascule.Dispose() }
    $limite = (Get-Date).AddMinutes(5)
    while ((Lire '{{.State.Health.Status}}') -ne 'healthy') {
        if ((Get-Date) -gt $limite) { throw "$nom ne repond pas au bout de 5 minutes." }
        Start-Sleep -Seconds 2
    }
    foreach ($commande in $Commandes) {
        Write-Host "=== $commande"
        $depart = Get-Date
        $ensemble = Compter-Places
        & powershell -NoProfile -ExecutionPolicy Bypass -Command "$commande; exit `$LASTEXITCODE"
        $code = $LASTEXITCODE
        # Compte avant d'etre dit : sans console (fil arrete), Write-Host echoue, et le 01/01/2027 un banc rouge a ainsi rendu le code 0.
        if ($code -ne 0) { $rouges++ }
        Write-Host "=== code $code : $commande"
        $ligne = [ordered]@{ debut = $depart.ToString('s'); secondes = [math]::Round(((Get-Date) - $depart).TotalSeconds); code = $code; places = $nombre
            ensemble = [math]::Max($ensemble, (Compter-Places)); dossier = (Get-Location).Path; commande = $commande } | ConvertTo-Json -Compress
        # Deux fenetres qui ecrivent au meme instant : la seconde reessaie. Un releve manque ne rougit pas un essai.
        foreach ($essai in 1..20) { try { [IO.File]::AppendAllText((Join-Path $dossier 'sql-durees.jsonl'), "$ligne`n"); break } catch [IO.IOException] { Start-Sleep -Milliseconds 100 } }
    }
}
catch { $rouges++; Write-Host "ECHEC : $_" -ForegroundColor Red }
finally {
    $bascule = Tenir-Bascule
    $place.Dispose()
    # Une fenetre prend sa place AVANT la bascule : aucune ne peut arriver sans etre comptee ici.
    $autres = Compter-Places
    if ($autres) { Write-Host "$nom reste allume : $autres autre(s) fenetre(s) s'en servent." }
    elseif ((Test-Path $repere) -and (Get-Content $repere -Raw).Trim() -eq (Lire '{{.State.StartedAt}}')) {
        & docker stop $nom | Out-Null
        if ($LASTEXITCODE -eq 0) { Remove-Item $repere -ErrorAction SilentlyContinue; Write-Host "$nom eteint, apres $([math]::Round(((Get-Date) - $debut).TotalMinutes, 1)) min." }
        else { Write-Host "ECHEC : $nom est reste allume (docker stop, code $LASTEXITCODE)." -ForegroundColor Red; $rouges++ }
    }
    else { Write-Host "$nom reste allume : une autre personne s'en sert." }
    $bascule.Dispose()
}
if ($rouges -gt 0) { exit 1 }
exit 0
