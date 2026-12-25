# Lance TOUS les bancs de controle de tests/, l'un apres l'autre.
#
#   .\tests.ps1            # tout
#   .\tests.ps1 Ged        # seulement les bancs dont le nom contient « Ged »
#   .\tests.ps1 Ged,Kbis   # plusieurs noms ; un nom sans aucun banc rend la serie rouge
#   .\tests.ps1 Node       # seulement les bancs node d'Outils/ (*.test.mjs, groupe NodeOutils)
#   .\tests.ps1 -Detail    # affiche aussi les lignes OK de chaque banc
#
# Chaque banc est un petit programme console qui rend 0 s'il est vert et un
# code non nul s'il est rouge. Ce script les enchaine, resume, et rend
# LUI-MEME un echec (code 1) des qu'un seul banc est rouge : c'est ce code
# de sortie qui fait foi, pas le texte affiche.

[CmdletBinding()]
param(
    [string[]]$Filtre = @(),
    [switch]$Detail
)

# 'Continue' et non 'Stop' : un banc qui ecrit sur la sortie d'erreur (ou un
# avertissement de compilation) ne doit pas interrompre la serie -- c'est son
# CODE DE SORTIE qui decide, et le bilan final le reporte.
$ErrorActionPreference = 'Continue'

# fix-ok: cause mesuree (lot 29 du plan-9ec7f16d, 25/12/2026) -- « -Command ./tests.ps1 A,B » passait un tableau a un [string] : erreur de liaison, aucun banc joue,
# $LASTEXITCODE vide, donc code 0. Une liste est maintenant un filtre comme un autre.
$noms = @($Filtre | ForEach-Object { "$_" -split ',' } | ForEach-Object { $_.Trim() } | Where-Object { $_ })
function Retenu([string]$banc) { -not $noms.Count -or @($noms | Where-Object { $banc -like "*$_*" }).Count -gt 0 }

$bancs = Get-ChildItem -Path (Join-Path $PSScriptRoot 'tests') -Filter '*.csproj' -Recurse |
         Sort-Object Name
if ($noms.Count) { $bancs = $bancs | Where-Object { Retenu $_.BaseName } }
# Aucun banc .NET retenu n'est plus un arret ici : le filtre peut viser le seul
# banc web (« .\tests.ps1 Vitest »). Le controle « rien n'a tourne » est fait
# apres la serie, sur les resultats reels.

$resultats = @()
$debutTotal = Get-Date

foreach ($banc in $bancs) {
    $nom = $banc.BaseName
    Write-Host ""
    Write-Host "=== $nom" -ForegroundColor Cyan
    $debut = Get-Date
    # La sortie d'erreur est fusionnee a la sortie standard : un plantage
    # (exception non rattrapee) doit apparaitre dans le compte-rendu.
    #
    # POURQUOI PAS `dotnet run` (18/09/2026) : le banc reference RigV3Desktop.csproj,
    # donc `dotnet run` recopie RigV3Desktop.exe dans bin\ -- fichier VERROUILLE
    # quand l'application tourne (MSB3021/MSB3027). OutputPath global envoie le
    # banc ET le projet reference dans un dossier a part : bin\ n'est jamais touche.
    # Ce dossier est a CINQ niveaux sous la racine du depot, comme le bin\Debug\
    # net10.0-windows\ d'un banc : 20 bancs relisent leurs sources par
    # AppContext.BaseDirectory + « ../../../../../ ». Sous %TEMP% (avant le
    # 2026-11-18), ces cinq crans tombaient sur C:\Users\<nom>\ : 20 bancs sur
    # 28 sortaient rouges sur DirectoryNotFoundException, quel que soit le code.
    # « binverif* » est deja ignore par git.
    $sortieDir = Join-Path $PSScriptRoot "tests\$nom\binverif\Debug\net10.0-windows\"
    $sortie = & dotnet build $banc.FullName --nologo -v:q "-p:OutputPath=$sortieDir" 2>&1
    $code = $LASTEXITCODE
    if ($code -eq 0) {
        $sortie = & (Join-Path $sortieDir "$nom.exe") 2>&1
        $code = $LASTEXITCODE
    }
    $duree = [int]((Get-Date) - $debut).TotalSeconds

    if ($Detail -or $code -ne 0) {
        $sortie | ForEach-Object { Write-Host "    $_" }
    }
    else {
        # Vert : on ne garde que la derniere ligne, le resume du banc.
        $sortie | Where-Object { "$_".Trim() } | Select-Object -Last 1 |
            ForEach-Object { Write-Host "    $_" }
    }

    $resultats += [pscustomobject]@{
        Banc   = $nom
        Code   = $code
        Vert   = ($code -eq 0)
        Duree  = $duree
        Echecs = @($sortie | Where-Object { "$_" -like 'ECHEC*' }).Count
    }
}

# --- Banc des ecrans React (web/, migration Blazor -> React du 18/11/2026).
# Ce n'est pas un projet .NET : c'est `npm test` (vitest) dans web/. Il entre
# dans le MEME bilan et le MEME code de sortie que les bancs C#, sous le nom
# « WebVitest » (filtrable : .\tests.ps1 Vitest).
$web = Join-Path $PSScriptRoot 'web'
$nomWeb = 'WebVitest'
if ((Test-Path (Join-Path $web 'package.json')) -and (Retenu $nomWeb)) {
    Write-Host ""
    Write-Host "=== $nomWeb" -ForegroundColor Cyan
    $debut = Get-Date
    Push-Location $web
    try {
        # Paquets a jour : la regle est la cible InstallerWeb du .csproj (marqueur
        # plus ancien que package.json / package-lock.json => npm ci), pas la
        # presence de vitest.cmd, qui laissait des paquets perimes (19/11/2026).
        $sortie = @(& dotnet msbuild (Join-Path $PSScriptRoot 'RigV3Desktop.csproj') -t:InstallerWeb -v:m -nologo 2>&1)
        $code = $LASTEXITCODE
        if ($code -eq 0) {
            $sortie += & npm test --silent 2>&1
            $code = $LASTEXITCODE
        }
    } finally { Pop-Location }
    $duree = [int]((Get-Date) - $debut).TotalSeconds

    if ($Detail -or $code -ne 0) {
        $sortie | ForEach-Object { Write-Host "    $_" }
    }
    else {
        $sortie | Where-Object { "$_" -match '^\s*Tests\s' } | Select-Object -Last 1 |
            ForEach-Object { Write-Host "    $_" }
    }

    $resultats += [pscustomobject]@{
        Banc   = $nomWeb
        Code   = $code
        Vert   = ($code -eq 0)
        Duree  = $duree
        # vitest liste chaque test rouge sur une ligne « FAIL  fichier > test ».
        # Motif en ASCII : ce fichier n'a pas de BOM, PowerShell 5 le lit en ANSI.
        Echecs = @($sortie | Where-Object { "$_" -match '^\s*FAIL\s' }).Count
    }
}

# --- Bancs node des outils (Outils/**/*.test.mjs : relais et client des mains de Jarvitel, controle de
# la pose du serveur ; plan-9741df71, lot 6, 19/12/2026). Ni projet .NET ni vitest : `node --test` sur
# ces fichiers, dans le MEME bilan et le MEME code de sortie, sous le nom « NodeOutils » (filtrable :
# .\tests.ps1 Node). Un fichier apres l'autre : le banc du relais compte en millisecondes. Rapporteur
# TAP : son bilan (« # tests N », « # fail N ») est en ASCII, que ce fichier lu en ANSI sait relire.
$nomNode = 'NodeOutils'
$fichiersNode = @(Get-ChildItem -Path (Join-Path $PSScriptRoot 'Outils') -Filter '*.test.mjs' -Recurse | Sort-Object FullName)
if ($fichiersNode.Count -and (Retenu $nomNode)) {
    Write-Host ""
    Write-Host "=== $nomNode" -ForegroundColor Cyan
    $debut = Get-Date
    if (Get-Command node -ErrorAction SilentlyContinue) {
        Push-Location $PSScriptRoot
        try {
            $sortie = @(& node --test --test-concurrency=1 --test-reporter=tap @($fichiersNode.FullName) 2>&1)
            $code = $LASTEXITCODE
        } finally { Pop-Location }
    } else {
        $sortie = @('node introuvable : les bancs node ne tournent pas.')
        $code = 1
    }
    $compte = { param($quoi) $l = @($sortie | Where-Object { "$_" -match "^# $quoi (\d+)\s*$" }) | Select-Object -Last 1
                if ($l) { [int]("$l" -replace '\D', '') } else { 0 } }
    $total = & $compte 'tests'
    $echecs = & $compte 'fail'
    # Rien n'a tourne : rouge, jamais un vert vide. Pas de bilan, ou zero test ; et un fichier sans aucun
    # test, que node compte pour UN test « ok N - <chemin du fichier> » (mesure du 19/12/2026, Node 24).
    $vides = @($sortie | Where-Object { "$_" -match '^ok \d+ - .*\.test\.mjs\s*$' })
    if ($code -eq 0 -and ($total -lt 1 -or $vides.Count)) {
        $sortie += if ($vides.Count) { "Fichier(s) sans aucun test : " + (($vides | ForEach-Object { "$_" -replace '^ok \d+ - ', '' }) -join ', ') }
                   else { "Aucun test node n'a tourne ($($fichiersNode.Count) fichier(s) *.test.mjs)." }
        $code = 1
    }
    $duree = [int]((Get-Date) - $debut).TotalSeconds

    if ($Detail -or $code -ne 0) {
        $sortie | ForEach-Object { Write-Host "    $_" }
    }
    else {
        Write-Host "    $($fichiersNode.Count) fichiers, $total tests, $(& $compte 'pass') ok"
    }

    $resultats += [pscustomobject]@{
        Banc   = $nomNode
        Code   = $code
        Vert   = ($code -eq 0)
        Duree  = $duree
        Echecs = $echecs
    }
}

if (-not $resultats) {
    Write-Host "Aucun banc ne correspond au filtre '$($noms -join ', ')'." -ForegroundColor Yellow
    exit 1
}

$dureeTotale = [int]((Get-Date) - $debutTotal).TotalSeconds
$rouges = @($resultats | Where-Object { -not $_.Vert })

Write-Host ""
Write-Host "--- Bilan ($($resultats.Count) bancs, $dureeTotale s)" -ForegroundColor Cyan
foreach ($r in $resultats) {
    $etat = if ($r.Vert) { 'VERT ' } else { 'ROUGE' }
    $couleur = if ($r.Vert) { 'Green' } else { 'Red' }
    # NOTE : ne pas nommer cette variable $detail -- PowerShell ignore la casse,
    # elle ecraserait le parametre -Detail (switch) et leverait une erreur de type.
    $ligne = if ($r.Vert) { "$($r.Duree)s" } else { "$($r.Duree)s, $($r.Echecs) echec(s), code $($r.Code)" }
    Write-Host ("  {0}  {1,-18} {2}" -f $etat, $r.Banc, $ligne) -ForegroundColor $couleur
}

Write-Host ""
$absents = @($noms | Where-Object { $n = $_; @($resultats | Where-Object { $_.Banc -like "*$n*" }).Count -eq 0 })
if ($absents.Count) {
    Write-Host "Aucun banc ne correspond a : $($absents -join ', ')." -ForegroundColor Red
    exit 1
}
if ($rouges.Count -eq 0) {
    Write-Host "Tous les bancs sont VERTS." -ForegroundColor Green
    exit 0
}
Write-Host "$($rouges.Count) banc(s) ROUGE(S) : $($rouges.Banc -join ', ')" -ForegroundColor Red
exit 1
