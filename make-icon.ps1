# Fabrique rig.ico (l'icône de l'application : ApplicationIcon des .csproj, Icon= des fenêtres) à partir
# du logo Seal en SVG : wwwroot\logo\seal.svg, et wwwroot\logo\seal-petit.svg pour 16 à 24 px
# (sans les deux anneaux fins qui se confondent à cette taille). Le SVG reste la seule source du dessin.
#
# Rendu par Chrome sans fenêtre, sur fond transparent, chaque taille à sa dimension exacte : un
# 16 px dessiné à 16 px est plus net qu'un 256 px réduit. Les images sont rangées en PNG dans le .ico
# (format lu nativement par Windows et par WPF).
#
# Usage : .\make-icon.ps1    (réécrit rig.ico à la racine du dépôt)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$navigateur = @(
  "$env:ProgramFiles\Google\Chrome\Application\chrome.exe",
  "${env:ProgramFiles(x86)}\Google\Chrome\Application\chrome.exe",
  "$env:LOCALAPPDATA\Google\Chrome\Application\chrome.exe",
  "${env:ProgramFiles(x86)}\Microsoft\Edge\Application\msedge.exe",
  "$env:ProgramFiles\Microsoft\Edge\Application\msedge.exe"
) | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $navigateur) { throw 'Ni Chrome ni Edge trouvé pour dessiner les SVG.' }

$logo = Join-Path $PSScriptRoot 'wwwroot\logo'
$tailles = 256, 128, 64, 48, 40, 32, 24, 20, 16
$ecart = 8

# Une page avec chaque taille posée à sa place, puis une seule capture qu'on découpe.
$travail = Join-Path ([IO.Path]::GetTempPath()) ("make-icon-" + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $travail | Out-Null
try {
  $x = 0; $places = @(); $images = ''
  foreach ($s in $tailles) {
    $svg = if ($s -le 24) { 'seal-petit.svg' } else { 'seal.svg' }
    $url = ([Uri](Join-Path $logo $svg)).AbsoluteUri
    $images += "<img src=`"$url`" style=`"position:absolute;left:${x}px;top:0;width:${s}px;height:${s}px`">"
    $places += , @($s, $x)
    $x += $s + $ecart
  }
  $page = Join-Path $travail 'icones.html'
  Set-Content -Path $page -Encoding UTF8 -Value "<!doctype html><html><body style=`"margin:0;background:transparent`">$images</body></html>"
  $capture = Join-Path $travail 'icones.png'
  $largeur = $x; $hauteur = $tailles[0]
  # Chrome annonce la capture sur sa sortie d'erreur : sous « Stop », PowerShell 5 en ferait une erreur.
  $ErrorActionPreference = 'Continue'
  & $navigateur --headless=new --disable-gpu --no-first-run --no-default-browser-check --hide-scrollbars `
    --force-device-scale-factor=1 --default-background-color=00000000 "--user-data-dir=$travail\profil" `
    "--window-size=$largeur,$hauteur" "--screenshot=$capture" ([Uri]$page).AbsoluteUri 2>$null | Out-Null
  $ErrorActionPreference = 'Stop'
  if (-not (Test-Path $capture)) { throw "Le navigateur n'a pas rendu la capture ($navigateur)." }

  $planche = [System.Drawing.Bitmap]::FromFile($capture)
  try {
    if ($planche.GetPixel($largeur - 1, $hauteur - 1).A -ne 0) { throw "Capture sans transparence : le fond serait opaque dans l'icône." }
    $pngs = @()
    foreach ($p in $places) {
      $s = $p[0]
      $bmp = $planche.Clone((New-Object System.Drawing.Rectangle($p[1], 0, $s, $s)), [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
      $ms = New-Object System.IO.MemoryStream
      $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
      $bmp.Dispose()
      $pngs += , @($s, $ms.ToArray())
    }
  } finally { $planche.Dispose() }
} finally { Remove-Item -Recurse -Force $travail -ErrorAction SilentlyContinue }

# En-tête ICO, une entrée par taille (256 s'écrit 0), puis les PNG à la suite.
$out = New-Object System.IO.MemoryStream
$bw = New-Object System.IO.BinaryWriter($out)
$bw.Write([uint16]0); $bw.Write([uint16]1); $bw.Write([uint16]$pngs.Count)
$offset = 6 + 16 * $pngs.Count
foreach ($p in $pngs) {
  $sz = $p[0]; $data = $p[1]
  $bw.Write([byte]$(if ($sz -ge 256) { 0 } else { $sz }))
  $bw.Write([byte]$(if ($sz -ge 256) { 0 } else { $sz }))
  $bw.Write([byte]0); $bw.Write([byte]0)
  $bw.Write([uint16]1); $bw.Write([uint16]32)
  $bw.Write([uint32]$data.Length); $bw.Write([uint32]$offset)
  $offset += $data.Length
}
foreach ($p in $pngs) { $bw.Write($p[1]) }
$bw.Flush()
$cible = Join-Path $PSScriptRoot 'rig.ico'
[System.IO.File]::WriteAllBytes($cible, $out.ToArray())
Write-Host "rig.ico écrit : $((Get-Item $cible).Length) octets, tailles $($tailles -join ', ')"