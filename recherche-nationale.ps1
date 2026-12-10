# L'INDEX NATIONAL DU PILOTE « recherche nationale souple » (plan-d1422f81, lot 1, 2026-12-10).
# Mode d'emploi et mesures : docs\recherche-nationale.md.
#
#   .\recherche-nationale.ps1            # demarre (ou reprend) le moteur, puis charge l'index s'il ne l'est pas
#   .\recherche-nationale.ps1 -Refaire   # recharge l'index rig-national depuis les trois bases
#   .\recherche-nationale.ps1 -Arreter   # arrete le conteneur rigv3-recherche, LUI SEUL (l'index reste sur son volume)
#
# Le moteur : OpenSearch 2.x (licence Apache 2.0) dans le conteneur Docker « rigv3-recherche ».
#  - publie sur 127.0.0.1:9200 SEULEMENT, jamais sur le reseau : c'est ce qui permet de couper le plugin de
#    securite (pilote local). Le script verifie la publication et refuse un conteneur ouvert ailleurs ;
#  - memoire Java 1 Go, conteneur borne a 2 Go (le poste n'a que quelques Go libres) ;
#  - l'index vit sur le volume Docker nomme « rigv3-recherche-donnees » : arreter ou recreer le conteneur ne le perd pas.
#
# Le chargement (Outils\RechercheNationale, commande « charger ») lit en SELECT seul les cinq tables des trois copies de
# dev (RIG_DEV et RIG_RECETTE sur SQL-DEV\DEV, RIG_ST_ETIENNE_QUALIF sur DEVBD5), authentification Windows, jamais
# SQL-PROD. Deja charge (index complet) : il ne refait rien et redonne les comptes.
#
# Code de sortie : 0 moteur pret et index charge ; 1 echec (message) ; celui de l'outil sinon.

[CmdletBinding()]
param(
    [switch]$Arreter,
    [switch]$Refaire
)

$ErrorActionPreference = 'Stop'

$nom    = 'rigv3-recherche'
$image  = 'opensearchproject/opensearch:2.19.8'
$volume = 'rigv3-recherche-donnees'
$url    = 'http://127.0.0.1:9200'

function Etat-Conteneur {
    # « running », « exited », ... ou $null s'il n'existe pas. Filtre sur le nom EXACT.
    $etat = & docker ps -a --filter "name=^$nom$" --format '{{.State}}' 2>$null
    if ($LASTEXITCODE -ne 0) { throw "Docker ne repond pas (docker ps, code $LASTEXITCODE) : demarrer Docker Desktop." }
    if ($etat) { return "$etat".Trim() } else { return $null }
}

if ($Arreter) {
    $etat = Etat-Conteneur
    if ($etat -eq 'running') {
        & docker stop $nom | Out-Null
        if ($LASTEXITCODE -ne 0) { Write-Host "docker stop $nom a echoue (code $LASTEXITCODE)." -ForegroundColor Red; exit 1 }
        Write-Host "$nom arrete. L'index reste sur le volume $volume." -ForegroundColor Green
    }
    elseif ($etat) { Write-Host "$nom deja arrete ($etat)." }
    else { Write-Host "$nom n'existe pas : rien a arreter." }
    exit 0
}

$etat = Etat-Conteneur
if (-not $etat) {
    Write-Host "Creation du conteneur $nom ($image, volume $volume)..."
    $options = @(
        'run', '-d', '--name', $nom,
        # 127.0.0.1 SEULEMENT : le plugin de securite est coupe, le moteur ne doit pas etre joignable du reseau.
        '-p', '127.0.0.1:9200:9200',
        '-e', 'discovery.type=single-node',
        '-e', 'DISABLE_SECURITY_PLUGIN=true',
        '-e', 'DISABLE_INSTALL_DEMO_CONFIG=true',
        '-e', 'OPENSEARCH_JAVA_OPTS=-Xms1g -Xmx1g',
        '--memory', '2g',
        '-v', "${volume}:/usr/share/opensearch/data",
        '--restart', 'unless-stopped',
        $image
    )
    & docker @options | Out-Null
    if ($LASTEXITCODE -ne 0) { Write-Host "docker run a echoue (code $LASTEXITCODE)." -ForegroundColor Red; exit 1 }
}
elseif ($etat -ne 'running') {
    Write-Host "Reprise du conteneur $nom ($etat)..."
    & docker start $nom | Out-Null
    if ($LASTEXITCODE -ne 0) { Write-Host "docker start $nom a echoue (code $LASTEXITCODE)." -ForegroundColor Red; exit 1 }
}

# La publication reelle, pas celle qu'on a demandee : un conteneur du meme nom cree a la main sur 0.0.0.0 est refuse.
$publie = @(& docker port $nom 9200/tcp 2>$null) | ForEach-Object { "$_".Trim() } | Where-Object { $_ }
if (-not $publie -or ($publie | Where-Object { $_ -notlike '127.0.0.1:*' })) {
    Write-Host "Refuse : $nom est publie sur « $($publie -join ', ') », pas sur 127.0.0.1 seul. Le supprimer (docker rm -f $nom) puis relancer ce script." -ForegroundColor Red
    exit 1
}

# Attendre qu'il reponde (premier demarrage : 30 a 60 s).
$limite = (Get-Date).AddSeconds(240)
$pret = $false
while ((Get-Date) -lt $limite) {
    try {
        $sante = Invoke-RestMethod -Uri "$url/_cluster/health?wait_for_status=yellow&timeout=5s" -TimeoutSec 10
        if ($sante.status -in 'green', 'yellow') { $pret = $true; break }
    }
    catch { }   # pas encore a l'ecoute : on reessaie
    Start-Sleep -Seconds 3
}
if (-not $pret) {
    Write-Host "$nom ne repond pas sur $url apres 240 s. Journal : docker logs --tail 50 $nom" -ForegroundColor Red
    exit 1
}
$version = (Invoke-RestMethod -Uri $url -TimeoutSec 10).version.number
Write-Host "$nom pret sur $url (OpenSearch $version)." -ForegroundColor Green

# Le chargement. « dotnet run » ne touche pas RigV3Desktop.exe : l'outil ne reference pas l'application.
$outil = Join-Path $PSScriptRoot 'Outils\RechercheNationale\RigV3.RechercheNationale.csproj'
$arguments = @('run', '--project', $outil, '-c', 'Release', '--', 'charger', '--url', $url)
if ($Refaire) { $arguments += '--refaire' }
& dotnet @arguments
exit $LASTEXITCODE
