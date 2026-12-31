# Extrait une version livree de RIG v2 dans D:\Temp\rig-v2-<version> (Source et Documentation\reference), la ou SourcesV2.cs la cherche.
#
#   .\tests\Communs\preparer-sources-v2.ps1             la version de reference (VersionLivree de SourcesV2.cs)
#   .\tests\Communs\preparer-sources-v2.ps1 2026.6.7    une autre, pour voir ce qui change avant de la prendre pour reference
#
# D:\RigApplication (dossier de travail de l'utilisateur) n'est JAMAIS modifie, pas meme par un « git fetch » : l'etiquette est prise dans
# un depot a part, D:\Temp\rig-v2.git, qui emprunte ses objets. Comparer deux versions : git -C D:\Temp\rig-v2.git diff -w <a> <b> -- Source
param([string]$Version)
$ErrorActionPreference = 'Stop'
$depot = 'D:\RigApplication'; $bare = 'D:\Temp\rig-v2.git'
if (-not $Version) { $Version = [regex]::Match((Get-Content -Raw "$PSScriptRoot\SourcesV2.cs"), 'VersionLivree = "([\d.]+)"').Groups[1].Value }
$cible = "D:\Temp\rig-v2-$Version"
if (Test-Path "$cible\Source") { "Deja la : $cible"; exit 0 }
function Git-Sur { & git @args; if ($LASTEXITCODE) { throw "git $args : code $LASTEXITCODE" } }
if (-not (Test-Path $bare)) {
    Git-Sur init -q --bare $bare
    [IO.File]::WriteAllText("$bare\objects\info\alternates", "D:/RigApplication/.git/objects`n")
    Git-Sur -C $bare remote add origin (& git -C $depot remote get-url origin)
}
Git-Sur -C $bare fetch -q --no-tags origin "refs/tags/Release/${Version}:refs/tags/Release/$Version"
# Un dossier a moitie extrait ne doit pas passer pour la version : on extrait a cote, puis on renomme.
$attente = "$cible.$PID"
New-Item -ItemType Directory $attente | Out-Null
Git-Sur -C $bare archive --format=tar -o "$attente.tar" "Release/$Version" Source Documentation/reference
& "$env:SystemRoot\System32\tar.exe" -x -f "$attente.tar" -C $attente
if ($LASTEXITCODE) { throw "tar : code $LASTEXITCODE" }
Remove-Item "$attente.tar"
Rename-Item $attente (Split-Path $cible -Leaf)
"Extraite : $cible"
