# PUBLIE LA MAQUETTE SUR GED2 (Projets IA\RIG\RigV3Desktop), l'exe que les collegues ouvrent (30/12/2026).
#
#   .\Outils\Livraison\publier-ged2.ps1                  construit HEAD et remplace la maquette de ged2
#   .\Outils\Livraison\publier-ged2.ps1 -Version <commit>
#   .\Outils\Livraison\publier-ged2.ps1 -Attendre 120   ... et patiente jusqu'a 2 h si quelqu'un l'a ouverte
#
# Construit le commit demande dans une copie de travail jetable (ni bin\ ni les fichiers non enregistres du depot), autonome :
# aucun .NET a installer chez les collegues. La version neuve est copiee A COTE puis comparee fichier par fichier ; l'ancienne
# n'est renommee qu'ensuite, « RigV3Desktop (ancienne <date>) », et n'est jamais supprimee. Si quelqu'un a la maquette ouverte,
# Windows refuse le renommage : rien n'a change pour lui. La neuve reste « prete » a cote : relancer ne la reconstruit pas.

[CmdletBinding()]
param(
    [string]$Version = 'HEAD',
    [string]$Destination = '\\ged2\rig\Projets IA\RIG',
    [int]$Attendre = 0,   # minutes
    # Toujours un sous-dossier NEUF de ce dossier : il est supprime a la fin.
    [string]$Temporaire = [IO.Path]::GetTempPath()
)
$ErrorActionPreference = 'Stop'
$depot = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
if (-not (Test-Path -LiteralPath $Destination)) { throw "Dossier injoignable : $Destination" }
$commit = & git -C $depot rev-parse --verify "$Version^{commit}"
if ($LASTEXITCODE -ne 0) { throw "Version inconnue : $Version" }

$travail = Join-Path $Temporaire ('rigv3-ged2-' + [guid]::NewGuid().ToString('N').Substring(0, 8))
$copie = Join-Path $travail 'copie'
$sortie = Join-Path $travail 'sortie'
$actuelle = Join-Path $Destination 'RigV3Desktop'
$neuve = Join-Path $Destination "RigV3Desktop (en cours $($commit.Substring(0, 8)))"
$prete = Join-Path $Destination "RigV3Desktop (prete $($commit.Substring(0, 8)))"

function Empreintes([string]$dossier) {
    $racine = (Get-Item -LiteralPath $dossier).FullName.TrimEnd('\')
    Get-ChildItem -LiteralPath $racine -Recurse -File -Force | ForEach-Object {
        $_.FullName.Substring($racine.Length) + '|' + (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash
    } | Sort-Object
}

if (-not (Test-Path -LiteralPath $prete)) {
    New-Item -ItemType Directory $travail | Out-Null
    try {
        # core.longpaths : le dossier temporaire allonge les chemins du depot.
        & git -C $depot -c core.longpaths=true worktree add --quiet --detach $copie $commit
        if ($LASTEXITCODE -ne 0) { throw 'Copie de travail refusee par git.' }
        & dotnet publish (Join-Path $copie 'RigV3Desktop.csproj') -c Release -r win-x64 --self-contained true -o $sortie -nologo -v:q | Out-Host
        if ($LASTEXITCODE -ne 0) { throw "Construction en echec (code $LASTEXITCODE) : ged2 n'a pas change." }
        foreach ($attendu in 'RigV3Desktop.exe', 'wwwroot\app') {
            if (-not (Test-Path -LiteralPath (Join-Path $sortie $attendu))) { throw "Construction incomplete, $attendu manque : ged2 n'a pas change." }
        }

        # /MIR ne vise que « en cours » : le reste d'un essai interrompu, jamais une version publiee.
        & robocopy $sortie $neuve /MIR /R:2 /W:2 /NFL /NDL /NJH /NJS /NP | Out-Host
        if ($LASTEXITCODE -ge 8) { throw "Copie vers ged2 en echec (robocopy $LASTEXITCODE) : la maquette publiee n'a pas change." }
        if (Compare-Object @(Empreintes $sortie) @(Empreintes $neuve)) { throw "Copie differente de la construction : la maquette publiee n'a pas change ($neuve)." }
        Rename-Item -LiteralPath $neuve (Split-Path $prete -Leaf)
    }
    finally {
        if (Test-Path -LiteralPath $copie) { & git -C $depot worktree remove --force $copie }
        if (Test-Path -LiteralPath $travail) { Remove-Item -LiteralPath $travail -Recurse -Force -ErrorAction SilentlyContinue }
    }
}

$ancienne = $null
if (Test-Path -LiteralPath $actuelle) {
    $date = (Get-Item -LiteralPath (Join-Path $actuelle 'RigV3Desktop.dll')).LastWriteTime
    $ancienne = "RigV3Desktop (ancienne $($date.ToString('yyyy-MM-dd')))"
    if (Test-Path -LiteralPath (Join-Path $Destination $ancienne)) { $ancienne = "RigV3Desktop (ancienne $($date.ToString('yyyy-MM-dd HHmm')))" }
    $limite = (Get-Date).AddMinutes($Attendre)
    while ($true) {
        try { Rename-Item -LiteralPath $actuelle $ancienne; break }
        catch {
            if ((Get-Date) -ge $limite) { throw "La maquette de ged2 est sans doute ouverte par quelqu'un, elle n'a pas change. La neuve attend dans $prete. $_" }
            Start-Sleep -Seconds 15
        }
    }
}
try { Rename-Item -LiteralPath $prete 'RigV3Desktop' }
catch {
    if ($ancienne) { Rename-Item -LiteralPath (Join-Path $Destination $ancienne) 'RigV3Desktop' }
    throw
}
Write-Host "Maquette $($commit.Substring(0, 8)) publiee dans $actuelle. Ancienne version : $ancienne" -ForegroundColor Green
